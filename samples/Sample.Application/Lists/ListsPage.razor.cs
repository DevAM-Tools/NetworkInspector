// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Lists;

/// <summary>The lists page: a synthetic list of up to 10^10 computed rows with a fault switch, a growing list fed by a
/// writer at up
/// to 1,000,000 rows per second with a reverse order, a paste button, a native 1,000-row reference list for the wheel
/// step, and the
/// adding-rows toggle in its top row while the growing list shows (the sample's toggle tool).</summary>
/// <remarks>Per window: each page instance has its own synthetic source; the growing feed is one singleton of the
/// host.</remarks>
public partial class ListsPage : IDisposable
{
    /// <summary>The synthetic row counts the page offers.</summary>
    private static readonly long[] _Counts = [0, 1, 2, 1_000, 100_000, 1_000_000, 10_000_000_000];

    /// <summary>The prefills of the growing list.</summary>
    private static readonly long[] _Prefills = [0, 1_000_000, 100_000_000];

    /// <summary>The rates of the growing list.</summary>
    private static readonly long[] _Rates = [0, 10_000, 1_000_000];

    /// <summary>Ends a running prefill when the page goes away.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>The composition (messages).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The growing feed.</summary>
    [Inject]
    private GrowingFeed _Feed { get; set; } = null!;

    /// <summary>The sample's texts.</summary>
    [Inject]
    private ITexts<SampleTexts> _T { get; set; } = null!;

    /// <summary>The window's toasts.</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>The window's script runtime (the clipboard module).</summary>
    [Inject]
    private IJSRuntime _Js { get; set; } = null!;

    /// <summary>The window's appearance: a language change re-renders the page.</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The synthetic list.</summary>
    private SyntheticRowSource _Synthetic = null!;

    /// <summary>The growing list.</summary>
    private ReversibleGrowingSource _Growing = null!;

    /// <summary>The list shown: <c>synthetic</c>, <c>growing</c>, or <c>mixed</c>.</summary>
    private string _Kind = "synthetic";

    /// <summary>The mixed-height list of the chosen count.</summary>
    private MixedRowSource _Mixed = null!;

    /// <summary>The height model of the mixed list (one instance per count: the list starts over on a new
    /// instance).</summary>
    private MeasuredRowHeights _MixedHeights = new(24);

    /// <summary>The owner's sort of the Size column.</summary>
    private ListSortDirection? _SizeSort;

    /// <summary>Whether the styled-rows variant shows.</summary>
    private bool _Styled;

    /// <summary>The top row's toggle while the growing list shows: adding rows on (pressed) or paused, its tooltip
    /// naming the state
    /// and what a click does; disabled with its reason while the order is reversed (the reversed view holds the rows
    /// still). No tool
    /// with the other lists. Sync: ToolStatesTests (data-tool=lists-adding, the two tooltips).</summary>
    private IReadOnlyList<Tool> _Tools => _ShowGrowing
        ? [new("lists-adding", _T.Current.AddingRows, Icons.Add, _AddingTip, _ToggleAddingAsync, state: _AddingState)]
        : [];

    /// <summary>The adding-rows tool's tooltip for the writer's state now.</summary>
    private string _AddingTip => _Feed.Paused
        ? _T.Current.AddingRowsPausedTip
        : _T.Current.AddingRowsOnTip;

    /// <summary>The adding-rows tool's state: pressed while rows are added; disabled while the order is
    /// reversed.</summary>
    /// <returns>The state.</returns>
    private ToolState _AddingState() => _Growing.Reversed
        ? new ToolState(false, _T.Current.AddingRowsReversed, !_Feed.Paused)
        : new ToolState(Pressed: !_Feed.Paused);

    /// <summary>Pauses or resumes the writer of the growing list (the singleton feed: every window's growing list
    /// follows).</summary>
    /// <returns>A completed task.</returns>
    private Task _ToggleAddingAsync()
    {
        if (_Feed.Paused)
        {
            _Feed.Resume();
        }
        else
        {
            _Feed.Pause();
        }

        return Task.CompletedTask;
    }

    /// <summary>The counts of the mixed list.</summary>
    private static readonly long[] _MixedCounts = [1_000, 1_000_000_000];

    /// <summary>Whether the growing list shows.</summary>
    private bool _ShowGrowing => string.Equals(_Kind, "growing", StringComparison.Ordinal);

    /// <summary>Whether the mixed list shows.</summary>
    private bool _ShowMixed => string.Equals(_Kind, "mixed", StringComparison.Ordinal);

    /// <summary>The selected rows of the shown list.</summary>
    private long _Selected;

    /// <summary>The UTF-8 bytes of the last paste, or null.</summary>
    private long? _PastedBytes;

    /// <inheritdoc/>
    public void Dispose()
    {
        _Stop.Cancel();
        _Growing.Dispose();
        _Stop.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        _Synthetic = new SyntheticRowSource(_Composition.Messages);
        _Growing = new ReversibleGrowingSource(_Feed, _Composition.Messages);
        _Mixed = new MixedRowSource(1_000, _Composition.Messages);
    }

    /// <summary>An invariant number with group separators.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    private static string _N(long value) => Invariant($"{value:N0}");

    /// <summary>The Size column.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The text.</returns>
    private static string _SizeText(SampleRow row) => row.Size.ToString(CultureInfo.InvariantCulture);

