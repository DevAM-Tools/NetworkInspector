// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Dashboard;

/// <summary>The dashboard page of an application: one row of widget columns with width shares, the longest prefix that
/// fits the
/// window (one column below the tablet band, 744 layout px), the widget chooser in the top row at every width, the add
/// control, the
/// dashboard menu (layout transfer: Export to file, Copy layout, Import from file, Paste layout, Undo import; and
/// Reset), and the
/// arranging gestures (header drag, move buttons, divider drag, arrow keys, and double click). Not
/// meant for direct use: the page registry routes it (public because a Razor component cannot be internal).</summary>
/// <remarks>Shared state is the layout part, changed only by commands with origin Ui and followed through
/// <see cref="UiStateStore.Watch{T}"/> (at most ten refreshes per second). Per-window view state (width, UI scale,
/// phone, the
/// front widget, the phone pick, the chooser's list) is no command and is not shared. Thread safety: the watch and the
/// catalog event arrive on any
/// thread and re-enter the circuit through <c>InvokeAsync</c>.</remarks>
public partial class DashboardPage : IAsyncDisposable, IDashboardInput
{
    /// <summary>The module address. Sync: <c>DashboardPage.razor.js</c>.</summary>
    private const string _ModuleUrl = "./_content/NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.js";

    /// <summary>The add popover.</summary>
    private const string _AddId = "dash-add";

    /// <summary>The dashboard menu popover.</summary>
    private const string _MenuId = "dash-menu";

    /// <summary>
    /// The widget chooser's popover. Sync: <c>data-popover-trigger</c> of the chooser in DashboardPage.razor and the UI
    /// tests
    /// (<c>data-test=dash-chooser</c>, <c>data-popover=dash-chooser</c>).</summary>
    private const string _ChooserId = "dash-chooser";

    /// <summary>The composition (layout, widget types, texts).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The web registrations (widget views).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>Runs commands with origin Ui.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The window's popovers.</summary>
    [Inject]
    private PopoverService _Popovers { get; set; } = null!;

    /// <summary>The window's popups (creation popups, the reset confirmation).</summary>
    [Inject]
    private PopupLauncher _Popups { get; set; } = null!;

    /// <summary>The script runtime (the module).</summary>
    [Inject]
    private IJSRuntime _Js { get; set; } = null!;

    /// <summary>The window's shell script (the arrow keys of the chooser's list).</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's clipboard writer (Copy layout).</summary>
    [Inject]
    private ClipboardWriter _Clipboard { get; set; } = null!;

    /// <summary>The window's toasts (the outcome of an export, an import, and an Undo).</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The dashboard element.</summary>
    private ElementReference _Root;

    /// <summary>Ends the module start and popup waits when the page goes away.</summary>
    private readonly CancellationTokenSource _Cancel = new();

    /// <summary>The shared layout as last applied.</summary>
    private DashboardLayout _Layout = new([]);

    /// <summary>The columns this window shows and hides.</summary>
    private DashboardViewResult _Shown = new([], [], false);

    /// <summary>The widget chooser's entries for <see cref="_Shown"/>, in the stored column order.</summary>
    private DashboardChoice[] _Choices = [];

    /// <summary>The chooser's list while its popover is open.</summary>
    private ElementReference _ChooserMenu;

    /// <summary>Whether the arrow keys of the open chooser list were started (once per opening: each opening renders a
    /// new list).</summary>
    private bool _ChooserKeys;

    /// <summary>Whether the first measure arrived (until then no column renders).</summary>
    private bool _Measured;

    /// <summary>The dashboard width in px.</summary>
    private double _WidthPx;

    /// <summary>The root font size in px.</summary>
    private double _RemPx = 16;

    /// <summary>Whether the window is in the phone band (below 744 layout px).</summary>
    private bool _Phone;

    /// <summary>This window's front widget (chosen in the widget chooser from the tablet band), or null.</summary>
    private WidgetId? _Front;

    /// <summary>The widget chosen in the widget chooser on a phone, or null.</summary>
    private WidgetId? _PhonePick;

