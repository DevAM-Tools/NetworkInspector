// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live;

/// <summary>
/// Captures live network frames from one local operating-system interface or across <c>any</c> available local
/// interfaces over <c>Npcap</c> (Windows) or <c>libpcap</c> (Linux and macOS). Sequential reading
/// (<see cref="NextFrame"/>) is single-threaded; <see cref="Stop"/>, <see cref="Dispose"/>, <see cref="IsRunning"/>,
/// and counter reads are thread-safe.
/// </summary>
/// <remarks>
/// Architecture: <c>docs/architecture.md</c> § Sources.Live. Domain: <c>docs/domain/live-capture.md</c>.
/// Captured packets stay strictly local in process memory; this package never sends, injects, or uploads network data.
/// </remarks>
/// <seealso cref="LiveSourceOptions"/>
/// <seealso cref="LiveLimits"/>
/// <seealso cref="LiveInterfaceInfo"/>
public sealed unsafe class LiveSource : IFrameSource, IErrorTolerantFrameSource
{
    #region Constants and slot state

    /// <summary>Source has been opened but <see cref="Start"/> has not been called yet.</summary>
    private const int _StateCreated = 0;

    /// <summary>Source has started and is actively delivering frames.</summary>
    private const int _StateRunning = 1;

    /// <summary>Source has stopped, exhausted its bounds, errored fatally, or been disposed.</summary>
    private const int _StateStopped = 2;

    /// <summary>Startup is in progress registering interfaces before publishing <see cref="_StateRunning"/>.</summary>
    private const int _StateStarting = 3;

    /// <summary>Native <c>PCAP_ERROR_NO_SUCH_DEVICE</c> activation error code. Format fact.</summary>
    private const int _PcapErrorNoSuchDevice = -5;

    /// <summary>Native <c>PCAP_ERROR_PERM_DENIED</c> activation error code. Format fact.</summary>
    private const int _PcapErrorPermDenied = -8;

    /// <summary>Native <c>PCAP_ERROR_PROMISC_PERM_DENIED</c> activation error code. Format fact.</summary>
    private const int _PcapErrorPromiscPermDenied = -11;

    /// <summary>
    /// Poll <c>pcap_stats</c> at most once every 1,024 frames (power-of-two mask) on the hot path so kernel drop
    /// counters
    /// stay fresh without adding a syscall to every packet. Internal tuning constant.
    /// </summary>
    private const long _StatsPollMask = 1_023;

    /// <summary>Per-adapter native handle, link-layer metadata, and <c>pcap_stats</c> baseline tracked by
    /// <see cref="LiveSource"/>.</summary>
    /// <param name="handle">Activated native <c>pcap_t</c> handle.</param>
    /// <param name="networkInterface">Discovered interface metadata for this slot.</param>
    /// <param name="linkType">Translated <see cref="Core.LinkType"/> for frames read from this handle.</param>
    /// <param name="rawDlt">Raw native <c>DLT_*</c> code reported by <c>pcap_datalink</c>.</param>
    /// <param name="nanoPrecision">Whether <paramref name="handle"/> delivers nanosecond sub-second units.</param>
    /// <param name="uiName">Sanitized non-blank UI name registered in <see cref="FrameInterfaceRegistry"/>.</param>
    private sealed class LiveHandleSlot(
        nint handle,
        LiveInterfaceInfo networkInterface,
        LinkType linkType,
        int rawDlt,
        bool nanoPrecision,
        string uiName)
    {
        /// <summary>Activated native <c>pcap_t</c> handle closed once during <see cref="Dispose"/>.</summary>
        public nint Handle { get; } = handle;

        /// <summary>Discovered interface metadata for this slot.</summary>
        public LiveInterfaceInfo Interface { get; } = networkInterface;

        /// <summary>Translated link-layer header type assigned to frames read from <see cref="Handle"/>.</summary>
        public LinkType LinkType { get; } = linkType;

        /// <summary>Raw <c>DLT_*</c> code recorded in PCAPNG <c>if.raw_link_type</c>.</summary>
        public int RawDlt { get; } = rawDlt;

        /// <summary>Whether timestamps from <see cref="Handle"/> use nanosecond sub-second units.</summary>
        public bool NanoPrecision { get; } = nanoPrecision;

        /// <summary>Sanitized non-blank interface label registered in <see cref="FrameInterfaceRegistry"/>.</summary>
        public string UiName { get; } = uiName;

        /// <summary>Registered <see cref="FrameInterfaceId"/> assigned in <see cref="Start"/>.</summary>
        public FrameInterfaceId InterfaceId { get; set; } = FrameInterfaceId.Invalid;

        /// <summary>Whether this handle is still active in multi-handle round-robin polling.</summary>
        public bool Active { get; set; } = true;

        /// <summary>Whether <see cref="_PollSlotStatsInsideGate"/> has recorded an initial <c>pcap_stats</c>
        /// baseline.</summary>
        public bool HasStatsBaseline { get; set; }

        /// <summary>Last raw 32-bit <c>ps_drop</c> value observed on <see cref="Handle"/>.</summary>
        public uint LastRawDrops { get; set; }

        /// <summary>Last raw 32-bit <c>ps_ifdrop</c> value observed on <see cref="Handle"/>.</summary>
        public uint LastRawInterfaceDrops { get; set; }
    }

    #endregion

    #region Limit definitions

    /// <summary>Limit definition for <c>live.snapLength</c> (default 256 KiB).</summary>
    public static LimitDefinition SnapLengthLimit => LiveLimits.SnapLength;

    /// <summary>Limit definition for <c>live.kernelBufferSize</c> (default 64 MiB).</summary>
    public static LimitDefinition KernelBufferSizeLimit => LiveLimits.KernelBufferSize;

    /// <summary>Limit definition for <c>live.maxFilterLength</c> (default 8 KiB).</summary>
    public static LimitDefinition MaxFilterLengthLimit => LiveLimits.MaxFilterLength;

    /// <summary>Limit definition for <c>live.maxInterfaces</c> (default 4,096).</summary>
    public static LimitDefinition MaxInterfacesLimit => LiveLimits.MaxInterfaces;

    #endregion

    #region Backing fields

    /// <summary>Native capture backend (real <see cref="LibPcapNative"/> in production, fake in tests).</summary>
    private readonly IPcapNative _Native;

    /// <summary>One or more activated native capture handle slots owned by this source and closed once by
    /// <see cref="Dispose"/>.</summary>
    private readonly LiveHandleSlot[] _Slots;

    /// <summary>Synchronizes concurrent <see cref="NextFrame"/> / <see cref="Stop"/> / <see cref="Dispose"/> native
    /// handle access.</summary>
    private readonly ReaderGate _NativeGate = new();

    /// <summary>Short lock synchronizing reuse and disposal of <see cref="_CancelRegistration"/>.</summary>
    private readonly Lock _CancelRegLock = new();

    /// <summary>Non-zero while <see cref="_CancelRegistration"/> holds an active cancelable token.</summary>
    private int _HasRegisteredToken;

    /// <summary>Cancelable token currently bound to <see cref="_CancelRegistration"/> on the <see cref="NextFrame"/>
    /// loop (accessed only under <see cref="_CancelRegLock"/>).</summary>
    private CancellationToken _RegisteredToken;

    /// <summary>Active callback registration signalling <c>pcap_breakloop</c> when <see cref="_RegisteredToken"/>
    /// cancels.</summary>
    private CancellationTokenRegistration _CancelRegistration;

    /// <summary>Reusable managed wait signal woken immediately by <see cref="Stop"/>, <see cref="Dispose"/>, or
    /// cancellation during idle multi-handle sweeps (no kernel <see cref="WaitHandle"/> allocated).</summary>
    private readonly ManualResetEventSlim _IdleWaitEvent = new(false);

    /// <summary>Immutable options snapshot active for this capture.</summary>
    private readonly LiveSourceOptions _Options;

    /// <summary>Active snap-length limit snapshot captured at open time for consistent hit messages.</summary>
    private readonly LimitValue _SnapLimit;

    /// <summary>Effective upper bound on accepted packet byte lengths (<see cref="long.MaxValue"/> when
    /// <see cref="_SnapLimit"/> is off).</summary>
    private readonly long _EffectiveSnapCeiling;

    /// <summary>Integer snap length configured on every native handle and recorded in PCAPNG interface
    /// metadata.</summary>
    private readonly int _ConfiguredSnapLen;

    /// <summary>OS binary layout of <c>struct pcap_pkthdr</c> used on the hot path.</summary>
    private readonly PcapHeaderLayout _HeaderLayout;

    /// <summary>Byte size of <c>struct pcap_pkthdr</c> for <see cref="_HeaderLayout"/> (16 on Windows, 24 on
    /// Linux/macOS).</summary>
    private readonly int _HeaderByteLength;

