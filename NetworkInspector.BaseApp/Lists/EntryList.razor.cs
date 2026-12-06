// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>
/// A list of things with a state, built on <see cref="VirtualList{TItem}"/>: each entry shows a stripe in the color of
/// its
/// <see cref="EntryTone"/> together with its state word, a main line with an optional instance badge and mark chip
/// (plain or toned)
/// after it, an optional muted second line (with an optional tooltip of its own, <see cref="EntryView.DetailTip"/>), an
/// optional
/// line of its own below it (<see cref="EntryNote"/>), trailing facts (with one name and one tooltip per position,
/// <see cref="FactNames"/> and <see cref="FactTips"/>), an optional progress (a bar with its percent or a pulse,
/// <see cref="EntryProgress"/>), and its tools, and may expand in place (<see cref="Expanded"/>). Where the list's own
/// width is below
/// 36rem each entry is a card of at most three lines: state word, main line, and More; the second line; the
/// facts, each led by its name, and the progress; an entry with a note has the note as one more line below the second.
/// Every
/// tool of the entry hides in the card: the owner's row menu (<see cref="ContextMenu"/>, opened by More) holds its
/// action. More shows
/// at every width; the row menu opens without the header <c>Row {n}</c>
/// (<see cref="VirtualList{TItem}.NumberRowsInMenu"/>).
/// With a <see cref="Table"/> the list skips the one-line form: where all its columns fit, one heading row names them
/// and every entry
/// lies on the same columns (state, main line, one column per fact, progress, More); below that width each entry is the
/// card.
/// Without rows the list shows <see cref="EmptyText"/>.
/// </summary>
/// <typeparam name="TItem">The item type. Expansion is kept per item with the default equality comparer of
/// <typeparamref name="TItem"/>: items that compare equal after a re-read (a record, or the same instance) stay
/// expanded.</typeparam>
/// <remarks>
/// <para>The virtual list does the reading, scrolling, selection, keys, copy, row menu, and row tooltips; this
/// component draws each
/// rendered row from <see cref="Entry"/>, called once per rendered row and render, never for rows that are not
/// rendered. Rows have
/// measured heights (<see cref="MeasuredRowHeights"/>, created once per source), so an expanded entry pushes the next
/// one down
/// instead of covering it. A throwing <see cref="Entry"/> shows that row as a failed entry
/// (<c>This entry could not be shown.</c>)
/// and writes one Error per list (<c>Entry list {name}: …</c>); the other rows stay.</para>
/// <para>Every text renders as text. The form switch is a container query on the list's own width (Styles/lists.css §
/// Entry list),
/// never on the window. Render mode: its parent's (Interactive Server in the shell). Not thread-safe: the renderer
/// calls it on the
/// window's dispatcher. Sync: README § Lists (entry list).</para>
/// </remarks>
/// <example><code>
/// &lt;EntryList TItem="JobRow" Source="@_Jobs" AccessibleName="Jobs" EmptyText="No jobs."
///            Entry="@(job =&gt; new EntryView(EntryTone.Running, "running", job.Name, job.Status, [job.Elapsed]))"&gt;
///     &lt;Expanded Context="job"&gt;&lt;pre&gt;@job.Log&lt;/pre&gt;&lt;/Expanded&gt;
/// &lt;/EntryList&gt;
/// </code></example>
/// <seealso cref="EntryView"/>
/// <seealso cref="VirtualList{TItem}"/>
public sealed partial class EntryList<TItem> : IAsyncDisposable
{
    #region Configuration and state

    /// <summary>The height of an entry before the browser measured it: <c>--list-entry</c> at UI scale 100 % with a
    /// mouse, in px.
    /// The browser reports the real heights of rendered rows; this only places rows not yet measured.</summary>
    /// <remarks>Sync: <c>list-entry</c> of NetworkInspector.BaseApp/Styling/StyleValues.cs (2.5rem).</remarks>
    private const double _EstimatedEntryPx = 40;

    /// <summary>The expanded items; compared with the default equality comparer of <typeparamref name="TItem"/>, so a
    /// re-read item
    /// that equals the expanded one stays expanded. Holds only items a person expanded (one per click), cleared with
    /// the source.</summary>
    private readonly HashSet<TItem> _Expanded = [];

    /// <summary>The measured heights of the current source; replaced together with the source.</summary>
    private MeasuredRowHeights _Heights = new(_EstimatedEntryPx);

    /// <summary>The source the heights and the expansion belong to.</summary>
    private RowSource<TItem>? _Source;

    /// <summary>Whether a throwing <see cref="Entry"/> was reported (its one Error per list is written).</summary>
    private bool _EntryFailed;

