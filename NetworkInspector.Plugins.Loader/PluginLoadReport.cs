// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// Result of one load: one record per scan row and the scan summary. Immutable by use: the lifecycle returns a new
/// report in
/// which a plugin that failed to start is Failed, and never edits this one.
/// </summary>
/// <param name="Plugins">Rows in load order: built-ins, missing paths, plugin files by path, entry types by
/// name.</param>
/// <param name="Summary">Counters and time of the metadata scan.</param>
public sealed record PluginLoadReport(IReadOnlyList<PluginRecord> Plugins, PrescanSummary Summary);