    /// <summary>Configured frame-payload slab size in bytes (<c>0</c> disables slabs).</summary>
    private readonly int _FrameSlabSize;

    /// <summary>
    /// Lazily instantiated shared uninitialized frame-payload slab allocator; allocated on the first slab-eligible
    /// frame so silent captures retain zero slab bytes.
    /// </summary>
    private FrameSlabAllocator? _Slabs;

    /// <summary>Lifecycle state (<see cref="_StateCreated"/>, <see cref="_StateRunning"/>, or
    /// <see cref="_StateStopped"/>).</summary>
    private int _State = _StateCreated;

    /// <summary>Non-zero once <see cref="Stop"/> or <see cref="Dispose"/> has requested capture termination.</summary>
    private int _StopRequested;

    /// <summary>Non-zero once <see cref="Dispose"/> has started executing.</summary>
    private int _Disposed;

    /// <summary>
    /// Non-zero once the capture has reached EOF, <see cref="LiveSourceOptions.MaxFrames"/>,
    /// <see cref="LiveSourceOptions.MaxDuration"/>, or a fatal error.
    /// </summary>
    private int _Exhausted;

    /// <summary>Active <see cref="ErrorToleranceMode"/> stored as an integer for lock-free volatile access.</summary>
    private int _ErrorTolerance;

    /// <summary>Registry bound in <see cref="Start"/>; cleared on <see cref="Dispose"/>.</summary>
    private FrameInterfaceRegistry? _Registry;

    /// <summary>Monotonic <see cref="Stopwatch"/> timestamp recorded in <see cref="Start"/> for
    /// <see cref="LiveSourceOptions.MaxDuration"/>.</summary>
    private long _StartTimestamp;

    /// <summary>Monotonic <see cref="Stopwatch"/> timestamp of the last idle multi-handle stats poll.</summary>
    private long _LastIdleStatsPollTimestamp;

    /// <summary>Next slot index to probe first in multi-handle round-robin <see cref="_NextFrameMulti"/>.</summary>
    private int _NextSlotIndex;

    /// <summary>Number of slots in <see cref="_Slots"/> that remain active in multi-handle capture.</summary>
    private int _ActiveSlotCount;

    /// <summary>Next dense zero-based frame identifier to assign.</summary>
    private int _NextFrameId;

    /// <summary>Total frames returned by <see cref="NextFrame"/>.</summary>
    private long _ReadFrames;

    /// <summary>Total frames skipped due to malformed headers, snap-length hits, or native read errors.</summary>
    private long _SkippedFrames;

    /// <summary>Total recoverable or fatal read errors reported through <see cref="FrameSkipped"/>.</summary>
    private long _ErrorCount;

    /// <summary>Monotonic 64-bit count of packets dropped by the OS kernel capture buffer summed across all
    /// handles.</summary>
    private long _KernelDrops;

    /// <summary>Monotonic 64-bit count of packets dropped by the NIC or driver summed across all handles.</summary>
    private long _InterfaceDrops;

    /// <summary>Monotonic count of delivered frames whose wire length exceeded the captured length (cut at the snapshot
    /// length).</summary>
    private long _TruncatedFrames;

    #endregion

    #region Construction and static entry points

    /// <summary>Initializes an opened <see cref="LiveSource"/> around one or more activated native <c>pcap_t</c> handle
    /// slots.</summary>
    private LiveSource(
        LiveHandleSlot[] slots,
        string uiName,
        LiveSourceOptions options,
        IPcapNative native,
        LimitValue snapLimit,
        int configuredSnapLen,
        IReadOnlyList<string> startupWarnings)
    {
        _Slots = slots;
        _ActiveSlotCount = slots.Length;
        Interface = slots[0].Interface;
        LinkType = slots[0].LinkType;
        UiName = uiName;
        StartupWarnings = startupWarnings;
        _Options = options;
        _Native = native;
        _SnapLimit = snapLimit;
        _EffectiveSnapCeiling = snapLimit.IsOff
            ? long.MaxValue
            : snapLimit.Ceiling;
        _ConfiguredSnapLen = configuredSnapLen;
        _HeaderLayout = native.HeaderLayout;
        _HeaderByteLength = _HeaderLayout == PcapHeaderLayout.WindowsLlp64
            ? 16
            : 24;
        _ErrorTolerance = (int)options.ErrorTolerance;
        _FrameSlabSize = options.FrameSlabSize;
    }

    /// <summary>Checks whether host <c>Npcap</c> (Windows) or <c>libpcap</c> (Linux/macOS) is installed and
    /// loadable.</summary>
    /// <param name="unavailableReason">Actionable OS-specific installation hint when returning
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the capture runtime is ready; <see langword="false"/> otherwise without
    /// throwing.</returns>
    public static bool IsAvailable([NotNullWhen(false)] out string? unavailableReason) =>
        IsAvailableCore(LibPcapNative.Instance, out unavailableReason);

    /// <summary>Internal seam for <see cref="IsAvailable"/> accepting a deterministic <see cref="IPcapNative"/> test
    /// double.</summary>
    internal static bool IsAvailableCore(IPcapNative native, [NotNullWhen(false)] out string? unavailableReason)
    {
        ArgumentNullException.ThrowIfNull(native);
        if (native.IsAvailable)
        {
            unavailableReason = null;
            return true;
        }

        unavailableReason = native.UnavailableReason
            ?? "Native capture library (Npcap / libpcap) is not available.";
        return false;
    }

    /// <summary>Enumerates local operating-system capture interfaces without throwing when drivers or permissions are
    /// absent.</summary>
    /// <param name="interfaces">Discovered correlated interfaces when returning <see langword="true"/> (may be
    /// empty).</param>
    /// <param name="error">Structured failure diagnostic when returning <see langword="false"/>.</param>
    /// <param name="options">Optional configuration supplying <see cref="LiveSourceOptions.MaxInterfaces"/>.</param>
    /// <returns><see langword="true"/> on success; <see langword="false"/> on driver, permission, or limit
    /// error.</returns>
    public static bool TryListInterfaces(
        [NotNullWhen(true)] out IReadOnlyList<LiveInterfaceInfo>? interfaces,
        [NotNullWhen(false)] out LiveCaptureError? error,
        LiveSourceOptions? options = null) =>
        TryListInterfacesCore(
            LibPcapNative.Instance,
            SystemOsNetworkInterfaceProvider.Instance,
            out interfaces,
            out error,
            options);

    /// <summary>Internal seam for <see cref="TryListInterfaces"/> accepting deterministic native and OS test
    /// doubles.</summary>
    internal static bool TryListInterfacesCore(
        IPcapNative native,
        IOsNetworkInterfaceProvider osProvider,
        [NotNullWhen(true)] out IReadOnlyList<LiveInterfaceInfo>? interfaces,
        [NotNullWhen(false)] out LiveCaptureError? error,
        LiveSourceOptions? options = null) =>
        InterfaceDiscovery.TryList(native, osProvider, options ?? new LiveSourceOptions(), out interfaces, out error);

    /// <summary>
    /// Resolves <paramref name="interfaceSelector"/> and opens a live capture source on the matching interface, or
    /// across
    /// all available operational and loopback local interfaces when <paramref name="interfaceSelector"/> is
    /// <c>"any"</c>.
    /// </summary>
    /// <param name="interfaceSelector">
    /// OS device name, Windows GUID (with or without braces), CLI selector, unique friendly <c>UiName</c>, or
    /// case-insensitive <c>"any"</c>.
    /// </param>
    /// <param name="source">Opened <see cref="LiveSource"/> ready for <see cref="Start"/> when returning
    /// <see langword="true"/>.</param>
    /// <param name="error">Structured failure diagnostic when returning <see langword="false"/>.</param>
    /// <param name="options">Optional capture configuration.</param>
    /// <returns><see langword="true"/> when at least one capture handle was opened and activated;
    /// <see langword="false"/> otherwise.</returns>
    public static bool TryOpen(
        string interfaceSelector,
        [NotNullWhen(true)] out LiveSource? source,
        [NotNullWhen(false)] out LiveCaptureError? error,
        LiveSourceOptions? options = null) =>
        TryOpenCore(
            interfaceSelector,
            LibPcapNative.Instance,
            SystemOsNetworkInterfaceProvider.Instance,
            out source,
            out error,
            options);

