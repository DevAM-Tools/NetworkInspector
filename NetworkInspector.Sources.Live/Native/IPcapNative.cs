// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Native;

/// <summary>One address entry extracted from a native <c>pcap_addr_t</c> linked list.</summary>
/// <param name="AddressText">String representation of an IPv4 or IPv6 address, or empty when carrying link-layer bytes
/// only.</param>
/// <param name="HardwareBytes">Optional 6-byte hardware MAC address extracted from <c>AF_PACKET</c> or
/// <c>AF_LINK</c>.</param>
internal readonly record struct NativePcapAddress(string AddressText, byte[]? HardwareBytes);

/// <summary>One capture device extracted from <c>pcap_findalldevs</c>.</summary>
/// <param name="Name">Raw native device identifier (for example <c>eth0</c> or <c>\Device\NPF_{GUID}</c>).</param>
/// <param name="Description">Optional raw driver description.</param>
/// <param name="Flags"><c>PCAP_IF_*</c> bitmask reported by <c>libpcap</c>/<c>Npcap</c>.</param>
/// <param name="Addresses">Addresses attached to this native device.</param>
internal sealed record NativePcapDevice(string Name, string? Description, uint Flags,
    IReadOnlyList<NativePcapAddress> Addresses);

/// <summary>Raw 32-bit unsigned counters returned by <c>pcap_stats</c>.</summary>
/// <param name="Received">Packets received by the capture filter (<c>ps_recv</c>).</param>
/// <param name="Dropped">Packets dropped by the OS kernel capture buffer (<c>ps_drop</c>).</param>
/// <param name="InterfaceDropped">Packets dropped by the NIC or driver (<c>ps_ifdrop</c>).</param>
internal readonly record struct NativePcapStats(uint Received, uint Dropped, uint InterfaceDropped);

/// <summary>
/// Internal abstraction over host <c>Npcap</c>/<c>libpcap</c> read-only capture primitives.
/// Production uses <see cref="LibPcapNative"/>; automated tests always inject deterministic in-memory fakes so zero
/// host network interfaces or packets are touched during builds or tests.
/// </summary>
/// <seealso cref="LibPcapNative"/>
internal interface IPcapNative
{
    /// <summary>Binary layout of <c>struct pcap_pkthdr</c> returned by <see cref="NextEx"/>.</summary>
    PcapHeaderLayout HeaderLayout { get; }

    /// <summary>Whether the native capture library was loaded and all required capture symbols resolved.</summary>
    bool IsAvailable { get; }

    /// <summary>Actionable OS-specific diagnostic explaining why <see cref="IsAvailable"/> is
    /// <see langword="false"/>.</summary>
    string? UnavailableReason { get; }

    /// <summary>Enumerates capture interfaces via <c>pcap_findalldevs</c>, refusing lists exceeding
    /// <paramref name="maxDevices"/>.</summary>
    /// <param name="maxDevices">Maximum device count accepted before setting <paramref name="limitExceeded"/>.</param>
    /// <param name="devices">Enumerated devices on success.</param>
    /// <param name="errorMessage">Native error text on failure.</param>
    /// <param name="limitExceeded">Set to <see langword="true"/> when native enumeration exceeded
    /// <paramref name="maxDevices"/>.</param>
    /// <returns><see langword="true"/> on success; <see langword="false"/> on driver error or limit overflow.</returns>
    bool TryFindAllDevs(
        int maxDevices,
        [NotNullWhen(true)] out List<NativePcapDevice>? devices,
        [NotNullWhen(false)] out string? errorMessage,
        out bool limitExceeded);

    /// <summary>Creates an inactive capture handle for <paramref name="deviceName"/> (<c>pcap_create</c>).</summary>
    /// <param name="deviceName">Native OS device name.</param>
    /// <param name="errorMessage">Native error text when returning <c>0</c>.</param>
    /// <returns>Non-zero native handle on success; <c>0</c> on failure.</returns>
    nint Create(string deviceName, out string? errorMessage);

    /// <summary>Sets snapshot length in bytes (<c>pcap_set_snaplen</c>).</summary>
    /// <param name="handle">Inactive capture handle.</param>
    /// <param name="snapLen">Snapshot length in bytes.</param>
    /// <returns><c>0</c> on success or a negative <c>PCAP_ERROR_*</c> code.</returns>
    int SetSnapLen(nint handle, int snapLen);

    /// <summary>Sets promiscuous mode (<c>pcap_set_promisc</c>).</summary>
    /// <param name="handle">Inactive capture handle.</param>
    /// <param name="promiscuous">Whether to request promiscuous mode.</param>
    /// <returns><c>0</c> on success or a negative <c>PCAP_ERROR_*</c> code.</returns>
    int SetPromisc(nint handle, bool promiscuous);

    /// <summary>Sets packet buffer read timeout in milliseconds (<c>pcap_set_timeout</c>).</summary>
    /// <param name="handle">Inactive capture handle.</param>
    /// <param name="timeoutMs">Timeout in milliseconds.</param>
    /// <returns><c>0</c> on success or a negative <c>PCAP_ERROR_*</c> code.</returns>
    int SetTimeout(nint handle, int timeoutMs);

    /// <summary>Sets kernel ring-buffer size in bytes (<c>pcap_set_buffer_size</c>).</summary>
    /// <param name="handle">Inactive capture handle.</param>
    /// <param name="bufferBytes">Kernel buffer size in bytes.</param>
    /// <returns><c>0</c> on success or a negative <c>PCAP_ERROR_*</c> code.</returns>
    int SetBufferSize(nint handle, int bufferBytes);

