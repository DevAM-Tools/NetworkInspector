// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>Which popups a <see cref="PopupLayer"/> renders. Not meant for direct use: the shell and the detached
/// window choose it.</summary>
/// <remarks>Public only because a Razor component's parameter type must be as visible as the component.</remarks>
public enum PopupLayerKind
{
    /// <summary>The page popups: the entries with a page; those of the shown page are visible, the others wait
    /// hidden.</summary>
    Page,

    /// <summary>The application-wide gates: the entries of no page (the close question), over the whole
    /// window.</summary>
    Window,
}

/// <summary>What one layer shows of the shared popup stack: the entries it renders in stack order, which of them are
/// visible, the
/// operable one, and how many are visible. Immutable.</summary>
/// <param name="Entries">The entries of the layer's kind, bottom first.</param>
/// <param name="Shown">Per entry: whether it is visible (the shown page's, or every gate).</param>
/// <param name="TopIndex">The index of the operable entry (the last visible one), or -1 when none is operable.</param>
/// <param name="ShownCount">How many entries are visible; 0 hides the layer.</param>
internal sealed record PopupLayerView(IReadOnlyList<OpenPopup> Entries, IReadOnlyList<bool> Shown, int TopIndex,
    int ShownCount)
{
    /// <summary>A layer with nothing to show.</summary>
    internal static PopupLayerView Empty { get; } = new([], [], -1, 0);
}

/// <summary>One popup layer of a window: renders one kind of entries of the shared popup stack (bottom first), watched
/// through the UI
/// state store. Not meant for direct use: the shell renders the page layer over its page column and the window layer
/// over everything;
/// a detached window renders only the window layer.</summary>
/// <remarks>Popups are UI state only: they block no command, job, or agent. The page layer lies in the shell body
/// (above the page's
/// popovers, below the gates); the window layer lies above the loading screen and below the license popup, outside the
/// shell body.
/// The page layer keeps the entries of other pages rendered but hidden, so typed text and a file browser's folder
/// survive a page
/// switch; a gate on screen makes no page popup operable.</remarks>
/// <seealso cref="PopupFrame"/>
public partial class PopupLayer : IDisposable
{
    #region State

    /// <summary>The id of the page the window shows (the page layer shows its entries), or null.</summary>
    [Parameter]
    public string? Page { get; set; }

    /// <summary>Which entries this layer renders.</summary>
    [Parameter]
    public PopupLayerKind Kind { get; set; }

    /// <summary>The composition (the popup service).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's script calls.</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The window's appearance (the language of the trail's titles).</summary>
    [CascadingParameter]
    private ShellView? _ViewState { get; set; }

    /// <summary>The whole stack now.</summary>
    private IReadOnlyList<OpenPopup> _Stack = [];

    /// <summary>What this layer shows of <see cref="_Stack"/>.</summary>
    private PopupLayerView _View = PopupLayerView.Empty;

    /// <summary>The titles of the visible entries up to the top one, bottom first (the top frame's trail).</summary>
    private IReadOnlyList<string> _TopTrail = [];

    /// <summary>The watch of the stack part.</summary>
    private IDisposable? _Watch;

    /// <summary>The number of entries of the last render.</summary>
    private int _Rendered;

    #endregion

    #region Arrangement

    /// <summary>Arranges a layer: the window layer takes the entries of no page, all visible; the page layer takes the
    /// entries with a
    /// page, visible when they belong to <paramref name="page"/>; neither takes a widget popup (an entry with a
    /// widget), which its
    /// widget's frames show. The top is the last visible entry, except in the page layer while a gate is open (the gate
    /// is operable
    /// instead).</summary>
    /// <param name="stack">The whole stack, bottom first.</param>
    /// <param name="kind">The layer.</param>
    /// <param name="page">The shown page, or null (no page entry is visible then).</param>
    /// <returns>The arrangement; <see cref="PopupLayerView.Empty"/> for an empty stack.</returns>
    /// <remarks>Cost: one pass over the stack (at most <c>ui.popupsOpen</c> entries), run per stack change and page
    /// switch.</remarks>
    internal static PopupLayerView Arrange(IReadOnlyList<OpenPopup> stack, PopupLayerKind kind, string? page)
    {
        ArgumentNullException.ThrowIfNull(stack);
        if (stack.Count == 0)
        {
            return PopupLayerView.Empty;
        }

        List<OpenPopup> entries = new(stack.Count);
        List<bool> shown = new(stack.Count);
        int top = -1;
        int count = 0;
        bool gateOpen = false;
        foreach (OpenPopup popup in stack)
        {
            // A widget popup shows in its widget's frames (WidgetFrame), never in a layer of the window.
            if (popup.WidgetId is not null)
            {
                continue;
            }

            gateOpen |= popup.Page is null;
            if ((kind == PopupLayerKind.Window) != (popup.Page is null))
            {
                continue;
            }

            bool visible = kind == PopupLayerKind.Window || string.Equals(popup.Page, page, StringComparison.Ordinal);
            entries.Add(popup);
            shown.Add(visible);
            if (visible)
            {
                top = entries.Count - 1;
                count++;
            }
        }

        // Invariant: a gate stops the whole window, so the page popups below it are not operable while it shows.
        if (kind == PopupLayerKind.Page && gateOpen)
        {
            top = -1;
        }

        return new PopupLayerView(entries, shown, top, count);
    }

    /// <summary>Arranges this layer for the current stack and page, and the trail of its top frame.</summary>
    private void _Arrange()
    {
        _View = Arrange(_Stack, Kind, Page);
        if (_View.TopIndex < 0)
        {
            _TopTrail = [];
            return;
        }

        // The trail names the visible entries of this layer up to the top one; only the top frame shows it.
        string language = _ViewState?.Language ?? "en";
        List<string> titles = [];
        for (int index = 0; index <= _View.TopIndex; index++)
        {
            if (_View.Shown[index])
            {
                titles.Add(PopupTitles.Of(_View.Entries[index], null, _Composition, language));
            }
        }

        _TopTrail = titles;
    }

    /// <summary>The trail of a frame: the top frame's titles, none for the others.</summary>
    /// <param name="index">The entry index.</param>
    /// <returns>The titles.</returns>
    private IReadOnlyList<string> _TrailOf(int index) => index == _View.TopIndex
        ? _TopTrail
        : [];

    #endregion

    #region Lifecycle

    /// <summary>Reads the stack.</summary>
    protected override void OnInitialized() => _Stack = _Composition.Popups.Stack.Value.Stack;

    /// <summary>Arranges for the shown page (a page switch) and the window language.</summary>
    protected override void OnParametersSet() => _Arrange();

    /// <summary>Watches the stack after the first interactive render; after an entry left, releases its focus trap (the
    /// frame left
    /// the document with this render, so the release runs here and not in the frame's dispose, which can run before the
    /// browser
    /// applied the removal).</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        if (_View.Entries.Count < _Rendered)
        {
            await _Script.ReleaseDetachedAsync().ConfigureAwait(true);
        }

        _Rendered = _View.Entries.Count;
        if (_Watch is not null)
        {
            return;
        }

        _Watch = _Composition.UiState.Watch(_Composition.Popups.Stack, state => _ = InvokeAsync(() =>
        {
            _Stack = state.Stack;
            _Arrange();
            StateHasChanged();
        }));
        _Stack = _Composition.Popups.Stack.Value.Stack;
        _Arrange();
        StateHasChanged();
    }

    /// <summary>Stops watching.</summary>
    public void Dispose()
    {
        _Watch?.Dispose();
        GC.SuppressFinalize(this);
    }

    #endregion
}
