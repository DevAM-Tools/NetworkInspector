// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Blf.Format;

/// <summary>
/// Parsed BLF object metadata extracted from block + log object headers.
/// Combines the critical fields needed for frame extraction: object type,
/// resolved timestamp, flags, client index, and payload data boundaries.
/// </summary>
/// <remarks>
/// A <c>ref struct</c> on purpose: <see cref="Payload"/> is a span into the caller's buffer (mapped view, file array,
/// or
/// decompressed container), so parsing an object allocates nothing and the info cannot outlive that buffer. Not shared
/// between threads.
/// </remarks>
internal readonly ref struct BlfObjectInfo
{
    /// <summary>Object type identifier.</summary>
    internal uint ObjectType
    {
        get; init;
    }

    /// <summary>Timestamp in nanoseconds (already resolved from raw + flags).</summary>
    internal long TimestampNanos
    {
        get; init;
    }

    /// <summary>Raw flags from the log object header.</summary>
    internal uint Flags
    {
        get; init;
    }

    /// <summary>Client/channel index (0 for V2 and V3 headers, which lack this field; only V1 carries it).</summary>
    internal ushort ClientIndex
    {
        get; init;
    }

    /// <summary>Object struct version.</summary>
    internal uint ObjectVersion
    {
        get; init;
    }

    /// <summary>
    /// File or container offset of this object's first magic byte, as supplied by the caller.
    /// Used in skip/error diagnostics; parsing itself always starts at the beginning of the span.
    /// </summary>
    internal long StartOffset
    {
        get; init;
    }

    /// <summary>
    /// Payload data following the complete header, bounded to this object's unpadded
    /// <c>object_length</c> (alignment zeros after the object are not included).
    /// </summary>
    internal ReadOnlySpan<byte> Payload
    {
        get; init;
    }

    /// <summary>
    /// Heap-backed view of <see cref="Payload"/> when the caller supplied a
    /// <see cref="ReadOnlyMemory{T}"/> over an existing array (decompressed container or
    /// in-memory file). Empty when the payload is only a mmap span and must be copied
    /// before it can be stored on a <see cref="Frame"/>.
    /// </summary>
    internal ReadOnlyMemory<byte> PayloadMemory
    {
        get; init;
    }
}

/// <summary>
/// Dispatches BLF block + log object header parsing based on header_type.
/// Reads the block header, then the appropriate V1/V2/V3 log object header,
/// and returns a <see cref="BlfObjectInfo"/> with resolved timestamp and payload slice.
/// </summary>
/// <remarks>
/// <para>
/// Padding policy (inner objects and on-disk containers): writers store unpadded
/// <c>object_length</c> equal to the byte count from the first <c>LOBJ</c> magic through
/// the last payload byte (16 + log header + payload, or 32 + compressed bytes for
/// containers). 0–3 zero bytes follow so the next object is 4-aligned. Skip distance is
/// <c>max(max(16, object_length), header_size)</c>; a 1-byte LOBJ scan then consumes the
/// pad. Compressed container input is exactly those compressed bytes — never the
/// alignment zeros.
/// </para>
/// </remarks>
internal static class BlfObjectHeaderParser
{
    #region Public API

    /// <summary>
    /// Tries to parse a complete BLF object (block header + log object header + payload)
    /// from the given data span.
    /// </summary>
    /// <param name="data">Data starting at the "LOBJ" magic.</param>
    /// <param name="startOffset">
    /// Offset of this object in the file or decompressed container (surfaced on
    /// <see cref="BlfObjectInfo.StartOffset"/> for diagnostics).
    /// </param>
    /// <param name="info">Parsed object info on success.</param>
    /// <param name="skipDistance">
    /// Total bytes to advance past this object to reach the next.
    /// Computed as: max(max(16, objectLength), headerSize).
    /// Pad bytes after that are skipped by the LOBJ magic scan, not by this distance.
    /// </param>
    /// <returns>True if a valid object was parsed.</returns>
    internal static bool TryParse(
        ReadOnlySpan<byte> data,
        long startOffset,
        out BlfObjectInfo info,
        out int skipDistance) =>
        TryParse(data, startOffset, ReadOnlyMemory<byte>.Empty, out info, out skipDistance);

