// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>One plugin per name: host fit first, a built-in beats a file, the highest semantic version wins, ties keep
/// the first.</summary>
[ClassDataSource<KindContracts>(Shared = SharedType.PerTestSession)]
[Category("Slow")] // Slow by design: every test compiles several plugin assemblies (Roslyn).
internal sealed class PluginNameUniqueTests(KindContracts contracts)
{
    /// <summary>The fixture (kept so the session builds the contracts before the first test).</summary>
    private readonly KindContracts _Contracts = contracts;

    /// <summary>Parses a version text that must be semantic.</summary>
    private static SemanticVersion _V(string text) => SemanticVersion.TryParse(text, out SemanticVersion version)
        ? version
        : throw new ArgumentException("not a semantic version: " + text, nameof(text));

    /// <summary>Whether an assembly of the file is loaded in this process.</summary>
    private static bool _IsLoaded(string path) =>
        AppDomain.CurrentDomain.GetAssemblies().Any(assembly => !assembly.IsDynamic
            && string.Equals(assembly.Location, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));

    /// <summary>An inventory with one plugin entry named after the plugin, as embedded bytes.</summary>
    private static (string Name, byte[] Content)[] _Licenses(string pluginName, string version)
    {
        using MemoryStream stream = new();
        new LicenseInventory([new LicenseEntry(LicenseEntryKind.Plugin, pluginName, version, "MIT", "Copyright (c) " + pluginName, "Text.",
            null, null)])
            .Write(stream);
        return [(LicenseInventory.ResourceName, stream.ToArray())];
    }

    [Test, Property("Card", "TEST-PLUGIN-NAME-UNIQUE")]
    public async Task TheHighestFittingVersionLoadsAndTheBuiltInKeepsItsName()
    {
        using LoaderHarness harness = new("name-unique");
        string folder = harness.Folder.FilePath("plugins");
        string v12 = VersionedPlugins.Write(folder, "Test.Healthy", "1.2.0");
        string v110 = VersionedPlugins.Write(folder, "Test.Healthy", "1.10.0");
        string v20 = VersionedPlugins.Write(folder, "Test.Healthy", "2.0.0");
        string v21 = VersionedPlugins.Write(folder, "Test.Healthy", "2.1.0", requiresMinimum: "3.0.0");
        string clash = VersionedPlugins.Write(folder, "Test.Selection.BuiltIn", "9.0.0", fileName: "builtin-clash");

        PluginLoadReport report = await harness.LoadAsync([folder], [typeof(SelectionBuiltInPlugin)], [KindContracts
            .SampleKind()],
            "Sample Application", _V("2.5.0"));
        PluginRecord Row(string path) => report.Plugins.Single(record => string.Equals(record.Identity.Path, path,
            StringComparison.OrdinalIgnoreCase));

        await Assert.That(Row(v20).State).IsEqualTo(PluginState.Loaded);
        await Assert.That(Row(v12).Reason).IsEqualTo("superseded by Test.Healthy 2.0.0 at " + Row(v20).Identity.Path);
        await Assert.That(Row(v110).Reason).IsEqualTo("superseded by Test.Healthy 2.0.0 at " + Row(v20).Identity.Path);
        await Assert.That(Row(v21).Reason).IsEqualTo("needs Sample Application 3.0.0 or newer, this is 2.5.0");
        await Assert.That(Row(clash).Reason).IsEqualTo("a built-in plugin has this name");
        await Assert.That(new[] { Row(v12), Row(v110), Row(v21), Row(clash) }.All(static record => record.State
            == PluginState.Skipped)).IsTrue();
        await Assert.That(report.Plugins.Single(static record => record.Identity.BuiltIn).State).IsEqualTo(PluginState
            .Loaded);
    }

    [Test, Property("Card", "TEST-PLUGIN-NAME-UNIQUE-ORDER")]
    public async Task VersionsCompareBySemanticPrecedenceAndTiesKeepTheFirstFile()
    {
        using ScanHarness harness = new("name-order");
        string folder = harness.Folder.FilePath("plugins");
        string num19 = VersionedPlugins.Write(folder, "Test.Order.Num", "1.9.0", fileName: "num-1.9.0");
        string num110 = VersionedPlugins.Write(folder, "Test.Order.Num", "1.10.0", fileName: "num-1.10.0");
        string preRc = VersionedPlugins.Write(folder, "Test.Order.Pre", "1.0.0-rc.1", fileName: "pre-1.0.0-rc.1");
        string pre = VersionedPlugins.Write(folder, "Test.Order.Pre", "1.0.0", fileName: "pre-1.0.0");
        string beta2 = VersionedPlugins.Write(folder, "Test.Order.PreNum", "2.0.0-beta.2", fileName: "prenum-2.0.0-beta.2");
        string beta11 = VersionedPlugins.Write(folder, "Test.Order.PreNum", "2.0.0-beta.11", fileName: "prenum-2.0.0-beta.11");
        string a = VersionedPlugins.Write(folder, "Test.Order.Tie", "3.0.0", fileName: "a");
        string b = VersionedPlugins.Write(folder, "Test.Order.Tie", "3.0.0+other", fileName: "b");

        PluginScan scan = harness.Scan([folder], [KindContracts.SampleKind()]);
        ScannedPlugin Row(string path) => scan.Plugins.Single(row => string.Equals(row.Path, path, StringComparison
            .OrdinalIgnoreCase));

        await Assert.That(scan.Admitted.Select(static row => row.Path)).IsEquivalentTo([num110, pre, beta11, a]);
        await Assert.That(Row(num19).Reason).IsEqualTo("superseded by Test.Order.Num 1.10.0 at " + num110);
        await Assert.That(Row(preRc).Reason).IsEqualTo("superseded by Test.Order.Pre 1.0.0 at " + pre);
        await Assert.That(Row(beta2).Reason).IsEqualTo("superseded by Test.Order.PreNum 2.0.0-beta.11 at " + beta11);
        await Assert.That(Row(b).Reason).IsEqualTo("the same version was found first at " + a);
    }

