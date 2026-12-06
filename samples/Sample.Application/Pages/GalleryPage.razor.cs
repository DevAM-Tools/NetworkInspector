// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Pages;

/// <summary>The sample's Gallery page: its own top row with a classic menu bar (File ▸ New counter, View ▸ Counter) and
/// six declared
/// tools of the priorities 6 to 1 (on a phone the row gives them the room of two, so the fold shows), and one card per
/// base component, titled with the component's type name, each showing the component working: buttons, badges, tool
/// bars, a popover,
/// a tooltip, the busy pulse, the paste button, a list of 100 rows with a row menu, the same list with its details
/// panel at the bottom
/// (Enter or a double click opens it), an entry list of
/// 100,000 entries (also in a 300 px column) whose tools run a command on their entry, with a progress bar, a pulse, a
/// toned mark, and
/// a narrow bar over both lists, a list of texts at and past the tooltip bound,
/// a context menu,
/// buttons that open the confirm popup, an option form, and the file browser, the base's data palette with each color's
/// spread
/// and contrast and the muted verdict, and the icon catalog: every bundled icon with its name, a search, and Copy
/// name.</summary>
/// <remarks>The menu bar is page content, not application chrome: the base offers <see cref="MenuBar"/> as a component.
/// The roots are
/// rebuilt on each parameters pass, so a language change re-labels them. Every action runs a command with origin ui.
/// Render mode: the
/// shell's (Interactive Server). Not thread-safe: the renderer calls it on its dispatcher.
/// Sync: SampleTryoutTests.GalleryComponents.
/// </remarks>
public partial class GalleryPage : IDisposable
{
    #region Configuration and state

    /// <summary>The id of the Gallery's popover.</summary>
    private const string _PopoverId = "gallery-popover";

    /// <summary>The key of the Gallery's context menu target (<c>data-ctx</c>).</summary>
    private const string _ContextKey = "gallery.context";

    /// <summary>The default call options.</summary>
    private static readonly CommandCallOptions _Options = new();

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The sample's texts in the window language.</summary>
    [Inject]
    private ITexts<SampleTexts> _T { get; set; } = null!;

    /// <summary>The base texts in the window language (the mark and the fact tooltip of the entry list card).</summary>
    [Inject]
    private ITexts<BaseTexts> _BaseT { get; set; } = null!;

    /// <summary>The fact tooltips of the entry lists and the base texts they were built from; built again only on a
    /// language change,
    /// so the lists serialize them once per language.</summary>
    private (BaseTexts? Texts, IReadOnlyList<string?> Tips) _EntryFactTips = (null, []);

    /// <summary>The window's popover state.</summary>
    [Inject]
    private PopoverService _Popovers { get; set; } = null!;

    /// <summary>The window's context menus.</summary>
    [Inject]
    private ContextMenuService _ContextMenu { get; set; } = null!;

    /// <summary>The window's toasts.</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>The window's tooltip texts computed when shown.</summary>
    [Inject]
    private TipSources _Tips { get; set; } = null!;

    /// <summary>The sample counter (the computed tooltip names its value).</summary>
    [Inject]
    private SampleCounter _Counter { get; set; } = null!;

    /// <summary>The tooltip of the 5,000-character target; built once (display text of the demo).</summary>
    private static readonly string _LongTip = TipBoundRows.Words(5000);

    /// <summary>The registration of the counter's computed tooltip; set in <see cref="OnInitialized"/>, ended in
    /// <see cref="Dispose"/>.</summary>
    private TipSource? _CounterTip;

    /// <summary>The window's appearance: a language change re-renders the page.</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The menu bar's roots.</summary>
    private IReadOnlyList<MenuBarItem> _Roots = [];

    /// <summary>The text of the messages the Gallery's message tools write (data of the command, not shown
    /// chrome).</summary>
    private const string _MessageText = "From a Gallery tool";

    /// <summary>The rows of both lists.</summary>
    private GalleryRows _Rows = null!;

    /// <summary>The rows of the tooltip bound card.</summary>
    private TipBoundRows _BoundRows = null!;

    /// <summary>The entries of both entry lists of the EntryList card.</summary>
    private GalleryEntries _Entries = null!;

    /// <summary>The row whose details show, or null.</summary>
    private GalleryRow? _Selected;

    /// <summary>The details panel of the DetailsPanel card, once rendered.</summary>
    private DetailsPanel<GalleryRow>? _Details;

    /// <summary>The byte count of the last paste, or null before one.</summary>
    private long? _Pasted;

    /// <summary>Whether the context menu is registered (after the first interactive render).</summary>
    private bool _Registered;

    #endregion

    #region Lifecycle

    /// <summary>Creates the rows of the lists (the icon catalog's included), registers the counter's computed tooltip,
    /// and follows the
    /// counter (the Reset tools' state).</summary>
    protected override void OnInitialized()
    {
        _Rows = new GalleryRows(_Composition.Messages);
        _BoundRows = new TipBoundRows(_Composition.Messages);
        _Entries = new GalleryEntries(_Composition.Messages);
        _IconRows = new IconRows(_Composition.Messages);
        _CounterTip = _Tips.Register(() => _T.Current.CounterTip(_Counter.Read()), SampleOwner.Name);
        _Counter.Changed += _OnCounter;
    }

