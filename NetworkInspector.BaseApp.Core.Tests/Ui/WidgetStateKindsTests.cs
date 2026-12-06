// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>Plain and persistent widget types: what the UI state file stores for each, versioned restores, conversions
/// of older
/// states, and refused or throwing restore steps.</summary>
/// <remarks>Host effect: Contained (each test composes the core over its own temporary settings folder).</remarks>
[Category("Slow")] // Slow by design: every test composes the whole core over a temporary settings folder.
public sealed class WidgetStateKindsTests
{
    #region Helpers

    /// <summary>The state of the test counter <c>test.counter</c> in its current version 2.</summary>
    /// <param name="Value">The value.</param>
    public sealed record CountState(long Value);

    /// <summary>The state of the test counter in version 1, which named the member <c>count</c>.</summary>
    /// <param name="Count">The value.</param>
    public sealed record CountStateVersion1(long Count);

    /// <summary>Three widgets: a counter, the widget under test (<c>test.picky</c>), and a second counter.</summary>
    private const string _ThreeWidgets = """
        {"formatVersion":1,"page":{"id":"welcome"},"dashboard":[
        {"widget":1,"type":"sample.counter","share":1.5,"placement":"docked","state":{"value":3},"stateVersion":2},
        {"widget":2,"type":"test.picky","share":1.0,"placement":"docked","state":{"value":5},"stateVersion":1},
        {"widget":3,"type":"sample.counter","share":0.5,"placement":"docked","state":{"value":8},"stateVersion":2}],"parts":{}}
        """;

    /// <summary>A test counter: persistent, version 2; its restore step converts version 1 (<c>{"count":n}</c>), reads
    /// version
    /// 2 strictly, and refuses anything else with <c>not a counter state</c>.</summary>
    /// <param name="id">The type id.</param>
    /// <returns>A new type.</returns>
    internal static PersistentWidgetType<CountState> VersionedCounter(string id) =>
        new(id, LocalText.Fixed("Counter"), 10, new CountState(0), "Test", stateVersion: 2)
        {
            Restore = static stored => stored.Version == 1
                ? _Convert(stored.Json)
                : _Read<CountState>(stored.Json, static state => state),
        };

    /// <summary>Converts a version 1 state of the test counter.</summary>
    /// <param name="json">The stored state.</param>
    /// <returns>The converted state, or a refusal.</returns>
    private static WidgetRestore<CountState> _Convert(string json) =>
        _Read<CountStateVersion1>(json, static old => new CountState(old.Count));

    /// <summary>Reads a stored state strictly and maps it to the current state.</summary>
    /// <typeparam name="TStored">The record of the stored version.</typeparam>
    /// <param name="json">The stored state.</param>
    /// <param name="map">Maps the stored record to the current one.</param>
    /// <returns>The state, or the refusal <c>not a counter state</c>.</returns>
    private static WidgetRestore<CountState> _Read<TStored>(string json, Func<TStored, CountState> map)
        where TStored : class
    {
        TStored? stored;
        try
        {
            stored = JsonSerializer.Deserialize<TStored>(json, BaseJson.Options);
        }
        catch (JsonException)
        {
            stored = null;
        }

        return stored is null
            ? WidgetRestore.Refused<CountState>("not a counter state")
            : WidgetRestore.Ok(map(stored));
    }

    /// <summary>The widget type <c>test.picky</c>: persistent, version 1, with the given restore step.</summary>
    /// <param name="restore">The restore step.</param>
    /// <returns>A new type.</returns>
    private static PersistentWidgetType<CountState> _Picky(Func<StoredWidgetState,
        WidgetRestore<CountState>> restore) =>
        new("test.picky", LocalText.Fixed("Picky"), 10, new CountState(1), "Test", stateVersion: 1) { Restore = restore };

