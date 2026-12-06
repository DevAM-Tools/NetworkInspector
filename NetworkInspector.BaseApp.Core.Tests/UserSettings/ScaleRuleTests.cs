// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.UserSettings;

/// <summary>The UI scale rule: 90 to 200 in steps of 10, on the command, the pending value, and a damaged stored
/// value.</summary>
public sealed class ScaleRuleTests
{
    #region Rule

    [Test]
    public async Task ChoicesAreTwelveStepsFrom90To200()
    {
        IReadOnlyList<(string Name, ulong Value)> choices = ScaleRule.Choices;

        await Assert.That(choices.Count).IsEqualTo(12);
        await Assert.That(choices[0]).IsEqualTo(("90 %", 90UL));
        await Assert.That(choices[1]).IsEqualTo(("100 %", 100UL));
        await Assert.That(choices[11]).IsEqualTo(("200 %", 200UL));
    }

    [Test]
    [Arguments(89L, false)]
    [Arguments(90L, true)]
    [Arguments(95L, false)]
    [Arguments(200L, true)]
    [Arguments(201L, false)]
    [Arguments(210L, false)]
    [Arguments(-90L, false)]
    public async Task IsAllowedOnlyForTheChoices(long percent, bool allowed) =>
        await Assert.That(ScaleRule.IsAllowed(percent)).IsEqualTo(allowed);

    [Test]
    public async Task RefusalClipsTheEchoedText()
    {
        string sent = new('9', 100);

        string refusal = ScaleRule.Refusal(sent);

        await Assert.That(refusal).IsEqualTo("ui.scale: '" + new string('9', 64) + "' is not allowed. Use 90 to 200 in steps of 10.");
    }

    [Test]
    [Arguments("120", true, 120L)]
    [Arguments("90", true, 90L)]
    [Arguments("125", false, 0L)]
    [Arguments("\"120\"", false, 0L)]
    [Arguments("1.5", false, 0L)]
    [Arguments("120.0", false, 0L)]
    [Arguments("null", false, 0L)]
    [Arguments("99999999999999999999", false, 0L)]
    [Arguments("[120]", false, 0L)]
    public async Task TryReadTakesOnlyAWholeNumberThatIsAChoice(string json, bool read, long expected)
    {
        using JsonDocument document = JsonDocument.Parse(json);

        bool ok = ScaleRule.TryRead(document.RootElement, out long percent);

        await Assert.That(ok).IsEqualTo(read);
        if (read)
        {
            await Assert.That(percent).IsEqualTo(expected);
        }
    }

    [Test]
    public async Task TryReadRefusesAMissingValue() =>
        await Assert.That(ScaleRule.TryRead(default, out _)).IsFalse();

    #endregion

    #region Command and settings

    [Test]
    public async Task SetAnswersTheAppearanceAndStateShowsTheScale()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        int fresh = await _StateScaleAsync(core);

        JsonCommandAnswer answer = await core.Commands.Run("ui.scale.set", "{\"value\":150}", CommandOrigin.Ui);

