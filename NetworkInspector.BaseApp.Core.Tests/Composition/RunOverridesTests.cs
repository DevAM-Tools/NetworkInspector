// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Composition;

/// <summary>The --set values of one run.</summary>
internal sealed class RunOverridesTests
{
    #region Helpers

    /// <summary>A settings manager in a temporary folder with a flag, an enumeration, and one limit.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The manager.</returns>
    private static SettingsManager _Manager(TempFolder folder)
    {
        SettingsStorageLayout layout = SettingsStorageLayout.Create("TestApp");
        SettingsManager manager = new(
            SettingsManagerFactory.ResolveApplicationPath(layout, folder.Path),
            layout);
        manager.RegisterGroup("test", "Test");
        manager.RegisterGroup("commands", "Commands");
        SettingsRegistrar registrar = new(manager);
        _ = registrar.RegisterSetting(Setting.Bool("test.flag", "Flag", "test", true));
        _ = registrar.RegisterSetting(Setting.Enum("test.theme", "Theme", "test", 0, [("dark", 0), ("light", 1)]));
        _ = registrar.RegisterLimit(BaseAppLimits.CommandsQueuePerTarget);
        return manager;
    }

    #endregion

    [Test]
    public async Task AppliesWithoutSaving()
    {
        using TempFolder folder = new();
        using SettingsManager manager = _Manager(folder);
        RunOverrides overrides = new([new RunOverride("test.flag", "false"), new RunOverride("commands.queuePerTarget", "10")]);

        bool applied = overrides.TryApplyTo(manager, out string? problem);

        await Assert.That(applied).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(manager.GetBoolSetting("test.flag") == false).IsTrue();
        await Assert.That(Expect.NotNull(manager.GetLiveLimit("commands.queuePerTarget")).Ceiling).IsEqualTo(10);
        await Assert.That(overrides.IsSetForThisRun("test.flag")).IsTrue();
        await Assert.That(Directory.GetFiles(folder.Path, "*.json", SearchOption.AllDirectories)).IsEmpty();
    }

    [Test]
    public async Task RefusedValueNamesKey()
    {
        using TempFolder folder = new();
        using SettingsManager manager = _Manager(folder);
        RunOverrides overrides = new([new RunOverride("commands.queuePerTarget", "lots")]);

        bool applied = overrides.TryApplyTo(manager, out string? problem);

        await Assert.That(applied).IsFalse();
        await Assert.That(problem).StartsWith("--set commands.queuePerTarget: ");
        await Assert.That(overrides.IsSetForThisRun("commands.queuePerTarget")).IsFalse();
        await Assert.That(Expect.NotNull(manager.GetLiveLimit("commands.queuePerTarget")).Ceiling).IsEqualTo(1_000);
    }

    [Test]
    public async Task UnknownKeyStaysUnapplied()
    {
        using TempFolder folder = new();
        using SettingsManager manager = _Manager(folder);
        RunOverrides overrides = new([new RunOverride("nope.missing", "1"), new RunOverride("test.flag", "false")]);

        bool applied = overrides.TryApplyTo(manager, out _);

        await Assert.That(applied).IsTrue();
        await Assert.That(overrides.Unapplied.Select(static item => item.Key).ToArray()).IsEquivalentTo(["nope.missing"],
            CollectionOrdering.Matching);
        await Assert.That(overrides.IsSetForThisRun("nope.missing")).IsFalse();
    }

    [Test]
    public async Task LaterOverrideWins()
    {
        using TempFolder folder = new();
        using SettingsManager manager = _Manager(folder);
        RunOverrides overrides = new([new RunOverride("test.flag", "false"), new RunOverride("x.y", "1"), new RunOverride("test.flag", "true")]);

        _ = overrides.TryApplyTo(manager, out _);

        await Assert.That(manager.GetBoolSetting("test.flag") == true).IsTrue();
        await Assert.That(overrides.Unapplied.Single().Key).IsEqualTo("x.y");
    }

    [Test]
    public async Task UnknownEnumValueListsTheNames()
    {
        using TempFolder folder = new();
        using SettingsManager manager = _Manager(folder);
        RunOverrides overrides = new([new RunOverride("test.theme", "blue")]);

        bool applied = overrides.TryApplyTo(manager, out string? problem);

        await Assert.That(applied).IsFalse();
        await Assert.That(problem).IsEqualTo("--set test.theme: blue is not one of dark, light");
    }

    [Test]
    public async Task OtherProblemKeepsTheLibrarySentence()
    {
        using TempFolder folder = new();
        using SettingsManager manager = _Manager(folder);
        Setting setting = Expect.NotNull(manager.GetSetting("commands.queuePerTarget"));
        _ = SettingValueText.TryParse(setting, "0", out _, out SettingProblem? library);
        RunOverrides overrides = new([new RunOverride("commands.queuePerTarget", "0")]);

        bool applied = overrides.TryApplyTo(manager, out string? problem);

        await Assert.That(applied).IsFalse();
        await Assert.That(problem).IsEqualTo("--set commands.queuePerTarget: " + Expect.NotNull(library).Message);
    }

    [Test]
    public async Task ExtraRuleRefusalIsUsedAsItIs()
    {
        using TempFolder folder = new();
        using SettingsManager manager = _Manager(folder);
        RunOverrides overrides = new([new RunOverride("test.flag", "false")])
        {
            ExtraRule = static (string key, SettingValue _, [System.Diagnostics.CodeAnalysis.NotNullWhen(
                false)] out string? problem) =>
            {
                problem = key + ": false is not allowed.";
                return false;
            },
        };

        bool applied = overrides.TryApplyTo(manager, out string? problem);

        await Assert.That(applied).IsFalse();
        await Assert.That(problem).IsEqualTo("test.flag: false is not allowed.");
        await Assert.That(manager.GetBoolSetting("test.flag") == true).IsTrue();
    }

    [Test]
    public async Task NullArgumentsAreRefused()
    {
        RunOverrides overrides = new([]);

        await Assert.That(() => new RunOverrides(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => new RunOverrides([null!])).Throws<ArgumentNullException>();
        await Assert.That(() => overrides.TryApplyTo(null!, out _)).Throws<ArgumentNullException>();
        await Assert.That(overrides.Unapplied).IsEmpty();
    }
}
