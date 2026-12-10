// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The logic of the component list: the admitted plugins of a scan, the groups in their fixed order with
/// plugins and their
/// dependencies, the literal filter over name, package id, version, license, and holder, the narrowed groups with their
/// count, and
/// the links that may become anchors, and the license popup's summary line (licenses counted most frequent first, ties
/// by name).</summary>
/// <remarks>Pure functions in the test process (Contained).</remarks>
public sealed class LicenseEntriesTests
{
    #region Fixtures

    /// <summary>The English texts (group titles, <c>not stated</c>).</summary>
    private static readonly BaseTexts _T = new();

    /// <summary>An inventory entry.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    /// <param name="license">The license.</param>
    /// <param name="requiredBy">What requires it, or null.</param>
    /// <returns>The entry: version 1.0.0, holder <c>Copyright (c) {name}</c>, a link, and a text.</returns>
    private static LicenseEntry _Entry(LicenseEntryKind kind, string name, string license = "MIT", string? requiredBy =
        null) =>
        new(kind, name, "1.0.0", license, "Copyright (c) " + name, license + " text", "https://example.org/" + name, requiredBy);

    /// <summary>A plugin identity.</summary>
    /// <param name="name">The plugin name.</param>
    /// <param name="uiName">The UI name.</param>
    /// <returns>The identity at version 2.0.0.</returns>
    private static PluginIdentity _Identity(string name, string uiName) =>
        new(name, uiName, "A plugin.", "2.0.0", "1.0", ["sample"], "plugins/" + name + ".dll", name + ".Entry", BuiltIn: false);

    /// <summary>A line with the given facts and nothing else.</summary>
    /// <param name="name">The shown name.</param>
    /// <param name="packageId">The package id, or null.</param>
    /// <param name="version">The version.</param>
    /// <param name="license">The license.</param>
    /// <param name="holder">The holder, or null.</param>
    /// <returns>The line; link, required by, and text hold the word <c>hidden</c>.</returns>
    private static LicenseLine _Line(string name, string? packageId = null, string version = "1.0.0", string license = "MIT",
        string? holder = null) =>
        new(0, name, name, packageId, version, license, holder, "https://hidden.example", "hidden", "hidden", Dependency: false);

    #endregion

    #region Plugins of a scan

    [Test]
    public async Task OnlyAdmittedRowsWithAnIdentityAreListedWithTheirFirstPluginEntryAndTheirDependencies()
    {
        LicenseInventory inventory = new([
            _Entry(LicenseEntryKind.Plugin, "Sample.Plugin"),
            _Entry(LicenseEntryKind.PluginDependency, "Sample.Library"),
            _Entry(LicenseEntryKind.Plugin, "Sample.Second"),
            _Entry(LicenseEntryKind.PluginDependency, "Sample.Other"),
        ]);
        ScannedPlugin[] rows =
        [
            new(_Identity("sample", "Sample plugin"), "a.dll", PluginState.Waiting, null, inventory),
            new(_Identity("skipped", "Skipped plugin"), "b.dll", PluginState.Skipped, "older", inventory),
            new(_Identity("failed", "Failed plugin"), "c.dll", PluginState.Failed, "broken", inventory),
            new(null, "missing", PluginState.Waiting, null, null),
            new(_Identity("bare", "Bare plugin"), "d.dll", PluginState.Waiting, null, null),
        ];

        IReadOnlyList<PluginLicenses> plugins = LicenseEntries.PluginsOf(rows);

        await Assert.That(plugins.Select(static plugin => plugin.Identity.Name)).IsEquivalentTo(["sample", "bare"],
            CollectionOrdering.Matching);
        await Assert.That(plugins[0].Entry?.Name).IsEqualTo("Sample.Plugin");
        await Assert.That(plugins[0].Dependencies.Select(static entry => entry.Name))
            .IsEquivalentTo(["Sample.Library", "Sample.Other"], CollectionOrdering.Matching);
        await Assert.That(plugins[1].Entry).IsNull();
        await Assert.That(plugins[1].Dependencies).IsEmpty();
    }

