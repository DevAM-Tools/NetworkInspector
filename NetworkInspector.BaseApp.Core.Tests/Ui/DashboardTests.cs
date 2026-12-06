// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The rule of the visible dashboard prefix and the widget type checks.</summary>
public sealed class DashboardRulesTests
{
    [Test, Property("Card", "TEST-WIDGET-DASHBOARD-RULE")]
    public async Task VisibleCountCases()
    {
        double[] three = [300, 300, 300];
        await Assert.That(DashboardRules.VisibleCount(three, 899)).IsEqualTo(2);
        await Assert.That(DashboardRules.VisibleCount(three, 900)).IsEqualTo(3);
        await Assert.That(DashboardRules.VisibleCount(three, 0)).IsEqualTo(1);
        await Assert.That(DashboardRules.VisibleCount([], 900)).IsEqualTo(0);
        await Assert.That(DashboardRules.VisibleCount([2000], 900)).IsEqualTo(1);
        await Assert.That(DashboardRules.VisibleCount(three, double.NaN)).IsEqualTo(1);
    }

    [Test]
    public async Task InvalidDefaultStateRefused()
    {
        CounterWidgetState counter = new();
        UnwritableState unwritable = new(new IntPtr(1));
        ArgumentException? width = Assert.Throws<ArgumentException>(() => _ = new WidgetType<CounterWidgetState>("test.wide",
            LocalText.Fixed("W"), 0,
            counter, "Test"));
        await Assert.That(width?.Message).Contains("1 to 200 rem");
        _ = Assert.Throws<ArgumentException>(() => _ = new WidgetType<CounterWidgetState>("Bad Id", LocalText.Fixed("W"), 10,
            counter, "Test"));
        ArgumentException? state = Assert.Throws<ArgumentException>(() => _ = new WidgetType<UnwritableState>("test.unwritable",
            LocalText.Fixed("W"), 10,
            unwritable, "Test"));
        await Assert.That(state?.Message).Contains("cannot be written as JSON");
    }

    /// <summary>A state the JSON options cannot write.</summary>
    /// <param name="Handle">A pointer.</param>
    public sealed record UnwritableState(IntPtr Handle);
}

/// <summary>The widget commands: the count limit and ids that are never reused.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core.
public sealed class WidgetCommandTests
{
    /// <summary>Creates a counter widget by command.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The answer.</returns>
    internal static Task<JsonCommandAnswer> CreateCounter(CoreComposition core) => core.Commands.Run("widget.create", "{\"type\":\"sample.counter\"}");

    /// <summary>The id of a created widget.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The id.</returns>
    internal static long IdOf(JsonCommandAnswer answer) =>
        Expect.NotNull(JsonSerializer.Deserialize<WidgetCreated>(Expect.NotNull(answer.ResultJson), BaseJson.Options))
            .Widget;

    [Test, Property("Card", "TEST-WIDGET-LIMIT-COUNT")]
    public async Task WidgetsAtOverOffAndDefaultWithoutIdReuse()
    {
        using TempFolder folder = new();
        await using (CoreComposition three = await new SampleUi().OpenAsync(folder.Combine("three"), overrides: [
            new RunOverride(BaseAppLimits.UiWidgets.Key, "3")]))
        {
            long[] ids = [IdOf(await CreateCounter(three)), IdOf(await CreateCounter(three)), IdOf(await CreateCounter(
                three))];
            CommandError over = Expect.Error(await CreateCounter(three));
            await Assert.That(over.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
            await Assert.That(over.Message).Contains(BaseAppLimits.UiWidgets.Key);
            await Assert.That(over.Message).Contains("4 widgets");
            JsonCommandAnswer close = await three.Commands.Run("widget.close", Invariant($"{{\"widget\":{ids[1]}}}"), CommandOrigin.Mcp,
                new CommandCallOptions(Confirm: true));
            await Assert.That(close.Ok).IsTrue();
            await Assert.That(IdOf(await CreateCounter(three))).IsEqualTo(4);
        }

        await using (CoreComposition off = await new SampleUi().OpenAsync(folder.Combine("off"), overrides: [
            new RunOverride(BaseAppLimits.UiWidgets.Key, "off")]))
        {
            for (int i = 0; i < 70; i++)
            {
                await Assert.That((await CreateCounter(off)).Ok).IsTrue();
            }
        }

        await using CoreComposition unset = await new SampleUi().OpenAsync(folder.Combine("unset"));
        for (int i = 0; i < 64; i++)
        {
            await Assert.That((await CreateCounter(unset)).Ok).IsTrue();
        }

        await Assert.That(Expect.Error(await CreateCounter(unset)).Code).IsEqualTo(CommandErrorCode.LimitExceeded);
    }
}

/// <summary>The dashboard commands and the layout across saves.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core.
public sealed class DashboardCommandTests
{
    /// <summary>A composition with three counters (ids 1, 2, 3).</summary>
    /// <param name="folder">The settings folder.</param>
    /// <returns>The composition.</returns>
    private static async Task<CoreComposition> _ThreeAsync(string folder)
    {
        CoreComposition core = await new SampleUi().OpenAsync(folder);
        for (int i = 0; i < 3; i++)
        {
            _ = await WidgetCommandTests.CreateCounter(core);
        }

        return core;
    }

