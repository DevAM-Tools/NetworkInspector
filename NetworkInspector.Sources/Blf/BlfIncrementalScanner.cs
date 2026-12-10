// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Blf;

/// <summary>
/// Incremental scanner for BLF files.
/// Implements two-level iteration:
///   1. Outer loop: reads LOBJ block headers from the raw file data
///   2. Inner loop: iterates objects within decompressed container data
///
/// The scanner builds a <see cref="BlfFrameIndex"/> and processes
/// AppText objects for channel name discovery. It supports corruption
/// recovery via LOBJ magic scanning.
/// </summary>
/// <remarks>
/// <para><b>Padding:</b> <c>object_length</c> is the unpadded object. After a valid header,
/// the scanner advances only <c>max(max(16, object_length), header_size)</c>. Trailing
/// 0–3 zeros (when present) are consumed by the 1-byte <c>LOBJ</c> scan, not by adding a
/// computed 4-byte pad. Packed writers that omit those zeros are still readable.</para>
/// <para><b>Cross-container objects:</b> A defective writer may split one inner LOBJ across
/// two decompressed containers. Leftover bytes that look like a partial <c>LOBJ</c> are
/// prepended to the next decompressed blob (capped by
/// <see cref="BlfSourceOptions.MaxUncompressedContainerSize"/>). Index entries store the
/// file offset of the container where the object starts and the offset inside that
/// container's own decompressed bytes; random access stitches subsequent containers when
/// <c>object_length</c> overruns the first blob. Nested containers are still rejected.
/// Padding-only tails are discarded without counting a truncated object.</para>
/// <para><b>Thread-safety:</b> This class is <b>not</b> thread-safe.
/// All scanning must occur from a single thread.</para>
/// </remarks>
internal sealed class BlfIncrementalScanner
{
    #region Fields

    private readonly BlfDataBackend _Backend;
    private readonly BlfFrameIndex _Index;
    /// <summary>Channel names under construction; written by the scanning thread only.</summary>
    private readonly Dictionary<(byte BusType, byte Channel), string> _ChannelNames = new();

    /// <summary>
    /// Immutable copy of <see cref="_ChannelNames"/>, replaced after every AppText addition (rare: one per channel).
    /// Random-access readers on other threads only ever see a complete snapshot.
    /// </summary>
    private volatile IReadOnlyDictionary<(byte BusType, byte Channel), string> _ChannelNamesSnapshot =
        new Dictionary<(byte BusType, byte Channel), string>();
    private int _MaxObjectSize => _Options?.MaxObjectSize
        ?? BlfConstants.MaxBlockReadSize;
    private readonly long _FallbackSize;
    private readonly BlfSource.DecompressionGate? _Gate;
    private readonly BlfSourceOptions? _Options;
    private long _MaxUncompressedContainerSize => _Options?.MaxUncompressedContainerSize
        ?? _FallbackSize;

    // Outer loop state. All scanner fields below are touched by the scanning thread only; the failure counters are
    // plain
    // longs on purpose (the owner polls them from the same thread that calls ScanNext, so no Interlocked is needed).

    /// <summary>File offset of the next file-level object to read.</summary>
    private long _FileOffset;

    /// <summary>True once no further object will be read; the index is sealed at that moment.</summary>
    private bool _Exhausted;

    /// <summary>Number of containers that failed to decompress.</summary>
    private long _DecompressionFailures;

    // Inner loop state — pending decompressed container (may include a carry-over prefix)

    /// <summary>Decompressed bytes of the container being drained (carry prefix included); null between
    /// containers.</summary>
    private byte[]? _PendingContainer;

    /// <summary>Read position inside <see cref="_PendingContainer"/> (prefix included).</summary>
    private int _ContainerOffset;

    /// <summary>File offset of the LOG_CONTAINER that produced <see cref="_PendingContainer"/>.</summary>
    private long _ContainerFileOffset;

    /// <summary>
    /// Incomplete inner-object bytes saved from the previous container tail, prepended to
    /// the next decompressed blob. Null when no carry is pending.
    /// </summary>
    private byte[]? _CarryOver;

