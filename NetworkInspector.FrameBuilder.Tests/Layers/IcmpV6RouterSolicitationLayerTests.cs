// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

using RouterSolicitationStack = FB.StatelessStack<
    FB.IcmpV6RouterSolicitationLayer, FB.StatelessStack<FB.IPv6Layer, FB.StatelessStack<FB.EthernetLayer,
        FB.StackEnd>>>;

/// <summary>
/// Proves <see cref="IcmpV6RouterSolicitationLayer"/> (RFC 4861 §4.1) in a stack: the hand-summed checksum of a bare
/// solicitation, a verifying checksum with a Source Link-Layer Address option, a pinned checksum under IPv6, and the
/// composition under Ethernet and IPv6 (Next Header 58, Payload Length).
/// </summary>
/// <remarks>
/// The <c>new()</c> and <c>default</c> header bytes are proven by
/// <see cref="DefaultConstructionTests.IcmpV6RouterSolicitationNewAndDefaultEmitType133"/>, the refusal without an IPv6
/// pseudo-header and the pinned checksum without one by <see cref="Stacks.PostFixStatusTests"/>. The layer has no
/// parameter guard.
/// </remarks>
internal sealed class IcmpV6RouterSolicitationLayerTests
{
    #region Fixtures

    /// <summary>All-routers multicast MAC 33:33:00:00:00:02.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x33, 0x33, 0x00, 0x00, 0x00, 0x02]);

    /// <summary>Source MAC of the soliciting host.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Link-local source address fe80::1.</summary>
    private static readonly IPv6Address _SrcIp = IPv6Address.FromBytes([0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 1]);

    /// <summary>All-routers destination address ff02::2.</summary>
    private static readonly IPv6Address _DstIp = IPv6Address.FromBytes([0xFF, 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 2]);

    /// <summary>Offset of the ICMPv6 header in an Ethernet / IPv6 frame.</summary>
    private const int _IcmpOffset = WireSizes.Ethernet + WireSizes.IPv6;

    /// <summary>Source Link-Layer Address option (type 1, length 1 unit of 8 bytes) carrying
    /// <see cref="_SrcMac"/>.</summary>
    private static readonly byte[] _SourceLinkLayerOption = [0x01, 0x01, 0x00, 0x11, 0x22, 0x33, 0x44, 0x55];

    /// <summary>Emits the single frame of <paramref name="layer"/> over Ethernet / IPv6 (fe80::1 to ff02::2).</summary>
    /// <param name="layer">Layer under test.</param>
    /// <param name="options">Options after the 8-byte header.</param>
    /// <returns>The frame bytes and the build status.</returns>
    private static (byte[] Frame, BuildStatus Status) _Emit(IcmpV6RouterSolicitationLayer layer, byte[] options)
    {
        CreatedStack<RouterSolicitationStack, NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(
            _DstMac, _SrcMac))
            .Then(new IPv6Layer(_SrcIp, _DstIp, hopLimit: 255))
            .Then(layer)
            .CreateWithFixedValues();
        byte[] frame = new byte[stack.HeaderSize + options.Length];
        (_, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, options, frame);
        return (frame.AsSpan(0, written).ToArray(), status);
    }

    #endregion

    #region Header and checksum

    /// <summary>The header is 8 bytes and the layer publishes IP protocol 58.</summary>
    [Test]
    public async Task HeaderIsEightBytesAndProtocolIsIcmpV6()
    {
        IcmpV6RouterSolicitationLayer layer = new();

        await Assert.That(layer.HeaderSize).IsEqualTo(IcmpV6RouterSolicitationLayer.HeaderBytes);
        await Assert.That(layer.HeaderSize).IsEqualTo(8);
        await Assert.That(layer.IpProtocol).IsEqualTo((byte)58);
        await Assert.That(layer.ProtocolType).IsEqualTo((ushort)58);
    }

    /// <summary>A bare solicitation from fe80::1 to ff02::2 carries the hand-summed checksum 0x7D36.</summary>
    [Test]
    public async Task BareSolicitationCarriesHandSummedChecksum()
    {
        (byte[] frame, BuildStatus status) = _Emit(new(), []);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset))).IsEqualTo("85007D3600000000");
    }

    /// <summary>With a Source Link-Layer Address option the checksum covers the option and verifies to 0.</summary>
    [Test]
    public async Task ChecksumCoversOptionsAndVerifies()
    {
        (byte[] frame, BuildStatus status) = _Emit(new(), _SourceLinkLayerOption);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset + 8))).IsEqualTo(Convert.ToHexString(
            _SourceLinkLayerOption));
        await Assert.That(FrameTestHelpers.VerifyIPv6UpperLayerChecksum(frame, WireSizes.Ethernet, 58, _IcmpOffset))
            .IsEqualTo((ushort)0);
    }

    /// <summary>A pinned checksum is written verbatim under IPv6 instead of the computed value.</summary>
    [Test]
    public async Task PinnedChecksumIsWrittenVerbatimUnderIPv6()
    {
        (byte[] frame, BuildStatus status) = _Emit(new IcmpV6RouterSolicitationLayer(Auto.Explicit((ushort)0x1234)),
            []);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset))).IsEqualTo("8500123400000000");
    }

    #endregion

    #region Composition

    /// <summary>
    /// Under Ethernet and IPv6 the frame carries Next Header 58, the configured hop limit 255 and a Payload Length of
    /// the
    /// 8-byte header plus the options.
    /// </summary>
    [Test]
    public async Task ComposesUnderIPv6WithNextHeader58AndPayloadLength()
    {
        (byte[] frame, BuildStatus status) = _Emit(new(), _SourceLinkLayerOption);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(frame.Length).IsEqualTo(_IcmpOffset + 8 + _SourceLinkLayerOption.Length);
        await Assert.That(frame[WireSizes.Ethernet + 6]).IsEqualTo((byte)58);
        await Assert.That(frame[WireSizes.Ethernet + 7]).IsEqualTo((byte)255);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(WireSizes.Ethernet + 4, 2)))
            .IsEqualTo((ushort)(8 + _SourceLinkLayerOption.Length));
    }

    #endregion
}
