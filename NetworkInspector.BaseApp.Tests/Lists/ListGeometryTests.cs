// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>The browser trust boundary of the list: every value is checked, clamped, or refused.</summary>
public sealed class ListInputTests
{
    [Test]
    public async Task TryReadViewportRefusesNaN()
    {
        await Assert.That(ListInput.TryReadViewport(double.NaN, out _)).IsFalse();
        await Assert.That(ListInput.TryReadViewport(double.PositiveInfinity, out _)).IsFalse();
    }

    [Test]
    public async Task TryReadViewportClampsAboveMax()
    {
        await Assert.That(ListInput.TryReadViewport(1e9, out double viewport)).IsTrue();
        await Assert.That(viewport).IsEqualTo(ListInput.MaxViewport);
        await Assert.That(ListInput.TryReadViewport(-5, out double negative)).IsTrue();
        await Assert.That(negative).IsEqualTo(0);
    }

    [Test]
    public async Task TryReadRowHeightRefusesZeroAndAboveMax()
    {
        await Assert.That(ListInput.TryReadRowHeight(0, out _)).IsFalse();
        await Assert.That(ListInput.TryReadRowHeight(10_001, out _)).IsFalse();
        await Assert.That(ListInput.TryReadRowHeight(double.NaN, out _)).IsFalse();
        await Assert.That(ListInput.TryReadRowHeight(32, out double row)).IsTrue();
        await Assert.That(row).IsEqualTo(32);
        await Assert.That(ListInput.TryReadRem(3.9, out _)).IsFalse();
        await Assert.That(ListInput.TryReadRem(16, out _)).IsTrue();
    }

    [Test]
    public async Task TryReadStepClampsToMaxStep()
    {
        await Assert.That(ListInput.TryReadStep(-1e308, out double down)).IsTrue();
        await Assert.That(down).IsEqualTo(-ListInput.MaxStep);
        await Assert.That(ListInput.TryReadStep(double.NaN, out _)).IsFalse();
    }

    [Test]
    public async Task TryReadShareClampsAndRefusesInfinity()
    {
        await Assert.That(ListInput.TryReadShare(1.5, out double share)).IsTrue();
        await Assert.That(share).IsEqualTo(1);
        await Assert.That(ListInput.TryReadShare(double.NegativeInfinity, out _)).IsFalse();
        await Assert.That(ListInput.TryReadCoordinate(double.NaN, out _)).IsFalse();
        await Assert.That(ListInput.TryReadCoordinate(1e9, out double x)).IsTrue();
        await Assert.That(x).IsEqualTo(ListInput.MaxCoordinate);
    }

    [Test]
    [Arguments("-1")]
    [Arguments("+1")]
    [Arguments(" 1")]
    [Arguments("1 ")]
    [Arguments("12345678901234567890")]
    [Arguments("")]
    [Arguments(null)]
    [Arguments("1e3")]
    [Arguments("９")]
    public async Task TryReadRowRefusesSignsSpacesAndTwentyDigits(string? text)
    {
        await Assert.That(ListInput.TryReadRow(text, long.MaxValue, out long row)).IsFalse();
        await Assert.That(row).IsEqualTo(-1);
    }

    [Test]
    public async Task TryReadRowRefusesRowAtCount()
    {
        await Assert.That(ListInput.TryReadRow("1000", 1000, out _)).IsFalse();
        await Assert.That(ListInput.TryReadRow("999", 1000, out long row)).IsTrue();
        await Assert.That(row).IsEqualTo(999);
        await Assert.That(ListInput.TryReadRow("9223372036854775807", long.MaxValue, out _)).IsFalse();
        await Assert.That(ListInput.TryReadRow("9999999999999999999", long.MaxValue, out _)).IsFalse();
    }

    [Test]
    [Arguments("9,999,999,999", 9_999_999_998L)]
    [Arguments(" 9.999.999.999 ", 9_999_999_998L)]
    [Arguments("9_999'999 999", 9_999_999_998L)]
    [Arguments("1", 0L)]
    public async Task TryReadRowNumberAcceptsGroupSeparators(string text, long expected)
    {
        await Assert.That(ListInput.TryReadRowNumber(text, 10_000_000_000, out long row)).IsTrue();
        await Assert.That(row).IsEqualTo(expected);
    }

