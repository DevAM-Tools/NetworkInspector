// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Pcapng;

/// <summary>
/// Stream-based frame source for PCAPNG and legacy PCAP data.
/// Implements <see cref="IFrameSource"/> for forward-only sequential reading
/// from any <see cref="Stream"/> (e.g., network streams, pipes, stdin).
/// Packet payload on <see cref="Frame"/> is the captured length. PCAPNG/PCAP <c>orig_len</c>
/// is not kept. A link type that is not a named <see cref="LinkType"/> member is passed through
/// with its number, as in <see cref="PcapngSource"/>.
/// <para>
/// Unlike <see cref="PcapngSource"/>, this class does not support random access
/// (<see cref="IRandomAccessFrameSource"/>). Frames are read one at a time and their bytes are copied out
/// of the reused block buffer: into one array per frame, or into shared slabs when
/// <see cref="PcapngSourceOptions.FrameSlabSize"/> is set.
/// </para>
/// </summary>
/// <remarks>
/// All existing format parsing code is reused via span-based APIs:
/// <see cref="PcapFormatDetection"/>, <see cref="EndianReader"/>,
/// <see cref="SectionInfo"/>, <see cref="InterfaceInfo"/>, etc.
/// A stream that is neither a <see cref="MemoryStream"/> nor a <see cref="BufferedStream"/> is read through a
/// <see cref="BufferedStream"/> of <see cref="StreamBufferSize"/> bytes, so the small header reads do not become one
/// system call each. With <c>leaveOpen = true</c> the buffer may have read ahead of the last parsed block.
/// <para>
/// A stream has no stable file position and cannot be re-read, so every <see cref="FrameReadErrorEventArgs"/> of this
/// source carries <c>FileOffset = -1</c>, and a framing error (a block length that cannot be trusted, a truncated
/// block)
/// ends the stream: the start of the next block cannot be found without trusting the length. A well-framed packet block
/// that is unusable is skipped and reading continues. A block or record above a limit (<see cref="PcapngReadLimits"/>)
/// is
/// stepped over in buffer-sized chunks without being kept, its trailing length checked, and reported with the same
/// sentence
/// as the file reader. Buffers grow only with the bytes that arrived, never to a declared length in advance. There is
/// no
/// wait limit: the caller owns the stream and its timeouts. <b>Thread-safety:</b> <see cref="NextFrame"/> is
/// single-threaded
/// and all parser state is unsynchronised; there is no random access, so unlike <see cref="PcapngSource"/> the sections
/// and the interface table need no lock-free publication.
/// </para>
/// </remarks>
public sealed class PcapngStreamSource : IFrameSource, IErrorTolerantFrameSource
{
    #region Fields

    /// <summary>Read buffer for streams that do not buffer themselves: 64 KiB.</summary>
    public const int StreamBufferSize = 64 * 1024;

    /// <summary>Data stream: the caller's stream, or a <see cref="BufferedStream"/> around it.</summary>
    private readonly Stream _Stream;

    /// <summary>Frame slab allocator; null when <see cref="PcapngSourceOptions.FrameSlabSize"/> is 0.</summary>
    private readonly FrameSlabAllocator? _Slabs;

    /// <summary>User-friendly display name.</summary>
    /// <inheritdoc />
    public string UiName { get; }

    /// <summary>Whether to leave the stream open on Dispose.</summary>
    private readonly bool _LeaveOpen;

    /// <summary>Whether the format has been detected and initial header parsed.</summary>
    private bool _Initialized;

    /// <summary>
    /// Whether the stream is exhausted: end of data, a fatal format error, a failed initialization, or a skip in strict
    /// mode. Set on the <c>NextFrame</c> thread only; once set, <see cref="NextFrame"/> returns <c>null</c>. Declared
    /// <c>volatile</c> like the other lifecycle flags (SOURCE_GUIDE §13.2), so plain reads and writes are
    /// acquire/release.
    /// </summary>
    private volatile bool _Exhausted;

    /// <summary>Whether Start() has been called.</summary>
    private volatile bool _Started;

    /// <summary>Atomic dispose latch (0 = live, 1 = disposed).</summary>
    private volatile int _Disposed;

    /// <summary>Sequential frame counter for FrameId assignment.</summary>
    private int _FrameIndex;

    #endregion

    #region Format state

    /// <summary>True if the file is legacy PCAP, false for PCAPNG.</summary>
    private bool _IsLegacy;

    /// <summary>
    /// PCAPNG sections (one per SHB encountered); the last one is current. A plain list: only the <c>NextFrame</c>
    /// thread
    /// touches it (the file source needs lock-free stores because <c>FrameById</c> reads its sections concurrently).
    /// </summary>
    private readonly List<SectionInfo> _Sections = [];

    /// <summary>Legacy PCAP file info (null for PCAPNG).</summary>
    private LegacyPcapInfo? _LegacyInfo;

    #endregion

    #region Interface registration

    /// <summary>Source ID assigned during Start().</summary>
    private FrameSourceId _SourceId;

    /// <summary>
    /// Registry for interface registration. Cleared by <see cref="Dispose"/> from any thread, hence volatile (the same
    /// publication rule as <see cref="PcapngSource"/>); every operation reads it once into a local and uses that
    /// snapshot.
    /// </summary>
    private volatile FrameInterfaceRegistry? _Registry;

    /// <summary>Registered interfaces by (section index, interface index); same table as
    /// <see cref="PcapngSource"/>.</summary>
    private readonly PcapInterfaceTable _Interfaces = new();

    /// <summary>
    /// Reusable buffer for block reads: one block body is read into it, parsed in place, and its packet bytes are
    /// copied out into the frame, so the steady state allocates only the frame data. Starts at 4 KiB and grows (never
    /// shrinks) in <see cref="_TryFillBlockBuffer"/> only as bytes arrive, up to the block or record limit. Also the
    /// scratch
    /// of <see cref="_TrySkipBytes"/>. Safe to reuse because the source is single-threaded and no span into it outlives
    /// one
    /// loop iteration.
    /// </summary>
    private byte[] _BlockBuffer = new byte[_InitialBlockBufferSize];

    /// <summary>Starting size of <see cref="_BlockBuffer"/>: 4 KiB, enough for every header and most packets.
    /// Tuning.</summary>
    private const int _InitialBlockBufferSize = 4096;

    /// <summary>Reusable 4-byte buffer for SHB byte-order magic reads and the trailing length of a skipped
    /// block.</summary>
    private readonly byte[] _MagicBuf = new byte[4];

    /// <summary>The limit values of this reader, taken from its options when it was created.</summary>
    private readonly PcapngReadLimits _Limits;

    /// <summary>Interface blocks of all sections so far, broken ones included (bounded by
    /// <c>pcapng.maxInterfaces</c>).</summary>
    private long _InterfaceCount;

    /// <summary>
    /// Reusable 8-byte buffer for PCAPNG block header reads: a field instead of a <c>stackalloc</c> inside the
    /// read loop (a <c>stackalloc</c> in a loop grows the stack frame on every iteration).
    /// </summary>
    private readonly byte[] _PcapNgHeaderBuf = new byte[8];

    /// <summary>Reusable 16-byte buffer for legacy PCAP record header reads.</summary>
    private readonly byte[] _LegacyHeaderBuf = new byte[PcapConstants.PcapPacketHeaderSize];

