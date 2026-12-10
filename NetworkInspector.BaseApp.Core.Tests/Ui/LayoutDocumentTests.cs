// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The layout document: <c>dashboard.export</c> writes it without private parts, <c>dashboard.import</c>
/// checks it as untrusted
/// input, restores it tolerantly, and replaces the dashboard in one step, and <c>dashboard.importUndo</c> takes an
/// import back.</summary>
/// <remarks>Host effect: Contained (each test composes the core over its own temporary settings folder; files only in
/// temporary
/// folders).</remarks>
[Category("Slow")] // Slow by design: every test composes the whole core over a temporary settings folder.
public sealed class LayoutDocumentTests
{
    #region Helpers

    /// <summary>The key of the import size limit.</summary>
    private const string _SizeKey = "ui.layoutImportSize";

    /// <summary>The state of the test widget <c>test.private</c>: a value and a path of this machine that its export
    /// leaves out.</summary>
    /// <param name="Value">The value.</param>
    /// <param name="LocalPath">A path of this machine, or null.</param>
    public sealed record PrivateState(long Value, string? LocalPath = null);

    /// <summary>The state of the test widget <c>test.markup</c>: a name the person gave it.</summary>
    /// <param name="Name">The name (any text).</param>
    public sealed record NamedState(string Name);

    /// <summary>A persistent test type whose export leaves out <see cref="PrivateState.LocalPath"/>.</summary>
    /// <returns>A new type.</returns>
    private static PersistentWidgetType<PrivateState> _PrivateType() =>
        new("test.private", LocalText.Fixed("Private"), 10, new PrivateState(0), "Test", stateVersion: 1)
        {
            Export = static state => state with { LocalPath = null },
        };

    /// <summary>A persistent test type whose restore step records every stored text it is given and reads it
    /// strictly.</summary>
    /// <param name="seen">Receives each stored text.</param>
    /// <returns>A new type.</returns>
    private static PersistentWidgetType<NamedState> _MarkupType(List<string> seen) =>
        new("test.markup", LocalText.Fixed("Named"), 10, new NamedState("none"), "Test", stateVersion: 1)
        {
            Restore = stored =>
            {
                lock (seen)
                {
                    seen.Add(stored.Json);
                }

                NamedState? state = JsonSerializer.Deserialize<NamedState>(stored.Json, BaseJson.Options);
                return state is null
                    ? WidgetRestore.Refused<NamedState>("no name")
                    : WidgetRestore.Ok(state);
            },
        };

    /// <summary>A layout document of the test application with the given widget entries.</summary>
    /// <param name="widgets">The entries of the <c>widgets</c> array, without brackets.</param>
    /// <param name="application">The application name.</param>
    /// <returns>The document text.</returns>
    private static string _Doc(string widgets, string application = "Test.Application") =>
        "{\"format\":\"base-app.layout\",\"formatVersion\":1,\"application\":{\"name\":\"" + application + "\",\"version\":\"1.0.0\"},"
        + "\"widgets\":[" + widgets + "]}";

    /// <summary>One widget entry of a document.</summary>
    /// <param name="type">The type id.</param>
    /// <param name="state">The state JSON, or null for none.</param>
    /// <param name="share">The width share as JSON.</param>
    /// <returns>The entry text.</returns>
    private static string _Entry(string type, string? state = null, string share = "1") => state is null
        ? "{\"type\":\"" + type + "\",\"plugin\":null,\"share\":" + share + "}"
        : "{\"type\":\"" + type + "\",\"plugin\":null,\"share\":" + share + ",\"stateVersion\":2,\"state\":" + state + "}";

    /// <summary>The parameters of <c>dashboard.import</c> with a text.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The parameters JSON.</returns>
    private static string _Text(string document) => JsonSerializer.Serialize(new { text = document });

    /// <summary>The parameters of <c>dashboard.import</c> with a path.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The parameters JSON.</returns>
    private static string _Path(string path) => JsonSerializer.Serialize(new { path });

    /// <summary>Runs <c>dashboard.import</c> as an agent with confirm.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="parameters">The parameters JSON.</param>
    /// <returns>The answer.</returns>
    private static Task<JsonCommandAnswer> _Import(CoreComposition core, string parameters) =>
        core.Commands.Run("dashboard.import", parameters, CommandOrigin.Mcp, new CommandCallOptions(Confirm: true));

    /// <summary>The result of an answer that must be OK.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The result object.</returns>
    private static JsonElement _Result(JsonCommandAnswer answer)
    {
        if (!answer.Ok)
        {
            throw new InvalidOperationException(answer.Error?.Message);
        }

        using JsonDocument document = JsonDocument.Parse(Expect.NotNull(answer.ResultJson));
        return document.RootElement.Clone();
    }

    /// <summary>The exported document of <c>dashboard.export</c> without a path, run by an agent.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The document text.</returns>
    internal static async Task<string> ExportAsync(CoreComposition core) =>
        Expect.NotNull(_Result(await core.Commands.Run("dashboard.export", "{}")).GetProperty("document").GetString());

    /// <summary>The columns of a composition's dashboard.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The columns.</returns>
    private static IReadOnlyList<DashboardColumn> _Columns(CoreComposition core) => core.Parts.Runtime.Ui.Dashboard.Part
        .Value.Columns;

