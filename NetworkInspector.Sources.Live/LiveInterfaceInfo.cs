// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live;

/// <summary>
/// Immutable description of a local operating-system capture interface discovered by
/// <see cref="LiveSource.TryListInterfaces"/>. Thread-safe.
/// </summary>
/// <param name="DeviceName">
/// Operating-system capture device identifier passed to <c>pcap_create</c> (for example <c>eth0</c>, <c>en0</c>, or
/// <c>\Device\NPF_{GUID}</c>).
/// </param>
/// <param name="Selector">
/// Shell-safe selector accepted by
/// <see cref="LiveSource.TryOpen(string, out LiveSource?, out LiveCaptureError?, LiveSourceOptions?)"/> and the
/// <c>ni</c> CLI
/// (bare uppercase GUID without braces on Windows NPF GUID devices, or <paramref name="DeviceName"/> elsewhere).
/// </param>
/// <param name="UiName">
/// Sanitized single-line display name shown to users (correlated OS friendly name when available, otherwise sanitized
/// device name).
/// </param>
/// <param name="Description">Optional sanitized single-line hardware or driver description.</param>
/// <param name="MacAddress">Optional 48-bit link-layer MAC address.</param>
/// <param name="Addresses">Assigned unicast IPv4 and IPv6 address strings reported by the OS or capture driver.</param>
/// <param name="IsLoopback">Whether the interface is a local loopback adapter.</param>
/// <param name="IsUp">Whether the interface is currently operationally up.</param>
/// <param name="SpeedBitsPerSecond">Optional positive nominal link speed in bits per second.</param>
public sealed record LiveInterfaceInfo(
    string DeviceName,
    string Selector,
    string UiName,
    string? Description,
    MacAddress? MacAddress,
    IReadOnlyList<string> Addresses,
    bool IsLoopback,
    bool IsUp,
    ulong? SpeedBitsPerSecond = null);
