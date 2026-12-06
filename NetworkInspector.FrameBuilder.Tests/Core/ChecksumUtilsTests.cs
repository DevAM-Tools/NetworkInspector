// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Tests for <see cref="ChecksumUtils"/> — verifying RFC 1071 one's complement,
/// IPv4 header checksum, and pseudo-header checksum computations.
/// </summary>
internal sealed class ChecksumUtilsTests
{
    #region Known values

    /// <summary>The checksum of no data is the complement of a zero sum, <c>0xFFFF</c>.</summary>
    [Test]
    public async Task OnesComplementEmptyDataReturnsFFFF()
    {
        ushort result = ChecksumUtils.OnesComplement(ReadOnlySpan<byte>.Empty);
        // One's complement of 0 = ~0 = 0xFFFF
        await Assert.That(result).IsEqualTo((ushort)0xFFFF);
    }

    /// <summary>A single byte <c>0x01</c> counts as the high byte of a word (<c>0x0100</c>), giving
    /// <c>0xFEFF</c>.</summary>
    [Test]
    public async Task OnesComplementSingleByteTreatsAsHighByte()
    {
        // Single byte 0x01 → sum = 0x0100, ~sum = 0xFEFF
        byte[] data = [0x01];
        ushort result = ChecksumUtils.OnesComplement(data);
        await Assert.That(result).IsEqualTo((ushort)0xFEFF);
    }

    /// <summary>The eight-byte example of RFC 1071 §3 yields the checksum <c>0x220D</c>.</summary>
    [Test]
    public async Task OnesComplementRFC1071Example()
    {
        // RFC 1071 example: checksum of "00 01 f2 03 f4 f5 f6 f7" = 0x220D
        byte[] data = [0x00, 0x01, 0xF2, 0x03, 0xF4, 0xF5, 0xF6, 0xF7];
        ushort result = ChecksumUtils.OnesComplement(data);
        await Assert.That(result).IsEqualTo((ushort)0x220D);
    }

    /// <summary>
    /// The IPv4 header checksum of a 20-byte header with a zero checksum field, written back into the header, makes
    /// the recomputed checksum 0.
    /// </summary>
    [Test]
    public async Task IPv4HeaderKnownGoodPacketChecksumCorrect()
    {
        // A known IPv4 header (20 bytes) with checksum zeroed:
        // Version=4, IHL=5, DSCP/ECN=0, TotalLen=40, Id=0x1234,
        // Flags=0x4000(DF), TTL=64, Proto=6(TCP), Checksum=0x0000,
        // Src=192.168.1.1 (0xC0A80101), Dst=10.0.0.1 (0x0A000001)
        byte[] header =
        [
            0x45, 0x00, 0x00, 0x28, // Ver+IHL, DSCP/ECN, TotalLength=40
            0x12, 0x34, 0x40, 0x00, // ID=0x1234, Flags=DF, FragOff=0
            0x40, 0x06, 0x00, 0x00, // TTL=64, Proto=TCP, Checksum=0
            0xC0, 0xA8, 0x01, 0x01, // Src=192.168.1.1
            0x0A, 0x00, 0x00, 0x01, // Dst=10.0.0.1
        ];

        ushort checksum = ChecksumUtils.IPv4Header(header);

        // Write the checksum back and recalculate — should be 0
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(10, 2), checksum);
        ushort verification = ChecksumUtils.IPv4Header(header);
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    /// <summary>
    /// The IPv4 pseudo-header checksum of an 8-byte UDP segment, written into its checksum field, makes the
    /// recomputed checksum 0.
    /// </summary>
    [Test]
    public async Task PseudoHeaderIPv4KnownValuesProducesValidChecksum()
    {
        byte[] srcIp = [192, 168, 1, 1];
        byte[] dstIp = [192, 168, 1, 2];

        // Minimal UDP segment: SrcPort=1234, DstPort=80, Length=8, Checksum=0
        byte[] segment =
        [
            0x04, 0xD2, 0x00, 0x50, // SrcPort=1234, DstPort=80
            0x00, 0x08, 0x00, 0x00, // Length=8, Checksum=0
        ];

        ushort checksum = ChecksumUtils.PseudoHeaderIPv4(srcIp, dstIp, IpProtocols.Udp, segment);

        // Write checksum back and verify: recompute should be 0
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(6, 2), checksum);
        ushort verification = ChecksumUtils.PseudoHeaderIPv4(srcIp, dstIp, IpProtocols.Udp, segment);
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    /// <summary>
    /// The IPv6 pseudo-header checksum over 16-byte addresses and an 8-byte UDP segment, written into its checksum
    /// field, makes the recomputed checksum 0.
    /// </summary>
    [Test]
    public async Task PseudoHeaderIPv6Produces16ByteAddressChecksum()
    {
        byte[] srcIp = [0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1];
        byte[] dstIp = [0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2];

        // Minimal UDP segment
        byte[] segment =
        [
            0x04, 0xD2, 0x00, 0x50,
            0x00, 0x08, 0x00, 0x00,
        ];

        ushort checksum = ChecksumUtils.PseudoHeaderIPv6(srcIp, dstIp, IpProtocols.Udp, segment);

        // Verify by re-computing after writing checksum
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(6, 2), checksum);
        ushort verification = ChecksumUtils.PseudoHeaderIPv6(srcIp, dstIp, IpProtocols.Udp, segment);
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    /// <summary>A trailing odd byte is padded as a high byte and the carry is folded: <c>FF FF 01</c> yields
    /// <c>0xFEFF</c>.</summary>
    [Test]
    public async Task OnesComplementOddLengthHandlesTrailingByte()
    {
        // 3 bytes: 0xFF, 0xFF, 0x01 → sum = 0xFFFF + 0x0100 = 0x100FF, fold = 0x0100, ~0x0100 = 0xFEFF
        byte[] data = [0xFF, 0xFF, 0x01];
        ushort result = ChecksumUtils.OnesComplement(data);
        await Assert.That(result).IsEqualTo((ushort)0xFEFF);
    }

