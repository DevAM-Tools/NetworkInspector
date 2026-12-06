// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

using RouterAdvertisementStack = FB.StatelessStack<
    FB.IcmpV6RouterAdvertisementLayer, FB.StatelessStack<FB.IPv6Layer, FB.StatelessStack<FB.EthernetLayer,
        FB.StackEnd>>>;

/// <summary>
/// Proves <see cref="IcmpV6RouterAdvertisementLayer"/> (RFC 4861 §4.2) on the wire: a fully specified advertisement,
/// each of the M and O flags alone, the extreme field values, a verifying checksum with a prefix option, a pinned
/// checksum, the composition under Ethernet and IPv6, and the refusal without an IPv6 pseudo-header.
/// </summary>
/// <remarks>
/// The <c>new()</c> and <c>default</c> header bytes are proven by
/// <see cref="DefaultConstructionTests.IcmpV6RouterAdvertisementNewEmitsRfcDefaults"/> and
/// <see cref="DefaultConstructionTests.IcmpV6RouterAdvertisementDefaultKeepsTypeAndZeroFields"/>. The layer has no
/// parameter guard: every field value is valid on the wire.
/// </remarks>
internal sealed class IcmpV6RouterAdvertisementLayerTests
{
    #region Fixtures

    /// <summary>All-nodes multicast MAC 33:33:00:00:00:01.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x33, 0x33, 0x00, 0x00, 0x00, 0x01]);

    /// <summary>Source MAC of the router.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Link-local router address fe80::1.</summary>
    private static readonly IPv6Address _SrcIp = IPv6Address.FromBytes([0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 1]);

    /// <summary>All-nodes destination address ff02::1.</summary>
    private static readonly IPv6Address _DstIp = IPv6Address.FromBytes([0xFF, 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 1]);

    /// <summary>Offset of the ICMPv6 header in an Ethernet / IPv6 frame.</summary>
    private const int _IcmpOffset = WireSizes.Ethernet + WireSizes.IPv6;

    /// <summary>Prefix Information option (type 3, length 4 units) for 2001:db8::/64, on-link and autonomous.</summary>
    private static readonly byte[] _PrefixOption =
    [
        0x03, 0x04, 0x40, 0xC0, 0x00, 0x27, 0x8D, 0x00, 0x00, 0x09, 0x3A, 0x80, 0x00, 0x00, 0x00, 0x00,
        0x20, 0x01, 0x0D, 0xB8, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
    ];

    /// <summary>Writes the header of <paramref name="layer"/> into a buffer of its header size.</summary>
    /// <param name="layer">Layer to write.</param>
    /// <returns>The 16 header bytes; the checksum bytes stay 0 until the stack patches them.</returns>
    private static byte[] _Header(IcmpV6RouterAdvertisementLayer layer)
    {
        byte[] buffer = new byte[layer.HeaderSize];
        layer.WriteHeader(buffer);
        return buffer;
    }

