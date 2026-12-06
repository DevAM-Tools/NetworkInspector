// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>
/// What a plugin builder receives from the core: the composed registries and the plugin's contribution recorder. It has
/// no
/// public members; <see cref="BasePluginBuilder"/> reads it. One access per plugin and kind; immutable.
/// </summary>
public sealed class CoreBuilderAccess
{
    /// <summary>Creates the access of one plugin and kind.</summary>
    /// <param name="parts">The composed parts.</param>
    /// <param name="recorder">The plugin's contribution recorder.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal CoreBuilderAccess(CoreParts parts, ContributionRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(recorder);
        Parts = parts;
        Recorder = recorder;
    }

    /// <summary>The composed parts.</summary>
    internal CoreParts Parts { get; }

    /// <summary>The plugin's contribution recorder (also the configure guard).</summary>
    internal ContributionRecorder Recorder { get; }
}
