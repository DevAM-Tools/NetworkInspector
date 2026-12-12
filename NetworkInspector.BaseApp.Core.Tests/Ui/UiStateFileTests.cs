// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The UI state file: hostile and damaged content, its size limit, modes, and saves.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core over a temporary settings folder.
public sealed class UiStateFileTests
{
    #region Helpers

    /// <summary>A valid file with one counter and the jobs page.</summary>
    private const string _Valid = """
        {"formatVersion":1,"page":{"id":"jobs","parameters":null},"dashboard":[
        {"widget":5,"type":"sample.counter","share":1.0,"placement":"docked","state":{"value":7}}],"parts":{"sample.filter":{"filter":"abc"}}}
        """;

    /// <summary>The kept copy of a damaged file.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <returns>The path.</returns>
    private static string _Damaged(TempFolder folder) => folder.Combine("ui-state.json.damaged");

    /// <summary>Restores a file in a window-mode composition.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="json">The file content, or null for no file.</param>
    /// <param name="overrides">The run overrides.</param>
    /// <returns>The composition.</returns>
    private static ValueTask<CoreComposition> _RestoreAsync(TempFolder folder, string? json,
        IReadOnlyList<RunOverride>? overrides = null)
    {
        if (json is not null)
        {
            SampleUi.WriteState(folder.Path, json);
        }

        return new SampleUi().BuildAsync(folder.Path, StartMode.Web, overrides);
    }

    /// <summary>A valid file of exactly <paramref name="bytes"/> bytes: the filter part is padded.</summary>
    /// <param name="bytes">The size.</param>
    /// <returns>The content.</returns>
    private static string _ValidOfSize(int bytes)
    {
        const string head = "{\"formatVersion\":1,\"page\":{\"id\":\"jobs\",\"parameters\":null},\"dashboard\":[],\"parts\":{\"sample.filter\":{\"filter\":\"";
        const string tail = "\"}}}";
        return head + new string('x', bytes - head.Length - tail.Length) + tail;
    }

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-APP-UI-STATE-HOSTILE")]
    public async Task HostileFilesGiveDefaultsOrEntryDefaults()
    {
        // Entry level: an unknown page, an unknown widget type, and a share of -1 each give one Warning and keep the
        // rest.
        using (TempFolder folder = new())
        {
            await using CoreComposition core = await _RestoreAsync(folder, """
                {"formatVersion":1,"page":{"id":"nowhere"},"dashboard":[
                {"widget":1,"type":"sample.counter","share":-1,"state":{"value":1}},
                {"widget":2,"type":"other.unknown","share":1.0,"state":{"a":1}}],"parts":{}}
                """);
            await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo(core.Pages.StartPage);
            IReadOnlyList<DashboardColumn> columns = core.Parts.Runtime.Ui.Dashboard.Part.Value.Columns;
            await Assert.That(columns.Count).IsEqualTo(2);
            await Assert.That(columns[0].WidthShare).IsEqualTo(DashboardState.DefaultShare);
            await Assert.That(columns[1].TypeId).IsEqualTo("other.unknown");
            await Assert.That(SampleUi.UiWarnings(core).Length).IsEqualTo(2);
            await Assert.That(File.Exists(_Damaged(folder))).IsFalse();
        }

        // Structural damage: 10,000 levels deep, no object; each gives defaults, one Warning, and the kept copy.
        string deep = new string('[', 10_000) + new string(']', 10_000);
        foreach (string content in new[] { deep, "[1,2,3]" })
        {
            using TempFolder folder = new();
            await using CoreComposition core = await _RestoreAsync(folder, content);
            await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo(BasePages.WelcomeId);
            await Assert.That(core.Parts.Runtime.Ui.Dashboard.Part.Value.Columns.Count).IsEqualTo(0);
            await Assert.That(SampleUi.UiWarnings(core).Length).IsEqualTo(1);
            await Assert.That(await File.ReadAllTextAsync(_Damaged(folder))).IsEqualTo(content);
        }
    }