    /// <summary>Builds the roots in the window language.</summary>
    protected override void OnParametersSet()
    {
        SampleTexts t = _T.Current;
        _Roots =
        [
            new MenuBarItem("file", t.MenuFile, Children:
            [
                new MenuBarItem("file/new counter", t.NewCounter, "ui.popup.open",
                    SampleApplication.NewCounterParametersJson())
                {
                    Tooltip = t.NewCounterTip,
                },
                new MenuBarItem("file/export", t.ExportCounters)
                {
                    DisabledReason = t.ExportDisabledReason,
                },
            ]),
            new MenuBarItem("view", t.MenuView, Children: [new MenuBarItem("view/counter", t.CounterTitle, "ui.navigate", "{\"page\":\"counter\"}")]),
        ];
    }

    /// <summary>Registers the context menu and follows the popover state after the first interactive render.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    protected override void OnAfterRender(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Registered)
        {
            return;
        }

        _Registered = true;
        _ContextMenu.Register(_ContextKey, _ContextEntries);
        _Popovers.Changed += _OnPopovers;
    }

    /// <summary>Ends the counter's tooltip and subscription, the context menu registration, and the popover
    /// subscription.</summary>
    public void Dispose()
    {
        _CounterTip?.Dispose();
        _Counter.Changed -= _OnCounter;
        if (_Registered)
        {
            _ContextMenu.Unregister(_ContextKey);
            _Popovers.Changed -= _OnPopovers;
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>The popover state changed (the trigger's expanded state follows it).</summary>
    private void _OnPopovers() => _ = InvokeAsync(StateHasChanged);

    /// <summary>The counter changed, on any thread: the Reset tools read it again on the dispatcher.</summary>
    /// <param name="sender">The counter.</param>
    /// <param name="args">Nothing.</param>
    private void _OnCounter(object? sender, EventArgs args) => _ = InvokeAsync(StateHasChanged);

    #endregion

    #region Tools

    /// <summary>The top row's six tools, priorities 6 to 1, built per render in the window language; each runs a
    /// command with
    /// origin ui. Reset is disabled at 0 with its reason.
    /// Sync: ToolFoldTests (ids, priorities, labels, commands).
    /// </summary>
    private IReadOnlyList<Tool> _Tools
    {
        get
        {
            SampleTexts t = _T.Current;
            return
            [
                new("gallery-add", t.AddOne, Icons.Add, t.AddOneTip, _AddAsync, priority: 6),
                new("gallery-info", t.InfoMessage, Icons.Info, t.InfoMessageTip, () => _EmitAsync("info"), priority: 5),
                new("gallery-warning", t.WarningMessage, Icons.Warning, t.WarningMessageTip, () => _EmitAsync("warning"), priority: 4),
                new("gallery-error", t.ErrorMessage, Icons.Error, t.ErrorMessageTip, () => _EmitAsync("error"), priority: 3),
                new("gallery-count", t.CountToTen, SampleIcons.FlaskName, t.CountToTenTip, _CountAsync, priority: 2),
                new("gallery-reset", t.ResetCounter, Icons.Rotate, t.ResetCounterTip, _ResetAsync, priority: 1, state: _ResetState),
            ];
        }
    }

    /// <summary>The tools of the ToolRow card: Add one and Reset counter.</summary>
    private IReadOnlyList<Tool> _CardTools
    {
        get
        {
            SampleTexts t = _T.Current;
            return
            [
                new("card-add", t.AddOne, Icons.Add, t.AddOneTip, _AddAsync),
                new("card-reset", t.ResetCounter, Icons.Rotate, t.ResetCounterTip, _ResetAsync, state: _ResetState),
            ];
        }
    }

    /// <summary>The state of a Reset tool: disabled at 0 with its reason.</summary>
    /// <returns>The state.</returns>
    private ToolState _ResetState() => _Counter.Read() == 0
        ? new ToolState(false, _T.Current.AlreadyZero)
        : new ToolState();

    /// <summary>Writes one message of a type (origin ui).</summary>
    /// <param name="type"><c>info</c>, <c>warning</c>, or <c>error</c>.</param>
    /// <returns>A task.</returns>
    private async Task _EmitAsync(string type) =>
        _ = await _Composition.Commands.RunAsync(SampleExtraCommands.MessagesEmit, new SampleMessagesEmitParameters(
            _MessageText, 1, Type: type),
            CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true);

    /// <summary>Starts the job Count to 10, one step per 100 ms (origin ui).</summary>
    /// <returns>A task.</returns>
    private async Task _CountAsync() =>
        _ = await _Composition.Commands.RunAsync(SamplePopupCommands.JobCount, new SampleCountParameters(10, 100),
            CommandOrigin.Ui, _Options,
            CancellationToken.None).ConfigureAwait(true);

    #endregion

    #region Buttons, popover, paste

    /// <summary>Adds one to the sample counter (origin ui).</summary>
    /// <returns>A task.</returns>
    private async Task _AddAsync() =>
        _ = await _Composition.Commands.RunAsync(SampleCommands.CounterAdd, new CounterAddParameters(1), CommandOrigin
            .Ui, _Options, CancellationToken.None)
            .ConfigureAwait(true);

    /// <summary>Sets the sample counter to 0 (origin ui).</summary>
    /// <returns>A task.</returns>
    private async Task _ResetAsync() =>
        _ = await _Composition.Commands.RunAsync(SampleCommands.CounterReset, new(), CommandOrigin.Ui, _Options,
            CancellationToken.None)
            .ConfigureAwait(true);

    /// <summary>Opens or closes the Gallery's popover.</summary>
    private void _TogglePopover() => _Popovers.Toggle(_PopoverId);

    /// <summary>Shows how many UTF-8 bytes were pasted.</summary>
    /// <param name="text">The pasted text.</param>
    private void _OnPasted(string text) => _Pasted = Encoding.UTF8.GetByteCount(text ?? string.Empty);

    #endregion

    #region Lists

    /// <summary>The No. cell of a row.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The number, grouped.</returns>
    private static string _NumberText(GalleryRow row) => row.Number.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>The copy line of a row.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The number and the text, tab-separated.</returns>
    private static string _CopyText(GalleryRow row) => Invariant($"{row.Number}\t{row.Text}");

    /// <summary>The details of a row in the DetailsPanel card: its number, and its info as a long field, so the card
    /// shows the Copy
    /// tool of a long field.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The fields in their shown order.</returns>
    private DetailsField[] _DetailsOf(GalleryRow row) =>
    [
        new DetailsField("no", _T.Current.ColumnNumber, _NumberText(row)),
        new DetailsField("info", _T.Current.ColumnInfo, row.Text, Long: true),
    ];

    /// <summary>The details title of a row in the window language.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The title.</returns>
    private string _DetailsTitle(GalleryRow row) => _T.Current.GalleryRowDetails(row.Number);

    /// <summary>The row menu of the VirtualList card: show the row number as a toast.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The entries.</returns>
    private IReadOnlyList<ContextMenuEntry> _RowMenu(GalleryRow row) =>
        [new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.ShowRowNumber), Local: () => _ToastRow(row
            .Number))];

    /// <summary>The active row of the DetailsPanel card becomes its selected row (a row that cannot be read:
    /// none).</summary>
    /// <param name="selection">The selection.</param>
    /// <returns>A task.</returns>
    private async Task _OnSelectionAsync(ListSelection selection)
    {
        if (selection.Active is not long row)
        {
            _Selected = null;
            return;
        }

        GalleryRow[] one = new GalleryRow[1];
        _Selected = await _Rows.ReadAsync(row, one, CancellationToken.None).ConfigureAwait(true) == 1
            ? one[0]
            : null;
    }

    /// <summary>Enter or a double click on a row of the DetailsPanel card opens the row's details (the list reported
    /// the selection
    /// first, so the panel opens the row it was asked to).</summary>
    /// <returns>A task.</returns>
    private Task _OnEnterAsync() => _Details is { } details
        ? details.OpenAsync()
        : Task.CompletedTask;

    /// <summary>Shows a row number as a toast.</summary>
    /// <param name="number">The 1-based row.</param>
    /// <returns>A completed task.</returns>
    private ValueTask _ToastRow(long number)
    {
        _Toasts.Show(_T.Current.RowNumber(number), ToastKind.Info);
        return ValueTask.CompletedTask;
    }

    /// <summary>The four rows of the tooltip bound card, in this order: a text of exactly 600 characters (the tooltip
    /// shows it
    /// whole), one of 601 and one of 5,000 (the tooltip shows the first 600 and the note), and one of 13 short lines
    /// (the tooltip
    /// shows the first 12 and the note). Each row's copy is the whole text. Thread-safe: immutable after
    /// construction.</summary>
    /// <param name="messages">Where a throwing change handler is reported (the base contract of a row source).</param>
    /// <remarks>Sync: TooltipTests (the order and the lengths).</remarks>
    private sealed class TipBoundRows(IMessageSink messages) : RowSource<string>(messages)
    {
        /// <summary>The texts, built once: the rows never change.</summary>
        private static readonly string[] TooltipBoundTexts = [Words(600), Words(601), Words(5000), Lines(13)];

        /// <inheritdoc/>
        public override long Count => TooltipBoundTexts.Length;

        /// <inheritdoc/>
        public override long Generation => 1;

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(long first, Memory<string> buffer, CancellationToken cancellationToken)
        {
            // A read past the end copies nothing; first is in [0, Count) for every row the list asks for.
            if (first < 0 || first >= TooltipBoundTexts.Length)
            {
                return ValueTask.FromResult(0);
            }

            int count = (int)Math.Min(buffer.Length, TooltipBoundTexts.Length - first);
            TooltipBoundTexts.AsSpan((int)first, count).CopyTo(buffer.Span);
            return ValueTask.FromResult(count);
        }

        /// <summary>A text of exactly <paramref name="length"/> characters that names its length, then repeats a
        /// sentence.</summary>
        /// <param name="length">The length; larger than the leading words.</param>
        /// <returns>The text.</returns>
        internal static string Words(int length)
        {
            StringBuilder text = new(length + 64);
            _ = text.Append(CultureInfo.InvariantCulture, $"A text of {length:N0} characters: ");
            while (text.Length < length)
            {
                _ = text.Append("the tooltip shows at most 600 characters or 12 lines of it. ");
            }

            return text.ToString(0, length);
        }

        /// <summary>A text of <paramref name="count"/> short lines joined by line feeds.</summary>
        /// <param name="count">The number of lines.</param>
        /// <returns>The text.</returns>
        private static string Lines(int count)
        {
            StringBuilder text = new(count * 24);
            for (int line = 1; line <= count; line++)
            {
                if (line > 1)
                {
                    _ = text.Append('\n');
                }

                _ = text.Append(CultureInfo.InvariantCulture, $"Line {line} of {count} short lines");
            }

            return text.ToString();
        }
    }

    #endregion

    #region Entry list

    /// <summary>What a Gallery entry shows, in the window language: the states cycle running, done, failed by number; a
    /// complete
    /// entry has a second line and two facts, a bare one only its main line; every entry has the tools Restart and
    /// Remove, which run
    /// their command with the entry as the target. Entry 1 also shows every optional part of the main line and the
    /// progress: the badge
    /// of its target <c>entry:1</c>, the mark <c>new</c> with its tooltip, and a bar at 42 %; entry 2 shows a toned
    /// mark (the outcome
    /// <c>ok</c> in the done color), entry 4 the pulse of work without a known total.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The entry's view.</returns>
    /// <remarks>Perf: called by the entry list once per rendered row and render, so the tools are built for the
    /// rendered rows only.</remarks>
    private EntryView _EntryOf(GalleryEntry entry)
    {
        SampleTexts t = _T.Current;
        (EntryTone tone, string word) = _StateOf(entry.Number) switch
        {
            0 => (EntryTone.Running, t.EntryRunning),
            1 => (EntryTone.Done, t.EntryDone),
            _ => (EntryTone.Failed, t.EntryFailed),
        };
        Tool[] tools =
        [
            new("restart", t.EntryRestart, Icons.Rotate, t.EntryRestartTip, () => _RunEntryAsync(SampleEntryCommands.Restart,
                entry)),
            new("remove", t.EntryRemove, Icons.Delete, t.EntryRemoveTip, () => _RunEntryAsync(SampleEntryCommands.Remove,
                entry), destructive: true),
        ];
        if (entry.Bare)
        {
            return new EntryView(tone, word, t.EntryTitle(entry.Number), tools: tools);
        }

        // Display facts of the demo: a duration under ten minutes and a size under 1,000 KiB, derived from the number.
        string[] facts = [t.EntryElapsed(entry.Number * 7 % 600), t.EntrySize(entry.Number * 13 % 1000)];
        BaseTexts b = _BaseT.Current;
        switch (entry.Number)
        {
            // The first entry shows the optional parts: the badge of the target its tools use, the base's mark chip,
            // and a bar.
            case 1:
            {
                TargetInstanceId target = new(SampleEntryCommands.Kind, "1");
                EntryProgress progress = new(_ShownFraction, _ShownFraction.ToString("P0", CultureInfo
                    .InvariantCulture)); // "42 %"
                return new EntryView(tone, word, t.EntryTitle(entry.Number), t.EntryDetail(entry.Number), facts, tools,
                    target, b.ReturnedMark,
                    b.ReturnedMarkTip, progress: progress);
            }

            // A toned mark: an outcome word in its tone's color, as the Commands page shows outcomes.
            case 2:
                return new EntryView(tone, word, t.EntryTitle(entry.Number), t.EntryDetail(entry.Number), facts, tools,
                    mark: b.Word("ok"),
                    markTone: EntryTone.Done);

            // Work without a known total: the pulse with its words.
            case 4:
                return new EntryView(tone, word, t.EntryTitle(entry.Number), t.EntryDetail(entry.Number), facts, tools,
                    progress: new EntryProgress(null, b.NoTotal));

            default:
                return new EntryView(tone, word, t.EntryTitle(entry.Number), t.EntryDetail(entry.Number), facts, tools);
        }
    }

    /// <summary>The done part entry 1's bar shows (display value of the demo).</summary>
    private const double _ShownFraction = 0.42;

    /// <summary>The state of a Gallery entry by its number: 0 running, 1 done, 2 failed (the states cycle).</summary>
    /// <param name="number">The 1-based entry number.</param>
    /// <returns>0, 1, or 2.</returns>
    private static int _StateOf(long number) => (int)((number - 1) % 3);

    /// <summary>The <c>data-choice</c> values of the state chips, by state (<see cref="_StateOf"/>).</summary>
    private static readonly string[] _StateValues = ["running", "done", "failed"];

    /// <summary>The narrow bar's state chips with the counts of the entries that pass the text, in the window
    /// language.</summary>
    private IReadOnlyList<NarrowFacet> _NarrowFacets
    {
        get
        {
            SampleTexts t = _T.Current;
            IReadOnlyList<long> counts = _Entries.StateCounts;
            return
            [
                new NarrowFacet("state", _BaseT.Current.Column("state"),
                [
                    new NarrowChoice(_StateValues[0], t.EntryRunning, counts[0]),
                    new NarrowChoice(_StateValues[1], t.EntryDone, counts[1]),
                    new NarrowChoice(_StateValues[2], t.EntryFailed, counts[2]),
                ]),
            ];
        }
    }

    /// <summary>The empty text of the entry lists: how to clear the filter while it hides every entry, else how entries
    /// appear.</summary>
    /// <remarks>The sample has no lower-case plural for its entries; its label <c>Entries</c> names them in the
    /// sentence.</remarks>
    private string _EntriesEmptyText => _Entries.IsNarrowed
        ? _BaseT.Current.NoMatch(_T.Current.EntryListSize)
        : _T.Current.EntriesEmpty;

    /// <summary>Narrows both entry lists to the entries whose main line the bar's matcher matches and whose state chip
    /// is pressed.</summary>
    /// <param name="state">The narrowing of the bar.</param>
    private void _OnNarrow(NarrowState state)
    {
        bool[] states = new bool[_StateValues.Length];
        for (int index = 0; index < states.Length; index++)
        {
            states[index] = state.Has("state", _StateValues[index]);
        }

        _Entries.Narrow(state.Matcher, states, _T.Current.EntryTitle);
    }

    /// <summary>The fact tooltips of the entry lists: the duration's tooltip on the first fact, none on the size, in
    /// the window
    /// language; the same list instance until the language changes.</summary>
    private IReadOnlyList<string?> _FactTips
    {
        get
        {
            BaseTexts b = _BaseT.Current;
            if (!ReferenceEquals(_EntryFactTips.Texts, b))
            {
                _EntryFactTips = (b, [b.Column("duration"), null]);
            }

            return _EntryFactTips.Tips;
        }
    }

    /// <summary>The copy line of a Gallery entry: its main line in the window language.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The line.</returns>
    private string _EntryCopy(GalleryEntry entry) => _T.Current.EntryTitle(entry.Number);

    /// <summary>The row menu of a Gallery entry: Restart and Remove, which run the entry's tools' commands with the
    /// entry as the target.
    /// The card form of an entry list shows only an entry's Details tool, so a narrow list reaches these two through
    /// its card's More.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The two entries.</returns>
    private IReadOnlyList<ContextMenuEntry> _EntryMenu(GalleryEntry entry) =>
    [
        new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.EntryRestart),
            Local: () => new ValueTask(_RunEntryAsync(SampleEntryCommands.Restart, entry))),
        new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.EntryRemove),
            Local: () => new ValueTask(_RunEntryAsync(SampleEntryCommands.Remove, entry))),
    ];

    /// <summary>Takes the choice how many entries both lists hold; a value the choice does not offer changes
    /// nothing.</summary>
    /// <param name="args">The change; its value comes from the browser.</param>
    private void _OnEntrySize(ChangeEventArgs args)
    {
        long? count = (args.Value as string) switch
        {
            "none" => 0,
            "one" => 1,
            "two" => 2,
            "all" => GalleryEntries.AllCount,
            _ => null,
        };
        if (count is long chosen)
        {
            _Entries.SetCount(chosen);
        }
    }

    /// <summary>Runs an entry command with the entry as its target (origin ui); a refusal shows as a toast.</summary>
    /// <param name="command">The command.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>A task.</returns>
    /// <remarks>The target <c>entry:&lt;number&gt;</c> is added when a tool first uses it (an existing one is kept):
    /// 100,000 targets
    /// at start would fill the registry for a demo of which a person uses a few.</remarks>
    private async Task _RunEntryAsync(CommandDefinition<NoParameters, Done> command, GalleryEntry entry)
    {
        TargetInstanceId target = new(SampleEntryCommands.Kind, entry.Number.ToString(CultureInfo.InvariantCulture));
        _ = _Composition.Targets.TryAdd(target, out _);
        CommandResult<Done> result = await _Composition.Commands.RunAsync(command, new(), CommandOrigin.Ui,
            new CommandCallOptions(target.ToString()), CancellationToken.None).ConfigureAwait(true);
        if (!result.IsOk)
        {
            _Toasts.Show(result.Error.Message, ToastKind.Error);
        }
    }

    /// <summary>One entry of the Gallery's entry list.</summary>
    /// <param name="Number">The 1-based number.</param>
    /// <param name="Bare">Whether the entry shows its main line only (no second line, no facts).</param>
    private sealed record GalleryEntry(long Number, bool Bare);

    /// <summary>The entries of the Gallery's entry lists: <see cref="AllCount"/> at start, or none, one, or two by the
    /// size choice; with
    /// two, the second is bare. Entries are made when read, so no array of 100,000 exists until a narrowing needs the
    /// numbers of the
    /// matching entries. Thread-safe: the total, the generation, the narrowed numbers, and the state counts are
    /// published together as
    /// one immutable snapshot; writers take a short lock, readers read the snapshot.</summary>
    /// <param name="messages">Where a throwing change handler is reported (the base contract of a row source).</param>
    private sealed class GalleryEntries(IMessageSink messages) : RowSource<GalleryEntry>(messages)
    {
        /// <summary>The entries of the choice All.</summary>
        internal const long AllCount = 100_000;

        /// <summary>Serializes the writers (two windows may choose at once); held only to build the next
        /// snapshot.</summary>
        private readonly Lock _Gate = new();

        /// <summary>The text matcher of the filter bar; null when the text hides nothing. Written under
        /// <see cref="_Gate"/>.</summary>
        private TextMatcher? _Matcher;

        /// <summary>The pressed state chips by state (<see cref="_StateOf"/>); none pressed narrows nothing. Written
        /// under
        /// <see cref="_Gate"/>.</summary>
        private bool[] _States = new bool[3];

        /// <summary>The main line of an entry in the window language, which the text narrows; set with the first
        /// narrowing.</summary>
        private Func<long, string>? _Title;

        /// <summary>The entries now.</summary>
        private Snapshot _Now = new(AllCount, 1, null, _AllCounts(AllCount));

        /// <inheritdoc/>
        public override long Count => Volatile.Read(ref _Now).Count;

        /// <inheritdoc/>
        public override long Generation => Volatile.Read(ref _Now).Generation;

        /// <summary>The entries before the narrowing (the size choice).</summary>
        internal long Total => Volatile.Read(ref _Now).Total;

        /// <summary>How many entries the narrowing hides; 0 while nothing is narrowed.</summary>
        internal long Hidden => Volatile.Read(ref _Now) is { Rows: { } rows } now
            ? now.Total - rows.Length
            : 0;

        /// <summary>Whether a narrowing is active.</summary>
        internal bool IsNarrowed => Volatile.Read(ref _Now).Rows is not null;

        /// <summary>The entries per state (running, done, failed) that pass the narrowing text.</summary>
        internal IReadOnlyList<long> StateCounts => Volatile.Read(ref _Now).StateCounts;

        /// <summary>Replaces the entries by <paramref name="count"/> new ones, keeps the narrowing, and tells the
        /// lists.</summary>
        /// <param name="count">0, 1, 2, or <see cref="AllCount"/>.</param>
        internal void SetCount(long count)
        {
            Snapshot next;
            lock (_Gate)
            {
                next = _Build(count, _Now.Generation + 1);
                Volatile.Write(ref _Now, next);
            }

            RaiseChanged(new RowSourceChange(next.Count, next.Generation, true));
        }

        /// <summary>Narrows the entries to those whose main line <paramref name="matcher"/> matches (the filter bar's
        /// mode) and whose state
        /// chip is pressed (any state while none is), and tells the lists.</summary>
        /// <param name="matcher">The text matcher of the filter bar (<see cref="NarrowState.Matcher"/>); null when the
        /// text hides nothing.</param>
        /// <param name="states">The pressed state chips by state (<see cref="_StateOf"/>); copied.</param>
        /// <param name="title">The main line of an entry in the window language.</param>
        /// <remarks>Cost: O(entries) once per narrowing change (the bar waits for 150 ms of quiet after typing), with
        /// one main line
        /// per entry while a text narrows: a demonstration of the bar, not of a narrowed source; the base pages keep
        /// reused buffers.</remarks>
        internal void Narrow(TextMatcher? matcher, bool[] states, Func<long, string> title)
        {
            Snapshot next;
            lock (_Gate)
            {
                _Matcher = matcher;
                _States = [.. states];
                _Title = title;
                next = _Build(_Now.Total, _Now.Generation + 1);
                Volatile.Write(ref _Now, next);
            }

            RaiseChanged(new RowSourceChange(next.Count, next.Generation, true));
        }

        /// <summary>The snapshot of <paramref name="total"/> entries under the narrowing now; called under
        /// <see cref="_Gate"/>.</summary>
        /// <param name="total">The entries before the narrowing.</param>
        /// <param name="generation">The new generation.</param>
        /// <returns>The snapshot: without narrowing no numbers and the counts by arithmetic; else one pass that counts
        /// each state's
        /// entries passing the text and keeps the numbers that also pass the state chips.</returns>
        private Snapshot _Build(long total, long generation)
        {
            bool anyState = Array.IndexOf(_States, true) >= 0;
            if (_Matcher is null && !anyState)
            {
                return new Snapshot(total, generation, null, _AllCounts(total));
            }

            long[] counts = new long[3];
            List<int> rows = [];
            for (long number = 1; number <= total; number++)
            {
                int state = _StateOf(number);
                if (_Matcher is { } matcher && _Title is { } title && !matcher.Matches(title(number)))
                {
                    continue;
                }

                counts[state]++;
                if (!anyState || _States[state])
                {
                    rows.Add((int)number); // At most AllCount, so the number fits an int.
                }
            }

            return new Snapshot(total, generation, [.. rows], counts);
        }

        /// <summary>The entries per state of <paramref name="total"/> entries without narrowing: the states cycle from
        /// running.</summary>
        /// <param name="total">The entries.</param>
        /// <returns>The counts of running, done, and failed.</returns>
        private static long[] _AllCounts(long total) => [(total + 2) / 3, (total + 1) / 3, total / 3];

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(long first, Memory<GalleryEntry> buffer,
            CancellationToken cancellationToken)
        {
            // A read past the end copies nothing; first is in [0, Count) for every row the list asks for.
            Snapshot now = Volatile.Read(ref _Now);
            if (first < 0 || first >= now.Count)
            {
                return ValueTask.FromResult(0);
            }

            int count = (int)Math.Min(buffer.Length, now.Count - first);
            Span<GalleryEntry> span = buffer.Span;
            for (int index = 0; index < count; index++)
            {
                long number = now.Rows is { } rows
                    ? rows[first + index]
                    : first + index + 1;
                span[index] = new GalleryEntry(number, now.Total == 2 && number == 2);
            }

            return ValueTask.FromResult(count);
        }

        /// <inheritdoc/>
        public override bool TryFind(GalleryEntry item, out long row)
        {
            ArgumentNullException.ThrowIfNull(item);
            Snapshot now = Volatile.Read(ref _Now);

            // The narrowed numbers ascend, so a binary search finds the row of a number; without narrowing the row is
            // the number - 1.
            if (now.Rows is { } rows)
            {
                int found = item.Number is >= 1 and <= AllCount
                    ? Array.BinarySearch(rows, (int)item.Number)
                    : -1;
                row = found >= 0
                    ? found
                    : -1;
                return row >= 0;
            }

            row = item.Number >= 1 && item.Number <= now.Total
                ? item.Number - 1
                : -1;
            return row >= 0;
        }

        /// <summary>The entries of one generation.</summary>
        /// <param name="Total">The entries before the narrowing.</param>
        /// <param name="Generation">+1 on every replace.</param>
        /// <param name="Rows">The ascending numbers of the entries that pass the narrowing, or null while nothing is
        /// narrowed.</param>
        /// <param name="StateCounts">The entries per state that pass the narrowing text; never changed after
        /// construction.</param>
        private sealed record Snapshot(long Total, long Generation, int[]? Rows, long[] StateCounts)
        {
            /// <summary>The entries the lists show.</summary>
            public long Count => Rows?.Length
                ?? Total;
        }
    }

    #endregion

    #region Data palette

    /// <summary>The sentences of the base's muted check for the palette colors whose dark value misses a bound against
    /// the dark panel,
    /// joined by a space; null when every color is muted (the card then reads <see cref="SampleTexts.AllMuted"/>).
    /// Computed once: the
    /// palette is constant.</summary>
    private static readonly string? _PaletteProblems = _CheckPalette();

    /// <summary>The channel spread of a palette color's dark value, as the card shows it.</summary>
    /// <param name="color">The palette color.</param>
    /// <returns>The whole number; empty for a value that is no color (the base's values always are).</returns>
    private static string _SpreadText(NetworkInspector.BaseApp.Styling.PaletteColor color) =>
        NetworkInspector.BaseApp.Styling.PaletteColors.ChannelSpread(color.Dark)?.ToString(CultureInfo.InvariantCulture)
            ?? string.Empty;

    /// <summary>The contrast of a palette color's dark value to the dark panel, as the card shows it.</summary>
    /// <param name="color">The palette color.</param>
    /// <returns>The ratio with two decimals (display only; the check compares unrounded); empty for a value that is no
    /// color.</returns>
    private static string _ContrastText(NetworkInspector.BaseApp.Styling.PaletteColor color) =>
        NetworkInspector.BaseApp.Styling.PaletteColors.Contrast(color.Dark, NetworkInspector.BaseApp.Styling
            .PaletteColors.DarkPanel)
            ?.ToString("F2", CultureInfo.InvariantCulture)
            ?? string.Empty;

    /// <summary>The verdict line of the palette card in the window language: <see cref="SampleTexts.AllMuted"/>, or the
    /// sentences of
    /// the colors that miss a bound (the base's check answers in English).</summary>
    private string _PaletteVerdict => _PaletteProblems
        ?? _T.Current.AllMuted;

    /// <summary>Runs <see cref="NetworkInspector.BaseApp.Styling.PaletteColors.CheckMuted"/> on each palette
    /// color.</summary>
    /// <returns>The joined sentences, or null when every color is muted.</returns>
    private static string? _CheckPalette()
    {
        List<string> problems = [];
        foreach (NetworkInspector.BaseApp.Styling.PaletteColor color in NetworkInspector.BaseApp.Styling.PaletteColors
            .All)
        {
            string? problem = NetworkInspector.BaseApp.Styling.PaletteColors.CheckMuted(color.Dark,
                NetworkInspector.BaseApp.Styling.PaletteColors.DarkPanel);
            if (problem is not null)
            {
                problems.Add(problem);
            }
        }

        return problems.Count == 0
            ? null
            : string.Join(' ', problems);
    }

    #endregion

    #region Icon catalog

    /// <summary>
    /// The test hook of each row's Copy name button. Sync: IconCatalogPageTests (data-test=icon-copy).
    /// </summary>
    private static readonly IReadOnlyDictionary<string, object> _CopyNameHook = new Dictionary<string, object>(
        StringComparer.Ordinal)
    {
        ["data-test"] = "icon-copy",
    };

    /// <summary>The window's script runtime (the base's clipboard module).</summary>
    [Inject]
    private IJSRuntime _Js { get; set; } = null!;

    /// <summary>The search text of the icon card, as typed; empty lists every icon.</summary>
    private string _IconSearch = string.Empty;

    /// <summary>The icons the card lists: those whose name holds the search text.</summary>
    private IconRows _IconRows = null!;

    /// <summary>The search text changed: the card lists the matching icons and names their count.</summary>
    private void _OnIconSearch() => _IconRows.Search(_IconSearch);

    /// <summary>Copies an icon's name through the base's one clipboard module and shows a toast.</summary>
    /// <param name="name">The icon name.</param>
    /// <returns>A task.</returns>
    private async Task _CopyIconNameAsync(string name)
    {
        await using IJSObjectReference clipboard = await _Js.InvokeAsync<IJSObjectReference>("import", "./_content/NetworkInspector.BaseApp/clipboard.js")
            .ConfigureAwait(true);
        bool copied = await clipboard.InvokeAsync<bool>("writeText", name).ConfigureAwait(true);
        _Toasts.Show(copied
            ? _T.Current.Copied
            : _T.Current.CopyRefused, copied
            ? ToastKind.Success
            : ToastKind.Warning);
    }

    /// <summary>The icons of the bundled set (<see cref="Icons.Names"/>, in ordinal order) whose name holds a search
    /// text, as rows of
    /// the icon card's list.</summary>
    /// <param name="messages">Where a throwing change handler is reported (the base contract of a row source).</param>
    /// <remarks>Thread safety: one window's page writes it on its dispatcher; the list reads the immutable snapshot
    /// published with
    /// <see cref="Volatile"/>, so a read never sees half a search.</remarks>
    internal sealed class IconRows(IMessageSink messages) : RowSource<string>(messages)
    {
        /// <summary>The names of one search and the generation that tells the lists the rows were replaced.</summary>
        /// <param name="Names">The matching names, in ordinal order.</param>
        /// <param name="Generation">1 for the first snapshot, one more for each search.</param>
        private sealed record Snapshot(ImmutableArray<string> Names, long Generation);

        /// <summary>The rows now: every icon until the first search.</summary>
        private Snapshot _Now = new(Icons.Names, 1);

        /// <inheritdoc/>
        public override long Count => Volatile.Read(ref _Now).Names.Length;

        /// <inheritdoc/>
        public override long Generation => Volatile.Read(ref _Now).Generation;

        /// <summary>Keeps the icons whose name holds <paramref name="text"/> (trimmed, ignoring case: names are
        /// lower-case, a person may
        /// type <c>Plug</c>); an empty text keeps every icon. Tells the lists the rows were replaced.</summary>
        /// <param name="text">The search text; null counts as empty.</param>
        /// <remarks>Cost: one pass over about 2,400 names and one new array per change of the text, not per
        /// render.</remarks>
        internal void Search(string? text)
        {
            string part = (text ?? string.Empty).Trim();
            ImmutableArray<string> all = Icons.Names;
            ImmutableArray<string> names = all;
            if (part.Length > 0)
            {
                ImmutableArray<string>.Builder matches = ImmutableArray.CreateBuilder<string>();
                foreach (string name in all)
                {
                    if (name.Contains(part, StringComparison.OrdinalIgnoreCase))
                    {
                        matches.Add(name);
                    }
                }

                names = matches.ToImmutable();
            }

            Snapshot next = new(names, Volatile.Read(ref _Now).Generation + 1);
            Volatile.Write(ref _Now, next);
            RaiseChanged(new RowSourceChange(next.Names.Length, next.Generation, true));
        }

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(long first, Memory<string> buffer, CancellationToken cancellationToken)
        {
            // A read past the end copies nothing; the list asks for rows in [0, Count) of the snapshot it last saw.
            ImmutableArray<string> names = Volatile.Read(ref _Now).Names;
            if (first < 0 || first >= names.Length)
            {
                return ValueTask.FromResult(0);
            }

            int count = (int)Math.Min(buffer.Length, names.Length - first);
            names.AsSpan((int)first, count).CopyTo(buffer.Span);
            return ValueTask.FromResult(count);
        }
    }

    #endregion

    #region Context menu and popups

    /// <summary>The entries of the ContextMenu card's target: the long value the target stands for as a wrapping text
    /// block, then
    /// reset the counter (a command) and show the counter as a toast (local).</summary>
    /// <returns>The entries; the text block is resolved in the window language when the menu opens.</returns>
    /// <remarks>Sync: ContextMenuPartsTests (data-test=gallery-target, the text block).</remarks>
    private IReadOnlyList<ContextMenuEntry> _ContextEntries() =>
    [
        new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.EntryExpanded(1))) { TextBlock = _T.Current
            .EntryExpanded(1) },
        new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.ResetCounter), CommandName: SampleCommands
            .CounterReset.Name),
        new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.ShowRowNumber), Local: () => _ToastRow(1)),
    ];

    /// <summary>Opens the base confirm popup with the stack demo's texts.</summary>
    /// <returns>A task.</returns>
    private Task _OpenConfirmAsync()
    {
        SampleTexts t = _T.Current;
        ConfirmParameters confirm = new(t.StackConfirmTitle, t.StackConfirmStatement, t.StackConfirm, t.StackCancel,
            Destructive: false);
        return _OpenAsync(BasePopups.Confirm.Id, JsonSerializer.SerializeToElement(confirm, BaseJson.Options));
    }

    /// <summary>Opens the sample's New counter form (an option form) with its declared defaults.</summary>
    /// <returns>A task.</returns>
    private Task _OpenFormAsync() =>
        _OpenAsync(SamplePopups.NewCounter.Popup.Id, JsonSerializer.SerializeToElement<OptionFormParameters>(new(),
            BaseJson.Options));

    /// <summary>Opens the base file browser to open a file.</summary>
    /// <returns>A task.</returns>
    private Task _OpenBrowserAsync() =>
        _OpenAsync(BasePopups.FileBrowser.Id, JsonSerializer.SerializeToElement(new FileBrowserParameters(
            FileBrowserMode.Open), BaseJson.Options));

    /// <summary>Opens a popup on this page with <c>ui.popup.open</c> (origin ui); a refusal shows as a toast.</summary>
    /// <param name="type">The popup type id.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <returns>A task.</returns>
    private async Task _OpenAsync(string type, JsonElement parameters)
    {
        CommandResult<PopupOpened> opened = await _Composition.Commands.RunAsync(PopupCommands.Open,
            new PopupOpenParameters(type, parameters),
            CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true);
        if (!opened.IsOk)
        {
            _Toasts.Show(opened.Error.Message, ToastKind.Error);
        }
    }

    #endregion
}