    /// <summary>
    /// Byte length of the carry-over prefix inside <see cref="_PendingContainer"/>.
    /// Zero when the pending blob is a single container with no stitch.
    /// </summary>
    private int _CarryPrefixLength;

    /// <summary>Index row of the container that owns the current carry-over bytes
    /// (<see cref="BlfFrameIndex.AddContainer"/>).</summary>
    private int _CarrySourceRow;

    /// <summary>Index row of the container being drained (its own bytes, after any carry prefix).</summary>
    private int _CurrentRow;

    /// <summary>
    /// Offset of the carry-over start inside the source container's own decompressed bytes
    /// (not the stitched buffer).
    /// </summary>
    private int _CarrySourceInnerOffset;

    /// <summary>
    /// Number of containers where the container header offset fell outside the object body.
    /// Incremented inside <see cref="_ProcessContainer"/> on bounds violations.
    /// BlfSource polls this and forwards each new failure through the error-tolerance pipeline.
    /// </summary>
    private long _CorruptedContainerCount;

    /// <summary>
    /// Number of container tails that were neither padding nor a recoverable partial LOBJ.
    /// BlfSource polls this and forwards each new truncation through the error-tolerance pipeline.
    /// </summary>
    private long _TruncatedObjectCount;

    /// <summary>Frame-producing objects whose header or channel field could not be read (raw or inner). Polled by
    /// BlfSource.</summary>
    private long _UnparsableObjectCount;

    /// <summary>Non-padding bytes skipped inside a container to resynchronise on the next <c>LOBJ</c>. Polled by
    /// BlfSource.</summary>
    private long _CorruptedInnerObjectCount;

    /// <summary>File-level objects whose declared length runs past the end of the file. Polled by BlfSource.</summary>
    private long _TruncatedFileObjectCount;

    /// <summary>
    /// Receives every container the scanner decoded: file offset of the LOG_CONTAINER and its decompressed bytes
    /// (without a carry prefix). Set by <see cref="BlfSource"/> so the sequential path reuses the blob instead of
    /// inflating it a second time. Invoked on the scanning thread.
    /// </summary>
    internal Action<long, byte[]>? OnContainerDecoded;

    #endregion

    #region Constructors

    /// <summary>
    /// Creates a new scanner for the given BLF file backend.
    /// </summary>
    /// <param name="backend">Data backend providing access to the BLF file bytes.</param>
    /// <param name="fileInfo">Parsed file header info.</param>
    /// <param name="index">Frame index to populate.</param>
    /// <param name="maxUncompressedContainerSize">
    /// Maximum allowed uncompressed size per container in bytes.
    /// A value of <c>0</c> disables the check.
    /// </param>
    /// <param name="gate">Shared admission for scanner and random readers.</param>
    /// <param name="options">Source limits used during scanning.</param>
    internal BlfIncrementalScanner(
        BlfDataBackend backend,
        BlfFileInfo fileInfo,
        BlfFrameIndex index,
        long maxUncompressedContainerSize = 0,
        BlfSource.DecompressionGate? gate = null,
        BlfSourceOptions? options = null)
    {
        _Backend = backend;
        _Index = index;
        _FallbackSize = maxUncompressedContainerSize;
        _Gate = gate;
        _Options = options;
        _FileOffset = fileInfo.HeaderSize; // Objects start after file header
    }

    #endregion

    #region Properties

    /// <summary>Whether the scanner has processed all data.</summary>
    internal bool IsExhausted => _Exhausted;

    /// <summary>
    /// Discovered channel names (bus type + channel → name): an immutable snapshot, safe to read from any thread while
    /// the scan continues. A later AppText replaces the snapshot, never mutates it.
    /// </summary>
    internal IReadOnlyDictionary<(byte BusType, byte Channel), string> ChannelNames => _ChannelNamesSnapshot;

    /// <summary>
    /// Number of containers that failed to decompress.
    /// Callers can poll this after <see cref="ScanNext"/> to report decompression errors
    /// through the error tolerance mechanism.
    /// </summary>
    internal long DecompressionFailures => _DecompressionFailures;

