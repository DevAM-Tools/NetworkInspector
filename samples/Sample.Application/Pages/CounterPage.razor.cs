// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Pages;

/// <summary>The parameters of the counter page.</summary>
/// <param name="Instance">Which counter view this is; shown in the heading (<c>Counter 2</c>).</param>
public sealed record CounterPageParameters(int Instance = 1);

/// <summary>The counter page: its own top row with the page tool Add one, its heading, the counter's display name and
/// palette color
/// (following every rename at once), a note field (component state only), the value, and a button that adds one through
/// the
/// command pipeline. Its context menu copies the value or resets the counter.</summary>
/// <remarks>The value follows the counter at most ten times per second: a 100 ms timer re-renders only when the value
/// changed
/// (the base's refresh coalescer is internal; this is the sample's equivalent). <c>data-render-count</c> counts renders
/// for the
/// refresh-cost test.</remarks>
public partial class CounterPage : IAsyncDisposable
{
    /// <summary>The page's parameters; null shows instance 1.</summary>
    [Parameter]
    public CounterPageParameters? Parameters { get; set; }

    /// <summary>The counter.</summary>
    [Inject]
    private SampleCounter _Counter { get; set; } = null!;

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The sample's texts in the window language.</summary>
    [Inject]
    private ITexts<SampleTexts> _T { get; set; } = null!;

    /// <summary>The window's context menus.</summary>
    [Inject]
    private ContextMenuService _ContextMenu { get; set; } = null!;

    /// <summary>The window's toasts.</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>Where the import's file browser starts.</summary>
    [Inject]
    private SampleImportStart _ImportStart { get; set; } = null!;

    /// <summary>The window's script runtime (the clipboard module).</summary>
    [Inject]
    private IJSRuntime _Js { get; set; } = null!;

    /// <summary>The window's appearance: a language change re-renders the page.</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The default call options.</summary>
    private static readonly CommandCallOptions _Options = new();

    /// <summary>Ends the refresh loop.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>The shown value.</summary>
    private long _Value;

    /// <summary>The note (component state only: it survives a language change, not a page change).</summary>
    private string _Note = string.Empty;

    /// <summary>Renders so far.</summary>
    private long _Renders;

    /// <summary>Whether the refresh loop runs.</summary>
    private bool _Started;

    /// <summary>The shown instance.</summary>
    private int _Instance => Parameters is { } parameters
        ? parameters.Instance
        : 1;

    /// <summary>The target instance of the shown counter, <c>counter:{instance}</c>.</summary>
    private TargetInstanceId _Target => new(SampleInstances.Kind, _Instance.ToString(CultureInfo.InvariantCulture));

    /// <summary>The shown counter's display name and color, or null when that counter does not exist.</summary>
    private InstanceFace? _Face;

    /// <summary>Reads the face of the shown counter.</summary>
    /// <returns>The face, or null when the counter does not exist.</returns>
    private InstanceFace? _ReadFace() => _Composition.Targets.TryGetFace(_Target, out InstanceFace? face)
        ? face
        : null;

    /// <summary>Re-renders when a counter's name or color changed (the heading and the counter list; raised on the
    /// changing thread).</summary>
    /// <param name="sender">The registry.</param>
    /// <param name="id">The instance that changed.</param>
    private void _OnFaceChanged(object? sender, TargetInstanceId id)
    {
        if (id.Kind != SampleInstances.Kind)
        {
            return;
        }

        _ = InvokeAsync(() =>
        {
            _Face = _ReadFace();
            StateHasChanged();
        });
    }

    /// <summary>The color as the text of <c>data-color</c>: the number, or <c>none</c>.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The text.</returns>
    private static string _ColorText(int? color) => color is { } number
        ? number.ToString(CultureInfo.InvariantCulture)
        : "none";

    /// <summary>The class that fills the dot: the base's swatch class of the color, or the neutral class without
    /// one.</summary>
    /// <param name="color">The color; the registry stores only 1 to 10 or null.</param>
    /// <returns>The class.</returns>
    /// <remarks>
    /// Security: the class is built from the checked number only, never from text a caller typed. Sync: the classes
    /// <c>ni-swatch-c1</c> to <c>ni-swatch-c10</c> of the base's Styles/dashboard.css.</remarks>
    private static string _SwatchClass(int? color) => color is { } number
        ? Invariant($"ni-swatch-c{number}")
        : "counter-name-none";

    /// <summary>Reads the face of the counter the parameters name.</summary>
    protected override void OnParametersSet() => _Face = _ReadFace();


    /// <summary>The sample's popups and view state.</summary>
    [Inject]
    private SamplePopups _Popups { get; set; } = null!;

