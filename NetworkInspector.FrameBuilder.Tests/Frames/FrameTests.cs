// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Frames;

/// <summary>
/// Integration tests for the FrameBuilder composition API — verifying that frames built
/// via <see cref="FrameStack"/> and layer types produce valid output with correct
/// checksums and lengths.
/// </summary>
internal sealed class FrameTests
{
    #region Shared addresses and payload

    /// <summary>Ethernet destination address of every test frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Ethernet source address of every test frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Four-byte payload; never mutated by the tests.</summary>
    private static readonly byte[] _Payload = [0xDE, 0xAD, 0xBE, 0xEF];

    /// <summary>IPv6 source address 2001:db8::1 of the IPv6 test frames.</summary>
    private static readonly IPv6Address _SrcIpv6 =
        IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1]);

    /// <summary>IPv6 destination address 2001:db8::2 of the IPv6 test frames.</summary>
    private static readonly IPv6Address _DstIpv6 =
        IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2]);

    #endregion

    #region Ethernet + IPv4 + UDP

    /// <summary>Ethernet/IPv4/UDP with a 4-byte payload yields a 46-byte frame (14 + 20 + 8 + 4).</summary>
    [Test]
    public async Task EthIPv4UdpProducesCorrectLength()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        UdpLayer udp = new(5353, 5353, computeChecksum: false);

        byte[] buffer = new byte[eth.HeaderSize + ip.HeaderSize + udp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues().Build(_Payload).MoveNext(buffer,
            out int len);

        await Assert.That(len).IsEqualTo(14 + 20 + 8 + 4); // Eth + IP + UDP + payload
    }

    /// <summary>The IPv4 header checksum of an Ethernet/IPv4/UDP frame verifies to zero.</summary>
    [Test]
    public async Task EthIPv4UdpHasValidIPv4Checksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        UdpLayer udp = new(1234, 80, computeChecksum: false);

        byte[] buffer = new byte[eth.HeaderSize + ip.HeaderSize + udp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues().Build(_Payload).MoveNext(buffer, out _);

        // Verify IPv4 header checksum
        int ipOffset = WireSizes.Ethernet;
        ushort verification = ChecksumUtils.IPv4Header(buffer.AsSpan(ipOffset, 20));
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    /// <summary>The UDP Length field holds the UDP header plus payload size (8 + 4).</summary>
    [Test]
    public async Task EthIPv4UdpHasCorrectUdpLength()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        UdpLayer udp = new(1234, 80, computeChecksum: false);

        byte[] buffer = new byte[eth.HeaderSize + ip.HeaderSize + udp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues().Build(_Payload).MoveNext(buffer, out _);

        int udpOffset = WireSizes.Ethernet + WireSizes.IPv4;
        ushort udpLength = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(udpOffset + 4, 2));
        await Assert.That(udpLength).IsEqualTo((ushort)(WireSizes.Udp + _Payload.Length));
    }

    #endregion

    #region Ethernet + IPv4 + TCP

    /// <summary>Ethernet/IPv4/TCP with a 4-byte payload yields a 58-byte frame (14 + 20 + 20 + 4).</summary>
    [Test]
    public async Task EthIPv4TcpProducesCorrectLength()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        TcpLayer tcp = new(12345, 80, seqNum: 1000, flags: TcpFlags.PshAck);

        byte[] buffer = new byte[eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues().Build(_Payload).MoveNext(buffer,
            out int len);

        await Assert.That(len).IsEqualTo(14 + 20 + 20 + 4);
    }

    /// <summary>The TCP checksum over the IPv4 pseudo-header and segment verifies to zero.</summary>
    [Test]
    public async Task EthIPv4TcpHasValidTcpChecksum()
    {
        IPv4Address srcIp = new(0xC0A80001);
        IPv4Address dstIp = new(0xC0A80002);

        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(srcIp, dstIp);
        TcpLayer tcp = new(12345, 80, seqNum: 1000);

        byte[] buffer = new byte[eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues().Build(_Payload).MoveNext(buffer, out _);

        int tcpOffset = WireSizes.Ethernet + WireSizes.IPv4;
        int totalLen = 14 + 20 + 20 + _Payload.Length;

        Span<byte> srcBytes = stackalloc byte[4];
        Span<byte> dstBytes = stackalloc byte[4];
        srcIp.ToBytes(srcBytes);
        dstIp.ToBytes(dstBytes);

        ReadOnlySpan<byte> segment = buffer.AsSpan(tcpOffset, totalLen - tcpOffset);
        ushort verification = ChecksumUtils.PseudoHeaderIPv4(srcBytes, dstBytes, IpProtocols.Tcp, segment);
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    #endregion

    #region Ethernet + IPv6 + UDP

    /// <summary>Ethernet/IPv6/UDP with a 4-byte payload yields a 66-byte frame (14 + 40 + 8 + 4).</summary>
    [Test]
    public async Task EthIPv6UdpProducesCorrectLength()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv6Layer ip = new(_SrcIpv6, _DstIpv6);
        UdpLayer udp = new(1234, 80);

        byte[] buffer = new byte[eth.HeaderSize + ip.HeaderSize + udp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues().Build(_Payload).MoveNext(buffer,
            out int len);

        await Assert.That(len).IsEqualTo(14 + 40 + 8 + 4);
    }

    /// <summary>The UDP checksum over the IPv6 pseudo-header and datagram verifies to zero.</summary>
    [Test]
    public async Task EthIPv6UdpHasValidUdpChecksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv6Layer ip = new(_SrcIpv6, _DstIpv6);
        UdpLayer udp = new(1234, 80);

        byte[] buffer = new byte[eth.HeaderSize + ip.HeaderSize + udp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues().Build(_Payload).MoveNext(buffer, out _);

        int udpOffset = WireSizes.Ethernet + WireSizes.IPv6;
        int totalLen = 14 + 40 + 8 + _Payload.Length;

        ReadOnlySpan<byte> segment = buffer.AsSpan(udpOffset, totalLen - udpOffset);
        Span<byte> srcBytes = stackalloc byte[16];
        Span<byte> dstBytes = stackalloc byte[16];
        _SrcIpv6.ToBytes(srcBytes);
        _DstIpv6.ToBytes(dstBytes);
        ushort verification = ChecksumUtils.PseudoHeaderIPv6(
            srcBytes, dstBytes, IpProtocols.Udp, segment);
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    #endregion

    #region Ethernet + IPv6 + TCP

    /// <summary>Ethernet/IPv6/TCP without payload yields a 74-byte frame (14 + 40 + 20).</summary>
    [Test]
    public async Task EthIPv6TcpProducesCorrectLength()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv6Layer ip = new(_SrcIpv6, _DstIpv6);
        TcpLayer tcp = new(443, 12345, seqNum: 5000, flags: TcpFlags.SynAck);

        byte[] buffer = new byte[eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize];
        FB.FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues().Build([]).MoveNext(buffer, out int len);

        await Assert.That(len).IsEqualTo(14 + 40 + 20);
    }

    #endregion

    #region Ethernet + ARP

    /// <summary>Ethernet/ARP yields a 42-byte frame (14 + 28).</summary>
    [Test]
    public async Task EthArpProducesCorrectLength()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        ArpLayer arp = new(ArpLayer.OpcodeRequest,
            _SrcMac, new IPv4Address(0xC0A80001).RawValue,
            MacAddress.FromBytes([0, 0, 0, 0, 0, 0]), new IPv4Address(0xC0A80002).RawValue);

        byte[] buffer = new byte[eth.HeaderSize + arp.HeaderSize];
        FB.FrameStack.Start(eth).Then(arp).CreateWithFixedValues().Build([]).MoveNext(buffer, out int len);

        await Assert.That(len).IsEqualTo(14 + 28);
    }

    /// <summary>Ethernet over ARP receives the inferred EtherType 0x0806 at bytes 12–13.</summary>
    [Test]
    public async Task EthArpHasCorrectEtherType()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        ArpLayer arp = new(ArpLayer.OpcodeRequest,
            _SrcMac, new IPv4Address(0xC0A80001).RawValue,
            MacAddress.FromBytes([0, 0, 0, 0, 0, 0]), new IPv4Address(0xC0A80002).RawValue);

        byte[] buffer = new byte[eth.HeaderSize + arp.HeaderSize];
        FB.FrameStack.Start(eth).Then(arp).CreateWithFixedValues().Build([]).MoveNext(buffer, out _);

        ushort etherType = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(12, 2));
        await Assert.That(etherType).IsEqualTo(EtherTypes.Arp);
    }

    #endregion

    #region ICMP

    /// <summary>The ICMPv4 checksum over an Echo Request with payload verifies to zero.</summary>
    [Test]
    public async Task EthIPv4IcmpEchoRequestHasValidIcmpChecksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        IcmpV4EchoLayer icmp = new(identifier: 1, sequenceNumber: 1, isReply: false);

        byte[] buffer = new byte[eth.HeaderSize + ip.HeaderSize + icmp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(icmp).CreateWithFixedValues().Build(_Payload).MoveNext(buffer, out _);

        int icmpOffset = WireSizes.Ethernet + WireSizes.IPv4;
        int totalLen = 14 + 20 + 8 + _Payload.Length;

        ReadOnlySpan<byte> icmpData = buffer.AsSpan(icmpOffset, totalLen - icmpOffset);
        ushort verification = ChecksumUtils.OnesComplement(icmpData);
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    /// <summary>The ICMPv6 checksum over the IPv6 pseudo-header and Echo Request verifies to zero.</summary>
    [Test]
    public async Task EthIPv6IcmpV6EchoRequestHasValidChecksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv6Layer ip = new(_SrcIpv6, _DstIpv6);
        IcmpV6EchoLayer icmp = new(identifier: 1, sequenceNumber: 1, isReply: false);

        byte[] buffer = new byte[eth.HeaderSize + ip.HeaderSize + icmp.HeaderSize];
        FB.FrameStack.Start(eth).Then(ip).Then(icmp).CreateWithFixedValues().Build([]).MoveNext(buffer, out _);

        int icmpOffset = WireSizes.Ethernet + WireSizes.IPv6;
        int totalLen = 14 + 40 + 8;

        ReadOnlySpan<byte> segment = buffer.AsSpan(icmpOffset, totalLen - icmpOffset);
        Span<byte> srcBytes = stackalloc byte[16];
        Span<byte> dstBytes = stackalloc byte[16];
        _SrcIpv6.ToBytes(srcBytes);
        _DstIpv6.ToBytes(dstBytes);
        ushort verification = ChecksumUtils.PseudoHeaderIPv6(
            srcBytes, dstBytes, IpProtocols.IcmpV6, segment);
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    #endregion

    #region SocketCAN

    /// <summary>A classic SocketCAN frame is always header plus the full 8-byte data area, whatever the data
    /// length.</summary>
    [Test]
    public async Task SocketCanProducesCorrectLength()
    {
        SocketCanLayer layer = new(0x123, new byte[] { 0x01, 0x02, 0x03 });
        byte[] buffer = new byte[layer.HeaderSize];
        FB.FrameStack.Start(layer).CreateWithFixedValues().Build([]).MoveNext(buffer, out int len);

        await Assert.That(len).IsEqualTo(WireSizes.SocketCanHeader + WireSizes.SocketCanMaxData);
    }

    /// <summary>A SocketCAN FD frame is always header plus the full 64-byte data area.</summary>
    [Test]
    public async Task SocketCanFdProducesCorrectLength()
    {
        SocketCanFdLayer layer = new(0x456, new byte[] { 0x01, 0x02, 0x03, 0x04 }, brs: true);
        byte[] buffer = new byte[layer.HeaderSize];
        FB.FrameStack.Start(layer).CreateWithFixedValues().Build([]).MoveNext(buffer, out int len);

        await Assert.That(len).IsEqualTo(WireSizes.SocketCanFdHeader + WireSizes.SocketCanFdMaxData);
    }

    /// <summary>A SocketCAN XL frame is always the 12-byte header plus the full 2048-byte data area.</summary>
    [Test]
    public async Task SocketCanXlProducesCorrectLength()
    {
        SocketCanXlLayer layer = new(0x7AB, new byte[] { 0x01, 0x02, 0x03 });
        byte[] buffer = new byte[layer.HeaderSize];
        FB.FrameStack.Start(layer).CreateWithFixedValues().Build([]).MoveNext(buffer, out int len);

        await Assert.That(len).IsEqualTo(FB.SocketCanXlLayer.HeaderBytes + FB.SocketCanXlLayer.MaxXlData);
    }

    /// <summary>CAN XL data follows the 12-byte header verbatim and the rest of the data area is zero.</summary>
    [Test]
    public async Task SocketCanXlDataIsWrittenCorrectly()
    {
        byte[] data = [0xDE, 0xAD, 0xBE, 0xEF];
        SocketCanXlLayer layer = new(0x100, data);
        byte[] buffer = new byte[layer.HeaderSize];
        FB.FrameStack.Start(layer).CreateWithFixedValues().Build([]).MoveNext(buffer, out _);

        // Data starts after 12-byte CAN XL header
        await Assert.That(buffer[FB.SocketCanXlLayer.HeaderBytes]).IsEqualTo((byte)0xDE);
        await Assert.That(buffer[FB.SocketCanXlLayer.HeaderBytes + 1]).IsEqualTo((byte)0xAD);
        await Assert.That(buffer[FB.SocketCanXlLayer.HeaderBytes + 2]).IsEqualTo((byte)0xBE);
        await Assert.That(buffer[FB.SocketCanXlLayer.HeaderBytes + 3]).IsEqualTo((byte)0xEF);

        // Remaining data area should be zero-padded
        await Assert.That(buffer[FB.SocketCanXlLayer.HeaderBytes + 4]).IsEqualTo((byte)0);
    }

    /// <summary>The XLF bit is set in the flags byte (offset 4) of every CAN XL frame.</summary>
    [Test]
    public async Task SocketCanXlXlfFlagAlwaysSet()
    {
        SocketCanXlLayer layer = new(0x100, new byte[] { 0x00 });
        byte[] buffer = new byte[layer.HeaderSize];
        FB.FrameStack.Start(layer).CreateWithFixedValues().Build([]).MoveNext(buffer, out _);

        // Flags byte is at offset 4 in the CAN XL header
        byte flags = buffer[4];
        await Assert.That((flags & FB.SocketCanXlLayer.XlfFlag) != 0).IsTrue();
    }

    /// <summary>The SEC bit is set in the flags byte exactly when the layer is built with <c>sec: true</c>.</summary>
    [Test]
    public async Task SocketCanXlSecFlagConditional()
    {
        SocketCanXlLayer layerWithSec = new(0x100, new byte[] { 0x00 }, sec: true);
        SocketCanXlLayer layerWithoutSec = new(0x100, new byte[] { 0x00 }, sec: false);
        byte[] bufferWithSec = new byte[layerWithSec.HeaderSize];
        byte[] bufferWithoutSec = new byte[layerWithoutSec.HeaderSize];
        FB.FrameStack.Start(layerWithSec).CreateWithFixedValues().Build([]).MoveNext(bufferWithSec, out _);
        FB.FrameStack.Start(layerWithoutSec).CreateWithFixedValues().Build([]).MoveNext(bufferWithoutSec, out _);

        // Flags byte is at offset 4 in the CAN XL header
        await Assert.That((bufferWithSec[4] & FB.SocketCanXlLayer.SecFlag) != 0).IsTrue();
        await Assert.That((bufferWithoutSec[4] & FB.SocketCanXlLayer.SecFlag) == 0).IsTrue();
    }

    /// <summary>The little-endian Len field at offset 6 holds the actual data length (500), not the padded
    /// area.</summary>
    [Test]
    public async Task SocketCanXlLenFieldMatchesDataLength()
    {
        byte[] data = new byte[500];
        SocketCanXlLayer layer = new(0x100, data);
        byte[] buffer = new byte[layer.HeaderSize];
        FB.FrameStack.Start(layer).CreateWithFixedValues().Build([]).MoveNext(buffer, out _);

        // Len field is at offset 6-7 in the CAN XL header (little-endian)
        ushort len = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(6, 2));
        await Assert.That((int)len).IsEqualTo(500);
    }

    /// <summary>The acceptance field is written little-endian at offsets 8–11.</summary>
    [Test]
    public async Task SocketCanXlAfFieldIsWrittenCorrectly()
    {
        SocketCanXlLayer layer = new(0x100, new byte[] { 0x00 }, af: 0xDEADBEEF);
        byte[] buffer = new byte[layer.HeaderSize];
        FB.FrameStack.Start(layer).CreateWithFixedValues().Build([]).MoveNext(buffer, out _);

        // AF field is at offset 8-11 in the CAN XL header (little-endian)
        uint af = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(8, 4));
        await Assert.That(af).IsEqualTo(0xDEADBEEFu);
    }

    /// <summary>Classic CAN data follows the 8-byte header verbatim and the rest of the data area is zero.</summary>
    [Test]
    public async Task SocketCanDataIsWrittenCorrectly()
    {
        byte[] data = [0xAA, 0xBB, 0xCC];
        SocketCanLayer layer = new(0x100, data);
        byte[] buffer = new byte[layer.HeaderSize];
        FB.FrameStack.Start(layer).CreateWithFixedValues().Build([]).MoveNext(buffer, out _);

        // Data starts after 8-byte header
        await Assert.That(buffer[WireSizes.SocketCanHeader]).IsEqualTo((byte)0xAA);
        await Assert.That(buffer[WireSizes.SocketCanHeader + 1]).IsEqualTo((byte)0xBB);
        await Assert.That(buffer[WireSizes.SocketCanHeader + 2]).IsEqualTo((byte)0xCC);

        // Remaining data area should be zero-padded
        await Assert.That(buffer[WireSizes.SocketCanHeader + 3]).IsEqualTo((byte)0);
    }

    #endregion

    #region Size Helpers

    /// <summary>The <c>HeaderSize</c> of each layer adds up to the documented wire size of each common stack.</summary>
    [Test]
    public async Task SizeHelpersProduceCorrectSizes()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip4 = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        IPv6Layer ip6 = new(_SrcIpv6, _DstIpv6);
        UdpLayer udp = new(1234, 80);
        TcpLayer tcp = new(1234, 80);
        ArpLayer arp = new(ArpLayer.OpcodeRequest,
            _SrcMac, 0xC0A80001u,
            MacAddress.FromBytes([0, 0, 0, 0, 0, 0]), 0xC0A80002u);
        IcmpV4EchoLayer icmpV4 = new();
        IcmpV6EchoLayer icmpV6 = new();
        SocketCanLayer can = new(0, Array.Empty<byte>());
        SocketCanFdLayer canFd = new(0, Array.Empty<byte>());
        SocketCanXlLayer canXl = new(0, new byte[] { 0x00 });

        await Assert.That(eth.HeaderSize + ip4.HeaderSize + udp.HeaderSize).IsEqualTo(14 + 20 + 8);
        await Assert.That(eth.HeaderSize + ip4.HeaderSize + tcp.HeaderSize).IsEqualTo(14 + 20 + 20);
        await Assert.That(eth.HeaderSize + ip6.HeaderSize + udp.HeaderSize).IsEqualTo(14 + 40 + 8);
        await Assert.That(eth.HeaderSize + ip6.HeaderSize + tcp.HeaderSize).IsEqualTo(14 + 40 + 20);
        await Assert.That(eth.HeaderSize + arp.HeaderSize).IsEqualTo(14 + 28);
        await Assert.That(eth.HeaderSize + ip4.HeaderSize + icmpV4.HeaderSize).IsEqualTo(14 + 20 + 8);
        await Assert.That(eth.HeaderSize + ip6.HeaderSize + icmpV6.HeaderSize).IsEqualTo(14 + 40 + 8);
        await Assert.That(can.HeaderSize).IsEqualTo(8 + 8);
        await Assert.That(canFd.HeaderSize).IsEqualTo(8 + 64);
        await Assert.That(canXl.HeaderSize).IsEqualTo(12 + 2048);
    }

    #endregion

    #region NoPayload

    /// <summary>An empty payload yields a 42-byte frame whose UDP Length is 8 (header only).</summary>
    [Test]
    public async Task EthIPv4UdpNoPayloadWorksCorrectly()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        UdpLayer udp = new(1234, 80, computeChecksum: false);

        byte[] buffer = new byte[eth.HeaderSize + ip.HeaderSize + udp.HeaderSize];
        FB.FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues().Build([]).MoveNext(buffer, out int len);

        await Assert.That(len).IsEqualTo(14 + 20 + 8);

        // UDP Length should be 8 (header only)
        int udpOffset = WireSizes.Ethernet + WireSizes.IPv4;
        ushort udpLength = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(udpOffset + 4, 2));
        await Assert.That(udpLength).IsEqualTo((ushort)8);
    }

    #endregion

    #region Build status

    /// <summary>UDP over IPv6 with a pinned zero checksum fails with <see cref="BuildStatus.InvalidLayerState"/> and
    /// writes nothing.</summary>
    [Test]
    public async Task UdpOverIPv6PinnedZeroChecksumReturnsInvalidLayerState()
    {
        CreatedStack<StatelessStack<UdpLayer, StatelessStack<IPv6Layer, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> stack =
            FB.FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                .Then(new IPv6Layer(_SrcIpv6, _DstIpv6))
                .Then(new UdpLayer(1234, 80, Auto.Explicit((ushort)0)))
                .CreateWithFixedValues();
        byte[] buffer = new byte[stack.HeaderSize + _Payload.Length];

        (bool wrote, int written, BuildStatus status) = _BuildFirst(in stack, _Payload, buffer);

        await Assert.That(wrote).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    /// <summary>A buffer one byte short fails with <see cref="BuildStatus.BufferTooSmall"/> and leaves every buffer
    /// byte unchanged.</summary>
    [Test]
    public async Task BufferTooSmallReturnsStatusAndWritesNothing()
    {
        CreatedStack<StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> stack =
            FB.FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                .Then(new IPv4Layer(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002)))
                .Then(new UdpLayer(1234, 80))
                .CreateWithFixedValues();
        byte[] buffer = new byte[stack.HeaderSize + _Payload.Length - 1];
        buffer.AsSpan().Fill(0xA5);

        (bool wrote, int written, BuildStatus status) = _BuildFirst(in stack, _Payload, buffer);

        await Assert.That(wrote).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(BuildStatus.BufferTooSmall);
        await Assert.That(buffer.All(b => b == 0xA5)).IsTrue();
    }

    /// <summary>A raw IPv4/UDP stack with a 70,000-byte payload fails with
    /// <see cref="BuildStatus.InvalidLayerState"/>.</summary>
    [Test]
    public async Task RawIPv4OversizePayloadReturnsInvalidLayerState()
    {
        // No IProvidesMtu on a raw-IP root: the single-frame path runs and the
        // 16-bit TotalLength / UDP Length cannot represent 70 028 bytes.
        CreatedStack<StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StackEnd>>, NoTrailer, NoInterceptor> stack =
            FB.FrameStack.Start(new IPv4Layer(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002)))
                .Then(new UdpLayer(1234, 80))
                .CreateWithFixedValues();
        byte[] payload = new byte[70_000];
        byte[] buffer = new byte[stack.HeaderSize + payload.Length];

        (bool wrote, int written, BuildStatus status) = _BuildFirst(in stack, payload, buffer);

        await Assert.That(wrote).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    /// <summary>A raw IPv6/UDP stack with a 70,000-byte payload fails with
    /// <see cref="BuildStatus.InvalidLayerState"/>.</summary>
    [Test]
    public async Task RawIPv6OversizePayloadReturnsInvalidLayerState()
    {
        CreatedStack<StatelessStack<UdpLayer, StatelessStack<IPv6Layer, StackEnd>>, NoTrailer, NoInterceptor> stack =
            FB.FrameStack.Start(new IPv6Layer(_SrcIpv6, _DstIpv6))
                .Then(new UdpLayer(1234, 80))
                .CreateWithFixedValues();
        byte[] payload = new byte[70_000];
        byte[] buffer = new byte[stack.HeaderSize + payload.Length];

        (bool wrote, int written, BuildStatus status) = _BuildFirst(in stack, payload, buffer);

        await Assert.That(wrote).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    /// <summary>A raw IPv4/UDP datagram of exactly 65,535 bytes builds and carries TotalLength 65,535.</summary>
    [Test]
    public async Task MaximumIPv4TotalLengthStillBuilds()
    {
        // Boundary: TotalLength = 20 + 8 + 65 507 = 65 535 is the largest legal value.
        CreatedStack<StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StackEnd>>, NoTrailer, NoInterceptor> stack =
            FB.FrameStack.Start(new IPv4Layer(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002)))
                .Then(new UdpLayer(1234, 80))
                .CreateWithFixedValues();
        byte[] payload = new byte[ushort.MaxValue - stack.HeaderSize];
        byte[] buffer = new byte[stack.HeaderSize + payload.Length];

        (bool wrote, int written, BuildStatus status) = _BuildFirst(in stack, payload, buffer);

        await Assert.That(wrote).IsTrue();
        await Assert.That(written).IsEqualTo(ushort.MaxValue);
        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(2, 2))).IsEqualTo(ushort.MaxValue);
    }

    #endregion

    #region First-frame build fixture

    /// <summary>
    /// Runs the first <c>MoveNext</c> of a build and reports its outcome.  Synchronous
    /// so the <c>ref struct</c> sequence never lives across an <c>await</c>.
    /// </summary>
    /// <typeparam name="TStack">Stateless cons-list of the created stack.</typeparam>
    /// <param name="stack">Stack to build from.</param>
    /// <param name="payload">Payload after the last header.</param>
    /// <param name="buffer">Destination of the frame.</param>
    /// <returns>Whether a frame was written, its length (0 when none) and the build status.</returns>
    private static (bool Wrote, int Written, BuildStatus Status) _BuildFirst<TStack>(
        in CreatedStack<TStack, NoTrailer, NoInterceptor> stack, ReadOnlySpan<byte> payload, Span<byte> buffer)
        where TStack : struct, IStackNode, IStatelessStack
    {
        using FrameSequence<TStack, NoTrailer, NoInterceptor> sequence = stack.Build(payload);
        bool wrote = sequence.MoveNext(buffer, out int written);
        return (wrote, written, sequence.Status);
    }

    #endregion
}