    /// <summary>The widget ids in column order.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The ids.</returns>
    private static long[] _Order(CoreComposition core) => [.. core.Parts.Runtime.Ui.Dashboard.Part.Value.Columns.Select(
        static column => column.Widget.Value)];

    [Test]
    public async Task ReadReportsTheStoredIndexThatMoveTakes()
    {
        using TempFolder folder = new();
        SampleUi.WriteState(folder.Path, """
            {"formatVersion":1,"page":{"id":"welcome","parameters":null},"dashboard":[
            {"widget":1,"type":"sample.counter","share":1.0,"placement":"docked","state":{"value":3}},
            {"widget":2,"type":"testplugins.gauge","share":1.0,"placement":"docked","state":{"needle":42}},
            {"widget":3,"type":"sample.clock","share":1.0,"placement":"docked","state":{"zone":"UTC"}}],"parts":{}}
            """);
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, StartMode.Web);

        DashboardReadResult read = Expect.NotNull(JsonSerializer.Deserialize<DashboardReadResult>(Expect.NotNull(
            (await core.Commands.Run("dashboard.read")).ResultJson),
            BaseJson.Options));
        bool moved = (await core.Commands.Run("dashboard.move", Invariant($"{{\"widget\":1,\"index\":{read.Widgets[1].Index}}}"))).Ok;
        DashboardReadResult after = Expect.NotNull(JsonSerializer.Deserialize<DashboardReadResult>(Expect.NotNull(
            (await core.Commands.Run("dashboard.read")).ResultJson),
            BaseJson.Options));

        await Assert.That(read.Widgets.Select(static widget => widget.Index)).IsEquivalentTo([0, 2], CollectionOrdering
            .Matching);
        await Assert.That(moved).IsTrue();
        await Assert.That(after.Widgets.Select(static widget => widget.Widget)).IsEquivalentTo([3L, 1L],
            CollectionOrdering.Matching);
        await Assert.That(after.Widgets.Select(static widget => widget.Index)).IsEquivalentTo([1, 2], CollectionOrdering
            .Matching);
    }

    [Test, Property("Card", "TEST-WIDGET-PERSIST-MISSING")]
    public async Task EntryOfMissingPluginIsKeptAcrossSaves()
    {
        using TempFolder folder = new();
        SampleUi.WriteState(folder.Path, """
            {"formatVersion":1,"page":{"id":"welcome","parameters":null},"dashboard":[
            {"widget":1,"type":"sample.counter","share":1.0,"placement":"docked","state":{"value":3}},
            {"widget":2,"type":"testplugins.gauge","share":1.0,"placement":"docked","state":{"needle":42}},
            {"widget":3,"type":"sample.clock","share":1.0,"placement":"docked","state":{"zone":"UTC"}}],"parts":{}}
            """);
        await using (CoreComposition first = await new SampleUi().OpenAsync(folder.Path, StartMode.Web))
        {
            DashboardReadResult read = Expect.NotNull(JsonSerializer.Deserialize<DashboardReadResult>(Expect.NotNull(
                (await first.Commands.Run("dashboard.read")).ResultJson),
                BaseJson.Options));
            await Assert.That(read.Widgets.Count).IsEqualTo(2);
            await Assert.That(read.KeptForMissingPlugins).IsEqualTo(1);
            await Assert.That((await first.Commands.Run("dashboard.move", "{\"widget\":3,\"index\":0}")).Ok).IsTrue();
            first.Parts.Runtime.Ui.File.SaveNow();
            string saved = await File.ReadAllTextAsync(folder.Combine("ui-state.json"));
            await Assert.That(saved).Contains("\"type\":\"testplugins.gauge\"");
            await Assert.That(saved).Contains("{\"needle\":42}");
        }

        await using CoreComposition second = await new SampleUi().OpenAsync(folder.Path, StartMode.Web,
            withGauge: true);
        DashboardReadResult all = Expect.NotNull(JsonSerializer.Deserialize<DashboardReadResult>(Expect.NotNull(
            (await second.Commands.Run("dashboard.read")).ResultJson),
            BaseJson.Options));
        await Assert.That(all.Widgets.Select(static widget => widget.Widget)).IsEquivalentTo([3L, 1L, 2L],
            CollectionOrdering.Matching);
        await Assert.That(all.Widgets.Single(static widget => widget.Type == "testplugins.gauge").State.GetProperty("needle").GetInt32())
            .IsEqualTo(42);
    }

