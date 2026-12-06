// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Tests for <see cref="SomeIpLayer"/> — Length fixup, field layout,
/// and round-trip verification.
/// </summary>
internal sealed class SomeIpLayerTests
{
    #region Frame fixtures

    /// <summary>Destination MAC address of the Ethernet layer.</summary>
    private static readonly MacAddress _Dst = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Source MAC address of the Ethernet layer.</summary>
    private static readonly MacAddress _Src = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Outer Ethernet layer of every built frame.</summary>
    private static readonly EthernetLayer _Eth = new(_Dst, _Src);

    /// <summary>IPv4 source address 192.168.0.1.</summary>
    private static readonly IPv4Address _SrcIp = new(0xC0A80001);

    /// <summary>IPv4 destination address 192.168.0.2.</summary>
    private static readonly IPv4Address _DstIp = new(0xC0A80002);

    /// <summary>IPv4 layer between Ethernet and UDP.</summary>
    private static readonly IPv4Layer _Ip4 = new(_SrcIp, _DstIp);

    /// <summary>UDP layer on the SOME/IP port 30490 with a pinned zero checksum (no checksum computed).</summary>
    private static readonly UdpLayer _Udp = new(30490, 30490, FB.Auto.Explicit((ushort)0)); // typical SOME/IP ports

    /// <summary>SOME/IP byte offset in a (Eth + IPv4 + UDP + SOME/IP) frame.</summary>
    private const int _SomeIpOffsetInFrame = WireSizes.Ethernet + WireSizes.IPv4 + WireSizes.Udp;

    /// <summary>Builds one Eth + IPv4 + UDP + <typeparamref name="TApp"/> frame via the fluent API.</summary>
    /// <typeparam name="TApp">Application layer under test.</typeparam>
    /// <param name="app">Application layer value.</param>
    /// <param name="payload">Payload behind the application header.</param>
    /// <returns>The written frame bytes; empty when the build wrote no frame.</returns>
    private static byte[] _BuildFrame<TApp>(in TApp app, ReadOnlySpan<byte> payload)
        where TApp : struct, IStatelessLayer, IPayloadLayer, IPseudoHeaderIndependent
    {
        FB.CreatedStack<
            FB.StatelessStack<TApp,
                FB.StatelessStack<FB.UdpLayer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>,
            FB.NoTrailer, FB.NoInterceptor> stack = FB.FrameStack
                .Start(_Eth)
                .Then(_Ip4)
                .Then(_Udp)
                .Then(in app)
                .CreateWithFixedValues();

        byte[] buf = new byte[2048];
        using FB.FrameSequence<
            FB.StatelessStack<TApp,
                FB.StatelessStack<FB.UdpLayer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>,
            FB.NoTrailer, FB.NoInterceptor> seq = stack.Build(payload);
        seq.MoveNext(buf, out int written);
        byte[] frame = new byte[written];
        buf.AsSpan(0, written).CopyTo(frame);
        return frame;
    }

    #endregion

    #region Header size

    /// <summary>A SOME/IP layer reports the fixed 16-byte header size.</summary>
    [Test]
    public async Task SomeIpLayerHeaderSizeIs16()
    {
        SomeIpLayer someIp = new(serviceId: 0x1234, methodId: 0x0001);
        await Assert.That(someIp.HeaderSize).IsEqualTo(WireSizes.SomeIp); // 16
    }

    /// <summary>A SOME/IP-TP layer reports 20 bytes: the 16-byte header plus the 4-byte TP word.</summary>
    [Test]
    public async Task SomeIpTpLayerHeaderSizeIs20()
    {
        SomeIpTpLayer tp = new(serviceId: 0x1234, methodId: 0x0001);
        await Assert.That(tp.HeaderSize).IsEqualTo(20); // 16 + 4
    }

    #endregion

    #region Field layout

