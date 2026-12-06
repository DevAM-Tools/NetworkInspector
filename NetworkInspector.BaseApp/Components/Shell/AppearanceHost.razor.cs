// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The window-level host of every shell frame: it cascades the live <see cref="ShellView"/> (theme, UI scale,
/// language)
/// and the window's <see cref="ShellCallbacks"/>, sets the appearance on <c>html</c>, and renders the context menu and
/// the toast.
/// Not meant for direct use: the shell and the detached layout render it.</summary>
/// <remarks>A new <see cref="ShellView"/> on every appearance change re-renders the views without re-creating them, so
/// typed
/// text, scroll positions, and open popups stay when the language changes. Sources (settings applied, profile changed)
/// arrive on
/// other threads and go through one <see cref="RefreshCoalescer"/>. Subscriptions start after the first interactive
/// render.</remarks>
public partial class AppearanceHost : IAsyncDisposable
{
    /// <summary>The profile appearance.</summary>
    [Inject]
    private Appearance _Appearance { get; set; } = null!;

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's view state.</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The window's context menu.</summary>
    [Inject]
    private ContextMenuService _ContextMenu { get; set; } = null!;

    /// <summary>The window's popover.</summary>
    [Inject]
    private PopoverService _Popovers { get; set; } = null!;

    /// <summary>The window's tooltip texts computed when shown (answered through the callbacks).</summary>
    [Inject]
    private TipSources _Tips { get; set; } = null!;

    /// <summary>The window's script calls.</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The frame inside the host.</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>The title of the shown page, cascaded as <see cref="ShellView.PageTitle"/>; null where no page
    /// shows.</summary>
    [Parameter]
    public string? PageTitle { get; set; }

    /// <summary>The cascaded appearance.</summary>
    private ShellView _View = new("en", "dark", 100, 0);

    /// <summary>The cascaded callbacks.</summary>
    private ShellCallbacks _Callbacks = null!;

    /// <summary>The callbacks reference handed to the script.</summary>
    private DotNetObjectReference<ShellCallbacks>? _Reference;

    /// <summary>The coalescer of appearance changes.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The appearance last set on html.</summary>
    private ShellView? _Applied;

    /// <summary>Reads the appearance and creates the callbacks.</summary>
    protected override void OnInitialized()
    {
        _View = _Read(0);
        _Callbacks = new ShellCallbacks(_Session, _ContextMenu, _Popovers, _Tips);
    }

    /// <summary>A new view when the shown page's title changed, so a page's top row shows the new title.</summary>
    protected override void OnParametersSet()
    {
        if (!string.Equals(_View.PageTitle, PageTitle, StringComparison.Ordinal))
        {
            _View = _View with { PageTitle = PageTitle, Version = _View.Version + 1 };
        }
    }

    /// <summary>Registers the callbacks and subscribes after the first interactive render; sets html on every new
    /// appearance, and
    /// the tooltip's note (<see cref="BaseTexts.TooltipContinues"/>) on the first one and on every language
    /// change.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        if (_Reference is null)
        {
            _Reference = DotNetObjectReference.Create(_Callbacks);
            await _Script.RegisterAsync(_Reference).ConfigureAwait(true);
            _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_OnAppearance), 10, _Session,
                _Composition.Messages);
            _Composition.Settings.Applied += _OnSettingsApplied;
            _Composition.Profiles.ProfileChanged += _OnProfileChanged;

            // A change between the prerender and the subscription is not lost: read once more.
            _OnAppearance();
        }

        // Perf: a title change alone is no appearance change, so it costs no script call.
        if (_Applied is null || _Applied.Theme != _View.Theme || _Applied.ScalePercent != _View.ScalePercent || _Applied
            .Language != _View.Language)
        {
            // The tooltip's note follows the language only: a theme or scale change sends no second call.
            bool language = _Applied is null || _Applied.Language != _View.Language;
            _Applied = _View;
            await _Script.SetAppearanceAsync(_View.Theme, _View.ScalePercent, _View.Language).ConfigureAwait(true);
            if (language)
            {
                await _Script.SetTipNoteAsync(_Composition.Texts.Get<BaseTexts>(_View.Language).TooltipContinues)
                    .ConfigureAwait(true);
            }
        }
    }

    /// <summary>Reads the appearance; a new view only when it differs.</summary>
    private void _OnAppearance()
    {
        ShellView next = _Read(_View.Version + 1);
        if (next.Language == _View.Language && next.Theme == _View.Theme && next.ScalePercent == _View.ScalePercent)
        {
            return;
        }

        _View = next;
        StateHasChanged();
    }

    /// <summary>The appearance now.</summary>
    /// <param name="version">The version of the new view.</param>
    /// <returns>The view.</returns>
    private ShellView _Read(long version) => new(_Appearance.Language, _Appearance.Theme, _Appearance.ScalePercent,
        version, PageTitle);

    /// <summary>Settings applied (any thread): signals the coalescer.</summary>
    /// <param name="sender">The service.</param>
    /// <param name="args">The event.</param>
    private void _OnSettingsApplied(object? sender, SettingsAppliedEventArgs args) => _Refresh?.Signal();

    /// <summary>Profile changed (any thread): signals the coalescer.</summary>
    /// <param name="sender">The service.</param>
    /// <param name="args">The event.</param>
    private void _OnProfileChanged(object? sender, ProfileChangedEventArgs args) => _Refresh?.Signal();

    /// <summary>Stops the subscriptions, unregisters the callbacks, and disposes the reference; a gone circuit ends
    /// quietly.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        _Composition.Settings.Applied -= _OnSettingsApplied;
        _Composition.Profiles.ProfileChanged -= _OnProfileChanged;
        _Refresh?.Dispose();
        if (_Reference is not null)
        {
            try
            {
                await _Script.UnregisterAsync().ConfigureAwait(true);
            }
            catch (JSDisconnectedException)
            {
                // The circuit is gone.
            }

            _Reference.Dispose();
        }

        GC.SuppressFinalize(this);
    }
}
