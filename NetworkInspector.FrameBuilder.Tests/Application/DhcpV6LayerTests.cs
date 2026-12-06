// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

using DhcpV6Stack = FB.StatelessStack<
    FB.DhcpV6Layer, FB.StatelessStack<FB.UdpLayer, FB.StatelessStack<FB.IPv6Layer, FB.StatelessStack<FB.EthernetLayer,
        FB.StackEnd>>>>;

/// <summary>
/// Proves the exact wire bytes of <see cref="DhcpV6Layer"/> against the RFC 8415 §8 message layout and the §21.1
/// option encoding: a SOLICIT with Client Identifier, Elapsed Time and Option Request, a zero-length option, the
/// largest transaction id and the first one above 24 bits, the largest option (65535 data bytes), and the
/// composition into Ethernet / IPv6 / UDP 546 to 547 with its length fields and a verifying UDP checksum.
/// </summary>
/// <remarks>
/// The expected messages are written out field by field from the RFC layout. The other rejections (null list, 65536
/// data bytes, length overflow) are proven by <see cref="DhcpLayerValidationTests"/>.
/// </remarks>
internal sealed class DhcpV6LayerTests
{
    #region Fixtures

    /// <summary>All-DHCP-agents multicast MAC 33:33:00:01:00:02.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x33, 0x33, 0x00, 0x01, 0x00, 0x02]);

    /// <summary>Client MAC.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Link-local client address fe80::1.</summary>
    private static readonly IPv6Address _SrcIp = IPv6Address.FromBytes([0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 1]);

    /// <summary>All_DHCP_Relay_Agents_and_Servers address ff02::1:2.</summary>
    private static readonly IPv6Address _DstIp = IPv6Address.FromBytes([0xFF, 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1,
        0, 2]);

    /// <summary>
    /// SOLICIT options: Client Identifier (1) with a DUID-LL of type 3, hardware type 1 and the client MAC; Elapsed
    /// Time (8) of 0; Option Request (6) for DNS servers (23) and domain list (24).
    /// </summary>
    private static readonly DhcpV6Option[] _SolicitOptions =
    [
        new(1, new byte[] { 0x00, 0x03, 0x00, 0x01, 0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF }),
        new(8, new byte[] { 0x00, 0x00 }),
        new(6, new byte[] { 0x00, 0x17, 0x00, 0x18 }),
    ];

    /// <summary>The SOLICIT message of <see cref="_SolicitOptions"/> with transaction id 0xABCDEF, field by
    /// field.</summary>
    private const string _SolicitHex =
        "01ABCDEF" + "0001000A" + "00030001AABBCCDDEEFF" + "00080002" + "0000" + "00060004" + "00170018";

    /// <summary>Writes the message of <paramref name="layer"/>.</summary>
    /// <param name="layer">Layer to write.</param>
    /// <returns>The message bytes.</returns>
    private static byte[] _Message(DhcpV6Layer layer)
    {
        byte[] message = new byte[layer.HeaderSize];
        layer.WriteHeader(message);
        return message;
    }

    #endregion

    #region Messages

    /// <summary>A SOLICIT writes msg-type 1, the 24-bit transaction id and each option as code, length and
    /// data.</summary>
    [Test]
    public async Task SolicitWritesHeaderAndOptions()
    {
        byte[] message = _Message(new DhcpV6Layer(msgType: 1, xid24: 0x00ABCDEF, _SolicitOptions));

        await Assert.That(Convert.ToHexString(message)).IsEqualTo(_SolicitHex);
    }

    /// <summary>A zero-length option (Rapid Commit, 14) writes its code and length 0 only.</summary>
    [Test]
    public async Task ZeroLengthOptionWritesCodeAndZeroLength()
    {
        byte[] message = _Message(new DhcpV6Layer(msgType: 1, xid24: 1, [new(14, ReadOnlyMemory<byte>.Empty)]));

        await Assert.That(Convert.ToHexString(message)).IsEqualTo("01000001" + "000E0000");
    }

    /// <summary>
    /// The largest transaction id 0xFFFFFF fills bytes 1 to 3; the first value with a bit above 24 (0x1000000) is
    /// rejected with the parameter named.
    /// </summary>
    [Test]
    public async Task TransactionIdOf24BitsBuildsAndNextFails()
    {
        byte[] message = _Message(new DhcpV6Layer(msgType: 2, xid24: 0x00FFFFFF, []));

        ArgumentOutOfRangeException? error =
            await Assert.That(() => new DhcpV6Layer(msgType: 2, xid24: 0x01000000, []))
                .Throws<ArgumentOutOfRangeException>();

        await Assert.That(Convert.ToHexString(message)).IsEqualTo("02FFFFFF");
        await Assert.That(error?.ParamName).IsEqualTo("xid24");
    }

    /// <summary>The largest option (65535 data bytes) writes length 0xFFFF and the data: 4 + 4 + 65535 bytes.</summary>
    [Test]
    public async Task LargestOptionWritesLength65535()
    {
        byte[] data = new byte[ushort.MaxValue];
        data.AsSpan().Fill(0x5A);

        byte[] message = _Message(new DhcpV6Layer(msgType: 1, xid24: 0, [new(17, data)]));

        await Assert.That(message.Length).IsEqualTo(4 + 4 + ushort.MaxValue);
        await Assert.That(Convert.ToHexString(message.AsSpan(0, 8))).IsEqualTo("01000000" + "0011FFFF");
        await Assert.That(message.AsSpan(8).SequenceEqual(data)).IsTrue();
    }

    #endregion

    #region Composition

    /// <summary>
    /// Over Ethernet / IPv6 / UDP 546 to 547 the frame carries Next Header 17, a Payload Length and a UDP Length that
    /// count the message, the ports, the message unchanged after the UDP header, and a UDP checksum that verifies to 0.
    /// </summary>
    [Test]
    public async Task ComposesUnderUdpWithLengthFieldsAndChecksum()
    {
        CreatedStack<DhcpV6Stack, NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(_DstMac,
            _SrcMac))
            .Then(new IPv6Layer(_SrcIp, _DstIp))
            .Then(new UdpLayer(546, 547))
            .Then(new DhcpV6Layer(msgType: 1, xid24: 0x00ABCDEF, _SolicitOptions))
            .CreateWithFixedValues();
        byte[] frame = new byte[stack.HeaderSize];
        int messageLength = _SolicitHex.Length / 2;

        (bool emitted, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, [], frame);

        const int UdpOffset = WireSizes.Ethernet + WireSizes.IPv6;
        await Assert.That(emitted).IsTrue();
        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(written).IsEqualTo(UdpOffset + WireSizes.Udp + messageLength);
        await Assert.That(frame[WireSizes.Ethernet + 6]).IsEqualTo((byte)17);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(WireSizes.Ethernet + 4, 2)))
            .IsEqualTo((ushort)(WireSizes.Udp + messageLength));
        await Assert.That(Convert.ToHexString(frame.AsSpan(UdpOffset, 4))).IsEqualTo("02220223");
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(UdpOffset + 4, 2)))
            .IsEqualTo((ushort)(WireSizes.Udp + messageLength));
        await Assert.That(Convert.ToHexString(frame.AsSpan(UdpOffset + WireSizes.Udp))).IsEqualTo(_SolicitHex);
        await Assert.That(FrameTestHelpers.VerifyIPv6UpperLayerChecksum(frame, WireSizes.Ethernet, 17, UdpOffset))
            .IsEqualTo((ushort)0);
    }

    #endregion
}
