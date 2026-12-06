// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using CoreComposition = NetworkInspector.BaseApp.Core.CoreComposition;
using SettingScopeId = NetworkInspector.BaseApp.Core.UserSettings.SettingScopeId;
using SettingsManager = NetworkInspector.Settings.SettingsManager;

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>An instance scope whose settings live in the application's own manager: the Settings page, the pending set,
/// apply, and
/// the <c>settings.*</c> commands work on it as on a base-owned instance, and the base never stores or disposes
/// it.</summary>
/// <remarks>Host effect: contained. The sample runs in this process on a loopback port; the browser is headless; the
/// settings folder is
/// the run's own temporary folder.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class InstanceSettingsOwnerTests : JourneyTest
{
    #region Helpers

    /// <summary>The key of the counter scope.</summary>
    private const string _Step = "sample.counter.step";

    /// <summary>Starts the sample with accepted licenses and hands out its composition.</summary>
    /// <returns>The sample and its composition.</returns>
    private static async Task<(UiSample Sample, CoreComposition Core)> _StartAsync()
    {
        TaskCompletionSource<CoreComposition> composed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        UiSample sample = await UiSample.StartAsync(builder => builder.Core.Composed += composition => composed
            .TrySetResult(composition));
        await sample.AcceptLicensesAsync();
        return (sample, await composed.Task.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    /// <summary>The value and the pending value of the step in the sample's own manager of counter 2, read by the
    /// sample itself.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The value and the pending value (null when nothing is pending).</returns>
    private static async Task<(long Step, long? Pending)> _OwnStepAsync(UiSample sample)
    {
        using JsonDocument own = JsonDocument.Parse(await Shells.RunAsync(sample, "sample.instance.step", "{\"instance\":\"2\"}"));
        JsonElement pending = own.RootElement.GetProperty("pendingStep");
        return (own.RootElement.GetProperty("step").GetInt64(), pending.ValueKind == JsonValueKind.Null
            ? null
            : pending.GetInt64());
    }

    /// <summary>The refusal sentence of a value set over REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="value">The value text.</param>
    /// <returns>The error message.</returns>
    private static async Task<string> _RefusalAsync(UiSample sample, string scope, string value)
    {
        using JsonDocument answer = await sample.PostCommandAsync("settings.set", JsonSerializer.Serialize(new { scope, key = _Step,
            value }));
        return answer.RootElement.GetProperty("error").GetProperty("message").GetString()!;
    }

    /// <summary>The count of messages with a text.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="text">The text.</param>
    /// <returns>The count.</returns>
    private static async Task<int> _MessagesAsync(UiSample sample, string text) =>
        (await Shells.MessagesAsync(sample)).Count(message => message.Text == text);

    #endregion

    [Test, Property("Card", "TEST-INSTANCE-SETTINGS-OWNER")]
    public async Task TheApplicationsManagerServesThePageAndTheCommands()
    {
        (UiSample sample, _) = await _StartAsync();
        await using (sample)
        {
            // Settings shows a tab per counter; the tab of counter 2 shows the 5 of the sample's own manager.
            await Page.SetViewportSizeAsync(1280, 900);
            await SettingsJourneys.OpenAsync(Page, sample, "counter:2", _Step);
            IPage other = await OpenWindowAsync(new Uri(sample.Root, "settings?tab=counter%3A2&search=" + _Step).AbsoluteUri);
            int counterTabs = await Page.Locator(".ni-tab[data-scope^='counter:']").CountAsync();
            await Assertions.Expect(SettingsJourneys.Input(Page, _Step)).ToHaveValueAsync("5");

            // The user sets 7: both windows show it edited; Apply stores it in the sample's manager, whose change
            // notice fires once.
            await SettingsJourneys.TypeAsync(Page, _Step, "7");
            foreach (IPage window in (IPage[])[Page, other])
            {
                await Assertions.Expect(SettingsJourneys.Row(window, _Step).Locator("[data-test=state-chip]")).ToHaveTextAsync("edited");
            }

            await SettingsJourneys.ApplyAsync(Page);
            (long Step, long? Pending) applied = await _OwnStepAsync(sample);
            int notices = await _MessagesAsync(sample, "Counter 2: sample.counter.step is 7.");

            // An agent reads 7, sets 9 pending, and applies: the manager holds 9.
            JsonElement read = await SettingsJourneys.ReadRowAsync(sample, "counter:2", _Step);
            await SettingsJourneys.SetAndApplyAsync(sample, "counter:2", _Step, "9");
            (long Step, long? Pending) agent = await _OwnStepAsync(sample);

            // An invalid value is refused with the same sentence as on the base-owned counter 1.
            string ownRefusal = await _RefusalAsync(sample, "counter:2", "0");
            string baseRefusal = await _RefusalAsync(sample, "counter:1", "0");

            await Assert.That(counterTabs).IsEqualTo(2);
            await Assert.That(applied).IsEqualTo((7L, (long?)null));
            await Assert.That(notices).IsEqualTo(1);
            await Assert.That(read.GetProperty("valueText").GetString()).IsEqualTo("7");
            await Assert.That(agent.Step).IsEqualTo(9);
            await Assert.That(ownRefusal).IsEqualTo(baseRefusal);
            await Assert.That(ownRefusal).IsEqualTo("sample.counter.step: '0' is refused: a whole number from 1 to 1000.");
        }
    }

    [Test, Property("Card", "TEST-INSTANCE-SETTINGS-OWNER-GONE")]
    public async Task AnInstanceEndingWithAPendingEditKeepsTheApplicationsManager()
    {
        (UiSample sample, CoreComposition core) = await _StartAsync();
        await using (sample)
        {
            await Page.SetViewportSizeAsync(1280, 900);
            await SettingsJourneys.OpenAsync(Page, sample, "counter:2", _Step);
            await SettingsJourneys.SetAndApplyAsync(sample, "counter:2", _Step, "7");
            _ = await Shells.RunAsync(sample, "settings.set", JsonSerializer.Serialize(new { scope = "counter:2", key = _Step, value =
                "9" }));
            (long Step, long? Pending) pending = await _OwnStepAsync(sample);

            // Counter 2 ends: its tab goes, the pending edit is dropped with one Info, the manager still answers 7 to
            // the sample.
            _ = await Shells.RunAsync(sample, "sample.instance.end", "{\"instance\":\"2\"}");
            await Assertions.Expect(Page.Locator(".ni-tab[data-scope='counter:2']")).ToHaveCountAsync(0);
            (long Step, long? Pending) after = await _OwnStepAsync(sample);
            int dropped = await _MessagesAsync(sample, "1 pending value of counter:2 was dropped when its settings scope ended.");
            // The settings files only: ui-state.json is the window's UI state, which a second after a navigation saves
            // the open page
            // with its address parameters, here the search text that is the key itself.
            string[] stored = [.. Directory.EnumerateFiles(sample.SettingsPath, "*.json", SearchOption.AllDirectories)
                .Where(static path => !string.Equals(Path.GetFileName(path), "ui-state.json", StringComparison.Ordinal))
                .Where(static path => File.ReadAllText(path).Contains(_Step, StringComparison.Ordinal))];

            // A manager that lacks a declared setting of the scope is refused, naming the key.
            using SettingsManager empty = new();
            ArgumentException? refused = null;
            try
            {
                core.Settings.AddInstanceManager(new SettingScopeId("counter", "3"), empty).Dispose();
            }
            catch (ArgumentException exception)
            {
                refused = exception;
            }

            await Assert.That(pending).IsEqualTo((7L, (long?)9));
            await Assert.That(after).IsEqualTo((7L, (long?)null));
            await Assert.That(dropped).IsEqualTo(1);
            await Assert.That(stored).IsEmpty();
            await Assert.That(refused?.Message).IsNotNull().And.Contains("sample.counter.step");
        }
    }
}
