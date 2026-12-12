// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Dashboard;

/// <summary>The state of the test widgets.</summary>
/// <param name="Value">A value.</param>
public sealed record TestWidgetState(int Value);

/// <summary>A widget view that renders nothing (the registration tests only build its fragment).</summary>
public sealed class TestWidgetView : WidgetView<TestWidgetState>;

/// <summary>Types and layouts the dashboard code tests share.</summary>
internal static class DashboardKit
{
    /// <summary>A type with a minimum width.</summary>
    /// <param name="id">The id.</param>
    /// <param name="minRem">The minimum width.</param>
    /// <returns>The type.</returns>
    internal static WidgetType<TestWidgetState> Type(string id, double minRem) =>
        new(id, LocalText.Fixed(id), minRem, new TestWidgetState(0), "Test");

    /// <summary>The sample's four columns A to D: counter 18 rem, clock 16 rem, counter, clock.</summary>
    internal static DashboardLayout FourColumns { get; } = new([
        new DashboardColumn(new WidgetId(1), "t.counter", 1.2, WidgetPlacement.Docked, "{\"value\":0}"),
        new DashboardColumn(new WidgetId(2), "t.clock", 1.0, WidgetPlacement.Docked, "{\"value\":0}"),
        new DashboardColumn(new WidgetId(3), "t.counter", 1.2, WidgetPlacement.Docked, "{\"value\":0}"),
        new DashboardColumn(new WidgetId(4), "t.clock", 1.0, WidgetPlacement.Docked, "{\"value\":0}"),
    ]);

    /// <summary>The lookup of the two types.</summary>
    /// <param name="id">The type id.</param>
    /// <returns>The type, or null.</returns>
    internal static WidgetType? Find(string id) => id switch
    {
        "t.counter" => Counter,
        "t.clock" => Clock,
        _ => null,
    };

    /// <summary>The counter type (18 rem).</summary>
    internal static WidgetType<TestWidgetState> Counter { get; } = Type("t.counter", 18);

    /// <summary>The clock type (16 rem).</summary>
    internal static WidgetType<TestWidgetState> Clock { get; } = Type("t.clock", 16);

    /// <summary>The ids of the visible slots.</summary>
    /// <param name="view">The view.</param>
    /// <returns>The ids.</returns>
    internal static long[] Ids(IReadOnlyList<DashboardSlot> view) => [.. view.Select(static slot => slot.Column.Widget
        .Value)];
}

/// <summary>The visible prefix, the phone pick, the front widget, the dividers, and the widget chooser's
/// entries.</summary>
public sealed class DashboardViewTests
{
    [Test]
    public async Task FourFitAtWideWidth()
    {
        DashboardViewResult view = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 1700, 16, false,
            null, null);

