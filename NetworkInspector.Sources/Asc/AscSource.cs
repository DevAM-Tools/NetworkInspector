// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Asc;

/// <summary>
/// Random-access frame source for Vector ASC (ASCII trace) files.
/// Implements <see cref="IRandomAccessFrameSource"/> and <see cref="IErrorTolerantFrameSource"/>.
/// <para>
/// On open, the file is either loaded into memory (if its size is within <see cref="AscSourceOptions.MaxPreloadSize"/>)
/// or read from disk through the guarded file handle. In both cases the file is scanned once. The index
/// (<see cref="AscFrameIndex"/>) keeps only the byte offset of every frame line, the relative clock where the line
/// cannot
/// reproduce it, and, for the disk backend, one read-window size per group of 64 frames. A frame is re-read from its
/// offset
/// and parsed again, so the index needs well under 2 B per frame. The window size is fixed at scan time so that one
/// positional read always holds everything the parser looks at (the line and, for Ethernet, the continuation lines and
/// the line that ends the packet); a thread that reads ids in order is served from a per-thread 64 KiB window
/// (<see cref="AscReadAhead"/>). Details: SOURCE_GUIDE §11.1 and §11.6.
/// </para>
/// <para>
/// All frame interfaces discovered during scanning are pre-registered in <see cref="Start"/>, so
/// <see cref="FrameById"/>
/// normally registers nothing; an interface the scan missed is registered lazily under a lock. <see cref="FrameById"/>
/// is
/// safe to call from multiple threads concurrently.
/// </para>
/// </summary>
public sealed class AscSource : IRandomAccessFrameSource, IErrorTolerantFrameSource
{
    #region Limits

    /// <summary>
    /// The largest ASC file that is read into memory as one array (key <c>asc.maxPreloadSize</c>, default 256 MiB,
    /// range 0 to
    /// <see cref="Array.MaxLength"/> bytes); larger files are read line by line from disk. Limit record:
    /// <see cref="PreloadDecision.DeclareLimit"/>.
    /// </summary>
    public static LimitDefinition MaxPreloadSizeLimit { get; } = PreloadDecision.DeclareLimit("asc", "ASC", "are read line by line from disk");

    /// <summary>
    /// The longest line of an ASC file in bytes, without its line end (key <c>asc.maxLineLength</c>); it applies to
    /// every line,
    /// header lines included, in the in-memory, disk and stream readers.
    /// </summary>
    /// <remarks>
    /// Limit record: 64 KiB, range 8 KiB to 64 MiB bytes, <c>off</c> allowed · threat: a line that never ends makes the
    /// disk
    /// scan and <see cref="AscStreamSource"/> buffer it (their carry buffer grows with the line), header lines are
    /// copied into
    /// strings, and a disk read of the frame reads the whole line again · INPUT, configurable by every front end
    /// (settings file,
    /// <c>ni settings set</c>, <c>--set</c>) and by library callers through
    /// <see cref="AscSourceOptions.LineLengthLimitValue"/> ·
    /// secure by default: the longest ordinary line is a CAN XL frame with 2 048 data bytes, about 6.2 KB, so 64 KiB
    /// holds it
    /// ten times; the floor of 8 KiB still holds it · read at each use. A hit skips the line and reports it with
    /// the hit sentence (the skip is counted; Strict stops there); the line moves no relative clock and ends an open
    /// Ethernet
    /// packet. <c>off</c> lets a line grow to the file size (in memory) or to one array of about 2 GiB (disk, stream);
    /// a disk
    /// line longer than the largest read window of <see cref="AscFrameIndex"/> (1 GiB) is then refused with its own
    /// sentence.
    /// <para>
    /// Sync: <see cref="AscFrameIndex.MaxWindowShift"/> (the read window covers every line this limit admits).
    /// </para>
    /// </remarks>
    public static LimitDefinition MaxLineLengthLimit { get; } = new(
        "asc.maxLineLength",
        LimitUnits.Bytes,
        defaultValue: 64L << 10,
        minimum: 8L << 10,
        maximum: 64L << 20,
        new LimitTexts(
            Title: "Longest ASC line",
            Description: "The longest line of an ASC file in bytes, without its line end; a longer line is skipped and reported, "
                + "header lines included.",
            Reason: "A line that never ends makes the reader buffer it, and a header line is copied into text, so one line "
                + "without a line feed could fill the memory.",
            Benefit: "A broken file with an endless line is reported instead of filling the memory, while the longest ordinary "
                + "line, a CAN XL frame of about 6 KB, passes ten times over.",
            SmallerValues: "Long lines are skipped: 8 KiB still reads every CAN XL frame but skips a comment line of 10 KB.",
            LargerValues: "More memory per reader: 64 MiB lets one line take 64 MiB in the reader and in every read of its frame "
                + "from disk.",
            OffEffect: "A line can be as long as the file, up to about 2 GiB in one buffer, and a file without line feeds can "
                + "fill the memory."));

    /// <summary>
    /// The most bytes of text one Ethernet packet of an ASC file may take (key <c>asc.maxEthernetRecordSize</c>): its
    /// packet
    /// line and its hex continuation lines, joined by one line feed each, without carriage returns.
    /// </summary>
    /// <remarks>
    /// Limit record: 32 KiB, range 8 KiB to 16 MiB bytes, <c>off</c> allowed · threat: the hex of a packet may continue
    /// on the
    /// following lines, so text that never ends the packet would make every reader walk it, and the stream reader copy
    /// it,
    /// without end · INPUT, configurable by every front end and through
    /// <see cref="AscSourceOptions.MaxEthernetRecordSize"/> ·
    /// secure by default: the largest ordinary record, 1 518 bytes as <c>xx </c> groups, is about 4.6 KB of text, so 32
    /// KiB
    /// holds it more than four times, also when it is wrapped one byte per line · read at each use. A hit skips
    /// the packet with the same hit sentence in all three readers (the skip is counted; Strict stops there); its
    /// continuation
    /// lines are still consumed, so none of them is read as a line of its own. <c>off</c> lets one packet's text run to
    /// the end
    /// of the file, and the stream reader keep it in one buffer of up to about 2 GiB.
    /// <para>
    /// Sync: <see cref="AscFrameIndex.MaxWindowShift"/> (the read window covers every record this limit admits).
    /// </para>
    /// </remarks>
    public static LimitDefinition MaxEthernetRecordSizeLimit { get; } = new(
        "asc.maxEthernetRecordSize",
        LimitUnits.Bytes,
        defaultValue: 32L << 10,
        minimum: 8L << 10,
        maximum: 16L << 20,
        new LimitTexts(
            Title: "Largest ASC Ethernet packet text",
            Description: "The most bytes of text one Ethernet packet of an ASC file may take, its line and its hex continuation "
                + "lines together; a larger packet is skipped and reported.",
            Reason: "The hex of an Ethernet packet may continue on the following lines, and text that never ends the packet "
                + "would make the reader walk and copy it without end.",
            Benefit: "A packet of 1518 bytes, about 4.6 KB of text, passes four times over, while text that never ends a packet "
                + "is reported.",
            SmallerValues: "Wrapped packets are skipped: 8 KiB skips a packet of 1518 bytes written one byte per indented line.",
            LargerValues: "More work and memory per packet: 16 MiB lets the text of one packet take 16 MiB in the stream reader "
                + "and in every read of it from disk.",
            OffEffect: "The text of one packet can run to the end of the file, and the stream reader keeps all of it in "
                + "memory."));

    /// <summary>
    /// How many problems an ASC reader reports one by one (key <c>asc.maxReportedSkips</c>).
    /// </summary>
    /// <remarks>
    /// Limit record: 100,000, range 1 to <see cref="int.MaxValue"/>, <c>off</c> allowed · threat: a broken file with
    /// millions of malformed lines floods event handlers and pending scan problem lists · RETENTION, configurable by
    /// every front end and through <see cref="AscSourceOptions.MaxReportedSkips"/> · secure by default: matches
    /// <see cref="Pcapng.PcapngSource.MaxReportedSkipsLimit"/> and <see cref="Blf.BlfSource.MaxReportedSkipsLimit"/> ·
    /// read at each use. After the hit one summary event carries the hit sentence; later problems are still counted.
    /// <c>off</c> reports every problem one by one.
    /// </remarks>
    public static LimitDefinition MaxReportedSkipsLimit { get; } = new(
        "asc.maxReportedSkips",
        LimitUnits.Count,
        defaultValue: 100_000,
        minimum: 1,
        maximum: int.MaxValue,
        new LimitTexts(
            Title: "Most reported ASC scan problems",
            Description: "How many problems an ASC reader reports one by one; later problems are only counted.",
            Reason: "A broken file with millions of malformed lines would otherwise retain or emit millions of reports.",
            Benefit: "A badly broken file still opens with bounded reports and still tells how many problems it had.",
            SmallerValues: "Fewer single reports: 100 reports the first 100 problems one by one and then one summary.",
            LargerValues: "More memory for broken files: 10000000 can emit ten million individual problem reports.",
            OffEffect: "Every problem is reported one by one, and a file of broken lines can flood listeners."));

    #endregion

    #region Fields

    /// <summary>
    /// In-memory backend: the whole file (one buffer, no per-line slices); frame lines are found by byte offset.
    /// Empty for the disk backend.
    /// </summary>
    private readonly ReadOnlyMemory<byte> _InMemoryData;

    /// <summary>True for the in-memory backend, false for the disk backend.</summary>
    private readonly bool _IsInMemory;