    [Test]
    public async Task NoRowsListNoPluginAndNullRowsAreRefused()
    {
        await Assert.That(LicenseEntries.PluginsOf([])).IsEmpty();
        await Assert.That(() => LicenseEntries.PluginsOf(null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Groups

    [Test]
    public async Task GroupsComeInTheFixedOrderAndAKindWithoutEntriesIsLeftOut()
    {
        LicenseEntry[] entries =
        [
            _Entry(LicenseEntryKind.Component, "B.Component"),
            _Entry(LicenseEntryKind.Application, "app"),
            _Entry(LicenseEntryKind.Asset, "font"),
            _Entry(LicenseEntryKind.Component, "A.Component", requiredBy: "B.Component"),
        ];

        IReadOnlyList<LicenseGroup> groups = LicenseEntries.GroupsOf(_T, entries, []);

        await Assert.That(groups.Select(static group => group.Id)).IsEquivalentTo(["application", "components", "assets"], CollectionOrdering
            .Matching);
        await Assert.That(groups.Select(static group => group.Title)).IsEquivalentTo(["Application", "Components", "Assets"], CollectionOrdering
            .Matching);
        await Assert.That(groups[1].Lines.Select(static line => line.Name)).IsEquivalentTo(["B.Component", "A.Component"], CollectionOrdering
            .Matching)
            .Because("inventory order within a group");
        await Assert.That(groups.SelectMany(static group => group.Lines).Select(static line => line.Index))
            .IsEquivalentTo([0, 1, 2, 3], CollectionOrdering.Matching);
        await Assert.That(groups[1].Lines[1].RequiredBy).IsEqualTo("B.Component");
        await Assert.That(groups[1].Lines[1].Key).IsEqualTo("Component/A.Component/1.0.0");
        await Assert.That(groups[1].Lines[1].PackageId).IsNull();
        await Assert.That(groups[1].Lines[1].Dependency).IsFalse();
        await Assert.That(LicenseEntries.GroupsOf(_T, [], [])).IsEmpty();
    }

    [Test]
    public async Task APluginShowsItsUiNameAndPackageIdAndItsDependenciesUnderItAPluginWithoutInventoryIsNotStated()
    {
        PluginLicenses sample = new(_Identity("sample", "Sample plugin"), _Entry(LicenseEntryKind.Plugin, "Sample.Plugin"),
            [
                _Entry(LicenseEntryKind.PluginDependency, "Sample.Library"),
                _Entry(LicenseEntryKind.PluginDependency, "Sample.Json", requiredBy: "Sample.Library"),
            ]);
        PluginLicenses bare = new(_Identity("bare", "Bare plugin"), null, []);

        IReadOnlyList<LicenseGroup> groups = LicenseEntries.GroupsOf(_T, [_Entry(LicenseEntryKind.Runtime, "runtime")], [
            sample, bare]);
        IReadOnlyList<LicenseLine> lines = groups[1].Lines;

        await Assert.That(groups.Select(static group => group.Id)).IsEquivalentTo(["runtime", "plugins"], CollectionOrdering
            .Matching);
        await Assert.That(lines.Select(static line => line.Name))
            .IsEquivalentTo(["Sample plugin", "Sample.Library", "Sample.Json", "Bare plugin"], CollectionOrdering.Matching);
        await Assert.That(lines[0].PackageId).IsEqualTo("Sample.Plugin");
        await Assert.That(lines[0].Key).IsEqualTo("plugin/sample");
        await Assert.That(lines[0].Dependency).IsFalse();
        await Assert.That(lines[1].Dependency).IsTrue();
        await Assert.That(lines[1].Key).IsEqualTo("plugin/sample/PluginDependency/Sample.Library/1.0.0");
        await Assert.That(lines[1].RequiredBy).IsEqualTo("Sample plugin").Because("a dependency without its own fact is required by its plugin");
        await Assert.That(lines[2].RequiredBy).IsEqualTo("Sample.Library").Because("its own fact wins");
        await Assert.That(lines[3]).IsEqualTo(new LicenseLine(4, "plugin/bare", "Bare plugin", null, "2.0.0", "not stated", null, null, null, string.Empty,
            Dependency: false));
    }

    [Test]
    public async Task GroupsRefuseMissingArguments()
    {
        await Assert.That(() => LicenseEntries.GroupsOf(null!, [], [])).Throws<ArgumentNullException>();
        await Assert.That(() => LicenseEntries.GroupsOf(_T, null!, [])).Throws<ArgumentNullException>();
        await Assert.That(() => LicenseEntries.GroupsOf(_T, [], null!)).Throws<ArgumentNullException>();
        await Assert.That(() => LicenseEntries.CountLines(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task CountLinesSumsEveryGroup()
    {
        LicenseGroup one = new("components", "Components", [_Line("a")]);
        LicenseGroup two = new("plugins", "Plugins", [_Line("b"), _Line("c")]);

        await Assert.That(LicenseEntries.CountLines([])).IsEqualTo(0);
        await Assert.That(LicenseEntries.CountLines([one])).IsEqualTo(1);
        await Assert.That(LicenseEntries.CountLines([one, two])).IsEqualTo(3);
    }

    [Test]
    public async Task TheCompositionBuildRefusesMissingArguments()
    {
        await Assert.That(() => LicenseEntries.GroupsOf(null!, (CoreComposition)null!)).Throws<ArgumentNullException>();
        await Assert.That(() => LicenseEntries.GroupsOf(_T, (CoreComposition)null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Summary

    [Test]
    public async Task LicensesAreCountedMostFrequentFirstAndEqualCountsByName()
    {
        LicenseGroup components = new("components", "Components",
            [_Line("a", license: "MIT"), _Line("b", license: "Apache-2.0"), _Line("c", license: "MIT"), _Line("d", license: "BSD-3-Clause")]);
        LicenseGroup plugins = new("plugins", "Plugins", [_Line("e", license: "apache-1.1"), _Line("f", license: "MIT"), _Line("g", license: "not stated")]);

        IReadOnlyList<LicenseCount> counts = LicenseEntries.CountLicenses([components, plugins]);

        await Assert.That(counts).IsEquivalentTo(
            [new LicenseCount("MIT", 3), new LicenseCount("apache-1.1", 1), new LicenseCount("Apache-2.0", 1), new LicenseCount("BSD-3-Clause", 1),
                new LicenseCount("not stated", 1)],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task LicensesThatDifferOnlyInCaseAreTwoCountsInOrdinalOrder()
    {
        LicenseGroup group = new("components", "Components", [_Line("a", license: "mit"), _Line("b", license: "MIT")]);

        IReadOnlyList<LicenseCount> counts = LicenseEntries.CountLicenses([group]);

        await Assert.That(counts).IsEquivalentTo([new LicenseCount("MIT", 1), new LicenseCount("mit", 1)], CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task NoLinesCountNoLicenseAndMissingGroupsAreRefused()
    {
        await Assert.That(LicenseEntries.CountLicenses([])).IsEmpty();
        await Assert.That(() => LicenseEntries.CountLicenses(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TheSummaryNamesTheEntriesThenEveryLicenseWithItsCount()
    {
        LicenseGroup many = new("components", "Components",
            [_Line("a", license: "MIT"), _Line("b", license: "Apache-2.0"), _Line("c", license: "MIT"), _Line("d", license: "MIT OR Apache-2.0")]);
        LicenseGroup one = new("components", "Components", [_Line("a", license: "MIT")]);

        string manyLine = LicenseEntries.SummaryOf(_T, [many]);
        string oneLine = LicenseEntries.SummaryOf(_T, [one]);
        string noneLine = LicenseEntries.SummaryOf(_T, []);
        string german = LicenseEntries.SummaryOf(new BaseTextsGerman(), [many]);

        await Assert.That(manyLine).IsEqualTo("4 entries · MIT 2 · Apache-2.0 1 · MIT OR Apache-2.0 1");
        await Assert.That(oneLine).IsEqualTo("1 entry · MIT 1");
        await Assert.That(noneLine).IsEqualTo("0 entries");
        await Assert.That(german).IsEqualTo("4 Einträge · MIT 2 · Apache-2.0 1 · MIT OR Apache-2.0 1");
    }

    [Test]
    public async Task TheSummaryRefusesMissingArguments()
    {
        await Assert.That(() => LicenseEntries.SummaryOf(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(() => LicenseEntries.SummaryOf(_T, null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Filter

    [Test]
    [Arguments("aval")]
    [Arguments("PACKAGE.ID")]
    [Arguments("0-alpha")]
    [Arguments("apache")]
    [Arguments("peak works")]
    public async Task ALineMatchesByNamePackageIdVersionLicenseOrHolderIgnoringCase(string text)
    {
        LicenseLine line = _Line("Avalonia", "Package.Id", "0.0.0-alpha.1", "Apache-2.0", "Copyright (c) Peak Works");

        await Assert.That(LicenseEntries.Matches(line, text)).IsTrue();
    }

    [Test]
    public async Task LinkRequiredByAndTextAreNotSearchedAndTheTextIsLiteral()
    {
        LicenseLine line = _Line("Avalonia");

        await Assert.That(LicenseEntries.Matches(line, "hidden")).IsFalse();
        await Assert.That(LicenseEntries.Matches(line, "A.*")).IsFalse().Because("no pattern");
        await Assert.That(LicenseEntries.Matches(_Line("A.*"), "a.*")).IsTrue();
        await Assert.That(() => LicenseEntries.Matches(null!, "a")).Throws<ArgumentNullException>();
        await Assert.That(() => LicenseEntries.Matches(line, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AnEmptyTextNarrowsNothing()
    {
        IReadOnlyList<LicenseGroup> groups = [new("components", "Components", [_Line("a"), _Line("b")])];

        IReadOnlyList<LicenseGroup> shown = LicenseEntries.Narrow(groups, string.Empty, out int matching);

        await Assert.That(shown).IsSameReferenceAs(groups);
        await Assert.That(matching).IsEqualTo(2);
    }

    [Test]
    public async Task ATextLeavesTheMatchingLinesInTheirGroupsInOrderAndGroupsWithoutAMatchLeave()
    {
        IReadOnlyList<LicenseGroup> groups =
        [
            new("components", "Components", [_Line("Avalonia"), _Line("Other"), _Line("Avalonia.Skia")]),
            new("runtime", "Runtime", [_Line("dotnet")]),
            new("plugins", "Plugins", [_Line("Plugin avalonia")]),
        ];

        IReadOnlyList<LicenseGroup> none = LicenseEntries.Narrow(groups, "zzz", out int noneMatching);
        IReadOnlyList<LicenseGroup> one = LicenseEntries.Narrow(groups, "DOTNET", out int oneMatching);
        IReadOnlyList<LicenseGroup> some = LicenseEntries.Narrow(groups, "avalonia", out int someMatching);

        await Assert.That(none).IsEmpty();
        await Assert.That(noneMatching).IsEqualTo(0);
        await Assert.That(one.Select(static group => group.Id)).IsEquivalentTo(["runtime"], CollectionOrdering.Matching);
        await Assert.That(oneMatching).IsEqualTo(1);
        await Assert.That(some.Select(static group => group.Id)).IsEquivalentTo(["components", "plugins"], CollectionOrdering.Matching);
        await Assert.That(some[0].Lines.Select(static line => line.Name)).IsEquivalentTo(["Avalonia", "Avalonia.Skia"], CollectionOrdering
            .Matching);
        await Assert.That(some[0].Title).IsEqualTo("Components");
        await Assert.That(someMatching).IsEqualTo(3);
        await Assert.That(() => LicenseEntries.Narrow(null!, "a", out _)).Throws<ArgumentNullException>();
        await Assert.That(() => LicenseEntries.Narrow(groups, null!, out _)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Breakable name parts

    [Test]
    public async Task DottedNameSplitsRightAfterEachInteriorDot()
    {
        await Assert.That(LicenseEntries.BreakableNameParts("Avalonia.Controls.WebView"))
            .IsEquivalentTo(["Avalonia.", "Controls.", "WebView"], CollectionOrdering.Matching);
        await Assert.That(LicenseEntries.BreakableNameParts(".a..b"))
            .IsEquivalentTo([".", "a.", ".", "b"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("")]
    [Arguments("Avalonia")]
    [Arguments("Avalonia.")]
    public async Task NameWithoutInteriorDotReturnsOneSegment(string name)
    {
        IReadOnlyList<string> parts = LicenseEntries.BreakableNameParts(name);

        await Assert.That(parts).IsEquivalentTo([name], CollectionOrdering.Matching);
    }

    [Test]
    public async Task NullNameIsRefused() =>
        await Assert.That(() => LicenseEntries.BreakableNameParts(null!)).Throws<ArgumentNullException>();

    #endregion

    #region Links

    [Test]
    [Arguments("https://example.org/a", "example.org")]
    [Arguments("http://example.org:8080/b", "example.org")]
    public async Task AnHttpOrHttpsAddressBecomesALink(string link, string host)
    {
        await Assert.That(LicenseEntries.SafeLink(link)?.Host).IsEqualTo(host);
    }

    [Test]
    [Arguments("javascript:alert(1)")]
    [Arguments("data:text/html,<b>x</b>")]
    [Arguments("file:///C:/secret.txt")]
    [Arguments("ftp://example.org/a")]
    [Arguments("example.org/relative")]
    [Arguments("")]
    public async Task AnyOtherValueIsNoLink(string link)
    {
        await Assert.That(LicenseEntries.SafeLink(link)).IsNull();
    }

    [Test]
    public async Task AnAbsentLinkIsNoLink()
    {
        await Assert.That(LicenseEntries.SafeLink(null)).IsNull();
    }

    #endregion
}
