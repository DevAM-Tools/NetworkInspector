// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Tests for <see cref="TcpLayerWithOptions"/> — DataOffset, checksum,
/// options presence, and urgent pointer support.
/// </summary>
internal sealed class TcpLayerWithOptionsTests
{
    #region Shared Ethernet/IPv4 fixture

    /// <summary>Destination MAC of the outer Ethernet header (AA:BB:CC:DD:EE:FF).</summary>
    private static readonly MacAddress _Dst = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Source MAC of the outer Ethernet header (00:11:22:33:44:55).</summary>
    private static readonly MacAddress _Src = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Ethernet layer every frame of this class starts with; 14 header bytes, so IPv4 starts at offset
    /// 14.</summary>
    /// <remarks>Initialized after <see cref="_Dst"/> and <see cref="_Src"/>, which it reads; keep this order.</remarks>
    private static readonly EthernetLayer _Eth = new(_Dst, _Src);

    /// <summary>IPv4 source address 192.168.0.1; also the source of the TCP pseudo-header checked below.</summary>
    private static readonly IPv4Address _SrcIp = new(0xC0A80001); // 192.168.0.1

    /// <summary>IPv4 destination address 192.168.0.2; also the destination of the TCP pseudo-header checked
    /// below.</summary>
    private static readonly IPv4Address _DstIp = new(0xC0A80002); // 192.168.0.2

    #endregion

    #region Header size

    /// <summary>A layer without options reports the fixed 20-byte TCP header size.</summary>
    [Test]
    public async Task EmptyOptionsHeaderSizeIs20()
    {
        TcpLayerWithOptions tcp = new(srcPort: 1234, dstPort: 80, opts: TcpOptions.Empty);
        await Assert.That(tcp.HeaderSize).IsEqualTo(WireSizes.Tcp); // 20
    }

    /// <summary>One 4-byte MSS option grows the header to 24 bytes.</summary>
    [Test]
    public async Task MssOptionHeaderSizeIs24()
    {
        TcpOptionsBuilder builder = new();
        builder.Mss(1460);
        TcpOptions opts = builder.Build();
        TcpLayerWithOptions tcp = new(srcPort: 1234, dstPort: 80, opts: opts);

        // MSS option = 4 bytes, padded to 4 = 4. 20 + 4 = 24
        await Assert.That(tcp.HeaderSize).IsEqualTo(24);
    }

    /// <summary>
    /// A second SYN option bundle (22 + 22 bytes) exceeds the 40-byte option area and throws
    /// <see cref="InvalidOperationException"/>.
    /// </summary>
    [Test]
    public async Task SynOptionsTwiceExceedsFortyBytesThrows()
    {
        // 22 option bytes + 22 more > the 40-byte option area (RFC 9293 §3.1).
        TcpOptionsBuilder builder = new();
        builder.SynOptions();

        await Assert.That(() => builder.SynOptions()).Throws<InvalidOperationException>();
    }

    /// <summary>
    /// Ten MSS options fill the 40-byte option area exactly (60-byte header), and an eleventh throws
    /// <see cref="InvalidOperationException"/>.
    /// </summary>
    [Test]
    public async Task TenMssOptionsFillTheFortyByteAreaExactly()
    {
        // Boundary: 10 × 4 = 40 bytes is legal and gives the maximum 60-byte header.
        TcpOptionsBuilder builder = new();
        for (int i = 0; i < 10; i++)
        {
            builder.Mss(1460);
        }

        TcpLayerWithOptions tcp = new(srcPort: 1234, dstPort: 80, opts: builder.Build());

        await Assert.That(tcp.HeaderSize).IsEqualTo(60);
        await Assert.That(() => builder.Mss(1460)).Throws<InvalidOperationException>();
    }

    /// <summary>The 22-byte SYN option bundle is padded to 24 bytes, giving a 44-byte header.</summary>
    [Test]
    public async Task SynOptionsHeaderSizeIs44()
    {
        // MSS(4) + SACKPermitted(2) + NOP+NOP+Timestamps(12) + NOP(1) + WindowScale(3) = 22 → padded to 24
        TcpOptionsBuilder builder = new();
        builder.SynOptions();
        TcpOptions opts = builder.Build();
        TcpLayerWithOptions tcp = new(srcPort: 1234, dstPort: 80, opts: opts);

        await Assert.That(tcp.HeaderSize).IsEqualTo(44);
    }