    [Test]
    public async Task MoveCases()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ThreeAsync(folder.Path);
        await Assert.That((await core.Commands.Run("dashboard.move", "{\"widget\":3,\"index\":0}")).Ok).IsTrue();
        await Assert.That(_Order(core)).IsEquivalentTo([3L, 1L, 2L], CollectionOrdering.Matching);
        await Assert.That(Expect.Error(await core.Commands.Run("dashboard.move", "{\"widget\":9,\"index\":0}")).Code).IsEqualTo(CommandErrorCode.NotFound);
        CommandError atCount = Expect.Error(await core.Commands.Run("dashboard.move", "{\"widget\":3,\"index\":3}"));
        await Assert.That(atCount.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(atCount.Message).IsEqualTo("index must be 0 to 2.");
        long version = core.Parts.Runtime.Ui.Dashboard.Part.Version;
        await Assert.That((await core.Commands.Run("dashboard.move", "{\"widget\":3,\"index\":0}")).Ok).IsTrue();
        await Assert.That(core.Parts.Runtime.Ui.Dashboard.Part.Version).IsEqualTo(version);
    }

    [Test]
    public async Task ResizeKeepsSumOfPairAndNeedsNeighbors()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ThreeAsync(folder.Path);
        await Assert.That((await core.Commands.Run("dashboard.resize", "{\"left\":1,\"right\":2,\"leftShare\":0.25}")).Ok).IsTrue();
        IReadOnlyList<DashboardColumn> columns = core.Parts.Runtime.Ui.Dashboard.Part.Value.Columns;
        await Assert.That(columns[0].WidthShare).IsEqualTo(0.5);
        await Assert.That(columns[1].WidthShare).IsEqualTo(1.5);
        CommandError far = Expect.Error(await core.Commands.Run("dashboard.resize", "{\"left\":1,\"right\":3,\"leftShare\":0.5}"));
        await Assert.That(far.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(far.Message).IsEqualTo("Widget 3 is not the right neighbor of widget 1.");
        await Assert.That(Expect.Error(await core.Commands.Run("dashboard.resize", "{\"left\":1,\"right\":2,\"leftShare\":1}")).Code)
            .IsEqualTo(CommandErrorCode.InvalidParameters);
    }

    [Test]
    public async Task SetColorTakesThePaletteAndNoneAndRefusesTheRest()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ThreeAsync(folder.Path);

        // The palette bounds 1 and 10, then none; the read reports the color per widget.
        bool first = (await core.Commands.Run("widget.setColor", "{\"widget\":1,\"color\":1}")).Ok;
        bool last = (await core.Commands.Run("widget.setColor", "{\"widget\":2,\"color\":10}")).Ok;
        DashboardReadResult read = Expect.NotNull(JsonSerializer.Deserialize<DashboardReadResult>(Expect.NotNull(
            (await core.Commands.Run("dashboard.read")).ResultJson),
            BaseJson.Options));
        bool none = (await core.Commands.Run("widget.setColor", "{\"widget\":2,\"color\":null}")).Ok;
        IReadOnlyList<DashboardColumn> columns = core.Parts.Runtime.Ui.Dashboard.Part.Value.Columns;

        // The same color again changes nothing.
        long version = core.Parts.Runtime.Ui.Dashboard.Part.Version;
        bool same = (await core.Commands.Run("widget.setColor", "{\"widget\":1,\"color\":1}")).Ok;
        long versionAfterSame = core.Parts.Runtime.Ui.Dashboard.Part.Version;

        // Outside the palette, and an unknown widget.
        CommandError zero = Expect.Error(await core.Commands.Run("widget.setColor", "{\"widget\":1,\"color\":0}"));
        CommandError eleven = Expect.Error(await core.Commands.Run("widget.setColor", "{\"widget\":1,\"color\":11}"));
        CommandError unknown = Expect.Error(await core.Commands.Run("widget.setColor", "{\"widget\":99,\"color\":2}"));
        bool stateRefused = !core.Parts.Runtime.Ui.Dashboard.TrySetColor(1, 11, out CommandError? stateError);

