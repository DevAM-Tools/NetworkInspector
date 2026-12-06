// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>What <c>shell.js</c> calls back into: window-level events. Every argument is untrusted browser
/// input.</summary>
/// <remarks>Created by <see cref="AppearanceHost"/> per window; runs on the circuit's dispatcher.
/// <para>Security: the arguments only select among things this window may already do; a wrong or forged call at worst
/// closes a
/// popover, opens an empty context menu, or computes a tooltip text this window registered. Threat: a forged call that
/// allocates
/// or throws. Mitigation: strings are length-bounded and numbers must be finite before use; a tooltip key only looks up
/// this
/// window's registrations. Rejected: trusting the script (any page script or extension can call the bridge). Residual
/// risk: none
/// beyond the window's own actions.</para></remarks>
public sealed class ShellCallbacks
{
    /// <summary>The longest context-menu key, focus id, or tooltip key accepted from the browser.</summary>
    private const int _MaxKey = 128;

    /// <summary>The window's view state.</summary>
    private readonly ShellSession _Session;

    /// <summary>The window's context menu.</summary>
    private readonly ContextMenuService _ContextMenu;

    /// <summary>The window's popover.</summary>
    private readonly PopoverService _Popovers;

    /// <summary>The window's tooltip texts computed when shown.</summary>
    private readonly TipSources _Tips;

    /// <summary>Creates the callbacks of one window.</summary>
    /// <param name="session">The window's view state.</param>
    /// <param name="contextMenu">The window's context menu.</param>
    /// <param name="popovers">The window's popover.</param>
    /// <param name="tips">The window's tooltip sources.</param>
    internal ShellCallbacks(ShellSession session, ContextMenuService contextMenu, PopoverService popovers,
        TipSources tips)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(contextMenu);
        ArgumentNullException.ThrowIfNull(popovers);
        ArgumentNullException.ThrowIfNull(tips);
        _Session = session;
        _ContextMenu = contextMenu;
        _Popovers = popovers;
        _Tips = tips;
    }

    /// <summary>The tooltip text of an element with <c>data-tip-source</c>, computed now; <c>shell.js</c> asks when the
    /// tooltip
    /// shows.</summary>
    /// <param name="key">The element's key; untrusted.</param>
    /// <returns>The text, or null for no tooltip: an empty or too long key, an unknown key, or a function that answered
    /// nothing or
    /// threw (<see cref="TipSources.Resolve"/>).</returns>
    /// <remarks>Security: threat, a forged key from any page script. Mitigation: the key is bounded to 128 characters
    /// and only
    /// looks up this window's registrations; the browser shows the answer as text only. Residual risk: none, a forged
    /// key at most
    /// computes a text this window would show anyway.</remarks>
    [JSInvokable]
    public string? TipText(string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length > _MaxKey)
        {
            return null;
        }

        return _Tips.Resolve(key);
    }

    /// <summary>Set by the popup layer while it is rendered, cleared in its dispose: cancels the top popup.</summary>
    internal Func<ValueTask>? CancelTopPopup { get; set; }

    /// <summary>Context menu request at client coordinates; an unknown, empty, or too long key, or non-finite
    /// coordinates are
    /// ignored.</summary>
    /// <param name="key">The <c>data-ctx</c> key of the element.</param>
    /// <param name="clientX">Client x of the pointer or the element's lower left corner.</param>
    /// <param name="clientY">Client y.</param>
    /// <param name="returnFocusId">The id of the element focus returns to, or empty.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task OpenContextMenu(string key, double clientX, double clientY, string returnFocusId)
    {
        if (string.IsNullOrEmpty(key) || key.Length > _MaxKey || !double.IsFinite(clientX) || !double.IsFinite(clientY))
        {
            return Task.CompletedTask;
        }

        string focus = returnFocusId is { Length: <= _MaxKey }
            ? returnFocusId
            : string.Empty;
        _ = _ContextMenu.TryOpenKey(key, clientX, clientY, focus);
        return Task.CompletedTask;
    }

    /// <summary>Closes the open popover (Escape or press outside).</summary>
    [JSInvokable]
    public void ClosePopover() => _Popovers.Close();

    /// <summary>Closes the open context menu (Escape, Tab, or press outside).</summary>
    [JSInvokable]
    public void CloseContextMenu() => _ContextMenu.Close();

    /// <summary>Closes the drawer (Escape or the window grew into the tablet band).</summary>
    [JSInvokable]
    public void CloseDrawer() => _Session.CloseDrawer();

    /// <summary>The document became visible or hidden.</summary>
    /// <param name="visible">Whether it is visible.</param>
    [JSInvokable]
    public void SetVisible(bool visible) => _Session.SetVisible(visible);

    /// <summary>Escape inside the top popup frame; forwards to <see cref="CancelTopPopup"/> when set.</summary>
    /// <returns>A task.</returns>
    [JSInvokable]
    public async Task CancelRequested()
    {
        if (CancelTopPopup is { } cancel)
        {
            await cancel().ConfigureAwait(true);
        }
    }
}