    #endregion

    #region Vector and chunk paths against the reference

    /// <summary>
    /// Verifies that the SIMD-accelerated checksum produces identical results to
    /// a reference scalar implementation across a range of data lengths.
    /// This exercises:
    /// - Lengths below the Vector128 threshold (pure scalar path)
    /// - Lengths that exactly fill Vector128 iterations (16-byte aligned)
    /// - Lengths that exactly fill Vector256 iterations (32-byte aligned)
    /// - Lengths with scalar tail bytes after SIMD processing
    /// - Odd-length inputs requiring trailing byte handling
    /// </summary>
    /// <param name="length">Buffer length in bytes.</param>
    [Test]
    [Arguments(0)]    // empty — scalar only
    [Arguments(1)]    // single byte — odd length, scalar only
    [Arguments(2)]    // one word — scalar only
    [Arguments(7)]    // below 8-byte unroll threshold, odd
    [Arguments(8)]    // exactly one scalar unroll iteration
    [Arguments(15)]   // below Vector128 threshold, odd
    [Arguments(16)]   // exactly one Vector128 iteration (if available)
    [Arguments(17)]   // one Vector128 iteration + 1 scalar tail byte, odd
    [Arguments(24)]   // one Vector128 iteration + 8 scalar tail bytes
    [Arguments(31)]   // below Vector256 threshold, odd
    [Arguments(32)]   // exactly one Vector256 iteration (if available)
    [Arguments(33)]   // one Vector256 iteration + 1 scalar tail byte, odd
    [Arguments(48)]   // one Vector256 iteration + one Vector128 tail
    [Arguments(63)]   // just under two Vector256 iterations, odd
    [Arguments(64)]   // two Vector256 iterations
    [Arguments(100)]  // mixed SIMD + scalar tail
    [Arguments(255)]  // large odd-length, exercises carry folding
    [Arguments(1500)] // typical MTU size — realistic segment
    public async Task OnesComplementMatchesReferenceScalarAllLengths(int length)
    {
        // Generate deterministic test data with a known pattern
        byte[] data = new byte[length];
        for (int i = 0; i < length; i++)
        {
            // Use a pattern that produces non-trivial checksums with carries
            data[i] = (byte)((i * 0x9D + 0x3B) & 0xFF);
        }

        // Compute with the production method (may use SIMD)
        ushort actual = ChecksumUtils.OnesComplement(data);

        // Compute with a known-correct reference (pure scalar, no SIMD)
        ushort expected = _ReferenceOnesComplement(data);

        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>
    /// Verifies that checksum of data followed by its own checksum yields 0x0000.
    /// This is the fundamental self-check property of one's complement checksums.
    /// Tests with sizes that exercise all SIMD paths.
    /// </summary>
    /// <param name="payloadSize">Data length in bytes before the two checksum bytes.</param>
    [Test]
    [Arguments(20)]   // IPv4 header size — scalar only
    [Arguments(32)]   // Vector256 path
    [Arguments(60)]   // IPv4 header with max options
    [Arguments(1500)] // typical MTU
    public async Task OnesComplementSelfCheckZeroAfterInsertion(int payloadSize)
    {
        byte[] data = new byte[payloadSize + 2]; // +2 for checksum field
        for (int i = 0; i < payloadSize; i++)
        {
            data[i] = (byte)(i & 0xFF);
        }

        // data[payloadSize] and data[payloadSize+1] are zero (checksum placeholder).
        // Compute checksum over the whole buffer (including zero checksum field).
        ushort checksum = ChecksumUtils.OnesComplement(data);

        // Write the checksum into the placeholder field
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(payloadSize, 2), checksum);

        // Re-compute: the checksum of (data + correct checksum) must be 0
        ushort verification = ChecksumUtils.OnesComplement(data);
        await Assert.That(verification).IsEqualTo((ushort)0);
    }

