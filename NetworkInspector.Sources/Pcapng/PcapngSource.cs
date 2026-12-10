// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Pcapng;

/// <summary>
/// Frame source for PCAPNG and legacy PCAP files.
/// Implements <see cref="IRandomAccessFrameSource"/> for sequential streaming
/// and random-access re-reading of captured frames.
/// </summary>
/// <remarks>
/// Supports two scan modes:
/// <list type="bullet">
/// <item><b>Full:</b> Scans the entire file upfront, building a complete frame index.</item>
/// <item><b>Lazy:</b> Scans frames on demand as <see cref="NextFrame"/> is called.</item>
/// </list>
/// Both modes return the same frames and raise <see cref="FrameSkipped"/> at the same positions, also in strict mode.
/// Packet payload on <see cref="Frame"/> is the captured length. PCAPNG/PCAP <c>orig_len</c> is not kept. A link type
/// that is not a named <see cref="LinkType"/> member is passed through with its number: the frame keeps its bytes,
/// dissectors leave it raw, and the PCAPNG exporter writes the same DLT back.
/// <para>
/// <b>Design.</b> The frame index stores only the start offset of every accepted block (about 0.4–1.6 B per frame,
/// <see cref="FrameIndex"/>). <see cref="FrameById"/> and the index-driven part of <see cref="NextFrame"/> re-read that
/// block with the scanner's own parser instead of reading stored fields, so a capture of hundreds of millions of frames
/// needs well under 2 B of RAM per frame, and a block that changed or became corrupt yields <c>null</c> instead of a
/// wrong frame. An unchanged file is therefore a correctness precondition: <see cref="CaptureFileGuard"/> keeps the
/// file
/// locked (Windows) or detects changes (Linux, macOS). Random reads on many threads enter a <see cref="ReaderGate"/>
/// section so they share no written cache line; <see cref="NextFrame"/> holds a view lease instead, so a
/// <see cref="FrameSkipped"/> handler may dispose the source. <see cref="FramesById"/> reads a range forward and
/// requests the cache lines of the next blocks early. Details: SOURCE_GUIDE §8.5, §11.6, §13.4.
/// </para>
/// <para>
/// <b>Limits.</b> Every bound on what a file can make the reader allocate, copy, or keep is a limit declared in
/// <c>#region Limits</c> below (for PCAPNG and legacy PCAP alike) and carried by <see cref="PcapngSourceOptions"/>. The
/// values
/// are read once at <see cref="Open"/> (<see cref="PcapngReadLimits"/>), so a re-read by id never refuses what the scan
/// accepted. A hit is a report through <see cref="FrameSkipped"/>, never an exception.
/// </para>
/// <para>
/// Thread-safety: <see cref="NextFrame"/> is not thread-safe (one reading thread). <see cref="FrameById"/> is
/// thread-safe and may run on any number of threads, also while <see cref="NextFrame"/> is still scanning lazily: it
/// returns every frame the index already holds and <c>null</c> for ids not indexed yet. It never waits for the scan.
/// </para>
/// </remarks>
public sealed class PcapngSource : IRandomAccessFrameSource, IErrorTolerantFrameSource
{
    #region Limits

    /// <summary>
    /// The largest PCAPNG or PCAP file that is read into memory as one array (key <c>pcapng.maxPreloadSize</c>, default
    /// 256 MiB, range 0 to
    /// <see cref="Array.MaxLength"/> bytes); larger files are memory-mapped. Limit record:
    /// <see cref="PreloadDecision.DeclareLimit"/>.
    /// </summary>
    public static LimitDefinition MaxPreloadSizeLimit { get; } = PreloadDecision.DeclareLimit("pcapng", "PCAPNG or PCAP", "are memory-mapped");

    /// <summary>
    /// The largest PCAPNG block that is read (key <c>pcapng.maxBlockSize</c>), by the file and the stream reader.
    /// </summary>
    /// <remarks>
    /// Limit record: 134,348,832 bytes (128 MiB of packet data plus 128 KiB of headers and options), range 4 KiB to
    /// 2,147,483,644 bytes, <c>off</c> allowed · threat: a block declares its own length before its body, so a forged
    /// length
    /// makes the stream reader buffer and the mapped file reader copy up to 4 GiB for one block · INPUT, configurable
    /// by every
    /// front end (settings file, <c>ni settings set</c>, <c>--set</c>) and by library callers through
    /// <see cref="PcapngSourceOptions.MaxBlockSize"/> · secure by default: more than 500 times the 262,144-byte packets
    /// of a
    /// capture with large receive offload, the largest ordinary packet, so every file that opened before still opens ·
    /// read
    /// for each block. A hit skips the
    /// block with the hit sentence (its packet is lost; an interface block keeps its position as a broken interface; a
    /// section
    /// header keeps its byte order and loses only its options); Strict stops there; nothing throws. <c>off</c> leaves
    /// the
    /// bound of the format, 2,147,483,644 bytes (the largest multiple of 4 an <see cref="int"/> holds), and a stream
    /// block can
    /// then take a buffer of that size.
    /// </remarks>
    public static LimitDefinition MaxBlockSizeLimit { get; } = new(
        "pcapng.maxBlockSize",
        LimitUnits.Bytes,
        defaultValue: PcapConstants.DefaultMaxBlockSize,
        minimum: 4L << 10,
        maximum: PcapConstants.MaxBlockSizeCeiling,
        new LimitTexts(
            Title: "Largest PCAPNG block",
            Description: "The largest PCAPNG block that is read; a larger block is skipped and reported, and a packet in it is "
                + "lost.",
            Reason: "A block declares its own length before its content, and a forged length would make the reader hold or "
                + "copy up to 4 GiB for one block.",
            Benefit: "A forged or broken block is reported instead of filling the memory, while packets of up to 128 MiB still "
                + "pass.",
            SmallerValues: "Large packets are skipped: 64 KiB skips the 256 KiB packets of a capture with large receive offload.",
            LargerValues: "More memory per block: 1 GiB lets one block of a stream take a 1 GiB buffer.",
            OffEffect: "Only the format bounds a block, at 2147483644 bytes (about 2 GiB), and one block of a stream can take "
                + "a buffer of that size."));

    /// <summary>
    /// The largest packet record of a legacy PCAP file that is read (key <c>pcap.maxRecordSize</c>), by the file and
    /// the stream
    /// reader.
    /// </summary>
    /// <remarks>
    /// Limit record: 134,348,832 bytes, range 4 KiB to <see cref="Array.MaxLength"/> bytes, <c>off</c> allowed ·
    /// threat: the
    /// 16-byte record header declares <c>incl_len</c> before the packet, so a forged value makes the stream reader
    /// allocate and
    /// the mapped file reader copy up to 4 GiB for one packet · INPUT, configurable by every front end and through
    /// <see cref="PcapngSourceOptions.MaxRecordSize"/> · secure by default: the same value as
    /// <see cref="MaxBlockSizeLimit"/>, more than 500 times the largest ordinary packet · own key because a user who
    /// opens a
    /// <c>.pcap</c> file must not have to change a PCAPNG setting · read at each use. A hit skips the record
    /// with the hit sentence when its end lies inside the file (the stream steps over its bytes without keeping them);
    /// Strict stops there. <c>off</c> leaves the array bound, about 2 GiB per record.
    /// </remarks>
    public static LimitDefinition MaxRecordSizeLimit { get; } = new(
        "pcap.maxRecordSize",
        LimitUnits.Bytes,
        defaultValue: PcapConstants.DefaultMaxBlockSize,
        minimum: 4L << 10,
        maximum: Array.MaxLength,
        new LimitTexts(
            Title: "Largest PCAP record",
            Description: "The largest packet record of a legacy PCAP file that is read; a larger record is skipped and reported.",
            Reason: "A record header declares the size of its packet before the packet, and a forged size would make the "
                + "reader hold or copy up to 4 GiB for one packet.",
            Benefit: "A forged or broken record is reported instead of filling the memory, while packets of up to 128 MiB "
                + "still pass.",
            SmallerValues: "Large packets are skipped: 64 KiB skips the 256 KiB packets of a capture with large receive offload.",
            LargerValues: "More memory per packet: 1 GiB lets one record of a stream take a 1 GiB array.",
            OffEffect: "Only the array size bounds a record, about 2 GiB, and one record of a stream can take an array of that "
                + "size."));

