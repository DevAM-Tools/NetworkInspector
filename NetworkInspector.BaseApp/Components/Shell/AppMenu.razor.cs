// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The one app menu, commands only: the application's and the plugins' branches, Profiles, and Help
/// (<see cref="AppMenuTree"/>), keyboard-operable as a WAI-ARIA menu; the pages live on the page rail, and the
/// application ends through
/// the Exit control at its foot (<see cref="RailExit"/>). Not meant for direct use: the
/// shell renders it at the top of the page rail, and with <see cref="InDrawer"/> inline in the phone drawer.</summary>
/// <remarks>The tree is rebuilt from the live state on a settings, profile, or contribution change and when the
/// application adds or
/// removes an entry while running (<see cref="AppMenuEntries.Changed"/>), coalesced through one
/// <see cref="RefreshCoalescer"/>, and each time the person opens the menu with its button (a click or an opening key),
/// so the
/// entries' check marks and enabled states (<see cref="AppMenuEntry.Checked"/>, <see cref="AppMenuEntry.State"/>) are
/// read at each
/// opening; the drawer's copy is created with each opening of the drawer. Cheap: a few dozen nodes; no per-render work
/// beyond the
/// parameters pass. Pages do not change it.</remarks>
public partial class AppMenu : IDisposable
{
    /// <summary>Whether this is the drawer's copy: the tree renders inline, without the root button, its top level
    /// under one node
    /// Menu that opens closed with every branch below it (shell.js opens one branch per level), and a leaf closes the
    /// drawer.</summary>
    [Parameter]
    public bool InDrawer { get; set; }

    /// <summary>The <c>data-menu</c> key of the drawer's Menu node; no node of <see cref="AppMenuTree"/> has it (its
    /// keys start with
    /// <c>app/</c>, <c>plugin/</c>, <c>profiles</c>, or <c>help</c>).
    /// Sync: <c>Shells.DrawerMenuKey</c> of the UI tests.
    /// </summary>
    private const string _DrawerMenuKey = "menu";

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The web registrations (the contributions).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The window's view state.</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The window's script calls.</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>Runs commands.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (the language of the labels).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The menu bar in the rail, or the inline menu in the drawer.</summary>
    private ElementReference _Root;

    /// <summary>The top-level nodes.</summary>
    private ImmutableArray<MenuNode> _Top = [];

    /// <summary>The coalescer of settings, profile, and contribution events.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The window language the tree was built in, or null before the first build.</summary>
    private string? _BuiltLanguage;

    /// <summary>The opening that waits for the render of the rebuilt tree: null for none, <see langword="true"/> for a
    /// click (an open
    /// menu closes), <see langword="false"/> for an opening key (the menu opens).</summary>
    /// <remarks>Invariant: shell.js leaves the opening of the button to this component (<c>data-menu-defer</c>), and
    /// <see cref="OnAfterRenderAsync"/> opens the menu only after the tree rebuilt for this opening was rendered, so
    /// the open menu
    /// never shows, and a click never runs, an entry of an earlier opening. Read and written on the circuit's
    /// dispatcher only.</remarks>
    private bool? _PendingOpen;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The window language.</summary>
    private string _Language => _View is { } view
        ? view.Language
        : "en";

    /// <summary>Builds the tree on the first pass and when the window language changed.</summary>
    /// <remarks>Perf: a parent render alone does not rebuild; the profile list reads the profile folders, so it runs
    /// only here
    /// and on a coalesced event.</remarks>
    protected override void OnParametersSet()
    {
        if (!string.Equals(_BuiltLanguage, _Language, StringComparison.Ordinal))
        {
            _Build();
        }
    }

    /// <summary>Starts the menu keys and the subscriptions after the first interactive render; after the render of a
    /// tree rebuilt
    /// for an opening, opens (or, for a click on the open menu, closes) the menu.</summary>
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
            _Composition.Settings.Applied += _OnSettingsApplied;
            _Composition.Profiles.ProfilesChanged += _OnSourceChanged;
            _Composition.Profiles.ProfileChanged += _OnSourceChanged;
            _Web.Shell.Changed += _OnSourceChanged;
            _Web.MenuEntries.Changed += _OnSourceChanged;
            await _Script.InitMenuAsync(_Root).ConfigureAwait(true);