    /// <summary>Sets immediate delivery mode (<c>pcap_set_immediate_mode</c>).</summary>
    /// <param name="handle">Inactive capture handle.</param>
    /// <param name="immediate">Whether packets should be delivered without buffering delay.</param>
    /// <returns><c>0</c> on success or a negative <c>PCAP_ERROR_*</c> code.</returns>
    int SetImmediateMode(nint handle, bool immediate);

    /// <summary>Requests nanosecond timestamp precision (<c>pcap_set_tstamp_precision</c>) when supported by the
    /// runtime.</summary>
    /// <param name="handle">Inactive capture handle.</param>
    /// <returns><see langword="true"/> if nanosecond precision was accepted; <see langword="false"/> to keep
    /// microsecond precision.</returns>
    bool TryEnableNanoPrecision(nint handle);

    /// <summary>Confirms whether an activated handle actually delivers nanosecond timestamps
    /// (<c>pcap_get_tstamp_precision</c>), falling back to <paramref name="requestedNano"/> when absent.</summary>
    /// <param name="handle">Activated capture handle.</param>
    /// <param name="requestedNano">Result of <see cref="TryEnableNanoPrecision"/> prior to activation.</param>
    /// <returns><see langword="true"/> when nanosecond precision is active; <see langword="false"/> for
    /// microsecond precision.</returns>
    bool IsNanoPrecisionActive(nint handle, bool requestedNano);

    /// <summary>Configures non-blocking packet read mode (<c>pcap_setnonblock</c>) when exported by the host
    /// runtime.</summary>
    /// <param name="handle">Activated capture handle.</param>
    /// <param name="nonBlocking">Whether non-blocking mode should be enabled.</param>
    /// <param name="errorMessage">Native error message when returning <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when non-blocking mode was set; <see langword="false"/> when unsupported or
    /// failed.</returns>
    bool TrySetNonBlock(nint handle, bool nonBlocking, out string? errorMessage);

    /// <summary>Activates a configured capture handle (<c>pcap_activate</c>).</summary>
    /// <param name="handle">Inactive capture handle.</param>
    /// <returns><c>0</c> on success, positive warning code, or negative <c>PCAP_ERROR_*</c> code.</returns>
    int Activate(nint handle);

    /// <summary>Returns the active native <c>DLT_*</c> link-layer header code (<c>pcap_datalink</c>).</summary>
    /// <param name="handle">Activated capture handle.</param>
    /// <returns>Native <c>DLT_*</c> code.</returns>
    int DataLink(nint handle);

    /// <summary>Maps a <c>DLT_*</c> code to <c>LINKTYPE_*</c> via <c>pcap_dlt_to_linktype</c>, or returns <c>-1</c>
    /// when unavailable.</summary>
    /// <param name="dlt">Native <c>DLT_*</c> code.</param>
    /// <returns>Mapped <c>LINKTYPE_*</c> code or <c>-1</c>.</returns>
    int DltToLinkType(int dlt);

    /// <summary>Compiles, attaches, and frees a kernel BPF filter (<c>pcap_compile</c>, <c>pcap_setfilter</c>,
    /// <c>pcap_freecode</c>).</summary>
    /// <param name="handle">Activated capture handle.</param>
    /// <param name="filterUtf8NullTerminated">Null-terminated UTF-8 BPF expression.</param>
    /// <param name="errorMessage">Native compiler diagnostic on failure.</param>
    /// <returns><see langword="true"/> when the filter was compiled and attached; <see langword="false"/>
    /// otherwise.</returns>
    bool TryApplyFilter(nint handle, ReadOnlySpan<byte> filterUtf8NullTerminated, [NotNullWhen(
        false)] out string? errorMessage);

    /// <summary>Reads the next packet from the kernel ring buffer (<c>pcap_next_ex</c>).</summary>
    /// <param name="handle">Activated capture handle.</param>
    /// <param name="headerPtr">Pointer to native <c>pcap_pkthdr</c> when returning <c>1</c>.</param>
    /// <param name="packetDataPtr">Pointer to packet bytes in the native ring buffer when returning <c>1</c>.</param>
    /// <returns><c>1</c> packet read, <c>0</c> timeout, <c>-1</c> error, <c>-2</c> breakloop/EOF.</returns>
    int NextEx(nint handle, out nint headerPtr, out nint packetDataPtr);

    /// <summary>Reads cumulative driver drop and receive statistics (<c>pcap_stats</c>).</summary>
    /// <param name="handle">Activated capture handle.</param>
    /// <param name="stats">Populated counters when returning <see langword="true"/>.</param>
    /// <returns><see langword="true"/> on success; <see langword="false"/> otherwise.</returns>
    bool TryGetStats(nint handle, out NativePcapStats stats);

    /// <summary>Interrupts a blocking <see cref="NextEx"/> call (<c>pcap_breakloop</c>).</summary>
    /// <param name="handle">Activated capture handle.</param>
    void BreakLoop(nint handle);

    /// <summary>Closes and frees the native capture handle (<c>pcap_close</c>).</summary>
    /// <param name="handle">Capture handle to close.</param>
    void Close(nint handle);

    /// <summary>Returns the last native error string associated with <paramref name="handle"/>
    /// (<c>pcap_geterr</c>).</summary>
    /// <param name="handle">Capture handle.</param>
    /// <returns>Native error message, or a non-empty fallback string.</returns>
    string GetError(nint handle);
}
