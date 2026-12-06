// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

using DhcpV4Stack = FB.StatelessStack<
    FB.DhcpV4Layer, FB.StatelessStack<FB.UdpLayer, FB.StatelessStack<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer,
        FB.StackEnd>>>>;

/// <summary>
/// Proves the exact wire bytes of <see cref="DhcpV4Layer"/> against the RFC 2131 §2 BOOTP layout and the RFC 2132
/// option encoding: a DHCPDISCOVER with the broadcast flag, a reply with all four addresses, an empty option list, the
/// largest option (255 data bytes), and the composition into Ethernet / IPv4 / UDP 68 to 67 with its length fields.
/// </summary>
/// <remarks>
/// The expected messages are written out field by field from the RFC layout. The rejections (null list, 256 data
/// bytes, Pad or End with data) are proven by <see cref="DhcpLayerValidationTests"/>.
/// </remarks>
internal sealed class DhcpV4LayerTests
{
    #region Fixtures

    /// <summary>Broadcast destination MAC.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]);

    /// <summary>Client MAC.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>
    /// BOOTP fixed header bytes 28 to 235 of every message: chaddr AA:BB:CC:DD:EE:FF padded to 16 bytes, then the
    /// 64-byte sname and the 128-byte file, all zero.
    /// </summary>
    private static readonly string _ChaddrSnameFile = "AABBCCDDEEFF" + _Zeros(10) + _Zeros(64) + _Zeros(128);

    /// <summary>The DHCP magic cookie 99.130.83.99 at bytes 236 to 239.</summary>
    private const string _Cookie = "63825363";

    /// <summary>Returns <paramref name="count"/> zero bytes as hex.</summary>
    /// <param name="count">Number of zero bytes.</param>
    /// <returns><c>"00"</c> repeated <paramref name="count"/> times.</returns>
    private static string _Zeros(int count) => new('0', count * 2);

    /// <summary>Writes the message of <paramref name="layer"/>.</summary>
    /// <param name="layer">Layer to write.</param>
    /// <returns>The message bytes.</returns>
    private static byte[] _Message(DhcpV4Layer layer)
    {
        byte[] message = new byte[layer.HeaderSize];
        layer.WriteHeader(message);
        return message;
    }

    #endregion

    #region Messages

    /// <summary>
    /// A DHCPDISCOVER (op 1, xid 0x3903F326, broadcast flag) with Message Type 1 and a Parameter Request List of
    /// subnet mask, router and DNS server writes the 240-byte fixed part, the two options and End: 249 bytes.
    /// </summary>
    [Test]
    public async Task DiscoverWritesFixedHeaderCookieOptionsAndEnd()
    {
        DhcpV4Option[] options = [new(53, new byte[] { 1 }), new(55, new byte[] { 1, 3, 6 })];

        byte[] message = _Message(new DhcpV4Layer(op: 1, xid: 0x3903F326, options, flags: 0x8000));

        await Assert.That(message.Length).IsEqualTo(249);
        await Assert.That(Convert.ToHexString(message)).IsEqualTo(
            "01010600" + "3903F326" + "0000" + "8000" + _Zeros(16) + _ChaddrSnameFile + _Cookie + "350101" + "3703010306" + "FF");
    }

    /// <summary>
    /// A reply (op 2) writes ciaddr, yiaddr, siaddr and giaddr big-endian at bytes 12 to 27 and keeps flags 0.
    /// </summary>
    [Test]
    public async Task ReplyWritesAllFourAddresses()
    {
        DhcpV4Layer layer = new(
            op: 2,
            xid: 0x00000001,
            [new(53, new byte[] { 2 })],
            ciaddr: IPv4Address.FromBytes([10, 1, 2, 3]),
            yiaddr: IPv4Address.FromBytes([192, 168, 1, 100]),
            siaddr: IPv4Address.FromBytes([192, 168, 1, 1]),
            giaddr: IPv4Address.FromBytes([10, 0, 0, 254]));

        byte[] message = _Message(layer);

        await Assert.That(Convert.ToHexString(message.AsSpan(0, 28)))
            .IsEqualTo("02010600" + "00000001" + "0000" + "0000" + "0A010203" + "C0A80164" + "C0A80101" + "0A0000FE");
        await Assert.That(Convert.ToHexString(message.AsSpan(240))).IsEqualTo("350102FF");
    }

    /// <summary>An empty option list writes the fixed part and the End octet alone: 241 bytes.</summary>
    [Test]
    public async Task EmptyOptionsWriteOnlyEnd()
    {
        byte[] message = _Message(new DhcpV4Layer(op: 1, xid: 0, []));

        await Assert.That(message.Length).IsEqualTo(241);
        await Assert.That(Convert.ToHexString(message.AsSpan(236))).IsEqualTo(_Cookie + "FF");
    }

    /// <summary>
    /// The largest option (code 43, 255 data bytes) writes code 0x2B, length 0xFF, the data and End: 498 bytes.
    /// </summary>
    [Test]
    public async Task LargestOptionWritesLength255()
    {
        byte[] data = new byte[255];
        data.AsSpan().Fill(0x5A);

        byte[] message = _Message(new DhcpV4Layer(op: 1, xid: 0, [new(43, data)]));

        await Assert.That(message.Length).IsEqualTo(240 + 2 + 255 + 1);
        await Assert.That(Convert.ToHexString(message.AsSpan(240, 2))).IsEqualTo("2BFF");
        await Assert.That(message.AsSpan(242, 255).SequenceEqual(data)).IsTrue();
        await Assert.That(message[^1]).IsEqualTo((byte)0xFF);
    }

    #endregion

    #region Composition

    /// <summary>
    /// Over Ethernet / IPv4 / UDP 68 to 67 the frame carries IPv4 Protocol 17, a Total Length and a UDP Length that
    /// count the 249-byte message, the ports, and the message unchanged after the UDP header.
    /// </summary>
    [Test]
    public async Task ComposesUnderUdpWithLengthFields()
    {
        DhcpV4Layer dhcp = new(op: 1, xid: 0x3903F326, [new(53, new byte[] { 1 }), new(55, new byte[] { 1, 3, 6 })],
            flags: 0x8000);
        byte[] expected = _Message(dhcp);
        CreatedStack<DhcpV4Stack, NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(_DstMac,
            _SrcMac))
            .Then(new IPv4Layer(IPv4Address.FromBytes([0, 0, 0, 0]), IPv4Address.FromBytes([255, 255, 255, 255])))
            .Then(new UdpLayer(68, 67))
            .Then(dhcp)
            .CreateWithFixedValues();
        byte[] frame = new byte[stack.HeaderSize];

        (bool emitted, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, [], frame);

        const int UdpOffset = WireSizes.Ethernet + WireSizes.IPv4;
        await Assert.That(emitted).IsTrue();
        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(written).IsEqualTo(UdpOffset + WireSizes.Udp + 249);
        await Assert.That(frame[WireSizes.Ethernet + 9]).IsEqualTo((byte)17);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(WireSizes.Ethernet + 2, 2)))
            .IsEqualTo((ushort)(WireSizes.IPv4 + WireSizes.Udp + 249));
        await Assert.That(Convert.ToHexString(frame.AsSpan(UdpOffset, 6))).IsEqualTo("00440043" + "0101");
        await Assert.That(frame.AsSpan(UdpOffset + WireSizes.Udp).SequenceEqual(expected)).IsTrue();
    }

    #endregion
}