    /// <summary>Opens a live capture handle directly on a previously discovered
    /// <see cref="LiveInterfaceInfo"/>.</summary>
    /// <param name="networkInterface">Interface returned by <see cref="TryListInterfaces"/>.</param>
    /// <param name="source">Opened <see cref="LiveSource"/> ready for <see cref="Start"/> when returning
    /// <see langword="true"/>.</param>
    /// <param name="error">Structured failure diagnostic when returning <see langword="false"/>.</param>
    /// <param name="options">Optional capture configuration.</param>
    /// <returns><see langword="true"/> when the capture handle was opened and activated; <see langword="false"/>
    /// otherwise.</returns>
    public static bool TryOpen(
        LiveInterfaceInfo networkInterface,
        [NotNullWhen(true)] out LiveSource? source,
        [NotNullWhen(false)] out LiveCaptureError? error,
        LiveSourceOptions? options = null) =>
        TryOpenCore(networkInterface, LibPcapNative.Instance, out source, out error, options);

    /// <summary>Internal seam for selector-based
    /// <see cref="TryOpen(string, out LiveSource?, out LiveCaptureError?, LiveSourceOptions?)"/>.</summary>
    internal static bool TryOpenCore(
        string interfaceSelector,
        IPcapNative native,
        IOsNetworkInterfaceProvider osProvider,
        [NotNullWhen(true)] out LiveSource? source,
        [NotNullWhen(false)] out LiveCaptureError? error,
        LiveSourceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(native);
        ArgumentNullException.ThrowIfNull(osProvider);

        source = null;
        if (string.IsNullOrWhiteSpace(interfaceSelector))
        {
            error = new LiveCaptureError(LiveCaptureErrorCode.InvalidOption, "Interface selector must not be empty.");
            return false;
        }

        if (interfaceSelector.Contains('\0'))
        {
            error = new LiveCaptureError(LiveCaptureErrorCode.InvalidOption, "Interface selector must not contain NUL characters.");
            return false;
        }

        LiveSourceOptions effective = options ?? new LiveSourceOptions();
        if (!InterfaceDiscovery.TryList(native, osProvider, effective, out IReadOnlyList<LiveInterfaceInfo>? interfaces,
            out error))
        {
            return false;
        }

        if (!InterfaceResolver.TryResolveSelector(
                interfaceSelector,
                interfaces,
                out InterfaceResolutionKind resolutionKind,
                out LiveInterfaceInfo? match,
                out error))
        {
            return false;
        }

        return resolutionKind == InterfaceResolutionKind.Any
            ? _TryOpenAnyCore(interfaces, native, effective, out source, out error)
            : TryOpenCore(match!, native, out source, out error, effective); // Invariant: Single resolution sets match.
    }

    /// <summary>
    /// Internal seam for interface-based
    /// <see cref="TryOpen(LiveInterfaceInfo, out LiveSource?, out LiveCaptureError?, LiveSourceOptions?)"/>.
    /// </summary>
    internal static bool TryOpenCore(
        LiveInterfaceInfo networkInterface,
        IPcapNative native,
        [NotNullWhen(true)] out LiveSource? source,
        [NotNullWhen(false)] out LiveCaptureError? error,
        LiveSourceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(networkInterface);
        ArgumentNullException.ThrowIfNull(native);

        source = null;
        LiveSourceOptions effective = options ?? new LiveSourceOptions();

        if (!native.IsAvailable)
        {
            string reason = native.UnavailableReason
                ?? "Native capture library (Npcap / libpcap) is not available.";
            error = new LiveCaptureError(LiveCaptureErrorCode.DriverNotInstalled, reason);
            return false;
        }

        if (string.IsNullOrWhiteSpace(networkInterface.DeviceName))
        {
            error = new LiveCaptureError(LiveCaptureErrorCode.InvalidOption, "Interface device name must not be empty.");
            return false;
        }

        if (networkInterface.DeviceName.Contains('\0'))
        {
            error = new LiveCaptureError(LiveCaptureErrorCode.InvalidOption, "Interface device name must not contain NUL characters.");
            return false;
        }

        if (!_TryValidateFilterLimit(effective, out string? filter, out bool hasFilter, out int filterUtf8Length,
            out error))
        {
            return false;
        }

        if (!TryComputePerHandleBufferSize(effective.KernelBufferSize, 1, out int configuredBufferSize, out error))
        {
            return false;
        }

        nint handle = native.Create(networkInterface.DeviceName, out string? createError);
        if (handle == 0)
        {
            string message = InterfaceSanitizer.SanitizeText(createError)
                ?? "Failed to create native capture handle.";
            error = new LiveCaptureError(LiveCaptureErrorCode.ActivationFailed, message);
            return false;
        }

        try
        {
            LimitValue snapLimit = effective.SnapLength;
            int configuredSnapLen = snapLimit.IsOff
                ? (int)LiveLimits.SnapLength.Maximum
                : (int)Math.Min(snapLimit.Ceiling, int.MaxValue);

            int timeoutMs = (int)Math.Clamp(
                effective.ReadTimeout.TotalMilliseconds,
                LiveSourceOptions.MinReadTimeoutMs,
                LiveSourceOptions.MaxReadTimeoutMs);

            // The pcap_set_* calls fail only with PCAP_ERROR_ACTIVATED, and this handle is not activated yet; a value
            // the platform
            // cannot honor surfaces as the negative status of Activate below, which is evaluated.
            _ = native.SetSnapLen(handle, configuredSnapLen);
            _ = native.SetPromisc(handle, effective.Promiscuous);
            _ = native.SetTimeout(handle, timeoutMs);
            _ = native.SetBufferSize(handle, configuredBufferSize);
            _ = native.SetImmediateMode(handle, effective.ImmediateMode);
            bool requestedNano = native.TryEnableNanoPrecision(handle);

            int status = native.Activate(handle);
            if (status < 0)
            {
                string nativeErr = native.GetError(handle);
                error = _MapActivationError(status, nativeErr, networkInterface.Selector);
                native.Close(handle);
                return false;
            }

            bool nanoPrecision = native.IsNanoPrecisionActive(handle, requestedNano);

            int rawDlt = native.DataLink(handle);
            LinkType linkType = DltMap.ToLinkType(rawDlt, native.DltToLinkType(rawDlt));

            if (hasFilter
                && !_TryCompileAndApplyFilter(native, handle, filter!, filterUtf8Length,
                    out string? filterErr)) // Invariant: hasFilter verified non-null.
            {
                string cleanFilterErr = InterfaceSanitizer.SanitizeText(filterErr)
                    ?? "Invalid BPF capture filter.";
                error = new LiveCaptureError(LiveCaptureErrorCode.InvalidFilter, cleanFilterErr);
                native.Close(handle);
                return false;
            }

            string uiName = InterfaceSanitizer.FallbackInterfaceUiName(
                string.IsNullOrWhiteSpace(effective.UiName)
                    ? networkInterface.UiName
                    : effective.UiName,
                0);
            LiveHandleSlot slot = new(handle, networkInterface, linkType, rawDlt, nanoPrecision, uiName);
            source = new LiveSource(
                [slot],
                uiName,
                effective,
                native,
                snapLimit,
                configuredSnapLen,
                []);
            error = null;
            return true;
        }
        catch
        {
            native.Close(handle);
            throw;
        }
    }

    /// <summary>
    /// Computes the per-handle OS kernel capture ring-buffer size in bytes across <paramref name="handleCount"/>
    /// handles
    /// using 64-bit integer tapering of <paramref name="bufferLimit"/> (<c>B</c> for <c>1</c> handle,
    /// <c>floor((2 * B) / (N + 1))</c> for <c>N &gt; 1</c> handles), refusing shares below 1 MiB with
    /// <see cref="LiveCaptureErrorCode.LimitExceeded"/>.
    /// </summary>
    /// <param name="bufferLimit">Active <c>live.kernelBufferSize</c> limit value.</param>
    /// <param name="handleCount">Number of candidate capture handles (<c>&gt;= 1</c>).</param>
    /// <param name="bufferBytes">Computed per-handle buffer size in bytes when returning
    /// <see langword="true"/>.</param>
    /// <param name="error">Structured <see cref="LiveCaptureErrorCode.LimitExceeded"/> diagnostic when returning
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the per-handle buffer meets the 1 MiB minimum (or the limit is off);
    /// <see langword="false"/> otherwise.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="handleCount"/> is less than 1.</exception>
    internal static bool TryComputePerHandleBufferSize(
        LimitValue bufferLimit,
        int handleCount,
        out int bufferBytes,
        [NotNullWhen(false)] out LiveCaptureError? error)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(handleCount, 1);

        if (bufferLimit.IsOff)
        {
            if (handleCount == 1)
            {
                bufferBytes = int.MaxValue;
            }
            else
            {
                long taperedOff = (2L * int.MaxValue) / (handleCount + 1L);
                bufferBytes = (int)Math.Max(LiveLimits.KernelBufferSize.Minimum, Math.Min(taperedOff, int.MaxValue));
            }

            error = null;
            return true;
        }

