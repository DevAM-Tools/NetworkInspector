// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages;

/// <summary>One row of the Plugins page: the host's row and its load-order position.</summary>
/// <param name="Index">The load-order position: the id the list keeps the selection and the reading place by
/// (<see cref="SnapshotRowSource{T}"/>).</param>
/// <param name="Row">The row.</param>
/// <remarks>The page follows its selected plugin across refreshes by its place (<see cref="PluginsPage.FindPlace"/>),
/// not by
/// equality: every refresh builds new rows, because a counted fault or a disable changes the state.</remarks>
internal sealed record PluginPageRow(int Index, PluginRow Row);

/// <summary>The contributions of one kind in a plugin's details.</summary>
/// <param name="Kind">The kind id.</param>
/// <param name="Items">The contributions of the kind in record order; at least one.</param>
internal sealed record ContributionGroup(string Kind, IReadOnlyList<ContributionItem> Items);

/// <summary>The base page Plugins: every plugin in load order as an entry (<see cref="EntryList{TItem}"/>): its state
/// as stripe and
/// word, its UI name and version over its path, and as facts its kinds, license, a contribution summary in words
/// (<c>1 page · 4 commands</c>), and its load time; a failed or skipped plugin shows its reason on a line of its own
/// below the path.
/// No entry opens in place: the details of the selected plugin show in a panel at the bottom
/// (<see cref="DetailsPanel{TItem}"/>),
/// opened by Enter, a double click, Details in the row menu, or the top row's Details tool, with its contributions in
/// one closable group per kind (<see cref="PluginDetails"/>: name over full description) and then the remaining fields
/// (name,
/// required host, origin, faults, the full reason). The top row's tool Plugin paths opens Settings at
/// <c>plugins.paths</c>; the
/// prescan summary stands above the list.</summary>
/// <remarks>The rows are <see cref="PluginHost.Rows"/>, the same rows <c>plugins.list</c> answers (one source for page
/// and agents).
/// <see cref="PluginHost.Changed"/> fires on a commit, a counted fault, and a disable, so every open window shows the
/// new state at once
/// (through one coalescer, at most ten per second); the selected plugin is followed by its place
/// (<see cref="FindPlace"/>). Names,
/// descriptions, and reasons are plugin text: they render as text; the entry cuts its reason line with an ellipsis and
/// the shell's
/// bounded tooltip, the details show every text complete. Render mode: its parent's (Interactive Server in the shell).
/// Not
/// thread-safe: the renderer calls it on the window's dispatcher. Architecture: docs/architecture.md § BaseApp (Base
/// page flows).
/// Sync: README § Base pages (Plugins).</remarks>
public partial class PluginsPage : IDisposable
{
    #region Services and state

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's view state (visibility, for the coalescer).</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>Runs commands with origin Ui (the Plugin paths tool).</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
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
    public PluginsPage() => _StopToken = _Stop.Token;

    /// <summary>The rows.</summary>
    private SnapshotRowSource<PluginPageRow> _Source = null!;

    /// <summary>Follows the host.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The selected plugin's row, or null.</summary>
    private PluginPageRow? _Selected;

    /// <summary>Whether the selected plugin left the rows (a changed plugin set) while it was selected; the open panel
    /// then says so
    /// instead of showing another plugin. Cleared by the next selection or open.</summary>
    private bool _SelectedGone;

    /// <summary>The details panel of the selected plugin.</summary>
    private DetailsPanel<PluginPageRow>? _Details;

    /// <summary>The entry list (Details in an entry's menu selects its row through it).</summary>
    private EntryList<PluginPageRow>? _List;

    /// <summary>Whether the details panel is open in this window (the Details tool's pressed state).</summary>
    private bool _DetailsOpen;