    /// <summary>The tooltip of a synthetic row, computed when the pointer rests on it (the list asks only
    /// then).</summary>
    /// <param name="row">The row.</param>
    /// <returns>The tooltip in the window language.</returns>
    private string _RowTip(SampleRow row) => _T.Current.RowTip(row.Number + 1, row.Size);

    /// <summary>An invariant number without separators (option values).</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    private static string _Raw(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Reads an option value.</summary>
    /// <param name="args">The change.</param>
    /// <returns>The value, or 0.</returns>
    private static long _Read(ChangeEventArgs args) =>
        long.TryParse(args.Value as string, NumberStyles.None, CultureInfo.InvariantCulture, out long value)
            ? value
            : 0;

    /// <summary>Switches between the synthetic and the growing list.</summary>
    /// <param name="args">The change.</param>
    private void _OnKind(ChangeEventArgs args)
    {
        _Kind = args.Value is string kind && kind is "growing" or "mixed"
            ? kind
            : "synthetic";
        _Selected = 0;
    }

    /// <summary>Sets the mixed count: a new source and a new height model.</summary>
    /// <param name="args">The change.</param>
    private void _OnMixedCount(ChangeEventArgs args)
    {
        _Mixed = new MixedRowSource(_Read(args), _Composition.Messages);
        _MixedHeights = new MeasuredRowHeights(24);
    }

    /// <summary>Turns the styled-rows variant on or off.</summary>
    /// <param name="args">The change.</param>
    private void _OnStyled(ChangeEventArgs args) => _Styled = args.Value is true;

    /// <summary>Applies a sort request: the source sorts by size (a replace), the Size column shows the
    /// direction.</summary>
    /// <param name="request">The request.</param>
    private void _OnSort(ListSortRequest request)
    {
        if (!string.Equals(request.ColumnId, "size", StringComparison.Ordinal))
        {
            return;
        }

        _SizeSort = request.Direction;
        _Synthetic.SetSort(request.Direction == ListSortDirection.Ascending
            ? SyntheticSort.SizeAscending
            : SyntheticSort.SizeDescending);
    }

    /// <summary>Sets the synthetic count.</summary>
    /// <param name="args">The change.</param>
    private void _OnCount(ChangeEventArgs args) => _Synthetic.SetCount(_Read(args));

    /// <summary>Turns the fault switch on or off.</summary>
    /// <param name="args">The change.</param>
    private void _OnFaulty(ChangeEventArgs args) => _Synthetic.SetFaulty(args.Value is true);

    /// <summary>Fills the growing list to the chosen rows on a pool thread (the window stays responsive).</summary>
    /// <param name="args">The change.</param>
    /// <returns>A task.</returns>
    private async Task _OnPrefillAsync(ChangeEventArgs args)
    {
        long rows = _Read(args);
        try
        {
            await Task.Run(() => _Feed.PrefillAsync(rows, _Stop.Token), _Stop.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (_Stop.IsCancellationRequested)
        {
            // The page went away.
        }
    }

    /// <summary>Sets the rate of the growing list.</summary>
    /// <param name="args">The change.</param>
    private void _OnRate(ChangeEventArgs args) => _Feed.SetRate(_Read(args));

    /// <summary>Reverses or restores the growing list.</summary>
    private void _OnReverse()
    {
        if (_Growing.Reversed)
        {
            _Growing.Restore();
        }
        else
        {
            _Growing.Reverse();
        }
    }

    /// <summary>Shows the selection count.</summary>
    /// <param name="selection">The selection.</param>
    private void _OnSelection(ListSelection selection) => _Selected = selection.Count;

    /// <summary>Shows the UTF-8 size of a paste.</summary>
    /// <param name="text">The pasted text.</param>
    private void _OnPasted(string text) => _PastedBytes = Encoding.UTF8.GetByteCount(text);

    /// <summary>The sample's row menu: a local action, a disabled entry with its reason, and a submenu.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The entries.</returns>
    private IReadOnlyList<ContextMenuEntry> _RowMenu(SampleRow row) =>
    [
        new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.ShowRowNumber), Local: () => _ShowRowNumber(row)),
        new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.Mark),
            DisabledReason: LocalText.Of<SampleTexts>(static t => t.MarkNeedsWritable)),
        new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.More), Children:
        [
            new ContextMenuEntry(LocalText.Of<SampleTexts>(static t => t.CopyRowNumber), Local: () =>
                _CopyRowNumberAsync(row)),
        ]),
    ];

    /// <summary>Shows the row's number as a toast.</summary>
    /// <param name="row">The row.</param>
    /// <returns>A completed task.</returns>
    private ValueTask _ShowRowNumber(SampleRow row)
    {
        _Toasts.Show(_T.Current.RowNumber(row.Number + 1), ToastKind.Info);
        return ValueTask.CompletedTask;
    }

    /// <summary>Copies the row's number through the base's one clipboard module.</summary>
    /// <param name="row">The row.</param>
    /// <returns>A task.</returns>
    private async ValueTask _CopyRowNumberAsync(SampleRow row)
    {
        await using IJSObjectReference clipboard = await _Js.InvokeAsync<IJSObjectReference>("import", "./_content/NetworkInspector.BaseApp/clipboard.js")
            .ConfigureAwait(true);
        bool copied = await clipboard.InvokeAsync<bool>("writeText", _Raw(row.Number + 1)).ConfigureAwait(true);
        _Toasts.Show(copied
            ? _T.Current.Copied
            : _T.Current.CopyRefused, copied
            ? ToastKind.Success
            : ToastKind.Warning);
    }
}
