// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Dashboard;

/// <summary>The frame of one dashboard column: header (grip, title, the owner badge of a widget the application does
/// not own, the
/// view's declared tools or the header menu that lists them on a narrow header, the palette, move left and right,
/// detach, close), the
/// widget's view inside an error boundary, the block card, the detached placeholder, the status line, and the widget's
/// widget popup
/// over all of them. The widget color marks the frame's top edge. Not meant for direct use: the dashboard page and the
/// detached
/// window render it (public because a Razor component cannot be internal).</summary>
/// <remarks>Every action is a command with origin Ui. Perf: the view's fragment is rebuilt only when the column's state
/// JSON
/// changed (a reference compare first), so a re-render without a state change costs no deserialization; the frame
/// filters the
/// shared popup stack by its widget once per stack change (at most <c>ui.popupsOpen</c> entries). Thread safety: status
/// events and
/// stack changes arrive on any thread and re-enter the circuit through <c>InvokeAsync</c>.
/// <para>Invariant: a widget popup shows in every frame of its widget except the dashboard placeholder of a detached
/// widget, so it
/// shows once per window and follows the widget into its window and back.</para></remarks>
public partial class WidgetFrame : IDisposable
{
    /// <summary>The column.</summary>
    [Parameter, EditorRequired]
    public DashboardColumn Column { get; set; } = null!;

    /// <summary>Its index in the stored order.</summary>
    [Parameter]
    public int Index { get; set; }

    /// <summary>The columns of the layout.</summary>
    [Parameter]
    public int Count { get; set; }

    /// <summary>The frame fills a detached widget's own window: the view, its controls, the status, and Return; no
    /// move, detach, or
    /// close.</summary>
    [Parameter]
    public bool InDetachedWindow { get; set; }

    /// <summary>Opens a detached widget's window from this window.</summary>
    [Inject]
    private DetachLauncher _Launcher { get; set; } = null!;

    /// <summary>The composition (messages, texts).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The web registrations (widget views, status board, loggers).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>Runs commands with origin Ui.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's popover (closed when a widget popup covers this frame).</summary>
    [Inject]
    private PopoverService _Popovers { get; set; } = null!;

    /// <summary>The window's toasts (a refused widget popup).</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The widget popup of this frame's widget in the shared stack, or null.</summary>
    private OpenPopup? _WidgetPopup;

    /// <summary>The id of the widget popup this frame showed last, or -1 (a new one closes the window's popover
    /// once).</summary>
    private long _ShownPopupId = -1;

    /// <summary>The watch of the popup stack, after the first interactive render.</summary>
    private IDisposable? _PopupWatch;

    /// <summary>Whether this frame is the dashboard placeholder of a detached widget (its own window shows the
    /// widget).</summary>
    private bool _IsPlaceholder => Column.Placement == WidgetPlacement.Detached && !InDetachedWindow;

    /// <summary>The widget popup this frame shows: its widget's, unless the frame is a detached widget's
    /// placeholder.</summary>
    private OpenPopup? _ShownPopup => _IsPlaceholder
        ? null
        : _WidgetPopup;

    /// <summary>Whether a widget popup covers the frame (its header, body, and status line are inert then).</summary>
    private bool _Covered => _ShownPopup is not null;

    /// <summary>The context the view reads.</summary>
    private WidgetFrameContext _Context = null!;

    /// <summary>The view registration of the column's type, or null when it is not loaded.</summary>
    private WidgetRegistration? _Registration;

    /// <summary>The view fragment of <see cref="_FragmentJson"/>.</summary>
    private RenderFragment? _Fragment;

    /// <summary>The state JSON the fragment was built from.</summary>
    private string? _FragmentJson;

    /// <summary>The content boundary.</summary>
    private WidgetErrorBoundary? _Boundary;

    /// <summary>Whether the content failed (until Retry).</summary>
    private bool _Failed;

    /// <summary>Whether the status board is followed.</summary>
    private bool _Subscribed;

    /// <summary>The logger of the dashboard.</summary>
    private ILogger? _Logger;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The widget id as decimal text (ids cross into the browser as text only).</summary>
    private string _IdText => Column.Widget.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>The title in the window's language, or the type id when the type is not loaded.</summary>
    private string _Title => _Registration is { } registration
        ? registration.Type.Title.Resolve(_Composition.Texts, _View?.Language ?? "en")
        : Column.TypeId;