        await Assert.That(DashboardKit.Ids(view.Visible)).IsEquivalentTo(new long[] { 1, 2, 3, 4 });
        await Assert.That(view.Hidden).IsEmpty();
    }

    [Test]
    public async Task ThreeColumnsNeed848PxWithNoRoomBesideThem()
    {
        // 18, 16, 18 rem at 16 px plus two dividers: 288 + 264 + 296 = 848. The widget chooser sits in the top row, so
        // nothing beside
        // the columns takes room when the fourth does not fit: 848 px hold three, 847 px two.
        DashboardViewResult fits = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 848, 16, false,
            null, null);
        DashboardViewResult short1 = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 847, 16, false,
            null, null);

        await Assert.That(fits.Visible.Count).IsEqualTo(3);
        await Assert.That(short1.Visible.Count).IsEqualTo(2);
    }

    [Test]
    public async Task FourthColumnNeeds1112PxWithNoRoomBesideThem()
    {
        // The fourth column adds 16 rem and a divider (264 px): 1,112 px hold all four, 1,111 px the first three and
        // hide the fourth.
        DashboardViewResult all = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 1112, 16, false,
            null, null);
        DashboardViewResult view = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 1111, 16, false,
            null, null);

        await Assert.That(DashboardKit.Ids(all.Visible)).IsEquivalentTo(new long[] { 1, 2, 3, 4 });
        await Assert.That(DashboardKit.Ids(view.Visible)).IsEquivalentTo(new long[] { 1, 2, 3 });
        await Assert.That(DashboardKit.Ids(view.Hidden)).IsEquivalentTo(new long[] { 4 });
    }

    [Test]
    public async Task PhoneShowsPickedWidget()
    {
        DashboardViewResult view = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 320, 16, true,
            null, new WidgetId(3));

        await Assert.That(DashboardKit.Ids(view.Visible)).IsEquivalentTo(new long[] { 3 });
        await Assert.That(view.Hidden.Count).IsEqualTo(3);
        await Assert.That(view.Phone).IsTrue();
    }

    [Test]
    public async Task PhoneWithoutPickShowsFirst()
    {
        DashboardViewResult view = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 320, 16, true,
            null, null);

        await Assert.That(DashboardKit.Ids(view.Visible)).IsEquivalentTo(new long[] { 1 });
    }

    [Test]
    public async Task FrontWidgetShowsFirst()
    {
        DashboardViewResult view = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 1000, 16, false,
            new WidgetId(4), null);

        await Assert.That(view.Visible[0].Column.Widget.Value).IsEqualTo(4);
        await Assert.That(view.Visible[0].DividerAfter).IsFalse();
    }

    [Test]
    public async Task UnknownTypeIsKeptButNotShown()
    {
        DashboardLayout layout = new([.. DashboardKit.FourColumns.Columns,
            new DashboardColumn(new WidgetId(5), "t.gone", 1, WidgetPlacement.Docked, "{}")]);
        DashboardViewResult view = DashboardView.Compute(layout, DashboardKit.Find, 3000, 16, false, null, null);

        await Assert.That(DashboardKit.Ids(view.Visible)).IsEquivalentTo(new long[] { 1, 2, 3, 4 });
        await Assert.That(view.Hidden).IsEmpty();
    }

    [Test]
    public async Task EmptyLayoutShowsNothing()
    {
        DashboardViewResult view = DashboardView.Compute(new DashboardLayout([]), DashboardKit.Find, 1000, 16, false,
            null, null);

        await Assert.That(view.Visible).IsEmpty();
        await Assert.That(view.Hidden).IsEmpty();
    }

    [Test]
    public async Task DividerOnlyBetweenStoredNeighbors()
    {
        DashboardLayout layout = new([
            DashboardKit.FourColumns.Columns[0],
            DashboardKit.FourColumns.Columns[1] with { Placement = WidgetPlacement.Detached },
            DashboardKit.FourColumns.Columns[2],
            DashboardKit.FourColumns.Columns[3],
        ]);
        DashboardViewResult view = DashboardView.Compute(layout, DashboardKit.Find, 3000, 16, false, null, null);

        bool[] expected = [false, false, true, false];
        await Assert.That(view.Visible.Select(static slot => slot.DividerAfter)).IsEquivalentTo(expected);
    }

    [Test]
    public async Task LargerTextSizeShowsFewerColumns()
    {
        DashboardViewResult normal = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 1200, 16, false,
            null, null);
        DashboardViewResult large = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 1200, 24, false,
            null, null);

        await Assert.That(large.Visible.Count).IsLessThan(normal.Visible.Count);
    }

    [Test]
    public async Task ChoicesKeepTheStoredOrderWhenAWidgetIsInFront()
    {
        // D in front at 1,000 px: the view shows D first and hides some of A to C; the chooser still lists A, B, C, D.
        DashboardViewResult view = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 1000, 16, false,
            new WidgetId(4), null);

        DashboardChoice[] choices = DashboardView.Choices(view);

        bool[] shown = [true, true, false, true];
        await Assert.That(choices.Select(static choice => choice.Slot.Column.Widget.Value)).IsEquivalentTo(
            new long[] { 1, 2, 3, 4 },
            CollectionOrdering.Matching);
        await Assert.That(choices.Select(static choice => choice.Shown)).IsEquivalentTo(shown, CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task ChoicesOnAPhoneMarkTheOneShown()
    {
        DashboardViewResult view = DashboardView.Compute(DashboardKit.FourColumns, DashboardKit.Find, 320, 16, true,
            null, new WidgetId(3));

        DashboardChoice[] choices = DashboardView.Choices(view);

        bool[] shown = [false, false, true, false];
        await Assert.That(choices.Select(static choice => choice.Slot.Column.Widget.Value)).IsEquivalentTo(
            new long[] { 1, 2, 3, 4 },
            CollectionOrdering.Matching);
        await Assert.That(choices.Select(static choice => choice.Shown)).IsEquivalentTo(shown, CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task ChoicesOfOneAndOfNoColumn()
    {
        DashboardLayout one = new([DashboardKit.FourColumns.Columns[1]]);
        DashboardViewResult single = DashboardView.Compute(one, DashboardKit.Find, 1000, 16, false, null, null);
        DashboardViewResult none = DashboardView.Compute(new DashboardLayout([]), DashboardKit.Find, 1000, 16, false,
            null, null);

        DashboardChoice[] ofOne = DashboardView.Choices(single);
        DashboardChoice[] ofNone = DashboardView.Choices(none);

        await Assert.That(ofOne.Length).IsEqualTo(1);
        await Assert.That(ofOne[0].Slot.Column.Widget.Value).IsEqualTo(2);
        await Assert.That(ofOne[0].Shown).IsTrue();
        await Assert.That(ofNone).IsEmpty();
    }

    [Test]
    public async Task ChoicesLeaveOutAColumnWhoseTypeIsNotLoaded()
    {
        DashboardLayout layout = new([DashboardKit.FourColumns.Columns[0], new DashboardColumn(new WidgetId(5), "t.gone", 1,
            WidgetPlacement.Docked, "{}")]);
        DashboardViewResult view = DashboardView.Compute(layout, DashboardKit.Find, 3000, 16, false, null, null);

        DashboardChoice[] choices = DashboardView.Choices(view);

        await Assert.That(choices.Select(static choice => choice.Slot.Column.Widget.Value)).IsEquivalentTo(
            new long[] { 1 });
    }

    [Test]
    public async Task ChoicesRefuseNull()
    {
        await Assert.That(() => DashboardView.Choices(null!))
            .Throws<ArgumentNullException>(); // null! on purpose: the guard under test.
    }

    [Test]
    public async Task DividerConstantEqualsStyleToken()
    {
        string token = StyleValues.Values.Single(static value => value.Name == "divider").Value;

        await Assert.That(token).IsEqualTo(Invariant($"{DashboardView.DividerPx}px"));
    }

    [Test]
    public async Task WidthBudgetChargesDividerOnlyWhenAdjacentDockedStoredNeighborsRenderOne()
    {
        // Two 16-rem (256 px at 16 px/rem) columns separated by an unknown widget need 512 px (no divider rendered),
        // while two adjacent docked stored neighbors need 520 px (512 + 8 px divider).
        DashboardLayout withUnknownGap = new([
            new DashboardColumn(new WidgetId(1), "t.clock", 1, WidgetPlacement.Docked, "{}"),
            new DashboardColumn(new WidgetId(2), "t.gone", 1, WidgetPlacement.Docked, "{}"),
            new DashboardColumn(new WidgetId(3), "t.clock", 1, WidgetPlacement.Docked, "{}"),
        ]);
        DashboardViewResult gapFits = DashboardView.Compute(withUnknownGap, DashboardKit.Find, 512, 16, false,
            null, null);
        await Assert.That(DashboardKit.Ids(gapFits.Visible)).IsEquivalentTo(new long[] { 1, 3 });
        await Assert.That(gapFits.Visible[0].DividerAfter).IsFalse();

        DashboardLayout adjacent = new([
            new DashboardColumn(new WidgetId(1), "t.clock", 1, WidgetPlacement.Docked, "{}"),
            new DashboardColumn(new WidgetId(2), "t.clock", 1, WidgetPlacement.Docked, "{}"),
        ]);
        DashboardViewResult adjacentTight = DashboardView.Compute(adjacent, DashboardKit.Find, 519, 16, false,
            null, null);
        DashboardViewResult adjacentExact = DashboardView.Compute(adjacent, DashboardKit.Find, 520, 16, false,
            null, null);
        await Assert.That(DashboardKit.Ids(adjacentTight.Visible)).IsEquivalentTo(new long[] { 1 });
        await Assert.That(DashboardKit.Ids(adjacentExact.Visible)).IsEquivalentTo(new long[] { 1, 2 });
        await Assert.That(adjacentExact.Visible[0].DividerAfter).IsTrue();

        // A detached neighbor needs no divider either: 512 px holds both.
        DashboardLayout detachedNeighbor = new([
            new DashboardColumn(new WidgetId(1), "t.clock", 1, WidgetPlacement.Docked, "{}"),
            new DashboardColumn(new WidgetId(2), "t.clock", 1, WidgetPlacement.Detached, "{}"),
        ]);
        DashboardViewResult detachedFits = DashboardView.Compute(detachedNeighbor, DashboardKit.Find, 512, 16, false,
            null, null);
        await Assert.That(DashboardKit.Ids(detachedFits.Visible)).IsEquivalentTo(new long[] { 1, 2 });
        await Assert.That(detachedFits.Visible[0].DividerAfter).IsFalse();
    }

    [Test]
    public async Task VisibleShareSumSumsPositiveShares()
    {
        DashboardSlot a = new(new DashboardColumn(new WidgetId(1), "t.counter", 0.3, WidgetPlacement.Docked, "{}"), 0,
            18, false);
        DashboardSlot b = new(new DashboardColumn(new WidgetId(2), "t.clock", 0.4, WidgetPlacement.Docked, "{}"), 1, 16,
            false);

        double empty = DashboardView.VisibleShareSum([]);
        double single = DashboardView.VisibleShareSum([a]);
        double pair = DashboardView.VisibleShareSum([a, b]);

        await Assert.That(empty).IsEqualTo(1);
        await Assert.That(Math.Abs(single - 0.3)).IsLessThan(1e-12);
        await Assert.That(Math.Abs(pair - 0.7)).IsLessThan(1e-12);
    }

    [Test]
    public async Task VisibleShareSumIgnoresNonPositiveAndFallsBackOnOverflow()
    {
        DashboardSlot zero = new(new DashboardColumn(new WidgetId(1), "t.counter", 0, WidgetPlacement.Docked, "{}"), 0,
            18, false);
        DashboardSlot negative = new(new DashboardColumn(new WidgetId(2), "t.clock", -1, WidgetPlacement.Docked, "{}"),
            1, 16, false);
        DashboardSlot nan = new(new DashboardColumn(new WidgetId(3), "t.clock", double.NaN, WidgetPlacement.Docked,
            "{}"), 2, 16, false);
        DashboardSlot valid = new(new DashboardColumn(new WidgetId(4), "t.counter", 0.25, WidgetPlacement.Docked, "{}"),
            3, 18, false);
        DashboardSlot huge = new(new DashboardColumn(new WidgetId(5), "t.counter", double.MaxValue,
            WidgetPlacement.Docked, "{}"), 4, 18, false);

        double mixed = DashboardView.VisibleShareSum([zero, negative, nan, valid]);
        double noneValid = DashboardView.VisibleShareSum([zero, negative, nan]);
        double overflow = DashboardView.VisibleShareSum([huge, huge]);

        await Assert.That(Math.Abs(mixed - 0.25)).IsLessThan(1e-12);
        await Assert.That(noneValid).IsEqualTo(1);
        await Assert.That(overflow).IsEqualTo(1);
    }

    [Test]
    public async Task VisibleShareSumRefusesNull()
    {
        await Assert.That(() => DashboardView.VisibleShareSum(null!))
            .Throws<ArgumentNullException>(); // null! on purpose: the guard under test.
    }
}

/// <summary>The checks of the module's values.</summary>
public sealed class DashboardInputTests
{
    [Test]
    public async Task WidthNaNRefused()
    {
        await Assert.That(DashboardInput.IsMeasure(double.NaN, 16)).IsFalse();
        await Assert.That(DashboardInput.IsMeasure(double.PositiveInfinity, 16)).IsFalse();
        await Assert.That(DashboardInput.IsMeasure(100_001, 16)).IsFalse();
        await Assert.That(DashboardInput.IsMeasure(1280, 16)).IsTrue();
    }

    [Test]
    public async Task RemOutsideRangeRefused()
    {
        await Assert.That(DashboardInput.IsMeasure(1280, 3.9)).IsFalse();
        await Assert.That(DashboardInput.IsMeasure(1280, 64.1)).IsFalse();
        await Assert.That(DashboardInput.IsMeasure(1280, 64)).IsTrue();
    }

    [Test]
    public async Task UnknownIdRefused()
    {
        await Assert.That(DashboardInput.TryReadId("0", out _)).IsFalse();
        await Assert.That(DashboardInput.TryReadId("12345678901234567890", out _)).IsFalse();
        await Assert.That(DashboardInput.TryReadId("", out _)).IsFalse();
        await Assert.That(DashboardInput.TryReadId(null, out _)).IsFalse();
        await Assert.That(DashboardInput.TryReadId("42", out WidgetId widget)).IsTrue();
        await Assert.That(widget.Value).IsEqualTo(42);
    }

    [Test]
    public async Task IdWithSignRefused()
    {
        await Assert.That(DashboardInput.TryReadId("-1", out _)).IsFalse();
        await Assert.That(DashboardInput.TryReadId("+1", out _)).IsFalse();
        await Assert.That(DashboardInput.TryReadId("1 ", out _)).IsFalse();
        await Assert.That(DashboardInput.TryReadId("١", out _)).IsFalse();
    }

    [Test]
    public async Task ShareOutsideTheOpenRangeRefused()
    {
        await Assert.That(DashboardInput.IsShare(0)).IsFalse();
        await Assert.That(DashboardInput.IsShare(1)).IsFalse();
        await Assert.That(DashboardInput.IsShare(double.NaN)).IsFalse();
        await Assert.That(DashboardInput.IsShare(0.5)).IsTrue();
    }
}

/// <summary>The widget catalog: publish, duplicate ids, and readers during writes.</summary>
public sealed class WidgetCatalogTests
{
    [Test]
    public async Task AddPublishesRegistration()
    {
        WidgetCatalog catalog = new();
        int changed = 0;
        catalog.Changed += () => changed++;
        catalog.Add([new WidgetRegistration<TestWidgetView, TestWidgetState>(DashboardKit.Type("t.one", 10))]);

        await Assert.That(catalog.TryGet("t.one", out WidgetRegistration? found)).IsTrue();
        await Assert.That(found!.Type.Id).IsEqualTo("t.one");
        await Assert.That(changed).IsEqualTo(1);
    }

    [Test]
    public async Task DuplicateTypeIdThrowsNamingId()
    {
        WidgetCatalog catalog = new();
        catalog.Add([new WidgetRegistration<TestWidgetView, TestWidgetState>(DashboardKit.Type("t.one", 10))]);

        await Assert.That(() => catalog.Add([new WidgetRegistration<TestWidgetView, TestWidgetState>(DashboardKit.Type(
            "t.one", 10))]))
            .Throws<InvalidOperationException>().WithMessageContaining("t.one");
        await Assert.That(catalog.All.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ConcurrentReadsSeeOldOrNewNeverPartial()
    {
        WidgetCatalog catalog = new();
        using CancellationTokenSource stop = new();
        int broken = 0;
        Task[] readers = [.. Enumerable.Range(0, 8).Select(reader => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                // Every published catalog holds a prefix t.0 … t.(n−1): a later id never shows without the earlier
                // ones.
                int count = catalog.All.Count;
                if (count > 0 && !catalog.TryGet(Invariant($"t.a{count - 1}"), out _))
                {
                    Interlocked.Increment(ref broken);
                }
            }
        }))];
        for (int i = 0; i < 100; i++)
        {
            catalog.Add([new WidgetRegistration<TestWidgetView, TestWidgetState>(DashboardKit.Type(Invariant($"t.a{i}"),
                10))]);
        }

        await stop.CancelAsync();
        await Task.WhenAll(readers);

        await Assert.That(broken).IsEqualTo(0);
        await Assert.That(catalog.All.Count).IsEqualTo(100);
    }
}

/// <summary>The status board: a set signals after it stored, removal, concurrent sets keep the last write, no
/// allocation per set.</summary>
public sealed class WidgetStatusBoardTests
{
    [Test]
    public async Task SetSignalsAfterTheValueIsStored()
    {
        WidgetStatusBoard board = new();
        WidgetStatus? read = null;
        WidgetStatus status = new(StatusState.Idle, [new WidgetStatusPart("3 counts")]);
        board.Changed += widget => read = board.Read(widget);
        board.Set(new WidgetId(1), status);

        await Assert.That(read).IsSameReferenceAs(status);
        await Assert.That(board.Read(new WidgetId(2))).IsNull();
    }

    [Test]
    public async Task RemoveClearsStatus()
    {
        WidgetStatusBoard board = new();
        int changes = 0;
        board.Set(new WidgetId(1), new WidgetStatus(StatusState.None, [new WidgetStatusPart("x")]));
        board.Changed += _ => changes++;
        board.Remove(new WidgetId(1));
        board.Remove(new WidgetId(1));

        await Assert.That(board.Read(new WidgetId(1))).IsNull();
        await Assert.That(changes).IsEqualTo(1);
    }

    [Test]
    public async Task ConcurrentSetsKeepLastWrite()
    {
        WidgetStatusBoard board = new();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(thread => Task.Run(() =>
        {
            for (int i = 0; i < 1000; i++)
            {
                board.Set(new WidgetId(thread + 1), new WidgetStatus(StatusState.Busy, [new WidgetStatusPart(Invariant(
                    $"{thread}:{i}"))]));
            }
        })));

        string[] last = [.. Enumerable.Range(0, 8).Select(thread => board.Read(new WidgetId(thread + 1))?.Parts[0].Text
            ?? string.Empty)];

        await Assert.That(last).IsEquivalentTo(Enumerable.Range(0, 8).Select(static thread => Invariant($"{thread}:999")));
    }

    [Test]
    public async Task SetAfterTheFirstAllocatesNothing()
    {
        WidgetStatusBoard board = new();
        WidgetStatus status = new(StatusState.Busy, [new WidgetStatusPart("rows")]);
        board.Set(new WidgetId(1), status);

        // Several rounds, the smallest counts: a real per-set allocation shows in every round.
        long smallest = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int set = 0; set < 1_000; set++)
            {
                board.Set(new WidgetId(1), status);
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await Assert.That(smallest).IsEqualTo(0);
    }
}

