// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The card tests of the metadata scan: identity, kinds, limits, and paths, all read without running plugin
/// code.</summary>
[ClassDataSource<KindContracts>(Shared = SharedType.PerTestSession)]
[Category("Slow")] // Slow by design: every test compiles or copies plugin assemblies (Roslyn, 0.1–0.5 s each).
internal sealed class PluginScanTests(KindContracts contracts)
{
    #region Helpers

    /// <summary>The fixture (kept so the session builds the contracts before the first test).</summary>
    private readonly KindContracts _Contracts = contracts;

    /// <summary>Whether an assembly of the file is loaded in this process.</summary>
    private static bool _IsLoaded(string path) =>
        AppDomain.CurrentDomain.GetAssemblies().Any(assembly => !assembly.IsDynamic
            && string.Equals(assembly.Location, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));

    /// <summary>The row of a plugin name.</summary>
    private static ScannedPlugin _Row(PluginScan scan, string name) =>
        scan.Plugins.Single(row => row.Identity is not null && row.Identity.Name == name);

    /// <summary>A valid inventory padded with JSON white space to exactly <paramref name="size"/> bytes.</summary>
    private static byte[] _Inventory(int size)
    {
        LicenseInventory inventory = new([new LicenseEntry(LicenseEntryKind.Plugin, "Padded", "1.0.0", "MIT", "Copyright (c) Padded", "Text.", null, null)]);
        using MemoryStream stream = new();
        inventory.Write(stream);
        byte[] json = stream.ToArray();
        byte[] padded = new byte[size];
        json.CopyTo(padded, 0);
        padded.AsSpan(json.Length).Fill((byte)' ');
        return padded;
    }

    #endregion

    #region Metadata only

    [Test, Property("Card", "TEST-PLUGIN-METADATA-ONLY")]
    public async Task TheStaticMarkerPluginIsScannedFromMetadataWithoutRunningItsCode()
    {
        using ScanHarness harness = new("scan-metadata-only");
        string folder = harness.Folder.FilePath("plugins");
        string copied = TestPluginFiles.CopyInto(TestPluginFiles.TestPlugins, folder);

        PluginScan scan = harness.Scan([folder], [ScanHarness.NetworkInspectorKind()]);
        ScannedPlugin row = _Row(scan, "test.staticmarker");

        await Assert.That(row.State).IsEqualTo(PluginState.Waiting);
        await Assert.That(row.Identity!.UiName).IsEqualTo("Static marker");
        await Assert.That(row.Identity.Description).IsEqualTo("Writes a marker file when its type initializer runs.");
        await Assert.That(row.Identity.Version).IsEqualTo("1.2.3");
        await Assert.That(row.Identity.RequiresHost).IsEqualTo("1.0.0 ≤ host");
        await Assert.That(row.Identity.Kinds).IsEquivalentTo(["networkinspector"]);
        LicenseEntry own = Expect.NotNull(row.Licenses).Entries.Single(static entry => entry.Kind == LicenseEntryKind
            .Plugin);
        await Assert.That(own.Name + ":" + own.License).IsEqualTo("NetworkInspector.Plugins.Tests.TestPlugins:MIT");
        await Assert.That(_IsLoaded(copied)).IsFalse();
        await Assert.That(File.Exists(Path.Combine(folder, "static-ctor-ran.txt"))).IsFalse();
    }

