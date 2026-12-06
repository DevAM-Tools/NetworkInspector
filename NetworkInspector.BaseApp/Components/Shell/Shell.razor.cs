// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The frame of every window, routed at <c>/</c> and <c>/{page id}</c>: the page rail with the app menu on top
/// and the
/// collapse button and the Exit control (<see cref="RailExit"/>) at its foot (below the tablet band (744 layout px) a
/// drawer that the
/// phone app-menu button opens: the menu and the pages in one scroll box, the Exit control below it), the top row that
/// the shown page owns
/// (its <see cref="PageTopRow"/>, else the default title), the notice strip, the page area (the only scroll region),
/// the status bar,
/// the page popups over the page column, and the layers above them (window-wide popups, loading screen, license popup).
/// The shell
/// has no toolbar or menu bar of its own. Blazor keeps the routed instance across navigations, so the shell state
/// survives a page
/// change.</summary>
/// <remarks>Render mode Interactive Server (owner decision): the prerender paints the shared open page and the gate
/// state, so a
/// late window shows them at once. Until the licenses are accepted the window shows the license popup above the shell
/// and no page.
/// Subscriptions start after the first interactive render; events from other threads go through one
/// <see cref="RefreshCoalescer"/>.</remarks>
public partial class Shell : IDisposable
{
    /// <summary>The page id of the address (<c>/counter</c>), or null at <c>/</c>.</summary>
    [Parameter]
    public string? Address { get; set; }

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's view state.</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The window's script calls.</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>Runs commands (the collapse button).</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The profile appearance (the language of the title).</summary>
    [Inject]
    private Appearance _Appearance { get; set; } = null!;

    /// <summary>The drawer element while open.</summary>
    private ElementReference _Drawer;

    /// <summary>Whether the drawer trap ran for the open drawer.</summary>
    private bool _DrawerTrapped;

    /// <summary>Whether the licenses are accepted.</summary>
    private bool _GateOpen;

    /// <summary>Whether every plugin settled.</summary>
    private bool _Settled;

    /// <summary>
    /// The profile setting of the collapsed page rail. Sync: <c>BaseSettings.MenuCollapsed</c> in the core (its key
    /// and its
    /// default on), which the web package cannot reference.</summary>
    private const string _MenuCollapsedKey = "ui.menuCollapsed";

    /// <summary>Whether the page rail shows icons only (titles become tooltips).</summary>
    private bool _MenuCollapsed;

    /// <summary>The shown page, or null.</summary>
    private PageDeclaration? _Shown;

    /// <summary>The coalescer of gate, plugin, and settings events.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The top row's default title and <see cref="ShellView.PageTitle"/>: the shown page's title in the window
    /// language.</summary>
    private string _Title => _Shown is { } page
        ? page.Title.Resolve(_Composition.Texts, _Appearance.Language)
        : _Composition.Identity.DisplayName;

    /// <summary>The license popup: shown whenever the gate is closed; acceptance is the only way past it.</summary>
    private bool _ShowLicensePopup => !_GateOpen;

    /// <summary>The page host renders only after acceptance: until then the window shows the popup above an empty page
    /// area, so
    /// neither a rail click nor an address (<c>/about</c>) opens a page, and no deep link turns into
    /// <c>ui.navigate</c>. After
    /// acceptance the host starts with the window's address, so a deep link typed before acceptance opens
    /// then.</summary>
    /// <remarks>Security: threat, a page used or read past the license gate. Mitigation: no page host at all, on top of
    /// the inert shell
    /// body under the popup, so no page component runs (no timers, no prerender of a deep link) until acceptance.
    /// Rejected: refusing
    /// pages one by one in the host, because About is declared reachable before acceptance (agents read the licenses),
    /// so its address
    /// would still show it under the popup. Residual risk: none known; the agent surface keeps its own gate per
    /// command.
    /// <para>Invariant: the page host and the pages it shows (About among them) and the page rail keep no gate state of
    /// their own; they
    /// rely on this property and on the inert shell body under the popup, and on the gate never closing
    /// again.</para></remarks>
    private bool _ShowPage => _GateOpen;

    /// <summary>The loading screen: accepted, and plugins are still loading or starting.</summary>
    private bool _ShowLoading => _GateOpen && !_Settled;

    /// <summary>The whole shell body is inert under an application-wide gate (the license popup, the loading screen, a
    /// window-wide
    /// popup) and under the drawer.</summary>
    private bool _BodyInert => _ShowLicensePopup || _ShowLoading || _Session.DrawerOpen || _HasWindowPopup(_Popups);

    /// <summary>The page's area (top row, notice, page area) is inert under a page popup of the shown page; the page
    /// rail, the app
    /// menu, and the status bar stay operable.</summary>
    private bool _PageInert => _HasPagePopup(_Popups, _Shown?.Id);

    /// <summary>The shared popup stack now (bottom first).</summary>
    private IReadOnlyList<OpenPopup> _Popups = [];