    /// <summary>The dashboard entries of the saved UI state file.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <returns>The entries, in order.</returns>
    private static JsonElement[] _Entries(TempFolder folder)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(folder.Combine("ui-state.json")));
        return [.. document.RootElement.GetProperty("dashboard").EnumerateArray().Select(static entry => entry.Clone())];
    }

    /// <summary>The columns of a composition's dashboard.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The columns.</returns>
    private static IReadOnlyList<DashboardColumn> _Columns(CoreComposition core) => core.Parts.Runtime.Ui.Dashboard.Part
        .Value.Columns;

    /// <summary>Throws when a command was refused.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>A task.</returns>
    private static async Task _Ok(Task<JsonCommandAnswer> answer)
    {
        JsonCommandAnswer done = await answer;
        if (!done.Ok)
        {
            throw new InvalidOperationException(done.Error?.Message);
        }
    }

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-WIDGET-STATE-KINDS")]
    public async Task PersistentCounterReturnsAndThePlainClockStartsFresh()
    {
        using TempFolder folder = new();
        string exported;
        await using (CoreComposition core = await new SampleUi().OpenAsync(folder.Path, StartMode.Web))
        {
            await _Ok(core.Commands.Run("widget.create", "{\"type\":\"sample.counter\",\"state\":{\"value\":7}}"));
            await _Ok(core.Commands.Run("widget.create", "{\"type\":\"sample.clock\",\"state\":{\"zone\":\"Europe/Berlin\"}}"));
            core.Parts.Runtime.Ui.File.SaveNow();
            exported = await LayoutDocumentTests.ExportAsync(core);
        }

        JsonElement[] stored = _Entries(folder);
        using JsonDocument export = JsonDocument.Parse(exported);
        JsonElement[] exportedWidgets = [.. export.RootElement.GetProperty("widgets").EnumerateArray()];
        await using CoreComposition again = await new SampleUi().BuildAsync(folder.Path, StartMode.Web);
        ArgumentOutOfRangeException? unversioned = Assert.Throws<ArgumentOutOfRangeException>(() => _ =
            new PersistentWidgetType<CountState>(
            "test.unversioned", LocalText.Fixed("Unversioned"), 10, new CountState(0), "Test", stateVersion: 0));

        await Assert.That(_Columns(again).Select(static column => column.StateJson))
            .IsEquivalentTo(["{\"value\":7}", "{\"zone\":\"UTC\"}"], CollectionOrdering.Matching);
        await Assert.That(stored[0].GetProperty("state").GetRawText()).IsEqualTo("{\"value\":7}");
        await Assert.That(stored[0].GetProperty("stateVersion").GetInt32()).IsEqualTo(2);
        await Assert.That(stored[1].TryGetProperty("state", out _)).IsFalse().Because("a plain widget's state never reaches the file");
        await Assert.That(stored[1].TryGetProperty("stateVersion", out _)).IsFalse();
        await Assert.That(exportedWidgets[0].GetProperty("state").GetProperty("value").GetInt64()).IsEqualTo(7);
        await Assert.That(exportedWidgets[0].GetProperty("stateVersion").GetInt32()).IsEqualTo(2);
        await Assert.That(exportedWidgets[1].GetProperty("type").GetString()).IsEqualTo("sample.clock");
        await Assert.That(exportedWidgets[1].TryGetProperty("state", out _)).IsFalse().Because("a plain widget's state never reaches an export");
        await Assert.That(exportedWidgets[1].TryGetProperty("stateVersion", out _)).IsFalse();
        await Assert.That(SampleUi.UiWarnings(again).Length).IsEqualTo(0);
        await Assert.That(unversioned?.ParamName).IsEqualTo("stateVersion");
    }

    [Test, Property("Card", "TEST-WIDGET-STATE-OLDER")]
    public async Task OlderStatesAreConvertedNewerRefusedAndPlainStatesDropped()
    {
        using TempFolder folder = new();
        SampleUi.WriteState(folder.Path, """
            {"formatVersion":1,"page":{"id":"welcome"},"dashboard":[
            {"widget":1,"type":"test.counter","share":1.0,"stateVersion":1,"state":{"count":5}},
            {"widget":2,"type":"test.counter","share":1.0,"stateVersion":3,"state":{"value":9}},
            {"widget":3,"type":"test.counter","share":1.0,"state":{"count":4}},
            {"widget":4,"type":"sample.clock","share":1.0,"state":{"zone":"Europe/Berlin"}}],"parts":{}}
            """);
        PersistentWidgetType<CountState> counter = VersionedCounter("test.counter");

        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path, StartMode.Web,
            configure: builder => _ = builder.Widgets.TryAdd(counter, out _));

        await Assert.That(_Columns(core).Select(static column => column.StateJson))
            .IsEquivalentTo(["{\"value\":5}", "{\"value\":0}", "{\"value\":4}", "{\"zone\":\"UTC\"}"], CollectionOrdering.Matching);
        await Assert.That(SampleUi.UiWarnings(core).Select(static warning => warning.Text)).IsEquivalentTo(
            ["The state of widget 2 (test.counter) has version 3; this type reads up to 2. Its default state is used."]);
    }

    [Test, Property("Card", "TEST-WIDGET-STATE-REFUSED")]
    public async Task ARefusedOrThrowingRestoreKeepsTheWidgetWithItsDefaultAndOneWarning()
    {
        (PersistentWidgetType<CountState> Type, string Reason)[] runs =
        [
            (_Picky(static _ => WidgetRestore.Refused<CountState>("the needle is out of range")), "the needle is out of range"),
            (_Picky(static _ => throw new InvalidOperationException("restore broke")), "restore broke"),
        ];

        foreach ((PersistentWidgetType<CountState> picky, string reason) in runs)
        {
            using TempFolder folder = new();
            SampleUi.WriteState(folder.Path, _ThreeWidgets);
            JsonElement[] before = _Entries(folder);

            await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path, StartMode.Web,
                configure: builder => _ = builder.Widgets.TryAdd(picky, out _));
            IReadOnlyList<DashboardColumn> columns = _Columns(core);
            MessageEntry[] warnings = SampleUi.UiWarnings(core);
            core.Parts.Runtime.Ui.File.SaveNow();
            JsonElement[] after = _Entries(folder);

            await Assert.That(columns.Select(static column => column.Widget.Value)).IsEquivalentTo([1L, 2L, 3L],
                CollectionOrdering.Matching);
            await Assert.That(columns[1].TypeId).IsEqualTo("test.picky");
            await Assert.That(columns[1].StateJson).IsEqualTo("{\"value\":1}");
            await Assert.That(warnings.Length).IsEqualTo(1);
            await Assert.That(warnings[0].Text).Contains("widget 2 (test.picky)");
            await Assert.That(warnings[0].Text).Contains(reason);
            foreach (int index in (int[])[0, 2])
            {
                await Assert.That(after[index].GetProperty("state").GetRawText()).IsEqualTo(before[index].GetProperty("state")
                    .GetRawText());
                await Assert.That(after[index].GetProperty("stateVersion").GetInt32()).IsEqualTo(2);
                await Assert.That(after[index].GetProperty("share").GetDouble()).IsEqualTo(before[index].GetProperty("share")
                    .GetDouble());
                await Assert.That(after[index].GetProperty("widget").GetInt64()).IsEqualTo(before[index].GetProperty("widget")
                    .GetInt64());
            }
        }
    }

    #endregion

    #region Code tests

    [Test]
    public async Task RestoreAnswersCarryTheStateOrTheReasonAndRefuseEmptyArguments()
    {
        CountState state = new(4);

        WidgetRestore<CountState> ok = WidgetRestore.Ok(state);
        WidgetRestore<CountState> refused = WidgetRestore.Refused<CountState>("too large");

        await Assert.That(ok.State).IsSameReferenceAs(state);
        await Assert.That(ok.Refusal).IsNull();
        await Assert.That(refused.State).IsNull();
        await Assert.That(refused.Refusal).IsEqualTo("too large");
        await Assert.That(() => WidgetRestore.Ok<CountState>(null!))
            .Throws<ArgumentNullException>(); // Null on purpose: the guard.
        await Assert.That(() => WidgetRestore.Refused<CountState>(string.Empty)).Throws<ArgumentException>();
        await Assert.That(() => WidgetRestore.Refused<CountState>(" ")).Throws<ArgumentException>();
    }

    [Test]
    public async Task PersistentTypeTakesVersionOneAndRefusesANegativeVersion()
    {
        PersistentWidgetType<CountState> first = new("test.first", LocalText.Fixed("First"), 10, new CountState(0), "Test",
            stateVersion: 1);

        ArgumentOutOfRangeException? negative = Assert.Throws<ArgumentOutOfRangeException>(() => _ =
            new PersistentWidgetType<CountState>(
            "test.negative", LocalText.Fixed("Negative"), 10, new CountState(0), "Test", stateVersion: -1));

        await Assert.That(first.StateVersion).IsEqualTo(1);
        await Assert.That(first.Restore).IsNull();
        await Assert.That(first.Export).IsNull();
        await Assert.That(negative?.ParamName).IsEqualTo("stateVersion");
    }

    [Test]
    public async Task WithoutARestoreStepTheCurrentVersionReadsStrictlyAndAnOlderOneIsRefused()
    {
        using TempFolder folder = new();
        SampleUi.WriteState(folder.Path, """
            {"formatVersion":1,"page":{"id":"welcome"},"dashboard":[
            {"widget":1,"type":"test.strict","share":1.0,"stateVersion":2,"state":{"value":6}},
            {"widget":2,"type":"test.strict","share":1.0,"stateVersion":1,"state":{"value":6}},
            {"widget":3,"type":"test.strict","share":1.0,"stateVersion":2,"state":{"value":6,"extra":1}}],"parts":{}}
            """);
        PersistentWidgetType<CountState> strict = new("test.strict", LocalText.Fixed("Strict"), 10, new CountState(0), "Test",
            stateVersion: 2);

        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path, StartMode.Web,
            configure: builder => _ = builder.Widgets.TryAdd(strict, out _));

        await Assert.That(_Columns(core).Select(static column => column.StateJson))
            .IsEquivalentTo(["{\"value\":6}", "{\"value\":0}", "{\"value\":0}"], CollectionOrdering.Matching);
        await Assert.That(SampleUi.UiWarnings(core).Select(static warning => warning.Text)).IsEquivalentTo([
            "The state of widget 2 (test.strict) was refused: version 1 is older than 2, and the type has no restore step. Its default state is used.",
            "The state of widget 3 (test.strict) cannot be read; its default state is used.",
        ], CollectionOrdering.Any);
    }

    [Test]
    public async Task AStateVersionThatIsNoWholeNumberFromOneGivesTheDefaultAndOneWarning()
    {
        // 0, "2", and 2.5 are damage; null reads as 1 like an absent version; a persistent entry without a state takes
        // the default.
        using TempFolder folder = new();
        await using CoreComposition core = await _BuildWithStateAsync(folder, """
            {"formatVersion":1,"page":{"id":"welcome"},"dashboard":[
            {"widget":1,"type":"sample.counter","share":1.0,"stateVersion":0,"state":{"value":1}},
            {"widget":2,"type":"sample.counter","share":1.0,"stateVersion":"2","state":{"value":2}},
            {"widget":3,"type":"sample.counter","share":1.0,"stateVersion":2.5,"state":{"value":3}},
            {"widget":4,"type":"sample.counter","share":1.0,"stateVersion":null,"state":{"value":4}},
            {"widget":5,"type":"sample.counter","share":1.0}],"parts":{}}
            """);

        await Assert.That(_Columns(core).Select(static column => column.StateJson)).IsEquivalentTo(
            ["{\"value\":0}", "{\"value\":0}", "{\"value\":0}", "{\"value\":4}", "{\"value\":0}"], CollectionOrdering.Matching);
        await Assert.That(SampleUi.UiWarnings(core).Select(static warning => warning.Text)).IsEquivalentTo([
            "The state of widget 1 (sample.counter) has no valid state version; its default state is used.",
            "The state of widget 2 (sample.counter) has no valid state version; its default state is used.",
            "The state of widget 3 (sample.counter) has no valid state version; its default state is used.",
        ], CollectionOrdering.Any);
    }

    [Test]
    public async Task ARestoreStepWithoutAnAnswerIsARefusal()
    {
        using TempFolder folder = new();
        SampleUi.WriteState(folder.Path, _ThreeWidgets);
        PersistentWidgetType<CountState> silent = _Picky(static _ => default);

        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path, StartMode.Web,
            configure: builder => _ = builder.Widgets.TryAdd(silent, out _));

        await Assert.That(_Columns(core)[1].StateJson).IsEqualTo("{\"value\":1}");
        await Assert.That(SampleUi.UiWarnings(core).Select(static warning => warning.Text)).IsEquivalentTo(
            ["The state of widget 2 (test.picky) was refused: the restore step returned no state. Its default state is used."]);
    }

    [Test]
    public async Task AColumnOfAMissingTypeKeepsItsStateAndVersionInTheFile()
    {
        // A stored version stays; none is kept as 1, the meaning of a state without one; one that is no whole number
        // from 1 is kept
        // as 0, so it stays unreadable when the type registers.
        using TempFolder folder = new();
        await using CoreComposition core = await _BuildWithStateAsync(folder, """
            {"formatVersion":1,"page":{"id":"welcome"},"dashboard":[
            {"widget":1,"type":"other.unknown","share":1.0,"stateVersion":4,"state":{"a":1}},
            {"widget":2,"type":"other.unknown","share":1.0,"state":{"b":2}},
            {"widget":3,"type":"other.unknown","share":1.0,"stateVersion":"x","state":{"c":3}}],"parts":{}}
            """);

        core.Parts.Runtime.Ui.File.SaveNow();
        JsonElement[] saved = _Entries(folder);

        await Assert.That(saved.Select(static entry => entry.GetProperty("state").GetRawText()))
            .IsEquivalentTo(["{\"a\":1}", "{\"b\":2}", "{\"c\":3}"], CollectionOrdering.Matching);
        await Assert.That(saved.Select(static entry => entry.GetProperty("stateVersion").GetInt32())).IsEquivalentTo([4, 1, 0],
            CollectionOrdering.Matching);
        await Assert.That(SampleUi.UiWarnings(core).Length).IsEqualTo(0);
    }

    [Test]
    public async Task ATypeThatRegistersAfterTheFileWasReadRestoresItsKeptStatesInOnePublish()
    {
        // The plugin's types register at its commit, after the file was read. Then the persistent type converts its
        // older state and
        // refuses one it cannot read (one Warning), a plain type drops its stored state, every widget stays at its
        // place, and the
        // dashboard changes once for all of them.
        using TempFolder folder = new();
        SampleUi.WriteState(folder.Path, """
            {"formatVersion":1,"page":{"id":"welcome"},"dashboard":[
            {"widget":1,"type":"late.persistent","share":1.0,"stateVersion":1,"state":{"count":3}},
            {"widget":2,"type":"late.persistent","share":1.0,"stateVersion":2,"state":{"bogus":1}},
            {"widget":3,"type":"late.plain","share":1.0,"state":{"value":9}},
            {"widget":4,"type":"late.plain","share":1.0}],"parts":{}}
            """);
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds
                .AddBuiltIn<LateWidgetsPlugin>()), mode: StartMode.Web);
        long before = core.Dashboard.Version;

        await TestComposition.AcceptAndLoadAsync(core);
        core.Parts.Runtime.Ui.File.SaveNow();
        JsonElement[] saved = _Entries(folder);

        await Assert.That(_Columns(core).Select(static column => column.StateJson))
            .IsEquivalentTo(["{\"value\":3}", "{\"value\":0}", "{\"value\":0}", "{\"value\":0}"], CollectionOrdering.Matching);
        await Assert.That(_Columns(core).Select(static column => column.Widget.Value)).IsEquivalentTo([1L, 2L, 3L, 4L],
            CollectionOrdering.Matching);
        await Assert.That(core.Dashboard.Version).IsEqualTo(before + 1).Because("one publish for every restored widget");
        await Assert.That(SampleUi.UiWarnings(core).Select(static warning => warning.Text)).IsEquivalentTo(
            ["The state of widget 2 (late.persistent) was refused: not a counter state. Its default state is used."]);
        await Assert.That(saved.Take(2).Select(static entry => entry.GetProperty("stateVersion").GetInt32())).IsEquivalentTo([2, 2],
            CollectionOrdering.Matching);
        await Assert.That(saved.Skip(2).Count(static entry => entry.TryGetProperty("state", out _))).IsEqualTo(0);
    }

    [Test]
    public async Task ALateTypeWithoutKeptStatesChangesNothing()
    {
        // No kept column of the plugin's types: the dashboard keeps its version, no Warning is written, and an agent's
        // call of the
        // command finds nothing to do; the column of a still missing type keeps its text and version.
        using TempFolder folder = new();
        SampleUi.WriteState(folder.Path, """
            {"formatVersion":1,"page":{"id":"welcome"},"dashboard":[
            {"widget":1,"type":"other.unknown","share":1.0,"stateVersion":3,"state":{"a":1}}],"parts":{}}
            """);
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds
                .AddBuiltIn<LateWidgetsPlugin>()), mode: StartMode.Web);
        long before = core.Dashboard.Version;

        await TestComposition.AcceptAndLoadAsync(core);
        JsonCommandAnswer agent = await core.Commands.Run("dashboard.restoreKept", "{}", CommandOrigin.Mcp);
        core.Parts.Runtime.Ui.File.SaveNow();

        await Assert.That(agent.Ok).IsTrue();
        await Assert.That(core.Dashboard.Version).IsEqualTo(before);
        await Assert.That(_Entries(folder)[0].GetProperty("stateVersion").GetInt32()).IsEqualTo(3);
        await Assert.That(SampleUi.UiWarnings(core).Length).IsEqualTo(0);
    }

    /// <summary>Writes a UI state file and composes the sample UI over it in a window mode.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="json">The file content.</param>
    /// <returns>The composition.</returns>
    private static ValueTask<CoreComposition> _BuildWithStateAsync(TempFolder folder, string json)
    {
        SampleUi.WriteState(folder.Path, json);
        return new SampleUi().BuildAsync(folder.Path, StartMode.Web);
    }

    #endregion
}

/// <summary>A test plugin whose widget types register at its commit, after the UI state file was read:
/// <c>late.persistent</c>
/// (persistent, state version 2, converts version 1 <c>{"count":n}</c>) and <c>late.plain</c> (plain).</summary>
[PluginEntry("Test.LateWidgets", "Late Widgets Plugin", "Widget types that register after the UI state file was read.")]
public sealed class LateWidgetsPlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddWidgetType(WidgetStateKindsTests.VersionedCounter("late.persistent"));
        builder.AddWidgetType(new WidgetType<WidgetStateKindsTests.CountState>("late.plain", LocalText.Fixed("Late plain"), 10,
            new WidgetStateKindsTests.CountState(0), "Late Widgets Plugin"));
    }
}
