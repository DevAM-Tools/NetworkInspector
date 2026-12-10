// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Native;

/// <summary>
/// Read-only unmanaged function-pointer adapter over host <c>Npcap</c> (Windows) and <c>libpcap</c> (Linux and macOS).
/// Resolves capture symbols lazily on first use; intentionally binds zero packet-transmission or injection entry points
/// (<c>pcap_sendpacket</c> and <c>pcap_inject</c> are absent by design).
/// </summary>
/// <remarks>
/// Thread-safety: singleton initialization is performed once via <see cref="Lazy{T}"/>; per-handle capture calls are
/// synchronized by the owning <c>LiveSource</c> and its <see cref="ReaderGate"/>.
/// </remarks>
/// <seealso cref="IPcapNative"/>
/// <seealso cref="LibPcapLoader"/>
internal sealed unsafe class LibPcapNative : IPcapNative
{
    #region Constants and native structs

    /// <summary>Fixed error buffer size required by <c>libpcap</c> (<c>PCAP_ERRBUF_SIZE = 256</c>). Format
    /// fact.</summary>
    private const int _PcapErrBufSize = 256;

    /// <summary><c>PCAP_TSTAMP_PRECISION_NANO</c> constant from <c>pcap/pcap.h</c>. Format fact.</summary>
    private const int _PcapTstampPrecisionNano = 1;

    /// <summary><c>PCAP_NETMASK_UNKNOWN</c> (<c>0xFFFFFFFF</c>) passed to <c>pcap_compile</c>. Format fact.</summary>
    private const uint _PcapNetmaskUnknown = 0xFFFF_FFFFu;

    /// <summary>POSIX/Winsock <c>AF_INET</c> address family. Format fact.</summary>
    private const ushort _AfInet = 2;

    /// <summary>Winsock <c>AF_INET6</c> address family (Windows). Format fact.</summary>
    private const ushort _AfInet6Windows = 23;

    /// <summary>Linux <c>AF_INET6</c> address family. Format fact.</summary>
    private const ushort _AfInet6Linux = 10;

    /// <summary>macOS/Darwin <c>AF_INET6</c> address family. Format fact.</summary>
    private const ushort _AfInet6MacOs = 30;

    /// <summary>Linux <c>AF_PACKET</c> link-layer address family. Format fact.</summary>
    private const ushort _AfPacketLinux = 17;

    /// <summary>macOS/Darwin <c>AF_LINK</c> link-layer address family. Format fact.</summary>
    private const ushort _AfLinkMacOs = 18;

    /// <summary>Process-wide lock serializing non-reentrant <c>pcap_compile</c> and subsequent <c>pcap_geterr</c>
    /// calls on older <c>libpcap</c> builds.</summary>
    private static readonly Lock _CompileLock = new();

    /// <summary>Process-wide lazy singleton; loads the host library only when live capture is actually
    /// requested.</summary>
    private static readonly Lazy<LibPcapNative> _Instance = new(static () => new LibPcapNative());

    /// <summary>Byte size of <see cref="NativePcapStatStruct"/> (24 bytes, covering Windows Npcap's 6-field
    /// <c>struct pcap_stat</c>).</summary>
    internal static int NativePcapStatStructSize => sizeof(NativePcapStatStruct);

    /// <summary>Returns the lazy singleton native adapter.</summary>
    internal static LibPcapNative Instance => _Instance.Value;

    /// <summary>Native <c>struct pcap_if</c> layout on 64-bit platforms.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePcapIf
    {
        public NativePcapIf* Next;
        public byte* Name;
        public byte* Description;
        public NativePcapAddr* Addresses;
        public uint Flags;
    }

    /// <summary>Native <c>struct pcap_addr</c> layout on 64-bit platforms.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePcapAddr
    {
        public NativePcapAddr* Next;
        public byte* Addr;
        public byte* Netmask;
        public byte* BroadAddr;
        public byte* DstAddr;
    }