    /// <summary>
    /// Number of containers whose header offset was out of bounds (corrupt <c>headerSize</c> field).
    /// Callers can poll this after <see cref="ScanNext"/> to report corruption diagnostics
    /// through the error tolerance mechanism.
    /// </summary>
    internal long CorruptedContainerCount => _CorruptedContainerCount;

    /// <summary>
    /// Number of container tails that could not be parsed as a partial LOBJ and were discarded.
    /// Callers can poll this after <see cref="ScanNext"/> to report truncation diagnostics
    /// through the error tolerance mechanism.
    /// </summary>
    internal long TruncatedObjectCount => _TruncatedObjectCount;

    /// <summary>Frame-producing objects whose header or channel could not be read; reported as
    /// <c>MalformedHeader</c>.</summary>
    internal long UnparsableObjectCount => _UnparsableObjectCount;

    /// <summary>Corrupt bytes skipped inside containers; reported as <c>CorruptedBlock</c>.</summary>
    internal long CorruptedInnerObjectCount => _CorruptedInnerObjectCount;

    /// <summary>Objects cut by the end of the file; reported as <c>TruncatedStream</c>.</summary>
    internal long TruncatedFileObjectCount => _TruncatedFileObjectCount;

    private long _ReportedMarks;
    private bool _ReportedLimit;
    internal int UnreportedSkips { get; private set; }

    /// <summary>
    /// When enabled, each reportable failure appends a <see cref="BlfScanDiagnosticsMark"/> to
    /// <see cref="Marks"/> with the number of frames indexed at that moment, so the owner can report each failure in
    /// file order after the scan. Lazy scans detach marks after each batch.
    /// </summary>
    internal bool RecordMarks
    {
        get; init;
    }

    internal List<BlfScanDiagnosticsMark>? TakeMarks()
    {
        List<BlfScanDiagnosticsMark>? marks = Marks;
        Marks = null;
        return marks;
    }

    /// <summary>Failure marks in file order; null unless <see cref="RecordMarks"/> is set and a failure was
    /// counted.</summary>
    internal List<BlfScanDiagnosticsMark>? Marks
    {
        get; private set;
    }

    #endregion

    #region Internal API

