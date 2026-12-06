// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>
/// A list with the details of its selected entry in a panel at the bottom: closed by default; the page opens it (Enter
/// or a double
/// click on a row, its Details tool, the row menu's Details); Escape or the panel's close tool closes it and puts the
/// focus back on
/// the list. At every width, a phone included, the list stays usable above the panel, which takes half of the height at
/// first, and a
/// divider between them, drawn as a grip at every width and pointer, changes the panel's share of the height (drag with
/// a mouse or a
/// finger, or ArrowUp and ArrowDown). Maximize in the panel's head gives the panel the whole height of the list area
/// and then reads
/// Restore, which gives the list its share back. The page supplies the list and a details template.
/// </summary>
/// <typeparam name="TItem">The entry type.</typeparam>
/// <remarks>
/// The open state belongs to the window and the page (<see cref="ShellSession"/>): another window keeps its own, a
/// reload starts
/// closed, and coming back to the page in the same window restores it. The share is shared by every window: the UI
/// state part
/// <c>ui.detailsShares</c> (<see cref="CoreComposition.DetailsShares"/>), watched at most ten times a second and
/// changed only by
/// <c>ui.details.resize</c>, which this component runs once per finished drag or arrow key; the module previews a drag
/// by setting
/// <c>--details-share</c> on the root. Only the selected entry's details render, nothing per row.
/// <para>The maximized state belongs to the window and the page as the open state does, and it outlives a close (the
/// next open is
/// maximized again) and a reload: <see cref="ShellSession"/> keeps it for the circuit, the module keeps it in the tab's
/// session storage
/// (<c>ni.details.maximized.{PageId}</c>), and the first interactive render takes it back from there. While maximized
/// the list keeps
/// its place in the document with no room, the divider is hidden, and the stored share stays as it was, so Restore
/// returns to it.
/// The stored UI state is unchanged: <c>ui.detailsShares</c> knows nothing of it.</para>
/// <para>While open, the panel shows the details of <see cref="Selected"/>; without one, the sentence of
/// <see cref="Gone"/> (the entry
/// left the list) or that no entry is selected. The panel never shows another entry in place of a gone one: the page
/// passes null and
/// <see cref="Gone"/>.</para>
/// <para>Thread safety: a component; every member runs on the window's circuit, and the share watch moves onto it with
/// <c>InvokeAsync</c>. Render mode: interactive server; the prerender shows the list and the stored open state, the
/// module starts
/// with the first interactive render.</para>
/// <para>Misuse: <see cref="PageId"/>, <see cref="List"/>, <see cref="Details"/>, and <see cref="DetailsTitle"/> are
/// required; a
/// missing one throws in <c>OnParametersSet</c> (a bug of the page). <see cref="PageId"/> must be the id of a visible
/// page, or a
/// resize is refused with the command's sentence as a toast.</para>
/// <para>Sync: DetailsPanel.razor.js (<c>observe</c>, <c>focusList</c>, <c>dispose</c>, <c>readMaximized</c>,
/// <c>writeMaximized</c>; the calls <see cref="Resize"/> and <see cref="Close"/>), Styles/listpages.css (.ni-details-*,
/// <c>data-maximized</c>), StyleValues (<c>details-min</c>, <c>divider</c>).</para>
/// </remarks>
/// <example><code>
/// &lt;DetailsPanel TItem="MessageEntry" @ref="_Details" PageId="messages" Selected="_Selected" Gone="_SelectedGone"
///               DetailsTitle="_ =&gt; _T.MessageDetails" OpenChanged="_OnDetailsOpenChanged"&gt;
///     &lt;List&gt;&lt;VirtualList … SelectionChanged="_OnSelectionAsync" OnEnter="_OnEnterAsync" /&gt;&lt;/List&gt;
///     &lt;Details Context="entry"&gt;&lt;DetailsFields Fields="DetailsOf(entry, _T, _Zone.Zone)" /&gt;&lt;/Details&gt;
/// &lt;/DetailsPanel&gt;
/// </code>
/// The page calls <see cref="OpenAsync"/> from the list's Enter and from its row menu entry Details, and
/// <see cref="ToggleAsync"/>
/// from its Details tool.</example>
/// <seealso cref="DetailsFields"/>
/// <seealso cref="DetailsShareRules"/>
public sealed partial class DetailsPanel<TItem> : IAsyncDisposable
    where TItem : class
{
    #region Parameters and state

    /// <summary>The module address. Sync: <c>DetailsPanel.razor.js</c> (<c>observe</c>).</summary>
    private const string _ModuleUrl = "./_content/NetworkInspector.BaseApp/Components/Shared/DetailsPanel.razor.js";

    /// <summary>The smallest share in percent, the divider's <c>aria-valuemin</c>.</summary>
    private static readonly int _PercentMin = _Percent(DetailsShareRules.Min);

    /// <summary>The largest share in percent, the divider's <c>aria-valuemax</c>.</summary>
    private static readonly int _PercentMax = _Percent(DetailsShareRules.Max);

    /// <summary>The icon of Maximize: a name of the bundled Lucide set (<see cref="Icons.Names"/>), used by this tool
    /// only.</summary>
    private const string _MaximizeIconName = "maximize-2";

    /// <summary>The icon of Maximize while maximized (Restore): a name of the bundled Lucide set, used by this tool
    /// only.</summary>
    private const string _RestoreIconName = "minimize-2";

    /// <summary>The id of the page that shows the panel: the key of the open state and of the stored share.
    /// Required.</summary>
    [Parameter, EditorRequired]
    public string PageId { get; set; } = null!;

    /// <summary>The list; any component that reports its selection to the page. Required.</summary>
    [Parameter, EditorRequired]
    public RenderFragment List { get; set; } = null!;

    /// <summary>The details of one entry, rendered in the panel for <see cref="Selected"/> only. Required.</summary>
    [Parameter, EditorRequired]
    public RenderFragment<TItem> Details { get; set; } = null!;

    /// <summary>The name of an entry's details: the panel's title and accessible name. Required.</summary>
    [Parameter, EditorRequired]
    public Func<TItem, string> DetailsTitle { get; set; } = null!;

    /// <summary>The selected entry, or null; the page passes its selection (a fresh read of the same entry updates the
    /// details).</summary>
    [Parameter]
    public TItem? Selected { get; set; }

    /// <summary>Whether the selected entry left the list (deleted, removed); the page passes it with a null
    /// <see cref="Selected"/>,
    /// and the open panel says so instead of showing another entry.</summary>
    [Parameter]
    public bool Gone { get; set; }

    /// <summary>Raised after the panel opened (<see langword="true"/>) or closed (<see langword="false"/>), for example
    /// so the page's
    /// Details tool shows its pressed state.</summary>
    [Parameter]
    public EventCallback<bool> OpenChanged { get; set; }

    /// <summary>The window's view state (the open state per page).</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>Runs commands with origin Ui (<c>ui.details.resize</c>).</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The composition (the shared shares and their watch).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The circuit's script runtime (the module).</summary>
    [Inject]
    private IJSRuntime _Js { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The root element (the split).</summary>
    private ElementReference _Root;

    /// <summary>Whether the panel is open in this window.</summary>
    private bool _Open;

    /// <summary>Whether the panel takes the whole list area while open in this window (Maximize); kept over a
    /// close.</summary>
    private bool _Maximized;

    /// <summary>Whether the first parameters pass ran (it reads the window's open state once).</summary>
    private bool _Initialized;

    /// <summary>The watch of the shared shares, after the first interactive render.</summary>
    private IDisposable? _Watch;

    /// <summary>The imported module, once loaded.</summary>
    private IJSObjectReference? _Module;

    /// <summary>The module's handle of this panel (<c>focusList</c>, <c>dispose</c>), once observed.</summary>
    private IJSObjectReference? _Handle;

    /// <summary>The reference the module calls back through (<see cref="Resize"/>, <see cref="Close"/>).</summary>
    private DotNetObjectReference<DetailsPanel<TItem>>? _Self;

    /// <summary>Whether <see cref="OpenAsync"/> waits for the next render.</summary>
    private bool _OpenRequested;

    /// <summary>Completes the pending <see cref="OpenAsync"/> calls.</summary>
    private TaskCompletionSource? _OpenDone;

    /// <summary>Whether the next render moves the focus back to the list (after a close).</summary>
    private bool _FocusPending;

    /// <summary>Whether the component was disposed.</summary>
    private bool _Disposed;

    /// <summary>The base texts in the window language now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>Whether the panel is open in this window now.</summary>
    public bool IsOpen => _Open;

    /// <summary>The stored share of the page, or <see cref="DetailsShareRules.Default"/>.</summary>
    private double _Share => _Composition.DetailsShares.Value.ShareOf(PageId);

    /// <summary>The share as a CSS number (invariant: a decimal point in every language).</summary>
    private string _ShareCss => _Share.ToString(CultureInfo.InvariantCulture);

    /// <summary>The share in whole percent, the divider's <c>aria-valuenow</c>.</summary>
    private int _SharePercent => _Percent(_Share);

    /// <summary>The icon of the Maximize tool now: Restore's while maximized.</summary>
    private string _MaximizeIcon => _Maximized
        ? _RestoreIconName
        : _MaximizeIconName;

    /// <summary>The name and tooltip of the Maximize tool now: Restore's while maximized.</summary>
    private string _MaximizeLabel => _Maximized
        ? _T.DetailsRestore
        : _T.DetailsMaximize;

    /// <summary>The panel's title: the details name of the selected entry, else <c>Details</c>.</summary>
    private string _Title => Selected is { } item
        ? DetailsTitle(item)
        : _T.Details;

    /// <summary>A share in whole percent, a half rounded up.</summary>
    /// <param name="share">The share, from 0 to 1.</param>
    /// <returns>The percent.</returns>
    private static int _Percent(double share) => (int)Math.Round(share * 100, MidpointRounding.AwayFromZero);

    #endregion

    #region Lifecycle

    /// <summary>Checks the required parameters and, on the first pass, reads whether the panel of this page is open and
    /// maximized in
    /// this window.</summary>
    /// <exception cref="ArgumentNullException">A required parameter is missing (a bug of the page).</exception>
    /// <exception cref="ArgumentException"><see cref="PageId"/> is empty (a bug of the page).</exception>
    protected override void OnParametersSet()
    {
        ArgumentException.ThrowIfNullOrEmpty(PageId, nameof(PageId));
        ArgumentNullException.ThrowIfNull(List, nameof(List));
        ArgumentNullException.ThrowIfNull(Details, nameof(Details));
        ArgumentNullException.ThrowIfNull(DetailsTitle, nameof(DetailsTitle));

        // Once: later passes keep the component's own state, which every open and close records in the session as well.
        if (!_Initialized)
        {
            _Initialized = true;
            _Open = _Session.IsDetailsOpen(PageId);
            _Maximized = _Session.IsDetailsMaximized(PageId);
        }
    }

    /// <summary>Starts the share watch and the module after the first interactive render, then runs a pending open and
    /// moves the focus
    /// after a close (both need the rendered result: the page's newest selection, the list shown again).</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // No watch or module during the prerender (it ends with the request).
        if (!RendererInfo.IsInteractive || _Disposed)
        {
            return;
        }

        if (firstRender)
        {
            _Watch = _Composition.UiState.Watch(_Composition.DetailsShares, shares => _ = InvokeAsync(_RenderShares),
                maxPerSecond: 10);
            await _StartModuleAsync().ConfigureAwait(true);
        }

        if (_OpenRequested)
        {
            _OpenRequested = false;
            TaskCompletionSource? done = _OpenDone;
            _OpenDone = null;
            try
            {
                await _ApplyOpenAsync().ConfigureAwait(true);
            }
            finally
            {
                _ = done?.TrySetResult();
            }
        }

        if (_FocusPending)
        {
            _FocusPending = false;
            await _CallHandleAsync("focusList").ConfigureAwait(true);
        }
    }

    /// <summary>Imports the module and lets it observe the root (drag, arrow keys, Escape, the focus before an
    /// open).</summary>
    /// <returns>A task that ends quietly when the window closed meanwhile.</returns>
    private async Task _StartModuleAsync()
    {
        try
        {
            IJSObjectReference module = await _Js.InvokeAsync<IJSObjectReference>("import", _ModuleUrl).ConfigureAwait(true);
            if (_Disposed)
            {
                await module.DisposeAsync().ConfigureAwait(true);
                return;
            }

            _Module = module;
            _Self = DotNetObjectReference.Create(this);
            IJSObjectReference handle = await module.InvokeAsync<IJSObjectReference>("observe", _Root, _Self).ConfigureAwait(
                true);
            if (_Disposed)
            {
                // Gone during the start: the dispose ran before the handle existed, so stop what just started.
                await handle.InvokeVoidAsync("dispose").ConfigureAwait(true);
                await handle.DisposeAsync().ConfigureAwait(true);
                return;
            }

            _Handle = handle;

            // A reload starts a new circuit with an empty session: the tab's session storage still knows a maximized
            // panel. Security:
            // the flag is untrusted tab storage, read as a boolean that only lays out this window
            // (_ToggleMaximizedAsync).
            if (!_Maximized && await module.InvokeAsync<bool>("readMaximized", PageId).ConfigureAwait(true) && !_Disposed)
            {
                _Maximized = true;
                _Session.SetDetailsMaximized(PageId, true);
                StateHasChanged();
            }
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The window closed while the module loaded: nothing to observe.
        }
    }

    /// <summary>Renders after a share change of any window (the watch's delivery, moved onto the circuit).</summary>
    private void _RenderShares()
    {
        if (!_Disposed)
        {
            StateHasChanged();
        }
    }

    /// <summary>Stops the watch and the module, releases the reference, and ends a pending <see cref="OpenAsync"/>;
    /// ends quietly when
    /// the circuit is gone. A second call does nothing.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_Disposed)
        {
            return;
        }

        _Disposed = true;
        _Watch?.Dispose();
        _ = _OpenDone?.TrySetResult();
        try
        {
            if (_Handle is { } handle)
            {
                await handle.InvokeVoidAsync("dispose").ConfigureAwait(true);
                await handle.DisposeAsync().ConfigureAwait(true);
            }

            if (_Module is { } module)
            {
                await module.DisposeAsync().ConfigureAwait(true);
            }
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The circuit is gone; the browser dropped the listeners with the page.
        }
        finally
        {
            _Self?.Dispose();
        }
    }

    #endregion

    #region Open and close

    /// <summary>Opens the panel for the selected entry. Runs after the next render, so a page that sets its selection
    /// and then calls
    /// this opens the new entry; without a selection then, nothing opens. Opening an open panel changes
    /// nothing.</summary>
    /// <returns>A task that completes when the open ran (or the component went away).</returns>
    public Task OpenAsync()
    {
        if (_Disposed)
        {
            return Task.CompletedTask;
        }

        // Without a circuit no later render comes (a static render): decide at once rather than wait forever.
        if (!RendererInfo.IsInteractive)
        {
            return _ApplyOpenAsync();
        }

        _OpenRequested = true;
        _OpenDone ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task done = _OpenDone.Task;
        StateHasChanged();
        return done;
    }

    /// <summary>Closes the panel, records it for the window, raises <see cref="OpenChanged"/>, and after the render
    /// puts the focus on
    /// the list (or on the element that had it before the open). Closing a closed panel changes nothing; a pending open
    /// is
    /// dropped.</summary>
    /// <returns>A task.</returns>
    public async Task CloseAsync()
    {
        _OpenRequested = false;
        if (_Disposed || !_Open)
        {
            return;
        }

        _Open = false;
        _Session.SetDetailsOpen(PageId, false);
        _FocusPending = true;
        await OpenChanged.InvokeAsync(false).ConfigureAwait(true);
        StateHasChanged();
    }

    /// <summary>Closes an open panel, else opens it (<see cref="OpenAsync"/>: only with a selection).</summary>
    /// <returns>A task.</returns>
    public Task ToggleAsync() => _Open
        ? CloseAsync()
        : OpenAsync();

    /// <summary>Runs an open: with a selected entry and a closed panel, opens it, records it for the window, and raises
    /// <see cref="OpenChanged"/>; else nothing.</summary>
    /// <returns>A task.</returns>
    private async Task _ApplyOpenAsync()
    {
        if (_Disposed || _Open || Selected is null)
        {
            return;
        }

        _Open = true;
        _Session.SetDetailsOpen(PageId, true);
        await OpenChanged.InvokeAsync(true).ConfigureAwait(true);
        StateHasChanged();
    }

    /// <summary>Maximize and Restore in the panel's head: switches whether the open panel takes the whole list area,
    /// records it for
    /// the window and in the tab's session storage (so a reload keeps it), and renders. The stored share stays
    /// untouched, so Restore
    /// returns to it. Nothing while the panel is closed or after dispose.</summary>
    /// <returns>A task; a refused storage write is no error (the state then lives until the next reload).</returns>
    /// <remarks>Security: threat — page script can set or remove the stored flag (it is tab storage). Mitigation — the
    /// flag is read as
    /// a boolean only and decides nothing but whether this window's panel takes the list area. Rejected — the shared UI
    /// state file (a
    /// change of a stored format for a view state of one window). Residual — a forged flag changes the layout of that
    /// window only.</remarks>
    private async Task _ToggleMaximizedAsync()
    {
        if (_Disposed || !_Open)
        {
            return;
        }

        _Maximized = !_Maximized;
        _Session.SetDetailsMaximized(PageId, _Maximized);
        StateHasChanged();
        if (_Module is not { } module)
        {
            return;
        }

        try
        {
            await module.InvokeVoidAsync("writeMaximized", PageId, _Maximized).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The circuit is gone: nothing to keep for a reload of a closed window.
        }
    }

    #endregion

    #region Module calls

    /// <summary>A finished drag or arrow key of the divider: stores the share for every window by
    /// <c>ui.details.resize</c> with origin
    /// Ui (a refusal shows its sentence as a toast). Called by the module only; not meant for direct use.</summary>
    /// <param name="share">The panel's share of the height; untrusted.</param>
    /// <returns>A task; a share that is not finite or outside 0.15 to 0.85 runs nothing.</returns>
    /// <remarks>Security: threat — page script can forge the share (a tampered module or a console call on the
    /// reference).
    /// Mitigation — the share must pass <see cref="DetailsShareRules.IsValid"/> before the command runs, and the
    /// command checks it again
    /// with the page. Rejected — trusting the module (it runs in the browser). Residual — a forged share inside the
    /// range changes only
    /// the height of a panel.</remarks>
    [JSInvokable]
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public async Task Resize(double share)
    {
        if (_Disposed || !DetailsShareRules.IsValid(share))
        {
            return;
        }

        string parameters = JsonSerializer.Serialize(new DetailsResizeParameters(PageId, share), BaseJson.Options);
        _ = await _Commands.RunAsync(UiCommands.ResizeDetails.Name, parameters).ConfigureAwait(true);
    }

    /// <summary>Escape inside the open panel or its list: closes the panel (<see cref="CloseAsync"/>). Called by the
    /// module only; not
    /// meant for direct use.</summary>
    /// <returns>A task.</returns>
    [JSInvokable]
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public Task Close() => CloseAsync();

    /// <summary>Calls a function of the module's handle; nothing before the module started, quietly nothing when the
    /// circuit is gone.</summary>
    /// <param name="name">The function name.</param>
    /// <returns>A task.</returns>
    private async Task _CallHandleAsync(string name)
    {
        if (_Handle is not { } handle)
        {
            return;
        }

        try
        {
            await handle.InvokeVoidAsync(name).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The circuit is gone: no focus to move.
        }
    }

    #endregion
}
