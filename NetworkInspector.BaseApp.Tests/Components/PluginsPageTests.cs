// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The Plugins page's code: what an entry shows (<see cref="PluginsPage.EntryOf"/> and its parts: tone, state
/// word, title,
/// second line, facts, the contribution summary), the cut of plugin text for one line, the details content (groups by
/// kind, the fields
/// the entry leaves out), the copy line, the find of the selected plugin by its place, and the kind words of the base
/// texts in English
/// and German.</summary>
/// <remarks>Host effect: Contained (in-process values, no browser).</remarks>
public sealed class PluginsPageEntryTests
{
    #region Helpers

    /// <summary>The English texts.</summary>
    private static readonly BaseTexts _En = new();

    /// <summary>The German texts.</summary>
    private static readonly BaseTexts _De = new BaseTextsGerman();

    /// <summary>A plugin row.</summary>
    /// <param name="state">The state.</param>
    /// <param name="reason">The reason, or null.</param>
    /// <param name="version">The version; empty for a file the scan could not read.</param>
    /// <param name="path">The plugin file.</param>
    /// <param name="kinds">The kinds; null for <c>sample</c>.</param>
    /// <param name="license">The license.</param>
    /// <param name="items">The contributions in record order; the counts are built from them as the host builds
    /// them.</param>
    /// <param name="loadTime">The load time, or null.</param>
    /// <param name="uiName">The UI name.</param>
    /// <param name="name">The unique name.</param>
    /// <returns>The row: requires <c>2.0.0 ≤ host</c>, 2 faults, origin Setting.</returns>
    private static PluginRow _Row(PluginState state = PluginState.Loaded, string? reason = null, string version = "1.2.0",
        string path = @"C:\plugins\Sample.dll", string[]? kinds = null, string license = "MIT", ContributionItem[]? items = null,
        TimeSpan? loadTime = null, string uiName = "Sample", string name = "test.sample")
    {
        ContributionItem[] all = items ?? [];
        ContributionCount[] counts = [.. all.GroupBy(static item => item.Kind, StringComparer.Ordinal)
            .Select(static group => new ContributionCount(group.Key, group.Count()))];
        return new PluginRow(uiName, name, version, "2.0.0 ≤ host", kinds ?? ["sample"], path, state, reason, license, counts, loadTime,
            2,
            PluginOrigin.Setting, all);
    }

    /// <summary>A contribution of a kind.</summary>
    /// <param name="kind">The kind id.</param>
    /// <param name="name">The name; the kind id followed by <c>.x</c> when null.</param>
    /// <returns>The item, described as <c>about {name}</c>.</returns>
    private static ContributionItem _Item(string kind, string? name = null) => new(kind, name ?? kind + ".x", "about " + (name
        ?? kind + ".x"));

    /// <summary>The counts of kinds in the given order.</summary>
    /// <param name="counts">Pairs of kind id and count.</param>
    /// <returns>The counts.</returns>
    private static ContributionCount[] _Counts(params (string Kind, int Count)[] counts) =>
        [.. counts.Select(static pair => new ContributionCount(pair.Kind, pair.Count))];

    #endregion

    #region Tone, state word, title, second line

    [Test]
    [Arguments(PluginState.Loaded, EntryTone.Done, "loaded")]
    [Arguments(PluginState.Starting, EntryTone.Running, "starting")]
    [Arguments(PluginState.Waiting, EntryTone.Running, "waiting")]
    [Arguments(PluginState.Failed, EntryTone.Failed, "failed")]
    [Arguments(PluginState.Skipped, EntryTone.Idle, "skipped")]
    [Arguments((PluginState)99, EntryTone.Idle, "skipped")]
    public async Task EachStateHasItsToneAndValue(PluginState state, EntryTone tone, string value)
    {
        await Assert.That(PluginsPage.ToneOf(state)).IsEqualTo(tone);
        await Assert.That(PluginsPage.StateValueOf(state)).IsEqualTo(value);
    }

