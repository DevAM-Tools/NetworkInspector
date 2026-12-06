// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages;

/// <summary>The base page Commands: the command log live, newest first, as an entry list
/// (<see cref="EntryList{TItem}"/>): one entry
/// per call with its outcome as stripe and word (the form the Jobs and Messages pages use for their state), the command
/// name, the
/// target as its <see cref="InstanceBadge"/>, the error code of a refused or failed call as its second line, and its
/// time, origin,
/// and duration as facts, the origin in a fixed palette color of its own that its chip shares. A hint line names the
/// order, the two
/// bounds of the log, and the current count; a narrow bar above it narrows the list by a literal text (name, target,
/// parameters,
/// error code) and by chips with counts (origin, outcome, instance), shows how many calls it hides, and says so when it
/// hides every
/// call. No entry opens in place: every field of the selected call shows in a panel at the bottom
/// (<see cref="DetailsPanel{TItem}"/>),
/// the parameters as a structure with folds (<see cref="JsonTree"/>) with a Copy tool, and a call whose parameters the
/// log shortened
/// says how much it kept and that the command ran with its full parameters. Secrets are already masked in the log
/// entry; the page shows it as stored.</summary>
/// <remarks>Refresh: <see cref="CommandLog.Changed"/> through one coalescer (at most ten per second); each refresh
/// takes one copy of
/// the log, narrows it, and counts the chips in one pass (Perf: O(n) for the n entries <c>commands.logEntries</c>
/// keeps, no
/// allocation per entry). The selected call is kept by its sequence number across refreshes, so calls that arrive on
/// top never move
/// the details to another call. Render mode: its parent's (Interactive Server in the shell). Not thread-safe: the
/// renderer calls it
/// on the window's dispatcher. Architecture: docs/architecture.md § BaseApp (Base page flows).
/// Sync: README § Base pages
/// (Commands).</remarks>
public partial class CommandsPage : IDisposable
{
    #region Services and state

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's view state (visibility, the open state of the details).</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The window's script calls (copy).</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The window's toasts.</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>The display zone.</summary>
    [Inject]
    private DisplayZone _Zone { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change; the language of the instance chips).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>Marks the page as gone, so a refresh that still arrives after <see cref="Dispose"/> does
    /// nothing.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>The token of <see cref="_Stop"/>, taken once at construction.</summary>
    /// <remarks>Why: a refresh can still arrive after <see cref="Dispose"/> (a coalescer timer callback already running
    /// when it is
    /// disposed), and <see cref="CancellationTokenSource.Token"/> throws on a disposed source. The copy stays readable
    /// after the
    /// dispose, and Dispose cancels before it disposes.</remarks>
    private readonly CancellationToken _StopToken;

    /// <summary>Creates the page and takes the stop token.</summary>
    public CommandsPage() => _StopToken = _Stop.Token;

    /// <summary>The rows: every log entry, newest first, narrowed by the bar.</summary>
    private SnapshotRowSource<CommandLogEntry> _Source = null!;

    /// <summary>Follows the log.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>Live <c>commands.logEntries</c>, for the hint.</summary>
    private Limit _EntriesLimit = null!;

    /// <summary>Live <c>commands.logEntrySize</c>, for the hint and the shortened mark.</summary>
    private Limit _EntrySizeLimit = null!;

    /// <summary>The selected entry, or null.</summary>
    private CommandLogEntry? _Selected;

    /// <summary>The details panel of the selected entry.</summary>
    private DetailsPanel<CommandLogEntry>? _Details;

    /// <summary>The entry list (Details in an entry's menu selects its row through it).</summary>
    private EntryList<CommandLogEntry>? _List;

    /// <summary>Whether the selected entry left the log (the log keeps a bounded number of entries) while it was
    /// selected; the open
    /// panel then says so instead of showing another entry. Cleared by the next selection or open.</summary>
    private bool _SelectedGone;

    /// <summary>Whether the details panel is open in this window (the Details tool's pressed state).</summary>
    private bool _DetailsOpen;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <inheritdoc/>
    /// <remarks>Stops the log subscription and the coalescer, in that order, after marking the page gone.</remarks>
    public void Dispose()
    {
        _Composition.Commands.Log.Changed -= _OnChanged;
        _Stop.Cancel();
        _Refresh?.Dispose();
        _Stop.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        // The first copy counts the chips before the first render, so the narrow bar's restore finds the values it may
        // keep.
        _Source = new SnapshotRowSource<CommandLogEntry>(static entry => entry.Sequence, _Composition.Messages);
        _Source.Replace(_Composition.Commands.Log.Read());
        _Counts = CountsOf(_Source.All, _Narrowing);

        // The live holders follow a changed setting without a lookup per render. Non-null: both are core limits.
        ReadOnlySettingsManagerView settings = _Composition.Settings.View(SettingScopeId.Application);
        _EntriesLimit = settings.GetLiveLimit(BaseAppLimits.CommandsLogEntries.Key)!;
        _EntrySizeLimit = settings.GetLiveLimit(BaseAppLimits.CommandsLogEntrySize.Key)!;

        // The panel restores its open state of this window; the tool starts with the same state.
        _DetailsOpen = _Session.IsDetailsOpen(BasePages.CommandsId);
    }

    /// <inheritdoc/>
    protected override void OnAfterRender(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Refresh is not null)
        {
            return;
        }

