// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages;

/// <summary>The details of one plugin on the Plugins page: its contributions in one group per kind
/// (<see cref="PluginsPage.GroupsOf"/>,
/// in <see cref="PluginsPage.KindOrder"/>), each group set apart from the one before and headed by a button that stands
/// first in its
/// line (chevron, kind, and count: <c>Commands · 4</c>) and opens or closes that group alone; each contribution as its
/// name over its
/// full description; then the fields the entry leaves out (<see cref="PluginsPage.FieldsOf"/>).</summary>
/// <remarks>Every group is open until a person closes it; the closed kinds live in <see cref="ClosedKinds"/>, which the
/// page owns, so a
/// closed group stays closed while the person moves from plugin to plugin. Names and descriptions are plugin text: they
/// render as text,
/// complete and wrapped. Render mode: its parent's (Interactive Server in the shell). Not thread-safe: the renderer
/// calls it on the
/// window's dispatcher. Sync: README § Base pages (Plugins).</remarks>
/// <seealso cref="PluginsPage"/>
public sealed partial class PluginDetails
{
    #region Parameters and services

    /// <summary>The plugin's row. Required.</summary>
    [Parameter, EditorRequired]
    public PluginRow Row { get; set; } = null!;

    /// <summary>The contribution kinds whose group is closed. Required; this component adds and removes kinds when a
    /// person closes or
    /// opens a group, and the owner keeps the set for as long as closed groups shall stay closed.</summary>
    [Parameter, EditorRequired]
    public ISet<string> ClosedKinds { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The base texts in the window language now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>Checks the required parameters.</summary>
    /// <exception cref="ArgumentNullException"><see cref="Row"/> or <see cref="ClosedKinds"/> is missing (a bug of the
    /// page).</exception>
    protected override void OnParametersSet()
    {
        ArgumentNullException.ThrowIfNull(Row, nameof(Row));
        ArgumentNullException.ThrowIfNull(ClosedKinds, nameof(ClosedKinds));
    }

    #endregion

    #region Groups

    /// <summary>Whether the group of a kind is open.</summary>
    /// <param name="kind">The kind id.</param>
    /// <returns>True unless a person closed it.</returns>
    internal bool IsOpen(string kind) => !ClosedKinds.Contains(kind);

    /// <summary>Closes an open group or opens a closed one (its head button); the other groups keep their
    /// state.</summary>
    /// <param name="kind">The kind id.</param>
    internal void Toggle(string kind) => Turn(ClosedKinds, kind);

    /// <summary>Turns a kind in a set of closed kinds: a closed one opens (leaves the set), an open one closes (enters
    /// it).</summary>
    /// <param name="closed">The closed kinds.</param>
    /// <param name="kind">The kind id.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static void Turn(ISet<string> closed, string kind)
    {
        ArgumentNullException.ThrowIfNull(closed);
        ArgumentNullException.ThrowIfNull(kind);
        if (!closed.Remove(kind))
        {
            _ = closed.Add(kind);
        }
    }

    #endregion
}