    #endregion

    #region DataOffset field

    /// <summary>A built frame without options carries Data Offset 5 (20 bytes) in the TCP header.</summary>
    [Test]
    public async Task EmptyOptionsDataOffsetIs5()
    {
        TcpLayerWithOptions tcp = new(srcPort: 1234, dstPort: 80, opts: TcpOptions.Empty);
        IPv4Layer ip = new(_SrcIp, _DstIp);
        byte[] buf = new byte[_Eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize];
        FB.FrameStack.Start(_Eth).Then(ip).Then(tcp).CreateWithFixedValues().Build([]).MoveNext(buf, out _);

        // DataOffset is upper 4 bits of bytes[12..13] in TCP header
        int tcpOffset = 14 + WireSizes.IPv4;
        byte dataOffsetNibble = (byte)(buf[tcpOffset + 12] >> 4);
        await Assert.That(dataOffsetNibble).IsEqualTo((byte)5); // 5 × 4 = 20 bytes
    }

    /// <summary>A built frame with one MSS option carries Data Offset 6 (24 bytes).</summary>
    [Test]
    public async Task MssOptionDataOffsetIs6()
    {
        // 20 + 4 = 24 bytes → DataOffset = 24/4 = 6
        TcpOptionsBuilder builder = new();
        builder.Mss(1460);
        TcpOptions opts = builder.Build();
        TcpLayerWithOptions tcp = new(srcPort: 1234, dstPort: 80, opts: opts);
        IPv4Layer ip = new(_SrcIp, _DstIp);
        byte[] buf = new byte[_Eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize];
        FB.FrameStack.Start(_Eth).Then(ip).Then(tcp).CreateWithFixedValues().Build([]).MoveNext(buf, out _);

        int tcpOffset = 14 + WireSizes.IPv4;
        byte dataOffsetNibble = (byte)(buf[tcpOffset + 12] >> 4);
        await Assert.That(dataOffsetNibble).IsEqualTo((byte)6);
    }

    /// <summary>A built frame with the SYN option bundle carries Data Offset 11 (44 bytes).</summary>
    [Test]
    public async Task SynOptionsDataOffsetIs11()
    {
        // 20 + 24 = 44 bytes → DataOffset = 44/4 = 11
        TcpOptionsBuilder builder = new();
        builder.SynOptions();
        TcpOptions opts = builder.Build();
        TcpLayerWithOptions tcp = new(srcPort: 1234, dstPort: 80, opts: opts);
        IPv4Layer ip = new(_SrcIp, _DstIp);
        byte[] buf = new byte[_Eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize];
        FB.FrameStack.Start(_Eth).Then(ip).Then(tcp).CreateWithFixedValues().Build([]).MoveNext(buf, out _);

        int tcpOffset = 14 + WireSizes.IPv4;
        byte dataOffsetNibble = (byte)(buf[tcpOffset + 12] >> 4);
        await Assert.That(dataOffsetNibble).IsEqualTo((byte)11);
    }

    #endregion

    #region Checksum

    /// <summary>Over a TCP header with options, the outer IPv4 header checksum verifies to zero.</summary>
    [Test]
    public async Task TcpWithOptionsIPv4ChecksumIsValid()
    {
        TcpOptionsBuilder builder = new();
        builder.SynOptions();
        TcpOptions opts = builder.Build();
        TcpLayerWithOptions tcp = new(srcPort: 12345, dstPort: 443, opts: opts);
        IPv4Layer ip = new(_SrcIp, _DstIp);
        byte[] payload = [1, 2, 3, 4];

        byte[] buf = new byte[_Eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize + payload.Length];
        FB.FrameStack.Start(_Eth).Then(ip).Then(tcp).CreateWithFixedValues().Build(payload).MoveNext(buf, out _);

        // Verify IPv4 header checksum
        int ipOffset = 14;
        ushort ipChecksum = ChecksumUtils.IPv4Header(buf.AsSpan(ipOffset, WireSizes.IPv4));
        await Assert.That(ipChecksum).IsEqualTo((ushort)0);
    }