    [Test]
    [Arguments("0")]
    [Arguments("10,000,000,001")]
    [Arguments(",5")]
    [Arguments("5,")]
    [Arguments("5,,5")]
    [Arguments("abc")]
    [Arguments("")]
    [Arguments("123456789012345678901234567890123")]
    public async Task TryReadRowNumberRefusesZeroAndAboveCount(string text) =>
        await Assert.That(ListInput.TryReadRowNumber(text, 10_000_000_000, out _)).IsFalse();

    [Test]
    public async Task TryReadRowNumberAcceptsMaxLongCount()
    {
        await Assert.That(ListInput.TryReadRowNumber("9223372036854775807", long.MaxValue, out long row)).IsTrue();
        await Assert.That(row).IsEqualTo(long.MaxValue - 1);
    }

    [Test]
    public async Task TryReadKeyRefusesUnknownAndLowercase()
    {
        await Assert.That(ListInput.TryReadKey("End", out ListKey key)).IsTrue();
        await Assert.That(key).IsEqualTo(ListKey.End);
        await Assert.That(ListInput.TryReadKey("end", out _)).IsFalse();
        await Assert.That(ListInput.TryReadKey("5", out _)).IsFalse();
        await Assert.That(ListInput.TryReadKey("Up, Down", out _)).IsFalse();
        await Assert.That(ListInput.TryReadKey(null, out _)).IsFalse();
    }

    [Test]
    public async Task ReadRepeatClampsToOneAndThousand()
    {
        await Assert.That(ListInput.ReadRepeat(0)).IsEqualTo(1);
        await Assert.That(ListInput.ReadRepeat(int.MinValue)).IsEqualTo(1);
        await Assert.That(ListInput.ReadRepeat(int.MaxValue)).IsEqualTo(1_000);
    }

    [Test]
    public async Task ReadModifiersMasksUnknownBits()
    {
        await Assert.That(ListInput.ReadModifiers(-1)).IsEqualTo(ListModifiers.Shift | ListModifiers.Toggle
            | ListModifiers.Alt);
        await Assert.That(ListInput.ReadModifiers(8)).IsEqualTo(ListModifiers.None);
    }
}

/// <summary>The geometry of one list size: clamps, moves, windows, the scroll bar, and the keyboard row.</summary>
public sealed class ListLayoutTests
{
    /// <summary>Fixed rows of 20 px.</summary>
    private static readonly FixedRowHeights _Twenty = new(20);

    [Test]
    public async Task MaxWithViewportZeroIsLastRow()
    {
        await Assert.That(new ListLayout(1000, 0, _Twenty).Max).IsEqualTo(new ListPosition(999, 0));
        await Assert.That(new ListLayout(5, 0, _Twenty).Max).IsEqualTo(new ListPosition(4, 0));
    }

    [Test]
    public async Task MaxWhenAllRowsFitIsStart() =>
        await Assert.That(new ListLayout(5, 100, _Twenty).Max).IsEqualTo(ListLayout.Start);

    [Test]
    public async Task MaxOfEmptyListIsStart() =>
        await Assert.That(new ListLayout(0, 100, _Twenty).Max).IsEqualTo(ListLayout.Start);

    [Test]
    public async Task MoveDownSaturatesAtMax()
    {
        ListLayout layout = new(1000, 100, _Twenty);
        await Assert.That(layout.Move(ListLayout.Start, 1e7)).IsEqualTo(layout.Max);
        await Assert.That(layout.Max).IsEqualTo(new ListPosition(995, 0));
    }

    [Test]
    public async Task MoveUpSaturatesAtStart()
    {
        ListLayout layout = new(1000, 100, _Twenty);
        await Assert.That(layout.Move(new ListPosition(10, 5), -1e7)).IsEqualTo(ListLayout.Start);
        await Assert.That(layout.Move(new ListPosition(10, 5), -25)).IsEqualTo(new ListPosition(9, 0));
    }

