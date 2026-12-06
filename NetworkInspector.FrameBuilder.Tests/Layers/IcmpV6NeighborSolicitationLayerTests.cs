// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

using NeighborSolicitationStack = FB.StatelessStack<
    FB.IcmpV6NeighborSolicitationLayer, FB.StatelessStack<FB.IPv6Layer, FB.StatelessStack<FB.EthernetLayer,
        FB.StackEnd>>>;

/// <summary>
/// Proves <see cref="IcmpV6NeighborSolicitationLayer"/> (RFC 4861 §4.3) on the wire: the zero-initialized header, a
/// typical solicitation with its target address, a verifying checksum with a Source Link-Layer Address option, a
/// pinned checksum, the composition under Ethernet and IPv6 to a solicited-node multicast address, and the refusal
/// without an IPv6 pseudo-header.
/// </summary>
/// <remarks>The layer has no parameter guard: every IPv6 address is a valid target.</remarks>
internal sealed class IcmpV6NeighborSolicitationLayerTests
{
    #region Fixtures

    /// <summary>Solicited-node multicast MAC 33:33:ff:00:00:01.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x33, 0x33, 0xFF, 0x00, 0x00, 0x01]);

    /// <summary>Source MAC of the soliciting host.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Link-local source address fe80::2.</summary>
    private static readonly IPv6Address _SrcIp = IPv6Address.FromBytes([0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 2]);

    /// <summary>Solicited-node multicast address ff02::1:ff00:1 of the target.</summary>
    private static readonly IPv6Address _DstIp =
        IPv6Address.FromBytes([0xFF, 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01, 0xFF, 0x00, 0x00, 0x01]);

