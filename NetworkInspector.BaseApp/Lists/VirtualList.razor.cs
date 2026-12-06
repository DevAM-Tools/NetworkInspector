// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>
/// A list that scales to 64-bit row counts: own scrolling with a server-owned position, a local shift in the browser
/// acknowledged by
/// a sequence number, a scroll bar, placeholders and failed rows with Retry, bounded parallel reads with read-ahead
/// (<c>ui.listReadsParallel</c>), growth with follow and keep, a replace that keeps the selected items, 64-bit range
/// selection by
/// click, tap, and keys, shown row numbers with go-to where the owner asks (<see cref="ShowRowNumbers"/>), copy bounded
/// by
/// <c>ui.copyRows</c>, the row menu (base Copy plus the owner's entries), and row tooltips computed when they show
/// (<see cref="RowTooltip"/>).
/// </summary>
/// <typeparam name="TItem">The row type.</typeparam>
/// <remarks>
/// Thread safety: the component, its controller, layout, and cache run on the circuit's synchronization context only
/// (no shared
/// mutation). The one cross-thread entry is <see cref="RowSource{TItem}.Changed"/>, raised on a pool thread: the latest
/// notice is
/// merged into a <see cref="PendingChange"/> and one <see cref="ComponentBase.InvokeAsync(Action)"/> applies it on the
/// circuit.
/// Row indexes cross into JavaScript only as decimal strings in attributes, never as JS numbers (precision ends at
/// 2^53).
/// Render mode: interactive server; the prerender pass renders the frame and placeholder rows; the module, the notice
/// subscription, and the first read start after the first interactive render.
/// </remarks>
/// <example><code>
/// &lt;VirtualList TItem="SampleRow" Source="_Synthetic" AccessibleName="Rows" CopyText="row =&gt; row.CopyLine"&gt;
///     &lt;RowTemplate Context="row"&gt;&lt;span&gt;@row.Info&lt;/span&gt;&lt;/RowTemplate&gt;
/// &lt;/VirtualList&gt;
/// </code></example>
/// <seealso cref="ListSelection"/>
/// <seealso cref="RowSource{TItem}"/>
public sealed partial class VirtualList<TItem> : IAsyncDisposable, IListInput
{
    /// <summary>The module URL of the component (a collocated module of the Razor class library).</summary>
    private const string _ModuleUrl = "./_content/NetworkInspector.BaseApp/Lists/VirtualList.razor.js";

    /// <summary>Rows per copy read: <see cref="RowCache{TItem}.BlockRows"/> × 16 into one rented buffer.</summary>
    private const int _CopyBlock = RowCache<TItem>.BlockRows * 16;

    /// <summary>The largest initial capacity of the copy text (1 MiB characters); it grows as needed.</summary>
    private const int _CopyInitialMax = 1 << 20;

    /// <summary>The id of the list root, unique in the process across item types (the row ids derive from
    /// it).</summary>
    private readonly string _ListId = ListIds.Next();

    /// <summary>The merged source notice handed to the circuit.</summary>
    private readonly PendingChange _Pending = new();

    /// <summary>The columns of the <c>Columns</c> fragment.</summary>
    private readonly ListColumnSet<TItem> _ColumnSet = new();

    /// <summary>Cancels copies and clipboard writes when the list goes away.</summary>
    private readonly CancellationTokenSource _Cancel = new();

    /// <summary>The state; created on the first parameters.</summary>
    private ListController<TItem> _Controller = null!;

    /// <summary>The source the controller reads.</summary>
    private RowSource<TItem>? _Source;

    /// <summary>The height model the controller uses.</summary>
    private IRowHeights? _Heights;

    /// <summary>The list root.</summary>
    private ElementReference _Root;

    /// <summary>The module.</summary>
    private IJSObjectReference? _Module;

    /// <summary>The module's handle of this list (<c>dispose</c>, <c>focusList</c>).</summary>
    private IJSObjectReference? _Handle;

    /// <summary>The bridge reference handed to the module.</summary>
    private DotNetObjectReference<ListBridge>? _Bridge;

    /// <summary>Whether the source's notices are subscribed.</summary>
    private bool _Subscribed;

    /// <summary>Whether the component was disposed.</summary>
    private bool _Disposed;

    /// <summary>The selection last reported through <see cref="SelectionChanged"/>.</summary>
    private ListSelection _Reported = ListSelection.None;

    /// <summary>The text of the go-to input.</summary>
    private string _GoToText = string.Empty;

    /// <summary>The problem of the last go-to, or null.</summary>
    private string? _GoToProblem;

    /// <summary>Whether the list should take focus after the next render (after go-to).</summary>
    private bool _FocusAfterRender;

    /// <summary>Whether <see cref="RowTooltip"/> threw once already (its one Error is written).</summary>
    private bool _RowTipFailed;

    /// <summary>The rows. Required.</summary>
    [Parameter, EditorRequired]
    public RowSource<TItem> Source { get; set; } = null!;

    /// <summary>Renders one row; a list needs this or <see cref="Columns"/>.</summary>
    [Parameter]
    public RenderFragment<TItem>? RowTemplate { get; set; }

    /// <summary>The <see cref="ListColumn{TItem}"/> declarations; with columns the list renders a header, cells, and
    /// cards where
    /// the columns do not fit.</summary>
    [Parameter]
    public RenderFragment? Columns { get; set; }

    /// <summary>An owner's heading row for a list without <see cref="Columns"/>: rendered inside the grid element as
    /// its first
    /// rowgroup, above the scrolling view, so it never scrolls and its <c>role="columnheader"</c> cells reach assistive
    /// technology
    /// with the rows; null for none. The fragment draws one element with <c>role="row"</c>; the owner's stylesheet
    /// decides when it
    /// shows (<see cref="EntryList{TItem}"/> shows its table form's heading row there). Ignored when the list has
    /// columns, which
    /// render their own header.</summary>
    /// <remarks>
    /// A press on it neither selects nor scrolls (the module skips <c>.ni-list-head</c>). Sync: VirtualList.razor
    /// (ni-list-headslot), Styles/lists.css (.ni-list-headslot), VirtualList.razor.js (the pointer guard on
    /// .ni-list-head).</remarks>
    [Parameter]
    public RenderFragment? Head { get; set; }

