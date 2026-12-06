// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

using IcmpV4Stack = FB.StatelessStack<FB.IcmpV4Layer, FB.StatelessStack<FB.IPv4Layer,
    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>;

/// <summary>
/// Proves the generic <see cref="IcmpV4Layer"/> on the wire: the zero-initialized and a typical header, the RFC 792
/// one's-complement checksum over header, data word and payload (even and odd payload lengths), a pinned checksum, and
/// the composition under Ethernet and IPv4 (Protocol 1, Total Length).
/// </summary>
/// <remarks>
/// The layer has no parameter guard: every type, code and data word is a valid header, so no rejection case exists.
/// The expected checksums are summed by hand from the listed words, independent of the library.
/// </remarks>
internal sealed class IcmpV4LayerTests
{
    #region Fixtures

    /// <summary>Destination MAC of the carrier frames.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Source MAC of the carrier frames.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Source address 10.0.0.1.</summary>
    private static readonly IPv4Address _SrcIp = IPv4Address.FromBytes([10, 0, 0, 1]);

    /// <summary>Destination address 10.0.0.2.</summary>
    private static readonly IPv4Address _DstIp = IPv4Address.FromBytes([10, 0, 0, 2]);

    /// <summary>Offset of the ICMP header in an Ethernet / IPv4 frame.</summary>
    private const int _IcmpOffset = WireSizes.Ethernet + WireSizes.IPv4;

    /// <summary>Writes the header of <paramref name="layer"/> into a buffer of its header size.</summary>
    /// <param name="layer">Layer to write.</param>
    /// <returns>The 8 header bytes; the checksum bytes stay 0 until the stack patches them.</returns>
    private static byte[] _Header(IcmpV4Layer layer)
    {
        byte[] buffer = new byte[layer.HeaderSize];
        layer.WriteHeader(buffer);
        return buffer;
    }

    /// <summary>Builds the Ethernet / IPv4 / ICMPv4 stack around <paramref name="icmp"/>.</summary>
    /// <param name="icmp">ICMP layer under test.</param>
    /// <returns>The created stack.</returns>
    private static CreatedStack<IcmpV4Stack, NoTrailer, NoInterceptor> _Stack(IcmpV4Layer icmp)
        => FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
            .Then(new IPv4Layer(_SrcIp, _DstIp))
            .Then(icmp)
            .CreateWithFixedValues();

    /// <summary>Emits the single frame of <paramref name="icmp"/> over Ethernet / IPv4.</summary>
    /// <param name="icmp">ICMP layer under test.</param>
    /// <param name="payload">ICMP payload.</param>
    /// <returns>The frame bytes and the build status.</returns>
    private static (byte[] Frame, BuildStatus Status) _Emit(IcmpV4Layer icmp, byte[] payload)
    {
        CreatedStack<IcmpV4Stack, NoTrailer, NoInterceptor> stack = _Stack(icmp);
        byte[] frame = new byte[stack.HeaderSize + payload.Length];
        (_, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, payload, frame);
        return (frame.AsSpan(0, written).ToArray(), status);
    }

    #endregion

    #region Header bytes

    /// <summary><c>default(IcmpV4Layer)</c> writes an all-zero 8-byte header (type 0, code 0, data word 0).</summary>
    [Test]
    public async Task DefaultWritesAllZeroHeader()
    {
        IcmpV4Layer layer = default;

        byte[] header = _Header(layer);

        await Assert.That(layer.HeaderSize).IsEqualTo(8);
        await Assert.That(Convert.ToHexString(header)).IsEqualTo("0000000000000000");
    }

    /// <summary>
    /// Destination Unreachable / Fragmentation Needed (type 3, code 4) with next-hop MTU 1500 writes type, code, two
    /// zero checksum bytes and the data word big-endian.
    /// </summary>
    [Test]
    public async Task TypicalConstructionWritesTypeCodeAndDataWordBigEndian()
    {
        IcmpV4Layer layer = new(type: 3, code: 4, data4: 0x000005DC);

        byte[] header = _Header(layer);

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("03040000000005DC");
    }