        await Assert.That(first).IsTrue();
        await Assert.That(last).IsTrue();
        await Assert.That(read.Widgets.Select(static widget => widget.Color)).IsEquivalentTo((int?[])[1, 10, null],
            CollectionOrdering.Matching);
        await Assert.That(none).IsTrue();
        await Assert.That(columns.Select(static column => column.Color)).IsEquivalentTo((int?[])[1, null, null],
            CollectionOrdering.Matching);
        await Assert.That(same).IsTrue();
        await Assert.That(versionAfterSame).IsEqualTo(version);
        await Assert.That(zero.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(zero.Parameter).IsEqualTo("color");
        await Assert.That(zero.Message).IsEqualTo("The color 0 is not in the palette; use 1 to 10, or null for none.");
        await Assert.That(eleven.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(eleven.Parameter).IsEqualTo("color");
        await Assert.That(unknown.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(unknown.Parameter).IsEqualTo("widget");
        await Assert.That(stateRefused).IsTrue();
        await Assert.That(stateError?.Parameter).IsEqualTo("color");
        await Assert.That(core.Parts.Runtime.Ui.Dashboard.Part.Value.Columns[0].Color).IsEqualTo(1);
    }

    [Test]
    public async Task DetachAndReturnStates()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ThreeAsync(folder.Path);
        await Assert.That((await core.Commands.Run("widget.detach", "{\"widget\":2}")).Ok).IsTrue();
        await Assert.That(core.Parts.Runtime.Ui.Dashboard.Part.Value.Columns[1].Placement).IsEqualTo(WidgetPlacement
            .Detached);
        await Assert.That(Expect.Error(await core.Commands.Run("widget.detach", "{\"widget\":2}")).Message).IsEqualTo("Widget 2 is already detached.");
        await Assert.That(Expect.Error(await core.Commands.Run("widget.return", "{\"widget\":1}")).Message).IsEqualTo("Widget 1 is not detached.");
        await Assert.That((await core.Commands.Run("widget.return", "{\"widget\":2}")).Ok).IsTrue();
    }

    [Test]
    public async Task ResetDryRunChangesNothing()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ThreeAsync(folder.Path);
        long version = core.Parts.Runtime.Ui.Dashboard.Part.Version;
        JsonCommandAnswer dry = await core.Commands.Run("dashboard.reset", "{}", CommandOrigin.Mcp, new CommandCallOptions(
            DryRun: true));
        await Assert.That(dry.Ok).IsTrue();
        await Assert.That(core.Parts.Runtime.Ui.Dashboard.Part.Version).IsEqualTo(version);
        await Assert.That((await core.Commands.Run("dashboard.reset", "{}", CommandOrigin.Mcp, new CommandCallOptions(Confirm: true)))
            .Ok).IsTrue();
        await Assert.That(_Order(core).Length).IsEqualTo(0);
    }

    [Test]
    public async Task TwoWindowsMovingAtOnceRunInOrder()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ThreeAsync(folder.Path);
        Task<JsonCommandAnswer> first = core.Commands.Run("dashboard.move", "{\"widget\":3,\"index\":0}", CommandOrigin.Ui);
        Task<JsonCommandAnswer> second = core.Commands.Run("dashboard.move", "{\"widget\":1,\"index\":2}", CommandOrigin.Ui);
        _ = await Task.WhenAll(first, second);
        await Assert.That(_Order(core)).IsEquivalentTo([3L, 2L, 1L], CollectionOrdering.Matching);
    }

    [Test]
    public async Task SaveIsDebouncedAndScheduledByAMove()
    {
        using TempFolder folder = new();
        ManualTimeProvider time = new();
        SampleUi sample = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder =>
        {
            sample.Declare(builder);
            builder.Time = time;
        }, mode: StartMode.Web);
        await TestComposition.AcceptAndLoadAsync(core);
        for (int i = 0; i < 3; i++)
        {
            _ = await WidgetCommandTests.CreateCounter(core);
        }

        string file = folder.Combine("ui-state.json");
        await Assert.That(File.Exists(file)).IsFalse();
        await Assert.That((await core.Commands.Run("dashboard.move", "{\"widget\":3,\"index\":0}")).Ok).IsTrue();
        time.Advance(TimeSpan.FromMilliseconds(999));
        await Assert.That(File.Exists(file)).IsFalse();
        time.Advance(TimeSpan.FromMilliseconds(1));
        await Assert.That(File.Exists(file)).IsTrue();
    }
}
