// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Composition;

/// <summary>Run overrides in a whole start: unknown keys, value rules, stored values, and keys of plugins.</summary>
[Category("Slow")] // Slow by design: every test starts the whole core over a temporary settings folder.
public sealed class RunOverrideCompositionTests
{
    [Test]
    public async Task UnknownKeyExitsTwo()
    {
        using TempFolder folder = new();
        CoreStartResult start = await TestComposition.StartAsync(folder.Path, overrides: [new RunOverride("ui.thme", "dark")]);
        await Assert.That(start.Composition).IsNull();
        await Assert.That(start.ExitCode).IsEqualTo(2);
        await Assert.That(start.Problem).IsEqualTo("Unknown setting ui.thme. Did you mean ui.theme?");
    }

    [Test]
    public async Task InstanceKeyOverrideSetsEveryInstance()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path, [new RunOverride(SampleSettings
            .Step, "5")]);
        SettingScopeId one = SettingScopeId.Of(SampleSettings.AddCounter(core, "1"));
        await Assert.That(SampleSettings.Row(core, one, SampleSettings.Step).ValueText).IsEqualTo("5");
    }

    [Test]
    public async Task ProfileOverrideRefusedByAValueRuleExitsTwo()
    {
        using TempFolder folder = new();
        CoreStartResult start = await TestComposition.StartAsync(folder.Path, overrides: [new RunOverride(ValueRules
            .Language, "xx")]);
        await Assert.That(start.ExitCode).IsEqualTo(2);
        await Assert.That(start.Problem).StartsWith("ui.language: 'xx' is refused: one of the languages ");
        await Assert.That(Directory.GetFiles(
            Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "default"),
            "*.json",
            SearchOption.AllDirectories).Length).IsEqualTo(0);
    }

    [Test]
    public async Task StoredValueRulesRunBeforeTheOverrides()
    {
        using TempFolder folder = new();

        // A first run knows French and stores it.
        TextLanguage french = new("fr", "Français");
        await using (CoreComposition first = await TestComposition.BuildAsync(folder.Path, builder => builder.Texts
            .AddLanguage(french)))
        {
            await Assert.That(first.Settings.TrySetPending(SettingScopeId.Profile, ValueRules.Language, "fr", out _))
                .IsTrue();
            _ = await first.Settings.ApplyAsync(SettingScopeId.Profile);
        }

        // A second run without French: the stored value is refused (one Warning naming it), the override of the run
        // applies.
        await using CoreComposition second = await TestComposition.BuildAsync(folder.Path, overrides: [new RunOverride(
            ValueRules.Language, "en")]);
        MessageEntry[] warnings = [.. second.Messages.Read().Where(static entry => entry.Type == MessageType.Warning
            && entry.Source == "settings")];
        await Assert.That(warnings.Length).IsEqualTo(1);
        await Assert.That(warnings[0].Text).Contains("ui.language: 'fr' is refused");
        SettingRow row = SampleSettings.Row(second, SettingScopeId.Profile, ValueRules.Language);
        await Assert.That(row.State).IsEqualTo(SettingRowState.SetForThisRun);
        await Assert.That(row.ValueText).IsEqualTo("en");
    }

    [Test]
    [NotInParallel("PluginLifecycle")]
    public async Task PluginGroupKeyWaitsForLoad()
    {
        using TempFolder folder = new();
        RunOverride[] overrides = [new RunOverride(SettingsPlugin.LevelKey, "3"), new RunOverride("otherplugin.zzz", "1")];
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds.AddBuiltIn<SettingsPlugin>()),
                overrides: overrides);
        await TestComposition.AcceptAndLoadAsync(core);

        SettingRow level = SampleSettings.Row(core, SettingScopeId.Profile, SettingsPlugin.LevelKey);
        await Assert.That(level.ValueText).IsEqualTo("3");
        await Assert.That(level.State).IsEqualTo(SettingRowState.SetForThisRun);
        MessageEntry[] warnings = [.. core.Messages.Read().Where(static entry => entry.Type == MessageType.Warning
            && entry.Source == "settings")];
        await Assert.That(warnings.Length).IsEqualTo(1);
        await Assert.That(warnings[0].Text).IsEqualTo("Unknown setting otherplugin.zzz. The --set value is ignored.");
    }
}
