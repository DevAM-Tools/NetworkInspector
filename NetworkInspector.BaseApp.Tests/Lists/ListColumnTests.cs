// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>The column set of a list: upsert by instance, ids unique, changes raised once.</summary>
public sealed class ListColumnSetTests
{
    [Test]
    public async Task DuplicateIdFromOtherInstanceThrowsNamingId()
    {
        ListColumnSet<long> set = new();
        set.Set(new(), _Facts("size"));

        await Assert.That(() => set.Set(new(), _Facts("size"))).Throws<InvalidOperationException>()
            .WithMessageContaining("size");
    }

    [Test]
    public async Task SecondSetOfSameColumnRaisesNothing()
    {
        ListColumnSet<long> set = new();
        ListColumn<long> column = new();
        int raised = 0;
        set.Changed += () => raised++;
        set.Set(column, _Facts("size"));
        set.Set(column, _Facts("size"));

        await Assert.That(raised).IsEqualTo(1);
        await Assert.That(set.Count).IsEqualTo(1);
    }

    [Test]
    public async Task SetWithChangedWidthRaisesOnce()
    {
        ListColumnSet<long> set = new();
        ListColumn<long> column = new();
        set.Set(column, _Facts("size"));
        int raised = 0;
        set.Changed += () => raised++;
        set.Set(column, _Facts("size") with { WidthRem = 12 });
        set.Set(column, _Facts("size") with { WidthRem = 12 });

        await Assert.That(raised).IsEqualTo(1);
        await Assert.That(set.FactsAt(0).WidthRem).IsEqualTo(12);
    }

    [Test]
    public async Task SetWithOnlyNewDelegatesRaisesNothing()
    {
        ListColumnSet<long> set = new();
        ListColumn<long> column = new();
        set.Set(column, _Facts("size"));
        int raised = 0;
        set.Changed += () => raised++;
        // A parent render sets the column again: new delegates, the same scalars.
        set.Set(column, _Facts("size"));

        await Assert.That(raised).IsEqualTo(0);
    }

    [Test]
    public async Task MinimumRemIsSumOfMinimums()
    {
        ListColumnSet<long> set = new();
        set.Set(new(), _Facts("no") with { MinWidthRem = 4 });
        set.Set(new(), _Facts("time") with { MinWidthRem = 10 });
        set.Set(new(), _Facts("info") with { MinWidthRem = 8 });

        await Assert.That(set.MinimumRem).IsEqualTo(22);
    }

    [Test]
    public async Task RemoveKeepsOrder()
    {
        ListColumnSet<long> set = new();
        ListColumn<long> middle = new();
        set.Set(new(), _Facts("a"));
        set.Set(middle, _Facts("b"));
        set.Set(new(), _Facts("c"));
        set.Remove(middle);
        set.Remove(middle);

        await Assert.That(set.Count).IsEqualTo(2);
        await Assert.That(set.FactsAt(0).Id).IsEqualTo("a");
        await Assert.That(set.FactsAt(1).Id).IsEqualTo("c");
    }

    /// <summary>The facts of a column of 6 rem with a minimum of 4.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The facts.</returns>
    internal static ListColumnFacts _Facts(string id) => new(id, id.ToUpperInvariant(), 6, 4, ListAlign.Start, false,
        null);
}

/// <summary>The generated container rule and the sort cycle.</summary>
public sealed class ColumnRuleTests
{
    [Test]
    public async Task RuleContainsOnlyNumbersAndListId()
    {
        ListColumnSet<long> plain = new();
        plain.Set(new(), ListColumnSetTests._Facts("a"));
        ListColumnSet<long> hostile = new();
        hostile.Set(new(), ListColumnSetTests._Facts("a") with { Title = "} body { display: none } <script>" });

        string rule = VirtualList<long>.ColumnRule("ni-list-7", plain.MinimumRem);
        string other = VirtualList<long>.ColumnRule("ni-list-7", hostile.MinimumRem);

        await Assert.That(other).IsEqualTo(rule);
        await Assert.That(rule).StartsWith("@container ni-list-7 (min-width: 5.50rem)");
        await Assert.That(rule).DoesNotContain("<");
        await Assert.That(rule.Count(static c => c == '{')).IsEqualTo(rule.Count(static c => c == '}'));
    }

    [Test]
    public async Task WithoutNumbersTheTableIsTheColumnsAlone()
    {
        string rule = VirtualList<long>.ColumnRule("ni-list-7", 4, 0);

        await Assert.That(rule).Contains("grid-template-columns: var(--ni-cols);");
        await Assert.That(rule).DoesNotContain("--list-number-width");
        await Assert.That(rule).IsEqualTo(VirtualList<long>.ColumnRule("ni-list-7", 4));
    }