    /// <summary>
    /// The largest packet record of a legacy PCAP file whose global header declares no snap length (key
    /// <c>pcap.maxRecordSizeWithoutSnapLength</c>).
    /// </summary>
    /// <remarks>
    /// Limit record: 262,144 bytes, range 65,535 bytes to <see cref="Array.MaxLength"/>, <c>off</c> allowed · threat: a
    /// file
    /// that declares a snaplen of 0 gives the reader no bound of its own, so a damaged record header is read as a
    /// packet of up
    /// to <see cref="MaxRecordSizeLimit"/> and the bytes after it are misread · INPUT, configurable by every front end
    /// and
    /// through <see cref="PcapngSourceOptions.MaxRecordSizeWithoutSnapLength"/> · secure by default: 4 × 65,535 + 4,
    /// the
    /// snap length of current capture tools; a file that declares its snaplen is bounded by that declaration instead ·
    /// read
    /// at each use. The bound in effect is the smaller of this value and <see cref="MaxRecordSizeLimit"/>; a
    /// hit skips the record like a hit of that limit. <c>off</c> leaves only <see cref="MaxRecordSizeLimit"/>.
    /// </remarks>
    public static LimitDefinition MaxRecordSizeWithoutSnapLengthLimit { get; } = new(
        "pcap.maxRecordSizeWithoutSnapLength",
        LimitUnits.Bytes,
        defaultValue: PcapConstants.DefaultSnapLength,
        minimum: ushort.MaxValue,
        maximum: Array.MaxLength,
        new LimitTexts(
            Title: "Largest PCAP record without a snap length",
            Description: "The largest packet record of a legacy PCAP file whose header declares no snap length; a larger "
                + "record is skipped and reported. The record limit applies as well.",
            Reason: "A file without a snap length gives no bound of its own for its packets, so a damaged record header would "
                + "be read as a huge packet.",
            Benefit: "Packets of up to 256 KiB pass, while a damaged record header in such a file is caught before it is read "
                + "as a packet.",
            SmallerValues: "Large packets are skipped: 65535 skips every packet above 64 KiB in a file without a snap length.",
            LargerValues: "Damaged headers are caught later: 16 MiB reads a broken header that claims 10 MiB as one packet.",
            OffEffect: "Only the record limit pcap.maxRecordSize bounds the records of a file without a snap length."));

    /// <summary>
    /// How many interface description blocks one PCAPNG file or stream may declare (key <c>pcapng.maxInterfaces</c>).
    /// </summary>
    /// <remarks>
    /// Limit record: 1,048,576, range 1 to 536,870,908 (<see cref="CoreLimits.MaxInterfaces"/> maximum), <c>off</c>
    /// allowed · threat: every interface
    /// block, a broken 12-byte one included, makes the reader keep an interface entry and two table slots for the life
    /// of the
    /// source, and a full scan builds all of them when the file opens, before the registry limit
    /// <c>frames.maxInterfaces</c>
    /// can count them (broken blocks never reach the registry) · INPUT, configurable by every front end and through
    /// <see cref="PcapngSourceOptions.MaxInterfaces"/> · secure by default: the default of <c>frames.maxInterfaces</c>,
    /// 10,000 times a capture with 100 interfaces · counts every interface block of every section, broken ones included
    /// ·
    /// read at each use. A hit ends the read at that block with the hit sentence (skipping the block would
    /// move every later interface to the wrong position); the frames before it stay readable. <c>off</c> leaves the
    /// bound of
    /// the format, 65,536 interfaces in each of up to 65,535 sections.
    /// </remarks>
    public static LimitDefinition MaxInterfacesLimit { get; } = new(
        "pcapng.maxInterfaces",
        LimitUnits.Count,
        defaultValue: 1_048_576,
        minimum: 1,
        maximum: CoreLimits.MaxInterfaces.Maximum,
        new LimitTexts(
            Title: "Most PCAPNG interfaces",
            Description: "How many interface description blocks one PCAPNG file may declare over all its sections, broken ones "
                + "included; reading stops at the first block above it.",
            Reason: "Every interface block, even a broken one of 12 bytes, makes the reader keep an interface entry for as "
                + "long as the file is open.",
            Benefit: "A file of forged interface blocks is stopped with a report, while captures with thousands of interfaces "
                + "are read completely.",
            SmallerValues: "Captures with many interfaces stop early: 100 stops reading a capture of 500 interfaces at its "
                + "101st interface block.",
            LargerValues: "More memory for hostile files: 100000000 lets a 1.2 GB file of empty interface blocks keep 100 "
                + "million entries.",
            OffEffect: "Every interface block is kept, up to 65536 in each of up to 65535 sections, and a hostile file can "
                + "fill the memory."));

    /// <summary>
    /// How many problems the scan of one PCAPNG or PCAP file reports one by one (key <c>pcapng.maxReportedSkips</c>).
    /// </summary>
    /// <remarks>
    /// Limit record: 100,000, range 1 to <see cref="int.MaxValue"/>, <c>off</c> allowed · threat: a full scan keeps
    /// every
    /// problem it finds until the frames in front of it are read, and a lazy scan raises one event each, so a file of
    /// 12-byte
    /// broken packet blocks keeps about five times its size in reports or floods the event handlers · RETENTION,
    /// configurable by every front end and through <see cref="PcapngSourceOptions.MaxReportedSkips"/> · secure by
    /// default: a
    /// healthy file has none, a damaged one a few hundred; 100,000 keeps about 10 MB · the same rule in lazy and full
    /// scans
    /// (both raise the same events) · read at each use. The problem that crosses the limit is reported as one
    /// summary event with the hit sentence; later problems are only counted (<see cref="SkippedFrameCount"/>,
    /// <see cref="ErrorCount"/>); a problem that ends the scan is always reported. The stream reader keeps no reports
    /// and
    /// does not use it. <c>off</c> reports every problem one by one.
    /// <para>Sync: <c>BlfSource.MaxReportedSkipsLimit</c> (the same rule and default for BLF).</para>
    /// </remarks>
    public static LimitDefinition MaxReportedSkipsLimit { get; } = new(
        "pcapng.maxReportedSkips",
        LimitUnits.Count,
        defaultValue: 100_000,
        minimum: 1,
        maximum: int.MaxValue,
        new LimitTexts(
            Title: "Most reported PCAPNG and PCAP scan problems",
            Description: "How many problems the scan of one PCAPNG or PCAP file reports one by one; later problems are only "
                + "counted.",
            Reason: "A full scan keeps each problem it finds until the frames in front of it are read, so a broken file with "
                + "millions of problems would keep millions of reports.",
            Benefit: "A badly broken file still opens with bounded memory and still tells how many problems it had.",
            SmallerValues: "Fewer single reports: 100 reports the first 100 problems one by one and then one summary.",
            LargerValues: "More memory for broken files: 10000000 can keep about 1 GB of pending reports.",
            OffEffect: "Every problem is kept until it is reported, and a file made of broken blocks can fill the memory."));

    #endregion

    #region Constants

    /// <summary>Ids per gate section of <see cref="FramesById"/>: bounds the wait of a concurrent
    /// <see cref="Dispose"/>.</summary>
    private const int _BatchChunk = 64;

    /// <summary>
    /// Blocks <see cref="FramesById"/> requests from memory ahead of the one it parses, so the cache misses of the next
    /// blocks overlap the parse of the current one. At most 8 × <see cref="CachePrefetch.MaxBytes"/> = 32 KiB are in
    /// flight. Constant (tuning value, not configurable).
    /// </summary>
    private const int _BatchPrefetchDistance = 8;

    #endregion

    #region Fields

    /// <summary>User-friendly display name.</summary>
    /// <inheritdoc />
    public string UiName { get; }

    /// <summary>Optional description.</summary>
    private readonly string? _Description;

    /// <summary>Data backend (in-memory or mmap).</summary>
    private readonly DataBackend _Backend;