    /// <summary>The warnings of an import answer.</summary>
    /// <param name="result">The result object.</param>
    /// <returns>The sentences.</returns>
    private static string[] _Warnings(JsonElement result) =>
        [.. result.GetProperty("warnings").EnumerateArray().Select(static warning => Expect.NotNull(warning.GetString()))];

    /// <summary>Writes a document padded with spaces after its end to exactly <paramref name="bytes"/> bytes.</summary>
    /// <param name="path">The file.</param>
    /// <param name="document">The document (ASCII).</param>
    /// <param name="bytes">The file size.</param>
    private static void _WritePadded(string path, string document, int bytes)
    {
        StringBuilder text = new(document, bytes);
        _ = text.Append(' ', bytes - document.Length);
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
    }

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-WIDGET-LAYOUT-EXPORT-PRIVATE")]
    public async Task TheExportHoldsNoPathProfileUserMachineOrStateOfAPlainWidget()
    {
        // The settings folder and the profile carry marker words; the private widget keeps a path of this machine in
        // its state.
        using TempFolder root = new();
        string settings = root.Combine("QuokkaMarkerFolder");
        string localPath = Path.Combine(settings, "QuokkaMarkerData.bin");
        await using CoreComposition core = await new SampleUi().OpenAsync(settings, StartMode.Web,
            configure: builder => _ = builder.Widgets.TryAdd(_PrivateType(), out _));
        await Assert.That((await core.Commands.Run("profiles.create", "{\"name\":\"wombatmarker\"}")).Ok).IsTrue();
        await Assert.That((await core.Commands.Run("profiles.switch", "{\"name\":\"wombatmarker\"}")).Ok).IsTrue();
        string state = JsonSerializer.Serialize(new { value = 3, localPath });
        await Assert.That((await core.Commands.Run("widget.create", "{\"type\":\"test.private\",\"state\":" + state + "}")).Ok).IsTrue();
        await Assert.That((await core.Commands.Run("widget.create", "{\"type\":\"sample.clock\",\"state\":{\"zone\":\"Europe/Berlin\"}}")).Ok).IsTrue();

        string document = await ExportAsync(core);
        core.Parts.Runtime.Ui.File.SaveNow();
        string stored = File.ReadAllText(Path.Combine(settings, "ui-state.json"));

        // No marker, user, or machine; the base adds nothing beyond the closed member set.
        foreach (string marker in (string[])["QuokkaMarker", "wombatmarker", root.Path, Environment.UserName, Environment.MachineName])
        {
            if (marker.Length >= 3)
            {
                await Assert.That(document.Contains(marker, StringComparison.OrdinalIgnoreCase)).IsFalse().Because(
                    marker);
            }
        }

        await Assert.That(stored).Contains("QuokkaMarkerData.bin").Because("the stored layout keeps the widget's own path");
        using JsonDocument parsed = JsonDocument.Parse(document);
        JsonElement top = parsed.RootElement;
        await Assert.That(top.EnumerateObject().Select(static member => member.Name))
            .IsEquivalentTo(["format", "formatVersion", "application", "widgets"], CollectionOrdering.Matching);
        await Assert.That(top.GetProperty("application").EnumerateObject().Select(static member => member.Name))
            .IsEquivalentTo(["name", "version"], CollectionOrdering.Matching);
        JsonElement[] widgets = [.. top.GetProperty("widgets").EnumerateArray()];
        await Assert.That(widgets.Length).IsEqualTo(2);
        await Assert.That(widgets[0].GetProperty("type").GetString()).IsEqualTo("test.private");
        await Assert.That(widgets[0].GetProperty("state").GetProperty("value").GetInt64()).IsEqualTo(3);
        await Assert.That(widgets[1].GetProperty("type").GetString()).IsEqualTo("sample.clock");
        await Assert.That(widgets[1].TryGetProperty("state", out _)).IsFalse().Because("a plain widget exports no state");
        await Assert.That(widgets[1].TryGetProperty("stateVersion", out _)).IsFalse();
        foreach (JsonElement widget in widgets)
        {
            await Assert.That(widget.EnumerateObject().All(static member => member
                .Name is "type" or "plugin" or "share" or "color" or "stateVersion" or "state"))
                .IsTrue();
        }
    }