    /// <summary>
    /// Scans the next batch of frames from the BLF file.
    /// Returns true if at least one frame was found; false when exhausted.
    /// Processes one container or one raw object per call.
    /// Uses windowed reads via <see cref="BlfDataBackend.GetSpan"/> so that
    /// files larger than 2 GiB are handled correctly.
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was cancelled between two objects.</exception>
    /// <exception cref="BlfDecompressionLimitExceededException">
    /// A container declares more than the configured uncompressed size. Deliberately not counted as a corrupt
    /// container:
    /// the caller configured the limit and has to decide how to react.
    /// </exception>
    /// <exception cref="InvalidOperationException">The frame index is full (see
    /// <see cref="BlfFrameIndex"/>).</exception>
    internal bool ScanNext(CancellationToken cancellationToken = default)
    {
        // First: drain any pending container objects. _DrainPendingContainer indexes a container to its end and clears
        // _PendingContainer itself, so this branch normally finds nothing pending; it only resumes a drain that was
        // interrupted by an exception. A lazy scan therefore indexes one whole container (up to the configured
        // uncompressed size) per call, not one frame.
        if (_PendingContainer is not null)
        {
            if (_DrainPendingContainer(cancellationToken))
            {
                return true;
            }
        }

        // Outer loop: scan raw file for LOBJ blocks via the backend.
        // _FileOffset and _Backend.FileSize are both long, so files beyond
        // 2 GiB are handled correctly without any int.MaxValue cap.
        while (_FileOffset + BlfConstants.BlockHeaderSize <= _Backend.FileSize && !_Exhausted)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Fetch just enough bytes for the block header.
            int headerFetchSize = (int)Math.Min(BlfConstants.BlockHeaderSize, _Backend.FileSize - _FileOffset);
            ReadOnlySpan<byte> blockData = _Backend.GetSpan(_FileOffset, headerFetchSize);

            // Block header, LOBJ signature, and skip distance (the same rules random access uses for raw objects). Any
            // violation — a bad signature, a header shorter than 16 bytes, object_length 0 (an endless loop at one
            // offset), or a skip beyond MaxBlockReadSize — triggers corruption recovery: scan for the next LOBJ magic.
            if (!BlfBlockHeader.TryGetSkipDistance(blockData, out BlfBlockHeader blockHeader, out int skipDistance,
                _MaxObjectSize))
            {
                if (blockHeader.Signature == BlfConstants.ObjectMagic && blockHeader.ObjectLength > _MaxObjectSize
                    && _Options is not null)
                {
                    _RecordMark(FrameReadErrorKind.Other, BlfSource.MaxContainerSizeLimit.HitMessage(
                        Invariant($"BLF object of {blockHeader.ObjectLength} bytes exceeds the container and header allowance"), _Options.MaxContainerSize));
                }
                if (!_ScanForMagic(cancellationToken))
                {
                    _MarkExhausted();
                }
                continue;
            }

            ushort headerSz = blockHeader.HeaderSize;
            uint objectType = blockHeader.ObjectType;

            // Validate we have enough data for the full object. The header is intact but the body is cut by EOF
            // (a capture tool that crashed while writing): report it once, then stop.
            if (_FileOffset + skipDistance > _Backend.FileSize)
            {
                _TruncatedFileObjectCount++;
                _RecordMark(FrameReadErrorKind.TruncatedStream, "BLF object is truncated by the end of the file.");
                _MarkExhausted();
                return false;
            }

            // Fetch the complete object as a windowed span. Pad after the object is not
            // included: the next loop iteration's signature check / 1-byte scan consumes it.
            ReadOnlySpan<byte> fullObjectData = _Backend.GetSpan(_FileOffset, skipDistance);
            long currentOffset = _FileOffset;
            _FileOffset += skipDistance;

            if (objectType == BlfConstants.ObjTypeLogContainer)
            {
                // Process container: decompress and set up inner iteration
                _ProcessContainer(fullObjectData, headerSz, currentOffset);
                if (_PendingContainer is not null && _DrainPendingContainer(cancellationToken))
                {
                    return true;
                }
                continue;
            }

            if (objectType == BlfConstants.ObjTypeAppText)
            {
                // Process AppText for channel names
                _ProcessAppText(fullObjectData, currentOffset);
                continue;
            }

            // Try to parse as a frame-producing object
            if (BlfConstants.IsFrameProducingType(objectType))
            {
                _ProcessRawObject(fullObjectData, currentOffset);
                return true;
            }
        }