    /// <summary>Native <c>struct bpf_program</c> layout (<c>uint bf_len</c> + padding +
    /// <c>nint bf_insns</c>).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBpfProgram
    {
        public uint Length;
        public nint Instructions;
    }

    /// <summary>Native <c>struct pcap_stat</c> layout covering both POSIX 3-field (12 B) and Windows Npcap 6-field
    /// (24 B) structs so <c>pcap_stats</c> never overflows the stack on Windows.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePcapStatStruct
    {
        public uint Received;
        public uint Dropped;
        public uint InterfaceDropped;
        public uint Captured;
        public uint Sent;
        public uint NetDropped;
    }

    #endregion

    #region Resolved function pointers

    private readonly delegate* unmanaged[Cdecl]<NativePcapIf**, byte*, int> _FindAllDevs;
    private readonly delegate* unmanaged[Cdecl]<NativePcapIf*, void> _FreeAllDevs;
    private readonly delegate* unmanaged[Cdecl]<byte*, byte*, nint> _Create;
    private readonly delegate* unmanaged[Cdecl]<nint, int, int> _SetSnapLen;
    private readonly delegate* unmanaged[Cdecl]<nint, int, int> _SetPromisc;
    private readonly delegate* unmanaged[Cdecl]<nint, int, int> _SetTimeout;
    private readonly delegate* unmanaged[Cdecl]<nint, int, int> _SetBufferSize;
    private readonly delegate* unmanaged[Cdecl]<nint, int, int> _SetImmediateMode;
    private readonly delegate* unmanaged[Cdecl]<nint, int, int> _SetTstampPrecision;
    private readonly delegate* unmanaged[Cdecl]<nint, int> _GetTstampPrecision;
    private readonly delegate* unmanaged[Cdecl]<nint, int, byte*, int> _SetNonBlock;
    private readonly delegate* unmanaged[Cdecl]<nint, int> _Activate;
    private readonly delegate* unmanaged[Cdecl]<nint, int> _DataLink;
    private readonly delegate* unmanaged[Cdecl]<int, int> _DltToLinkType;
    private readonly delegate* unmanaged[Cdecl]<nint, NativeBpfProgram*, byte*, int, uint, int> _Compile;
    private readonly delegate* unmanaged[Cdecl]<nint, NativeBpfProgram*, int> _SetFilter;
    private readonly delegate* unmanaged[Cdecl]<NativeBpfProgram*, void> _FreeCode;
    private readonly delegate* unmanaged[Cdecl]<nint, nint*, nint*, int> _NextEx;
    private readonly delegate* unmanaged[Cdecl]<nint, NativePcapStatStruct*, int> _Stats;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _BreakLoop;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _Close;
    private readonly delegate* unmanaged[Cdecl]<nint, byte*> _GetErr;

