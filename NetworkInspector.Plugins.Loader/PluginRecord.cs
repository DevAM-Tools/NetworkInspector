// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// What the application knows about one plugin after loading (and after starting). Immutable: the lifecycle replaces a
/// record by a copy with another state. <see cref="Instance"/> is the live plugin object; its thread safety is the
/// plugin's business.
/// </summary>
/// <param name="Identity">
/// The identity from the scan; for a row the scan could not identify (missing path, a directly named file that is no
/// plugin assembly) a display identity: the last path segment as name and UI name, empty version and description, no
/// kinds, empty entry type.
/// </param>
/// <param name="State">Loaded, Failed, or Skipped after the load; Failed after a failed start.</param>
/// <param name="Reason">Why the plugin is Failed or Skipped, one line without stack trace; <see langword="null"/> when
/// Loaded.</param>
/// <param name="LoadTime">Assembly load (booked on the first entry type of the file), construction, configure, and
/// commit.</param>
/// <param name="Contributions">Named contributions in record order; empty unless the plugin is Loaded. A plugin that
/// fails
/// later, in its start, keeps the entries it had (the application disables them).</param>
/// <param name="Licenses">The plugin's embedded inventory; <see langword="null"/> when the file has none (license "not
/// stated").</param>
/// <param name="Instance">The plugin object; <see langword="null"/> unless Loaded.</param>
public sealed record PluginRecord(PluginIdentity Identity, PluginState State, string? Reason, TimeSpan LoadTime,
    IReadOnlyList<ContributionEntry> Contributions, LicenseInventory? Licenses, IPluginModule? Instance);