    /// <summary>Emits the single frame of <paramref name="layer"/> over Ethernet / IPv6 (fe80::1 to ff02::1).</summary>
    /// <param name="layer">Layer under test.</param>
    /// <param name="options">Options after the 16-byte header.</param>
    /// <returns>The frame bytes and the build status.</returns>
    private static (byte[] Frame, BuildStatus Status) _Emit(IcmpV6RouterAdvertisementLayer layer, byte[] options)
    {
        CreatedStack<RouterAdvertisementStack, NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(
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
    /// A fully specified advertisement writes type 134, Cur Hop Limit 255, the M and O flags (0xC0), Router Lifetime
    /// 9000 s, Reachable Time 30000 ms and Retrans Timer 1000 ms, all big-endian.
    /// </summary>
    [Test]
    public async Task TypicalConstructionWritesEveryField()
    {
        IcmpV6RouterAdvertisementLayer layer = new(
            curHopLimit: 255, managed: true, other: true, routerLifetimeSec: 9000, reachableTimeMs: 30000,
                retransTimerMs: 1000);

        byte[] header = _Header(layer);

        await Assert.That(layer.HeaderSize).IsEqualTo(16);
        await Assert.That(Convert.ToHexString(header)).IsEqualTo("86000000" + "FFC02328" + "00007530" + "000003E8");
    }

    /// <summary>Each of the M and O flags sets only its own bit of byte 5.</summary>
    /// <param name="managed">M-bit.</param>
    /// <param name="other">O-bit.</param>
    /// <param name="expectedFlags">Expected byte 5.</param>
    [Test]
    [Arguments(false, false, (byte)0x00)]
    [Arguments(true, false, (byte)0x80)]
    [Arguments(false, true, (byte)0x40)]
    public async Task EachFlagSetsOnlyItsBit(bool managed, bool other, byte expectedFlags)
    {
        byte[] header = _Header(new IcmpV6RouterAdvertisementLayer(curHopLimit: 64, managed: managed, other: other));

        await Assert.That(header[5]).IsEqualTo(expectedFlags);
    }

    /// <summary>
    /// The extreme field values pass through unchanged: Cur Hop Limit 0, Router Lifetime 0 (not a default router) and
    /// 65535, and the largest Reachable Time and Retrans Timer.
    /// </summary>
    [Test]
    public async Task ExtremeFieldValuesPassThrough()
    {
        byte[] lowest = _Header(new IcmpV6RouterAdvertisementLayer(curHopLimit: 0, routerLifetimeSec: 0));
        byte[] highest = _Header(new IcmpV6RouterAdvertisementLayer(
            curHopLimit: 255, routerLifetimeSec: ushort.MaxValue, reachableTimeMs: uint.MaxValue, retransTimerMs: uint
                .MaxValue));

        await Assert.That(Convert.ToHexString(lowest)).IsEqualTo("86000000" + "00000000" + "00000000" + "00000000");
        await Assert.That(Convert.ToHexString(highest)).IsEqualTo("86000000" + "FF00FFFF" + "FFFFFFFF" + "FFFFFFFF");
    }

    #endregion

    #region Checksum and composition

    /// <summary>
    /// With a Prefix Information option the checksum covers header and option and verifies to 0 over the IPv6
    /// pseudo-header, and the frame carries Next Header 58 and a Payload Length of header plus option.
    /// </summary>
    [Test]
    public async Task ComposesUnderIPv6WithVerifyingChecksum()
    {
        (byte[] frame, BuildStatus status) = _Emit(new(), _PrefixOption);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(frame.Length).IsEqualTo(_IcmpOffset + 16 + _PrefixOption.Length);
        await Assert.That(frame[WireSizes.Ethernet + 6]).IsEqualTo((byte)58);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(WireSizes.Ethernet + 4, 2)))
            .IsEqualTo((ushort)(16 + _PrefixOption.Length));
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset + 4, 4))).IsEqualTo("40000708");
        await Assert.That(FrameTestHelpers.VerifyIPv6UpperLayerChecksum(frame, WireSizes.Ethernet, 58, _IcmpOffset))
            .IsEqualTo((ushort)0);
    }

    /// <summary>A pinned checksum is written verbatim under IPv6 instead of the computed value.</summary>
    [Test]
    public async Task PinnedChecksumIsWrittenVerbatim()
    {
        IcmpV6RouterAdvertisementLayer layer = new(curHopLimit: 64, checksum: Auto.Explicit((ushort)0xBEEF));

        (byte[] frame, BuildStatus status) = _Emit(layer, []);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset, 4))).IsEqualTo("8600BEEF");
    }

    /// <summary>
    /// Over an IPv6 extension header placed on IPv4 no IPv6 pseudo-header exists: the build reports
    /// <see cref="BuildStatus.InvalidLayerState"/> and writes no frame instead of a checksum over IPv4 addresses.
    /// </summary>
    [Test]
    public async Task WithoutIPv6PseudoHeaderBuildReportsInvalidLayerState()
    {
        IPv6HopByHopLayer hopByHop = new();
        IcmpV6RouterAdvertisementLayer advertisement = new();
        CreatedStack<
            StatelessStack<IcmpV6RouterAdvertisementLayer,
                StatelessStack<IPv6HopByHopLayer, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                .Then(new IPv4Layer(IPv4Address.FromBytes([10, 0, 0, 1]), IPv4Address.FromBytes([10, 0, 0, 2])))
                .Then(hopByHop)
                .Then(advertisement)
                .CreateWithFixedValues();
        byte[] frame = new byte[stack.HeaderSize];

        (bool emitted, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, [], frame);

        await Assert.That(emitted).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    #endregion
}