    /// <summary>The parameters of a new form: the declared defaults.</summary>
    private static readonly OptionFormParameters _NoInitial = new();

    /// <summary>The shown view state.</summary>
    private SampleViewState _ViewState = new("Alpha", []);

    /// <summary>The watch of the view state.</summary>
    private IDisposable? _ViewWatch;

    /// <summary>The import result text, or null.</summary>
    private string? _ImportText;

    /// <summary>Opens the rename popup with the current title (the answer command renames).</summary>
    /// <returns>A task.</returns>
    private async Task _RenameAsync() =>
        _ = await _OpenAsync(SamplePopups.Rename.Id, JsonSerializer.SerializeToElement(new RenameParameters(_ViewState
            .Title), BaseJson.Options))
            .ConfigureAwait(true);

    /// <summary>Opens the New counter form (the answer command creates the counter).</summary>
    /// <returns>A task.</returns>
    private async Task _NewCounterAsync() =>
        _ = await _OpenAsync(SamplePopups.NewCounter.Popup.Id, JsonSerializer.SerializeToElement(_NoInitial, BaseJson
            .Options))
            .ConfigureAwait(true);

    /// <summary>Opens the file browser for JSON files and imports the chosen ones.</summary>
    /// <returns>A task.</returns>
    private async Task _ImportAsync()
    {
        FileBrowserParameters browse = new(FileBrowserMode.Open, _ImportStart.Folder, ["*.json"], MultiSelect: true);
        if (await _OpenAsync(BasePopups.FileBrowser.Id, JsonSerializer.SerializeToElement(browse, BaseJson.Options))
            .ConfigureAwait(true) is not { } id)
        {
            return;
        }

        PopupAnswer answer = await _Composition.Popups.WaitAsync(new PopupId(id), CancellationToken.None)
            .ConfigureAwait(true);
        if (!answer.Answered || answer.ValuesJson is null)
        {
            return;
        }

        FileBrowserResult chosen = JsonSerializer.Deserialize<FileBrowserResult>(answer.ValuesJson, BaseJson.Options)!;
        CommandResult<SampleImportResult> imported = await _Composition.Commands.RunAsync(SamplePopupCommands.Import,
            new SampleImportParameters(chosen.Paths),
            CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true);
        _ImportText = imported.IsOk
            ? _T.Current.Imported(imported.Value.Imported)
            : imported.Error.Message;
    }

    /// <summary>Starts the counting job (to 100, one step per 100 ms) for the shown counter: the job and its message
    /// name counter:{n}.</summary>
    /// <returns>A task.</returns>
    private async Task _StartCountingAsync() =>
        _ = await _Composition.Commands.RunAsync(SamplePopupCommands.JobCount, new SampleCountParameters(100, 100,
            _Instance), CommandOrigin.Ui, _Options,
            CancellationToken.None).ConfigureAwait(true);

    /// <summary>Opens a popup with <c>ui.popup.open</c> (origin Ui).</summary>
    /// <param name="type">The type id.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <returns>The popup id, or null when refused.</returns>
    private async Task<long?> _OpenAsync(string type, JsonElement parameters)
    {
        CommandResult<PopupOpened> opened = await _Composition.Commands.RunAsync(PopupCommands.Open,
            new PopupOpenParameters(type, parameters),
            CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true);
        if (opened.IsOk)
        {
            return opened.Value.Id;
        }

        _Toasts.Show(opened.Error.Message, ToastKind.Error);
        return null;
    }

    /// <summary>Reads the value.</summary>
    protected override void OnInitialized()
    {
        _Value = _Counter.Read();
        _ViewState = _Popups.View.Value;
    }

    /// <summary>Counts the render; starts the refresh loop and the context menu after the first interactive
    /// render.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    protected override void OnAfterRender(bool firstRender)
    {
        _Renders++;
        if (!RendererInfo.IsInteractive || _Started)
        {
            return;
        }

        _Started = true;
        _ViewWatch = _Composition.UiState.Watch(_Popups.View, state => _ = InvokeAsync(() =>
        {
            _ViewState = state;
            StateHasChanged();
        }));
        _ContextMenu.Register("sample.counter", _Entries);
        _Composition.Targets.Changed += _OnFaceChanged;

        // A rename between the first read and the subscription raised no handler here: read once more after
        // subscribing.
        InstanceFace? now = _ReadFace();
        if (now != _Face)
        {
            _Face = now;
            StateHasChanged();
        }

        _ = _RefreshLoopAsync(_Stop.Token);
    }