    /// <summary>
    /// Verifies that all-0xFF data (maximum carry) produces the correct checksum.
    /// This exercises the fold/carry logic extensively.
    /// </summary>
    /// <param name="length">Buffer length in bytes.</param>
    [Test]
    [Arguments(2)]
    [Arguments(16)]
    [Arguments(32)]
    [Arguments(64)]
    public async Task OnesComplementAllOnesHandlesMaxCarry(int length)
    {
        byte[] data = new byte[length];
        Array.Fill(data, (byte)0xFF);

        ushort actual = ChecksumUtils.OnesComplement(data);
        ushort expected = _ReferenceOnesComplement(data);

        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>
    /// Every length from 0 to 300 bytes, in two patterns (pseudo-random and all <c>0xFF</c>), matches the
    /// reference: covers the scalar path, every SIMD width, each tail length and odd trailing bytes.
    /// </summary>
    [Test]
    public async Task OnesComplementMatchesReferenceForEveryLengthUpTo300()
    {
        byte[] random = new byte[300];
        new Random(20_261_130).NextBytes(random);
        byte[] ones = new byte[300];
        Array.Fill(ones, (byte)0xFF);
        int mismatches = 0;

        for (int length = 0; length <= 300; length++)
        {
            ReadOnlySpan<byte> randomSlice = random.AsSpan(0, length);
            ReadOnlySpan<byte> onesSlice = ones.AsSpan(0, length);
            if (ChecksumUtils.OnesComplement(randomSlice) != _ReferenceOnesComplement(randomSlice))
            {
                mismatches++;
            }

            if (ChecksumUtils.OnesComplement(onesSlice) != _ReferenceOnesComplement(onesSlice))
            {
                mismatches++;
            }
        }

        await Assert.That(mismatches).IsEqualTo(0);
    }

    /// <summary>
    /// All-<c>0xFF</c> buffers past the points where a 32-bit accumulator would overflow: 131,074 and
    /// 131,076 bytes (65,537+ words of <c>0xFFFF</c> on the scalar path), 256 KiB, and 2 MiB (past the
    /// Vector256 lane limit).  An even run of <c>0xFFFF</c> words folds to <c>0xFFFF</c>, so the exact
    /// checksum is <c>0x0000</c>; the reference must agree.
    /// </summary>
    /// <param name="length">Buffer length in bytes; always even.</param>
    [Test]
    [Arguments(131_074)]
    [Arguments(131_076)]
    [Arguments(262_144)]
    [Arguments(2_097_152)]
    public async Task OnesComplementOfLargeAllOnesBufferIsZero(int length)
    {
        byte[] data = new byte[length];
        Array.Fill(data, (byte)0xFF);

        ushort actual = ChecksumUtils.OnesComplement(data);

        await Assert.That(actual).IsEqualTo((ushort)0x0000);
        await Assert.That(actual).IsEqualTo(_ReferenceOnesComplement(data));
    }

    /// <summary>
    /// Pseudo-random buffers with a fixed seed around the 32 KiB chunk boundary of the accumulator
    /// (one byte below, at, one above, an odd length past two chunks) and at 1 MiB match the reference.
    /// </summary>
    /// <param name="length">Buffer length in bytes; also the random seed.</param>
    [Test]
    [Arguments(32_767)]
    [Arguments(32_768)]
    [Arguments(32_769)]
    [Arguments(65_537)]
    [Arguments(1_048_576)]
    public async Task OnesComplementOfLargeRandomBufferMatchesReference(int length)
    {
        byte[] data = new byte[length];
        new Random(length).NextBytes(data);

        ushort actual = ChecksumUtils.OnesComplement(data);

        await Assert.That(actual).IsEqualTo(_ReferenceOnesComplement(data));
    }

    #endregion

    #region Pseudo-header segment lengths

    /// <summary>
    /// A 65,535-byte segment, the largest the 16-bit IPv4 pseudo-header length field can describe,
    /// is accepted and equals the reference over the explicit pseudo-header plus segment.
    /// </summary>
    [Test]
    public async Task PseudoHeaderIPv4AtMaximumSegmentLengthMatchesReference()
    {
        byte[] srcIp = [192, 168, 1, 1];
        byte[] dstIp = [10, 0, 0, 2];
        byte[] segment = new byte[ushort.MaxValue];
        Array.Fill(segment, (byte)0xFF);

        ushort actual = ChecksumUtils.PseudoHeaderIPv4(srcIp, dstIp, IpProtocols.Udp, segment);

        await Assert.That(actual).IsEqualTo(_ReferencePseudoHeaderIPv4(srcIp, dstIp, IpProtocols.Udp, segment));
    }

    /// <summary>
    /// A 65,536-byte segment cannot be described by the 16-bit IPv4 pseudo-header length field and is
    /// rejected with an <see cref="ArgumentOutOfRangeException"/> that names <c>segment</c>.
    /// </summary>
    [Test]
    public async Task PseudoHeaderIPv4AboveMaximumSegmentLengthThrows()
    {
        byte[] segment = new byte[ushort.MaxValue + 1];

        ArgumentOutOfRangeException? error = await Assert.That(
            () => ChecksumUtils.PseudoHeaderIPv4([192, 168, 1, 1], [10, 0, 0, 2], IpProtocols.Udp, segment))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.ParamName).IsEqualTo("segment");
    }