    [Test, Property("Card", "TEST-WIDGET-LAYOUT-IMPORT-REFUSED")]
    [NotInParallel] // Measures elapsed time (< 1 s per hostile document); sibling tests stretch wall-clock time.
    public async Task EveryHostileDocumentIsRefusedWithItsReasonInUnderASecondAndChangesNothing()
    {
        using TempFolder settings = new();
        using TempFolder files = new();
        using TempFolder outside = new();
        List<string> seen = [];
        await using CoreComposition core = await new SampleUi().OpenAsync(settings.Path, StartMode.Web,
            overrides: [new RunOverride("access.restrictAgentFiles", "true"), new RunOverride("access.agentReadFolders", JsonSerializer.Serialize(new[] { files.Path }))],
            configure: builder => _ = builder.Widgets.TryAdd(_MarkupType(seen), out _));
        await Assert.That((await core.Commands.Run("widget.create", "{\"type\":\"sample.counter\",\"state\":{\"value\":5}}")).Ok).IsTrue();
        core.Parts.Runtime.Ui.File.SaveNow();
        string storedBefore = File.ReadAllText(settings.Combine("ui-state.json"));
        long version = core.Dashboard.Version;
        LimitDefinition size = BaseAppLimits.All.Single(static definition => definition.Key == _SizeKey);
        const int MiB = 1 << 20;

        // The refused documents: one byte above the limit, not JSON, too deep, no format version, a newer one, another
        // application,
        // more widgets than ui.widgets allows, and an agent's path outside the read folders.
        string oneAbove = files.Combine("above.layout.json");
        _WritePadded(oneAbove, _Doc(_Entry("sample.clock")), MiB + 1);
        string outsidePath = Path.Combine(outside.Path, "team.layout.json");
        File.WriteAllText(outsidePath, _Doc(_Entry("sample.clock")));
        string tooMany = _Doc(string.Join(",", Enumerable.Repeat(_Entry("sample.clock"), 65)));
        (string Parameters, string Expected)[] refused =
        [
            (_Path(oneAbove), size.Format(LimitValue.Of(MiB + 1))),
            (_Text("this is no layout"), "The layout is not valid JSON"),
            (_Text(new string('[', 10_000) + new string(']', 10_000)), "depth of 64"),
            (_Text("{\"format\":\"base-app.layout\",\"application\":{\"name\":\"Test.Application\",\"version\":\"1.0.0\"},\"widgets\":[]}"),
                "The layout has no format version."),
            (_Text(_Doc(string.Empty).Replace("\"formatVersion\":1", "\"formatVersion\":2", StringComparison.Ordinal)),
                "This layout has format version 2; this application reads version 1."),
            (_Text(_Doc(string.Empty, "Other.Application")), "This layout belongs to Other.Application."),
            (_Text(tooMany), "The layout holds 65 widgets"),
            (_Path(outsidePath), "is outside the folders of access.agentReadFolders."),
        ];

        foreach ((string parameters, string expected) in refused)
        {
            Stopwatch watch = Stopwatch.StartNew();
            JsonCommandAnswer answer = await _Import(core, parameters);
            watch.Stop();

            await Assert.That(answer.Ok).IsFalse().Because(expected);
            await Assert.That(Expect.Error(answer).Message).Contains(expected);
            await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(1)).Because(expected);
            await Assert.That(core.Dashboard.Version).IsEqualTo(version).Because(expected);
        }

        await Assert.That(Expect.Error(await _Import(core, _Path(oneAbove))).Message).Contains(_SizeKey);
        await Assert.That(Expect.Error(await _Import(core, _Text(tooMany))).Message).Contains("ui.widgets");
        core.Parts.Runtime.Ui.File.SaveNow();
        await Assert.That(File.ReadAllText(settings.Combine("ui-state.json"))).IsEqualTo(storedBefore);

        // Exactly the limit is read; a bad share and a bad colour become their defaults with one Warning each.
        string atLimit = files.Combine("exact.layout.json");
        _WritePadded(atLimit, _Doc(_Entry("sample.clock")), MiB);
        await Assert.That((await _Import(core, _Path(atLimit))).Ok).IsTrue();
        JsonElement defaults = _Result(await _Import(core, _Text(_Doc("{\"type\":\"sample.clock\",\"plugin\":null,\"share\":-1},"
            + "{\"type\":\"sample.clock\",\"plugin\":null,\"share\":1,\"color\":99}"))));
        await Assert.That(_Columns(core).Select(static column => column.WidthShare)).IsEquivalentTo([1.0, 1.0],
            CollectionOrdering.Matching);
        await Assert.That(_Columns(core).All(static column => column.Color is null)).IsTrue();
        await Assert.That(_Warnings(defaults).Length).IsEqualTo(2);
        await Assert.That(_Warnings(defaults)[0]).Contains("width share");
        await Assert.That(_Warnings(defaults)[1]).Contains("99");

        // Markup in a state is data: the widget's own restore step gets it unchanged, and the dashboard keeps it as
        // text.
        const string Markup = "<img src=x onerror=alert(1)><b>Team</b>";
        string named = JsonSerializer.Serialize(new { name = Markup });
        await Assert.That((await _Import(core, _Text(_Doc("{\"type\":\"test.markup\",\"plugin\":null,\"share\":1,\"stateVersion\":1,\"state\":"
            + named + "}")))).Ok).IsTrue();
        await Assert.That(seen.Count).IsEqualTo(1);
        await Assert.That(JsonSerializer.Deserialize<NamedState>(seen[0], BaseJson.Options)?.Name).IsEqualTo(Markup);
        await Assert.That(JsonSerializer.Deserialize<NamedState>(_Columns(core)[0].StateJson, BaseJson.Options)?.Name)
            .IsEqualTo(Markup);

