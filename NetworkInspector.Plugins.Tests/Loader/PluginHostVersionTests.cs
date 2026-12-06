// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>Plugin names and host requirements at the scan and the load: broken identities, host bounds, and no
/// requirement.</summary>
[ClassDataSource<KindContracts>(Shared = SharedType.PerTestSession)]
[Category("Slow")] // Slow by design: every test compiles plugin assemblies (Roslyn).
internal sealed class PluginHostVersionTests(KindContracts contracts)
{
    /// <summary>The fixture (kept so the session builds the contracts before the first test).</summary>
    private readonly KindContracts _Contracts = contracts;

    /// <summary>Whether an assembly of the file is loaded in this process.</summary>
    private static bool _IsLoaded(string path) =>
        AppDomain.CurrentDomain.GetAssemblies().Any(assembly => !assembly.IsDynamic
            && string.Equals(assembly.Location, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));

    /// <summary>Parses a version text that must be semantic.</summary>
    private static SemanticVersion _V(string text) => SemanticVersion.TryParse(text, out SemanticVersion version)
        ? version
        : throw new ArgumentException("not a semantic version: " + text, nameof(text));

    [Test, Property("Card", "TEST-PLUGIN-NAMES-VALID")]
    public async Task BrokenIdentitiesAreSkippedAndSharedUiNamesAndDescriptionsLoad()
    {
        using LoaderHarness harness = new("names-valid");
        string folder = harness.Folder.FilePath("plugins");
        string badName = VersionedPlugins.Write(folder, "Bad Name", "1.0.0", fileName: "bad-name");
        string tabUi = VersionedPlugins.Write(folder, "Test.TabUi", "1.0.0", "a\tb", fileName: "tab-ui");
        string longDescription = VersionedPlugins.Write(folder, "Test.LongDescription", "1.0.0", description: new string('x', 1_001),
            fileName: "long");
        _ = VersionedPlugins.Write(folder, "Test.Same.A", "1.0.0", "Same UI name", "Same description", fileName: "same-a");
        _ = VersionedPlugins.Write(folder, "Test.Same.B", "1.0.0", "Same UI name", "Same description", fileName: "same-b");

        PluginLoadReport report = await harness.LoadAsync([folder], extraKinds: [KindContracts.SampleKind()]);
        PluginRecord Row(string path) => report.Plugins.Single(record => string.Equals(record.Identity.Path, path,
            StringComparison.OrdinalIgnoreCase));

        await Assert.That(Row(badName).Reason!).Contains("the name 'Bad Name'");
        await Assert.That(Row(tabUi).Reason!).Contains("the UI name");
        await Assert.That(Row(longDescription).Reason!).Contains("the description holds 1001 characters");
        foreach (string path in new[] { badName, tabUi, longDescription })
        {
            await Assert.That(Row(path).State).IsEqualTo(PluginState.Skipped);
            await Assert.That(_IsLoaded(path)).IsFalse();
        }

        foreach (string name in new[] { "Test.Same.A", "Test.Same.B" })
        {
            PluginRecord record = report.Plugins.Single(record => record.Identity.Name == name);
            await Assert.That(record.State).IsEqualTo(PluginState.Loaded);
            await Assert.That(record.Contributions.Select(static entry => entry.Name)).IsEquivalentTo(["item"]);
        }
    }