    [Test]
    public async Task NumbersLeadTheTableAndRaiseTheThresholdByTheirWidth()
    {
        // 13 characters (9 999 999 999) of 0.6 rem each and the gap of 0.5 rem: 8.3 rem more than the 4 rem of columns
        // and the 1.5 rem track.
        string rule = VirtualList<long>.ColumnRule("ni-list-7", 4, 13);

        await Assert.That(rule).StartsWith("@container ni-list-7 (min-width: 13.80rem)");
        await Assert.That(rule).Contains("grid-template-columns: calc(var(--list-number-width) + var(--space-8)) var(--ni-cols);");
        await Assert.That(rule).Contains("#ni-list-7 .ni-list-row > .ni-list-number { text-align: end; }");
        await Assert.That(rule.Count(static c => c == '{')).IsEqualTo(rule.Count(static c => c == '}'));
    }
}

/// <summary>The row numbers of a list that shows them: the characters of the widest number and the text of
/// one.</summary>
public sealed class ListNumberTests
{
    [Test]
    [Arguments(long.MinValue, 1)]
    [Arguments(-1L, 1)]
    [Arguments(0L, 1)]
    [Arguments(1L, 1)]
    [Arguments(9L, 1)]
    [Arguments(10L, 2)]
    [Arguments(999L, 3)]
    [Arguments(1_000L, 5)]
    [Arguments(999_999L, 7)]
    [Arguments(1_000_000L, 9)]
    [Arguments(9_999_999_999L, 13)]
    [Arguments(long.MaxValue, 25)]
    public async Task TheWidestNumberCountsItsDigitsAndGroupSeparators(long count, int chars) =>
        await Assert.That(VirtualList<long>.NumberChars(count)).IsEqualTo(chars);

    [Test]
    [Arguments(0L)]
    [Arguments(999L)]
    [Arguments(9_999_999_998L)]
    [Arguments(long.MaxValue - 1)]
    public async Task ARowShowsItsOneBasedNumberInTheCountForm(long row)
    {
        string text = VirtualList<long>.NumberText(row);

        await Assert.That(text).IsEqualTo(DisplayFormat.Count(row + 1));
        await Assert.That(text.Length).IsEqualTo(VirtualList<long>.NumberChars(row + 1));
    }

    [Test]
    public async Task SortCyclesAscendingThenDescending()
    {
        await Assert.That(ListSortRequest.Next("size", null)).IsEqualTo(new ListSortRequest("size", ListSortDirection
            .Ascending));
        await Assert.That(ListSortRequest.Next("size", ListSortDirection.Ascending).Direction).IsEqualTo(ListSortDirection
            .Descending);
        await Assert.That(ListSortRequest.Next("size", ListSortDirection.Descending).Direction).IsEqualTo(ListSortDirection
            .Ascending);
    }
}

/// <summary>The text forms a list writes into attributes.</summary>
public sealed class ListAriaTests
{
    [Test]
    public async Task RowCountAboveInt32RendersMinusOne()
    {
        await Assert.That(ListAria.RowCount(10_000_000_000)).IsEqualTo("-1");
        await Assert.That(ListAria.RowCount(int.MaxValue)).IsEqualTo("2147483647");
        await Assert.That(ListAria.RowCount(1000)).IsEqualTo("1000");
    }

    [Test]
    public async Task RowIndexAboveInt32IsLeftOut()
    {
        await Assert.That(ListAria.RowIndex(int.MaxValue - 1L)).IsEqualTo("2147483647");
        await Assert.That(ListAria.RowIndex(int.MaxValue)).IsNull();
        await Assert.That(ListAria.RowIndex(0)).IsEqualTo("1");
    }

    [Test]
    public async Task WidthAndMinAreInvariantText()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            await Assert.That(ListAria.Px(1234.5)).IsEqualTo("1234.50px");
            await Assert.That(ListAria.Number(0.25)).IsEqualTo("0.25");
            await Assert.That(Invariant($"{1234.6:F0}")).IsEqualTo("1235");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}

/// <summary>The checks of measured heights and column resizes.</summary>
public sealed class ListMeasureInputTests
{
    [Test]
    public async Task TryReadHeightsRefusesNaNZeroNegativeAndHuge()
    {
        await Assert.That(ListInput.TryReadHeights([20, double.NaN], 10, out _)).IsFalse();
        await Assert.That(ListInput.TryReadHeights([0], 10, out _)).IsFalse();
        await Assert.That(ListInput.TryReadHeights([-5], 10, out _)).IsFalse();
        await Assert.That(ListInput.TryReadHeights([1e9], 10, out _)).IsFalse();
        await Assert.That(ListInput.TryReadHeights(null, 10, out _)).IsFalse();
        await Assert.That(ListInput.TryReadHeights([], 10, out _)).IsFalse();
        await Assert.That(_AcceptedLength([20, 40], 10)).IsEqualTo(2);
    }

    /// <summary>The length of an accepted report, or -1 (a span cannot cross an await).</summary>
    /// <param name="heights">The report.</param>
    /// <param name="window">The rendered rows.</param>
    /// <returns>The length.</returns>
    private static int _AcceptedLength(double[] heights, int window) => ListInput.TryReadHeights(heights, window,
        out ReadOnlySpan<double> accepted)
        ? accepted.Length
        : -1;