    /// <summary>The virtual list this component draws its entries on; null before the first render.</summary>
    private VirtualList<TItem>? _List;

    /// <summary>The entries. Required.</summary>
    [Parameter, EditorRequired]
    public RowSource<TItem> Source { get; set; } = null!;

    /// <summary>The accessible name of the list; also the owner named by the Errors of failing entries and tools.
    /// Required, not
    /// empty.</summary>
    [Parameter, EditorRequired]
    public string AccessibleName { get; set; } = string.Empty;

    /// <summary>What an item shows; called once per rendered row and render. Required.</summary>
    [Parameter, EditorRequired]
    public Func<TItem, EntryView> Entry { get; set; } = null!;

    /// <summary>The expanded part of an item, rendered below its lines while a person expanded it; null gives entries
    /// no expand
    /// button.</summary>
    [Parameter]
    public RenderFragment<TItem>? Expanded { get; set; }

    /// <summary>What the list says while it has no entry (what will appear there); null keeps the base list's
    /// text.</summary>
    [Parameter]
    public string? EmptyText { get; set; }

    /// <summary>One tooltip per fact position, in the window language (<c>[null, "First · latest arrival"]</c>: the
    /// second fact of
    /// every entry shows that tooltip, the first none); null, empty, or only nulls for none. A fact cut by an ellipsis
    /// shows its own
    /// text first.</summary>
    /// <remarks>Perf: the texts are written once on the list root (<c>data-fact-tips</c>, a JSON array) and each fact
    /// names only its
    /// position (<c>data-fact-index</c>), so no rendered row carries a tooltip text. The JSON is built again only when
    /// the
    /// parameter is another list instance: keep one list per language instead of building a new one on each render.
    /// Sync:
    /// wwwroot/shell.js tipOf (the fact tooltip).</remarks>
    [Parameter]
    public IReadOnlyList<string?>? FactTips { get; set; }

    /// <summary>One name per fact position, in the window language (<c>["Count", "First · latest"]</c>); null or empty
    /// for none. The
    /// card form shows each name before its fact's value (<c>Count 4</c>); the one-line form shows the value alone and
    /// uses the name as
    /// the fact's tooltip where <see cref="FactTips"/> has none at that position. A name past the last fact of an entry
    /// shows
    /// nowhere, and a fact past the last name shows without one.</summary>
    /// <remarks>The names are by position, so an owner cannot name a fact that does not exist. Perf: the names join the
    /// tooltips of
    /// the root attribute once per list instance (<see cref="AdoptFactTips"/>); a card renders the name text of its
    /// facts only. Keep
    /// one list per language, as for <see cref="FactTips"/>. Sync: Styles/lists.css § Entry list (ni-entry-fact-name).
    /// </remarks>
    [Parameter]
    public IReadOnlyList<string>? FactNames { get; set; }

    /// <summary>The <see cref="FactTips"/> list the cached <see cref="FactTipsJson"/> was built from.</summary>
    private IReadOnlyList<string?>? _FactTipsOf;

    /// <summary>The <see cref="FactNames"/> list the cached <see cref="FactTipsJson"/> was built from.</summary>
    private IReadOnlyList<string>? _FactNamesOf;

    /// <summary>The value of the root's <c>data-fact-tips</c>: per position the <see cref="FactTips"/> entry, else the
    /// <see cref="FactNames"/> entry, as a JSON array, or null (no attribute) when no position has either.</summary>
    internal string? FactTipsJson { get; private set; }

    /// <summary>The copy text of an entry (<see cref="VirtualList{TItem}.CopyText"/>).</summary>
    [Parameter]
    public Func<TItem, string>? CopyText { get; set; }

    /// <summary>The owner's row menu entries after the base Copy
    /// (<see cref="VirtualList{TItem}.ContextMenu"/>).</summary>
    [Parameter]
    public Func<TItem, IReadOnlyList<ContextMenuEntry>>? ContextMenu { get; set; }

    /// <summary>The tooltip of an entry, computed when it shows
    /// (<see cref="VirtualList{TItem}.RowTooltip"/>).</summary>
    [Parameter]
    public Func<TItem, string?>? RowTooltip { get; set; }

    /// <summary>Raised after the selection changed (<see cref="VirtualList{TItem}.SelectionChanged"/>).</summary>
    [Parameter]
    public EventCallback<ListSelection> SelectionChanged { get; set; }