    /// <summary>
    /// Keeps the capture file open with <see cref="FileShare.Read"/> for the source's lifetime (writers denied on
    /// Windows, changes detected on Linux/macOS). Null for in-memory data (<see cref="FromData"/>).
    /// </summary>
    private readonly CaptureFileGuard? _Guard;

    /// <summary>
    /// Frame index built during scanning: the start offset of every accepted block. In lazy mode this is the scanner's
    /// index, so entries the scanner appends are visible to <see cref="FrameById"/> as soon as the index publishes its
    /// count.
    /// </summary>
    private readonly FrameIndex _Index;

    /// <summary>
    /// Format-specific metadata. Sections and their interfaces are single-writer / multi-reader stores, so
    /// <see cref="FrameById"/> resolves the section of a block from any thread; the scan cursor lives in the scanner.
    /// </summary>
    private readonly ScannerFormat _Format;

    /// <summary><see cref="_Format"/> as PCAPNG state, or null for legacy PCAP (typed once for the re-read
    /// path).</summary>
    private readonly PcapNgFormat? _PcapNgFormat;

    /// <summary><see cref="_Format"/> as legacy PCAP state, or null for PCAPNG.</summary>
    private readonly LegacyPcapFormat? _LegacyFormat;

    /// <summary>
    /// Scanner for lazy mode; null after a full scan, once the lazy scan completed, and after <see cref="Dispose"/>.
    /// Volatile because <see cref="EstimatedFrameCount"/> (any thread) and <see cref="Dispose"/> read or write it while
    /// the <see cref="NextFrame"/> thread owns the scanner; <see cref="NextFrame"/> reads it once into a local.
    /// </summary>
    private volatile IncrementalScanner? _Scanner;

    /// <summary>
    /// True once the whole file is indexed: from the start after a full scan, and when a lazy scan reaches the end. Set
    /// before <see cref="_Scanner"/> is cleared and never reset, so <see cref="EstimatedFrameCount"/> does not change
    /// when
    /// <see cref="Dispose"/> drops the scanner of a scan that was still running.
    /// </summary>
    private volatile bool _ScanComplete;

    /// <summary>
    /// Registered interfaces, keyed by section and interface index. The sequential path resolves interfaces here;
    /// <see cref="FrameById"/> prefers the entry carried by the re-read <see cref="InterfaceInfo"/> and uses this table
    /// only when that entry is not published yet (and for legacy PCAP).
    /// </summary>
    private readonly PcapInterfaceTable _Interfaces = new();

    /// <summary>Sequential frame counter for NextFrame(). Touched by the <see cref="NextFrame"/> thread only.</summary>
    private int _CurrentFrame;

    /// <summary>Source ID assigned during Start().</summary>
    private FrameSourceId _SourceId;

    /// <summary>Registry reference for lazy interface registration.</summary>
    private volatile FrameInterfaceRegistry? _Registry;

    /// <summary><see cref="PcapngSourceOptions.FrameSlabSize"/> of the options this source was opened with.</summary>
    private readonly int _FrameSlabSize;

    /// <summary>Frame slab allocator of the sequential path; null when slabs are off. NextFrame thread only.</summary>
    private FrameSlabAllocator? _Slabs;

    /// <summary>Whether the source has been started.</summary>
    private volatile bool _Started;

    /// <summary>Atomic dispose latch (0 = live, 1 = disposed).</summary>
    private volatile int _Disposed;

    /// <summary>
    /// Protects the mapped view against <see cref="Dispose"/> during <see cref="FrameById"/>: readers mark only their
    /// own
    /// thread, and <see cref="Dispose"/> waits for them before it unmaps. Null for in-memory data, which stays valid
    /// after
    /// dispose. <see cref="NextFrame"/> keeps the view lease of the backend instead, so a dispose from inside it (an
    /// error
    /// handler) never waits for its own thread.
    /// </summary>
    private readonly ReaderGate? _Gate;

    #endregion

    #region Error Tolerance Fields

    /// <summary>
    /// Frames the sequential path produced. Written by the <see cref="NextFrame"/> thread only; volatile so statistics
    /// readers on any thread see it. Random-access reads are not counted.
    /// </summary>
    private volatile int _ReadFrameCount;

    /// <summary>Skipped frames; saturates at <see cref="int.MaxValue"/> instead of wrapping (statistics may be read on
    /// any thread).</summary>
    private readonly SaturatingVolatileCounter _SkippedFrameCount = new();

    /// <summary>Reported errors (skips and file changes); saturates at <see cref="int.MaxValue"/> instead of
    /// wrapping.</summary>
    private readonly SaturatingVolatileCounter _ErrorCount = new();

    /// <summary>
    /// Malformed packet skips collected during a full open-time scan, in file order. Each skip carries the index of
    /// the frame that follows it, so <see cref="_NextFrameFromIndex"/> replays it exactly where the lazy scan would
    /// have raised it.
    /// </summary>
    private List<FrameReadErrorEventArgs>? _PendingScanSkips;

    /// <summary>Index of the next pending open-time skip to replay (full-scan mode only).</summary>
    private int _PendingScanSkipCursor;

    /// <summary>
    /// Problems a full open-time scan only counted (the packets of an interface whose clock was reported once, and
    /// every
    /// problem beyond <see cref="PcapngSourceOptions.MaxReportedSkips"/>). Added to the counters once, after the last
    /// frame
    /// (<see cref="_CountUnreportedScanSkips"/>), so the statistics of a full scan end where a lazy scan ends.
    /// NextFrame
    /// thread only; 0 in lazy mode, where each one is counted when it is found (<see cref="_CountUnreportedSkip"/>).
    /// </summary>
    private int _UnreportedScanSkips;

    /// <summary>The limit values this source was opened with, kept for its life (the re-read uses the scan's
    /// values).</summary>
    private readonly PcapngReadLimits _Limits;

    /// <summary>
    /// The sentence of the interface registry when it refused an interface (its limit <c>frames.maxInterfaces</c> was
    /// reached); added to the report of every frame of such an interface, so the cause is named. Null while every
    /// interface
    /// registered. Written by the thread of <see cref="Start"/> or <see cref="NextFrame"/>; volatile for a reference
    /// publish.
    /// </summary>
    private volatile string? _RegistryProblem;

    /// <summary>Set in strict mode after a skip, or after a file change, so later <see cref="NextFrame"/> calls return
    /// null.</summary>
    private volatile bool _Aborted;

    #endregion

    #region Constructors

    /// <summary>
    /// Private constructor — use <see cref="Open"/> or <see cref="FromData"/> factory methods.
    /// </summary>
    private PcapngSource(
        string uiName,
        string? description,
        DataBackend backend,
        CaptureFileGuard? guard,
        IncrementalScanner scanner,
        bool lazy,
        PcapngSourceOptions options,
        PcapngReadLimits limits,
        List<FrameReadErrorEventArgs>? pendingScanSkips,
        int unreportedScanSkips)
    {
        UiName = uiName;
        _Limits = limits;
        _UnreportedScanSkips = unreportedScanSkips;
        _Description = description;
        _Backend = backend;

        // Only a mapped view can disappear under a reader; preloaded bytes are a managed array that stays valid after
        // Dispose, so in-memory sources skip the gate (and its per-read cost) entirely.
        _Gate = backend.IsInMemory
            ? null
            : new ReaderGate();
        _Guard = guard;

        // The source takes over the scanner's index and format state: in lazy mode the scanner keeps appending to them
        // (single writer) while FrameById reads them from other threads.
        _Index = scanner.Index;
        _Format = scanner.Format;
        _PcapNgFormat = scanner.Format as PcapNgFormat;
        _LegacyFormat = scanner.Format as LegacyPcapFormat;
        _Scanner = lazy ? scanner : null;
        _ScanComplete = !lazy;
        _FrameSlabSize = options.FrameSlabSize;
        _PendingScanSkips = pendingScanSkips;

        // Construction-time tolerance from the options. The property stays settable so a caller may still flip the
        // mode while reading (IErrorTolerantFrameSource contract).
        ErrorTolerance = options.ErrorTolerance;

        // Lazy mode scans while the source runs, so skips and IDBs must reach the source as they are found. A full scan
        // already finished: its skips were collected in pendingScanSkips and are replayed at their original positions
        // (_ReplayPendingSkipsBefore), and all interfaces are registered in Start.
        if (lazy)
        {
            scanner.OnSkip = _HandleSkip;
            scanner.OnInterfaceAdded = _OnInterfaceAdded;
            scanner.OnUnreportedSkip = _CountUnreportedSkip;
        }
    }

