// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// The kind of a recorded contribution, named by the application that defines the plugin kind (an open set: the loader
/// knows none). Compared ordinal. Immutable; thread-safe.
/// </summary>
/// <param name="Name">Name shown in plugin rows and contribution counts (<c>Protocol</c>, <c>page</c>); not
/// blank.</param>
public readonly record struct ContributionKind(string Name)
{
    /// <summary>The name.</summary>
    /// <returns><see cref="Name"/>; empty for the default value.</returns>
    public override string ToString() => Name is null
        ? string.Empty
        : Name;
}