    /// <summary>
    /// Tries to parse a complete BLF object and, when <paramref name="objectMemory"/>
    /// covers the same bytes as <paramref name="data"/>, exposes a
    /// <see cref="ReadOnlyMemory{T}"/> payload slice so frame reconstruction can alias
    /// an existing array.
    /// </summary>
    /// <param name="data">Data starting at the "LOBJ" magic.</param>
    /// <param name="startOffset">Offset of this object, surfaced on <see cref="BlfObjectInfo.StartOffset"/>.</param>
    /// <param name="objectMemory">
    /// Memory over the same bytes as <paramref name="data"/> (or empty). When it is shorter than the object, the memory
    /// slice of the result stays empty and callers fall back to copying from the span.
    /// </param>
    /// <param name="info">Parsed object info on success.</param>
    /// <param name="skipDistance">Bytes to advance to the next object; set even when the parse fails after the size
    /// check.</param>
    /// <returns>
    /// False when the data holds fewer bytes than the block header, the signature is not "LOBJ", the claimed size
    /// exceeds
    /// <see cref="int.MaxValue"/>, the span is shorter than the object (a split object at a container end), or the
    /// header
    /// type is unknown.
    /// </returns>
    /// <remarks>
    /// Unlike <see cref="BlfBlockHeader.TryGetSkipDistance"/> (file-level objects, capped at
    /// <see cref="BlfConstants.MaxBlockReadSize"/>), this parser works on bytes that are already in memory, so the only
    /// size bound is what a span can address; an <c>object_length</c> of 0 yields the header size as skip distance.
    /// </remarks>
    internal static bool TryParse(
        ReadOnlySpan<byte> data,
        long startOffset,
        ReadOnlyMemory<byte> objectMemory,
        out BlfObjectInfo info,
        out int skipDistance)
    {
        info = default;
        skipDistance = 0;

        // Need at least the block header (16B)
        if (data.Length < BlfConstants.BlockHeaderSize)
        {
            return false;
        }

        if (!BlfBlockHeader.TryParse(data, out BlfBlockHeader blockHeader))
        {
            return false;
        }

        // Validate "LOBJ" magic
        if (blockHeader.Signature != BlfConstants.ObjectMagic)
        {
            return false;
        }

        ushort headerSize = blockHeader.HeaderSize;
        uint objectLength = blockHeader.ObjectLength;
        uint objectType = blockHeader.ObjectType;

        // Compute skip distance using long arithmetic to prevent uint overflow:
        // objectLength is untrusted and can be > int.MaxValue, which would wrap to a
        // negative int and produce a negative skip distance or slice length.
        // Reject objects that claim more bytes than a .NET span can address.
        long totalObjectSizeLong = Math.Max(
            Math.Max((long)BlfConstants.BlockHeaderSize, objectLength),
            headerSize);
        if (totalObjectSizeLong > int.MaxValue)
        {
            // Claimed size exceeds addressable span range — treat as corrupt.
            return false;
        }
        int totalObjectSize = (int)totalObjectSizeLong;
        skipDistance = totalObjectSize;

        // Total data needed: block header + log object header. Reject an underflowed header_size or object_length
        // below fullHeaderSize so header/magic bytes can never be sliced as frame payload.
        int fullHeaderSize = BlfConstants.BlockHeaderSize + _GetLogObjectHeaderSize(blockHeader.HeaderType);
        if (headerSize < fullHeaderSize || totalObjectSize < fullHeaderSize || data.Length < totalObjectSize)
        {
            return false;
        }

        ReadOnlySpan<byte> objectBytes = data[..totalObjectSize];
        ReadOnlyMemory<byte> objectMemorySlice = objectMemory.Length >= totalObjectSize
            ? objectMemory[..totalObjectSize]
            : ReadOnlyMemory<byte>.Empty;

        // Parse log object header based on type
        ReadOnlySpan<byte> logHeaderData = objectBytes[BlfConstants.BlockHeaderSize..];

        switch (blockHeader.HeaderType)
        {
            case 1:
                return _TryParseWithV1(logHeaderData, objectType, headerSize, objectBytes, objectMemorySlice,
                    startOffset, out info);
            case 2:
                return _TryParseWithV2(logHeaderData, objectType, headerSize, objectBytes, objectMemorySlice,
                    startOffset, out info);
            case 3:
                return _TryParseWithV3(logHeaderData, objectType, headerSize, objectBytes, objectMemorySlice,
                    startOffset, out info);
            default:
                // Unknown header type — skip this object
                return false;
        }
    }