    /// <summary>The contribution kinds whose group a person closed in this window's details;
    /// <see cref="PluginDetails"/> changes it,
    /// so a closed group stays closed while the person moves from plugin to plugin.</summary>
    /// <remarks>In memory for the page's life: a new visit opens every group again. At most one entry per kind id the
    /// plugins
    /// record (tens).</remarks>
    private readonly HashSet<string> _ClosedKinds = new(StringComparer.Ordinal);

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <inheritdoc/>
    /// <remarks>Stops the host subscription and the coalescer, in that order, after marking the page gone.</remarks>
    public void Dispose()
    {
        _Composition.Plugins.Changed -= _OnChanged;
        _Stop.Cancel();
        _Refresh?.Dispose();
        _Stop.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        _Source = new SnapshotRowSource<PluginPageRow>(static row => row.Index, _Composition.Messages);
        _Source.Replace(_Rows());

        // The panel restores its open state of this window; the tool starts with the same state.
        _DetailsOpen = _Session.IsDetailsOpen(BasePages.PluginsId);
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
        _Composition.Plugins.Changed += _OnChanged;
        _Refresh.Signal();
    }

    #endregion

    #region Top row and prescan summary

    /// <summary>The top row's tools, built per render in the window language: Details opens or closes the details of
    /// the selected
    /// plugin (first, as on every base list page), and Plugin paths opens Settings at the setting
    /// <c>plugins.paths</c>. Sync: the UI
    /// tests (data-tool=details, plugin-paths).</summary>
    private IReadOnlyList<Tool> _Tools =>
    [
        DetailsPageRules.DetailsTool(_T, _DetailsOpen, _Selected is not null, _ToggleDetailsAsync),
        new(_PluginPathsToolId, _T.PluginPathsTool, Icons.Settings, _T.PluginPathsToolTip, _OpenPluginPathsAsync),
    ];

    /// <summary>The id of the Plugin paths tool (its <c>data-tool</c> hook).</summary>
    private const string _PluginPathsToolId = "plugin-paths";

    /// <summary>The parameters of <c>ui.navigate</c> that open Settings at <c>plugins.paths</c>: the Application tab,
    /// the plugins
    /// group only, and the key as the search, so the row shows alone and in view.</summary>
    /// <remarks>
    /// Sync: the settings group <c>plugins</c> of <c>BaseSettings</c> and the key of <c>PluginPathsSetting</c>; the
    /// page
    /// id <c>settings</c> of <c>BasePages.All</c>.</remarks>
    internal const string PluginPathsNavigation =
        "{\"page\":\"settings\",\"parameters\":{\"tab\":\"application\",\"group\":\"plugins\",\"search\":\"plugins.paths\"}}";

    /// <summary>The Plugin paths tool: <c>ui.navigate</c> with origin Ui to <see cref="PluginPathsNavigation"/>, so
    /// every window
    /// follows, as a link from an agent would; a refusal shows as the command's toast.</summary>
    /// <returns>A task.</returns>
    private async Task _OpenPluginPathsAsync() =>
        _ = await _Commands.RunAsync("ui.navigate", PluginPathsNavigation).ConfigureAwait(true);

    /// <summary>The prescan summary line.</summary>
    private string _Summary
    {
        get
        {
            PrescanSummary summary = _Composition.Plugins.Scan.Summary;
            return _T.PrescanSummary(summary.CandidateFiles, summary.InspectedFiles, summary.CachedFiles, summary
                .PluginAssemblies,
                (long)summary.InspectionTime.TotalMilliseconds);
        }
    }

    #endregion

    #region Entries

    /// <summary>The most kinds a contribution summary names before it ends with how many it leaves out. A display rule:
    /// the summary
    /// stays one short fact; the details list every kind.</summary>
    internal const int SummaryKinds = 4;

    /// <summary>The order of the kinds in a summary and of the groups in the details: pages first, then commands, then
    /// the
    /// other kinds of the base; a kind not listed (an application's own builder may record one) follows in the order it
    /// first
    /// occurs.</summary>
    /// <remarks>A fixed order puts the same kind at the same place in every entry, so a person compares plugins at a
    /// glance; pages and
    /// commands lead as in the requirement's example (<c>1 page · 4 commands</c>).
    /// Sync: the kind ids of <c>BasePluginBuilder</c> and
    /// of <c>WebPluginBuilder</c> (BaseApplication.cs), and the kind words of
    /// <see cref="BaseTexts.ContributionKindWords"/>.</remarks>
    internal static readonly string[] KindOrder =
        ["page", "command", "popup", "widget", "settings", "status", "statusitem", "menuentry", "menusubmenu", "action", "subjectkind", "closeimpact",
            "closingwork", "welcome", "texts"];