    /// <summary>Loads the trusted host capture library and resolves every read-only capture entry point.</summary>
    private LibPcapNative()
    {
        if (!LibPcapLoader.TryLoad(out nint libHandle, out string? reason))
        {
            UnavailableReason = reason;
            return;
        }

        if (!_TryResolveRequired(libHandle, "pcap_findalldevs", out nint pFindAllDevs)
            || !_TryResolveRequired(libHandle, "pcap_freealldevs", out nint pFreeAllDevs)
            || !_TryResolveRequired(libHandle, "pcap_create", out nint pCreate)
            || !_TryResolveRequired(libHandle, "pcap_set_snaplen", out nint pSetSnapLen)
            || !_TryResolveRequired(libHandle, "pcap_set_promisc", out nint pSetPromisc)
            || !_TryResolveRequired(libHandle, "pcap_set_timeout", out nint pSetTimeout)
            || !_TryResolveRequired(libHandle, "pcap_set_buffer_size", out nint pSetBufferSize)
            || !_TryResolveRequired(libHandle, "pcap_set_immediate_mode", out nint pSetImmediateMode)
            || !_TryResolveRequired(libHandle, "pcap_activate", out nint pActivate)
            || !_TryResolveRequired(libHandle, "pcap_datalink", out nint pDataLink)
            || !_TryResolveRequired(libHandle, "pcap_compile", out nint pCompile)
            || !_TryResolveRequired(libHandle, "pcap_setfilter", out nint pSetFilter)
            || !_TryResolveRequired(libHandle, "pcap_freecode", out nint pFreeCode)
            || !_TryResolveRequired(libHandle, "pcap_next_ex", out nint pNextEx)
            || !_TryResolveRequired(libHandle, "pcap_stats", out nint pStats)
            || !_TryResolveRequired(libHandle, "pcap_breakloop", out nint pBreakLoop)
            || !_TryResolveRequired(libHandle, "pcap_close", out nint pClose)
            || !_TryResolveRequired(libHandle, "pcap_geterr", out nint pGetErr))
        {
            NativeLibrary.Free(libHandle);
            UnavailableReason = "The installed libpcap/Npcap library does not export all required pcap_create capture symbols.";
            return;
        }

        _FindAllDevs = (delegate* unmanaged[Cdecl]<NativePcapIf**, byte*, int>)pFindAllDevs;
        _FreeAllDevs = (delegate* unmanaged[Cdecl]<NativePcapIf*, void>)pFreeAllDevs;
        _Create = (delegate* unmanaged[Cdecl]<byte*, byte*, nint>)pCreate;
        _SetSnapLen = (delegate* unmanaged[Cdecl]<nint, int, int>)pSetSnapLen;
        _SetPromisc = (delegate* unmanaged[Cdecl]<nint, int, int>)pSetPromisc;
        _SetTimeout = (delegate* unmanaged[Cdecl]<nint, int, int>)pSetTimeout;
        _SetBufferSize = (delegate* unmanaged[Cdecl]<nint, int, int>)pSetBufferSize;
        _SetImmediateMode = (delegate* unmanaged[Cdecl]<nint, int, int>)pSetImmediateMode;
        _Activate = (delegate* unmanaged[Cdecl]<nint, int>)pActivate;
        _DataLink = (delegate* unmanaged[Cdecl]<nint, int>)pDataLink;
        _Compile = (delegate* unmanaged[Cdecl]<nint, NativeBpfProgram*, byte*, int, uint, int>)pCompile;
        _SetFilter = (delegate* unmanaged[Cdecl]<nint, NativeBpfProgram*, int>)pSetFilter;
        _FreeCode = (delegate* unmanaged[Cdecl]<NativeBpfProgram*, void>)pFreeCode;
        _NextEx = (delegate* unmanaged[Cdecl]<nint, nint*, nint*, int>)pNextEx;
        _Stats = (delegate* unmanaged[Cdecl]<nint, NativePcapStatStruct*, int>)pStats;
        _BreakLoop = (delegate* unmanaged[Cdecl]<nint, void>)pBreakLoop;
        _Close = (delegate* unmanaged[Cdecl]<nint, void>)pClose;
        _GetErr = (delegate* unmanaged[Cdecl]<nint, byte*>)pGetErr;

        // Optional symbols on older libpcap builds: absence simply falls back to microsecond timestamps and DltMap
        // table.
        if (NativeLibrary.TryGetExport(libHandle, "pcap_set_tstamp_precision", out nint pNano))
        {
            _SetTstampPrecision = (delegate* unmanaged[Cdecl]<nint, int, int>)pNano;
        }

        if (NativeLibrary.TryGetExport(libHandle, "pcap_get_tstamp_precision", out nint pGetNano))
        {
            _GetTstampPrecision = (delegate* unmanaged[Cdecl]<nint, int>)pGetNano;
        }

        if (NativeLibrary.TryGetExport(libHandle, "pcap_dlt_to_linktype", out nint pDltToLink))
        {
            _DltToLinkType = (delegate* unmanaged[Cdecl]<int, int>)pDltToLink;
        }

        if (NativeLibrary.TryGetExport(libHandle, "pcap_setnonblock", out nint pSetNonBlock))
        {
            _SetNonBlock = (delegate* unmanaged[Cdecl]<nint, int, byte*, int>)pSetNonBlock;
        }

        IsAvailable = true;
    }