        _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_OnRefresh), 10, _Session, _Composition
            .Messages);
        _Composition.Commands.Log.Changed += _OnChanged;
        _Refresh.Signal();
    }

    #endregion

    #region Top row and hint

    /// <summary>The top row's one tool, built per render in the window language: Details opens or closes the details of
    /// the selected
    /// entry (the log has no other page action). Sync: the UI tests (data-tool=details).</summary>
    private IReadOnlyList<Tool> _Tools => [DetailsPageRules.DetailsTool(_T, _DetailsOpen, _Selected is not null,
        _ToggleDetailsAsync)];

    /// <summary>The hint line now: the bounds as they are set now and the calls the log holds now (before the
    /// narrowing).</summary>
    private string _Hint => HintOf(_T, _EntriesLimit.Value, _EntrySizeLimit.Value, _Source.Total);

    /// <summary>The hint line of the Commands list: newest first, the entry limit, the size limit, and the current
    /// count.</summary>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="entries">The value of <c>commands.logEntries</c>.</param>
    /// <param name="entrySize">The value of <c>commands.logEntrySize</c>.</param>
    /// <param name="count">The calls the log holds now.</param>
    /// <returns>The hint, for example <c>Newest first · keeps the last 1 000 calls, 4 KiB each · 37 now</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="t"/> is null.</exception>
    /// <remarks>The entry limit shows in the display form of a count (grouped, as the count beside it); the size limit
    /// in the unit
    /// form of its definition, as the limit's hit sentence writes it; a limit that is off shows its definition's
    /// <c>off</c>.</remarks>
    internal static string HintOf(BaseTexts t, LimitValue entries, LimitValue entrySize, long count)
    {
        ArgumentNullException.ThrowIfNull(t);
        string entriesText = entries.IsOff
            ? BaseAppLimits.CommandsLogEntries.Format(entries)
            : DisplayFormat.Count(entries.Value);
        return t.CommandsHint(entriesText, BaseAppLimits.CommandsLogEntrySize.Format(entrySize), count);
    }

    #endregion

    #region Entries

    /// <summary>The origins in the order of their chips; the enum's order, so an origin's value is its index.</summary>
    internal static readonly CommandOrigin[] ChipOrigins =
        [CommandOrigin.Ui, CommandOrigin.Rest, CommandOrigin.Mcp, CommandOrigin.Cli, CommandOrigin.Plugin, CommandOrigin
            .Replay];

    /// <summary>The outcomes in the order of their chips; the enum's order, so an outcome's value is its
    /// index.</summary>
    internal static readonly CommandOutcome[] ChipOutcomes = [CommandOutcome.Ok, CommandOutcome.Refused, CommandOutcome
        .Failed, CommandOutcome.Cancelled];

    /// <summary>The names of <see cref="CommandErrorCode"/> by value, as the entry's second line and the text narrowing
    /// read them.</summary>
    /// <remarks>Perf: built once, so neither a render nor the narrowing formats an enum per entry. Invariant: the codes
    /// run from 0
    /// without gaps, so the value is the index.
    /// Sync: <c>CatalogCommands._ErrorNames</c> of NetworkInspector.BaseApp.Core (the
    /// text match of <c>commands.log</c>).</remarks>
    private static readonly string[] _ErrorNames = Enum.GetNames<CommandErrorCode>();

    /// <summary>The fact names and the table of the list in the language they were built in: <c>Time</c>,
    /// <c>Origin</c>, and
    /// <c>Duration</c>; the headings <c>State</c> and <c>Command</c>.</summary>
    private (BaseTexts Texts, IReadOnlyList<string> Names, EntryTable Table)? _ListTextsState;

    /// <summary>The fact names and the table in the window language; the same instances until the language changes, so
    /// the list builds
    /// its root attribute and its column style once per language (<see cref="EntryList{TItem}.FactNames"/>,
    /// <see cref="EntryList{TItem}.Table"/>).</summary>
    /// <remarks>
    /// The widths in rem: the time of day with its seconds 7, the origin word 6, a duration 6. Sync: the fact order of
    /// <see cref="EntryOf"/> (time, origin, duration).</remarks>
    private (BaseTexts Texts, IReadOnlyList<string> Names, EntryTable Table) _ListTexts
    {
        get
        {
            BaseTexts t = _T;
            if (_ListTextsState is not { } state || !ReferenceEquals(state.Texts, t))
            {
                state = (t, [t.FactNameTime, t.FactNameOrigin, t.FactNameDuration], new EntryTable(t.Column("state"), t
                    .Column("command"), [7, 6, 6]));
                _ListTextsState = state;
            }

            return state;
        }
    }

    /// <summary>The fact names in the window language (<see cref="_ListTexts"/>): the card shows each before its value,
    /// the table heads
    /// its fact columns with them.</summary>
    private IReadOnlyList<string> _FactNames => _ListTexts.Names;

    /// <summary>The table form of the list in the window language (<see cref="_ListTexts"/>): State, Command, Time,
    /// Origin, Duration.</summary>
    private EntryTable _Table => _ListTexts.Table;

    /// <summary>What an entry shows in the window language and display zone, without tools: its actions (the list's
    /// Copy, Details)
    /// live in its row menu only, which its More opens (<see cref="_RowMenu"/>).</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The entry's view.</returns>
    /// <remarks>Perf: called by the list once per rendered row and render; no tool is built per row.</remarks>
    private EntryView _EntryOf(CommandLogEntry entry) => EntryOf(entry, _T, _Zone.Zone, [], TimeProvider.System
        .GetUtcNow());

    /// <summary>What an entry shows: the outcome as stripe and state word in its tone, the command name, the target as
    /// its badge, the
    /// error code of a refused or failed call as its second line, the time, the origin, and the duration as its facts,
    /// and the given
    /// tools.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="t">The texts of the window language (the outcome words).</param>
    /// <param name="zone">The display zone of the time.</param>
    /// <param name="tools">The entry's tools.</param>
    /// <param name="now">The current instant of this render: a call of its local day shows its time of day only
    /// (<see cref="DisplayFormat.TimeOfDayOrFull"/>); null shows date and time. The details and the copy line keep
    /// both.</param>
    /// <returns>The view; no badge for an entry without a target or with a target text that is no <c>kind:instance</c>
    /// (a refused
    /// call logs the text it was given; the details show it); no mark chip: the outcome is the entry's state, as a
    /// job's state is on
    /// Jobs.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>The origin fact is the origin's value as the log, the agent read, and the chips name it (<c>ui</c>,
    /// <c>rest</c>), in
    /// every language, in the origin's color (<see cref="OriginColor"/>), the one its chip shows. A name of only white
    /// space (the log
    /// clips, it does not refuse) shows <see cref="DetailsField.Absent"/>, because an entry needs a readable main line.
    /// Sync: the fact
    /// order ↔ <see cref="_FactNames"/> and the origin fact's position in <see cref="_OriginFactColors"/>.</remarks>
    internal static EntryView EntryOf(CommandLogEntry entry, BaseTexts t, TimeZoneInfo zone, IReadOnlyList<Tool> tools,
        DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(tools);
        string title = string.IsNullOrWhiteSpace(entry.Name)
            ? DetailsField.Absent
            : entry.Name;
        string time = now is { } today
            ? DisplayFormat.TimeOfDayOrFull(entry.Time, zone, today)
            : DisplayFormat.Time(entry.Time, zone);
        string origin = OriginValueOf(entry.Origin);
        return new EntryView(OutcomeToneOf(entry.Outcome), t.Word(OutcomeValueOf(entry.Outcome)), title, DetailOf(
            entry),
            [time, origin, DurationOf(entry)], tools, MessagesPage.InstanceOf(entry.Target), factColors: _FactColorsOf(
                origin));
    }

    /// <summary>The fact colors of an entry per origin color: only the origin fact (the second of time, origin,
    /// duration) is colored.</summary>
    /// <remarks>Perf: one list per palette color, built once, so a render allocates no color list per entry; index 0 is
    /// the list
    /// without a color. Invariant: the lists are never changed after the type initializer (an <see cref="EntryView"/>
    /// keeps the
    /// instance it gets).</remarks>
    private static readonly IReadOnlyList<int?>[] _OriginFactColors = _BuildOriginFactColors();

    /// <summary>Builds <see cref="_OriginFactColors"/>.</summary>
    /// <returns>Index 0: no color; index n: color n on the origin fact, for n from 1 to
    /// <see cref="DataPalette.Count"/>.</returns>
    private static IReadOnlyList<int?>[] _BuildOriginFactColors()
    {
        IReadOnlyList<int?>[] lists = new IReadOnlyList<int?>[DataPalette.Count + 1];
        lists[0] = Array.AsReadOnly<int?>([null, null, null]);
        for (int color = 1; color <= DataPalette.Count; color++)
        {
            lists[color] = Array.AsReadOnly<int?>([null, color, null]);
        }

        return lists;
    }

    /// <summary>The fact colors of an entry with an origin value.</summary>
    /// <param name="origin">The origin value (<see cref="OriginValueOf"/>).</param>
    /// <returns>The shared list with the origin's color (<see cref="OriginColor"/>) on the origin fact.</returns>
    private static IReadOnlyList<int?> _FactColorsOf(string origin) => _OriginFactColors[OriginColor(origin) ?? 0];

    /// <summary>The fixed data palette color of an origin: the entry's origin word and its filter chip show it, so the
    /// origins read
    /// apart at a glance and the chips read as the list's legend.</summary>
    /// <param name="origin">The origin value as the log names it (<c>ui</c>).</param>
    /// <returns><c>ui</c> 1 (blue), <c>rest</c> 2 (green), <c>mcp</c> 3 (yellow), <c>cli</c> 4 (orange), <c>plugin</c>
    /// 5 (red),
    /// <c>replay</c> 6 (purple); null (the plain color, the word still shown) for any other text, such as an origin a
    /// later version
    /// adds.</returns>
    /// <remarks>The mapping is fixed, not taken from the order of the chips, so an origin keeps its color in every
    /// version and
    /// language. The word names the origin, so the color never carries it alone.
    /// Sync: the README of NetworkInspector.BaseApp § Base
    /// pages (Commands, the origin colors).</remarks>
    internal static int? OriginColor(string origin) => origin switch
    {
        "ui" => 1,
        "rest" => 2,
        "mcp" => 3,
        "cli" => 4,
        "plugin" => 5,
        "replay" => 6,
        _ => null,
    };

    /// <summary>The tone of an outcome, the entry's stripe and state word: ok is done, refused a warning, failed
    /// failed, cancelled
    /// idle.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The tone; an undeclared outcome value counts as idle.</returns>
    internal static EntryTone OutcomeToneOf(CommandOutcome outcome) => outcome switch
    {
        CommandOutcome.Ok => EntryTone.Done,
        CommandOutcome.Refused => EntryTone.Warning,
        CommandOutcome.Failed => EntryTone.Failed,
        _ => EntryTone.Idle,
    };

    /// <summary>The value of an origin as the agent reads write it: its name in lower case.</summary>
    /// <param name="origin">The origin.</param>
    /// <returns>For example <c>ui</c>; an undeclared value is <c>replay</c>, the last one.</returns>
    /// <remarks>Perf: a switch over constants, so no <see cref="Enum.ToString()"/> allocates per rendered
    /// row.</remarks>
    internal static string OriginValueOf(CommandOrigin origin) => origin switch
    {
        CommandOrigin.Ui => "ui",
        CommandOrigin.Rest => "rest",
        CommandOrigin.Mcp => "mcp",
        CommandOrigin.Cli => "cli",
        CommandOrigin.Plugin => "plugin",
        _ => "replay",
    };

    /// <summary>The value of an outcome as the agent reads write it and the base's words look it up: its name in lower
    /// case.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>For example <c>refused</c>; an undeclared value is <c>cancelled</c>, the last one.</returns>
    internal static string OutcomeValueOf(CommandOutcome outcome) => outcome switch
    {
        CommandOutcome.Ok => "ok",
        CommandOutcome.Refused => "refused",
        CommandOutcome.Failed => "failed",
        _ => "cancelled",
    };

    /// <summary>The second line of an entry: the error code of a refused or failed call.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The code's name (<c>InvalidParameters</c>), or null for an ok or cancelled call and for a call without
    /// a code.</returns>
    internal static string? DetailOf(CommandLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Outcome is CommandOutcome.Refused or CommandOutcome.Failed
            ? ErrorNameOf(entry.Error)
            : null;
    }

    /// <summary>The name of an error code as the page shows it (<c>InvalidParameters</c>).</summary>
    /// <param name="code">The code, or null.</param>
    /// <returns>The name, or null for null and for a value outside the enum.</returns>
    internal static string? ErrorNameOf(CommandErrorCode? code) => code is { } value && (int)value < _ErrorNames.Length
        ? _ErrorNames[(int)value]
        : null;

    /// <summary>The duration of a call in whole milliseconds.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>For example <c>3 ms</c>.</returns>
    internal static string DurationOf(CommandLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Invariant($"{entry.Duration.TotalMilliseconds:F0} ms");
    }

    /// <summary>The copy line of an entry (the list's Copy).</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The line.</returns>
    private string _CopyLine(CommandLogEntry entry) => CopyLineOf(entry, _T, _Zone.Zone);

    /// <summary>The copy line of an entry: sequence, time, origin, target, name, outcome with the error code, duration,
    /// and the stored
    /// parameters, tab-separated; an absent target is empty.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="zone">The display zone.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static string CopyLineOf(CommandLogEntry entry, BaseTexts t, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(zone);
        return string.Join('\t', entry.Sequence.ToString(CultureInfo.InvariantCulture), DisplayFormat.Time(entry.Time,
            zone),
            OriginValueOf(entry.Origin), entry.Target ?? string.Empty, entry.Name, _OutcomeOf(t, entry), DurationOf(
                entry), entry.ParametersJson);
    }

    #endregion

    #region Parameters

    /// <summary>The shortened mark of an entry in the window language, with the size the log keeps now.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The mark.</returns>
    private string _ShortenedText(CommandLogEntry entry) => ShortenedTextOf(entry, _T, _EntrySizeLimit.Value);

    /// <summary>The shortened mark of an entry: how much the log keeps of how much, and that the command ran with its
    /// full
    /// parameters.</summary>
    /// <param name="entry">The entry; its <see cref="CommandLogEntry.ParametersBytes"/> is the size before the
    /// cut.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="kept">The value of <c>commands.logEntrySize</c>: the cut keeps at most that many bytes.</param>
    /// <returns>The mark, for example
    /// <c>shortened · 4 KiB of 10 KiB kept · The command ran with its full parameters.</c></returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Both sizes take the unit form of the limit's definition, as its hit sentence does (<c>4 KiB</c>; a size
    /// that is no
    /// whole KiB in bytes, <c>10241 B</c>). A negative stored size cannot come from the log; it counts as 0.</remarks>
    internal static string ShortenedTextOf(CommandLogEntry entry, BaseTexts t, LimitValue kept)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(t);
        LimitDefinition size = BaseAppLimits.CommandsLogEntrySize;
        return t.ParametersShortened(size.Format(kept), size.Format(LimitValue.Of(Math.Max(0, entry.ParametersBytes))));
    }

    /// <summary>The tools of the parameters field of the details: Copy puts the stored parameters on the
    /// clipboard.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The tools. Sync: the UI tests (data-tool=command-copy-parameters).</returns>
    /// <remarks>Perf: built only for the entry the open panel shows, once per render.</remarks>
    private IReadOnlyList<Tool> _ParameterTools(CommandLogEntry entry) =>
        [new Tool("command-copy-parameters", _T.Copy, Icons.Copy, _T.CommandCopyParametersTip, () => _CopyParametersAsync(entry))];

    /// <summary>Copy of the parameters field: puts the stored compact parameters on the clipboard exactly as the log
    /// keeps them (not
    /// the structure the panel shows) and names the result in a toast.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>A task.</returns>
    private async Task _CopyParametersAsync(CommandLogEntry entry)
    {
        bool copied = await _Script.CopyTextAsync(entry.ParametersJson).ConfigureAwait(true);
        _Toasts.Show(copied ? _T.Copied : _T.ClipboardWriteFailed, copied ? ToastKind.Success : ToastKind.Warning);
    }

    #endregion

    #region Narrowing

    /// <summary>
    /// The facet id of the origin chips. Sync: the UI tests (NarrowingTests, <c>data-facet='origin'</c>).
    /// </summary>
    internal const string OriginFacet = "origin";

    /// <summary>
    /// The facet id of the outcome chips. Sync: the UI tests (NarrowingTests, <c>data-facet='outcome'</c>).
    /// </summary>
    internal const string OutcomeFacet = "outcome";

    /// <summary>
    /// The facet id of the instance chips. Sync: the UI tests (NarrowingTests, <c>data-facet='instance'</c>).
    /// </summary>
    internal const string InstanceFacet = "instance";

    /// <summary>The narrowing of the bar now; empty until the bar restored the window's narrowing.</summary>
    private NarrowState _Narrow = NarrowState.Empty;

    /// <summary>The narrowing of the rows for <see cref="_Narrow"/>.</summary>
    private CommandNarrowing _Narrowing = CommandNarrowing.None;

    /// <summary>The chip counts of the last copy under the last narrowing.</summary>
    private CommandCounts _Counts = CommandCounts.Empty;

    /// <summary>The chips of the last build and what they were built from: the texts, the counts, and the
    /// narrowing.</summary>
    private (BaseTexts Texts, CommandCounts Counts, NarrowState Narrow,
        IReadOnlyList<NarrowFacet> Facets)? _FacetsState;

    /// <summary>The narrow bar's chip groups with their counts, in the window language; the same list until the counts,
    /// the narrowing,
    /// or the language change, so the bar renders its chips again only then.</summary>
    private IReadOnlyList<NarrowFacet> _Facets
    {
        get
        {
            BaseTexts t = _T;
            if (_FacetsState is { } state && ReferenceEquals(state.Texts, t) && ReferenceEquals(state.Counts, _Counts)
                && ReferenceEquals(state.Narrow, _Narrow))
            {
                return state.Facets;
            }

            IReadOnlyList<NarrowFacet> facets = FacetsOf(_Counts, _Narrow, t, _InstanceLabel);
            _FacetsState = (t, _Counts, _Narrow, facets);
            return facets;
        }
    }

    /// <summary>The empty sentence of the list: how to clear the filter while it hides every call, else the base list's
    /// text (the
    /// log is empty only before the first call).</summary>
    private string? _EmptyText => _Source.IsNarrowed && _Source.Total > 0
        ? _T.NoMatch(_T.CommandsWord)
        : null;

    /// <summary>The narrow bar changed (or restored the window's narrowing): the rows narrow at once and the chips
    /// count again; the
    /// render the callback starts shows both.</summary>
    /// <param name="state">The narrowing of the bar.</param>
    /// <returns>A completed task.</returns>
    private Task _OnNarrowAsync(NarrowState state)
    {
        _Narrow = state;
        _Narrowing = NarrowingOf(state);
        _Source.Narrow(MatchOf(_Narrowing));
        _Counts = CountsOf(_Source.All, _Narrowing);
        return Task.CompletedTask;
    }

    /// <summary>The match function of a narrowing for the row source.</summary>
    /// <param name="narrowing">The narrowing.</param>
    /// <returns>Its <see cref="CommandNarrowing.Passes"/>, or null for an empty narrowing (the source then shows every
    /// call without a
    /// pass).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="narrowing"/> is null.</exception>
    internal static Func<CommandLogEntry, bool>? MatchOf(CommandNarrowing narrowing)
    {
        ArgumentNullException.ThrowIfNull(narrowing);
        return narrowing.IsEmpty
            ? null
            : narrowing.Passes;
    }

    /// <summary>The filter of the rows for a state of the bar: its matcher (built once by the bar), its pressed origins
    /// and outcomes,
    /// and its one pressed instance.</summary>
    /// <param name="state">The bar's state.</param>
    /// <returns>The narrowing; <see cref="CommandNarrowing.IsEmpty"/> for an empty state.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    /// <remarks>A value of a facet this page does not have is ignored (the bar keeps only offered values).</remarks>
    internal static CommandNarrowing NarrowingOf(NarrowState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        List<CommandOrigin> origins = new(ChipOrigins.Length);
        foreach (CommandOrigin origin in ChipOrigins)
        {
            if (state.Has(OriginFacet, OriginValueOf(origin)))
            {
                origins.Add(origin);
            }
        }

        List<CommandOutcome> outcomes = new(ChipOutcomes.Length);
        foreach (CommandOutcome outcome in ChipOutcomes)
        {
            if (state.Has(OutcomeFacet, OutcomeValueOf(outcome)))
            {
                outcomes.Add(outcome);
            }
        }

        string? instance = null;
        if (state.Picked.TryGetValue(InstanceFacet, out IReadOnlySet<string>? values))
        {
            foreach (string value in values)
            {
                instance = value;
                break;
            }
        }

        return new CommandNarrowing(state.Matcher, origins, outcomes, instance);
    }

    /// <summary>Counts the chips of a copy of the log under a narrowing in one pass: per origin the calls that pass the
    /// text, the
    /// outcome, and the instance; per outcome the calls that pass the text, the origin, and the instance; per target
    /// text the calls
    /// that pass the text, the origin, and the outcome.</summary>
    /// <param name="entries">Every entry of the log, before the narrowing.</param>
    /// <param name="narrowing">The narrowing.</param>
    /// <returns>The counts; every target text of the log has a count, also 0.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Perf: O(n) for n entries and one table of the distinct target texts; no allocation per entry (a table
    /// entry per new
    /// target text only).</remarks>
    internal static CommandCounts CountsOf(IReadOnlyList<CommandLogEntry> entries, CommandNarrowing narrowing)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(narrowing);
        long[] origins = new long[ChipOrigins.Length];
        long[] outcomes = new long[ChipOutcomes.Length];
        Dictionary<string, long> targets = new(StringComparer.Ordinal);
        for (int index = 0; index < entries.Count; index++)
        {
            // The parts of the narrowing, each read once: a chip counts the calls that pass every other part.
            CommandLogEntry entry = entries[index];
            bool textPasses = narrowing.TextPasses(entry);
            bool originPasses = narrowing.OriginPasses(entry.Origin);
            bool outcomePasses = narrowing.OutcomePasses(entry.Outcome);
            bool instancePasses = narrowing.InstancePasses(entry.Target);
            if (textPasses && outcomePasses && instancePasses && (uint)entry.Origin < (uint)origins.Length)
            {
                origins[(int)entry.Origin]++;
            }

            if (textPasses && originPasses && instancePasses && (uint)entry.Outcome < (uint)outcomes.Length)
            {
                outcomes[(int)entry.Outcome]++;
            }

            // Every target text gets its key, also at 0, so its chip stays and can be pressed.
            if (entry.Target is { Length: > 0 } target)
            {
                long passing = targets.GetValueOrDefault(target);
                if (textPasses && originPasses && outcomePasses)
                {
                    passing++;
                }

                targets[target] = passing;
            }
        }

        return new CommandCounts(origins, outcomes, targets);
    }

    /// <summary>The chip groups of the bar: origin (all six, several at once), outcome (all four, several at once), and
    /// instance (one
    /// at a time, each target of the log that names an instance, in ordinal order), each chip with the count of its
    /// calls that pass
    /// every other narrowing.</summary>
    /// <param name="counts">The counts of the last copy.</param>
    /// <param name="narrow">The bar's narrowing: a pressed instance the log no longer holds stays as a chip with 0, so
    /// it can be
    /// released.</param>
    /// <param name="t">The texts of the window language (the outcome words; the group labels).</param>
    /// <param name="instanceLabel">The label of an instance text.</param>
    /// <returns>The groups; the instance group only when it has a chip.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>A target text that is no <c>kind:instance</c> (a refused call logs the text it was given) gets no chip:
    /// it names no
    /// instance, and the text narrowing reaches it. An origin chip reads as the origin's value in its color
    /// (<see cref="OriginColor"/>),
    /// as the entries' origin word does. A label of only white space shows <see cref="DetailsField.Absent"/>. Cost: O(v
    /// log v) for v
    /// distinct targets, once per refresh or change.</remarks>
    internal static IReadOnlyList<NarrowFacet> FacetsOf(CommandCounts counts, NarrowState narrow, BaseTexts t,
        Func<string, string> instanceLabel)
    {
        ArgumentNullException.ThrowIfNull(counts);
        ArgumentNullException.ThrowIfNull(narrow);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(instanceLabel);
        NarrowChoice[] origins = new NarrowChoice[ChipOrigins.Length];
        for (int index = 0; index < origins.Length; index++)
        {
            string value = OriginValueOf(ChipOrigins[index]);
            origins[index] = new NarrowChoice(value, value, counts.Origins[index], OriginColor(value));
        }

        NarrowChoice[] outcomes = new NarrowChoice[ChipOutcomes.Length];
        for (int index = 0; index < outcomes.Length; index++)
        {
            string value = OutcomeValueOf(ChipOutcomes[index]);
            outcomes[index] = new NarrowChoice(value, t.Word(value), counts.Outcomes[index]);
        }

        List<NarrowFacet> facets =
        [
            new NarrowFacet(OriginFacet, t.Column(OriginFacet), origins),
            new NarrowFacet(OutcomeFacet, t.Column(OutcomeFacet), outcomes),
        ];
        List<NarrowChoice> instances = new(counts.Targets.Count + 1);
        foreach (KeyValuePair<string, long> pair in counts.Targets)
        {
            if (MessagesPage.InstanceOf(pair.Key) is not null)
            {
                instances.Add(new NarrowChoice(pair.Key, _LabelOf(instanceLabel(pair.Key)), pair.Value));
            }
        }

        // A pressed instance the log no longer holds stays as a chip with 0, so the person can release it.
        if (NarrowingOf(narrow).Instance is { Length: > 0 } picked && !counts.Targets.ContainsKey(picked))
        {
            instances.Add(new NarrowChoice(picked, _LabelOf(instanceLabel(picked)), 0));
        }

        if (instances.Count > 0)
        {
            instances.Sort(static (left, right) => string.CompareOrdinal(left.Value, right.Value));
            facets.Add(new NarrowFacet(InstanceFacet, t.Column(InstanceFacet), instances, Multiple: false));
        }

        return facets;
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
        if (MessagesPage.InstanceOf(instance) is not { } id)
        {
            return instance;
        }

        InstanceFace? face = _Composition.Targets.TryGetFace(id, out InstanceFace? found)
            ? found
            : null;
        return InstanceBadge.TipOf(_Composition, _View?.Language ?? "en", id, face);
    }

    #endregion

    #region Refresh

    /// <summary>The log changed on any thread: one coalesced refresh.</summary>
    /// <param name="sender">The log.</param>
    /// <param name="args">The event.</param>
    private void _OnChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>Replaces the rows, counts the chips, and follows the selected call by its sequence number (a call the
    /// log dropped is
    /// gone; the open panel says so).</summary>
    /// <remarks>A refresh that arrives after <see cref="Dispose"/> does nothing: the page is gone.</remarks>
    private void _OnRefresh()
    {
        if (_StopToken.IsCancellationRequested)
        {
            return;
        }

        _Source.Replace(_Composition.Commands.Log.Read());
        _Counts = CountsOf(_Source.All, _Narrowing);
        if (_Selected is { } selected)
        {
            _Selected = FindBySequence(_Source.All, selected.Sequence);
            _SelectedGone = _Selected is null;
        }

        StateHasChanged();
    }

    #endregion

    #region Selection and details

    /// <summary>The outcome text in a language: the word plus the error code when refused or failed (the details and
    /// the copy line).</summary>
    /// <param name="t">The texts.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>The text.</returns>
    private static string _OutcomeOf(BaseTexts t, CommandLogEntry entry) => entry.Error is { } error
        ? t.Word(OutcomeValueOf(entry.Outcome)) + " · " + error
        : t.Word(OutcomeValueOf(entry.Outcome));

    /// <summary>The origin word of the details in a language.</summary>
    /// <param name="t">The texts.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>The word (<c>Window</c>, <c>REST</c>).</returns>
    private static string _OriginOf(BaseTexts t, CommandLogEntry entry) => t.Word(OriginValueOf(entry.Origin));

    /// <summary>The plain fields of an entry for its details: sequence, time, origin, target, command, outcome with the
    /// error code,
    /// and duration. The parameters follow them in a field of their own form (CommandsPage.razor: the shortened mark, a
    /// <see cref="JsonTree"/>, and Copy).</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="zone">The display zone.</param>
    /// <returns>The fields in their shown order; an absent target shows <see cref="DetailsField.Absent"/>. The names
    /// origin, target,
    /// outcome, and duration carry their tooltip (<see cref="BaseTexts.FieldTip"/>).</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static IReadOnlyList<DetailsField> DetailsOf(CommandLogEntry entry, BaseTexts t, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(zone);
        return
        [
            Field("sequence", t.Column("sequence"), DisplayFormat.Count(entry.Sequence)),
            Field("time", t.Column("time"), DisplayFormat.Time(entry.Time, zone)),
            Field("origin", t.Column("origin"), _OriginOf(t, entry)),
            Field("target", t.Column("target"), DetailsField.Text(entry.Target)),
            Field("name", t.Column("command"), entry.Name),
            Field("outcome", t.Column("outcome"), _OutcomeOf(t, entry)),
            Field("duration", t.Column("duration"), DurationOf(entry)),
        ];

        // Every field takes its name's tooltip from the texts by page and id; a name that explains itself gets none
        // (FieldTip null).
        DetailsField Field(string id, string label, string value, bool isLong = false) =>
            new(id, label, value, isLong, t.FieldTip(BasePages.CommandsId, id));
    }

    /// <summary>The entry of a sequence number in a copy of the log.</summary>
    /// <param name="entries">The entries, newest first: strictly falling sequence numbers, as
    /// <see cref="CommandLog.Read"/> lists
    /// them.</param>
    /// <param name="sequence">The sequence number.</param>
    /// <returns>The entry, or null when the log no longer holds it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
    /// <remarks>Searches every entry, not the page's rows: a call the narrowing hides is still in the log, so it is not
    /// gone (the list
    /// drops its selection; the panel then shows no call rather than a gone sentence). Cost: a binary search, O(log
    /// n).</remarks>
    internal static CommandLogEntry? FindBySequence(IReadOnlyList<CommandLogEntry> entries, long sequence)
    {
        ArgumentNullException.ThrowIfNull(entries);
        int low = 0;
        int high = entries.Count - 1;
        while (low <= high)
        {
            // Falling order: a larger sequence number lies further up (a lower index).
            int middle = low + ((high - low) / 2);
            long found = entries[middle].Sequence;
            if (found == sequence)
            {
                return entries[middle];
            }

            if (found > sequence)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return null;
    }

    /// <summary>The row menu (after the list's own Copy): Details with its tooltip (last on every base list page; the
    /// log has no other
    /// row action).</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The entries.</returns>
    private IReadOnlyList<ContextMenuEntry> _RowMenu(CommandLogEntry entry) => [DetailsPageRules.DetailsMenuEntry(() =>
        _OpenDetailsOfAsync(entry))];

    /// <summary>Selects an entry and opens its details (Details in the row menu): the list marks the
    /// entry's row as a click does, the selection renders, then the open runs for it.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>A task.</returns>
    /// <remarks>An entry the list no longer shows (a refresh hid it between the render and the press) keeps the list's
    /// selection as it
    /// was; the panel still opens for the pressed entry, as the press asked.</remarks>
    private async ValueTask _OpenDetailsOfAsync(CommandLogEntry entry)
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

    /// <summary>The selection changed: the active row becomes the selected entry; no active row keeps a gone mark and
    /// marks a selected
    /// entry gone that the log dropped (<see cref="DetailsPageRules.GoneAfterDrop"/>).</summary>
    /// <param name="selection">The selection.</param>
    /// <returns>A task.</returns>
    /// <remarks>The list reports a row number; the entry is read from the rows of that moment and kept by its sequence
    /// number from then
    /// on (<see cref="_OnRefresh"/>). A refresh that moves the selected entry to another row makes the list report that
    /// row, which
    /// reads the same entry again.</remarks>
    private async Task _OnSelectionAsync(ListSelection selection)
    {
        if (selection.Active is not long row)
        {
            _SelectedGone = DetailsPageRules.GoneAfterDrop(_SelectedGone, _Selected, entry => FindBySequence(_Source
                .All, entry.Sequence));
            _Selected = null;
            return;
        }

        _SelectedGone = false;
        CommandLogEntry[] one = new CommandLogEntry[1];
        _Selected = await _Source.ReadAsync(row, one, CancellationToken.None).ConfigureAwait(true) == 1
            ? one[0]
            : null;
    }

    #endregion
}

