// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// The scanner end to end on compiled plugins: rows and their order, built-ins, the identity, version, and host rules,
/// the cache
/// (hits, and a lowered limit against cached sizes), the folder enumeration, and the merged licenses of the admitted
/// plugins.
/// </summary>
[ClassDataSource<KindContracts>(Shared = SharedType.PerTestSession)]
[Category("Slow")] // Slow by design: every test compiles or copies plugin assemblies (Roslyn, 0.1–0.5 s each).
internal sealed class PluginScannerTests(KindContracts contracts)
{
    #region Helpers

    /// <summary>The fixture (kept so the session builds the contracts before the first test).</summary>
    private readonly KindContracts _Contracts = contracts;

    /// <summary>The plugin class body of the sample kind.</summary>
    private const string _Body = " : Sample.Application.Contract.ISamplePlugin { public void Configure(Sample.Application.Contract.SamplePluginBuilder builder) { } }";

    /// <summary>Scans with the sample kind.</summary>
    private static PluginScan _Scan(ScanHarness harness, IReadOnlyList<string> paths, IReadOnlyList<Type>? builtIns =
        null, Limit? metadataSize = null) =>
        harness.Scan(paths, [KindContracts.SampleKind(), ScanHarness.NetworkInspectorKind()],
            metadataSize: metadataSize, builtIns: builtIns);

    /// <summary>The only row of a scan.</summary>
    private static ScannedPlugin _Only(PluginScan scan) => scan.Plugins.Single();

    /// <summary>Compiles a source of entry types against the kind contracts.</summary>
    private static string _Compile(string path, string source, string informationalVersion = "1.0.0",
        IReadOnlyList<(string Name, byte[] Content)>? resources = null) =>
        TestAssemblyCompiler.Compile(path, "P" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
            "using NetworkInspector.Plugins.Abstractions;\nnamespace P {\n" + source + "\n}", KindContracts.ReferencePaths, resources: resources,
            informationalVersion: informationalVersion);

    /// <summary>Compiles one entry type and loads it from bytes (no file lock), for built-in tests.</summary>
    private static Type _LoadedType(TempFolder folder, string attributes, string informationalVersion)
    {
        string path = _Compile(folder.FilePath(Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".dll"),
            attributes + " public sealed class One" + _Body, informationalVersion);
        return Expect.NotNull(System.Reflection.Assembly.Load(File.ReadAllBytes(path)).GetType("P.One"));
    }

    /// <summary>A license inventory as embedded bytes.</summary>
    private static byte[] _Inventory(params LicenseEntry[] entries)
    {
        using MemoryStream stream = new();
        new LicenseInventory(entries).Write(stream);
        return stream.ToArray();
    }

    /// <summary>Changes the scan cache document of a harness and saves it back.</summary>
    private static void _EditCache(ScanHarness harness, Action<System.Text.Json.Nodes.JsonNode> edit)
    {
        string file = harness.Folder.FilePath("scan-cache.json");
        System.Text.Json.Nodes.JsonNode document = Expect.NotNull(System.Text.Json.Nodes.JsonNode.Parse(File
            .ReadAllText(file)));
        edit(document);
        File.WriteAllText(file, document.ToJsonString());
    }

    #endregion

    #region Rows

    [Test]
    public async Task AMissingPathIsAFailedRow()
    {
        using ScanHarness harness = new("scanner-missing");
        string gone = harness.Folder.FilePath("gone");

        ScannedPlugin row = _Only(_Scan(harness, [gone]));

        await Assert.That(row.State).IsEqualTo(PluginState.Failed);
        await Assert.That(row.Reason).IsEqualTo("Configured plugin path not found.");
        await Assert.That(row.Path).IsEqualTo(gone);
        await Assert.That(row.Identity).IsNull();
    }

