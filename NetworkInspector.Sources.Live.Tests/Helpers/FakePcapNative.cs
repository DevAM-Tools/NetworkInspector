// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests.Helpers;

/// <summary>Deterministic empty <see cref="IOsNetworkInterfaceProvider"/> shared across in-memory live-capture
/// tests.</summary>
internal sealed class EmptyOsNetworkInterfaceProvider : IOsNetworkInterfaceProvider
{
    /// <summary>Shared stateless instance returning an empty adapter list.</summary>
    internal static EmptyOsNetworkInterfaceProvider Instance { get; } = new();

    /// <inheritdoc/>
    public IReadOnlyList<OsAdapterSnapshot> GetAdapters() => [];
}

/// <summary>One scripted <c>pcap_next_ex</c> outcome yielded by <see cref="FakePcapNative"/>.</summary>
/// <param name="ReturnCode"><c>1</c> packet, <c>0</c> timeout, <c>-1</c> error, <c>-2</c> breakloop/EOF.</param>
/// <param name="HeaderBytes">Raw OS-ABI <c>pcap_pkthdr</c> bytes when <paramref name="ReturnCode"/> is
/// <c>1</c>.</param>
/// <param name="PayloadBytes">Raw packet bytes when <paramref name="ReturnCode"/> is <c>1</c>.</param>
/// <param name="ErrorMessage">Native error message returned by <c>GetError</c> when <paramref name="ReturnCode"/> is
/// <c>-1</c>.</param>
/// <param name="StatsAfter">Optional <see cref="NativePcapStats"/> snapshot applied when this step is
/// delivered.</param>
internal sealed record FakePacketStep(
    int ReturnCode,
    byte[]? HeaderBytes = null,
    byte[]? PayloadBytes = null,
    string? ErrorMessage = null,
    NativePcapStats? StatsAfter = null);

/// <summary>Per-device scripted behavior and recorded state for multi-handle <c>any</c> capture tests.</summary>
internal sealed class FakeDeviceBehavior
{
    /// <summary>Scripted steps dequeued by <see cref="FakePcapNative.NextEx"/> for handles opened on this
    /// device.</summary>
    public ConcurrentQueue<FakePacketStep> Steps { get; } = new();

    /// <summary>Optional failure returned by <see cref="FakePcapNative.Create"/>.</summary>
    public string? CreateError { get; set; }

    /// <summary>Return value of <see cref="FakePcapNative.Activate"/> (<c>0</c> = success, <c>&lt; 0</c> =
    /// error).</summary>
    public int ActivateResult { get; set; }

    /// <summary>Error string returned by <see cref="FakePcapNative.GetError"/> when activation fails.</summary>
    public string? ActivateError { get; set; }

    /// <summary>Native <c>DLT_*</c> code returned by <see cref="FakePcapNative.DataLink"/> (default <c>1</c> =
    /// Ethernet).</summary>
    public int DataLinkValue { get; set; } = 1;

    /// <summary>Optional BPF compiler failure returned by <see cref="FakePcapNative.TryApplyFilter"/>.</summary>
    public string? FilterError { get; set; }

    /// <summary>When <see langword="true"/>, empty <see cref="Steps"/> returns <c>0</c> (idle timeout) instead of
    /// <c>-2</c>.</summary>
    public bool TimeoutWhenEmpty { get; set; }

    /// <summary>Current cumulative <see cref="NativePcapStats"/> returned for this device.</summary>
    public NativePcapStats CurrentStats { get; set; }

    /// <summary>Last kernel buffer size passed to <see cref="FakePcapNative.SetBufferSize"/> on this device.</summary>
    public int RecordedBufferSize { get; internal set; }

    /// <summary>Last non-blocking flag set on this device.</summary>
    public bool RecordedNonBlock { get; internal set; }

    /// <summary>Number of handles created for this device.</summary>
    public int CreatedCount { get; internal set; }

    /// <summary>Number of handles closed for this device.</summary>
    public int ClosedCount { get; internal set; }
}