    /// <summary>Whether the stack holds a gate of no page.</summary>
    /// <param name="stack">The stack.</param>
    /// <returns><see langword="true"/> when a window-wide popup is open.</returns>
    private static bool _HasWindowPopup(IReadOnlyList<OpenPopup> stack)
    {
        foreach (OpenPopup popup in stack)
        {
            if (popup.Page is null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the stack holds a page popup of a page; a widget popup does not count (it makes only its
    /// widget's frame inert,
    /// the rest of the page stays usable).</summary>
    /// <param name="stack">The stack.</param>
    /// <param name="page">The shown page, or null (then none).</param>
    /// <returns><see langword="true"/> when a page popup of <paramref name="page"/> is open.</returns>
    private static bool _HasPagePopup(IReadOnlyList<OpenPopup> stack, string? page)
    {
        if (page is null)
        {
            return false;
        }

        foreach (OpenPopup popup in stack)
        {
            if (popup.WidgetId is null && string.Equals(popup.Page, page, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The watch of the popup stack.</summary>
    private IDisposable? _PopupWatch;

    /// <summary>Reads the gate, the plugins, and the menu state.</summary>
    protected override void OnInitialized() => _Read();

    /// <summary>Subscribes after the first interactive render; traps and releases the drawer's focus.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        if (_Refresh is null)
        {
            _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_Reload), 10, _Session, _Composition
                .Messages);
            _Composition.Licenses.Changed += _OnSourceChanged;
            _Composition.Plugins.Changed += _OnSourceChanged;
            _Composition.Settings.Applied += _OnSettingsApplied;
            _Composition.Profiles.ProfileChanged += _OnProfileChanged;
            _Session.Changed += _OnSessionChanged;
            _PopupWatch = _Composition.UiState.Watch(_Composition.Popups.Stack, state => _ = InvokeAsync(() =>
            {
                _Popups = state.Stack;
                StateHasChanged();
            }));

            // A change between the prerender and the subscription is not lost: read once more.
            _Reload();
        }

        if (_Session.DrawerOpen && !_DrawerTrapped)
        {
            _DrawerTrapped = true;
            await _Script.TrapFocusAsync(_Drawer, null, "drawer").ConfigureAwait(true);
        }
        else if (!_Session.DrawerOpen && _DrawerTrapped)
        {
            _DrawerTrapped = false;
            await _Script.ReleaseDetachedAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Reads the state.</summary>
    private void _Read()
    {
        _GateOpen = _Composition.Licenses.IsOpen;
        _Settled = _Composition.Plugins.AllSettled;
        _Popups = _Composition.Popups.Stack.Value.Stack;
        // Collapsed unless the profile says expanded: an unset or unreadable value reads as the default on.
        _MenuCollapsed = _Composition.Settings.View(SettingScopeId.Profile).GetBoolSetting(_MenuCollapsedKey) != false;
    }

    /// <summary>Reads the state and re-renders (dispatcher).</summary>
    private void _Reload()
    {
        _Read();
        StateHasChanged();
    }

    /// <summary>Collapses or expands the page rail through <c>ui.menuCollapsed.set</c> (stored per profile; every
    /// window follows).</summary>
    /// <returns>A task.</returns>
    private async Task _ToggleCollapsedAsync() =>
        _ = await _Commands.RunAsync("ui.menuCollapsed.set", _MenuCollapsed ? "{\"value\":false}" : "{\"value\":true}").ConfigureAwait(true);

    /// <summary>The page host shows another page: the title follows.</summary>
    /// <param name="page">The shown page, or null.</param>
    private void _OnShown(PageDeclaration? page)
    {
        if (!ReferenceEquals(page, _Shown))
        {
            _Shown = page;
            StateHasChanged();
        }
    }

    /// <summary>The gate or the plugins changed (any thread).</summary>
    /// <param name="sender">The source.</param>
    /// <param name="args">The event.</param>
    private void _OnSourceChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>Settings applied (any thread): the menu state may have changed.</summary>
    /// <param name="sender">The service.</param>
    /// <param name="args">The event.</param>
    private void _OnSettingsApplied(object? sender, SettingsAppliedEventArgs args) => _Refresh?.Signal();

    /// <summary>A profile switch (any thread): a switch that dropped pending values tells every window so; the new
    /// appearance
    /// arrives through the settings refresh.</summary>
    /// <param name="sender">The profiles.</param>
    /// <param name="args">The switch.</param>
    private void _OnProfileChanged(object? sender, ProfileChangedEventArgs args)
    {
        _Refresh?.Signal();
        if (args.DiscardedPendingKeys.Count == 0)
        {
            return;
        }

        string text = _Texts.Current.PendingDiscarded(args.DiscardedPendingKeys.Count, args.NewName);
        _ = InvokeAsync(() =>
        {
            _Session.AddNotice(new ShellNotice("profile-discarded", text, null, null));
            StateHasChanged();
        });
    }

    /// <summary>The window's view state changed (dispatcher).</summary>
    private void _OnSessionChanged() => StateHasChanged();

    /// <summary>Stops the subscriptions.</summary>
    public void Dispose()
    {
        _Composition.Licenses.Changed -= _OnSourceChanged;
        _Composition.Plugins.Changed -= _OnSourceChanged;
        _Composition.Settings.Applied -= _OnSettingsApplied;
        _Composition.Profiles.ProfileChanged -= _OnProfileChanged;
        _Session.Changed -= _OnSessionChanged;
        _PopupWatch?.Dispose();
        _Refresh?.Dispose();
        GC.SuppressFinalize(this);
    }
}