    [Test]
    public async Task MoveFarJumpsByEstimateForTenToTheTen()
    {
        ListLayout layout = new(10_000_000_000, 600, _Twenty);
        ListPosition moved = layout.Move(ListLayout.Start, 1e7);
        await Assert.That(moved).IsEqualTo(new ListPosition(500_000, 0));
    }

    [Test]
    public async Task MoveNearLongMaxValueDoesNotOverflow()
    {
        ListLayout layout = new(long.MaxValue, 600, _Twenty);
        ListPosition near = layout.Move(layout.Max, -1e6);
        await Assert.That(layout.Move(near, 1e7)).IsEqualTo(layout.Max);
        await Assert.That(layout.Max.Row).IsEqualTo(long.MaxValue - 30);
    }

    [Test]
    public async Task WindowBeforeFirstReportRendersTopRow()
    {
        ListWindow window = new ListLayout(1000, 0, _Twenty).Window(ListLayout.Start, 0);
        await Assert.That(window.First).IsEqualTo(0);
        await Assert.That(window.VisibleRows).IsEqualTo(1);
        await Assert.That(window.Rows).IsEqualTo(1 + ListLayout.Rest);
    }

    [Test]
    public async Task WindowCapsAtMaxWindowRows()
    {
        ListWindow window = new ListLayout(1_000_000, ListInput.MaxViewport, new FixedRowHeights(1)).Window(
            new ListPosition(500, 0), 1);
        await Assert.That(window.Rows).IsEqualTo(ListLayout.MaxWindowRows);
    }

    [Test]
    public async Task WindowUsesLeadInMoveDirection()
    {
        ListLayout layout = new(1000, 100, _Twenty);
        ListWindow down = layout.Window(new ListPosition(100, 0), 1);
        ListWindow up = layout.Window(new ListPosition(100, 0), -1);
        await Assert.That(down.First).IsEqualTo(100 - ListLayout.Trail);
        await Assert.That(down.End).IsEqualTo(100 + 5 + ListLayout.Lead);
        await Assert.That(up.First).IsEqualTo(100 - ListLayout.Lead);
        await Assert.That(up.End).IsEqualTo(100 + 5 + ListLayout.Trail);
    }

    [Test]
    public async Task AtShareOneIsMax()
    {
        ListLayout layout = new(10_000_000_000, 600, _Twenty);
        await Assert.That(layout.AtShare(1)).IsEqualTo(layout.Max);
        await Assert.That(layout.AtShare(0)).IsEqualTo(ListLayout.Start);
    }

    [Test]
    public async Task ShareOfMaxIsOne()
    {
        ListLayout layout = new(10_000_000_000, 600, _Twenty);
        await Assert.That(layout.ShareOf(layout.Max)).IsEqualTo(1);
        await Assert.That(layout.ShareOf(ListLayout.Start)).IsEqualTo(0);
        await Assert.That(new ListLayout(0, 600, _Twenty).ThumbShare()).IsEqualTo(0);
    }

    [Test]
    public async Task RevealAboveMovesRowToTop()
    {
        ListLayout layout = new(1000, 100, _Twenty);
        await Assert.That(layout.Reveal(new ListPosition(50, 3), 40)).IsEqualTo(new ListPosition(40, 0));
    }

    [Test]
    public async Task RevealBelowPutsRowBottomOnViewBottom()
    {
        ListLayout layout = new(1000, 100, _Twenty);
        await Assert.That(layout.Reveal(new ListPosition(50, 0), 60)).IsEqualTo(new ListPosition(56, 0));
        await Assert.That(layout.Reveal(new ListPosition(50, 0), 999)).IsEqualTo(layout.Max);
        await Assert.That(new ListLayout(10, 100, new AlternatingHeights()).Reveal(ListLayout.Start, 5)).IsEqualTo(
            new ListPosition(3, 0));
    }

