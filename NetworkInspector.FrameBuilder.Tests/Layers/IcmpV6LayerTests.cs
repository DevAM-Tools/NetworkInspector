// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

using IcmpV6Stack = FB.StatelessStack<FB.IcmpV6Layer, FB.StatelessStack<FB.IPv6Layer,
    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>;

/// <summary>
/// Proves the generic <see cref="IcmpV6Layer"/> on the wire: the zero-initialized and typical 4-byte header, the
/// RFC 4443 §2.3 checksum over the IPv6 pseudo-header and the message (one hand-summed value and the verification sum
/// for an odd body), a pinned checksum, and the composition under Ethernet and IPv6 (Next Header 58, Payload Length).
/// </summary>
/// <remarks>
/// The layer has no parameter guard: every type and code is a valid header. The refusal without an IPv6
/// pseudo-header is proven by
/// <see cref="Stacks.PostFixStatusTests.IcmpV6WithoutIPv6PseudoHeaderReportsInvalidLayerState"/>.
/// </remarks>
internal sealed class IcmpV6LayerTests
{
    #region Fixtures

    /// <summary>Destination MAC of the carrier frames.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x33, 0x33, 0x00, 0x00, 0x00, 0x01]);

    /// <summary>Source MAC of the carrier frames.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Link-local source address fe80::1.</summary>
    private static readonly IPv6Address _SrcIp = IPv6Address.FromBytes([0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 1]);

    /// <summary>All-nodes destination address ff02::1.</summary>
    private static readonly IPv6Address _DstIp = IPv6Address.FromBytes([0xFF, 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 1]);

    /// <summary>Offset of the ICMPv6 header in an Ethernet / IPv6 frame.</summary>
    private const int _IcmpOffset = WireSizes.Ethernet + WireSizes.IPv6;

    /// <summary>Writes the header of <paramref name="layer"/> into a buffer of its header size.</summary>
    /// <param name="layer">Layer to write.</param>
    /// <returns>The 4 header bytes; the checksum bytes stay 0 until the stack patches them.</returns>
    private static byte[] _Header(IcmpV6Layer layer)
    {
        byte[] buffer = new byte[layer.HeaderSize];
        layer.WriteHeader(buffer);
        return buffer;
    }