            // A change between the prerender and the subscription is not lost: rebuild once more, coalesced.
            _Refresh.Signal();
        }

        // The render this call follows holds the tree rebuilt for the opening: only now does the menu open.
        if (_PendingOpen is { } toggle)
        {
            _PendingOpen = null;
            await _Script.OpenMenuRootAsync(_Root, toggle).ConfigureAwait(true);
        }
    }

    /// <summary>Builds the tree from the live state.</summary>
    private void _Build()
    {
        string language = _Language;
        _BuiltLanguage = language;
        PluginHost plugins = _Composition.Plugins;
        _Top = AppMenuTree.Build(new AppMenuInput(_Composition.Texts.Get<BaseTexts>(language), _Composition.Profiles
            .List(), _Composition.Profiles.Active,
            [.. _Web.Shell.Menu, .. _Web.MenuEntries.Current], _Web.Shell.Guides, label => label.Resolve(_Composition
                .Texts, language))
        {
            PluginDisabled = name => plugins.TryGetDisabled(name, out string? text)
                ? text
                : null,
            Submenus = _Web.Shell.Submenus,
            Icons = _Web.Icons,
            Failures = _Web.Shell,
            Messages = _Composition.Messages,
            Actions = _Composition.Actions.ForAction,
        });
    }

    /// <summary>Rebuilds and re-renders (dispatcher).</summary>
    private void _Reload()
    {
        _Build();
        StateHasChanged();
    }

    /// <summary>The menu button was clicked: rebuilds the tree, so the menu shows the entries' check marks and enabled
    /// states of
    /// this moment, and opens it (or closes the open menu) after the event's render
    /// (<see cref="_PendingOpen"/>).</summary>
    private void _Reopen()
    {
        _Build();
        _PendingOpen = true;
    }

    /// <summary>A key on the menu button: the keys that open the menu (Enter, Space, ArrowDown) rebuild the tree and
    /// open the menu
    /// after the event's render, focusing its first item; shell.js prevents the click those keys would cause.</summary>
    /// <param name="args">The key.</param>
    private void _ReopenByKey(KeyboardEventArgs args)
    {
        if (args.Key is "Enter" or " " or "ArrowDown")
        {
            _Build();
            _PendingOpen = false;
        }
    }

    /// <summary>The ARIA role of a leaf.</summary>
    /// <param name="node">The leaf.</param>
    /// <returns>The role.</returns>
    private static string _RoleOf(MenuNode node) => node.Role switch
    {
        MenuItemRole.Radio => "menuitemradio",
        MenuItemRole.Checkbox => "menuitemcheckbox",
        _ => "menuitem",
    };

    /// <summary>aria-checked of a radio or checkbox; null for a plain entry.</summary>
    /// <param name="node">The leaf.</param>
    /// <returns>The value, or null.</returns>
    private static string? _CheckedOf(MenuNode node)
    {
        if (node.Role is not (MenuItemRole.Radio or MenuItemRole.Checkbox))
        {
            return null;
        }

        return node.Checked
            ? "true"
            : "false";
    }

    /// <summary>The tooltip of a leaf: its reason while disabled, else its tooltip; null for none.</summary>
    /// <param name="node">The leaf.</param>
    /// <returns>The text, or null.</returns>
    private static string? _TipOf(MenuNode node) => node.Enabled
        ? node.Tooltip
        : node.Reason;

    /// <summary>Runs a leaf's command with origin Ui; in the drawer the drawer closes first, as a rail entry does. A
    /// disabled leaf
    /// runs nothing and leaves the drawer open: its tooltip says why.</summary>
    /// <param name="node">The leaf.</param>
    /// <returns>A task.</returns>
    private async Task _RunAsync(MenuNode node)
    {
        if (!node.Enabled)
        {
            return;
        }

        if (InDrawer)
        {
            _Session.CloseDrawer();
        }

        if (node.CommandName is { } command)
        {
            _ = await _Commands.RunAsync(command, node.ParametersJson, node.Target, node.Confirm).ConfigureAwait(true);
        }
    }

    /// <summary>A profile, contribution, or runtime entry event (any thread).</summary>
    /// <param name="sender">The source.</param>
    /// <param name="args">The event.</param>
    private void _OnSourceChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>Settings applied (any thread): the language of the labels may change.</summary>
    /// <param name="sender">The service.</param>
    /// <param name="args">The event.</param>
    private void _OnSettingsApplied(object? sender, SettingsAppliedEventArgs args) => _Refresh?.Signal();

    /// <summary>Stops the subscriptions.</summary>
    public void Dispose()
    {
        _Composition.Settings.Applied -= _OnSettingsApplied;
        _Composition.Profiles.ProfilesChanged -= _OnSourceChanged;
        _Composition.Profiles.ProfileChanged -= _OnSourceChanged;
        _Web.Shell.Changed -= _OnSourceChanged;
        _Web.MenuEntries.Changed -= _OnSourceChanged;
        _Refresh?.Dispose();
        GC.SuppressFinalize(this);
    }
}
