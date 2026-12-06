// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages;

/// <summary>The base page Messages: the message list newest first by arrival as an entry list (a repeat raises count
/// and latest
/// arrival in place), one entry per message with its type as stripe and word, the text over its source, the instance
/// badge, the mark
/// <c>new</c> of a message that arrived again after a delete, the count and <c>first · latest</c>, and More with Copy
/// and Delete; a hint
/// line, Copy all, and Clear all in two presses in the head; every field of the selected message with its exception and
/// stack trace in a
/// panel at the bottom (<see cref="DetailsPanel{TItem}"/>: Enter, a double click, the Details tool, or Details in the
/// row menu opens it);
/// the note of entries the ring removed, and the seen mark that clears the menu badge; a narrow bar above the hint
/// narrows the list by
/// a literal text (text, source, exception) and by chips with counts (type, source, instance), shows how many entries
/// it hides, and
/// says so when it hides every entry. Each entry stands for the subject <c>message:{id}</c>: its menu holds the actions
/// that the
/// application and plugins define for messages.</summary>
/// <remarks>Perf: the rows come from an O(1) view of the message ring (<see cref="MessageRowSource"/>), so a flood
/// costs the shown
/// rows; a narrowing costs one scan of the ring per change of the list or of the narrowing
/// (<see cref="MessageRowSource.Refresh"/>);
/// one coalescer turns any message rate into at most ten refreshes per second, a timer adds one refresh signal every
/// half second
/// while the window is visible (the hub notifies a repeat only at the powers of two, so a count would otherwise stay
/// behind), and the
/// seen mark runs at most once per second. Every action is a command with origin Ui (<c>messages.delete</c>,
/// <c>messages.clear</c>,
/// <c>messages.markSeen</c>). Render mode: its parent's (Interactive Server in the shell). Not thread-safe: the
/// renderer calls it on the
/// window's dispatcher; only the refresh timer runs on a pool thread and touches nothing but the coalescer.
/// Architecture: docs/architecture.md § BaseApp (Base page flows). Sync: README § Base pages (Messages).</remarks>
public partial class MessagesPage : IDisposable
{
    #region Services and state

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>Runs commands with origin Ui.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The window's script calls (copy).</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The window's toasts.</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>The window's view state (visibility).</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The display zone.</summary>
    [Inject]
    private DisplayZone _Zone { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change; the language of the instance names in the
    /// details).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The rows.</summary>
    private MessageRowSource _Source = null!;

    /// <summary>Follows the hub.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The selected entry, or null.</summary>
    private MessageEntry? _Selected;

    /// <summary>The details panel of the selected entry.</summary>
    private DetailsPanel<MessageEntry>? _Details;

    /// <summary>The entry list (Details in an entry's menu selects its row through it).</summary>
    private EntryList<MessageEntry>? _List;

    /// <summary>Whether the selected entry left the list (deleted by anyone, removed by the ring) while it was
    /// selected; the open panel
    /// then says so instead of showing another entry. Cleared by the next selection or open.</summary>
    private bool _SelectedGone;

    /// <summary>Whether the details panel is open in this window (the Details tool's pressed state).</summary>
    private bool _DetailsOpen;

    /// <summary>When the seen mark ran last.</summary>
    private DateTimeOffset _LastSeen = DateTimeOffset.MinValue;

    /// <summary>1 while a trailing refresh is scheduled for a throttled seen mark (Interlocked).</summary>
    private int _Trailing;

    /// <summary>Ends the trailing wait and the refresh timer when the page goes away.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>The token of <see cref="_Stop"/>, taken once at construction.</summary>
    /// <remarks>Why: a refresh can still arrive after <see cref="Dispose"/> (a coalescer timer callback already running
    /// when it is
    /// disposed), and <see cref="CancellationTokenSource.Token"/> throws on a disposed source, which would fault an
    /// unawaited task.
    /// The copy stays readable after the dispose, and Dispose cancels before it disposes, so every later wait ends as
    /// cancelled.</remarks>
    private readonly CancellationToken _StopToken;

    /// <summary>Creates the page and takes the stop token.</summary>
    public MessagesPage() => _StopToken = _Stop.Token;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The counts now.</summary>
    private MessageCounts _Counts => _Composition.Messages.Counts;

    /// <summary>The ceiling of <c>messages.entries</c> for the removed note.</summary>
    private long _Keep =>
        _Composition.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits.MessagesEntries.Key)!
            .Ceiling; // Non-null: core limit.

    /// <inheritdoc/>
    /// <remarks>Disarms Clear all, so an armed clear never waits on a page shown again later, and stops the refresh
    /// timer, the
    /// trailing wait, and the hub subscription.</remarks>
    public void Dispose()
    {
        _ClearState?.Clear.Disarm();
        _Composition.Messages.Changed -= _OnChanged;
        _Stop.Cancel();
        _Refresh?.Dispose();
        _Stop.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        // The first scan counts the chips before the first render, so the narrow bar's restore finds the values it may
        // keep.
        _Source = new MessageRowSource(_Composition.Messages);
        _Source.Refresh();

        // The panel restores its open state of this window; the tool starts with the same state.
        _DetailsOpen = _Session.IsDetailsOpen(BasePages.MessagesId);
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Refresh is not null)
        {
            return;
        }

