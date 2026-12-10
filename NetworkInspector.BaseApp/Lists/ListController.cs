// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>What the component does after an input call.</summary>
internal enum ListInputResult : byte
{
    /// <summary>A stale call: nothing changed, no render.</summary>
    Ignored,

    /// <summary>The state changed (or a refused call must be acknowledged): render.</summary>
    Changed,

    /// <summary>Copy the selection, then render.</summary>
    Copy,

    /// <summary>Open the row menu of <see cref="ListController{TItem}.MenuRequest"/>, then render.</summary>
    Menu,

    /// <summary>Render, then hand the selection with its keyboard row to the owner's Enter callback.</summary>
    Enter,
}

/// <summary>A row menu to open at a point of the view (client px).</summary>
/// <param name="Row">The row the menu is for.</param>
/// <param name="X">Client x.</param>
/// <param name="Y">Client y.</param>
internal readonly record struct ListMenuRequest(long Row, double X, double Y);

/// <summary>
/// The state of one rendered list: count snapshot, position, window, selection, acknowledged sequence, and the row
/// cache; turns
/// checked browser input into new state. The component renders it and owns nothing else.
/// </summary>
/// <typeparam name="TItem">The row type.</typeparam>
/// <remarks>
/// Not thread-safe: used only on the circuit's synchronization context (see the component remarks).
/// Invariant: reads ask only below <see cref="Count"/>, the snapshot taken when a source notice is applied; count and
/// generation
/// are always taken as one pair.
/// </remarks>
/// <seealso cref="ListLayout"/>
/// <seealso cref="RowCache{TItem}"/>
/// <seealso cref="ListInput"/>
internal sealed class ListController<TItem> : IDisposable
{
    /// <summary>The row height in CSS px before the browser measured one: <c>--list-row</c> with a mouse at UI scale
    /// 100 % (1.5rem
    /// at 16 px); the first measure replaces it (36 px with touch, or another UI scale).</summary>
    /// <remarks>Sync: the <c>list-row</c> token of <see cref="Styling.StyleValues"/>.</remarks>
    internal const double DefaultRowPx = 24;

    /// <summary>The log.</summary>
    private readonly ILogger _Logger;

    /// <summary>The owner's height model, or null for fixed heights measured in the browser.</summary>
    private IRowHeights? _OwnerHeights;

    /// <summary>The height model in use.</summary>
    private IRowHeights _Heights;

    /// <summary>The measured fixed row height.</summary>
    private double _RowPx = DefaultRowPx;

    /// <summary>The visible height.</summary>
    private double _Viewport;

    /// <summary>The move direction of the last move: -1, 0, or +1.</summary>
    private int _Direction;

    /// <summary>Whether a refused call was logged (once per list).</summary>
    private bool _LoggedRefusal;

    /// <summary>Whether reading started (after the first interactive render; the prerender reads nothing).</summary>
    private bool _Started;

    /// <summary>The columns' widths in rem.</summary>
    private double[] _ColumnWidthsRem = [];

    /// <summary>The columns' minimum widths in rem.</summary>
    private double[] _ColumnMinimumsRem = [];

    /// <summary>Creates the state of one list.</summary>
    /// <param name="source">The source.</param>
    /// <param name="heights">The owner's height model, or null for fixed heights.</param>
    /// <param name="readsParallel">The live <c>ui.listReadsParallel</c>.</param>
    /// <param name="changed">Called after an asynchronous read completion (the component re-renders).</param>
    /// <param name="logger">The log.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="heights"/> is null.</exception>
    internal ListController(RowSource<TItem> source, IRowHeights? heights, Limit readsParallel, Action changed,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(logger);
        _Logger = logger;
        _OwnerHeights = heights;
        _Heights = heights ?? new FixedRowHeights(DefaultRowPx);
        Cache = new RowCache<TItem>(source, readsParallel, changed, logger);
        (Count, Generation) = _Snapshot(source);
        _Rebuild();
        Position = ListLayout.Start;
        _Refresh();
    }

    /// <summary>The count snapshot.</summary>
    internal long Count { get; private set; }

    /// <summary>The generation of the snapshot.</summary>
    internal long Generation { get; private set; }

    /// <summary>The position.</summary>
    internal ListPosition Position { get; private set; }

    /// <summary>The rendered rows.</summary>
    internal ListWindow Window { get; private set; }