    /// <summary>Raised on Enter or a double click on a row: Enter with a keyboard row, or a double click on an entry
    /// (<see cref="VirtualList{TItem}.OnEnter"/>).</summary>
    [Parameter]
    public EventCallback<ListSelection> OnEnter { get; set; }

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The composition (the messages of failing entries).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>Checks the parameters and starts over (new heights, nothing expanded) when the source
    /// changed.</summary>
    /// <exception cref="ArgumentNullException"><see cref="Source"/> or <see cref="Entry"/> is null; <see cref="Table"/>
    /// is set and
    /// <see cref="FactNames"/>, one of its titles, or its fact widths are null.</exception>
    /// <exception cref="ArgumentException"><see cref="AccessibleName"/> is empty or white space; <see cref="Table"/> is
    /// set and its fact
    /// widths are not as many as <see cref="FactNames"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="Table"/> is set and one of its widths is not finite or
    /// not above 0.</exception>
    protected override void OnParametersSet()
    {
        // Caller bugs: an entry list needs entries, a way to show one, and a name.
        ArgumentNullException.ThrowIfNull(Source, nameof(Source));
        ArgumentNullException.ThrowIfNull(Entry, nameof(Entry));
        ArgumentException.ThrowIfNullOrWhiteSpace(AccessibleName, nameof(AccessibleName));
        AdoptSource(Source);
        _ = AdoptFactTips(FactTips, FactNames);
        _ = AdoptTable(Table, FactNames, Expanded is not null);
    }

    /// <summary>Takes the fact tooltips and names: another instance of either list than the last one builds
    /// <see cref="FactTipsJson"/> again; the same instances keep it.</summary>
    /// <param name="tips">The fact tooltips of this render, or null for none.</param>
    /// <param name="names">The fact names of this render, or null for none.</param>
    /// <returns>True when the JSON was built again.</returns>
    /// <remarks>Cost: one serialization per new instance of either list; none per render or per row.</remarks>
    internal bool AdoptFactTips(IReadOnlyList<string?>? tips, IReadOnlyList<string>? names)
    {
        if (ReferenceEquals(_FactTipsOf, tips) && ReferenceEquals(_FactNamesOf, names))
        {
            return false;
        }

        _FactTipsOf = tips;
        _FactNamesOf = names;
        FactTipsJson = FactTipsJsonOf(tips, names);
        return true;
    }

    /// <summary>The JSON array of fact tooltips the root carries: per position the tooltip, else the name; or null when
    /// no position
    /// has either.</summary>
    /// <param name="tips">The fact tooltips, or null.</param>
    /// <param name="names">The fact names, or null; a name is the tooltip of a position without one of its own.</param>
    /// <returns>The array, as long as the longer list, with <c>null</c> at positions without tooltip and name
    /// (<c>["Count","First · latest arrival"]</c>); null for null or empty lists and for lists of only nulls.</returns>
    /// <remarks>Why the name is the fallback: the one-line form hides the names, so the tooltip says what a bare number
    /// means; an
    /// owner's own tooltip says more and wins. Security: the texts are serialized by <see cref="JsonSerializer"/>
    /// (quotes and markup
    /// characters escaped) and the attribute value is encoded by the renderer, and the tooltip layer writes the parsed
    /// text as text:
    /// an owner text cannot add markup. Rejected: one <c>data-tip</c> per fact, which would repeat the same text in
    /// every rendered
    /// row. Cost: one array of the longer length per call (cold: once per list instance).</remarks>
    internal static string? FactTipsJsonOf(IReadOnlyList<string?>? tips, IReadOnlyList<string>? names)
    {
        int count = Math.Max(tips?.Count ?? 0, names?.Count ?? 0);
        string?[] merged = new string?[count];
        bool any = false;
        for (int index = 0; index < count; index++)
        {
            string? tip = tips is not null && index < tips.Count
                ? tips[index]
                : null;
            string? name = names is not null && index < names.Count
                ? names[index]
                : null;
            merged[index] = tip ?? name;
            any |= merged[index] is not null;
        }

        // Only a list with at least one tooltip earns the attribute; the facts of a list without one show no tooltip
        // anyway.
        return any
            ? JsonSerializer.Serialize(merged)
            : null;
    }

    /// <summary>The name of the fact at a position, shown before its value in the card form.</summary>
    /// <param name="index">The fact's position, from 0.</param>
    /// <returns>The name, or null when <see cref="FactNames"/> is null or has no entry at that position (the fact shows
    /// its value
    /// alone).</returns>
    /// <remarks>Cost: an index read per rendered fact; no allocation.</remarks>
    private string? _NameAt(int index) => FactNames is { } names && index < names.Count
        ? names[index]
        : null;