    /// <summary>A widget this window added: it becomes the front widget when the window would hide it.</summary>
    private WidgetId? _Added;

    /// <summary>The layout this window's last import published, or null: Undo import shows while the shared layout is
    /// still this
    /// very value (any later change of the dashboard publishes a new value, and the core ends its Undo with
    /// it).</summary>
    private DashboardLayout? _Imported;

    /// <summary>The layout watch.</summary>
    private IDisposable? _Watch;

    /// <summary>The module.</summary>
    private IJSObjectReference? _Module;

    /// <summary>The module's observer handle.</summary>
    private IJSObjectReference? _Handle;

    /// <summary>The bridge reference the module calls.</summary>
    private DotNetObjectReference<DashboardBridge>? _Bridge;

    /// <summary>Whether the events are followed.</summary>
    private bool _Subscribed;

    /// <summary>Set by <see cref="DisposeAsync"/>.</summary>
    private bool _Disposed;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The language of the window.</summary>
    private string _Language => _View is { } view
        ? view.Language
        : "en";

    /// <summary>The registered types with views, ordered by title.</summary>
    private IEnumerable<WidgetRegistration> _Types =>
        _Web.Widgets.All.OrderBy(registration => _TitleOf(registration.Type), StringComparer.CurrentCultureIgnoreCase);

    /// <summary>The widgets the chooser counts and lists: the shown and the hidden ones. A column whose type is not
    /// loaded (a missing
    /// plugin) is in neither: it cannot be shown, so it is not offered.</summary>
    private int _Total => _Shown.Visible.Count + _Shown.Hidden.Count;

    /// <summary>The chooser's accessible name and tooltip: how many widgets show of how many, or why it does
    /// nothing.</summary>
    private string _ChooserTip => _Total == 0
        ? _T.NoWidgets
        : _T.ChooserTip(_Shown.Visible.Count, _Total);