    /// <summary>The geometry of the snapshot.</summary>
    internal ListLayout Layout { get; private set; }

    /// <summary>The selection.</summary>
    internal ListSelection Selection { get; private set; } = ListSelection.None;

    /// <summary>How many selected rows left the list in the replaces since the person last changed the selection: their
    /// items were
    /// gone or never read, so the source could not find them; 0 when none left. The list names the number in a
    /// note.</summary>
    internal long SelectionLeft { get; private set; }

    /// <summary>The last processed sequence; rendered as <c>data-seq</c>.</summary>
    internal int Acknowledged { get; private set; }

    /// <summary>The item of the keyboard row as the last replace found it; with <see cref="_ActiveItemRow"/>.</summary>
    /// <remarks>Why: a replace clears the cache, and a second replace can arrive before the row is read again (a page
    /// that
    /// republishes snapshots every 250 ms); without this item the second replace drops the selection the user just
    /// made.</remarks>
    private TItem _ActiveItem = default!;

    /// <summary>The row <see cref="_ActiveItem"/> sits at, or -1 when none is remembered.</summary>
    private long _ActiveItemRow = -1;

    /// <summary>The items of the selected read rows during one replace; empty between replaces.</summary>
    /// <remarks>Perf: reused, so a replace allocates no list once the capacity fits the selection inside the
    /// cover.</remarks>
    private readonly List<TItem> _Kept = [];

    /// <summary>The new rows of <see cref="_Kept"/> during one replace; empty between replaces. Reused like
    /// <see cref="_Kept"/>.</summary>
    private readonly List<long> _KeptRows = [];

    /// <summary>The selected items the last replace found, by their new row: what <see cref="_ActiveItem"/> is for the
    /// keyboard row,
    /// for the whole selection.</summary>
    /// <remarks>Why: a replace clears the cache, and a second replace can arrive before the rows are read again (a page
    /// that
    /// republishes snapshots every 250 ms); without these items it would drop every selected row it cannot read. A row
    /// read again
    /// wins over its remembered item. Bound: at most the rows the last replace kept, which come from the cache's cover,
    /// so at most
    /// <see cref="RowCache{TItem}.Capacity"/>. Emptied when the person starts a new selection (click, Shift span,
    /// go-to, select
    /// all), on a new source, and on a selection of all rows; a Ctrl choice keeps the rows that stay selected
    /// (<see cref="_Choose"/>). Perf: reused; <see cref="Dictionary{TKey, TValue}.Clear"/> keeps the
    /// capacity.</remarks>
    private readonly Dictionary<long, TItem> _Remembered = [];

    /// <summary>The rows around the window.</summary>
    internal RowCache<TItem> Cache { get; }

    /// <summary>True when the owner gave no height model or a <see cref="FixedRowHeights"/>.</summary>
    internal bool FixedHeights => _OwnerHeights is null or FixedRowHeights;

    /// <summary>The root font size in px the browser reported last.</summary>
    internal double RemPx { get; private set; } = 16;

    /// <summary>The menu the last <see cref="ListInputResult.Menu"/> asked for.</summary>
    internal ListMenuRequest? MenuRequest { get; private set; }

    /// <summary>Starts reading: the first pump after the first interactive render.</summary>
    internal void Start()
    {
        _Started = true;
        Cache.Pump();
    }

    /// <summary>Scrolls by pixels and takes the sizes the browser measured.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="pixels">The step (positive = toward the end).</param>
    /// <param name="viewport">The visible height.</param>
    /// <param name="rowPx">The measured fixed row height; 0 when no row is rendered yet.</param>
    /// <param name="remPx">The root font size.</param>
    /// <returns>What to do next.</returns>
    internal ListInputResult Scroll(int sequence, double pixels, double viewport, double rowPx, double remPx)
    {
        if (sequence <= Acknowledged)
        {
            return ListInputResult.Ignored;
        }

        if (!ListInput.TryReadStep(pixels, out double step) || !_TryTakeSizes(viewport, rowPx, remPx))
        {
            return _Refuse(sequence, "Scroll");
        }

        Position = Layout.Move(Position, step);
        if (step != 0)
        {
            _Direction = Math.Sign(step);
        }

        return _Done(sequence, ListInputResult.Changed);
    }