    /// <summary>Takes a source: a new one gets new heights (the old ones measured other rows) and drops the
    /// expansion.</summary>
    /// <param name="source">The source of this render.</param>
    /// <returns>True when the source was new.</returns>
    internal bool AdoptSource(RowSource<TItem> source)
    {
        if (ReferenceEquals(_Source, source))
        {
            return false;
        }

        if (_Source is not null)
        {
            _Heights = new MeasuredRowHeights(_EstimatedEntryPx);
        }

        _Source = source;
        _Expanded.Clear();
        return true;
    }

    /// <summary>Drops the expanded items, so the list holds no owner items after it left the page.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        _Expanded.Clear();
        return ValueTask.CompletedTask;
    }

    #endregion

    #region Table form

    /// <summary>
    /// The space between two columns, in rem (<c>--space-8</c>, the entry's column gap). Sync: <c>space-8</c> of
    /// NetworkInspector.BaseApp/Styling/StyleValues.cs and <c>.ni-entry</c> and <c>.ni-entry-headrow</c> of
    /// Styles/lists.css.</summary>
    private const double _GapRem = 0.5;

    /// <summary>The width around the columns that scales with the text size, in rem: the row's padding on both sides
    /// (2 × <c>--space-4</c>), the entry's end padding (<c>--space-4</c>), and the scroll track with a finger
    /// (<c>--list-track-coarse</c>, the wider one). Sync: <c>space-4</c> and <c>list-track-coarse</c> of
    /// NetworkInspector.BaseApp/Styling/StyleValues.cs; <c>.ni-entry-list .ni-list-row</c>, <c>.ni-entry</c>, and
    /// <c>.ni-list-track</c> of
    /// Styles/lists.css.</summary>
    private const double _ChromeRem = 2;

    /// <summary>The width around the columns that keeps its pixels at every text size, in px: the list's frame on both
    /// sides and the
    /// entry's end frame (3 × <c>--border</c>) and the stripe (<c>--stripe</c>).
    /// Sync: <c>border</c> and <c>stripe</c> of
    /// NetworkInspector.BaseApp/Styling/StyleValues.cs.</summary>
    private const double _ChromePx = 6;

    /// <summary>The width of a column that holds icon buttons (More, the expand control), in px: the touch floor
    /// (<c>--target-coarse</c>), the wider target, so the table never shows where a finger's target would not fit.
    /// Sync:
    /// <c>target-coarse</c> of NetworkInspector.BaseApp/Styling/StyleValues.cs.</summary>
    private const double _TargetPx = 40;

    /// <summary>The id of the list root, which the generated rule of the table form names; made once per
    /// component.</summary>
    private readonly string _TableId = ListIds.Next();

    /// <summary>The table form of the list: a heading row and one column width for all entries where the columns fit;
    /// null keeps the
    /// one-line form above 36rem and the card below. With a table, <see cref="FactNames"/> is required (the fact
    /// headings) and holds as
    /// many names as <see cref="EntryTable.FactWidthsRem"/> widths.</summary>
    /// <remarks>Keep one instance per language, as for <see cref="FactNames"/>: the column style is built again only
    /// for another table
    /// instance, another names instance, or another expand state.
    /// Sync: Styles/lists.css § Entry list (data-table, ni-entry-headrow).
    /// </remarks>
    [Parameter]
    public EntryTable? Table { get; set; }

    /// <summary>The table the cached <see cref="TableColumns"/> and <see cref="TableRule"/> were built from.</summary>
    private EntryTable? _TableOf;

    /// <summary>The <see cref="FactNames"/> instance the cached table was checked against.</summary>
    private IReadOnlyList<string>? _TableNamesOf;

    /// <summary>Whether the cached table has the expand column.</summary>
    private bool _TableExpandOf;

    /// <summary>The root's <c>style</c> with the table's one track list (<c>--ni-entry-cols: …</c>); null without a
    /// table.</summary>
    internal string? TableColumns { get; private set; }

    /// <summary>The generated container rule of the table form (<see cref="TableRuleOf"/>); null without a
    /// table.</summary>
    internal string? TableRule { get; private set; }

    /// <summary>Takes the table: checks it against the fact names and builds the track list and the rule again when the
    /// table, the
    /// names instance, or the expand state changed; the same ones keep them.</summary>
    /// <param name="table">The table of this render, or null for none.</param>
    /// <param name="names">The fact names of this render.</param>
    /// <param name="expand">Whether the entries open in place (<see cref="Expanded"/> is set): the table gets the
    /// expand column.</param>
    /// <returns>True when the style was built again.</returns>
    /// <exception cref="ArgumentNullException">See <see cref="CheckTable"/>.</exception>
    /// <exception cref="ArgumentException">See <see cref="CheckTable"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">See <see cref="CheckTable"/>.</exception>
    /// <remarks>Cost: two strings per new table instance; none per render or per row.</remarks>
    internal bool AdoptTable(EntryTable? table, IReadOnlyList<string>? names, bool expand)
    {
        if (ReferenceEquals(_TableOf, table) && ReferenceEquals(_TableNamesOf, names) && _TableExpandOf == expand)
        {
            return false;
        }

        if (table is not null)
        {
            CheckTable(table, names);
        }

        _TableOf = table;
        _TableNamesOf = names;
        _TableExpandOf = expand;
        TableColumns = table is null
            ? null
            : "--ni-entry-cols: " + TableColumnsOf(table, expand);
        TableRule = table is null
            ? null
            : TableRuleOf(_TableId, table, expand);
        return true;
    }

    /// <summary>Checks a table against the list's fact names.</summary>
    /// <param name="table">The table.</param>
    /// <param name="names">The fact names; they head the fact columns.</param>
    /// <exception cref="ArgumentNullException"><paramref name="table"/>, <paramref name="names"/>, a title, or the fact
    /// widths are
    /// null.</exception>
    /// <exception cref="ArgumentException">The fact widths are not as many as the names; the message names both
    /// counts.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A width is NaN, infinite, or not above 0.</exception>
    /// <remarks>Caller bugs, so they throw: a page that builds a table without a heading per fact column would show a
    /// column nobody
    /// can name. Security: the widths are formatted into a style rule; only finite positive numbers pass, and no title
    /// enters it.</remarks>
    internal static void CheckTable(EntryTable table, IReadOnlyList<string>? names)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(table.StateTitle, nameof(EntryTable.StateTitle));
        ArgumentNullException.ThrowIfNull(table.MainTitle, nameof(EntryTable.MainTitle));
        ArgumentNullException.ThrowIfNull(table.FactWidthsRem, nameof(EntryTable.FactWidthsRem));
        ArgumentNullException.ThrowIfNull(names, nameof(FactNames));
        if (table.FactWidthsRem.Count != names.Count)
        {
            throw new ArgumentException(
                Invariant($"The table has {table.FactWidthsRem.Count} fact widths but the list has {names.Count} fact names; give one width per name."),
                nameof(table));
        }

        _CheckWidth(table.StateWidthRem, nameof(EntryTable.StateWidthRem));
        _CheckWidth(table.MainMinRem, nameof(EntryTable.MainMinRem));
        _CheckWidth(table.ProgressWidthRem, nameof(EntryTable.ProgressWidthRem));
        foreach (double width in table.FactWidthsRem)
        {
            _CheckWidth(width, nameof(EntryTable.FactWidthsRem));
        }
    }

    /// <summary>Refuses a width that is not a finite number above 0.</summary>
    /// <param name="width">The width in rem.</param>
    /// <param name="name">The name of the parameter, named in the exception.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is NaN, infinite, or not above
    /// 0.</exception>
    private static void _CheckWidth(double width, string name)
    {
        if (!double.IsFinite(width) || width <= 0)
        {
            throw new ArgumentOutOfRangeException(name, width, "A column width of an entry table must be a finite number of rem above 0.");
        }
    }

    /// <summary>The <c>data-column</c> value of a fact's heading: <c>fact-</c> and its position.</summary>
    /// <param name="index">The fact's position, from 0.</param>
    /// <returns>For example <c>fact-0</c>.</returns>
    internal static string FactColumn(int index) => Invariant($"fact-{index}");

    /// <summary>The one track list of a table: the stripe, the expand control (with <paramref name="expand"/>), the
    /// state, the main
    /// column that takes the rest, one track per fact, the progress (with a progress title), and More.</summary>
    /// <param name="table">A checked table.</param>
    /// <param name="expand">Whether the entries have the expand control.</param>
    /// <returns>For example
    /// <c>var(--stripe) 6.00rem minmax(14.00rem, 1fr) 7.00rem 6.00rem 6.00rem var(--target)</c>.</returns>
    /// <remarks>
    /// Sync: the area order of <see cref="TableRuleOf"/> and the cells of the heading row (EntryList.razor).
    /// </remarks>
    internal static string TableColumnsOf(EntryTable table, bool expand)
    {
        StringBuilder text = new("var(--stripe) ");
        if (expand)
        {
            _ = text.Append("var(--target) ");
        }

        _ = text.Append(CultureInfo.InvariantCulture, $"{table.StateWidthRem:F2}rem minmax({table.MainMinRem:F2}rem, 1fr)");
        foreach (double width in table.FactWidthsRem)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" {width:F2}rem");
        }

        if (table.ProgressTitle is not null)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" {table.ProgressWidthRem:F2}rem");
        }

        return text.Append(" var(--target)").ToString();
    }

    /// <summary>The width from which a table shows: the sum of its columns' widths, the gaps between them, and the
    /// frame around them,
    /// as a <c>calc()</c> of the part in rem and the part in px.</summary>
    /// <param name="table">A checked table.</param>
    /// <param name="expand">Whether the entries have the expand control.</param>
    /// <returns>For example <c>calc(46.50rem + 46px)</c>.</returns>
    /// <remarks>Why two parts: the frame, the stripe, and the target floor keep their pixels at every UI scale while
    /// the columns scale
    /// with the text, so one rem number would let the table show too early at a small scale. The target counts at its
    /// finger size:
    /// too large only shows cards a little longer, too small would let the main column overflow.</remarks>
    internal static string TableMinimum(EntryTable table, bool expand)
    {
        // Columns: stripe, (expand), state, main, facts, (progress), More.
        int columns = 4 + table.FactWidthsRem.Count + (expand ? 1 : 0) + (table.ProgressTitle is null ? 0 : 1);
        double rem = table.StateWidthRem + table.MainMinRem + _ChromeRem + ((columns - 1) * _GapRem);
        foreach (double width in table.FactWidthsRem)
        {
            rem += width;
        }

        if (table.ProgressTitle is not null)
        {
            rem += table.ProgressWidthRem;
        }

        double px = _ChromePx + ((expand ? 2 : 1) * _TargetPx);
        return Invariant($"calc({rem:F2}rem + {px:F0}px)");
    }

    /// <summary>The container rule that raises the list from cards to the table where all columns fit
    /// (<see cref="TableMinimum"/>): it
    /// shows the heading row and lays every entry on the root's one track list (<c>--ni-entry-cols</c>), each part in
    /// its column; the
    /// second line and the note stay under the main line in the main column; a progress without a column of its own
    /// stands below them.
    /// Every cell cuts with an ellipsis (each keeps its <c>data-tip-overflow</c>), and the owner's tools stay hidden as
    /// in the card (More
    /// opens their actions).</summary>
    /// <param name="listId">The list root's generated id.</param>
    /// <param name="table">A checked table.</param>
    /// <param name="expand">Whether the entries have the expand control.</param>
    /// <returns>The rule.</returns>
    /// <remarks>Why generated: a container query cannot read a custom property, and the threshold and the grid areas
    /// follow this
    /// table's columns, as <see cref="VirtualList{TItem}.ContainerRule"/> does for a list with columns. The look of the
    /// heading row and
    /// the cells is in Styles/lists.css. Security: only numbers from <see cref="CheckTable"/>, the fixed area names,
    /// and the id this
    /// component made enter the rule; no title does.
    /// Sync: the grid areas of Styles/lists.css § Entry list (stripe, expand, state,
    /// title, detail, note, progress, tools, more) and the cells of EntryList.razor.</remarks>
    internal static string TableRuleOf(string listId, EntryTable table, bool expand)
    {
        // The area names per column, in the order of the track list (TableColumnsOf).
        bool progressColumn = table.ProgressTitle is not null;
        List<string> columns = new(6 + table.FactWidthsRem.Count) { "stripe" };
        if (expand)
        {
            columns.Add("expand");
        }

        columns.Add("state");
        columns.Add("title");
        for (int index = 0; index < table.FactWidthsRem.Count; index++)
        {
            columns.Add(Invariant($"f{index}"));
        }

        if (progressColumn)
        {
            columns.Add("progress");
        }

        columns.Add("tools");

        // The rows: the main line; the second line and the note under the title only; a progress without a column under
        // them; the
        // expanded part over every column after the stripe. An empty row takes no height (the entry has no row gap).
        StringBuilder rule = new(1024);
        _ = rule.Append(CultureInfo.InvariantCulture, $"@container ni-entry-table (min-width: {TableMinimum(table, expand)}) {{ ");
        _ = rule.Append(CultureInfo.InvariantCulture, $"#{listId} .ni-entry-headrow {{ display: grid; }} ");
        _ = rule.Append(CultureInfo.InvariantCulture, $"#{listId} .ni-entry {{ --ni-entry-pad: 0; grid-template-columns: var(--ni-entry-cols); ");
        _ = rule.Append("grid-template-areas:");
        _AppendAreaRow(rule, columns, static column => column);
        _AppendAreaRow(rule, columns, static column => _UnderTitle(column, "detail"));
        _AppendAreaRow(rule, columns, static column => _UnderTitle(column, "note"));
        if (!progressColumn)
        {
            _AppendAreaRow(rule, columns, static column => _UnderTitle(column, "progress"));
        }

        _AppendAreaRow(rule, columns, static column => column == "stripe"
            ? "stripe"
            : "more");
        _ = rule.Append("; } ");

        // Two lines keep the height of an entry with a second line, as the one-line form does.
        _ = rule.Append(CultureInfo.InvariantCulture, $"#{listId} .ni-entry[data-detail], #{listId} .ni-entry[data-note] {{ ");
        _ = rule.Append("min-height: calc(var(--list-entry) - var(--space-4)); } ");

        // Each fact is a cell of its own column; its name is the heading (and stays its tooltip).
        _ = rule.Append(CultureInfo.InvariantCulture, $"#{listId} .ni-entry-facts {{ display: contents; }} ");
        _ = rule.Append(CultureInfo.InvariantCulture, $"#{listId} .ni-entry-fact-name {{ display: none; }} ");
        for (int index = 0; index < table.FactWidthsRem.Count; index++)
        {
            _ = rule.Append(CultureInfo.InvariantCulture, $"#{listId} .ni-entry-fact[data-fact-index=\"{index}\"] {{ grid-area: f{index}; }} ");
        }

        // The state word cuts in its column; the progress fills its column, or starts under the main line without one.
        _ = rule.Append(CultureInfo.InvariantCulture, $"#{listId} .ni-entry-state {{ min-width: 0; overflow: hidden; text-overflow: ellipsis; }} ");
        _ = rule.Append(CultureInfo.InvariantCulture, $"#{listId} .ni-entry-progress {{ justify-self: {(progressColumn ? "stretch" : "start")}; }} }}");
        return rule.ToString();
    }

    /// <summary>Appends one quoted row of grid areas.</summary>
    /// <param name="rule">The rule being built.</param>
    /// <param name="columns">The area name of each column.</param>
    /// <param name="areaOf">The area this row has in a column, or <c>.</c> for an empty cell.</param>
    private static void _AppendAreaRow(StringBuilder rule, List<string> columns, Func<string, string> areaOf)
    {
        _ = rule.Append(" \"");
        for (int index = 0; index < columns.Count; index++)
        {
            _ = rule.Append(index == 0
                ? string.Empty
                : " ").Append(areaOf(columns[index]));
        }

        _ = rule.Append('"');
    }

    /// <summary>The area of a column in a row that holds one part under the main line: the stripe in its column, the
    /// part in the main
    /// column, an empty cell elsewhere.</summary>
    /// <param name="column">The column's area name on the main line.</param>
    /// <param name="part">The part of this row (<c>detail</c>, <c>note</c>, <c>progress</c>).</param>
    /// <returns>The area name or <c>.</c>.</returns>
    private static string _UnderTitle(string column, string part) => column switch
    {
        "stripe" => "stripe",
        "title" => part,
        _ => ".",
    };

    #endregion

    #region Entries

    /// <summary>The <c>data-tone</c> value of a tone. Sync: Styles/lists.css § Entry list.</summary>
    /// <param name="tone">The tone.</param>
    /// <returns><c>info</c>, <c>idle</c>, <c>running</c>, <c>done</c>, <c>warning</c>, or <c>failed</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The tone is no declared value (an <see cref="EntryView"/> never
    /// holds one).</exception>
    internal static string ToneName(EntryTone tone) => tone switch
    {
        EntryTone.Info => "info",
        EntryTone.Idle => "idle",
        EntryTone.Running => "running",
        EntryTone.Done => "done",
        EntryTone.Warning => "warning",
        EntryTone.Failed => "failed",
        _ => throw new ArgumentOutOfRangeException(nameof(tone), tone, "The entry tone is no declared EntryTone value."),
    };

    /// <summary>The <c>data-tone</c> value of an entry's mark chip.</summary>
    /// <param name="view">The entry.</param>
    /// <returns>The <see cref="ToneName"/> of <see cref="EntryView.MarkTone"/>, or null (no attribute: the plain muted
    /// chip) when the
    /// entry's mark has no tone.</returns>
    internal static string? MarkToneName(EntryView view) => view.MarkTone is EntryTone tone
        ? ToneName(tone)
        : null;

    /// <summary>The <c>data-color</c> value of one fact of an entry.</summary>
    /// <param name="view">The entry.</param>
    /// <param name="index">The fact's position, 0 or more.</param>
    /// <returns>The palette number as text (<see cref="EntryView.PaletteValue"/>), or null (no attribute: the plain
    /// color) when the
    /// entry colors no fact or not this one.</returns>
    /// <remarks>
    /// Perf: no allocation; the texts come from a table. Sync: <c>Styles/lists.css</c> § Entry list (the data-color
    /// rules).
    /// </remarks>
    internal static string? FactColorValue(EntryView view, int index) => index < view.FactColors.Count
        ? EntryView.PaletteValue(view.FactColors[index])
        : null;

    /// <summary>The <c>value</c> of an entry's progress bar (<c>max</c> 100).</summary>
    /// <param name="fraction">The done part from 0 to 1 (<see cref="EntryProgress.Fraction"/> checks the
    /// range).</param>
    /// <returns>The whole percent from 0 to 100, rounded to the nearest (a half to the even neighbor).</returns>
    internal static int ProgressValue(double fraction) => (int)Math.Round(fraction * 100);

    /// <summary>What a rendered row shows, or null when the owner's function failed for it.</summary>
    /// <param name="item">The item of the row.</param>
    /// <returns>The entry, or null.</returns>
    private EntryView? _ViewOf(TItem item) => ViewOf(Entry, item, ref _EntryFailed, _Composition.Messages,
        AccessibleName);

    /// <summary>Calls the owner's function for one item; a throw or a null answer becomes null and, the first time for
    /// the list, one
    /// Error <c>Entry list {name}: {reason}</c> (source <c>ui</c>).</summary>
    /// <param name="entry">The owner's function.</param>
    /// <param name="item">The item.</param>
    /// <param name="reported">Whether this list reported a failure already; set on the first.</param>
    /// <param name="messages">Where the Error goes.</param>
    /// <param name="listName">The accessible name of the list, named in the Error.</param>
    /// <returns>The entry, or null after a failure.</returns>
    /// <remarks>The function is owner code at the boundary of the list: everything it throws except
    /// <see cref="OutOfMemoryException"/> is caught, so one broken item leaves the list and its page working. Rejected:
    /// letting it
    /// throw, which would replace the whole page by its fault card. One Error per list, not per row: a function that
    /// fails for every
    /// item would otherwise write one Error per rendered row and scroll step.</remarks>
    internal static EntryView? ViewOf(Func<TItem, EntryView> entry, TItem item, ref bool reported,
        IMessageSink messages, string listName)
    {
        string reason;
        Exception? failure = null;
        try
        {
            EntryView? view = entry(item);
            if (view is not null)
            {
                return view;
            }

            reason = "the entry function answered null.";
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            reason = ContributionBoundary.SafeMessage(exception);
            failure = exception;
        }

        if (!reported)
        {
            reported = true;
            messages.Emit(MessageType.Error, "ui", Invariant($"Entry list {listName}: {reason}"), failure);
        }

        return null;
    }

    #endregion

    #region Selection

    /// <summary>Selects exactly the row of <paramref name="item"/>, makes it the keyboard row, and reports the
    /// selection through
    /// <see cref="SelectionChanged"/> as a click on it does (<see cref="VirtualList{TItem}.SelectAsync(TItem)"/>): for
    /// a base page's action
    /// from an entry's menu (its Details), so the marked row and the details the page opens show the same
    /// entry.</summary>
    /// <param name="item">The item; found in <see cref="Source"/> by <see cref="RowSource{TItem}.TryFind"/>.</param>
    /// <returns><see langword="false"/> when the list has not rendered yet, the source no longer shows the item
    /// (removed, or hidden by
    /// a narrowing), or the list is gone; the selection then stays as it was.</returns>
    /// <remarks>Internal: the base pages use it; an application's entry list selects by the person's click. Cost: one
    /// find in the
    /// source (a scan of the shown rows for a snapshot source).</remarks>
    internal async Task<bool> SelectAsync(TItem item) => _List is { } list && await list.SelectAsync(item)
        .ConfigureAwait(true);

    #endregion

    #region Expansion

    /// <summary>Whether a person expanded an item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>True while expanded.</returns>
    internal bool IsExpanded(TItem item) => _Expanded.Contains(item);

    /// <summary>Expands a collapsed item or collapses an expanded one (the expand button); the list renders after the
    /// click.</summary>
    /// <param name="item">The item.</param>
    /// <returns>True when the item is expanded now.</returns>
    internal bool ToggleExpanded(TItem item)
    {
        if (_Expanded.Remove(item))
        {
            return false;
        }

        _ = _Expanded.Add(item);
        return true;
    }

    #endregion
}