    /// <summary>Raised when a person asks to sort by a sortable column; the owner sorts its source and sets the
    /// column's
    /// <see cref="ListColumn{TItem}.Sort"/>.</summary>
    [Parameter]
    public EventCallback<ListSortRequest> SortRequested { get; set; }

    /// <summary>The height model; null gives fixed heights of 2rem measured in the browser.</summary>
    [Parameter]
    public IRowHeights? Heights { get; set; }

    /// <summary>The copy text of a row; null uses <see cref="object.ToString"/>.</summary>
    [Parameter]
    public Func<TItem, string>? CopyText { get; set; }

    /// <summary>Raised after the selection changed.</summary>
    [Parameter]
    public EventCallback<ListSelection> SelectionChanged { get; set; }

    /// <summary>The owner's row menu entries after the base Copy; called for a row that is read.</summary>
    [Parameter]
    public Func<TItem, IReadOnlyList<ContextMenuEntry>>? ContextMenu { get; set; }

    /// <summary>Raised on Enter or a double click on a row: Enter pressed on the focused list with a keyboard row, or a
    /// double click
    /// on a row (its first click picked it), after the selection was reported; the owner opens that row (for example
    /// its details).
    /// Without a handler the list leaves Enter and the double click alone.</summary>
    /// <remarks>Sync: the <c>dblclick</c> listener of VirtualList.razor.js (a double click is sent as Enter).</remarks>
    [Parameter]
    public EventCallback<ListSelection> OnEnter { get; set; }

    /// <summary>The tooltip of a row, computed when the pointer rests on the row (or keys move the active row of the
    /// focused list);
    /// null or empty shows none. Null (the default) gives rows no tooltip of their own.</summary>
    /// <remarks>Perf: one attribute on the list root (<c>data-tip-rows</c>), nothing per row; the function runs only
    /// for a row that
    /// is read, at the moment its tooltip shows. A throwing function shows no tooltip and writes one Error per list. A
    /// cut cell
    /// under the pointer shows its own full text instead. Sync: README § Lists (RowTooltip).</remarks>
    [Parameter]
    public Func<TItem, string?>? RowTooltip { get; set; }

    /// <summary>The accessible name of the list. Required, not empty.</summary>
    [Parameter]
    public string AccessibleName { get; set; } = string.Empty;

    /// <summary>Whether each row shows its 1-based number and the bar offers the go-to-row input; false (the default)
    /// shows neither.
    /// A row number to go to is usable only where the rows show their numbers, so the two come together.</summary>
    /// <remarks>True: a leading cell per row (<c>.ni-list-number</c>, the number in digit groups, placeholders and
    /// failed rows
    /// included), a header cell <c>#</c> where the columns show as a table, both as wide as the widest number
    /// (<c>--list-number-width</c> on the root, that many <c>ch</c>, set from the count on every render, so the column
    /// widens as the list grows), and the
    /// go-to input with its range help in the bar. False: the bar keeps the selected count and the sort choice. An
    /// <see cref="EntryList{TItem}"/> never shows them.
    /// Sync: README § Lists (ShowRowNumbers), Styles/lists.css (.ni-list-number).
    /// </remarks>
    [Parameter]
    public bool ShowRowNumbers { get; set; }

    /// <summary>Whether the row menu starts with the header line <c>Row {n}</c> that names the row it is about; true
    /// (the default)
    /// keeps it. False leaves the menu without a header: for a list whose rows are things a person names by their text
    /// (an
    /// <see cref="EntryList{TItem}"/> passes false), a row number names nothing the person sees on the page.</summary>
    /// <remarks>
    /// Only the header line goes; Copy and the owner's entries stay the same. Sync: README § Context menus and § Lists
    /// (NumberRowsInMenu).</remarks>
    /// <example><code>
    /// &lt;VirtualList TItem="Job" Source="_Jobs" AccessibleName="Jobs" NumberRowsInMenu="false" … /&gt;
    /// </code></example>
    [Parameter]
    public bool NumberRowsInMenu { get; set; } = true;

    /// <summary>The script runtime.</summary>
    [Inject]
    private IJSRuntime _Js { get; set; } = null!;

    /// <summary>The composition (live limits, messages).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's context menus.</summary>
    [Inject]
    private ContextMenuService _Menus { get; set; } = null!;

    /// <summary>The window's toasts.</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>The window's clipboard writer.</summary>
    [Inject]
    private ClipboardWriter _Clipboard { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The logs.</summary>
    [Inject]
    private ILoggerFactory _Loggers { get; set; } = null!;

    /// <summary>The run's web registrations: <see cref="WebRegistrations.ListProbes"/> decides the probe
    /// output.</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The <c>data-probes</c> attribute of the list root: <c>true</c> when the run turned the probes on, else
    /// not rendered,
    /// so the module writes no <c>data-pending</c> and dispatches no <c>ni-list-ack</c>.</summary>
    /// <remarks>Perf: with the probes off, each module pass saves one attribute write and each answered call one
    /// event.</remarks>
    private string? _ProbesFlag => _Web.ListProbes
        ? "true"
        : null;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The live <c>ui.copyRows</c>.</summary>
    private Limit _CopyRows => _LimitOf(BaseAppLimits.UiCopyRows);

    /// <summary>The id of a row element.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The id.</returns>
    internal string RowId(long row) => Invariant($"{_ListId}-r{row}");

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_Disposed)
        {
            return;
        }

        _Disposed = true;
        if (_Subscribed && _Source is not null)
        {
            _Source.Changed -= _OnSourceChanged;
        }