/// <summary>What the Commands list is filtered by: a text matcher and, per chip group, the pressed values (origins;
/// outcomes; one
/// instance). Each part passes every call while it is empty.</summary>
/// <remarks>Immutable; thread-safe (a <see cref="TextMatcher"/> is). The matcher sees the shown texts of a call (name,
/// target, stored
/// parameters, error code name): the same texts and the same matcher as the <c>text</c> and <c>match</c> of
/// <c>commands.log</c>, so
/// the page and the agent read of the same filter agree.</remarks>
/// <seealso cref="CommandsPage"/>
/// <seealso cref="TextMatcher"/>
internal sealed class CommandNarrowing
{
    #region Parts

    /// <summary>Whether each origin is pressed, by the origin's value.</summary>
    private readonly bool[] _Origins = new bool[CommandsPage.ChipOrigins.Length];

    /// <summary>Whether each outcome is pressed, by the outcome's value.</summary>
    private readonly bool[] _Outcomes = new bool[CommandsPage.ChipOutcomes.Length];

    /// <summary>Whether any origin is pressed; none pressed passes every origin.</summary>
    private readonly bool _AnyOrigin;

    /// <summary>Whether any outcome is pressed; none pressed passes every outcome.</summary>
    private readonly bool _AnyOutcome;

