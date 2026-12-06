// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.TestRun;

/// <summary>The temporary folders of the test run: a claimed run folder survives the sweep, an ended one is removed,
/// and the
/// folders of one process never share a name.</summary>
public sealed class TestRunTempTests
{
    [Test, Property("Card", "TEST-BASE-TEST-RUN-REPEATABLE")]
    public async Task ThisProcessHoldsItsRunFolder()
    {
        string root = TestRunTemp.Root;

        await Assert.That(TestRunTemp.HoldsLock).IsTrue();
        await Assert.That(Directory.Exists(root)).IsTrue();
        await Assert.That(Path.GetDirectoryName(root)).IsEqualTo(TestRunTemp.RunsFolder);
        await Assert.That(File.Exists(root + ".lock")).IsTrue();
    }

    [Test, Property("Card", "TEST-BASE-TEST-RUN-REPEATABLE")]
    public async Task SweepKeepsAHeldRunAndDeletesAnEndedOne()
    {
        string runs = TestRunTemp.CreateFolder("ni-runs-").FullName;
        using RunFolderClaim held = TestRunTemp.Claim(runs);
        RunFolderClaim ended = TestRunTemp.Claim(runs);
        await File.WriteAllTextAsync(Path.Combine(ended.Path, "left.txt"), "x");
        ended.Dispose();

        int deleted = TestRunTemp.Sweep(runs, keep: null);

        await Assert.That(deleted).IsEqualTo(1);
        await Assert.That(Directory.Exists(held.Path)).IsTrue();
        await Assert.That(Directory.Exists(ended.Path)).IsFalse();
        await Assert.That(File.Exists(ended.Path + ".lock")).IsFalse();
    }

    [Test, Property("Card", "TEST-BASE-TEST-RUN-REPEATABLE")]
    public async Task SweepKeepsTheNamedFolderAndDeletesOrphans()
    {
        string runs = TestRunTemp.CreateFolder("ni-runs-").FullName;
        RunFolderClaim own = TestRunTemp.Claim(runs);
        own.Dispose();
        string orphan = Directory.CreateDirectory(Path.Combine(runs, "orphan")).FullName;

        int deleted = TestRunTemp.Sweep(runs, keep: own.Path);

        await Assert.That(deleted).IsEqualTo(1);
        await Assert.That(Directory.Exists(own.Path)).IsTrue();
        await Assert.That(Directory.Exists(orphan)).IsFalse();
    }

    [Test]
    public async Task SweepOfAMissingFolderDeletesNothing() =>
        await Assert.That(TestRunTemp.Sweep(Path.Combine(TestRunTemp.Root, "missing"), keep: null)).IsEqualTo(0);

    [Test]
    public async Task FoldersWithTheSamePrefixDiffer()
    {
        DirectoryInfo first = TestRunTemp.CreateFolder("ni-same-");
        DirectoryInfo second = TestRunTemp.CreateFolder("ni-same-");
        DirectoryInfo bare = TestRunTemp.CreateFolder();

        await Assert.That(second.FullName).IsNotEqualTo(first.FullName);
        await Assert.That(first.Name).StartsWith("ni-same-");
        await Assert.That(first.Parent!.FullName).IsEqualTo(TestRunTemp
            .Root); // CreateFolder always creates below the root.
        await Assert.That(bare.Exists).IsTrue();
        await Assert.That(Directory.EnumerateFileSystemEntries(first.FullName).Any()).IsFalse();
    }

    [Test]
    [Arguments("a/b")]
    [Arguments("a\0b")]
    public async Task PrefixWithAPathSeparatorIsRefused(string prefix) =>
        await Assert.That(() => TestRunTemp.CreateFolder(prefix)).Throws<ArgumentException>();

    [Test]
    public async Task NullPrefixIsRefused() =>
        await Assert.That(() => TestRunTemp.CreateFolder(null!)).Throws<ArgumentNullException>();

    [Test]
    [Arguments("")]
    [Arguments(" ")]
    public async Task ClaimAndSweepRefuseAnEmptyFolder(string folder)
    {
        await Assert.That(() => TestRunTemp.Claim(folder)).Throws<ArgumentException>();
        await Assert.That(() => TestRunTemp.Sweep(folder, null)).Throws<ArgumentException>();
    }

    [Test]
    public async Task ConcurrentFoldersAreAllNew()
    {
        DirectoryInfo[] folders = await Task.WhenAll(Enumerable.Range(0, 64).Select(static _ => Task.Run(() =>
            TestRunTemp.CreateFolder("ni-parallel-"))));

        await Assert.That(folders.Select(static folder => folder.FullName).Distinct(StringComparer.Ordinal).Count())
            .IsEqualTo(64);
    }
}
