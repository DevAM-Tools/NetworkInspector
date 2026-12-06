// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Tests for IPv6 extension header layers:
/// <see cref="IPv6HopByHopLayer"/>, <see cref="IPv6RoutingLayer"/>,
/// <see cref="IPv6DestinationOptionsLayer"/>, and <see cref="IPv6FragmentExtensionLayer"/>.
/// </summary>
internal sealed class IPv6ExtensionLayerTests
{
    #region Shared frame fixtures

    /// <summary>Destination MAC address of the Ethernet layer.</summary>
    private static readonly MacAddress _Dst = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Source MAC address of the Ethernet layer.</summary>
    private static readonly MacAddress _Src = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Outer Ethernet layer of every built frame (14-byte header).</summary>
    private static readonly EthernetLayer _Eth = new(_Dst, _Src);

    /// <summary>IPv6 source address 2001:db8::1.</summary>
    private static readonly IPv6Address _SrcIp6 = IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 1]);

    /// <summary>IPv6 destination address 2001:db8::2.</summary>
    private static readonly IPv6Address _DstIp6 = IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 2]);

    #endregion

    #region HopByHop

    /// <summary>A Hop-by-Hop header without options is one 8-octet unit.</summary>
    [Test]
    public async Task HopByHopEmptyHeaderSizeIs8()
    {
        IPv6HopByHopLayer hbh = new();
        await Assert.That(hbh.HeaderSize).IsEqualTo(8);
    }

    /// <summary>The Hop-by-Hop layer reports protocol number 0, the value its outer layer's Next Header
    /// receives.</summary>
    [Test]
    public async Task HopByHopEmptyProtocolTypeIs0()
    {
        IPv6HopByHopLayer hbh = new();
        await Assert.That(hbh.ProtocolType).IsEqualTo((ushort)0);
    }

    /// <summary>In Ethernet/IPv6/Hop-by-Hop/UDP the IPv6 Next Header byte is patched to 0.</summary>
    [Test]
    public async Task HopByHopEmptyIPv6NextHeaderIs0()
    {
        IPv6Layer ip6 = new(_SrcIp6, _DstIp6);
        IPv6HopByHopLayer hbh = new();
        UdpLayer udp = new(1234, 80);
        byte[] buf = new byte[_Eth.HeaderSize + ip6.HeaderSize + hbh.HeaderSize + udp.HeaderSize];
        FB.FrameStack.Start(_Eth).Then(ip6).Then(hbh).Then(udp).CreateWithFixedValues().Build([]).MoveNext(buf, out _);

        // IPv6 NextHeader at Ethernet(14) + IPv6_NextHeader_offset(6) = byte 20
        byte nextHeader = buf[14 + 6];
        await Assert.That(nextHeader).IsEqualTo((byte)0); // 0 = HopByHop
    }

    /// <summary>The Next Header byte of the Hop-by-Hop header is patched to UDP (17) when UDP follows it.</summary>
    [Test]
    public async Task HopByHopNextHeaderPatchedToUdpInExtensionHeader()
    {
        IPv6Layer ip6 = new(_SrcIp6, _DstIp6);
        IPv6HopByHopLayer hbh = new();
        UdpLayer udp = new(1234, 80);
        byte[] buf = new byte[_Eth.HeaderSize + ip6.HeaderSize + hbh.HeaderSize + udp.HeaderSize];
        FB.FrameStack.Start(_Eth).Then(ip6).Then(hbh).Then(udp).CreateWithFixedValues().Build([]).MoveNext(buf, out _);

        // HopByHop NextHeader is at byte 0 of the extension header
        int hbhOffset = 14 + WireSizes.IPv6;
        byte hbhNextHeader = buf[hbhOffset];
        await Assert.That(hbhNextHeader).IsEqualTo(IpProtocols.Udp); // UDP = 17
    }

    /// <summary>Three option bytes (2 + 3 = 5) pad the header to 8 bytes.</summary>
    [Test]
    public async Task HopByHopWithOptionsHeaderSizePaddedTo8()
    {
        // 3-byte option data → raw = 2 + 3 = 5 → padded to 8
        byte[] options = [1, 2, 3]; // NOP NOP NOP
        IPv6HopByHopLayer hbh = new(options);
        await Assert.That(hbh.HeaderSize).IsEqualTo(8);
    }

    /// <summary>Ten option bytes (2 + 10 = 12) pad the header to 16 bytes.</summary>
    [Test]
    public async Task HopByHopWithOptionsLargeDataHeaderSizeIs16()
    {
        // 10-byte option data → raw = 2 + 10 = 12 → padded to 16
        byte[] options = new byte[10];
        IPv6HopByHopLayer hbh = new(options);
        await Assert.That(hbh.HeaderSize).IsEqualTo(16);
    }

    /// <summary>
    /// Two builds into a reused 0xFF-filled buffer write HdrExtLen 0, the three option bytes and three zero padding
    /// bytes, so no residue of the buffer reaches the wire.
    /// </summary>
    [Test]
    public async Task HopByHopWithOptionsPaddingIsZeroInDirtyBuffer()
    {
        // 2 + 3 option bytes → 8-byte header: bytes 5..7 are padding.  The buffer is
        // pre-filled with 0xFF and reused, as a generation loop would do.
        IPv6Layer ip6 = new(_SrcIp6, _DstIp6);
        IPv6HopByHopLayer hbh = new(new byte[] { 1, 2, 3 });
        UdpLayer udp = new(1234, 80);
        byte[] buf = new byte[_Eth.HeaderSize + ip6.HeaderSize + hbh.HeaderSize + udp.HeaderSize];
        buf.AsSpan().Fill(0xFF);

        bool first = FB.FrameStack.Start(_Eth).Then(ip6).Then(hbh).Then(udp).CreateWithFixedValues().Build([]).MoveNext(
            buf, out _);
        bool second = FB.FrameStack.Start(_Eth).Then(ip6).Then(hbh).Then(udp).CreateWithFixedValues().Build([])
            .MoveNext(buf, out _);

        int hbhOffset = 14 + WireSizes.IPv6;
        await Assert.That(first).IsTrue();
        await Assert.That(second).IsTrue();
        await Assert.That(buf[hbhOffset + 1]).IsEqualTo((byte)0);
        await Assert.That(buf.AsSpan(hbhOffset + 2, 3).SequenceEqual(new byte[] { 1, 2, 3 })).IsTrue();
        await Assert.That(buf.AsSpan(hbhOffset + 5, 3).SequenceEqual(new byte[3])).IsTrue();
    }

    /// <summary>One option byte above <see cref="IPv6HopByHopLayer.MaxOptionBytes"/> throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task HopByHopOptionsAbove2046Throws()
    {
        byte[] options = new byte[IPv6HopByHopLayer.MaxOptionBytes + 1];

        await Assert.That(() => new IPv6HopByHopLayer(options)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Exactly <see cref="IPv6HopByHopLayer.MaxOptionBytes"/> option bytes give a 2048-byte header with
    /// HdrExtLen 255.</summary>
    [Test]
    public async Task HopByHopOptionsAt2046BuildWithMaximumHdrExtLen()
    {
        IPv6HopByHopLayer hbh = new(new byte[IPv6HopByHopLayer.MaxOptionBytes]);
        byte[] header = new byte[hbh.HeaderSize];

        hbh.WriteHeader(header);

        await Assert.That(hbh.HeaderSize).IsEqualTo(2048);
        await Assert.That(header[1]).IsEqualTo((byte)255);
    }

    #endregion

    #region Routing

    /// <summary>A Type 2 routing header with a 16-byte home address is 24 bytes long.</summary>
    [Test]
    public async Task RoutingType2HeaderSizeIs24()
    {
        byte[] homeAddr = new byte[16];
        IPv6RoutingLayer rt = new(homeAddress: homeAddr);
        // 8 bytes fixed + 16 bytes home address = 24, already 8-byte aligned
        await Assert.That(rt.HeaderSize).IsEqualTo(24);
    }

    /// <summary>The routing layer reports protocol number 43.</summary>
    [Test]
    public async Task RoutingType2ProtocolTypeIs43()
    {
        byte[] homeAddr = new byte[16];
        IPv6RoutingLayer rt = new(homeAddress: homeAddr);
        await Assert.That(rt.ProtocolType).IsEqualTo((ushort)43);
    }

    /// <summary>In Ethernet/IPv6/Routing/UDP the IPv6 Next Header byte is patched to 43.</summary>
    [Test]
    public async Task RoutingType2IPv6NextHeaderIs43()
    {
        IPv6Layer ip6 = new(_SrcIp6, _DstIp6);
        byte[] homeAddr = new byte[16];
        IPv6RoutingLayer rt = new(homeAddress: homeAddr);
        UdpLayer udp = new(1234, 80);
        byte[] buf = new byte[_Eth.HeaderSize + ip6.HeaderSize + rt.HeaderSize + udp.HeaderSize];
        FB.FrameStack.Start(_Eth).Then(ip6).Then(rt).Then(udp).CreateWithFixedValues().Build([]).MoveNext(buf, out _);

        byte nextHeader = buf[14 + 6];
        await Assert.That(nextHeader).IsEqualTo((byte)43); // Routing
    }

    /// <summary>
    /// The 4 fixed bytes plus the type-specific data must fill whole 8-octet units (RFC 8200 §4.4); a
    /// misfit is rejected instead of padded, because padding would shift the caller's layout.
    /// </summary>
    /// <param name="dataLength">Type-specific data length that leaves a partial unit.</param>
    [Test]
    [Arguments(0)]
    [Arguments(5)]
    [Arguments(8)]
    [Arguments(2043)]
    public async Task RoutingGenericDataNotFillingWholeUnitsThrows(int dataLength)
    {
        byte[] data = new byte[dataLength];

        ArgumentException? error = await Assert.That(
            () => new IPv6RoutingLayer(routingType: 4, segmentsLeft: 0, typeSpecificData: data))
            .Throws<ArgumentException>();

        await Assert.That(error!.ParamName).IsEqualTo("typeSpecificData"); // non-null: Throws asserted above
    }

    /// <summary>The header is 4 fixed bytes plus the data; 4 and 12 data bytes are the first fitting sizes.</summary>
    /// <param name="dataLength">Type-specific data length.</param>
    /// <param name="expectedSize">Expected header size.</param>
    [Test]
    [Arguments(4, 8)]
    [Arguments(12, 16)]
    [Arguments(20, 24)]
    public async Task RoutingGenericHeaderSizeIsFourPlusData(int dataLength, int expectedSize)
    {
        IPv6RoutingLayer rt = new(routingType: 4, segmentsLeft: 0, typeSpecificData: new byte[dataLength]);

        await Assert.That(rt.HeaderSize).IsEqualTo(expectedSize);
    }

    /// <summary>
    /// A Segment Routing Header (Type 4) built through the generic constructor keeps its
    /// LastEntry/Flags/Tag word at wire bytes 4..7 and SegmentList[0] at 8..23 (RFC 8754 §2).
    /// </summary>
    [Test]
    public async Task RoutingGenericDataStartsAtByteFour()
    {
        byte[] srh = new byte[20];
        for (int i = 0; i < srh.Length; i++)
        {
            srh[i] = (byte)(0xA0 + i);
        }

        IPv6RoutingLayer rt = new(routingType: 4, segmentsLeft: 1, typeSpecificData: srh);
        byte[] header = new byte[rt.HeaderSize];
        rt.WriteHeader(header);

        await Assert.That(rt.HeaderSize).IsEqualTo(24);
        await Assert.That(header[1]).IsEqualTo((byte)2);
        await Assert.That(header[2]).IsEqualTo((byte)4);
        await Assert.That(header[3]).IsEqualTo((byte)1);
        await Assert.That(header.AsSpan(4).SequenceEqual(srh)).IsTrue();
    }

    /// <summary>The minimal form writes 4 zero bytes after the fixed part and is one 8-octet unit.</summary>
    [Test]
    public async Task RoutingMinimalFormWritesZeroWordAfterFixedPart()
    {
        IPv6RoutingLayer rt = new();
        byte[] header = [.. Enumerable.Repeat((byte)0xEE, 8)];

        rt.WriteHeader(header);

        await Assert.That(header[1]).IsEqualTo((byte)0);
        await Assert.That(header.AsSpan(4, 4).SequenceEqual(new byte[4])).IsTrue();
    }

    /// <summary>2045 type-specific data bytes, one above the 2044 that fit a 2048-byte header, throw
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task RoutingDataAboveMaximumThrows()
    {
        // 2045 = one above the 2044 bytes that fit after the 4-byte fixed part of a 2048-byte header.
        byte[] data = new byte[2045];

        await Assert.That(() => new IPv6RoutingLayer(routingType: 0, segmentsLeft: 0, typeSpecificData: data))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>2044 type-specific data bytes give a 2048-byte header with HdrExtLen 255.</summary>
    [Test]
    public async Task RoutingDataAtMaximumBuildsWithMaximumHdrExtLen()
    {
        // 2044 data bytes: 4 + 2044 = 2048, the largest header HdrExtLen 255 describes.
        IPv6RoutingLayer rt = new(routingType: 0, segmentsLeft: 0, typeSpecificData: new byte[2044]);
        byte[] header = new byte[rt.HeaderSize];

        rt.WriteHeader(header);

        await Assert.That(rt.HeaderSize).IsEqualTo(2048);
        await Assert.That(header[1]).IsEqualTo((byte)255);
    }

    /// <summary>
    /// <see cref="IPv6RoutingLayer.CreateType2"/> writes RoutingType 2, HdrExtLen 2, SegmentsLeft 1,
    /// 4 reserved zero bytes and the home address at 8..23 (RFC 6275 §6.4), the same bytes as the
    /// byte-based Type 2 constructor.
    /// </summary>
    [Test]
    public async Task RoutingCreateType2WritesHomeAddressAtByteEight()
    {
        IPv6RoutingLayer typed = IPv6RoutingLayer.CreateType2(_HomeIp6);
        IPv6RoutingLayer bytes = new(homeAddress: _HomeIp6Bytes);
        byte[] typedHeader = new byte[typed.HeaderSize];
        byte[] bytesHeader = new byte[bytes.HeaderSize];

        typed.WriteHeader(typedHeader);
        bytes.WriteHeader(bytesHeader);

        await Assert.That(typed.HeaderSize).IsEqualTo(24);
        await Assert.That(typedHeader[1]).IsEqualTo((byte)2);
        await Assert.That(typedHeader[2]).IsEqualTo((byte)2);
        await Assert.That(typedHeader[3]).IsEqualTo((byte)1);
        await Assert.That(typedHeader.AsSpan(4, 4).SequenceEqual(new byte[4])).IsTrue();
        await Assert.That(typedHeader.AsSpan(8, 16).SequenceEqual(_HomeIp6Bytes)).IsTrue();
        await Assert.That(bytesHeader.AsSpan().SequenceEqual(typedHeader)).IsTrue();
    }

    /// <summary><see cref="IPv6RoutingLayer.CreateType2"/> writes the Segments Left value it is given.</summary>
    [Test]
    public async Task RoutingCreateType2KeepsSegmentsLeft()
    {
        IPv6RoutingLayer rt = IPv6RoutingLayer.CreateType2(_HomeIp6, segmentsLeft: 0);
        byte[] header = new byte[rt.HeaderSize];

        rt.WriteHeader(header);

        await Assert.That(header[3]).IsEqualTo((byte)0);
    }

    /// <summary>The byte-based Type 2 constructor rejects a home address that is not 16 bytes.</summary>
    /// <param name="length">Home address length.</param>
    [Test]
    [Arguments(0)]
    [Arguments(15)]
    [Arguments(17)]
    public async Task RoutingType2HomeAddressNotSixteenBytesThrows(int length)
    {
        byte[] home = new byte[length];

        ArgumentException? error = await Assert.That(() => new IPv6RoutingLayer(homeAddress: home))
            .Throws<ArgumentException>();

        await Assert.That(error!.ParamName).IsEqualTo("homeAddress"); // non-null: Throws asserted above
    }

    #endregion

    #region Routing pseudo-header

    /// <summary>
    /// With segments left the UDP checksum covers the final destination of the routing header, not
    /// the IPv6 Destination Address (RFC 8200 §8.1): Type 0 (last address), Type 2 (home address) and
    /// Type 4 (SegmentList[0]).
    /// </summary>
    /// <param name="routingType">Routing type under test.</param>
    [Test]
    [Arguments((byte)0)]
    [Arguments((byte)2)]
    [Arguments((byte)4)]
    public async Task RoutingWithSegmentsLeftUsesFinalDestinationInUdpChecksum(byte routingType)
    {
        IPv6RoutingLayer rt = _RoutingWithFinalDestination(routingType, segmentsLeft: 1);

        (byte[] frame, int udpOffset) = _BuildIPv6RoutingUdp(rt);

        await Assert.That(_ReadUdpChecksum(frame, udpOffset))
            .IsEqualTo(_ExpectedUdpChecksum(frame, udpOffset, _HomeIp6Bytes));
    }

    /// <summary>Without segments left the IPv6 Destination Address is the final destination.</summary>
    [Test]
    public async Task RoutingWithoutSegmentsLeftKeepsIPv6DestinationInUdpChecksum()
    {
        IPv6RoutingLayer rt = _RoutingWithFinalDestination(routingType: 4, segmentsLeft: 0);

        (byte[] frame, int udpOffset) = _BuildIPv6RoutingUdp(rt);

        await Assert.That(_ReadUdpChecksum(frame, udpOffset))
            .IsEqualTo(_ExpectedUdpChecksum(frame, udpOffset, _DstIp6Bytes));
    }

    /// <summary>
    /// A routing type without a known final-destination layout (3), a Type 0 header too short for an
    /// address and a Type 2 header of the wrong size keep the IPv6 Destination Address.
    /// </summary>
    /// <param name="routingType">Routing type.</param>
    /// <param name="dataLength">Type-specific data length.</param>
    [Test]
    [Arguments((byte)3, 20)]
    [Arguments((byte)0, 4)]
    [Arguments((byte)2, 36)]
    [Arguments((byte)4, 4)]
    public async Task RoutingWithoutKnownFinalDestinationKeepsIPv6Destination(byte routingType, int dataLength)
    {
        IPv6RoutingLayer rt = new(routingType, segmentsLeft: 1, typeSpecificData: new byte[dataLength]);

        (byte[] frame, int udpOffset) = _BuildIPv6RoutingUdp(rt);

        await Assert.That(_ReadUdpChecksum(frame, udpOffset))
            .IsEqualTo(_ExpectedUdpChecksum(frame, udpOffset, _DstIp6Bytes));
    }

    /// <summary>
    /// A routing header placed on IPv4 does not touch the IPv4 pseudo-header: the UDP checksum covers
    /// the IPv4 addresses.
    /// </summary>
    [Test]
    public async Task RoutingOverIPv4KeepsIPv4PseudoHeader()
    {
        IPv4Address src = new(0x0A000001);
        IPv4Address dst = new(0x0A000002);
        IPv6RoutingLayer rt = IPv6RoutingLayer.CreateType2(_HomeIp6);
        UdpLayer udp = new(1234, 5678);
        byte[] frame = new byte[_Eth.HeaderSize + 20 + rt.HeaderSize + udp.HeaderSize + 3];
        bool wrote = FB.FrameStack.Start(_Eth).Then(new IPv4Layer(src, dst)).Then(rt).Then(udp).CreateWithFixedValues()
            .Build([1, 2, 3]).MoveNext(frame, out _);
        int udpOffset = _Eth.HeaderSize + 20 + rt.HeaderSize;
        byte[] segment = frame.AsSpan(udpOffset).ToArray();
        segment[6] = 0;
        segment[7] = 0;
        ushort expected = ChecksumUtils.PseudoHeaderIPv4([10, 0, 0, 1], [10, 0, 0, 2], IpProtocols.Udp, segment);

        await Assert.That(wrote).IsTrue();
        await Assert.That(_ReadUdpChecksum(frame, udpOffset)).IsEqualTo(expected);
    }

    /// <summary>
    /// tshark validates the UDP checksum of a Type 2 and a Type 4 routing header with segments left,
    /// which it computes over the final destination (RFC 8200 §8.1).
    /// </summary>
    [Test]
    [NotInParallel(nameof(RoutingWithSegmentsLeftPassesTsharkUdpChecksum))]
    public async Task RoutingWithSegmentsLeftPassesTsharkUdpChecksum()
    {
        TsharkVerifier.RequireAvailable();
        List<byte[]> frames =
        [
            _BuildIPv6RoutingUdp(_RoutingWithFinalDestination(routingType: 2, segmentsLeft: 1)).Frame,
            _BuildIPv6RoutingUdp(_RoutingWithFinalDestination(routingType: 4, segmentsLeft: 1)).Frame,
        ];

        List<string?[]> rows = TsharkVerifier.GetFieldValuesPerPacket(frames, ["udp.checksum.status"]);

        await Assert.That(rows.Count).IsEqualTo(frames.Count);
        await Assert.That(rows[0][0]).IsEqualTo("2");
        await Assert.That(rows[1][0]).IsEqualTo("2");
    }

    /// <summary>Home / final destination address used by the routing pseudo-header tests (2001:db8::99).</summary>
    private static readonly byte[] _HomeIp6Bytes = [0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x99];

    /// <summary><see cref="_HomeIp6Bytes"/> as an address.</summary>
    private static readonly IPv6Address _HomeIp6 = IPv6Address.FromBytes(_HomeIp6Bytes);

    /// <summary>The IPv6 Destination Address of the routing tests as bytes (2001:db8::2).</summary>
    private static readonly byte[] _DstIp6Bytes = [0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2];

    /// <summary>
    /// Builds a routing header of <paramref name="routingType"/> whose final destination is
    /// <see cref="_HomeIp6Bytes"/>: Type 0 lists an intermediate address and then the final one,
    /// Type 2 carries it as home address, Type 4 as SegmentList[0] followed by one more segment.
    /// </summary>
    /// <param name="routingType">0, 2 or 4.</param>
    /// <param name="segmentsLeft">Segments Left value.</param>
    /// <returns>The routing layer.</returns>
    private static IPv6RoutingLayer _RoutingWithFinalDestination(byte routingType, byte segmentsLeft)
    {
        if (routingType == 2)
        {
            return IPv6RoutingLayer.CreateType2(_HomeIp6, segmentsLeft);
        }

        // 4-byte word, then two addresses: Type 0 lists the final one last, Type 4 first.
        byte[] data = new byte[36];
        byte[] other = [0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x55];
        int finalAt = routingType == 0
            ? 20
            : 4;
        int otherAt = routingType == 0
            ? 4
            : 20;
        _HomeIp6Bytes.CopyTo(data, finalAt);
        other.CopyTo(data, otherAt);
        if (routingType == 4)
        {
            data[0] = 1; // LastEntry: index of the last SegmentList entry
        }

        return new IPv6RoutingLayer(routingType, segmentsLeft, data);
    }

    /// <summary>Builds Ethernet, IPv6, <paramref name="rt"/> and UDP with an 11-byte payload.</summary>
    /// <param name="rt">Routing header under test.</param>
    /// <returns>The frame and the UDP header offset.</returns>
    private static (byte[] Frame, int UdpOffset) _BuildIPv6RoutingUdp(IPv6RoutingLayer rt)
    {
        IPv6Layer ip6 = new(_SrcIp6, _DstIp6);
        UdpLayer udp = new(1234, 5678);
        byte[] payload = [.. "routing-hdr"u8];
        byte[] frame = new byte[_Eth.HeaderSize + ip6.HeaderSize + rt.HeaderSize + udp.HeaderSize + payload.Length];
        bool wrote = FB.FrameStack.Start(_Eth).Then(ip6).Then(rt).Then(udp).CreateWithFixedValues().Build(payload)
            .MoveNext(frame, out _);
        if (!wrote)
        {
            throw new InvalidOperationException("The routing test frame was not built.");
        }

        return (frame, _Eth.HeaderSize + ip6.HeaderSize + rt.HeaderSize);
    }

    /// <summary>Reads the UDP checksum of <paramref name="frame"/>.</summary>
    /// <param name="frame">Frame bytes.</param>
    /// <param name="udpOffset">UDP header offset.</param>
    /// <returns>The checksum field.</returns>
    private static ushort _ReadUdpChecksum(byte[] frame, int udpOffset)
        => BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(udpOffset + 6, 2));

    /// <summary>
    /// Computes the UDP checksum over the IPv6 pseudo-header with the frame's source address and
    /// <paramref name="destination"/>, the way a receiver at the final destination verifies it.
    /// </summary>
    /// <param name="frame">Frame bytes; its UDP checksum field is read as zero.</param>
    /// <param name="udpOffset">UDP header offset.</param>
    /// <param name="destination">Pseudo-header destination address.</param>
    /// <returns>The expected checksum (0 mapped to 0xFFFF, RFC 768).</returns>
    private static ushort _ExpectedUdpChecksum(byte[] frame, int udpOffset, byte[] destination)
    {
        byte[] segment = frame.AsSpan(udpOffset).ToArray();
        segment[6] = 0;
        segment[7] = 0;
        byte[] source = frame.AsSpan(_Eth.HeaderSize + 8, 16).ToArray();
        ushort checksum = ChecksumUtils.PseudoHeaderIPv6(source, destination, IpProtocols.Udp, segment);
        return checksum == 0
            ? (ushort)0xFFFF
            : checksum;
    }

    #endregion

    #region DestinationOptions

    /// <summary>A Destination Options header without options is one 8-octet unit.</summary>
    [Test]
    public async Task DestinationOptionsEmptyHeaderSizeIs8()
    {
        IPv6DestinationOptionsLayer dst = new();
        await Assert.That(dst.HeaderSize).IsEqualTo(8);
    }

    /// <summary>The Destination Options layer reports protocol number 60.</summary>
    [Test]
    public async Task DestinationOptionsEmptyProtocolTypeIs60()
    {
        IPv6DestinationOptionsLayer dst = new();
        await Assert.That(dst.ProtocolType).IsEqualTo((ushort)60);
    }

    /// <summary>In Ethernet/IPv6/Destination Options/UDP the IPv6 Next Header byte is patched to 60.</summary>
    [Test]
    public async Task DestinationOptionsIPv6NextHeaderIs60()
    {
        IPv6Layer ip6 = new(_SrcIp6, _DstIp6);
        IPv6DestinationOptionsLayer dst = new();
        UdpLayer udp = new(1234, 80);
        byte[] buf = new byte[_Eth.HeaderSize + ip6.HeaderSize + dst.HeaderSize + udp.HeaderSize];
        FB.FrameStack.Start(_Eth).Then(ip6).Then(dst).Then(udp).CreateWithFixedValues().Build([]).MoveNext(buf, out _);

        byte nextHeader = buf[14 + 6];
        await Assert.That(nextHeader).IsEqualTo((byte)60); // Destination Options
    }

    /// <summary>The Next Header byte of the Destination Options header is patched to TCP (6) when TCP follows
    /// it.</summary>
    [Test]
    public async Task DestinationOptionsNextHeaderPatchedToTcpInExtensionHeader()
    {
        IPv6Layer ip6 = new(_SrcIp6, _DstIp6);
        IPv6DestinationOptionsLayer dst = new();
        TcpLayer tcp = new(1234, 80);
        byte[] buf = new byte[_Eth.HeaderSize + ip6.HeaderSize + dst.HeaderSize + tcp.HeaderSize];
        FB.FrameStack.Start(_Eth).Then(ip6).Then(dst).Then(tcp).CreateWithFixedValues().Build([]).MoveNext(buf, out _);

        // DestinationOptions NextHeader at byte 0 of ext header
        int dstOffset = 14 + WireSizes.IPv6;
        byte dstNextHeader = buf[dstOffset];
        await Assert.That(dstNextHeader).IsEqualTo(IpProtocols.Tcp); // TCP = 6
    }

    #endregion

    #region Chained extension headers

    /// <summary>IPv6/Hop-by-Hop/Routing/UDP chains the Next Header values 0 → 43 → 17 through every header.</summary>
    [Test]
    public async Task HopByHopThenRoutingNextHeaderChainIsCorrect()
    {
        IPv6Layer ip6 = new(_SrcIp6, _DstIp6);
        IPv6HopByHopLayer hbh = new();
        byte[] homeAddr = new byte[16];
        IPv6RoutingLayer rt = new(homeAddress: homeAddr);
        UdpLayer udp = new(1234, 80);

        byte[] buf = new byte[_Eth.HeaderSize + ip6.HeaderSize + hbh.HeaderSize + rt.HeaderSize + udp.HeaderSize];
        bool _ok = FB.FrameStack.Start(_Eth).Then(ip6).Then(hbh).Then(rt).Then(udp)
            .CreateWithFixedValues().Build([]).MoveNext(buf, out _);

        await Assert.That(_ok).IsTrue();

        // IPv6 NextHeader should be 0 (HopByHop)
        byte ip6NextHeader = buf[14 + 6];
        await Assert.That(ip6NextHeader).IsEqualTo((byte)0);

        // HopByHop NextHeader should be 43 (Routing)
        int hbhOffset = 14 + WireSizes.IPv6;
        byte hbhNextHeader = buf[hbhOffset];
        await Assert.That(hbhNextHeader).IsEqualTo((byte)43);

        // Routing NextHeader should be 17 (UDP)
        int rtOffset = hbhOffset + hbh.HeaderSize;
        byte rtNextHeader = buf[rtOffset];
        await Assert.That(rtNextHeader).IsEqualTo(IpProtocols.Udp);
    }

    /// <summary>A TCP segment behind a Destination Options header carries a checksum that verifies to 0 over the IPv6
    /// pseudo-header.</summary>
    [Test]
    public async Task DestinationOptionsThenTcpTcpChecksumIsValid()
    {
        IPv6Layer ip6 = new(_SrcIp6, _DstIp6);
        IPv6DestinationOptionsLayer dst = new();
        TcpLayer tcp = new(srcPort: 12345, dstPort: 443);
        byte[] payload = [0x01, 0x02, 0x03, 0x04];

        byte[] buf = new byte[_Eth.HeaderSize + ip6.HeaderSize + dst.HeaderSize + tcp.HeaderSize + payload.Length];
        FB.FrameStack.Start(_Eth).Then(ip6).Then(dst).Then(tcp).CreateWithFixedValues().Build(payload).MoveNext(buf,
            out _);

        // Verify TCP checksum (should be 0 after verification = valid)
        int tcpOffset = 14 + WireSizes.IPv6 + dst.HeaderSize;
        ushort verification = ChecksumUtils.PseudoHeaderIPv6(
            _SrcIp6.ToBytesArray(), _DstIp6.ToBytesArray(), IpProtocols.Tcp,
            buf.AsSpan(tcpOffset, buf.Length - tcpOffset));
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    #endregion

    #region FragmentExt

    /// <summary>The Fragment extension header is 8 bytes long.</summary>
    [Test]
    public async Task FragmentExtHeaderSizeIs8()
    {
        IPv6FragmentExtensionLayer frag = new(identification: 42);
        await Assert.That(frag.HeaderSize).IsEqualTo(8);
    }

    /// <summary>The Fragment extension layer reports protocol number 44.</summary>
    [Test]
    public async Task FragmentExtProtocolTypeIs44()
    {
        IPv6FragmentExtensionLayer frag = new(identification: 1);
        await Assert.That(frag.ProtocolType).IsEqualTo((ushort)44);
    }

    /// <summary><see cref="IPv6FragmentExtensionLayer.PatchFragmentHeader"/> with <c>moreFragments: true</c> sets the M
    /// bit (bit 0 of byte 3).</summary>
    [Test]
    public async Task FragmentExtMFlagSetInWireFormat()
    {
        IPv6Layer ip6 = new(_SrcIp6, _DstIp6);
        IPv6FragmentExtensionLayer frag = new(identification: 1);
        byte[] payload = [1, 2, 3, 4];
        byte[] buf = new byte[_Eth.HeaderSize + ip6.HeaderSize + frag.HeaderSize + payload.Length];
        FB.FrameStack.Start(_Eth).Then(ip6).Then(frag).CreateWithFixedValues().Build(payload).MoveNext(buf, out _);

        // Simulate what the fragmentation iterator does: patch the More Fragments
        // flag via PatchFragmentHeader, which is the method the FrameSequence calls
        // on each emitted fragment.
        int fragOffset = 14 + WireSizes.IPv6;
        frag.PatchFragmentHeader(buf, fragOffset, frag.HeaderSize, fragmentPayloadOffset: 0, moreFragments: true);

        // Fragment extension header: bytes 0-7; M flag is bit 0 of byte 3.
        byte mBit = (byte)(buf[fragOffset + 3] & 0x01);
        await Assert.That(mBit).IsEqualTo((byte)1);
    }

    /// <summary>Identification 0xDEADBEEF is written big-endian into bytes 4–7 of the Fragment header.</summary>
    [Test]
    public async Task FragmentExtIdentificationWrittenBigEndian()
    {
        IPv6Layer ip6 = new(_SrcIp6, _DstIp6);
        uint id = 0xDEADBEEF;
        IPv6FragmentExtensionLayer frag = new(identification: id);
        byte[] payload = [1, 2, 3, 4];
        byte[] buf = new byte[_Eth.HeaderSize + ip6.HeaderSize + frag.HeaderSize + payload.Length];
        FB.FrameStack.Start(_Eth).Then(ip6).Then(frag).CreateWithFixedValues().Build(payload).MoveNext(buf, out _);

        int fragOffset = 14 + WireSizes.IPv6;
        uint writtenId = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(fragOffset + 4, 4));
        await Assert.That(writtenId).IsEqualTo(id);
    }

    #endregion
}
