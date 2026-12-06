// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>What a badge marks.</summary>
public enum BadgeKind : byte
{
    /// <summary>The plugin mark: the plugin's UI name next to its page or menu entry.</summary>
    Plugin,

    /// <summary>A number or short count (no live region: it is read with its entry).</summary>
    Count,

    /// <summary>The owner name of a widget.</summary>
    Owner,
}

/// <summary>A small label next to a menu entry or a title; long text ellipsizes and shows in its tooltip.</summary>
public partial class Badge
{
    /// <summary>What the badge marks.</summary>
    [Parameter, EditorRequired]
    public BadgeKind Kind { get; set; }

    /// <summary>The text.</summary>
    [Parameter, EditorRequired]
    public string Text { get; set; } = string.Empty;

    /// <summary>The tooltip on hover of the badge, for example the exact count behind <c>999+</c>; null (the default)
    /// shows the whole
    /// text as tooltip only while the text is cut. It informs and names nothing: the badge's entry carries what
    /// assistive technology
    /// reads.</summary>
    [Parameter]
    public string? Tip { get; set; }

    /// <summary>The kind class.</summary>
    private string _KindClass => Kind switch
    {
        BadgeKind.Plugin => "ni-badge-plugin",
        BadgeKind.Count => "ni-badge-count",
        _ => "ni-badge-owner",
    };
}