        await Assert.That(fresh).IsEqualTo(100);
        await Assert.That(answer.ResultJson).IsEqualTo("{\"theme\":\"dark\",\"scale\":150,\"language\":\"en\"}");
        await Assert.That(await _StateScaleAsync(core)).IsEqualTo(150);
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale).ValueText).IsEqualTo("150 %");
    }

    [Test]
    public async Task SetAppliesOnlyTheScale()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Theme, "light", out _);

        JsonCommandAnswer answer = await core.Commands.Run("ui.scale.set", "{\"value\":120}", CommandOrigin.Ui);

        await Assert.That(answer.Ok).IsTrue();
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Theme).PendingText).IsEqualTo(
            "light");
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale).PendingText).IsNull();
    }

    [Test]
    [Arguments("{\"value\":1.5}", "ui.scale: '1.5' is not allowed. Use 90 to 200 in steps of 10.", "value")]
    [Arguments("{\"value\":null}", "ui.scale: 'null' is not allowed. Use 90 to 200 in steps of 10.", "value")]
    [Arguments("{\"value\":\"120 %\"}", "ui.scale: '120 %' is not allowed. Use 90 to 200 in steps of 10.", "value")]
    [Arguments("{}", "Missing required parameter 'value'.", "value")]
    public async Task SetRefusesBeforeAnythingIsPending(string json, string message, string parameter)
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);

        CommandError error = Expect.Error(await core.Commands.Run("ui.scale.set", json, CommandOrigin.Ui));

        await Assert.That(error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(error.Message).IsEqualTo(message);
        await Assert.That(error.Parameter).IsEqualTo(parameter);
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale).PendingText).IsNull();
    }

    [Test]
    public async Task SetWithAnUninitializedValueIsACallerBug()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);

        await Assert.That(async () => await core.Commands.RunAsync(UiCommands.SetScale, new AppearanceScaleParameters(
            default),
            CommandOrigin.Ui, new(), CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale).PendingText).IsNull();
    }

    [Test, Property("Card", "TEST-SETTINGS-PROBLEMS-VALUE")]
    public async Task RefusalsNameKeyValueAndRule()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        (string Key, string Text, string Rule)[] cases =
        [
            (BaseSettings.Scale, "210 %", "the choices are 90 %, 100 %, 110 %, 120 %, 130 %, 140 %, 150 %, 160 %, 170 %, 180 %, 190 %, 200 %"),
            (BaseSettings.Scale, "125", "the choices are 90 %, 100 %, 110 %, 120 %, 130 %, 140 %, 150 %, 160 %, 170 %, 180 %, 190 %, 200 %"),
            (BaseSettings.Scale, "abc", "the choices are 90 %, 100 %, 110 %, 120 %, 130 %, 140 %, 150 %, 160 %, 170 %, 180 %, 190 %, 200 %"),
            (BaseSettings.Theme, "blue", "the choices are dark, light"),
        ];
        foreach ((string key, string text, string rule) in cases)
        {
            await Assert.That(core.Settings.TrySetPending(SettingScopeId.Profile, key, text, out string? problem))
                .IsFalse();
            await Assert.That(problem).Contains(key);
            await Assert.That(problem).Contains(text);
            await Assert.That(problem).Contains(rule);
            await Assert.That(core.Settings.Read(new SettingsQuery(SettingScopeId.Profile)).Any(static row => row
                .PendingText is not null)).IsFalse();
        }
    }

    [Test]
    [Property("Card", "TEST-UI-SCALE-RANGE")]
    [Category("Slow")] // Slow by design: composes the core three times.
    public async Task SetRefusesOffStepAndRangeAndDamagedFileFallsBack()
    {
        using TempFolder folder = new();
        await using (CoreComposition core = await SampleSettings.BuildAsync(folder.Path))
        {
            // The JSON value an agent sends and, for a refusal, the text the sentence echoes.
            (string Json, string? Refused)[] cases = [("90", null), ("200", null), ("80", "80"), ("210", "210"), ("125", "125"), ("\"abc\"", "abc")];
            foreach ((string json, string? refused) in cases)
            {
                JsonCommandAnswer answer = await core.Commands.Run("ui.scale.set", "{\"value\":" + json + "}", CommandOrigin.Ui);

                await Assert.That(answer.Ok).IsEqualTo(refused is null).Because(json + " → " + (answer.Error?.Message
                    ?? answer.ResultJson));
                if (refused is not null)
                {
                    CommandError error = Expect.Error(answer);
                    await Assert.That(error.Code).IsEqualTo(CommandErrorCode.InvalidParameters).Because(json);
                    await Assert.That(error.Message).IsEqualTo(Invariant($"ui.scale: '{refused}' is not allowed. Use 90 to 200 in steps of 10."));
                    await Assert.That(await _StateScaleAsync(core)).IsEqualTo(200).Because(json);
                }
            }
        }

        // The stored value (200) is replaced by values the choices refuse; each start shows 100 and one Warning.
        string file = Directory.EnumerateFiles(folder.Path, "*.json", SearchOption.AllDirectories)
            .Single(path => File.ReadAllText(path).Contains("\"ui.scale\"", StringComparison.Ordinal));
        string stored = await File.ReadAllTextAsync(file);
        foreach (string damaged in (string[])["250", "\"abc\""])
        {
            await File.WriteAllTextAsync(file, Regex.Replace(stored, @"(""ui\.scale""\s*:\s*)(\{[^}]*\}|""[^""]*""|[^,}\s]+)", "${1}" + damaged));
            await using CoreComposition reopened = await SampleSettings.BuildAsync(folder.Path);
            MessageEntry[] warnings = [.. reopened.Messages.Read()
                .Where(static entry => entry.Type == MessageType.Warning && entry.Text.Contains("ui.scale", StringComparison
                    .Ordinal))];

            await Assert.That(reopened.Settings.View(SettingScopeId.Profile).GetEnumSetting("ui.scale")?.Value).IsEqualTo(100UL)
                .Because(damaged);
            await Assert.That(warnings.Length).IsEqualTo(1).Because(damaged);
        }
    }

    /// <summary>The scale <c>ui.state</c> reports.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The percent.</returns>
    private static async Task<int> _StateScaleAsync(CoreComposition core)
    {
        JsonCommandAnswer state = await core.Commands.Run("ui.state", "{}", CommandOrigin.Ui);
        using JsonDocument document = JsonDocument.Parse(Expect.NotNull(state.ResultJson));
        return document.RootElement.GetProperty("scale").GetInt32();
    }

    #endregion
}
