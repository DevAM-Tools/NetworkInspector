// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Asc;

/// <summary>
/// Stream-based frame source for Vector ASC (ASCII trace) files.
/// Implements <see cref="IFrameSource"/> for forward-only sequential reading
/// from any <see cref="Stream"/>.
/// <para>
/// Supports CAN classic, CAN FD, CAN XL, LIN, FlexRay, and Ethernet.
/// Error and overload frames are SocketCAN error frames. AFDX data lines are Ethernet frames.
/// AFDX status and bus statistics are not read.
/// Each line is parsed and converted to the appropriate binary frame format
/// (SocketCAN, DLT_LIN, DLT_FLEXRAY, or raw Ethernet).
/// </para>
/// <para>
/// The header is parsed lazily on the first <see cref="NextFrame"/> call so that
/// <see cref="Start"/> returns immediately. Interface registration is also deferred
/// to the first time each (busType, channel) combination is seen.
/// </para>
/// <para>
/// Limits: the same declarations as <see cref="AscSource"/>, read once from <see cref="AscSourceOptions"/>:
/// <see cref="AscSource.MaxLineLengthLimit"/> for every line (the line splitter is the one of the disk scan) and
/// <see cref="AscSource.MaxEthernetRecordSizeLimit"/> for a packet and its continuation lines; a hit gives the same
/// sentence
/// as in the file reader. The stream has no wait limit: the caller owns the stream and its timeouts.
/// </para>
/// <para>
/// Thread safety: not thread-safe. <see cref="NextFrame"/> and <see cref="Start"/> must be called from one thread at a
/// time; the latches that <see cref="IsRunning"/> and <see cref="Dispose"/> use are volatile, but the line reader, the
/// running clock and the interface map are plain single-threaded state. Unlike <see cref="AscSource"/> there is no
/// random access: lines are parsed straight out of reusable buffers and nothing is indexed.
/// </para>
/// </summary>
public sealed class AscStreamSource : IFrameSource, IErrorTolerantFrameSource
{
    #region Fields

    /// <summary>Underlying data stream.</summary>
    private readonly Stream _Stream;

    /// <summary>User-friendly display name.</summary>
    /// <inheritdoc />
    public string UiName { get; }

    /// <summary>Whether to leave the stream open on Dispose.</summary>
    private readonly bool _LeaveOpen;

    /// <summary>Whether <see cref="Start"/> has been called.</summary>
    private volatile bool _Started;

    /// <summary>Atomic dispose latch (0 = live, 1 = disposed).</summary>
    private volatile int _Disposed;

    /// <summary>Whether the stream is exhausted or strict-mode abort was triggered.</summary>
    private volatile bool _Exhausted;

    /// <summary>Whether the header has been parsed.</summary>
    private bool _Initialized;
    private readonly record struct EthernetContinuation(long Offset, long Nanos, int FirstLength,
        int Kept, long Measured, LimitValue Limit);
    private EthernetContinuation? _ResumeEthernet;

    /// <summary>
    /// A frame parsed from the first data line during <see cref="_Initialize"/>.
    /// ASC files that lack a "Begin Triggerblock" start data immediately after the header;
    /// the first data line is captured here so it is not lost when the header scanning loop
    /// consumes it.
    /// </summary>
    private Frame? _PendingFirstFrame;

    /// <summary>Sequential frame counter for <see cref="FrameId"/> assignment.</summary>
    private int _FrameIndex;

    /// <summary>
    /// Cuts the lines out of 4 MiB read chunks (the splitter of the disk scan of <see cref="AscSource"/>): lines are
    /// handed to
    /// the parsers as spans, and every line is held to <see cref="_MaxLineLength"/> wherever it lies in the chunks.
    /// </summary>
    private readonly AscChunkLineReader _Lines;

    /// <summary>The value of <see cref="AscSource.MaxLineLengthLimit"/> the source was created with; read
    /// once.</summary>
    private readonly AscSourceOptions _ReaderOptions;
    private LimitValue _MaxLineLength => _Lines.LineLimit;

    /// <summary>The value of <see cref="AscSource.MaxEthernetRecordSizeLimit"/> the source was created with; read
    /// once.</summary>
    private LimitValue _MaxEthernetRecordSize => _ReaderOptions.MaxEthernetRecordSize;

