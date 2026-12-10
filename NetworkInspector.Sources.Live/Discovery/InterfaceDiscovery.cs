// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Discovery;

/// <summary>
/// Discovers local capture interfaces via <see cref="IPcapNative"/> and correlates them with operating-system metadata
/// from <see cref="IOsNetworkInterfaceProvider"/>. Stateless; thread-safe.
/// </summary>
internal static class InterfaceDiscovery
{
    #region Constants

    /// <summary><c>PCAP_IF_LOOPBACK</c> bit flag.</summary>
    internal const uint PcapIfLoopback = 0x0000_0001;

    /// <summary><c>PCAP_IF_UP</c> bit flag.</summary>
    internal const uint PcapIfUp = 0x0000_0002;

    #endregion

    #region Discovery and correlation

    /// <summary>Enumerates and correlates local capture interfaces while enforcing
    /// <see cref="LiveLimits.MaxInterfaces"/>.</summary>
    /// <param name="native">Native capture abstraction (real or test double).</param>
    /// <param name="osProvider">Operating-system adapter metadata provider.</param>
    /// <param name="options">Live source options supplying <see cref="LiveSourceOptions.MaxInterfaces"/>.</param>
    /// <param name="interfaces">Correlated interface snapshots when returning <see langword="true"/>.</param>
    /// <param name="error">Structured error when returning <see langword="false"/>.</param>
    /// <returns><see langword="true"/> on success (including zero interfaces); <see langword="false"/> on driver,
    /// permission, or limit error.</returns>
    internal static bool TryList(
        IPcapNative native,
        IOsNetworkInterfaceProvider osProvider,
        LiveSourceOptions options,
        [NotNullWhen(true)] out IReadOnlyList<LiveInterfaceInfo>? interfaces,
        [NotNullWhen(false)] out LiveCaptureError? error)
    {
        ArgumentNullException.ThrowIfNull(native);
        ArgumentNullException.ThrowIfNull(osProvider);
        ArgumentNullException.ThrowIfNull(options);

        interfaces = null;
        if (!native.IsAvailable)
        {
            string reason = native.UnavailableReason
                ?? "Native capture library (Npcap / libpcap) is not available.";
            error = new LiveCaptureError(LiveCaptureErrorCode.DriverNotInstalled, reason);
            return false;
        }

        LimitValue maxIfLimit = options.MaxInterfaces;
        int maxCount = maxIfLimit.IsOff
            ? int.MaxValue - 1
            : (int)Math.Min(maxIfLimit.Ceiling, int.MaxValue - 1);

        if (!native.TryFindAllDevs(maxCount, out List<NativePcapDevice>? rawDevices, out string? nativeError,
            out bool limitExceeded))
        {
            if (limitExceeded)
            {
                string message = LiveLimits.MaxInterfaces.HitMessage(
                    Invariant($"Interface discovery found more than {maxCount} capture interfaces"),
                    maxIfLimit);
                error = new LiveCaptureError(LiveCaptureErrorCode.LimitExceeded, message);
                return false;
            }

            error = _MapFindAllDevsError(nativeError);
            return false;
        }

        if (rawDevices.Count == 0)
        {
            interfaces = [];
            error = null;
            return true;
        }

        IReadOnlyList<OsAdapterSnapshot> osAdapters = osProvider.GetAdapters();
        List<LiveInterfaceInfo> correlated = new(rawDevices.Count);
        for (int i = 0; i < rawDevices.Count; i++)
        {
            NativePcapDevice raw = rawDevices[i];
            OsAdapterSnapshot? osMatch = _FindOsMatch(raw, osAdapters);
            correlated.Add(_MergeDevice(raw, osMatch, i));
        }

        interfaces = correlated;
        error = null;
        return true;
    }

    /// <summary>Builds an actionable permission remediation hint for the current operating system.</summary>
    /// <param name="nativeError">Optional diagnostic returned by <c>libpcap</c>/<c>Npcap</c>.</param>
    /// <returns>Human-readable guidance naming the OS permission mechanism.</returns>
    internal static string BuildPermissionHint(string? nativeError)
    {
        string osGuidance = OperatingSystem.IsWindows()
            ? "Run with administrator privileges or reinstall Npcap without admin-only capture restrictions."
            : OperatingSystem.IsMacOS()
                ? "Grant read access to /dev/bpf* (for example via ChmodBPF) or run with elevated privileges."
                : "Grant capture capabilities (for example 'sudo setcap cap_net_raw,cap_net_admin=eip <executable>') or run as root.";

        string? cleanNative = InterfaceSanitizer.SanitizeText(nativeError);
        if (cleanNative is null)
        {
            return Invariant($"Permission denied while accessing capture interfaces. {osGuidance}");
        }

        return Invariant($"Permission denied: {cleanNative}. {osGuidance}");
    }

    /// <summary>
    /// Maps a <c>pcap_findalldevs</c> failure string to <see cref="LiveCaptureErrorCode.PermissionDenied"/> or
    /// <see cref="LiveCaptureErrorCode.ActivationFailed"/>.
    /// </summary>
    /// <param name="nativeError">Raw diagnostic from <c>pcap_findalldevs</c>.</param>
    /// <returns>Structured <see cref="LiveCaptureError"/>.</returns>
    private static LiveCaptureError _MapFindAllDevsError(string? nativeError)
    {
        if (nativeError is not null
            && (nativeError.Contains("permission", StringComparison.OrdinalIgnoreCase)
                || nativeError.Contains("denied", StringComparison.OrdinalIgnoreCase)
                || nativeError.Contains("operation not permitted", StringComparison.OrdinalIgnoreCase)
                || nativeError.Contains("/dev/bpf", StringComparison.OrdinalIgnoreCase)))
        {
            return new LiveCaptureError(LiveCaptureErrorCode.PermissionDenied, BuildPermissionHint(nativeError));
        }

        string clean = InterfaceSanitizer.SanitizeText(nativeError)
            ?? "Failed to enumerate capture interfaces.";
        return new LiveCaptureError(LiveCaptureErrorCode.ActivationFailed, clean);
    }