    /// <summary>Jumps to a thumb share.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="share">The share, 0 to 1.</param>
    /// <param name="viewport">The visible height.</param>
    /// <param name="rowPx">The measured fixed row height; 0 when no row is rendered yet.</param>
    /// <param name="remPx">The root font size.</param>
    /// <returns>What to do next.</returns>
    internal ListInputResult Jump(int sequence, double share, double viewport, double rowPx, double remPx)
    {
        if (sequence <= Acknowledged)
        {
            return ListInputResult.Ignored;
        }

        if (!ListInput.TryReadShare(share, out double at) || !_TryTakeSizes(viewport, rowPx, remPx))
        {
            return _Refuse(sequence, "Jump");
        }

        Position = Layout.AtShare(at);
        _Direction = 0;
        return _Done(sequence, ListInputResult.Changed);
    }

    /// <summary>Handles a key.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="key">The key name.</param>
    /// <param name="times">The presses merged into the call.</param>
    /// <param name="modifiers">The modifier bits.</param>
    /// <returns>What to do next.</returns>
    internal ListInputResult Press(int sequence, string? key, int times, int modifiers)
    {
        if (sequence <= Acknowledged)
        {
            return ListInputResult.Ignored;
        }

        if (!ListInput.TryReadKey(key, out ListKey pressed))
        {
            return _Refuse(sequence, "Press");
        }

        int repeat = ListInput.ReadRepeat(times);
        ListModifiers held = ListInput.ReadModifiers(modifiers);
        switch (pressed)
        {
            case ListKey.SelectAll:
                _Choose(ListSelection.All(Count, Selection.Active));
                return _Done(sequence, ListInputResult.Changed);
            case ListKey.Copy:
                return _Done(sequence, ListInputResult.Copy);
            case ListKey.Menu:
                return _OpenMenu(sequence, Selection.Active ?? Position.Row, 0, 0);
            case ListKey.Enter:
                // Enter opens the keyboard row; without one there is nothing to open, so the call is only acknowledged.
                return _Done(sequence, Selection.Active is null
                    ? ListInputResult.Changed
                    : ListInputResult.Enter);
            case ListKey.Space:
                return _Done(sequence, _SelectActive(held));
            default:
                _Navigate(pressed, repeat, held);
                return _Done(sequence, ListInputResult.Changed);
        }
    }

    /// <summary>Handles a click or tap on a row.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="row">The row index text.</param>
    /// <param name="modifiers">The modifier bits.</param>
    /// <returns>What to do next.</returns>
    internal ListInputResult Pick(int sequence, string? row, int modifiers)
    {
        if (sequence <= Acknowledged)
        {
            return ListInputResult.Ignored;
        }

        if (!ListInput.TryReadRow(row, Count, out long picked))
        {
            return _Refuse(sequence, "Pick");
        }

        ListModifiers held = ListInput.ReadModifiers(modifiers);
        // Shift spans from the anchor (Ctrl+Shift adds the span to the selection), Ctrl toggles, a plain click selects
        // one row.
        bool shift = (held & ListModifiers.Shift) != 0;
        bool toggle = (held & ListModifiers.Toggle) != 0;
        _Choose(shift
            ? toggle
                ? Selection.WithSpan(Selection.Anchor ?? picked, picked)
                : ListSelection.Span(Selection.Anchor ?? picked, picked)
            : toggle
                ? Selection.Toggle(picked)
                : ListSelection.Only(picked), keepsPart: toggle);
        return _Done(sequence, ListInputResult.Changed);
    }

    /// <summary>Handles a right click, long press, Shift+F10, or the context menu key.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="row">The row index text; empty for the keyboard row (or the top row).</param>
    /// <param name="x">Client x.</param>
    /// <param name="y">Client y.</param>
    /// <returns>What to do next.</returns>
    internal ListInputResult Menu(int sequence, string? row, double x, double y)
    {
        if (sequence <= Acknowledged)
        {
            return ListInputResult.Ignored;
        }

        if (!ListInput.TryReadCoordinate(x, out double clientX) || !ListInput.TryReadCoordinate(y, out double clientY))
        {
            return _Refuse(sequence, "Menu");
        }

        if (string.IsNullOrEmpty(row))
        {
            return _OpenMenu(sequence, Selection.Active ?? Position.Row, clientX, clientY);
        }

        return ListInput.TryReadRow(row, Count, out long target)
            ? _OpenMenu(sequence, target, clientX, clientY)
            : _Refuse(sequence, "Menu");
    }