    /// <summary>
    /// A 2 MiB all-<c>0xFF</c> IPv6 jumbogram segment (32-bit pseudo-header length) matches the reference
    /// over the explicit pseudo-header plus segment, past the point where a 32-bit accumulator would overflow.
    /// </summary>
    [Test]
    public async Task PseudoHeaderIPv6OfLargeSegmentMatchesReference()
    {
        byte[] srcIp = [0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1];
        byte[] dstIp = [0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2];
        byte[] segment = new byte[2_097_152 + 3];
        Array.Fill(segment, (byte)0xFF);

        ushort actual = ChecksumUtils.PseudoHeaderIPv6(srcIp, dstIp, IpProtocols.Tcp, segment);

        await Assert.That(actual).IsEqualTo(_ReferencePseudoHeaderIPv6(srcIp, dstIp, IpProtocols.Tcp, segment));
    }

    #endregion

    #region Reference implementation

    /// <summary>
    /// Reference scalar implementation of RFC 1071. No SIMD, no unrolling, no chunking.
    /// The expected value for the SIMD-accelerated production method.
    /// </summary>
    /// <remarks>
    /// Accumulates in 64 bits and folds in a loop, so it stays exact for any span length.
    /// </remarks>
    /// <param name="data">Bytes to checksum; any length.</param>
    /// <returns>The one's complement checksum of <paramref name="data"/>.</returns>
    private static ushort _ReferenceOnesComplement(ReadOnlySpan<byte> data)
        => _ReferenceFold(_ReferenceSum(data));

