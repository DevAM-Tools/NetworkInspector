// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Cached;

/// <summary>
/// Little-endian binary encoding and CRC32C verification for sequential <see cref="CachedFrameSource"/> spill blocks.
/// Stateless and thread-safe; reads slice the caller's block buffer with zero payload copying.
/// </summary>
/// <remarks>
/// <para>
/// <b>Block layout:</b> 16-byte header (<c>uint Magic = 0x4E495342</c> "NISB", <c>int UsedBytes</c>,
/// <c>int FrameCount</c>, <c>uint PayloadCrc32C</c> over <c>block[16 .. 16 + UsedBytes]</c>), followed by packed frame
/// records.
/// </para>
/// <para>
/// <b>Record layout:</b> 20-byte header (<c>long TimestampNanos</c>, <c>int InterfaceId</c>, <c>int LinkType</c>,
/// <c>int DataLength</c>), followed by <c>DataLength</c> raw payload bytes.
/// </para>
/// </remarks>
/// <seealso cref="Crc32C"/>
/// <seealso cref="CompactSpillIndex"/>
internal static class SpillBlockFormat
{
    #region Format constants

    /// <summary>Four-byte magic header (<c>"NISB"</c> little-endian: NetworkInspector Spill Block). Format
    /// fact.</summary>
    internal const uint Magic = 0x4E49_5342u;

    /// <summary>Fixed block header size in bytes (<c>Magic</c>, <c>UsedBytes</c>, <c>FrameCount</c>,
    /// <c>PayloadCrc32C</c>). Format fact.</summary>
    internal const int HeaderSize = 16;

    /// <summary>
    /// Fixed per-frame record header size in bytes (<c>TimestampNanos</c>, <c>InterfaceId</c>, <c>LinkType</c>,
    /// <c>DataLength</c>).
    /// Format fact.
    /// </summary>
    internal const int RecordHeaderSize = 20;

    /// <summary>Byte offset of <c>UsedBytes</c> inside the block header. Format fact.</summary>
    private const int _UsedBytesOffset = 4;

    /// <summary>Byte offset of <c>FrameCount</c> inside the block header. Format fact.</summary>
    private const int _FrameCountOffset = 8;

    /// <summary>Byte offset of <c>PayloadCrc32C</c> inside the block header. Format fact.</summary>
    private const int _CrcOffset = 12;

    /// <summary>Byte offset of <c>InterfaceId</c> inside a record header. Format fact.</summary>
    private const int _RecordInterfaceIdOffset = 8;

    /// <summary>Byte offset of <c>LinkType</c> inside a record header. Format fact.</summary>
    private const int _RecordLinkTypeOffset = 12;

    /// <summary>Byte offset of <c>DataLength</c> inside a record header. Format fact.</summary>
    private const int _RecordDataLengthOffset = 16;

    #endregion

    #region Encoding and verification