    /// <summary>Selects only <paramref name="row"/> and makes it the keyboard row, as a click on it does, and scrolls
    /// only as far as
    /// needed to show it whole (an action from inside a shown row leaves the view where it is).</summary>
    /// <param name="row">The 0-based row.</param>
    /// <returns><see langword="false"/> for a row outside the list; the selection then stays.</returns>
    /// <remarks>No sequence number: an owner calls it on the renderer's dispatcher, not the browser, so the browser's
    /// input order
    /// stays untouched.</remarks>
    internal bool Select(long row)
    {
        if (row < 0 || row >= Count)
        {
            return false;
        }

        Position = Layout.Reveal(Position, row);
        _Choose(ListSelection.Only(row));
        _Direction = 0;
        _Refresh();
        return true;
    }

    /// <summary>Shows <paramref name="row"/> at the top, selects only it, and makes it the keyboard row.</summary>
    /// <param name="row">The 0-based row.</param>
    /// <returns><see langword="false"/> for a row outside the list.</returns>
    internal bool GoTo(long row)
    {
        if (row < 0 || row >= Count)
        {
            return false;
        }

        Position = Layout.At(row);
        _Choose(ListSelection.Only(row));
        _Direction = 0;
        _Refresh();
        return true;
    }

    /// <summary>Applies a source notice: growth follows the end or keeps the shown rows; a replace keeps the reference
    /// item.</summary>
    /// <param name="change">The merged notice.</param>
    /// <param name="find">Finds the new row of an item, or null (the component passes
    /// <see cref="RowSource{TItem}.TryFind"/>).</param>
    internal void ApplyChange(RowSourceChange change, Func<TItem, long?> find)
    {
        ArgumentNullException.ThrowIfNull(find);

        // A notice of an older generation arrives late from another thread: the shown generation is newer.
        if (change.Generation < Generation || change.Count < 0)
        {
            return;
        }

        if (change.Generation == Generation)
        {
            bool atEnd = Count > 0 && Position == Layout.Max;
            Count = change.Count;
            _Rebuild();
            Position = atEnd
                ? Layout.Max
                : Layout.Clamp(Position);
            Selection = Selection.Within(Count);
            _Refresh();
            return;
        }

        _Replace(change, find);
    }

    /// <summary>Uses another source or height model: everything starts over at the top.</summary>
    /// <param name="source">The source.</param>
    /// <param name="heights">The owner's height model, or null.</param>
    internal void SetSource(RowSource<TItem> source, IRowHeights? heights)
    {
        ArgumentNullException.ThrowIfNull(source);
        _OwnerHeights = heights;
        _Heights = heights ?? new FixedRowHeights(_RowPx);
        Cache.SetSource(source);
        (Count, Generation) = _Snapshot(source);
        _Rebuild();
        Position = ListLayout.Start;
        _Choose(ListSelection.None);
        (_ActiveItem, _ActiveItemRow) = (default!, -1);
        _Direction = 0;
        _Refresh();
    }

    /// <summary>Reads a failed row again.</summary>
    /// <param name="row">The row.</param>
    internal void Retry(long row) => Cache.Retry(row);

    /// <summary>Takes measured heights of rendered rows into the height model and re-lays out the window.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="firstRow">The first measured row as index text.</param>
    /// <param name="heights">The heights in px of a run of rendered rows.</param>
    /// <returns><see cref="ListInputResult.Ignored"/> for a stale sequence; <see cref="ListInputResult.Changed"/>
    /// otherwise (a
    /// refused report changes only the acknowledgement).</returns>
    /// <remarks>Security: the run must start at a rendered row and stay inside the window; each height must be finite
    /// and within
    /// 1 to 10,000 px (<see cref="ListInput.MaxRowHeight"/>, the list's display rule), or the whole report is refused.
    /// The height
    /// model's own guard accepts the wider 1 to 100,000 px on purpose: it protects the model for every caller, this
    /// rule protects
    /// the list. The anchor row and offset stay, so the shown rows do not move (the module places the window by the
    /// anchor row's
    /// real <c>offsetTop</c>); a list at its end stays at its end.</remarks>
    internal ListInputResult Measure(int sequence, string? firstRow, double[]? heights)
    {
        if (sequence <= Acknowledged)
        {
            return ListInputResult.Ignored;
        }

        if (!ListInput.TryReadRow(firstRow, Count, out long first) || first < Window.First
            || !ListInput.TryReadHeights(heights, Window.Rows, out ReadOnlySpan<double> measured) || measured.Length
                > Window.End - first)
        {
            return _Refuse(sequence, "Measure");
        }

        // When the estimated height fit in the view (Layout.Max == default), the list is at the top, not scrolled to
        // the end; measuring taller rows keeps it at the top instead of jumping to the bottom.
        bool atEnd = Count > 0 && Layout.Max != default && Position == Layout.Max;
        _Heights.Report(first, measured);
        _Rebuild();
        Position = atEnd
            ? Layout.Max
            : Layout.Clamp(Position);
        return _Done(sequence, ListInputResult.Changed);
    }