    [Test, Property("Card", "TEST-PLUGIN-NAME-UNIQUE-COUNT")]
    public async Task ExactlyOneRowPerNameIsAdmittedAndOnlyWinnersCountForLicenses()
    {
        using ScanHarness harness = new("name-count");
        string folder = harness.Folder.FilePath("plugins");

        // Written in a shuffled order; the load order is the path order, so the file names decide, not the write order.
        _ = VersionedPlugins.Write(folder, "Test.Count.Five", "1.2.0", fileName: "c-five-1.2.0");
        _ = VersionedPlugins.Write(folder, "Test.Count.Five", "1.4.0", fileName: "c-five-1.4.0", resources: _Licenses("Test.Count.Five", "1.4.0"));
        _ = VersionedPlugins.Write(folder, "Test.Count.One", "1.0.0", fileName: "a-one-1.0.0");
        _ = VersionedPlugins.Write(folder, "Test.Count.Five", "1.0.0", fileName: "c-five-1.0.0", resources: _Licenses("Test.Count.Five.Old", "1.0.0"));
        _ = VersionedPlugins.Write(folder, "Test.Count.Two", "1.1.0", fileName: "b-two-1.1.0");
        _ = VersionedPlugins.Write(folder, "Test.Count.Five", "1.3.0", fileName: "c-five-1.3.0");
        _ = VersionedPlugins.Write(folder, "Test.Count.Two", "1.0.0", fileName: "b-two-1.0.0");
        _ = VersionedPlugins.Write(folder, "Test.Count.Five", "1.1.0", fileName: "c-five-1.1.0");
        _ = VersionedPlugins.Write(folder, "Test.Case", "1.0.0", fileName: "d-case-1.0.0");
        _ = VersionedPlugins.Write(folder, "test.case", "2.0.0", fileName: "d-case-2.0.0");

        PluginScan scan = harness.Scan([folder], [KindContracts.SampleKind()]);

        string[] paths = [.. scan.Plugins.Select(static row => row.Path)];
        await Assert.That(paths).IsEquivalentTo(paths.Order(StringComparer.Ordinal).ToArray(), CollectionOrdering
            .Matching);
        await Assert.That(scan.Admitted.Count()).IsEqualTo(4);
        await Assert.That(scan.Admitted.Select(static row => row.Identity!.Name + " " + row.Identity.Version))
            .IsEquivalentTo(["Test.Count.One 1.0.0", "Test.Count.Two 1.1.0", "Test.Count.Five 1.4.0", "test.case 2.0.0"]);
        await Assert.That(scan.Plugins.Count(static row => row.State == PluginState.Skipped)).IsEqualTo(4 + 1 + 1);
        IEnumerable<ScannedPlugin> skipped = scan.Plugins.Where(static row => row.State == PluginState.Skipped);
        await Assert.That(skipped.All(static row => row.Reason!.StartsWith("superseded by ", StringComparison.Ordinal)))
            .IsTrue();
        LicenseInventory licenses = scan.AdmittedLicenses();
        await Assert.That(licenses.Entries.Select(static entry => entry.Name))
            .IsEquivalentTo(["Test.Count.Five", "Test.Count.One", "Test.Count.Two", "test.case"]);
    }

    [Test, Property("Card", "TEST-PLUGIN-NAME-UNIQUE-BUILTIN")]
    public async Task AFileNeverReplacesABuiltInWhateverItsVersionOrCase()
    {
        using LoaderHarness harness = new("name-builtin");
        string folder = harness.Folder.FilePath("plugins");
        string same = VersionedPlugins.Write(folder, "Test.Selection.BuiltIn", "99.0.0", fileName: "same-case");
        string upper = VersionedPlugins.Write(folder, "TEST.SELECTION.BUILTIN", "99.0.0", fileName: "upper-case");

        PluginLoadReport report = await harness.LoadAsync([folder], [typeof(SelectionBuiltInPlugin)], [KindContracts
            .SampleKind()]);

        PluginRecord builtIn = report.Plugins.Single(static record => record.Identity.BuiltIn);
        await Assert.That(builtIn.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(builtIn.Instance).IsTypeOf<SelectionBuiltInPlugin>();
        foreach (string path in new[] { same, upper })
        {
            PluginRecord file = report.Plugins.Single(record => string.Equals(record.Identity.Path, path,
                StringComparison.OrdinalIgnoreCase));
            await Assert.That(file.State).IsEqualTo(PluginState.Skipped);
            await Assert.That(file.Reason).IsEqualTo("a built-in plugin has this name");
            await Assert.That(file.Contributions).IsEmpty();
            await Assert.That(_IsLoaded(path)).IsFalse();
        }

        await Assert.That(_Contracts).IsNotNull();
    }
}