    /// <summary>Re-renders at most every 100 ms, only when the value changed.</summary>
    /// <param name="cancellationToken">Ends the loop.</param>
    /// <returns>A task.</returns>
    private Task _RefreshLoopAsync(CancellationToken cancellationToken) =>
        CounterRefresh.RunAsync(_Counter.Read, () => Volatile.Read(ref _Value), value =>
        {
            Volatile.Write(ref _Value, value);
            return InvokeAsync(StateHasChanged);
        }, cancellationToken);

    /// <summary>The context menu: copy the value (local) and reset the counter (a command).</summary>
    /// <returns>The entries.</returns>
    private IReadOnlyList<ContextMenuEntry> _Entries() =>
    [
        new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.CopyValue), Local: _CopyValueAsync),
        new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.ResetCounter), CommandName: SampleCommands
            .CounterReset.Name),
    ];

    /// <summary>Copies the value through the base's one clipboard module and shows a toast.</summary>
    /// <returns>A task.</returns>
    private ValueTask _CopyValueAsync() => _CopyTextAsync(_Value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Copies a text through the base's one clipboard module and shows a toast.</summary>
    /// <param name="text">The text.</param>
    /// <returns>A task.</returns>
    private async ValueTask _CopyTextAsync(string text)
    {
        await using IJSObjectReference clipboard = await _Js.InvokeAsync<IJSObjectReference>("import", "./_content/NetworkInspector.BaseApp/clipboard.js")
            .ConfigureAwait(true);
        bool copied = await clipboard.InvokeAsync<bool>("writeText", text).ConfigureAwait(true);
        _Toasts.Show(copied
            ? _T.Current.Copied
            : _T.Current.CopyRefused, copied
            ? ToastKind.Success
            : ToastKind.Warning);
    }

    #region Counter list

    /// <summary>The <c>data-ctx</c> key of each counter row's subject, kept across renders and removed when the page
    /// goes.</summary>
    private readonly Dictionary<TargetInstanceId, string> _SubjectKeys = [];

    /// <summary>The counter instances that exist now, ordered by instance text.</summary>
    private IReadOnlyList<KeyValuePair<TargetInstanceId, InstanceFace>> _Counters => _Composition.Targets.Snapshot(
        SampleInstances.Kind);

    /// <summary>Registers the subject <c>counter:{n}</c> of one row with the window's context menus and answers its
    /// key: the base builds
    /// the row's menu from the owner's entries below and the actions of the kind counter (the sample's, then one
    /// submenu per plugin).</summary>
    /// <param name="id">The counter instance.</param>
    /// <param name="face">Its face.</param>
    /// <returns>The key for <c>data-ctx</c>; the browser sends only it, never the subject.</returns>
    private string _RowKey(TargetInstanceId id, InstanceFace face)
    {
        string key = _ContextMenu.RegisterSubject(new Subject(id.Kind, id.Instance), () => _RowEntries(id, face),
            _SubjectKeys.GetValueOrDefault(id));
        _SubjectKeys[id] = key;
        return key;
    }

    /// <summary>The owner's entries of a counter row: the header line naming the counter, then Copy (its display
    /// name).</summary>
    /// <param name="id">The counter instance.</param>
    /// <param name="face">Its face at the render.</param>
    /// <returns>The entries.</returns>
    private IReadOnlyList<ContextMenuEntry> _RowEntries(TargetInstanceId id, InstanceFace face) =>
    [
        new ContextMenuEntry(LocalText.Of<SampleTexts>(t => t.CounterRow(id.Instance, face.Name))) { IsHeader = true },
        new ContextMenuEntry(LocalText.Of<BaseTexts>(static t => t.Copy), Local: () => _CopyTextAsync(face
            .Name)) { Icon = Icons.Copy },
    ];

    #endregion

    /// <summary>The top row's one tool, Add one, built per render in the window language.</summary>
    private IReadOnlyList<Tool> _Tools => [new("counter-add-tool", _T.Current.AddOne, Icons.Add, _T.Current.AddOneTip, _AddAsync)];

    /// <summary>Adds one through the pipeline (origin Ui).</summary>
    /// <returns>A task.</returns>
    private async Task _AddAsync()
    {
        CounterAddParameters one = new(1);
        _ = await _Composition.Commands.RunAsync(SampleCommands.CounterAdd, one, CommandOrigin.Ui, _Options,
            CancellationToken.None).ConfigureAwait(true);
    }

    /// <summary>Ends the refresh loop and the context menu registration.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        await _Stop.CancelAsync().ConfigureAwait(true);
        _Stop.Dispose();
        if (_Started)
        {
            _ContextMenu.Unregister("sample.counter");
            foreach (string key in _SubjectKeys.Values)
            {
                _ContextMenu.Unregister(key);
            }

            _Composition.Targets.Changed -= _OnFaceChanged;
            _ViewWatch?.Dispose();
        }

        GC.SuppressFinalize(this);
    }
}