/// <summary>
/// Deterministic, 100% in-memory <see cref="IPcapNative"/> test double. Never loads host libraries, never opens host
/// network adapters, and never captures real host or <c>localhost</c> packets.
/// Thread-safety: supports concurrent <see cref="NextEx"/>, <see cref="TryGetStats"/>, <see cref="BreakLoop"/>, and
/// <see cref="Close"/> calls and tracks whether <see cref="Close"/> ever overlapped an active native call.
/// </summary>
internal sealed unsafe class FakePcapNative : IPcapNative, IDisposable
{
    #region Configuration and state

    /// <summary>Per-handle runtime state tracked inside <see cref="FakePcapNative"/>.</summary>
    /// <param name="deviceName">Device name passed to <see cref="Create"/>.</param>
    /// <param name="behavior">Optional per-device configuration.</param>
    private sealed class FakeHandleState(string deviceName, FakeDeviceBehavior? behavior)
    {
        /// <summary>Device name passed when opening this handle.</summary>
        public string DeviceName { get; } = deviceName;

        /// <summary>Optional per-device behavior associated with this handle.</summary>
        public FakeDeviceBehavior? Behavior { get; set; } = behavior;

        /// <summary>Last kernel buffer size passed to <see cref="SetBufferSize"/> on this handle.</summary>
        public int RecordedBufferSize { get; set; }

        /// <summary>Last non-blocking flag passed to <see cref="TrySetNonBlock"/> on this handle.</summary>
        public bool RecordedNonBlock { get; set; }

        /// <summary>Non-zero once <see cref="BreakLoop"/> was called on this handle.</summary>
        public int BreakLoopCalled;

        /// <summary>Non-zero once <see cref="Close"/> was called on this handle.</summary>
        public int Closed;

        /// <summary>Most recent error string associated with this handle.</summary>
        public string LastError { get; set; } = "No error";
    }

    private readonly ConcurrentQueue<FakePacketStep> _Steps = new();
    private readonly Dictionary<string, FakeDeviceBehavior> _DeviceBehaviors = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<nint, FakeHandleState> _Handles = new();
    private readonly List<GCHandle> _PinnedHandles = [];
    private readonly Lock _PinLock = new();
    private long _NextHandle = 100;
    private int _ActiveNativeCalls;
    private int _CloseCount;
    private int _BreakLoopCount;
    private int _CloseOverlappedActiveCall;
    private string _LastError = "No error";
    private NativePcapStats _CurrentStats;
    private nint _RepeatingHeaderPtr;
    private nint _RepeatingPayloadPtr;
    private bool _HasRepeatingPacket;

    /// <summary>Returns or creates per-device scripted behavior for <paramref name="deviceName"/>.</summary>
    /// <param name="deviceName">Exact native device name.</param>
    /// <returns>Mutable <see cref="FakeDeviceBehavior"/> bound to <paramref name="deviceName"/>.</returns>
    public FakeDeviceBehavior ConfigureDevice(string deviceName)
    {
        ArgumentNullException.ThrowIfNull(deviceName);
        lock (_PinLock)
        {
            if (!_DeviceBehaviors.TryGetValue(deviceName, out FakeDeviceBehavior? behavior))
            {
                behavior = new();
                foreach (FakeHandleState existing in _Handles.Values)
                {
                    if (string.Equals(existing.DeviceName, deviceName, StringComparison.Ordinal))
                    {
                        existing.Behavior = behavior;
                        behavior.CreatedCount++;
                        behavior.RecordedBufferSize = existing.RecordedBufferSize;
                        behavior.RecordedNonBlock = existing.RecordedNonBlock;
                        if (Volatile.Read(ref existing.Closed) != 0)
                        {
                            behavior.ClosedCount++;
                        }
                    }
                }

                _DeviceBehaviors[deviceName] = behavior;
            }

            return behavior;
        }
    }

    /// <summary>Whether <see cref="TrySetNonBlock"/> succeeds when called.</summary>
    public bool SupportsNonBlock { get; set; } = true;