    /// <summary>The owner: the application's display name or the plugin's UI name.</summary>
    private string _Owner => _Registration is { } registration
        ? registration.Type.Owner
        : Column.TypeId;

    /// <summary>Whether the header shows the owner badge: for a loaded type whose owner is not the application (a
    /// plugin's UI name),
    /// so the application's own widgets spend no header room on their own name. A type that is not loaded has none (its
    /// title is
    /// its type id already).</summary>
    private bool _ShowsBadge => _Registration is { } registration
        && !string.Equals(registration.Type.Owner, _Composition.Identity.DisplayName, StringComparison.Ordinal);

    /// <summary>The status line of the widget as one text (state word and parts), for the detached placeholder; null
    /// when none.</summary>
    private string? _Status
    {
        get
        {
            if (_Web.WidgetStatus.Read(Column.Widget) is not { } status)
            {
                return null;
            }

            string word = WidgetStatusLine.StateWord(_T, status.State);
            return status.ToText(word.Length == 0
                ? null
                : word);
        }
    }

    /// <summary>Whether the frame draws a status line: unless the widget's type declares none (a type that is not
    /// loaded keeps the
    /// line, so the frame keeps its height).</summary>
    private bool _HasStatusLine => _Registration?.Type.HasStatusLine
        ?? true;

    /// <summary>The frame state hook: <c>detached</c>, <c>missing</c>, <c>failed</c>, <c>blocked</c>, or
    /// <c>shown</c>.</summary>
    private string _FrameState => _IsPlaceholder
        ? "detached"
        : _Registration is null
            ? "missing"
            : _Failed
                ? "failed"
                : _Context.BlockReason is not null
                    ? "blocked"
                    : "shown";