    /// <summary>Correlates one raw <see cref="NativePcapDevice"/> against OS adapters by GUID, device name, or unicast
    /// IP.</summary>
    /// <param name="raw">Native device entry from <c>pcap_findalldevs</c>.</param>
    /// <param name="osAdapters">Snapshot of OS adapters.</param>
    /// <returns>Matching <see cref="OsAdapterSnapshot"/>, or <see langword="null"/> when none matches.</returns>
    private static OsAdapterSnapshot? _FindOsMatch(NativePcapDevice raw, IReadOnlyList<OsAdapterSnapshot> osAdapters)
    {
        if (osAdapters.Count == 0)
        {
            return null;
        }

        // 1. Windows NPF GUID match against NetworkInterface.Id.
        if (InterfaceSanitizer.TryExtractWindowsNpcapGuid(raw.Name, out Guid rawGuid, out _))
        {
            for (int i = 0; i < osAdapters.Count; i++)
            {
                if (Guid.TryParse(osAdapters[i].Id, out Guid osGuid) && osGuid == rawGuid)
                {
                    return osAdapters[i];
                }
            }
        }

        // 2. Exact device name match (eth0, en0, lo, etc.).
        StringComparison nameComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        for (int i = 0; i < osAdapters.Count; i++)
        {
            if (string.Equals(osAdapters[i].Name, raw.Name, nameComparison))
            {
                return osAdapters[i];
            }
        }

        // 3. Overlapping non-loopback unicast IP address.
        bool rawIsLoopback = (raw.Flags & PcapIfLoopback) != 0;
        if (rawIsLoopback || raw.Addresses.Count == 0)
        {
            return null;
        }

        for (int i = 0; i < osAdapters.Count; i++)
        {
            OsAdapterSnapshot osAdapter = osAdapters[i];
            if (osAdapter.IsLoopback || osAdapter.Addresses.Count == 0)
            {
                continue;
            }

            for (int r = 0; r < raw.Addresses.Count; r++)
            {
                string rawIp = _StripIpv6Scope(raw.Addresses[r].AddressText);
                if (string.IsNullOrEmpty(rawIp))
                {
                    continue;
                }

                for (int o = 0; o < osAdapter.Addresses.Count; o++)
                {
                    string osIp = _StripIpv6Scope(osAdapter.Addresses[o]);
                    if (string.Equals(osIp, rawIp, StringComparison.OrdinalIgnoreCase))
                    {
                        return osAdapter;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Merges a raw native device entry with an optional correlated OS adapter into a sanitized
    /// <see cref="LiveInterfaceInfo"/>.</summary>
    /// <param name="raw">Native device entry.</param>
    /// <param name="osMatch">Optional correlated OS adapter.</param>
    /// <param name="index">Zero-based index used for fallback UI naming.</param>
    /// <returns>Sanitized immutable <see cref="LiveInterfaceInfo"/>.</returns>
    private static LiveInterfaceInfo _MergeDevice(NativePcapDevice raw, OsAdapterSnapshot? osMatch, int index)
    {
        string selector = InterfaceSanitizer.BuildSelector(raw.Name);
        string uiName = InterfaceSanitizer.FallbackInterfaceUiName(osMatch?.Name ?? raw.Name, index);
        string? description = InterfaceSanitizer.SanitizeText(osMatch?.Description ?? raw.Description);

        MacAddress? mac = osMatch?.MacAddress;
        if (!mac.HasValue)
        {
            for (int i = 0; i < raw.Addresses.Count; i++)
            {
                byte[]? hw = raw.Addresses[i].HardwareBytes;
                if (hw is { Length: 6 } && MacAddress.TryFromBytes(hw, out MacAddress nativeMac))
                {
                    mac = nativeMac;
                    break;
                }
            }
        }

        List<string> addresses = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        if (osMatch is not null)
        {
            for (int i = 0; i < osMatch.Addresses.Count; i++)
            {
                string? addr = InterfaceSanitizer.SanitizeText(_StripIpv6Scope(osMatch.Addresses[i]));
                if (addr is not null && seen.Add(addr))
                {
                    addresses.Add(addr);
                }
            }
        }

        for (int i = 0; i < raw.Addresses.Count; i++)
        {
            string? addr = InterfaceSanitizer.SanitizeText(_StripIpv6Scope(raw.Addresses[i].AddressText));
            if (addr is not null && seen.Add(addr))
            {
                addresses.Add(addr);
            }
        }

        bool isLoopback = (raw.Flags & PcapIfLoopback) != 0 || osMatch?.IsLoopback == true;
        bool isUp = (raw.Flags & PcapIfUp) != 0 || osMatch?.IsUp == true;

        return new LiveInterfaceInfo(
            raw.Name,
            selector,
            uiName,
            description,
            mac,
            Array.AsReadOnly(addresses.ToArray()),
            isLoopback,
            isUp,
            osMatch?.SpeedBitsPerSecond);
    }

    /// <summary>Strips a trailing IPv6 zone index (<c>%scopeId</c>) so OS and driver link-local addresses correlate
    /// and deduplicate consistently.</summary>
    /// <param name="address">Raw IP address text.</param>
    /// <returns>The address without any <c>%scope</c> suffix.</returns>
    private static string _StripIpv6Scope(string address)
    {
        int scopeIdx = address.IndexOf('%');
        return scopeIdx >= 0
            ? address[..scopeIdx]
            : address;
    }

    #endregion
}
