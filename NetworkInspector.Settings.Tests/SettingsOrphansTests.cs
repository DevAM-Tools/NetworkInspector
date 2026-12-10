// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings.Tests;

/// <summary>Access to the stored values of settings that are not registered in the run.</summary>
internal sealed class SettingsOrphansTests
{
    [Test, Property("Card", "TEST-SETTING-ORPHANS")]
    public async Task OrphansListTheLoadedValuesAsClonedJson()
    {
        using SettingsTempFolder folder = new();
        folder.Write("plugin.json", """{"plugin.x": 5}""");
        folder.Write("default.json", """{"loose": "text"}""");
        using SettingsManager manager = new(folder.Path, TestLayout.Default);
        manager.Load();

        IReadOnlyList<OrphanedSettingValue> orphans = manager.Orphans;

        await Assert.That(orphans.Count).IsEqualTo(2);
        await Assert.That(orphans[0].GroupName).IsEqualTo(string.Empty);
        await Assert.That(orphans[0].Name).IsEqualTo("loose");
        await Assert.That(orphans[0].Value.GetString()).IsEqualTo("text");
        await Assert.That(orphans[1].GroupName).IsEqualTo("plugin");
        await Assert.That(orphans[1].Name).IsEqualTo("plugin.x");
        await Assert.That(orphans[1].Value.GetInt32()).IsEqualTo(5);
        await Assert.That(manager.OrphanedEntryCount).IsEqualTo(2);
    }

    [Test, Property("Card", "TEST-SETTING-ORPHAN-SORTED")]
    public async Task ChangingAnOrphanWritesItAndARegistrationConsumesIt()
    {
        using SettingsTempFolder folder = new();
        folder.Write("plugin.json", """{"plugin.x": 5}""");
        using SettingsManager manager = new(folder.Path, TestLayout.Default);
        manager.Load();
        using JsonDocument seven = JsonDocument.Parse("7");

        bool changed = manager.TrySetOrphanValue("plugin.x", seven.RootElement);
        manager.SaveChanged(["plugin.x"]);
        manager.RegisterSetting(Setting.I64("plugin.x", "X", "plugin", 0));

        await Assert.That(changed).IsTrue();
        await Assert.That(folder.ReadJson("plugin.json")["plugin.x"]?.GetValue<long>()).IsEqualTo(7L);
        await Assert.That(manager.GetI64Setting("plugin.x")).IsEqualTo(7L);
        await Assert.That(manager.Orphans).IsEmpty();
    }

    [Test]
    public async Task OnlyAnExistingOrphanCanBeChanged()
    {
        using SettingsTempFolder folder = new();
        folder.Write("plugin.json", """{"plugin.x": 5}""");
        using SettingsManager manager = new(folder.Path, TestLayout.Default);
        manager.RegisterSetting(Setting.I64("plugin.y", "Y", "plugin", 0));
        manager.Load();
        using JsonDocument seven = JsonDocument.Parse("7");
        using JsonDocument nothing = JsonDocument.Parse("null");

        await Assert.That(manager.TrySetOrphanValue("plugin.y", seven.RootElement)).IsFalse();
        await Assert.That(manager.TrySetOrphanValue("nope", seven.RootElement)).IsFalse();
        await Assert.That(manager.TrySetOrphanValue("plugin.x", nothing.RootElement)).IsTrue();
        await Assert.That(manager.TrySetOrphanValue("plugin.x", default)).IsFalse();
        await Assert.That(manager.Orphans[0].Value.ValueKind).IsEqualTo(JsonValueKind.Null);
        manager.SaveChanged(["plugin.x"]);
        await Assert.That(folder.ReadJson("plugin.json").ContainsKey("plugin.x")).IsTrue();
        manager.Load();
        manager.Save();
        await Assert.That(folder.ReadJson("plugin.json").ContainsKey("plugin.x")).IsTrue();
        await Assert.That(folder.ReadJson("plugin.json")["plugin.x"]).IsNull();
    }

    [Test]
    public async Task OrphanedEntryCountAndClearBehaveAsBefore()
    {
        using SettingsTempFolder folder = new();
        folder.Write("plugin.json", """{"plugin.x": 5, "plugin.z": 6}""");
        using SettingsManager manager = new(folder.Path, TestLayout.Default);
        manager.Load();

        int before = manager.OrphanedEntryCount;
        manager.ClearOrphanedEntries();

        await Assert.That(before).IsEqualTo(2);
        await Assert.That(manager.OrphanedEntryCount).IsEqualTo(0);
        await Assert.That(manager.Orphans).IsEmpty();
    }

    [Test]
    public async Task DeepOrphansCanBeListedEditedMergedAndReloaded()
    {
        using SettingsTempFolder folder = new();
        string deep = new string('[', 70) + "1" + new string(']', 70);
        folder.Write("features.json", "{\"plugin.key\":" + deep + "}");
        using SettingsManager manager = new(folder.Path, TestLayout.Default, new SettingsLimitValues { MaxJsonDepth =
            LimitValue.Of(80) });
        await Assert.That(manager.Load()).IsEmpty();
        JsonElement stored = manager.Orphans.Single().Value;
        await Assert.That(stored.GetRawText()).IsEqualTo(deep);
        await Assert.That(manager.TrySetOrphanValue("plugin.key", stored)).IsTrue();
        manager.SaveChanged(["plugin.key"]);
        manager.Save();
        await Assert.That(manager.Load()).IsEmpty();
        JsonElement value = manager.Orphans.Single().Value;
        for (int i = 0; i < 70; i++)
        {
            value = value[0];
        }
        await Assert.That(value.GetInt32()).IsEqualTo(1);
        using SettingsManager shallow = new(folder.Path, TestLayout.Default);
        folder.Write("features.json", """{"plugin.key":1}""");
        shallow.Load();
        await Assert.That(shallow.TrySetOrphanValue("plugin.key", stored)).IsFalse();
    }
}
