// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Discovery;

/// <summary>
/// Immutable snapshot of one operating-system network adapter reported by <see cref="IOsNetworkInterfaceProvider"/>.
/// Thread-safe.
/// </summary>
/// <param name="Id">Operating-system adapter identifier (GUID string on Windows, device name on Linux/macOS).</param>
/// <param name="Name">Human-readable operating-system friendly adapter name.</param>
/// <param name="Description">Optional hardware or driver description.</param>
/// <param name="MacAddress">Optional 48-bit link-layer MAC address.</param>
/// <param name="Addresses">Assigned unicast IPv4 and IPv6 address strings.</param>
/// <param name="IsLoopback">Whether the adapter is a local loopback interface.</param>
/// <param name="IsUp">Whether the adapter is operationally up.</param>
/// <param name="SpeedBitsPerSecond">Optional positive nominal link speed in bits per second.</param>
internal sealed record OsAdapterSnapshot(
    string Id,
    string Name,
    string? Description,
    MacAddress? MacAddress,
    IReadOnlyList<string> Addresses,
    bool IsLoopback,
    bool IsUp,
    ulong? SpeedBitsPerSecond = null);

/// <summary>
/// Provides operating-system adapter metadata used to correlate raw <c>pcap_findalldevs</c> devices with friendly
/// names, MAC addresses, IP addresses, and link speed. Abstracted for deterministic in-memory testing.
/// </summary>
internal interface IOsNetworkInterfaceProvider
{
    /// <summary>Returns a snapshot of local operating-system network adapters, or an empty list when
    /// unavailable.</summary>
    /// <returns>Zero or more adapter snapshots.</returns>
    IReadOnlyList<OsAdapterSnapshot> GetAdapters();
}
