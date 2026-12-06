// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.UserSettings;

/// <summary>Code tests of an instance scope backed by a manager the application hands over: refusals, the one lookup,
/// the end of
/// the instance and of the hand-over, and a hand-over that races the instance's start.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core over a temporary settings folder.
public sealed class InstanceManagerTests
{
    #region Helpers

    /// <summary>An application's own manager with the counter scope declared and <see cref="SampleSettings.Step"/> at a
    /// value.</summary>
    /// <param name="step">The applied step.</param>
    /// <returns>The manager; the caller disposes it.</returns>
    private static SettingsManager _Own(long step)
    {
        SettingsManager manager = new();
        SettingsRegistrar registrar = new(manager);
        registrar.RegisterGroup("counter", "Counter", "The counter.");
        _ = registrar.RegisterSetting(Setting.I64(SampleSettings.Step, "Step", "counter", 1, 0, 100, "How much one add adds."));
        _ = manager.GetSetting(SampleSettings.Step)!.TrySetPendingValue(SettingValue.I64(step),
            out _); // Non-null: registered above.
        _ = manager.ApplyChanges();
        return manager;
    }

    /// <summary>The applied step of a manager.</summary>
    /// <param name="manager">The manager.</param>
    /// <returns>The value.</returns>
    private static long _StepOf(SettingsManager manager) => manager.GetSetting(SampleSettings.Step)!.Value.TryGetAsI64(
        out long value) // Declared.
        ? value
        : -1;

    /// <summary>The texts of the Info messages of the settings service.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The texts.</returns>
    private static string[] _SettingsInfos(CoreComposition core) => [.. core.Messages.Read()
        .Where(static entry => entry.Type == MessageType.Info && entry.Source == "settings").Select(static entry => entry
            .Text)];

    #endregion

    #region Refusals

    [Test]
    public async Task AScopeThatIsNoInstanceScopeOfADeclaredKindIsRefused()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        using SettingsManager own = _Own(5);

        await Assert.That(() => core.Settings.AddInstanceManager(SettingScopeId.Application, own))
            .Throws<ArgumentException>()
            .WithMessageContaining("application is no instance scope of a declared scope kind.");
        await Assert.That(() => core.Settings.AddInstanceManager(SampleSettings.CounterKind, own))
            .Throws<ArgumentException>();
        await Assert.That(() => core.Settings.AddInstanceManager(new SettingScopeId("bus", "1"), own))
            .Throws<ArgumentException>()
            .WithMessageContaining("bus:1 is no instance scope of a declared scope kind.");
        await Assert.That(() => core.Settings.AddInstanceManager(new SettingScopeId("counter", "1"), null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AManagerWithoutADeclaredSettingAndASecondHandOverAreRefused()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        using SettingsManager empty = new();
        using SettingsManager own = _Own(5);
        using SettingsManager second = _Own(6);
        SettingScopeId scope = new("counter", "1");

        await Assert.That(() => core.Settings.AddInstanceManager(scope, empty)).Throws<ArgumentException>()
            .WithMessageContaining("The settings manager of counter:1 lacks the setting counter.step declared for the scope kind counter.");
        using IDisposable handed = core.Settings.AddInstanceManager(scope, own);
        await Assert.That(() => core.Settings.AddInstanceManager(scope, second)).Throws<ArgumentException>()
            .WithMessageContaining("Scope counter:1 has a settings manager of the application already.");
    }

    #endregion

    #region The one lookup

    [Test]
    public async Task AHandOverBeforeTheInstanceServesReadsEditsAndApply()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        await TestComposition.AcceptAndLoadAsync(core);
        using SettingsManager own = _Own(5);
        int notices = 0;
        own.SettingsApplied += (_, _) => notices++;
        SettingScopeId scope = new("counter", "1");
        using IDisposable handed = core.Settings.AddInstanceManager(scope, own);
        bool shownBefore = core.Settings.Scopes().Contains(scope);

        _ = SampleSettings.AddCounter(core, "1");
        string shown = SampleSettings.Row(core, scope, SampleSettings.Step).ValueText;
        bool set = core.Settings.TrySetPending(scope, SampleSettings.Step, "7", out _);
        string pending = SampleSettings.Row(core, scope, SampleSettings.Step)
            .PendingText!; // True above: the value is pending.
        _ = await core.Settings.ApplyAsync(scope);
        JsonCommandAnswer read = await core.Commands.Run("settings.read", "{\"scope\":\"counter:1\",\"key\":\"counter.step\"}");

        await Assert.That(shownBefore).IsFalse();
        await Assert.That(shown).IsEqualTo("5");
        await Assert.That(set).IsTrue();
        await Assert.That(pending).IsEqualTo("7");
        await Assert.That(_StepOf(own)).IsEqualTo(7);
        await Assert.That(notices).IsEqualTo(1);
        await Assert.That(read.ResultJson).Contains("\"valueText\":\"7\"");
    }

