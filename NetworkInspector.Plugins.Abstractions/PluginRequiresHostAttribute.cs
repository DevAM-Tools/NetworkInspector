// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Abstractions;

/// <summary>
/// States which versions of the host application a plugin works with, so the application can refuse a plugin it cannot
/// run before it loads any plugin code. Put it on the entry type next to <see cref="PluginEntryAttribute"/>. The loader
/// reads the two values from metadata and compares them with the application's own <see cref="SemanticVersion"/> by
/// SemVer
/// precedence (a pre-release host ranks below its release, no special rule). Without this attribute the plugin states
/// no
/// requirement and fits every host. A value that is not a semantic version makes the plugin skipped, naming the value.
/// Immutable after construction; thread-safe.
/// </summary>
/// <param name="minimum">The oldest host version the plugin works with, for example <c>2.0.0</c>; the host must be at
/// least this.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class PluginRequiresHostAttribute(string minimum) : Attribute
{
    /// <summary>The oldest host version the plugin works with; see the constructor.</summary>
    public string Minimum { get; } = minimum;

    /// <summary>
    /// The first host version the plugin no longer works with (exclusive), for example <c>3.0.0</c> for "any 2.x";
    /// <see langword="null"/> when the plugin names no upper bound. Settable because an attribute's named argument
    /// needs a
    /// setter; nothing changes it after the compiler wrote the attribute.
    /// </summary>
    public string? MaximumExclusive { get; set; }
}