    /// <summary>The columns' widths in rem now (declared, or as the person resized them).</summary>
    internal ReadOnlySpan<double> ColumnWidthsRem => _ColumnWidthsRem;

    /// <summary>The columns' minimum widths in rem.</summary>
    internal ReadOnlySpan<double> ColumnMinimumsRem => _ColumnMinimumsRem;

    /// <summary>The fixed row height in px the browser measured last (the card height of a list in card
    /// form).</summary>
    internal double RowPx => _RowPx;

    /// <summary>Takes the declared widths of the columns; every width starts at its declared value.</summary>
    /// <param name="widthRem">The starting widths.</param>
    /// <param name="minimumRem">The minimum widths.</param>
    /// <exception cref="ArgumentException">The spans differ in length (a caller bug).</exception>
    internal void SetColumns(ReadOnlySpan<double> widthRem, ReadOnlySpan<double> minimumRem)
    {
        if (widthRem.Length != minimumRem.Length)
        {
            throw new ArgumentException("One minimum per column is needed.", nameof(minimumRem));
        }

        _ColumnWidthsRem = widthRem.ToArray();
        _ColumnMinimumsRem = minimumRem.ToArray();
    }

    /// <summary>Sets the width of one column in px, clamped to its minimum and to the widest a list can be.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="column">The column index.</param>
    /// <param name="widthPx">The width in px.</param>
    /// <returns>What to do next.</returns>
    /// <remarks>The browser clamps a drag to the room the other minimums leave in the view; the server bound is the
    /// largest
    /// viewport (it does not know the view width), so a forged width can only widen a column inside the clipped
    /// list.</remarks>
    internal ListInputResult ResizeColumn(int sequence, int column, double widthPx)
    {
        if (sequence <= Acknowledged)
        {
            return ListInputResult.Ignored;
        }

        if (!ListInput.TryReadColumn(column, _ColumnWidthsRem.Length) || !ListInput.TryReadWidth(widthPx,
            out double width))
        {
            return _Refuse(sequence, "ResizeColumn");
        }

        _ColumnWidthsRem[column] = Math.Max(_ColumnMinimumsRem[column], width / RemPx);
        Acknowledged = sequence;
        return ListInputResult.Changed;
    }

    /// <inheritdoc/>
    public void Dispose() => Cache.Dispose();

    /// <summary>Reads count and generation as one pair: the generation before and after the count must agree.</summary>
    /// <param name="source">The source.</param>
    /// <returns>The pair.</returns>
    private static (long Count, long Generation) _Snapshot(RowSource<TItem> source)
    {
        // A replace between the reads changes the generation; try again (a replace is rare, so this ends at once).
        for (int attempt = 0; ; attempt++)
        {
            long generation = source.Generation;
            long count = source.Count;
            if (source.Generation == generation || attempt >= 16)
            {
                return (Math.Max(count, 0), generation);
            }
        }
    }