    /// <summary>Creates a deterministic Ethernet <see cref="LiveInterfaceInfo"/> for unit tests.</summary>
    /// <param name="name">Device name, selector, and UI name.</param>
    /// <param name="description">Optional adapter description.</param>
    /// <param name="speed">Optional link speed in bits per second.</param>
    /// <returns>Synthetic <see cref="LiveInterfaceInfo"/> with RFC 5737 test IPv4 address.</returns>
    internal static LiveInterfaceInfo SampleInterface(
        string name = "eth0",
        string? description = "Virtual NIC",
        ulong? speed = 1_000_000_000UL) =>
        new(name, name, name, description, null, ["192.0.2.10"], false, true, speed);

    /// <summary>Builds a 24-byte little-endian Linux LP64 <c>pcap_pkthdr</c> byte array.</summary>
    /// <param name="sec">UTC seconds since Unix epoch.</param>
    /// <param name="usec">Sub-second microseconds or nanoseconds.</param>
    /// <param name="capLen">Captured payload length in bytes.</param>
    /// <param name="origLen">Original on-wire length in bytes; defaults to <paramref name="capLen"/>.</param>
    /// <returns>24-byte header buffer matching <see cref="PcapHeaderLayout.LinuxLp64"/>.</returns>
    internal static byte[] LinuxHeader(long sec, long usec, uint capLen, uint? origLen = null)
    {
        byte[] hdr = new byte[24];
        BinaryPrimitives.WriteInt64LittleEndian(hdr.AsSpan(0, 8), sec);
        BinaryPrimitives.WriteInt64LittleEndian(hdr.AsSpan(8, 8), usec);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr.AsSpan(16, 4), capLen);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr.AsSpan(20, 4), origLen ?? capLen);
        return hdr;
    }

    /// <inheritdoc/>
    public PcapHeaderLayout HeaderLayout { get; set; } = PcapHeaderLayout.LinuxLp64;

    /// <inheritdoc/>
    public bool IsAvailable { get; set; } = true;

    /// <inheritdoc/>
    public string? UnavailableReason { get; set; }

    /// <summary>Devices returned by <see cref="TryFindAllDevs"/>.</summary>
    public List<NativePcapDevice> Devices { get; } = [];

    /// <summary>Optional failure message returned by <see cref="TryFindAllDevs"/>.</summary>
    public string? FindAllDevsError { get; set; }

    /// <summary>Optional failure message returned by <see cref="Create"/>.</summary>
    public string? CreateError { get; set; }

    /// <summary>Return value of <see cref="Activate"/> (<c>0</c> = success, <c>&lt; 0</c> = error).</summary>
    public int ActivateResult { get; set; }

    /// <summary>Error string returned by <see cref="GetError"/> when <see cref="Activate"/> fails.</summary>
    public string? ActivateError { get; set; }

    /// <summary>Value returned by <see cref="DataLink"/> (default <c>1</c> = <c>DLT_EN10MB</c>).</summary>
    public int DataLinkValue { get; set; } = 1;

    /// <summary>Value returned by <see cref="DltToLinkType"/> (default <c>-1</c> = exercise managed
    /// fallback).</summary>
    public int NativeDltToLinkTypeValue { get; set; } = -1;

    /// <summary>Whether <see cref="TryEnableNanoPrecision"/> succeeds.</summary>
    public bool SupportsNanoPrecision { get; set; } = true;

    /// <summary>Optional override for <see cref="IsNanoPrecisionActive"/> (simulates <c>pcap_get_tstamp_precision</c>
    /// reporting microsecond fallback after activation).</summary>
    public bool? ActiveNanoPrecisionOverride { get; set; }

    /// <summary>Number of times <see cref="TryGetStats"/> was invoked across all handles.</summary>
    public int GetStatsCallCount => Volatile.Read(ref _GetStatsCallCount);

    private int _GetStatsCallCount;

    /// <summary>Optional compiler failure returned by <see cref="TryApplyFilter"/>.</summary>
    public string? FilterError { get; set; }

    /// <summary>When <see langword="true"/>, empty queue returns timeout (<c>0</c>) instead of <c>-2</c> until
    /// <see cref="BreakLoop"/>.</summary>
    public bool TimeoutWhenEmpty { get; set; }

    /// <summary>Optional barrier signalled when <see cref="NextEx"/> enters and waits until
    /// <see cref="BreakLoop"/>.</summary>
    public ManualResetEventSlim? BlockNextExUntilBreakLoop { get; set; }

    /// <summary>Optional event set once <see cref="NextEx"/> has entered its blocking section.</summary>
    public ManualResetEventSlim? NextExEntered { get; set; }

    /// <summary>Last device name passed to <see cref="Create"/>.</summary>
    public string? LastCreatedDevice { get; private set; }

    /// <summary>Last configured snapshot length.</summary>
    public int LastSnapLen { get; private set; }

    /// <summary>Last configured kernel buffer size.</summary>
    public int LastBufferSize { get; private set; }

    /// <summary>Last configured timeout in milliseconds.</summary>
    public int LastTimeoutMs { get; private set; }

    /// <summary>Last configured promiscuous setting.</summary>
    public bool LastPromiscuous { get; private set; }

    /// <summary>Last configured immediate-mode setting.</summary>
    public bool LastImmediateMode { get; private set; }

    /// <summary>Last compiled BPF filter string, or <see langword="null"/> if none was compiled.</summary>
    public string? LastAppliedFilter { get; private set; }

    /// <summary>Number of times <see cref="TryApplyFilter"/> was invoked.</summary>
    public int FilterApplyCallCount { get; private set; }

    /// <summary>Number of times <see cref="BreakLoop"/> was called.</summary>
    public int BreakLoopCount => Volatile.Read(ref _BreakLoopCount);

    /// <summary>Number of times <see cref="Close"/> was called.</summary>
    public int CloseCount => Volatile.Read(ref _CloseCount);

    /// <summary>Whether <see cref="Close"/> ever ran while <see cref="NextEx"/> or <see cref="TryGetStats"/> was
    /// active.</summary>
    public bool CloseOverlappedActiveCall => Volatile.Read(ref _CloseOverlappedActiveCall) != 0;

    /// <summary>Enqueues a scripted packet or control step for <see cref="NextEx"/>.</summary>
    public void EnqueueStep(FakePacketStep step) => _Steps.Enqueue(step);

    /// <summary>Enqueues one valid packet encoded in the configured <see cref="HeaderLayout"/>.</summary>
    public void EnqueuePacket(
        long seconds,
        long subseconds,
        byte[] payload,
        int? overrideCapLen = null,
        int? overrideOrigLen = null,
        NativePcapStats? statsAfter = null)
    {
        byte[] header = BuildHeader(
            HeaderLayout,
            seconds,
            subseconds,
            (uint)(overrideCapLen ?? payload.Length),
            (uint)(overrideOrigLen ?? payload.Length));
        _Steps.Enqueue(new FakePacketStep(1, header, payload, StatsAfter: statsAfter));
    }

    /// <summary>Optional action executed on each <see cref="NextEx"/> call (for spin/yield pacing in race
    /// tests).</summary>
    public Action? OnNextEx { get; set; }

    /// <summary>Updates the cumulative <see cref="NativePcapStats"/> returned by <see cref="TryGetStats"/>.</summary>
    public void SetStats(NativePcapStats stats) => _CurrentStats = stats;

    /// <summary>
    /// Pins <paramref name="headerBytes"/> and <paramref name="payloadBytes"/> once so subsequent empty-queue
    /// <see cref="NextEx"/> calls deliver them with zero managed allocations.
    /// </summary>
    public void SetRepeatingPacket(byte[] headerBytes, byte[] payloadBytes)
    {
        _RepeatingHeaderPtr = _Pin(headerBytes);
        _RepeatingPayloadPtr = _Pin(payloadBytes);
        _HasRepeatingPacket = true;
    }

    /// <summary>Builds a raw binary <c>pcap_pkthdr</c> buffer matching <paramref name="layout"/>.</summary>
    public static byte[] BuildHeader(
        PcapHeaderLayout layout,
        long seconds,
        long subseconds,
        uint capLen,
        uint origLen,
        uint macOsPadWord = 0xDEAD_BEEFu)
    {
        if (layout == PcapHeaderLayout.WindowsLlp64)
        {
            byte[] buf = new byte[16];
            MemoryMarshal.Write(buf.AsSpan(0, 4), (int)seconds);
            MemoryMarshal.Write(buf.AsSpan(4, 4), (int)subseconds);
            MemoryMarshal.Write(buf.AsSpan(8, 4), capLen);
            MemoryMarshal.Write(buf.AsSpan(12, 4), origLen);
            return buf;
        }

        byte[] buf64 = new byte[24];
        MemoryMarshal.Write(buf64.AsSpan(0, 8), seconds);
        if (layout == PcapHeaderLayout.MacOsDarwinLp64)
        {
            MemoryMarshal.Write(buf64.AsSpan(8, 4), (int)subseconds);
            MemoryMarshal.Write(buf64.AsSpan(12, 4), macOsPadWord);
        }
        else
        {
            MemoryMarshal.Write(buf64.AsSpan(8, 8), subseconds);
        }

        MemoryMarshal.Write(buf64.AsSpan(16, 4), capLen);
        MemoryMarshal.Write(buf64.AsSpan(20, 4), origLen);
        return buf64;
    }

    #endregion

    #region IPcapNative implementation

    /// <inheritdoc/>
    public bool TryFindAllDevs(
        int maxDevices,
        [NotNullWhen(true)] out List<NativePcapDevice>? devices,
        [NotNullWhen(false)] out string? errorMessage,
        out bool limitExceeded)
    {
        devices = null;
        errorMessage = null;
        limitExceeded = false;

        if (!IsAvailable)
        {
            errorMessage = UnavailableReason ?? "Native library unavailable.";
            return false;
        }

        if (FindAllDevsError is not null)
        {
            errorMessage = FindAllDevsError;
            return false;
        }

        if (Devices.Count > maxDevices)
        {
            limitExceeded = true;
            errorMessage = "Device list exceeds maxDevices.";
            return false;
        }

        devices = [.. Devices];
        return true;
    }

    /// <inheritdoc/>
    public nint Create(string deviceName, out string? errorMessage)
    {
        LastCreatedDevice = deviceName;
        if (!IsAvailable)
        {
            errorMessage = UnavailableReason
                ?? "Native library unavailable.";
            return 0;
        }

        FakeDeviceBehavior? behavior;
        lock (_PinLock)
        {
            _ = _DeviceBehaviors.TryGetValue(deviceName, out behavior);
        }

        if (behavior?.CreateError is not null)
        {
            errorMessage = behavior.CreateError;
            return 0;
        }

        if (CreateError is not null)
        {
            errorMessage = CreateError;
            return 0;
        }

        nint handle = (nint)Interlocked.Increment(ref _NextHandle);
        if (behavior is not null)
        {
            behavior.CreatedCount++;
        }

        _Handles[handle] = new FakeHandleState(deviceName, behavior);
        errorMessage = null;
        return handle;
    }

    /// <inheritdoc/>
    public int SetSnapLen(nint handle, int snapLen)
    {
        LastSnapLen = snapLen;
        return 0;
    }

    /// <inheritdoc/>
    public int SetPromisc(nint handle, bool promiscuous)
    {
        LastPromiscuous = promiscuous;
        return 0;
    }

    /// <inheritdoc/>
    public int SetTimeout(nint handle, int timeoutMs)
    {
        LastTimeoutMs = timeoutMs;
        return 0;
    }

    /// <inheritdoc/>
    public int SetBufferSize(nint handle, int bufferBytes)
    {
        LastBufferSize = bufferBytes;
        if (_Handles.TryGetValue(handle, out FakeHandleState? state))
        {
            state.RecordedBufferSize = bufferBytes;
            if (state.Behavior is not null)
            {
                state.Behavior.RecordedBufferSize = bufferBytes;
            }
        }

        return 0;
    }

    /// <inheritdoc/>
    public int SetImmediateMode(nint handle, bool immediate)
    {
        LastImmediateMode = immediate;
        return 0;
    }

    /// <inheritdoc/>
    public bool TryEnableNanoPrecision(nint handle) => SupportsNanoPrecision;

    /// <inheritdoc/>
    public bool IsNanoPrecisionActive(nint handle, bool requestedNano) =>
        ActiveNanoPrecisionOverride
            ?? requestedNano;

    /// <summary>Configures non-blocking mode on <paramref name="handle"/>.</summary>
    /// <param name="handle">Opened native handle.</param>
    /// <param name="nonBlocking">Requested non-blocking mode.</param>
    /// <param name="errorMessage">Optional error diagnostic when unsupported.</param>
    /// <returns><see langword="true"/> when supported.</returns>
    public bool TrySetNonBlock(nint handle, bool nonBlocking, out string? errorMessage)
    {
        if (!SupportsNonBlock)
        {
            errorMessage = "pcap_setnonblock unavailable";
            return false;
        }

        if (_Handles.TryGetValue(handle, out FakeHandleState? state))
        {
            state.RecordedNonBlock = nonBlocking;
            if (state.Behavior is not null)
            {
                state.Behavior.RecordedNonBlock = nonBlocking;
            }
        }

        errorMessage = null;
        return true;
    }

    /// <inheritdoc/>
    public int Activate(nint handle)
    {
        if (_Handles.TryGetValue(handle, out FakeHandleState? state) && state.Behavior is { } behavior)
        {
            if (behavior.ActivateResult < 0 && behavior.ActivateError is not null)
            {
                state.LastError = behavior.ActivateError;
                _LastError = behavior.ActivateError;
            }

            return behavior.ActivateResult;
        }

        if (ActivateResult < 0 && ActivateError is not null)
        {
            _LastError = ActivateError;
        }

        return ActivateResult;
    }

    /// <inheritdoc/>
    public int DataLink(nint handle)
    {
        if (_Handles.TryGetValue(handle, out FakeHandleState? state) && state.Behavior is { } behavior)
        {
            return behavior.DataLinkValue;
        }

        return DataLinkValue;
    }

    /// <inheritdoc/>
    public int DltToLinkType(int dlt) => NativeDltToLinkTypeValue;

    /// <inheritdoc/>
    public bool TryApplyFilter(nint handle, ReadOnlySpan<byte> filterUtf8NullTerminated, [NotNullWhen(
        false)] out string? errorMessage)
    {
        FilterApplyCallCount++;
        int len = filterUtf8NullTerminated.IndexOf((byte)0);
        ReadOnlySpan<byte> textBytes = len >= 0
            ? filterUtf8NullTerminated[..len]
            : filterUtf8NullTerminated;
        LastAppliedFilter = Encoding.UTF8.GetString(textBytes);

        if (_Handles.TryGetValue(handle, out FakeHandleState? state) && state.Behavior
            ?.FilterError is { } deviceFilterError)
        {
            errorMessage = deviceFilterError;
            return false;
        }

        if (FilterError is not null)
        {
            errorMessage = FilterError;
            return false;
        }

        errorMessage = null;
        return true;
    }

    /// <inheritdoc/>
    public int NextEx(nint handle, out nint headerPtr, out nint packetDataPtr)
    {
        headerPtr = 0;
        packetDataPtr = 0;
        _ = Interlocked.Increment(ref _ActiveNativeCalls);
        try
        {
            _ = _Handles.TryGetValue(handle, out FakeHandleState? state);
            if (state is not null && Volatile.Read(ref state.Closed) != 0)
            {
                throw new InvalidOperationException("NextEx called on closed native handle.");
            }

            OnNextEx?.Invoke();

            if (BlockNextExUntilBreakLoop is not null)
            {
                NextExEntered?.Set();
                BlockNextExUntilBreakLoop.Wait();
                return -2;
            }

            bool broke = state is not null
                ? Volatile.Read(ref state.BreakLoopCalled) != 0
                : Volatile.Read(ref _BreakLoopCount) > 0;
            if (broke)
            {
                return -2;
            }

            if (state?.Behavior is { } behavior)
            {
                if (!behavior.Steps.TryDequeue(out FakePacketStep? devStep))
                {
                    return behavior.TimeoutWhenEmpty
                        ? 0
                        : -2;
                }

                if (devStep.StatsAfter.HasValue)
                {
                    behavior.CurrentStats = devStep.StatsAfter.Value;
                }

                if (devStep.ReturnCode == 1 && devStep.HeaderBytes is not null && devStep.PayloadBytes is not null)
                {
                    headerPtr = _Pin(devStep.HeaderBytes);
                    packetDataPtr = _Pin(devStep.PayloadBytes);
                }
                else if (devStep.ErrorMessage is not null)
                {
                    state.LastError = devStep.ErrorMessage;
                    _LastError = devStep.ErrorMessage;
                }

                return devStep.ReturnCode;
            }

            if (!_Steps.TryDequeue(out FakePacketStep? step))
            {
                if (_HasRepeatingPacket)
                {
                    headerPtr = _RepeatingHeaderPtr;
                    packetDataPtr = _RepeatingPayloadPtr;
                    return 1;
                }

                return TimeoutWhenEmpty
                    ? 0
                    : -2;
            }

            if (step.StatsAfter.HasValue)
            {
                _CurrentStats = step.StatsAfter.Value;
            }

            if (step.ReturnCode == 1 && step.HeaderBytes is not null && step.PayloadBytes is not null)
            {
                headerPtr = _Pin(step.HeaderBytes);
                packetDataPtr = _Pin(step.PayloadBytes);
            }
            else if (step.ErrorMessage is not null)
            {
                if (state is not null)
                {
                    state.LastError = step.ErrorMessage;
                }

                _LastError = step.ErrorMessage;
            }

            return step.ReturnCode;
        }
        finally
        {
            _ = Interlocked.Decrement(ref _ActiveNativeCalls);
        }
    }

    /// <inheritdoc/>
    public bool TryGetStats(nint handle, out NativePcapStats stats)
    {
        _ = Interlocked.Increment(ref _GetStatsCallCount);
        _ = Interlocked.Increment(ref _ActiveNativeCalls);
        try
        {
            if (_Handles.TryGetValue(handle, out FakeHandleState? state))
            {
                if (Volatile.Read(ref state.Closed) != 0)
                {
                    throw new InvalidOperationException("TryGetStats called on closed native handle.");
                }

                if (state.Behavior is { } behavior)
                {
                    stats = behavior.CurrentStats;
                    return true;
                }
            }

            stats = _CurrentStats;
            return true;
        }
        finally
        {
            _ = Interlocked.Decrement(ref _ActiveNativeCalls);
        }
    }

    /// <inheritdoc/>
    public void BreakLoop(nint handle)
    {
        if (_Handles.TryGetValue(handle, out FakeHandleState? state))
        {
            Volatile.Write(ref state.BreakLoopCalled, 1);
        }

        _ = Interlocked.Increment(ref _BreakLoopCount);
        BlockNextExUntilBreakLoop?.Set();
    }

    /// <inheritdoc/>
    public void Close(nint handle)
    {
        if (Volatile.Read(ref _ActiveNativeCalls) > 0)
        {
            Volatile.Write(ref _CloseOverlappedActiveCall, 1);
        }

        if (_Handles.TryGetValue(handle, out FakeHandleState? state))
        {
            Volatile.Write(ref state.Closed, 1);
            if (state.Behavior is not null)
            {
                state.Behavior.ClosedCount++;
            }
        }

        _ = Interlocked.Increment(ref _CloseCount);
    }

    /// <inheritdoc/>
    public string GetError(nint handle)
    {
        if (_Handles.TryGetValue(handle, out FakeHandleState? state) && state.LastError != "No error")
        {
            return state.LastError;
        }

        return _LastError;
    }

    /// <summary>Pins a test byte array for the lifetime of this fake so <see cref="NextEx"/> can return stable
    /// pointers.</summary>
    private nint _Pin(byte[] bytes)
    {
        byte[] nonEmpty = bytes.Length == 0
            ? new byte[1]
            : bytes;
        GCHandle handle = GCHandle.Alloc(nonEmpty, GCHandleType.Pinned);
        lock (_PinLock)
        {
            _PinnedHandles.Add(handle);
        }

        return handle.AddrOfPinnedObject();
    }

    /// <summary>Frees all pinned test buffers.</summary>
    public void Dispose()
    {
        lock (_PinLock)
        {
            for (int i = 0; i < _PinnedHandles.Count; i++)
            {
                if (_PinnedHandles[i].IsAllocated)
                {
                    _PinnedHandles[i].Free();
                }
            }

            _PinnedHandles.Clear();
        }
    }

    #endregion
}