    [Test]
    public async Task TryReadHeightsRefusesLongerThanWindow() =>
        await Assert.That(ListInput.TryReadHeights([20, 20, 20], 2, out _)).IsFalse();

    [Test]
    public async Task TryReadHeightsRefusesAboveTenThousandWhileTheModelAcceptsMore()
    {
        MeasuredRowHeights model = new(24);
        model.Report(0, [50_000]);

        await Assert.That(ListInput.TryReadHeights([50_000], 10, out _)).IsFalse();
        await Assert.That(model.EstimatedHeight(0)).IsEqualTo(50_000);
    }

    [Test]
    public async Task TryReadColumnRefusesOutside()
    {
        await Assert.That(ListInput.TryReadColumn(-1, 4)).IsFalse();
        await Assert.That(ListInput.TryReadColumn(4, 4)).IsFalse();
        await Assert.That(ListInput.TryReadColumn(3, 4)).IsTrue();
    }

    [Test]
    public async Task TryReadWidthClamps()
    {
        await Assert.That(ListInput.TryReadWidth(1e12, out double wide)).IsTrue();
        await Assert.That(wide).IsEqualTo(ListInput.MaxViewport);
        await Assert.That(ListInput.TryReadWidth(-5, out double narrow)).IsTrue();
        await Assert.That(narrow).IsEqualTo(1);
        await Assert.That(ListInput.TryReadWidth(double.NaN, out _)).IsFalse();
    }
}

/// <summary>The controller's measure and resize calls.</summary>
public sealed class ListMeasureControllerTests
{
    [Test]
    public async Task MeasureKeepsAnchorRow()
    {
        (ListController<long> list, ComputedSource _) = _Measured(1000);
        _ = list.Scroll(2, 5000, 600, 0, 16);
        ListPosition before = list.Position;
        double[] heights = [.. Enumerable.Repeat(40.0, list.Window.Rows)];

        ListInputResult result = list.Measure(3, list.Window.First.ToString(CultureInfo.InvariantCulture), heights);

        await Assert.That(result).IsEqualTo(ListInputResult.Changed);
        await Assert.That(list.Position.Row).IsEqualTo(before.Row);
        await Assert.That(list.Acknowledged).IsEqualTo(3);
        await Assert.That(list.Measure(4, (list.Window.First - 1).ToString(CultureInfo.InvariantCulture), [40]))
            .IsEqualTo(ListInputResult.Changed);
        await Assert.That(list.Measure(5, list.Window.End.ToString(CultureInfo.InvariantCulture), [40])).IsEqualTo(
            ListInputResult.Changed);
    }

    [Test]
    public async Task MeasureStaleSequenceChangesNothing()
    {
        (ListController<long> list, ComputedSource _) = _Measured(1000);
        _ = list.Scroll(5, 0, 600, 0, 16);
        ListLayout before = list.Layout;

        await Assert.That(list.Measure(5, "0", [40])).IsEqualTo(ListInputResult.Ignored);
        await Assert.That(list.Layout.Max).IsEqualTo(before.Max);
    }

    [Test]
    public async Task ResizeColumnClampsToMinimumAndRoom()
    {
        ComputedSource source = new(1000);
        ListController<long> list = new(source, null, ListLimits.Reads(4), static () => { }, new RecordingLogger());
        list.Start();
        _ = list.Scroll(1, 0, 600, 32, 16);
        list.SetColumns([6, 14], [4, 10]);

        ListInputResult wider = list.ResizeColumn(2, 1, 304);
        double widened = list.ColumnWidthsRem[1];
        _ = list.ResizeColumn(3, 0, 10);
        double narrowed = list.ColumnWidthsRem[0];
        _ = list.ResizeColumn(4, 0, 1e12);
        double widest = list.ColumnWidthsRem[0];

        await Assert.That(wider).IsEqualTo(ListInputResult.Changed);
        await Assert.That(widened).IsEqualTo(19);
        await Assert.That(narrowed).IsEqualTo(4);
        await Assert.That(widest).IsEqualTo(ListInput.MaxViewport / 16);
        await Assert.That(list.ResizeColumn(5, 2, 100)).IsEqualTo(ListInputResult.Changed);
        await Assert.That(list.ColumnWidthsRem.Length).IsEqualTo(2);
        await Assert.That(list.ResizeColumn(5, 0, 100)).IsEqualTo(ListInputResult.Ignored);
    }

    /// <summary>A started list in measured mode (estimate 20 px) over a computed source.</summary>
    /// <param name="count">The rows.</param>
    /// <returns>The list and its source.</returns>
    private static (ListController<long> List, ComputedSource Source) _Measured(long count)
    {
        ComputedSource source = new(count);
        ListController<long> list = new(source, new MeasuredRowHeights(20), ListLimits.Reads(4), static () => { },
            new RecordingLogger());
        list.Start();
        _ = list.Scroll(1, 0, 600, 0, 16);
        return (list, source);
    }
}
