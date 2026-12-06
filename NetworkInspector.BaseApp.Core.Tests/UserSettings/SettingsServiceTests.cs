// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.UserSettings;

/// <summary>The settings service: scopes, pending values, apply, discard, restore, rows, and refusals.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core over a temporary settings folder.
public sealed class SettingsServiceTests
{
    #region Cards

    [Test, Property("Card", "TEST-SETTINGS-SCOPES-INSTANCE")]
    public async Task InstanceValuesStayApartAndEndWithTheInstance()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        await TestComposition.AcceptAndLoadAsync(core);
        SettingScopeId one = SettingScopeId.Of(SampleSettings.AddCounter(core, "1"));
        TargetInstanceId twoId = SampleSettings.AddCounter(core, "2");
        SettingScopeId two = SettingScopeId.Of(twoId);

        // Each instance holds its own value.
        await Assert.That(core.Settings.TrySetPending(one, SampleSettings.Step, "5", out _)).IsTrue();
        await Assert.That(core.Settings.TrySetPending(two, SampleSettings.Step, "7", out _)).IsTrue();
        _ = await core.Settings.ApplyAsync(one);
        _ = await core.Settings.ApplyAsync(two);
        await Assert.That(SampleSettings.Row(core, one, SampleSettings.Step).ValueText).IsEqualTo("5");
        await Assert.That(SampleSettings.Row(core, two, SampleSettings.Step).ValueText).IsEqualTo("7");

        // The end of counter:2 ends its scope; counter:1 keeps its value.
        _ = core.Targets.Remove(twoId);
        await Assert.That(SampleSettings.Row(core, one, SampleSettings.Step).ValueText).IsEqualTo("5");
        await Assert.That(core.Settings.Read(new SettingsQuery(two)).Count).IsEqualTo(0);
        await Assert.That(core.Settings.TrySetPending(two, SampleSettings.Step, "3", out string? problem)).IsFalse();
        await Assert.That(problem).IsEqualTo("Scope counter:2 does not exist (the instance has ended).");
        JsonCommandAnswer read = await core.Commands.Run("settings.read", "{\"scope\":\"counter:2\"}");
        await Assert.That(Expect.Error(read).Message).IsEqualTo("Scope counter:2 does not exist (the instance has ended).");