    [Test]
    public async Task AHandOverAfterTheInstanceReplacesTheBaseManager()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        SettingScopeId scope = SettingScopeId.Of(SampleSettings.AddCounter(core, "1"));
        string before = SampleSettings.Row(core, scope, SampleSettings.Step).ValueText;
        using SettingsManager own = _Own(5);

        using IDisposable handed = core.Settings.AddInstanceManager(scope, own);

        await Assert.That(before).IsEqualTo("1");
        await Assert.That(SampleSettings.Row(core, scope, SampleSettings.Step).ValueText).IsEqualTo("5");
    }

    #endregion

    #region Ends

    [Test]
    [Arguments(0, null)]
    [Arguments(1, "1 pending value of counter:1 was dropped when its settings scope ended.")]
    public async Task TheInstanceEndingDropsThePendingValuesAndKeepsTheManager(int pendingCount, string? info)
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        using SettingsManager own = _Own(5);
        SettingScopeId scope = new("counter", "1");
        using IDisposable handed = core.Settings.AddInstanceManager(scope, own);
        TargetInstanceId id = SampleSettings.AddCounter(core, "1");
        if (pendingCount > 0)
        {
            _ = core.Settings.TrySetPending(scope, SampleSettings.Step, "9", out _);
        }

        _ = core.Targets.Remove(id);

        await Assert.That(core.Settings.Scopes().Contains(scope)).IsFalse();
        await Assert.That(own.GetSetting(SampleSettings.Step)!.IsDirty).IsFalse(); // Declared in the manager.
        await Assert.That(_StepOf(own)).IsEqualTo(5);
        string[] expected = info is null
            ? []
            : [info];
        await Assert.That(_SettingsInfos(core)).IsEquivalentTo(expected);
    }

    [Test]
    public async Task DisposingTheHandleRemovesTheScopeOnceAndTheBaseTakesOverAtTheNextStart()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        using SettingsManager own = _Own(5);
        SettingScopeId scope = new("counter", "1");
        IDisposable handed = core.Settings.AddInstanceManager(scope, own);
        TargetInstanceId id = SampleSettings.AddCounter(core, "1");
        _ = core.Settings.TrySetPending(scope, SampleSettings.Step, "9", out _);
        long version = core.Settings.Version;

        handed.Dispose();
        long afterFirst = core.Settings.Version;
        handed.Dispose();
        bool shown = core.Settings.Scopes().Contains(scope);
        _ = core.Targets.Remove(id);
        _ = SampleSettings.AddCounter(core, "1");

        await Assert.That(shown).IsFalse();
        await Assert.That(afterFirst).IsGreaterThan(version);
        await Assert.That(core.Settings.Version).IsGreaterThan(afterFirst);
        await Assert.That(_StepOf(own)).IsEqualTo(5);
        await Assert.That(own.GetSetting(SampleSettings.Step)!.IsDirty).IsFalse(); // Declared in the manager.
        await Assert.That(_SettingsInfos(core)).IsEquivalentTo(["1 pending value of counter:1 was dropped when its settings scope ended."]);
        await Assert.That(SampleSettings.Row(core, scope, SampleSettings.Step).ValueText).IsEqualTo("1");
    }

    #endregion

    #region Concurrency

    [Test]
    public async Task AHandOverRacingTheInstanceStartAlwaysWins()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        List<SettingsManager> managers = [];
        List<string> wrong = [];
        try
        {
            for (int round = 0; round < 40; round++)
            {
                string instance = Invariant($"r{round}");
                SettingScopeId scope = new("counter", instance);
                SettingsManager own = _Own(42);
                managers.Add(own);
                using Barrier start = new(2);
                await Task.WhenAll(
                    Task.Run(() =>
                    {
                        start.SignalAndWait();
                        _ = core.Settings.AddInstanceManager(scope, own);
                    }),
                    Task.Run(() =>
                    {
                        start.SignalAndWait();
                        _ = SampleSettings.AddCounter(core, instance);
                    }));
                string value = SampleSettings.Row(core, scope, SampleSettings.Step).ValueText;
                if (value != "42")
                {
                    wrong.Add(Invariant($"{instance}: {value}"));
                }
            }
        }
        finally
        {
            foreach (SettingsManager manager in managers)
            {
                manager.Dispose();
            }
        }

        await Assert.That(wrong).IsEmpty();
    }

    #endregion
}
