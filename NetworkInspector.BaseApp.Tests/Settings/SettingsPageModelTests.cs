// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Settings;

/// <summary>The pure model of the Settings page: group rules, order, limit parts per owner, search, counts, the hint,
/// the description
/// tooltip and its range, the guide texts, and the display of limit values.</summary>
public sealed class SettingsPageModelTests
{
    /// <summary>The facts of a count limit.</summary>
    private static readonly LimitRowFacts _Count = new("counts", "10 to 10000000", "10000", true, "Everything is kept.", ["a", "b", "c"]);

    /// <summary>The English base texts.</summary>
    private static readonly BaseTexts _En = new();

    /// <summary>The German base texts.</summary>
    private static readonly BaseTexts _De = new BaseTextsGerman();

    [Test]
    public async Task GroupRulesSortPluginLimitAndPlainRows()
    {
        SettingRow plain = _Row("ui.theme", "appearance", "Appearance", "Base");
        SettingRow baseLimit = _Row("messages.entries", "messages", "Messages", "Base", _Count);
        SettingRow appLimit = _Row("sample.max", "sample", "Sample", "Sample Application", _Count);
        SettingRow plugin = _Row("sampleplugin.greeting", "sampleplugin", "Sample plugin", "Sample plugin");
        SettingRow second = _Row("sample.greeting", "sample", "Sample", "Sample Application");

        IReadOnlyList<SettingsGroupView> groups = SettingsPageModel.Build([plugin, plain, baseLimit, appLimit, second],
            string.Empty,
            static owner => owner == "Sample plugin" ? owner : null, "Limits", "Base");

        await Assert.That(groups.Select(static group => group.Key)).IsEquivalentTo(["appearance", "sample", "limits", "plugin:Sample plugin"],
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(groups[2].Rows.Select(static row => row.Key)).IsEquivalentTo(["messages.entries", "sample.max"],
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(groups[2].Title).IsEqualTo("Limits");
        await Assert.That(groups[3].Title).IsEqualTo("Sample plugin");
        await Assert.That(groups[3].FromPlugin).IsTrue();
    }

    [Test]
    [Arguments("Theme")]
    [Arguments("dark or light")]
    [Arguments("UI.THEME")]
    public async Task SearchMatchesNameDescriptionAndKeyIgnoringCase(string search)
    {
        SettingRow theme = _Row("ui.theme", "appearance", "Appearance", "Base");
        SettingRow other = _Row("log.level", "log", "Log", "Base");

        IReadOnlyList<SettingsGroupView> groups = SettingsPageModel.Build([theme, other], search, static _ => null, "Limits",
            "Base");

        await Assert.That(groups.Count).IsEqualTo(1);
        await Assert.That(groups[0].Rows.Single().Key).IsEqualTo("ui.theme");
    }

    [Test]
    public async Task EmptySearchShowsEveryRow()
    {
        IReadOnlyList<SettingsGroupView> groups = SettingsPageModel.Build([_Row("a.x", "a", "A", "Base"), _Row("b.x", "b", "B", "Base")],
            "  ",
            static _ => null, "Limits", "Base");

        await Assert.That(groups.Sum(static group => group.Rows.Count)).IsEqualTo(2);
    }

    [Test]
    public async Task EditedCountsZeroOneTwo()
    {
        SettingRow clean = _Row("a.x", "a", "A", "Base");
        SettingRow edited = clean with { Key = "a.y", PendingText = "1" };

        await Assert.That(SettingsPageModel.Edited([clean])).IsEqualTo(0);
        await Assert.That(SettingsPageModel.Edited([clean, edited])).IsEqualTo(1);
        await Assert.That(SettingsPageModel.Edited([edited, edited with { Key = "a.z" }])).IsEqualTo(2);
        await Assert.That(SettingsPageModel.Build([clean, edited], string.Empty, static _ => null, "Limits", "Base")[0].Edited)
            .IsEqualTo(1);
    }

    [Test]
    public async Task LimitDisplayFormsCountsUnitsAndOff()
    {
        await Assert.That(SettingsPageModel.LimitDisplay("10000", _Count)).IsEqualTo("10 000 entries");
        await Assert.That(SettingsPageModel.LimitDisplay("4 MiB", _Count with { Unit = "bytes" })).IsEqualTo("4 MiB");
        await Assert.That(SettingsPageModel.LimitDisplay("off", _Count)).IsEqualTo("off");
        await Assert.That(SettingsPageModel.LimitDisplay("7", _Count with { Unit = string.Empty })).IsEqualTo("7");
    }

    [Test]
    public async Task GroupDigitsGroupsRunsOfFourOrMore()
    {
        await Assert.That(SettingsPageModel.GroupDigits("999")).IsEqualTo("999");
        await Assert.That(SettingsPageModel.GroupDigits("1000")).IsEqualTo("1 000");
        await Assert.That(SettingsPageModel.GroupDigits("10 to 10000000")).IsEqualTo("10 to 10 000 000");
    }

    [Test]
    public async Task LimitsSplitByOwnerBaseFirstThenApplicationThenPluginsByName()
    {
        SettingRow pluginB = _Row("bplugin.max", "bplugin", "B", "b plugin", _Count);
        SettingRow appLimit = _Row("sample.max", "sample", "Sample", "Sample Application", _Count);
        SettingRow baseLimit = _Row("messages.entries", "messages", "Messages", "Base", _Count);
        SettingRow pluginA = _Row("aplugin.max", "aplugin", "A", "A plugin", _Count);
        SettingRow pluginSetting = _Row("aplugin.greeting", "aplugin", "A", "A plugin");
        SettingRow secondBase = _Row("commands.logEntries", "commands", "Commands", "Base", _Count);

        IReadOnlyList<SettingsGroupView> groups = SettingsPageModel.Build([pluginB, appLimit, baseLimit, pluginA,
            pluginSetting, secondBase],
            string.Empty, static owner => owner.EndsWith(" plugin", StringComparison.Ordinal) ? owner : null, "Limits", "Basis");
        SettingsGroupView limits = groups.Single(static group => group.Key == SettingsPageModel.LimitsKey);
        SettingsGroupView plugin = groups.Single(static group => group.Key == "plugin:A plugin");

        await Assert.That(limits.Sections.Select(static section => section.Title ?? "(none)"))
            .IsEquivalentTo(["Basis", "Sample Application", "A plugin", "b plugin"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(limits.Sections[0].Rows.Select(static row => row.Key)).IsEquivalentTo(["messages.entries", "commands.logEntries"],
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(limits.Rows.Select(static row => row.Key)).IsEquivalentTo(
            ["messages.entries", "commands.logEntries", "sample.max", "aplugin.max", "bplugin.max"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(plugin.Rows.Select(static row => row.Key)).IsEquivalentTo(["aplugin.greeting"], TUnit.Assertions.Enums
            .CollectionOrdering.Matching);
        await Assert.That(plugin.Sections.Single().Title).IsNull();
        await Assert.That(groups.Any(static group => group.Key == "plugin:b plugin")).IsFalse().Because("a plugin with only limits has no group");
    }

    [Test]
    public async Task LimitsOfOneOwnerKeepOnePartAndOtherGroupsOneUntitledPart()
    {
        SettingRow plain = _Row("ui.theme", "appearance", "Appearance", "Base");
        SettingRow baseLimit = _Row("messages.entries", "messages", "Messages", "Base", _Count);

        IReadOnlyList<SettingsGroupView> groups = SettingsPageModel.Build([plain, baseLimit], string.Empty, static _ =>
            null, "Limits", "Base");

        await Assert.That(groups[0].Sections.Count).IsEqualTo(1);
        await Assert.That(groups[0].Sections[0].Title).IsNull();
        await Assert.That(groups[0].Sections[0].Rows).IsEquivalentTo(groups[0].Rows, TUnit.Assertions.Enums
            .CollectionOrdering.Matching);
        await Assert.That(groups[1].Sections.Select(static section => section.Title ?? "(none)")).IsEquivalentTo(["Base"],
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task BuildRefusesMissingTitles()
    {
        await Assert.That(() => SettingsPageModel.Build([], string.Empty, static _ => null, null!, "Base"))
            .Throws<ArgumentNullException>();
        await Assert.That(() => SettingsPageModel.Build([], string.Empty, static _ => null, "Limits", null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task HitsSumTheRowsOfZeroOneAndTwoGroups()
    {
        IReadOnlyList<SettingsGroupView> two = SettingsPageModel.Build(
            [_Row("a.x", "a", "A", "Base"), _Row("a.y", "a", "A", "Base"), _Row("b.x", "b", "B", "Base")], string.Empty, static _ => null, "Limits", "Base");

        await Assert.That(SettingsPageModel.Hits([])).IsEqualTo(0);
        await Assert.That(SettingsPageModel.Hits([two[1]])).IsEqualTo(1);
        await Assert.That(SettingsPageModel.Hits(two)).IsEqualTo(3);
        await Assert.That(() => SettingsPageModel.Hits(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task HintNamesGroupsOrHitsInSingularAndPlural()
    {
        IReadOnlyList<SettingsGroupView> one = SettingsPageModel.Build([_Row("a.x", "a", "A", "Base")], string.Empty, static _ =>
            null, "Limits", "Base");
        IReadOnlyList<SettingsGroupView> two = SettingsPageModel.Build(
            [_Row("a.x", "a", "A", "Base"), _Row("a.y", "a", "A", "Base"), _Row("b.x", "b", "B", "Base")], string.Empty, static _ => null, "Limits", "Base");

        await Assert.That(SettingsPageModel.Hint(_En, [], searching: false)).IsEqualTo("0 groups");
        await Assert.That(SettingsPageModel.Hint(_En, one, searching: false)).IsEqualTo("1 group");
        await Assert.That(SettingsPageModel.Hint(_En, two, searching: false)).IsEqualTo("2 groups");
        await Assert.That(SettingsPageModel.Hint(_En, [], searching: true)).IsEqualTo("0 hits in 0 groups");
        await Assert.That(SettingsPageModel.Hint(_En, one, searching: true)).IsEqualTo("1 hit in 1 group");
        await Assert.That(SettingsPageModel.Hint(_En, two, searching: true)).IsEqualTo("3 hits in 2 groups");
        await Assert.That(SettingsPageModel.Hint(_De, one, searching: false)).IsEqualTo("1 Gruppe");
        await Assert.That(SettingsPageModel.Hint(_De, two, searching: true)).IsEqualTo("3 Treffer in 2 Gruppen");
        await Assert.That(() => SettingsPageModel.Hint(null!, one, searching: false)).Throws<ArgumentNullException>();
        await Assert.That(() => SettingsPageModel.Hint(_En, null!, searching: false)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task GuideTextsInEnglishAndGerman()
    {
        await Assert.That(_En.SettingCount(1)).IsEqualTo("1 setting");
        await Assert.That(_En.SettingCount(2)).IsEqualTo("2 settings");
        await Assert.That(_En.SettingCount(1_000)).IsEqualTo("1 000 settings");
        await Assert.That(_De.SettingCount(1)).IsEqualTo("1 Einstellung");
        await Assert.That(_De.SettingCount(2)).IsEqualTo("2 Einstellungen");
        await Assert.That(_En.SettingsHitsHint(1, 2)).IsEqualTo("1 hit in 2 groups");
        await Assert.That(_De.SettingsHitsHint(1, 1)).IsEqualTo("1 Treffer in 1 Gruppe");
        await Assert.That(_En.NoSettingMatches("<b>x</b>")).IsEqualTo("No setting matches \"<b>x</b>\".");
        await Assert.That(_De.NoSettingMatches("zzz")).IsEqualTo("Keine Einstellung passt zu „zzz“.");
        await Assert.That(_En.TabEdits(1)).IsEqualTo("1 edit waiting for Apply");
        await Assert.That(_En.TabEdits(2)).IsEqualTo("2 edits waiting for Apply");
        await Assert.That(_De.TabEdits(1)).IsEqualTo("1 Änderung wartet auf Übernehmen");
        await Assert.That(_De.TabEdits(3)).IsEqualTo("3 Änderungen warten auf Übernehmen");
        await Assert.That(_En.RefusedApplyKeeps("a: 'x' is refused.")).IsEqualTo("a: 'x' is refused. Apply keeps the old value.");
        await Assert.That(_De.RefusedApplyKeeps("a.")).IsEqualTo("a. Übernehmen behält den alten Wert.");
        await Assert.That(_De.DefaultIs("0")).IsEqualTo("Standard: 0");
        await Assert.That(_De.RangeIs("0", "9")).IsEqualTo("Bereich: 0 bis 9");
        await Assert.That(_En.BaseOwner).IsEqualTo("Base");
        await Assert.That(_De.BaseOwner).IsEqualTo("Basis");
    }

    [Test]
    public async Task TipHoldsDescriptionDefaultAndRangeWhenThereIsOne()
    {
        SettingRow number = _Row("sample.counter.startValue", "sample", "Sample", "Sample Application") with
        {
            Description = "The value a new counter starts with.",
            Type = "I64",
            DefaultText = "1000000",
        };

        string withRange = SettingsPageModel.Tip(_En, number, new SettingRange("0", "1 000 000"));
        string withoutRange = SettingsPageModel.Tip(_En, number, null);
        string german = SettingsPageModel.Tip(_De, number, new SettingRange("0", "9"));

        await Assert.That(withRange).IsEqualTo("The value a new counter starts with.\nDefault: 1 000 000\nRange: 0 to 1 000 000");
        await Assert.That(withoutRange).IsEqualTo("The value a new counter starts with.\nDefault: 1 000 000");
        await Assert.That(german).IsEqualTo("The value a new counter starts with.\nStandard: 1 000 000\nBereich: 0 bis 9");
    }

    [Test]
    public async Task TipShowsALimitDefaultInItsUnitAnEmptyDefaultAsQuotesAndNoDescriptionLine()
    {
        SettingRow limit = _Row("messages.entries", "messages", "Messages", "Base", _Count);
        SettingRow empty = _Row("sample.note", "sample", "Sample", "Sample Application") with { DefaultText = string.Empty, Description = string.Empty };
        SettingRow text = _Row("sample.code", "sample", "Sample", "Sample Application") with { DefaultText = "12345" };

        await Assert.That(SettingsPageModel.Tip(_En, limit, null)).IsEqualTo("A setting.\nDefault: 10 000");
        await Assert.That(SettingsPageModel.Tip(_En, empty, null)).IsEqualTo("Default: \"\"");
        await Assert.That(SettingsPageModel.Tip(_En, text, null)).IsEqualTo("A setting.\nDefault: 12345").Because("only a whole-number type groups");
        await Assert.That(() => SettingsPageModel.Tip(null!, text, null)).Throws<ArgumentNullException>();
        await Assert.That(() => SettingsPageModel.Tip(_En, null!, null)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task RangeOfALimitANumberAndASettingWithoutBounds()
    {
        LimitDefinition definition = new("sample.maxThings", NetworkInspector.Limits.Utility.LimitUnits.Count, 1_000, 10, 10_000_000,
            new LimitTexts("Things", "The most things.", "Many things fill the memory.", "Memory stays bounded.", "At 20 the 21st thing is refused.",
                "At 1,000,000 a million things fit.", "Things are never refused."));

        SettingRange? limit = SettingsPageModel.RangeOf(Setting.FromLimit(definition));
        SettingRange? number = SettingsPageModel.RangeOf(Setting.I64("sample.start", "Start", "sample", 0, 0, 1_000_000));
        SettingRange? negative = SettingsPageModel.RangeOf(Setting.I64("sample.offset", "Offset", "sample", 0, -5_000, 5));
        SettingRange? oneSided = SettingsPageModel.RangeOf(Setting.I64("sample.low", "Low", "sample", 0, 0));
        SettingRange? text = SettingsPageModel.RangeOf(Setting.String("sample.name", "Name", "sample", "x"));

        await Assert.That(limit).IsEqualTo(new SettingRange("10", "10 000 000"));
        await Assert.That(number).IsEqualTo(new SettingRange("0", "1 000 000"));
        await Assert.That(negative).IsEqualTo(new SettingRange("-5 000", "5"));
        await Assert.That(oneSided).IsNull();
        await Assert.That(text).IsNull();
        await Assert.That(() => SettingsPageModel.RangeOf(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task CutForDisplayAndWebMessagesClipNeverSplitSurrogatePairs()
    {
        string input = new string('a', SettingsPageModel.AddressDisplayCut - 1) + "\U0001F600" + "tail";

        string pageClip = SettingsPageModel.CutForDisplay(input);
        string messageClip = WebMessages.Clip(input);

        await Assert.That(pageClip).IsEqualTo(new string('a', SettingsPageModel.AddressDisplayCut - 1) + "…");
        await Assert.That(messageClip).IsEqualTo(new string('a', SettingsPageModel.AddressDisplayCut - 1) + "…");
        await Assert.That(JsonSerializer.SerializeToUtf8Bytes(pageClip).Length).IsGreaterThan(0);
        await Assert.That(JsonSerializer.SerializeToUtf8Bytes(messageClip).Length).IsGreaterThan(0);
    }

    /// <summary>A row of the Application scope.</summary>
    /// <param name="key">The key.</param>
    /// <param name="group">The group.</param>
    /// <param name="groupName">The group's UI name.</param>
    /// <param name="owner">The owner.</param>
    /// <param name="limit">The limit facts, or null.</param>
    /// <returns>The row.</returns>
    private static SettingRow _Row(string key, string group, string groupName, string owner, LimitRowFacts? limit =
        null) =>
        new(key, key == "ui.theme" ? "Theme" : key, key == "ui.theme" ? "Dark or light colors." : "A setting.", group, groupName, owner,
            SettingScopeId.Application, limit is null
                ? "String"
                : "Limit", "v", "v", null, SettingRowState.Default, null, null, limit);
}
