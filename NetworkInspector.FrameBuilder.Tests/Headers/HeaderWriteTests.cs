// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Headers;

/// <summary>
/// The public layers write the exact big-endian wire bytes of their headers: every layer is built with a distinct
/// value per settable field (bit-packed fields at non-zero values) and its <see cref="IStatelessLayer.WriteHeader"/>
/// output is compared with a hand-written byte string, so a swapped field or a wrong offset fails. The destination is
/// prefilled with a marker one byte longer than the header: a field the writer skips, or a write past
/// <see cref="IProtocolLayer.HeaderSize"/>, fails as well.
/// </summary>
/// <remarks>
/// Fields that the post-fix phases patch (lengths, checksums, next-protocol values left on auto) are written as zero
/// here; the stack tests cover the patched values.
/// </remarks>
internal sealed class HeaderWriteTests
{
    #region Wire comparison fixture

    /// <summary>Marker byte that the writer must overwrite inside the header and leave untouched after it.</summary>
    private const byte _Marker = 0xEE;

    /// <summary>First MAC address, AA:BB:CC:DD:EE:FF; distinct from <see cref="_MacB"/> so a swapped field
    /// fails.</summary>
    private static readonly MacAddress _MacA = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Second MAC address, 00:11:22:33:44:55.</summary>
    private static readonly MacAddress _MacB = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>First IPv4 address, 192.168.0.1; distinct from <see cref="_Ip4B"/> so a swapped field fails.</summary>
    private static readonly IPv4Address _Ip4A = IPv4Address.FromBytes([192, 168, 0, 1]);

    /// <summary>Second IPv4 address, 10.0.0.2.</summary>
    private static readonly IPv4Address _Ip4B = IPv4Address.FromBytes([10, 0, 0, 2]);

    /// <summary>First IPv6 address, 2001:db8::1; distinct from <see cref="_Ip6B"/> so a swapped field fails.</summary>
    private static readonly IPv6Address _Ip6A = IPv6Address.FromBytes(Convert.FromHexString("20010DB8000000000000000000000001"));

    /// <summary>Second IPv6 address, fe80::2.</summary>
    private static readonly IPv6Address _Ip6B = IPv6Address.FromBytes(Convert.FromHexString("FE800000000000000000000000000002"));

    /// <summary>
    /// Writes the header of <paramref name="layer"/> into a marker-filled buffer one byte longer than the header and
    /// checks the header bytes against <paramref name="expectedHex"/> and the byte after the header against the marker.
    /// </summary>
    /// <typeparam name="TLayer">Public stateless layer under test.</typeparam>
    /// <param name="expectedHex">Expected header bytes as hexadecimal text.</param>
    /// <param name="layer">Layer whose header is written.</param>
    private static async Task _AssertWire<TLayer>(string expectedHex, TLayer layer)
        where TLayer : struct, IStatelessLayer
    {
        byte[] expected = Convert.FromHexString(expectedHex);
        int size = layer.HeaderSize;
        byte[] buffer = new byte[size + 1];
        Array.Fill(buffer, _Marker);

        layer.WriteHeader(buffer.AsSpan(0, size));

        await Assert.That(size).IsEqualTo(expected.Length);
        await Assert.That(Convert.ToHexString(buffer, 0, size)).IsEqualTo(Convert.ToHexString(expected));
        await Assert.That(buffer[size]).IsEqualTo(_Marker);
    }

    #endregion

    #region Header wire bytes per layer

    /// <summary>ARP over Ethernet/IPv4: hardware and protocol type, sizes, opcode, sender and target pairs.</summary>
    [Test]
    public async Task ArpWritesWireBytes()
    {
        ArpLayer layer = new(2, _MacA, _Ip4A, _MacB, _Ip4B);

        await _AssertWire(
            "0001" + "0800" + "06" + "04" + "0002" + "AABBCCDDEEFF" + "C0A80001" + "001122334455" + "0A000002",
            layer);
    }

    /// <summary>Ethernet II with a pinned EtherType: destination MAC, source MAC, EtherType.</summary>
    [Test]
    public async Task EthernetWritesWireBytes()
    {
        EthernetLayer layer = new(_MacA, _MacB, etherType: (ushort)0x86DD);

        await _AssertWire(
            "AABBCCDDEEFF" + "001122334455" + "86DD",
            layer);
    }

    /// <summary>IPv4 with DF set and a pinned protocol: version/IHL, identification, flags, TTL, protocol,
    /// addresses.</summary>
    [Test]
    public async Task Ipv4WritesWireBytes()
    {
        // DF set, no fragment offset: flags/fragment word 0x4000. Total length and checksum are post-fix fields.
        IPv4Layer layer = new(_Ip4A, _Ip4B, ttl: 0x40, identification: 0x1234, protocol: (byte)17, dontFragment: true);

        await _AssertWire(
            "4500" + "0000" + "1234" + "4000" + "4011" + "0000" + "C0A80001" + "0A000002",
            layer);
    }

    /// <summary>IPv4 that allows fragmentation writes a zero flags/fragment word.</summary>
    [Test]
    public async Task Ipv4WithoutDontFragmentWritesClearFlags()
    {
        IPv4Layer layer = new(_Ip4A, _Ip4B, ttl: 0x7F, identification: 0xABCD, protocol: (byte)6, dontFragment: false);

        await _AssertWire(
            "4500" + "0000" + "ABCD" + "0000" + "7F06" + "0000" + "C0A80001" + "0A000002",
            layer);
    }