    /// <summary>The fact names and the table of the list in the language they were built in: <c>Kinds</c>,
    /// <c>License</c>,
    /// <c>Contributions</c>, and <c>Load time</c>; the headings <c>State</c> and <c>Plugin</c>.</summary>
    private (BaseTexts Texts, IReadOnlyList<string> Names, EntryTable Table)? _ListTextsState;

    /// <summary>The fact names and the table in the window language; the same instances until the language changes, so
    /// the list builds
    /// its root attribute and its column style once per language (<see cref="EntryList{TItem}.FactNames"/>,
    /// <see cref="EntryList{TItem}.Table"/>). The card shows each name before its value; the table heads its fact
    /// columns with them.</summary>
    /// <remarks>The widths in rem: the kinds 8, the license 8, the contribution summary 12, the load time 6; a longer
    /// value ends in an
    /// ellipsis and shows whole in its tooltip. Sync: the fact positions of <see cref="FactsOf"/>.</remarks>
    private (BaseTexts Texts, IReadOnlyList<string> Names, EntryTable Table) _ListTexts
    {
        get
        {
            BaseTexts t = _T;
            if (_ListTextsState is not { } state || !ReferenceEquals(state.Texts, t))
            {
                state = (t, [t.Column("kinds"), t.Column("license"), t.Column("contributions"), t.Column("loadTime")],
                    new EntryTable(t.Column("state"), t.Column("uiName"), [8, 8, 12, 6]));
                _ListTextsState = state;
            }

            return state;
        }
    }

    /// <summary>The fact names in the window language (<see cref="_ListTexts"/>).</summary>
    private IReadOnlyList<string> _FactNames => _ListTexts.Names;

    /// <summary>The table form of the list in the window language (<see cref="_ListTexts"/>): State, Plugin, Kinds,
    /// License,
    /// Contributions, Load time.</summary>
    private EntryTable _Table => _ListTexts.Table;

    /// <summary>What an entry shows in the window language, without tools: its actions (the list's Copy, Details) live
    /// in its row menu
    /// only, which its More opens (<see cref="_RowMenu"/>).</summary>
    /// <param name="row">The row.</param>
    /// <returns>The entry's view.</returns>
    /// <remarks>Perf: called by the list once per rendered row and render; no tool is built per row.</remarks>
    private EntryView _EntryOf(PluginPageRow row) => EntryOf(row.Row, _T, []);

