// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>A page's own top row: placed anywhere in a page's markup, it renders into the shell's top row instead of
/// the default
/// title. The default form shows the page title, then the page's declared <see cref="Tools"/> as a
/// <see cref="ToolRow"/>, then
/// <see cref="ChildContent"/> (a control that is no tool, for example the Dashboard's widget chooser); with
/// <see cref="Custom"/> the
/// page draws the row's start itself, for example a <see cref="MenuBar"/>, and its tools follow.</summary>
/// <remarks>
/// The row is one line at most 2.75rem (44 px at 100 %) high; the tools that do not fit fold by their priority into the
/// More menu
/// of the <see cref="ToolRow"/>, which is named after the page title and names it as the owner of a failing tool.
/// It belongs to the page: it shows while the page shows, its faults are the page's (the section content keeps the page
/// as its
/// logical parent, so the page's error boundary catches them), and it leaves with the page. Two rows in one page: the
/// last one
/// rendered wins (the section shows the latest content). Render mode: the page's (Interactive Server in the shell).
/// </remarks>
/// <example>
/// <code>
/// &lt;PageTopRow Tools="@_Tools" /&gt;
/// &lt;PageTopRow Custom="true" Tools="@_Tools"&gt;&lt;MenuBar Label="Gallery menu" Roots="@_Roots"
/// /&gt;&lt;/PageTopRow&gt;
/// </code>
/// </example>
/// <seealso cref="ToolRow"/>
/// <seealso cref="MenuBar"/>
public partial class PageTopRow
{
    /// <summary>
    /// The section the shell's top row shows. Sync: <c>PageTopRowOutlet</c> renders the outlet of this name.
    /// </summary>
    internal const string SectionName = "ni-page-top";

    /// <summary>The title of the default form, or null for the shown page's title
    /// (<see cref="ShellView.PageTitle"/>).</summary>
    [Parameter]
    public string? Title { get; set; }

    /// <summary>Whether the page draws the row's start: no title, <see cref="ChildContent"/> first, then the
    /// tools.</summary>
    [Parameter]
    public bool Custom { get; set; }

    /// <summary>The page's declared tools, or null (or empty) for none; drawn by a <see cref="ToolRow"/>.</summary>
    [Parameter]
    public IReadOnlyList<Tool>? Tools { get; set; }

    /// <summary>The page's own controls after the tools (default form), or the row's start
    /// (<see cref="Custom"/>).</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>The window's appearance (the shown page's title).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The shown title: <see cref="Title"/>, else the page title of the shell; empty outside a shell (the
    /// shell always names
    /// the shown page, so a tool row outside it refuses the empty name).</summary>
    private string _Title => Title
        ?? _View?.PageTitle
        ?? string.Empty;
}