    [Test]
    public async Task LoadedEntryShowsToneWordTitlePathAndFacts()
    {
        PluginRow row = _Row(items: [_Item("command"), _Item("page")], loadTime: TimeSpan.FromMilliseconds(12.4));

        EntryView view = PluginsPage.EntryOf(row, _En, []);

        await Assert.That(view.Tone).IsEqualTo(EntryTone.Done);
        await Assert.That(view.StateWord).IsEqualTo("loaded");
        await Assert.That(view.Title).IsEqualTo("Sample 1.2.0");
        await Assert.That(view.Detail).IsEqualTo(@"C:\plugins\Sample.dll");
        await Assert.That(view.Facts).IsEquivalentTo(["sample", "MIT", "1 page · 1 command", "12 ms"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task GermanEntryShowsTheGermanStateWordAndSummary()
    {
        EntryView view = PluginsPage.EntryOf(_Row(PluginState.Failed, "broken"), _De, []);

        await Assert.That(view.StateWord).IsEqualTo("fehlgeschlagen");
        await Assert.That(view.Facts).Contains("keine Beiträge");
    }

    [Test]
    public async Task EntryOfRefusesNull()
    {
        await Assert.That(() => PluginsPage.EntryOf(null!, _En, [])).Throws<ArgumentNullException>();
        await Assert.That(() => PluginsPage.EntryOf(_Row(), null!, [])).Throws<ArgumentNullException>();
        await Assert.That(() => PluginsPage.EntryOf(_Row(), _En, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AnEntryCarriesTheToolsItWasGiven()
    {
        Tool details = new("first", "First", Icons.About, "First tool", static () => Task.CompletedTask);

        EntryView view = PluginsPage.EntryOf(_Row(), _En, [details]);

        await Assert.That(view.Tools).IsEquivalentTo([details], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("1.2.0", @"C:\plugins\Sample.dll", "Sample", "Sample 1.2.0")]
    [Arguments("", @"C:\plugins\NetworkInspector.Jobs.dll", "NetworkInspector.Jobs", "NetworkInspector.Jobs.dll")]
    [Arguments("", "", "Fallback", "Fallback")]
    [Arguments("", "", " ", "—")]
    public async Task TitleIsNameAndVersionOrTheFileName(string version, string path, string uiName, string expected) =>
        await Assert.That(PluginsPage.TitleOf(_Row(version: version, path: path, uiName: uiName))).IsEqualTo(expected);

    [Test]
    [Arguments(PluginState.Loaded)]
    [Arguments(PluginState.Failed)]
    public async Task SecondLineIsThePathWithTheFullPathAsTooltip(PluginState state)
    {
        EntryView view = PluginsPage.EntryOf(_Row(state, "broken"), _En, []);

        await Assert.That(view.Detail).IsEqualTo(@"C:\plugins\Sample.dll");
        await Assert.That(view.DetailTip).IsEqualTo(@"C:\plugins\Sample.dll");
    }

    [Test]
    public async Task WithoutPathThereIsNoSecondLineAndNoTooltip()
    {
        EntryView view = PluginsPage.EntryOf(_Row(path: string.Empty), _En, []);

        await Assert.That(view.Detail).IsNull();
        await Assert.That(view.DetailTip).IsNull();
    }

    [Test]
    [Arguments(PluginState.Failed, "missing setting x")]
    [Arguments(PluginState.Skipped, "not a plugin assembly")]
    public async Task FailedOrSkippedPluginHasTheReasonLine(PluginState state, string reason)
    {
        EntryNote? note = PluginsPage.EntryOf(_Row(state, reason), _En, []).Note;

        await Assert.That(note).IsEqualTo(new EntryNote(reason, "plugin-reason"));
    }

    [Test]
    [Arguments(PluginState.Loaded, "superseded")]
    [Arguments(PluginState.Waiting, "waiting")]
    [Arguments(PluginState.Starting, "starting")]
    [Arguments(PluginState.Failed, null)]
    [Arguments(PluginState.Failed, "")]
    [Arguments(PluginState.Skipped, " ")]
    public async Task OtherRowsHaveNoReasonLine(PluginState state, string? reason) =>
        await Assert.That(PluginsPage.NoteOf(_Row(state, reason))).IsNull();

    [Test]
    public async Task LongReasonIsCutForTheLine()
    {
        string reason = "long reason: " + new string('r', 1_987);

        EntryNote? note = PluginsPage.NoteOf(_Row(PluginState.Failed, reason));

        await Assert.That(note?.Text).IsEqualTo(reason[..601]);
    }

    [Test]
    public async Task NoteOfRefusesNull() =>
        await Assert.That(() => PluginsPage.NoteOf(null!)).Throws<ArgumentNullException>();

    #endregion

    #region Facts and summary

    [Test]
    public async Task WaitingPluginHasNoSummaryAndNoLoadTime() =>
        await Assert.That(PluginsPage.FactsOf(_Row(PluginState.Waiting), _En)).IsEquivalentTo(["sample", "MIT", "", ""],
            CollectionOrdering.Matching);

    [Test]
    public async Task UnreadFileLeavesOutKindsAndAnEmptyLicense() =>
        await Assert.That(PluginsPage.FactsOf(_Row(PluginState.Skipped, "not a plugin assembly", kinds: [], license: string.Empty), _En))
            .IsEquivalentTo(["", "", "no contributions", ""], CollectionOrdering.Matching);

    [Test]
    public async Task AMissingFactKeepsThePositionsOfTheOthers() =>
        await Assert.That(PluginsPage.FactsOf(_Row(license: string.Empty, loadTime: TimeSpan.FromMilliseconds(3)), _En))
            .IsEquivalentTo(["sample", "", "no contributions", "3 ms"], CollectionOrdering.Matching);

    [Test]
    public async Task SeveralKindsJoinWithACommaInTheKindsFact() =>
        await Assert.That(PluginsPage.FactsOf(_Row(kinds: ["sample", "other"]), _En)[0]).IsEqualTo("sample, other");

    [Test]
    public async Task SummaryWithoutContributionSaysSo()
    {
        await Assert.That(PluginsPage.SummaryOf([], _En)).IsEqualTo("no contributions");
        await Assert.That(PluginsPage.SummaryOf([], _De)).IsEqualTo("keine Beiträge");
    }

    [Test]
    public async Task SummaryUsesTheSingularForOne() =>
        await Assert.That(PluginsPage.SummaryOf(_Counts(("page", 1)), _En)).IsEqualTo("1 page");

    [Test]
    public async Task SummaryPutsPagesBeforeCommandsAndUsesThePlural() =>
        await Assert.That(PluginsPage.SummaryOf(_Counts(("command", 1), ("page", 2)), _En)).IsEqualTo("2 pages · 1 command");

    [Test]
    public async Task SummaryOfFourKindsNamesAll() =>
        await Assert.That(PluginsPage.SummaryOf(_Counts(("action", 1), ("command", 4), ("menuentry", 1), ("page", 1)), _En))
            .IsEqualTo("1 page · 4 commands · 1 menu entry · 1 action");

    [Test]
    public async Task SummaryOfMoreThanFourKindsEndsWithTheRest()
    {
        ContributionCount[] counts = _Counts(("welcome", 1), ("texts", 2), ("action", 1), ("command", 4), ("menuentry", 1), ("page", 1));

        await Assert.That(PluginsPage.SummaryOf(counts, _En)).IsEqualTo("1 page · 4 commands · 1 menu entry · 1 action · +2 more");
        await Assert.That(PluginsPage.SummaryOf(counts, _De)).IsEqualTo("1 Seite · 4 Befehle · 1 Menüeintrag · 1 Aktion · +2 weitere");
    }

    [Test]
    public async Task SummaryInGermanUsesTheGermanSingularAndPlural() =>
        await Assert.That(PluginsPage.SummaryOf(_Counts(("command", 1), ("page", 2)), _De)).IsEqualTo("2 Seiten · 1 Befehl");

    [Test]
    public async Task UnknownKindsFollowTheKnownOnesInTheirOrderAndShowTheirId() =>
        await Assert.That(PluginsPage.SummaryOf(_Counts(("zeta", 1), ("alpha", 2), ("page", 1)), _En)).IsEqualTo("1 page · 1 zeta · 2 alpha");

    [Test]
    public async Task SummaryRefusesNull()
    {
        await Assert.That(() => PluginsPage.SummaryOf(null!, _En)).Throws<ArgumentNullException>();
        await Assert.That(() => PluginsPage.SummaryOf([], null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task LoadTimeIsWholeMilliseconds() =>
        await Assert.That(PluginsPage.LoadTimeOf(TimeSpan.FromMilliseconds(12.4))).IsEqualTo("12 ms");

    #endregion

    #region One-line cut

    [Test]
    [Arguments(0, 0)]
    [Arguments(600, 600)]
    [Arguments(601, 601)]
    [Arguments(602, 601)]
    [Arguments(5_025, 601)]
    public async Task LineTextKeepsOneCharacterMoreThanTheTooltip(int length, int kept)
    {
        string text = new('x', length);

        await Assert.That(PluginsPage.LineText(text)).IsEqualTo(text[..kept]);
    }

    [Test]
    public async Task LineTextNeverSplitsASurrogatePair()
    {
        string text = new string('x', 600) + "😀" + new string('y', 10);

        string line = PluginsPage.LineText(text);

        await Assert.That(line).IsEqualTo(new string('x', 600) + "😀");
    }

    [Test]
    public async Task LineTextKeepsMarkupAsCharacters() =>
        await Assert.That(PluginsPage.LineText("<script>alert(1)</script>")).IsEqualTo("<script>alert(1)</script>");

    [Test]
    public async Task LineTextRefusesNull() =>
        await Assert.That(() => PluginsPage.LineText(null!)).Throws<ArgumentNullException>();

    #endregion

    #region Expanded part

    [Test]
    public async Task GroupsFollowTheKindOrderWithTheItemsInRecordOrder()
    {
        PluginRow row = _Row(items: [_Item("command", "b"), _Item("welcome"), _Item("page"), _Item("command", "a"), _Item("zeta")]);

        IReadOnlyList<ContributionGroup> groups = PluginsPage.GroupsOf(row);

        await Assert.That(groups.Select(static group => group.Kind)).IsEquivalentTo(["page", "command", "welcome", "zeta"], CollectionOrdering
            .Matching);
        await Assert.That(groups[1].Items.Select(static item => item.Name)).IsEquivalentTo(["b", "a"], CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task PluginWithoutContributionsHasNoGroup() =>
        await Assert.That(PluginsPage.GroupsOf(_Row())).IsEmpty();

    [Test]
    public async Task CountWithoutItemsGivesNoGroup()
    {
        PluginRow row = _Row() with { Contributions = _Counts(("command", 1)) };

        await Assert.That(PluginsPage.GroupsOf(row)).IsEmpty();
    }

    [Test]
    public async Task LoadedPluginFieldsAreNameHostOriginAndFaults()
    {
        IReadOnlyList<DetailsField> fields = PluginsPage.FieldsOf(_Row(), _En);

        await Assert.That(fields.Select(static field => field.Id)).IsEquivalentTo(["name", "requiresHost", "origin", "faults"], CollectionOrdering
            .Matching);
        await Assert.That(fields.Select(static field => field.Label)).IsEquivalentTo(["Name", "Requires host", "Origin", "Faults"],
            CollectionOrdering.Matching);
        await Assert.That(fields.Select(static field => field.Value)).IsEquivalentTo(["test.sample", "2.0.0 ≤ host", "Setting", "2"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task FailedPluginFieldsAddTheFullReason()
    {
        string reason = "plugin test.sample failed to start: " + new string('r', 2_000);

        IReadOnlyList<DetailsField> fields = PluginsPage.FieldsOf(_Row(PluginState.Failed, reason), _En);

        await Assert.That(fields.Select(static field => field.Id)).IsEquivalentTo(["name", "requiresHost", "origin", "faults", "reason"],
            CollectionOrdering.Matching);
        await Assert.That(fields[4].Value).IsEqualTo(reason);
        await Assert.That(fields[4].Long).IsTrue();
    }

    [Test]
    public async Task ReasonOfALoadedPluginShowsInTheFields()
    {
        IReadOnlyList<DetailsField> fields = PluginsPage.FieldsOf(_Row(reason: "superseded"), _En);

        await Assert.That(fields.Select(static field => field.Id)).IsEquivalentTo(["name", "requiresHost", "origin", "faults", "reason"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task AbsentHostShowsADashAndGermanLabels()
    {
        IReadOnlyList<DetailsField> fields = PluginsPage.FieldsOf(_Row() with { RequiresHost = string.Empty }, _De);

        await Assert.That(fields[1].Value).IsEqualTo("—");
        await Assert.That(fields.Select(static field => field.Label)).IsEquivalentTo(["Name", "Braucht Host", "Herkunft", "Fehler"],
            CollectionOrdering.Matching);
        await Assert.That(fields[2].Value).IsEqualTo("Einstellung");
    }

    [Test]
    public async Task HostOriginAndFaultsCarryTheirTooltipAndNameAndReasonNone()
    {
        IReadOnlyList<DetailsField> fields = PluginsPage.FieldsOf(_Row(PluginState.Failed, "boom"), _En);

        await Assert.That(fields.Where(static field => field.Tip is not null).Select(static field => field.Id))
            .IsEquivalentTo(
            ["requiresHost", "origin", "faults"], CollectionOrdering.Matching);
        await Assert.That(fields.Single(static field => field.Id == "faults").Tip)
            .IsEqualTo("Faults contained since the start: exceptions and timeouts of calls into the plugin; refusals do not count");
        await Assert.That(fields.Single(static field => field.Id == "reason").Long).IsTrue();
    }

    [Test]
    [Arguments(PluginOrigin.BuiltIn, "builtIn")]
    [Arguments(PluginOrigin.Application, "application")]
    [Arguments(PluginOrigin.Setting, "setting")]
    public async Task OriginWordIsTheListValue(PluginOrigin origin, string word) =>
        await Assert.That(PluginsPage.OriginWord(origin)).IsEqualTo(word);

    #endregion

    #region Copy line and row identity

    [Test]
    public async Task CopyLineHoldsEveryFieldTabSeparated()
    {
        PluginRow row = _Row(PluginState.Failed, "broken", items: [_Item("page")], loadTime: TimeSpan.FromMilliseconds(3));

        await Assert.That(PluginsPage.CopyLineOf(row, _En)).IsEqualTo(
            "Sample\ttest.sample\t1.2.0\t2.0.0 ≤ host\tsample\tC:\\plugins\\Sample.dll\tfailed\tbroken\tSetting\tMIT\t1 page\t2\t3 ms");
    }

    [Test]
    public async Task CopyLineLeavesAbsentValuesEmpty() =>
        await Assert.That(PluginsPage.CopyLineOf(_Row(), _En)).IsEqualTo(
            "Sample\ttest.sample\t1.2.0\t2.0.0 ≤ host\tsample\tC:\\plugins\\Sample.dll\tloaded\t\tSetting\tMIT\tno contributions\t2\t");

    [Test]
    public async Task TheSelectedPlaceIsFoundAgainWithItsNewState()
    {
        PluginPageRow selected = new(1, _Row());
        PluginPageRow changed = new(1, _Row(PluginState.Failed, "plugins.abandonedCalls") with { Faults = 3 });
        PluginPageRow[] rows = [new(0, _Row(name: "test.first", path: @"C:\plugins\First.dll")), changed];

        PluginPageRow? found = PluginsPage.FindPlace(rows, selected);

        await Assert.That(found).IsSameReferenceAs(changed);
    }

    [Test]
    public async Task AnotherPluginAtThePlaceOrAPlaceBeyondTheRowsIsGone()
    {
        PluginPageRow selected = new(1, _Row());
        PluginPageRow[] otherName = [new(0, _Row()), new(1, _Row(name: "test.other"))];
        PluginPageRow[] otherFile = [new(0, _Row()), new(1, _Row(path: @"C:\plugins\Other.dll"))];
        PluginPageRow[] shorter = [new(0, _Row())];

        await Assert.That(PluginsPage.FindPlace(otherName, selected)).IsNull();
        await Assert.That(PluginsPage.FindPlace(otherFile, selected)).IsNull();
        await Assert.That(PluginsPage.FindPlace(shorter, selected)).IsNull();
        await Assert.That(PluginsPage.FindPlace([], selected)).IsNull();
        await Assert.That(PluginsPage.FindPlace(shorter, new PluginPageRow(-1, _Row()))).IsNull();
        await Assert.That(() => PluginsPage.FindPlace(null!, selected)).Throws<ArgumentNullException>();
        await Assert.That(() => PluginsPage.FindPlace(shorter, null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Kind words

    [Test]
    [Arguments("command", "command", "commands", "Befehl", "Befehle")]
    [Arguments("page", "page", "pages", "Seite", "Seiten")]
    [Arguments("popup", "popup", "popups", "Popup", "Popups")]
    [Arguments("widget", "widget", "widgets", "Widget", "Widgets")]
    [Arguments("settings", "setting group", "setting groups", "Einstellungsgruppe", "Einstellungsgruppen")]
    [Arguments("status", "status field", "status fields", "Statusfeld", "Statusfelder")]
    [Arguments("statusitem", "status item", "status items", "Statuselement", "Statuselemente")]
    [Arguments("menuentry", "menu entry", "menu entries", "Menüeintrag", "Menüeinträge")]
    [Arguments("menusubmenu", "submenu", "submenus", "Untermenü", "Untermenüs")]
    [Arguments("action", "action", "actions", "Aktion", "Aktionen")]
    [Arguments("subjectkind", "subject kind", "subject kinds", "Gegenstandsart", "Gegenstandsarten")]
    [Arguments("closeimpact", "close line", "close lines", "Schließhinweis", "Schließhinweise")]
    [Arguments("closingwork", "piece of closing work", "pieces of closing work", "Abschlussaufgabe", "Abschlussaufgaben")]
    [Arguments("welcome", "Welcome content", "Welcome content", "Willkommensinhalt", "Willkommensinhalte")]
    [Arguments("texts", "text set", "text sets", "Textsatz", "Textsätze")]
    [Arguments("custom", "custom", "custom", "custom", "custom")]
    public async Task EveryKindHasItsWordsInBothNumbersAndLanguages(string kind, string one, string many, string eins,
        string viele)
    {
        await Assert.That(_En.ContributionKindWords(kind, 1)).IsEqualTo(one);
        await Assert.That(_En.ContributionKindWords(kind, 2)).IsEqualTo(many);
        await Assert.That(_De.ContributionKindWords(kind, 1)).IsEqualTo(eins);
        await Assert.That(_De.ContributionKindWords(kind, 2)).IsEqualTo(viele);
    }

    [Test]
    public async Task ZeroTakesThePlural() =>
        await Assert.That(_En.ContributionKindWords("page", 0)).IsEqualTo("pages");

    [Test]
    [Arguments("command", 4, "Commands · 4", "Befehle · 4")]
    [Arguments("menuentry", 1, "Menu entry · 1", "Menüeintrag · 1")]
    [Arguments("welcome", 1, "Welcome content · 1", "Willkommensinhalt · 1")]
    [Arguments("", 1, " · 1", " · 1")]
    public async Task HeadingIsTheCapitalWordsAndTheCount(string kind, int count, string english, string german)
    {
        await Assert.That(_En.ContributionKindHeading(kind, count)).IsEqualTo(english);
        await Assert.That(_De.ContributionKindHeading(kind, count)).IsEqualTo(german);
    }

    [Test]
    public async Task CountPartAndRestPartInBothLanguages()
    {
        await Assert.That(_En.ContributionKindCount("command", 4)).IsEqualTo("4 commands");
        await Assert.That(_De.ContributionKindCount("command", 1)).IsEqualTo("1 Befehl");
        await Assert.That(_En.MoreContributionKinds(3)).IsEqualTo("+3 more");
        await Assert.That(_De.MoreContributionKinds(3)).IsEqualTo("+3 weitere");
    }

    #endregion
}
