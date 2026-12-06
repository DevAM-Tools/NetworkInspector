// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Stacks;

/// <summary>
/// Tests that <see cref="FrameStack"/> produces valid checksums
/// for IPv4, TCP, UDP, ICMPv4, and ICMPv6 frames.
/// </summary>
internal sealed class ChecksumTests
{
    #region Shared addresses and payload

    /// <summary>Ethernet destination address of every test frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Ethernet source address of every test frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Four-byte payload covered by every transport checksum; never mutated.</summary>
    private static readonly byte[] _Payload = [0xDE, 0xAD, 0xBE, 0xEF];

    /// <summary>IPv6 source address 2001:db8::1 of the IPv6 test frames.</summary>
    private static readonly IPv6Address _SrcIpv6 =
        IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1]);

    /// <summary>IPv6 destination address 2001:db8::2 of the IPv6 test frames.</summary>
    private static readonly IPv6Address _DstIpv6 =
        IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2]);

    #endregion

    #region IPv4 header checksum

    /// <summary>The IPv4 header checksum of an Ethernet/IPv4/TCP frame verifies to zero.</summary>
    [Test]
    public async Task EthIPv4TcpHasValidIPv4Checksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        TcpLayer tcp = new(1234, 80);
        byte[] buf = new byte[eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues().Build(_Payload).MoveNext(buf, out _);

        // Verify IPv4 header checksum (verification should be 0)
        int ipOffset = WireSizes.Ethernet;
        ushort verification = ChecksumUtils.IPv4Header(buf.AsSpan(ipOffset, WireSizes.IPv4));
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    /// <summary>The IPv4 header checksum of an Ethernet/IPv4/UDP frame verifies to zero.</summary>
    [Test]
    public async Task EthIPv4UdpHasValidIPv4Checksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        UdpLayer udp = new(5353, 5353);
        byte[] buf = new byte[eth.HeaderSize + ip.HeaderSize + udp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues().Build(_Payload).MoveNext(buf, out _);

        int ipOffset = WireSizes.Ethernet;
        ushort verification = ChecksumUtils.IPv4Header(buf.AsSpan(ipOffset, WireSizes.IPv4));
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    #endregion

    #region TCP checksum

    /// <summary>The TCP checksum over the IPv4 pseudo-header read back from the frame verifies to zero.</summary>
    [Test]
    public async Task EthIPv4TcpHasValidTcpChecksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        TcpLayer tcp = new(1234, 80, flags: TcpFlags.PshAck);
        byte[] buf = new byte[eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues().Build(_Payload).MoveNext(buf,
            out int total);

        // Read source and destination IP for pseudo-header verification
        int ipOffset = WireSizes.Ethernet;
        int tcpOffset = ipOffset + WireSizes.IPv4;
        ReadOnlySpan<byte> srcIp = buf.AsSpan(ipOffset + 12, 4);
        ReadOnlySpan<byte> dstIp = buf.AsSpan(ipOffset + 16, 4);

        ushort verification = ChecksumUtils.PseudoHeaderIPv4(
            srcIp, dstIp, IpProtocols.Tcp, buf.AsSpan(tcpOffset, total - tcpOffset));
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    /// <summary>The TCP checksum over the IPv6 pseudo-header read back from the frame verifies to zero.</summary>
    [Test]
    public async Task EthIPv6TcpHasValidTcpChecksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv6Layer ip6 = new(_SrcIpv6, _DstIpv6);
        TcpLayer tcp = new(1234, 80, flags: TcpFlags.PshAck);
        byte[] buf = new byte[eth.HeaderSize + ip6.HeaderSize + tcp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip6).Then(tcp).CreateWithFixedValues().Build(_Payload).MoveNext(buf,
            out int total);

        int ipOffset = WireSizes.Ethernet;
        int tcpOffset = ipOffset + WireSizes.IPv6;
        ReadOnlySpan<byte> srcIp = buf.AsSpan(ipOffset + 8, 16);
        ReadOnlySpan<byte> dstIp = buf.AsSpan(ipOffset + 24, 16);

        ushort verification = ChecksumUtils.PseudoHeaderIPv6(
            srcIp, dstIp, IpProtocols.Tcp, buf.AsSpan(tcpOffset, total - tcpOffset));
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    #endregion

    #region UDP checksum

    /// <summary>The UDP checksum over the IPv4 pseudo-header read back from the frame verifies to zero.</summary>
    [Test]
    public async Task EthIPv4UdpHasValidUdpChecksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        UdpLayer udp = new(5353, 5353);
        byte[] buf = new byte[eth.HeaderSize + ip.HeaderSize + udp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues().Build(_Payload).MoveNext(buf,
            out int total);

        int ipOffset = WireSizes.Ethernet;
        int udpOffset = ipOffset + WireSizes.IPv4;
        ReadOnlySpan<byte> srcIp = buf.AsSpan(ipOffset + 12, 4);
        ReadOnlySpan<byte> dstIp = buf.AsSpan(ipOffset + 16, 4);

        ushort verification = ChecksumUtils.PseudoHeaderIPv4(
            srcIp, dstIp, IpProtocols.Udp, buf.AsSpan(udpOffset, total - udpOffset));
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    #endregion

    #region ICMPv4 checksum

    /// <summary>The ICMPv4 checksum over the Echo message and payload verifies to zero.</summary>
    [Test]
    public async Task EthIPv4IcmpV4EchoHasValidChecksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        IcmpV4EchoLayer icmp = new(identifier: 1, sequenceNumber: 1);
        byte[] buf = new byte[eth.HeaderSize + ip.HeaderSize + icmp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(icmp).CreateWithFixedValues().Build(_Payload).MoveNext(buf,
            out int total);

        int icmpOffset = WireSizes.Ethernet + WireSizes.IPv4;
        ushort verification = ChecksumUtils.IPv4Header(buf.AsSpan(icmpOffset, total - icmpOffset));
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    #endregion

    #region ICMPv6 checksum

    /// <summary>The ICMPv6 checksum over the IPv6 pseudo-header and Echo message verifies to zero.</summary>
    [Test]
    public async Task EthIPv6IcmpV6EchoHasValidChecksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv6Layer ip6 = new(_SrcIpv6, _DstIpv6);
        IcmpV6EchoLayer icmp = new(identifier: 1, sequenceNumber: 1);
        byte[] buf = new byte[eth.HeaderSize + ip6.HeaderSize + icmp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip6).Then(icmp).CreateWithFixedValues().Build(_Payload).MoveNext(buf,
            out int total);

        int icmpOffset = WireSizes.Ethernet + WireSizes.IPv6;
        ReadOnlySpan<byte> srcIp = buf.AsSpan(WireSizes.Ethernet + 8, 16);
        ReadOnlySpan<byte> dstIp = buf.AsSpan(WireSizes.Ethernet + 24, 16);

        ushort verification = ChecksumUtils.PseudoHeaderIPv6(
            srcIp, dstIp, IpProtocols.IcmpV6, buf.AsSpan(icmpOffset, total - icmpOffset));
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    #endregion

    #region IPv4 TotalLength

    /// <summary>IPv4 TotalLength covers the IPv4 header, the TCP header and the payload (20 + 20 + 4).</summary>
    [Test]
    public async Task EthIPv4TcpHasCorrectTotalLength()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        TcpLayer tcp = new(1234, 80);
        byte[] buf = new byte[eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues().Build(_Payload).MoveNext(buf, out _);

        int ipOffset = WireSizes.Ethernet;
        ushort totalLength = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(ipOffset + 2, 2));
        // IP(20) + TCP(20) + payload(4)
        await Assert.That(totalLength).IsEqualTo((ushort)(WireSizes.IPv4 + WireSizes.Tcp + _Payload.Length));
    }

    #endregion
}