    #endregion

    #region Factory methods

    /// <summary>
    /// Opens a capture file from disk.
    /// </summary>
    /// <param name="path">Path to the PCAPNG or legacy PCAP file.</param>
    /// <param name="options">Reader options, or null for defaults. <see cref="PcapngSourceOptions.ErrorTolerance"/>
    /// becomes the initial <see cref="ErrorTolerance"/>.</param>
    /// <returns>A configured PcapngSource ready for <see cref="IFrameSource.Start"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="PcapException">The file format is unrecognized or corrupt.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="IOException">
    /// The file could not be read, another process holds it open for writing (Windows), or it changed during a full
    /// scan (Linux/macOS).
    /// </exception>
    /// <remarks>
    /// The source keeps the file open with <see cref="FileShare.Read"/> until it is disposed: on Windows no other
    /// process can write to it meanwhile; on Linux and macOS a change is detected and reported as
    /// <see cref="FrameReadErrorKind.SourceFileChanged"/>. A preloaded file is served from its copy, so no change is
    /// detected after <c>Open</c> returns.
    /// </remarks>
    public static PcapngSource Open(string path, PcapngSourceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        options ??= new();

        string uiName = options.UiName ?? Path.GetFileName(path);
        string? description = null;

        // A clear message with the path for the common mistake; a file that disappears after this check still surfaces
        // as FileNotFoundException from the guard below.
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Capture file not found.", path);
        }

        // The guard denies writers (Windows) and detects changes (Linux/macOS) for the whole lifetime of the source.
        // It is opened before the backend so that the bytes read or mapped next are the bytes it protects.
        CaptureFileGuard guard = CaptureFileGuard.Open(path);
        DataBackend? backend = null;
        try
        {
            // Decide backend: in-memory (bounded by the budget and Array.MaxLength) or one read-only mapping.
            // The preloaded copy is read through the guard's own handle; the mapping opens the path again, which the
            // guard's share mode (FileShare.Read) allows because both only read.
            backend = PreloadDecision.ShouldPreload(guard.Length, options.MaxPreloadSize)
                ? DataBackend.FromMemory(guard.ReadAll())
                : DataBackend.FromMmap(guard);

            PcapngSource source = options.ScanMode == ScanMode.Full
                ? _OpenFullScan(uiName, description, backend, guard, options)
                : _OpenLazy(uiName, description, backend, guard, options);

            // A preloaded copy is never read from the file again. Verify it was unchanged during preload/open (matching
            // full scan) before stopping the monitor so a torn preload cannot go unnoticed in lazy mode.
            if (backend.IsInMemory)
            {
                if (!guard.IsUnchanged())
                {
                    throw new IOException("Capture file changed while it was being read.");
                }

                guard.StopMonitoring();
            }

            return source;
        }
        catch
        {
            // The source never took ownership: release the mapping and the guard before the error propagates.
            backend?.Dispose();
            guard.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Creates a PcapngSource from in-memory data (e.g. for testing or WASM).
    /// Always performs a full scan.
    /// </summary>
    /// <param name="data">Raw capture file bytes.</param>
    /// <param name="uiName">Display name for this source.</param>
    /// <param name="options">Reader options, or null for defaults. <see cref="PcapngSourceOptions.ScanMode"/> is
    /// ignored — in-memory data is always fully scanned; <see cref="PcapngSourceOptions.ErrorTolerance"/> behaves as in
    /// <see cref="Open"/>; the display name is <paramref name="uiName"/>.</param>
    /// <returns>A configured PcapngSource ready for <see cref="IFrameSource.Start"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> or <paramref name="uiName"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="PcapException">The data format is unrecognized or corrupt.</exception>
    /// <remarks>
    /// The source aliases <paramref name="data"/> (zero-copy frames): the caller must not modify the array while the
    /// source or any frame read from it is in use. There is no file, so no change detection runs.
    /// </remarks>
    public static PcapngSource FromData(byte[] data, string uiName = "In-Memory Capture", PcapngSourceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(uiName);
        options ??= new();

        // byte[] in .NET is always bounded by int.MaxValue, so no size check is needed here.
        DataBackend backend = DataBackend.FromMemory(data);
        return _OpenFullScan(uiName, null, backend, guard: null, options);
    }

    /// <summary>Full scan: scans entire file upfront.</summary>
    /// <exception cref="IOException">The guarded file changed while it was being scanned.</exception>
    private static PcapngSource _OpenFullScan(
        string uiName,
        string? description,
        DataBackend backend,
        CaptureFileGuard? guard,
        PcapngSourceOptions options)
    {
        PcapngReadLimits limits = new(options);
        IncrementalScanner scanner = new(backend, backend.FileSize, limits);

        // Nobody can subscribe to FrameSkipped before Open returns, so skips are collected here and replayed at their
        // original positions during NextFrame (_ReplayPendingSkipsBefore); the sequence then matches a lazy scan. The
        // list
        // is bounded by pcapng.maxReportedSkips (the scanner turns the rest into one summary and plain counts).
        List<FrameReadErrorEventArgs> skips = [];
        int unreported = 0;
        scanner.OnSkip = skips.Add;
        scanner.OnUnreportedSkip = () => unreported = unreported == int.MaxValue
            ? int.MaxValue
            : unreported + 1;

        // Packet skips return false without exhausting; keep scanning until EOF. Only the index is built here: the
        // scanned frame views are discarded because frames are re-read from their block on demand.
        while (true)
        {
            if (scanner.NextFrame(out _))
            {
                continue;
            }

            if (scanner.IsExhausted)
            {
                break;
            }
        }

        // An index built from bytes that changed meanwhile could point at the wrong blocks: refuse it.
        if (guard is not null && !guard.IsUnchanged())
        {
            throw new IOException("Capture file changed while it was being scanned.");
        }

        return new PcapngSource(uiName, description, backend, guard, scanner, lazy: false, options, limits,
            skips.Count == 0 ? null : skips, unreported);
    }

    /// <summary>Lazy scan: only parses the first header, scans frames on demand.</summary>
    private static PcapngSource _OpenLazy(
        string uiName,
        string? description,
        DataBackend backend,
        CaptureFileGuard? guard,
        PcapngSourceOptions options)
    {
        PcapngReadLimits limits = new(options);
        IncrementalScanner scanner = new(backend, backend.FileSize, limits);
        return new PcapngSource(uiName, description, backend, guard, scanner, lazy: true, options, limits,
            pendingScanSkips: null,
            unreportedScanSkips: 0);
    }

    #endregion

    #region IFrameSource implementation

    /// <summary>The file guard (lock and change detection) of a file-backed source; <see langword="null"/> in memory.
    /// Tests, diagnostics.</summary>
    internal CaptureFileGuard? FileGuard => _Guard;

    /// <inheritdoc />
    public string? Description => _Description;

    /// <inheritdoc />
    public int? EstimatedFrameCount
    {
        get
        {
            // The flag, not the scanner: Dispose clears the scanner of a half-scanned lazy source, and the count of the
            // index so
            // far would then be reported as if it were the total. A half-scanned source stays "unknown" after Dispose.
            if (_ScanComplete)
            {
                return _Index.Count;
            }

            return null;
        }
    }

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
        _CurrentFrame = 0;
        _Slabs = FrameSlabAllocator.CreateOrNull(_FrameSlabSize);

        // Register every interface known so far before publishing _Registry so a concurrent FrameById never observes
        // a published registry with an empty interface table.
        _RegisterKnownInterfaces(registry);
        _Registry = registry;
        _Started = true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// This method is <b>not</b> thread-safe. It must be called from a single thread only.
    /// For thread-safe random access, use <see cref="FrameById"/> instead.
    /// A <see cref="Dispose"/> on another thread is safe: a call already reading finishes its frame on the still-mapped
    /// view; a call that starts after disposal began returns <c>null</c> or throws
    /// <see cref="ObjectDisposedException"/>.
    /// A <see cref="FrameSkipped"/> handler runs on this thread inside the call and may dispose the source.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The source was disposed before the call started.</exception>
    /// <exception cref="InvalidOperationException"><see cref="Start"/> has not been called.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Frame? NextFrame(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);

        if (!_Started)
        {
            throw new InvalidOperationException(Invariant($"{UiName} has not been started."));
        }

        if (_Aborted)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        // The mapped backend is scanned and copied through the view pointer without a per-copy reference. One lease
        // per call keeps the view mapped while this call reads, also when Dispose runs concurrently (a session shutdown
        // with a timeout disposes sources whose read loop may still be inside NextFrame). Disposed before the lease:
        // nothing more is read. A lease rather than a ReaderGate section: FrameSkipped handlers run inside this call
        // and
        // may dispose the source, and Dispose waits for gate sections but only defers the unmap for a lease.
        if (!_Backend.TryAcquireScanLease())
        {
            return null;
        }

        try
        {
            // Read _Scanner once: Dispose() nulls the field from another thread, and the scan step must use the
            // snapshot.
            IncrementalScanner? scanner = _Scanner;
            if (scanner is not null)
            {
                return _NextFrameFromScanner(scanner, cancellationToken);
            }

            return _NextFrameFromIndex(cancellationToken);
        }
        finally
        {
            _Backend.ReleaseScanLease();
        }
    }