    /// <summary>IPv6 fragment extension header with a pinned next header and identification.</summary>
    [Test]
    public async Task Ipv6FragmentExtensionWritesWireBytes()
    {
        // The fragment offset and M flag are patched per fragment; a single header carries zero.
        IPv6FragmentExtensionLayer layer = new(identification: 0xDEADBEEF, nextHeader: (byte)0x11);

        await _AssertWire(
            "1100" + "0000" + "DEADBEEF",
            layer);
    }

    /// <summary>IPv6 fixed header with a pinned next header and hop limit.</summary>
    [Test]
    public async Task Ipv6WritesWireBytes()
    {
        IPv6Layer layer = new(_Ip6A, _Ip6B, hopLimit: 0x40, nextHeader: (byte)0x11);

        await _AssertWire(
            "60000000" + "0000" + "11" + "40" + "20010DB8000000000000000000000001" + "FE800000000000000000000000000002",
            layer);
    }

    /// <summary>Minimal Hop-by-Hop options header: next header, length 0, PadN filler.</summary>
    [Test]
    public async Task Ipv6OptionsExtensionWritesWireBytes()
    {
        // Minimal Hop-by-Hop header: PadN option (type 1, length 4) fills the six data bytes.
        IPv6HopByHopLayer layer = new(nextHeader: (byte)0x3A);

        await _AssertWire(
            "3A00" + "0104" + "00000000",
            layer);
    }

    /// <summary>ICMPv4 echo request with a non-zero code: type, code, zero checksum, identifier, sequence.</summary>
    [Test]
    public async Task IcmpV4WritesWireBytes()
    {
        IcmpV4EchoLayer layer = new(identifier: 0x1234, sequenceNumber: 0x5678, code: 0x03);

        await _AssertWire(
            "0803" + "0000" + "1234" + "5678",
            layer);
    }

    /// <summary>ICMPv6 echo reply: type 129, code, zero checksum, identifier, sequence.</summary>
    [Test]
    public async Task IcmpV6WritesWireBytes()
    {
        IcmpV6EchoLayer layer = new(identifier: 0x1234, sequenceNumber: 0x5678, isReply: true);

        await _AssertWire(
            "8100" + "0000" + "1234" + "5678",
            layer);
    }

    /// <summary>Classic SocketCAN frame with an extended identifier and three data bytes.</summary>
    [Test]
    public async Task SocketCanWritesWireBytes()
    {
        // Extended identifier: the EFF flag is bit 31 of the identifier word; unused data bytes are zero.
        SocketCanLayer layer = new(0x123, [0x11, 0x22, 0x33], extended: true);

        await _AssertWire(
            "80000123" + "03" + "00" + "00" + "00" + "1122330000000000",
            layer);
    }

    /// <summary>SOME/IP header with a distinct value in every field the layer sets.</summary>
    [Test]
    public async Task SomeIpWritesWireBytes()
    {
        // The length word is patched in the post-fix phase; the header write leaves it zero.
        SomeIpLayer layer = new(
            serviceId: 0x1234, methodId: 0x8001, clientId: 0x0001, sessionId: 0x0002, messageType: 0x80,
            returnCode: 0x0E, interfaceVersion: 0x02, protocolVersion: 0x01);

        await _AssertWire(
            "1234" + "8001" + "00000000" + "0001" + "0002" + "01" + "02" + "80" + "0E",
            layer);
    }

    /// <summary>TCP header without options: ports, sequence and acknowledgment numbers, flags, window, urgent
    /// pointer.</summary>
    [Test]
    public async Task TcpWritesWireBytes()
    {
        // Data offset 5, flags 0x12 (SYN+ACK): offset/flags word 0x5012. The checksum is a post-fix field.
        TcpLayer layer = new(
            srcPort: 8080, dstPort: 443, seqNum: 0xDEADBEEF, ackNum: 0xCAFEBABE, flags: 0x12, windowSize: 0x7210,
            urgentPointer: 0x0102);

        await _AssertWire(
            "1F90" + "01BB" + "DEADBEEF" + "CAFEBABE" + "5012" + "7210" + "0000" + "0102",
            layer);
    }

    /// <summary>UDP header: ports, with length and checksum left for the post-fix phases.</summary>
    [Test]
    public async Task UdpWritesWireBytes()
    {
        // Length and checksum are post-fix fields.
        UdpLayer layer = new(0x0035, 0xC001);

        await _AssertWire(
            "0035" + "C001" + "0000" + "0000",
            layer);
    }

    /// <summary>802.1Q tag: TCI from PCP, DEI and VID, with the inner EtherType left for the inner layer.</summary>
    [Test]
    public async Task VlanTagWritesWireBytes()
    {
        // PCP 5, DEI 1, VID 0xABC: TCI 0xBABC. The inner EtherType is patched from the inner layer.
        VlanLayer layer = new(0xABC, pcp: 5, dei: 1);

        await _AssertWire(
            "BABC" + "0000",
            layer);
    }

    #endregion
}