/// <summary>The registration: strict state reads and the <c>widget.create</c> parameters.</summary>
public sealed class WidgetRegistrationTests
{
    [Test]
    public async Task RenderWithDamagedStateThrowsJsonException()
    {
        WidgetRegistration registration = new WidgetRegistration<TestWidgetView, TestWidgetState>(DashboardKit.Type("t.one",
            10));
        RenderFragment damaged = registration.Render(new WidgetId(1), "{\"value\":1,\"extra\":2}");
        RenderFragment nullState = registration.Render(new WidgetId(1), "null");
        using RenderTreeBuilder builder = new();

        await Assert.That(() => damaged(builder)).Throws<JsonException>();
        await Assert.That(() => nullState(builder)).Throws<JsonException>();
    }

    [Test]
    public async Task RenderWithFittingStateBuildsTheView()
    {
        WidgetRegistration registration = new WidgetRegistration<TestWidgetView, TestWidgetState>(DashboardKit.Type("t.one",
            10));
        using RenderTreeBuilder builder = new();
        RenderFragment fitting = registration.Render(new WidgetId(7), "{\"value\":3}");

        await Assert.That(() => fitting(builder)).ThrowsNothing();
    }

    [Test]
    public async Task RenderWithoutStateShowsTheViewWithTheDefaultState()
    {
        // A plain widget whose kept state was never restored has no state: the view gets the default.
        WidgetType<TestWidgetState> type = new("t.echo", LocalText.Fixed("Echo"), 10, new TestWidgetState(42), "Test");
        WidgetRegistration registration = new WidgetRegistration<StateEchoView, TestWidgetState>(type);
        RenderFragment empty = registration.Render(new WidgetId(7), string.Empty);
        ServiceCollection services = new();
        _ = services.AddLogging();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using Microsoft.AspNetCore.Components.Web.HtmlRenderer renderer = new(provider, provider
            .GetRequiredService<ILoggerFactory>());
        ParameterView parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(FragmentHost
            .Content)] = empty });

        string html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer
            .RenderComponentAsync<FragmentHost>(parameters)).ToHtmlString());

        await Assert.That(html).IsEqualTo("state 42");
    }

    /// <summary>A view that shows its state's value as text.</summary>
    private sealed class StateEchoView : WidgetView<TestWidgetState>
    {
        /// <inheritdoc/>
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Invariant(
            $"state {State.Value}"));
    }

    /// <summary>Renders one fragment.</summary>
    private sealed class FragmentHost : ComponentBase
    {
        /// <summary>The fragment.</summary>
        [Parameter]
        public RenderFragment? Content { get; set; }

        /// <inheritdoc/>
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Content);
    }

    [Test]
    public async Task CreateParametersEscapeTheTypeAndCarryTheState()
    {
        using JsonDocument state = JsonDocument.Parse("{\"value\":3}");
        string withState = WidgetRegistration.CreateParameters("t.\"x", state.RootElement);
        string without = WidgetRegistration.CreateParameters("t.one", null);

        await Assert.That(withState).IsEqualTo("{\"type\":\"t.\\u0022x\",\"state\":{\"value\":3}}");
        await Assert.That(without).IsEqualTo("{\"type\":\"t.one\"}");
    }
}