    /// <summary>Creates a filter.</summary>
    /// <param name="matcher">The text matcher of the bar (<see cref="NarrowState.Matcher"/>), or null when the text
    /// hides nothing.</param>
    /// <param name="origins">The pressed origins; empty for any.</param>
    /// <param name="outcomes">The pressed outcomes; empty for any.</param>
    /// <param name="instance">The pressed instance text, or null for any.</param>
    /// <exception cref="ArgumentNullException"><paramref name="origins"/> or <paramref name="outcomes"/> is
    /// null.</exception>
    /// <remarks>An undeclared origin or outcome value is ignored.</remarks>
    internal CommandNarrowing(TextMatcher? matcher, IReadOnlyCollection<CommandOrigin> origins,
        IReadOnlyCollection<CommandOutcome> outcomes,
        string? instance)
    {
        ArgumentNullException.ThrowIfNull(origins);
        ArgumentNullException.ThrowIfNull(outcomes);
        foreach (CommandOrigin origin in origins)
        {
            if ((uint)origin < (uint)_Origins.Length)
            {
                _Origins[(int)origin] = true;
                _AnyOrigin = true;
            }
        }

        foreach (CommandOutcome outcome in outcomes)
        {
            if ((uint)outcome < (uint)_Outcomes.Length)
            {
                _Outcomes[(int)outcome] = true;
                _AnyOutcome = true;
            }
        }

        Matcher = matcher;
        Instance = instance;
        IsEmpty = matcher is null && !_AnyOrigin && !_AnyOutcome && instance is null;
    }