    /// <summary>The column's width share and minimum width (numbers only, invariant).</summary>
    private string _ColumnStyle => Invariant($"--share: {Column.WidthShare.ToString("G6", CultureInfo.InvariantCulture)}; ")
        + Invariant($"--min: {(_Registration?.Type.MinWidthRem ?? 8).ToString("G6", CultureInfo.InvariantCulture)}rem");

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_Subscribed)
        {
            _Web.WidgetStatus.Changed -= _OnStatus;
            _Popovers.Changed -= _OnPopovers;
        }

        _PopupWatch?.Dispose();
        _Context.SubjectChanged -= _OnSubjectChanged;
        if (_SubjectKey is { } key)
        {
            _Menus.Unregister(key);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>The window's context menus: the header's subject menu.</summary>
    [Inject]
    private ContextMenuService _Menus { get; set; } = null!;

    /// <summary>The <c>data-ctx</c> key of the subject the view stands for, or null while it stands for none.</summary>
    private string? _SubjectKey;

    /// <summary>The view's subject changed: registers it with the window's context menus (or removes it) and renders
    /// the header with
    /// the new key. The browser sends only that key; the subject behind it stays on the server.</summary>
    private void _OnSubjectChanged()
    {
        if (_SubjectKey is { } old)
        {
            _Menus.Unregister(old);
        }

        _SubjectKey = _Context.Subject is { } subject
            ? _Menus.RegisterSubject(subject, null)
            : null;
        _ = InvokeAsync(StateHasChanged);
    }

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        _Logger = _Web.Loggers.CreateLogger(DashboardLog.Category);
        _Context = new WidgetFrameContext(_SetStateAsync, _SetStatus, () => _ = InvokeAsync(StateHasChanged),
            _OpenPopupAsync);
        _Context.SubjectChanged += _OnSubjectChanged;

        // The prerender shows a popup that is open already; the watch follows the stack after the first interactive
        // render.
        _WidgetPopup = _WidgetPopupOf(_Composition.Popups.Stack.Value.Stack);
    }

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        // Caller bug: a frame needs its column.
        ArgumentNullException.ThrowIfNull(Column, nameof(Column));
        _Registration = _Web.Widgets.TryGet(Column.TypeId, out WidgetRegistration? registration)
            ? registration
            : null;
        if (_Registration is null)
        {
            _Fragment = null;
            _FragmentJson = null;
            return;
        }

        if (!ReferenceEquals(_FragmentJson, Column.StateJson) && !string.Equals(_FragmentJson, Column.StateJson,
            StringComparison.Ordinal))
        {
            _Fragment = _Registration.Render(Column.Widget, Column.StateJson);
            _FragmentJson = Column.StateJson;
        }
    }

    /// <inheritdoc/>
    protected override void OnAfterRender(bool firstRender)
    {
        // No subscription during the prerender (it ends with the request).
        if (firstRender && RendererInfo.IsInteractive && !_Subscribed)
        {
            _Subscribed = true;
            _Web.WidgetStatus.Changed += _OnStatus;
            _Popovers.Changed += _OnPopovers;
            (_OwnWasOpen, _ColorWasOpen) = (_OwnOpen, _ColorOpen);
            _PopupWatch = _Composition.UiState.Watch(_Composition.Popups.Stack, state => _ = InvokeAsync(() => _OnStack(
                state.Stack)));
            _OnStack(_Composition.Popups.Stack.Value.Stack);
        }

        // A popover drawn by this window lies above widget popups (its layer is higher), so a popover open when a
        // widget popup starts
        // to cover this frame closes once: it would otherwise draw over the popup of the widget it came from.
        if (_ShownPopup is { } shown && shown.Id.Value != _ShownPopupId)
        {
            _ShownPopupId = shown.Id.Value;
            _Popovers.Close();
        }
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        // The header menu is no Popover component (that one renders nothing while closed, and the own controls must
        // stay one
        // instance), so the frame starts and ends its focus trap: Escape and a press outside close it like every
        // popover.
        bool open = _OwnOpen;
        if (open && !_OwnTrapped)
        {
            _OwnTrapped = true;
            await _Script.TrapFocusAsync(_OwnElement, null, "popover").ConfigureAwait(true);
        }
        else if (!open && _OwnTrapped)
        {
            _OwnTrapped = false;
            await _Script.ReleaseFocusAsync(_OwnElement).ConfigureAwait(true);
        }
    }

    #region Header menu and palette

    /// <summary>The view's declared tools in the header: one host that follows the view's tools and renders without the
    /// frame,
    /// named like the header menu and owned by the widget type's owner. Empty for a type that is not loaded.</summary>
    private RenderFragment _ToolsHost => builder =>
    {
        if (_Registration is null)
        {
            return;
        }

        builder.OpenComponent<WidgetToolsHost>(0);
        builder.AddComponentParameter(1, nameof(WidgetToolsHost.Context), _Context);
        builder.AddComponentParameter(2, nameof(WidgetToolsHost.Name), _T.WidgetMenu(_Title));
        builder.AddComponentParameter(3, nameof(WidgetToolsHost.Owner), _Owner);
        builder.CloseComponent();
    };

    /// <summary>The window's script calls (the header menu's focus trap).</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The element that holds the widget's own controls: inline, or the header menu's body while it is
    /// open.</summary>
    private ElementReference _OwnElement;

    /// <summary>Whether the header menu's focus trap runs.</summary>
    private bool _OwnTrapped;

    /// <summary>The header menu's open state at the last popover change (a frame renders again only when one of its own
    /// changed).</summary>
    private bool _OwnWasOpen;

    /// <summary>The palette's open state at the last popover change.</summary>
    private bool _ColorWasOpen;

    /// <summary>The popover id of the header menu (the window's one open popover).</summary>
    private string _OwnId => Invariant($"widget-own-{_IdText}");

    /// <summary>The popover id of the palette.</summary>
    private string _ColorId => Invariant($"widget-color-{_IdText}");

    /// <summary>Whether the header menu is open in this window.</summary>
    private bool _OwnOpen => _Popovers.IsOpen(_OwnId);

    /// <summary>Whether the palette is open in this window.</summary>
    private bool _ColorOpen => _Popovers.IsOpen(_ColorId);

    /// <summary>The frame class of the widget color, or null for none.</summary>
    /// <remarks>Security: the class is built from the checked number only (the core keeps 1 to
    /// <see cref="DataPalette.Count"/> and
    /// restores anything else as none); no stored text reaches the page's CSS. A value out of the palette here renders
    /// no class.
    /// Sync: the classes <c>ni-widget-c1</c> to <c>ni-widget-c10</c> of Styles/dashboard.css, which read
    /// <c>--data-1</c> to
    /// <c>--data-10</c> (<c>StyleValues</c>).</remarks>
    private string? _ColorClass => DataPalette.IsColor(Column.Color) && Column.Color is int color
        ? Invariant($"ni-widget-c{color}")
        : null;

    /// <summary>The swatch class of a palette color: the header's palette and the dashboard's widget chooser draw a
    /// widget's color
    /// with it.</summary>
    /// <param name="color">The color, or null for none (an empty ring).</param>
    /// <returns>The class, or null.</returns>
    /// <remarks>Security: built from the checked number only, as the frame class; a value out of the palette renders no
    /// class.
    /// Sync: the classes <c>ni-swatch-c1</c> to <c>ni-swatch-c10</c> of Styles/dashboard.css.</remarks>
    internal static string? SwatchClass(int? color) => DataPalette.IsColor(color) && color is int number
        ? Invariant($"ni-swatch-c{number}")
        : null;

    /// <summary>The name of a palette color in the window's language (the swatch's accessible name).</summary>
    /// <param name="color">1 to <see cref="DataPalette.Count"/>.</param>
    /// <returns>The name.</returns>
    /// <remarks>
    /// Sync: the order of <c>PaletteColors.All</c> (blue … olive) and the tokens <c>data-1</c> to <c>data-10</c>.
    /// </remarks>
    private string _ColorName(int color) => color switch
    {
        1 => _T.ColorBlue,
        2 => _T.ColorGreen,
        3 => _T.ColorYellow,
        4 => _T.ColorOrange,
        5 => _T.ColorRed,
        6 => _T.ColorPurple,
        7 => _T.ColorTeal,
        8 => _T.ColorGray,
        9 => _T.ColorPink,
        _ => _T.ColorOlive,
    };

    /// <summary>A popover opened or closed in this window: renders again when the header menu or the palette of this
    /// frame changed.</summary>
    private void _OnPopovers() => _ = InvokeAsync(() =>
    {
        (bool own, bool color) = (_OwnOpen, _ColorOpen);
        if (own != _OwnWasOpen || color != _ColorWasOpen)
        {
            (_OwnWasOpen, _ColorWasOpen) = (own, color);
            StateHasChanged();
        }
    });

    /// <summary>Opens or closes the header menu.</summary>
    private void _ToggleOwn() => _Popovers.Toggle(_OwnId);

    /// <summary>Opens or closes the palette.</summary>
    private void _ToggleColor() => _Popovers.Toggle(_ColorId);

    /// <summary>A click inside the own controls: while they are the open header menu, the menu closes after the
    /// control's own click.</summary>
    private void _OnOwnClick()
    {
        if (_OwnOpen)
        {
            _Popovers.Close();
        }
    }

    /// <summary>Runs <c>widget.setColor</c> for a palette pick and closes the palette.</summary>
    /// <param name="color">1 to <see cref="DataPalette.Count"/>, or null for none.</param>
    /// <returns>A task.</returns>
    private async Task _SetColorAsync(int? color)
    {
        _Popovers.Close();
        string value = color is int number
            ? number.ToString(CultureInfo.InvariantCulture)
            : "null";
        _ = await _Commands.RunAsync(WidgetCommands.SetColor.Name, Invariant($"{{\"widget\":{Column.Widget.Value},\"color\":{value}}}"))
            .ConfigureAwait(true);
    }

    #endregion

    #region Widget popup

    /// <summary>The popup stack changed: takes this widget's widget popup and renders when it changed.</summary>
    /// <param name="stack">The whole stack, bottom first.</param>
    private void _OnStack(IReadOnlyList<OpenPopup> stack)
    {
        OpenPopup? popup = _WidgetPopupOf(stack);
        if (ReferenceEquals(popup, _WidgetPopup))
        {
            return;
        }

        _WidgetPopup = popup;
        StateHasChanged();
    }

    /// <summary>The widget popup of this frame's widget in a stack, or null (the core keeps at most one per
    /// widget).</summary>
    /// <param name="stack">The stack.</param>
    /// <returns>The entry, or null.</returns>
    /// <remarks>Cost: one pass over at most <c>ui.popupsOpen</c> entries, without allocation.</remarks>
    private OpenPopup? _WidgetPopupOf(IReadOnlyList<OpenPopup> stack)
    {
        string id = _IdText;
        for (int index = 0; index < stack.Count; index++)
        {
            if (string.Equals(stack[index].WidgetId, id, StringComparison.Ordinal))
            {
                return stack[index];
            }
        }

        return null;
    }

    /// <summary>Opens a widget popup of this widget for its view: one <c>ui.popup.open</c> with the widget and the
    /// dashboard page
    /// (origin Ui), then the wait for its outcome; a refusal (the widget shows a popup already, the limit) is a
    /// toast.</summary>
    /// <param name="typeId">The popup type id.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="cancellationToken">Ends the wait, not the popup.</param>
    /// <returns>The outcome; not answered when refused.</returns>
    /// <remarks>The page is the application's dashboard page (the web package knows it, the core does not), so
    /// <c>ui.state</c> names
    /// the page the widget lives on, also for an open from a detached window, whose shared open page may be another
    /// one.</remarks>
    private async Task<PopupAnswer> _OpenPopupAsync(string typeId, JsonElement parameters,
        CancellationToken cancellationToken)
    {
        JsonObject open = new() { ["type"] = typeId, ["parameters"] = JsonNode.Parse(parameters.GetRawText()), ["widget"] = Column.Widget
            .Value };
        if (_Web.DashboardPageId is { } page)
        {
            open["page"] = page;
        }

        JsonCommandAnswer answer = await _Commands.RunAsync(PopupCommands.Open.Name, open.ToJsonString(),
            toastOnRefusal: false, cancellationToken: CancellationToken.None).ConfigureAwait(true);
        if (!answer.Ok || answer.ResultJson is null)
        {
            _Toasts.Show(answer.Error?.Message ?? "The popup could not open.", ToastKind.Error);
            return new PopupAnswer(default, false, null, null);
        }

        PopupOpened opened = JsonSerializer.Deserialize<PopupOpened>(answer.ResultJson, BaseJson
            .Options)!; // Non-null: an Ok open answers its id.
        return await _Composition.Popups.WaitAsync(new PopupId(opened.Id), cancellationToken).ConfigureAwait(true);
    }

    #endregion

    /// <summary>A status line changed on any thread: only the detached placeholder, which shows the line in its text,
    /// renders again.
    /// A shown widget's line is its own component, so the frame and the widget's body never render for a
    /// status.</summary>
    /// <param name="widget">The widget.</param>
    private void _OnStatus(WidgetId widget)
    {
        if (widget == Column.Widget && _IsPlaceholder)
        {
            _ = InvokeAsync(StateHasChanged);
        }
    }

    /// <summary>Stores the view's status line for every window; a type without a status line ignores it.</summary>
    /// <param name="status">The status.</param>
    private void _SetStatus(WidgetStatus status)
    {
        if (_HasStatusLine)
        {
            _Web.WidgetStatus.Set(Column.Widget, status);
        }
    }

    /// <summary>Runs <c>widget.setState</c> for the view.</summary>
    /// <param name="state">The state.</param>
    /// <returns>A task.</returns>
    private async Task _SetStateAsync(JsonElement state)
    {
        JsonObject parameters = new() { ["widget"] = Column.Widget.Value, ["state"] = JsonNode.Parse(state.GetRawText()) };
        _ = await _Commands.RunAsync(WidgetCommands.SetState.Name, parameters.ToJsonString()).ConfigureAwait(true);
    }

    /// <summary>A failure of the body: the failure panel shows and the header loses the view's tools (the view is
    /// gone); one Error
    /// (equal failures from other windows merge into one entry with a count) and one log line.</summary>
    /// <param name="exception">The failure.</param>
    /// <returns>A completed task.</returns>
    private Task _OnFailureAsync(Exception exception)
    {
        _Failed = true;
        _Context.SetTools([]);
        string title = _Title;
        _Composition.Messages.Emit(MessageType.Error, _Owner, Invariant(
            $"Widget {title} failed: {ContributionBoundary.SafeMessage(exception)}"),
            exception);
        if (_Logger is { } logger)
        {
            DashboardLog.WidgetFailed(logger, Column.TypeId, exception.GetType().Name);
        }

        return Task.CompletedTask;
    }

    /// <summary>Retry renders the view again, and the header checks every tool again: a tool that failed before shows
    /// when it no
    /// longer fails, or is left out with one new Error. The view's render hands its tools to the header
    /// again.</summary>
    private void _Retry()
    {
        _Failed = false;
        _Context.RetryTools();
        _Boundary?.Recover();
    }

    /// <summary>Moves the widget one column left.</summary>
    /// <returns>A task.</returns>
    private Task _MoveLeftAsync() => _MoveAsync(Index - 1);

    /// <summary>Moves the widget one column right.</summary>
    /// <returns>A task.</returns>
    private Task _MoveRightAsync() => _MoveAsync(Index + 1);

    /// <summary>Runs <c>dashboard.move</c>.</summary>
    /// <param name="index">The new index.</param>
    /// <returns>A task.</returns>
    private async Task _MoveAsync(int index)
    {
        if (index < 0 || index >= Count)
        {
            return;
        }

        _ = await _Commands.RunAsync(DashboardCommands.Move.Name, Invariant($"{{\"widget\":{Column.Widget.Value},\"index\":{index}}}"))
            .ConfigureAwait(true);
    }

    /// <summary>Runs <c>widget.detach</c>, then opens the widget's window from this (the issuing) window while the
    /// click's user
    /// activation lasts; a blocked window returns the widget inside the launcher.</summary>
    /// <returns>A task.</returns>
    private async Task _DetachAsync()
    {
        WidgetId widget = Column.Widget;
        JsonCommandAnswer answer = await _Commands.RunAsync(DashboardCommands.Detach.Name, Invariant($"{{\"widget\":{widget.Value}}}"))
            .ConfigureAwait(true);
        if (answer.Ok)
        {
            _ = await _Launcher.OpenAsync(widget, CancellationToken.None).ConfigureAwait(true);
        }
    }

    /// <summary>Opens the window of a detached widget again (an agent's detach opens none; a second open focuses
    /// it).</summary>
    /// <returns>A task.</returns>
    private async Task _ShowWindowAsync() => _ = await _Launcher.OpenAsync(Column.Widget, CancellationToken.None)
        .ConfigureAwait(true);

    /// <summary>Runs <c>widget.return</c>.</summary>
    /// <returns>A task.</returns>
    private async Task _ReturnAsync() =>
        _ = await _Commands.RunAsync(DashboardCommands.Return.Name, Invariant($"{{\"widget\":{Column.Widget.Value}}}")).ConfigureAwait(
            true);

    /// <summary>
    /// The key of the question before a header close. Sync: <c>BaseSettings.WidgetsConfirmClose</c> in the core.
    /// </summary>
    private const string _ConfirmCloseKey = "widgets.confirmClose";

    /// <summary>The header's Close: asks in a widget popup over this widget while <c>widgets.confirmClose</c> is on
    /// (the profile's
    /// value now), and closes only on its Close; with the question off it closes at once.</summary>
    /// <returns>A task.</returns>
    /// <remarks>The question is the base confirm popup (<c>Close {title}?</c>, the destructive button
    /// <c>Close {title}</c>), opened as
    /// this widget's widget popup, so every window shows it and an agent may answer it. A refused open (the limit) is a
    /// toast and
    /// closes nothing. The block panel's Close and an agent's <c>widget.close</c> never ask.</remarks>
    private async Task _CloseFromHeaderAsync()
    {
        if (_Composition.Settings.View(SettingScopeId.Profile).GetBoolSetting(_ConfirmCloseKey) != false)
        {
            string title = _Title;
            ConfirmParameters question = new(_T.CloseWidgetQuestion(title), _T.CloseWidgetStatement, _T.CloseWidget(
                title), _T.Cancel, Destructive: true);
            PopupAnswer answer = await _OpenPopupAsync(BasePopups.Confirm.Id, JsonSerializer.SerializeToElement(
                question, BaseJson.Options),
                CancellationToken.None).ConfigureAwait(true);
            if (!answer.Answered || !string.Equals(answer.Button, BasePopups.ConfirmButton, StringComparison.Ordinal))
            {
                return;
            }
        }

        await _CloseAsync().ConfigureAwait(true);
    }

    /// <summary>Runs <c>widget.close</c> at once (the block panel's Close, and the header's after its question); the
    /// close cancels the
    /// widget's widget popup and drops its status line in the core, as for an agent's close.</summary>
    /// <returns>A task.</returns>
    private async Task _CloseAsync() =>
        _ = await _Commands.RunAsync(WidgetCommands.Close.Name, Invariant($"{{\"widget\":{Column.Widget.Value}}}"), confirm: true)
            .ConfigureAwait(true);
}