        // Security / Limit: Threat = opening N capture interfaces at full B (64 MiB default) allocates N * B of
        // non-pageable
        // kernel ring-buffer pool, or overflows signed 32-bit arithmetic when 2 * B >= 2 GiB. Mitigation = compute
        // floor((2L * ceiling) / (handleCount + 1L)) in 64-bit integer math (bounded strictly below 2B for all N >= 1)
        // and
        // refuse shares below LiveLimits.KernelBufferSize.Minimum (1 MiB) with HitMessage. Rejected alternative =
        // dividing
        // B / N (halves 2-NIC headroom too aggressively) or adding a second limit key. Residual risk = host kernel pool
        // limits
        // below 2B can still refuse activation, surfaced per handle via Activate.
        long ceiling = bufferLimit.Ceiling;
        long raw = handleCount == 1
            ? ceiling
            : (2L * ceiling) / (handleCount + 1L);
        if (raw < LiveLimits.KernelBufferSize.Minimum)
        {
            string hitMessage = LiveLimits.KernelBufferSize.HitMessage(
                Invariant($"Per-interface kernel buffer share across {handleCount} interfaces is {raw} bytes"),
                bufferLimit);
            bufferBytes = 0;
            error = new LiveCaptureError(LiveCaptureErrorCode.LimitExceeded, hitMessage);
            return false;
        }