    [Test, Property("Card", "TEST-APP-LIMIT-STATE-FILE")]
    public async Task StateFileSizeAtOverAndOff()
    {
        RunOverride[] limit = [new RunOverride(BaseAppLimits.UiStateFileSize.Key, "64 KiB")];
        using (TempFolder at = new())
        {
            await using CoreComposition core = await _RestoreAsync(at, _ValidOfSize(65_536), limit);
            await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo("jobs");
            await Assert.That(SampleUi.UiWarnings(core).Length).IsEqualTo(0);
        }

        using (TempFolder over = new())
        {
            await using CoreComposition core = await _RestoreAsync(over, _ValidOfSize(65_537), limit);
            await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo(BasePages.WelcomeId);
            MessageEntry[] warnings = SampleUi.UiWarnings(core);
            await Assert.That(warnings.Length).IsEqualTo(1);
            await Assert.That(warnings[0].Text).Contains(BaseAppLimits.UiStateFileSize.Key);
            await Assert.That(warnings[0].Text).Contains("64 KiB");
            await Assert.That(File.Exists(_Damaged(over))).IsTrue();
        }

        using TempFolder off = new();
        RunOverride[] unboundedLimit = [new RunOverride(BaseAppLimits.UiStateFileSize.Key, "off")];
        await using CoreComposition unbounded = await _RestoreAsync(off, _ValidOfSize(5 * 1_024 * 1_024),
            unboundedLimit);
        await Assert.That(unbounded.Pages.OpenPage.Value.Id).IsEqualTo("jobs");
    }

    [Test, Property("Card", "TEST-WIDGET-PERSIST-DAMAGED")]
    public async Task BadEntriesAreLeftOutOrDefaulted()
    {
        using (TempFolder folder = new())
        {
            await using CoreComposition core = await _RestoreAsync(folder, """
                {"formatVersion":1,"page":{"id":"welcome"},"dashboard":[
                {"widget":1,"type":"sample.counter","share":1.0,"state":{"value":1}},
                {"widget":2,"share":1.0,"state":{}},
                {"widget":3,"type":"sample.clock","share":"abc","state":{"zone":"UTC"}}],"parts":{}}
                """);
            IReadOnlyList<DashboardColumn> columns = core.Parts.Runtime.Ui.Dashboard.Part.Value.Columns;
            await Assert.That(columns.Select(static column => column.TypeId)).IsEquivalentTo(["sample.counter", "sample.clock"],
                CollectionOrdering.Matching);
            await Assert.That(columns[1].WidthShare).IsEqualTo(DashboardState.DefaultShare);
            await Assert.That(SampleUi.UiWarnings(core).Any(static warning => warning.Text.StartsWith("Dashboard entry 2 ",
                StringComparison.Ordinal))).IsTrue();
        }

        using TempFolder cut = new();
        string content = _Valid[..(_Valid.Length / 2)];
        await using CoreComposition damaged = await _RestoreAsync(cut, content);
        await Assert.That(damaged.Parts.Runtime.Ui.Dashboard.Part.Value.Columns.Count).IsEqualTo(0);
        await Assert.That(SampleUi.UiWarnings(damaged).Length).IsEqualTo(1);
        await Assert.That(await File.ReadAllTextAsync(_Damaged(cut))).IsEqualTo(content);
    }

    #endregion

    #region Code tests

