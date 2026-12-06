// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>A row that passed every per-row rule, with the parsed facts the selection needs. Immutable.</summary>
/// <param name="Row">The admitted row.</param>
/// <param name="Version">The parsed semantic version.</param>
/// <param name="Requirement">The parsed host requirement; <see langword="null"/> when the plugin states none.</param>
internal sealed record PluginCandidate(ScannedPlugin Row, SemanticVersion Version, HostRequirement? Requirement);

/// <summary>One scan row and, for an admitted row, its candidate facts.</summary>
/// <param name="Row">The row.</param>
/// <param name="Candidate">The candidate facts; <see langword="null"/> for every row that is not admitted.</param>
internal readonly record struct ScanRow(ScannedPlugin Row, PluginCandidate? Candidate);