        bufferBytes = (int)Math.Min(raw, int.MaxValue);
        error = null;
        return true;
    }

    /// <summary>Opens multi-interface <c>any</c> capture across all operational or loopback adapters in
    /// <paramref name="interfaces"/>.</summary>
    private static bool _TryOpenAnyCore(
        IReadOnlyList<LiveInterfaceInfo> interfaces,
        IPcapNative native,
        LiveSourceOptions effective,
        [NotNullWhen(true)] out LiveSource? source,
        [NotNullWhen(false)] out LiveCaptureError? error)
    {
        source = null;
        if (!native.IsAvailable)
        {
            string reason = native.UnavailableReason
                ?? "Native capture library (Npcap / libpcap) is not available.";
            error = new LiveCaptureError(LiveCaptureErrorCode.DriverNotInstalled, reason);
            return false;
        }

        List<LiveInterfaceInfo> candidates = new(interfaces.Count);
        for (int i = 0; i < interfaces.Count; i++)
        {
            LiveInterfaceInfo candidate = interfaces[i];
            if ((candidate.IsUp || candidate.IsLoopback)
                && !string.IsNullOrWhiteSpace(candidate.DeviceName)
                && !candidate.DeviceName.Contains('\0'))
            {
                candidates.Add(candidate);
            }
        }

        if (candidates.Count == 0)
        {
            error = new LiveCaptureError(
                LiveCaptureErrorCode.InterfaceNotFound,
                "No operational or loopback capture interfaces are available.");
            return false;
        }

        if (!_TryValidateFilterLimit(effective, out string? filter, out bool hasFilter, out int filterUtf8Length,
            out error))
        {
            return false;
        }

        if (!TryComputePerHandleBufferSize(effective.KernelBufferSize, candidates.Count, out int perHandleBuffer,
            out error))
        {
            return false;
        }

        LimitValue snapLimit = effective.SnapLength;
        int configuredSnapLen = snapLimit.IsOff
            ? (int)LiveLimits.SnapLength.Maximum
            : (int)Math.Min(snapLimit.Ceiling, int.MaxValue);
        int configuredTimeoutMs = (int)Math.Clamp(
            effective.ReadTimeout.TotalMilliseconds,
            LiveSourceOptions.MinReadTimeoutMs,
            LiveSourceOptions.MaxReadTimeoutMs);
        int timeoutMs = candidates.Count > 1
            ? LiveSourceOptions.MinReadTimeoutMs
            : configuredTimeoutMs;

        List<LiveHandleSlot> openedSlots = new(candidates.Count);
        List<string> warnings = [];
        int activatedCount = 0;
        int bpfFailures = 0;
        LiveCaptureError? firstPermError = null;
        LiveCaptureError? firstBpfError = null;
        LiveCaptureError? firstOtherError = null;

        try
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                LiveInterfaceInfo candidate = candidates[i];
                nint handle = native.Create(candidate.DeviceName, out string? createError);
                if (handle == 0)
                {
                    // Security: Threat = untrusted USB/virtual driver names or native error text injecting terminal
                    // escape sequences.
                    // Mitigation = scrub via InterfaceSanitizer.SanitizeText before recording startup diagnostics.
                    // Rejected alternative = emitting raw driver error strings. Residual risk = none.
                    string cleanCreateErr = InterfaceSanitizer.SanitizeText(createError)
                        ?? "Failed to create native capture handle.";
                    warnings.Add(Invariant($"Skipped interface '{candidate.Selector}': {cleanCreateErr}"));
                    firstOtherError ??= new LiveCaptureError(LiveCaptureErrorCode.ActivationFailed, cleanCreateErr);
                    continue;
                }

                try
                {
                    // The pcap_set_* calls fail only with PCAP_ERROR_ACTIVATED, and this handle is not activated yet; a
                    // value the
                    // platform cannot honor surfaces as the negative status of Activate below, which is evaluated.
                    _ = native.SetSnapLen(handle, configuredSnapLen);
                    _ = native.SetPromisc(handle, effective.Promiscuous);
                    _ = native.SetTimeout(handle, timeoutMs);
                    _ = native.SetBufferSize(handle, perHandleBuffer);
                    _ = native.SetImmediateMode(handle, effective.ImmediateMode);
                    bool requestedNano = native.TryEnableNanoPrecision(handle);

                    int status = native.Activate(handle);
                    if (status < 0)
                    {
                        string nativeErr = native.GetError(handle);
                        LiveCaptureError actErr = _MapActivationError(status, nativeErr, candidate.Selector);
                        native.Close(handle);
                        warnings.Add(Invariant($"Skipped interface '{candidate.Selector}': {actErr.Message}"));
                        if (actErr.Code == LiveCaptureErrorCode.PermissionDenied)
                        {
                            firstPermError ??= actErr;
                        }
                        else
                        {
                            firstOtherError ??= actErr;
                        }

                        continue;
                    }

                    activatedCount++;
                    bool nanoPrecision = native.IsNanoPrecisionActive(handle, requestedNano);

                    int rawDlt = native.DataLink(handle);
                    LinkType linkType = DltMap.ToLinkType(rawDlt, native.DltToLinkType(rawDlt));

                    if (hasFilter
                        && !_TryCompileAndApplyFilter(
                            native,
                            handle,
                            filter!, // Invariant: hasFilter verified non-null.
                            filterUtf8Length,
                            out string? filterErr))
                    {
                        string cleanFilterErr = InterfaceSanitizer.SanitizeText(filterErr)
                            ?? "Invalid BPF capture filter.";
                        native.Close(handle);
                        bpfFailures++;
                        firstBpfError ??= new LiveCaptureError(LiveCaptureErrorCode.InvalidFilter, cleanFilterErr);
                        warnings.Add(Invariant($"Skipped interface '{candidate.Selector}': {cleanFilterErr}"));
                        continue;
                    }

                    string slotUiName = InterfaceSanitizer.FallbackInterfaceUiName(candidate.UiName, openedSlots.Count);
                    openedSlots.Add(new LiveHandleSlot(handle, candidate, linkType, rawDlt, nanoPrecision, slotUiName));
                }
                catch
                {
                    native.Close(handle);
                    throw;
                }
            }

            if (openedSlots.Count == 0)
            {
                if (bpfFailures > 0 && bpfFailures == activatedCount && firstBpfError is not null)
                {
                    error = firstBpfError;
                    return false;
                }

                if (firstPermError is not null)
                {
                    error = firstPermError;
                    return false;
                }

                error = firstOtherError
                    ?? new LiveCaptureError(LiveCaptureErrorCode.ActivationFailed, "Failed to activate any capture interface.");
                return false;
            }

            // Enable non-blocking mode only when two or more handles actually survived activation; a single surviving
            // handle runs through _NextFrameSingle and must stay blocking so idle links do not spin at 100% CPU.
            if (openedSlots.Count > 1)
            {
                for (int i = 0; i < openedSlots.Count; i++)
                {
                    _ = native.TrySetNonBlock(openedSlots[i].Handle, nonBlocking: true, out _);
                }
            }

            string sourceUiName = InterfaceSanitizer.FallbackInterfaceUiName(
                string.IsNullOrWhiteSpace(effective.UiName)
                    ? "any"
                    : effective.UiName,
                0);
            source = new LiveSource(
                [.. openedSlots],
                sourceUiName,
                effective,
                native,
                snapLimit,
                configuredSnapLen,
                Array.AsReadOnly(warnings.ToArray()));
            error = null;
            return true;
        }
        catch
        {
            for (int i = 0; i < openedSlots.Count; i++)
            {
                native.Close(openedSlots[i].Handle);
            }

            throw;
        }
    }

    #endregion

    #region Properties and events

    /// <summary>Resolved primary capture interface metadata for this source (first opened slot for multi-interface
    /// <c>any</c>).</summary>
    public LiveInterfaceInfo Interface { get; }

    /// <summary>Translated link-layer header type reported by the primary capture handle.</summary>
    public LinkType LinkType { get; }

    /// <inheritdoc/>
    public string UiName { get; }

    /// <inheritdoc/>
    public string? Description => _Slots.Length == 1
        ? Interface.Description
        : null;

    /// <summary>Control-character-sanitized startup diagnostics for candidate adapters skipped while opening
    /// multi-interface <c>any</c>. Immutable; thread-safe.</summary>
    public IReadOnlyList<string> StartupWarnings { get; }

    /// <inheritdoc/>
    public int? EstimatedFrameCount => _Options.MaxFrames > 0
        ? (int)_Options.MaxFrames
        : null;

    /// <inheritdoc/>
    public bool IsRunning => Volatile.Read(ref _State) == _StateRunning;

    /// <inheritdoc/>
    public int ReadFrameCount => (int)Math.Min(Volatile.Read(ref _ReadFrames), int.MaxValue);

    /// <inheritdoc/>
    public int SkippedFrameCount => (int)Math.Min(Volatile.Read(ref _SkippedFrames), int.MaxValue);

    /// <inheritdoc/>
    public int ErrorCount => (int)Math.Min(Volatile.Read(ref _ErrorCount), int.MaxValue);

    /// <inheritdoc/>
    public bool HasErrors => Volatile.Read(ref _ErrorCount) > 0;

    /// <summary>
    /// Monotonic 64-bit count of packets dropped by the OS kernel capture buffer (<c>ps_drop</c>) summed across all
    /// opened handles.
    /// Thread-safe.
    /// </summary>
    public long KernelDroppedFrameCount => Volatile.Read(ref _KernelDrops);

    /// <summary>
    /// Monotonic 64-bit count of packets dropped by the network interface card or driver (<c>ps_ifdrop</c>) summed
    /// across all opened handles.
    /// Thread-safe.
    /// </summary>
    public long InterfaceDroppedFrameCount => Volatile.Read(ref _InterfaceDrops);

    /// <summary>
    /// Monotonic count of delivered frames that were longer on the wire than the snapshot length, so the kernel kept
    /// only their
    /// first <c>live.snapLength</c> bytes (the frame holds that prefix). The first cut of a capture also raises
    /// <see cref="FrameSkipped"/> once with the <c>live.snapLength</c> hit sentence, although the frame itself is
    /// delivered.
    /// Thread-safe.
    /// </summary>
    /// <seealso cref="LiveLimits.SnapLength"/>
    public long TruncatedFrameCount => Volatile.Read(ref _TruncatedFrames);

    /// <inheritdoc/>
    public ErrorToleranceMode ErrorTolerance
    {
        get => (ErrorToleranceMode)Volatile.Read(ref _ErrorTolerance);
        set => Volatile.Write(ref _ErrorTolerance, (int)value);
    }

    /// <inheritdoc/>
    public event EventHandler<FrameReadErrorEventArgs>? FrameSkipped;

    #endregion

    #region IFrameSource lifecycle

    /// <inheritdoc/>
    public void Start(FrameSourceId sourceId, FrameInterfaceRegistry registry)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(registry);

        if (Interlocked.CompareExchange(ref _State, _StateStarting, _StateCreated) != _StateCreated)
        {
            throw new InvalidOperationException("LiveSource has already been started. Open a fresh LiveSource for another capture.");
        }

        string osDescription = RuntimeInformation.OSDescription;
        string? filterText = string.IsNullOrWhiteSpace(_Options.CaptureFilter)
            ? null
            : _Options.CaptureFilter;

        FrameInterfaceRegistration[] registrations = new FrameInterfaceRegistration[_Slots.Length];
        for (int i = 0; i < _Slots.Length; i++)
        {
            LiveHandleSlot slot = _Slots[i];
            Dictionary<string, object> properties = new(6, StringComparer.Ordinal)
            {
                [PcapInterfacePropertyKeys.SnapLength] = (uint)_ConfiguredSnapLen,
                [PcapInterfacePropertyKeys.RawLinkType] = (ushort)Math.Clamp(slot.RawDlt, 0, ushort.MaxValue),
                [PcapInterfacePropertyKeys.Os] = osDescription,
            };

            if (filterText is not null)
            {
                properties[PcapInterfacePropertyKeys.Filter] = filterText;
            }

            if (slot.Interface.Description is not null)
            {
                properties[PcapInterfacePropertyKeys.Hardware] = slot.Interface.Description;
            }

            if (slot.Interface.SpeedBitsPerSecond.HasValue)
            {
                properties[PcapInterfacePropertyKeys.Speed] = slot.Interface.SpeedBitsPerSecond.Value;
            }

            registrations[i] = new FrameInterfaceRegistration(
                slot.UiName,
                slot.Interface.Description,
                slot.LinkType,
                properties);
        }

        FrameInterfaceId[] assigned;
        try
        {
            assigned = registry.RegisterBatch(sourceId, registrations);
        }
        catch
        {
            Dispose();
            throw;
        }

        for (int i = 0; i < _Slots.Length; i++)
        {
            _Slots[i].InterfaceId = assigned[i];
        }

        _StartTimestamp = Stopwatch.GetTimestamp();
        _LastIdleStatsPollTimestamp = _StartTimestamp;
        Volatile.Write(ref _Registry, registry);
        if (Interlocked.CompareExchange(ref _State, _StateRunning, _StateStarting) != _StateStarting)
        {
            // Concurrent Dispose moved _State to _StateStopped while Start was registering; never overwrite Stopped.
            Volatile.Write(ref _Registry, null);
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);
            throw new InvalidOperationException("LiveSource was stopped during Start.");
        }

        _PollStatsWithGate();
    }

    /// <inheritdoc/>
    public Frame? NextFrame(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);
        FrameInterfaceRegistry? registry = Volatile.Read(ref _Registry);
        if (registry is null)
        {
            // Dispose sets _Disposed before clearing _Registry; re-check so a concurrent Dispose throws
            // ObjectDisposedException rather than reporting an unstarted source.
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);
            throw new InvalidOperationException("LiveSource.Start must be called before reading frames.");
        }

        if (Volatile.Read(ref _Exhausted) != 0 || Volatile.Read(ref _StopRequested) != 0)
        {
            _ReleaseCancelRegistration();
            Volatile.Write(ref _State, _StateStopped);
            return null;
        }

        if (_IsBoundReached())
        {
            _PollStatsWithGate();
            _ReleaseCancelRegistration();
            Volatile.Write(ref _Exhausted, 1);
            Volatile.Write(ref _State, _StateStopped);
            return null;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            _ThrowCanceled(cancellationToken);
        }

        // Perf: reuse one registration across consecutive NextFrame calls sharing the same cancelable token so CLI and
        // Session loops pay zero per-packet registration atomics; terminal exits and Dispose() release the
        // registration.
        _EnsureCancelRegistration(cancellationToken);

        return _Slots.Length == 1
            ? _NextFrameSingle(registry, cancellationToken)
            : _NextFrameMulti(registry, cancellationToken);
    }

    /// <summary>Single-handle hot path reading directly from <c>_Slots[0]</c> without round-robin state.</summary>
    private Frame? _NextFrameSingle(FrameInterfaceRegistry registry, CancellationToken cancellationToken)
    {
        LiveHandleSlot slot = _Slots[0];
        while (true)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);

            if (Volatile.Read(ref _StopRequested) != 0 || _IsBoundReached())
            {
                _PollStatsWithGate();
                _ReleaseCancelRegistration();
                Volatile.Write(ref _Exhausted, 1);
                Volatile.Write(ref _State, _StateStopped);
                return null;
            }

            if (!_NativeGate.TryEnter(out ReaderGateToken gateToken))
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);
                _ReleaseCancelRegistration();
                Volatile.Write(ref _State, _StateStopped);
                return null;
            }

            int rc;
            bool headerValid = false;
            bool oversized = false;
            Timestamp timestamp = default;
            int capturedLength = 0;
            int originalLength = 0;
            Memory<byte> payload = default;
            string? nativeError = null;

            try
            {
                rc = _Native.NextEx(slot.Handle, out nint hdrPtr, out nint dataPtr);
                if (rc == 1)
                {
                    if (hdrPtr != 0 && (dataPtr != 0 || _TryDecodeZeroLength(hdrPtr, slot.NanoPrecision)))
                    {
                        ReadOnlySpan<byte> hdrSpan = new((void*)hdrPtr, _HeaderByteLength);
                        if (PcapPacketHeaderDecoder.TryDecode(
                                hdrSpan, _HeaderLayout, slot.NanoPrecision, out timestamp, out capturedLength,
                                    out originalLength))
                        {
                            if ((ulong)capturedLength <= (ulong)_EffectiveSnapCeiling)
                            {
                                if (capturedLength == 0)
                                {
                                    payload = Memory<byte>.Empty;
                                    headerValid = true;
                                }
                                else if (dataPtr != 0)
                                {
                                    // Perf: lazily allocate a 64 KiB uninitialized slab on the first eligible frame
                                    // (zero idle slab bytes and zero per-frame byte[] for frames <= 16 KiB).
                                    payload = _AllocatePayload(capturedLength);
                                    new ReadOnlySpan<byte>((void*)dataPtr, capturedLength).CopyTo(payload.Span);
                                    headerValid = true;
                                }
                            }
                            else
                            {
                                oversized = true;
                            }
                        }
                    }

                    if (((_ReadFrames + 1) & _StatsPollMask) == 0)
                    {
                        _PollSlotStatsInsideGate(slot);
                    }
                }
                else if (rc is 0 or -2)
                {
                    _PollSlotStatsInsideGate(slot);
                }
                else
                {
                    nativeError = _Native.GetError(slot.Handle);
                    _PollSlotStatsInsideGate(slot);
                }
            }
            finally
            {
                _NativeGate.Exit(in gateToken);
            }

            // All event callbacks and cancellation throws happen strictly outside _NativeGate so Dispose never
            // deadlocks.
            if (rc == 1 && headerValid)
            {
                if (_NextFrameId > ArrayIndexIdRange.MaxValue)
                {
                    _ReleaseCancelRegistration();
                    Volatile.Write(ref _Exhausted, 1);
                    Volatile.Write(ref _State, _StateStopped);
                    throw new InvalidOperationException("Frame ID limit exceeded.");
                }

                _ReportCutAtSnapLength(capturedLength, originalLength);
                FrameId frameId = new(_NextFrameId++);
                _ = Interlocked.Increment(ref _ReadFrames);
                return Frame.Create(frameId, timestamp, payload, slot.LinkType, slot.InterfaceId, registry).Value;
            }

            if (rc == 1)
            {
                _ = Interlocked.Increment(ref _ErrorCount);
                _ = Interlocked.Increment(ref _SkippedFrames);
                string errorMessage = oversized
                    ? LiveLimits.SnapLength.HitMessage(
                        Invariant($"Captured packet length is {capturedLength} bytes"),
                        _SnapLimit)
                    : "Malformed native capture packet header.";

                FrameSkipped?.Invoke(this, new FrameReadErrorEventArgs
                {
                    FrameIndex = _NextFrameId,
                    Kind = FrameReadErrorKind.MalformedHeader,
                    Message = errorMessage,
                });

                if (Volatile.Read(ref _Disposed) != 0)
                {
                    return null;
                }

                if (ErrorTolerance == ErrorToleranceMode.Strict)
                {
                    _ReleaseCancelRegistration();
                    Volatile.Write(ref _Exhausted, 1);
                    Volatile.Write(ref _State, _StateStopped);
                    return null;
                }

                continue;
            }

            if (rc == 0)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    _ThrowCanceled(cancellationToken);
                }

                if (Volatile.Read(ref _StopRequested) != 0 || _IsBoundReached())
                {
                    _ReleaseCancelRegistration();
                    Volatile.Write(ref _Exhausted, 1);
                    Volatile.Write(ref _State, _StateStopped);
                    return null;
                }

                continue;
            }

            if (rc == -2)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    _ThrowCanceled(cancellationToken);
                }

                _ReleaseCancelRegistration();
                Volatile.Write(ref _Exhausted, 1);
                Volatile.Write(ref _State, _StateStopped);
                return null;
            }

            // Fatal native read error (for example USB NIC disconnected mid-capture).
            _ = Interlocked.Increment(ref _ErrorCount);
            _ = Interlocked.Increment(ref _SkippedFrames);
            string cleanErr = InterfaceSanitizer.SanitizeText(nativeError)
                ?? "Native live capture read failed.";

            FrameSkipped?.Invoke(this, new FrameReadErrorEventArgs
            {
                FrameIndex = _NextFrameId,
                Kind = FrameReadErrorKind.Other,
                Message = cleanErr,
            });

            _ReleaseCancelRegistration();
            Volatile.Write(ref _Exhausted, 1);
            Volatile.Write(ref _State, _StateStopped);
            return null;
        }
    }

    /// <summary>Multi-handle round-robin hot path polling active non-blocking <c>any</c> handles without idle
    /// starvation.</summary>
    private Frame? _NextFrameMulti(FrameInterfaceRegistry registry, CancellationToken cancellationToken)
    {
        while (true)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);

            if (Volatile.Read(ref _StopRequested) != 0 || _IsBoundReached() || _ActiveSlotCount <= 0)
            {
                _PollStatsWithGate();
                _ReleaseCancelRegistration();
                Volatile.Write(ref _Exhausted, 1);
                Volatile.Write(ref _State, _StateStopped);
                return null;
            }

            if (!_NativeGate.TryEnter(out ReaderGateToken gateToken))
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);
                _ReleaseCancelRegistration();
                Volatile.Write(ref _State, _StateStopped);
                return null;
            }

            int outcome = 0;
            bool headerValid = false;
            bool oversized = false;
            Timestamp timestamp = default;
            int capturedLength = 0;
            int originalLength = 0;
            Memory<byte> payload = default;
            LinkType slotLinkType = default;
            FrameInterfaceId slotInterfaceId = FrameInterfaceId.Invalid;
            string? nativeError = null;

            try
            {
                int count = _Slots.Length;
                for (int step = 0; step < count; step++)
                {
                    int slotIndex = (_NextSlotIndex + step) % count;
                    LiveHandleSlot slot = _Slots[slotIndex];
                    if (!slot.Active)
                    {
                        continue;
                    }

                    int rc = _Native.NextEx(slot.Handle, out nint hdrPtr, out nint dataPtr);
                    if (rc == 1)
                    {
                        _NextSlotIndex = (slotIndex + 1) % count;
                        outcome = 1;
                        slotLinkType = slot.LinkType;
                        slotInterfaceId = slot.InterfaceId;
                        if (hdrPtr != 0 && (dataPtr != 0 || _TryDecodeZeroLength(hdrPtr, slot.NanoPrecision)))
                        {
                            ReadOnlySpan<byte> hdrSpan = new((void*)hdrPtr, _HeaderByteLength);
                            if (PcapPacketHeaderDecoder.TryDecode(
                                    hdrSpan, _HeaderLayout, slot.NanoPrecision, out timestamp, out capturedLength,
                                        out originalLength))
                            {
                                if ((ulong)capturedLength <= (ulong)_EffectiveSnapCeiling)
                                {
                                    if (capturedLength == 0)
                                    {
                                        payload = Memory<byte>.Empty;
                                        headerValid = true;
                                    }
                                    else if (dataPtr != 0)
                                    {
                                        // Perf: silent interfaces never reach _AllocatePayload, retaining zero slab
                                        // bytes.
                                        payload = _AllocatePayload(capturedLength);
                                        new ReadOnlySpan<byte>((void*)dataPtr, capturedLength).CopyTo(payload.Span);
                                        headerValid = true;
                                    }
                                }
                                else
                                {
                                    oversized = true;
                                }
                            }
                        }

                        if (((_ReadFrames + 1) & _StatsPollMask) == 0)
                        {
                            _PollAllStatsInsideGate();
                        }

                        break;
                    }

                    if (rc == 0)
                    {
                        continue;
                    }

                    if (rc == -2)
                    {
                        _PollSlotStatsInsideGate(slot);
                        if (cancellationToken.IsCancellationRequested || Volatile.Read(ref _StopRequested) != 0)
                        {
                            outcome = -2;
                            break;
                        }

                        slot.Active = false;
                        _ActiveSlotCount--;
                        if (_ActiveSlotCount <= 0)
                        {
                            outcome = -2;
                            break;
                        }

                        continue;
                    }

                    // Single adapter fault (for example unplugged USB NIC): deactivate only this slot and report
                    // outside _NativeGate.
                    nativeError = _Native.GetError(slot.Handle);
                    _PollSlotStatsInsideGate(slot);
                    slot.Active = false;
                    _ActiveSlotCount--;
                    _NextSlotIndex = (slotIndex + 1) % count;
                    outcome = -1;
                    break;
                }
            }
            finally
            {
                _NativeGate.Exit(in gateToken);
            }

            if (outcome == 1 && headerValid)
            {
                if (_NextFrameId > ArrayIndexIdRange.MaxValue)
                {
                    _ReleaseCancelRegistration();
                    Volatile.Write(ref _Exhausted, 1);
                    Volatile.Write(ref _State, _StateStopped);
                    throw new InvalidOperationException("Frame ID limit exceeded.");
                }

                _ReportCutAtSnapLength(capturedLength, originalLength);
                FrameId frameId = new(_NextFrameId++);
                _ = Interlocked.Increment(ref _ReadFrames);
                return Frame.Create(frameId, timestamp, payload, slotLinkType, slotInterfaceId, registry).Value;
            }

            if (outcome == 1)
            {
                _ = Interlocked.Increment(ref _ErrorCount);
                _ = Interlocked.Increment(ref _SkippedFrames);
                string errorMessage = oversized
                    ? LiveLimits.SnapLength.HitMessage(
                        Invariant($"Captured packet length is {capturedLength} bytes"),
                        _SnapLimit)
                    : "Malformed native capture packet header.";

                FrameSkipped?.Invoke(this, new FrameReadErrorEventArgs
                {
                    FrameIndex = _NextFrameId,
                    Kind = FrameReadErrorKind.MalformedHeader,
                    Message = errorMessage,
                });

                if (Volatile.Read(ref _Disposed) != 0)
                {
                    return null;
                }

                if (ErrorTolerance == ErrorToleranceMode.Strict)
                {
                    _ReleaseCancelRegistration();
                    Volatile.Write(ref _Exhausted, 1);
                    Volatile.Write(ref _State, _StateStopped);
                    return null;
                }

                continue;
            }

            if (outcome == -1)
            {
                _ = Interlocked.Increment(ref _ErrorCount);
                _ = Interlocked.Increment(ref _SkippedFrames);
                string cleanErr = InterfaceSanitizer.SanitizeText(nativeError)
                    ?? "Native live capture read failed.";

                FrameSkipped?.Invoke(this, new FrameReadErrorEventArgs
                {
                    FrameIndex = _NextFrameId,
                    Kind = FrameReadErrorKind.Other,
                    Message = cleanErr,
                });

                if (Volatile.Read(ref _Disposed) != 0)
                {
                    return null;
                }

                if (ErrorTolerance == ErrorToleranceMode.Strict || _ActiveSlotCount <= 0)
                {
                    _ReleaseCancelRegistration();
                    Volatile.Write(ref _Exhausted, 1);
                    Volatile.Write(ref _State, _StateStopped);
                    return null;
                }

                continue;
            }

            if (outcome == -2)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    _ThrowCanceled(cancellationToken);
                }

                _ReleaseCancelRegistration();
                Volatile.Write(ref _Exhausted, 1);
                Volatile.Write(ref _State, _StateStopped);
                return null;
            }

            // Full sweep saw only idle handles (rc == 0): check cancellation and bounds, poll stats at most once per
            // ReadTimeout, and wait up to 1 ms on the stop/cancel-signaled slim event (zero WaitHandle allocation).
            if (cancellationToken.IsCancellationRequested)
            {
                _ThrowCanceled(cancellationToken);
            }

            if (Volatile.Read(ref _StopRequested) != 0 || _IsBoundReached())
            {
                _PollStatsWithGate();
                _ReleaseCancelRegistration();
                Volatile.Write(ref _Exhausted, 1);
                Volatile.Write(ref _State, _StateStopped);
                return null;
            }

            long nowTs = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(_LastIdleStatsPollTimestamp, nowTs) >= _Options.ReadTimeout)
            {
                _LastIdleStatsPollTimestamp = nowTs;
                _PollStatsWithGate();
            }

            _ = _IdleWaitEvent.Wait(1, CancellationToken.None);
            if (cancellationToken.IsCancellationRequested)
            {
                _ThrowCanceled(cancellationToken);
            }
        }
    }

    #endregion

    #region Stop and disposal

    /// <summary>Requests a clean stop from any thread, waking any blocked <see cref="NextFrame"/> call via
    /// <c>pcap_breakloop</c>.</summary>
    public void Stop()
    {
        Volatile.Write(ref _StopRequested, 1);
        _IdleWaitEvent.Set();
        _SignalBreakLoop();
    }

    /// <summary>Stops capture and releases every owned native <c>pcap_t</c> handle once no native section is
    /// active.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) != 0)
        {
            return;
        }

        Volatile.Write(ref _StopRequested, 1);
        Volatile.Write(ref _State, _StateStopped);
        Volatile.Write(ref _Registry, null);
        _IdleWaitEvent.Set();
        _ReleaseCancelRegistration();

        // Wake any blocking pcap_next_ex before closing the gate, then wait for all native sections to drain.
        _SignalBreakLoop();
        _NativeGate.Close();
        for (int i = 0; i < _Slots.Length; i++)
        {
            _Native.Close(_Slots[i].Handle);
        }
    }

    #endregion

    #region Internal helpers

    /// <summary>Validates <see cref="LiveSourceOptions.CaptureFilter"/> against <c>live.maxFilterLength</c> before
    /// opening handles.</summary>
    private static bool _TryValidateFilterLimit(
        LiveSourceOptions effective,
        out string? filter,
        out bool hasFilter,
        out int filterUtf8Length,
        [NotNullWhen(false)] out LiveCaptureError? error)
    {
        filter = effective.CaptureFilter;
        hasFilter = !string.IsNullOrWhiteSpace(filter);
        filterUtf8Length = 0;
        if (hasFilter)
        {
            if (filter!.Contains('\0')) // Invariant: hasFilter verified non-null.
            {
                error = new LiveCaptureError(
                    LiveCaptureErrorCode.InvalidFilter,
                    "Capture filter must not contain NUL characters.");
                return false;
            }

            filterUtf8Length = Encoding.UTF8.GetByteCount(filter);
            LimitValue maxFilterLimit = effective.MaxFilterLength;
            if (!maxFilterLimit.IsOff && filterUtf8Length > maxFilterLimit.Ceiling)
            {
                string hitMessage = LiveLimits.MaxFilterLength.HitMessage(
                    Invariant($"Capture filter length is {filterUtf8Length} bytes"),
                    maxFilterLimit);
                error = new LiveCaptureError(LiveCaptureErrorCode.LimitExceeded, hitMessage);
                return false;
            }
        }

        error = null;
        return true;
    }

    /// <summary>Allocates a payload buffer of <paramref name="capturedLength"/> bytes, lazily creating
    /// <see cref="_Slabs"/> on the first slab-eligible frame so silent captures retain zero slab bytes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Memory<byte> _AllocatePayload(int capturedLength)
    {
        if (_FrameSlabSize <= 0 || capturedLength > (_FrameSlabSize >> 2))
        {
            return GC.AllocateUninitializedArray<byte>(capturedLength);
        }

        _Slabs ??= new FrameSlabAllocator(_FrameSlabSize);
        return _Slabs.Allocate(capturedLength);
    }

    /// <summary>Releases any cancellation registration, transitions to stopped, and throws
    /// <see cref="OperationCanceledException"/>.</summary>
    [DoesNotReturn]
    private void _ThrowCanceled(CancellationToken cancellationToken)
    {
        _ReleaseCancelRegistration();
        Volatile.Write(ref _Exhausted, 1);
        Volatile.Write(ref _State, _StateStopped);
        cancellationToken.ThrowIfCancellationRequested();
        throw new OperationCanceledException(cancellationToken);
    }

    /// <summary>
    /// Ensures <see cref="_CancelRegistration"/> is bound to <paramref name="cancellationToken"/> when cancelable,
    /// reusing the existing registration when consecutive <see cref="NextFrame"/> calls pass the same token.
    /// </summary>
    /// <param name="cancellationToken">Token supplied to <see cref="NextFrame"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _EnsureCancelRegistration(CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled)
        {
            if (Volatile.Read(ref _HasRegisteredToken) != 0)
            {
                _ReleaseCancelRegistration();
            }

            return;
        }

        _EnsureCancelRegistrationSlow(cancellationToken);
    }

    /// <summary>Checks and swaps <see cref="_CancelRegistration"/> under <see cref="_CancelRegLock"/> so concurrent
    /// <see cref="Dispose"/> never races on <see cref="_RegisteredToken"/>.</summary>
    /// <param name="cancellationToken">Cancelable token to bind.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void _EnsureCancelRegistrationSlow(CancellationToken cancellationToken)
    {
        CancellationTokenRegistration previous;
        lock (_CancelRegLock)
        {
            if (cancellationToken == _RegisteredToken && Volatile.Read(ref _Disposed) == 0)
            {
                return;
            }

            previous = _CancelRegistration;
            if (Volatile.Read(ref _Disposed) != 0)
            {
                _RegisteredToken = default;
                _CancelRegistration = default;
                Volatile.Write(ref _HasRegisteredToken, 0);
            }
            else
            {
                _RegisteredToken = cancellationToken;
                Volatile.Write(ref _HasRegisteredToken, 1);
                _CancelRegistration = cancellationToken.UnsafeRegister(
                    static state =>
                    {
                        LiveSource self = (LiveSource)state!; // Invariant: state is always this LiveSource.
                        self._IdleWaitEvent.Set();
                        self._SignalBreakLoop();
                    },
                    this);
            }
        }

        previous.Dispose();
    }

    /// <summary>Releases any active <see cref="_CancelRegistration"/> so a long-lived
    /// <see cref="CancellationTokenSource"/> never roots this source.</summary>
    private void _ReleaseCancelRegistration()
    {
        CancellationTokenRegistration previous;
        lock (_CancelRegLock)
        {
            previous = _CancelRegistration;
            _RegisteredToken = default;
            _CancelRegistration = default;
            Volatile.Write(ref _HasRegisteredToken, 0);
        }

        previous.Dispose();
    }

    /// <summary>Checks whether <see cref="LiveSourceOptions.MaxFrames"/> or <see cref="LiveSourceOptions.MaxDuration"/>
    /// has been reached.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _IsBoundReached()
    {
        if (_Options.MaxFrames > 0 && Volatile.Read(ref _ReadFrames) >= _Options.MaxFrames)
        {
            return true;
        }

        if (_Options.MaxDuration is { } maxDuration && Stopwatch.GetElapsedTime(_StartTimestamp) >= maxDuration)
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Counts a frame that the kernel cut at the snapshot length and reports the first cut of the capture through
    /// <see cref="FrameSkipped"/> with the <c>live.snapLength</c> hit sentence. Runs outside <see cref="_NativeGate"/>.
    /// </summary>
    /// <param name="capturedLength">Bytes the kernel copied (<c>caplen</c>).</param>
    /// <param name="originalLength">Bytes the packet had on the wire (<c>len</c>).</param>
    /// <remarks>
    /// The kernel never copies more than <c>pcap_set_snaplen</c> allows, so a longer packet arrives as its prefix. The
    /// frame is
    /// still delivered (its headers are usually intact), but the cut must not be silent: every cut is counted in
    /// <see cref="TruncatedFrameCount"/>, and only the first raises the event so a capture of large segments does not
    /// flood
    /// the subscriber. Rejected: skipping cut frames (loses the headers people capture for) and one event per cut
    /// (floods).
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _ReportCutAtSnapLength(int capturedLength, int originalLength)
    {
        if (originalLength <= capturedLength || Interlocked.Increment(ref _TruncatedFrames) != 1)
        {
            return;
        }

        LimitValue reportedLimit = _SnapLimit.IsOff
            ? LimitValue.Of(_ConfiguredSnapLen)
            : _SnapLimit;
        FrameSkipped?.Invoke(this, new FrameReadErrorEventArgs
        {
            FrameIndex = _NextFrameId,
            Kind = FrameReadErrorKind.Other,
            Message = LiveLimits.SnapLength.HitMessage(
                Invariant($"A captured packet had {originalLength} bytes on the wire and was cut to {capturedLength} bytes"),
                reportedLimit),
        });
    }

    /// <summary>Checks whether a non-null header pointer decodes cleanly with zero captured bytes (permitting a null
    /// data pointer).</summary>
    private bool _TryDecodeZeroLength(nint hdrPtr, bool nanoPrecision)
    {
        ReadOnlySpan<byte> hdrSpan = new((void*)hdrPtr, _HeaderByteLength);
        return PcapPacketHeaderDecoder.TryDecode(hdrSpan, _HeaderLayout, nanoPrecision, out _, out int capLen, out _)
            && capLen == 0;
    }

    /// <summary>Signals <c>pcap_breakloop</c> across all owned handles inside <see cref="_NativeGate"/> when still
    /// open.</summary>
    private void _SignalBreakLoop()
    {
        if (!_NativeGate.TryEnter(out ReaderGateToken token))
        {
            return;
        }

        try
        {
            for (int i = 0; i < _Slots.Length; i++)
            {
                _Native.BreakLoop(_Slots[i].Handle);
            }
        }
        finally
        {
            _NativeGate.Exit(in token);
        }
    }

    /// <summary>Acquires <see cref="_NativeGate"/> briefly to poll final kernel drop counters across all handles before
    /// ending capture.</summary>
    private void _PollStatsWithGate()
    {
        if (!_NativeGate.TryEnter(out ReaderGateToken token))
        {
            return;
        }

        try
        {
            _PollAllStatsInsideGate();
        }
        finally
        {
            _NativeGate.Exit(in token);
        }
    }

    /// <summary>Polls <c>pcap_stats</c> across every slot in <see cref="_Slots"/> while holding
    /// <see cref="_NativeGate"/>.</summary>
    private void _PollAllStatsInsideGate()
    {
        for (int i = 0; i < _Slots.Length; i++)
        {
            _PollSlotStatsInsideGate(_Slots[i]);
        }
    }

    /// <summary>
    /// Queries <c>pcap_stats</c> on <paramref name="slot"/> while the caller holds <see cref="_NativeGate"/> and
    /// accumulates
    /// 32-bit unsigned deltas into monotonic 64-bit <see cref="_KernelDrops"/> and <see cref="_InterfaceDrops"/>.
    /// </summary>
    private void _PollSlotStatsInsideGate(LiveHandleSlot slot)
    {
        if (!_Native.TryGetStats(slot.Handle, out NativePcapStats stats))
        {
            return;
        }

        if (!slot.HasStatsBaseline)
        {
            slot.HasStatsBaseline = true;
            slot.LastRawDrops = stats.Dropped;
            slot.LastRawInterfaceDrops = stats.InterfaceDropped;
            if (stats.Dropped != 0)
            {
                _ = Interlocked.Add(ref _KernelDrops, stats.Dropped);
            }

            if (stats.InterfaceDropped != 0)
            {
                _ = Interlocked.Add(ref _InterfaceDrops, stats.InterfaceDropped);
            }

            return;
        }

        // Unsigned 32-bit wrap-around-safe delta: (new - old) mod 2^32 handles 4 GiB-packet counter rollovers cleanly.
        uint dropDelta = unchecked(stats.Dropped - slot.LastRawDrops);
        slot.LastRawDrops = stats.Dropped;
        if (dropDelta != 0)
        {
            _ = Interlocked.Add(ref _KernelDrops, dropDelta);
        }

        uint ifDropDelta = unchecked(stats.InterfaceDropped - slot.LastRawInterfaceDrops);
        slot.LastRawInterfaceDrops = stats.InterfaceDropped;
        if (ifDropDelta != 0)
        {
            _ = Interlocked.Add(ref _InterfaceDrops, ifDropDelta);
        }
    }

    /// <summary>Encodes <paramref name="filter"/> into a rented null-terminated UTF-8 buffer and applies it to
    /// <paramref name="handle"/>.</summary>
    private static bool _TryCompileAndApplyFilter(
        IPcapNative native,
        nint handle,
        string filter,
        int utf8ByteCount,
        [NotNullWhen(false)] out string? errorMessage)
    {
        byte[] rented = ArrayPool<byte>.Shared.Rent(utf8ByteCount + 1);
        try
        {
            int written = Encoding.UTF8.GetBytes(filter, rented);
            rented[written] = 0;
            return native.TryApplyFilter(handle, rented.AsSpan(0, written + 1), out errorMessage);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Maps a negative <c>pcap_activate</c> return status to a structured
    /// <see cref="LiveCaptureError"/>.</summary>
    private static LiveCaptureError _MapActivationError(int status, string? nativeError, string selector)
    {
        if (status is _PcapErrorPermDenied or _PcapErrorPromiscPermDenied)
        {
            return new LiveCaptureError(LiveCaptureErrorCode.PermissionDenied, InterfaceDiscovery.BuildPermissionHint(
                nativeError));
        }

        if (status == _PcapErrorNoSuchDevice)
        {
            string shown = InterfaceSanitizer.SanitizeText(selector)
                ?? InterfaceSanitizer.InvalidFallback;
            return new LiveCaptureError(LiveCaptureErrorCode.InterfaceNotFound, Invariant($"Capture interface '{shown}' was not found."));
        }

        string clean = InterfaceSanitizer.SanitizeText(nativeError)
            ?? Invariant($"pcap_activate failed with status {status}.");
        return new LiveCaptureError(LiveCaptureErrorCode.ActivationFailed, clean);
    }

    #endregion
}
