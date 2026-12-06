// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

using NeighborAdvertisementStack = FB.StatelessStack<
    FB.IcmpV6NeighborAdvertisementLayer, FB.StatelessStack<FB.IPv6Layer, FB.StatelessStack<FB.EthernetLayer,
        FB.StackEnd>>>;

/// <summary>
/// Proves <see cref="IcmpV6NeighborAdvertisementLayer"/> (RFC 4861 §4.4) on the wire: the zero-initialized header,
/// the documented flag defaults (Solicited and Override set), each of the R, S and O flags alone and together, a
/// verifying checksum with a Target Link-Layer Address option, a pinned checksum, the composition under Ethernet and
/// IPv6, and the refusal without an IPv6 pseudo-header.
/// </summary>
/// <remarks>The layer has no parameter guard: every IPv6 address and flag combination is valid on the wire.</remarks>
internal sealed class IcmpV6NeighborAdvertisementLayerTests
{
    #region Fixtures

    /// <summary>MAC of the soliciting host.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>MAC of the advertising node.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0xAA, 0xBB, 0xCC, 0xDD, 0xEE]);

    /// <summary>Global source address 2001:db8::1 of the advertising node.</summary>
    private static readonly IPv6Address _SrcIp = IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 1]);

    /// <summary>Link-local destination address fe80::2 of the soliciting host.</summary>
    private static readonly IPv6Address _DstIp = IPv6Address.FromBytes([0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 2]);

    /// <summary>Offset of the ICMPv6 header in an Ethernet / IPv6 frame.</summary>
    private const int _IcmpOffset = WireSizes.Ethernet + WireSizes.IPv6;

    /// <summary>Target Link-Layer Address option (type 2, length 1 unit of 8 bytes) carrying
    /// <see cref="_SrcMac"/>.</summary>
    private static readonly byte[] _TargetLinkLayerOption = [0x02, 0x01, 0x00, 0xAA, 0xBB, 0xCC, 0xDD, 0xEE];

    /// <summary>Writes the header of <paramref name="layer"/> into a buffer of its header size.</summary>
    /// <param name="layer">Layer to write.</param>
    /// <returns>The 24 header bytes; the checksum bytes stay 0 until the stack patches them.</returns>
    private static byte[] _Header(IcmpV6NeighborAdvertisementLayer layer)
    {
        byte[] buffer = new byte[layer.HeaderSize];
        layer.WriteHeader(buffer);
        return buffer;
    }

    /// <summary>Emits the single frame of <paramref name="layer"/> over Ethernet / IPv6 (2001:db8::1 to
    /// fe80::2).</summary>
    /// <param name="layer">Layer under test.</param>
    /// <param name="options">Options after the 24-byte header.</param>
    /// <returns>The frame bytes and the build status.</returns>
    private static (byte[] Frame, BuildStatus Status) _Emit(IcmpV6NeighborAdvertisementLayer layer, byte[] options)
    {
        CreatedStack<NeighborAdvertisementStack, NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(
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

    /// <summary>
    /// <c>default(IcmpV6NeighborAdvertisementLayer)</c> keeps type 136 with no flag set and the unspecified target
    /// <c>::</c>; the flag defaults of the constructor do not apply to zero-initialization.
    /// </summary>
    [Test]
    public async Task DefaultKeepsTypeWithoutFlagsAndUnspecifiedTarget()
    {
        IcmpV6NeighborAdvertisementLayer layer = default;

        byte[] header = _Header(layer);

        await Assert.That(layer.HeaderSize).IsEqualTo(IcmpV6NeighborAdvertisementLayer.HeaderBytes);
        await Assert.That(layer.HeaderSize).IsEqualTo(24);
        await Assert.That(Convert.ToHexString(header)).IsEqualTo("8800000000000000" + "00000000000000000000000000000000");
    }

    /// <summary>
    /// A solicited reply with omitted flags sets Solicited and Override (0x60000000) and writes the target address at
    /// bytes 8 to 23.
    /// </summary>
    [Test]
    public async Task TypicalConstructionSetsSolicitedAndOverrideByDefault()
    {
        byte[] header = _Header(new IcmpV6NeighborAdvertisementLayer(_SrcIp));

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("8800000060000000" + "20010DB8000000000000000000000001");
    }

    /// <summary>Each of the R, S and O flags sets only its own bit of the flag word; all three set
    /// 0xE0000000.</summary>
    /// <param name="router">R-bit.</param>
    /// <param name="solicited">S-bit.</param>
    /// <param name="overrideFlag">O-bit.</param>
    /// <param name="expectedFlagsHex">Expected bytes 4 to 7.</param>
    [Test]
    [Arguments(false, false, false, "00000000")]
    [Arguments(true, false, false, "80000000")]
    [Arguments(false, true, false, "40000000")]
    [Arguments(false, false, true, "20000000")]
    [Arguments(true, true, true, "E0000000")]
    public async Task EachFlagSetsOnlyItsBit(bool router, bool solicited, bool overrideFlag, string expectedFlagsHex)
    {
        byte[] header = _Header(new IcmpV6NeighborAdvertisementLayer(_SrcIp, router, solicited, overrideFlag));

        await Assert.That(Convert.ToHexString(header.AsSpan(4, 4))).IsEqualTo(expectedFlagsHex);
    }

    /// <summary>The layer publishes IP protocol 58.</summary>
    [Test]
    public async Task ProtocolNumbersAreIcmpV6()
    {
        IcmpV6NeighborAdvertisementLayer layer = new(_SrcIp);

        await Assert.That(layer.IpProtocol).IsEqualTo((byte)58);
        await Assert.That(layer.ProtocolType).IsEqualTo((ushort)58);
    }

    #endregion

    #region Checksum and composition

    /// <summary>
    /// With a Target Link-Layer Address option the frame carries Next Header 58, hop limit 255, a Payload Length of
    /// header plus option, and a checksum that verifies to 0 over the IPv6 pseudo-header.
    /// </summary>
    [Test]
    public async Task ComposesUnderIPv6WithVerifyingChecksum()
    {
        (byte[] frame, BuildStatus status) = _Emit(new IcmpV6NeighborAdvertisementLayer(_SrcIp, router: true),
            _TargetLinkLayerOption);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(frame.Length).IsEqualTo(_IcmpOffset + 24 + _TargetLinkLayerOption.Length);
        await Assert.That(frame[WireSizes.Ethernet + 6]).IsEqualTo((byte)58);
        await Assert.That(frame[WireSizes.Ethernet + 7]).IsEqualTo((byte)255);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(WireSizes.Ethernet + 4, 2)))
            .IsEqualTo((ushort)(24 + _TargetLinkLayerOption.Length));
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset + 4, 4))).IsEqualTo("E0000000");
        await Assert.That(FrameTestHelpers.VerifyIPv6UpperLayerChecksum(frame, WireSizes.Ethernet, 58, _IcmpOffset))
            .IsEqualTo((ushort)0);
    }

    /// <summary>A pinned checksum is written verbatim under IPv6 instead of the computed value.</summary>
    [Test]
    public async Task PinnedChecksumIsWrittenVerbatim()
    {
        (byte[] frame, BuildStatus status) = _Emit(new IcmpV6NeighborAdvertisementLayer(_SrcIp, checksum: Auto.Explicit(
            (ushort)0xBEEF)), []);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset, 4))).IsEqualTo("8800BEEF");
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
            StatelessStack<IcmpV6NeighborAdvertisementLayer,
                StatelessStack<IPv6HopByHopLayer, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                .Then(new IPv4Layer(IPv4Address.FromBytes([10, 0, 0, 1]), IPv4Address.FromBytes([10, 0, 0, 2])))
                .Then(hopByHop)
                .Then(new IcmpV6NeighborAdvertisementLayer(_SrcIp))
                .CreateWithFixedValues();
        byte[] frame = new byte[stack.HeaderSize];

        (bool emitted, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, [], frame);

        await Assert.That(emitted).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    #endregion
}