    [Test]
    public async Task ADirectlyNamedNonAssemblyIsASkippedRowAndInAFolderNoRow()
    {
        using ScanHarness harness = new("scanner-non-assembly");
        string folder = harness.Folder.FilePath("plugins");
        _ = Directory.CreateDirectory(folder);
        string text = Path.Combine(folder, "notes.dll");
        File.WriteAllText(text, "not a portable executable");

        ScannedPlugin named = _Only(_Scan(harness, [text]));
        PluginScan inFolder = _Scan(harness, [folder]);

        await Assert.That(named.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(named.Reason).IsEqualTo("not a plugin assembly");
        await Assert.That(inFolder.Plugins).IsEmpty();
    }

    [Test]
    public async Task AFileReachedTwiceIsOneRow()
    {
        using ScanHarness harness = new("scanner-twice");
        string folder = harness.Folder.FilePath("plugins");
        string path = VersionedPlugins.Write(folder, "Test.Twice", "1.0.0");

        PluginScan scan = _Scan(harness, [folder, path, folder]);

        await Assert.That(scan.Plugins.Count).IsEqualTo(1);
        await Assert.That(scan.Summary.CandidateFiles).IsEqualTo(1);
    }

    [Test]
    public async Task RowsAreOrderedByPathThenTypeName()
    {
        using ScanHarness harness = new("scanner-order");
        string folder = harness.Folder.FilePath("plugins");
        _ = _Compile(Path.Combine(folder, "b.dll"), "[PluginEntry(\"P.Third\", \"Third\", \"\")] public sealed class C" + _Body);
        _ = _Compile(Path.Combine(folder, "a.dll"),
            "[PluginEntry(\"P.Second\", \"Second\", \"\")] public sealed class B" + _Body + "\n"
            + "[PluginEntry(\"P.First\", \"First\", \"\")] public sealed class A" + _Body);

        PluginScan scan = _Scan(harness, [folder]);

        await Assert.That(scan.Plugins.Select(static row => row.Identity!.Name)).IsEquivalentTo(["P.First", "P.Second", "P.Third"],
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task TwoEntriesOfOneNameAreDecidedByTheSelection()
    {
        using ScanHarness harness = new("scanner-same-name");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Same", "1.0.0");
        string newer = VersionedPlugins.Write(folder, "Test.Same", "2.0.0");

        PluginScan scan = _Scan(harness, [folder]);

        await Assert.That(scan.Plugins.Select(static row => row.State)).IsEquivalentTo([PluginState.Skipped, PluginState
            .Waiting]);
        await Assert.That(scan.Plugins[0].Reason).IsEqualTo("superseded by Test.Same 2.0.0 at " + newer);
    }

    [Test]
    public async Task CancellationThrows()
    {
        using ScanHarness harness = new("scanner-cancel");
        using CancellationTokenSource cancel = new();
        cancel.Cancel();
        PluginScanner scanner = new(harness.Folder.FilePath("scan-cache.json"), "Test Application", LoaderHarness.DefaultHostVersion, [KindContracts
            .SampleKind()],
            new LimitWriter(PluginLimits.MetadataSize).Limit, ScanHarness.Texts);

        await Assert.That(() => scanner.Scan([], [harness.Folder.Path], cancel.Token))
            .Throws<OperationCanceledException>();
    }

    #endregion

    #region Built-ins

    [Test]
    public async Task BuiltInsComeFirstInTheGivenOrder()
    {
        using ScanHarness harness = new("scanner-built-ins");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "A.Early", "1.0.0");

        PluginScan scan = _Scan(harness, [folder], [typeof(StandardProtocolsPlugin), typeof(FileSourcesPlugin)]);

        await Assert.That(scan.Plugins.Count).IsEqualTo(3);
        await Assert.That(scan.Plugins[0].Identity!.EntryType).IsEqualTo(typeof(StandardProtocolsPlugin).FullName);
        await Assert.That(scan.Plugins[1].Identity!.EntryType).IsEqualTo(typeof(FileSourcesPlugin).FullName);
        await Assert.That(scan.Plugins[0].Identity!.BuiltIn).IsTrue();
        await Assert.That(scan.Plugins[0].State).IsEqualTo(PluginState.Waiting);
        await Assert.That(scan.Plugins[2].Identity!.Name).IsEqualTo("A.Early");
    }

    [Test]
    public async Task ABuiltInWithoutPluginEntryThrows()
    {
        using ScanHarness harness = new("scanner-built-in-no-entry");

        await Assert.That(() => _Scan(harness, [], [typeof(KindMatcherTests.WidgetPlugin)]))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task ABuiltInWithANonSemanticVersionThrows()
    {
        using ScanHarness harness = new("scanner-built-in-version");
        Type type = _LoadedType(harness.Folder, "[PluginEntry(\"P.One\", \"One\", \"\")]", "1.0");

        await Assert.That(() => _Scan(harness, [], [type])).Throws<ArgumentException>()
            .WithMessage("The built-in plugin P.One has the version '1.0', which is not a semantic version. (Parameter 'type')");
    }

    [Test]
    public async Task ABuiltInWithAnInvalidHostRequirementThrows()
    {
        using ScanHarness harness = new("scanner-built-in-host");
        Type type = _LoadedType(harness.Folder, "[PluginEntry(\"P.One\", \"One\", \"\")] [PluginRequiresHost(\"two\")]", "1.0.0");

        await Assert.That(() => _Scan(harness, [], [type])).Throws<ArgumentException>()
            .WithMessage("The built-in plugin P.One has an invalid [PluginRequiresHost]: [PluginRequiresHost] value 'two' is not a semantic version. (Parameter 'type')");
    }

    #endregion

    #region Identity, version, host

    [Test]
    public async Task AnInvalidEntryNameIsSkipped()
    {
        using ScanHarness harness = new("scanner-invalid-name");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Bad Name", "1.0.0");

        ScannedPlugin row = _Only(_Scan(harness, [folder]));

        await Assert.That(row.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(row.Reason!).StartsWith("invalid [PluginEntry]: the name 'Bad Name'");
        await Assert.That(row.Identity!.Name).IsEqualTo("Test.Generated.VersionedPlugin");
    }

    [Test]
    public async Task ANonSemanticVersionIsSkippedWithTheRawTextInTheIdentity()
    {
        using ScanHarness harness = new("scanner-version");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Version", "1.0");

        ScannedPlugin row = _Only(_Scan(harness, [folder]));

        await Assert.That(row.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(row.Reason).IsEqualTo("version '1.0' is not a semantic version");
        await Assert.That(row.Identity!.Version).IsEqualTo("1.0");
        await Assert.That(row.Identity.Name).IsEqualTo("Test.Version");
    }

    [Test]
    public async Task APreReleaseVersionWithBuildMetadataIsWaitingWithoutTheMetadata()
    {
        using ScanHarness harness = new("scanner-pre-release");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Pre", "1.0.0-beta.1+abc", fileName: "pre");

        ScannedPlugin row = _Only(_Scan(harness, [folder]));

        await Assert.That(row.State).IsEqualTo(PluginState.Waiting);
        await Assert.That(row.Identity!.Version).IsEqualTo("1.0.0-beta.1");
    }

    [Test]
    public async Task AnInvalidRequirementValueIsSkippedNamingIt()
    {
        using ScanHarness harness = new("scanner-host-invalid");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Host", "1.0.0", requiresMinimum: "2.0", fileName: "minimum");
        _ = VersionedPlugins.Write(folder, "Test.Host", "1.0.0", requiresMinimum: "2.0.0", requiresMaximum: "x", fileName: "maximum");

        PluginScan scan = _Scan(harness, [folder]);

        await Assert.That(scan.Plugins.Select(static row => row.Reason ?? string.Empty)).IsEquivalentTo([
            "[PluginRequiresHost] value 'x' is not a semantic version",
            "[PluginRequiresHost] value '2.0' is not a semantic version",
        ]);
        await Assert.That(scan.Plugins.All(static row => row.State == PluginState.Skipped)).IsTrue();
    }

    [Test]
    public async Task AMaximumNotAboveTheMinimumIsSkipped()
    {
        using ScanHarness harness = new("scanner-host-order");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Host", "1.0.0", requiresMinimum: "2.0.0", requiresMaximum: "2.0.0");

        ScannedPlugin row = _Only(_Scan(harness, [folder]));

        await Assert.That(row.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(row.Reason).IsEqualTo("[PluginRequiresHost] maximum must be above its minimum");
    }

    [Test]
    public async Task TheRowStatesTheHostRequirement()
    {
        using ScanHarness harness = new("scanner-host-text");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Bounded", "1.0.0", requiresMinimum: "2.0.0", requiresMaximum: "3.0.0", fileName: "a");
        _ = VersionedPlugins.Write(folder, "Test.Open", "1.0.0", fileName: "b");

        PluginScan scan = _Scan(harness, [folder]);

        await Assert.That(scan.Plugins[0].Identity!.RequiresHost).IsEqualTo("2.0.0 ≤ host < 3.0.0");
        await Assert.That(scan.Plugins[1].Identity!.RequiresHost).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AnUnreadableAttributeBlobIsFailed()
    {
        using ScanHarness harness = new("scanner-unreadable-blob");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Blob", "1.0.0");
        _ = _Scan(harness, [folder]);

        // The reader's verdict on a damaged blob, stored in the cache: the scanner decides from it without reading the
        // file.
        _EditCache(harness, document => document["files"]![0]!["types"]![0]!["entryProblem"] = "the [PluginEntry] arguments cannot be read");
        PluginScan scan = _Scan(harness, [folder]);

        await Assert.That(_Only(scan).State).IsEqualTo(PluginState.Failed);
        await Assert.That(_Only(scan).Reason).IsEqualTo("the [PluginEntry] arguments cannot be read");
        await Assert.That(scan.Summary.InspectedFiles).IsEqualTo(0);
    }

    #endregion

    #region Cache

    [Test]
    public async Task ACacheHitReadsNoFileAndKeepsTheHostRequirement()
    {
        using ScanHarness harness = new("scanner-cache-hit");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Cached", "1.0.0", requiresMinimum: "1.0.0");

        PluginScan first = _Scan(harness, [folder]);
        PluginScan second = _Scan(harness, [folder]);

        await Assert.That(first.Summary.InspectedFiles).IsEqualTo(1);
        await Assert.That(second.Summary.InspectedFiles).IsEqualTo(0);
        await Assert.That(second.Summary.CachedFiles).IsEqualTo(1);
        await Assert.That(_Only(second).Identity!.RequiresHost).IsEqualTo("1.0.0 ≤ host");
        await Assert.That(_Only(second).State).IsEqualTo(PluginState.Waiting);
    }

    [Test]
    [Arguments("types", "entryBlobSize")]
    [Arguments("files", "versionSize")]
    [Arguments("files", "licenseSize")]
    public async Task ALoweredMetadataLimitRefusesACachedRow(string level, string field)
    {
        // The limit's minimum is 64 KiB and a valid identity cannot reach it, so the cached size is raised to 200,000
        // bytes: the
        // first scan admits it under the default 4 MiB from the cache, the second refuses it under 64 KiB, both reading
        // no file.
        using ScanHarness harness = new("scanner-cache-limit");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Sized", "1.0.0");
        _ = _Scan(harness, [folder]);
        _EditCache(harness, document =>
        {
            System.Text.Json.Nodes.JsonNode file = document["files"]![0]!;
            (level == "types" ? file["types"]![0]! : file)[field] = 200_000;
        });

        PluginScan admitted = _Scan(harness, [folder]);
        PluginScan refused = _Scan(harness, [folder], metadataSize: ScanHarness.MetadataSize(LimitValue.Of(64 * 1024)));

        await Assert.That(_Only(admitted).State).IsEqualTo(PluginState.Waiting);
        await Assert.That(admitted.Summary.InspectedFiles).IsEqualTo(0);
        await Assert.That(_Only(refused).State).IsEqualTo(PluginState.Failed);
        await Assert.That(_Only(refused).Reason!).Contains("plugins.metadataSize");
        await Assert.That(_Only(refused).Reason!).Contains(PluginLimits.MetadataSize.Format(LimitValue.Of(200_000)));
        await Assert.That(refused.Summary.InspectedFiles).IsEqualTo(0);
    }

    #endregion

    #region Folder enumeration

    [Test]
    public async Task AFolderIsNotSearchedRecursively()
    {
        using ScanHarness harness = new("scanner-not-recursive");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Direct", "1.0.0");
        _ = VersionedPlugins.Write(Path.Combine(folder, "sub"), "Test.Nested", "1.0.0");

        PluginScan scan = _Scan(harness, [folder]);

        await Assert.That(scan.Plugins.Select(static row => row.Identity!.Name)).IsEquivalentTo(["Test.Direct"]);
    }

    [Test]
    public async Task ADirectoryNamedLikeADllIsNoCandidateAndUpperCaseIsOne()
    {
        using ScanHarness harness = new("scanner-names");
        string folder = harness.Folder.FilePath("plugins");
        _ = Directory.CreateDirectory(Path.Combine(folder, "x.dll"));
        _ = VersionedPlugins.Write(folder, "Test.Upper", "1.0.0", fileName: "UPPER");
        File.Move(Path.Combine(folder, "UPPER.dll"), Path.Combine(folder, "UPPER.DLL"));

        PluginScan scan = _Scan(harness, [folder]);

        await Assert.That(scan.Summary.CandidateFiles).IsEqualTo(1);
        await Assert.That(_Only(scan).Identity!.Name).IsEqualTo("Test.Upper");
    }

    [Test]
    public async Task AHiddenFolderIsSearched()
    {
        using ScanHarness harness = new("scanner-hidden");
        string folder = harness.Folder.FilePath(".plugins");
        _ = VersionedPlugins.Write(folder, "Test.Hidden", "1.0.0");
        File.SetAttributes(folder, File.GetAttributes(folder) | FileAttributes.Hidden);

        PluginScan scan = _Scan(harness, [folder]);

        await Assert.That(_Only(scan).Identity!.Name).IsEqualTo("Test.Hidden");
    }

    [Test]
    public async Task AnInaccessibleFolderIsSkippedWithoutFailingTheScan()
    {
        using ScanHarness harness = new("scanner-inaccessible");
        string locked = harness.Folder.FilePath("locked");
        string open = harness.Folder.FilePath("open");
        _ = VersionedPlugins.Write(locked, "Test.Locked", "1.0.0");
        _ = VersionedPlugins.Write(open, "Test.Open", "1.0.0");
        using IDisposable denial = FolderDenial.Deny(locked);

        PluginScan scan = _Scan(harness, [locked, open]);

        await Assert.That(scan.Plugins.Select(static row => row.Identity?.Name ?? row.Path)).IsEquivalentTo(["Test.Open"]);
    }

    #endregion

    #region Licenses

    [Test]
    public async Task AnAdmittedPluginWithoutAnInventoryAddsOneSynthesizedEntryToTheMergedLicenses()
    {
        using ScanHarness harness = new("scanner-licenses-synthesized");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Unstated", "1.2.0");

        PluginScan scan = _Scan(harness, [folder]);
        LicenseInventory merged = scan.AdmittedLicenses();

        LicenseEntry entry = merged.Entries.Single();
        await Assert.That(entry.Kind).IsEqualTo(LicenseEntryKind.Plugin);
        await Assert.That(entry.Name).IsEqualTo("Test.Unstated");
        await Assert.That(entry.Version).IsEqualTo("1.2.0");
        await Assert.That(entry.License).IsEqualTo("not stated");
        await Assert.That(entry.Holder).IsEqualTo("not stated");
        await Assert.That(LicenseHash.Compute(merged.Entries)).IsNotEqualTo(LicenseHash.Compute(LicenseInventory.Empty
            .Entries));
    }

    [Test]
    public async Task AnInventoryWithoutAPluginEntryGetsTheSynthesizedEntryToo()
    {
        using ScanHarness harness = new("scanner-licenses-component");
        string folder = harness.Folder.FilePath("plugins");
        byte[] inventory = _Inventory(new LicenseEntry(LicenseEntryKind.Component, "Lib", "3.0.0", "MIT", "Copyright (c) Lib", "Text.", null, null));
        _ = VersionedPlugins.Write(folder, "Test.Component", "1.0.0", resources: [(LicenseInventory.ResourceName, inventory)]);

        LicenseInventory merged = _Scan(harness, [folder]).AdmittedLicenses();

        await Assert.That(merged.Entries.Select(static entry => entry.Kind)).IsEquivalentTo([LicenseEntryKind.Component,
            LicenseEntryKind.Plugin]);
        await Assert.That(merged.Entries.Single(static entry => entry.Kind == LicenseEntryKind.Plugin).Name).IsEqualTo(
            "Test.Component");
    }

    [Test]
    public async Task ASkippedOrFailedPluginAddsNoEntry()
    {
        using ScanHarness harness = new("scanner-licenses-skipped");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Version", "1.0", fileName: "skipped");

        PluginScan scan = _Scan(harness, [folder, harness.Folder.FilePath("gone")]);

        await Assert.That(scan.Plugins.Count).IsEqualTo(2);
        await Assert.That(scan.AdmittedLicenses().Entries).IsEmpty();
    }

    [Test]
    public async Task TheRowOfAPluginWithoutAnInventoryKeepsLicensesNull()
    {
        using ScanHarness harness = new("scanner-licenses-null");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.Unstated", "1.0.0");

        ScannedPlugin row = _Only(_Scan(harness, [folder]));

        await Assert.That(row.State).IsEqualTo(PluginState.Waiting);
        await Assert.That(row.Licenses).IsNull();
    }

    #endregion
}
