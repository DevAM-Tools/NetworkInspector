// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>The list state: checked input, follow and keep on growth, the reference item on replace, selection,
/// go-to.</summary>
public sealed class ListControllerTests
{
    /// <summary>Rows of 20 px in a view of 600 px: 30 rows visible.</summary>
    private const double _View = 600;

    [Test, Property("Card", "TEST-LIST-REPORT-TRUST")]
    public async Task ForgedReportsAreClampedOrRefusedAndReadNothingBeyondTheCount()
    {
        (ListController<long> list, ComputedSource source, RecordingLogger _) = _Create(1000);

        ListInputResult negativeRow = list.Pick(2, "-1", 0);
        ListInputResult hugeRow = list.Pick(3, "9223372036854775807", 0);
        ListInputResult nanOffset = list.Scroll(4, double.NaN, _View, 20, 16);
        ListInputResult farUp = list.Scroll(5, -1e308, _View, 20, 16);
        ListPosition afterFarUp = list.Position;
        ListInputResult tinyRows = list.Scroll(6, 1e308, 100_000, 1, 16);
        ListWindow window = list.Window;
        ListPosition beforeStale = list.Position;
        ListInputResult stale = list.Scroll(3, 500, _View, 20, 16);

        await Assert.That(negativeRow).IsEqualTo(ListInputResult.Changed);
        await Assert.That(hugeRow).IsEqualTo(ListInputResult.Changed);
        await Assert.That(nanOffset).IsEqualTo(ListInputResult.Changed);
        await Assert.That(farUp).IsEqualTo(ListInputResult.Changed);
        await Assert.That(afterFarUp).IsEqualTo(ListLayout.Start);
        await Assert.That(tinyRows).IsEqualTo(ListInputResult.Changed);
        await Assert.That(list.Position.Row).IsBetween(0, 999);
        await Assert.That(window.Rows).IsLessThanOrEqualTo(ListLayout.MaxWindowRows);
        await Assert.That(window.End).IsLessThanOrEqualTo(1000);
        await Assert.That(stale).IsEqualTo(ListInputResult.Ignored);
        await Assert.That(list.Position).IsEqualTo(beforeStale);
        await Assert.That(list.Acknowledged).IsEqualTo(6);
        await Assert.That(list.Selection).IsSameReferenceAs(ListSelection.None);
        await Assert.That(source.Reads.TrueForAll(static read => read.First >= 0 && read.First + read.Length <= 1000))
            .IsTrue();
    }

    [Test]
    public async Task StaleSequenceChangesNothing()
    {
        (ListController<long> list, _, _) = _Create(1000);
        _ = list.Scroll(5, 100, _View, 20, 16);
        ListPosition before = list.Position;

        await Assert.That(list.Press(5, "End", 1, 0)).IsEqualTo(ListInputResult.Ignored);
        await Assert.That(list.Pick(4, "3", 0)).IsEqualTo(ListInputResult.Ignored);
        await Assert.That(list.Position).IsEqualTo(before);
        await Assert.That(list.Acknowledged).IsEqualTo(5);
    }

    [Test]
    public async Task RefusedCallIsAcknowledgedAndLoggedOnce()
    {
        (ListController<long> list, _, RecordingLogger logger) = _Create(1000);

        _ = list.Press(2, "Nope", 1, 0);
        _ = list.Jump(3, double.NaN, _View, 20, 16);

        await Assert.That(list.Acknowledged).IsEqualTo(3);
        await Assert.That(logger.Entries.Count(static entry => entry.Id == 2101)).IsEqualTo(1);
        await Assert.That(logger.Entries.Single().Text).DoesNotContain("NaN");
    }

    [Test]
    public async Task ScrollFollowsEndWhenAtEnd()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _ = list.Press(2, "End", 1, 0);
        source.CountNow = 2000;
        list.ApplyChange(new RowSourceChange(2000, 0, false), _Find(source));