    /// <summary>
    /// Exact sum of the big-endian 16-bit words of <paramref name="data"/>; an odd last byte is a high byte.
    /// </summary>
    /// <param name="data">Bytes to sum.</param>
    /// <returns>The unfolded 64-bit sum; exact up to 2^48 words.</returns>
    private static ulong _ReferenceSum(ReadOnlySpan<byte> data)
    {
        ulong sum = 0;
        int i = 0;

        while (i + 1 < data.Length)
        {
            sum += (uint)(data[i] << 8 | data[i + 1]);
            i += 2;
        }

        if (i < data.Length)
        {
            sum += (uint)(data[i] << 8);
        }

        return sum;
    }

    /// <summary>Folds <paramref name="sum"/> with end-around carry until it fits 16 bits, then inverts it.</summary>
    /// <param name="sum">Unfolded word sum.</param>
    /// <returns>The inverted 16-bit folded sum.</returns>
    private static ushort _ReferenceFold(ulong sum)
    {
        while ((sum >> 16) != 0)
        {
            sum = (sum & 0xFFFF) + (sum >> 16);
        }

        return (ushort)~sum;
    }

    /// <summary>
    /// RFC 768 IPv4 pseudo-header (12 bytes) followed by <paramref name="segment"/>, summed by the reference.
    /// </summary>
    /// <param name="srcIp">Four source address bytes.</param>
    /// <param name="dstIp">Four destination address bytes.</param>
    /// <param name="protocol">IP protocol number.</param>
    /// <param name="segment">Transport segment; at most 65,535 bytes.</param>
    /// <returns>The checksum over pseudo-header and segment.</returns>
    private static ushort _ReferencePseudoHeaderIPv4(byte[] srcIp, byte[] dstIp, byte protocol, byte[] segment)
    {
        byte[] pseudo = new byte[12];
        srcIp.CopyTo(pseudo, 0);
        dstIp.CopyTo(pseudo, 4);
        pseudo[9] = protocol;
        BinaryPrimitives.WriteUInt16BigEndian(pseudo.AsSpan(10, 2), (ushort)segment.Length);
        return _ReferenceFold(_ReferenceSum(pseudo) + _ReferenceSum(segment));
    }

    /// <summary>
    /// RFC 8200 §8.1 IPv6 pseudo-header (40 bytes) followed by <paramref name="segment"/>, summed by the reference.
    /// </summary>
    /// <param name="srcIp">Sixteen source address bytes.</param>
    /// <param name="dstIp">Sixteen destination address bytes.</param>
    /// <param name="nextHeader">Upper-layer protocol number.</param>
    /// <param name="segment">Upper-layer packet; its length fills the 32-bit length field.</param>
    /// <returns>The checksum over pseudo-header and segment.</returns>
    private static ushort _ReferencePseudoHeaderIPv6(byte[] srcIp, byte[] dstIp, byte nextHeader, byte[] segment)
    {
        byte[] pseudo = new byte[40];
        srcIp.CopyTo(pseudo, 0);
        dstIp.CopyTo(pseudo, 16);
        BinaryPrimitives.WriteUInt32BigEndian(pseudo.AsSpan(32, 4), (uint)segment.Length);
        pseudo[39] = nextHeader;
        return _ReferenceFold(_ReferenceSum(pseudo) + _ReferenceSum(segment));
    }

    #endregion
}