        // A new instance of the same id starts with the default.
        _ = SampleSettings.AddCounter(core, "2");
        await Assert.That(SampleSettings.Row(core, two, SampleSettings.Step).ValueText).IsEqualTo("1");
    }

    [Test, Property("Card", "TEST-SETTINGS-PENDING-SET")]
    public async Task ApplyListsByActivationAndWritesOnlyOnApply()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        string application = Path.Combine(folder.Path, "application");
        int appliedEvents = 0;
        core.Settings.Applied += (_, _) => Interlocked.Increment(ref appliedEvents);

        // Nothing pending: three empty lists, no event.
        ApplyResult none = await core.Settings.ApplyAsync(SettingScopeId.Application);
        await Assert.That(none.Applied.Count + none.WaitingForReset.Count + none.WaitingForRestart.Count).IsEqualTo(0);

        // One pending value: applied.
        string before = SampleSettings.FilesOf(application);
        await Assert.That(core.Settings.TrySetPending(SettingScopeId.Application, "sample.greeting", "Hi", out _)).IsTrue();
        await Assert.That(SampleSettings.FilesOf(application)).IsEqualTo(before);
        ApplyResult one = await core.Settings.ApplyAsync(SettingScopeId.Application);
        await Assert.That(one.Applied).IsEquivalentTo(["sample.greeting"]);

        // Three pending values: one per list, one event.
        appliedEvents = 0;
        _ = core.Settings.TrySetPending(SettingScopeId.Application, "sample.greeting", "Hey", out _);
        _ = core.Settings.TrySetPending(SettingScopeId.Application, "sample.reset", "b", out _);
        _ = core.Settings.TrySetPending(SettingScopeId.Application, "sample.restart", "b", out _);
        ApplyResult three = await core.Settings.ApplyAsync(SettingScopeId.Application);
        await Assert.That(three.Applied).IsEquivalentTo(["sample.greeting"]);
        await Assert.That(three.WaitingForReset).IsEquivalentTo(["sample.reset"]);
        await Assert.That(three.WaitingForRestart).IsEquivalentTo(["sample.restart"]);
        await Assert.That(appliedEvents).IsEqualTo(1);
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Application, "sample.reset").State).IsEqualTo(SettingRowState
            .WaitingForReset);

        // Discard after two edits leaves nothing pending and the files untouched.
        string applied = SampleSettings.FilesOf(application);
        _ = core.Settings.TrySetPending(SettingScopeId.Application, "sample.greeting", "Yo", out _);
        _ = core.Settings.TrySetPending(SettingScopeId.Application, "sample.reset", "c", out _);
        core.Settings.Discard(SettingScopeId.Application);
        await Assert.That(core.Settings.Read(new SettingsQuery(SettingScopeId.Application)).Any(static row => row
            .PendingText is not null)).IsFalse();
        await Assert.That(SampleSettings.FilesOf(application)).IsEqualTo(applied);
    }

    [Test, Property("Card", "TEST-SETTINGS-PENDING-CONCURRENT")]
    public async Task ConcurrentPendingIsNeverTorn()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        string[] themes = ["dark", "light"];
        string[] scales = ["90 %", "100 %", "110 %", "120 %", "130 %", "140 %", "150 %", "160 %", "170 %", "180 %", "190 %", "200 %"];
        HashSet<string?> validThemes = [null, .. themes];
        HashSet<string?> validScales = [null, .. scales];
        int torn = 0;
        using CancellationTokenSource stop = new();

        // Two writers, one reader of the shared pending set.
        Task writeTheme = Task.Run(() =>
        {
            for (int i = 0; i < 1_000; i++)
            {
                _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Theme, themes[i % 2], out _);
            }
        });
        Task writeScale = Task.Run(() =>
        {
            for (int i = 0; i < 1_000; i++)
            {
                _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Scale, scales[i % scales.Length],
                    out _);
            }
        });
        Task read = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                foreach (SettingRow row in core.Settings.Read(new SettingsQuery(SettingScopeId.Profile)))
                {
                    bool valid = row.Key switch
                    {
                        BaseSettings.Theme => validThemes.Contains(row.PendingText),
                        BaseSettings.Scale => validScales.Contains(row.PendingText),
                        _ => true,
                    };
                    if (!valid)
                    {
                        _ = Interlocked.Increment(ref torn);
                    }
                }
            }
        });
        await Task.WhenAll(writeTheme, writeScale);
        await stop.CancelAsync();
        await read;

        await Assert.That(torn).IsEqualTo(0);
        _ = await core.Settings.ApplyAsync(SettingScopeId.Profile);
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Theme).ValueText).IsEqualTo(
            themes[999 % 2]);
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale).ValueText).IsEqualTo(
            scales[999 % scales.Length]);
    }

    [Test, Property("Card", "TEST-SETTINGS-READ-FILTER")]
    public async Task ReadFiltersCombine()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        _ = SampleSettings.AddCounter(core, "1");
        SettingScopeId two = SettingScopeId.Of(SampleSettings.AddCounter(core, "2"));

        await Assert.That(core.Settings.Read(new SettingsQuery(Search: "zzz")).Count).IsEqualTo(0);
        await Assert.That(core.Settings.Read(new SettingsQuery(Key: BaseSettings.Theme)).Count).IsEqualTo(1);
        IReadOnlyList<SettingRow> scale = core.Settings.Read(new SettingsQuery(Group: BaseSettings.AppearanceGroup,
            Search: "scale"));
        await Assert.That(scale.Select(static row => row.Key)).IsEquivalentTo([BaseSettings.Scale]);
        IReadOnlyList<SettingRow> instance = core.Settings.Read(new SettingsQuery(two));
        await Assert.That(instance.Count).IsGreaterThan(0);
        await Assert.That(instance.All(row => row.Scope == two)).IsTrue();
    }

    #endregion

    #region Refusals

    [Test]
    public async Task RefusalNamesKeyValueAndRule()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        string choices = "90 %, 100 %, 110 %, 120 %, 130 %, 140 %, 150 %, 160 %, 170 %, 180 %, 190 %, 200 %";
        (string Key, string Text, string Sentence)[] cases =
        [
            (BaseSettings.Scale, "145", "ui.scale: '145' is refused: the choices are " + choices + "."),
            (BaseSettings.Scale, "abc", "ui.scale: 'abc' is refused: the choices are " + choices + "."),
            (BaseSettings.Theme, "blue", "ui.theme: 'blue' is refused: the choices are dark, light."),
        ];
        foreach ((string key, string text, string sentence) in cases)
        {
            await Assert.That(core.Settings.TrySetPending(SettingScopeId.Profile, key, text, out string? problem))
                .IsFalse();
            await Assert.That(problem).IsEqualTo(sentence);
            SettingRow row = SampleSettings.Row(core, SettingScopeId.Profile, key);
            await Assert.That(row.State).IsEqualTo(SettingRowState.Invalid);
            await Assert.That(row.Problem).IsEqualTo(sentence);
            await Assert.That(row.PendingText).IsNull();
        }
    }

    [Test]
    public async Task UnknownKeySuggests()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        await Assert.That(core.Settings.TrySetPending(SettingScopeId.Application, "sample.greting", "Hi", out string? problem))
            .IsFalse();
        await Assert.That(problem).IsEqualTo("Unknown setting sample.greting. Did you mean sample.greeting?");
        await Assert.That(core.Settings.TrySetPending(SettingScopeId.Application, "zzzzzzzzzzzz", "Hi", out problem)).IsFalse();
        await Assert.That(problem).IsEqualTo("Unknown setting zzzzzzzzzzzz.");
    }

    [Test]
    public async Task LanguageMustBeKnown()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        await Assert.That(core.Settings.TrySetPending(SettingScopeId.Profile, ValueRules.Language, "xx",
            out string? problem)).IsFalse();
        await Assert.That(problem).StartsWith("ui.language: 'xx' is refused: one of the languages ");
        await Assert.That(core.Settings.TrySetPending(SettingScopeId.Profile, ValueRules.Language, "en", out _)).IsTrue();
    }

    [Test]
    [Arguments("90", "90 %")]
    [Arguments("200", "200 %")]
    [Arguments("150 %", "150 %")]
    public async Task ScaleTakesAChoiceByNumberOrName(string text, string pending)
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);

        await Assert.That(core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Scale, text,
            out string? problem)).IsTrue().Because(problem ?? text);
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale).PendingText).IsEqualTo(
            pending);
    }

    [Test]
    public async Task ScaleIsAListOfTwelveStepsAt100ByDefault()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);

        SettingRow row = SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale);

        await Assert.That(row.UiName).IsEqualTo("UI scale");
        await Assert.That(row.Description).IsEqualTo("The size of text and controls in percent.");
        await Assert.That(row.Choices).IsEquivalentTo(
            ["90 %", "100 %", "110 %", "120 %", "130 %", "140 %", "150 %", "160 %", "170 %", "180 %", "190 %", "200 %"], CollectionOrdering.Matching);
        await Assert.That(row.ValueText).IsEqualTo("100 %");
        await Assert.That(core.Settings.View(SettingScopeId.Profile).GetEnumSetting(BaseSettings.Scale)?.Value)
            .IsEqualTo(100UL);
    }

    [Test]
    public async Task UnknownRunOverrideNamesTheCloserScope()
    {
        using TempFolder folder = new();
        CoreBuilder builder = new(new CoreOptions(new ApplicationIdentity("Closer.App", "Closer App", "CloserApp", "1.0.0"), StartMode.NoUi,
            folder.Path, null, [new RunOverride("ui.scal", "120")], null))
        {
            ApplicationInventory = TestInventory.Stream,
        };

        CoreStartResult start = await builder.BuildAsync(CancellationToken.None);

        await Assert.That(start.Composition).IsNull();
        await Assert.That(start.ExitCode).IsEqualTo(2);
        await Assert.That(start.Problem).IsEqualTo("Unknown setting ui.scal. Did you mean ui.scale?");
    }

    [Test]
    public async Task DiscardClearsRefused()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Scale, "abc", out _);
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale).State).IsEqualTo(
            SettingRowState.Invalid);
        core.Settings.Discard(SettingScopeId.Profile);
        SettingRow row = SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale);
        await Assert.That(row.State).IsEqualTo(SettingRowState.Default);
        await Assert.That(row.Problem).IsNull();
    }

    #endregion

    #region Rows and events

    [Test]
    public async Task RestoreDefaultRaisesApplied()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Theme, "light", out _);
        _ = await core.Settings.ApplyAsync(SettingScopeId.Profile);
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Theme).State).IsEqualTo(
            SettingRowState.Stored);
        List<string> keys = [];
        core.Settings.Applied += (_, args) => keys.AddRange(args.ChangedSettings);

        await Assert.That(await core.Settings.RestoreDefaultAsync(SettingScopeId.Profile, BaseSettings.Theme)).IsNull();
        await Assert.That(keys).IsEquivalentTo([BaseSettings.Theme]);
        SettingRow row = SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Theme);
        await Assert.That(row.State).IsEqualTo(SettingRowState.Default);
        await Assert.That(row.ValueText).IsEqualTo("dark");
    }

    [Test]
    public async Task SaveFailureGivesWarning()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path, [new RunOverride(SettingsLimits
            .FolderLockTimeout.Key, "100 ms")]);

        // Another holder of the folder lock makes the save wait for the bound and fail.
        string application = Path.Combine(folder.Path, "application");
        _ = Directory.CreateDirectory(application);
        using (FileStream held = new(Path.Combine(application, ".settings.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite,
            FileShare.None))
        {
            _ = core.Settings.TrySetPending(SettingScopeId.Application, "sample.greeting", "Hi", out _);
            ApplyResult result = await core.Settings.ApplyAsync(SettingScopeId.Application);
            await Assert.That(result.Applied).IsEquivalentTo(["sample.greeting"]);
        }

        MessageEntry[] warnings = [.. core.Messages.Read().Where(static entry => entry.Type == MessageType.Warning
            && entry.Source == "settings")];
        await Assert.That(warnings.Length).IsEqualTo(1);
        await Assert.That(warnings[0].Text).StartsWith("Settings applied for this run but not saved: ");
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Application, "sample.greeting").ValueText).IsEqualTo("Hi");
    }

    [Test]
    public async Task RunOverrideRowIsSetForThisRun()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path, [new RunOverride(BaseSettings
            .Theme, "light")]);
        SettingRow row = SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Theme);
        await Assert.That(row.State).IsEqualTo(SettingRowState.SetForThisRun);
        await Assert.That(row.ValueText).IsEqualTo("light");
    }

    [Test]
    public async Task LimitRowFacts()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        SettingRow row = SampleSettings.Row(core, SettingScopeId.Application, BaseAppLimits.MessagesEntries.Key);
        LimitRowFacts facts = Expect.NotNull(row.Limit);
        await Assert.That(facts.Range).IsEqualTo(BaseAppLimits.MessagesEntries.FormatRange());
        await Assert.That(facts.Default).IsEqualTo(BaseAppLimits.MessagesEntries.Format(BaseAppLimits.MessagesEntries
            .DefaultValue));
        await Assert.That(facts.AllowOff).IsEqualTo(BaseAppLimits.MessagesEntries.AllowOff);
        await Assert.That(facts.OffEffect).IsEqualTo(BaseAppLimits.MessagesEntries.Texts.OffEffect);
        await Assert.That(facts.HelpTexts.Count).IsEqualTo(5);
        await Assert.That(row.Owner).IsEqualTo(SettingsDeclarations.BaseOwner);
    }

    [Test]
    public async Task ScopesListLiveInstances()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        _ = SampleSettings.AddCounter(core, "1");
        TargetInstanceId two = SampleSettings.AddCounter(core, "2");
        await Assert.That(core.Settings.Scopes().Select(static scope => scope.ToString()))
            .IsEquivalentTo(["profile", "application", "counter:1", "counter:2"], CollectionOrdering.Matching);
        _ = core.Targets.Remove(two);
        await Assert.That(core.Settings.Scopes().Select(static scope => scope.ToString()))
            .IsEquivalentTo(["profile", "application", "counter:1"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task VersionAndChangedOnEveryEdit()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        int changed = 0;
        core.Settings.Changed += (_, _) => Interlocked.Increment(ref changed);
        long start = core.Settings.Version;

        _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Theme, "light", out _);
        _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Scale, "abc", out _);
        _ = await core.Settings.ApplyAsync(SettingScopeId.Profile);
        core.Settings.Discard(SettingScopeId.Profile);
        _ = await core.Settings.RestoreDefaultAsync(SettingScopeId.Profile, BaseSettings.Theme);
        _ = SampleSettings.AddCounter(core, "1");

        await Assert.That(core.Settings.Version - start).IsEqualTo(6);
        await Assert.That(changed).IsEqualTo(6);
    }

    #endregion

    #region Choices and their labels

    [Test]
    public async Task LanguageRowListsTheCodesWithTheirNativeNames()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);

        SettingRow row = SampleSettings.Row(core, SettingScopeId.Profile, ValueRules.Language);

        await Assert.That(row.Type).IsEqualTo("String");
        await Assert.That(row.Choices).IsEquivalentTo(["en", "de"], CollectionOrdering.Matching);
        await Assert.That(row.ChoiceLabels).IsEquivalentTo(["English", "Deutsch"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ThemeRowLabelsReadDarkAndLight()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);

        SettingRow row = SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Theme);

        await Assert.That(row.Choices).IsEquivalentTo(["dark", "light"], CollectionOrdering.Matching);
        await Assert.That(row.ChoiceLabels).IsEquivalentTo(["Dark", "Light"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AnotherEnumerationIsLabelledByItsNames()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);

        SettingRow row = SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale);
        IReadOnlyList<string> labels = Expect.NotNull(row.ChoiceLabels);

        await Assert.That(labels).IsEquivalentTo(Expect.NotNull(row.Choices), CollectionOrdering.Matching);
        await Assert.That(labels.Count).IsEqualTo(12);
    }

    [Test]
    public async Task AnOpenValueHasNeitherChoicesNorLabels()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);

        SettingRow row = SampleSettings.Row(core, SettingScopeId.Application, "sample.greeting");

        await Assert.That(row.Choices).IsNull();
        await Assert.That(row.ChoiceLabels).IsNull();
    }

    [Test]
    public async Task SettingsReadCarriesTheLabelsAsUntrustedText()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        await TestComposition.AcceptAndLoadAsync(core);

        JsonCommandAnswer read = await core.Commands.Run("settings.read", "{\"scope\":\"profile\",\"key\":\"ui.language\"}", CommandOrigin.Rest);
        using JsonDocument result = JsonDocument.Parse(Expect.NotNull(read.ResultJson));
        JsonElement row = result.RootElement.GetProperty("rows")[0];
        string[] choices = [.. row.GetProperty("choices").EnumerateArray().Select(static choice => choice.GetString()!)];
        string[] labels = [.. row.GetProperty("choiceLabels").EnumerateArray().Select(static label => label.GetString()!)];
        string[] untrusted = [.. row.GetProperty("untrusted").EnumerateArray().Select(static name => name.GetString()!)];

        await Assert.That(choices).IsEquivalentTo(["en", "de"], CollectionOrdering.Matching);
        await Assert.That(labels).IsEquivalentTo(["English", "Deutsch"], CollectionOrdering.Matching);
        await Assert.That(untrusted).Contains("choiceLabels");
    }

    #endregion

    #region Activation of a row

    [Test]
    [Arguments("sample.greeting", SettingRowActivation.Immediate)]
    [Arguments("sample.reset", SettingRowActivation.Reset)]
    [Arguments("sample.restart", SettingRowActivation.Restart)]
    public async Task RowActivationFollowsTheDeclaration(string key, SettingRowActivation expected)
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);

        SettingRow row = SampleSettings.Row(core, SettingScopeId.Application, key);

        await Assert.That(row.Activation).IsEqualTo(expected);
    }

    [Test]
    public async Task RowActivationStaysWhileAValueWaitsAndAfterItTookEffect()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);

        // Pending, then applied and waiting for the restart: the row keeps the declared activation in every state.
        await Assert.That(core.Settings.TrySetPending(SettingScopeId.Application, "sample.restart", "b", out _)).IsTrue();
        SettingRow pending = SampleSettings.Row(core, SettingScopeId.Application, "sample.restart");
        _ = await core.Settings.ApplyAsync(SettingScopeId.Application);
        SettingRow waiting = SampleSettings.Row(core, SettingScopeId.Application, "sample.restart");

        await Assert.That(pending.State).IsEqualTo(SettingRowState.Edited);
        await Assert.That(pending.Activation).IsEqualTo(SettingRowActivation.Restart);
        await Assert.That(waiting.State).IsEqualTo(SettingRowState.WaitingForRestart);
        await Assert.That(waiting.Activation).IsEqualTo(SettingRowActivation.Restart);
    }

    [Test]
    public async Task SettingsReadNamesTheActivationInCamelCase()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        await TestComposition.AcceptAndLoadAsync(core);

        JsonCommandAnswer read = await core.Commands.Run("settings.read", "{\"scope\":\"application\",\"group\":\"sample\"}", CommandOrigin.Rest);
        using JsonDocument result = JsonDocument.Parse(Expect.NotNull(read.ResultJson));
        Dictionary<string, string> activations = new(StringComparer.Ordinal);
        foreach (JsonElement row in result.RootElement.GetProperty("rows").EnumerateArray())
        {
            activations[row.GetProperty("key").ToString()] = row.GetProperty("activation").ToString();
        }

        string[] untrusted = [.. result.RootElement.GetProperty("rows")[0].GetProperty("untrusted").EnumerateArray().Select(
            static name => name.ToString())];

        await Assert.That(activations["sample.greeting"]).IsEqualTo("immediate");
        await Assert.That(activations["sample.reset"]).IsEqualTo("reset");
        await Assert.That(activations["sample.restart"]).IsEqualTo("restart");
        await Assert.That(untrusted).DoesNotContain("activation");
    }

    #endregion

    #region Kind resets and edit counts

    /// <summary>The parameters of the test reset command.</summary>
    /// <param name="Fail">Whether the reset answers a failure instead of ok.</param>
    public sealed record ResetProbeParameters(bool Fail = false);

    /// <summary>The reset the counter kind declares: targeted at <c>counter</c>, with a dry run.</summary>
    private static CommandDefinition<ResetProbeParameters, Done> _Reset { get; } = new("test.counter.reset", "Resets one counter.", CommandKind.Change,
        targetKind: "counter", supportsDryRun: true);

    /// <summary>Another command targeted at <c>counter</c>: not the kind's reset.</summary>
    private static CommandDefinition<ResetProbeParameters, Done> _Poke { get; } = new("test.counter.poke", "Pokes one counter.", CommandKind.Change,
        targetKind: "counter");

    /// <summary>A counter setting in effect at once.</summary>
    private const string _Step = "counter.step";

    /// <summary>A counter setting in effect after a reset of its counter.</summary>
    private const string _Size = "counter.size";

    /// <summary>A second counter setting in effect after a reset of its counter.</summary>
    private const string _Depth = "counter.depth";

    /// <summary>A counter setting in effect after a restart.</summary>
    private const string _Mode = "counter.mode";

    /// <summary>Declares the target kind <c>counter</c> with its reset <c>test.counter.reset</c>, the command
    /// <c>test.counter.poke</c>,
    /// and the counter scope kind with one setting per activation (two after a reset).</summary>
    /// <param name="builder">The builder.</param>
    private static void _DeclareWithReset(CoreBuilder builder)
    {
        builder.Commands.AddTargetKind("counter", LocalText.Fixed("Counter"), SampleSettings.Owner, resetCommand: _Reset.Name);
        builder.Commands.Add(_Reset, static (parameters, _) => ValueTask.FromResult(parameters.Fail
            ? CommandResult.Fail<Done>(new CommandError(CommandErrorCode.InvalidState, "The counter cannot reset now."))
            : CommandResult.Ok<Done>(new())), SampleSettings.Owner);
        builder.Commands.Add(_Poke, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())), SampleSettings
            .Owner);
        builder.Settings.AddScopeKind("counter", SampleSettings.Owner);
        builder.Settings.Add(SampleSettings.CounterKind, SampleSettings.Owner, static registrar =>
        {
            registrar.RegisterGroup("counter", "Counter", "The counter.");
            _ = registrar.RegisterSetting(Setting.I64(_Step, "Step", "counter", 1, 0, 100, "How much one add adds."));
            _ = registrar.RegisterSetting(Setting.I64(_Size, "Size", "counter", 1, 0, 100, "In effect after a reset.", SettingActivation.SessionReset));
            _ = registrar.RegisterSetting(Setting.I64(_Depth, "Depth", "counter", 1, 0, 100, "In effect after a reset.", SettingActivation.SessionReset));
            _ = registrar.RegisterSetting(Setting.String(_Mode, "Mode", "counter", "a", "In effect after a restart.", SettingActivation.Restart));
        });
    }

    /// <summary>Composes the core with <see cref="_DeclareWithReset"/>, accepts the licenses, and starts
    /// <c>counter:1</c> and
    /// <c>counter:2</c>.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <returns>The composition.</returns>
    private static async Task<CoreComposition> _ComposeWithResetAsync(string folder)
    {
        CoreComposition core = await TestComposition.BuildAsync(folder, _DeclareWithReset);
        await TestComposition.AcceptAndLoadAsync(core);
        _ = SampleSettings.AddCounter(core, "1");
        _ = SampleSettings.AddCounter(core, "2");
        return core;
    }

    /// <summary>Sets and applies one value per key of the counter scope.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="scope">The counter scope.</param>
    /// <param name="keys">The keys; each gets the value <c>7</c> (a number key) or <c>b</c> (the mode).</param>
    /// <returns>A task.</returns>
    private static async Task _ApplyAsync(CoreComposition core, SettingScopeId scope, params string[] keys)
    {
        foreach (string key in keys)
        {
            if (!core.Settings.TrySetPending(scope, key, key == _Mode ? "b" : "7", out string? problem))
            {
                throw new InvalidOperationException(problem);
            }
        }

        _ = await core.Settings.ApplyAsync(scope);
    }

    /// <summary>The state of one row.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <returns>The state.</returns>
    private static SettingRowState _State(CoreComposition core, SettingScopeId scope, string key) => SampleSettings.Row(
        core, scope, key).State;

    [Test]
    public async Task ResetActivatesOnlyTheResetScopesValuesThatWaitForAReset()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeWithResetAsync(folder.Path);
        SettingScopeId one = new("counter", "1");
        SettingScopeId two = new("counter", "2");
        await _ApplyAsync(core, one, _Step, _Size, _Mode);
        await _ApplyAsync(core, two, _Size);
        int changed = 0;
        core.Settings.Changed += (_, _) => Interlocked.Increment(ref changed);

        JsonCommandAnswer reset = await core.Commands.Run(_Reset.Name, "{}", options: new CommandCallOptions(Target: "counter:1"));

        await Assert.That(reset.Ok).IsTrue().Because(reset.Error?.Message ?? string.Empty);
        await Assert.That(_State(core, one, _Size)).IsEqualTo(SettingRowState.Stored);
        await Assert.That(SampleSettings.Row(core, one, _Size).ValueText).IsEqualTo("7");
        await Assert.That(_State(core, one, _Mode)).IsEqualTo(SettingRowState.WaitingForRestart).Because("a restart value waits for a restart");
        await Assert.That(_State(core, one, _Step)).IsEqualTo(SettingRowState.Stored);
        await Assert.That(_State(core, two, _Size)).IsEqualTo(SettingRowState.WaitingForReset).Because("counter 2 was not reset");
        await Assert.That(changed).IsEqualTo(1);
    }

    [Test]
    public async Task FailedResetDryRunAndAnotherCommandActivateNothing()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeWithResetAsync(folder.Path);
        SettingScopeId one = new("counter", "1");
        await _ApplyAsync(core, one, _Size);
        CommandCallOptions target = new(Target: "counter:1");

        JsonCommandAnswer failed = await core.Commands.Run(_Reset.Name, "{\"fail\":true}", options: target);
        JsonCommandAnswer dryRun = await core.Commands.Run(_Reset.Name, "{}", options: target with { DryRun = true });
        JsonCommandAnswer poke = await core.Commands.Run(_Poke.Name, "{}", options: target);

        await Assert.That(Expect.Error(failed).Message).IsEqualTo("The counter cannot reset now.");
        await Assert.That(dryRun.Ok).IsTrue();
        await Assert.That(poke.Ok).IsTrue();
        await Assert.That(_State(core, one, _Size)).IsEqualTo(SettingRowState.WaitingForReset);
    }

    [Test]
    public async Task ActivateResetCountsAndRaisesChangedOnlyWhenAValueTookEffect()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeWithResetAsync(folder.Path);
        SettingScopeId one = new("counter", "1");
        await _ApplyAsync(core, one, _Size, _Depth, _Mode);
        int changed = 0;
        core.Settings.Changed += (_, _) => Interlocked.Increment(ref changed);

        int first = core.Settings.ActivateReset(one);
        int second = core.Settings.ActivateReset(one);
        int missing = core.Settings.ActivateReset(new SettingScopeId("counter", "9"));

        await Assert.That(first).IsEqualTo(2);
        await Assert.That(second).IsEqualTo(0);
        await Assert.That(missing).IsEqualTo(0);
        await Assert.That(changed).IsEqualTo(1);
        await Assert.That(_State(core, one, _Depth)).IsEqualTo(SettingRowState.Stored);
        await Assert.That(_State(core, one, _Mode)).IsEqualTo(SettingRowState.WaitingForRestart);
    }

    [Test]
    public async Task ConcurrentActivationsReleaseEachWaitingValueOnce()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeWithResetAsync(folder.Path);
        SettingScopeId one = new("counter", "1");
        await _ApplyAsync(core, one, _Size, _Depth);
        int changed = 0;
        core.Settings.Changed += (_, _) => Interlocked.Increment(ref changed);
        int released = 0;

        // No barrier: a blocking start would wait for pool threads; Parallel.For runs the calls at once on the threads
        // it has.
        _ = Parallel.For(0, 8, _ => Interlocked.Add(ref released, core.Settings.ActivateReset(one)));

        await Assert.That(released).IsEqualTo(2).Because("each waiting value is released by exactly one activation");
        await Assert.That(changed).IsGreaterThanOrEqualTo(1);
        await Assert.That(changed).IsLessThanOrEqualTo(2);
    }

    [Test]
    public async Task EditedCountCountsThePendingValuesOfOneScope()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeWithResetAsync(folder.Path);
        SettingScopeId one = new("counter", "1");
        SettingScopeId two = new("counter", "2");
        int none = core.Settings.EditedCount(one);

        _ = core.Settings.TrySetPending(one, _Step, "3", out _);
        int single = core.Settings.EditedCount(one);
        _ = core.Settings.TrySetPending(one, _Size, "4", out _);
        _ = core.Settings.TrySetPending(one, _Depth, "nope", out _);
        int pair = core.Settings.EditedCount(one);
        int other = core.Settings.EditedCount(two);
        _ = await core.Settings.ApplyAsync(one);
        int applied = core.Settings.EditedCount(one);
        int missing = core.Settings.EditedCount(new SettingScopeId("counter", "9"));

        await Assert.That(none).IsEqualTo(0);
        await Assert.That(single).IsEqualTo(1);
        await Assert.That(pair).IsEqualTo(2).Because("a refused text is no pending value");
        await Assert.That(other).IsEqualTo(0);
        await Assert.That(applied).IsEqualTo(0);
        await Assert.That(missing).IsEqualTo(0);
    }

    #endregion
}