    /// <summary>The inline custom property carrying the sum of the visible columns' width shares, so CSS scales
    /// <c>flex-grow</c> above 1 and the visible columns fill the whole dashboard width even when their stored shares
    /// sum below 1.</summary>
    /// <remarks>Sync: <c>Styles/dashboard.css</c> (<c>--share-sum</c>) and
    /// <see cref="DashboardView.VisibleShareSum"/>.</remarks>
    private string _ColsStyle => Invariant(
        $"--share-sum: {DashboardView.VisibleShareSum(_Shown.Visible).ToString("G6", CultureInfo.InvariantCulture)}");

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_Disposed)
        {
            return;
        }

        _Disposed = true;
        _Watch?.Dispose();
        if (_Subscribed)
        {
            _Web.Widgets.Changed -= _OnCatalog;
            _Popovers.Changed -= _OnPopovers;
        }

        await _Cancel.CancelAsync().ConfigureAwait(true);

        // The module's dispose before the bridge reference: no call can arrive on a disposed reference (each in its own
        // try).
        await _TryAsync(_Handle, static handle => handle.InvokeVoidAsync("dispose")).ConfigureAwait(true);
        await _TryAsync(_Handle, static handle => handle.DisposeAsync()).ConfigureAwait(true);
        await _TryAsync(_Module, static module => module.DisposeAsync()).ConfigureAwait(true);
        _Bridge?.Dispose();
        _Cancel.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    Task IDashboardInput.MeasureAsync(double widthPx, double remPx, bool phone)
    {
        bool changed = !_Measured || widthPx != _WidthPx || remPx != _RemPx || phone != _Phone;
        (_WidthPx, _RemPx, _Phone, _Measured) = (widthPx, remPx, phone, true);
        if (changed)
        {
            _Recompute();
            StateHasChanged();
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    async Task IDashboardInput.MoveAsync(WidgetId widget, WidgetId target, bool after)
    {
        // Both ids must be columns of the current layout; the target index counts in the order without the moved
        // column.
        int from = _IndexOf(widget);
        int at = _IndexOf(target);
        if (from < 0 || at < 0 || from == at)
        {
            return;
        }

        int index = after
            ? at + 1
            : at;
        if (from < index)
        {
            index--;
        }

        if (index == from)
        {
            return;
        }

        _ = await _Commands.RunAsync(DashboardCommands.Move.Name, Invariant($"{{\"widget\":{widget.Value},\"index\":{index}}}")).ConfigureAwait(
            true);
    }

    /// <inheritdoc/>
    async Task IDashboardInput.ResizeAsync(WidgetId left, WidgetId right, double leftShare)
    {
        if (_IndexOf(left) < 0 || _IndexOf(right) < 0)
        {
            return;
        }

        string share = leftShare.ToString("R", CultureInfo.InvariantCulture);
        _ = await _Commands.RunAsync(DashboardCommands.Resize.Name, Invariant($"{{\"left\":{left.Value},\"right\":{right.Value},\"leftShare\":{share}}}"))
            .ConfigureAwait(true);
    }

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        _Layout = _Composition.Dashboard.Value;
        _Recompute();
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // No watch, event, module, or menu keys during the prerender (it ends with the request).
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        if (firstRender)
        {
            await _StartAsync().ConfigureAwait(true);
        }

        await _StartChooserKeysAsync().ConfigureAwait(true);
    }

    /// <summary>Starts following the layout, the catalog, and the popovers, and starts the module that measures the
    /// dashboard.</summary>
    /// <returns>A task.</returns>
    private async Task _StartAsync()
    {
        _Subscribed = true;
        _Web.Widgets.Changed += _OnCatalog;
        _Popovers.Changed += _OnPopovers;
        _Watch = _Composition.UiState.Watch(_Composition.Dashboard, layout => _ = InvokeAsync(() => _Apply(layout)));
        _Apply(_Composition.Dashboard.Value);
        try
        {
            _Module = await _Js.InvokeAsync<IJSObjectReference>("import", _Cancel.Token, _ModuleUrl).ConfigureAwait(true);
            if (_Disposed)
            {
                return;
            }

            _Bridge = DotNetObjectReference.Create(new DashboardBridge(this));
            _Handle = await _Module.InvokeAsync<IJSObjectReference>("observe", _Cancel.Token, _Root, _Bridge).ConfigureAwait(
                true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or OperationCanceledException)
        {
            // The window closed during the start: nothing to observe.
        }
    }

    /// <summary>Takes a new layout and renders.</summary>
    /// <param name="layout">The layout.</param>
    private void _Apply(DashboardLayout layout)
    {
        if (_Disposed)
        {
            return;
        }

        _Layout = layout;
        _Recompute();
        StateHasChanged();
    }

    /// <summary>Computes this window's view and the chooser's entries; a widget this window added becomes the front
    /// widget when it
    /// would be hidden.</summary>
    private void _Recompute()
    {
        _Shown = DashboardView.Compute(_Layout, _Find, _WidthPx, _RemPx, _Phone, _Front, _PhonePick);
        if (_Added is { } added && _Layout.Columns.Any(column => column.Widget == added))
        {
            _Added = null;
            if (_Shown.Hidden.Any(slot => slot.Column.Widget == added))
            {
                _Front = added;
                _PhonePick = added;
                _Shown = DashboardView.Compute(_Layout, _Find, _WidthPx, _RemPx, _Phone, _Front, _PhonePick);
            }
        }

        _Choices = DashboardView.Choices(_Shown);
    }

    /// <summary>A type known to the core with a view here; else null (its columns stay in the layout,
    /// hidden).</summary>
    /// <param name="typeId">The type id.</param>
    /// <returns>The type, or null.</returns>
    private WidgetType? _Find(string typeId) => _Composition.Widgets.TryGet(typeId, out WidgetType? type) && _Web
        .Widgets.TryGet(typeId, out _)
        ? type
        : null;

    /// <summary>The index of a widget in the layout.</summary>
    /// <param name="widget">The widget.</param>
    /// <returns>The index, or -1.</returns>
    private int _IndexOf(WidgetId widget)
    {
        IReadOnlyList<DashboardColumn> columns = _Layout.Columns;
        for (int i = 0; i < columns.Count; i++)
        {
            if (columns[i].Widget == widget)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The right neighbor of a visible slot.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The next visible column, or null.</returns>
    private DashboardColumn? _RightOf(DashboardSlot slot)
    {
        for (int i = 0; i + 1 < _Shown.Visible.Count; i++)
        {
            if (_Shown.Visible[i].Column.Widget == slot.Column.Widget)
            {
                return _Shown.Visible[i + 1].Column;
            }
        }

        return null;
    }

    /// <summary>The render key of the divider after a slot.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The key.</returns>
    private static string _DividerKey(DashboardSlot slot) => Invariant($"divider-{slot.Column.Widget.Value}");

    /// <summary>A widget id as decimal text (ids cross into the browser as text only).</summary>
    /// <param name="widget">The widget.</param>
    /// <returns>The text.</returns>
    private static string _Text(WidgetId widget) => widget.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>A type's title in the window's language.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The title.</returns>
    private string _TitleOf(WidgetType type) => type.Title.Resolve(_Composition.Texts, _Language);

    /// <summary>A column's title in the window's language, or its type id when the type is not loaded.</summary>
    /// <param name="column">The column.</param>
    /// <returns>The title.</returns>
    private string _TitleOf(DashboardColumn column) => _Find(column.TypeId) is { } type
        ? _TitleOf(type)
        : column.TypeId;

    /// <summary>Whether dashboard layout persistence is enabled for this run (controls the dashboard menu).</summary>
    private bool _LayoutPersistenceEnabled => _Composition.IsLayoutPersistenceEnabled;

    /// <summary>The top row's tools, built per render in the window language: Add widget and (while layout persistence
    /// is enabled) the Dashboard menu, each a toggle of the popover of its id (pressed while it is open).
    /// Sync: the UI tests (data-tool=dash-add, dash-menu; data-popover).
    /// </summary>
    private IReadOnlyList<Tool> _Tools => _LayoutPersistenceEnabled
        ? [
            new(_AddId, _T.AddWidget, Icons.Add, _T.AddWidget, () => _ToggleAsync(_AddId), state: () => new ToolState(
                Pressed: _Popovers.IsOpen(_AddId))),
            new(_MenuId, _T.DashboardMenu, Icons.More, _T.DashboardMenu, () => _ToggleAsync(_MenuId),
                state: () => new ToolState(Pressed: _Popovers.IsOpen(_MenuId))),
        ]
        : [
            new(_AddId, _T.AddWidget, Icons.Add, _T.AddWidget, () => _ToggleAsync(_AddId), state: () => new ToolState(
                Pressed: _Popovers.IsOpen(_AddId))),
        ];

    /// <summary>Opens or closes a popover of the top row.</summary>
    /// <param name="id">The popover id, also the id of the tool that toggles it.</param>
    /// <returns>A completed task.</returns>
    private Task _ToggleAsync(string id)
    {
        _Popovers.Toggle(id);
        return Task.CompletedTask;
    }

    /// <summary>Opens or closes the widget chooser's list; with no widget the chooser does nothing (its tooltip says
    /// why).</summary>
    private void _ToggleChooser()
    {
        if (_Total == 0)
        {
            return;
        }

        _Popovers.Toggle(_ChooserId);
    }

    /// <summary>Starts the arrow keys of the chooser's list once per opening; the list is a new element each time the
    /// popover opens.</summary>
    /// <returns>A task.</returns>
    /// <remarks>Why here and not in the popover: the base popover traps the focus and closes on Escape but walks no
    /// menu, and the
    /// chooser's list holds up to <c>ui.widgets</c> entries, which a person walks with ArrowDown and ArrowUp (wrapping
    /// at both ends)
    /// and chooses with Enter.</remarks>
    private async Task _StartChooserKeysAsync()
    {
        if (!_Popovers.IsOpen(_ChooserId))
        {
            _ChooserKeys = false;
            return;
        }

        if (_ChooserKeys)
        {
            return;
        }

        _ChooserKeys = true;
        await _Script.InitMenuAsync(_ChooserMenu).ConfigureAwait(true);
    }

    /// <summary>Brings a widget chosen in the chooser into view in this window and closes the list: on a phone it
    /// becomes the one
    /// widget shown; from the tablet band a hidden widget shows first, and a widget that shows already leaves the
    /// columns as they
    /// are.</summary>
    /// <param name="widget">The widget.</param>
    private void _Choose(WidgetId widget)
    {
        if (_Shown.Phone)
        {
            _Pick(widget);
            return;
        }

        _Popovers.Close();
        if (!_IsShown(widget))
        {
            _BringToFront(widget);
        }
    }

    /// <summary>Whether a widget shows in this window.</summary>
    /// <param name="widget">The widget.</param>
    /// <returns>True when it is one of the visible columns.</returns>
    private bool _IsShown(WidgetId widget)
    {
        foreach (DashboardSlot slot in _Shown.Visible)
        {
            if (slot.Column.Widget == widget)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds a widget through its creation route (popup, then <c>widget.create</c>); a refusal shows its
    /// sentence.</summary>
    /// <param name="registration">The type.</param>
    /// <returns>A task.</returns>
    private async Task _AddAsync(WidgetRegistration registration)
    {
        _Popovers.Close();
        JsonCommandAnswer? answer;
        try
        {
            answer = await registration.CreateAsync(_Popups, _Commands, _Cancel.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // The page went away while the creation popup was open.
            return;
        }

        if (answer is { Ok: true, ResultJson: { } json })
        {
            using JsonDocument created = JsonDocument.Parse(json);
            _Added = new WidgetId(created.RootElement.GetProperty("widget").GetInt64());
            _Recompute();
        }
    }

    /// <summary>Resets the layout after the person confirmed.</summary>
    /// <returns>A task.</returns>
    private async Task _ResetAsync()
    {
        _Popovers.Close();
        BaseTexts t = _T;
        PopupOutcome<ConfirmResult> outcome;
        try
        {
            outcome = await _Popups.OpenAsync(BasePopups.Confirm, new ConfirmParameters(t.ResetLayoutTitle, t
                .ResetLayoutStatement, t.ResetLayout, t.Cancel,
                Destructive: true), _Cancel.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // The page went away while the confirmation was open.
            return;
        }

        if (outcome is { Answered: true, Value.Confirmed: true })
        {
            (_Front, _PhonePick) = (null, null);
            _ = await _Commands.RunAsync(DashboardCommands.Reset.Name, confirm: true).ConfigureAwait(true);
        }
    }

    /// <summary>The file filter of the layout file browser.</summary>
    private static readonly IReadOnlyList<string> _LayoutFilters = ["*.json"];

    /// <summary>Whether Undo import shows: this window imported, and the shared layout is still the one the import
    /// published.</summary>
    private bool _CanUndoImport => _Imported is { } imported && ReferenceEquals(imported, _Composition.Dashboard.Value);

    /// <summary>Exports the layout to a file the person chooses in the file browser; the toast names the file, and says
    /// when the
    /// document is larger than this application would import. A refusal or a failed write shows its sentence.</summary>
    /// <returns>A task.</returns>
    private async Task _ExportToFileAsync()
    {
        _Popovers.Close();
        PopupOutcome<FileBrowserResult> outcome;
        try
        {
            outcome = await _Popups.OpenAsync(BasePopups.FileBrowser, new FileBrowserParameters(FileBrowserMode.Save,
                Filters: _LayoutFilters,
                SuggestedName: Invariant($"{_Composition.Identity.Name}.layout.json")), _Cancel.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // The page went away while the file browser was open.
            return;
        }

        if (outcome is not { Answered: true, Value.Paths: [string path, ..] })
        {
            return;
        }

        // The command writes the file (temporary file and move); a refusal toasts its sentence through the shell
        // commands.
        JsonCommandAnswer answer = await _Commands.RunAsync(DashboardCommands.Export.Name, JsonSerializer.Serialize(
            new { path })).ConfigureAwait(true);
        if (answer is { Ok: true, ResultJson: { } json })
        {
            _ShowExported(_T.LayoutExported(path), json);
        }
    }

    /// <summary>Puts the layout document on the clipboard; the toast says so, or why not.</summary>
    /// <returns>A task.</returns>
    private async Task _CopyLayoutAsync()
    {
        _Popovers.Close();
        JsonCommandAnswer answer = await _Commands.RunAsync(DashboardCommands.Export.Name).ConfigureAwait(true);
        if (answer is not { Ok: true, ResultJson: { } json })
        {
            return;
        }

        string? document;
        using (JsonDocument result = JsonDocument.Parse(json))
        {
            document = result.RootElement.GetProperty("document").GetString();
        }

        if (document is null || !await _Clipboard.TryWriteAsync(document, _Cancel.Token).ConfigureAwait(true))
        {
            _Toasts.Show(_T.ClipboardWriteFailed, ToastKind.Error);
            return;
        }

        _ShowExported(_T.LayoutCopied, json);
    }

    /// <summary>The toast of an export: success, or a Warning that adds why an import of the document would be
    /// refused.</summary>
    /// <param name="done">The sentence of the export (the file, or copied).</param>
    /// <param name="resultJson">The answer of <c>dashboard.export</c>.</param>
    private void _ShowExported(string done, string resultJson)
    {
        long bytes;
        bool above;
        using (JsonDocument result = JsonDocument.Parse(resultJson))
        {
            bytes = result.RootElement.GetProperty("bytes").GetInt64();
            above = result.RootElement.GetProperty("aboveImportLimit").GetBoolean();
        }

        if (!above)
        {
            _Toasts.Show(done, ToastKind.Success);
            return;
        }

        if (_Composition.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits.UiLayoutImportSize.Key)
            is not { } limit)
        {
            _Toasts.Show(done, ToastKind.Success);
            return;
        }

        string size = limit.Definition.Format(LimitValue.Of(bytes));
        _Toasts.Show(Invariant($"{done} {_T.LayoutAboveImportLimit(size, limit.Definition.Format(limit.Value))}"),
            ToastKind.Warning);
    }

    /// <summary>Imports a layout file the person chooses in the file browser.</summary>
    /// <returns>A task.</returns>
    private async Task _ImportFromFileAsync()
    {
        _Popovers.Close();
        PopupOutcome<FileBrowserResult> outcome;
        try
        {
            outcome = await _Popups.OpenAsync(BasePopups.FileBrowser, new FileBrowserParameters(FileBrowserMode.Open,
                Filters: _LayoutFilters), _Cancel.Token)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // The page went away while the file browser was open.
            return;
        }

        if (outcome is { Answered: true, Value.Paths: [string path, ..] })
        {
            await _ImportAsync(JsonSerializer.Serialize(new { path })).ConfigureAwait(true);
        }
    }

    /// <summary>Imports the text the paste button read from the clipboard (bounded by <c>ui.clipboardReadSize</c>
    /// there).</summary>
    /// <param name="text">The pasted text.</param>
    /// <returns>A task.</returns>
    private async Task _PasteLayoutAsync(string text)
    {
        _Popovers.Close();
        await _ImportAsync(JsonSerializer.Serialize(new { text })).ConfigureAwait(true);
    }

    /// <summary>The import of one document: a dry run checks it and counts what goes and comes (a refusal toasts its
    /// sentence and
    /// changes nothing), the person confirms with those counts, then the import replaces the dashboard in every window.
    /// The toast
    /// says how many Warnings went to the Messages page.</summary>
    /// <param name="parameters">The parameters of <c>dashboard.import</c> (a path or a text).</param>
    /// <returns>A task.</returns>
    /// <remarks>Why a dry run first: the confirmation names the counts of this very document, and a hostile or broken
    /// document is
    /// refused before any question. The check runs again at the import, so a file changed in between is checked as it
    /// is then.</remarks>
    private async Task _ImportAsync(string parameters)
    {
        JsonCommandAnswer preview = await _Commands.RunAsync(DashboardCommands.Import.Name, parameters, dryRun: true)
            .ConfigureAwait(true);
        if (preview is not { Ok: true, ResultJson: { } json })
        {
            return;
        }

        int goes;
        int comes;
        int hidden;
        using (JsonDocument counts = JsonDocument.Parse(json))
        {
            goes = counts.RootElement.GetProperty("goes").GetInt32();
            comes = counts.RootElement.GetProperty("comes").GetInt32();
            hidden = counts.RootElement.GetProperty("hidden").GetInt32();
        }

        BaseTexts t = _T;
        PopupOutcome<ConfirmResult> outcome;
        try
        {
            // Not destructive: Undo import brings the replaced layout back, so the "cannot be undone" hint would be
            // false.
            outcome = await _Popups.OpenAsync(BasePopups.Confirm, new ConfirmParameters(t.ImportLayoutTitle, t
                .ImportQuestion(goes, comes, hidden),
                t.ImportLayout, t.Cancel, Destructive: false), _Cancel.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // The page went away while the confirmation was open.
            return;
        }

        if (outcome is not { Answered: true, Value.Confirmed: true })
        {
            return;
        }

        JsonCommandAnswer imported = await _Commands.RunAsync(DashboardCommands.Import.Name, parameters, confirm: true)
            .ConfigureAwait(true);
        if (imported is not { Ok: true, ResultJson: { } done })
        {
            return;
        }

        // The layout the import published: Undo import shows while the shared layout is still this value.
        _Imported = _Composition.Dashboard.Value;
        (_Front, _PhonePick) = (null, null);
        int warnings;
        using (JsonDocument result = JsonDocument.Parse(done))
        {
            warnings = result.RootElement.GetProperty("warnings").GetArrayLength();
        }

        _Toasts.Show(t.LayoutImported(warnings), warnings == 0
            ? ToastKind.Success
            : ToastKind.Warning);
    }

    /// <summary>Takes the last import back through <c>dashboard.importUndo</c>; the toast says whether it
    /// did.</summary>
    /// <returns>A task.</returns>
    private async Task _UndoImportAsync()
    {
        _Popovers.Close();
        _Imported = null;
        JsonCommandAnswer answer = await _Commands.RunAsync(DashboardCommands.ImportUndo.Name).ConfigureAwait(true);
        if (answer is not { Ok: true, ResultJson: { } json })
        {
            return;
        }

        bool undone;
        using (JsonDocument result = JsonDocument.Parse(json))
        {
            undone = result.RootElement.GetProperty("undone").GetBoolean();
        }

        if (undone)
        {
            (_Front, _PhonePick) = (null, null);
            _Toasts.Show(_T.ImportUndone, ToastKind.Success);
            return;
        }

        _Toasts.Show(_T.NoImportToUndo, ToastKind.Info);
    }

    /// <summary>Shows a hidden widget first in this window from the tablet band (no command: a view of this window
    /// only).</summary>
    /// <param name="widget">The widget.</param>
    private void _BringToFront(WidgetId widget)
    {
        _Front = widget;
        _Recompute();
    }

    /// <summary>Shows a widget on the phone and closes the chooser's list (no command).</summary>
    /// <param name="widget">The widget.</param>
    private void _Pick(WidgetId widget)
    {
        _Popovers.Close();
        _PhonePick = widget;
        _Recompute();
    }

    /// <summary>The catalog changed on any thread (plugin widgets after load).</summary>
    private void _OnCatalog() => _ = InvokeAsync(() => _Apply(_Layout));

    /// <summary>A popover opened or closed (the pressed states of the bar).</summary>
    private void _OnPopovers() => _ = InvokeAsync(StateHasChanged);

    /// <summary>Runs a script call that may find the circuit gone.</summary>
    /// <typeparam name="TReference">The reference type.</typeparam>
    /// <param name="reference">The reference, or null.</param>
    /// <param name="action">The call.</param>
    /// <returns>A task.</returns>
    private static async Task _TryAsync<TReference>(TReference? reference, Func<TReference, ValueTask> action)
        where TReference : class
    {
        if (reference is null)
        {
            return;
        }

        try
        {
            await action(reference).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The circuit is gone: nothing left to release.
        }
    }
}
