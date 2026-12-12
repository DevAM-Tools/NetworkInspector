// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>Typed calls into <c>shell.js</c> for one circuit: the only place that names a module function.</summary>
/// <param name="js">The circuit's JavaScript runtime.</param>
/// <remarks>Registered scoped (one per circuit). Used on the circuit's dispatcher only; not thread-safe by design. The
/// module is
/// imported once: the import task is stored before the first await, so two components that call in the same render
/// batch await
/// the same import. The import URL equals the URL of the script tag in <see cref="Tooltip"/>, so the browser runs the
/// module
/// once and both share its state (never a fingerprinted URL, which would load it twice). Every call ends quietly when
/// the
/// circuit is gone (<see cref="JSDisconnectedException"/>) or the call was cancelled; a script error
/// (<see cref="JSException"/>)
/// is a bug of the module and propagates. Never call before the first interactive render: interop is not available
/// during the
/// prerender.</remarks>
internal sealed class ShellScript(IJSRuntime js) : IAsyncDisposable
{
    /// <summary>The module URL. Sync: the script tag of Tooltip.razor.</summary>
    internal const string ModuleUrl = "./_content/NetworkInspector.BaseApp/shell.js";

    /// <summary>The import, started by the first call.</summary>
    private Task<IJSObjectReference>? _Import;

    /// <summary>Hands the window's callbacks to the module (<c>register(ref)</c>); a second call replaces the
    /// first.</summary>
    /// <param name="callbacks">The callbacks reference.</param>
    /// <returns>A task.</returns>
    internal ValueTask RegisterAsync(DotNetObjectReference<ShellCallbacks> callbacks) => _CallAsync("register", callbacks);

    /// <summary>Releases the callbacks (<c>unregister()</c>) before the reference is disposed.</summary>
    /// <returns>A task.</returns>
    internal ValueTask UnregisterAsync() => _CallAsync("unregister");

    /// <summary>Sets <c>data-theme</c> and <c>lang</c> on <c>html</c> and the chosen UI scale; the script writes the
    /// scale this
    /// window shows (<c>style.fontSize</c> in percent, capped so the window keeps 320 layout px) and
    /// <c>data-band</c>.</summary>
    /// <param name="theme"><c>dark</c> or <c>light</c>.</param>
    /// <param name="scalePercent">The chosen UI scale in percent.</param>
    /// <param name="language">The language code.</param>
    /// <returns>A task.</returns>
    internal ValueTask SetAppearanceAsync(string theme, int scalePercent, string language) =>
        _CallAsync("setAppearance", theme, scalePercent, language);

    /// <summary>Fills the scale notes of the window (<c>fillScaleNotes()</c>): each <c>[data-scale-note]</c> shows its
    /// template with
    /// the shown and the chosen scale while the window is too narrow for the chosen one, else it stays hidden. Called
    /// after a note
    /// rendered; the script fills the notes again on every resize and appearance change by itself.</summary>
    /// <returns>A task.</returns>
    /// <remarks>
    /// Sync: <c>fillScaleNotes</c> in shell.js and <see cref="BaseTexts.ScaleShownNote"/> (the template).
    /// </remarks>
    internal ValueTask FillScaleNotesAsync() => _CallAsync("fillScaleNotes");

    /// <summary>Whether the browser reports <c>(pointer: coarse)</c> (<c>isCoarsePointer()</c>).</summary>
    /// <returns><see langword="true"/> on coarse-pointer (touch) contexts; <see langword="false"/> otherwise or when
    /// the circuit ended.</returns>
    internal async ValueTask<bool> IsCoarsePointerAsync()
    {
        try
        {
            IJSObjectReference module = await _ModuleAsync().ConfigureAwait(true);
            return await module.InvokeAsync<bool>("isCoarsePointer").ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            return false;
        }
    }