/// <summary>The widget builder of the application.</summary>
public sealed class WidgetBuilderTests
{
    [Test]
    public async Task AddWithDuplicateIdThrows()
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--no-browser"], SampleApplication.CreateIdentity());
        builder.Widgets.Add<TestWidgetView, TestWidgetState>(DashboardKit.Type("t.one", 10));

        await Assert.That(() => builder.Widgets.Add<TestWidgetView, TestWidgetState>(DashboardKit.Type("t.one", 10)))
            .Throws<InvalidOperationException>().WithMessageContaining("t.one");
    }

    [Test]
    public async Task DashboardPageIdAddsPageAndNoMenuEntry()
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--no-browser"], SampleApplication.CreateIdentity());
        builder.Widgets.Add<TestWidgetView, TestWidgetState>(DashboardKit.Type("t.one", 10));
        builder.Widgets.DashboardPageId = "board";
        _ = builder.Build();

        await Assert.That(builder.Web.Pages.TryGet("board", out Type? page)).IsTrue();
        await Assert.That(page).IsEqualTo(typeof(DashboardPage));
        await Assert.That(builder.Web.DashboardPageId).IsEqualTo("board");
        await Assert.That(builder.Web.Shell.Menu.Any(static entry => entry.Entry.CommandName == "widget.create")).IsFalse();
    }

    [Test]
    public async Task DashboardPageIdBreakingThePageRuleIsRefused()
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--no-browser"], SampleApplication.CreateIdentity());

        await Assert.That(() => builder.Widgets.DashboardPageId = "Not A Page").Throws<ArgumentException>().WithMessageContaining(
            "Not A Page");
    }

    [Test, Property("Card", "TEST-WIDGET-PERSIST-OPT")]
    public async Task LayoutPersistenceOptOutDefaultsOnIsIdempotentAndFreezesAfterBuild()
    {
        string folder = TestRunTemp.CreateFolder("ni-persist-opt-").FullName;
        try
        {
            // Default CoreBuilder and BaseApplicationBuilder keep layout persistence enabled.
            CoreBuilder defaultCore = new(new CoreOptions(SampleApplication.CreateIdentity(), StartMode.NoUi,
                Path.Combine(folder, "core-default"), null, [], null));
            await Assert.That(defaultCore.Widgets.IsLayoutPersistenceEnabled).IsTrue();
            CoreStartResult defaultStarted = await defaultCore.BuildAsync(CancellationToken.None);
            await using (CoreComposition composition = defaultStarted.Composition!)
            {
                await Assert.That(composition.IsLayoutPersistenceEnabled).IsTrue();
                await Assert.That(() => defaultCore.Widgets.DisableLayoutPersistence())
                    .Throws<InvalidOperationException>();
            }

            BaseApplicationBuilder defaultWeb = BaseApplication.CreateBuilder(["--no-browser"],
                SampleApplication.CreateIdentity());
            await Assert.That(defaultWeb.Widgets.IsLayoutPersistenceEnabled).IsTrue();
            _ = defaultWeb.Build();
            await Assert.That(() => defaultWeb.Widgets.DisableLayoutPersistence())
                .Throws<InvalidOperationException>();

            // Calling DisableLayoutPersistence() once or twice before build is idempotent and reflected on composition.
            CoreBuilder disabledCore = new(new CoreOptions(SampleApplication.CreateIdentity(), StartMode.NoUi,
                Path.Combine(folder, "core-disabled"), null, [], null));
            disabledCore.Widgets.DisableLayoutPersistence();
            disabledCore.Widgets.DisableLayoutPersistence();
            await Assert.That(disabledCore.Widgets.IsLayoutPersistenceEnabled).IsFalse();
            CoreStartResult disabledStarted = await disabledCore.BuildAsync(CancellationToken.None);
            await using (CoreComposition composition = disabledStarted.Composition!)
            {
                await Assert.That(composition.IsLayoutPersistenceEnabled).IsFalse();
                IReadOnlyList<string> saved = CloseReport.SavedList(new(),
                    composition.IsLayoutPersistenceEnabled);
                await Assert.That(saved).DoesNotContain("Dashboard layout");
                await Assert.That(() => disabledCore.Widgets.DisableLayoutPersistence())
                    .Throws<InvalidOperationException>();
            }

            BaseApplicationBuilder disabledWeb = BaseApplication.CreateBuilder(["--no-browser"],
                SampleApplication.CreateIdentity());
            disabledWeb.Widgets.DisableLayoutPersistence();
            disabledWeb.Widgets.DisableLayoutPersistence();
            await Assert.That(disabledWeb.Widgets.IsLayoutPersistenceEnabled).IsFalse();
            await Assert.That(disabledWeb.Core.Widgets.IsLayoutPersistenceEnabled).IsFalse();
            _ = disabledWeb.Build();
            await Assert.That(() => disabledWeb.Widgets.DisableLayoutPersistence())
                .Throws<InvalidOperationException>();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