        int remaining = (int)Math.Min(BlfConstants.BlockHeaderSize - 1, _Backend.FileSize - _FileOffset);
        if (!_Exhausted && remaining > 0)
        {
            ReadOnlySpan<byte> tail = _Backend.GetSpan(_FileOffset, remaining);
            while (!tail.IsEmpty && tail[0] == 0)
            {
                tail = tail[1..];
            }
            if (!tail.IsEmpty && tail[..Math.Min(4, tail.Length)].SequenceEqual(BlfConstants.ObjectMagicBytes[..Math
                .Min(4, tail.Length)]))
            {
                _TruncatedFileObjectCount++;
                _RecordMark(FrameReadErrorKind.TruncatedStream, "Truncated BLF object header.");
            }
        }
        _MarkExhausted();
        return false;
    }

    #endregion

    #region Private Helpers

    /// <summary>Ends the scan: no further object is read, and the index seals its last partial groups.</summary>
    private void _MarkExhausted()
    {
        _DropCarryAsTruncated();
        _Exhausted = true;
        _Index.Complete();
    }

    /// <summary>Appends a mark for the failure just counted (see <see cref="RecordMarks"/>).</summary>
    private void _RecordMark(FrameReadErrorKind kind, string message)
    {
        if (!RecordMarks)
        {
            return;
        }
        LimitValue limit = _Options?.MaxReportedSkips ?? BlfSource.MaxReportedSkipsLimit.DefaultValue;
        if (_ReportedMarks < limit.Ceiling)
        {
            _ReportedMarks++;
            (Marks ??= []).Add(new(_Index.Count, kind, message));
        }
        else if (!_ReportedLimit)
        {
            _ReportedLimit = true;
            (Marks ??= []).Add(new(_Index.Count, FrameReadErrorKind.Other,
                BlfSource.MaxReportedSkipsLimit.HitMessage("Further scan problems are counted without individual reports", limit)));
        }
        else if (UnreportedSkips < int.MaxValue)
        {
            UnreportedSkips++;
        }
    }

    /// <summary>
    /// Decompresses a container and sets up the pending container for inner iteration.
    /// Prepends any carry-over tail from the previous container.
    /// </summary>
    private void _ProcessContainer(ReadOnlySpan<byte> objectData, ushort headerSize, long fileOffset)
    {
        // Container layout: [block header (16B)] [container header (16B)] [payload]. The block header's header_size
        // field of a LOG_CONTAINER covers the block header only (writers store 16), so the container header starts at
        // header_size; any header_size above 16 is extra bytes a reader has to skip. The payload follows the container
        // header. header_size is clamped to at least 16 so a corrupt smaller value cannot overlap the block header.

        // Bounds-check the container header offset before slicing.
        // A crafted huge headerSize would put containerHeaderOffset beyond objectData,
        // silently losing the container. Increment _CorruptedContainerCount so BlfSource
        // can surface the diagnostic through the error-tolerance pipeline.
        int containerHeaderOffset = Math.Max((int)headerSize, BlfConstants.BlockHeaderSize);
        int payloadOffset = containerHeaderOffset + BlfConstants.ContainerHeaderSize;
        if (containerHeaderOffset + BlfConstants.ContainerHeaderSize > objectData.Length)
        {
            _DropCarryAsTruncated();
            _CorruptedContainerCount++;
            _RecordMark(FrameReadErrorKind.CorruptedBlock, "Container header offset out of bounds.");
            return;
        }

        ReadOnlySpan<byte> containerHeaderData = objectData[containerHeaderOffset..];
        if (!BlfContainerHeader.TryParse(containerHeaderData, out BlfContainerHeader containerHeader))
        {
            // Unreachable while the bounds check above holds (the header is a fixed 16-byte structure and at least 16
            // bytes
            // are left), kept as a safety net: like every other container failure it is counted, so a container that is
            // lost can never vanish without a diagnostic.
            _DropCarryAsTruncated();
            _CorruptedContainerCount++;
            _RecordMark(FrameReadErrorKind.CorruptedBlock, "Container header offset out of bounds.");
            return;
        }

        ushort compressionMethod = containerHeader.CompressionMethod;
        uint uncompressedSize = containerHeader.UncompressedSize;

        // Compressed/raw payload starts after the header_size region and the container header.
        ReadOnlySpan<byte> payloadData = objectData.Length > payloadOffset
            ? objectData[payloadOffset..]
            : ReadOnlySpan<byte>.Empty;

        if (payloadData.IsEmpty && uncompressedSize == 0)
        {
            // Empty payload cannot complete a carried object; keep carry for a later container.
            return;
        }

        try
        {
            byte[] decoded;
            _Gate?.Wait();
            try
            {
                decoded = BlfContainer.Decompress(payloadData, compressionMethod, uncompressedSize,
                    _MaxUncompressedContainerSize);
            }
            finally
            {
                _Gate?.Release();
            }

            // Register the row before any object of this container is indexed: its virtual start resolves positions.
            _CurrentRow = _Index.AddContainer(fileOffset, decoded.Length);

            // Hand the blob to the owner before stitching: the cache key is the container's own bytes.
            OnContainerDecoded?.Invoke(fileOffset, decoded);
            _PendingContainer = _PrependCarry(decoded);
            _ContainerOffset = 0;
            _ContainerFileOffset = fileOffset;
        }
        catch (BlfDecompressionLimitExceededException ex) when (_Options is { ThrowsOnContainerLimit: false })
        {
            _DropCarryAsTruncated();
            _PendingContainer = null;
            _DecompressionFailures++;
            _RecordMark(FrameReadErrorKind.DecompressionFailure, ex.Message);
        }
        catch (Exception ex) when (ex is BlfException or OutOfMemoryException)
        {
            // Decompression failed (format error or OOM from untrusted uncompressedSize)
            // — skip this container. No partial state is committed: _PendingContainer stays
            // null and only the failure counter advances. The caller (BlfSource) reports
            // failures via DecompressionFailures.
            // BlfDecompressionLimitExceededException is intentionally not caught here
            // — it propagates to the BlfSource scanning path so the caller can react.
            _DropCarryAsTruncated();
            _PendingContainer = null;
            _DecompressionFailures++;
            _RecordMark(FrameReadErrorKind.Other, "Container decompression failed.");
        }
    }

    /// <summary>
    /// Prepends pending carry-over bytes to <paramref name="decoded"/>. Drops the carry
    /// (and counts a truncation) when the stitched size would exceed the decompress cap.
    /// </summary>
    private byte[] _PrependCarry(byte[] decoded)
    {
        if (_CarryOver is not { Length: > 0 })
        {
            _CarryPrefixLength = 0;
            return decoded;
        }

        int prefix = _CarryOver.Length;
        if (!BlfContainerCarry.TryStitch(_CarryOver, decoded, _MaxUncompressedContainerSize, out byte[] stitched))
        {
            _DropCarryAsTruncated();
            _CarryPrefixLength = 0;
            return decoded;
        }

        _CarryOver = null;
        _CarryPrefixLength = prefix;
        return stitched;
    }

    /// <summary>
    /// Drains objects from the pending decompressed container.
    /// Returns true if at least one frame-producing object was found.
    /// </summary>
    private bool _DrainPendingContainer(CancellationToken cancellationToken)
    {
        if (_PendingContainer is null)
        {
            return false;
        }

        bool foundFrame = false;
        ReadOnlySpan<byte> containerSpan = _PendingContainer.AsSpan();

        // Walk the objects of the decompressed blob. Nothing is copied or decoded here: each frame object only gets an
        // index entry, and the frame itself is rebuilt from the object header when it is read. The loop runs to the end
        // of
        // the blob; a tail shorter than a block header is handled by _FinishContainer (carry, padding, or garbage).
        while (_ContainerOffset + BlfConstants.BlockHeaderSize <= containerSpan.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadOnlySpan<byte> objectData = containerSpan[_ContainerOffset..];

            if (!BlfObjectHeaderParser.TryParse(objectData, _ContainerFileOffset + _ContainerOffset,
                    out BlfObjectInfo objInfo, out int skipDistance))
            {
                // Try to find next LOBJ magic within container
                int nextMagic = _FindLobjMagic(containerSpan[(_ContainerOffset + 1)..]);
                if (nextMagic < 0)
                {
                    // Remainder may be a split object or padding — finish rather than drop it.
                    _FinishContainer(containerSpan);
                    return foundFrame;
                }

                // Skipping padding is normal; skipping data is a corrupt object (same rule as the stream reader).
                if (!BlfContainerCarry.IsAllZeros(containerSpan.Slice(_ContainerOffset, 1 + nextMagic)))
                {
                    _CorruptedInnerObjectCount++;
                    _RecordMark(FrameReadErrorKind.CorruptedBlock, "Corrupt object inside a container skipped by LOBJ resynchronisation.");
                }

                _ContainerOffset += 1 + nextMagic;
                continue;
            }

            int objectStart = _ContainerOffset;
            _ContainerOffset += skipDistance;

            // Handle AppText within containers
            if (objInfo.ObjectType == BlfConstants.ObjTypeAppText)
            {
                _ProcessAppTextPayload(objInfo.Payload);
                continue;
            }

            if (!BlfConstants.IsFrameProducingType(objInfo.ObjectType))
            {
                continue;
            }

            // Index frame-producing objects from channel fields only — do not reconstruct FrameData.
            // A frame object whose channel field is cut off is a lost frame and is counted, not dropped silently.
            if (!BlfFrameDispatcher.TryGetChannel(objInfo.ObjectType, objInfo.Payload, out ushort ch))
            {
                _UnparsableObjectCount++;
                _RecordMark(FrameReadErrorKind.MalformedHeader, "Frame object could not be parsed (header or channel field cut off).");
                continue;
            }

            // Only where the object starts: type, channel, length, and timestamp are re-read from its header.
            if (objectStart < _CarryPrefixLength)
            {
                // Starts in the previous container's tail and continues here: the only case whose header may be split,
                // so the length is kept. The row and inner offset refer to the container where the object starts. The
                // carry
                // prefix holds the alignment zeros plus the start of exactly one object (a tail that contained a
                // complete
                // object would have been parsed in its own container), so only this first object can begin inside it.
                _Index.PushSpanningObject(_CarrySourceRow, _CarrySourceInnerOffset + objectStart, skipDistance);
            }
            else
            {
                _Index.PushContainerObject(_CurrentRow, objectStart - _CarryPrefixLength);
            }

            foundFrame = true;
        }

        _FinishContainer(containerSpan);
        return foundFrame;
    }

    /// <summary>
    /// Saves a partial LOBJ tail as carry-over, discards padding, or counts a truncated object
    /// (rules in <see cref="BlfContainerCarry.ClassifyTail"/>).
    /// </summary>
    private void _FinishContainer(ReadOnlySpan<byte> containerSpan)
    {
        ReadOnlySpan<byte> tail = _ContainerOffset < containerSpan.Length ? containerSpan[_ContainerOffset..] : [];
        switch (BlfContainerCarry.ClassifyTail(tail, _MaxObjectSize))
        {
            case BlfContainerTailKind.PartialObject:
                _CarryOver = tail.ToArray();

                // A tail that still begins in the previous container keeps that source identity, advancing the
                // inner offset past any leading alignment zeros skipped inside the carry prefix.
                if (_ContainerOffset >= _CarryPrefixLength)
                {
                    _CarrySourceRow = _CurrentRow;
                    _CarrySourceInnerOffset = _ContainerOffset - _CarryPrefixLength;
                }
                else
                {
                    _CarrySourceInnerOffset += _ContainerOffset;
                }

                break;
            case BlfContainerTailKind.Garbage:
                _TruncatedObjectCount++;
                _RecordMark(FrameReadErrorKind.CorruptedBlock, "Truncated BLF object at container boundary.");
                _CarryOver = null;
                break;
            default:
                _CarryOver = null;
                break;
        }

        _PendingContainer = null;
        _ContainerOffset = 0;
        _CarryPrefixLength = 0;
    }

    /// <summary>Drops a pending carry and counts it as a truncated object when non-empty.</summary>
    private void _DropCarryAsTruncated()
    {
        if (_CarryOver is { Length: > 0 })
        {
            _TruncatedObjectCount++;
            _RecordMark(FrameReadErrorKind.CorruptedBlock, "Truncated BLF object at container boundary.");
        }

        _CarryOver = null;
        _CarryPrefixLength = 0;
    }

    /// <summary>
    /// Processes a raw (non-container) frame-producing object from the file. An object whose header or channel field
    /// cannot be read is counted (<see cref="UnparsableObjectCount"/>), not dropped silently.
    /// </summary>
    private void _ProcessRawObject(ReadOnlySpan<byte> objectData, long fileOffset)
    {
        if (!BlfObjectHeaderParser.TryParse(objectData, fileOffset,
                out BlfObjectInfo objInfo, out int skipDistance)
            || !BlfFrameDispatcher.TryGetChannel(objInfo.ObjectType, objInfo.Payload, out ushort channel))
        {
            _UnparsableObjectCount++;
            _RecordMark(FrameReadErrorKind.MalformedHeader, "Frame object could not be parsed (header or channel field cut off).");
            return;
        }

        // Only the file offset: the header is re-read with the same skip-distance rules for random access.
        _Index.PushRawObject(fileOffset);
    }

    /// <summary>
    /// Processes an AppText object for channel name extraction.
    /// </summary>
    private void _ProcessAppText(ReadOnlySpan<byte> objectData, long objectFileOffset)
    {
        // The caller passes the offset where the object starts: _FileOffset has already advanced past the object when
        // the
        // outer loop gets here, so using the field would put a wrong StartOffset on the parsed header.
        if (!BlfObjectHeaderParser.TryParse(objectData, objectFileOffset,
                out BlfObjectInfo objInfo, out _))
        {
            return;
        }

        _ProcessAppTextPayload(objInfo.Payload);
    }

    /// <summary>
    /// Extracts channel name from AppText payload, stores it, and publishes a new immutable snapshot for readers on
    /// other threads. AppText records are rare (one per channel), so the copy costs nothing measurable.
    /// </summary>
    private void _ProcessAppTextPayload(ReadOnlySpan<byte> payload)
    {
        LimitValue limit = _Options?.MaxChannelNameLength ?? BlfSource.MaxChannelNameLengthLimit.DefaultValue;
        AppTextChannelName result = AppTextParser.ParseChannelName(payload, limit.Ceiling,
            out byte channelNumber, out byte busType, out string? name, out long length);
        if (result == AppTextChannelName.TooLong)
        {
            string message = BlfSource.MaxChannelNameLengthLimit.HitMessage(Invariant($"BLF channel name of {length} characters was skipped"), limit);
            _RecordMark(FrameReadErrorKind.Other, message);
        }
        if (result == AppTextChannelName.Valid)
        {
            _ChannelNames[(busType, channelNumber)] = name!;
            _ChannelNamesSnapshot = new Dictionary<(byte BusType, byte Channel), string>(_ChannelNames);
        }
    }

    /// <summary>
    /// Scans forward from the current file offset for the "LOBJ" magic.
    /// Used for corruption recovery.
    /// Searches in chunks of <see cref="_ScanForMagicChunkSize"/> bytes with a
    /// 3-byte overlap between chunks so that a magic sequence split across a
    /// chunk boundary is not missed.
    /// </summary>
    /// <returns>True if magic was found and <c>_FileOffset</c> was updated.</returns>
    private bool _ScanForMagic(CancellationToken cancellationToken)
    {
        // Search starting from the byte after the current position
        long searchFrom = _FileOffset + 1;
        long fileSize = _Backend.FileSize;

        while (searchFrom < fileSize - 3)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Fetch a chunk for magic scanning. The overlap of 3 bytes ensures
            // that a 4-byte magic sequence that spans a chunk boundary is found
            // in the next iteration.
            int chunkSize = (int)Math.Min(_ScanForMagicChunkSize, fileSize - searchFrom);
            ReadOnlySpan<byte> chunk = _Backend.GetSpan(searchFrom, chunkSize);

            int found = _FindLobjMagic(chunk);
            if (found >= 0)
            {
                _FileOffset = searchFrom + found;
                return true;
            }

            // Advance by chunkSize - 3 to preserve the overlap
            searchFrom += Math.Max(1, chunkSize - 3);
        }

        return false;
    }

    /// <summary>
    /// Chunk size used by <see cref="_ScanForMagic"/> when scanning for the LOBJ magic.
    /// 4 MiB with a 3-byte overlap (one byte less than the 4-byte magic) finds a magic that spans a chunk edge while a
    /// miss only touches a bounded window instead of the rest of a possibly huge mapped file. A constant of the
    /// recovery path, not a trust-boundary limit: the search only moves forward and ends at the end of the file.
    /// </summary>
    private const int _ScanForMagicChunkSize = 4 * 1024 * 1024;

    /// <summary>
    /// Searches for the "LOBJ" byte sequence in data.
    /// Returns the byte offset, or -1 if not found.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int _FindLobjMagic(ReadOnlySpan<byte> data) =>
        data.IndexOf(BlfConstants.ObjectMagicBytes);

    #endregion
}