    /// <summary>The layer publishes IP protocol 1 (ICMP) for its carrier.</summary>
    [Test]
    public async Task ProtocolNumbersAreIcmp()
    {
        IcmpV4Layer layer = new(type: 8, code: 0);

        await Assert.That(layer.IpProtocol).IsEqualTo((byte)1);
        await Assert.That(layer.ProtocolType).IsEqualTo((ushort)1);
    }

    #endregion

    #region Checksum

    /// <summary>
    /// The stack writes the one's-complement checksum over the ICMP message: header only, an even payload, an odd
    /// payload padded with a zero byte, and a non-zero data word all yield the hand-summed value.
    /// </summary>
    /// <param name="type">ICMP type.</param>
    /// <param name="code">ICMP code.</param>
    /// <param name="data4">Data word.</param>
    /// <param name="payloadHex">ICMP payload as hex; empty for none.</param>
    /// <param name="expectedMessageHex">Expected ICMP message bytes, checksum included.</param>
    [Test]
    [Arguments((byte)3, (byte)1, 0u, "", "0301FCFE00000000")]
    [Arguments((byte)3, (byte)1, 0u, "4500001C", "0301B7E2000000004500001C")]
    [Arguments((byte)3, (byte)1, 0u, "45", "0301B7FE0000000045")]
    [Arguments((byte)5, (byte)1, 0xC0A80101u, "", "05013955C0A80101")]
    public async Task StackWritesOnesComplementChecksumOverMessage(
        byte type, byte code, uint data4, string payloadHex, string expectedMessageHex)
    {
        byte[] payload = Convert.FromHexString(payloadHex);

        (byte[] frame, BuildStatus status) = _Emit(new IcmpV4Layer(type, code, data4), payload);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset))).IsEqualTo(expectedMessageHex);
    }

    /// <summary>A pinned checksum is written verbatim, also the value 0 that is invalid for this message.</summary>
    /// <param name="pinned">Pinned checksum.</param>
    /// <param name="expectedHex">Expected checksum bytes.</param>
    [Test]
    [Arguments((ushort)0x0000, "0000")]
    [Arguments((ushort)0xBEEF, "BEEF")]
    public async Task PinnedChecksumIsWrittenVerbatim(ushort pinned, string expectedHex)
    {
        IcmpV4Layer layer = new(type: 3, code: 1, checksum: Auto.Explicit(pinned));

        (byte[] frame, BuildStatus status) = _Emit(layer, []);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(frame.AsSpan(_IcmpOffset + 2, 2))).IsEqualTo(expectedHex);
    }

    #endregion

    #region Composition

    /// <summary>
    /// Under Ethernet and IPv4 the frame carries EtherType 0x0800, IPv4 Protocol 1 and a Total Length of the IPv4
    /// header, the 8-byte ICMP header and the payload.
    /// </summary>
    [Test]
    public async Task ComposesUnderIPv4WithProtocolOneAndTotalLength()
    {
        byte[] payload = [0x45, 0x00, 0x00, 0x1C];

        (byte[] frame, BuildStatus status) = _Emit(new IcmpV4Layer(type: 11, code: 0), payload);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(frame.Length).IsEqualTo(WireSizes.Ethernet + WireSizes.IPv4 + 8 + payload.Length);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(12, 2))).IsEqualTo((ushort)0x0800);
        await Assert.That(frame[WireSizes.Ethernet + 9]).IsEqualTo((byte)1);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(WireSizes.Ethernet + 2, 2)))
            .IsEqualTo((ushort)(WireSizes.IPv4 + 8 + payload.Length));
        await Assert.That(frame[_IcmpOffset]).IsEqualTo((byte)11);
    }

    #endregion
}