    #endregion

    #region IRandomAccessFrameSource implementation

    /// <inheritdoc />
    /// <remarks>
    /// Thread-safe, also while a lazy scan runs on the <see cref="NextFrame"/> thread: the frame index, the sections,
    /// and the interface table are single-writer / multi-reader stores, and every section and interface is published
    /// before the index covers its first frame. The index holds only the start offset of each accepted block; this
    /// method re-reads that block with the scanner's own parser, so the frame equals the one the first sequential read
    /// returned. Returns <c>null</c> for ids not indexed yet, before <see cref="Start"/>, after a concurrent
    /// <see cref="Dispose"/>, when the bytes at the indexed block no longer form that packet, and after the capture
    /// file
    /// changed (Linux/macOS). Allocates one array per call on the mapped backend. A concurrent <see cref="Dispose"/>
    /// waits until this call left the mapped view.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The source was disposed before the call started reading.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Frame? FrameById(FrameId id, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);
        cancellationToken.ThrowIfCancellationRequested();

        // The offset lookup only touches the managed index (lock-free, safe during a lazy scan), so it needs no gate;
        // an id the scan has not indexed yet (or a negative id) is a normal null, not an error.
        int frameId = id.Value;
        if (!_Index.TryGetBlockSpan(frameId, out long blockOffset, out long nextBlockOffset))
        {
            return null;
        }

