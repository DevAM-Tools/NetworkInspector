// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>The facts of one candidate file, read from metadata without loading it. Immutable.</summary>
/// <param name="Path">The full path.</param>
/// <param name="Length">The length in bytes taken before the read; 0 for an unreadable file.</param>
/// <param name="LastWriteUtcTicks">The last write time (UTC ticks) taken before the read; 0 for an unreadable
/// file.</param>
/// <param name="IsAssembly">Whether the file is a managed assembly that references the abstractions.</param>
/// <param name="Version">The informational version cut at <c>+</c>, else the assembly version; <see langword="null"/>
/// without entries.</param>
/// <param name="VersionSize">Byte length of the informational version blob; -1 without the attribute.</param>
/// <param name="LicenseSize">Byte length of the license inventory resource; -1 without the resource.</param>
/// <param name="LicenseProblem">Why the inventory cannot be read; <see langword="null"/> when it can or is
/// absent.</param>
/// <param name="Licenses">The inventory, or <see langword="null"/>.</param>
/// <param name="Entries">The entry candidates in ordinal type order.</param>
/// <param name="Cacheable">False for an unreadable file and every over-limit result: such a file is inspected
/// again.</param>
internal sealed record ScannedFile(string Path, long Length, long LastWriteUtcTicks, bool IsAssembly, string? Version,
    long VersionSize,
    long LicenseSize, string? LicenseProblem, LicenseInventory? Licenses, IReadOnlyList<ScannedEntry> Entries,
        bool Cacheable);