    #endregion

    #region Private Helpers

    /// <summary>Returns the size of a log object header variant.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int _GetLogObjectHeaderSize(ushort headerType) => headerType switch
    {
        1 => BlfConstants.LogObjectHeaderType1Size,
        2 => BlfConstants.LogObjectHeaderType2Size,
        3 => BlfConstants.LogObjectHeaderType3Size,
        _ => 0,
    };

    /// <summary>Parse with V1 log object header.</summary>
    private static bool _TryParseWithV1(
        ReadOnlySpan<byte> logHeaderData,
        uint objectType,
        ushort headerSize,
        ReadOnlySpan<byte> fullData,
        ReadOnlyMemory<byte> objectMemory,
        long startOffset,
        out BlfObjectInfo info)
    {
        info = default;
        if (!BlfLogObjectHeaderV1.TryParse(logHeaderData, out BlfLogObjectHeaderV1 v1))
        {
            return false;
        }

        info = new BlfObjectInfo
        {
            ObjectType = objectType,
            TimestampNanos = BlfTimestamp.ToNanoseconds(v1.Timestamp, v1.Flags),
            Flags = v1.Flags,
            ClientIndex = v1.ClientIndex,
            ObjectVersion = v1.ObjectVersion,
            StartOffset = startOffset,
            Payload = _SlicePayload(fullData, headerSize),
            PayloadMemory = _SlicePayloadMemory(objectMemory, headerSize),
        };
        return true;
    }

    /// <summary>Parse with V2 log object header.</summary>
    private static bool _TryParseWithV2(
        ReadOnlySpan<byte> logHeaderData,
        uint objectType,
        ushort headerSize,
        ReadOnlySpan<byte> fullData,
        ReadOnlyMemory<byte> objectMemory,
        long startOffset,
        out BlfObjectInfo info)
    {
        info = default;
        if (!BlfLogObjectHeaderV2.TryParse(logHeaderData, out BlfLogObjectHeaderV2 v2))
        {
            return false;
        }

        info = new BlfObjectInfo
        {
            ObjectType = objectType,
            TimestampNanos = BlfTimestamp.ToNanoseconds(v2.Timestamp, v2.Flags),
            Flags = v2.Flags,
            ClientIndex = 0, // V2 (per Vector blf.h) has no client_index field; uses timestamp_status instead
            ObjectVersion = v2.ObjectVersion,
            StartOffset = startOffset,
            Payload = _SlicePayload(fullData, headerSize),
            PayloadMemory = _SlicePayloadMemory(objectMemory, headerSize),
        };
        return true;
    }

    /// <summary>Parse with V3 log object header.</summary>
    private static bool _TryParseWithV3(
        ReadOnlySpan<byte> logHeaderData,
        uint objectType,
        ushort headerSize,
        ReadOnlySpan<byte> fullData,
        ReadOnlyMemory<byte> objectMemory,
        long startOffset,
        out BlfObjectInfo info)
    {
        info = default;
        if (!BlfLogObjectHeaderV3.TryParse(logHeaderData, out BlfLogObjectHeaderV3 v3))
        {
            return false;
        }

        info = new BlfObjectInfo
        {
            ObjectType = objectType,
            TimestampNanos = BlfTimestamp.ToNanoseconds(v3.Timestamp, v3.Flags),
            Flags = v3.Flags,
            ClientIndex = 0, // V3 has no client index
            ObjectVersion = v3.ObjectVersion,
            StartOffset = startOffset,
            Payload = _SlicePayload(fullData, headerSize),
            PayloadMemory = _SlicePayloadMemory(objectMemory, headerSize),
        };
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReadOnlySpan<byte> _SlicePayload(ReadOnlySpan<byte> fullData, ushort headerSize) =>
        fullData.Length > headerSize
            ? fullData[headerSize..]
            : ReadOnlySpan<byte>.Empty;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReadOnlyMemory<byte> _SlicePayloadMemory(ReadOnlyMemory<byte> objectMemory, ushort headerSize) =>
        objectMemory.Length > headerSize
            ? objectMemory[headerSize..]
            : ReadOnlyMemory<byte>.Empty;

    #endregion
}
