// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

using DnsStack = FB.StatelessStack<
    FB.DnsLayer, FB.StatelessStack<FB.UdpLayer, FB.StatelessStack<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer,
        FB.StackEnd>>>>;

/// <summary>
/// Proves the exact wire bytes of <see cref="DnsLayer"/> messages against the RFC 1035 §4.1 layout: a standard query,
/// a one-answer response whose owner name is a compression pointer to offset 12, a query for the longest name (255
/// octets on the wire), the DNS-over-TCP length prefix (§4.2.2), and the composition into Ethernet / IPv4 / UDP to
/// port 53 with its length fields.
/// </summary>
/// <remarks>
/// The expected messages are written out field by field from the RFC layout. Name, TXT, pointer and RDATA rejections
/// are proven by <see cref="DnsLayerValidationTests"/>.
/// </remarks>
internal sealed class DnsLayerTests
{
    #region Fixtures

    /// <summary>"example.com" as length-prefixed labels with the root terminator.</summary>
    private const string _ExampleComName = "07" + "6578616D706C65" + "03" + "636F6D" + "00";

    /// <summary>Query id 0x1234 for the A record of example.com with recursion desired, field by field.</summary>
    private const string _QueryHex = "1234" + "0100" + "0001" + "0000" + "0000" + "0000" + _ExampleComName + "0001" + "0001";

    /// <summary>Writes the message of <paramref name="layer"/>.</summary>
    /// <param name="layer">Layer to write.</param>
    /// <returns>The message bytes.</returns>
    private static byte[] _Message(DnsLayer layer)
    {
        byte[] message = new byte[layer.HeaderSize];
        layer.WriteHeader(message);
        return message;
    }

    #endregion

    #region Messages

    /// <summary>
    /// A query writes id, flags 0x0100, QDCOUNT 1 and zero other counts, the QNAME, QTYPE A and QCLASS IN: 29 bytes.
    /// </summary>
    [Test]
    public async Task QueryWritesHeaderAndQuestion()
    {
        byte[] message = _Message(DnsLayer.BuildQuery(0x1234, "example.com", DnsLayer.DnsType.A));

        await Assert.That(message.Length).IsEqualTo(29);
        await Assert.That(Convert.ToHexString(message)).IsEqualTo(_QueryHex);
    }

    /// <summary>
    /// A response writes flags 0x8180, QDCOUNT and ANCOUNT 1, the question, and an answer whose owner name is the
    /// pointer 0xC00C, type A, class IN, TTL 3600, RDLENGTH 4 and the address 93.184.216.34.
    /// </summary>
    [Test]
    public async Task ResponseWritesQuestionAndPointerAnswer()
    {
        byte[] message = _Message(DnsLayer.BuildResponseSingleRR(0x1234, "example.com", DnsLayer.DnsType.A, [93, 184, 216, 34],
            3600));

        await Assert.That(Convert.ToHexString(message)).IsEqualTo(
            "1234" + "8180" + "0001" + "0001" + "0000" + "0000" + _ExampleComName + "0001" + "0001"
            + "C00C" + "0001" + "0001" + "00000E10" + "0004" + "5DB8D822");
    }

    /// <summary>
    /// A query for the longest name (three 63-octet labels and one 61-octet label, 255 octets on the wire) writes
    /// 12 + 255 + 4 bytes with the labels in order.
    /// </summary>
    [Test]
    public async Task QueryForLongestNameWrites271Bytes()
    {
        string name = new string('a', 63) + "." + new string('b', 63) + "." + new string('c', 63) + "." + new string('d', 61);

        byte[] message = _Message(DnsLayer.BuildQuery(1, name, DnsLayer.DnsType.Aaaa));

        await Assert.That(message.Length).IsEqualTo(12 + 255 + 4);
        await Assert.That(message[12]).IsEqualTo((byte)63);
        await Assert.That(message[12 + 64]).IsEqualTo((byte)63);
        await Assert.That(message[12 + 128]).IsEqualTo((byte)63);
        await Assert.That(message[12 + 192]).IsEqualTo((byte)61);
        await Assert.That(Convert.ToHexString(message.AsSpan(12 + 254))).IsEqualTo("00" + "001C" + "0001");
    }

    /// <summary>The DNS-over-TCP form prefixes the 29-byte query with its length 0x001D.</summary>
    [Test]
    public async Task TcpPayloadPrefixesTheMessageLength()
    {
        byte[] tcp = DnsLayer.BuildQuery(0x1234, "example.com", DnsLayer.DnsType.A).ToTcpPayload();

        await Assert.That(Convert.ToHexString(tcp)).IsEqualTo("001D" + _QueryHex);
    }

    #endregion

    #region Composition

    /// <summary>
    /// Over Ethernet / IPv4 / UDP 5353 to 53 the frame carries IPv4 Protocol 17, a Total Length and a UDP Length that
    /// count the 29-byte query, the ports, and the query unchanged after the UDP header.
    /// </summary>
    [Test]
    public async Task ComposesUnderUdpWithLengthFields()
    {
        CreatedStack<DnsStack, NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(
                MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]), MacAddress.FromBytes([0x66, 0x77, 0x88,
                    0x99, 0xAA, 0xBB])))
            .Then(new IPv4Layer(IPv4Address.FromBytes([10, 0, 0, 1]), IPv4Address.FromBytes([10, 0, 0, 53])))
            .Then(new UdpLayer(5353, 53))
            .Then(DnsLayer.BuildQuery(0x1234, "example.com", DnsLayer.DnsType.A))
            .CreateWithFixedValues();
        byte[] frame = new byte[stack.HeaderSize];

        (bool emitted, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, [], frame);

        const int UdpOffset = WireSizes.Ethernet + WireSizes.IPv4;
        await Assert.That(emitted).IsTrue();
        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(written).IsEqualTo(UdpOffset + WireSizes.Udp + 29);
        await Assert.That(frame[WireSizes.Ethernet + 9]).IsEqualTo((byte)17);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(WireSizes.Ethernet + 2, 2)))
            .IsEqualTo((ushort)(WireSizes.IPv4 + WireSizes.Udp + 29));
        await Assert.That(Convert.ToHexString(frame.AsSpan(UdpOffset, 6))).IsEqualTo("14E90035" + "0025");
        await Assert.That(Convert.ToHexString(frame.AsSpan(UdpOffset + WireSizes.Udp))).IsEqualTo(_QueryHex);
    }

    #endregion
}