        await Assert.That(list.Position).IsEqualTo(list.Layout.Max);
        await Assert.That(list.Position.Row).IsEqualTo(1970);
    }

    [Test]
    public async Task ScrollUpStopsFollowing()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _ = list.Press(2, "End", 1, 0);
        _ = list.Scroll(3, -50, _View, 20, 16);
        ListPosition up = list.Position;
        source.CountNow = 2000;
        list.ApplyChange(new RowSourceChange(2000, 0, false), _Find(source));

        await Assert.That(list.Position).IsEqualTo(up);
        await Assert.That(list.Press(4, "End", 1, 0)).IsEqualTo(ListInputResult.Changed);
        await Assert.That(list.Position).IsEqualTo(list.Layout.Max);
    }

    [Test]
    public async Task GrowthAwayFromEndKeepsPosition()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _ = list.Scroll(2, 2000, _View, 20, 16);
        ListPosition before = list.Position;
        source.CountNow = 5000;
        list.ApplyChange(new RowSourceChange(5000, 0, false), _Find(source));

        await Assert.That(list.Position).IsEqualTo(before);
        await Assert.That(list.Count).IsEqualTo(5000);
    }

    [Test]
    public async Task ReplaceKeepsSelectedItemAtSameDistance()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _ = list.Pick(2, "10", 0);
        double before = list.Layout.DistanceOf(list.Position, 10);
        _Replace(list, source, -100);

        await Assert.That(list.Selection.Active).IsEqualTo(110);
        await Assert.That(list.Selection.Count).IsEqualTo(1);
        await Assert.That(list.Layout.DistanceOf(list.Position, 110)).IsEqualTo(before);
    }

    [Test]
    public async Task SecondReplaceBeforeTheRowIsReadKeepsSelection()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _ = list.Pick(2, "10", 0);
        _Replace(list, source, -100);
        _Replace(list, source, -200);

        await Assert.That(list.Selection.Active).IsEqualTo(210);
        await Assert.That(list.Selection.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ReplaceWithoutCachedItemClearsSelection()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _ = list.Pick(2, "10", 0);
        source.CanFind = false;
        _Replace(list, source, -100);

        await Assert.That(list.Selection).IsSameReferenceAs(ListSelection.None);
    }

    [Test, Property("Card", "TEST-LIST-SELECT-KEPT")]
    public async Task ReplaceThatAddsRowsAtTheTopKeepsEverySelectedItemAndTheActiveOne()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        source.CountNow = 1003;

        _Replace(list, source, -3);

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(8, 12), new ListRowRange(23, 23)]);
        await Assert.That(list.Selection.Active).IsEqualTo(23);
        await Assert.That(list.SelectionLeft).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-LIST-SELECT-KEPT")]
    public async Task ReplaceThatDropsASelectedItemLeavesItOutAndCountsIt()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        Func<long, long?> find = _Find(source);

        _Replace(list, source, 0, item => item == 6 ? null : find(item));

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(5, 5), new ListRowRange(7, 9),
            new ListRowRange(20, 20)]);
        await Assert.That(list.Selection.Active).IsEqualTo(20);
        await Assert.That(list.SelectionLeft).IsEqualTo(1);
    }

    [Test, Property("Card", "TEST-LIST-SELECT-KEPT")]
    public async Task SelectionOfAllRowsIsAllRowsOfTheNewCount()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _ = list.Press(2, "SelectAll", 1, 0);
        source.CountNow = 1003;

        _Replace(list, source, -3);

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(0, 1002)]);
        await Assert.That(list.Selection.Count).IsEqualTo(1003);
        await Assert.That(list.SelectionLeft).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-LIST-SELECT-KEPT")]
    public async Task ShiftRangeBeyondTheReadRowsKeepsTheReadRowsAndCountsTheRest()
    {
        // A 4,000 px view shows 200 rows of 20 px; reads of rows from 200 on fail, so exactly rows 0 to 199 are read.
        ComputedSource source = new(1_000_000) { Failing = (200, long.MaxValue) };
        ListController<long> list = new(source, null, ListLimits.Reads(4), static () => { }, new RecordingLogger());
        list.Start();
        _ = list.Scroll(1, 0, 4000, 20, 16);
        _ = list.Pick(2, "0", 0);
        _ = list.Pick(3, "50000", (int)ListModifiers.Shift);
        RowSlot lastRead = list.Cache.State(199);
        RowSlot firstUnread = list.Cache.State(200);

        _Replace(list, source, 0);

        await Assert.That(lastRead).IsEqualTo(RowSlot.Ready);
        await Assert.That(firstUnread).IsNotEqualTo(RowSlot.Ready);
        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(0, 199)]);
        await Assert.That(list.SelectionLeft).IsEqualTo(49_801);
    }

    [Test]
    public async Task TwoReplacesBeforeTheRowsAreReadAgainKeepEverySelectedItem()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);

        // Every read after the selection fails, so no row is read again between the two replaces.
        source.Failing = (0, long.MaxValue);
        source.CountNow = 1003;
        _Replace(list, source, -3);
        RowSlot betweenReplaces = list.Cache.State(8);
        source.CountNow = 1006;
        _Replace(list, source, -6);

        await Assert.That(betweenReplaces).IsNotEqualTo(RowSlot.Ready);
        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(11, 15), new ListRowRange(26, 26)]);
        await Assert.That(list.Selection.Active).IsEqualTo(26);
        await Assert.That(list.SelectionLeft).IsEqualTo(0);
    }

    [Test]
    public async Task ACtrlToggleKeepsTheRememberedItemsOfTheRowsThatStaySelected()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        source.Failing = (0, long.MaxValue);
        source.CountNow = 1003;
        _Replace(list, source, -3);
        _ = list.Pick(5, "10", (int)ListModifiers.Toggle);
        source.CountNow = 1006;

        _Replace(list, source, -6);

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(11, 12), new ListRowRange(14, 15),
            new ListRowRange(26, 26)]);
        await Assert.That(list.SelectionLeft).IsEqualTo(0);
    }

    [Test]
    public async Task ACtrlArrowMoveKeepsTheRememberedItemsOfTheSelectedRows()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        source.Failing = (0, long.MaxValue);
        source.CountNow = 1003;
        _Replace(list, source, -3);
        _ = list.Press(5, "Down", 1, (int)ListModifiers.Toggle);
        source.CountNow = 1006;

        _Replace(list, source, -6);

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(11, 15), new ListRowRange(26, 26)]);
        await Assert.That(list.SelectionLeft).IsEqualTo(0);
    }

    [Test]
    public async Task APlainClickForgetsTheRememberedItems()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        source.Failing = (0, long.MaxValue);
        source.CountNow = 1003;
        _Replace(list, source, -3);
        _ = list.Pick(5, "9", 0);
        source.CountNow = 1006;

        _Replace(list, source, -6);

        await Assert.That(list.Selection).IsSameReferenceAs(ListSelection.None);
        await Assert.That(list.SelectionLeft).IsEqualTo(1);
    }

    [Test]
    public async Task AFindThatThrowsMidwayLeavesNothingRemembered()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        source.Failing = (0, long.MaxValue);
        Func<long, long?> find = _Find(source);
        Action throwing = () => _Replace(list, source, 0, item => item == 7
            ? throw new InvalidOperationException("owner bug")
            : find(item));
        await Assert.That(throwing).Throws<InvalidOperationException>();

        _Replace(list, source, 0);

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(20, 20)]);
    }

    [Test]
    public async Task ARowReadAgainWinsOverItsRememberedItem()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        source.Failing = (0, long.MaxValue);
        source.CountNow = 1003;
        _Replace(list, source, -3);

        // The rows are read again with other items (a source that changed its values in place): the read item is what
        // is found.
        source.Failing = null;
        source.ValueOffset = 97;
        list.Retry(8);
        bool readAgain = list.Cache.State(8) == RowSlot.Ready;
        source.GenerationNow++;
        list.ApplyChange(new RowSourceChange(source.CountNow, source.GenerationNow, true), static item => item == 105
            ? 500
            : null);

        await Assert.That(readAgain).IsTrue();
        await Assert.That(list.Selection.Contains(500)).IsTrue();
        await Assert.That(list.Selection.Contains(8)).IsFalse();
    }

    [Test]
    public async Task ReplaceThatLosesTheKeyboardItemKeepsTheOtherSelectedRowsWithoutAKeyboardRow()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        Func<long, long?> find = _Find(source);

        _Replace(list, source, 0, item => item == 20 ? null : find(item));

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(5, 9)]);
        await Assert.That(list.Selection.Active).IsNull();
        await Assert.That(list.SelectionLeft).IsEqualTo(1);
    }

    [Test]
    public async Task AnItemFoundOutsideTheNewCountLeavesTheSelection()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        Func<long, long?> find = _Find(source);

        _Replace(list, source, 0, item => item == 7 ? 1000 : find(item));

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(5, 6), new ListRowRange(8, 9),
            new ListRowRange(20, 20)]);
        await Assert.That(list.SelectionLeft).IsEqualTo(1);
    }

    [Test]
    public async Task ADeselectedKeyboardRowStaysDeselectedAcrossAReplace()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        _ = list.Pick(5, "20", (int)ListModifiers.Toggle);

        _Replace(list, source, -3);

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(8, 12)]);
        await Assert.That(list.Selection.Active).IsEqualTo(23);
        await Assert.That(list.SelectionLeft).IsEqualTo(0);
    }

    [Test]
    public async Task TheNoteAddsUpOverReplacesStaysOnALosslessOneAndEndsWithTheNextChoice()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        Func<long, long?> find = _Find(source);
        _Replace(list, source, 0, item => item == 6 ? null : find(item));
        long afterFirst = list.SelectionLeft;
        _Replace(list, source, 0);
        long afterLossless = list.SelectionLeft;
        _Replace(list, source, 0, item => item == 8 ? null : find(item));
        long afterSecondLoss = list.SelectionLeft;

        _ = list.Pick(6, "30", 0);

        await Assert.That(afterFirst).IsEqualTo(1);
        await Assert.That(afterLossless).IsEqualTo(1);
        await Assert.That(afterSecondLoss).IsEqualTo(2);
        await Assert.That(list.SelectionLeft).IsEqualTo(0);
    }

    [Test]
    [Arguments("SelectAll")]
    [Arguments("Down")]
    [Arguments("Space")]
    [Arguments("Menu")]
    public async Task EveryKeyThatChoosesASelectionEndsTheNote(string key)
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _ = list.Pick(2, "5", 0);
        _ = list.Pick(3, "9", (int)ListModifiers.Shift);
        source.CanFind = false;
        _Replace(list, source, 0);
        long before = list.SelectionLeft;

        _ = list.Press(4, key, 1, 0);

        await Assert.That(before).IsEqualTo(5);
        await Assert.That(list.SelectionLeft).IsEqualTo(0);
    }

    [Test]
    public async Task GoToSelectAndANewSourceEndTheNoteAndAMenuInsideTheSelectionKeepsIt()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        Func<long, long?> find = _Find(source);
        _Replace(list, source, 0, item => item == 6 ? null : find(item));
        _ = list.Menu(5, "7", 0, 0);
        long afterMenuInside = list.SelectionLeft;
        _ = list.Menu(6, "40", 0, 0);
        long afterMenuOutside = list.SelectionLeft;
        _Replace(list, source, 0, static _ => null);
        _ = list.GoTo(3);
        long afterGoTo = list.SelectionLeft;
        _Replace(list, source, 0, static _ => null);
        _ = list.Select(4);
        long afterSelect = list.SelectionLeft;
        _Replace(list, source, 0, static _ => null);
        list.SetSource(new ComputedSource(10), null);

        await Assert.That(afterMenuInside).IsEqualTo(1);
        await Assert.That(afterMenuOutside).IsEqualTo(0);
        await Assert.That(afterGoTo).IsEqualTo(0);
        await Assert.That(afterSelect).IsEqualTo(0);
        await Assert.That(list.SelectionLeft).IsEqualTo(0);
    }

    [Test]
    public async Task AReplaceOfAnEmptyListSelectsNothingAndCountsNothing()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(0);
        source.CountNow = 3;

        _Replace(list, source, 0);

        await Assert.That(list.Selection).IsSameReferenceAs(ListSelection.None);
        await Assert.That(list.SelectionLeft).IsEqualTo(0);
    }

    [Test]
    public async Task AFindThatThrowsOnTheKeyboardItemLeavesTheListAsItWasAndTheNextReplaceKeepsTheSelection()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        ListSelection before = list.Selection;
        source.GenerationNow++;
        Action throwing = () => list.ApplyChange(new RowSourceChange(source.CountNow, source.GenerationNow, true),
            static _ => throw new InvalidOperationException("owner bug"));

        await Assert.That(throwing).Throws<InvalidOperationException>();
        await Assert.That(list.Generation).IsEqualTo(0);
        await Assert.That(list.Selection).IsSameReferenceAs(before);
        await Assert.That(list.Cache.State(20)).IsEqualTo(RowSlot.Ready);

        _Replace(list, source, 0);

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(5, 9), new ListRowRange(20, 20)]);
    }

    [Test]
    public async Task AFindThatThrowsOnAnotherSelectedItemReachesTheCaller()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        Func<long, long?> find = _Find(source);

        Action throwing = () => _Replace(list, source, 0, item => item == 7
            ? throw new InvalidOperationException("owner bug")
            : find(item));

        await Assert.That(throwing).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task ReplaceWithoutSelectionKeepsPosition()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _ = list.Scroll(2, 6000, _View, 20, 16);
        ListPosition before = list.Position;
        source.CanFind = false;
        _Replace(list, source, -100);

        await Assert.That(list.Position).IsEqualTo(before);
        await Assert.That(list.Generation).IsEqualTo(1);
    }

    [Test]
    public async Task ReplaceKeepsReadingPlaceWhenFound()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _ = list.Scroll(2, 6005, _View, 20, 16);
        await Assert.That(list.Position).IsEqualTo(new ListPosition(300, 5));
        _Replace(list, source, -100);

        await Assert.That(list.Position).IsEqualTo(new ListPosition(400, 5));
    }

    [Test]
    public async Task ReplaceAtStartStaysAtStart()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _Replace(list, source, -100);

        await Assert.That(list.Position).IsEqualTo(ListLayout.Start);
    }

    [Test]
    public async Task ShiftPickSpansFromAnchor()
    {
        (ListController<long> list, _, _) = _Create(1000);
        _ = list.Pick(2, "5", 0);
        _ = list.Pick(3, "9", (int)ListModifiers.Shift);

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(5, 9)]);
        await Assert.That(list.Selection.Active).IsEqualTo(9);
        await Assert.That(list.Selection.Anchor).IsEqualTo(5);
    }

    [Test]
    public async Task CtrlShiftClickAddsTheSpanAndPlainShiftReplacesTheSelectionByIt()
    {
        (ListController<long> list, _, _) = _Create(1000);
        _ = list.Pick(2, "2", (int)ListModifiers.Toggle);
        _ = list.Pick(3, "4", (int)ListModifiers.Toggle);

        _ = list.Pick(4, "6", (int)(ListModifiers.Toggle | ListModifiers.Shift));
        IReadOnlyList<ListRowRange> added = list.Selection.Ranges;
        long? active = list.Selection.Active;
        long? anchor = list.Selection.Anchor;
        _ = list.Pick(5, "8", (int)ListModifiers.Shift);

        await Assert.That(added).IsEquivalentTo([new ListRowRange(2, 2), new ListRowRange(4, 6)], CollectionOrdering
            .Matching);
        await Assert.That(active).IsEqualTo(6);
        await Assert.That(anchor).IsEqualTo(4);
        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(4, 8)]);
    }

    [Test]
    public async Task CtrlShiftArrowDownAddsTheSpanFromTheAnchor()
    {
        (ListController<long> list, _, _) = _Create(1000);
        _ = list.Pick(2, "2", (int)ListModifiers.Toggle);
        _ = list.Pick(3, "4", (int)ListModifiers.Toggle);

        _ = list.Press(4, "Down", 2, (int)(ListModifiers.Toggle | ListModifiers.Shift));

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(2, 2), new ListRowRange(4, 6)],
            CollectionOrdering.Matching);
        await Assert.That(list.Selection.Active).IsEqualTo(6);
        await Assert.That(list.Selection.Anchor).IsEqualTo(4);
    }

    [Test]
    public async Task ACtrlShiftSpanKeepsTheRememberedItemsOfTheRowsThatStaySelected()
    {
        (ListController<long> list, ComputedSource source, _) = _Create(1000);
        _SelectFiveToNineAndTwenty(list);
        source.Failing = (0, long.MaxValue);
        source.CountNow = 1003;
        _Replace(list, source, -3);
        _ = list.Pick(5, "25", (int)(ListModifiers.Toggle | ListModifiers.Shift));
        source.CountNow = 1006;

        _Replace(list, source, -6);

        // Rows 8 to 12 and 23 keep their remembered items; the added rows 24 and 25 were never read, so they leave and
        // are counted.
        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(11, 15), new ListRowRange(26, 26)],
            CollectionOrdering.Matching);
        await Assert.That(list.SelectionLeft).IsEqualTo(2);
    }

    [Test]
    public async Task TogglePickAddsRow()
    {
        (ListController<long> list, _, _) = _Create(1000);
        _ = list.Pick(2, "5", 0);
        _ = list.Pick(3, "9", (int)ListModifiers.Shift);
        _ = list.Pick(4, "20", (int)ListModifiers.Toggle);

        await Assert.That(list.Selection.Count).IsEqualTo(6);
        await Assert.That(list.Selection.Contains(20)).IsTrue();
    }

    [Test]
    public async Task SpaceSelectsActiveRow()
    {
        (ListController<long> list, _, _) = _Create(1000);
        _ = list.Press(2, "Down", 3, 0);
        _ = list.Press(3, "Down", 2, (int)ListModifiers.Toggle);
        _ = list.Press(4, "Space", 1, (int)ListModifiers.Toggle);

        await Assert.That(list.Selection.Ranges).IsEquivalentTo([new ListRowRange(0, 0), new ListRowRange(2, 2)]);
    }

    [Test]
    public async Task SelectAllSelectsCount()
    {
        (ListController<long> list, _, _) = _Create(10_000_000_000);
        _ = list.Press(2, "SelectAll", 1, 0);

        await Assert.That(list.Selection.Count).IsEqualTo(10_000_000_000);
        await Assert.That(list.Press(3, "Copy", 1, 0)).IsEqualTo(ListInputResult.Copy);
    }

    [Test]
    public async Task MenuOnUnselectedRowSelectsIt()
    {
        (ListController<long> list, _, _) = _Create(1000);
        _ = list.Pick(2, "5", 0);
        _ = list.Pick(3, "9", (int)ListModifiers.Shift);
        ListInputResult inside = list.Menu(4, "7", 10, 20);
        long insideCount = list.Selection.Count;
        ListInputResult outside = list.Menu(5, "12", 10, 20);

        await Assert.That(inside).IsEqualTo(ListInputResult.Menu);
        await Assert.That(insideCount).IsEqualTo(5);
        await Assert.That(outside).IsEqualTo(ListInputResult.Menu);
        await Assert.That(list.Selection.Count).IsEqualTo(1);
        await Assert.That(list.MenuRequest).IsEqualTo(new ListMenuRequest(12, 10, 20));
        await Assert.That(list.Menu(6, "12", double.NaN, 0)).IsEqualTo(ListInputResult.Changed);
    }

    [Test]
    public async Task EnterAsksTheOwnerOnlyWithAKeyboardRow()
    {
        (ListController<long> list, _, _) = _Create(1000);
        ListInputResult withoutRow = list.Press(2, "Enter", 1, 0);
        _ = list.Pick(3, "4", 0);
        ListSelection before = list.Selection;
        ListInputResult withRow = list.Press(4, "Enter", 1, 0);

        await Assert.That(withoutRow).IsEqualTo(ListInputResult.Changed);
        await Assert.That(withRow).IsEqualTo(ListInputResult.Enter);
        await Assert.That(list.Selection).IsSameReferenceAs(before);
        await Assert.That(list.Acknowledged).IsEqualTo(4);
    }

    [Test]
    [Arguments("Enter", true)]
    [Arguments("enter", false)]
    [Arguments("Return", false)]
    public async Task EnterKeyNameIsReadOrdinally(string name, bool known) =>
        await Assert.That(ListInput.TryReadKey(name, out _)).IsEqualTo(known);

    [Test]
    public async Task GoToRevealsAndSelects()
    {
        (ListController<long> list, _, _) = _Create(10_000_000_000);

        await Assert.That(list.GoTo(9_999_999_998)).IsTrue();
        await Assert.That(list.Selection.Active).IsEqualTo(9_999_999_998);
        await Assert.That(list.Window.First).IsLessThanOrEqualTo(9_999_999_998);
        await Assert.That(list.Window.End).IsGreaterThan(9_999_999_998);
        await Assert.That(list.GoTo(10_000_000_000)).IsFalse();
        await Assert.That(list.GoTo(-1)).IsFalse();
    }

    [Test]
    public async Task SelectOfAShownRowSelectsOnlyItAndKeepsTheView()
    {
        (ListController<long> list, _, _) = _Create(1_000);
        ListPosition before = list.Position;

        bool selected = list.Select(5);

        await Assert.That(selected).IsTrue();
        await Assert.That(list.Selection.Active).IsEqualTo(5);
        await Assert.That(list.Selection.Count).IsEqualTo(1);
        await Assert.That(list.Position).IsEqualTo(before).Because("a shown row needs no scroll");
    }

    [Test]
    public async Task SelectOfAFarRowRevealsItAndARowOutsideTheListChangesNothing()
    {
        (ListController<long> list, _, _) = _Create(1_000);
        _ = list.Select(2);
        ListSelection kept = list.Selection;

        bool far = list.Select(900);
        bool beyond = list.Select(1_000);
        bool negative = list.Select(-1);

        await Assert.That(far).IsTrue();
        await Assert.That(list.Selection.Active).IsEqualTo(900);
        await Assert.That(list.Window.First).IsLessThanOrEqualTo(900);
        await Assert.That(list.Window.End).IsGreaterThan(900);
        await Assert.That(beyond).IsFalse();
        await Assert.That(negative).IsFalse();
        await Assert.That(kept.Active).IsEqualTo(2);
        await Assert.That(list.Selection.Active).IsEqualTo(900);
    }

    /// <summary>A started list over a computed source with rows of 20 px in a 600 px view (sequence 1 reports the
    /// sizes).</summary>
    /// <param name="count">The rows.</param>
    /// <returns>The list, its source, and its logger.</returns>
    private static (ListController<long> List, ComputedSource Source, RecordingLogger Logger) _Create(long count)
    {
        ComputedSource source = new(count);
        RecordingLogger logger = new();
        ListController<long> list = new(source, null, ListLimits.Reads(4), static () => { }, logger);
        list.Start();
        _ = list.Scroll(1, 0, _View, 20, 16);
        return (list, source, logger);
    }

    /// <summary>The reverse index of a source.</summary>
    /// <param name="source">The source.</param>
    /// <returns>The find function the component passes.</returns>
    private static Func<long, long?> _Find(ComputedSource source) => item => source.TryFind(item, out long row)
        ? row
        : null;

    /// <summary>Selects rows 5 to 9 by click and Shift-click, then row 20 by Ctrl-click; row 20 is the keyboard
    /// row.</summary>
    /// <param name="list">The list (sequences 2 to 4).</param>
    private static void _SelectFiveToNineAndTwenty(ListController<long> list)
    {
        _ = list.Pick(2, "5", 0);
        _ = list.Pick(3, "9", (int)ListModifiers.Shift);
        _ = list.Pick(4, "20", (int)ListModifiers.Toggle);
    }

    /// <summary>Replaces the rows: every value moves to row <c>value − offset</c>.</summary>
    /// <param name="list">The list.</param>
    /// <param name="source">The source.</param>
    /// <param name="offset">The new value offset.</param>
    /// <param name="find">The find function the list gets; null for the source's reverse index.</param>
    private static void _Replace(ListController<long> list, ComputedSource source, long offset, Func<long,
        long?>? find = null)
    {
        source.ValueOffset = offset;
        source.GenerationNow++;
        list.ApplyChange(new RowSourceChange(source.CountNow, source.GenerationNow, true), find ?? _Find(source));
    }
}