        await _Cancel.CancelAsync().ConfigureAwait(true);
        _Controller?.Dispose();

        // The module's dispose before the bridge reference: no call can arrive on a disposed reference (each in its own
        // try).
        await _TryAsync(_Handle, static handle => handle.InvokeVoidAsync("dispose")).ConfigureAwait(true);
        await _TryAsync(_Handle, static handle => handle.DisposeAsync()).ConfigureAwait(true);
        await _TryAsync(_Module, static module => module.DisposeAsync()).ConfigureAwait(true);
        _Bridge?.Dispose();
        _Cancel.Dispose();
    }

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        // Caller bugs: a list needs rows, a row template, and a name.
        ArgumentNullException.ThrowIfNull(Source, nameof(Source));
        if (RowTemplate is null && Columns is null)
        {
            throw new ArgumentException("A VirtualList needs a RowTemplate or Columns.", nameof(RowTemplate));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(AccessibleName, nameof(AccessibleName));
        if (_Controller is null)
        {
            _Source = Source;
            _Heights = Heights;
            Limit reads = _LimitOf(BaseAppLimits.UiListReadsParallel);
            _Controller = new ListController<TItem>(Source, Heights, reads, _OnReadCompleted, _Loggers.CreateLogger(
                ListLog.Category));
            _ColumnSet.Changed += _OnColumnsChanged;
            return;
        }

        if (!ReferenceEquals(_Source, Source) || !ReferenceEquals(_Heights, Heights))
        {
            if (_Subscribed && _Source is not null)
            {
                _Source.Changed -= _OnSourceChanged;
                Source.Changed += _OnSourceChanged;
            }

            _Source = Source;
            _Heights = Heights;
            _Controller.SetSource(Source, Heights);
        }
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_FocusAfterRender && _Handle is not null)
        {
            _FocusAfterRender = false;
            await _TryAsync(_Handle, static handle => handle.InvokeVoidAsync("focusList")).ConfigureAwait(true);
        }

        if (!firstRender || !RendererInfo.IsInteractive)
        {
            return;
        }

        try
        {
            _Module = await _Js.InvokeAsync<IJSObjectReference>("import", _Cancel.Token, _ModuleUrl).ConfigureAwait(true);
            if (_Disposed)
            {
                return;
            }

            _Bridge = DotNetObjectReference.Create(new ListBridge(this));
            _Handle = await _Module.InvokeAsync<IJSObjectReference>("observe", _Cancel.Token, _Root, _Bridge).ConfigureAwait(
                true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or OperationCanceledException)
        {
            // The window closed during the start: nothing to observe.
            return;
        }

        if (_Disposed)
        {
            return;
        }

        // Subscribe, then catch up with what changed since the snapshot of the first parameters.
        _Source!.Changed += _OnSourceChanged;
        _Subscribed = true;
        _ = _Pending.Post(new RowSourceChange(_Source.Count, _Source.Generation, false));
        _ApplyPendingChange();
        _Controller.Start();
        StateHasChanged();
    }

    /// <inheritdoc/>
    async Task IListInput.ScrollAsync(int sequence, double pixels, double viewport, double rowPx, double remPx) =>
        await _AfterAsync(_Controller.Scroll(sequence, pixels, viewport, rowPx, remPx)).ConfigureAwait(true);

    /// <inheritdoc/>
    async Task IListInput.JumpAsync(int sequence, double share, double viewport, double rowPx, double remPx) =>
        await _AfterAsync(_Controller.Jump(sequence, share, viewport, rowPx, remPx)).ConfigureAwait(true);

    /// <inheritdoc/>
    async Task IListInput.PressAsync(int sequence, string? key, int times, int modifiers) =>
        await _AfterAsync(_Controller.Press(sequence, key, times, modifiers)).ConfigureAwait(true);

    /// <inheritdoc/>
    async Task IListInput.PickAsync(int sequence, string? row, int modifiers) =>
        await _AfterAsync(_Controller.Pick(sequence, row, modifiers)).ConfigureAwait(true);

    /// <inheritdoc/>
    async Task IListInput.MenuAsync(int sequence, string? row, double x, double y) =>
        await _AfterAsync(_Controller.Menu(sequence, row, x, y)).ConfigureAwait(true);

    /// <inheritdoc/>
    async Task IListInput.MeasureAsync(int sequence, string? firstRow, double[]? heights) =>
        await _AfterAsync(_Controller.Measure(sequence, firstRow, heights)).ConfigureAwait(true);

    /// <inheritdoc/>
    async Task IListInput.ResizeColumnAsync(int sequence, int column, double widthPx) =>
        await _AfterAsync(_Controller.ResizeColumn(sequence, column, widthPx)).ConfigureAwait(true);

    /// <inheritdoc/>
    /// <remarks>The row text is untrusted browser input and goes through <see cref="ListInput.TryReadRow"/>; a row that
    /// is not read
    /// answers null (no read starts for a tooltip). <see cref="RowTooltip"/> is owner code: everything it throws except
    /// <see cref="OutOfMemoryException"/> becomes no tooltip and, the first time, one Error naming the list.</remarks>
    string? IListInput.RowTip(string? row)
    {
        if (RowTooltip is not { } tooltip || _Disposed || !ListInput.TryReadRow(row, _Controller.Count, out long index)
            || _Controller.Cache.State(index) != RowSlot.Ready)
        {
            return null;
        }

        try
        {
            return TipSources.Clip(tooltip(_Controller.Cache.Item(index)));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Catch everything else: the row tooltip is owner code at the boundary of the tooltip layer.
            if (!_RowTipFailed)
            {
                _RowTipFailed = true;
                _Composition.Messages.Emit(MessageType.Error, "Shell",
                    Invariant($"Tooltip of list {AccessibleName} failed: {ContributionBoundary.SafeMessage(exception)}"), exception);
            }

            return null;
        }
    }

    /// <summary>Takes the declared widths after a column came, went, or changed a scalar, and renders.</summary>
    private void _OnColumnsChanged()
    {
        int count = _ColumnSet.Count;
        double[] widths = new double[count];
        double[] minimums = new double[count];
        for (int i = 0; i < count; i++)
        {
            ListColumnFacts facts = _ColumnSet.FactsAt(i);
            widths[i] = facts.WidthRem;
            minimums[i] = facts.MinWidthRem;
        }

        _Controller.SetColumns(widths, minimums);
        StateHasChanged();
    }

    /// <summary>Asks the owner to sort by a column: ascending unless it is sorted ascending now.</summary>
    /// <param name="index">The column index.</param>
    /// <returns>A task.</returns>
    private async Task _SortAsync(int index)
    {
        ListColumnFacts facts = _ColumnSet.FactsAt(index);
        await SortRequested.InvokeAsync(ListSortRequest.Next(facts.Id, facts.Sort)).ConfigureAwait(true);
    }

    /// <summary>The card form's sort choice: ascending by the chosen column.</summary>
    /// <param name="args">The change.</param>
    /// <returns>A task.</returns>
    private async Task _OnSortByAsync(ChangeEventArgs args)
    {
        string id = args.Value as string ?? string.Empty;
        for (int i = 0; i < _ColumnSet.Count; i++)
        {
            if (_ColumnSet.FactsAt(i).Sortable && string.Equals(_ColumnSet.FactsAt(i).Id, id, StringComparison.Ordinal))
            {
                await SortRequested.InvokeAsync(new ListSortRequest(id, ListSortDirection.Ascending)).ConfigureAwait(
                    true);
                return;
            }
        }
    }

    /// <summary>The card form's direction button: the sorted column the other way round.</summary>
    /// <returns>A task.</returns>
    private async Task _ToggleSortAsync()
    {
        int sorted = _SortedColumn;
        if (sorted >= 0)
        {
            await _SortAsync(sorted).ConfigureAwait(true);
        }
    }

    /// <summary>The index of the column the owner sorted by, or -1.</summary>
    private int _SortedColumn
    {
        get
        {
            for (int i = 0; i < _ColumnSet.Count; i++)
            {
                if (_ColumnSet.FactsAt(i).Sortable && _ColumnSet.FactsAt(i).Sort is not null)
                {
                    return i;
                }
            }

            return -1;
        }
    }

    /// <summary>Whether any column asks for a sort.</summary>
    private bool _AnySortable
    {
        get
        {
            for (int i = 0; i < _ColumnSet.Count; i++)
            {
                if (_ColumnSet.FactsAt(i).Sortable)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The <c>aria-sort</c> of a header: the owner's direction for a sortable column, absent
    /// otherwise.</summary>
    /// <param name="index">The column index.</param>
    /// <returns>The value or null.</returns>
    private string? _AriaSort(int index)
    {
        ListColumnFacts facts = _ColumnSet.FactsAt(index);
        if (!facts.Sortable)
        {
            return null;
        }

        return facts.Sort switch
        {
            ListSortDirection.Ascending => "ascending",
            ListSortDirection.Descending => "descending",
            _ => "none",
        };
    }

    /// <summary>The <c>data-align</c> of a column's cells.</summary>
    /// <param name="index">The column index.</param>
    /// <returns><c>start</c> or <c>end</c>.</returns>
    private string _AlignName(int index) => _ColumnSet.FactsAt(index).Align == ListAlign.End
        ? "end"
        : "start";

    /// <summary>The width of a column in px as invariant text without decimals (<c>aria-valuenow</c>).</summary>
    /// <param name="index">The column index.</param>
    /// <returns>The text.</returns>
    internal string WidthPx(int index) => Invariant($"{_WidthRem(index) * _Controller.RemPx:F0}");

    /// <summary>The minimum width of a column in px as invariant text without decimals
    /// (<c>aria-valuemin</c>).</summary>
    /// <param name="index">The column index.</param>
    /// <returns>The text.</returns>
    internal string MinPx(int index) => Invariant($"{_MinRem(index) * _Controller.RemPx:F0}");

    /// <summary>A column's width in rem now; the declared width while the controller has not taken the columns
    /// yet.</summary>
    /// <param name="index">The column index.</param>
    /// <returns>The width.</returns>
    private double _WidthRem(int index) => index < _Controller.ColumnWidthsRem.Length
        ? _Controller.ColumnWidthsRem[index]
        : _ColumnSet.FactsAt(index).WidthRem;

    /// <summary>A column's minimum width in rem.</summary>
    /// <param name="index">The column index.</param>
    /// <returns>The minimum.</returns>
    private double _MinRem(int index) => _ColumnSet.FactsAt(index).MinWidthRem;

    /// <summary>The root's style with columns: the grid template (<c>--ni-cols</c>; the last column takes the rest),
    /// the card
    /// height the browser measured (<c>--ni-row-fixed</c>), and the container name of the frame. Numbers only,
    /// invariant.</summary>
    /// <remarks>
    /// Sync: <c>--ni-cols</c> ↔ <c>Styles/lists.css</c> and the preview of <c>VirtualList.razor.js</c>.
    /// </remarks>
    private string? _ColumnsCss
    {
        get
        {
            int count = _ColumnSet.Count;
            if (count == 0)
            {
                return null;
            }

            StringBuilder css = new("--ni-cols:");
            for (int i = 0; i < count; i++)
            {
                _ = i == count - 1
                    ? css.Append(CultureInfo.InvariantCulture, $" minmax({_MinRem(i):F3}rem, 1fr)")
                    : css.Append(CultureInfo.InvariantCulture, $" minmax({_MinRem(i):F3}rem, {_WidthRem(i):F3}rem)");
            }

            return css.Append(CultureInfo.InvariantCulture, $"; --ni-row-fixed: {_Controller.RowPx:F2}px").ToString();
        }
    }

    /// <summary>The column widths and minimums in px for the module's resize preview: space-separated invariant
    /// numbers.</summary>
    /// <param name="minimums">True for the minimums.</param>
    /// <returns>The text.</returns>
    private string _ColumnPx(bool minimums)
    {
        StringBuilder text = new();
        for (int i = 0; i < _ColumnSet.Count; i++)
        {
            double rem = minimums
                ? _MinRem(i)
                : _WidthRem(i);
            _ = text.Append(CultureInfo.InvariantCulture,
                $"{(i == 0 ? string.Empty : " ")}{rem * _Controller.RemPx:F2}");
        }

        return text.ToString();
    }

    /// <summary>
    /// The container rule that raises this list from cards to a table where all columns fit: the sum of the column
    /// minimums in rem
    /// plus the scroll track. Numbers and the generated list id only; no owner text enters the rule.
    /// </summary>
    /// <remarks>Why generated: a container query cannot read a custom property, and the threshold is a property of this
    /// table's
    /// columns (cards first, table where it fits). Security: only doubles from validated parameters and the id this
    /// component made
    /// are formatted into the rule, so a title with <c>}</c> or <c>&lt;</c> cannot change it.</remarks>
    internal string ContainerRule => ColumnRule(_ListId, _ColumnSet.MinimumRem, ShowRowNumbers
        ? NumberChars(_Controller.Count)
        : 0);

    /// <summary>The width one character of a row number takes at most, in rem: a digit of the base fonts at the list's
    /// text size
    /// is narrower. Tuning: it only moves the width where the columns become a table; too small would let the table
    /// overflow its
    /// frame by the number column, too large shows cards a little longer.</summary>
    private const double _NumberCharRem = 0.6;

    /// <summary>
    /// The space after a row number, in rem (<c>--space-8</c>). Sync: <c>space-8</c> of
    /// NetworkInspector.BaseApp/Styling/StyleValues.cs.
    /// </summary>
    private const double _NumberGapRem = 0.5;

    /// <summary>The container rule for a list id and a column minimum (the testable form of
    /// <see cref="ContainerRule"/>).</summary>
    /// <param name="listId">The generated list id.</param>
    /// <param name="minimumRem">The sum of the column minimums.</param>
    /// <param name="numberChars">The characters of the widest row number (<see cref="NumberChars"/>), or 0 for a list
    /// without row
    /// numbers. With numbers the table gets a leading column of that many characters plus <c>--space-8</c>, and the
    /// threshold grows
    /// by its width.</param>
    /// <returns>The rule.</returns>
    /// <remarks>
    /// Sync: <c>--list-number-width</c> and <c>.ni-list-number</c> of Styles/lists.css (the same width in the card
    /// form).
    /// </remarks>
    internal static string ColumnRule(string listId, double minimumRem, int numberChars = 0)
    {
        string numbers = numberChars > 0
            ? "calc(var(--list-number-width) + var(--space-8)) "
            : string.Empty;
        double numberRem = numberChars > 0
            ? (numberChars * _NumberCharRem) + _NumberGapRem
            : 0;
        return Invariant($"@container {listId} (min-width: {minimumRem + numberRem + 1.5:F2}rem) {{ #{listId} .ni-list-row, #{listId} .ni-list-headrow {{ ")
            + Invariant($"display: grid; grid-template-columns: {numbers}var(--ni-cols); }} #{listId}[data-heights=\"fixed\"] .ni-list-row {{ ")
            + Invariant($"height: var(--list-row); }} #{listId} .ni-list-cell::before {{ content: none; }} #{listId} .ni-list-head {{ ")
            + Invariant($"position: static; clip-path: none; width: auto; height: auto; overflow: visible; }} ")
            + Invariant($"#{listId}-frame .ni-list-sortbar {{ display: none; }} #{listId} .ni-list-morecell {{ display: none; }} ")
            + Invariant($"#{listId} .ni-list-row > .ni-list-number {{ text-align: end; }} }}");
    }

    /// <summary>The characters of the widest row number of a list: the 1-based number of its last row in digit groups
    /// (<see cref="DisplayFormat.Count"/>, <c>9 999 999 999</c> is 13 characters); 1 for an empty list.</summary>
    /// <param name="count">The rows of the list; 0 or less counts as empty.</param>
    /// <returns>The characters, from 1 to 25 (the largest long has 19 digits in 7 groups).</returns>
    /// <remarks>Perf: counts digits by division, so the render that sets <c>--list-number-width</c> allocates
    /// nothing.</remarks>
    internal static int NumberChars(long count)
    {
        int digits = 1;
        for (long rest = count / 10; rest > 0; rest /= 10)
        {
            digits++;
        }

        return digits + ((digits - 1) / 3);
    }

    /// <summary>The number a row shows: its 1-based position in digit groups (<c>9 999 999 999</c> for the row of index
    /// 9,999,999,998), the display form of counts in the base (<see cref="DisplayFormat.Count"/>).</summary>
    /// <param name="row">The 0-based row, below <see cref="long.MaxValue"/> (a row index of a list of at most 2^63 − 1
    /// rows).</param>
    /// <returns>The text.</returns>
    /// <remarks>Cost: one short string per rendered row and render, as each cell text of the row costs.</remarks>
    internal static string NumberText(long row) => DisplayFormat.Count(row + 1);

    /// <summary>The root's style: the column style (<see cref="_ColumnsCss"/>) and, with <see cref="ShowRowNumbers"/>,
    /// the characters
    /// of the widest row number in <c>ch</c> (<c>--list-number-width</c>), which the number cells and the number column
    /// take as their width.</summary>
    /// <remarks>
    /// Sync: <c>--list-number-width</c> ↔ Styles/lists.css (.ni-list-number) and <see cref="ColumnRule"/>.
    /// </remarks>
    private string? _RootStyle
    {
        get
        {
            string? columns = _ColumnsCss;
            if (!ShowRowNumbers)
            {
                return columns;
            }

            string width = Invariant($"--list-number-width: {NumberChars(_Controller.Count)}ch");
            return columns is null
                ? width
                : columns + "; " + width;
        }
    }

    /// <summary>Runs <paramref name="action"/> on a script reference; a gone circuit or a cancelled call ends
    /// quietly.</summary>
    /// <typeparam name="TReference">The reference type.</typeparam>
    /// <param name="reference">The reference, or null (nothing to do).</param>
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

    /// <summary>The name of a slot state for <c>data-state</c>.</summary>
    /// <param name="slot">The state.</param>
    /// <returns>The name.</returns>
    private static string _SlotName(RowSlot slot) => slot switch
    {
        RowSlot.Ready => "ready",
        RowSlot.Failed => "failed",
        RowSlot.Loading => "loading",
        _ => "missing",
    };

    /// <summary>The live holder of a base limit.</summary>
    /// <param name="definition">The limit.</param>
    /// <returns>The holder.</returns>
    private Limit _LimitOf(LimitDefinition definition) =>
        _Composition.Settings.View(SettingScopeId.Application).GetLiveLimit(definition
            .Key)!; // Non-null: core registers BaseAppLimits.All.

    /// <summary>Selects exactly one row, makes it the keyboard row, and reports the selection through
    /// <see cref="SelectionChanged"/>
    /// as a click on the row does: for an owner's action that acts on one row from its menu (Details of an entry), so
    /// the
    /// marked row, the keyboard row, and what the owner shows agree.</summary>
    /// <param name="index">The 0-based row.</param>
    /// <returns><see langword="false"/> when the list is gone or not running yet, or the row lies outside the list; the
    /// selection
    /// then stays as it was.</returns>
    /// <remarks>Runs on the renderer's dispatcher, as every input does. It goes through the controller's single-select
    /// path
    /// (<see cref="ListController{TItem}.Select"/>), which scrolls only as far as needed to show the row, without a
    /// sequence number:
    /// the browser's input sequence stays untouched, so no later input of the browser is taken for an old
    /// one.</remarks>
    internal async Task<bool> SelectAsync(long index)
    {
        if (_Disposed || _Controller is null || !_Controller.Select(index))
        {
            return false;
        }

        StateHasChanged();
        await _ReportSelectionAsync().ConfigureAwait(true);
        return true;
    }

    /// <summary>Selects exactly the row of <paramref name="item"/> as <see cref="SelectAsync(long)"/> does, after the
    /// list took the
    /// source's pending change, so the row the source names and the row the list shows are of the same
    /// generation.</summary>
    /// <param name="item">The item; found by <see cref="RowSource{TItem}.TryFind"/>.</param>
    /// <returns><see langword="false"/> when the list is gone or not running yet, or the source no longer shows the
    /// item.</returns>
    /// <remarks>Invariant: a change the source posted but the list has not applied yet would make the found row name
    /// another item in
    /// the list's older rows, and the next replace would then keep that other item selected; taking the change first
    /// rules it out.
    /// Cost: one find in the source.</remarks>
    internal async Task<bool> SelectAsync(TItem item)
    {
        if (_Disposed || _Controller is null || _Source is not { } source)
        {
            return false;
        }

        _ApplyPendingChange();
        return source.TryFind(item, out long row) && await SelectAsync(row).ConfigureAwait(true);
    }

    /// <summary>Renders after an input and runs the copy, the menu, or the owner's Enter it asked for.</summary>
    /// <param name="result">The controller's result.</param>
    /// <returns>A task.</returns>
    private async Task _AfterAsync(ListInputResult result)
    {
        if (_Disposed || result == ListInputResult.Ignored)
        {
            return;
        }

        if (result == ListInputResult.Copy)
        {
            await _CopySelectionAsync().ConfigureAwait(true);
        }
        else if (result == ListInputResult.Menu)
        {
            _OpenMenu(_Controller.MenuRequest!.Value); // Non-null: Menu is returned only with a request set.
        }

        StateHasChanged();
        await _ReportSelectionAsync().ConfigureAwait(true);

        // Enter after the selection report, so the owner already holds the entry of the row it is asked to open.
        if (result == ListInputResult.Enter && !_Disposed)
        {
            await OnEnter.InvokeAsync(_Controller.Selection).ConfigureAwait(true);
        }
    }

    /// <summary>Raises <see cref="SelectionChanged"/> when the selection object changed.</summary>
    /// <returns>A task.</returns>
    private async Task _ReportSelectionAsync()
    {
        ListSelection now = _Controller.Selection;
        if (ReferenceEquals(now, _Reported))
        {
            return;
        }

        _Reported = now;
        await SelectionChanged.InvokeAsync(now).ConfigureAwait(true);
    }

    /// <summary>Receives a source notice on any thread: merges it and posts at most one apply per render.</summary>
    /// <param name="sender">The source.</param>
    /// <param name="change">The notice.</param>
    private void _OnSourceChanged(object? sender, RowSourceChange change)
    {
        if (_Disposed || !_Pending.Post(change))
        {
            return;
        }

        // Fire and observe: the apply ends quietly when the circuit is gone.
        _ = _PostApplyAsync();
    }

    /// <summary>Posts the apply to the circuit.</summary>
    /// <returns>A task that never faults.</returns>
    private async Task _PostApplyAsync()
    {
        try
        {
            await InvokeAsync(_ApplyAndRenderAsync).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is ObjectDisposedException
            or InvalidOperationException
            or TaskCanceledException)
        {
            // The renderer is gone (the window closed): nothing to show.
        }
    }

    /// <summary>Applies the pending notice and renders.</summary>
    /// <returns>A task.</returns>
    private async Task _ApplyAndRenderAsync()
    {
        if (_Disposed)
        {
            return;
        }

        _ApplyPendingChange();
        StateHasChanged();
        await _ReportSelectionAsync().ConfigureAwait(true);
    }

    /// <summary>Takes the merged notice and hands it to the controller.</summary>
    private void _ApplyPendingChange()
    {
        if (!_Pending.TryTake(out RowSourceChange change))
        {
            return;
        }

        RowSource<TItem> source = _Source!;
        _Controller.ApplyChange(change, item => source.TryFind(item, out long row) ? row : null);
    }

    /// <summary>Renders after an asynchronous read completion.</summary>
    private void _OnReadCompleted()
    {
        if (!_Disposed)
        {
            StateHasChanged();
        }
    }

    /// <summary>Reads a failed row again.</summary>
    /// <param name="row">The row.</param>
    private void _Retry(long row) => _Controller.Retry(row);

    /// <summary>Handles Enter in the go-to input.</summary>
    /// <param name="args">The key event.</param>
    private void _GoToKey(KeyboardEventArgs args)
    {
        if (!string.Equals(args.Key, "Enter", StringComparison.Ordinal))
        {
            return;
        }

        _GoTo();
    }

    /// <summary>Goes to the typed row number, or names the range.</summary>
    private void _GoTo()
    {
        if (!ListInput.TryReadRowNumber(_GoToText, _Controller.Count, out long row) || !_Controller.GoTo(row))
        {
            _GoToProblem = _T.ListGoToRange(_Controller.Count);
            return;
        }

        _GoToProblem = null;
        _GoToText = string.Empty;
        _FocusAfterRender = true;
    }

    /// <summary>Opens the row menu: the header line <c>Row {n}</c> where <see cref="NumberRowsInMenu"/> asks for it,
    /// the base
    /// <c>Copy ▸ Text</c> (its detail and tooltip name what it copies), then the owner's entries of a row that is
    /// read.</summary>
    /// <param name="request">The request.</param>
    /// <remarks>The More button of a card and every other way to open the menu end here, so all show the same menu. A
    /// closed menu gives
    /// the focus back to the list.</remarks>
    private void _OpenMenu(ListMenuRequest request)
    {
        // The header names the row by its 1-based number, only where the owner's rows are numbered rows rather than
        // named things.
        List<ContextMenuEntry> entries = new(4);
        if (NumberRowsInMenu)
        {
            long number = request.Row + 1;
            entries.Add(new ContextMenuEntry(LocalText.Of<BaseTexts>(t => t.RowHeader(number))) { IsHeader = true });
        }

        entries.Add(new ContextMenuEntry(LocalText.Of<BaseTexts>(static t => t.Copy), Children: [_CopyTextEntry(request
            .Row)]) { Icon = Icons.Copy });
        if (ContextMenu is not null && _Controller.Cache.State(request.Row) == RowSlot.Ready)
        {
            try
            {
                entries.AddRange(ContextMenu(_Controller.Cache.Item(request.Row)));
            }
            catch (Exception exception)
            {
                // Catch everything: the menu delegate is owner code; the menu opens with Copy only and one Error names
                // it.
                _Composition.Messages.Emit(MessageType.Error, "ui",
                    Invariant($"The row menu of list {AccessibleName} failed: {ContributionBoundary.SafeMessage(exception)}"), exception);
            }
        }

        // The focus returns to the list, never to the row: the list holds the focus and names its active row by
        // aria-activedescendant, and a row cannot take the focus, so a row as the return target would leave the focus
        // on the page body
        // (a key such as Escape for the details panel would then reach nothing).
        _Menus.Open(entries, request.X, request.Y, _ListId);
    }

    /// <summary>The entry <c>Text</c> of the row menu's Copy submenu: it copies the selected rows (the menu's row is
    /// selected). Its
    /// detail is the character count of the one selected row's copy text, with that text as its tooltip, or the row
    /// count of a
    /// larger selection.</summary>
    /// <param name="row">The menu's row.</param>
    /// <returns>The entry.</returns>
    /// <remarks>Cost: one copy text of one read row per opening, never a read. A row that is not read yet, or whose
    /// copy text the owner
    /// code fails to build, gives the entry without detail and tooltip (the failure is one Error naming the list, as
    /// for the menu).</remarks>
    private ContextMenuEntry _CopyTextEntry(long row)
    {
        ContextMenuEntry entry = new(LocalText.Of<BaseTexts>(static t => t.CopyTextEntry), Local: _CopyFromMenuAsync);
        long selected = _Controller.Selection.Count;
        if (selected > 1)
        {
            return entry with { Detail = _T.RowCount(selected) };
        }

        if (_Controller.Cache.State(row) != RowSlot.Ready)
        {
            return entry;
        }

        try
        {
            StringBuilder text = new();
            TItem item = _Controller.Cache.Item(row);
            _AppendLines(text, new ReadOnlySpan<TItem>(ref item));
            string copied = text.ToString();
            return entry with
            {
                Detail = _T.CharacterCount(copied.Length),
                Tooltip = TipSources.Clip(copied) is { } tip
                    ? LocalText.Fixed(tip)
                    : null,
            };
        }
        catch (Exception exception)
        {
            // Catch everything: CopyText and the column texts are owner code; the entry stays, without detail and
            // tooltip.
            _Composition.Messages.Emit(MessageType.Error, "ui",
                Invariant($"The copy text of list {AccessibleName} failed: {ContributionBoundary.SafeMessage(exception)}"), exception);
            return entry;
        }
    }

    /// <summary>The entry <c>Copy ▸ Text</c> of the row menu.</summary>
    /// <returns>A task.</returns>
    private async ValueTask _CopyFromMenuAsync() => await _CopySelectionAsync().ConfigureAwait(true);

    /// <summary>Copies the selected rows as text lines in row order, or shows the hit sentence of
    /// <c>ui.copyRows</c>.</summary>
    /// <returns>A task.</returns>
    /// <remarks>Limit: one read of the live value per copy; above it nothing is read and the clipboard stays unchanged.
    /// Perf: rows are read in blocks of <see cref="RowCache{TItem}.BlockRows"/> × 16 into one rented buffer.</remarks>
    private async Task _CopySelectionAsync()
    {
        // Refuse before any read: 10^10 selected rows must not build 10^10 lines.
        ListSelection selection = _Controller.Selection;
        long count = selection.Count;
        if (count == 0)
        {
            return;
        }

        Limit copyRows = _CopyRows;
        if (count > copyRows.Ceiling)
        {
            _Toasts.Show(BaseAppLimits.HitMessage(copyRows, Invariant($"Copying {count:N0} rows")), ToastKind.Warning);
            return;
        }

        string? text = await _ReadCopyTextAsync(selection).ConfigureAwait(true);
        if (text is null || _Disposed)
        {
            return;
        }

        bool written = await _Clipboard.TryWriteAsync(text, _Cancel.Token).ConfigureAwait(true);
        _Toasts.Show(written
            ? _T.ListCopied(count)
            : _T.ClipboardWriteFailed, written
            ? ToastKind.Success
            : ToastKind.Warning);
    }

    /// <summary>Reads the selected rows in ascending order and joins their copy texts with line feeds.</summary>
    /// <param name="selection">The selection (at most the copy limit rows).</param>
    /// <returns>The text, or null after a failed read (its reason was shown).</returns>
    private async Task<string?> _ReadCopyTextAsync(ListSelection selection)
    {
        StringBuilder text = new((int)Math.Min(selection.Count * 64, _CopyInitialMax));
        TItem[] buffer = ArrayPool<TItem>.Shared.Rent(_CopyBlock);
        RowSource<TItem> source = _Source!;
        try
        {
            foreach (ListRowRange range in selection.Ranges)
            {
                for (long first = range.First; first <= range.Last;)
                {
                    int length = (int)Math.Min(_CopyBlock, range.Last - first + 1);
                    int rows = await source.ReadAsync(first, buffer.AsMemory(0, length), _Cancel.Token).ConfigureAwait(
                        true);
                    if (rows != length)
                    {
                        _Toasts.Show(_T.ListReadFailed(RowCache<TItem>.WrongRowCount), ToastKind.Error);
                        return null;
                    }

                    _AppendLines(text, buffer.AsSpan(0, rows));
                    first += length;
                }
            }

            return text.ToString();
        }
        catch (OperationCanceledException) when (_Cancel.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception exception)
        {
            // Catch everything: the source and CopyText are owner code; a failed copy copies nothing and names the
            // reason.
            _Toasts.Show(_T.ListReadFailed(ContributionBoundary.SafeMessage(exception)), ToastKind.Error);
            return null;
        }
        finally
        {
            ArrayPool<TItem>.Shared.Return(buffer, RuntimeHelpers.IsReferenceOrContainsReferences<TItem>());
        }
    }

    /// <summary>Appends one line per row.</summary>
    /// <param name="text">The text.</param>
    /// <param name="rows">The rows.</param>
    private void _AppendLines(StringBuilder text, ReadOnlySpan<TItem> rows)
    {
        foreach (TItem row in rows)
        {
            if (text.Length > 0)
            {
                _ = text.Append('\n');
            }

            if (CopyText is not null)
            {
                _ = text.Append(CopyText(row));
                continue;
            }

            // Without CopyText: the column texts joined by tabs, or the row's own text.
            if (_ColumnSet.Count == 0)
            {
                _ = text.Append(row?.ToString());
                continue;
            }

            for (int i = 0; i < _ColumnSet.Count; i++)
            {
                _ = text.Append(i == 0 ? string.Empty : "\t").Append(_ColumnSet[i].Text(row));
            }
        }
    }

    /// <summary>The <c>aria-description</c> of the root: the keyboard row's position, or null.</summary>
    private string? _ActivePositionText => _Controller.Selection.Active is long active
        ? _T.ListRowOf(active + 1, _Controller.Count)
        : null;

    /// <summary>The id of the rendered keyboard row, or null.</summary>
    private string? _ActiveRowId => _Controller.Selection.Active is long active && active >= _Controller.Window.First
        && active < _Controller.Window.End
        ? RowId(active)
        : null;

    /// <summary>The inline height of a placeholder in measured mode, or null.</summary>
    /// <param name="row">The row.</param>
    /// <param name="slot">The state.</param>
    /// <returns>The style.</returns>
    private string? _PlaceholderHeight(long row, RowSlot slot) => slot != RowSlot.Ready && !_Controller.FixedHeights
        ? "--ni-row-h: " + ListAria.Px(_Controller.Layout.Height(row))
        : null;

    /// <summary>The thumb share text.</summary>
    private string _ShareText => ListAria.Number(_Controller.Layout.ShareOf(_Controller.Position));

    /// <summary>The thumb length text.</summary>
    private string _ThumbText => ListAria.Number(_Controller.Layout.ThumbShare());

    /// <summary>1 when the list scrolls, else 0.</summary>
    private string _RangeFlag => _Controller.Layout.Max == ListLayout.Start
        ? "0"
        : "1";

    /// <summary>The loading rows of the window (<c>data-loading</c>; a UI test waits for 0 before it reads the
    /// rows).</summary>
    private int _Loading => _CountWindow(static slot => slot is RowSlot.Missing or RowSlot.Loading);

    /// <summary>The failed rows of the window.</summary>
    private int _Failed => _CountWindow(static slot => slot == RowSlot.Failed);

    /// <summary>Counts window rows in a state.</summary>
    /// <param name="match">The state test.</param>
    /// <returns>The count.</returns>
    private int _CountWindow(Func<RowSlot, bool> match)
    {
        int count = 0;
        for (long row = _Controller.Window.First; row < _Controller.Window.End; row++)
        {
            if (match(_Controller.Cache.State(row)))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>An invariant decimal.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    private static string _Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}