    [Test, Property("Card", "TEST-PLUGIN-METADATA-NO-ENTRY")]
    public async Task AnEntryTypeWithoutPluginEntryIsSkippedAndNotLoaded()
    {
        using ScanHarness harness = new("scan-no-entry");
        string path = TestAssemblyCompiler.Compile(harness.Folder.FilePath("p/NoEntry.dll"), "NoEntry",
            "namespace P { public sealed class NoEntry : Sample.Application.Contract.ISamplePlugin { "
            + "public void Configure(Sample.Application.Contract.SamplePluginBuilder builder) { } } }",
            KindContracts.ReferencePaths, informationalVersion: "1.0.0");

        PluginScan scan = harness.Scan([path], [KindContracts.SampleKind()]);
        ScannedPlugin row = scan.Plugins.Single();

        await Assert.That(row.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(row.Reason).IsEqualTo("Entry type 'P.NoEntry' implements a plugin interface but has no [PluginEntry].");
        await Assert.That(_IsLoaded(path)).IsFalse();
    }

    #endregion

    #region Kinds

    [Test, Property("Card", "TEST-PLUGIN-KINDS-FAKE")]
    public async Task AKindDeclaredByThePluginItselfIsNotTheApplicationsKind()
    {
        using ScanHarness harness = new("scan-kinds-fake");
        string path = TestAssemblyCompiler.Compile(harness.Folder.FilePath("p/Fake.dll"), "FakeKind",
            "using NetworkInspector.Plugins.Abstractions;\n"
            + "namespace Sample.Application.Contract { public interface ISamplePlugin : IPluginModule<FakeBuilder> { } "
            + "public sealed class FakeBuilder : IPluginBuilderStage { public void Commit() { } public void Discard() { } } }\n"
            + "namespace P { [PluginEntry(\"Fake.Kind\", \"Fake kind\", \"\")] public sealed class Faker : Sample.Application.Contract.ISamplePlugin { "
            + "public void Configure(Sample.Application.Contract.FakeBuilder builder) { } } }",
            informationalVersion: "1.0.0");

        PluginScan scan = harness.Scan([path], [KindContracts.SampleKind()]);
        ScannedPlugin row = _Row(scan, "Fake.Kind");

        await Assert.That(row.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(row.Reason).IsEqualTo("needs plugin kind sample, which Test Application does not define");
        await Assert.That(_IsLoaded(path)).IsFalse();
    }

    #endregion

    #region Limits

    [Test, Property("Card", "TEST-PLUGIN-LIMIT-METADATA")]
    public async Task TheMetadataLimitAdmitsAtTheBoundRefusesOneByteMoreAndOffReadsAll()
    {
        using ScanHarness harness = new("scan-limit-metadata");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Limit.AtBound", "1.0.0", fileName: "at-bound",
            resources: [(LicenseInventory.ResourceName, _Inventory(65_536))]);
        string overPath = VersionedPlugins.Write(folder, "Limit.Over", "1.0.0", fileName: "over",
            resources: [(LicenseInventory.ResourceName, _Inventory(65_537))]);
        _ = VersionedPlugins.Write(folder, "Limit.Large", "1.0.0", fileName: "large",
            resources: [(LicenseInventory.ResourceName, _Inventory(5 * 1024 * 1024))]);

        PluginScan limited = harness.Scan([folder], [KindContracts.SampleKind()], metadataSize: ScanHarness
            .MetadataSize(LimitValue.Of(64 * 1024)));
        PluginScan unbounded = harness.Scan([folder], [KindContracts.SampleKind()], metadataSize: ScanHarness
            .MetadataSize(LimitValue.Off));

        ScannedPlugin atBound = _Row(limited, "Limit.AtBound");
        ScannedPlugin over = limited.Plugins.Single(row => string.Equals(row.Path, overPath, StringComparison
            .OrdinalIgnoreCase));
        await Assert.That(atBound.State).IsEqualTo(PluginState.Waiting);
        await Assert.That(atBound.Licenses!.Entries).Count().IsEqualTo(1);
        await Assert.That(over.State).IsEqualTo(PluginState.Failed);
        await Assert.That(over.Reason!).Contains("plugins.metadataSize");
        await Assert.That(over.Reason!).Contains("Limit: 64 KiB");
        await Assert.That(over.Licenses).IsNull();
        await Assert.That(_Row(unbounded, "Limit.Large").State).IsEqualTo(PluginState.Waiting);
    }

    #endregion

    #region Identity

    [Test, Property("Card", "TEST-PLUGIN-NAMES-BOUNDARY")]
    public async Task EachIdentityValueIsJudgedAtItsEdge()
    {
        using ScanHarness harness = new("scan-names-boundary");
        string folder = harness.Folder.FilePath("plugins");
        string name256 = "a." + new string('b', 254);
        string name257 = "a." + new string('b', 255);
        (string File, string Name, string? UiName, string? Description)[] cases =
        [
            ("n256", name256, null, null), ("n257", name257, null, null), ("space", "Bad Name", null, null), ("dots", "bad..name", null, null),
            ("ui100", "Ui.Hundred", new string('u', 100), null), ("ui101", "Ui.HundredOne", new string('u', 101), null),
            ("uiempty", "Ui.Empty", string.Empty, null), ("uitab", "Ui.Tab", "a\tb", null),
            ("d1000", "Desc.Thousand", null, new string('d', 1000)), ("d1001", "Desc.ThousandOne", null, new string('d', 1001)),
            ("dempty", "Desc.Empty", null, string.Empty), ("dlines", "Desc.Lines", null, "line one\r\nline two"),
            ("dbell", "Desc.Bell", null, "ring\u0007"), ("same1", "Same.One", "Same", "Same text."), ("same2", "Same.Two", "Same", "Same text."),
        ];
        foreach ((string file, string name, string? uiName, string? description) in cases)
        {
            _ = VersionedPlugins.Write(folder, name, "1.0.0", uiName, description, fileName: file);
        }

        PluginScan scan = harness.Scan([folder], [KindContracts.SampleKind()]);
        ScannedPlugin Row(string file) => scan.Plugins.Single(row => Path.GetFileNameWithoutExtension(row.Path)
            == file);

        await Assert.That(Row("n256").State).IsEqualTo(PluginState.Waiting);
        await Assert.That(Row("n257").State).IsEqualTo(PluginState.Skipped);
        await Assert.That(Row("n257").Reason!).StartsWith("invalid [PluginEntry]: the name '");
        await Assert.That(Row("n257").Reason!).EndsWith("is not 1–256 characters of dot-separated identifiers (letters, digits, underscores)");
        await Assert.That(Row("space").Reason!).Contains("is not 1–256 characters of dot-separated identifiers");
        await Assert.That(Row("dots").Reason!).Contains("is not 1–256 characters of dot-separated identifiers");
        await Assert.That(Row("ui100").State).IsEqualTo(PluginState.Waiting);
        await Assert.That(Row("ui101").Reason!).Contains("the UI name");
        await Assert.That(Row("uiempty").Reason!).Contains("the UI name");
        await Assert.That(Row("uitab").Reason!).Contains("the UI name");
        await Assert.That(Row("uitab").Reason!).Contains("\\u0009");
        await Assert.That(Row("uitab").Reason!).DoesNotContain("\t");
        await Assert.That(Row("d1000").State).IsEqualTo(PluginState.Waiting);
        await Assert.That(Row("d1001").Reason!).Contains("the description holds 1001 characters; the most is 1000");
        await Assert.That(Row("dempty").State).IsEqualTo(PluginState.Waiting);
        await Assert.That(Row("dlines").State).IsEqualTo(PluginState.Waiting);
        await Assert.That(Row("dbell").Reason!).Contains("the control character U+0007");
        await Assert.That(Row("same1").State).IsEqualTo(PluginState.Waiting);
        await Assert.That(Row("same2").State).IsEqualTo(PluginState.Waiting);
    }

    [Test, Property("Card", "TEST-PLUGIN-IDENTITY-HOSTILE")]
    public async Task HostileIdentityValuesAreBoundedEscapedAndNeverLoaded()
    {
        using ScanHarness harness = new("scan-identity-hostile");
        string folder = harness.Folder.FilePath("plugins");
        string huge = VersionedPlugins.Write(folder, "a." + new string('h', 70_000), "1.0.0", fileName: "huge");
        string long5000 = VersionedPlugins.Write(folder, "a." + new string('l', 5_000), "1.0.0", fileName: "long");
        string escape = VersionedPlugins.Write(folder, "Hostile.Ui", "1.0.0", "a\nb\u001b[31m", fileName: "escape");
        string host = VersionedPlugins.Write(folder, "Hostile.Host", "1.0.0", requiresMinimum: new string('9', 10_000), fileName: "host");

        PluginScan scan = harness.Scan([folder], [KindContracts.SampleKind()], metadataSize: ScanHarness.MetadataSize(
            LimitValue.Of(64 * 1024)));
        ScannedPlugin Row(string path) => scan.Plugins.Single(row => string.Equals(row.Path, path, StringComparison
            .OrdinalIgnoreCase));

        await Assert.That(Row(huge).State).IsEqualTo(PluginState.Failed);
        await Assert.That(Row(huge).Reason!).Contains("plugins.metadataSize");
        foreach (string path in new[] { long5000, escape, host })
        {
            ScannedPlugin row = Row(path);
            await Assert.That(row.State).IsEqualTo(PluginState.Skipped);
            await Assert.That(row.Reason!.Length).IsLessThan(400);
            await Assert.That(row.Reason.Any(static character => character < ' ')).IsFalse();
        }

        foreach (string path in new[] { huge, long5000, escape, host })
        {
            await Assert.That(_IsLoaded(path)).IsFalse();
        }
    }

    #endregion

    #region Paths

    [Test, Property("Card", "TEST-PLUGIN-PATHS-NOT-RECURSIVE")]
    public async Task AFolderIsSearchedOnlyDirectlyAndANamedFileIsTakenAsNamed()
    {
        using ScanHarness harness = new("scan-not-recursive");
        string a = harness.Folder.FilePath("a");
        string b = Path.Combine(a, "b");
        string c = Path.Combine(b, "c");
        _ = VersionedPlugins.Write(a, "Test.Direct", "1.0.0");
        _ = VersionedPlugins.Write(b, "Test.Nested", "1.0.0");
        string deep = VersionedPlugins.Write(c, "Test.Deep", "1.0.0");
        _ = Directory.CreateDirectory(Path.Combine(a, "Fake.dll"));

        PluginScan onlyA = harness.Scan([a], [KindContracts.SampleKind()]);
        PluginScan aAndB = harness.Scan([a, b], [KindContracts.SampleKind()]);
        PluginScan named = harness.Scan([deep], [KindContracts.SampleKind()]);

        await Assert.That(onlyA.Plugins.Select(static row => row.Identity!.Name)).IsEquivalentTo(["Test.Direct"]);
        await Assert.That(onlyA.Summary.CandidateFiles).IsEqualTo(1);
        await Assert.That(aAndB.Plugins.Select(static row => row.Identity!.Name)).IsEquivalentTo(["Test.Direct", "Test.Nested"]);
        await Assert.That(named.Plugins.Select(static row => row.Identity!.Name)).IsEquivalentTo(["Test.Deep"]);
    }

    #endregion
}