    [Test, Property("Card", "TEST-PLUGIN-HOST-VERSION")]
    public async Task APluginForANewerHostAndANonSemanticVersionStaySkipped()
    {
        using LoaderHarness harness = new("host-version");
        string folder = harness.Folder.FilePath("plugins");
        string needsNewer = VersionedPlugins.Write(folder, "Test.NeedsNewer", "1.0.0", requiresMinimum: "2.0.0", fileName: "a-newer");
        string oldVersion = VersionedPlugins.Write(folder, "Test.OldVersion", "1.0", fileName: "b-old");
        using ScanHarness scanHarness = new("host-version-scan");

        PluginScan scan = scanHarness.Scan([folder], [KindContracts.SampleKind()], "Sample Application", _V("1.4.0"));
        PluginLoadReport report = await harness.LoadAsync([folder], extraKinds: [KindContracts.SampleKind()],
            applicationName: "Sample Application",
            hostVersion: _V("1.4.0"));

        await Assert.That(scan.Plugins[0].State).IsEqualTo(PluginState.Skipped);
        await Assert.That(scan.Plugins[0].Reason).IsEqualTo("needs Sample Application 2.0.0 or newer, this is 1.4.0");
        await Assert.That(scan.Plugins[0].Identity!.RequiresHost).IsEqualTo("2.0.0 ≤ host");
        await Assert.That(scan.Plugins[1].State).IsEqualTo(PluginState.Skipped);
        await Assert.That(scan.Plugins[1].Reason).IsEqualTo("version '1.0' is not a semantic version");
        await Assert.That(report.Plugins.All(static record => record.State == PluginState.Skipped)).IsTrue();
        await Assert.That(_IsLoaded(needsNewer)).IsFalse();
        await Assert.That(_IsLoaded(oldVersion)).IsFalse();
    }

    [Test, Property("Card", "TEST-PLUGIN-HOST-VERSION-BOUNDS")]
    [Arguments("2.0.0", "2.0.0", null, null)]
    [Arguments("2.0.0", "2.0.1", null, "needs Sample Application 2.0.1 or newer, this is 2.0.0")]
    [Arguments("2.0.0", "1.0.0", "2.0.0", "needs Sample Application older than 2.0.0, this is 2.0.0")]
    [Arguments("2.0.0", "1.0.0", "2.0.1", null)]
    [Arguments("2.0.0-beta.1", "2.0.0", null, "needs Sample Application 2.0.0 or newer, this is 2.0.0-beta.1")]
    [Arguments("2.0.0-beta.1", "2.0.0-alpha", null, null)]
    [Arguments("2.0.0", "2", null, "[PluginRequiresHost] value '2' is not a semantic version")]
    [Arguments("2.0.0", "2.0.0", "2.0.0", "[PluginRequiresHost] maximum must be above its minimum")]
    public async Task EachBoundIsExact(string host, string minimum, string? maximum, string? reason)
    {
        using ScanHarness harness = new("host-bounds");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Bounds", "1.0.0", requiresMinimum: minimum, requiresMaximum: maximum);

        ScannedPlugin row = harness.Scan([folder], [KindContracts.SampleKind()], "Sample Application", _V(host)).Plugins.Single();

        await Assert.That(row.State).IsEqualTo(reason is null ? PluginState.Waiting : PluginState.Skipped);
        await Assert.That(row.Reason).IsEqualTo(reason);
    }

    [Test, Property("Card", "TEST-PLUGIN-HOST-VERSION-BOUNDS")]
    public async Task ARangeShowsBothBounds()
    {
        using ScanHarness harness = new("host-range");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Range", "1.0.0", requiresMinimum: "2.0.0", requiresMaximum: "3.0.0");

        ScannedPlugin row = harness.Scan([folder], [KindContracts.SampleKind()], "Sample Application", _V("2.0.0")).Plugins.Single();

        await Assert.That(row.State).IsEqualTo(PluginState.Waiting);
        await Assert.That(row.Identity!.RequiresHost).IsEqualTo("2.0.0 ≤ host < 3.0.0");
    }

    [Test, Property("Card", "TEST-PLUGIN-HOST-VERSION-ABSENT")]
    [Arguments("0.0.1")]
    [Arguments("99.0.0")]
    public async Task NoRequirementFitsEveryHost(string host)
    {
        using ScanHarness harness = new("host-absent");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Anywhere", "1.0.0");

        ScannedPlugin row = harness.Scan([folder], [KindContracts.SampleKind()], "Sample Application", _V(host)).Plugins.Single();

        await Assert.That(row.State).IsEqualTo(PluginState.Waiting);
        await Assert.That(row.Identity!.RequiresHost).IsEqualTo(string.Empty);
        await Assert.That(_Contracts).IsNotNull();
    }
}
