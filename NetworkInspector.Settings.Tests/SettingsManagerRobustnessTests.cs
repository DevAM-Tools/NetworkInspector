// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings.Tests;

/// <summary>
/// Malformed persisted content and file-system failures end in warnings or a
/// <see cref="PersistenceSettingsException"/>,
/// never in an exception that escapes <see cref="SettingsManager.Load"/> or
/// <see cref="SettingsManager.RegisterSetting"/>
/// half-way.
/// </summary>
internal sealed class SettingsManagerRobustnessTests
{
    #region Helpers

    private static string _NewDirectory()
    {
        string directory = Path.Combine(TestRunTemp.Root, Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        return directory;
    }

    #endregion

    #region Tests

    [Test, Property("Card", "TEST-SETTING-LOAD-GROUPS")]
    public async Task LoadRepeatedTopLevelPropertySkipsTheFileAndLoadsTheOthers()
    {
        string directory = _NewDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "first.json"), """{"first.flag": true, "first.flag": false}""").ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(directory, "second.json"), """{"second.flag": true}""").ConfigureAwait(false);
            using SettingsManager manager = new(directory, TestLayout.Default);
            Setting first = Setting.Bool("first.flag", "First", "first", false);
            Setting second = Setting.Bool("second.flag", "Second", "second", false);
            manager.RegisterSetting(first);
            manager.RegisterSetting(second);

            IReadOnlyList<SettingsLoadWarning> warnings = manager.Load();

            await Assert.That(warnings.Count).IsEqualTo(1);
            await Assert.That(warnings[0].Kind).IsEqualTo(SettingsLoadWarningKind.InvalidGroupFileSyntax);
            await Assert.That(warnings[0].GroupName).IsEqualTo("first");
            await Assert.That(warnings[0].Message).Contains("first.json");
            await Assert.That(first.Value).IsEqualTo(SettingValue.Bool(false));
            await Assert.That(second.Value).IsEqualTo(SettingValue.Bool(true));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task LoadUndecodablePropertyNameSkipsTheFileWithASyntaxWarning()
    {
        string directory = _NewDirectory();
        try
        {
            // A lone high surrogate as property name cannot be decoded as UTF-16 text.
            await File.WriteAllTextAsync(Path.Combine(directory, "lone.json"), """{"\ud800": true}""").ConfigureAwait(false);
            using SettingsManager manager = new(directory, TestLayout.Default);

            IReadOnlyList<SettingsLoadWarning> warnings = manager.Load();

            await Assert.That(warnings.Count).IsEqualTo(1);
            await Assert.That(warnings[0].Kind).IsEqualTo(SettingsLoadWarningKind.InvalidGroupFileSyntax);
            await Assert.That(warnings[0].GroupName).IsEqualTo("lone");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task RegisterOrphanedEnumWithRepeatedPropertyReportsDeserializationError()
    {
        string directory = _NewDirectory();
        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(directory, "levels.json"),
                """{"levels.mode": {"name": "High", "value": 2, "value": 3}}""").ConfigureAwait(false);
            using SettingsManager manager = new(directory, TestLayout.Default);
            _ = manager.Load();

            SettingRegistrationResult result = manager.RegisterSetting(
                Setting.Enum("levels.mode", "Mode", "levels", 0, [("Low", 0), ("High", 2)]));

            await Assert.That(result.LoadResult).IsEqualTo(SettingLoadResult.DeserializationError);
            Setting? registered = manager.GetSetting("levels.mode");
            await Assert.That(registered).IsNotNull();
            await Assert.That(registered!.Value).IsEqualTo(SettingValue.Enum("Low", 0));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task RegisterPreloadedSettingWhileLoadRunsAppliesThePreload()
    {
        using SettingsManager manager = new();
        manager.PreloadValue("future.flag", SettingValue.Bool(true));
        System.Reflection.FieldInfo loading = typeof(SettingsManager).GetField(
            "_IsLoading", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Setting setting = Setting.Bool("future.flag", "Flag", "future", false);

        SettingRegistrationResult result;
        loading.SetValue(manager, 1);
        try
        {
            result = manager.RegisterSetting(setting);
        }
        finally
        {
            loading.SetValue(manager, 0);
        }

        await Assert.That(result.LoadResult).IsEqualTo(SettingLoadResult.Success);
        await Assert.That(setting.Value).IsEqualTo(SettingValue.Bool(true));
        await Assert.That(manager.GetSetting("future.flag")).IsNotNull();
    }

    /// <summary>
    /// While a load runs, each bulk member refuses before it changes anything: the pending values stay, no event is
    /// raised, and
    /// <c>Unset</c> writes no file. Catches a member that resets half of the settings and then meets the load guard of
    /// one.
    /// The load is simulated through the flag, as the neighbors do, because a real load cannot be held open without a
    /// seam.
    /// </summary>
    [Test]
    [Arguments("ResetChanges")]
    [Arguments("ResetChangesNamed")]
    [Arguments("ResetAllToDefaults")]
    [Arguments("Unset")]
    public async Task ABulkChangeWhileALoadRunsThrowsAndChangesNothing(string member)
    {
        using SettingsTempFolder folder = new();
        using SettingsManager manager = new(folder.Path, TestLayout.Default);
        Setting first = Setting.I64("g.a", "A", "g", 1);
        Setting second = Setting.I64("g.b", "B", "g", 2);
        _ = manager.RegisterSetting(first);
        _ = manager.RegisterSetting(second);
        _ = first.SetPendingValue(SettingValue.I64(10));
        _ = second.SetPendingValue(SettingValue.I64(20));
        int events = 0;
        manager.PendingChanged += (_, _) => Interlocked.Increment(ref events);
        System.Reflection.FieldInfo loading = typeof(SettingsManager).GetField(
            "_IsLoading", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Action call = member switch
        {
            "ResetChanges" => manager.ResetChanges,
            "ResetChangesNamed" => () => manager.ResetChanges(["g.a", "g.b"]),
            "ResetAllToDefaults" => manager.ResetAllToDefaults,
            _ => () => manager.Unset("g.a"),
        };

        loading.SetValue(manager, 1);
        try
        {
            await Assert.That(call).Throws<InvalidOperationException>();
        }
        finally
        {
            loading.SetValue(manager, 0);
        }

        await Assert.That(first.PendingValue).IsEqualTo(SettingValue.I64(10));
        await Assert.That(second.PendingValue).IsEqualTo(SettingValue.I64(20));
        await Assert.That(events).IsEqualTo(0);
        await Assert.That(Directory.EnumerateFiles(folder.Path).Any()).IsFalse();
    }

    [Test]
    public async Task SaveOntoADirectoryThrowsPersistenceSettingsException()
    {
        string directory = _NewDirectory();
        try
        {
            // The group file path is a directory: access denied on Windows, an I/O error elsewhere. Both are wrapped.
            Directory.CreateDirectory(Path.Combine(directory, "blocked.json"));
            using SettingsManager manager = new(directory, TestLayout.Default);
            manager.RegisterSetting(Setting.Bool("blocked.flag", "Flag", "blocked", true));
            manager.GetSetting("blocked.flag")?.SetPendingValue(SettingValue.Bool(false));
            manager.ApplyChanges();

            await Assert.That(manager.Save).Throws<PersistenceSettingsException>();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    #endregion
}