    /// <summary>Sets the note that ends a tooltip cut at its bound (<c>setTipNote(text)</c>, written into
    /// <c>data-more</c> of the
    /// window's tooltip element); until the first call the tooltip ends a cut text with <c>…</c> alone.</summary>
    /// <param name="text">The note in the window's language, for example
    /// <see cref="BaseTexts.TooltipContinues"/>.</param>
    /// <returns>A task.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <remarks>
    /// The tooltip layer shows it as text only (<c>textContent</c>). Sync: <see cref="TooltipBound"/> (the bound the
    /// note
    /// marks).</remarks>
    internal ValueTask SetTipNoteAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return _CallAsync("setTipNote", text);
    }

    /// <summary>Traps Tab inside <paramref name="element"/>, focuses its first control (<c>[data-autofocus]</c> first),
    /// closes on
    /// Escape or a press outside through the registered callbacks, and returns focus to <paramref name="trigger"/> on
    /// <see cref="ReleaseFocusAsync"/>.</summary>
    /// <param name="element">The trapping element.</param>
    /// <param name="trigger">Where focus returns, or null for the element that had it.</param>
    /// <param name="kind"><c>popover</c>, <c>drawer</c>, or <c>modal</c>: what Escape and a press outside
    /// close.</param>
    /// <returns>A task.</returns>
    internal ValueTask TrapFocusAsync(ElementReference element, ElementReference? trigger, string kind) =>
        _CallAsync("trapFocus", element, trigger, kind);

    /// <summary>Ends the trap of <paramref name="element"/> and restores focus; called from the owner's
    /// dispose.</summary>
    /// <param name="element">The trapping element.</param>
    /// <returns>A task.</returns>
    internal ValueTask ReleaseFocusAsync(ElementReference element) => _CallAsync("releaseFocus", element);

    /// <summary>Ends every trap whose element left the document (a closed popover or menu) and restores focus to its
    /// trigger.</summary>
    /// <returns>A task.</returns>
    internal ValueTask ReleaseDetachedAsync() => _CallAsync("releaseDetached");

    /// <summary>Places the context menu at client coordinates inside the viewport, traps focus in it, focuses its first
    /// item, and
    /// returns focus to the element with <paramref name="returnFocusId"/> when it closes.</summary>
    /// <param name="menu">The menu element.</param>
    /// <param name="clientX">Client x.</param>
    /// <param name="clientY">Client y.</param>
    /// <param name="returnFocusId">The id of the element that opened it, or empty.</param>
    /// <returns>A task.</returns>
    internal ValueTask OpenContextMenuAsync(ElementReference menu, double clientX, double clientY,
        string returnFocusId) =>
        _CallAsync("openContextMenu", menu, clientX, clientY, returnFocusId);

    /// <summary>Records the return target and traps focus for a popup frame (popups); <see cref="PopFocusAsync"/>
    /// restores it.</summary>
    /// <param name="frame">The popup frame.</param>
    /// <returns>A task.</returns>
    internal ValueTask PushFocusAsync(ElementReference frame) => _CallAsync("trapFocus", frame, null, "modal");

    /// <summary>Ends the trap of a popup frame and restores focus.</summary>
    /// <param name="frame">The popup frame.</param>
    /// <returns>A task.</returns>
    internal ValueTask PopFocusAsync(ElementReference frame) => _CallAsync("releaseFocus", frame);

    /// <summary>Shows one toast in this window (<c>showToast(text, kind)</c>; the time comes from
    /// <c>--toast-time</c>).</summary>
    /// <param name="text">The text.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>A task.</returns>
    internal ValueTask ShowToastAsync(string text, ToastKind kind) =>
        _CallAsync("showToast", text, kind.ToString().ToLowerInvariant());

    /// <summary>Writes <paramref name="text"/> to the clipboard through <c>clipboard.js</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>False when the browser refused or the circuit is gone.</returns>
    internal async ValueTask<bool> CopyTextAsync(string text)
    {
        try
        {
            IJSObjectReference module = await _ModuleAsync().ConfigureAwait(true);
            return await module.InvokeAsync<bool>("copyText", text).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            return false;
        }
    }

    /// <summary>Roving tabindex and arrow keys of a tab list (<c>initTabs(element)</c>).</summary>
    /// <param name="element">The tab list.</param>
    /// <returns>A task.</returns>
    internal ValueTask InitTabsAsync(ElementReference element) => _CallAsync("initTabs", element);

    /// <summary>Scrolls the first row of the one open group of a Settings panel into view, as near as it needs
    /// (<c>scrollToOpenGroup(panel)</c>); nothing happens when no group is open or the open group shows no
    /// row.</summary>
    /// <param name="panel">The Settings tab panel.</param>
    /// <returns>A task.</returns>
    /// <remarks>Called after a link opened only its group; the script finds that group by its expanded head, so no text
    /// of the link
    /// reaches a selector.
    /// Sync: the class names <c>ni-settings-group</c>, <c>ni-settings-group-head</c>, and <c>ni-settings-row</c>
    /// of SettingsPage.razor and <c>scrollToOpenGroup</c> in shell.js.</remarks>
    internal ValueTask ScrollToOpenGroupAsync(ElementReference panel) => _CallAsync("scrollToOpenGroup", panel);

    /// <summary>Scrolls the element with the id <paramref name="partId"/> below <paramref name="root"/> to the top of
    /// its scroll area
    /// (<c>scrollToPart(root, partId)</c>); nothing happens when no such element is there.</summary>
    /// <param name="root">The page's root element.</param>
    /// <param name="partId">The element id of the part, for example <c>licenses</c> on About.</param>
    /// <returns>A task.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partId"/> is null.</exception>
    /// <remarks>Not <see cref="ScrollToOpenGroupAsync"/>: that one finds a Settings group by its expanded head and
    /// scrolls only as
    /// far as needed; a part opened by its address starts at the top. Sync: <c>scrollToPart</c> in shell.js.</remarks>
    internal ValueTask ScrollToPartAsync(ElementReference root, string partId)
    {
        ArgumentNullException.ThrowIfNull(partId);
        return _CallAsync("scrollToPart", root, partId);
    }

    /// <summary>Menu keys of the app menu, a page's menu bar, and the context menu (<c>initMenu(root)</c>).</summary>
    /// <param name="root">The menu bar or menu.</param>
    /// <param name="focusFirst">Whether to focus the first item at once (a context menu).</param>
    /// <returns>A task.</returns>
    internal ValueTask InitMenuAsync(ElementReference root, bool focusFirst = false) => _CallAsync("initMenu", root,
        focusFirst);

    /// <summary>Opens the menu of the root's deferred opener (<c>data-menu-defer</c>) and focuses its first item, or
    /// with
    /// <paramref name="toggle"/> closes it when it is open (<c>openMenuRoot(root, toggle)</c>); called after the
    /// rebuilt tree rendered.</summary>
    /// <param name="root">The menu bar.</param>
    /// <param name="toggle">Whether an open menu closes (a click) instead of staying open (an opening key).</param>
    /// <returns>A task.</returns>
    internal ValueTask OpenMenuRootAsync(ElementReference root, bool toggle) => _CallAsync("openMenuRoot", root, toggle);

    /// <summary>Releases the module: its own <c>dispose()</c>, then the reference; each step ends quietly when the
    /// circuit is gone.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_Import is not { IsCompletedSuccessfully: true } import)
        {
            return;
        }

        IJSObjectReference module = await import.ConfigureAwait(false);
        try
        {
            await module.InvokeVoidAsync("dispose").ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The circuit is gone; the browser dropped the module with the page.
        }

        try
        {
            await module.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // Same: nothing left to release.
        }
    }

    /// <summary>Imports the module once, retrying after a failed or canceled import.</summary>
    /// <returns>The module.</returns>
    private Task<IJSObjectReference> _ModuleAsync()
    {
        if (_Import is null || _Import.IsCanceled || _Import.IsFaulted)
        {
            _Import = js.InvokeAsync<IJSObjectReference>("import", ModuleUrl).AsTask();
        }

        return _Import;
    }

    /// <summary>Calls one module function; a gone circuit or a cancelled call ends quietly.</summary>
    /// <param name="function">The function name.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>A task.</returns>
    private async ValueTask _CallAsync(string function, params object?[] arguments)
    {
        try
        {
            IJSObjectReference module = await _ModuleAsync().ConfigureAwait(true);
            await module.InvokeVoidAsync(function, arguments).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The window closed or the circuit ended: nothing to update.
        }
    }
}