    [Test]
    public async Task RevealVisibleRowKeepsPosition()
    {
        ListLayout layout = new(1000, 100, _Twenty);
        await Assert.That(layout.Reveal(new ListPosition(50, 0), 52)).IsEqualTo(new ListPosition(50, 0));
    }

    [Test]
    public async Task StepWithoutActiveSelectsTopRow()
    {
        ListLayout layout = new(1000, 100, _Twenty);
        await Assert.That(layout.Step(null, new ListPosition(70, 4), ListKey.Down, 1)).IsEqualTo(70);
        await Assert.That(new ListLayout(0, 100, _Twenty).Step(null, ListLayout.Start, ListKey.Down, 1)).IsNull();
    }

    [Test]
    public async Task StepPageDownMovesRowsThatFit()
    {
        ListLayout layout = new(1000, 100, _Twenty);
        await Assert.That(layout.Step(10, new ListPosition(10, 0), ListKey.PageDown, 1)).IsEqualTo(15);
        await Assert.That(layout.Step(10, new ListPosition(10, 0), ListKey.PageUp, 1_000)).IsEqualTo(0);
        await Assert.That(layout.Step(990, new ListPosition(990, 0), ListKey.Down, 1_000)).IsEqualTo(999);
    }

    [Test]
    public async Task StepEndAndHome()
    {
        ListLayout layout = new(10_000_000_000, 100, _Twenty);
        await Assert.That(layout.Step(5, ListLayout.Start, ListKey.End, 1)).IsEqualTo(9_999_999_999);
        await Assert.That(layout.Step(5, ListLayout.Start, ListKey.Home, 1)).IsEqualTo(0);
        await Assert.That(layout.Step(5, ListLayout.Start, ListKey.Space, 1)).IsEqualTo(5);
    }

    [Test]
    public async Task ConstructorThrowsForNegativeCount() =>
        await Assert.That(() => new ListLayout(-1, 0, _Twenty)).Throws<ArgumentOutOfRangeException>();
}

/// <summary>64-bit range selection: sorted, disjoint, merged ranges.</summary>
public sealed class ListSelectionTests
{
    [Test]
    public async Task OnlyHasCountOne()
    {
        ListSelection only = ListSelection.Only(7);
        await Assert.That(only.Count).IsEqualTo(1);
        await Assert.That(only.Active).IsEqualTo(7);
        await Assert.That(only.Anchor).IsEqualTo(7);
    }

    [Test]
    public async Task SpanBackwardsIsSorted()
    {
        ListSelection span = ListSelection.Span(9, 5);
        await Assert.That(span.Ranges[0]).IsEqualTo(new ListRowRange(5, 9));
        await Assert.That(span.Anchor).IsEqualTo(9);
        await Assert.That(span.Active).IsEqualTo(5);
    }

    [Test]
    public async Task ToggleSplitsRange()
    {
        ListSelection split = ListSelection.Span(5, 9).Toggle(7);
        await Assert.That(split.Ranges).IsEquivalentTo([new ListRowRange(5, 6), new ListRowRange(8, 9)]);
        await Assert.That(split.Count).IsEqualTo(4);
    }

    [Test]
    public async Task ToggleMergesNeighbors()
    {
        ListSelection merged = ListSelection.Span(5, 6).Toggle(8).Toggle(7);
        await Assert.That(merged.Ranges).IsEquivalentTo([new ListRowRange(5, 8)]);
        await Assert.That(ListSelection.Only(20).Toggle(5).Ranges).IsEquivalentTo([new ListRowRange(5, 5),
            new ListRowRange(20, 20)]);
    }

    [Test]
    public async Task AllOfTenToTheTenIsOneRange()
    {
        ListSelection all = ListSelection.All(10_000_000_000, 42);
        await Assert.That(all.Ranges.Count).IsEqualTo(1);
        await Assert.That(all.Count).IsEqualTo(10_000_000_000);
        await Assert.That(all.Active).IsEqualTo(42);
    }