    /// <summary>
    /// Disk backend (and preloaded files): keeps the ASC file open with <see cref="FileShare.Read"/> for the source's
    /// lifetime — writers denied on Windows, changes detected on Linux/macOS — and serves the disk re-reads through
    /// <see cref="RandomAccess.Read(SafeFileHandle, Span{byte}, long)"/>, which is thread-safe and stateless. A
    /// preloaded
    /// file keeps the lock but its change detection stops after Open, since it is served from its copy. Null for
    /// <see cref="FromText"/> / <see cref="FromData"/>.
    /// </summary>
    private readonly CaptureFileGuard? _Guard;

    /// <summary>Parsed ASC file header.</summary>
    private readonly AscHeader _Header;

    /// <summary>Byte offset of every frame-producing line plus the clocks that cannot be re-derived from the
    /// line.</summary>
    private readonly AscFrameIndex _FrameIndex;

    /// <summary>
    /// Owner id of this source in the per-thread <see cref="AscReadAhead"/> windows (disk backend). Process-unique, so
    /// a
    /// later source never reads an earlier source's window.
    /// </summary>
    private readonly long _ReadAheadOwner = AscReadAhead.NewOwner();

    /// <summary>User-friendly display name.</summary>
    /// <inheritdoc />
    public string UiName { get; }

    // ── Interface registration (pre-populated in Start(), read-only afterwards) ──

    /// <summary>Id the registry assigned to this source; written once in <see cref="Start"/>, read-only
    /// afterwards.</summary>
    private FrameSourceId _SourceId;

    // Cleared by Dispose from any thread. _BuildFrame snapshots it once per call, so every helper of one frame sees the
    // same
    // registry or none (a null snapshot means a concurrent Dispose).
    private volatile FrameInterfaceRegistry? _Registry;

    /// <summary>
    /// Maps (busType, channel) → FrameInterfaceId. Pre-populated in <see cref="Start"/>
    /// from the scanned interface set. A lazy fallback path in
    /// <see cref="_TryRegisterInterface"/> may add entries after Start returns;
    /// every access (read and write) is guarded by <see cref="_InterfaceLock"/> to preserve
    /// the thread-safety guarantee of <see cref="FrameById"/>.
    /// </summary>
    private readonly Dictionary<(AscBusType, int), FrameInterfaceId> _InterfaceMap = [];

    /// <summary>
    /// Synchronises concurrent <see cref="_TryRegisterInterface"/> calls that arrive via
    /// the thread-safe <see cref="FrameById"/> path. Reads and writes of <see cref="_InterfaceMap"/> both take this
    /// lock: a <see cref="Dictionary{TKey,TValue}"/> is not safe for a reader while another thread resizes it, and the
    /// lock is uncontended in the common case (all interfaces are registered in <see cref="Start"/>).
    /// </summary>
    private readonly Lock _InterfaceLock = new();

    /// <summary>
    /// Set of all (busType, channel, linkType) combinations discovered during index building.
    /// Used in <see cref="Start"/> to pre-register all interfaces.
    /// </summary>
    private readonly HashSet<(AscBusType BusType, int Channel, LinkType LinkType)> _DiscoveredInterfaces;

    // ── Sequential read state (single-threaded NextFrame, no locking needed) ──
    private int _NextFrameIndex;

    // ── Cross-thread observable state (use Volatile) ──
    private volatile bool _Started;

    /// <summary><see cref="AscSourceOptions.FrameSlabSize"/> of the options this source was opened with.</summary>
    private readonly int _FrameSlabSize;

    /// <summary>The value of <see cref="MaxLineLengthLimit"/> the source was opened with; read once.</summary>
    private readonly AscSourceOptions _ReaderOptions;
    private LimitValue _MaxLineLength => _ReaderOptions.LineLengthLimitValue;

    /// <summary>The value of <see cref="MaxEthernetRecordSizeLimit"/> the source was opened with; read once.</summary>
    private LimitValue _MaxEthernetRecordSize => _ReaderOptions.MaxEthernetRecordSize;

    /// <summary>
    /// What the open-time scan found and skipped (over-long lines, a file without data), in file order: reported by
    /// <see cref="NextFrame"/> before the frame each one precedes. Read-only after construction.
    /// </summary>
    private readonly AscScanProblem[] _ScanProblems;

    /// <summary>The next entry of <see cref="_ScanProblems"/> to report. <see cref="NextFrame"/> thread only.</summary>
    private int _NextScanProblem;

    /// <summary>Frame slab allocator of the sequential path; null when slabs are off. NextFrame thread only.</summary>
    private FrameSlabAllocator? _Slabs;

    /// <summary>Atomic dispose latch (0 = live, 1 = disposed); flipped with <c>Interlocked.Exchange</c> so that
    /// <see cref="Dispose"/> runs once.</summary>
    private volatile int _Disposed;

    /// <summary>
    /// Set when sequential reading must stop for good: a strict-mode frame error (<see cref="_HandleSkip"/>) or a
    /// changed
    /// file (<see cref="_ReportFileChanged"/>). Only <see cref="NextFrame"/> consults it; <see cref="FrameById"/>
    /// ignores it.
    /// </summary>
    private volatile bool _Aborted;

    // ── Error tolerance statistics (use Interlocked / saturating volatile counters) ──
    private volatile int _ReadFrameCount;
    private readonly SaturatingVolatileCounter _SkippedFrameCount = new();
    private readonly SaturatingVolatileCounter _ErrorCount = new();
    private long _ReportedSkipEvents;
    private bool _ReportLimitSummaryEmitted;

    #endregion

    #region Construction

    /// <summary>Creates the source from the result of an open-time scan.</summary>
    /// <param name="inMemoryData">The whole file (in-memory backend); empty for the disk backend.</param>
    /// <param name="isInMemory">True for the in-memory backend.</param>
    /// <param name="guard">The file guard, or null for in-memory text and data.</param>
    /// <param name="header">The parsed header.</param>
    /// <param name="frameIndex">The completed index.</param>
    /// <param name="discoveredInterfaces">The interfaces the scan saw.</param>
    /// <param name="scanProblems">What the scan skipped, in file order.</param>
    /// <param name="options">The options the source was opened with; the limit values are read once here.</param>
    /// <param name="uiName">The display name.</param>
    private AscSource(
        ReadOnlyMemory<byte> inMemoryData,
        bool isInMemory,
        CaptureFileGuard? guard,
        AscHeader header,
        AscFrameIndex frameIndex,
        HashSet<(AscBusType, int, LinkType)> discoveredInterfaces,
        List<AscScanProblem> scanProblems,
        AscSourceOptions options,
        string uiName)
    {
        _InMemoryData = inMemoryData;
        _IsInMemory = isInMemory;
        _Guard = guard;
        _Header = header;
        _FrameIndex = frameIndex;
        _DiscoveredInterfaces = discoveredInterfaces;
        _ScanProblems = [.. scanProblems];
        UiName = uiName;
        ErrorTolerance = options.ErrorTolerance;
        _FrameSlabSize = options.FrameSlabSize;
        _ReaderOptions = options;
    }

    #endregion

    #region Properties

    /// <summary>The file guard (lock and change detection) of a file-backed source; <see langword="null"/> in memory.
    /// Tests, diagnostics.</summary>
    internal CaptureFileGuard? FileGuard => _Guard;

    /// <inheritdoc/>
    public string? Description => null;

    /// <inheritdoc/>
    public int? EstimatedFrameCount => _FrameIndex.Count;

    /// <inheritdoc/>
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

    #endregion

    #region Factory Methods