    /// <inheritdoc/>
    public PcapHeaderLayout HeaderLayout => PcapPacketHeaderDecoder.HostLayout;

    /// <inheritdoc/>
    public bool IsAvailable { get; }

    /// <inheritdoc/>
    public string? UnavailableReason { get; }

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
            errorMessage = UnavailableReason ?? "Native capture library is not available.";
            return false;
        }

        byte* errBuf = stackalloc byte[_PcapErrBufSize];
        errBuf[0] = 0;
        NativePcapIf* head = null;
        int rc = _FindAllDevs(&head, errBuf);
        if (rc != 0)
        {
            errorMessage = _ReadNullTerminatedUtf8(errBuf) ?? "pcap_findalldevs failed.";
            return false;
        }

        try
        {
            List<NativePcapDevice> result = [];
            for (NativePcapIf* node = head; node is not null; node = node->Next)
            {
                if (result.Count >= maxDevices)
                {
                    limitExceeded = true;
                    errorMessage = "Interface count exceeded live.maxInterfaces.";
                    return false;
                }

                string name = _ReadNullTerminatedUtf8(node->Name) ?? string.Empty;
                string? description = _ReadNullTerminatedUtf8(node->Description);
                List<NativePcapAddress> addresses = _ReadAddresses(node->Addresses);
                result.Add(new NativePcapDevice(name, description, node->Flags, addresses));
            }

            devices = result;
            return true;
        }
        finally
        {
            if (head is not null)
            {
                _FreeAllDevs(head);
            }
        }
    }

    /// <inheritdoc/>
    public nint Create(string deviceName, out string? errorMessage)
    {
        errorMessage = null;
        if (!IsAvailable)
        {
            errorMessage = UnavailableReason ?? "Native capture library is not available.";
            return 0;
        }

        int maxBytes = Encoding.UTF8.GetMaxByteCount(deviceName.Length) + 1;
        byte[] rented = ArrayPool<byte>.Shared.Rent(maxBytes);
        try
        {
            int written = Encoding.UTF8.GetBytes(deviceName, rented);
            rented[written] = 0;

            byte* errBuf = stackalloc byte[_PcapErrBufSize];
            errBuf[0] = 0;
            fixed (byte* namePtr = rented)
            {
                nint handle = _Create(namePtr, errBuf);
                if (handle == 0)
                {
                    errorMessage = _ReadNullTerminatedUtf8(errBuf) ?? "pcap_create failed.";
                }

                return handle;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <inheritdoc/>
    public int SetSnapLen(nint handle, int snapLen) => _SetSnapLen(handle, snapLen);

    /// <inheritdoc/>
    public int SetPromisc(nint handle, bool promiscuous) => _SetPromisc(handle, promiscuous ? 1 : 0);

    /// <inheritdoc/>
    public int SetTimeout(nint handle, int timeoutMs) => _SetTimeout(handle, timeoutMs);

    /// <inheritdoc/>
    public int SetBufferSize(nint handle, int bufferBytes) => _SetBufferSize(handle, bufferBytes);

    /// <inheritdoc/>
    public int SetImmediateMode(nint handle, bool immediate) => _SetImmediateMode(handle, immediate ? 1 : 0);

    /// <inheritdoc/>
    public bool TryEnableNanoPrecision(nint handle) =>
        _SetTstampPrecision is not null && _SetTstampPrecision(handle, _PcapTstampPrecisionNano) == 0;

    /// <inheritdoc/>
    public bool IsNanoPrecisionActive(nint handle, bool requestedNano) =>
        _GetTstampPrecision is not null
            ? _GetTstampPrecision(handle) == _PcapTstampPrecisionNano
            : requestedNano;

    /// <inheritdoc/>
    public bool TrySetNonBlock(nint handle, bool nonBlocking, out string? errorMessage)
    {
        if (_SetNonBlock is null)
        {
            errorMessage = null;
            return false;
        }

        byte* errBuf = stackalloc byte[_PcapErrBufSize];
        errBuf[0] = 0;
        int flag = nonBlocking
            ? 1
            : 0;
        if (_SetNonBlock(handle, flag, errBuf) != 0)
        {
            errorMessage = _ReadNullTerminatedUtf8(errBuf)
                ?? "pcap_setnonblock failed.";
            return false;
        }

        errorMessage = null;
        return true;
    }

    /// <inheritdoc/>
    public int Activate(nint handle) => _Activate(handle);

    /// <inheritdoc/>
    public int DataLink(nint handle) => _DataLink(handle);

    /// <inheritdoc/>
    public int DltToLinkType(int dlt) => _DltToLinkType is not null
        ? _DltToLinkType(dlt)
        : -1;

    /// <inheritdoc/>
    public bool TryApplyFilter(nint handle, ReadOnlySpan<byte> filterUtf8NullTerminated, [NotNullWhen(
        false)] out string? errorMessage)
    {
        NativeBpfProgram program = default;
        bool compiled = false;
        try
        {
            fixed (byte* filterPtr = filterUtf8NullTerminated)
            {
                // Thread safety: libpcap's yacc/lex BPF compiler is not guaranteed reentrant across concurrent
                // threads on older libpcap builds; serialize _Compile and its error read under _CompileLock.
                int compileRc;
                string? compileError = null;
                lock (_CompileLock)
                {
                    compileRc = _Compile(handle, &program, filterPtr, 1, _PcapNetmaskUnknown);
                    if (compileRc != 0)
                    {
                        compileError = GetError(handle);
                    }
                }

                if (compileRc != 0)
                {
                    errorMessage = compileError
                        ?? "Unknown native libpcap error.";
                    return false;
                }

                compiled = true;
                if (_SetFilter(handle, &program) != 0)
                {
                    errorMessage = GetError(handle);
                    return false;
                }
            }

            errorMessage = null;
            return true;
        }
        finally
        {
            if (compiled)
            {
                _FreeCode(&program);
            }
        }
    }

    /// <inheritdoc/>
    public int NextEx(nint handle, out nint headerPtr, out nint packetDataPtr)
    {
        nint hdr = 0;
        nint data = 0;
        int rc = _NextEx(handle, &hdr, &data);
        headerPtr = hdr;
        packetDataPtr = data;
        return rc;
    }

    /// <inheritdoc/>
    public bool TryGetStats(nint handle, out NativePcapStats stats)
    {
        NativePcapStatStruct raw = default;
        if (_Stats(handle, &raw) != 0)
        {
            stats = default;
            return false;
        }

        stats = new NativePcapStats(raw.Received, raw.Dropped, raw.InterfaceDropped);
        return true;
    }

    /// <inheritdoc/>
    public void BreakLoop(nint handle) => _BreakLoop(handle);

    /// <inheritdoc/>
    public void Close(nint handle) => _Close(handle);

    /// <inheritdoc/>
    public string GetError(nint handle)
    {
        string? message = _ReadNullTerminatedUtf8(_GetErr(handle));
        return message
            ?? "Unknown native libpcap error.";
    }

    #endregion

    #region Native parsing helpers

    /// <summary>Resolves one mandatory native export symbol.</summary>
    private static bool _TryResolveRequired(nint libHandle, string name, out nint address) =>
        NativeLibrary.TryGetExport(libHandle, name, out address);

    /// <summary>Decodes a null-terminated unmanaged UTF-8 string, or returns <see langword="null"/> for null/empty
    /// pointers.</summary>
    private static string? _ReadNullTerminatedUtf8(byte* ptr)
    {
        if (ptr is null)
        {
            return null;
        }

        string? text = Marshal.PtrToStringUTF8((nint)ptr);
        return string.IsNullOrEmpty(text)
            ? null
            : text;
    }

    /// <summary>Walks a native <c>pcap_addr_t</c> linked list extracting IPv4, IPv6, and 6-byte hardware
    /// addresses.</summary>
    private static List<NativePcapAddress> _ReadAddresses(NativePcapAddr* head)
    {
        List<NativePcapAddress> addresses = [];
        bool isMacOs = OperatingSystem.IsMacOS();
        bool isWindows = OperatingSystem.IsWindows();
        ushort afInet6 = isWindows
            ? _AfInet6Windows
            : isMacOs
                ? _AfInet6MacOs
                : _AfInet6Linux;

        for (NativePcapAddr* node = head; node is not null; node = node->Next)
        {
            byte* sa = node->Addr;
            if (sa is null)
            {
                continue;
            }

            // Security: Threat = truncated BSD/Darwin variable-length sockaddr or sockaddr_dl causing unmanaged
            // out-of-bounds reads past sa. Mitigation = validate sa_len (sa[0]) before slicing any family-specific
            // offset on macOS. Rejected alternative = trusting sdl_nlen/sdl_alen without checking sa_len.
            // Residual risk = Windows/Linux sockaddr structs carry no sa_len byte and rely on kernel fixed struct
            // sizes.
            byte bsdLen = isMacOs
                ? sa[0]
                : (byte)0;
            if (isMacOs && bsdLen < 2)
            {
                continue;
            }

            ushort family = isMacOs
                ? sa[1]
                : *(ushort*)sa;

            if (family == _AfInet)
            {
                if (isMacOs && bsdLen < 8)
                {
                    continue;
                }

                // sockaddr_in: sin_addr starts at byte offset 4 (4 bytes).
                IPAddress ip = new(new ReadOnlySpan<byte>(sa + 4, 4));
                addresses.Add(new NativePcapAddress(Invariant($"{ip}"), null));
            }
            else if (family == afInet6)
            {
                if (isMacOs && bsdLen < 24)
                {
                    continue;
                }

                // sockaddr_in6: sin6_addr starts at byte offset 8 (16 bytes).
                IPAddress ip = new(new ReadOnlySpan<byte>(sa + 8, 16));
                addresses.Add(new NativePcapAddress(Invariant($"{ip}"), null));
            }
            else if (!isWindows && !isMacOs && family == _AfPacketLinux)
            {
                // Linux sockaddr_ll: sll_halen at offset 11, sll_addr at offset 12.
                byte halLen = sa[11];
                if (halLen == 6)
                {
                    byte[] mac = new ReadOnlySpan<byte>(sa + 12, 6).ToArray();
                    addresses.Add(new NativePcapAddress(string.Empty, mac));
                }
            }
            else if (isMacOs && family == _AfLinkMacOs)
            {
                // macOS sockaddr_dl: sdl_len at 0, sdl_nlen at 5, sdl_alen at 6, sdl_data at 8.
                if (bsdLen >= 8 && TryExtractMacOsLinkMac(new ReadOnlySpan<byte>(sa, bsdLen), out byte[]? mac))
                {
                    addresses.Add(new NativePcapAddress(string.Empty, mac));
                }
            }
        }

        return addresses;
    }

    /// <summary>Extracts a 6-byte Ethernet MAC address from a bounded BSD/macOS <c>sockaddr_dl</c> buffer.</summary>
    /// <param name="sockaddrDl">Raw <c>sockaddr_dl</c> bytes starting at <c>sdl_len</c> (offset 0).</param>
    /// <param name="mac">6-byte hardware address when returning <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when <c>sdl_alen == 6</c> and both <c>sdl_len</c> and the buffer cover the
    /// address bytes.</returns>
    internal static bool TryExtractMacOsLinkMac(ReadOnlySpan<byte> sockaddrDl, [NotNullWhen(true)] out byte[]? mac)
    {
        mac = null;
        if (sockaddrDl.Length < 8)
        {
            return false;
        }

        int totalLen = sockaddrDl[0];
        int nameLen = sockaddrDl[5];
        int addrLen = sockaddrDl[6];
        int requiredLen = 8 + nameLen + 6;
        if (addrLen != 6 || totalLen < requiredLen || sockaddrDl.Length < requiredLen)
        {
            return false;
        }

        mac = sockaddrDl.Slice(8 + nameLen, 6).ToArray();
        return true;
    }

    #endregion
}