    /// <summary>Nothing filtered: every call passes.</summary>
    internal static CommandNarrowing None { get; } = new(null, [], [], null);

    /// <summary>The text matcher; null when the text hides nothing.</summary>
    internal TextMatcher? Matcher { get; }

    /// <summary>The pressed instance text, or null for any.</summary>
    internal string? Instance { get; }

    /// <summary>Whether the narrowing passes every call: no text, no origin, no outcome, no instance.</summary>
    internal bool IsEmpty { get; }

    #endregion

    #region Parts per call

    /// <summary>Whether a call passes every part.</summary>
    /// <param name="entry">The log entry.</param>
    /// <returns><see langword="true"/> when its origin, outcome, target, and shown texts pass.</returns>
    /// <remarks>Perf: no allocation; the cheap parts run first, the text last.</remarks>
    internal bool Passes(CommandLogEntry entry) =>
        OriginPasses(entry.Origin) && OutcomePasses(entry.Outcome) && InstancePasses(entry.Target) && TextPasses(entry);

    /// <summary>Whether one of a call's shown texts matches <see cref="Matcher"/>: its name, its target, its stored
    /// parameters, or the
    /// name of its error code.</summary>
    /// <param name="entry">The log entry.</param>
    /// <returns><see langword="true"/> without a matcher or when one of them matches.</returns>
    /// <remarks>Perf: up to four <see cref="TextMatcher.Matches"/> calls; no allocation in the literal modes (the error
    /// name is a
    /// constant).
    /// Sync: the shown texts <c>commands.log</c> of NetworkInspector.BaseApp.Core matches (CatalogCommands: name,
    /// target,
    /// parameters, error name); both must name the same texts, or the page and the agent read of the same filter
    /// disagree.</remarks>
    internal bool TextPasses(CommandLogEntry entry) => Matcher is not { } matcher || matcher.Matches(entry.Name)
        || matcher.Matches(entry.Target)
        || matcher.Matches(entry.ParametersJson) || matcher.Matches(CommandsPage.ErrorNameOf(entry.Error));