    /// <summary>
    /// Opens an ASC file from disk and builds the frame index.
    /// Files within <see cref="AscSourceOptions.MaxPreloadSize"/> are fully loaded into memory;
    /// larger files use a disk-based backend that re-reads each frame's record with one positional read sized by the
    /// index (in-order reads are served from a per-thread 64 KiB read-ahead window).
    /// </summary>
    /// <param name="path">Path to the ASC file.</param>
    /// <param name="options">Source configuration options. If null, defaults are used.</param>
    /// <returns>A new AscSource ready to be started.</returns>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="IOException">
    /// The file could not be read, another process holds it open for writing (Windows), or it changed during the
    /// open-time scan (Linux/macOS).
    /// </exception>
    /// <remarks>
    /// The source keeps the file open with <see cref="FileShare.Read"/> until it is disposed: on Windows no other
    /// process can write to it meanwhile; on Linux and macOS a change is detected and reported as
    /// <see cref="FrameReadErrorKind.SourceFileChanged"/>. A preloaded file is served from its copy, so no change is
    /// detected after <c>Open</c> returns.
    /// </remarks>
    public static AscSource Open(string path, AscSourceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        options ??= new();
        string uiName = options.UiName ?? Path.GetFileName(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("ASC file not found.", path);
        }

        // The guard denies writers (Windows) and detects changes (Linux/macOS) for the whole lifetime of the source.
        CaptureFileGuard guard = CaptureFileGuard.Open(path);
        try
        {
            // Small file: one buffer for zero-seek random access. Large file: scan once, re-read lines on demand.
            AscSource source = PreloadDecision.ShouldPreload(guard.Length, options.MaxPreloadSize)
                ? _BuildFromInMemory(guard.ReadAll(), options, uiName, guard)
                : _BuildFromDisk(guard, options, uiName);

            // An index built from bytes that changed meanwhile could point at the wrong lines: refuse it.
            if (!guard.IsUnchanged())
            {
                throw new IOException("Capture file changed while it was being scanned.");
            }

            // The in-memory index and frames come from the copy made at open: the monitor can stop for the lifetime.
            if (source._IsInMemory)
            {
                guard.StopMonitoring();
            }

            return source;
        }
        catch
        {
            guard.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Creates an AscSource from in-memory text data.
    /// </summary>
    /// <param name="data">Complete ASC file content as a string.</param>
    /// <param name="uiName">Display name for this source.</param>
    /// <param name="options">Source configuration options. If null, defaults are used.</param>
    /// <returns>A new AscSource ready to be started.</returns>
    public static AscSource FromText(string data, string? uiName = null, AscSourceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        options ??= new();
        uiName ??= options.UiName ?? "ASC Data";
        // The scan and the parsers work on bytes. Latin-1 maps every char below U+0100 to exactly one byte, so ASCII
        // content
        // (all that the format uses) is unchanged and byte offsets equal char offsets.
        byte[] bytes = Encoding.Latin1.GetBytes(data);
        return _BuildFromInMemory(bytes, options, uiName, guard: null);
    }

    /// <summary>
    /// Creates an AscSource from in-memory byte data.
    /// </summary>
    /// <param name="data">Complete ASC file content as bytes.</param>
    /// <param name="uiName">Display name for this source.</param>
    /// <param name="options">Source configuration options. If null, defaults are used.</param>
    /// <returns>A new AscSource ready to be started.</returns>
    public static AscSource FromData(ReadOnlyMemory<byte> data, string? uiName = null, AscSourceOptions? options = null)
    {
        options ??= new();
        uiName ??= options.UiName ?? "ASC Data";
        // data.ToArray() allocates a copy so the buffer lifetime and contents are owned here.
        byte[] backing = data.ToArray();
        return _BuildFromInMemory(backing, options, uiName, guard: null);
    }

    #endregion

    #region IFrameSource

    /// <inheritdoc/>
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
        _NextFrameIndex = 0;
        _Slabs = FrameSlabAllocator.CreateOrNull(_FrameSlabSize);

        // Pre-register all interfaces discovered during index building.
        // In the common case every (busType, channel) is seen here, making
        // _InterfaceMap effectively read-only afterwards.  A thread-safe lazy
        // fallback in _TryRegisterInterface handles any channel missed by the scanner.
        // A full registry (the interface limit of the stack) stops the pre-registration without an exception: the
        // frames of
        // the interfaces not registered are then skipped one by one with the registry's sentence when they are read.
        foreach ((AscBusType busType, int channel, LinkType linkType) in _DiscoveredInterfaces)
        {
            if (!_TryRegisterInterface(registry, busType, channel, linkType, out _, out _))
            {
                break;
            }
        }

        _Started = true;
    }

    /// <inheritdoc/>
    public Frame? NextFrame(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);

        if (!_Started)
        {
            throw new InvalidOperationException("AscSource has not been started. Call Start() first.");
        }

        if (_Aborted)
        {
            return null;
        }

        // Loop to skip over errored frames in tolerant mode
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // What the scan skipped in front of the next frame is reported first, so the events keep file order. A
            // report
            // in Strict mode stops the read, like a frame error.
            if (_NextScanProblem < _ScanProblems.Length && !_ReportScanProblems(_NextFrameIndex))
            {
                return null;
            }

            if (_NextFrameIndex >= _FrameIndex.Count)
            {
                break;
            }

            int frameIndex = _NextFrameIndex++;
            if (!_CheckFileUnchanged(frameIndex))
            {
                return null;
            }

            Frame? frame = _BuildFrame(frameIndex, reportErrors: true);
            if (frame.HasValue)
            {
                return frame.Value;
            }

            // A null from a source that a concurrent Dispose has closed is not a frame error: report the disposal.
            ObjectDisposedException.ThrowIf(_Disposed != 0, this);
            if (_Aborted)
            {
                return null;
            }
        }