        // With the limit off the larger document is read.
        using TempFolder offFolder = new();
        await using CoreComposition off = await new SampleUi().OpenAsync(offFolder.Path, StartMode.Web, overrides: [
            new RunOverride(_SizeKey, "off")]);
        await Assert.That((await _Import(off, _Path(oneAbove))).Ok).IsTrue();
    }

    [Test, Property("Card", "TEST-WIDGET-LAYOUT-IMPORT-TOLERANT")]
    public async Task AMissingPluginTypeIsKeptAndARefusedStateDefaultsEachWithAWarning()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, StartMode.Web);
        await Assert.That((await core.Commands.Run("widget.create", "{\"type\":\"sample.clock\"}")).Ok).IsTrue();
        await Assert.That((await core.Commands.Run("widget.create", "{\"type\":\"sample.clock\"}")).Ok).IsTrue();
        string document = _Doc(_Entry("sample.counter", "{\"value\":7}") + ","
            + "{\"type\":\"other.missing\",\"plugin\":\"Colleague.Plugin\",\"share\":1,\"stateVersion\":1,\"state\":{\"a\":1}},"
            + _Entry("sample.counter", "{\"value\":\"x\"}"));
        string[] expected =
        [
            "Widget type other.missing of plugin Colleague.Plugin is not loaded; it is kept and shows when the plugin is loaded.",
            "The state of widget 3 (sample.counter) was refused: not a counter state. Its default state is used.",
        ];
        long version = core.Dashboard.Version;

        // The answer without confirm says beforehand what would change: two go, two come, one cannot be shown.
        JsonElement preview = _Result(await core.Commands.Run("dashboard.import", _Text(document), CommandOrigin.Mcp,
            new CommandCallOptions(DryRun: true)));
        long afterPreview = core.Dashboard.Version;
        JsonElement imported = _Result(await _Import(core, _Text(document)));
        JsonElement read = _Result(await core.Commands.Run("dashboard.read"));

        await Assert.That(afterPreview).IsEqualTo(version);
        await Assert.That(preview.GetProperty("goes").GetInt32()).IsEqualTo(2);
        await Assert.That(preview.GetProperty("comes").GetInt32()).IsEqualTo(2);
        await Assert.That(preview.GetProperty("hidden").GetInt32()).IsEqualTo(1);
        await Assert.That(_Warnings(preview)).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(_Warnings(imported)).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(_Columns(core).Select(static column => column.TypeId))
            .IsEquivalentTo(["sample.counter", "other.missing", "sample.counter"], CollectionOrdering.Matching);
        await Assert.That(_Columns(core).Select(static column => column.StateJson))
            .IsEquivalentTo(["{\"value\":7}", "{\"a\":1}", "{\"value\":0}"], CollectionOrdering.Matching);
        await Assert.That(read.GetProperty("widgets").GetArrayLength()).IsEqualTo(2);
        await Assert.That(read.GetProperty("keptForMissingPlugins").GetInt32()).IsEqualTo(1);
        await Assert.That(SampleUi.UiWarnings(core).Select(static warning => warning.Text)).IsEquivalentTo(expected,
            CollectionOrdering.Any)
            .Because("the import reports its Warnings on the Messages page; the preview does not");
    }

    [Test, Property("Card", "TEST-WIDGET-LAYOUT-IMPORT-TWO")]
    public async Task TwoAgentsImportingAtOnceLeaveOneCompleteLayoutWithNewIds()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, StartMode.Web);
        string first = _Text(_Doc(_Entry("sample.counter", "{\"value\":1}") + "," + _Entry("sample.clock", share: "2")));
        string second = _Text(_Doc(_Entry("sample.clock", share: "3") + "," + _Entry("sample.counter", "{\"value\":2}") + ","
            + _Entry("sample.counter", "{\"value\":3}")));
        string[] firstTypes = ["sample.counter", "sample.clock"];
        string[] secondTypes = ["sample.clock", "sample.counter", "sample.counter"];
        HashSet<long> ids = [];
        int mixed = 0;
        int reused = 0;
        int refused = 0;

        for (int round = 0; round < 100; round++)
        {
            JsonCommandAnswer[] answers = await Task.WhenAll(Task.Run(() => _Import(core, first)), Task.Run(() =>
                _Import(core, second)));
            IReadOnlyList<DashboardColumn> columns = _Columns(core);
            string[] types = [.. columns.Select(static column => column.TypeId)];
            refused += answers.Count(static answer => !answer.Ok);
            if (!types.SequenceEqual(firstTypes) && !types.SequenceEqual(secondTypes))
            {
                mixed++;
            }

            foreach (DashboardColumn column in columns)
            {
                if (!ids.Add(column.Widget.Value))
                {
                    reused++;
                }
            }
        }

        await Assert.That(refused).IsEqualTo(0);
        await Assert.That(mixed).IsEqualTo(0);
        await Assert.That(reused).IsEqualTo(0);
    }

    #endregion

    #region Code tests: export

    [Test]
    public async Task ExportNamesThePluginAndColourAndWritesDetachedAndMissingTypesWithoutPlacementOrState()
    {
        // A plugin's persistent widget (detached, coloured) and a widget of a type no one registered (its stored state
        // cannot pass an
        // export step, so it stays home).
        using TempFolder folder = new();
        SampleUi.WriteState(folder.Path, """
            {"formatVersion":1,"page":{"id":"welcome"},"dashboard":[
            {"widget":1,"type":"late.persistent","share":1.5,"placement":"detached","color":3,"stateVersion":2,"state":{"value":4}},
            {"widget":2,"type":"other.unknown","share":1.0,"stateVersion":1,"state":{"secret":"x"}}],"parts":{}}
            """);
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds
                .AddBuiltIn<LateWidgetsPlugin>()), mode: StartMode.Web);
        await TestComposition.AcceptAndLoadAsync(core);

        using JsonDocument document = JsonDocument.Parse(await ExportAsync(core));
        JsonElement[] widgets = [.. document.RootElement.GetProperty("widgets").EnumerateArray()];

        await Assert.That(document.RootElement.GetProperty("application").GetProperty("name").GetString()).IsEqualTo("Test.Application");
        await Assert.That(document.RootElement.GetProperty("application").GetProperty("version").GetString()).IsEqualTo("1.0.0");
        await Assert.That(widgets[0].EnumerateObject().Select(static member => member.Name))
            .IsEquivalentTo(["type", "plugin", "share", "color", "stateVersion", "state"], CollectionOrdering.Matching);
        await Assert.That(widgets[0].GetProperty("plugin").GetString()).IsEqualTo("Test.LateWidgets");
        await Assert.That(widgets[0].GetProperty("share").GetDouble()).IsEqualTo(1.5);
        await Assert.That(widgets[0].GetProperty("color").GetInt32()).IsEqualTo(3);
        await Assert.That(widgets[0].GetProperty("stateVersion").GetInt32()).IsEqualTo(2);
        await Assert.That(widgets[0].GetProperty("state").GetProperty("value").GetInt64()).IsEqualTo(4);
        await Assert.That(widgets[1].EnumerateObject().Select(static member => member.Name))
            .IsEquivalentTo(["type", "plugin", "share"], CollectionOrdering.Matching);
        await Assert.That(widgets[1].GetProperty("plugin").ValueKind).IsEqualTo(JsonValueKind.Null);
    }

    [Test]
    public async Task AnExportStepThatThrowsOrAnswersNothingRefusesTheExport()
    {
        using TempFolder folder = new();
        PersistentWidgetType<PrivateState> throwing = new("test.throwing", LocalText.Fixed("Throwing"), 10, new PrivateState(0), "Test",
            stateVersion: 1)
        {
            Export = static _ => throw new InvalidOperationException("export broke"),
        };
        PersistentWidgetType<PrivateState> silent = new("test.silent", LocalText.Fixed("Silent"), 10, new PrivateState(0), "Test",
            stateVersion: 1)
        {
            Export = static _ => null!, // Null on purpose: a step that answers no state.
        };
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, configure: builder =>
        {
            _ = builder.Widgets.TryAdd(throwing, out _);
            _ = builder.Widgets.TryAdd(silent, out _);
        });

        long first = WidgetCommandTests.IdOf(await core.Commands.Run("widget.create", "{\"type\":\"test.throwing\"}"));
        CommandError thrown = Expect.Error(await core.Commands.Run("dashboard.export", "{}"));
        _ = await core.Commands.Run("widget.close", Invariant($"{{\"widget\":{first}}}"), CommandOrigin.Mcp, new CommandCallOptions(
            Confirm: true));
        _ = await core.Commands.Run("widget.create", "{\"type\":\"test.silent\"}");
        CommandError nothing = Expect.Error(await core.Commands.Run("dashboard.export", "{}"));

        await Assert.That(thrown.Code).IsEqualTo(CommandErrorCode.Failed);
        await Assert.That(thrown.Message).IsEqualTo("The export step of widget type test.throwing failed: export broke. The layout is not exported.");
        await Assert.That(nothing.Message).IsEqualTo("The export step of widget type test.silent returned no state; the layout is not exported.");
    }

    [Test]
    public async Task AnExportToAFileWritesItWholeAndRefusesRelativeOutsideAndUnwritablePaths()
    {
        using TempFolder settings = new();
        using TempFolder files = new();
        using TempFolder outside = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(settings.Path,
            overrides: [new RunOverride("access.restrictAgentFiles", "true"), new RunOverride("access.agentWriteFolders", JsonSerializer.Serialize(new[] { files.Path }))]);
        _ = await core.Commands.Run("widget.create", "{\"type\":\"sample.counter\",\"state\":{\"value\":9}}");
        string target = files.Combine("team.layout.json");
        string missing = Path.Combine(files.Path, "missing", "team.layout.json");

        JsonElement written = _Result(await core.Commands.Run("dashboard.export", _Path(target)));
        string text = await ExportAsync(core);
        CommandError relative = Expect.Error(await core.Commands.Run("dashboard.export", _Path("team.layout.json")));
        CommandError notAllowed = Expect.Error(await core.Commands.Run("dashboard.export", _Path(Path.Combine(outside.Path, "team.layout.json"))));
        JsonCommandAnswer byPerson = await core.Commands.Run("dashboard.export", _Path(Path.Combine(outside.Path, "person.layout.json")), CommandOrigin
            .Ui);
        CommandError unwritable = Expect.Error(await core.Commands.Run("dashboard.export", _Path(missing)));

        await Assert.That(written.GetProperty("path").GetString()).IsEqualTo(target);
        await Assert.That(written.GetProperty("document").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(written.GetProperty("bytes").GetInt64()).IsEqualTo(new FileInfo(target).Length);
        await Assert.That(written.GetProperty("aboveImportLimit").GetBoolean()).IsFalse();
        await Assert.That(File.ReadAllText(target)).IsEqualTo(text);
        await Assert.That(relative.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(relative.Message).IsEqualTo("team.layout.json is no fully qualified path.");
        await Assert.That(notAllowed.Code).IsEqualTo(CommandErrorCode.NotAllowed);
        await Assert.That(notAllowed.Message).EndsWith("is outside the folders of access.agentWriteFolders.");
        await Assert.That(byPerson.Ok).IsTrue().Because("the person's own window is never restricted");
        await Assert.That(unwritable.Code).IsEqualTo(CommandErrorCode.Failed);
        await Assert.That(unwritable.Message).StartsWith(Invariant($"The layout cannot be written to {missing}:"));
        await Assert.That(File.Exists(missing)).IsFalse();
        await Assert.That(Directory.EnumerateFiles(files.Path, "*.tmp").Any()).IsFalse().Because("a failed write leaves no partial file");
    }

    [Test]
    public async Task AnExportAboveTheImportLimitSaysSoAndAtTheLimitDoesNot()
    {
        using TempFolder folder = new();
        List<string> seen = [];
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, overrides: [new RunOverride(
            _SizeKey, "16KiB")],
            configure: builder => _ = builder.Widgets.TryAdd(_MarkupType(seen), out _));
        _ = await core.Commands.Run("widget.create", "{\"type\":\"test.markup\",\"state\":{\"name\":\"" + new string('n', 20_000) + "\"}}");

        JsonElement large = _Result(await core.Commands.Run("dashboard.export", "{}"));
        _ = await core.Commands.Run("dashboard.reset", "{}", CommandOrigin.Mcp, new CommandCallOptions(Confirm: true));
        JsonElement small = _Result(await core.Commands.Run("dashboard.export", "{}"));

        await Assert.That(large.GetProperty("bytes").GetInt64()).IsGreaterThan(16_384);
        await Assert.That(large.GetProperty("aboveImportLimit").GetBoolean()).IsTrue();
        await Assert.That(small.GetProperty("aboveImportLimit").GetBoolean()).IsFalse();
        await Assert.That(small.GetProperty("bytes").GetInt64()).IsEqualTo(Encoding.UTF8.GetByteCount(Expect.NotNull(small
            .GetProperty("document").GetString())));
    }

    #endregion

    #region Code tests: import

    [Test]
    public async Task BrokenStructuresAreRefusedWithTheirSentenceAndAByteOrderMarkIsRead()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        const string Application = "\"application\":{\"name\":\"Test.Application\",\"version\":\"1.0.0\"}";
        const string Head = "{\"format\":\"base-app.layout\",\"formatVersion\":1," + Application;
        string notUtf8 = folder.Combine("broken.layout.json");
        File.WriteAllBytes(notUtf8, [0x7B, 0xFF, 0x7D]);
        (string Parameters, string Expected)[] cases =
        [
            (_Path(notUtf8), "The layout is not UTF-8 text."),
            (_Text(_Doc(string.Empty) + " x"), "The layout is not valid JSON"),
            (_Text("[]"), "The layout is not a JSON object."),
            (_Text("{\"format\":\"other\",\"formatVersion\":1," + Application + ",\"widgets\":[]}"), "The text is not a layout: its member format is not base-app.layout."),
            (_Text("{\"formatVersion\":1," + Application + ",\"widgets\":[]}"), "The text is not a layout: its member format is not base-app.layout."),
            (_Text(_Doc(string.Empty).Replace("\"formatVersion\":1", "\"formatVersion\":\"1\"", StringComparison.Ordinal)), "The layout has no valid format version."),
            (_Text(_Doc(string.Empty).Replace("\"formatVersion\":1", "\"formatVersion\":0", StringComparison.Ordinal)), "The layout has no valid format version."),
            (_Text(_Doc(string.Empty).Replace("\"formatVersion\":1", "\"formatVersion\":1.5", StringComparison.Ordinal)), "The layout has no valid format version."),
            (_Text(Head + ",\"widgets\":[],\"widgets\":[]}"), "The layout has the member widgets twice."),
            (_Text(Head + ",\"widgets\":[],\"extra\":1}"), "The layout has the unknown member extra."),
            (_Text("{\"format\":\"base-app.layout\",\"formatVersion\":2," + Application + ",\"widgets\":[],\"extra\":1}"),
                "This layout has format version 2; this application reads version 1."),
            (_Text("{\"format\":\"base-app.layout\",\"formatVersion\":1,\"widgets\":[]}"), "The layout names no application."),
            (_Text("{\"format\":\"base-app.layout\",\"formatVersion\":1,\"application\":{\"name\":\"Test.Application\"},\"widgets\":[]}"),
                "The layout names no application."),
            (_Text("{\"format\":\"base-app.layout\",\"formatVersion\":1,\"application\":{\"name\":\"Test.Application\",\"version\":\"1\",\"x\":1},"
                + "\"widgets\":[]}"), "The application of the layout has the unknown, repeated, or invalid member x."),
            (_Text(Head + ",\"widgets\":{}}"), "The layout has no widget list."),
            (_Text(_Doc("1")), "Widget 1 of the layout is not a JSON object."),
            (_Text(_Doc("{\"type\":\"sample.clock\",\"placement\":\"docked\"}")), "Widget 1 of the layout has the unknown member placement."),
            (_Text(_Doc("{\"type\":\"sample.clock\",\"type\":\"sample.clock\"}")), "Widget 1 of the layout has the member type twice."),
        ];
        long version = core.Dashboard.Version;
        List<string> problems = [];

        foreach ((string parameters, string expected) in cases)
        {
            JsonCommandAnswer answer = await _Import(core, parameters);
            if (answer.Ok || answer.Error is not { } error || !error.Message.StartsWith(expected, StringComparison
                .Ordinal)
                || error.Code != CommandErrorCode.InvalidParameters)
            {
                problems.Add(Invariant($"{expected} → {answer.Error?.Message ?? "accepted"}"));
            }
        }

        long afterRefusals = core.Dashboard.Version;
        JsonCommandAnswer marked = await _Import(core, _Text("\uFEFF" + _Doc(_Entry("sample.clock"))));

        await Assert.That(problems).IsEmpty();
        await Assert.That(afterRefusals).IsEqualTo(version);
        await Assert.That(marked.Ok).IsTrue().Because("a text editor's byte order mark is no part of the document");
    }

    [Test]
    public async Task EntriesAreLeftOutOrDefaultedOneWarningEachAndAPlainStateIsDropped()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        string document = _Doc(string.Join(",",
            "{\"type\":\"Bad Type\"}",
            "{\"type\":\"\\uD800\"}",
            "{\"type\":\"sample.clock\",\"plugin\":\"<b>x</b>\"}",
            "{\"type\":\"sample.clock\",\"color\":\"red\"}",
            "{\"type\":\"sample.counter\",\"stateVersion\":\"x\",\"state\":{\"value\":3}}",
            "{\"type\":\"sample.clock\",\"state\":{\"zone\":\"Europe/Berlin\"}}",
            "{\"type\":\"other.gone\",\"state\":{\"a\":1}}",
            "{\"type\":\"sample.clock\"}",
            "{\"type\":\"sample.clock\",\"plugin\":\"Some.Plugin\",\"color\":4,\"share\":2.5}"));

        JsonElement result = _Result(await _Import(core, _Text(document)));
        IReadOnlyList<DashboardColumn> columns = _Columns(core);

        await Assert.That(_Warnings(result)).IsEquivalentTo([
            "Widget 1 of the layout has no valid type; it is left out.",
            "Widget 2 of the layout has no valid type; it is left out.",
            "Widget 3 of the layout names no valid plugin; the plugin is not named.",
            "Widget 4 of the layout has no valid color; it shows without one.",
            "The state of widget 5 (sample.counter) has no valid state version; its default state is used.",
            "Widget type other.gone is not loaded; it is kept and shows when its plugin is loaded.",
        ], CollectionOrdering.Matching);
        await Assert.That(result.GetProperty("comes").GetInt32()).IsEqualTo(6);
        await Assert.That(result.GetProperty("hidden").GetInt32()).IsEqualTo(1);
        await Assert.That(columns.Count).IsEqualTo(7);
        await Assert.That(columns[1].Color).IsNull();
        await Assert.That(columns[2].StateJson).IsEqualTo("{\"value\":0}");
        await Assert.That(columns[3].StateJson).IsEqualTo("{\"zone\":\"UTC\"}").Because("a plain widget's state never travels");
        await Assert.That(columns[4].KeptStateVersion).IsEqualTo(1);
        await Assert.That(columns[4].StateJson).IsEqualTo("{\"a\":1}");
        await Assert.That(columns[5].WidthShare).IsEqualTo(DashboardState.DefaultShare);
        await Assert.That(columns[6].Color).IsEqualTo(4);
        await Assert.That(columns[6].WidthShare).IsEqualTo(2.5);
        await Assert.That(columns.All(static column => column.Placement == WidgetPlacement.Docked && column.Widget.Value
            > 0)).IsTrue();
    }

    [Test]
    public async Task TheWidgetLimitTakesItsCountAndRefusesOneMoreAlsoAtTheChange()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, overrides: [new RunOverride("ui.widgets",
            "3")]);
        string three = _Text(_Doc(string.Join(",", Enumerable.Repeat(_Entry("sample.clock"), 3))));
        string four = _Text(_Doc(string.Join(",", Enumerable.Repeat(_Entry("sample.clock"), 4))));
        DashboardColumn clock = new(default, "sample.clock", 1, WidgetPlacement.Docked, "{\"zone\":\"UTC\"}");
        ImportPlan plan = new(new DashboardLayout([clock, clock, clock, clock]), 0, 4, 0, []);

        JsonCommandAnswer atLimit = await _Import(core, three);
        CommandError above = Expect.Error(await _Import(core, four));
        bool atChange = core.Parts.Runtime.Ui.Dashboard.TryImport(plan, dryRun: true, out _, out _,
            out CommandError? changeError);

        await Assert.That(atLimit.Ok).IsTrue();
        await Assert.That(above.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
        await Assert.That(above.Message).StartsWith("The layout holds 4 widgets. Limit: 3 (setting ui.widgets).");
        await Assert.That(atChange).IsFalse();
        await Assert.That(changeError?.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
    }

    [Test]
    public async Task FileAndTextSourcesAreCheckedBeforeTheyAreRead()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, overrides: [new RunOverride(
            _SizeKey, "16KiB")]);
        string absent = folder.Combine("absent.layout.json");
        string padded = _Doc(_Entry("sample.clock"));
        string large = padded + new string(' ', 16_385 - padded.Length);

        CommandError missing = Expect.Error(await _Import(core, _Path(absent)));
        CommandError relative = Expect.Error(await _Import(core, _Path("team.layout.json")));
        CommandError both = Expect.Error(await _Import(core, JsonSerializer.Serialize(new { path = absent, text =
            padded })));
        CommandError neither = Expect.Error(await _Import(core, "{}"));
        CommandError tooLarge = Expect.Error(await _Import(core, _Text(large)));
        JsonCommandAnswer atLimit = await _Import(core, _Text(large[..^1]));
        CommandError withoutConfirm = Expect.Error(await core.Commands.Run("dashboard.import", _Text(padded)));

        await Assert.That(missing.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(missing.Message).IsEqualTo(Invariant($"The layout file {absent} does not exist."));
        await Assert.That(relative.Message).IsEqualTo("team.layout.json is no fully qualified path.");
        await Assert.That(both.Message).IsEqualTo("Give either path or text.");
        await Assert.That(neither.Message).IsEqualTo("Give either path or text.");
        await Assert.That(tooLarge.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
        await Assert.That(tooLarge.Message).Contains(_SizeKey);
        await Assert.That(atLimit.Ok).IsTrue();
        await Assert.That(withoutConfirm.Message).IsEqualTo("dashboard.import removes data: repeat it with confirm true, or with dryRun true to see what it would do.");
    }

    #endregion

    #region Code tests: undo

    [Test]
    public async Task UndoBringsBackTheReplacedLayoutOnceAndNeverAfterALaterChange()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, StartMode.Web);
        _ = await core.Commands.Run("widget.create", "{\"type\":\"sample.counter\",\"state\":{\"value\":5}}");
        _ = await core.Commands.Run("widget.create", "{\"type\":\"sample.clock\"}");
        DashboardColumn[] before = [.. _Columns(core)];
        string document = _Text(_Doc(_Entry("sample.clock") + "," + _Entry("sample.clock")));

        _ = await core.Commands.Run("dashboard.import", document, CommandOrigin.Mcp, new CommandCallOptions(DryRun: true));
        JsonElement afterPreview = _Result(await core.Commands.Run("dashboard.importUndo"));
        _ = _Result(await _Import(core, document));
        JsonElement undone = _Result(await core.Commands.Run("dashboard.importUndo"));
        DashboardColumn[] restored = [.. _Columns(core)];
        JsonElement again = _Result(await core.Commands.Run("dashboard.importUndo"));
        _ = _Result(await _Import(core, document));
        long moved = _Columns(core)[1].Widget.Value;
        _ = _Result(await core.Commands.Run("dashboard.move", Invariant($"{{\"widget\":{moved},\"index\":0}}")));
        JsonElement afterMove = _Result(await core.Commands.Run("dashboard.importUndo"));

        await Assert.That(afterPreview.GetProperty("undone").GetBoolean()).IsFalse().Because("a dry run changes nothing to undo");
        await Assert.That(undone.GetProperty("undone").GetBoolean()).IsTrue();
        await Assert.That(undone.GetProperty("note").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(restored).IsEquivalentTo(before, CollectionOrdering.Matching).Because("ids, order, shares, colours, and states come back");
        await Assert.That(again.GetProperty("undone").GetBoolean()).IsFalse();
        await Assert.That(again.GetProperty("note").GetString()).IsEqualTo("There is no import to undo.");
        await Assert.That(afterMove.GetProperty("undone").GetBoolean()).IsFalse().Because("an Undo after a later change would restore over that work");
        await Assert.That(_Columns(core)[0].Widget.Value).IsEqualTo(moved);
    }

    [Test]
    public async Task ImportAndUndoCancelTheWidgetPopupsOfTheWidgetsThatGo()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long first = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        long ofFirst = PopupCommandTests.IdOf(await PopupWidgetTests.OpenOn(core, first));
        Task<PopupAnswer> firstOpener = core.Popups.WaitAsync(new PopupId(ofFirst), CancellationToken.None);

        _ = _Result(await _Import(core, _Text(_Doc(_Entry("sample.counter", "{\"value\":1}")))));
        PopupAnswer firstAnswer = await firstOpener.WaitAsync(TimeSpan.FromSeconds(30));
        long imported = _Columns(core)[0].Widget.Value;
        long ofImported = PopupCommandTests.IdOf(await PopupWidgetTests.OpenOn(core, imported));
        Task<PopupAnswer> importedOpener = core.Popups.WaitAsync(new PopupId(ofImported), CancellationToken.None);
        _ = _Result(await core.Commands.Run("dashboard.importUndo"));
        PopupAnswer importedAnswer = await importedOpener.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(firstAnswer.Answered).IsFalse();
        await Assert.That(importedAnswer.Answered).IsFalse();
        await Assert.That(imported).IsGreaterThan(first);
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(0);
    }

    #endregion
}