    /// <summary>Returns the exact byte size of one serialized frame record (<see cref="RecordHeaderSize"/> + payload
    /// length).</summary>
    /// <param name="payloadLength">Non-negative frame payload length in bytes.</param>
    /// <returns>The total record length in bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="payloadLength"/> is negative.</exception>
    /// <exception cref="OverflowException">The record length exceeds <see cref="int.MaxValue"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int RecordSize(int payloadLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(payloadLength);
        return checked(RecordHeaderSize + payloadLength);
    }

    /// <summary>Writes one frame record into <paramref name="blockBuffer"/> starting at
    /// <paramref name="offset"/>.</summary>
    /// <param name="blockBuffer">Destination block buffer; must have room for the record header and payload.</param>
    /// <param name="offset">Start offset in <paramref name="blockBuffer"/>; must be at least
    /// <see cref="HeaderSize"/>.</param>
    /// <param name="frame">Valid frame whose metadata and payload bytes are serialized.</param>
    /// <returns>The byte offset immediately following the written record.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="offset"/> lies inside the block header or the buffer has insufficient remaining space.
    /// </exception>
    internal static int WriteRecord(Span<byte> blockBuffer, int offset, in Frame frame)
    {
        ReadOnlySpan<byte> payload = frame.Data.Span;
        int recordSize = RecordSize(payload.Length);
        if (offset < HeaderSize || offset > blockBuffer.Length - recordSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(offset),
                offset,
                "Block buffer does not have enough room for the frame record.");
        }

        Span<byte> header = blockBuffer.Slice(offset, RecordHeaderSize);
        BinaryPrimitives.WriteInt64LittleEndian(header, frame.Timestamp.AsNanos);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(_RecordInterfaceIdOffset, sizeof(int)), frame.InterfaceId
            .Value);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(_RecordLinkTypeOffset, sizeof(int)), (int)frame.LinkType);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(_RecordDataLengthOffset, sizeof(int)), payload.Length);

        if (!payload.IsEmpty)
        {
            payload.CopyTo(blockBuffer.Slice(offset + RecordHeaderSize, payload.Length));
        }

        return offset + recordSize;
    }

    /// <summary>Writes the 16-byte block header and its CRC32C checksum over the serialized record bytes.</summary>
    /// <param name="blockBuffer">Block buffer whose first <see cref="HeaderSize"/> + <paramref name="usedBytes"/> bytes
    /// are sealed.</param>
    /// <param name="usedBytes">Number of record bytes written after the 16-byte block header.</param>
    /// <param name="frameCount">Number of frame records written in this block.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="usedBytes"/> or <paramref name="frameCount"/> is negative, or <paramref name="blockBuffer"/> is
    /// shorter than <see cref="HeaderSize"/> + <paramref name="usedBytes"/>.
    /// </exception>
    internal static void SealBlockHeader(Span<byte> blockBuffer, int usedBytes, int frameCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(usedBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(frameCount);
        if (blockBuffer.Length < HeaderSize || usedBytes > blockBuffer.Length - HeaderSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(usedBytes),
                usedBytes,
                "Block buffer is shorter than the block header plus used record bytes.");
        }

        uint crc = Crc32C.Compute(blockBuffer.Slice(HeaderSize, usedBytes));
        BinaryPrimitives.WriteUInt32LittleEndian(blockBuffer, Magic);
        BinaryPrimitives.WriteInt32LittleEndian(blockBuffer.Slice(_UsedBytesOffset, sizeof(int)), usedBytes);
        BinaryPrimitives.WriteInt32LittleEndian(blockBuffer.Slice(_FrameCountOffset, sizeof(int)), frameCount);
        BinaryPrimitives.WriteUInt32LittleEndian(blockBuffer.Slice(_CrcOffset, sizeof(uint)), crc);
    }

    /// <summary>Verifies the block magic, declared lengths, and CRC32C payload digest of a block read from
    /// storage.</summary>
    /// <param name="blockBytes">Raw block bytes read from disk.</param>
    /// <returns><see langword="true"/> when the header and CRC32C match; <see langword="false"/> on any corruption or
    /// truncation.</returns>
    internal static bool TryVerifyBlock(ReadOnlySpan<byte> blockBytes)
    {
        // Security: Threat = storage bit-rot, truncated reads, or local tampering of temporary spill files returning
        // forged
        // packet bytes. Mitigation = verify magic, exact byte span, and 32-bit CRC32C on every disk read and fail
        // closed.
        // Rejected alternative = trusting unverified OS file reads. Residual risk = CRC32C detects accidental
        // corruption and
        // casual tampering, not cryptographic adversaries with write access (which 0600 / FileShare.None prevents).
        if (blockBytes.Length < HeaderSize)
        {
            return false;
        }

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(blockBytes);
        if (magic != Magic)
        {
            return false;
        }

        int usedBytes = BinaryPrimitives.ReadInt32LittleEndian(blockBytes.Slice(_UsedBytesOffset, sizeof(int)));
        int frameCount = BinaryPrimitives.ReadInt32LittleEndian(blockBytes.Slice(_FrameCountOffset, sizeof(int)));
        if (usedBytes < 0 || frameCount < 0 || usedBytes != blockBytes.Length - HeaderSize)
        {
            return false;
        }

        uint expectedCrc = BinaryPrimitives.ReadUInt32LittleEndian(blockBytes.Slice(_CrcOffset, sizeof(uint)));
        uint actualCrc = Crc32C.Compute(blockBytes.Slice(HeaderSize, usedBytes));
        return actualCrc == expectedCrc;
    }

    /// <summary>Reconstructs a <see cref="Frame"/> slicing <paramref name="blockBuffer"/> at
    /// <paramref name="recordOffset"/>.</summary>
    /// <param name="blockBuffer">Verified or resident RAM block buffer containing the record.</param>
    /// <param name="recordOffset">Byte offset of the 20-byte record header inside
    /// <paramref name="blockBuffer"/>.</param>
    /// <param name="id">Frame identifier being reconstructed.</param>
    /// <param name="registry">Registry bound to the owning <see cref="CachedFrameSource"/>.</param>
    /// <param name="frame">The reconstructed frame when returning <see langword="true"/>; <see cref="Frame.Invalid"/>
    /// otherwise.</param>
    /// <returns><see langword="true"/> when the record header and interface ID are valid; <see langword="false"/>
    /// otherwise.</returns>
    internal static bool TryReadFrame(
        byte[] blockBuffer,
        int recordOffset,
        FrameId id,
        FrameInterfaceRegistry registry,
        out Frame frame)
    {
        frame = Frame.Invalid;
        if (recordOffset < HeaderSize || recordOffset > blockBuffer.Length - RecordHeaderSize)
        {
            return false;
        }

        ReadOnlySpan<byte> header = blockBuffer.AsSpan(recordOffset, RecordHeaderSize);
        long timestampNanos = BinaryPrimitives.ReadInt64LittleEndian(header);
        int interfaceIdRaw = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(_RecordInterfaceIdOffset,
            sizeof(int)));
        int linkTypeRaw = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(_RecordLinkTypeOffset, sizeof(int)));
        int dataLength = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(_RecordDataLengthOffset, sizeof(int)));

        if (dataLength < 0 || dataLength > blockBuffer.Length - recordOffset - RecordHeaderSize)
        {
            return false;
        }

        if (!ArrayIndexIdRange.IsInvalidSentinel(interfaceIdRaw) && !ArrayIndexIdRange.IsValidIndex(interfaceIdRaw))
        {
            return false;
        }

        ReadOnlyMemory<byte> payload = dataLength == 0
            ? ReadOnlyMemory<byte>.Empty
            : new ReadOnlyMemory<byte>(blockBuffer, recordOffset + RecordHeaderSize, dataLength);

        ParseResult<Frame> created = Frame.Create(
            id,
            new Timestamp(timestampNanos),
            payload,
            (LinkType)linkTypeRaw,
            new FrameInterfaceId(interfaceIdRaw),
            registry);
        if (!created.IsSuccess)
        {
            return false;
        }

        frame = created.Value;
        return true;
    }

    #endregion
}