        // End of the frames: one last change check, so a file changed after the last check is still reported.
        _ = _CheckFileUnchanged(0);
        return null;
    }

    /// <summary>
    /// Sequential change check (see <see cref="CaptureFileGuard.HasChangedAt"/> for when the file is asked and when
    /// only
    /// the latch is read). <see cref="FrameById"/> reads only that latch. A change raises
    /// <see cref="FrameReadErrorKind.SourceFileChanged"/> once and stops sequential reading in every tolerance mode.
    /// Returns false when reading must stop.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _CheckFileUnchanged(int frameIndex)
    {
        if (_Guard is null || !_Guard.HasChangedAt(frameIndex))
        {
            return true;
        }

        _ReportFileChanged(frameIndex);
        return false;
    }

    /// <summary>Raises <see cref="FrameReadErrorKind.SourceFileChanged"/> once and stops sequential reading regardless
    /// of the tolerance mode.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void _ReportFileChanged(int frameIndex)
    {
        if (_Aborted || _Disposed != 0)
        {
            return;
        }

        _Aborted = true;
        _ErrorCount.Increment();
        FrameSkipped?.Invoke(this, new FrameReadErrorEventArgs
        {
            FrameIndex = frameIndex,
            FileOffset = -1,
            Kind = FrameReadErrorKind.SourceFileChanged,
            Message = "The capture file changed while it was being read.",
        });
    }

    /// <summary>
    /// Reports every scan problem that precedes frame <paramref name="nextFrame"/> (all remaining ones once the index
    /// is
    /// exhausted): one <see cref="FrameSkipped"/> event each, counted as a skip when an item was skipped.
    /// </summary>
    /// <param name="nextFrame">The id the sequential read builds next (<see cref="AscFrameIndex.Count"/> at the
    /// end).</param>
    /// <returns>False when the read must stop: Strict mode after a report.</returns>
    /// <exception cref="ObjectDisposedException">A <see cref="FrameSkipped"/> handler disposed the source.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool _ReportScanProblems(int nextFrame)
    {
        while (_NextScanProblem < _ScanProblems.Length && _ScanProblems[_NextScanProblem].BeforeFrame <= nextFrame)
        {
            AscScanProblem problem = _ScanProblems[_NextScanProblem++];
            FrameReadErrorEventArgs error = new()
            {
                FrameIndex = problem.BeforeFrame,
                FileOffset = problem.Offset,
                Kind = AscReadProblems.Kind(problem.Kind),
                Message = AscReadProblems.Message(in problem),
            };
            _Report(error, AscReadProblems.CountsAsSkip(problem.Kind));

            // A handler may dispose the source: that is reported as such, not as the end of the frames.
            ObjectDisposedException.ThrowIf(_Disposed != 0, this);
            if (_Aborted)
            {
                return false;
            }
        }

        return true;
    }

    #endregion

    #region IRandomAccessFrameSource

    /// <inheritdoc/>
    /// <remarks>
    /// This is a pure (read-only) random-access path: it never increments error
    /// or read-frame counters, never raises <see cref="FrameSkipped"/>, and never
    /// sets the abort flag. Frame construction failures are reported via the
    /// return value (<c>null</c>) only, so a UI thread inspecting an unrelated
    /// frame cannot poison sequential consumption.
    /// </remarks>
    public Frame? FrameById(FrameId id, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);

        if (!_Started)
        {
            throw new InvalidOperationException("AscSource has not been started. Call Start() first.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        int index = id.Value;
        if (index < 0 || index >= _FrameIndex.Count)
        {
            return null;
        }

        Frame? frame = _BuildFrame(index, reportErrors: false);

        // A change found by a sequential check fails closed; the latch is one volatile read, no system call.
        return _Guard is not null && _Guard.ChangeDetected
            ? null
            : frame;
    }

    #endregion

    #region IDisposable

    /// <inheritdoc/>
    /// <remarks>
    /// Idempotent. Releases the registry reference and then the file guard (the handle the disk backend reads through,
    /// which also keeps writers out). A failure to close the handle is an OS error, not a frame error: it propagates
    /// after the source's own state is released (the same rule as <see cref="Pcapng.PcapngSource"/> and
    /// <see cref="Blf.BlfSource"/>).
    /// </remarks>
    /// <exception cref="IOException">Closing the file handle failed.</exception>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) != 0)
        {
            return;
        }

        _Registry = null;
        // GC.SuppressFinalize is called before the handle disposal so it executes
        // even if the guard's handle disposal throws, preserving finalizer suppression.
        GC.SuppressFinalize(this);
        _Guard?.Dispose();
    }

    #endregion

    #region Index Building — In-Memory Backend

    /// <summary>
    /// Builds the source from the whole file in one buffer. Lines are walked with the split rule of the disk backend
    /// (cut at LF, drop one trailing CR); the index keeps the byte offset of every frame line, not a slice per line.
    /// </summary>
    private static AscSource _BuildFromInMemory(
        ReadOnlyMemory<byte> data, AscSourceOptions options, string uiName, CaptureFileGuard? guard)
    {
        AscHeader header = new()
        {
            TimestampTimeZone = options.TimestampTimeZone
        };
        ReadOnlySpan<byte> bytes = data.Span;
        AscLineReader reader = new(bytes);

        // Read at each use. Security: the line limit holds in memory too, so a file gives the same frames and reports
        // in both
        // backends whatever its size; the bytes are in memory already, the limit keeps a header line from becoming a
        // string
        // of the file size and a frame line from being parsed again at that size on every read.
        List<AscScanProblem> problems = [];

        // Phase 1: parse header. The first line that is not a header line starts the data; an over-long line is skipped
        // and
        // reported wherever it lies.
        int start;
        int length;
        bool hasDataLine = false;
        while (reader.TryNext(out start, out length))
        {
            LimitValue lineLimit = options.LineLengthLimitValue;
            if (length > lineLimit.Ceiling)
            {
                problems.Add(new AscScanProblem(0, AscScanProblemKind.LineLimit, start, length, lineLimit));
                continue;
            }

            if (!header.TryParseLine(AscTokenizerBytes.TrimAscii(bytes.Slice(start, length))))
            {
                hasDataLine = true;
                break;
            }
        }

        // A file that never leaves the header opens with no frame; one event says so instead of an empty, silent
        // source.
        if (!hasDataLine)
        {
            problems.Add(new AscScanProblem(0, AscScanProblemKind.NoDataLine, 0, 0));
        }

        // Phase 2: classify and index frame-producing lines.
        // The clock is folded here, in file order, so later random access does not re-walk the file.
        bool relativeClock = header.TimestampFormat == "relative";
        AscFrameIndex index = new(relativeClock);
        HashSet<(AscBusType, int, LinkType)> discovered = [];
        AscTimestamp runningClock = _InitialClock(header);

        // True while the last Ethernet packet may still continue on the following lines (same rule as the disk scan).
        bool ethernetOpen = false;
        while (hasDataLine)
        {
            ReadOnlySpan<byte> physicalLine = _StripLeadingBom(start, bytes.Slice(start, length));
            ReadOnlySpan<byte> trimmed = AscTokenizerBytes.TrimAscii(physicalLine);

            // An over-long line is skipped and reported; it also ends an open packet (the read walk of the packet stops
            // at
            // it as well, in every backend: AscEthernetParser.TryFindRecord).
            LimitValue lineLimit = options.LineLengthLimitValue;
            if (length > lineLimit.Ceiling)
            {
                problems.Add(new AscScanProblem(index.Count, AscScanProblemKind.LineLimit, start, length, lineLimit));
                ethernetOpen = false;
                hasDataLine = reader.TryNext(out start, out length);
                continue;
            }

            // A hex continuation of the open packet is payload, never a logging event. Without this skip a payload line
            // written with blanks and starting with decimal digits ("56 78") was classified as a CAN message ("<time>
            // <channel> ..."): a phantom frame that could only fail later, while the packet itself was cut short.
            bool continuation = false;
            if (ethernetOpen)
            {
                bool? endsPacket = AscEthernetParser.EndsPacket(physicalLine);
                continuation = endsPacket == false;
                if (endsPacket == true)
                {
                    ethernetOpen = false;
                }
            }

            if (!continuation && !trimmed.IsEmpty
                && _IndexFrameLine(trimmed, start, ref runningClock, relativeClock, header.NumericBase, index,
                    discovered,
                    out AscLineType lineType))
            {
                ethernetOpen = lineType == AscLineType.EthernetPacket
                    && AscEthernetParser.HeaderFitsLine(trimmed, header.NumericBase);
            }

            hasDataLine = reader.TryNext(out start, out length);
        }

        index.Complete();
        return new AscSource(data, isInMemory: true, guard, header, index, discovered, problems, options, uiName);
    }

    /// <summary>
    /// Walks the lines of an in-memory ASC buffer with the split rule of both backends: a line ends at LF, one trailing
    /// CR is dropped, and a last line without LF is included.
    /// </summary>
    private ref struct AscLineReader
    {
        private readonly ReadOnlySpan<byte> _Data;
        private int _Position;

        /// <summary>Creates a reader at the start of <paramref name="data"/>.</summary>
        internal AscLineReader(ReadOnlySpan<byte> data)
        {
            _Data = data;
            _Position = 0;
        }

        /// <summary>Returns the next line as start offset and length (without line terminator); false at the
        /// end.</summary>
        internal bool TryNext(out int start, out int length)
        {
            start = _Position;
            length = 0;
            if (_Position >= _Data.Length)
            {
                return false;
            }

            int newline = _Data[_Position..].IndexOf((byte)'\n');
            int end = newline >= 0 ? _Position + newline : _Data.Length;
            _Position = newline >= 0 ? end + 1 : _Data.Length;
            length = LineLength(_Data, start, end);
            return true;
        }

        /// <summary>Length of the line <c>[start, end)</c> after dropping one trailing CR.</summary>
        internal static int LineLength(ReadOnlySpan<byte> data, int start, int end) =>
            end > start && data[end - 1] == (byte)'\r'
                ? end - start - 1
                : end - start;
    }

    #endregion

    #region Index Building — Disk Backend

    /// <summary>
    /// Builds the source for a large file: scans the raw bytes once with a 4 MiB buffer
    /// to build an index of line byte offsets, without keeping all lines in memory.
    /// The byte offset of each frame-producing line is stored so it can be re-read on demand.
    /// </summary>
    /// <remarks>
    /// The lines come from <see cref="AscChunkLineReader"/>, which applies <see cref="MaxLineLengthLimit"/> to every
    /// line
    /// wherever it lies in the chunks (inside one chunk or across two), so a long line is skipped and reported here
    /// exactly
    /// as in the in-memory backend: both backends index the same frames.
    /// </remarks>
    private static AscSource _BuildFromDisk(CaptureFileGuard guard, AscSourceOptions options, string uiName)
    {
        // Positional reads through the guarded handle: no second handle, and the handle keeps no file position. One
        // large
        // chunk (4 MiB, allocated once per open, so it lives on the large object heap) keeps the number of positional
        // reads of
        // a multi-GB file low; lines are cut out of it as spans, so the scan allocates nothing per line.
        SafeFileHandle handle = guard.Handle;
        AscChunkLineReader reader = new((buffer, offset) => RandomAccess.Read(handle, buffer, offset), options);
        DiskScan scan = new(options);
        while (true)
        {
            AscLineRead read = reader.Next(out ReadOnlySpan<byte> line, out long offset, out long end);
            if (read == AscLineRead.End)
            {
                break;
            }

            if (read == AscLineRead.Line)
            {
                scan.ProcessLine(line, offset, end);
            }
            else
            {
                scan.SkipLine(read, offset, end, lineLimit: reader.LineLimit);
            }
        }

        AscFrameIndex index = scan.Finish(reader.ConsumedBytes);
        return new AscSource(
            ReadOnlyMemory<byte>.Empty, isInMemory: false, guard, scan.Header, index, scan.Discovered, scan.Problems,
                options,
            uiName);
    }

    /// <summary>
    /// State of the disk scan: the header, the index, the interfaces seen, the problems found, and the Ethernet packet
    /// whose
    /// record is still open. One instance per <see cref="_BuildFromDisk"/>; single-threaded.
    /// </summary>
    private sealed class DiskScan
    {
        /// <summary>Ceiling of <see cref="MaxEthernetRecordSizeLimit"/> in effect.</summary>
        private readonly AscSourceOptions _Options;
        private long _MaxRecordSize => _Options.MaxEthernetRecordSize.Ceiling;

        /// <summary>Whether the header ended.</summary>
        private bool _HeaderDone;

        /// <summary>Running clock of the scan.</summary>
        private AscTimestamp _RunningClock;

        /// <summary>Whether the header says <c>timestamps relative</c>.</summary>
        private bool _RelativeClock;

        /// <summary>The index, created when the header ends.</summary>
        private AscFrameIndex? _Index;

        /// <summary>The Ethernet frame whose record may still continue, or −1.</summary>
        private int _PendingFrame = -1;

        /// <summary>File offset of the packet line of <see cref="_PendingFrame"/>.</summary>
        private long _PendingStart;

        /// <summary>
        /// Record size of <see cref="_PendingFrame"/> so far: its lines without line ends, joined by one byte each (the
        /// measure
        /// of <see cref="AscEthernetParser.TryFindRecord"/>).
        /// </summary>
        private long _PendingSize;

        /// <summary>
        /// True when the window of <see cref="_PendingFrame"/> is final although its record goes on: the record crossed
        /// <see cref="MaxEthernetRecordSizeLimit"/> (the window holds the crossing line, so the read refuses it the
        /// same way)
        /// or the largest read window. Its continuation lines are still consumed.
        /// </summary>
        private bool _PendingFinal;

        /// <summary>Creates the state for one scan.</summary>
        /// <param name="options">The options of the source.</param>
        internal DiskScan(AscSourceOptions options)
        {
            Header = new AscHeader { TimestampTimeZone = options.TimestampTimeZone };
            _Options = options;
        }

        /// <summary>The header as parsed so far.</summary>
        internal AscHeader Header { get; }

        /// <summary>Interfaces seen so far.</summary>
        internal HashSet<(AscBusType, int, LinkType)> Discovered { get; } = [];

        /// <summary>What the scan skipped, in file order.</summary>
        internal List<AscScanProblem> Problems { get; } = [];

        /// <summary>Frames indexed so far: the id a problem found now precedes.</summary>
        private int _FrameCount => _Index is null
            ? 0
            : _Index.Count;

        /// <summary>
        /// Processes one line within the line limit. Updates the header state, or adds an index entry when the line
        /// produces
        /// a frame, and records the span the frame's read window must cover
        /// (<see cref="AscFrameIndex.RequireReadBytes"/>).
        /// </summary>
        /// <param name="line">The line without LF and CR (what the Ethernet hex scan and the length measure
        /// see).</param>
        /// <param name="lineOffset">File offset of the line start.</param>
        /// <param name="lineEnd">File offset after the line's LF (the end of the file for a last line without
        /// LF).</param>
        internal void ProcessLine(ReadOnlySpan<byte> line, long lineOffset, long lineEnd)
        {
            line = _StripLeadingBom(lineOffset, line);
            ReadOnlySpan<byte> trimmed = AscTokenizerBytes.TrimAscii(line);
            if (!_HeaderDone)
            {
                if (Header.TryParseLine(trimmed))
                {
                    return;
                }

                // Fall through: the first data line may produce a frame.
                _HeaderDone = true;
                _RelativeClock = Header.TimestampFormat == "relative";
                _RunningClock = _InitialClock(Header);
                _Index = new AscFrameIndex(_RelativeClock, trackReadWindows: true);
            }

            AscFrameIndex index = _Index!; // Invariant: created above when the header ended.

            // Only with the line limit off: a line the disk index cannot read back is skipped like an over-long line.
            if (lineEnd - lineOffset > AscFrameIndex.MaxWindow)
            {
                SkipLine(AscLineRead.BeyondBuffer, lineOffset, lineEnd - lineOffset, beyondWindow: true);
                return;
            }

            // An open Ethernet record runs over blank and hex continuation lines. The first other line ends it, and the
            // window must hold that whole line, because the read walk classifies it to decide that the packet ended.
            if (_PendingFrame >= 0)
            {
                bool? endsPacket = AscEthernetParser.EndsPacket(line);
                if (endsPacket == true)
                {
                    _RequirePending(lineEnd);
                    _PendingFrame = -1;
                }
                else
                {
                    // A blank or hex continuation line is payload, not a logging event. Without this return a payload
                    // line
                    // written with blanks and starting with decimal digits ("56 78") fell through to the classifier,
                    // which
                    // reads "<digits> <digit>..." as a CAN message: the line became a phantom frame that could only
                    // fail
                    // later. Security: once the record crossed its limit the window stays where it is; the rest of the
                    // packet is consumed here and costs no memory.
                    _PendingSize += 1 + line.Length;
                    if (_PendingSize > _MaxRecordSize)
                    {
                        _RequirePending(lineEnd);
                        _PendingFinal = true;
                    }

                    return;
                }
            }

            if (trimmed.IsEmpty)
            {
                return;
            }

            int frame = index.Count;
            if (!_IndexFrameLine(trimmed, lineOffset, ref _RunningClock, _RelativeClock, Header.NumericBase, index,
                Discovered,
                    out AscLineType lineType))
            {
                return;
            }

            // Read window of the new frame: its line through the LF (within the largest window, checked above). An
            // Ethernet
            // packet whose header parses from its own line stays open for continuation lines; one whose header does not
            // is
            // read as its first line only, where it fails like in the stream reader.
            _ = index.RequireReadBytes(frame, lineEnd - lineOffset);
            if (lineType == AscLineType.EthernetPacket && AscEthernetParser.HeaderFitsLine(trimmed, Header.NumericBase))
            {
                _PendingFrame = frame;
                _PendingStart = lineOffset;
                _PendingSize = line.Length;
                _PendingFinal = _PendingSize > _MaxRecordSize;
            }
        }

        /// <summary>
        /// Records a line that was consumed but not indexed: above the line limit, beyond one buffer, or beyond the
        /// largest
        /// read window. The line ends an open Ethernet record (the read walk stops at it too).
        /// </summary>
        /// <param name="read">What the line reader found.</param>
        /// <param name="lineOffset">File offset of the line.</param>
        /// <param name="value">The length the reader measured (see <see cref="AscChunkLineReader.Next"/>).</param>
        /// <param name="beyondWindow">True when the line is refused because the disk index cannot read it back.</param>
        /// <param name="lineLimit">The line limit in effect when the bytes were counted.</param>
        internal void SkipLine(AscLineRead read, long lineOffset, long value, bool beyondWindow = false,
            LimitValue lineLimit = default)
        {
            AscScanProblemKind kind = beyondWindow
                ? AscScanProblemKind.LineBeyondWindow
                : read == AscLineRead.TooLong
                    ? AscScanProblemKind.LineLimit
                    : AscScanProblemKind.LineBeyondBuffer;
            Problems.Add(new AscScanProblem(_FrameCount, kind, lineOffset, value, lineLimit));
            if (_PendingFrame >= 0)
            {
                _RequirePending(lineOffset);
                _PendingFrame = -1;
            }
        }

        /// <summary>Ends the scan: closes an open record at the end of the file and completes the index.</summary>
        /// <param name="fileEnd">The bytes the scan read.</param>
        /// <returns>The completed index.</returns>
        internal AscFrameIndex Finish(long fileEnd)
        {
            // A file of header lines only never reached the data: one event says so, and the clock mode still comes
            // from
            // the header.
            if (!_HeaderDone)
            {
                Problems.Add(new AscScanProblem(0, AscScanProblemKind.NoDataLine, 0, 0));
            }

            // A packet still open at the end of the file reads up to the end of the file.
            if (_PendingFrame >= 0)
            {
                _RequirePending(fileEnd);
            }

            AscFrameIndex index = _Index ?? new AscFrameIndex(Header.TimestampFormat == "relative", trackReadWindows: true);
            index.Complete();
            return index;
        }

        /// <summary>
        /// Raises the window of the open record to reach <paramref name="end"/>, unless it is final. A record the
        /// largest
        /// window cannot hold (a limit off) is reported and made final.
        /// </summary>
        /// <param name="end">File offset the window must reach.</param>
        private void _RequirePending(long end)
        {
            if (_PendingFinal)
            {
                return;
            }

            if (!_Index!.RequireReadBytes(_PendingFrame, end
                - _PendingStart)) // Invariant: a pending frame was indexed.
            {
                Problems.Add(new AscScanProblem(
                    _PendingFrame, AscScanProblemKind.RecordBeyondWindow, _PendingStart, end - _PendingStart));
                _PendingFinal = true;
            }
        }
    }

    /// <summary>
    /// Indexes one frame-producing line and folds its timestamp into <paramref name="runningClock"/>.
    /// Non-frame lines return false; a timestamped one still moves the clock. Continuation hex is not a logging
    /// event, so it is not indexed.
    /// </summary>
    /// <param name="trimmed">The trimmed line.</param>
    /// <param name="location">Offset of the line.</param>
    /// <param name="runningClock">Running clock of the scan.</param>
    /// <param name="relativeClock">Whether the header says <c>timestamps relative</c>.</param>
    /// <param name="numericBase">16 or 10 from the header.</param>
    /// <param name="index">The index to add to.</param>
    /// <param name="discovered">Interfaces seen so far; only channels inside the range of their bus are added.</param>
    /// <param name="lineType">The line type.</param>
    /// <returns>True when the line was added to <paramref name="index"/>.</returns>
    private static bool _IndexFrameLine(
        ReadOnlySpan<byte> trimmed,
        long location,
        ref AscTimestamp runningClock,
        bool relativeClock,
        int numericBase,
        AscFrameIndex index,
        HashSet<(AscBusType, int, LinkType)> discovered,
        out AscLineType lineType)
    {
        lineType = AscLineClassifier.Classify(trimmed);
        // Every timestamped event moves a relative clock, including statistics and status lines.
        bool folded = AscTimestamp.TryFold(ref runningClock, relativeClock, trimmed, out AscTimestamp clock);
        if (!_IsFrameProducingType(lineType))
        {
            return false;
        }

        // A line whose clock did not fold still gets an entry, so the skip is visible (and reported) at parse time; the
        // index
        // keeps no clock for it (AscFrameIndex.Add).
        (AscBusType busType, LinkType linkType) = _ResolveInterface(trimmed, lineType);
        int channel = _PeekChannel(trimmed, lineType, numericBase);
        if (channel >= 0)
        {
            discovered.Add((busType, channel, linkType));
        }

        // Only the line offset (and a relative clock the line cannot reproduce); the type is re-classified from the
        // line.
        index.Add(location, clock, folded);
        return true;
    }

    #endregion

    #region Frame Building

    /// <summary>
    /// Builds a frame from the indexed line at <paramref name="frameIndex"/>.
    /// The line is re-derived at its stored byte offset — from the in-memory buffer or re-read from disk — with the
    /// scan's split rule, classified again, and parsed; the clock comes from <see cref="AscFrameIndex.TryGetClock"/>.
    /// Thread-safe: uses only read-only state after <see cref="Start"/> has returned.
    /// </summary>
    /// <param name="frameIndex">Index into <c>_FrameIndex</c>.</param>
    /// <param name="reportErrors">When <c>true</c>, parse failures route through
    /// <see cref="_HandleSkip"/> (sequential <see cref="NextFrame"/> path). When
    /// <c>false</c>, failures are silent (random-access <see cref="FrameById"/>
    /// path) and the caller observes them only via the <c>null</c> return.</param>
    private Frame? _BuildFrame(int frameIndex, bool reportErrors)
    {
        // One read: a concurrent Dispose nulls the field, and every helper below must see the same registry or none.
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null || !_FrameIndex.TryGetLineOffset(frameIndex, out long lineOffset))
        {
            return null;
        }

        if (_IsInMemory)
        {
            // Re-derive the line exactly as the scan saw it (cut at LF, drop CR, trim), then classify it again.
            ReadOnlySpan<byte> data = _InMemoryData.Span;
            ReadOnlySpan<byte> line = _StripLeadingBom(lineOffset, _InMemoryLine(data, lineOffset));
            if (!_AcceptIndexedLine(line.Length, lineOffset, frameIndex, reportErrors))
            {
                return null;
            }
            ReadOnlySpan<byte> trimmed = AscTokenizerBytes.TrimAscii(line);
            AscLineType lineType = AscLineClassifier.Classify(trimmed);

            // Ethernet may continue on the next physical lines: the record walk starts at the line and may run to the
            // end of
            // the file (all of it is in memory).
            return lineType == AscLineType.EthernetPacket
                ? _ParseEthernetRecord(registry, data[(int)lineOffset..], dataReachesEnd: true, trimmed, lineOffset,
                    frameIndex,
                    reportErrors)
                : _ParseIndexedLine(registry, trimmed, trimmed, lineType, lineOffset, frameIndex, reportErrors);
        }

        // Disk path: one positional read of the frame's read window, which the index sized at scan time to hold the
        // whole record (the line, and for Ethernet its continuation lines plus the line that ends the packet). While
        // this thread walks the ids in order, the window comes from its read-ahead buffer instead of its own read.
        int window = _FrameIndex.ReadWindow(frameIndex);
        CaptureFileGuard guard = _Guard!;
        if (AscReadAhead.TryRead(_ReadAheadOwner, frameIndex, lineOffset, window, guard,
            out ReadOnlySpan<byte> buffered))
        {
            return _BuildFromDiskRecord(registry, buffered, window, lineOffset, frameIndex, reportErrors);
        }

        // Random access: exactly the window, parsed in place from a rental; the parsers copy the frame bytes out.
        byte[] rented = ArrayPool<byte>.Shared.Rent(window);
        try
        {
            int read = ReadAt(guard, lineOffset, rented.AsSpan(0, window));
            return _BuildFromDiskRecord(registry, rented.AsSpan(0, read), window, lineOffset, frameIndex, reportErrors);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>
    /// Parses the frame whose record starts <paramref name="data"/>: the first <paramref name="window"/> bytes at the
    /// line offset, fewer only at the end of the file. The line is cut at its LF and classified again; an Ethernet
    /// packet gets the record the walk finds from the line start (<see cref="_ParseEthernetRecord"/>), as in memory.
    /// </summary>
    private Frame? _BuildFromDiskRecord(
        FrameInterfaceRegistry registry, ReadOnlySpan<byte> data, int window, long lineOffset, int frameIndex,
            bool reportErrors)
    {
        // Nothing at the offset: the file ended before the indexed line (it cannot shrink while the guard holds it).
        if (data.IsEmpty)
        {
            if (reportErrors)
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = frameIndex,
                    FileOffset = lineOffset,
                    Kind = FrameReadErrorKind.TruncatedStream,
                    Message = Invariant($"Could not read line at offset {lineOffset} for frame {frameIndex}."),
                });
            }

            return null;
        }

        // The scan sized the window to hold the LF of every indexed line, or the exact EOF of the last line without
        // LF (which may happen to equal a power-of-two window size). Check offset + read length against file length.
        bool dataReachesEnd = lineOffset + data.Length >= _Guard!.Length;
        int newline = data.IndexOf((byte)'\n');
        if (newline < 0 && !dataReachesEnd)
        {
            if (reportErrors)
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = frameIndex,
                    FileOffset = lineOffset,
                    Kind = FrameReadErrorKind.Other,
                    Message = Invariant($"The line at offset {lineOffset} does not end within its read window of {window} bytes ")
                        + Invariant($"(frame {frameIndex}); the file changed after it was scanned."),
                });
            }

            return null;
        }

        int end = newline >= 0 ? newline : data.Length;
        int length = AscLineReader.LineLength(data, 0, end);
        if (!_AcceptIndexedLine(length, lineOffset, frameIndex, reportErrors))
        {
            return null;
        }
        ReadOnlySpan<byte> trimmed = AscTokenizerBytes.TrimAscii(_StripLeadingBom(lineOffset, data[..length]));
        AscLineType lineType = AscLineClassifier.Classify(trimmed);
        return lineType == AscLineType.EthernetPacket
            ? _ParseEthernetRecord(registry, data, dataReachesEnd, trimmed, lineOffset, frameIndex, reportErrors)
            : _ParseIndexedLine(registry, trimmed, trimmed, lineType, lineOffset, frameIndex, reportErrors);
    }

    private bool _AcceptIndexedLine(int length, long offset, int frameIndex, bool reportErrors)
    {
        LimitValue limit = _MaxLineLength;
        if (length <= limit.Ceiling)
        {
            return true;
        }
        if (reportErrors)
        {
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = frameIndex,
                FileOffset = offset,
                Kind = FrameReadErrorKind.Other,
                Message = AscReadProblems.LineTooLong(offset, length, limit),
            });
        }
        return false;
    }

    /// <summary>
    /// Parses an Ethernet packet whose line starts <paramref name="data"/>. The record is the packet line and the blank
    /// and hex
    /// continuation lines after it, found by <see cref="AscEthernetParser.TryFindRecord"/> with the rule of every
    /// reader, so
    /// the parser sees what the stream reader collects; a record above <see cref="MaxEthernetRecordSizeLimit"/> is
    /// refused
    /// with the hit sentence. A packet whose header does not parse from its own line is parsed from that line alone,
    /// where it
    /// fails like in the stream reader.
    /// </summary>
    /// <param name="registry">The registry snapshot of this call.</param>
    /// <param name="data">The bytes from the line start: the rest of the file (memory) or the read window
    /// (disk).</param>
    /// <param name="dataReachesEnd">True when <paramref name="data"/> runs to the end of the file.</param>
    /// <param name="trimmed">The trimmed packet line.</param>
    /// <param name="lineOffset">File offset of the packet line.</param>
    /// <param name="frameIndex">Frame id.</param>
    /// <param name="reportErrors">True on the sequential path.</param>
    /// <returns>The frame, or null when the packet is refused or does not parse.</returns>
    private Frame? _ParseEthernetRecord(
        FrameInterfaceRegistry registry, ReadOnlySpan<byte> data, bool dataReachesEnd, ReadOnlySpan<byte> trimmed,
        long lineOffset, int frameIndex, bool reportErrors)
    {
        if (!AscEthernetParser.HeaderFitsLine(trimmed, _Header.NumericBase))
        {
            return _ParseIndexedLine(
                registry, trimmed, trimmed, AscLineType.EthernetPacket, lineOffset, frameIndex, reportErrors);
        }

        LimitValue recordLimit = _MaxEthernetRecordSize;
        if (!AscEthernetParser.TryFindRecord(data, dataReachesEnd, _MaxLineLength.Ceiling, recordLimit.Ceiling,
                out int recordLength, out long recordSize))
        {
            if (reportErrors)
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = frameIndex,
                    FileOffset = lineOffset,
                    Kind = FrameReadErrorKind.Other,
                    Message = AscReadProblems.RecordTooLarge(lineOffset, recordSize, recordLimit),
                });
            }

            return null;
        }

        // The clock comes from the first line only, which the record starts with.
        return _ParseIndexedLine(
            registry, data[..recordLength], trimmed, AscLineType.EthernetPacket, lineOffset, frameIndex, reportErrors);
    }

    /// <summary>
    /// Resolves the clock of an indexed line and parses it. A line that is no longer a frame line, or whose clock can
    /// not be used, fails like any parse failure (reported in the sequential path, null for random access).
    /// </summary>
    private Frame? _ParseIndexedLine(
        FrameInterfaceRegistry registry, ReadOnlySpan<byte> span, ReadOnlySpan<byte> trimmedLine, AscLineType lineType,
        long location, int frameIndex, bool reportErrors)
    {
        bool frameLine = _IsFrameProducingType(lineType);
        if (!frameLine || !_FrameIndex.TryGetClock(frameIndex, trimmedLine, out AscTimestamp clock))
        {
            if (reportErrors)
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = frameIndex,
                    FileOffset = location,
                    Kind = FrameReadErrorKind.Other,
                    Message = frameLine
                        ? AscReadProblems.UnusableClock(lineType, location, frameIndex)
                        : Invariant($"Indexed line at offset {location} is no longer a frame line (frame {frameIndex})."),
                });
            }

            return null;
        }

        return _ParseAndBuildFrame(registry, span, trimmedLine, lineType, clock, location, frameIndex, reportErrors);
    }

    /// <summary>The in-memory line at <paramref name="offset"/>: up to the next LF, without one trailing CR.</summary>
    private static ReadOnlySpan<byte> _InMemoryLine(ReadOnlySpan<byte> data, long offset)
    {
        int start = (int)offset;
        if ((uint)start > (uint)data.Length)
        {
            return [];
        }

        int newline = data[start..].IndexOf((byte)'\n');
        int end = newline >= 0 ? start + newline : data.Length;
        return data.Slice(start, AscLineReader.LineLength(data, start, end));
    }

    /// <summary>
    /// Reads up to <paramref name="destination"/> bytes of the guarded file starting at <paramref name="byteOffset"/>.
    /// Returns the number of bytes placed in the span. Zero at or past EOF. The length at open bounds the read: the
    /// guard keeps the file unchanged (Windows) or reports any change (Linux/macOS). Thread-safe (positional reads).
    /// </summary>
    internal static int ReadAt(CaptureFileGuard guard, long byteOffset, Span<byte> destination)
    {
        long fileLength = guard.Length;
        if (byteOffset >= fileLength || destination.IsEmpty)
        {
            return 0;
        }

        // The length is the one taken at open (CaptureFileGuard.Length): bytes appended later are never read.
        long available = fileLength - byteOffset;
        int toRead = available < destination.Length ? (int)available : destination.Length;

        // RandomAccess.Read may return fewer bytes than asked; read until the window is full or the file ends.
        int total = 0;
        while (total < toRead)
        {
            int read = RandomAccess.Read(guard.Handle, destination[total..toRead], byteOffset + total);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    /// <summary>
    /// Parses a classified ASC line from UTF-8 bytes and constructs a <see cref="Frame"/>.
    /// Used by the disk-backed path and for in-memory lines (zero-copy byte span).
    /// </summary>
    /// <param name="registry">The registry snapshot of this call (see <see cref="_BuildFrame"/>); never null.</param>
    /// <param name="span">Trimmed UTF-8 bytes for the line to parse (the packet record for Ethernet).</param>
    /// <param name="trimmedLine">The trimmed first line (failure descriptions read its channel token).</param>
    /// <param name="lineType">The line type, classified from the line exactly as the scan classified it.</param>
    /// <param name="clock">The frame clock (absolute line time or accumulated relative time).</param>
    /// <param name="location">Byte offset of the line (error reporting).</param>
    /// <param name="frameIndex">Zero-based index of the frame within the file index (used for error reporting).</param>
    /// <param name="reportErrors">
    /// When <c>true</c>, parse failures route through <see cref="_HandleSkip"/>; when
    /// <c>false</c>, failures yield a silent <c>null</c> (random-access path).
    /// </param>
    private Frame? _ParseAndBuildFrame(
        FrameInterfaceRegistry registry, ReadOnlySpan<byte> span, ReadOnlySpan<byte> trimmedLine, AscLineType lineType,
        AscTimestamp clock, long location, int frameIndex, bool reportErrors)
    {
        bool parsed;
        int channel;
        ReadOnlyMemory<byte> frameData;
        AscBusType busType;
        LinkType linkType;

        // Sequential frames (reportErrors) go into the frame slab when slabs are on; FrameById always builds its own
        // arrays. CAN XL and FlexRay always get their own array.
        FrameSlabAllocator? slabs = reportErrors ? _Slabs : null;

        switch (lineType)
        {
            case AscLineType.CanMessage:
                parsed = AscCanParser.TryParse(span, _Header.NumericBase, slabs,
                    out _, out channel, out frameData);
                busType = AscBusType.Can;
                linkType = LinkType.CanSocketcan;
                break;

            case AscLineType.CanFdMessage:
                parsed = AscCanFdParser.TryParse(span, _Header.NumericBase, slabs,
                    out _, out channel, out frameData);
                busType = AscBusType.CanFd;
                linkType = LinkType.CanSocketcan;
                break;

            case AscLineType.CanXlMessage:
                parsed = AscCanXlParser.TryParse(span,
                    out _, out channel, out busType, out byte[] canXlFrame);
                frameData = canXlFrame;
                linkType = LinkType.CanSocketcan;
                break;

            case AscLineType.CanErrorFrame:
            case AscLineType.CanOverloadFrame:
                parsed = AscCanErrorParser.TryParse(span, slabs, out _, out channel, out frameData);
                busType = AscBusType.Can;
                linkType = LinkType.CanSocketcan;
                break;

            case AscLineType.LinMessage:
                parsed = AscLinParser.TryParse(span, _Header.NumericBase, slabs,
                    out _, out channel, out frameData);
                busType = AscBusType.Lin;
                linkType = LinkType.Lin;
                break;

            case AscLineType.FlexRayMessage:
                parsed = AscFlexRayParser.TryParse(span, _Header.NumericBase,
                    out _, out channel, out byte[] flexRayFrame);
                frameData = flexRayFrame;
                busType = AscBusType.FlexRay;
                linkType = LinkType.Flexray;
                break;

            case AscLineType.EthernetPacket:
                parsed = AscEthernetParser.TryParse(span, _Header.NumericBase, slabs,
                    out _, out channel, out frameData);
                busType = AscBusType.Ethernet;
                linkType = LinkType.Ethernet;
                break;

            default:
                return null;
        }

        if (!parsed
            || !AscTimestamp.TryToUnixNanos(_Header.StartUnixNanos, clock, out long absoluteNanos))
        {
            // Cold path: the sentence says why when the reason is cheap to find (a channel outside the bus range, a
            // clock
            // outside the timestamp range), else names the line.
            if (reportErrors)
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = frameIndex,
                    FileOffset = location,
                    Kind = FrameReadErrorKind.Other,
                    Message = parsed
                        ? AscReadProblems.UnusableClock(lineType, location, frameIndex)
                        : DescribeParseFailure(trimmedLine, lineType, _Header.NumericBase, location, frameIndex),
                });
            }

            return null;
        }

        // Always go through _TryRegisterInterface: it performs the locked cache lookup and
        // returns the existing ID without registering a duplicate. A bare _InterfaceMap
        // read here would race with concurrent FrameById writers (Dictionary is not safe
        // for a reader during a writer's resize). A refused registration (the interface limit of the stack) skips the
        // frame
        // with the registry's sentence, which names the limit; it never throws out of NextFrame or FrameById.
        if (!_TryRegisterInterface(registry, busType, channel, linkType, out FrameInterfaceId interfaceId,
            out string? problem))
        {
            if (reportErrors)
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = frameIndex,
                    FileOffset = location,
                    Kind = FrameReadErrorKind.UnresolvedInterface,
                    Message = problem,
                });
            }

            return null;
        }

        ParseResult<Frame> result = Frame.Create(
            frameIndex,
            new Timestamp(absoluteNanos),
            frameData,
            linkType,
            interfaceId,
            registry);

        if (result.IsSuccess)
        {
            if (reportErrors)
            {
                Interlocked.Increment(ref _ReadFrameCount);
            }
            return result.Value;
        }

        if (reportErrors)
        {
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = frameIndex,
                FileOffset = location,
                Kind = FrameReadErrorKind.Other,
                Message = Invariant($"Frame creation failed for {lineType} (frame {frameIndex})."),
            });
        }

        return null;
    }

    #endregion

    #region Error Handling

    /// <summary>
    /// Records a skipped frame, updates statistics, and raises <see cref="FrameSkipped"/>.
    /// In strict mode, sets the abort flag so <see cref="NextFrame"/> stops iteration.
    /// </summary>
    private void _HandleSkip(FrameReadErrorEventArgs error)
    {
        _SkippedFrameCount.Increment();
        _ErrorCount.Increment();
        _RaiseBoundedProblem(error);

        if (ErrorTolerance == ErrorToleranceMode.Strict)
        {
            _Aborted = true;
        }
    }

    /// <summary>
    /// Reports one problem of the scan: counted as a skip (<see cref="_HandleSkip"/>) when an item was skipped, else
    /// only as
    /// an error. Strict mode stops the sequential read either way.
    /// </summary>
    /// <param name="error">The event.</param>
    /// <param name="countsAsSkip">True when a line or packet was skipped.</param>
    private void _Report(FrameReadErrorEventArgs error, bool countsAsSkip)
    {
        if (countsAsSkip)
        {
            _HandleSkip(error);
            return;
        }

        _ErrorCount.Increment();
        _RaiseBoundedProblem(error);
        if (ErrorTolerance == ErrorToleranceMode.Strict)
        {
            _Aborted = true;
        }
    }

    /// <summary>
    /// Raises <see cref="FrameSkipped"/> bounded by <see cref="MaxReportedSkipsLimit"/> (emitting up to N individual
    /// reports, then one summary event naming the limit; subsequent problems are still counted).
    /// </summary>
    private void _RaiseBoundedProblem(FrameReadErrorEventArgs error)
    {
        LimitValue reportLimit = _ReaderOptions.MaxReportedSkips;
        if (_ReportedSkipEvents < reportLimit.Ceiling)
        {
            _ReportedSkipEvents++;
            FrameSkipped?.Invoke(this, error);
            return;
        }

        if (!_ReportLimitSummaryEmitted)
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
    }

    /// <summary>
    /// The sentence of a frame line the parser refused: names the channel when it lies outside the range of its bus
    /// (the
    /// common forged value), else the line. Cold path; the line is tokenized again only here.
    /// </summary>
    /// <param name="trimmedLine">The trimmed frame line.</param>
    /// <param name="lineType">Its line type.</param>
    /// <param name="numericBase">16 or 10 from the header (the new FlexRay layout writes the channel in the file
    /// base).</param>
    /// <param name="location">Offset of the line.</param>
    /// <param name="frameIndex">Frame id.</param>
    /// <returns>One sentence.</returns>
    internal static string DescribeParseFailure(
        ReadOnlySpan<byte> trimmedLine, AscLineType lineType, int numericBase, long location, int frameIndex)
    {
        if (_TryFindChannelToken(trimmedLine, lineType, out ReadOnlySpan<byte> token, out bool newFlexRay)
            && !_TryParseBusChannel(token, lineType, newFlexRay, numericBase, out _))
        {
            ReadOnlySpan<byte> digits = lineType == AscLineType.LinMessage && token.Length > 1
                ? token[1..]
                : token;
            long? number = System.Buffers.Text.Utf8Parser.TryParse(digits, out long value, out int consumed)
                && consumed == digits.Length
                    ? value
                    : null;
            return AscReadProblems.InvalidChannel(lineType, location, frameIndex, number);
        }

        return AscReadProblems.ParseFailed(lineType, location, frameIndex);
    }

    #endregion

    #region Interface Registration

    /// <summary>
    /// Registers a single interface with the registry and caches the result.
    /// Called from <see cref="Start"/> (pre-registration) or lazily from
    /// <see cref="_ParseAndBuildFrame"/> for channels not discovered during scanning.
    /// Thread-safe: both reads and writes of <see cref="_InterfaceMap"/> are guarded by
    /// <see cref="_InterfaceLock"/>. Locking the read path is required because
    /// <see cref="Dictionary{TKey,TValue}"/> is not safe for a concurrent reader during
    /// any mutation — a concurrent resize tears the buckets array.
    /// </summary>
    /// <param name="registry">The registry snapshot of the caller.</param>
    /// <param name="busType">Bus of the interface.</param>
    /// <param name="channel">Channel, inside the range of its bus (the parsers refuse others).</param>
    /// <param name="linkType">Link type of the interface.</param>
    /// <param name="id">The interface id on success; <see cref="FrameInterfaceId.Invalid"/> otherwise.</param>
    /// <param name="problem">
    /// Why the registry refused a new interface (its sentence names the interface limit of the stack,
    /// <c>frames.maxInterfaces</c>, or the id range); null on success.
    /// </param>
    /// <returns>False when the registry refused the interface.</returns>
    /// <remarks>
    /// The registry signals a full table with <see cref="InvalidOperationException"/> because registering is a setup
    /// call for
    /// it; for this source the interfaces come from the file, so a full table is an expected per-frame result and is
    /// turned
    /// into one. Interface names are built from a number, so the name checks of the registry never throw.
    /// </remarks>
    private bool _TryRegisterInterface(FrameInterfaceRegistry registry,
        AscBusType busType, int channel, LinkType linkType, out FrameInterfaceId id, [NotNullWhen(
            false)] out string? problem)
    {
        (AscBusType, int) key = (busType, channel);
        problem = null;

        // All accesses (read and write) must be locked: Dictionary is not safe for
        // a concurrent reader during a writer's resize. The lock is uncontended in
        // the common case so the cost is a single CAS on the fast path.
        lock (_InterfaceLock)
        {
            if (_InterfaceMap.TryGetValue(key, out id))
            {
                return true;
            }

            string displayName = busType.ToDisplayName();
            string interfaceName = Invariant($"{displayName} {channel}");
            try
            {
                id = registry.Register(
                    _SourceId, interfaceName, null, linkType,
                    new Dictionary<string, object>
                    {
                        [AscInterfacePropertyKeys.Channel] = (long)channel,
                        [AscInterfacePropertyKeys.BusType] = displayName,
                    });
            }
            catch (InvalidOperationException full)
            {
                id = FrameInterfaceId.Invalid;
                problem = full.Message;
                return false;
            }

            _InterfaceMap[key] = id;
            return true;
        }
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Returns <c>true</c> when the given line type corresponds to a parseable frame.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool _IsFrameProducingType(AscLineType lineType) => lineType switch
    {
        AscLineType.CanMessage or AscLineType.CanFdMessage or AscLineType.CanXlMessage
            or AscLineType.CanErrorFrame or AscLineType.CanOverloadFrame
            or AscLineType.LinMessage or AscLineType.FlexRayMessage
            or AscLineType.EthernetPacket => true,
        _ => false,
    };

    /// <summary>
    /// Maps a frame-producing line type to its bus type and link type.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (AscBusType BusType, LinkType LinkType) _LineTypeToInterface(AscLineType lineType) =>
        lineType switch
        {
            AscLineType.CanMessage or AscLineType.CanErrorFrame or AscLineType.CanOverloadFrame
                => (AscBusType.Can, LinkType.CanSocketcan),
            AscLineType.CanFdMessage => (AscBusType.CanFd, LinkType.CanSocketcan),
            AscLineType.CanXlMessage => (AscBusType.CanXl, LinkType.CanSocketcan),
            AscLineType.LinMessage => (AscBusType.Lin, LinkType.Lin),
            AscLineType.FlexRayMessage => (AscBusType.FlexRay, LinkType.Flexray),
            AscLineType.EthernetPacket => (AscBusType.Ethernet, LinkType.Ethernet),
            _ => (AscBusType.Unknown, LinkType.Null),
        };

    /// <summary>
    /// CAN XL rows share one line type. The format token selects CAN, CAN FD, or CAN XL.
    /// </summary>
    private static (AscBusType BusType, LinkType LinkType) _ResolveInterface(
        ReadOnlySpan<byte> line, AscLineType lineType)
    {
        if (lineType == AscLineType.CanXlMessage
            && AscCanXlParser.TryPeekBusType(line, out AscBusType busType))
        {
            return (busType, LinkType.CanSocketcan);
        }

        return _LineTypeToInterface(lineType);
    }

    /// <summary>
    /// Quickly extracts the channel number from a trimmed ASC line for interface pre-discovery.
    /// Returns -1 if the channel cannot be determined cheaply or lies outside the range of its bus (the parser refuses
    /// such
    /// a line, so its interface must not be registered either).
    /// A full parse via the individual parsers is done again in <see cref="_ParseAndBuildFrame"/>.
    /// Byte-span variant, used by both backends' scan (avoids UTF-16 conversion). This is the open-time hot path: it
    /// runs
    /// once per frame line, reads at most a handful of tokens and allocates nothing. It exists so the scan can
    /// pre-register
    /// every interface without running the (more expensive) frame parsers, which build the frame bytes.
    /// </summary>
    /// <param name="line">The trimmed frame line.</param>
    /// <param name="lineType">Its line type.</param>
    /// <param name="numericBase">16 or 10 from the header.</param>
    /// <returns>The channel, or -1.</returns>
    private static int _PeekChannel(ReadOnlySpan<byte> line, AscLineType lineType, int numericBase) =>
        _TryFindChannelToken(line, lineType, out ReadOnlySpan<byte> token, out bool newFlexRay)
            && _TryParseBusChannel(token, lineType, newFlexRay, numericBase, out int channel)
            ? channel
            : -1;

    /// <summary>
    /// Finds the channel token of a frame line. The channel sits at a different token position per line layout: after
    /// the
    /// timestamp for classic CAN and error frames, after the CANFD / CANXL / ETH keyword for those, in the bus token
    /// for LIN
    /// ("Li", "L2"..), and behind RMSG/PDU, cluster and client for the new FlexRay layout.
    /// </summary>
    /// <param name="line">The trimmed frame line.</param>
    /// <param name="lineType">Its line type.</param>
    /// <param name="token">The channel token when the method returns true.</param>
    /// <param name="newFlexRay">True for the RMSG/PDU FlexRay layout, whose channel is written in the file
    /// base.</param>
    /// <returns>False when the line is too short to hold one.</returns>
    private static bool _TryFindChannelToken(
        ReadOnlySpan<byte> line, AscLineType lineType, out ReadOnlySpan<byte> token, out bool newFlexRay)
    {
        token = default;
        newFlexRay = false;
        AscTokenizerBytes tok = new(line);

        // Token 0: timestamp — skip.
        if (!tok.TryNextToken(out _))
        {
            return false;
        }

        switch (lineType)
        {
            case AscLineType.CanMessage:
            case AscLineType.CanErrorFrame:
            case AscLineType.CanOverloadFrame:
            case AscLineType.LinMessage:
                return tok.TryNextToken(out token);

            case AscLineType.CanFdMessage:
            case AscLineType.CanXlMessage:
            case AscLineType.EthernetPacket:
                return tok.TryNextToken(out _) && tok.TryNextToken(out token);

            case AscLineType.FlexRayMessage:
                if (!tok.TryNextToken(out _) || !tok.TryNextToken(out ReadOnlySpan<byte> frKind))
                {
                    return false;
                }

                newFlexRay = (frKind.Length == 4 && AscLineClassifier.StartsWithAsciiIgnoreCase(frKind, "RMSG"u8))
                    || (frKind.Length == 3 && AscLineClassifier.StartsWithAsciiIgnoreCase(frKind, "PDU"u8));
                if (!newFlexRay)
                {
                    token = frKind;
                    return true;
                }

                // Cluster, client, then the application channel.
                return tok.TryNextToken(out _) && tok.TryNextToken(out _) && tok.TryNextToken(out token);

            default:
                return false;
        }
    }

    /// <summary>
    /// Parses a channel token with the rule of its bus, the rule the parsers apply: CAN, CAN FD, CAN XL, error frames
    /// and
    /// FlexRay 1..<see cref="AscCanParser.MaxChannel"/>; Ethernet 1..255; LIN <c>Li</c> or <c>L2</c>..<c>L255</c>.
    /// </summary>
    /// <param name="token">The channel token.</param>
    /// <param name="lineType">Its line type.</param>
    /// <param name="newFlexRay">True for the RMSG/PDU FlexRay layout (number in the file base).</param>
    /// <param name="numericBase">16 or 10 from the header.</param>
    /// <param name="channel">The channel when the method returns true.</param>
    /// <returns>False when the token is no channel of that bus.</returns>
    private static bool _TryParseBusChannel(
        ReadOnlySpan<byte> token, AscLineType lineType, bool newFlexRay, int numericBase, out int channel) =>
            lineType switch
    {
        AscLineType.LinMessage => AscLinParser.TryParseLinChannel(token, out channel),
        AscLineType.EthernetPacket => AscEthernetParser.TryParseEthernetChannel(token, out channel),
        AscLineType.FlexRayMessage when newFlexRay =>
            AscFlexRayParser.TryParseNewLayoutChannel(token, numericBase == 16, out channel),
        _ => AscCanParser.TryParseChannel(token, out channel),
    };

    /// <summary>
    /// Relative split files start at the previous file's last absolute timestamp.
    /// Absolute files start at zero because each line replaces the clock.
    /// </summary>
    /// <summary>Strips a leading UTF-8 BOM (EF BB BF) from the very first line at offset 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReadOnlySpan<byte> _StripLeadingBom(long lineOffset, ReadOnlySpan<byte> line) =>
        lineOffset == 0 && line.Length >= 3 && line[0] == 0xEF && line[1] == 0xBB && line[2] == 0xBF
            ? line[3..]
            : line;

    private static AscTimestamp _InitialClock(AscHeader header)
    {
        if (header.TimestampFormat == "relative" && header.PreviousLogAbsolute is AscTimestamp seed)
        {
            return seed;
        }

        return default;
    }

    #endregion
}