        // Snapshot _Registry so a concurrent Dispose() nulling the field cannot
        // produce a NullReferenceException between the disposed check and Frame.Create.
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null)
        {
            return null;
        }

        // The view gate keeps the mapping alive while the block is parsed in place (Dispose waits for it); a reader
        // writes only its own thread's slot. Disposal started: no frame.
        if (!_TryEnterView(out ReaderGateToken token))
        {
            return null;
        }

        IndexedPacket packet;
        ReadOnlyMemory<byte> data;
        try
        {
            // Hint: request the whole block (header, packet bytes, trailing length) at once instead of line after line;
            // the next block's start bounds it, the file end bounds the newest frame. It never changes what is read.
            _Backend.PrefetchBlock(blockOffset, _PrefetchBound(blockOffset, nextBlockOffset));
            if (!_TryReadIndexedPacketData(blockOffset, out packet, out data))
            {
                return null;
            }
        }
        finally
        {
            _ExitView(in token);
        }

        // Outside the gate on purpose: data is already an owned copy (mapped) or a slice of the preloaded array, so the
        // view is no longer touched and a concurrent Dispose does not wait for frame creation.
        return _CreateIndexedFrame(frameId, in packet, data, registry);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Thread-safe like <see cref="FrameById"/>, also during a lazy scan. Reads the range forward in chunks of 64 ids:
    /// first the block offsets of the chunk (ascending ids decode each index group once, and the next id's offset
    /// bounds
    /// a block), then, inside one view-gate section, every block while the blocks 8 ids ahead are already requested
    /// from
    /// memory. A concurrent <see cref="Dispose"/> waits for at most one chunk; later chunks throw
    /// <see cref="ObjectDisposedException"/>. Allocates one array per frame on the mapped backend.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The source was disposed before a chunk started reading.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled between two
    /// chunks.</exception>
    public int FramesById(FrameId first, Span<Frame?> frames, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (frames.IsEmpty)
        {
            return 0;
        }

        // Per-chunk scratch (block start and prefetch bound of each id) lives on the stack, 2 x 512 B, reused by every
        // chunk: the batch API adds no heap allocation beyond the frames themselves.
        Span<long> starts = stackalloc long[_BatchChunk];
        Span<long> bounds = stackalloc long[_BatchChunk];
        int found = 0;
        for (int chunkStart = 0; chunkStart < frames.Length; chunkStart += _BatchChunk)
        {
            ObjectDisposedException.ThrowIf(_Disposed != 0, this);
            cancellationToken.ThrowIfCancellationRequested();

            // The id sum is formed in long: a range that runs past the valid ids reads null entries, it does not wrap.
            int length = Math.Min(_BatchChunk, frames.Length - chunkStart);
            found += _ReadChunk((long)first.Value + chunkStart, frames.Slice(chunkStart, length), starts, bounds);
        }

        return found;
    }

    #endregion

    #region IDisposable

    /// <inheritdoc />
    /// <remarks>
    /// Idempotent. Waits for <see cref="FrameById"/> calls running on other threads, then releases the scanner, the
    /// registry reference, the backend, and then the file lock (other processes may write the file again). A failure to
    /// release the memory mapping is an OS error, not a frame error: it propagates as
    /// <see cref="AggregateException"/> after the source's own state is released (the same rule as
    /// <see cref="Blf.BlfSource"/> and <see cref="Asc.AscSource"/>).
    /// </remarks>
    /// <exception cref="AggregateException">Releasing the memory mapping failed.</exception>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) != 0)
        {
            return;
        }

        // _Scanner is read by NextFrame and EstimatedFrameCount (any thread); _Scanner is volatile, so the null write
        // is published with release semantics (SOURCE_GUIDE §13.2). A NextFrame already running keeps the scanner it
        // read.
        _Scanner = null;
        // Clear the registry reference so the session can be GC'd after Dispose().
        _Registry = null;
        // _Slabs stays: it belongs to the NextFrame thread, which may still be finishing a frame; it dies with the
        // source.
        // GC.SuppressFinalize is called before the backend disposal so it executes
        // even if _Backend.Dispose() throws, preserving finalizer suppression. (This class declares no finalizer
        // itself; the call is the standard dispose pattern and keeps a future finalizer from running twice.)
        GC.SuppressFinalize(this);
        try
        {
            // Random reads on other threads finish their frame first (at most one frame each); then nothing reads the
            // view through the gate any more. NextFrame keeps its own lease, so a dispose from its error handler unmaps
            // when that call ends (SafeHandle reference count).
            _Gate?.Close();
            _Backend.Dispose();
        }
        finally
        {
            // The file stays locked until the mapping is gone; then writers may open it again.
            _Guard?.Dispose();
        }
    }

    #endregion

    #region Private helpers

    /// <summary>
    /// Reads ids <paramref name="firstId"/> … <paramref name="firstId"/> + <paramref name="frames"/>.Length − 1 (at
    /// most
    /// <see cref="_BatchChunk"/>; see <see cref="FramesById"/>).
    /// </summary>
    private int _ReadChunk(long firstId, Span<Frame?> frames, Span<long> starts, Span<long> bounds)
    {
        // Offsets first, outside the gate: an id that is not indexed (or outside the id range) gets −1 and a null
        // entry.
        int length = frames.Length;
        for (int i = 0; i < length; i++)
        {
            long id = firstId + i;
            if (id >= 0 && id <= int.MaxValue && _Index.TryGetBlockSpan((int)id, out long start, out long next))
            {
                starts[i] = start;
                bounds[i] = _PrefetchBound(start, next);
            }
            else
            {
                starts[i] = -1;
            }
        }

        // Not started, disposed, or the gate closed: no entry can be read, so every slot is null (not left unwritten).
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null || !_TryEnterView(out ReaderGateToken token))
        {
            frames.Clear();
            return 0;
        }

        // One gate section for the whole chunk (not per frame): a section costs a full fence on entry, so 64 ids share
        // it,
        // while the chunk size keeps the wait of a concurrent Dispose short.
        int found = 0;
        try
        {
            // Software pipeline: blocks i + 1 … i + 8 are on their way while block i is parsed and copied. The
            // first loop primes the window (a prefetch is only a hint: it never changes what is read), the second
            // loop requests block i + 8 and then reads block i. Naive alternative: parse each block after its first
            // cache miss, which serialises one memory latency per block.
            int ahead = Math.Min(_BatchPrefetchDistance, length);
            for (int i = 0; i < ahead; i++)
            {
                _PrefetchEntry(starts[i], bounds[i]);
            }

            for (int i = 0; i < length; i++)
            {
                if (i + _BatchPrefetchDistance < length)
                {
                    _PrefetchEntry(starts[i + _BatchPrefetchDistance], bounds[i + _BatchPrefetchDistance]);
                }

                // An indexed id lies in 0 … int.MaxValue (checked above), so the cast is exact.
                Frame? frame = starts[i] >= 0 && _TryReadIndexedPacketData(starts[i], out IndexedPacket packet,
                    out ReadOnlyMemory<byte> data)
                    ? _CreateIndexedFrame((int)(firstId + i), in packet, data, registry)
                    : null;
                frames[i] = frame;
                if (frame is not null)
                {
                    found++;
                }
            }
        }
        finally
        {
            _ExitView(in token);
        }

        return found;
    }

    /// <summary>Prefetches one chunk entry; −1 marks an id that is not indexed.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _PrefetchEntry(long start, long bound)
    {
        if (start >= 0)
        {
            _Backend.PrefetchBlock(start, bound);
        }
    }

    /// <summary>The prefetch bound of a block: the next block's start, or the file end when it is unknown.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long _PrefetchBound(long blockOffset, long nextBlockOffset) =>
        nextBlockOffset > blockOffset
            ? nextBlockOffset
            : long.MaxValue;

    /// <summary>
    /// Re-reads the indexed block with the scanner's parser and copies (mapped) or slices (in-memory) the packet bytes.
    /// Caller is inside the view gate (or the data is in memory). False when the bytes no longer form that packet.
    /// </summary>
    private bool _TryReadIndexedPacketData(long blockOffset, out IndexedPacket packet, out ReadOnlyMemory<byte> data)
    {
        // Same parser as the scan; acceptance is not re-decided, only the fields are re-read. Any mismatch fails
        // closed.
        if (!_TryReadIndexedPacket(blockOffset, out packet))
        {
            data = default;
            return false;
        }

        // Preloaded: zero-copy slice of the file array. Mapped: one exact-size copy of the packet bytes.
        data = _Backend.ReadFrameDataLeased(packet.DataOffset, packet.CapturedLength);
        return true;
    }

    /// <summary>Builds the frame of a re-read packet; null when its interface is unknown or the file changed.</summary>
    private Frame? _CreateIndexedFrame(int frameId, in IndexedPacket packet, ReadOnlyMemory<byte> data,
        FrameInterfaceRegistry registry)
    {
        // A change found by a sequential check fails closed; the latch is one volatile read, no system call.
        if (!_TryResolveInterface(in packet, out PcapInterfaceEntry? iface)
            || (_Guard is not null && _Guard.ChangeDetected))
        {
            return null;
        }

        ParseResult<Frame> result = Frame.Create(
            frameId,
            new Timestamp(packet.TimestampNanos),
            data,
            iface.LinkType,
            iface.Id,
            registry);

        return result.IsSuccess
            ? result.Value
            : null;
    }

    /// <summary>
    /// The registered interface of a re-read packet: PCAPNG packets carry it from their <see cref="InterfaceInfo"/>
    /// (one
    /// field read); legacy PCAP and a not yet published entry fall back to the table.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _TryResolveInterface(in IndexedPacket packet, [NotNullWhen(true)] out PcapInterfaceEntry? iface)
    {
        iface = packet.Registered;
        return iface is not null || _Interfaces.TryGet(packet.SectionIndex, packet.InterfaceId, out iface);
    }

    /// <summary>Enters the view gate of a mapped backend; in-memory data needs none. False once disposal
    /// started.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _TryEnterView(out ReaderGateToken token)
    {
        token = default;
        return _Gate is null || _Gate.TryEnter(out token);
    }

    /// <summary>Ends a section started by <see cref="_TryEnterView"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _ExitView(in ReaderGateToken token) => _Gate?.Exit(in token);

    /// <summary>Reads the next frame from the pre-built index (full scan mode, or after the lazy scan
    /// finished).</summary>
    private Frame? _NextFrameFromIndex(CancellationToken cancellationToken = default)
    {
        // Snapshot _Registry once for the entire scan pass so a concurrent Dispose()
        // cannot null the field between the per-iteration disposed check and Frame.Create.
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null)
        {
            return null;
        }

        while (_CurrentFrame < _Index.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Stop early if another thread disposed the source mid-iteration. The scan lease of NextFrame keeps the
            // view mapped for this call, so this is about not reading on for a disposed source, not about safety.
            if (_Disposed != 0 || _Aborted)
            {
                return null;
            }

            // Replay open-time skips recorded before the frame at _CurrentFrame was indexed. A skip stores the index of
            // the frame that follows it, so skips with FrameIndex <= _CurrentFrame belong in front of this frame.
            // Strict
            // mode aborts at that position, exactly as lazy mode does.
            if (!_ReplayPendingSkipsBefore(_CurrentFrame))
            {
                return null;
            }

            int frameId = _CurrentFrame++;
            if (!_CheckFileUnchanged(frameId))
            {
                return null;
            }

            // The caller (NextFrame) holds the view lease, so the block is parsed in place.
            if (!_Index.TryGetBlockOffset(frameId, out long blockOffset)
                || !_TryReadIndexedPacket(blockOffset, out IndexedPacket packet))
            {
                // An indexed block that no longer parses means the bytes changed under us: report, never guess.
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = frameId,
                    FileOffset = blockOffset,
                    Kind = FrameReadErrorKind.CorruptedBlock,
                    Message = Invariant($"Indexed block at offset {blockOffset} no longer parses."),
                });
                continue;
            }

            Frame? frame = _CreateSequentialFrame(
                registry, frameId, packet.DataOffset, packet.CapturedLength, packet.TimestampNanos,
                packet.SectionIndex, packet.InterfaceId);
            if (frame is not null)
            {
                return frame;
            }
        }

        // End of the index: one last change check (frame index 0 always asks the file, see
        // CaptureFileGuard.HasChangedAt),
        // then skips recorded after the last frame (trailing corruption).
        if (!_CheckFileUnchanged(0))
        {
            return null;
        }

        if (_ReplayPendingSkipsBefore(int.MaxValue))
        {
            _CountUnreportedScanSkips();
        }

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
    private bool _CheckFileUnchanged(int frameId)
    {
        if (_Guard is null || !_Guard.HasChangedAt(frameId))
        {
            return true;
        }

        _ReportFileChanged(frameId);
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

    /// <summary>Fields of one indexed packet re-read from its block.</summary>
    /// <param name="DataOffset">File offset of the first packet byte.</param>
    /// <param name="CapturedLength">Captured packet length in bytes.</param>
    /// <param name="TimestampNanos">Timestamp in nanoseconds since the Unix epoch.</param>
    /// <param name="SectionIndex">Section of the block (0 for legacy PCAP).</param>
    /// <param name="InterfaceId">Interface id within the section (0 for legacy PCAP).</param>
    /// <param name="Registered">The interface's published registry entry; null for legacy PCAP and before
    /// registration.</param>
    private readonly record struct IndexedPacket(
        long DataOffset, int CapturedLength, long TimestampNanos, ushort SectionIndex, ushort InterfaceId,
            PcapInterfaceEntry? Registered);

    /// <summary>
    /// Re-reads the accepted block at <paramref name="blockOffset"/> with the scanner's rules and parser: the block
    /// length
    /// checks of the scan loop, the section that was current at that offset, and <see cref="PcapngPacketBlocks"/>
    /// (PCAPNG)
    /// or <see cref="PcapPacketHeader"/> (legacy PCAP). False when the bytes no longer form an accepted packet (fail
    /// closed). The caller holds a view lease (sequential thread) or is inside the view gate (<see cref="FrameById"/>,
    /// <see cref="FramesById"/>), so spans stay mapped.
    /// </summary>
    private bool _TryReadIndexedPacket(long blockOffset, out IndexedPacket packet)
    {
        // The offset comes from the index, but the bytes behind it are read again and re-validated with the scan's own
        // rules: the file may have changed (Linux/macOS, where writers are not denied). Every mismatch returns false,
        // so a changed block yields no frame instead of a wrong one.
        packet = default;
        long fileSize = _Backend.FileSize;
        PcapNgFormat? format = _PcapNgFormat;
        if (format is null)
        {
            return _TryReadLegacyRecord(_LegacyFormat!, blockOffset, fileSize, out packet);
        }

        // The section current when the scanner read this block decides byte order and the interface list; sections
        // are published before any block they contain is indexed (see PcapNgFormat), so a miss means a bad offset.
        if (!format.TryFindSection(blockOffset, out ushort sectionIndex, out SectionInfo? section)
            || blockOffset + 8 > fileSize)
        {
            return false;
        }

        // Block type and length in the section's byte order; the same length rules as the scan loop.
        bool swap = section.ByteSwapped;
        EndianReader reader = new(swap);
        ReadOnlySpan<byte> prefix = _Backend.GetScanSpan(blockOffset, 8);
        if (prefix.Length < 8)
        {
            return false;
        }

        uint blockType = reader.ReadU32(prefix);
        if (!PcapPadding.TryRoundBlockLength(reader.ReadU32(prefix[4..]), out uint blockLength)
            || blockLength < PcapConstants.MinBlockSize
            || blockLength > PcapConstants.MaxBlockSizeCeiling
            || blockOffset + blockLength > fileSize)
        {
            return false;
        }

        ReadOnlySpan<byte> block = _Backend.GetScanSpan(blockOffset, (int)blockLength);
        if (block.Length < (int)blockLength
            || !PcapngBlockLayout.TryValidatePcapngBlockLength(blockLength, block[^4..], swap, out _))
        {
            return false;
        }

        // The parser the scanner ran for this block type, with the same validated length and section.
        ScanPacketResult result;
        EpbFields fields;
        int bytesBeforeData;
        switch (blockType)
        {
            case PcapConstants.BlockTypeEPB:
                result = PcapngPacketBlocks.TryReadEpb(block, bodyOmits8ByteHeader: false, swap, blockLength, section,
                    out fields);
                bytesBeforeData = PcapngBlockLayout.EpbBytesBeforePacketData;
                break;
            case PcapConstants.BlockTypeSPB:
                result = PcapngPacketBlocks.TryReadSpb(block, bodyOmits8ByteHeader: false, swap, blockLength, section,
                    out fields);
                bytesBeforeData = PcapngBlockLayout.SpbBytesBeforePacketData;
                break;
            case PcapConstants.BlockTypePB:
                result = PcapngPacketBlocks.TryReadPb(block, bodyOmits8ByteHeader: false, swap, blockLength, section,
                    out fields);
                bytesBeforeData = PcapngBlockLayout.PbBytesBeforePacketData;
                break;
            default:
                return false;
        }

        if (result != ScanPacketResult.Frame)
        {
            return false;
        }

        // The parser already resolved the InterfaceInfo; its registry entry (null until registered) saves a table
        // lookup
        // per frame. The ushort cast is exact: the parser rejected interface ids beyond SectionInfo.MaxInterfaceCount.
        packet = new IndexedPacket(
            blockOffset + bytesBeforeData, fields.CapturedLength, fields.TimestampNanos, sectionIndex, (ushort)fields
                .InterfaceId,
            fields.Interface?.Registered);
        return true;
    }

    /// <summary>Re-reads a legacy PCAP record header with the scanner's rules (see
    /// <see cref="_TryReadIndexedPacket"/>).</summary>
    private bool _TryReadLegacyRecord(LegacyPcapFormat legacy, long recordOffset, long fileSize,
        out IndexedPacket packet)
    {
        packet = default;
        if (recordOffset + PcapConstants.PcapPacketHeaderSize > fileSize)
        {
            return false;
        }

        ReadOnlySpan<byte> header = _Backend.GetScanSpan(recordOffset, PcapConstants.PcapPacketHeaderSize);
        if (header.Length < PcapConstants.PcapPacketHeaderSize
            || !PcapPacketHeader.TryParse(header, out PcapPacketHeader record))
        {
            return false;
        }

        EndianReader reader = new(legacy.Info.ByteSwapped);
        uint inclLen = reader.Swap(record.InclLen);
        long dataOffset = recordOffset + PcapConstants.PcapPacketHeaderSize;
        if (inclLen > (uint)Array.MaxLength
            || (legacy.Info.DeclaredSnapLength > 0 && inclLen > legacy.Info.DeclaredSnapLength)
            || dataOffset + inclLen > fileSize)
        {
            return false;
        }

        // inclLen passed the record check above (at most Array.MaxLength), so it fits an int. Legacy PCAP has one
        // implicit
        // section and
        // interface (0, 0); the registry entry is looked up in the table because no InterfaceInfo carries it.
        long timestampNanos = legacy.Info.TimestampToNanos(reader.Swap(record.TsSec), reader.Swap(record.TsFrac));
        packet = new IndexedPacket(dataOffset, (int)inclLen, timestampNanos, 0, 0, Registered: null);
        return true;
    }

    /// <summary>Scans and returns the next frame in lazy mode.</summary>
    /// <param name="scanner">The scanner snapshot NextFrame read once; a concurrent Dispose may null the field
    /// meanwhile.</param>
    /// <param name="cancellationToken">Checked between complete records.</param>
    private Frame? _NextFrameFromScanner(IncrementalScanner scanner, CancellationToken cancellationToken)
    {
        // Snapshot _Registry for the same reason: Dispose() can null it between the
        // disposed check in NextFrame() and the Frame.Create call below.
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null)
        {
            return null;
        }

        while (true)
        {
            // Stop early if Dispose() was called from another thread mid-scan (or a FrameSkipped handler disposed the
            // source). The scan lease of NextFrame keeps the view mapped for this call, but a disposed source reads no
            // more.
            if (_Disposed != 0 || _Aborted)
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (!scanner.NextFrame(out ScannedFrame scanned, cancellationToken))
            {
                if (!scanner.IsExhausted)
                {
                    // Packet skip already raised via OnSkip → _HandleSkip.
                    if (_Aborted)
                    {
                        return null;
                    }

                    continue;
                }

                // Scanning complete. The index and the format already belong to this source; dropping the scanner
                // switches NextFrame to the index path and makes EstimatedFrameCount available. A file that changed
                // during the scan is reported before the end of the stream.
                _ScanComplete = true;
                _Scanner = null;
                _ = _CheckFileUnchanged(0);
                return null;
            }

            if (!_CheckFileUnchanged(scanned.FrameIndex))
            {
                return null;
            }

            Frame? frame = _CreateSequentialFrame(
                registry, scanned.FrameIndex, scanned.FileOffset, scanned.CapturedLength, scanned.TimestampNanos,
                scanned.SectionIndex, scanned.InterfaceId);
            if (frame is not null)
            {
                // Track sequential progress so a subsequent NextFrame() after lazy-scan completion (which switches to
                // _NextFrameFromIndex) resumes from the next frame instead of replaying the index from the start.
                _CurrentFrame = scanned.FrameIndex + 1;
                return frame;
            }
        }
    }

    /// <summary>
    /// Builds one frame of the sequential path: resolves the interface, copies the bytes (into a slab when slabs are
    /// on),
    /// and counts it. Reports a skip and returns null when the interface is unknown or frame creation fails.
    /// </summary>
    private Frame? _CreateSequentialFrame(
        FrameInterfaceRegistry registry,
        int frameId,
        long fileOffset,
        int capturedLength,
        long timestampNanos,
        ushort sectionIndex,
        ushort interfaceId)
    {
        if (!_Interfaces.TryGet(sectionIndex, interfaceId, out PcapInterfaceEntry? iface))
        {
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = frameId,
                FileOffset = fileOffset,
                Kind = FrameReadErrorKind.UnresolvedInterface,
                Message = Invariant($"Unresolved interface: section={sectionIndex}, interface={interfaceId}.")
                    + (_RegistryProblem is { } full
                        ? " " + full
                        : ""),
            });
            return null;
        }

        // Zero-copy for in-memory captures; the mapped backend copies once, into the slab when slabs are on.
        ReadOnlyMemory<byte> data = _Backend.CopyFrameDataSequential(fileOffset, capturedLength, _Slabs);
        ParseResult<Frame> result = Frame.Create(
            frameId,
            new Timestamp(timestampNanos),
            data,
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
            FileOffset = fileOffset,
            Kind = FrameReadErrorKind.Other,
            Message = Invariant($"Frame creation failed at offset {fileOffset}."),
        });
        return null;
    }

    /// <summary>Registers every interface the format state holds and that is not registered yet.</summary>
    private void _RegisterKnownInterfaces(FrameInterfaceRegistry registry)
    {
        if (_Format is PcapNgFormat pcapng)
        {
            for (int s = 0; s < pcapng.SectionCount; s++)
            {
                if (!pcapng.TryGetSection(s, out SectionInfo? section))
                {
                    continue;
                }

                for (int i = 0; i < section.InterfaceCount; i++)
                {
                    // A malformed IDB's placeholder reserves its position there (see _RegisterPcapngInterface).
                    _RegisterPcapngInterface(registry, (ushort)s, (ushort)i, section, section.Interface(i)!);
                }
            }
        }
        else if (_Format is LegacyPcapFormat legacy && !_Interfaces.Contains(0, 0))
        {
            Dictionary<string, object> properties = PcapInterfaceProperties.ForLegacy(legacy.Info);
            if (_TryRegister(registry, "Default Interface", null, legacy.Info.LinkType, properties, out FrameInterfaceId id))
            {
                _ = _Interfaces.TryAdd(0, 0, new PcapInterfaceEntry(id, legacy.Info.LinkType));
            }
        }
    }

    /// <summary>
    /// Registers one interface with the registry. A full registry (<c>frames.maxInterfaces</c>) is an expected failure,
    /// not a
    /// bug: it is remembered in <see cref="_RegistryProblem"/> instead of escaping from <see cref="Start"/> or
    /// <see cref="NextFrame"/> in tolerant mode.
    /// </summary>
    /// <param name="registry">The registry of the session.</param>
    /// <param name="name">A valid display name.</param>
    /// <param name="description">The description from the file, or null.</param>
    /// <param name="linkType">The link type.</param>
    /// <param name="properties">The interface properties.</param>
    /// <param name="id">The new id; invalid when the registry refused it.</param>
    /// <returns><see langword="false"/> when the registry is full.</returns>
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

    /// <summary>Scanner callback (lazy mode, scan thread): registers an IDB before any of its packets is
    /// indexed.</summary>
    private void _OnInterfaceAdded(ushort sectionIndex, ushort interfaceIndex, SectionInfo section, InterfaceInfo info)
    {
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null)
        {
            return;
        }

        _RegisterPcapngInterface(registry, sectionIndex, interfaceIndex, section, info);
    }

    /// <summary>Registers a single PCAPNG interface with the registry and publishes it in the interface
    /// table.</summary>
    private void _RegisterPcapngInterface(
        FrameInterfaceRegistry registry, ushort sectionIndex, ushort interfaceIndex, SectionInfo section,
            InterfaceInfo info)
    {
        if (_Interfaces.Contains(sectionIndex, interfaceIndex))
        {
            return;
        }

        // A malformed IDB takes its position in the table and registers nothing: its packets are skipped by the parser,
        // and
        // the interfaces after it keep their positions.
        if (info.IsMalformed)
        {
            _ = _Interfaces.TryAddGap(sectionIndex, interfaceIndex);
            return;
        }

        // if_name and if_description come from the file: reject control/bidi characters so registry validation never
        // throws on hostile capture metadata.
        string name = InterfaceTextSanitizer.IsSafeUiName(info.Name)
            ? info.Name!
            : Invariant($"Interface {interfaceIndex}");
        string? description = InterfaceTextSanitizer.SanitizeDescription(info.Description);
        if (!_TryRegister(registry, name, description, info.LinkType, PcapInterfaceProperties.ForPcapng(info,
            section),
                out FrameInterfaceId id))
        {
            // The registry is full: the position stays empty, so the frames of this interface are skipped with the
            // registry's
            // sentence, and later interfaces keep their positions.
            _ = _Interfaces.TryAddGap(sectionIndex, interfaceIndex);
            return;
        }

        // Table first (sequential path, legacy fallback), then the InterfaceInfo the re-read parser hands back. This
        // order means a FrameById that still sees no Registered entry (it is set last) falls back to the table and
        // finds the interface there.
        PcapInterfaceEntry entry = new(id, info.LinkType);
        _ = _Interfaces.TryAdd(sectionIndex, interfaceIndex, entry);
        info.SetRegistered(entry);
    }

    #endregion

    #region Error handling

    /// <summary>
    /// Handles a skipped frame by updating statistics and raising the event.
    /// In strict mode, sets the abort flag so subsequent NextFrame calls return null.
    /// </summary>
    private void _HandleSkip(FrameReadErrorEventArgs error)
    {
        _SkippedFrameCount.Increment();
        _ErrorCount.Increment();

        // Always signal the error so subscribers can log the first offending block
        // regardless of the tolerance mode. In strict mode the source additionally
        // sets _Aborted so the next NextFrame() call returns null. Raised on the NextFrame thread, inside its scan
        // lease: a handler may dispose the source (the reason NextFrame uses a lease and not a gate section).
        FrameSkipped?.Invoke(this, error);

        if (ErrorTolerance == ErrorToleranceMode.Strict)
        {
            _Aborted = true;
        }
    }

    /// <summary>
    /// Scanner callback (lazy mode, NextFrame thread): counts a problem that has no report of its own (see
    /// <see cref="IncrementalScanner.OnUnreportedSkip"/>), so <see cref="SkippedFrameCount"/> and
    /// <see cref="ErrorCount"/> hold
    /// every problem.
    /// </summary>
    private void _CountUnreportedSkip()
    {
        _SkippedFrameCount.Increment();
        _ErrorCount.Increment();
    }

    /// <summary>
    /// Adds the problems a full scan only counted to the counters, once, after the last frame and the last replayed
    /// report;
    /// a strict read that stopped earlier never gets here, like a lazy strict read that stopped at its first report.
    /// </summary>
    private void _CountUnreportedScanSkips()
    {
        // The counters saturate at int.MaxValue; the loop runs once per source over problems the scan already walked.
        int remaining = _UnreportedScanSkips;
        _UnreportedScanSkips = 0;
        for (int i = 0; i < remaining; i++)
        {
            _CountUnreportedSkip();
        }
    }

    /// <summary>Replays pending skips whose FrameIndex is at or before <paramref name="frameIndex"/>. Returns false
    /// when aborted.</summary>
    private bool _ReplayPendingSkipsBefore(int frameIndex)
    {
        List<FrameReadErrorEventArgs>? skips = _PendingScanSkips;
        if (skips is null)
        {
            return true;
        }

        while (_PendingScanSkipCursor < skips.Count && skips[_PendingScanSkipCursor].FrameIndex <= frameIndex)
        {
            _HandleSkip(skips[_PendingScanSkipCursor++]);
            if (_Aborted || _Disposed != 0)
            {
                return false;
            }
        }

        if (_PendingScanSkipCursor == skips.Count)
        {
            _PendingScanSkips = null;
        }

        return true;
    }

    #endregion
}
