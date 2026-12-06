// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>Configured paths: no search into subfolders, file entries, missing entries, overlapping entries, and no
/// entries at all.</summary>
internal sealed class PluginLoaderPathTests
{
    #region Constants

    private static readonly string[] _BuiltInNames = ["A", "B", "C", "D"];

    #endregion

    #region Folders and files

    [Test]
    public async Task APluginInASubfolderOfAListedFolderIsNotFound()
    {
        using LoaderHarness harness = new("paths-nested");
        string root = harness.Folder.FilePath("root");
        string nested = Path.Combine(root, "x", "y", "z");
        TestPluginFiles.CopyInto(TestPluginFiles.Sample, nested);

        PluginLoadReport fromRoot = await harness.LoadAsync([root]);
        PluginLoadReport fromNested = await harness.LoadAsync([nested]);

        await Assert.That(fromRoot.Plugins.Any(static record => record.Identity.Name == "Sample.Protocol")).IsFalse();
        await Assert.That(fromRoot.Summary.CandidateFiles).IsEqualTo(0);
        PluginRecord sample = fromNested.Plugins.Single(static record => record.Identity.Name == "Sample.Protocol");
        await Assert.That(sample.State).IsEqualTo(PluginState.Loaded);
        string expectedSuffix = Path.Combine("x", "y", "z", "Sample.Protocol.dll");
        await Assert.That(sample.Identity.Path.EndsWith(expectedSuffix, StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task AFilePathLoadsTheAssemblyNextToAFolderEntry()
    {
        using LoaderHarness harness = new("paths-file");
        string root = harness.Folder.FilePath("root");
        TestPluginFiles.CopyInto(TestPluginFiles.Sample, root);
        string testPlugins = TestPluginFiles.CopyInto(TestPluginFiles.TestPlugins, harness.Folder.FilePath("elsewhere"));

        PluginLoadReport report = await harness.LoadAsync([root, testPlugins]);

        PluginRecord healthy = report.Plugins.Single(static record => record.Identity.EntryType.EndsWith("HealthyTestPlugin",
            StringComparison.Ordinal));
        await Assert.That(healthy.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(report.Plugins.Single(static record => record.Identity.Name == "Sample.Protocol").State).IsEqualTo(
            PluginState.Loaded);
    }

    [Test]
    public async Task AnUpperCaseExtensionIsAccepted()
    {
        using LoaderHarness harness = new("paths-upper");
        string root = harness.Folder.FilePath("root");
        Directory.CreateDirectory(root);
        string upper = Path.Combine(root, "Sample.Protocol.DLL");
        File.Copy(TestPluginFiles.Sample, upper);

        PluginLoadReport asFile = await harness.LoadAsync([upper]);
        PluginLoadReport asFolder = await harness.LoadAsync([root]);

        await Assert.That(asFile.Plugins.Single().Identity.Name).IsEqualTo("Sample.Protocol");
        await Assert.That(asFolder.Plugins.Single().Identity.Name).IsEqualTo("Sample.Protocol");
    }

    #endregion

    #region Missing and overlapping entries

    [Test]
    public async Task AMissingFolderBecomesAFailedRecordAndTheRestStillLoads()
    {
        using LoaderHarness harness = new("paths-missing");
        string existing = harness.Folder.FilePath("existing");
        TestPluginFiles.CopyInto(TestPluginFiles.Sample, existing);
        string missing = harness.Folder.FilePath("missing");

        PluginLoadReport report = await harness.LoadAsync([missing, existing]);

        PluginRecord failed = report.Plugins.Single(static record => record.State == PluginState.Failed);
        await Assert.That(failed.Identity.Path).IsEqualTo(Path.GetFullPath(missing));
        await Assert.That(failed.Reason).IsEqualTo("Configured plugin path not found.");
        await Assert.That(report.Plugins.Single(static record => record.Identity.Name == "Sample.Protocol").State).IsEqualTo(
            PluginState.Loaded);
    }

    [Test]
    public async Task AMissingFileBehavesLikeAMissingFolder()
    {
        using LoaderHarness harness = new("paths-missing-file");
        string missing = harness.Folder.FilePath("nope.dll");

        PluginLoadReport report = await harness.LoadAsync([missing]);

        PluginRecord failed = report.Plugins.Single();
        await Assert.That(failed.State).IsEqualTo(PluginState.Failed);
        await Assert.That(failed.Reason).IsEqualTo("Configured plugin path not found.");
        await Assert.That(failed.Identity.Name).IsEqualTo("nope.dll");
    }

    [Test]
    public async Task OverlappingEntriesCountOneFileOnce()
    {
        using LoaderHarness harness = new("paths-overlap");
        string root = harness.Folder.FilePath("root");
        string sample = TestPluginFiles.CopyInto(TestPluginFiles.Sample, Path.Combine(root, "sub"));

        // The folder, the file itself, and the folder again in a different spelling (a listed folder is searched
        // directly only).
        PluginLoadReport report = await harness.LoadAsync([Path.Combine(root, "sub"), sample, Path.Combine(root, "sub") + Path
            .DirectorySeparatorChar]);

        await Assert.That(report.Summary.CandidateFiles).IsEqualTo(1);
        await Assert.That(report.Plugins.Count(static record => record.Identity.Name == "Sample.Protocol")).IsEqualTo(1);
        await Assert.That(report.Plugins.All(static record => record.State == PluginState.Loaded)).IsTrue();
    }

    #endregion

    #region No entries

    [Test]
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task NoPathsLoadsOnlyTheBuiltInsAndWritesNoCache()
    {
        using LoaderHarness harness = new("paths-empty");
        List<string> calls = [];
        INamedTestPlugin[] builtIns = [.. _BuiltInNames.Select(name => new LifePlugin(name, calls))];

        PluginLoadReport report = await harness.LoadAsync([], builtIns);

        await Assert.That(report.Plugins.Count).IsEqualTo(4);
        await Assert.That(report.Plugins.All(static record => record.Identity.BuiltIn && record.State == PluginState
            .Loaded)).IsTrue();
        await Assert.That(report.Summary.CandidateFiles).IsEqualTo(0);
        await Assert.That(report.Summary.InspectedFiles).IsEqualTo(0);
        await Assert.That(report.Summary.CachedFiles).IsEqualTo(0);
        await Assert.That(report.Summary.PluginAssemblies).IsEqualTo(0);
        await Assert.That(report.Summary.InspectionTime).IsGreaterThanOrEqualTo(TimeSpan.Zero);
        await Assert.That(File.Exists(harness.CacheFile)).IsFalse();
    }

    [Test]
    public async Task AnEmptyFolderHasNoCandidates()
    {
        using LoaderHarness harness = new("paths-empty-folder");
        string empty = harness.Folder.FilePath("empty");
        Directory.CreateDirectory(empty);

        PluginLoadReport report = await harness.LoadAsync([empty]);

        await Assert.That(report.Summary.CandidateFiles).IsEqualTo(0);
        await Assert.That(report.Plugins).IsEmpty();
    }

    #endregion
}