    #endregion

    #region Error tolerance statistics

    /// <summary>Frames returned by <see cref="NextFrame"/>; volatile so statistics readers on any thread see
    /// it.</summary>
    private volatile int _ReadFrameCount;

    /// <summary>Skipped frames and blocks; saturates at <see cref="int.MaxValue"/> instead of wrapping.</summary>
    private readonly SaturatingVolatileCounter _SkippedFrameCount = new();

    /// <summary>Reported errors; saturates at <see cref="int.MaxValue"/> instead of wrapping.</summary>
    private readonly SaturatingVolatileCounter _ErrorCount = new();

    #endregion

    #region Construction

    /// <summary>
    /// Creates the source. A stream that is neither a <see cref="MemoryStream"/> nor a <see cref="BufferedStream"/> is
    /// wrapped, so the many 4 to 16 byte header reads are served from a buffer.
    /// </summary>
    private PcapngStreamSource(Stream stream, string uiName, bool leaveOpen, PcapngSourceOptions options)
    {
        // Header reads are 4 to 16 bytes; on an unbuffered stream each would be a system call.
        _Stream = stream is MemoryStream or BufferedStream ? stream : new BufferedStream(stream, StreamBufferSize);
        UiName = uiName;
        _LeaveOpen = leaveOpen;
        ErrorTolerance = options.ErrorTolerance;
        _Slabs = FrameSlabAllocator.CreateOrNull(options.FrameSlabSize);
        _Limits = new PcapngReadLimits(options);
    }

    /// <summary>
    /// Creates a new <see cref="PcapngStreamSource"/> that reads from the given stream.
    /// The stream must be readable. Format detection occurs on the first call to
    /// <see cref="NextFrame"/> (after <see cref="Start"/>).
    /// </summary>
    /// <param name="stream">A readable stream containing PCAPNG or legacy PCAP data.</param>
    /// <param name="uiName">Display name shown in the UI. Must not be null (as for
    /// <see cref="PcapngSource.FromData"/>).</param>
    /// <param name="leaveOpen">
    /// If <c>true</c>, the stream is not disposed when this source is disposed.
    /// </param>
    /// <param name="options">
    /// Reader options, or null for defaults. The stream reader applies <see cref="PcapngSourceOptions.ErrorTolerance"/>
    /// (initial <see cref="ErrorTolerance"/>), <see cref="PcapngSourceOptions.FrameSlabSize"/>, and the limits
    /// <see cref="PcapngSourceOptions.MaxBlockSize"/>, <see cref="PcapngSourceOptions.MaxRecordSize"/>,
    /// <see cref="PcapngSourceOptions.MaxRecordSizeWithoutSnapLength"/>, and
    /// <see cref="PcapngSourceOptions.MaxInterfaces"/>
    /// (read once, here); the file-only members are ignored.
    /// </param>
    /// <returns>A new PcapngStreamSource ready for <see cref="Start"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="uiName"/> is
    /// null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> is not readable.</exception>
    public static PcapngStreamSource FromStream(
        Stream stream, string uiName = "Stream", bool leaveOpen = false, PcapngSourceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);

        // A null name used to be stored and surface later (UiName is a non-nullable property); PcapngSource.FromData
        // rejects it at the factory, and so does this one.
        ArgumentNullException.ThrowIfNull(uiName);
        if (!stream.CanRead)
        {
            throw new ArgumentException("Stream must be readable.", nameof(stream));
        }

