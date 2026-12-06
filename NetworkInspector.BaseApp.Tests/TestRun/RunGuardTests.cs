// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using GuardProcess = NetworkInspector.Testing.TestRun.GuardProcess;
using GuardSnapshot = NetworkInspector.Testing.TestRun.GuardSnapshot;
using GuardViolation = NetworkInspector.Testing.TestRun.GuardViolation;
using GuardWindow = NetworkInspector.Testing.TestRun.GuardWindow;
using RunGuard = NetworkInspector.Testing.TestRun.RunGuard;

namespace NetworkInspector.BaseApp.Tests.TestRun;

/// <summary>The detection of the run guard: which processes belong to the run and what of theirs is reported.</summary>
public sealed class RunGuardTests
{
    /// <summary>The test process of the snapshots.</summary>
    private const int _Root = 10;

    /// <summary>The snapshot of the card: a child, a grandchild, a build process, and a stranger.</summary>
    /// <returns>The snapshot.</returns>
    private static GuardSnapshot _CardSnapshot() => new(
        new Dictionary<int, GuardProcess>
        {
            [10] = new(1, "TestHost.exe"),
            [11] = new(10, "sample.exe"),
            [12] = new(11, "msedge.exe"),
            [13] = new(10, "MSBuild.exe"),
            [20] = new(1, "explorer.exe"),
        },
        [new GuardWindow(12, "Edge"), new GuardWindow(20, "Explorer")],
        11);

    [Test, Property("Card", "TEST-BASE-TEST-RUN-GUARD")]
    public async Task FindReportsTheRunAndNothingElse()
    {
        IReadOnlyList<GuardViolation> found = RunGuard.Find(_CardSnapshot(), _Root);

        await Assert.That(found).IsEquivalentTo(
        [
            new GuardViolation("build", 13, "MSBuild.exe"),
            new GuardViolation("window", 12, "Edge"),
            new GuardViolation("foreground", 11, "foreground window"),
        ]);
    }

    [Test, Property("Card", "TEST-BASE-TEST-RUN-GUARD")]
    public async Task EmptySnapshotReportsNothing() =>
        await Assert.That(RunGuard.Find(GuardSnapshot.Empty, _Root)).IsEmpty();

    [Test, Property("Card", "TEST-BASE-TEST-RUN-GUARD")]
    public async Task ParentCycleEndsWithoutReport()
    {
        GuardSnapshot cycle = new(
            new Dictionary<int, GuardProcess> { [30] = new(31, "a.exe"), [31] = new(30, "MSBuild.exe") },
            [new GuardWindow(30, "Cycle")],
            31);

        await Assert.That(RunGuard.Find(cycle, _Root)).IsEmpty();
    }

    [Test]
    public async Task RootItselfIsPartOfTheRun()
    {
        GuardSnapshot own = new(new Dictionary<int, GuardProcess> { [10] = new(1, "TestHost.exe") }, [new GuardWindow(10, "Own")], 0);

        await Assert.That(RunGuard.Find(own, _Root)).IsEquivalentTo([new GuardViolation("window", 10, "Own")]);
    }

    [Test]
    public async Task BuildImagesMatchIgnoringCase()
    {
        GuardSnapshot build = new(
            new Dictionary<int, GuardProcess> { [10] = new(1, "TestHost.exe"), [14] = new(10, "vbcscompiler.EXE"), [15] = new(10, "MSBuild") },
            [],
            0);

        await Assert.That(RunGuard.Find(build, _Root)).Count().IsEqualTo(2);
    }

    [Test]
    public async Task ProcessOutsideTheSnapshotIsNoPartOfTheRun()
    {
        GuardSnapshot unknown = new(new Dictionary<int, GuardProcess>(), [new GuardWindow(99, "Unknown")], 99);

        await Assert.That(RunGuard.Find(unknown, _Root)).IsEmpty();
    }

    [Test, Property("Card", "TEST-BASE-TEST-RUN-GUARD")]
    public async Task ReusedParentIdIsNoPartOfTheRun()
    {
        // 12's recorded parent 11 is a reused id: 12 started before 11, so the link 12 -> 11 does not hold.
        static bool LinkHolds(int child, int parent) => !(child == 12 && parent == 11);

        bool grandchild = RunGuard.IsInRun(_CardSnapshot(), 12, _Root, LinkHolds);
        bool child = RunGuard.IsInRun(_CardSnapshot(), 11, _Root, LinkHolds);
        bool stranger = RunGuard.IsInRun(_CardSnapshot(), 20, _Root, static (_, _) => true);
        bool root = RunGuard.IsInRun(_CardSnapshot(), _Root, _Root, static (_, _) => false);

        await Assert.That(grandchild).IsFalse();
        await Assert.That(child).IsTrue();
        await Assert.That(stranger).IsFalse();
        await Assert.That(root).IsTrue();
    }

    [Test]
    public async Task IsInRunEndsOnACycle() =>
        await Assert.That(RunGuard.IsInRun(new GuardSnapshot(
            new Dictionary<int, GuardProcess> { [30] = new(31, "a.exe"), [31] = new(30, "b.exe") }, [], 0), 30, _Root, static (_,
                _) => true)).IsFalse();

    [Test]
    public async Task FindRejectsNull() =>
        await Assert.That(() => RunGuard.Find(null!, _Root)).Throws<ArgumentNullException>();

    [Test]
    public async Task ViolationLineNamesKindDetailAndProcess() =>
        await Assert.That(new GuardViolation("window", 7, "Sample Application").ToString()).IsEqualTo("window \"Sample Application\" of process 7");

    [Test]
    public async Task ChecksNameWhatTheGuardSeesOnThisSystem()
    {
        string[] expected = OperatingSystem.IsWindows()
            ? ["window", "foreground", "clipboard", "build", "priority"]
            : ["build", "priority"];

        await Assert.That(RunGuard.Checks).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }
}