    /// <summary>A replace (new generation): the reference item keeps its distance from the view top when the source
    /// finds it; every
    /// selected item the source finds stays selected at its new row, a selection of all rows stays all rows, and the
    /// selected rows it
    /// cannot find add to <see cref="SelectionLeft"/>.</summary>
    /// <param name="change">The notice.</param>
    /// <param name="find">Finds the new row of an item; called once for the reference and once per remembered
    /// item.</param>
    /// <remarks>Only read rows and the rows the last replace found (<see cref="_Remembered"/>) have items, so only
    /// those selected
    /// rows inside the cache's cover (at most <see cref="RowCache{TItem}.Capacity"/>) can be found again; a selected
    /// row that was
    /// never read leaves the selection and is counted. Cost: one <c>find</c> per remembered item, on a replace only
    /// (not a hot
    /// path).</remarks>
    private void _Replace(RowSourceChange change, Func<TItem, long?> find)
    {
        // The reference: the keyboard item when read, else (away from the top) the item of the top row, the reading
        // place.
        bool hasReference = false;
        bool wasActive = false;
        TItem reference = default!;
        double distance = 0;
        if (Selection.Active is long active && Cache.State(active) == RowSlot.Ready)
        {
            (hasReference, wasActive, reference, distance) = (true, true, Cache.Item(active), Layout.DistanceOf(
                Position, active));
        }
        else if (Selection.Active is long remembered && remembered == _ActiveItemRow)
        {
            // The row was not read again since the last replace: its item from that replace is the reference.
            (hasReference, wasActive, reference, distance) = (true, true, _ActiveItem, Layout.DistanceOf(Position,
                remembered));
        }
        else if (Position != ListLayout.Start && Cache.State(Position.Row) == RowSlot.Ready)
        {
            (hasReference, reference, distance) = (true, Cache.Item(Position.Row), -Position.Offset);
        }

        // The reference's new row before anything changes: a find that throws (owner code) leaves the list as it was.
        long? found = hasReference
            ? find(reference)
            : null;

        // Before the cache empties: whether every row is selected (that stays every row without a walk), else the items
        // of the
        // selected rows that were read, and whether the keyboard row is one of the selected rows.
        long previousCount = Selection.Count;
        bool all = Count > 0 && previousCount == Count;
        bool activeSelected = Selection.Active is long keyboardRow && Selection.Contains(keyboardRow);
        if (!all)
        {
            _RememberSelectedItems();
        }

        Cache.Clear();
        Count = change.Count;
        Generation = change.Generation;
        _Rebuild();
        long? activeRow = null;
        if (found is long row && row >= 0 && row < Count)
        {
            Position = Layout.Move(new ListPosition(row, 0), double.IsFinite(distance) ? -distance : 0);
            activeRow = wasActive
                ? row
                : null;
            (_ActiveItem, _ActiveItemRow) = wasActive
                ? (reference, row)
                : (default!, -1);
        }
        else
        {
            // The item is gone or cannot be found: the view keeps its row index and the keyboard row is dropped.
            Position = Layout.Clamp(Position);
            (_ActiveItem, _ActiveItemRow) = (default!, -1);
        }

        // The new selection: all rows of the new count, or the rows of the remembered items the source still finds.
        // Rows that left
        // add to the note until the person chooses again (a later replace that loses nothing keeps the note).
        if (all)
        {
            // All rows stay all rows without items: nothing to remember.
            _Remembered.Clear();
        }

        Selection = all
            ? ListSelection.All(Count, activeRow)
            : _FindRemembered(find, activeSelected ? activeRow : null, activeRow);
        if (!all && previousCount > Selection.Count)
        {
            SelectionLeft += previousCount - Selection.Count;
        }

        _Refresh();
    }

    /// <summary>Remembers the items of the selected rows before a replace empties the cache, in row order: the read
    /// item of a row,
    /// else the item the last replace found at that row (<see cref="_Remembered"/>).</summary>
    /// <remarks>Walks the cache's cover only (at most <see cref="RowCache{TItem}.Capacity"/> rows, one binary search
    /// each, one
    /// lookup for a selected row that is not read): a row outside it has no item to find again, which also bounds what
    /// <see cref="_Remembered"/> can hold after this replace.</remarks>
    private void _RememberSelectedItems()
    {
        _Kept.Clear();
        long end = Cache.CoverFirst + Cache.CoverLength;
        for (long row = Cache.CoverFirst; row < end; row++)
        {
            if (!Selection.Contains(row))
            {
                continue;
            }

            // A row read since the last replace wins: its item is what the source holds at that row now.
            if (Cache.State(row) == RowSlot.Ready)
            {
                _Kept.Add(Cache.Item(row));
            }
            else if (_Remembered.TryGetValue(row, out TItem? remembered))
            {
                _Kept.Add(remembered);
            }
        }
    }