    /// <summary>
    /// True when <see cref="_TryReadNextLine"/> skipped an over-long line before the line it returned: such a line ends
    /// an
    /// open Ethernet packet, as in the file reader.
    /// </summary>
    private bool _SkippedLongLine;

    /// <summary>Parsed ASC file header.</summary>
    private readonly AscHeader _Header;

    /// <summary>
    /// Timezone applied when interpreting the ASC <c>date</c> header. See
    /// <see cref="AscSourceOptions.TimestampTimeZone"/> for rationale.
    /// </summary>
    private readonly TimeZoneInfo _TimestampTimeZone;

    /// <summary>
    /// Running file clock. Relative headers add each frame-producing line.
    /// Absolute headers replace it with the line time. Single-threaded with <see cref="NextFrame"/>.
    /// </summary>
    private AscTimestamp _RunningOffset;

    /// <summary>True after the header selects <c>timestamps relative</c>.</summary>
    private bool _RelativeClock;

    /// <summary>
    /// One physical line pushed back because it was not an Ethernet continuation. The reader's span is only valid until
    /// its next call, so the line is copied here (see <see cref="_PushBack"/>); the buffer is reused and grows only
    /// when
    /// a longer line is pushed (at most the line limit).
    /// </summary>
    private byte[]? _Pushback;

    /// <summary>Valid length of <see cref="_Pushback"/>.</summary>
    private int _PushbackLength;

    /// <summary>Stream offset of the line in <see cref="_Pushback"/>.</summary>
    private long _PushbackOffset;

    /// <summary>When true, the next line read returns <see cref="_Pushback"/>.</summary>
    private bool _HasPushback;

    /// <summary>
    /// Reusable buffer for an Ethernet packet plus its continuation lines, joined with LF. Grows on demand, by
    /// doubling, up
    /// to the record limit (<see cref="_MaxEthernetRecordSize"/>) and no further; most files never need more than a few
    /// KB.
    /// </summary>
    private byte[] _EthernetRecord = [];

    #endregion

    #region Interface registration

    /// <summary>Source ID assigned during <see cref="Start"/>.</summary>
    private FrameSourceId _SourceId;

    /// <summary>
    /// Registry for interface registration. Cleared by <see cref="Dispose"/> from any thread, hence volatile (the same
    /// publication rule as <see cref="AscSource"/>); <see cref="_ParseLine"/> reads it once per frame and hands that
    /// snapshot
    /// to every helper.
    /// </summary>
    private volatile FrameInterfaceRegistry? _Registry;

    /// <summary>
    /// Maps (busType, channel) → <see cref="FrameInterfaceId"/> for lazy per-channel registration.
    /// <see cref="AscStreamSource"/> is always single-threaded, so no locking is required.
    /// </summary>
    private readonly Dictionary<(AscBusType, int), FrameInterfaceId> _InterfaceMap = [];

    #endregion

    /// <summary>Frame slab allocator; null when <see cref="AscSourceOptions.FrameSlabSize"/> is 0.</summary>
    private readonly FrameSlabAllocator? _Slabs;

    #region Error tolerance statistics

    private volatile int _ReadFrameCount;
    private readonly SaturatingVolatileCounter _SkippedFrameCount = new();
    private readonly SaturatingVolatileCounter _ErrorCount = new();
    private long _ReportedSkipEvents;
    private bool _ReportLimitSummaryEmitted;

    #endregion

    #region Construction

    /// <summary>Creates the source; see <see cref="FromStream"/>.</summary>
    /// <param name="stream">The readable stream.</param>
    /// <param name="uiName">The display name.</param>
    /// <param name="leaveOpen">Whether <see cref="Dispose"/> leaves the stream open.</param>
    /// <param name="options">The options; the limit values are read once here.</param>
    private AscStreamSource(Stream stream, string uiName, bool leaveOpen, AscSourceOptions options)
    {
        _Slabs = FrameSlabAllocator.CreateOrNull(options.FrameSlabSize);
        _Stream = stream;
        UiName = options.UiName ?? uiName;
        _LeaveOpen = leaveOpen;
        ErrorTolerance = options.ErrorTolerance;
        _TimestampTimeZone = options.TimestampTimeZone;
        _Header = new AscHeader { TimestampTimeZone = _TimestampTimeZone };
        _ReaderOptions = options;

        // The stream has no offsets of its own: the splitter counts the bytes it read, so reports name the line offset.
        _Lines = new AscChunkLineReader((buffer, _) => stream.Read(buffer, 0, buffer.Length), options);
    }

