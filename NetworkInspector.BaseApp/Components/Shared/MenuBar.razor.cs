// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>A classic menu bar (File, View, …) that a page places in its <see cref="PageTopRow"/>: keyboard-operable as
/// a WAI-ARIA
/// menu bar (arrow keys between roots and inside menus, Enter or ArrowDown opens, Escape closes one level). A leaf runs
/// its command
/// with origin Ui; a root or submenu only opens. It is page content, never application chrome: the app menu is the one
/// application-wide menu.</summary>
/// <remarks>The roots are mapped to the shell's menu nodes on every parameters pass (a few nodes; no work per render
/// beyond that).
/// Outside a top row it works too: it is a component. Render mode: the page's (Interactive Server in the
/// shell).</remarks>
/// <example>
/// <code>
/// &lt;PageTopRow Custom="true"&gt;&lt;MenuBar Label="Gallery menu" Roots="@_Roots" /&gt;&lt;/PageTopRow&gt;
///
/// _Roots = [new MenuBarItem("file", "File", Children: [new MenuBarItem("file/new", "New counter", "ui.popup.open",
/// json)])];
/// </code>
/// </example>
/// <seealso cref="MenuBarItem"/>
/// <seealso cref="PageTopRow"/>
public partial class MenuBar
{
    /// <summary>The accessible name of the menu bar.</summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>The roots in order.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<MenuBarItem> Roots { get; set; } = [];

    /// <summary>Runs commands.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The window's script calls.</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The menu bar element.</summary>
    private ElementReference _Bar;

    /// <summary>The roots as menu nodes.</summary>
    private ImmutableArray<MenuNode> _Roots = [];

    /// <summary>Whether the menu keys are started.</summary>
    private bool _Started;

    /// <summary>Checks the parameters and maps the roots.</summary>
    /// <exception cref="ArgumentException">The label is empty, or an item has an empty key or label, or two items share
    /// a key.</exception>
    /// <exception cref="ArgumentNullException"><see cref="Roots"/> is null.</exception>
    protected override void OnParametersSet()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Label);
        _Roots = ToNodes(Roots);
    }

    /// <summary>Starts the menu keys after the first interactive render.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Started)
        {
            return;
        }

        _Started = true;
        await _Script.InitMenuAsync(_Bar).ConfigureAwait(true);
    }

    /// <summary>Maps the items to menu nodes: an item with children becomes a submenu (its command is ignored), any
    /// other a leaf.</summary>
    /// <param name="roots">The roots.</param>
    /// <returns>The nodes in order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="roots"/> or an item is null.</exception>
    /// <exception cref="ArgumentException">An item has an empty key or label, or two items share a key (Blazor needs
    /// unique
    /// <c>@key</c> values).</exception>
    internal static ImmutableArray<MenuNode> ToNodes(IReadOnlyList<MenuBarItem> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        HashSet<string> keys = new(StringComparer.Ordinal);
        return _Map(roots, keys);
    }

    /// <summary>Maps one level.</summary>
    /// <param name="items">The items of the level.</param>
    /// <param name="keys">The keys seen so far in the whole bar.</param>
    /// <returns>The nodes.</returns>
    private static ImmutableArray<MenuNode> _Map(IReadOnlyList<MenuBarItem> items, HashSet<string> keys)
    {
        ImmutableArray<MenuNode>.Builder nodes = ImmutableArray.CreateBuilder<MenuNode>(items.Count);
        foreach (MenuBarItem item in items)
        {
            ArgumentNullException.ThrowIfNull(item);
            ArgumentException.ThrowIfNullOrWhiteSpace(item.Key);
            ArgumentException.ThrowIfNullOrWhiteSpace(item.Label);
            if (!keys.Add(item.Key))
            {
                throw new ArgumentException(Invariant($"The menu bar key {item.Key} is used twice."), nameof(items));
            }

            // A submenu only opens: its own command, if any, never runs.
            bool enabled = item.DisabledReason is null;
            nodes.Add(item.Children is { Count: > 0 } children
                ? new MenuNode(item.Key, item.Label, MenuItemRole.Submenu, null, null, null, false, null, _Map(children,
                    keys), Tooltip: item.Tooltip)
                : new MenuNode(item.Key, item.Label, MenuItemRole.Item, item.CommandName, item.ParametersJson, item
                    .Target, false, null, [], Tooltip: item.Tooltip, Enabled: enabled, Reason: item.DisabledReason));
        }

        return nodes.MoveToImmutable();
    }

    /// <summary>The tooltip of a leaf: its disabled reason while disabled, else its tooltip.</summary>
    /// <param name="node">The leaf.</param>
    /// <returns>The tooltip, or null.</returns>
    private static string? _TipOf(MenuNode node) => node.Enabled
        ? node.Tooltip
        : node.Reason;

    /// <summary>Runs a leaf's command with origin Ui; a disabled leaf or one without command does nothing.</summary>
    /// <param name="node">The leaf.</param>
    /// <returns>A task.</returns>
    private async Task _RunAsync(MenuNode node)
    {
        if (node.Enabled && node.CommandName is { } command)
        {
            _ = await _Commands.RunAsync(command, node.ParametersJson, node.Target).ConfigureAwait(true);
        }
    }
}
