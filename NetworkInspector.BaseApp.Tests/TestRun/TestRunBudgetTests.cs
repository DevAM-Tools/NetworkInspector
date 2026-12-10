// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.TestRun;

/// <summary>The load budget of the test run: the host limit formula and the collector of the test process.</summary>
public sealed class TestRunBudgetTests
{
    /// <summary>One gibibyte.</summary>
    private const long _GiB = 1024L * 1024 * 1024;

    [Test, Property("Card", "TEST-BASE-TEST-RUN-LOAD")]
    [Arguments(24, 64 * _GiB, 6)]
    [Arguments(4, 8 * _GiB, 2)]
    [Arguments(1, 64 * _GiB, 2)]
    [Arguments(64, 4 * _GiB, 2)]
    public async Task HostLimitTakesTheSmallerShareAndAtLeastTwo(int processors, long memory, int expected) =>
        await Assert.That(NetworkInspector.Testing.TestRun.TestRunBudget.HostLimit(processors, memory)).IsEqualTo(
            expected);

    [Test]
    public async Task HostLimitGrowsWithBothShares() =>
        await Assert.That(NetworkInspector.Testing.TestRun.TestRunBudget.HostLimit(64, 256 * _GiB)).IsEqualTo(16);

    [Test]
    [Arguments(0, 1L)]
    [Arguments(-1, 1L)]
    [Arguments(1, 0L)]
    [Arguments(1, -1L)]
    public async Task HostLimitRejectsNonPositiveArguments(int processors, long memory) =>
        await Assert.That(() => NetworkInspector.Testing.TestRun.TestRunBudget.HostLimit(processors, memory))
            .Throws<ArgumentOutOfRangeException>();

    [Test, Property("Card", "TEST-BASE-TEST-RUN-LOAD")]
    public async Task TestProcessUsesWorkstationCollection() => await Assert.That(System.Runtime.GCSettings.IsServerGC)
        .IsFalse();

    [Test]
    public async Task ThreadFloorIsFourPerProcessorAndIsSet()
    {
        System.Threading.ThreadPool.GetMinThreads(out int workers, out _);

        await Assert.That(NetworkInspector.Testing.TestRun.TestRunBudget.ThreadFloor(24)).IsEqualTo(96);
        await Assert.That(() => NetworkInspector.Testing.TestRun.TestRunBudget.ThreadFloor(0))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(workers).IsGreaterThanOrEqualTo(Environment.ProcessorCount * 4);
    }

    [Test, Property("Card", "TEST-BASE-TEST-RUN-LOAD")]
    public async Task ModuleSlotsAdmitAtMostTheirCount()
    {
        string folder = TestRunTemp.CreateFolder("ni-slots-").FullName;
        try
        {
            System.IO.FileStream? first = NetworkInspector.Testing.TestRun.TestRunBudget.TryTakeSlot(folder, 2);
            System.IO.FileStream? second = NetworkInspector.Testing.TestRun.TestRunBudget.TryTakeSlot(folder, 2);
            System.IO.FileStream? third = NetworkInspector.Testing.TestRun.TestRunBudget.TryTakeSlot(folder, 2);
            first!.Dispose(); // A slot is free again once its holder lets go.
            System.IO.FileStream? again = NetworkInspector.Testing.TestRun.TestRunBudget.TryTakeSlot(folder, 2);
            second?.Dispose();
            again?.Dispose();

            await Assert.That(second).IsNotNull();
            await Assert.That(third).IsNull();
            await Assert.That(again).IsNotNull();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task ThisProcessHoldsAModuleSlot() =>
        await Assert.That(NetworkInspector.Testing.TestRun.TestRunBudget.HoldsSlot).IsTrue();

    [Test, Property("Card", "TEST-BASE-TEST-RUN-LOAD")]
    [Arguments(24, 18)]
    [Arguments(4, 3)]
    [Arguments(5, 4)]
    [Arguments(3, 3)]
    [Arguments(1, 1)]
    public async Task AQuarterOfTheProcessorsStaysFree(int processors, int usable) =>
        await Assert.That(NetworkInspector.Testing.TestRun.TestRunPriority.UsableProcessors(processors)).IsEqualTo(
            usable);

    [Test]
    public async Task UsableProcessorsRejectsZero() =>
        await Assert.That(() => NetworkInspector.Testing.TestRun.TestRunPriority.UsableProcessors(0))
            .Throws<ArgumentOutOfRangeException>();

    [Test]
    public async Task ThisProcessLeavesProcessorsFree()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "The affinity mask of the whole process is read on Windows only.");
        int usable = NetworkInspector.Testing.TestRun.TestRunPriority.UsableProcessors(Environment.ProcessorCount);
        using Process self = Process.GetCurrentProcess();

        // The module initializer ran before the first test: the mask holds at most the usable processors.
        long mask = OperatingSystem.IsWindows()
            ? (long)self.ProcessorAffinity
            : 0;

        await Assert.That(long.PopCount(mask)).IsLessThanOrEqualTo(usable);
        await Assert.That(self.PriorityClass).IsEqualTo(ProcessPriorityClass.BelowNormal);
    }

    [Test]
    public async Task ProcessLimitIsTwo() => await Assert.That(new NetworkInspector.Testing.TestRun.ProcessTestLimit()
        .Limit).IsEqualTo(2);

    [Test]
    [Arguments(24, 4)]
    [Arguments(16, 3)]
    [Arguments(8, 2)]
    [Arguments(4, 2)]
    [Arguments(1, 2)]
    public async Task ModuleParallelLimitSplitsUsableProcessorsAcrossSlots(int processors, int expected) =>
        await Assert.That(NetworkInspector.Testing.TestRun.TestRunBudget.ModuleParallelLimit(processors)).IsEqualTo(
            expected);

    [Test]
    public async Task ModuleParallelLimitRejectsZero() =>
        await Assert.That(() => NetworkInspector.Testing.TestRun.TestRunBudget.ModuleParallelLimit(0))
            .Throws<ArgumentOutOfRangeException>();
}