        return new PcapngStreamSource(stream, uiName, leaveOpen, options ?? new());
    }

    #endregion

    #region IFrameSource

    /// <inheritdoc />
    public string? Description => null;

    /// <inheritdoc />
    /// <remarks>Always <c>null</c> for stream sources — the total is unknown until the stream is exhausted.</remarks>
    public int? EstimatedFrameCount => null;

    /// <inheritdoc />
    public bool IsRunning => _Started && _Disposed == 0;

    // ── IErrorTolerantFrameSource / IFrameSourceStatistics ────────────────────

    /// <inheritdoc/>
    public int ReadFrameCount => _ReadFrameCount;

    /// <inheritdoc/>
    public int SkippedFrameCount => _SkippedFrameCount.Value;

    /// <inheritdoc/>
    public int ErrorCount => _ErrorCount.Value;

    /// <inheritdoc/>
    public bool HasErrors => _ErrorCount.Value > 0;

    /// <inheritdoc/>
    /// <remarks>Initialised from <see cref="PcapngSourceOptions.ErrorTolerance"/>; may be changed at any
    /// time.</remarks>
    public ErrorToleranceMode ErrorTolerance
    {
        get; set;
    }

    /// <inheritdoc/>
    public event EventHandler<FrameReadErrorEventArgs>? FrameSkipped;

    /// <inheritdoc />
    public void Start(FrameSourceId sourceId, FrameInterfaceRegistry registry)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);
        if (_Started)
        {
            throw new InvalidOperationException("The source has already been started.");
        }

        ArgumentNullException.ThrowIfNull(registry);
        _SourceId = sourceId;
        _Registry = registry;
        _Started = true;
        _FrameIndex = 0;
    }

    /// <inheritdoc />
    /// <remarks>
    /// This method is <b>not</b> thread-safe. It must be called from a single thread only.
    /// All mutable state (stream position, section list, frame index) is accessed without synchronization.
    /// A <see cref="FrameSkipped"/> handler runs on this thread inside the call.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    /// <exception cref="InvalidOperationException"><see cref="Start"/> has not been called, or the frame ids are used
    /// up.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="PcapException">The first bytes of the stream are not a recognised capture format.</exception>
    public Frame? NextFrame(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);

        if (!_Started)
        {
            throw new InvalidOperationException(Invariant($"{UiName} has not been started. Call Start() first."));
        }

        if (_Exhausted)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Detect format on first call (deferred so Start() doesn't throw)
        if (!_Initialized)
        {
            bool initialized;
            try
            {
                initialized = _Initialize();
            }
            catch
            {
                // Initialization failed catastrophically: prevent re-entry into the parser
                // with corrupt state when a caller swallows the exception and calls NextFrame()
                // again.
                _Exhausted = true;
                throw;
            }
            if (!initialized)
            {
                _Exhausted = true;
                return null;
            }
            _Initialized = true;

            // A report of the first section header (its options above the block limit) ends a strict read here.
            if (_Exhausted)
            {
                return null;
            }
        }

        if (_IsLegacy)
        {
            return _NextFrameLegacy(cancellationToken);
        }

        return _NextFramePcapNg(cancellationToken);
    }

    #endregion

    #region IDisposable

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) != 0)
        {
            return;
        }

        // Clear the registry reference so the session can be GC'd after Dispose().
        _Registry = null;
        if (!_LeaveOpen)
        {
            // Only an ObjectDisposedException (the caller's stream was already disposed) is swallowed, so Dispose stays
            // idempotent; any other failure of the stream propagates. Disposing the BufferedStream wrapper also
            // disposes the caller's stream.
            try
            {
                _Stream.Dispose();
            }
            catch (ObjectDisposedException) { /* idempotent — stream already disposed */ }
        }

        // With leaveOpen a BufferedStream wrapper is simply dropped: disposing it would close the caller's stream.

        GC.SuppressFinalize(this);
    }

    #endregion

    #region Initialization

    /// <summary>
    /// Detects the capture format, parses the initial header (SHB or legacy global header),
    /// and registers the first interfaces.
    /// </summary>
    /// <returns>True if initialization succeeded; false if the stream is too short or corrupt.</returns>
    /// <exception cref="PcapException">The stream contains an unrecognized format.</exception>
    private bool _Initialize()
    {
        // Read enough bytes for format detection (at least 12 bytes for SHB detection)
        Span<byte> detectionBuffer = stackalloc byte[PcapFormatDetection.MinDetectionBytes];
        if (!_TryReadExact(detectionBuffer, out int consumed))
        {
            if (consumed > 0)
            {
                _ = _End(FrameReadErrorKind.TruncatedStream, "Stream truncated while reading capture header.");
            }

            return false;
        }

        if (!PcapFormatDetection.TryDetect(detectionBuffer, out FormatDetectionResult detection))
        {
            throw new PcapException("Unrecognized capture file format in stream.");
        }

        if (detection.Format == FileFormat.PcapNg)
        {
            _IsLegacy = false;
            return _InitializePcapNg(detectionBuffer);
        }

        _IsLegacy = true;
        return _InitializeLegacyPcap(detectionBuffer, detection);
    }

    /// <summary>
    /// Reads the Section Header Block from the stream and creates the first section.
    /// The detection buffer already contains the first 12 bytes (block type + length + byte order magic).
    /// </summary>
    private bool _InitializePcapNg(ReadOnlySpan<byte> detectionBytes)
    {
        // We have the first 12 bytes: block_type(4) + block_total_length(4) + byte_order_magic(4)
        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(detectionBytes[8..]);
        bool swap = magic == PcapConstants.PcapngSwappedMagic;
        uint blockLength = new EndianReader(swap).ReadU32(detectionBytes[4..]);

        // A first SHB whose length can never be valid is fatal: nothing can be read without a section.
        if (!PcapPadding.TryRoundBlockLength(blockLength, out uint roundedLength))
        {
            throw new PcapException(Invariant($"SHB block length {blockLength} cannot be rounded to a multiple of 4."));
        }

        if (roundedLength < PcapConstants.ShbFixedSize)
        {
            throw new PcapException(Invariant($"SHB block length {roundedLength} is less than minimum {PcapConstants.ShbFixedSize}."));
        }

        // Everything else (limit, body read, trailing length, section length, options) uses the routine that parses
        // every
        // later SHB, so both paths apply one set of checks. A cut first block is reported and ends the stream (false);
        // one
        // above the block limit opens its section without its options, like the file reader.
        return _ReadSectionHeader(
            swap, blockLength, detectionBytes[..8], detectionBytes[8..PcapFormatDetection.MinDetectionBytes],
                first: true);
    }

    /// <summary>
    /// Parses the legacy PCAP global header (24 bytes).
    /// The detection buffer already contains the first 12 bytes.
    /// </summary>
    private bool _InitializeLegacyPcap(ReadOnlySpan<byte> detectionBytes, FormatDetectionResult detection)
    {
        // Need 24 bytes total; we have 12. The block buffer (at least 4 KiB) holds the whole header.
        byte[] headerBuffer = _BlockBuffer;
        detectionBytes.CopyTo(headerBuffer);

        int remaining = PcapConstants.PcapGlobalHeaderSize - PcapFormatDetection.MinDetectionBytes;
        if (!_TryReadExact(headerBuffer.AsSpan(PcapFormatDetection.MinDetectionBytes, remaining)))
        {
            return _End(FrameReadErrorKind.TruncatedStream, "Stream truncated while reading legacy PCAP global header.");
        }

        bool swap = detection.ByteSwapped;
        EndianReader reader = new(swap);

        // Global header layout: magic(4) version(2+2) thiszone(4) sigfigs(4) snaplen(4 at offset 16) network(4 at
        // offset 20).
        // The snaplen stays as declared (0 = not declared): PcapngReadLimits.TryAcceptLegacyRecord bounds incl_len with
        // it.
        uint rawNetwork = reader.ReadU32(headerBuffer.AsSpan(20));
        uint rawSnapLen = reader.ReadU32(headerBuffer.AsSpan(16));

        _LegacyInfo = new LegacyPcapInfo(swap, detection.NanosecondTimestamps, (ushort)rawNetwork, rawSnapLen);

        // Register the single default interface
        _RegisterLegacyInterface();
        return true;
    }

    #endregion

    #region NextFrame

    /// <summary>
    /// Reads PCAPNG blocks from the stream until a packet block is found.
    /// Processes SHB/IDB blocks inline and skips unknown block types.
    /// </summary>
    private Frame? _NextFramePcapNg(CancellationToken cancellationToken)
    {
        Span<byte> headerBytes = _PcapNgHeaderBuf;

        while (true)
        {
            // Step 1: Read block type (4 bytes) + block total length (4 bytes)
            cancellationToken.ThrowIfCancellationRequested();
            if (!_TryReadExact(headerBytes, out int consumed))
            {
                if (consumed > 0)
                {
                    return _EndNull(FrameReadErrorKind.TruncatedStream, "Truncated capture record header.");
                }
                _Exhausted = true;
                return null;
            }

            uint rawBlockType = BinaryPrimitives.ReadUInt32LittleEndian(headerBytes);

            uint blockType;
            uint blockLength;
            bool swap;

            if (rawBlockType == PcapConstants.BlockTypeSHB)
            {
                // SHB: need to read the byte-order magic to determine endianness
                // Read at least 4 more bytes (magic) before we know the byte order
                Span<byte> magicBuf = _MagicBuf;
                if (!_TryReadExact(magicBuf))
                {
                    // Stream truncated mid-SHB (header read succeeded but magic read failed)
                    _HandleSkip(new FrameReadErrorEventArgs
                    {
                        FrameIndex = _FrameIndex,
                        FileOffset = -1,
                        Kind = FrameReadErrorKind.TruncatedStream,
                        Message = "Stream truncated while reading SHB byte-order magic."
                    });
                    _Exhausted = true;
                    return null;
                }

                uint byteOrderMagic = BinaryPrimitives.ReadUInt32LittleEndian(magicBuf);
                if (byteOrderMagic is not (PcapConstants.PcapngMagic or PcapConstants.PcapngSwappedMagic))
                {
                    return _EndNull(FrameReadErrorKind.MalformedHeader, "Invalid section byte-order magic.");
                }
                swap = byteOrderMagic == PcapConstants.PcapngSwappedMagic;

                EndianReader shbReader = new(swap);
                blockLength = shbReader.ReadU32(headerBytes[4..]);

                // Read the rest of the SHB block (already read 12 bytes: 8 header + 4 magic). Every way it can end the
                // stream
                // is reported by the routine with its own sentence; a strict read also ends after a reported limit hit.
                if (!_ReadSectionHeader(swap, blockLength, headerBytes, magicBuf, first: false, cancellationToken)
                    || _Exhausted)
                {
                    return null;
                }

                continue;
            }

            // Non-SHB blocks: use current section's byte order. Every check below that fails ends the stream instead of
            // skipping the block: the length field decides where the next block starts, and a stream cannot seek back
            // to
            // resynchronise. The same checks guard the file scanner (it, too, stops at an untrustworthy length).
            if (_Sections.Count == 0)
            {
                // A data block arrived before any Section Header Block, which means
                // the stream is corrupt.  Report the skip so ErrorCount is accurate. (Defensive: unreachable after a
                // successful initialization, which always adds the first section.)
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = _FrameIndex,
                    FileOffset = -1,
                    Kind = FrameReadErrorKind.CorruptedBlock,
                    Message = "Non-SHB block encountered before any Section Header Block; stream may be corrupt."
                });
                _Exhausted = true;
                return null;
            }

            swap = _Sections[^1].ByteSwapped;
            EndianReader reader = new(swap);
            blockType = reader.Swap(rawBlockType);
            blockLength = reader.ReadU32(headerBytes[4..]);

            if (!PcapPadding.TryRoundBlockLength(blockLength, out uint roundedLength))
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = _FrameIndex,
                    FileOffset = -1,
                    Kind = FrameReadErrorKind.CorruptedBlock,
                    Message = Invariant($"PCAPNG block length {blockLength} cannot be rounded to a multiple of 4."),
                });
                _Exhausted = true;
                return null;
            }

            blockLength = roundedLength;
            if (blockLength < PcapConstants.MinBlockSize)
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = _FrameIndex,
                    FileOffset = -1,
                    Kind = FrameReadErrorKind.CorruptedBlock,
                    Message = Invariant($"PCAPNG block length {blockLength} is below the minimum block size."),
                });
                _Exhausted = true;
                return null;
            }

            // A block above pcapng.maxBlockSize is stepped over without keeping its bytes (the same limit and sentence
            // as the
            // file scanner, so a block one reader accepts is accepted by the other). The check runs on the unsigned
            // value
            // first, so the int casts below are exact: the ceiling is at most 2,147,483,644.
            LimitValue blockLimit = _Limits.MaxBlockSize;
            if (blockLength > Math.Min(blockLimit.Ceiling, PcapConstants.MaxBlockSizeCeiling))
            {
                if (!_StepOverOversizeBlock(blockType, blockLength, swap, blockLimit, cancellationToken) || _Exhausted)
                {
                    return null;
                }

                continue;
            }

            // Read the remaining block body: blockLength - 8 (header) bytes (body includes the trailing 4-byte
            // block_total_length copy). The buffer grows only with the bytes that arrive, so a hostile 8-byte header
            // that is
            // followed by a trickle holds memory for what it sent, not for what it declared.
            int bodySize = (int)blockLength - 8;
            if (!_TryFillBlockBuffer(0, bodySize, cancellationToken))
            {
                // Stream truncated mid-block (header read succeeded but body read failed)
                return _EndNull(FrameReadErrorKind.TruncatedStream,
                    Invariant($"Stream truncated while reading block body (type=0x{blockType:X}, expected {bodySize} bytes)."));
            }

            ReadOnlySpan<byte> bodySpan = _BlockBuffer.AsSpan(0, bodySize);
            if (!PcapngBlockLayout.TryValidatePcapngBlockLength(blockLength, bodySpan[^4..], swap, out _))
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = _FrameIndex,
                    FileOffset = -1,
                    Kind = FrameReadErrorKind.CorruptedBlock,
                    Message = "PCAPNG trailing block_total_length does not match the leading length.",
                });
                _Exhausted = true;
                return null;
            }

            // The block is complete and its framing is valid, so unusable content is skipped (reported) and reading
            // continues with the next block. The three packet cases share one shape: a parsed packet whose Frame could
            // not be created was already reported by _CreateTrackedFrame (frame == null, and in strict mode the stream
            // is
            // exhausted); a packet the parser rejected is reported here. Skips never end the loop: a null result of
            // NextFrame means end of stream.
            switch (blockType)
            {
                case PcapConstants.BlockTypeIDB:
                    if (!_ProcessInterfaceDescription(bodySpan, blockLength) || _Exhausted)
                    {
                        return null;
                    }

                    continue;

                case PcapConstants.BlockTypeEPB:
                    {
                        ScanPacketResult epbResult = _TryScanEnhancedPacket(bodySpan, blockLength, out Frame? epbFrame);
                        if (epbResult == ScanPacketResult.Frame)
                        {
                            if (epbFrame is not null)
                            {
                                return epbFrame;
                            }

                            if (_Exhausted)
                            {
                                return null;
                            }

                            continue;
                        }

                        _HandlePacketScanSkip(epbResult);
                        if (_Exhausted)
                        {
                            return null;
                        }

                        continue;
                    }

                case PcapConstants.BlockTypeSPB:
                    {
                        ScanPacketResult spbResult = _TryScanSimplePacket(bodySpan, blockLength, out Frame? spbFrame);
                        if (spbResult == ScanPacketResult.Frame)
                        {
                            if (spbFrame is not null)
                            {
                                return spbFrame;
                            }

                            if (_Exhausted)
                            {
                                return null;
                            }

                            continue;
                        }

                        _HandlePacketScanSkip(spbResult);
                        if (_Exhausted)
                        {
                            return null;
                        }

                        continue;
                    }

                case PcapConstants.BlockTypePB:
                    {
                        ScanPacketResult pbResult = _TryScanObsoletePacket(bodySpan, blockLength, out Frame? pbFrame);
                        if (pbResult == ScanPacketResult.Frame)
                        {
                            if (pbFrame is not null)
                            {
                                return pbFrame;
                            }

                            if (_Exhausted)
                            {
                                return null;
                            }

                            continue;
                        }

                        _HandlePacketScanSkip(pbResult);
                        if (_Exhausted)
                        {
                            return null;
                        }

                        continue;
                    }

                default:
                    // Unknown block type — already consumed, skip
                    continue;
            }
        }
    }

    /// <summary>
    /// Reads the rest of a Section Header Block whose first 12 bytes were consumed and opens its section. A block above
    /// <c>pcapng.maxBlockSize</c> opens its section from the 24 fixed bytes; its options are stepped over without being
    /// kept
    /// and the hit is reported (the file scanner does the same). Every way the block can end the stream is reported
    /// here.
    /// </summary>
    /// <param name="swap">Whether byte swapping is needed.</param>
    /// <param name="blockLength">Total block length from the header (not rounded yet).</param>
    /// <param name="headerBytes">First 8 bytes: block_type + block_total_length.</param>
    /// <param name="magicBytes">4 bytes of byte-order magic.</param>
    /// <param name="first">
    /// True for the first SHB of the stream: a trailing length that does not match is a <see cref="PcapException"/>
    /// there
    /// (the stream is not PCAPNG), while a later SHB only ends the stream with a report.
    /// </param>
    /// <param name="cancellationToken">Checked between stream reads.</param>
    /// <returns>
    /// <see langword="true"/> when the section was opened; <see langword="false"/> when the stream ended (reported).
    /// </returns>
    /// <exception cref="PcapException"><paramref name="first"/> is set and the trailing length does not
    /// match.</exception>
    private bool _ReadSectionHeader(
        bool swap,
        uint blockLength,
        ReadOnlySpan<byte> headerBytes,
        ReadOnlySpan<byte> magicBytes,
        bool first,
        CancellationToken cancellationToken = default)
    {
        // Section indexes are ushort; a 65 536th section would wrap onto section 0 (same bound and sentence as the file
        // scanner, IncrementalScanner.MaxSections).
        if (_Sections.Count >= IncrementalScanner.MaxSections)
        {
            return _End(FrameReadErrorKind.Other, PcapngReadLimits.SectionLimitMessage());
        }

        if (!PcapPadding.TryRoundBlockLength(blockLength, out uint roundedLength) || roundedLength < PcapConstants
            .ShbFixedSize)
        {
            return _End(FrameReadErrorKind.CorruptedBlock,
                Invariant($"Section Header Block length {blockLength} is not a valid block length; the stream may be corrupt."));
        }

        // The 12 bytes already consumed are put back in front of the body so the shared parser sees the block as the
        // file
        // scanner does. The block buffer holds at least 4 KiB, more than the fixed part.
        blockLength = roundedLength;
        headerBytes.CopyTo(_BlockBuffer);
        magicBytes.CopyTo(_BlockBuffer.AsSpan(8));
        LimitValue blockLimit = _Limits.MaxBlockSize;
        bool oversize = blockLength > Math.Min(blockLimit.Ceiling, PcapConstants.MaxBlockSizeCeiling);
        int keptLength = oversize
            ? SectionHeaderBlock.Size
            : (int)blockLength;

        // An oversize block keeps its 24 fixed bytes; the options are stepped over in chunks and the trailing length
        // lands in
        // the 4-byte buffer. Otherwise the whole block is read, the buffer growing only with the bytes that arrive.
        bool complete = oversize
            ? _TryFillBlockBuffer(12, SectionHeaderBlock.Size - 12, cancellationToken)
                && _TrySkipBytes(blockLength - SectionHeaderBlock.Size - 4L, cancellationToken)
                && _TryReadExact(_MagicBuf)
            : _TryFillBlockBuffer(12, (int)blockLength - 12, cancellationToken);
        if (!complete)
        {
            return _End(FrameReadErrorKind.TruncatedStream,
                Invariant($"Stream truncated while reading SHB body (block length {blockLength})."));
        }

        ReadOnlySpan<byte> trailer = oversize
            ? _MagicBuf
            : _BlockBuffer.AsSpan((int)blockLength - 4, 4);
        if (!PcapngBlockLayout.TryValidatePcapngBlockLength(blockLength, trailer, swap, out _))
        {
            if (first)
            {
                throw new PcapException("SHB trailing block_total_length does not match the leading length.");
            }

            return _End(FrameReadErrorKind.CorruptedBlock, _TrailerMismatch);
        }

        if (!PcapngPacketBlocks.TryReadShb(
                _BlockBuffer.AsSpan(0, keptLength),
                swap,
                blockLength,
                out long sectionLength,
                out ReadOnlySpan<byte> optionData))
        {
            return _End(FrameReadErrorKind.CorruptedBlock, "Failed to parse a subsequent Section Header Block.");
        }

        // Informational only: just the file source searches sections by start offset. 0 when the stream cannot report
        // a position.
        long startOffset = 0;
        if (_Stream.CanSeek)
        {
            startOffset = _Stream.Position - blockLength;
        }

        // optionData aliases the reused block buffer; ParseShbOptions decodes the strings (copies) before the buffer
        // is reused by the next block. An oversize block passed only its fixed part, so it has no options here.
        SectionInfo section = new(swap, sectionLength, startOffset);
        if (!optionData.IsEmpty)
        {
            section.ParseShbOptions(optionData);
        }

        _Sections.Add(section);
        if (oversize)
        {
            _Report(FrameReadErrorKind.Other,
                PcapngReadLimits.BlockLimitMessage(PcapConstants.BlockTypeSHB, blockLength, "was read without its options", blockLimit));
        }

        return true;
    }

    /// <summary>
    /// Processes an Interface Description Block.
    /// The body span starts after the 8-byte block header (contains link_type, reserved, snap_len, options, trailing
    /// length).
    /// </summary>
    /// <returns><see langword="false"/> when <c>pcapng.maxInterfaces</c> ended the stream (reported).</returns>
    private bool _ProcessInterfaceDescription(ReadOnlySpan<byte> bodySpan, uint blockLength)
    {
        SectionInfo section = _Sections[^1];
        if (!PcapngPacketBlocks.TryReadIdb(
                bodySpan,
                bodyOmits8ByteHeader: true,
                section.ByteSwapped,
                blockLength,
                out IdbFields idb))
        {
            // Same rule as the file scanner (IncrementalScanner): a malformed IDB keeps its interface index and is
            // reported,
            // otherwise every later interface of the section would shift by one and its packets would be attributed to
            // the
            // wrong interface.
            int placeholderIndex = _AddInterface(InterfaceInfo.CreateMalformed());
            if (placeholderIndex >= 0)
            {
                _Report(FrameReadErrorKind.MalformedHeader,
                    Invariant($"Interface Description Block {placeholderIndex} is malformed; its packets are skipped."));
            }

            return placeholderIndex != _InterfaceLimitReached;
        }

        InterfaceInfo info = section.ParseIdbOptions(idb.LinkType, idb.SnapLength, idb.OptionData);
        return _AddInterface(info) != _InterfaceLimitReached;
    }

    /// <summary>Result of <see cref="_AddInterface"/> when <c>pcapng.maxInterfaces</c> ended the stream.</summary>
    private const int _InterfaceLimitReached = int.MinValue;

    /// <summary>
    /// Adds one interface to the current section with the bounds and reports of the file scanner
    /// (<c>IncrementalScanner._AddInterface</c>): the interface limit ends the stream, a full section ignores the block
    /// with a report, and an interface whose clock 64-bit timestamps cannot hold is reported once.
    /// </summary>
    /// <param name="info">A parsed interface, or the placeholder of a broken or refused block.</param>
    /// <returns>
    /// The interface index; <c>-1</c> when the section is full; <see cref="_InterfaceLimitReached"/> when the interface
    /// limit
    /// ended the stream.
    /// </returns>
    /// <remarks>Sync: <c>IncrementalScanner._AddInterface</c> (same order of bounds, same sentences).</remarks>
    private int _AddInterface(InterfaceInfo info)
    {
        LimitValue interfaceLimit = _Limits.MaxInterfaces;
        if (_InterfaceCount >= interfaceLimit.Ceiling)
        {
            _ = _End(FrameReadErrorKind.Other, PcapngReadLimits.InterfaceLimitMessage(_InterfaceCount, interfaceLimit));
            return _InterfaceLimitReached;
        }

        SectionInfo section = _Sections[^1];
        int sectionIndex = _Sections.Count - 1;
        int index = section.AddInterface(info);
        if (index < 0)
        {
            _Report(FrameReadErrorKind.Other, PcapngReadLimits.InterfacesPerSectionMessage(sectionIndex));
            return -1;
        }

        _InterfaceCount++;
        _RegisterPcapNgInterface(section, (ushort)sectionIndex, (ushort)index, info);

        return index;
    }

    /// <summary>
    /// Steps over a block above <c>pcapng.maxBlockSize</c> without keeping its bytes, checks its trailing length, and
    /// reports
    /// it: an interface block keeps its position as a broken interface, any other block (a packet included) is skipped.
    /// </summary>
    /// <param name="blockType">The block type in the byte order of the section.</param>
    /// <param name="blockLength">The rounded block length, above the block ceiling.</param>
    /// <param name="swap">Byte order of the section.</param>
    /// <returns><see langword="false"/> when the stream ended (cut, broken trailer, or the interface limit;
    /// reported).</returns>
    /// <remarks>Sync: <c>IncrementalScanner._StepOverOversizeBlock</c> (same outcomes and sentences).</remarks>
    /// <param name="blockLimit">The configured limit sampled for this decision.</param>
    /// <param name="cancellationToken">Checked between skip chunks.</param>
    private bool _StepOverOversizeBlock(
        uint blockType,
        uint blockLength,
        bool swap,
        LimitValue blockLimit,
        CancellationToken cancellationToken)
    {
        // 8 header bytes are consumed; the body without its trailing length is discarded in chunks, then the trailer is
        // read.
        if (!_TrySkipBytes(blockLength - 12L, cancellationToken) || !_TryReadExact(_MagicBuf))
        {
            return _End(FrameReadErrorKind.CorruptedBlock, PcapngReadLimits.BlockLimitMessage(blockType, blockLength,
                "was truncated", blockLimit));
        }

        if (!PcapngBlockLayout.TryValidatePcapngBlockLength(blockLength, _MagicBuf, swap, out _))
        {
            return _End(FrameReadErrorKind.CorruptedBlock, _TrailerMismatch);
        }

        string message;
        if (blockType == PcapConstants.BlockTypeIDB)
        {
            int index = _AddInterface(InterfaceInfo.CreateMalformed());
            if (index == _InterfaceLimitReached)
            {
                return false;
            }

            message = PcapngReadLimits.InterfaceBlockLimitMessage(blockLength, index, blockLimit);
        }
        else
        {
            message = PcapngReadLimits.BlockLimitMessage(blockType, blockLength, "was skipped", blockLimit);
        }

        _Report(FrameReadErrorKind.Other, message);
        return true;
    }

    /// <summary>
    /// Tries to scan an Enhanced Packet Block from the body span.
    /// Body starts after the 8-byte block header. orig_len is ignored.
    /// </summary>
    private ScanPacketResult _TryScanEnhancedPacket(ReadOnlySpan<byte> bodySpan, uint blockLength, out Frame? frame)
    {
        frame = null;
        if (_Sections.Count == 0)
        {
            return ScanPacketResult.SkipMalformed;
        }

        ScanPacketResult result = PcapngPacketBlocks.TryReadEpb(
            bodySpan,
            bodyOmits8ByteHeader: true,
            _Sections[^1].ByteSwapped,
            blockLength,
            _Sections[^1],
            out EpbFields fields);
        if (result != ScanPacketResult.Frame)
        {
            return result;
        }

        frame = _FrameFromPacketFields(fields);
        return ScanPacketResult.Frame;
    }

    /// <summary>Tries to scan a Simple Packet Block from the body span.</summary>
    private ScanPacketResult _TryScanSimplePacket(ReadOnlySpan<byte> bodySpan, uint blockLength, out Frame? frame)
    {
        frame = null;
        if (_Sections.Count == 0)
        {
            return ScanPacketResult.SkipMalformed;
        }

        ScanPacketResult result = PcapngPacketBlocks.TryReadSpb(
            bodySpan,
            bodyOmits8ByteHeader: true,
            _Sections[^1].ByteSwapped,
            blockLength,
            _Sections[^1],
            out EpbFields fields);
        if (result != ScanPacketResult.Frame)
        {
            return result;
        }

        frame = _FrameFromPacketFields(fields);
        return ScanPacketResult.Frame;
    }

    /// <summary>Tries to scan an Obsolete Packet Block from the body span. orig_len is ignored.</summary>
    private ScanPacketResult _TryScanObsoletePacket(ReadOnlySpan<byte> bodySpan, uint blockLength, out Frame? frame)
    {
        frame = null;
        if (_Sections.Count == 0)
        {
            return ScanPacketResult.SkipMalformed;
        }

        ScanPacketResult result = PcapngPacketBlocks.TryReadPb(
            bodySpan,
            bodyOmits8ByteHeader: true,
            _Sections[^1].ByteSwapped,
            blockLength,
            _Sections[^1],
            out EpbFields fields);
        if (result != ScanPacketResult.Frame)
        {
            return result;
        }

        frame = _FrameFromPacketFields(fields);
        return ScanPacketResult.Frame;
    }

    /// <summary>
    /// Copies the packet bytes into a tracked <see cref="Frame"/>. Stream payloads cannot alias the reused block
    /// buffer,
    /// so they go into a slab region when slabs are on, otherwise into a new array.
    /// </summary>
    private Frame? _FrameFromPacketFields(EpbFields fields)
    {
        ReadOnlyMemory<byte> frameData = _CopyFrameBytes(fields.PacketData);
        ushort sectionIndex = (ushort)(_Sections.Count - 1);
        return _CreateTrackedFrame(sectionIndex, (ushort)fields.InterfaceId, fields.TimestampNanos, frameData);
    }

    /// <summary>Copies frame bytes out of a reused buffer: into the slab when slabs are on, otherwise into a new
    /// array.</summary>
    private ReadOnlyMemory<byte> _CopyFrameBytes(ReadOnlySpan<byte> source)
    {
        if (_Slabs is null)
        {
            return source.ToArray();
        }

        Memory<byte> region = _Slabs.Allocate(source.Length);
        source.CopyTo(region.Span);
        return region;
    }

    /// <summary>
    /// Raises <see cref="FrameSkipped"/> for a packet-block parse failure. A packet of an interface whose clock was
    /// reported
    /// once (when its block was read) is only counted, as in the file reader.
    /// </summary>
    /// <param name="result">Why the packet produced no frame.</param>
    private void _HandlePacketScanSkip(ScanPacketResult result)
    {
        (FrameReadErrorKind kind, string message) = PcapInterfaceProperties.DescribeSkip(result);
        _Report(kind, message);
    }

    #endregion

    #region NextFrame

    /// <summary>
    /// Reads the next legacy PCAP packet record from the stream. A record that the limits or the declared snap length
    /// refuse is stepped over (its length is known) with a report, and reading goes on.
    /// </summary>
    private Frame? _NextFrameLegacy(CancellationToken cancellationToken)
    {
        if (_LegacyInfo is null)
        {
            return null;
        }

        Span<byte> headerBuf = _LegacyHeaderBuf;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_TryReadExact(headerBuf, out int consumed))
            {
                if (consumed > 0)
                {
                    return _EndNull(FrameReadErrorKind.TruncatedStream, "Truncated capture record header.");
                }
                _Exhausted = true;
                return null;
            }

            EndianReader reader = new(_LegacyInfo.ByteSwapped);
            uint tsSec = reader.ReadU32(headerBuf);
            uint tsFrac = reader.ReadU32(headerBuf[4..]);
            uint inclLen = reader.ReadU32(headerBuf[8..]);

            // Guard incl_len, an untrusted header value, before anything is allocated for it: the record limits and the
            // declared snap length, with the same rule and text as the file reader. The record's bytes are discarded in
            // chunks, so a refused record costs no memory; a stream cut inside it ends like any truncated record.
            if (!_Limits.TryAcceptLegacyRecord(
                    inclLen, _LegacyInfo.DeclaredSnapLength, out string? problem, out FrameReadErrorKind kind))
            {
                if (!_TrySkipBytes(inclLen, cancellationToken))
                {
                    return _EndNull(
                        FrameReadErrorKind.TruncatedStream,
                        Invariant($"Stream truncated while skipping legacy PCAP record of {inclLen} bytes."));
                }

                _Report(kind, problem);
                if (_Exhausted)
                {
                    return null;
                }

                continue;
            }

            long timestampNanos = _LegacyInfo.TimestampToNanos(tsSec, tsFrac);
            if (!_TryReadLegacyRecordData((int)inclLen, out ReadOnlyMemory<byte> frameData, cancellationToken))
            {
                // Stream truncated mid-frame (header read succeeded but data read failed)
                return _EndNull(FrameReadErrorKind.TruncatedStream,
                    Invariant($"Stream truncated while reading frame data (expected {inclLen} bytes)."));
            }

            Frame? legacyFrame = _CreateTrackedFrame(0, 0, timestampNanos, frameData);
            if (legacyFrame is not null)
            {
                return legacyFrame;
            }

            if (_Exhausted)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Reads the packet bytes of an accepted legacy record. Records up to <see cref="StreamBufferSize"/> go straight
    /// into the
    /// frame buffer (a slab region when slabs are on), saving the copy out of the block buffer; larger ones are read
    /// into the
    /// block buffer, which grows only as bytes arrive, and copied once. Problem avoided: allocating the declared size
    /// before
    /// the bytes came let a 16-byte header followed by a trickle hold up to the record limit.
    /// </summary>
    /// <param name="length">The accepted captured length (at most the record ceiling).</param>
    /// <param name="frameData">The packet bytes; default when the stream ended.</param>
    /// <param name="cancellationToken">Checked between stream reads.</param>
    /// <returns><see langword="false"/> when the stream ended inside the record.</returns>
    private bool _TryReadLegacyRecordData(
        int length, out ReadOnlyMemory<byte> frameData, CancellationToken cancellationToken)
    {
        if (length <= StreamBufferSize)
        {
            // Uninitialized (no zeroing pass): _TryReadExact fills every byte or reports EOF, and on EOF the buffer is
            // dropped without being exposed.
            Memory<byte> direct = _Slabs is null
                ? GC.AllocateUninitializedArray<byte>(length)
                : _Slabs.Allocate(length);
            frameData = direct;
            return _TryReadExact(direct.Span);
        }

        if (!_TryFillBlockBuffer(0, length, cancellationToken))
        {
            frameData = default;
            return false;
        }

        frameData = _CopyFrameBytes(_BlockBuffer.AsSpan(0, length));
        return true;
    }

    #endregion

    #region Interface registration

    /// <summary>
    /// Registers a PCAPNG interface with the registry and publishes it in the interface table. A name from the file
    /// that the registry would reject (empty, control characters) falls back to the positional name.
    /// </summary>
    private void _RegisterPcapNgInterface(SectionInfo section, ushort sectionIndex, ushort localInterfaceId,
        InterfaceInfo info)
    {
        // One read: a concurrent Dispose nulls the field, and the check and the Register call must see the same value.
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null || _Interfaces.Contains(sectionIndex, localInterfaceId))
        {
            return;
        }

        // A malformed IDB takes its position in the table and registers nothing (its packets are skipped by the
        // parser).
        if (info.IsMalformed)
        {
            _ = _Interfaces.TryAddGap(sectionIndex, localInterfaceId);
            return;
        }

        string name = InterfaceTextSanitizer.IsSafeUiName(info.Name)
            ? info.Name!
            : Invariant($"Interface {localInterfaceId}");
        string? description = InterfaceTextSanitizer.SanitizeDescription(info.Description);
        if (!_TryRegister(registry, name, description, info.LinkType, PcapInterfaceProperties.ForPcapng(info,
            section),
                out FrameInterfaceId id))
        {
            // The registry is full: the position stays empty and the frames of this interface are skipped with its
            // sentence.
            _ = _Interfaces.TryAddGap(sectionIndex, localInterfaceId);
            return;
        }

        _ = _Interfaces.TryAdd(sectionIndex, localInterfaceId, new PcapInterfaceEntry(id, info.LinkType));
    }

    /// <summary>
    /// Registers the single default interface for legacy PCAP.
    /// </summary>
    private void _RegisterLegacyInterface()
    {
        // One read, as in _RegisterPcapNgInterface.
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null || _LegacyInfo is null || _Interfaces.Contains(0, 0))
        {
            return;
        }

        Dictionary<string, object> properties = PcapInterfaceProperties.ForLegacy(_LegacyInfo);
        if (_TryRegister(registry, "Default Interface", null, _LegacyInfo.LinkType, properties, out FrameInterfaceId id))
        {
            _ = _Interfaces.TryAdd(0, 0, new PcapInterfaceEntry(id, _LegacyInfo.LinkType));
        }
    }

    /// <summary>
    /// Registers one interface with the registry. A full registry (<c>frames.maxInterfaces</c>) is an expected failure:
    /// it is
    /// remembered in <see cref="_RegistryProblem"/> and named in the reports of the frames that then have no interface.
    /// </summary>
    /// <param name="registry">The registry of the session.</param>
    /// <param name="name">A valid display name.</param>
    /// <param name="description">The description from the file, or null.</param>
    /// <param name="linkType">The link type.</param>
    /// <param name="properties">The interface properties.</param>
    /// <param name="id">The new id; invalid when the registry refused it.</param>
    /// <returns><see langword="false"/> when the registry is full.</returns>
    /// <remarks>Sync: <c>PcapngSource._TryRegister</c> (same rule).</remarks>
    private bool _TryRegister(FrameInterfaceRegistry registry, string name, string? description, LinkType linkType,
        Dictionary<string, object> properties, out FrameInterfaceId id)
    {
        try
        {
            id = registry.Register(_SourceId, name, description, linkType, properties);
            return true;
        }
        catch (InvalidOperationException full)
        {
            id = FrameInterfaceId.Invalid;
            _RegistryProblem ??= full.Message;
            return false;
        }
    }

    /// <summary>
    /// The sentence of the interface registry when it refused an interface; added to the report of every frame of such
    /// an
    /// interface. Null while every interface registered. NextFrame thread only.
    /// </summary>
    private string? _RegistryProblem;

    #endregion

    #region Error handling

    /// <summary>
    /// Handles a skipped frame by updating statistics and raising the event.
    /// In strict mode, additionally marks the stream as exhausted so subsequent reads return null.
    /// The <see cref="FrameSkipped"/> event is always raised regardless of tolerance mode
    /// so subscribers can log the first offending block even when the source aborts
    /// (per SOURCE_GUIDE.md §12.2).
    /// </summary>
    private void _HandleSkip(FrameReadErrorEventArgs error)
    {
        _SkippedFrameCount.Increment();
        _ErrorCount.Increment();

        // Always signal the error so subscribers can log the first offending block
        // regardless of the tolerance mode. In strict mode the source additionally
        // exhausts itself so the next NextFrame() call returns null.
        FrameSkipped?.Invoke(this, error);

        if (ErrorTolerance == ErrorToleranceMode.Strict)
        {
            _Exhausted = true;
        }
    }

    /// <summary>Reports one problem at the current frame position (streams have no file offset); reading may go
    /// on.</summary>
    /// <param name="kind">The report kind.</param>
    /// <param name="message">The sentence.</param>
    private void _Report(FrameReadErrorKind kind, string message) => _HandleSkip(new FrameReadErrorEventArgs
    {
        FrameIndex = _FrameIndex,
        FileOffset = -1,
        Kind = kind,
        Message = message,
    });

    /// <summary>Reports one problem and ends the stream.</summary>
    /// <param name="kind">The report kind.</param>
    /// <param name="message">The sentence.</param>
    /// <returns>Always <see langword="false"/>, for a tail call of the <c>bool</c> routines.</returns>
    private bool _End(FrameReadErrorKind kind, string message)
    {
        _Report(kind, message);
        _Exhausted = true;
        return false;
    }

    /// <summary>Reports one problem and ends the stream.</summary>
    /// <param name="kind">The report kind.</param>
    /// <param name="message">The sentence.</param>
    /// <returns>Always <see langword="null"/>, for a tail call of the frame routines.</returns>
    private Frame? _EndNull(FrameReadErrorKind kind, string message)
    {
        _ = _End(kind, message);
        return null;
    }

    /// <summary>
    /// Creates a frame from resolved data, tracking statistics.
    /// Returns null if interface resolution or frame creation fails. A frame that fails here still consumes its frame
    /// id, as in the file source (where the scanner has already indexed the frame before its interface is resolved).
    /// </summary>
    /// <exception cref="InvalidOperationException">The next frame id would exceed the valid id range.</exception>
    private Frame? _CreateTrackedFrame(ushort sectionIndex, ushort interfaceId, long timestampNanos,
        ReadOnlyMemory<byte> frameData)
    {
        // Enforce maximum frame count — FrameId is array-index-based
        ArrayIndexIdRange.ThrowIfInvalidNextIndex(_FrameIndex, "frame");

        // One read of the registry: Dispose can null it on another thread at any time, and Frame.Create below must get
        // the
        // value this check saw. A null snapshot means the source was disposed meanwhile; the read ends quietly.
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null)
        {
            _Exhausted = true;
            return null;
        }

        if (!_Interfaces.TryGet(sectionIndex, interfaceId, out PcapInterfaceEntry? iface))
        {
            int skipId = _FrameIndex++;
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = skipId,
                FileOffset = -1,
                Kind = FrameReadErrorKind.UnresolvedInterface,
                Message = Invariant($"Unresolved interface: section={sectionIndex}, interface={interfaceId}.")
                    + (_RegistryProblem is { } full
                        ? " " + full
                        : ""),
            });
            return null;
        }

        int frameId = _FrameIndex++;
        ParseResult<Frame> result = Frame.Create(
            frameId,
            new Timestamp(timestampNanos),
            frameData,
            iface.LinkType,
            iface.Id,
            registry);

        if (result.IsSuccess)
        {
            Interlocked.Increment(ref _ReadFrameCount);
            return result.Value;
        }

        _HandleSkip(new FrameReadErrorEventArgs
        {
            FrameIndex = frameId,
            FileOffset = -1,
            Kind = FrameReadErrorKind.Other,
            Message = Invariant($"Frame creation failed for section={sectionIndex}, interface={interfaceId}.")
        });
        return null;
    }

    #endregion

    #region Stream I/O helpers

    /// <summary>
    /// Reads exactly <paramref name="buffer"/>.Length bytes from the stream.
    /// Returns false if the stream ended before all bytes could be read (EOF).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _TryReadExact(Span<byte> buffer) => _TryReadExact(buffer, out _);

    private bool _TryReadExact(Span<byte> buffer, out int totalRead)
    {
        // A single Stream.Read may return fewer bytes than requested (pipes, sockets, a BufferedStream refill), so loop
        // until the buffer is full; only a read of 0 means the end of the stream.
        totalRead = 0;
        while (totalRead < buffer.Length)
        {
            int read = _Stream.Read(buffer[totalRead..]);
            if (read == 0)
            {
                return false; // EOF
            }
            totalRead += read;
        }
        return true;
    }

    /// <summary>
    /// Reads exactly <paramref name="count"/> bytes into <see cref="_BlockBuffer"/> at <paramref name="offset"/>,
    /// keeping
    /// the bytes in front of it. The buffer grows only when the bytes already read fill it, to twice its size and never
    /// past
    /// <paramref name="offset"/> + <paramref name="count"/>, so the memory follows the bytes the stream really sent.
    /// </summary>
    /// <param name="offset">Where the bytes go; the bytes before it are kept. At least 0.</param>
    /// <param name="count">How many bytes to read; <paramref name="offset"/> + <paramref name="count"/> is at most the
    /// block or
    /// record ceiling of the limits (an <see cref="int"/>).</param>
    /// <param name="cancellationToken">Checked between stream reads.</param>
    /// <returns><see langword="false"/> when the stream ended first.</returns>
    /// <remarks>
    /// Security: threat · a block or record header declares its length before its body, and a buffer of that size taken
    /// in
    /// advance let 8 bytes followed by a trickle hold up to the limit for the life of the source · mitigation: growth
    /// by
    /// doubling per filled buffer, bounded by the declared length (which the limit already bounds) · rejected: one read
    /// of
    /// the declared size (the old behaviour) · residual: once the bytes arrived the buffer is kept for reuse, so a
    /// stream that
    /// really sent one block of the limit's size holds that much until the source is disposed. Amortised copying cost
    /// is
    /// linear in the bytes read.
    /// </remarks>
    private bool _TryFillBlockBuffer(int offset, int count, CancellationToken cancellationToken = default)
    {
        int end = offset + count;
        int filled = offset;
        while (filled < end)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (filled == _BlockBuffer.Length)
            {
                // The sum is formed in long: 2 × a buffer near the ceiling must not wrap before the bound is applied.
                int grown = (int)Math.Min(end, Math.Max(_InitialBlockBufferSize, 2L * _BlockBuffer.Length));
                byte[] bigger = GC.AllocateUninitializedArray<byte>(grown);
                _BlockBuffer.AsSpan(0, filled).CopyTo(bigger);
                _BlockBuffer = bigger;
            }

            int read = _Stream.Read(_BlockBuffer.AsSpan(filled, Math.Min(end, _BlockBuffer.Length) - filled));
            if (read == 0)
            {
                return false; // EOF
            }

            filled += read;
        }

        return true;
    }

    /// <summary>
    /// Reads and discards <paramref name="count"/> bytes in chunks of the block buffer: the body of a block or record
    /// that a
    /// limit refused. Nothing is allocated, and the first <see cref="_SkipScratchOffset"/> bytes of the buffer are left
    /// untouched (they hold the fixed fields of a section header while its options are stepped over).
    /// </summary>
    /// <param name="count">Bytes to discard; 0 or more.</param>
    /// <param name="cancellationToken">Checked between discard chunks.</param>
    /// <returns><see langword="false"/> when the stream ended first.</returns>
    private bool _TrySkipBytes(long count, CancellationToken cancellationToken = default)
    {
        Span<byte> scratch = _BlockBuffer.AsSpan(_SkipScratchOffset);
        while (count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = _Stream.Read(scratch[..(int)Math.Min(count, scratch.Length)]);
            if (read == 0)
            {
                return false; // EOF
            }

            count -= read;
        }

        return true;
    }

    /// <summary>The sentence of a block whose trailing length does not match its leading length (as the file
    /// scanner).</summary>
    private const string _TrailerMismatch = "PCAPNG trailing block_total_length does not match the leading length.";

    /// <summary>Bytes at the start of the block buffer that <see cref="_TrySkipBytes"/> leaves untouched: 32.</summary>
    private const int _SkipScratchOffset = 32;

    #endregion
}