    /// <summary>Whether the origin part passes an origin: no origin pressed, or this one is.</summary>
    /// <param name="origin">The call's origin.</param>
    /// <returns><see langword="true"/> when it passes; an undeclared origin fails a pressed origin.</returns>
    internal bool OriginPasses(CommandOrigin origin) => !_AnyOrigin || ((uint)origin < (uint)_Origins.Length
        && _Origins[(int)origin]);

    /// <summary>Whether the outcome part passes an outcome: no outcome pressed, or this one is.</summary>
    /// <param name="outcome">The call's outcome.</param>
    /// <returns><see langword="true"/> when it passes; an undeclared outcome fails a pressed outcome.</returns>
    internal bool OutcomePasses(CommandOutcome outcome) =>
        !_AnyOutcome || ((uint)outcome < (uint)_Outcomes.Length && _Outcomes[(int)outcome]);

    /// <summary>Whether the instance part passes a target: none pressed, or the same text (ordinal), as the
    /// <c>instance</c> of
    /// <c>commands.log</c> compares it.</summary>
    /// <param name="target">The call's target text, or null for none.</param>
    /// <returns><see langword="true"/> when it passes; a call without a target fails a pressed instance.</returns>
    internal bool InstancePasses(string? target) => Instance is null || string.Equals(Instance, target, StringComparison
        .Ordinal);

    #endregion
}

/// <summary>The chip counts of one copy of the Commands log under a narrowing.</summary>
/// <param name="Origins">Per origin (by its value) the calls that pass the text, the outcome, and the instance
/// part.</param>
/// <param name="Outcomes">Per outcome (by its value) the calls that pass the text, the origin, and the instance
/// part.</param>
/// <param name="Targets">Per target text of the log the calls that pass the text, the origin, and the outcome part;
/// every target text
/// of the log is a key.</param>
/// <remarks>Immutable after construction (the page builds a new one per count); the page compares instances by
/// reference to know when
/// its chips must be built again.</remarks>
/// <seealso cref="CommandsPage.CountsOf"/>
internal sealed record CommandCounts(long[] Origins, long[] Outcomes, IReadOnlyDictionary<string, long> Targets)
{
    /// <summary>The counts of an empty log.</summary>
    internal static CommandCounts Empty { get; } =
        new(new long[CommandsPage.ChipOrigins.Length], new long[CommandsPage.ChipOutcomes.Length],
            FrozenDictionary<string, long>.Empty);
}
