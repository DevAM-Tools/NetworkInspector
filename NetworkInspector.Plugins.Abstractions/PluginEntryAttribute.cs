// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Abstractions;

/// <summary>
/// Marks the entry type of a plugin and states its identity, so an application can list the plugin, its version, and
/// its
/// licenses from the assembly file without loading it. The loader reads the three arguments from metadata; it never
/// creates this attribute for a plugin file. The values are checked by the loader at the scan (name grammar, UI name,
/// and
/// description rules below); a plugin with a broken value is listed skipped with the rule it breaks instead of throwing
/// here. Only the name is unique: two plugins may share a UI name and a description. The plugin's version is not an
/// argument: it is the assembly's informational version. Immutable; thread-safe.
/// </summary>
/// <param name="name">
/// Unique plugin name: 1–256 characters, dot-separated ASCII identifiers (<c>Sample.Protocol</c>), compared ignoring
/// case.
/// It names the plugin's data folder and prefixes its settings. When several files declare one name, the application
/// keeps
/// the one with the highest semantic version.
/// </param>
/// <param name="uiName">
/// Name shown to people: 1–100 characters without control characters (the rule of Network Inspector's protocol and
/// field
/// names). It need not be unique and is never compared with other names.
/// </param>
/// <param name="description">
/// One or two sentences about what the plugin contributes: at most 1,000 characters, no control characters except line
/// breaks (<c>\n</c>, <c>\r</c>); may be empty, never <see langword="null"/>. It need not be unique.
/// </param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class PluginEntryAttribute(string name, string uiName, string description) : Attribute
{
    /// <summary>Unique plugin name; see the constructor.</summary>
    public string Name { get; } = name;

    /// <summary>Name shown to people.</summary>
    public string UiName { get; } = uiName;

    /// <summary>What the plugin contributes.</summary>
    public string Description { get; } = description;
}