    [Test]
    public async Task ValidFileRestoresPageDashboardAndParts()
    {
        using TempFolder folder = new();
        SampleUi sample = new();
        SampleUi.WriteState(folder.Path, _Valid);
        await using CoreComposition core = await sample.BuildAsync(folder.Path, StartMode.Web);
        await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo("jobs");
        await Assert.That(core.Parts.Runtime.Ui.Dashboard.Part.Value.Columns.Single().StateJson).IsEqualTo("{\"value\":7}");
        await Assert.That(Expect.NotNull(sample.Filter).Value.Filter).IsEqualTo("abc");
        await TestComposition.AcceptAndLoadAsync(core);
        await Assert.That(WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core))).IsEqualTo(6);
    }

    [Test]
    public async Task MissingFileGivesDefaults()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _RestoreAsync(folder, null);
        await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo(BasePages.WelcomeId);
        await Assert.That(SampleUi.UiWarnings(core).Length).IsEqualTo(0);
    }

    [Test]
    public async Task SavedAliasPageRestoresAboutAtItsLicensesPartWithoutAWarning()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _RestoreAsync(folder,
            """{"formatVersion":1,"page":{"id":"licenses","parameters":{"part":"other"}},"dashboard":[],"parts":{}}""");

        await Assert.That(core.Pages.OpenPage.Value).IsEqualTo(new PageRef(BasePages.AboutId, "{\"part\":\"licenses\"}"))
            .Because("the alias's own parameters win over stored ones");
        await Assert.That(SampleUi.UiWarnings(core).Length).IsEqualTo(0);
    }

    [Test]
    public async Task UnknownFormatVersionIsDamaged()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _RestoreAsync(folder, """{"formatVersion":2,"page":{"id":"jobs"}}""");
        await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo(BasePages.WelcomeId);
        await Assert.That(File.Exists(_Damaged(folder))).IsTrue();
    }

    [Test]
    public async Task AppPartThatDoesNotReadKeepsInitial()
    {
        using TempFolder folder = new();
        SampleUi sample = new();
        SampleUi.WriteState(folder.Path, """{"formatVersion":1,"parts":{"sample.filter":[1,2]}}""");
        await using CoreComposition core = await sample.BuildAsync(folder.Path, StartMode.Web);
        await Assert.That(Expect.NotNull(sample.Filter).Value.Filter).IsEqualTo(string.Empty);
        await Assert.That(SampleUi.UiWarnings(core).Single().Text).Contains("sample.filter");
    }

    [Test]
    public async Task ToolAndNoUiModesNeitherRestoreNorWrite()
    {
        foreach (StartMode mode in new[] { StartMode.Tool, StartMode.NoUi })
        {
            using TempFolder folder = new();
            SampleUi.WriteState(folder.Path, _Valid);
            byte[] before = await File.ReadAllBytesAsync(folder.Combine("ui-state.json"));
            await using (CoreComposition core = await new SampleUi().OpenAsync(folder.Path, mode))
            {
                await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo(BasePages.WelcomeId);
                _ = await core.Commands.Run("ui.navigate", "{\"page\":\"messages\"}");
            }

            await Assert.That(await File.ReadAllBytesAsync(folder.Combine("ui-state.json"))).IsEquivalentTo(before);

            using TempFolder empty = new();
            await using (CoreComposition core = await new SampleUi().OpenAsync(empty.Path, mode))
            {
                _ = await core.Commands.Run("ui.navigate", "{\"page\":\"messages\"}");
            }

            await Assert.That(File.Exists(empty.Combine("ui-state.json"))).IsFalse();
        }
    }

    [Test]
    public async Task ColorRestoresInThePaletteAndElseAsNoneWithOneWarning()
    {
        // Absent, null, 1, 10: no Warning; 0, 11, "x", 2.5: none with one Warning each, the entry itself stays.
        using TempFolder folder = new();
        await using CoreComposition core = await _RestoreAsync(folder, """
            {"formatVersion":1,"page":{"id":"welcome"},"dashboard":[
            {"widget":1,"type":"sample.counter","share":1.0,"state":{"value":1}},
            {"widget":2,"type":"sample.counter","share":1.0,"color":null,"state":{"value":1}},
            {"widget":3,"type":"sample.counter","share":1.0,"color":1,"state":{"value":1}},
            {"widget":4,"type":"sample.counter","share":1.0,"color":10,"state":{"value":1}},
            {"widget":5,"type":"sample.counter","share":1.0,"color":0,"state":{"value":1}},
            {"widget":6,"type":"sample.counter","share":1.0,"color":11,"state":{"value":1}},
            {"widget":7,"type":"sample.counter","share":1.0,"color":"x","state":{"value":1}},
            {"widget":8,"type":"sample.counter","share":1.0,"color":2.5,"state":{"value":1}}],"parts":{}}
            """);
        IReadOnlyList<DashboardColumn> columns = core.Parts.Runtime.Ui.Dashboard.Part.Value.Columns;
        string[] warnings = [.. SampleUi.UiWarnings(core).Select(static warning => warning.Text)];

        await Assert.That(columns.Select(static column => column.Color)).IsEquivalentTo((int?[])[null, null, 1, 10,
            null, null, null, null],
            CollectionOrdering.Matching);
        await Assert.That(warnings).IsEquivalentTo([
            "Widget 5: stored color 0 is not in the palette; shown without color.",
            "Widget 6: stored color 11 is not in the palette; shown without color.",
            "Widget 7 of the UI state has no valid color; it shows without one.",
            "Widget 8 of the UI state has no valid color; it shows without one.",
        ], CollectionOrdering.Any);
    }

    [Test]
    public async Task ColorIsWrittenOnlyWhenSetAndReturnsAfterARestart()
    {
        using TempFolder folder = new();
        await using (CoreComposition core = await new SampleUi().OpenAsync(folder.Path, StartMode.Web))
        {
            _ = await WidgetCommandTests.CreateCounter(core);
            _ = await WidgetCommandTests.CreateCounter(core);
            await Assert.That((await core.Commands.Run("widget.setColor", "{\"widget\":1,\"color\":3}")).Ok).IsTrue();
            core.Parts.Runtime.Ui.File.SaveNow();
            string saved = await File.ReadAllTextAsync(folder.Combine("ui-state.json"));
            await Assert.That(saved).Contains("\"placement\":\"docked\",\"color\":3,");
            await Assert.That(saved.Split("\"color\"").Length - 1).IsEqualTo(1);
        }

        await using CoreComposition again = await new SampleUi().BuildAsync(folder.Path, StartMode.Web);
        await Assert.That(again.Parts.Runtime.Ui.Dashboard.Part.Value.Columns.Select(static column => column.Color))
            .IsEquivalentTo((int?[])[3, null],
            CollectionOrdering.Matching);
        await Assert.That(SampleUi.UiWarnings(again).Length).IsEqualTo(0);
    }

    [Test]
    public async Task DetailsSharesOfTwoPagesAreWrittenInOrdinalOrderAndReturnAfterARestart()
    {
        using TempFolder folder = new();
        await using (CoreComposition core = await new SampleUi().OpenAsync(folder.Path, StartMode.Web))
        {
            await Assert.That((await core.Commands.Run("ui.details.resize", "{\"page\":\"messages\",\"share\":0.5}")).Ok).IsTrue();
            await Assert.That((await core.Commands.Run("ui.details.resize", "{\"page\":\"jobs\",\"share\":0.25}")).Ok).IsTrue();
            core.Parts.Runtime.Ui.File.SaveNow();
            await Assert.That(await File.ReadAllTextAsync(folder.Combine("ui-state.json"))).Contains("\"detailsShares\":{\"jobs\":0.25,\"messages\":0.5},");
        }

        await using CoreComposition again = await new SampleUi().BuildAsync(folder.Path, StartMode.Web);
        DetailsShares shares = again.Parts.Runtime.Ui.Details.Part.Value;

        await Assert.That(shares.ByPage.Count).IsEqualTo(2);
        await Assert.That(shares.ShareOf("messages")).IsEqualTo(0.5);
        await Assert.That(shares.ShareOf("jobs")).IsEqualTo(0.25);
        await Assert.That(SampleUi.UiWarnings(again).Length).IsEqualTo(0);
    }

    [Test]
    public async Task BadDetailsShareEntriesGiveOneWarningEachAndTheDefault()
    {
        // Out of range, not a number, and a key longer than 256: each left out with one Warning; the valid entries
        // stay.
        using TempFolder folder = new();
        string longKey = new('k', 257);
        await using CoreComposition core = await _RestoreAsync(folder, Invariant($$$"""
            {"formatVersion":1,"page":{"id":"welcome"},"dashboard":[],
            "detailsShares":{"messages":0.5,"jobs":2,"plugins":"x","{{{longKey}}}":0.4,"commands":0.15},"parts":{}}
            """));
        DetailsShares shares = core.Parts.Runtime.Ui.Details.Part.Value;
        string[] warnings = [.. SampleUi.UiWarnings(core).Select(static warning => warning.Text)];

        await Assert.That(shares.ByPage.Keys).IsEquivalentTo(["messages", "commands"], CollectionOrdering.Any);
        await Assert.That(shares.ShareOf("messages")).IsEqualTo(0.5);
        await Assert.That(shares.ShareOf("commands")).IsEqualTo(0.15);
        await Assert.That(shares.ShareOf("jobs")).IsEqualTo(DetailsShareRules.Default);
        await Assert.That(warnings).IsEquivalentTo([
            "The details share of page jobs in the UI state is not a number from 0.15 to 0.85; the default is used.",
            "The details share of page plugins in the UI state is not a number from 0.15 to 0.85; the default is used.",
            Invariant($"The details share of page {new string('k', 64)} in the UI state is not a number from 0.15 to 0.85; the default is used."),
        ], CollectionOrdering.Any);
    }

    [Test]
    [Arguments("")]
    [Arguments(",\"detailsShares\":{}")]
    public async Task FileWithoutDetailsSharesOrWithAnEmptyObjectReadsNoShare(string detailsShares)
    {
        using TempFolder folder = new();

        await using CoreComposition core = await _RestoreAsync(folder, """{"formatVersion":1,"page":{"id":"jobs"},"dashboard":[]""" + detailsShares + "}");

        await Assert.That(core.Parts.Runtime.Ui.Details.Part.Value.ByPage.Count).IsEqualTo(0);
        await Assert.That(core.Parts.Runtime.Ui.Details.Part.Value.ShareOf("jobs")).IsEqualTo(DetailsShareRules.Default);
        await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo("jobs");
        await Assert.That(SampleUi.UiWarnings(core).Length).IsEqualTo(0);
    }

    [Test]
    public async Task DetailsSharesThatAreNoObjectGiveOneWarningAndNoShare()
    {
        using TempFolder folder = new();

        await using CoreComposition core = await _RestoreAsync(folder, """{"formatVersion":1,"page":{"id":"jobs"},"detailsShares":[0.5]}""");

        await Assert.That(core.Parts.Runtime.Ui.Details.Part.Value).IsSameReferenceAs(DetailsShares.Empty);
        await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo("jobs");
        await Assert.That(SampleUi.UiWarnings(core).Select(static warning => warning.Text))
            .IsEquivalentTo(["The details shares of the UI state are not an object; the default shares are used."]);
    }

    [Test]
    public async Task WindowModesSaveAtDispose()
    {
        using TempFolder folder = new();
        await using (CoreComposition core = await new SampleUi().OpenAsync(folder.Path, StartMode.Desktop))
        {
            _ = await core.Commands.Run("ui.navigate", "{\"page\":\"messages\"}");
        }

        await Assert.That(await File.ReadAllTextAsync(folder.Combine("ui-state.json"))).Contains("\"id\":\"messages\"");
    }

    [Test]
    public async Task SaveFailureGivesOneWarning()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, StartMode.Web);

        // A folder in the place of the file makes every move fail.
        _ = Directory.CreateDirectory(folder.Combine("ui-state.json"));
        core.Parts.Runtime.Ui.File.SaveNow();
        core.Parts.Runtime.Ui.File.SaveNow();
        await Assert.That(SampleUi.UiWarnings(core).Count(static warning => warning.Text.StartsWith("The UI state cannot be saved", StringComparison
            .Ordinal)))
            .IsEqualTo(1);
    }

    [Test]
    public async Task APartThatCannotBeWrittenGivesOneWarningAndNoTemporaryFile()
    {
        using TempFolder folder = new();
        SampleUi sample = new();
        ExplodingPart part = new();
        await using CoreComposition core = await sample.BuildAsync(folder.Path, StartMode.Web,
            configure: builder => _ = builder.UiState.AddPart("sample.exploding", part, SampleUi.Owner));
        await TestComposition.AcceptAndLoadAsync(core);

        // A part that fails while it is written: the save must report it instead of ending the process from the timer
        // thread.
        part.Explode = true;
        core.Parts.Runtime.Ui.File.SaveNow();
        core.Parts.Runtime.Ui.File.SaveNow();

        await Assert.That(SampleUi.UiWarnings(core).Count(static warning => warning.Text.StartsWith("The UI state cannot be saved", StringComparison
            .Ordinal)))
            .IsEqualTo(1);
        await Assert.That(Directory.GetFiles(folder.Path, "ui-state.json.*.tmp").Length).IsEqualTo(0);
    }

    [Test]
    public async Task StaleTemporaryFilesAreDeletedSilentlyAtAWindowStart()
    {
        using TempFolder folder = new();
        await File.WriteAllTextAsync(folder.Combine("ui-state.json.0a1b.tmp"), "{\"formatVersion\":1,\"page\"");
        await File.WriteAllTextAsync(folder.Combine("ui-state.json.2c3d.tmp"), string.Empty);
        await File.WriteAllTextAsync(folder.Combine("other.tmp"), "kept");

        await using CoreComposition core = await _RestoreAsync(folder, _Valid);

        await Assert.That(Directory.GetFiles(folder.Path, "ui-state.json.*.tmp")).IsEmpty();
        await Assert.That(File.Exists(folder.Combine("other.tmp"))).IsTrue();
        await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo("jobs");
        await Assert.That(SampleUi.UiWarnings(core)).IsEmpty();
    }

    [Test]
    public async Task StartWithoutAWindowLeavesTemporaryFiles()
    {
        using TempFolder folder = new();
        await File.WriteAllTextAsync(folder.Combine("ui-state.json.0a1b.tmp"), string.Empty);

        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path, StartMode.NoUi);

        await Assert.That(File.Exists(folder.Combine("ui-state.json.0a1b.tmp"))).IsTrue();
    }

    [Test, Property("Card", "TEST-APP-UI-STATE-SAVED")]
    public async Task OlderTimerSaveCannotOverwriteFinalShutdownState()
    {
        using TempFolder folder = new();
        ManualTimeProvider time = new();
        using ManualResetEventSlim enteredFirst = new(false);
        using ManualResetEventSlim releaseFirst = new(false);
        int saves = 0;

        CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder =>
        {
            new SampleUi().Declare(builder);
            builder.Time = time;
        }, mode: StartMode.Web);
        await TestComposition.AcceptAndLoadAsync(core);

        _ = await WidgetCommandTests.CreateCounter(core);
        UiStateFile file = core.Parts.Runtime.Ui.File;
        file.BeforeMove = () =>
        {
            if (Interlocked.Increment(ref saves) == 1)
            {
                enteredFirst.Set();
                _ = releaseFirst.Wait(TimeSpan.FromSeconds(10));
            }
        };

        // Fire the first timer save on a background thread so it pauses at BeforeMove with 1 widget.
        Task firstTimer = Task.Run(() => time.Advance(TimeSpan.FromSeconds(1)));
        await Assert.That(await Task.Run(() => enteredFirst.Wait(TimeSpan.FromSeconds(10)))).IsTrue();

        // While the first save is paused, add a second widget and start shutdown.
        _ = await WidgetCommandTests.CreateCounter(core);
        Task shutdown = core.DisposeAsync().AsTask();

        // Give shutdown a moment to reach CloseAsync, then release the first save.
        await Task.Delay(50);
        releaseFirst.Set();
        await firstTimer.WaitAsync(TimeSpan.FromSeconds(10));
        await shutdown.WaitAsync(TimeSpan.FromSeconds(10));

        await using CoreComposition restored = await new SampleUi().BuildAsync(folder.Path, StartMode.Web);
        await Assert.That(restored.Dashboard.Value.Columns.Count).IsEqualTo(2);
    }

    [Test, Property("Card", "TEST-APP-UI-STATE-SAVED")]
    public async Task OverlappingTimerSavesLeaveNewestSnapshot()
    {
        using TempFolder folder = new();
        using ManualResetEventSlim enteredFirst = new(false);
        using ManualResetEventSlim releaseFirst = new(false);
        int saves = 0;

        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, StartMode.Web);
        _ = await WidgetCommandTests.CreateCounter(core);
        UiStateFile file = core.Parts.Runtime.Ui.File;
        file.BeforeMove = () =>
        {
            if (Interlocked.Increment(ref saves) == 1)
            {
                enteredFirst.Set();
                _ = releaseFirst.Wait(TimeSpan.FromSeconds(10));
            }
        };

        Task firstSave = Task.Run(file.SaveNow);
        await Assert.That(await Task.Run(() => enteredFirst.Wait(TimeSpan.FromSeconds(10)))).IsTrue();

        _ = await WidgetCommandTests.CreateCounter(core);
        Task secondSave = Task.Run(file.SaveNow);
        await Task.Delay(50);
        releaseFirst.Set();
        await Task.WhenAll(firstSave, secondSave).WaitAsync(TimeSpan.FromSeconds(10));
        file.BeforeMove = null;

        await using CoreComposition restored = await new SampleUi().BuildAsync(folder.Path, StartMode.Web);
        await Assert.That(restored.Dashboard.Value.Columns.Count).IsEqualTo(2);
    }

    [Test, Property("Card", "TEST-APP-LIMIT-STATE-FILE")]
    public async Task RestoreHandlesShortGrowingAndUnreadableStreamsViaSingleHandle()
    {
        using TempFolder folder = new();
        byte[] validBytes = Encoding.UTF8.GetBytes(_Valid);

        // Short read (EOF before declared Length): one Warning, defaults kept.
        await _AssertStreamFallbackAsync(folder.Combine("short"),
            new SyntheticLengthStream(validBytes, declaredLength: validBytes.Length + 10, extraTrailingByte: false),
            "cannot be read");

        // Growing file (trailing byte after declared Length): one Warning, defaults kept.
        await _AssertStreamFallbackAsync(folder.Combine("growing"),
            new SyntheticLengthStream(validBytes, declaredLength: validBytes.Length - 1, extraTrailingByte: true),
            "grew while it was read");

        // Unreadable stream (IOException on open): one Warning, defaults kept.
        await _AssertStreamFallbackAsync(folder.Combine("unreadable"), null, "cannot be read",
            openFactory: static _ => throw new IOException("locked by another process"));
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [Property("Card", "TEST-WIDGET-NO-PERSIST")]
    public async Task DisabledLayoutPersistenceSkipsDashboardRestoreAndSave(bool withPlugins)
    {
        using TempFolder folder = new();
        ManualTimeProvider clock = new();
        DashboardLayout defaultLayout = new([
            new DashboardColumn(new WidgetId(1), "sample.clock", 1.0, WidgetPlacement.Docked, "{\"zone\":\"UTC\"}"),
        ]);
        SampleUi.WriteState(folder.Path, """
            {"formatVersion":1,"page":{"id":"jobs","parameters":null},"dashboard":[
            {"widget":1,"type":"sample.counter","share":1.0,"state":{"value":7}},
            {"widget":2,"type":"other.missing","share":1.0,"state":{"x":1}},
            {"widget":3,"share":-1,"state":{}}],
            "detailsShares":{"messages":0.5},"parts":{"sample.filter":{"filter":"abc"}}}
            """);

        Action<CoreBuilder> configure = builder =>
        {
            builder.Time = clock;
            builder.Widgets.DefaultLayout = defaultLayout;
            builder.Widgets.DisableLayoutPersistence();
            if (withPlugins)
            {
                TestComposition.WithTestKindOnly(builder);
            }
        };

        await using (CoreComposition core = await new SampleUi().BuildAsync(folder.Path, StartMode.Web,
            configure: configure))
        {
            await TestComposition.AcceptAndLoadAsync(core);
            await Assert.That(core.IsLayoutPersistenceEnabled).IsFalse();
            await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo("jobs");
            await Assert.That(core.DetailsShares.Value.ShareOf("messages")).IsEqualTo(0.5);
            await Assert.That(core.Dashboard.Value.Columns.Count).IsEqualTo(1);
            await Assert.That(core.Dashboard.Value.Columns[0].TypeId).IsEqualTo("sample.clock");
            await Assert.That(SampleUi.UiWarnings(core).Length).IsEqualTo(0);

            // Live persistent widget mutations schedule no UI state save even past the 1 s debounce.
            JsonCommandAnswer created = await core.Commands.Run("widget.create",
                "{\"type\":\"sample.counter\",\"state\":{\"value\":42}}");
            await Assert.That(created.Ok).IsTrue();
            long counterId = WidgetCommandTests.IdOf(created);
            await Assert.That((await core.Commands.Run("widget.setColor",
                Invariant($"{{\"widget\":{counterId},\"color\":3}}"))).Ok).IsTrue();
            await Assert.That((await core.Commands.Run("dashboard.move",
                Invariant($"{{\"widget\":{counterId},\"index\":0}}"))).Ok).IsTrue();
            await Assert.That((await core.Commands.Run("dashboard.resize",
                Invariant($"{{\"left\":{counterId},\"right\":1,\"leftShare\":0.6}}"))).Ok).IsTrue();

            int savesBeforeAdvance = 0;
            core.Parts.Runtime.Ui.File.BeforeMove = () => Interlocked.Increment(ref savesBeforeAdvance);
            clock.Advance(TimeSpan.FromSeconds(2));
            await Assert.That(savesBeforeAdvance).IsEqualTo(0);
            core.Parts.Runtime.Ui.File.BeforeMove = null;

            foreach (string omitted in new[] { "dashboard.export", "dashboard.import", "dashboard.importUndo",
                "dashboard.restoreKept", "dashboard.reset" })
            {
                CommandError error = Expect.Error(await core.Commands.Run(omitted));
                await Assert.That(error.Code).IsEqualTo(CommandErrorCode.UnknownCommand);
            }

            await Assert.That(core.Parts.ApplicationSettings.GetSetting(BaseAppLimits.UiLayoutImportSize.Key)).IsNull();
        }

        string saved = await File.ReadAllTextAsync(folder.Combine("ui-state.json"));
        await Assert.That(saved).Contains("\"id\":\"jobs\"");
        await Assert.That(saved).Contains("\"messages\":0.5");
        await Assert.That(saved).DoesNotContain("\"dashboard\"");
        await Assert.That(saved).DoesNotContain("sample.counter");

        // Next start shows the default dashboard again with zero dashboard warnings.
        await using CoreComposition restarted = await new SampleUi().BuildAsync(folder.Path, StartMode.Web,
            configure: configure);
        await Assert.That(restarted.Pages.OpenPage.Value.Id).IsEqualTo("jobs");
        await Assert.That(restarted.DetailsShares.Value.ShareOf("messages")).IsEqualTo(0.5);
        await Assert.That(restarted.Dashboard.Value.Columns.Count).IsEqualTo(1);
        await Assert.That(restarted.Dashboard.Value.Columns[0].TypeId).IsEqualTo("sample.clock");
        await Assert.That(SampleUi.UiWarnings(restarted).Length).IsEqualTo(0);
    }

    /// <summary>Exercises <see cref="UiStateFile.Restore"/> directly against a synthetic stream seam.</summary>
    /// <param name="path">The settings folder.</param>
    /// <param name="stream">The stream to return, or null when <paramref name="openFactory"/> throws.</param>
    /// <param name="expectedWarning">Text expected in the emitted Warning.</param>
    /// <param name="openFactory">Optional custom open delegate.</param>
    /// <returns>A task.</returns>
    private static async Task _AssertStreamFallbackAsync(string path, Stream? stream, string expectedWarning,
        Func<string, Stream>? openFactory = null)
    {
        _ = Directory.CreateDirectory(path);
        UiStateStore store = new(TimeProvider.System);
        PageRegistry pages = new(store);
        _ = pages.TryFreeze(out _);
        WidgetRegistry widgets = new();
        DashboardState dashboard = new(store, widgets, TestLimits.Live(BaseAppLimits.UiWidgets),
            TestLimits.Live(BaseAppLimits.UiLayoutImportSize));
        DetailsSharesState details = new(store);
        MessageHub messages = new(TimeProvider.System, TestLimits.Live(BaseAppLimits.MessagesEntries),
            TestLimits.Live(BaseAppLimits.MessagesTextSize), null);
        store.AttachMessages(messages);
        store.Freeze();
        UiStateFile file = new(path, StartMode.Web, store, pages, dashboard, details,
            TestLimits.Live(BaseAppLimits.UiStateFileSize), messages, TimeProvider.System)
        {
            OpenRead = openFactory ?? (_ => stream!),
        };

        file.Restore();

        await Assert.That(pages.OpenPage.Value.Id).IsEqualTo(pages.StartPage);
        await Assert.That(dashboard.Part.Value.Columns.Count).IsEqualTo(0);
        MessageEntry[] warnings = [.. messages.Read().Where(static entry => entry.Type == MessageType.Warning)];
        await Assert.That(warnings.Length).IsEqualTo(1);
        await Assert.That(warnings[0].Text).Contains(expectedWarning);
    }

    /// <summary>A read-only stream reporting a controlled <see cref="Length"/> to test short and growing
    /// reads.</summary>
    /// <param name="data">The readable bytes.</param>
    /// <param name="declaredLength">The length returned by <see cref="Length"/>.</param>
    /// <param name="extraTrailingByte">Whether reads past <paramref name="declaredLength"/> still yield
    /// bytes.</param>
    private sealed class SyntheticLengthStream(byte[] data, long declaredLength, bool extraTrailingByte) : Stream
    {
        private int _Position;

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => declaredLength;

        public override long Position
        {
            get => _Position;
            set => _Position = (int)value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int limit = extraTrailingByte ? data.Length : Math.Min(data.Length, (int)declaredLength);
            int remaining = Math.Max(0, limit - _Position);
            int take = Math.Min(count, remaining);
            if (take > 0)
            {
                Array.Copy(data, _Position, buffer, offset, take);
                _Position += take;
            }

            return take;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    #endregion
}

/// <summary>An application part whose value throws while it is written once <see cref="Explode"/> is set: a converter
/// fault
/// that only shows at save time, after the part was registered.</summary>
public sealed class ExplodingPart
{
    /// <summary>Makes the next write throw; not written itself.</summary>
    [JsonIgnore]
    public bool Explode { get; set; }

    /// <summary>The written value; throws while <see cref="Explode"/> is set.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Explode"/> is set.</exception>
    public int Value => Explode
        ? throw new InvalidOperationException("part broke")
        : 1;
}