    /// <summary>What a plugin's entry shows: its state as tone and word, the title (<see cref="TitleOf"/>), the path as
    /// the second
    /// line with the full path as its tooltip, the reason line of a failed or skipped plugin (<see cref="NoteOf"/>),
    /// the facts
    /// (<see cref="FactsOf"/>), and the given tools.</summary>
    /// <param name="row">The row.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="tools">The entry's tools.</param>
    /// <returns>The view; a row without a path has no second line.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>The path's tooltip shows also when the path fits: the requirement names the full path in a tooltip, and
    /// a person
    /// checks which file a plugin came from without measuring whether the line is cut.</remarks>
    internal static EntryView EntryOf(PluginRow row, BaseTexts t, IReadOnlyList<Tool> tools)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(tools);
        string? path = row.Path.Length > 0
            ? row.Path
            : null;
        return new EntryView(ToneOf(row.State), t.Word(StateValueOf(row.State)), TitleOf(row), path, FactsOf(row, t),
            tools, detailTip: path,
            note: NoteOf(row));
    }

    /// <summary>The tone of a state: loaded is done, starting and waiting running, failed failed, skipped
    /// idle.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The tone; an undeclared state value counts as idle.</returns>
    internal static EntryTone ToneOf(PluginState state) => state switch
    {
        PluginState.Loaded => EntryTone.Done,
        PluginState.Starting or PluginState.Waiting => EntryTone.Running,
        PluginState.Failed => EntryTone.Failed,
        _ => EntryTone.Idle,
    };

    /// <summary>The value of a state as <c>plugins.list</c> writes it and the base's words look it up: its name in
    /// lower case.</summary>
    /// <param name="state">The state.</param>
    /// <returns>For example <c>loaded</c>; an undeclared value is <c>skipped</c>, the last one.</returns>
    /// <remarks>Perf: a switch over constants, so no <see cref="Enum.ToString()"/> allocates per rendered
    /// row.</remarks>
    internal static string StateValueOf(PluginState state) => state switch
    {
        PluginState.Waiting => "waiting",
        PluginState.Starting => "starting",
        PluginState.Loaded => "loaded",
        PluginState.Failed => "failed",
        _ => "skipped",
    };

    /// <summary>The main line of an entry: the UI name and the version; for a file the scan could not read (it has no
    /// version) the
    /// file name with its extension, as the person named or dropped it.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The title; <see cref="DetailsField.Absent"/> when the row has no readable name at all.</returns>
    /// <remarks>Without a version the row's UI name is the file name without its extension (<see cref="PluginRow"/>),
    /// which hides
    /// whether the file is a <c>.dll</c> at all; the file name keeps that visible.</remarks>
    internal static string TitleOf(PluginRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        string title = row.Version.Length > 0
            ? Invariant($"{row.UiName} {row.Version}")
            : Path.GetFileName(row.Path);
        if (string.IsNullOrWhiteSpace(title))
        {
            title = row.UiName;
        }

        return string.IsNullOrWhiteSpace(title)
            ? DetailsField.Absent
            : title;
    }

    /// <summary>
    /// The hook of the reason line (<c>data-test</c>). Sync: the Plugins journeys (PluginsPageTests).
    /// </summary>
    internal const string ReasonHook = "plugin-reason";

    /// <summary>The reason line of an entry: the reason of a failed or skipped plugin, on a line of its own below the
    /// path.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The reason cut for one line (<see cref="LineText"/>) with the hook <see cref="ReasonHook"/>; null for
    /// another state
    /// and for a row without a reason (or with only white space, which says nothing).</returns>
    /// <remarks>A loaded plugin can carry a reason too (a newer plugin of the same name superseded another); it shows
    /// in the details
    /// fields only, because the entry's state already says all is well. The full reason is in the details
    /// (<see cref="FieldsOf"/>).</remarks>
    internal static EntryNote? NoteOf(PluginRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.State is PluginState.Failed or PluginState.Skipped && !string.IsNullOrWhiteSpace(row.Reason)
            ? new EntryNote(LineText(row.Reason), ReasonHook)
            : null;
    }

    /// <summary>The facts of an entry, always four in fixed positions: the kinds, the license, the contribution
    /// summary, and the load
    /// time; a value the row does not have is the empty text at its position, which the entry list does not
    /// show.</summary>
    /// <param name="row">The row.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <returns>The four facts.</returns>
    /// <remarks>Why fixed positions: the list names each fact by its position
    /// (<see cref="EntryList{TItem}.FactNames"/>, the card's
    /// names and the table's columns), so a missing kind must not move the license under the heading Kinds. A waiting
    /// plugin has no
    /// summary: its contributions exist only after the load, so <c>no contributions</c> would be wrong. A failed or
    /// skipped one shows
    /// <c>no contributions</c>, which is true. Kinds are absent for a file the scan could not read, the load time
    /// before the load.
    /// Sync: the names of <see cref="_ListTexts"/>.</remarks>
    internal static IReadOnlyList<string> FactsOf(PluginRow row, BaseTexts t)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(t);
        string kinds = row.Kinds.Count > 0
            ? string.Join(", ", row.Kinds)
            : string.Empty;
        string summary = row.State != PluginState.Waiting
            ? SummaryOf(row.Contributions, t)
            : string.Empty;
        string loadTime = row.LoadTime is { } time
            ? LoadTimeOf(time)
            : string.Empty;
        return [kinds, row.License, summary, loadTime];
    }

    /// <summary>The contribution summary of a plugin: up to <see cref="SummaryKinds"/> kinds in
    /// <see cref="KindOrder"/>, each with its
    /// count in words (<c>1 page · 4 commands</c>), then how many kinds it leaves out (<c>+2 more</c>).</summary>
    /// <param name="counts">The counts per kind (<see cref="PluginRow.Contributions"/>).</param>
    /// <param name="t">The texts of the window language.</param>
    /// <returns>The summary; <see cref="BaseTexts.NoContributions"/> without a contribution.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static string SummaryOf(IReadOnlyList<ContributionCount> counts, BaseTexts t)
    {
        ArgumentNullException.ThrowIfNull(counts);
        ArgumentNullException.ThrowIfNull(t);
        if (counts.Count == 0)
        {
            return t.NoContributions;
        }

        // The first kinds in the fixed order, then one part for the rest, so the fact stays short with any number of
        // kinds.
        ContributionCount[] ordered = Ordered(counts);
        int shown = Math.Min(ordered.Length, SummaryKinds);
        List<string> parts = new(SummaryKinds + 1);
        for (int index = 0; index < shown; index++)
        {
            parts.Add(t.ContributionKindCount(ordered[index].Kind, ordered[index].Count));
        }

        if (ordered.Length > shown)
        {
            parts.Add(t.MoreContributionKinds(ordered.Length - shown));
        }

        return string.Join(" · ", parts);
    }

    /// <summary>The counts in <see cref="KindOrder"/>; kinds not listed follow in their order.</summary>
    /// <param name="counts">The counts in the order each kind first occurs.</param>
    /// <returns>A new array.</returns>
    /// <remarks>A stable order: the rank of the kind, then the position in <paramref name="counts"/>, so two unlisted
    /// kinds never
    /// swap between two refreshes. Cost: one sort of at most a few tens of kinds per rendered entry.</remarks>
    internal static ContributionCount[] Ordered(IReadOnlyList<ContributionCount> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        (int Rank, int Position, ContributionCount Count)[] ranked = new (int, int, ContributionCount)[counts.Count];
        for (int index = 0; index < ranked.Length; index++)
        {
            int rank = Array.IndexOf(KindOrder, counts[index].Kind);
            if (rank < 0)
            {
                rank = KindOrder.Length;
            }

            ranked[index] = (rank, index, counts[index]);
        }

        Array.Sort(ranked, static (left, right) => left.Rank != right.Rank
            ? left.Rank.CompareTo(right.Rank)
            : left.Position.CompareTo(right.Position));
        ContributionCount[] ordered = new ContributionCount[ranked.Length];
        for (int index = 0; index < ranked.Length; index++)
        {
            ordered[index] = ranked[index].Count;
        }

        return ordered;
    }

    /// <summary>The load time in whole milliseconds.</summary>
    /// <param name="time">The load time.</param>
    /// <returns>For example <c>12 ms</c>.</returns>
    internal static string LoadTimeOf(TimeSpan time) => Invariant($"{time.TotalMilliseconds:F0} ms");

    /// <summary>A plugin text cut for a one-line display: at most one character more than the tooltip shows
    /// (<see cref="TooltipBound.Characters"/>), so the line holds everything its tooltip can show and the shell still
    /// adds the note
    /// that the text continues.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text itself when it is at most <see cref="TooltipBound.Characters"/> + 1 characters long, else its
    /// start of that
    /// length (one character more when the cut would split a surrogate pair).</returns>
    /// <remarks>Perf: a plugin with hundreds of contributions of a few thousand characters each would otherwise send
    /// every character
    /// to the window on each render, although the line shows one line and the tooltip at most 600 characters. The full
    /// text stays in
    /// <c>plugins.list</c> (descriptions) and in the details (descriptions and the reason).</remarks>
    internal static string LineText(string text) => TextClip.Prefix(text, TooltipBound.Characters + 1);

    /// <summary>The copy line of an entry (the list's Copy).</summary>
    /// <param name="row">The row.</param>
    /// <returns>The line.</returns>
    private string _CopyLine(PluginPageRow row) => CopyLineOf(row.Row, _T);

    /// <summary>The copy line of a plugin: UI name, name, version, required host, kinds, path, state, reason, origin,
    /// license, the
    /// contribution summary, faults, and load time, tab-separated; an absent value is empty.</summary>
    /// <param name="row">The row.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static string CopyLineOf(PluginRow row, BaseTexts t)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(t);
        string loadTime = row.LoadTime is { } time
            ? LoadTimeOf(time)
            : string.Empty;
        return string.Join('\t', row.UiName, row.Name, row.Version, row.RequiresHost, string.Join(", ", row.Kinds), row
            .Path,
            t.Word(StateValueOf(row.State)), row.Reason ?? string.Empty, t.Word(OriginWord(row.Origin)), row.License,
            SummaryOf(row.Contributions, t), row.Faults.ToString(CultureInfo.InvariantCulture), loadTime);
    }

    #endregion

    #region Details content

    /// <summary>The contributions of a plugin by kind for its details: one group per kind in <see cref="KindOrder"/>,
    /// each with
    /// its items in record order.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The groups; empty without a contribution.</returns>
    /// <remarks>Cost: one pass over the items per kind, O(k·n) for k kinds and n items (tens of kinds, hundreds of
    /// items), only for a
    /// plugin whose details render.</remarks>
    internal static IReadOnlyList<ContributionGroup> GroupsOf(PluginRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        ContributionCount[] kinds = Ordered(row.Contributions);
        List<ContributionGroup> groups = new(kinds.Length);
        foreach (ContributionCount kind in kinds)
        {
            List<ContributionItem> items = new(kind.Count);
            foreach (ContributionItem item in row.Items)
            {
                if (string.Equals(item.Kind, kind.Kind, StringComparison.Ordinal))
                {
                    items.Add(item);
                }
            }

            // Invariant: the counts come from the items (PluginHost), so a kind always has items; a kind without any is
            // skipped.
            if (items.Count > 0)
            {
                groups.Add(new ContributionGroup(kind.Kind, items));
            }
        }

        return groups;
    }

    /// <summary>The fields an entry leaves out, for its details after the groups: name, required host, origin, faults,
    /// and the full
    /// reason.</summary>
    /// <param name="row">The row.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <returns>The fields in their shown order; an absent required host shows <see cref="DetailsField.Absent"/>, a row
    /// without a
    /// reason has no reason field. The names required host, origin, and faults carry their tooltip
    /// (<see cref="BaseTexts.FieldTip"/>).</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>The reason is a long field (preformatted, with Copy): it is the whole text the second line
    /// cuts.</remarks>
    internal static IReadOnlyList<DetailsField> FieldsOf(PluginRow row, BaseTexts t)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(t);
        List<DetailsField> fields =
        [
            Field("name", t.Column("name"), DetailsField.Text(row.Name)),
            Field("requiresHost", t.Column("requiresHost"), DetailsField.Text(row.RequiresHost)),
            Field("origin", t.Column("origin"), t.Word(OriginWord(row.Origin))),
            Field("faults", t.Column("faults"), row.Faults.ToString(CultureInfo.InvariantCulture)),
        ];
        if (!string.IsNullOrEmpty(row.Reason))
        {
            fields.Add(Field("reason", t.Column("reason"), row.Reason, isLong: true));
        }

        return fields;

        // Every field takes its name's tooltip from the texts by page and id; a name that explains itself gets none
        // (FieldTip null).
        DetailsField Field(string id, string label, string value, bool isLong = false) =>
            new(id, label, value, isLong, t.FieldTip(BasePages.PluginsId, id));
    }

    /// <summary>The origin word of <c>plugins.list</c> (<c>builtIn</c>, <c>application</c>, <c>setting</c>): the key of
    /// its shown
    /// text.</summary>
    /// <param name="origin">The origin.</param>
    /// <returns>The word.</returns>
    /// <remarks>
    /// Sync: the camel-case enum names <c>plugins.list</c> writes (BaseJson) and the words of
    /// <see cref="BaseTexts.Word"/>.
    /// </remarks>
    internal static string OriginWord(PluginOrigin origin) => origin switch
    {
        PluginOrigin.BuiltIn => "builtIn",
        PluginOrigin.Application => "application",
        _ => "setting",
    };

    #endregion

    #region Refresh

    /// <summary>The rows with their positions.</summary>
    /// <returns>The rows.</returns>
    private List<PluginPageRow> _Rows() => [.. _Composition.Plugins.Rows().Select(static (row, index) =>
        new PluginPageRow(index, row))];

    /// <summary>The host changed on any thread: one coalesced refresh.</summary>
    /// <param name="sender">The host.</param>
    /// <param name="args">The event.</param>
    private void _OnChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>Replaces the rows (their state, faults, and load time change while they show) and follows the selected
    /// plugin by its
    /// place (<see cref="FindPlace"/>): its details show the new state; a plugin whose place is gone marks the
    /// selection gone.</summary>
    /// <remarks>A refresh that arrives after <see cref="Dispose"/> does nothing: the page is gone.</remarks>
    private void _OnRefresh()
    {
        if (_StopToken.IsCancellationRequested)
        {
            return;
        }

        List<PluginPageRow> rows = _Rows();
        _Source.Replace(rows);
        if (_Selected is { } selected)
        {
            _Selected = FindPlace(rows, selected);
            _SelectedGone = _Selected is null;
        }

        StateHasChanged();
    }

    /// <summary>The row of the same plugin at the same place in new rows: the same load-order position, unique name,
    /// and file.</summary>
    /// <param name="rows">The new rows, by position.</param>
    /// <param name="row">The row to find again.</param>
    /// <returns>The new row, or null when the rows hold another plugin at that position or none.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>A place, not the state: a counted fault or a disable changes the row, and the details must follow it.
    /// Cost: one index
    /// look-up.</remarks>
    internal static PluginPageRow? FindPlace(IReadOnlyList<PluginPageRow> rows, PluginPageRow row)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(row);
        if (row.Index < 0 || row.Index >= rows.Count)
        {
            return null;
        }

        PluginPageRow found = rows[row.Index];
        return string.Equals(found.Row.Name, row.Row.Name, StringComparison.Ordinal) && string.Equals(found.Row.Path,
            row.Row.Path, StringComparison.Ordinal)
            ? found
            : null;
    }

    #endregion

    #region Selection and details

    /// <summary>The row menu (after the list's own Copy): Details with its tooltip, last as on every base list page (a
    /// plugin has no
    /// other row action).</summary>
    /// <param name="row">The row.</param>
    /// <returns>The entries.</returns>
    private IReadOnlyList<ContextMenuEntry> _RowMenu(PluginPageRow row) => [DetailsPageRules.DetailsMenuEntry(() =>
        _OpenDetailsOfAsync(row))];

    /// <summary>Selects a plugin and opens its details (Details in the row menu): the list marks the
    /// plugin's row as a click does, the selection renders, then the open runs for it.</summary>
    /// <param name="row">The row.</param>
    /// <returns>A task.</returns>
    private async ValueTask _OpenDetailsOfAsync(PluginPageRow row)
    {
        if (_List is { } list)
        {
            _ = await list.SelectAsync(row).ConfigureAwait(true);
        }

        _Selected = row;
        _SelectedGone = false;
        StateHasChanged();
        if (_Details is { } details)
        {
            await details.OpenAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Enter or a double click on the list opens the details of the selected plugin.</summary>
    /// <param name="selection">The selection (the page holds its row already).</param>
    /// <returns>A task.</returns>
    private Task _OnEnterAsync(ListSelection selection) => _Details is { } details && selection.Active is not null
        ? details.OpenAsync()
        : Task.CompletedTask;

    /// <summary>The Details tool: opens the details of the selected plugin, or closes the open panel.</summary>
    /// <returns>A task.</returns>
    private Task _ToggleDetailsAsync() => _Details is { } details
        ? details.ToggleAsync()
        : Task.CompletedTask;

    /// <summary>The panel opened or closed: the Details tool shows the state (the callback renders the page).</summary>
    /// <param name="open">Whether the panel is open now.</param>
    private void _OnDetailsOpenChanged(bool open) => _DetailsOpen = open;

    /// <summary>The selection changed: the active row becomes the selected plugin; no active row keeps a gone mark and
    /// marks a
    /// selected plugin gone whose place left the rows (<see cref="DetailsPageRules.GoneAfterDrop"/>).</summary>
    /// <param name="selection">The selection.</param>
    /// <returns>A task.</returns>
    private async Task _OnSelectionAsync(ListSelection selection)
    {
        if (selection.Active is not long index)
        {
            _SelectedGone = DetailsPageRules.GoneAfterDrop(_SelectedGone, _Selected, row => FindPlace(_Source.All,
                row));
            _Selected = null;
            return;
        }

        _SelectedGone = false;
        PluginPageRow[] one = new PluginPageRow[1];
        _Selected = await _Source.ReadAsync(index, one, CancellationToken.None).ConfigureAwait(true) == 1
            ? one[0]
            : null;
    }

    #endregion
}
