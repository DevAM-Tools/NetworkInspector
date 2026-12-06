// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>The live limits the loader reads once per decision. Immutable; the holders are thread-safe.</summary>
/// <param name="MetadataSize">Holder of <see cref="PluginLimits.MetadataSize"/>.</param>
/// <param name="CallTimeout">Holder of <see cref="PluginLimits.CallTimeout"/>.</param>
public sealed record PluginLoaderLimits(Limit MetadataSize, Limit CallTimeout);
