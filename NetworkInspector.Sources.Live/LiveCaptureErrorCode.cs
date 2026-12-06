// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live;

/// <summary>
/// Structured error codes returned by <c>LiveSource.TryListInterfaces</c> and <c>LiveSource.TryOpen</c>
/// when live capture setup cannot proceed.
/// </summary>
/// <seealso cref="LiveCaptureError"/>
public enum LiveCaptureErrorCode : byte
{
    /// <summary>The host capture library (<c>Npcap</c> on Windows or <c>libpcap</c> on Linux/macOS) is not installed or
    /// could not be loaded.</summary>
    DriverNotInstalled,

    /// <summary>The process lacks operating-system privileges to open or enumerate capture interfaces.</summary>
    PermissionDenied,

    /// <summary>No local capture interface matched the requested selector.</summary>
    InterfaceNotFound,

    /// <summary>More than one local capture interface shared the requested display name; use an unambiguous
    /// <see cref="LiveInterfaceInfo.Selector"/>.</summary>
    AmbiguousInterface,

    /// <summary>The configured BPF capture filter failed native compilation or attachment.</summary>
    InvalidFilter,

    /// <summary>A caller-supplied selector or option value was invalid.</summary>
    InvalidOption,

    /// <summary>A configured <c>live.*</c> trust-boundary limit was exceeded.</summary>
    LimitExceeded,

    /// <summary>The native capture handle could not be created or activated for another OS/driver reason.</summary>
    ActivationFailed,
}
