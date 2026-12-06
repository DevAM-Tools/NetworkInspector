// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// One named contribution of a plugin, for the plugin list and the plugin page. The kind is part of the entry because
/// the
/// record keeps one flat list in record order. Immutable.
/// </summary>
/// <param name="Kind">Kind of the contribution, named by the application.</param>
/// <param name="Name">Name of the contribution (protocol name, source kind, setting name, …).</param>
/// <param name="Description">Short description; never <see langword="null"/>.</param>
public sealed record ContributionEntry(ContributionKind Kind, string Name, string Description);