    /// <summary>
    /// A manual TP offset (in 16-byte units) and both More Segments values read back from the TP word: offset in
    /// bits 31–4, the flag in bit 0.
    /// </summary>
    /// <param name="offset">Manual offset, up to the 28-bit maximum 0x0FFFFFFF.</param>
    [Test]
    [Arguments(0u)]
    [Arguments(1u)]
    [Arguments(0x0FFF_FFFFu)]
    public async Task SomeIpTpManualOffsetsRoundTripWithBothFlagValues(uint offset)
    {
        foreach (bool more in new[] { false, true })
        {
            SomeIpTpLayer layer = new(1, 2, tpOffsetIn16Bytes: offset, moreSegments: more);
            byte[] header = new byte[layer.HeaderSize];
            layer.WriteHeader(header);
            uint word = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(WireSizes.SomeIp));
            await Assert.That(word >> 4).IsEqualTo(offset);
            await Assert.That((word & 1) != 0).IsEqualTo(more);
        }
    }

    /// <summary>A manual offset of 0x10000000, one above the 28-bit field, throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task SomeIpTpRejectsAnUnrepresentableManualOffset()
    {
        await Assert.That(() => new SomeIpTpLayer(1, 2, tpOffsetIn16Bytes: 0x1000_0000))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Service ID 0xABCD is written big-endian into bytes 0–1 of the SOME/IP header.</summary>
    [Test]
    public async Task SomeIpLayerServiceIdWrittenAtOffset0()
    {
        SomeIpLayer someIp = new(serviceId: 0xABCD, methodId: 0x0001);
        byte[] frame = _BuildFrame(in someIp, [1, 2, 3, 4]);

        ushort serviceId = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(_SomeIpOffsetInFrame, 2));
        await Assert.That(serviceId).IsEqualTo((ushort)0xABCD);
    }

    /// <summary>Method ID 0x8001 is written big-endian into bytes 2–3 of the SOME/IP header.</summary>
    [Test]
    public async Task SomeIpLayerMethodIdWrittenAtOffset2()
    {
        SomeIpLayer someIp = new(serviceId: 0x0001, methodId: 0x8001);
        byte[] frame = _BuildFrame(in someIp, [1, 2, 3, 4]);

        ushort methodId = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(_SomeIpOffsetInFrame + 2, 2));
        await Assert.That(methodId).IsEqualTo((ushort)0x8001);
    }

    /// <summary>Message type <see cref="SomeIpMessageType.Response"/> is written into byte 14 of the SOME/IP
    /// header.</summary>
    [Test]
    public async Task SomeIpLayerMessageTypeWrittenAtOffset14()
    {
        SomeIpLayer someIp = new(serviceId: 0x1234, methodId: 0x0001,
            messageType: SomeIpMessageType.Response);
        byte[] frame = _BuildFrame(in someIp, [1, 2, 3, 4]);

        byte msgType = frame[_SomeIpOffsetInFrame + 14];
        await Assert.That(msgType).IsEqualTo(SomeIpMessageType.Response);
    }

    #endregion

    #region Length fixup

    /// <summary>Without payload the Length field (bytes 4–7) is 8: the header bytes after the Length field.</summary>
    [Test]
    public async Task SomeIpLayerLengthIsCorrectNoPayload()
    {
        // Length = headerSize - 8 = 16 - 8 = 8 (no payload).
        SomeIpLayer someIp = new(serviceId: 0x1234, methodId: 0x0001);
        byte[] frame = _BuildFrame(in someIp, ReadOnlySpan<byte>.Empty);

        uint length = BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(_SomeIpOffsetInFrame + 4, 4));
        await Assert.That(length).IsEqualTo(8u);
    }

    /// <summary>With a 100-byte payload the Length field is 108 (8 header bytes after the field plus the
    /// payload).</summary>
    [Test]
    public async Task SomeIpLayerLengthIsCorrectWithPayload()
    {
        SomeIpLayer someIp = new(serviceId: 0x1234, methodId: 0x0001);
        byte[] payload = new byte[100];
        byte[] frame = _BuildFrame(in someIp, payload);

        uint length = BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(_SomeIpOffsetInFrame + 4, 4));
        // Length = 16 - 8 + 100 = 108.
        await Assert.That(length).IsEqualTo(108u);
    }

    #endregion
}