    [Test]
    public async Task AllOfEmptyIsNone() =>
        await Assert.That(ListSelection.All(0, null)).IsSameReferenceAs(ListSelection.None);

    [Test]
    public async Task WithinCutsRangesAtCount()
    {
        ListSelection cut = ListSelection.Span(5, 9).Toggle(20).Within(8);
        await Assert.That(cut.Ranges).IsEquivalentTo([new ListRowRange(5, 7)]);
        await Assert.That(cut.Active).IsNull();
        ListSelection kept = ListSelection.Span(5, 9);
        await Assert.That(kept.Within(100)).IsSameReferenceAs(kept);
    }

    [Test]
    public async Task OfRowsSortsMergesNeighborsAndCountsARepeatOnce()
    {
        List<long> rows = [23, 9, 8, 12, 10, 11, 9];

        ListSelection selection = ListSelection.OfRows(rows, 23);

        await Assert.That(selection.Ranges).IsEquivalentTo([new ListRowRange(8, 12), new ListRowRange(23, 23)],
            CollectionOrdering.Matching);
        await Assert.That(selection.Count).IsEqualTo(6);
        await Assert.That(selection.Active).IsEqualTo(23);
        await Assert.That(selection.Anchor).IsEqualTo(23);
    }

    [Test]
    public async Task OfRowsOfOneRowAndOfNoRowWithAndWithoutKeyboardRow()
    {
        ListSelection one = ListSelection.OfRows([7], null);
        ListSelection keyboardOnly = ListSelection.OfRows([], 4);
        ListSelection none = ListSelection.OfRows([], null);

        await Assert.That(one.Ranges).IsEquivalentTo([new ListRowRange(7, 7)]);
        await Assert.That(one.Active).IsNull();
        await Assert.That(keyboardOnly.Count).IsEqualTo(0);
        await Assert.That(keyboardOnly.Active).IsEqualTo(4);
        await Assert.That(none).IsSameReferenceAs(ListSelection.None);
        await Assert.That(() => ListSelection.OfRows(null!, null))
            .Throws<ArgumentNullException>(); // null on purpose: the guard.
    }

    [Test]
    public async Task WithSpanJoinsOverlappedAndTouchedRangesAndAddsBeforeAfterAndToNone()
    {
        ListSelection three = ListSelection.Only(2).Toggle(5).Toggle(9).Toggle(20);

        ListSelection over = three.WithSpan(8, 4);
        ListSelection after = three.WithSpan(30, 31);
        ListSelection before = ListSelection.Only(10).WithSpan(0, 1);
        ListSelection fromNone = ListSelection.None.WithSpan(3, 3);

        await Assert.That(over.Ranges).IsEquivalentTo([new ListRowRange(2, 2), new ListRowRange(4, 9), new ListRowRange(
            20, 20)],
            CollectionOrdering.Matching);
        await Assert.That(over.Active).IsEqualTo(4);
        await Assert.That(over.Anchor).IsEqualTo(8);
        await Assert.That(after.Ranges).IsEquivalentTo([new ListRowRange(2, 2), new ListRowRange(5, 5),
            new ListRowRange(9, 9),
            new ListRowRange(20, 20), new ListRowRange(30, 31)], CollectionOrdering.Matching);
        await Assert.That(before.Ranges).IsEquivalentTo([new ListRowRange(0, 1), new ListRowRange(10, 10)],
            CollectionOrdering.Matching);
        await Assert.That(fromNone.Ranges).IsEquivalentTo([new ListRowRange(3, 3)]);
    }

    [Test]
    public async Task ContainsAtRangeEdges()
    {
        ListSelection selection = ListSelection.Span(5, 9).Toggle(20);
        await Assert.That(selection.Contains(4)).IsFalse();
        await Assert.That(selection.Contains(5)).IsTrue();
        await Assert.That(selection.Contains(9)).IsTrue();
        await Assert.That(selection.Contains(10)).IsFalse();
        await Assert.That(selection.Contains(20)).IsTrue();
        await Assert.That(ListSelection.None.Contains(0)).IsFalse();
    }
}