    /// <summary>Target address 2001:db8::1.</summary>
    private static readonly IPv6Address _Target =
        IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1]);

    /// <summary>Offset of the ICMPv6 header in an Ethernet / IPv6 frame.</summary>
    private const int _IcmpOffset = WireSizes.Ethernet + WireSizes.IPv6;

    /// <summary>Source Link-Layer Address option (type 1, length 1 unit of 8 bytes) carrying
    /// <see cref="_SrcMac"/>.</summary>
    private static readonly byte[] _SourceLinkLayerOption = [0x01, 0x01, 0x00, 0x11, 0x22, 0x33, 0x44, 0x55];

    /// <summary>Writes the header of <paramref name="layer"/> into a buffer of its header size.</summary>
    /// <param name="layer">Layer to write.</param>
    /// <returns>The 24 header bytes; the checksum bytes stay 0 until the stack patches them.</returns>
    private static byte[] _Header(IcmpV6NeighborSolicitationLayer layer)
    {
        byte[] buffer = new byte[layer.HeaderSize];
        layer.WriteHeader(buffer);
        return buffer;
    }

    /// <summary>Emits the single frame of <paramref name="layer"/> over Ethernet / IPv6 to the solicited-node
    /// address.</summary>
    /// <param name="layer">Layer under test.</param>
    /// <param name="options">Options after the 24-byte header.</param>
    /// <returns>The frame bytes and the build status.</returns>
    private static (byte[] Frame, BuildStatus Status) _Emit(IcmpV6NeighborSolicitationLayer layer, byte[] options)
    {
        CreatedStack<NeighborSolicitationStack, NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(
            _DstMac, _SrcMac))
            .Then(new IPv6Layer(_SrcIp, _DstIp, hopLimit: 255))
            .Then(layer)
            .CreateWithFixedValues();
        byte[] frame = new byte[stack.HeaderSize + options.Length];
        (_, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, options, frame);
        return (frame.AsSpan(0, written).ToArray(), status);
    }

    #endregion

    #region Header bytes

    /// <summary><c>default(IcmpV6NeighborSolicitationLayer)</c> keeps type 135 and writes the unspecified target
    /// <c>::</c>.</summary>
    [Test]
    public async Task DefaultKeepsTypeAndUnspecifiedTarget()
    {
        IcmpV6NeighborSolicitationLayer layer = default;

        byte[] header = _Header(layer);

        await Assert.That(layer.HeaderSize).IsEqualTo(IcmpV6NeighborSolicitationLayer.HeaderBytes);
        await Assert.That(layer.HeaderSize).IsEqualTo(24);
        await Assert.That(Convert.ToHexString(header)).IsEqualTo("8700000000000000" + "00000000000000000000000000000000");
    }

    /// <summary>A typical solicitation writes type 135, zero reserved bytes and the target address at bytes 8 to
    /// 23.</summary>
    [Test]
    public async Task TypicalConstructionWritesTargetAddress()
    {
        byte[] header = _Header(new IcmpV6NeighborSolicitationLayer(_Target));

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("8700000000000000" + "20010DB8000000000000000000000001");
    }

    /// <summary>The layer publishes IP protocol 58.</summary>
    [Test]
    public async Task ProtocolNumbersAreIcmpV6()
    {
        IcmpV6NeighborSolicitationLayer layer = new(_Target);

        await Assert.That(layer.IpProtocol).IsEqualTo((byte)58);
        await Assert.That(layer.ProtocolType).IsEqualTo((ushort)58);
    }

    #endregion

    #region Checksum and composition

    /// <summary>
    /// To the solicited-node address with a Source Link-Layer Address option the frame carries Next Header 58, hop
    /// limit
    /// 255, a Payload Length of header plus option, the target, and a checksum that verifies to 0.
    /// </summary>
    [Test]
    public async Task ComposesUnderIPv6WithVerifyingChecksum()
    {
        (byte[] frame, BuildStatus status) = _Emit(new IcmpV6NeighborSolicitationLayer(_Target),
            _SourceLinkLayerOption);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(frame.Length).IsEqualTo(_IcmpOffset + 24 + _SourceLinkLayerOption.Length);
        await Assert.That(frame[WireSizes.Ethernet + 6]).IsEqualTo((byte)58);
        await Assert.That(frame[WireSizes.Ethernet + 7]).IsEqualTo((byte)255);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(WireSizes.Ethernet + 4, 2)))
            .IsEqualTo((ushort)(24 + _SourceLinkLayerOption.Length));
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset + 8, 16))).IsEqualTo("20010DB8000000000000000000000001");
        await Assert.That(FrameTestHelpers.VerifyIPv6UpperLayerChecksum(frame, WireSizes.Ethernet, 58, _IcmpOffset))
            .IsEqualTo((ushort)0);
    }

    /// <summary>A pinned checksum is written verbatim under IPv6 instead of the computed value.</summary>
    [Test]
    public async Task PinnedChecksumIsWrittenVerbatim()
    {
        (byte[] frame, BuildStatus status) = _Emit(new IcmpV6NeighborSolicitationLayer(_Target, Auto.Explicit(
            (ushort)0xBEEF)), []);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset, 4))).IsEqualTo("8700BEEF");
    }

    /// <summary>
    /// Over an IPv6 extension header placed on IPv4 no IPv6 pseudo-header exists: the build reports
    /// <see cref="BuildStatus.InvalidLayerState"/> and writes no frame instead of a checksum over IPv4 addresses.
    /// </summary>
    [Test]
    public async Task WithoutIPv6PseudoHeaderBuildReportsInvalidLayerState()
    {
        IPv6HopByHopLayer hopByHop = new();
        CreatedStack<
            StatelessStack<IcmpV6NeighborSolicitationLayer,
                StatelessStack<IPv6HopByHopLayer, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                .Then(new IPv4Layer(IPv4Address.FromBytes([10, 0, 0, 1]), IPv4Address.FromBytes([10, 0, 0, 2])))
                .Then(hopByHop)
                .Then(new IcmpV6NeighborSolicitationLayer(_Target))
                .CreateWithFixedValues();
        byte[] frame = new byte[stack.HeaderSize];

        (bool emitted, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, [], frame);

        await Assert.That(emitted).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    #endregion
}