        _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_OnRefreshAsync), 10, _Session,
            _Composition.Messages);
        _Composition.Messages.Changed += _OnChanged;
        _ = _KeepCountsCurrentAsync(_StopToken);
        await _MarkSeenAsync().ConfigureAwait(true);
    }

    #endregion

    #region Top row

    /// <summary>The top row's tools, built per render in the window language: Details opens or closes the details of
    /// the selected
    /// entry; Copy all copies every message, one line each; Clear all clears every message in two presses (and Cancel
    /// while it is
    /// armed). Copy all and Clear all are disabled with <c>No messages</c> while the list is empty. Both act on every
    /// message, also
    /// while a narrowing hides some, so they count the rows before the narrowing
    /// (<see cref="MessageRowSource.Total"/>).
    /// Sync: the UI
    /// tests (data-tool=details, messages-copy-all, messages-clear, messages-clear-cancel).</summary>
    private IReadOnlyList<Tool> _Tools =>
    [
        DetailsPageRules.DetailsTool(_T, _DetailsOpen, _Selected is not null, _ToggleDetailsAsync),
        new("messages-copy-all", _T.CopyAllMessages, Icons.Copy, _T.CopyAllMessagesTip, _CopyAllAsync, state: () => _Disabled(
            _EmptyReason)),
        .. _Clear.Tools(_Source.Total),
    ];

    /// <summary>Why Copy all is disabled, or null while the list holds an entry (narrowed or not).</summary>
    private string? _EmptyReason => _Source.Total == 0
        ? _T.NoMessages
        : null;

    /// <summary>The state of a tool that is disabled while it has a reason.</summary>
    /// <param name="reason">Why it does nothing now, or null while it is enabled.</param>
    /// <returns>The state.</returns>
    private static ToolState _Disabled(string? reason) => new(reason is null, reason);

    /// <summary>The two-press Clear all of the texts it was built with, or null before the first render.</summary>
    private (BaseTexts Texts, ArmedClear Clear)? _ClearState;

    /// <summary>The two-press Clear all in the window language; a language change builds a new one, which starts
    /// disarmed (its texts
    /// are taken at construction).</summary>
    private ArmedClear _Clear
    {
        get
        {
            BaseTexts t = _T;
            if (_ClearState is not { } state || !ReferenceEquals(state.Texts, t))
            {
                state = (t, new ArmedClear("messages-clear", t.ClearAll, t.ClearMessagesIdle, t.ClearMessagesArmed, t.Cancel,
                    t.ClearCancelTip, t.NoMessages, _ClearNowAsync, StateHasChanged));
                _ClearState = state;
            }

            return state.Clear;
        }
    }

    /// <summary>The second press of Clear all: clears every entry with <c>messages.clear</c> (confirmed by the two
    /// presses, so no popup)
    /// and drops the selection.</summary>
    /// <returns>A task.</returns>
    private async Task _ClearNowAsync()
    {
        _ = await _Commands.RunAsync(MessageCommands.Clear.Name, confirm: true).ConfigureAwait(true);
        _Selected = null;
    }

    /// <summary>Copy all: every message of the current view, newest first, one copy line each, in one clipboard write;
    /// a toast names
    /// how many lines were copied, or that the browser refused.</summary>
    /// <returns>A task.</returns>
    private async Task _CopyAllAsync()
    {
        string text = CopyAllOf(_Composition.Messages.View(), _T, _Zone.Zone, out long lines);
        if (lines == 0)
        {
            return;
        }

        bool copied = await _Script.CopyTextAsync(text).ConfigureAwait(true);
        _Toasts.Show(copied
            ? _T.CopiedLines(lines)
            : _T.ClipboardWriteFailed, copied
            ? ToastKind.Success
            : ToastKind.Warning);
    }

    /// <summary>The rows read per step of <see cref="CopyAllOf"/>.</summary>
    private const int _CopyChunk = 256;

    /// <summary>The text of Copy all: the copy line of every row of <paramref name="view"/>, newest first, joined by
    /// <c>\n</c>.</summary>
    /// <param name="view">The view to copy.</param>
    /// <param name="t">The texts of the window language (the type words).</param>
    /// <param name="zone">The display zone of the times.</param>
    /// <param name="lines">The number of lines in the text; 0 for an empty view.</param>
    /// <returns>The text; empty for an empty view.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="t"/> or <paramref name="zone"/> is null.</exception>
    /// <remarks>Cost: one pass over the view in reads of <see cref="_CopyChunk"/> rows into one reused buffer, so the
    /// entries of one
    /// step are the only ones alive besides the text. The read stops at the first row the ring overwrote since the view
    /// was taken, as
    /// <see cref="MessageView.Read"/> does. The text grows with the list (at most <c>messages.entries</c> lines, each
    /// text at most
    /// <c>messages.textSize</c>): the person asked for all of it.</remarks>
    internal static string CopyAllOf(MessageView view, BaseTexts t, TimeZoneInfo zone, out long lines)
    {
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(zone);
        StringBuilder text = new();
        MessageEntry[] chunk = new MessageEntry[_CopyChunk];
        long row = 0;
        while (row < view.Count)
        {
            // A read that returns nothing reached a row the ring replaced since the view was taken: the rest is gone
            // too.
            int read = view.Read(row, chunk);
            if (read == 0)
            {
                break;
            }

            for (int index = 0; index < read; index++)
            {
                if (row + index > 0)
                {
                    _ = text.Append('\n');
                }

                _ = text.Append(CopyLineOf(chunk[index], t, zone));
            }

            row += read;
        }

        lines = row;
        return text.ToString();
    }

    #endregion

    #region Entries

    /// <summary>The fact tooltips and names of the list in the language they were built in: no tooltip on the count
    /// (its name
    /// <c>Count</c> is its tooltip), <c>First · latest arrival</c> on the arrivals; the names <c>Count</c> and
    /// <c>First · latest</c>;
    /// the table with the headings <c>Type</c> and <c>Message</c>.</summary>
    private (BaseTexts Texts, IReadOnlyList<string?> Tips, IReadOnlyList<string> Names,
        EntryTable Table)? _FactTextsState;

    /// <summary>The fact tooltips, names, and table in the window language; the same instances until the language
    /// changes, so the list
    /// builds its root attribute and its column style once per language (<see cref="EntryList{TItem}.FactTips"/>,
    /// <see cref="EntryList{TItem}.FactNames"/>, <see cref="EntryList{TItem}.Table"/>).</summary>
    /// <remarks>The state column is titled <c>Type</c>, because a message's state word is its type. The widths in rem:
    /// the count 5,
    /// the two arrival times 11. Sync: the fact order of <see cref="EntryOf"/> (count, arrivals).</remarks>
    private (BaseTexts Texts, IReadOnlyList<string?> Tips, IReadOnlyList<string> Names, EntryTable Table) _FactTexts
    {
        get
        {
            BaseTexts t = _T;
            if (_FactTextsState is not { } state || !ReferenceEquals(state.Texts, t))
            {
                state = (t, [null, t.ArrivalTip], [t.FactNameCount, t.FactNameArrivals], new EntryTable(t.Column("type"), t
                    .Column("message"), [5, 11]));
                _FactTextsState = state;
            }

            return state;
        }
    }

    /// <summary>The table form of the list in the window language (<see cref="_FactTexts"/>): Type, Message, Count,
    /// First · latest.</summary>
    private EntryTable _Table => _FactTexts.Table;

    /// <summary>The fact tooltips in the window language (<see cref="_FactTexts"/>).</summary>
    private IReadOnlyList<string?> _FactTips => _FactTexts.Tips;

    /// <summary>The fact names in the window language (<see cref="_FactTexts"/>).</summary>
    private IReadOnlyList<string> _FactNames => _FactTexts.Names;

    /// <summary>What an entry shows, without tools: its actions (the list's Copy, Delete, Details) live in its row menu
    /// only, which its
    /// More opens (<see cref="RowMenuOf"/>).</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The entry's view.</returns>
    /// <remarks>Perf: called by the list once per rendered row and render; no tool is built per row.</remarks>
    private EntryView _EntryOf(MessageEntry entry) => EntryOf(entry, _T, _Zone.Zone, [], TimeProvider.System
        .GetUtcNow());

    /// <summary>What an entry shows: its tone and type word, the text over the source, the instance badge, the mark
    /// <c>new</c> of an
    /// entry that returned after a delete, the count and the arrivals as facts, and the given tools.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="zone">The display zone of the times.</param>
    /// <param name="tools">The entry's tools.</param>
    /// <param name="now">The current instant of this render: an arrival on its local day shows its time of day only
    /// (<see cref="DisplayFormat.TimeOfDayOrFull"/>); null shows date and time.</param>
    /// <returns>The view.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>A text of only white space shows <see cref="DetailsField.Absent"/> as its main line, because an entry
    /// needs a
    /// readable main line (the hub accepts any text). An instance text that is no <c>kind:instance</c> shows no
    /// badge.</remarks>
    internal static EntryView EntryOf(MessageEntry entry, BaseTexts t, TimeZoneInfo zone, IReadOnlyList<Tool> tools,
        DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(tools);
        string title = string.IsNullOrWhiteSpace(entry.Text)
            ? DetailsField.Absent
            : entry.Text;
        string? mark = entry.Returned
            ? t.ReturnedMark
            : null;
        string? markTip = entry.Returned
            ? t.ReturnedMarkTip
            : null;
        return new EntryView(ToneOf(entry.Type), _TypeWordOf(t, entry.Type), title, entry.Source,
            [DisplayFormat.Count(entry.Count), ArrivalOf(entry, zone, now)], tools, InstanceOf(entry.Instance), mark,
                markTip);
    }

    /// <summary>The tone of a type: Error is failed, Warning is warning, Info is info.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The tone; an undeclared type value counts as info.</returns>
    internal static EntryTone ToneOf(MessageType type) => type switch
    {
        MessageType.Error => EntryTone.Failed,
        MessageType.Warning => EntryTone.Warning,
        _ => EntryTone.Info,
    };

    /// <summary>The arrival fact of an entry: the first arrival alone when it is the latest too, else
    /// <c>first · latest</c>; each
    /// time of the current local day as its time of day only (<c>19:10:58 · 19:10:59</c>), an older one with its
    /// date.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="zone">The display zone.</param>
    /// <param name="now">The current instant that decides the current local day; null shows every time with its
    /// date.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>The instants are compared, not their shown texts: two arrivals within the same second still show both
    /// times, so a
    /// repeated message never looks like a single one. The details and the copy lines keep date and time.</remarks>
    internal static string ArrivalOf(MessageEntry entry, TimeZoneInfo zone, DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(zone);
        string first = _EntryTime(entry.First, zone, now);
        return entry.First == entry.Last
            ? first
            : Invariant($"{first} · {_EntryTime(entry.Last, zone, now)}");
    }

    /// <summary>A time of an entry's facts: of the current local day as time of day, else with its date.</summary>
    /// <param name="time">The instant.</param>
    /// <param name="zone">The display zone.</param>
    /// <param name="now">The current instant, or null for date and time always.</param>
    /// <returns>The text.</returns>
    private static string _EntryTime(DateTimeOffset time, TimeZoneInfo zone, DateTimeOffset? now) => now is { } today
        ? DisplayFormat.TimeOfDayOrFull(time, zone, today)
        : DisplayFormat.Time(time, zone);

    /// <summary>The instance of an entry as its badge shows it.</summary>
    /// <param name="instance">The entry's instance text, <c>kind:instance</c>, or null.</param>
    /// <returns>The instance, or null for none or a text that is no <c>kind:instance</c>.</returns>
    internal static TargetInstanceId? InstanceOf(string? instance) =>
        instance is not null && TargetInstanceId.TryParse(instance, out TargetInstanceId id, out _)
            ? id
            : null;

    /// <summary>The type word of an entry in a language.</summary>
    /// <param name="t">The texts.</param>
    /// <param name="type">The type.</param>
    /// <returns>The word.</returns>
    private static string _TypeWordOf(BaseTexts t, MessageType type) => t.Word(type.ToString().ToLowerInvariant());

    /// <summary>The stable key of an entry: its id, the value of its subject.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The id as invariant text.</returns>
    internal static string KeyOf(MessageEntry entry) => entry.Id.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>The copy line of an entry in the window language (the list's Copy, which the entry's menu
    /// offers).</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The line.</returns>
    private string _CopyLine(MessageEntry entry) => CopyLineOf(entry, _T, _Zone.Zone);

    /// <summary>The copy line of an entry: type, count, first, last, source, text, tab-separated.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="t">The texts of the type word.</param>
    /// <param name="zone">The display zone of the times.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static string CopyLineOf(MessageEntry entry, BaseTexts t, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(zone);
        return string.Join('\t', _TypeWordOf(t, entry.Type), DisplayFormat.Count(entry.Count), DisplayFormat.Time(entry
            .First, zone),
            DisplayFormat.Time(entry.Last, zone), entry.Source, entry.Text);
    }

    /// <summary>Delete in the entry's menu: <c>messages.delete</c>; a deleted entry is no longer the selected one, and
    /// a toast says that
    /// the next equal message starts a new entry (a refusal shows its own sentence instead).</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>A task.</returns>
    private async ValueTask _DeleteEntryAsync(MessageEntry entry)
    {
        JsonCommandAnswer answer = await _Commands.RunAsync(MessageCommands.Delete.Name, JsonSerializer.Serialize(
            new { id = entry.Id.Value }))
            .ConfigureAwait(true);
        if (!answer.Ok)
        {
            return;
        }

        if (_Selected?.Id == entry.Id)
        {
            _Selected = null;
        }

        _Toasts.Show(_T.MessageDeleted, ToastKind.Success);
    }

    #endregion

    #region Narrowing

    /// <summary>
    /// The facet id of the type chips. Sync: the UI tests (NarrowingTests, <c>data-facet='type'</c>).
    /// </summary>
    internal const string TypeFacet = "type";

    /// <summary>
    /// The facet id of the source chips. Sync: the UI tests (NarrowingTests, <c>data-facet='source'</c>).
    /// </summary>
    internal const string SourceFacet = "source";

    /// <summary>
    /// The facet id of the instance chips. Sync: the UI tests (NarrowingTests, <c>data-facet='instance'</c>).
    /// </summary>
    internal const string InstanceFacet = "instance";

    /// <summary>The types in the order of their chips.</summary>
    private static readonly MessageType[] _ChipTypes = [MessageType.Error, MessageType.Warning, MessageType.Info];

    /// <summary>The narrowing of the bar now; empty until the bar restored the window's narrowing.</summary>
    private NarrowState _Narrow = NarrowState.Empty;

    /// <summary>The chips of the last build and what they were built from: the texts, the source's scan, the narrowing,
    /// and the three
    /// type counts (without a narrowing they follow the hub between scans).</summary>
    private (BaseTexts Texts, long Scans, NarrowState Narrow, long Errors, long Warnings, long Infos,
        IReadOnlyList<NarrowFacet> Facets)?
        _FacetsState;

    /// <summary>The narrow bar's chip groups with their counts, in the window language; the same list until a scan, the
    /// narrowing, a
    /// type count, or the language changes, so the bar renders its chips again only then.</summary>
    private IReadOnlyList<NarrowFacet> _Facets
    {
        get
        {
            BaseTexts t = _T;
            long errors = _Source.TypeCount(MessageType.Error);
            long warnings = _Source.TypeCount(MessageType.Warning);
            long infos = _Source.TypeCount(MessageType.Info);
            if (_FacetsState is { } state && ReferenceEquals(state.Texts, t) && state.Scans == _Source.Scans
                && ReferenceEquals(state.Narrow, _Narrow) && state.Errors == errors && state.Warnings == warnings
                    && state.Infos == infos)
            {
                return state.Facets;
            }

            IReadOnlyList<NarrowFacet> facets = FacetsOf(_Source, _Narrow, t, _InstanceLabel);
            _FacetsState = (t, _Source.Scans, _Narrow, errors, warnings, infos, facets);
            return facets;
        }
    }

    /// <summary>The empty sentence of the list: how to clear the filter while it hides every entry, else what appears
    /// there.</summary>
    private string _EmptyText => _Source.IsNarrowed && _Source.Total > 0
        ? _T.NoMatch(_T.MessagesWord)
        : _T.MessagesEmpty;

    /// <summary>The narrow bar changed (or restored the window's narrowing): the rows narrow at once; the chips follow
    /// with the
    /// render the callback starts.</summary>
    /// <param name="state">The narrowing of the bar.</param>
    /// <returns>A completed task.</returns>
    private Task _OnNarrowAsync(NarrowState state)
    {
        _Narrow = state;
        _Source.Narrow(NarrowingOf(state));
        return Task.CompletedTask;
    }

    /// <summary>The filter of the rows for a state of the bar: its matcher (built once by the bar), its pressed types,
    /// and its one pressed source and
    /// instance.</summary>
    /// <param name="state">The bar's state.</param>
    /// <returns>The narrowing; <see cref="MessageNarrowing.IsEmpty"/> for an empty state.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    /// <remarks>A value of a facet this page does not have is ignored (the bar keeps only offered values).</remarks>
    internal static MessageNarrowing NarrowingOf(NarrowState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        List<MessageType> types = new(_ChipTypes.Length);
        foreach (MessageType type in _ChipTypes)
        {
            if (state.Has(TypeFacet, _TypeValueOf(type)))
            {
                types.Add(type);
            }
        }

        return new MessageNarrowing(state.Matcher, types, _PickedOf(state, SourceFacet), _PickedOf(state,
            InstanceFacet));
    }

    /// <summary>The pressed value of a single-choice facet.</summary>
    /// <param name="state">The bar's state.</param>
    /// <param name="facet">The facet id.</param>
    /// <returns>The value, or null when none is pressed.</returns>
    private static string? _PickedOf(NarrowState state, string facet)
    {
        if (state.Picked.TryGetValue(facet, out IReadOnlySet<string>? values))
        {
            foreach (string value in values)
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>The chip value of a type (<c>error</c>, <c>warning</c>, <c>info</c>), the lower-case name its word is
    /// looked up by.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The value.</returns>
    private static string _TypeValueOf(MessageType type) => type switch
    {
        MessageType.Error => "error",
        MessageType.Warning => "warning",
        _ => "info",
    };

    /// <summary>The chip groups of the bar: type (Error, Warning, Info, several at once), source and instance (one at a
    /// time, each value
    /// of the list in ordinal order), each chip with the count of its entries that pass every other
    /// narrowing.</summary>
    /// <param name="source">The rows after a refresh (their chip counts).</param>
    /// <param name="narrow">The bar's narrowing: a pressed source or instance the list no longer holds stays as a chip
    /// with 0, so it can
    /// be released.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="instanceLabel">The label of an instance text.</param>
    /// <returns>The groups; the source and instance groups only when they have a chip.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>An empty source or instance gets no chip (a chip's value is never empty); a label of only white space
    /// shows
    /// <see cref="DetailsField.Absent"/>. Cost: O(v log v) for v distinct sources and instances, once per scan or
    /// change.</remarks>
    internal static IReadOnlyList<NarrowFacet> FacetsOf(MessageRowSource source, NarrowState narrow, BaseTexts t,
        Func<string, string> instanceLabel)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(narrow);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(instanceLabel);
        NarrowChoice[] types = new NarrowChoice[_ChipTypes.Length];
        for (int index = 0; index < types.Length; index++)
        {
            MessageType type = _ChipTypes[index];
            types[index] = new NarrowChoice(_TypeValueOf(type), _TypeWordOf(t, type), source.TypeCount(type));
        }

        List<NarrowFacet> facets = [new NarrowFacet(TypeFacet, t.Column(TypeFacet), types)];
        List<NarrowChoice> sources = _ChoicesOf(source.SourceCounts, narrow, SourceFacet, static value => value);
        if (sources.Count > 0)
        {
            facets.Add(new NarrowFacet(SourceFacet, t.Column(SourceFacet), sources, Multiple: false));
        }

        List<NarrowChoice> instances = _ChoicesOf(source.InstanceCounts, narrow, InstanceFacet, instanceLabel);
        if (instances.Count > 0)
        {
            facets.Add(new NarrowFacet(InstanceFacet, t.Column(InstanceFacet), instances, Multiple: false));
        }

        return facets;
    }

    /// <summary>The chips of a single-choice facet: every counted value and the pressed one, in ordinal
    /// order.</summary>
    /// <param name="counts">The counts per value of the last scan.</param>
    /// <param name="narrow">The bar's narrowing.</param>
    /// <param name="facet">The facet id.</param>
    /// <param name="label">The label of a value.</param>
    /// <returns>The chips; an empty value has none.</returns>
    private static List<NarrowChoice> _ChoicesOf(IReadOnlyDictionary<string, long> counts, NarrowState narrow,
        string facet,
        Func<string, string> label)
    {
        List<NarrowChoice> choices = new(counts.Count + 1);
        foreach (KeyValuePair<string, long> pair in counts)
        {
            if (pair.Key.Length > 0)
            {
                choices.Add(new NarrowChoice(pair.Key, _LabelOf(label(pair.Key)), pair.Value));
            }
        }

        if (_PickedOf(narrow, facet) is { Length: > 0 } picked && !counts.ContainsKey(picked))
        {
            choices.Add(new NarrowChoice(picked, _LabelOf(label(picked)), 0));
        }

        choices.Sort(static (left, right) => string.CompareOrdinal(left.Value, right.Value));
        return choices;
    }

    /// <summary>A chip label that is never blank.</summary>
    /// <param name="label">The label.</param>
    /// <returns>The label, or <see cref="DetailsField.Absent"/> for one of only white space.</returns>
    private static string _LabelOf(string label) => string.IsNullOrWhiteSpace(label)
        ? DetailsField.Absent
        : label;

    /// <summary>The label of an instance chip: the instance as its badge's tooltip names it in the window language, or
    /// the stored text
    /// when it is no <c>kind:instance</c>.</summary>
    /// <param name="instance">The instance text.</param>
    /// <returns>The label.</returns>
    private string _InstanceLabel(string instance)
    {
        if (InstanceOf(instance) is not { } id)
        {
            return instance;
        }

        InstanceFace? face = _Composition.Targets.TryGetFace(id, out InstanceFace? found)
            ? found
            : null;
        return InstanceBadge.TipOf(_Composition, _View?.Language ?? "en", id, face);
    }

    #endregion

    #region Refresh and seen mark

    /// <summary>The period of the refresh signal that keeps counts current: half a second, so a count shows within one
    /// second of its
    /// last arrival even with the coalescer's interval and a render on top.</summary>
    private static readonly TimeSpan _CurrentPeriod = TimeSpan.FromMilliseconds(500);

    /// <summary>Signals one refresh per period while the window is visible, until the page goes away.</summary>
    /// <param name="cancellationToken">Ends the loop (the page's dispose).</param>
    /// <returns>A task that never faults.</returns>
    /// <remarks>Why: the hub notifies a repeat only at the powers of two (the repeat path stays free of events), so
    /// between two powers
    /// a count would stay behind while the entry is shown. Perf: a signal costs nothing while nothing is shown (a
    /// hidden window sends
    /// none) and a refresh reads only the shown rows; the coalescer still caps the page at ten refreshes per second.
    /// Thread safety: runs
    /// on a pool thread and touches only <see cref="ShellSession.Visible"/> (volatile) and the thread-safe
    /// coalescer.</remarks>
    private async Task _KeepCountsCurrentAsync(CancellationToken cancellationToken)
    {
        using PeriodicTimer timer = new(_CurrentPeriod, TimeProvider.System);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                if (_Session.Visible)
                {
                    _Refresh?.Signal();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The page went away.
        }
    }

    /// <summary>The hub changed on any thread: one coalesced refresh.</summary>
    /// <param name="sender">The hub.</param>
    /// <param name="args">The event.</param>
    private void _OnChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>Takes a new view, follows the selected entry (an entry that left the list is gone), and marks the
    /// messages seen.</summary>
    /// <returns>A task.</returns>
    /// <remarks>A refresh that arrives after <see cref="Dispose"/> does nothing: the page is gone, and a seen mark then
    /// would mark
    /// messages seen that no one looks at.</remarks>
    private async Task _OnRefreshAsync()
    {
        if (_StopToken.IsCancellationRequested)
        {
            return;
        }

        _Source.Refresh();
        if (_Selected is { } selected)
        {
            _Selected = _Reread(selected);
            _SelectedGone = _Selected is null;
        }

        StateHasChanged();
        MessageCounts counts = _Counts;
        if (counts.UnseenErrors + counts.UnseenWarnings > 0)
        {
            await _MarkSeenAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Runs <c>messages.markSeen</c> at most once per second while the page shows in a visible window; a
    /// throttled mark
    /// schedules one trailing refresh at the end of the second, so the last Warning of a burst is marked seen
    /// too.</summary>
    /// <remarks>
    /// Sync: UiParityTests (NetworkInspector.BaseApp.UiTest) leaves this mark out of the commands it attributes to a
    /// control.
    /// </remarks>
    /// <returns>A task.</returns>
    private async Task _MarkSeenAsync()
    {
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        if (!_Session.Visible)
        {
            return;
        }

        TimeSpan since = now - _LastSeen;
        if (since < TimeSpan.FromSeconds(1))
        {
            if (Interlocked.Exchange(ref _Trailing, 1) == 0)
            {
                _ = _TrailAsync(TimeSpan.FromSeconds(1) - since);
            }

            return;
        }

        _LastSeen = now;
        _ = await _Commands.RunAsync(MessageCommands.MarkSeen.Name, toastOnRefusal: false).ConfigureAwait(true);
    }

    /// <summary>Waits out the rest of the second, then signals one refresh (which marks again while entries are
    /// unseen).</summary>
    /// <param name="wait">The rest of the second.</param>
    /// <returns>A task that never faults.</returns>
    private async Task _TrailAsync(TimeSpan wait)
    {
        try
        {
            await Task.Delay(wait, TimeProvider.System, _StopToken).ConfigureAwait(false);
            Volatile.Write(ref _Trailing, 0);
            _Refresh?.Signal();
        }
        catch (OperationCanceledException)
        {
            // The page went away.
        }
    }

    #endregion

    #region Selection and details

    /// <summary>The entry of an id in the message list now, or null when it is gone.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The entry now.</returns>
    /// <remarks>Finds and reads in one view of the hub, not in the page's rows: an entry the narrowing hides is still
    /// in the list, so
    /// it is not gone (the list drops its selection; the panel then shows no entry rather than a gone
    /// sentence).</remarks>
    private MessageEntry? _Reread(MessageEntry entry)
    {
        MessageView view = _Composition.Messages.View();
        if (!view.TryFindRow(entry.Id, out long row))
        {
            return null;
        }

        MessageEntry[] one = new MessageEntry[1];
        return view.Read(row, one) == 1
            ? one[0]
            : null;
    }

    /// <summary>The selection changed: the active row becomes the selected entry; no active row keeps a gone mark (the
    /// list drops the
    /// selection of an entry that left it, after the refresh marked it gone) and marks a selected entry gone that left
    /// the list.</summary>
    /// <param name="selection">The selection.</param>
    /// <returns>A task.</returns>
    private async Task _OnSelectionAsync(ListSelection selection)
    {
        if (selection.Active is not long row)
        {
            _SelectedGone = DetailsPageRules.GoneAfterDrop(_SelectedGone, _Selected, _Reread);
            _Selected = null;
            return;
        }

        _SelectedGone = false;
        MessageEntry[] one = new MessageEntry[1];
        _Selected = await _Source.ReadAsync(row, one, CancellationToken.None).ConfigureAwait(true) == 1
            ? one[0]
            : null;
    }

    /// <summary>Selects an entry and opens its details (Details in the row menu): the list marks the
    /// entry's row as a click does, the selection renders, then the open runs for it.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>A task.</returns>
    /// <remarks>An entry the list no longer shows (deleted between the render and the press) keeps the list's selection
    /// as it was;
    /// the panel still opens for the pressed entry, as the press asked.</remarks>
    private async ValueTask _OpenDetailsOfAsync(MessageEntry entry)
    {
        if (_List is { } list)
        {
            _ = await list.SelectAsync(entry).ConfigureAwait(true);
        }

        _Selected = entry;
        _SelectedGone = false;
        StateHasChanged();
        if (_Details is { } details)
        {
            await details.OpenAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Enter on the list opens the details of the selected entry.</summary>
    /// <param name="selection">The selection (the page holds its entry already).</param>
    /// <returns>A task.</returns>
    private Task _OnEnterAsync(ListSelection selection) => _Details is { } details && selection.Active is not null
        ? details.OpenAsync()
        : Task.CompletedTask;

    /// <summary>The Details tool: opens the details of the selected entry, or closes the open panel.</summary>
    /// <returns>A task.</returns>
    private Task _ToggleDetailsAsync() => _Details is { } details
        ? details.ToggleAsync()
        : Task.CompletedTask;

    /// <summary>The panel opened or closed: the Details tool shows the state (the callback renders the page).</summary>
    /// <param name="open">Whether the panel is open now.</param>
    private void _OnDetailsOpenChanged(bool open) => _DetailsOpen = open;

    /// <summary>The instance of an entry for its details, as its badge's tooltip names it in the window
    /// language.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns><c>{kind name} {id} · {name}</c> (<c>{kind name} {id}</c> once the instance ended), the stored text
    /// when it is no
    /// <c>kind:instance</c>, or null without an instance.</returns>
    private string? _InstanceText(MessageEntry entry)
    {
        if (InstanceOf(entry.Instance) is not { } instance)
        {
            return entry.Instance;
        }

        InstanceFace? face = _Composition.Targets.TryGetFace(instance, out InstanceFace? found)
            ? found
            : null;
        return InstanceBadge.TipOf(_Composition, _View?.Language ?? "en", instance, face);
    }

    /// <summary>Every field of an entry for its details: type, count, first, last, source, instance, text, exception,
    /// and stack trace
    /// (the text, the exception, and the stack trace as preformatted text, so their lines stay).</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="zone">The display zone.</param>
    /// <param name="instance">The entry's instance as its badge names it, or null for none.</param>
    /// <returns>The fields in their shown order; an absent source, instance, exception, or stack trace shows
    /// <see cref="DetailsField.Absent"/>. Every name but type and text carries its tooltip
    /// (<see cref="BaseTexts.FieldTip"/>).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/>, <paramref name="t"/>, or
    /// <paramref name="zone"/> is null.</exception>
    internal static IReadOnlyList<DetailsField> DetailsOf(MessageEntry entry, BaseTexts t, TimeZoneInfo zone,
        string? instance)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(zone);
        return
        [
            Field("type", t.Column("type"), _TypeWordOf(t, entry.Type)),
            Field("count", t.Column("count"), DisplayFormat.Count(entry.Count)),
            Field("first", t.Column("first"), DisplayFormat.Time(entry.First, zone)),
            Field("last", t.Column("last"), DisplayFormat.Time(entry.Last, zone)),
            Field("source", t.Column("source"), DetailsField.Text(entry.Source)),
            Field("instance", t.Column("instance"), DetailsField.Text(instance)),
            Field("text", t.Column("text"), DetailsField.Text(entry.Text), isLong: true),
            Field("exception", t.Column("exception"), DetailsField.Text(entry.ExceptionText), isLong: true),
            Field("stack", t.Column("stack"), DetailsField.Text(entry.StackTrace), isLong: true),
        ];

        // Every field takes its name's tooltip from the texts by page and id; a name that explains itself gets none
        // (FieldTip null).
        DetailsField Field(string id, string label, string value, bool isLong = false) =>
            new(id, label, value, isLong, t.FieldTip(BasePages.MessagesId, id));
    }

    #endregion

    #region Row menu and subject

    /// <summary>The subject kind a message row stands for, one of the base's kinds. Sync: ActionRegistry.BaseKinds
    /// (NetworkInspector.BaseApp.Core/Actions/Actions.cs) and README § Actions (Subject kinds, Base pages).</summary>
    internal const string SubjectKind = "message";

    /// <summary>The window's context menus (the subject menu of a row).</summary>
    [Inject]
    private ContextMenuService _Menus { get; set; } = null!;

    /// <summary>The subject a message row stands for: <c>message:{id}</c>, the id as <see cref="KeyOf"/> writes
    /// it.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The subject.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is null.</exception>
    internal static Subject SubjectOf(MessageEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new Subject(SubjectKind, KeyOf(entry));
    }

    /// <summary>The row menu (after the list's own Copy): Delete, then the actions of the row's subject
    /// <c>message:{id}</c> as the base
    /// builds them (the application's and the base's, then one submenu per plugin), then Details, which stays the last
    /// entry of every
    /// base list row menu.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The entries.</returns>
    /// <remarks>Called by the list only when the menu of a row that is read opens, so no row costs anything before
    /// that.</remarks>
    private IReadOnlyList<ContextMenuEntry> _RowMenu(MessageEntry entry) =>
        RowMenuOf(entry, _Menus, () => _DeleteEntryAsync(entry), () => _OpenDetailsOfAsync(entry));

    /// <summary>Builds the row menu of a message: Delete with its tooltip, the subject's actions, Details with its
    /// tooltip.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="menus">The window's context menus, which build the subject's actions.</param>
    /// <param name="delete">Deletes the entry: the page's own path, which runs <c>messages.delete</c> with origin ui
    /// and names the
    /// result in a toast.</param>
    /// <param name="details">Opens the entry's details.</param>
    /// <returns>The entries.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Delete is the page's local action rather than a bare command entry, because only the page knows the
    /// toast that says the
    /// next equal message starts a new entry and the selection the delete ends. Security: the subject comes from the
    /// entry the list read
    /// on the server for the row the browser named by its number; the browser never names a message id, so it cannot
    /// hand an action a
    /// message it was not shown. The same rule as the keys of <see cref="ContextMenuService.RegisterSubject"/>, whose
    /// menu builder this
    /// is: a list row has no <c>data-ctx</c> key, because the list opens computed entries for its rows (rejected: one
    /// registered key per
    /// rendered row, work per row before any menu opens). Residual risk: none beyond the command pipeline's own checks
    /// of each action's
    /// command. Sync: README § Actions (Base pages: the order of the entries).</remarks>
    internal static IReadOnlyList<ContextMenuEntry> RowMenuOf(MessageEntry entry, ContextMenuService menus,
        Func<ValueTask> delete,
        Func<ValueTask> details)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(menus);
        ArgumentNullException.ThrowIfNull(delete);
        ArgumentNullException.ThrowIfNull(details);

        // The page's own entry first, with the tooltip that says what a delete keeps, then the subject's actions in the
        // base's order.
        ContextMenuEntry deleteEntry = new(LocalText.Of<BaseTexts>(static t => t.Delete), Local: delete)
        {
            Tooltip = LocalText.Of<BaseTexts>(static t => t.MessageDeleteTip),
        };
        List<ContextMenuEntry> entries = [.. menus.SubjectEntries(SubjectOf(entry), [deleteEntry])];

        // Details last, as on every base list page (README § Base pages, Details).
        entries.Add(DetailsPageRules.DetailsMenuEntry(details));
        return entries;
    }

    #endregion
}