    /// <summary>
    /// Creates a new <see cref="AscStreamSource"/> from the given readable stream.
    /// </summary>
    /// <param name="stream">A readable stream containing ASC data.</param>
    /// <param name="uiName">Display name shown in the UI. Defaults to <c>"ASC Stream"</c>.</param>
    /// <param name="leaveOpen">
    /// If <c>true</c>, the stream is not disposed when this source is disposed.
    /// </param>
    /// <param name="options">
    /// Optional ASC source options; <c>null</c> uses defaults
    /// (UTC timestamp interpretation, tolerant error mode, the default limits).
    /// </param>
    /// <returns>A new <see cref="AscStreamSource"/> ready for <see cref="Start"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> is not readable.</exception>
    public static AscStreamSource FromStream(
        Stream stream, string uiName = "ASC Stream",
        bool leaveOpen = false, AscSourceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("Stream must be readable.", nameof(stream));
        }

        return new AscStreamSource(stream, uiName, leaveOpen, options ?? new AscSourceOptions());
    }

    #endregion

    #region IFrameSource

    /// <inheritdoc />
    public string? Description => null;

    /// <inheritdoc />
    /// <remarks>Always <c>null</c> — the total frame count is unknown until the stream is exhausted.</remarks>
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
        // Note: we deliberately do NOT reset ErrorTolerance here. The construction-time
        // value is applied directly in the private ctor (FromStream forwards the option),
        // and callers may legitimately change the property between FromStream() and Start();
        // overwriting it on Start would silently revert their choice.
    }

    /// <inheritdoc />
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

        // Deferred initialization: parse header on the first NextFrame() call.
        if (!_Initialized)
        {
            try
            {
                _Initialize(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Match the PCAP/BLF stream-source contract: a failed deferred
                // initialization permanently exhausts the source and rethrows
                // so the caller cannot re-enter with partial state.
                _Exhausted = true;
                _Initialized = true;
                throw;
            }
            _Initialized = true;

            // Return the first data frame captured during header parsing, if any.
            if (_PendingFirstFrame.HasValue)
            {
                Frame f = _PendingFirstFrame.Value;
                _PendingFirstFrame = null;
                return f;
            }

            if (_Exhausted)
            {
                return null;
            }
        }

        return _ReadNextFrame(cancellationToken);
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

        _Registry = null;

        // GC.SuppressFinalize is called before the conditional stream disposal so it
        // executes even if _Stream.Dispose() throws, preserving finalizer suppression.
        GC.SuppressFinalize(this);
        if (!_LeaveOpen)
        {
            try
            {
                _Stream.Dispose();
            }
            catch (ObjectDisposedException) { /* idempotent — stream already disposed */ }
        }
    }

    #endregion

    #region Initialization

    /// <summary>
    /// Parses the ASC file header from the byte line reader (no <see cref="StreamReader"/>, so no string per line).
    /// If the first non-header line is a data line (files without "Begin Triggerblock"),
    /// it is parsed immediately and stored in <see cref="_PendingFirstFrame"/> so it is not lost.
    /// A stream that never leaves the header reports one event (no data line), as the file reader does.
    /// </summary>
    private void _Initialize(CancellationToken cancellationToken)
    {


        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_TryReadNextLine(out ReadOnlySpan<byte> lineBytes, out long lineOffset, cancellationToken))
            {
                // Stream exhausted before or during header parsing (or a Strict stop on an over-long line).
                if (!_Exhausted)
                {
                    _ReportNoDataLine();
                }

                _Exhausted = true;
                break;
            }

            if (lineOffset == 0
                && lineBytes.Length >= 3
                && lineBytes[0] == 0xEF
                && lineBytes[1] == 0xBB
                && lineBytes[2] == 0xBF)
            {
                lineBytes = lineBytes[3..];
            }

            ReadOnlySpan<byte> trimmed = AscTokenizerBytes.TrimAscii(lineBytes);

            if (_Header.TryParseLine(trimmed))
            {
                // Still inside the header section — keep consuming
                continue;
            }

            // Header section ended. The clock mode must be known before the first data line is folded.
            _RelativeClock = _Header.TimestampFormat == "relative";
            if (_RelativeClock && _Header.PreviousLogAbsolute is AscTimestamp seed)
            {
                _RunningOffset = seed;
            }

            _Initialized = true;
            if (!trimmed.IsEmpty)
            {
                AscLineType firstLineType = AscLineClassifier.Classify(trimmed);
                if (_IsFrameProducingType(firstLineType))
                {
                    _PendingFirstFrame = _ParseLine(lineBytes, trimmed, firstLineType, lineOffset, cancellationToken);
                }
                else
                {
                    _ = AscTimestamp.TryFold(ref _RunningOffset, _RelativeClock, trimmed, out _);
                }
            }

            break;
        }
    }

    /// <summary>Reports a stream without data lines: one event, counted as an error (nothing was skipped).</summary>
    private void _ReportNoDataLine()
    {
        AscScanProblem problem = new(0, AscScanProblemKind.NoDataLine, 0, 0);
        _ErrorCount.Increment();
        FrameSkipped?.Invoke(this, new FrameReadErrorEventArgs
        {
            FrameIndex = 0,
            FileOffset = 0,
            Kind = AscReadProblems.Kind(problem.Kind),
            Message = AscReadProblems.Message(in problem),
        });
    }

    /// <summary>
    /// Reads the next line (without LF and one trailing CR) into a span backed by an internal buffer. The returned span
    /// is
    /// valid only until the next call to this method. Returns <c>false</c> when the stream is exhausted, or when Strict
    /// mode
    /// stopped the read at an over-long line.
    /// A line above <see cref="AscSource.MaxLineLengthLimit"/> is skipped and reported with the hit sentence (counted
    /// as a
    /// skip), and the method goes on with the next line; <see cref="_SkippedLongLine"/> tells the caller that it did.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="lineOffset">Stream offset of the line.</param>
    /// <param name="cancellationToken">Checked before each physical line.</param>
    private bool _TryReadNextLine(out ReadOnlySpan<byte> line, out long lineOffset,
        CancellationToken cancellationToken = default)
    {
        _SkippedLongLine = false;
        if (_HasPushback)
        {
            _HasPushback = false;
            line = _Pushback.AsSpan(0, _PushbackLength);
            lineOffset = _PushbackOffset;
            return true;
        }

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AscLineRead read = _Lines.Next(out line, out lineOffset, out long value, cancellationToken);
            if (read == AscLineRead.Line)
            {
                return true;
            }

            if (read == AscLineRead.End)
            {
                return false;
            }

            // Over the line limit (or, with the limit off, beyond one buffer): the line was consumed, not kept.
            _SkippedLongLine = true;
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = _FrameIndex,
                FileOffset = lineOffset,
                Kind = FrameReadErrorKind.Other,
                Message = read == AscLineRead.TooLong
                    ? AscReadProblems.LineTooLong(lineOffset, value, _MaxLineLength)
                    : AscReadProblems.LineBeyondBuffer(lineOffset),
            });
            if (_Exhausted)
            {
                return false;
            }
        }
    }

    #endregion

    #region Frame reading

    /// <summary>
    /// Reads lines from the stream until a valid frame is produced or the stream is exhausted.
    /// Lines are classified once and the classified type is forwarded to avoid redundant work.
    /// </summary>
    private Frame? _ReadNextFrame(CancellationToken cancellationToken)
    {
        while (!_Exhausted)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArrayIndexIdRange.ThrowIfInvalidNextIndex(_FrameIndex, "frame");
            if (_ResumeEthernet is { } resume)
            {
                Frame? continued = _ParseLine([], [], AscLineType.EthernetPacket, resume.Offset, cancellationToken);
                if (continued.HasValue)
                {
                    return continued;
                }
                continue;
            }

            if (!_TryReadNextLine(out ReadOnlySpan<byte> lineBytes, out long lineOffset, cancellationToken))
            {
                _Exhausted = true;
                return null;
            }

            if (lineOffset == 0
                && lineBytes.Length >= 3
                && lineBytes[0] == 0xEF
                && lineBytes[1] == 0xBB
                && lineBytes[2] == 0xBF)
            {
                lineBytes = lineBytes[3..];
            }

            ReadOnlySpan<byte> trimmed = AscTokenizerBytes.TrimAscii(lineBytes);
            if (trimmed.IsEmpty)
            {
                continue;
            }

            // Classify once — avoid re-classifying inside _ParseLine
            AscLineType lineType = AscLineClassifier.Classify(trimmed);
            if (!_IsFrameProducingType(lineType))
            {
                // Relative time is the delta from the preceding event, not only the preceding frame.
                _ = AscTimestamp.TryFold(ref _RunningOffset, _RelativeClock, trimmed, out _);
                continue;
            }

            Frame? frame = _ParseLine(lineBytes, trimmed, lineType, lineOffset, cancellationToken);
            if (frame.HasValue)
            {
                return frame.Value;
            }

            // _ParseLine has already reported any skip via _HandleSkip; do not double-report
            // here. If strict mode flipped the exhausted flag, abort the loop.
            if (_Exhausted)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// Parses a single already-trimmed and already-classified ASC line into a <see cref="Frame"/>.
    /// All failure paths (parser failure, empty payload, Frame.Create failure) report exactly
    /// one skip via <see cref="_HandleSkip"/> and return <c>null</c>. Callers must not report
    /// an additional skip on a <c>null</c> result.
    /// </summary>
    /// <param name="line">The line without LF and CR, blanks kept (an Ethernet record measures it).</param>
    /// <param name="span">Trimmed ASC line content.</param>
    /// <param name="lineType">Pre-classified line type.</param>
    /// <param name="lineOffset">Stream offset of the line (reports).</param>
    /// <param name="cancellationToken">Checked between physical lines.</param>
    private Frame? _ParseLine(ReadOnlySpan<byte> line, ReadOnlySpan<byte> span, AscLineType lineType, long lineOffset,
        CancellationToken cancellationToken)
    {
        // Fold the clock before parsing so a later successful frame still sees this line's delta.
        long absoluteNanos;
        if (_ResumeEthernet is { } resume)
        {
            absoluteNanos = resume.Nanos;
        }
        else if (!AscTimestamp.TryFold(ref _RunningOffset, _RelativeClock, span, out AscTimestamp clock)
            || !AscTimestamp.TryToUnixNanos(_Header.StartUnixNanos, clock, out absoluteNanos))
        {
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = _FrameIndex,
                FileOffset = lineOffset,
                Kind = FrameReadErrorKind.Other,
                Message = AscReadProblems.UnusableClock(lineType, lineOffset, _FrameIndex),
            });
            return null;
        }

        bool parsed;
        int channel;
        ReadOnlyMemory<byte> frameData;

        // Frames go into the frame slab when slabs are on; CAN XL and FlexRay always get their own array.
        FrameSlabAllocator? slabs = _Slabs;
        AscBusType busType;
        LinkType linkType;
        ReadOnlySpan<byte> parseSpan = span;
        ReadOnlySpan<byte> trimmedFirstLine = span;

        // A packet whose header parses from its own line collects its continuation lines; one whose header does not is
        // parsed
        // from its line alone (it fails), and its next lines are read as lines of their own, as in the file reader.
        if (lineType == AscLineType.EthernetPacket && (_ResumeEthernet.HasValue || AscEthernetParser.HeaderFitsLine(
            span, _Header.NumericBase)))
        {
            int firstLength = _ResumeEthernet?.FirstLength ?? line.Length;
            if (!_TryCollectEthernetRecord(line, lineOffset, absoluteNanos, firstLength, cancellationToken,
                    out int recordLength, out long recordSize, out bool beyondBuffer, out LimitValue limit))
            {
                // The packet text is longer than the record limit: report the packet as skipped and name the limit,
                // instead
                // of parsing half of it (or losing the rest unseen). Its continuation lines were consumed.
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = _FrameIndex,
                    FileOffset = lineOffset,
                    Kind = FrameReadErrorKind.Other,
                    Message = beyondBuffer
                        ? AscReadProblems.RecordBeyondBuffer(lineOffset)
                        : AscReadProblems.RecordTooLarge(lineOffset, recordSize, limit),
                });
                return null;
            }

            // A Strict stop on an over-long continuation line ends the read; the packet is not parsed.
            if (_Exhausted)
            {
                return null;
            }

            // Invariant: the reads of the continuation lines reused the reader's buffers, so the packet line is taken
            // from
            // its copy at the start of the record from here on (the failure description reads its channel token).
            parseSpan = _EthernetRecord.AsSpan(0, recordLength);
            trimmedFirstLine = AscTokenizerBytes.TrimAscii(_EthernetRecord.AsSpan(0, firstLength));
        }

        switch (lineType)
        {
            case AscLineType.CanMessage:
                parsed = AscCanParser.TryParse(parseSpan, _Header.NumericBase, slabs,
                    out _, out channel, out frameData);
                busType = AscBusType.Can;
                linkType = LinkType.CanSocketcan;
                break;

            case AscLineType.CanFdMessage:
                parsed = AscCanFdParser.TryParse(parseSpan, _Header.NumericBase, slabs,
                    out _, out channel, out frameData);
                busType = AscBusType.CanFd;
                linkType = LinkType.CanSocketcan;
                break;

            case AscLineType.CanXlMessage:
                parsed = AscCanXlParser.TryParse(parseSpan,
                    out _, out channel, out busType, out byte[] canXlFrame);
                frameData = canXlFrame;
                linkType = LinkType.CanSocketcan;
                break;

            case AscLineType.CanErrorFrame:
            case AscLineType.CanOverloadFrame:
                parsed = AscCanErrorParser.TryParse(parseSpan, slabs, out _, out channel, out frameData);
                busType = AscBusType.Can;
                linkType = LinkType.CanSocketcan;
                break;

            case AscLineType.LinMessage:
                parsed = AscLinParser.TryParse(parseSpan, _Header.NumericBase, slabs,
                    out _, out channel, out frameData);
                busType = AscBusType.Lin;
                linkType = LinkType.Lin;
                break;

            case AscLineType.FlexRayMessage:
                parsed = AscFlexRayParser.TryParse(parseSpan, _Header.NumericBase,
                    out _, out channel, out byte[] flexRayFrame);
                frameData = flexRayFrame;
                busType = AscBusType.FlexRay;
                linkType = LinkType.Flexray;
                break;

            case AscLineType.EthernetPacket:
                parsed = AscEthernetParser.TryParse(parseSpan, _Header.NumericBase, slabs,
                    out _, out channel, out frameData);
                busType = AscBusType.Ethernet;
                linkType = LinkType.Ethernet;
                break;

            default:
                return null;
        }

        if (!parsed)
        {
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = _FrameIndex,
                FileOffset = lineOffset,
                Kind = FrameReadErrorKind.Other,
                Message = AscSource.DescribeParseFailure(
                    trimmedFirstLine, lineType, _Header.NumericBase, lineOffset, _FrameIndex),
            });
            return null;
        }

        // One read of the registry: Dispose can null it on another thread at any time, and the helper and Frame.Create
        // must see the
        // same value. A null snapshot means the source was disposed meanwhile; the source ends quietly (there is nobody
        // to report to).
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null)
        {
            _Exhausted = true;
            return null;
        }

        // A refused registration (the interface limit of the stack) skips the frame with the registry's sentence.
        if (!_TryGetOrRegisterInterface(
                registry, busType, channel, linkType, out FrameInterfaceId interfaceId, out string? problem))
        {
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = _FrameIndex,
                FileOffset = lineOffset,
                Kind = FrameReadErrorKind.UnresolvedInterface,
                Message = problem,
            });
            return null;
        }

        int frameId = _FrameIndex;
        ParseResult<Frame> result = Frame.Create(
            frameId,
            new Timestamp(absoluteNanos),
            frameData,
            linkType,
            interfaceId,
            registry);

        if (result.IsSuccess)
        {
            _FrameIndex++;
            Interlocked.Increment(ref _ReadFrameCount);
            return result.Value;
        }

        // Frame.Create failed — record and handle the error.
        _HandleSkip(new FrameReadErrorEventArgs
        {
            FrameIndex = frameId,
            FileOffset = lineOffset,
            Kind = FrameReadErrorKind.Other,
            Message = Invariant($"Frame creation failed for {lineType} (frame {frameId})."),
        });

        return null;
    }

    #endregion

    #region Error handling

    /// <summary>
    /// Records a skipped frame, updates statistics, and raises <see cref="FrameSkipped"/>.
    /// In strict mode, marks the stream as exhausted so <see cref="_ReadNextFrame"/> stops.
    /// </summary>
    private void _HandleSkip(FrameReadErrorEventArgs error)
    {
        _SkippedFrameCount.Increment();
        _ErrorCount.Increment();

        LimitValue reportLimit = _ReaderOptions.MaxReportedSkips;
        if (_ReportedSkipEvents < reportLimit.Ceiling)
        {
            _ReportedSkipEvents++;
            FrameSkipped?.Invoke(this, error);
        }
        else if (!_ReportLimitSummaryEmitted)
        {
            _ReportLimitSummaryEmitted = true;
            FrameSkipped?.Invoke(this, new FrameReadErrorEventArgs
            {
                FrameIndex = error.FrameIndex,
                FileOffset = error.FileOffset,
                Kind = FrameReadErrorKind.Other,
                Message = AscReadProblems.ReportLimitMessage(reportLimit),
            });
        }

        if (ErrorTolerance == ErrorToleranceMode.Strict)
        {
            _Exhausted = true;
        }
    }

    #endregion

    #region Interface registration

    /// <summary>
    /// Gets or lazily registers a frame interface for the given bus type and channel.
    /// Single-threaded; no locking required. The registry is the caller's snapshot of <c>_Registry</c>, so a concurrent
    /// <see cref="Dispose"/> cannot null it between the check and the use.
    /// </summary>
    /// <param name="registry">The registry snapshot.</param>
    /// <param name="busType">Bus of the interface.</param>
    /// <param name="channel">Channel, inside the range of its bus (the parsers refuse others).</param>
    /// <param name="linkType">Link type.</param>
    /// <param name="id">The id on success; <see cref="FrameInterfaceId.Invalid"/> otherwise.</param>
    /// <param name="problem">The registry's sentence when it refused the interface (names
    /// <c>frames.maxInterfaces</c>).</param>
    /// <returns>False when the registry is full; the frame is then skipped, nothing escapes
    /// <see cref="NextFrame"/>.</returns>
    private bool _TryGetOrRegisterInterface(
        FrameInterfaceRegistry registry, AscBusType busType, int channel, LinkType linkType, out FrameInterfaceId id,
        [NotNullWhen(false)] out string? problem)
    {
        problem = null;
        (AscBusType, int) key = (busType, channel);
        if (_InterfaceMap.TryGetValue(key, out id))
        {
            return true;
        }

        string displayName = busType.ToDisplayName();
        try
        {
            id = registry.Register(
                _SourceId, Invariant($"{displayName} {channel}"), null, linkType,
                new Dictionary<string, object>
                {
                    [AscInterfacePropertyKeys.Channel] = (long)channel,
                    [AscInterfacePropertyKeys.BusType] = displayName,
                });
        }
        catch (InvalidOperationException full)
        {
            // The registry signals a full table with an exception (a setup call for it); here the interface comes from
            // the
            // stream, so a full table is an expected per-frame result.
            id = FrameInterfaceId.Invalid;
            problem = full.Message;
            return false;
        }

        _InterfaceMap[key] = id;
        return true;
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Copies the Ethernet packet line and the following blank and hex continuation lines into
    /// <see cref="_EthernetRecord"/>,
    /// joined by LF, with the rule of <see cref="AscEthernetParser.TryFindRecord"/>: the record ends at the first line
    /// for
    /// which <see cref="AscEthernetParser.EndsPacket"/> is true (pushed back, so the next <see cref="NextFrame"/> call
    /// still
    /// sees it), at a skipped over-long line, or at the end of the stream.
    /// </summary>
    /// <param name="firstLine">The packet line without LF and CR (the header and the start of the hex).</param>
    /// <param name="recordLength">Bytes written to <see cref="_EthernetRecord"/>.</param>
    /// <param name="recordSize">
    /// The record measure (lengths plus one per joining LF); on refusal, the measure at the first line that crossed the
    /// limit,
    /// the number the file reader names too.
    /// </param>
    /// <param name="beyondBuffer">True when the limit is off and the record outgrew one array.</param>
    /// <returns>
    /// False when the record is larger than <see cref="AscSource.MaxEthernetRecordSizeLimit"/>. The remaining
    /// continuation lines
    /// of the packet are read and dropped, so they can neither be taken for lines of their own nor leave the packet
    /// half read.
    /// </returns>
    /// <param name="offset">Capture offset of the first line.</param>
    /// <param name="nanos">Timestamp already folded for this packet.</param>
    /// <param name="firstLength">Bytes in the original first line.</param>
    /// <param name="cancellationToken">Checked between input lines.</param>
    /// <param name="limit">The value sampled at the start of this packet, retained across cancellation.</param>
    private bool _TryCollectEthernetRecord(
        ReadOnlySpan<byte> firstLine, long offset, long nanos, int firstLength, CancellationToken cancellationToken,
        out int recordLength, out long recordSize, out bool beyondBuffer, out LimitValue limit)
    {
        EthernetContinuation? resume = _ResumeEthernet;
        _ResumeEthernet = null;
        limit = resume?.Limit ?? _MaxEthernetRecordSize;
        long maxRecordSize = limit.Ceiling;
        int capacity = (int)Math.Min(maxRecordSize, Array.MaxLength);
        beyondBuffer = false;
        recordLength = resume?.Kept ?? 0;
        recordSize = resume?.Measured ?? firstLine.Length;
        bool refused = recordSize > maxRecordSize || recordSize > capacity;
        if (!refused && !resume.HasValue)
        {
            _EnsureRecordCapacity(firstLine.Length, capacity);
            firstLine.CopyTo(_EthernetRecord);
            recordLength = firstLine.Length;
        }

        try
        {
            while (_TryReadNextLine(out ReadOnlySpan<byte> next, out long nextOffset, cancellationToken))
            {
                // A forward-only stream cannot seek back: the first line that ends the packet was already consumed from
                // the
                // reader, so it is kept (_PushBack) and returned by the next _TryReadNextLine. A skipped over-long line
                // ends the
                // packet as well (the file reader stops its walk there).
                if (_SkippedLongLine || AscEthernetParser.EndsPacket(next) == true)
                {
                    _PushBack(next, nextOffset);
                    break;
                }

                // Security: once refused, the rest of the packet is consumed and counted, not kept, so its memory stays
                // bounded.
                if (refused)
                {
                    continue;
                }

                long size = recordSize + 1 + next.Length;
                if (size > maxRecordSize || size > capacity)
                {
                    recordSize = size;
                    refused = true;
                    continue;
                }

                recordSize = size;
                _EnsureRecordCapacity((int)size, capacity);
                _EthernetRecord[recordLength] = (byte)'\n';
                next.CopyTo(_EthernetRecord.AsSpan(recordLength + 1));
                recordLength = (int)size;
            }
        }
        catch (OperationCanceledException)
        {
            _ResumeEthernet = new EthernetContinuation(offset, nanos, firstLength, recordLength, recordSize, limit);
            throw;
        }

        // Only reachable with the limit off: the record fits the limit but not one array.
        beyondBuffer = refused && recordSize <= maxRecordSize;
        return !refused;
    }

    /// <summary>Grows <see cref="_EthernetRecord"/> by doubling to hold <paramref name="needed"/> bytes.</summary>
    /// <param name="needed">Bytes the buffer must hold; at most <paramref name="capacity"/> (callers checked
    /// it).</param>
    /// <param name="capacity">The largest size: the record limit, at most <see cref="Array.MaxLength"/>.</param>
    private void _EnsureRecordCapacity(int needed, int capacity)
    {
        if (needed <= _EthernetRecord.Length)
        {
            return;
        }

        long grown = Math.Max(4096, (long)_EthernetRecord.Length * 2);
        Array.Resize(ref _EthernetRecord, (int)Math.Min(capacity, Math.Max(needed, grown)));
    }

    /// <summary>
    /// Keeps one line so the next read returns it. The span from the reader is only valid until the next read.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="lineOffset">Its stream offset.</param>
    private void _PushBack(ReadOnlySpan<byte> line, long lineOffset)
    {
        if (_Pushback is null || _Pushback.Length < line.Length)
        {
            _Pushback = new byte[Math.Max(line.Length, 256)];
        }

        line.CopyTo(_Pushback);
        _PushbackLength = line.Length;
        _PushbackOffset = lineOffset;
        _HasPushback = true;
    }

    /// <summary>Returns <c>true</c> when the line type corresponds to a parseable frame.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool _IsFrameProducingType(AscLineType lineType) => lineType switch
    {
        AscLineType.CanMessage or AscLineType.CanFdMessage or AscLineType.CanXlMessage
            or AscLineType.CanErrorFrame or AscLineType.CanOverloadFrame
            or AscLineType.LinMessage or AscLineType.FlexRayMessage
            or AscLineType.EthernetPacket => true,
        _ => false,
    };

    #endregion
}