    /// <summary>Emits the single frame of <paramref name="icmp"/> over Ethernet / IPv6 (fe80::1 to ff02::1).</summary>
    /// <param name="icmp">ICMPv6 layer under test.</param>
    /// <param name="body">Type-specific body after the 4-byte header.</param>
    /// <returns>The frame bytes and the build status.</returns>
    private static (byte[] Frame, BuildStatus Status) _Emit(IcmpV6Layer icmp, byte[] body)
    {
        CreatedStack<IcmpV6Stack, NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(_DstMac,
            _SrcMac))
            .Then(new IPv6Layer(_SrcIp, _DstIp))
            .Then(icmp)
            .CreateWithFixedValues();
        byte[] frame = new byte[stack.HeaderSize + body.Length];
        (_, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, body, frame);
        return (frame.AsSpan(0, written).ToArray(), status);
    }

    #endregion

    #region Header bytes

    /// <summary><c>default(IcmpV6Layer)</c> writes an all-zero 4-byte header.</summary>
    [Test]
    public async Task DefaultWritesAllZeroHeader()
    {
        IcmpV6Layer layer = default;

        byte[] header = _Header(layer);

        await Assert.That(layer.HeaderSize).IsEqualTo(4);
        await Assert.That(Convert.ToHexString(header)).IsEqualTo("00000000");
    }

    /// <summary>
    /// A typical construction writes its type and code, and an omitted code is 0; the checksum bytes stay 0 until the
    /// stack patches them.
    /// </summary>
    /// <param name="type">ICMPv6 type.</param>
    /// <param name="code">ICMPv6 code.</param>
    /// <param name="expectedHex">Expected header bytes.</param>
    [Test]
    [Arguments((byte)1, (byte)4, "01040000")]
    [Arguments((byte)3, (byte)1, "03010000")]
    [Arguments((byte)255, (byte)255, "FFFF0000")]
    public async Task TypicalConstructionWritesTypeAndCode(byte type, byte code, string expectedHex)
    {
        byte[] header = _Header(new IcmpV6Layer(type, code));

        await Assert.That(Convert.ToHexString(header)).IsEqualTo(expectedHex);
        await Assert.That(Convert.ToHexString(_Header(new IcmpV6Layer(type)))).IsEqualTo(Invariant($"{type:X2}000000"));
    }

    /// <summary>The layer publishes IP protocol 58 (ICMPv6) for its carrier.</summary>
    [Test]
    public async Task ProtocolNumbersAreIcmpV6()
    {
        IcmpV6Layer layer = new(type: 128);

        await Assert.That(layer.IpProtocol).IsEqualTo((byte)58);
        await Assert.That(layer.ProtocolType).IsEqualTo((ushort)58);
    }

    #endregion

    #region Checksum

    /// <summary>
    /// An Echo Request (type 128) with identifier 1 and sequence 1 from fe80::1 to ff02::1 carries the hand-summed
    /// pseudo-header checksum 0x8235.
    /// </summary>
    [Test]
    public async Task StackWritesPseudoHeaderChecksumOfEchoRequest()
    {
        (byte[] frame, BuildStatus status) = _Emit(new IcmpV6Layer(type: 128), [0x00, 0x01, 0x00, 0x01]);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset))).IsEqualTo("8000823500010001");
    }

    /// <summary>
    /// For an odd-length body (Destination Unreachable with 4 unused bytes and 5 bytes of the invoking packet) the
    /// checksum verifies to 0 over the pseudo-header and the zero-padded message.
    /// </summary>
    [Test]
    public async Task StackChecksumVerifiesForOddLengthBody()
    {
        byte[] body = [0x00, 0x00, 0x00, 0x00, 0x60, 0x00, 0x00, 0x00, 0x11];

        (byte[] frame, BuildStatus status) = _Emit(new IcmpV6Layer(type: 1, code: 4), body);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(_IcmpOffset + 2, 2))).IsNotEqualTo(
            (ushort)0);
        await Assert.That(FrameTestHelpers.VerifyIPv6UpperLayerChecksum(frame, WireSizes.Ethernet, 58, _IcmpOffset))
            .IsEqualTo((ushort)0);
    }

    /// <summary>A pinned checksum is written verbatim under IPv6 instead of the computed value.</summary>
    [Test]
    public async Task PinnedChecksumIsWrittenVerbatim()
    {
        IcmpV6Layer layer = new(type: 128, checksum: Auto.Explicit((ushort)0xBEEF));

        (byte[] frame, BuildStatus status) = _Emit(layer, [0x00, 0x01, 0x00, 0x01]);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset))).IsEqualTo("8000BEEF00010001");
    }

    #endregion

    #region Composition

    /// <summary>
    /// Under Ethernet and IPv6 the frame carries EtherType 0x86DD, Next Header 58 and a Payload Length of the 4-byte
    /// header plus the body.
    /// </summary>
    [Test]
    public async Task ComposesUnderIPv6WithNextHeader58AndPayloadLength()
    {
        byte[] body = [0x00, 0x01, 0x00, 0x01, 0xAB];

        (byte[] frame, BuildStatus status) = _Emit(new IcmpV6Layer(type: 128), body);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(frame.Length).IsEqualTo(_IcmpOffset + 4 + body.Length);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(12, 2))).IsEqualTo((ushort)0x86DD);
        await Assert.That(frame[WireSizes.Ethernet + 6]).IsEqualTo((byte)58);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(WireSizes.Ethernet + 4, 2)))
            .IsEqualTo((ushort)(4 + body.Length));
    }

    #endregion
}