    /// <summary>The selection of the remembered items at their new rows; an item the source cannot find, or finds
    /// outside the new
    /// count, leaves it. The found items become <see cref="_Remembered"/> at their new rows for the next replace; the
    /// scratch lists
    /// are emptied afterwards, also when <paramref name="find"/> throws (then nothing stays remembered).</summary>
    /// <param name="find">Finds the new row of an item.</param>
    /// <param name="selectedActive">The new keyboard row when it was selected before the replace (it stays selected
    /// even when its
    /// row was not read again since the last replace); null otherwise.</param>
    /// <param name="activeRow">The new keyboard row, or null when its item is gone.</param>
    /// <returns>The selection; <see cref="ListSelection.None"/> when no row is found and no keyboard row is
    /// left.</returns>
    private ListSelection _FindRemembered(Func<TItem, long?> find, long? selectedActive, long? activeRow)
    {
        _Remembered.Clear();
        bool completed = false;
        try
        {
            foreach (TItem item in _Kept)
            {
                if (find(item) is long row && row >= 0 && row < Count)
                {
                    _KeptRows.Add(row);
                    _Remembered[row] = item;
                }
            }

            if (selectedActive is long active)
            {
                _KeptRows.Add(active);
            }

            ListSelection selection = ListSelection.OfRows(_KeptRows, activeRow);
            completed = true;
            return selection;
        }
        finally
        {
            // Invariant: only items the source found stay held (in _Remembered); a removed item does not stay alive in
            // the list, and
            // a find that threw leaves no half-filled memory of rows the selection does not show.
            _Kept.Clear();
            _KeptRows.Clear();
            if (!completed)
            {
                _Remembered.Clear();
            }
        }
    }

    /// <summary>Selects the keyboard row (Space); with Toggle it toggles it.</summary>
    /// <param name="held">The modifiers.</param>
    /// <returns>The result.</returns>
    private ListInputResult _SelectActive(ListModifiers held)
    {
        if (Count == 0)
        {
            return ListInputResult.Changed;
        }

        long row = Selection.Active is long active && active < Count
            ? active
            : Position.Row;
        bool toggle = (held & ListModifiers.Toggle) != 0;
        _Choose(toggle
            ? Selection.Toggle(row)
            : ListSelection.Only(row), keepsPart: toggle);
        return ListInputResult.Changed;
    }

    /// <summary>Moves the keyboard row by a navigation key and shows it.</summary>
    /// <param name="key">The key.</param>
    /// <param name="times">The presses.</param>
    /// <param name="held">The modifiers.</param>
    private void _Navigate(ListKey key, int times, ListModifiers held)
    {
        long? next = Layout.Step(Selection.Active, Position, key, times);
        if (next is not long row)
        {
            return;
        }

        _Direction = key is ListKey.Up or ListKey.PageUp or ListKey.Home
            ? -1
            : 1;
        Position = Layout.Reveal(Position, row);
        // Shift spans from the anchor (Ctrl+Shift adds the span to the selection), Ctrl moves only the keyboard row, a
        // plain key
        // selects the row.
        bool shift = (held & ListModifiers.Shift) != 0;
        bool toggle = (held & ListModifiers.Toggle) != 0;
        _Choose(shift
            ? toggle
                ? Selection.WithSpan(Selection.Anchor ?? row, row)
                : ListSelection.Span(Selection.Anchor ?? row, row)
            : toggle
                ? Selection.WithActive(row)
                : ListSelection.Only(row), keepsPart: toggle);
    }

    /// <summary>Records a menu for <paramref name="row"/>; a row outside the selection becomes the only selected
    /// row.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="row">The row.</param>
    /// <param name="x">Client x.</param>
    /// <param name="y">Client y.</param>
    /// <returns><see cref="ListInputResult.Menu"/>, or Changed for an empty list.</returns>
    private ListInputResult _OpenMenu(int sequence, long row, double x, double y)
    {
        if (Count == 0 || row < 0 || row >= Count)
        {
            return _Done(sequence, ListInputResult.Changed);
        }

        if (!Selection.Contains(row))
        {
            _Choose(ListSelection.Only(row));
        }

        MenuRequest = new ListMenuRequest(row, x, y);
        return _Done(sequence, ListInputResult.Menu);
    }

