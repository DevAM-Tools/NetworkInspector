// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>One entry of a page's classic menu bar: a root or submenu (<see cref="Children"/>) or a leaf that runs
/// <see cref="CommandName"/>.</summary>
/// <param name="Key">The stable key of the entry, unique in the bar (<c>@key</c> and the <c>data-menu</c> hook), for
/// example
/// <c>file/new counter</c>.</param>
/// <param name="Label">The shown text.</param>
/// <param name="CommandName">The command a leaf runs with origin Ui, or null; ignored when the entry has
/// children.</param>
/// <param name="ParametersJson">Its parameters as JSON, or null for <c>{}</c>.</param>
/// <param name="Children">The entries of a root or submenu, or null for a leaf.</param>
/// <param name="Target">The target instance <c>kind:instance</c> of the command, or null.</param>
/// <seealso cref="MenuBar"/>
public sealed record MenuBarItem(string Key, string Label, string? CommandName = null, string? ParametersJson = null,
    IReadOnlyList<MenuBarItem>? Children = null, string? Target = null)
{
    /// <summary>Tooltip text shown on hover, keyboard focus, and long press, and exposed as the accessible
    /// description; <see langword="null"/> for none.</summary>
    public string? Tooltip { get; init; }

    /// <summary>When non-null, disables a leaf entry and shows this reason as its tooltip and accessible
    /// description.</summary>
    public string? DisabledReason { get; init; }
}
