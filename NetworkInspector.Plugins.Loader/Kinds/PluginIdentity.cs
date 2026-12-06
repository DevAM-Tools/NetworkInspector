// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>What a plugin declares about itself, read from metadata before any of its code runs. Immutable.</summary>
/// <param name="Name">Unique plugin name from <see cref="PluginEntryAttribute"/>; for an entry type without or with a
/// broken
/// attribute the type's full name (shown in the row, never used as a key).</param>
/// <param name="UiName">Name shown to people; for an entry type without a valid attribute its simple type name.</param>
/// <param name="Description">What the plugin contributes; may be empty.</param>
/// <param name="Version">The informational version without <c>+build</c>: a semantic version for an admitted plugin; a
/// row
/// skipped for a non-semantic version keeps the raw text, so the reason can name it.</param>
/// <param name="RequiresHost">The declared host requirement as text (<c>2.0.0 ≤ host &lt; 3.0.0</c> or
/// <c>2.0.0 ≤ host</c>);
/// empty when the plugin states none.</param>
/// <param name="Kinds">The names of the defined kinds the plugin implements (in the order of the loader's kinds), then
/// the
/// derived names of unknown kinds.</param>
/// <param name="Path">The assembly path; the application assembly for a built-in.</param>
/// <param name="EntryType">The entry type's full name, with <c>+</c> for nested types.</param>
/// <param name="BuiltIn">Whether the application ships the plugin itself.</param>
public sealed record PluginIdentity(string Name, string UiName, string Description, string Version, string RequiresHost,
    IReadOnlyList<string> Kinds, string Path, string EntryType, bool BuiltIn);

/// <summary>Where a plugin row stands.</summary>
public enum PluginState : byte
{
    /// <summary>Admitted by the scan, not yet loaded (waiting for acceptance and the load).</summary>
    Waiting,

    /// <summary>Loaded and configured; its start is running.</summary>
    Starting,

    /// <summary>Loaded, configured, committed, and started.</summary>
    Loaded,

    /// <summary>Something went wrong: an unreadable file, a broken declaration, or a failing call; the reason says
    /// what.</summary>
    Failed,

    /// <summary>Left out on purpose: no defined kind, a broken identity, an unsupported host, or a newer plugin of the
    /// same name.</summary>
    Skipped,
}