    /// <summary>Takes a selection the person (or the owner on the person's behalf) made: it replaces the selection, and
    /// the note of
    /// selected rows that left the list ends, because it spoke of the selection before this one.</summary>
    /// <param name="chosen">The new selection.</param>
    /// <param name="keepsPart">True for a choice that keeps part of the old selection (Ctrl-toggle of a row, Ctrl+arrow
    /// move of
    /// the keyboard row, Ctrl+Shift span added to the selection): the remembered items of rows that stay selected stay
    /// remembered. False for a choice that starts a new
    /// selection (click, Shift span, go-to, select all, a new source): every remembered item is forgotten.</param>
    /// <remarks>Cost with <paramref name="keepsPart"/>: one pass over the remembered items (at most
    /// <see cref="RowCache{TItem}.Capacity"/>), one binary search each.</remarks>
    private void _Choose(ListSelection chosen, bool keepsPart = false)
    {
        Selection = chosen;
        SelectionLeft = 0;
        if (!keepsPart)
        {
            _Remembered.Clear();
            return;
        }

        // Why: a row still selected but not read again since the last replace must survive the next replace. Removing
        // during the
        // enumeration is allowed for Dictionary since .NET Core 3.0.
        foreach (long row in _Remembered.Keys)
        {
            if (!chosen.Contains(row))
            {
                _ = _Remembered.Remove(row);
            }
        }
    }

    /// <summary>Takes the sizes of a Scroll or Jump call.</summary>
    /// <param name="viewport">The visible height.</param>
    /// <param name="rowPx">The fixed row height; 0 means "not measured" and keeps the current one.</param>
    /// <param name="remPx">The root font size.</param>
    /// <returns><see langword="false"/> when a size is refused.</returns>
    private bool _TryTakeSizes(double viewport, double rowPx, double remPx)
    {
        if (!ListInput.TryReadViewport(viewport, out double view) || !ListInput.TryReadRem(remPx, out double rem))
        {
            return false;
        }

        double row = _RowPx;
        if (_OwnerHeights is null && rowPx != 0 && !ListInput.TryReadRowHeight(rowPx, out row))
        {
            return false;
        }

        RemPx = rem;
        bool heightChanged = _OwnerHeights is null && row != _RowPx;
        if (heightChanged)
        {
            _RowPx = row;
            _Heights = new FixedRowHeights(row);
        }

        if (heightChanged || view != _Viewport)
        {
            _Viewport = view;
            _Rebuild();
            Position = Layout.Clamp(Position);
        }

        return true;
    }

    /// <summary>Acknowledges a refused call: logged once per list (the call name only, never the values).</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="call">The call name.</param>
    /// <returns>Changed, so the acknowledgement renders.</returns>
    private ListInputResult _Refuse(int sequence, string call)
    {
        Acknowledged = sequence;
        if (!_LoggedRefusal)
        {
            _LoggedRefusal = true;
            ListLog.CallRefused(_Logger, call);
        }

        return ListInputResult.Changed;
    }

    /// <summary>Finishes a processed call: acknowledges it and recomputes the window and the cover.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="result">The result to return.</param>
    /// <returns><paramref name="result"/>.</returns>
    private ListInputResult _Done(int sequence, ListInputResult result)
    {
        Acknowledged = sequence;
        _Refresh();
        return result;
    }

    /// <summary>Rebuilds the layout for the count, viewport, and height model.</summary>
    private void _Rebuild() => Layout = new ListLayout(Count, _Viewport, _Heights);

    /// <summary>Recomputes the window and the cover, and starts reads.</summary>
    private void _Refresh()
    {
        Window = Layout.Window(Position, _Direction);

        // Read ahead one view in the move direction and Trail rows against it; before a move one view on both sides.
        int visible = Math.Max(Window.VisibleRows, 1);
        (int before, int after) = _Direction switch
        {
            > 0 => (ListLayout.Trail, visible),
            < 0 => (visible, ListLayout.Trail),
            _ => (visible, visible),
        };
        long first = Math.Max(0, Window.First - before);
        long end = Count - Window.End > after
            ? Window.End + after
            : Count;
        Cache.Cover(first, (int)Math.Min(end - first, RowCache<TItem>.Capacity), Window.AnchorRow, Window.VisibleRows,
            Count, Generation);
        if (_Started)
        {
            Cache.Pump();
        }
    }
}