    /// <summary>
    /// The TCP checksum over the IPv4 pseudo-header, the header with SYN options and a 4-byte payload verifies to zero.
    /// </summary>
    [Test]
    public async Task TcpWithOptionsTcpChecksumIsValid()
    {
        TcpOptionsBuilder builder = new();
        builder.SynOptions();
        TcpOptions opts = builder.Build();
        TcpLayerWithOptions tcp = new(srcPort: 12345, dstPort: 443, opts: opts);
        IPv4Layer ip = new(_SrcIp, _DstIp);
        byte[] payload = [0xDE, 0xAD, 0xBE, 0xEF];

        byte[] buf = new byte[_Eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize + payload.Length];
        FB.FrameStack.Start(_Eth).Then(ip).Then(tcp).CreateWithFixedValues().Build(payload).MoveNext(buf, out _);

        // Verify TCP checksum using pseudo-header
        int tcpOffset = 14 + WireSizes.IPv4;
        byte[] srcIpBytes = [0xC0, 0xA8, 0x00, 0x01];
        byte[] dstIpBytes = [0xC0, 0xA8, 0x00, 0x02];
        ushort checksum = ChecksumUtils.PseudoHeaderIPv4(
            srcIpBytes, dstIpBytes, IpProtocols.Tcp,
            buf.AsSpan(tcpOffset, buf.Length - tcpOffset));
        await Assert.That(checksum).IsEqualTo((ushort)0);
    }

    #endregion

    #region Urgent pointer

    /// <summary>An urgent pointer of 0x1234 appears big-endian at TCP header bytes 18–19.</summary>
    [Test]
    public async Task UrgentPointerWrittenToCorrectOffset()
    {
        TcpLayerWithOptions tcp = new(
            srcPort: 1234, dstPort: 80,
            opts: TcpOptions.Empty,
            flags: (byte)(TcpFlags.Ack | TcpFlags.Urg),
            urgentPointer: 0x1234);
        IPv4Layer ip = new(_SrcIp, _DstIp);
        byte[] buf = new byte[_Eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize];
        FB.FrameStack.Start(_Eth).Then(ip).Then(tcp).CreateWithFixedValues().Build([]).MoveNext(buf, out _);

        // TCP UrgentPointer at bytes 18-19 of the TCP header
        int tcpOffset = 14 + WireSizes.IPv4;
        ushort urg = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(tcpOffset + 18, 2));
        await Assert.That(urg).IsEqualTo((ushort)0x1234);
    }

    #endregion

    #region MSS option encoding

    /// <summary>An MSS of 1460 is written right after the fixed header as kind 2, length 4, value 1460
    /// big-endian.</summary>
    [Test]
    public async Task MssOptionValueEncodedCorrectly()
    {
        TcpOptionsBuilder builder = new();
        builder.Mss(1460);
        TcpOptions opts = builder.Build();
        TcpLayerWithOptions tcp = new(srcPort: 1234, dstPort: 80, opts: opts);
        IPv4Layer ip = new(_SrcIp, _DstIp);
        byte[] buf = new byte[_Eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize];
        FB.FrameStack.Start(_Eth).Then(ip).Then(tcp).CreateWithFixedValues().Build([]).MoveNext(buf, out _);

        // MSS option: kind(1) = 2, length(1) = 4, value(2) = MSS
        int tcpOffset = 14 + WireSizes.IPv4;
        int optionsStart = tcpOffset + WireSizes.Tcp;
        byte kind = buf[optionsStart];
        byte length = buf[optionsStart + 1];
        ushort value = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(optionsStart + 2, 2));

        await Assert.That(kind).IsEqualTo((byte)2); // MSS kind
        await Assert.That(length).IsEqualTo((byte)4);
        await Assert.That(value).IsEqualTo((ushort)1460);
    }

    #endregion
}
