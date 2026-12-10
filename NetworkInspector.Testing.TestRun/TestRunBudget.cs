// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Testing.TestRun;

/// <summary>How many heavy tests run at once: tests that host an application or drive a browser, and tests that start a
/// process.
/// Stateless; thread-safe.</summary>
/// <remarks>Perf: one in-process host with a browser context costs about <see cref="HostCost"/>; a quarter of the
/// memory and a
/// quarter of the processors keep the machine usable while the run goes on. These are test budgets, not trust-boundary
/// limits.
/// Sync: spec/tests/base.md TEST-BASE-TEST-RUN-LOAD (the formula and its examples).</remarks>
public static class TestRunBudget
{
    /// <summary>The memory one heavy test may take, in bytes.</summary>
    public const long HostCost = 512L * 1024 * 1024;

    /// <summary>The application processes a module's process-boundary tests start at once.</summary>
    public const int ProcessLimit = 2;

    /// <summary>The test projects (test processes) that run their tests at once on this machine, whatever the command
    /// line says.</summary>
    /// <remarks>Measured on 24 logical processors and 64 GB: four projects at once keep the run below 16 GB of extra
    /// committed memory;
    /// every project at once took 17 GB and made tests fail by time. Sync: README.md § Build From Source.</remarks>
    public const int ModuleLimit = 4;

    /// <summary>The folder of the module slots: one lock file per slot, shared by every test run of this user on the
    /// machine.</summary>
    internal static string SlotFolder { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NetworkInspector.TestRun");

    /// <summary>The slot this process holds for its whole life; the operating system releases the lock when the process
    /// ends.</summary>
    /// <remarks>Never disposed on purpose: the lock must last until the process exits, also after a crash.</remarks>
    private static System.IO.FileStream? _Slot;

    /// <summary>Signalled once <see cref="TakeModuleSlotAsync"/> acquired a module slot.</summary>
    private static readonly System.Threading.ManualResetEventSlim _SlotAcquired = new(initialState: false);

    /// <summary>Whether this test process holds its module slot (taken by <see cref="TakeModuleSlotAsync"/>).</summary>
    public static bool HoldsSlot => System.Threading.Volatile.Read(ref _Slot) is not null;

    /// <summary>Blocks a dedicated background thread until this process holds its module slot.</summary>
    internal static void WaitForSlot() => _SlotAcquired.Wait();

    /// <summary>Takes one of <see cref="ModuleLimit"/> slots before the first test runs; waits while every slot is held
    /// by another
    /// test process.</summary>
    /// <param name="cancellationToken">Ends the wait (the run is cancelled).</param>
    /// <returns>A task.</returns>
    /// <remarks>Why: <c>dotnet test --solution</c> starts as many test projects at once as there are processors unless
    /// <c>--max-parallel-test-modules</c> is given, and no file can set that; the slots make the bound hold for every
    /// command. Waiting is
    /// the design here (Section 4.3 (5)): a blocking hand-off across processes, polled every 500 ms because no event
    /// crosses process
    /// boundaries. A waiting test process has loaded only its test framework.</remarks>
    [global::TUnit.Core.Before(global::TUnit.Core.HookType.TestSession)]
    [global::TUnit.Core.Timeout(3_600_000)] // An hour: a waiting project waits for the others to finish.
    public static async System.Threading.Tasks.Task TakeModuleSlotAsync(
        System.Threading.CancellationToken cancellationToken)
    {
        while ((_Slot = TryTakeSlot(SlotFolder, ModuleLimit)) is null)
        {
            await System.Threading.Tasks.Task.Delay(500, cancellationToken);
        }

        _SlotAcquired.Set();
    }

    /// <summary>Takes the first free slot of <paramref name="slots"/> in <paramref name="folder"/>.</summary>
    /// <param name="folder">The slot folder; created when missing.</param>
    /// <param name="slots">The slot count; at least 1.</param>
    /// <returns>The open, exclusively locked slot file; null when every slot is held.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slots"/> is not positive.</exception>
    public static System.IO.FileStream? TryTakeSlot(string folder, int slots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(slots);
        _ = System.IO.Directory.CreateDirectory(folder);
        for (int slot = 0; slot < slots; slot++)
        {
            try
            {
                // FileShare.None: a second open of the same slot fails until the holder's process ends (flock on
                // Linux).
                return new System.IO.FileStream(System.IO.Path.Combine(folder, "slot-" + slot.ToString(System.Globalization
                    .CultureInfo.InvariantCulture) + ".lock"),
                    System.IO.FileMode.OpenOrCreate, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None);
            }
            catch (System.IO.IOException)
            {
                // Held by another test process: try the next slot.
            }
        }

        return null;
    }

    /// <summary>The heavy tests that run at once: max(2, min(processors / 4, memoryBytes / 4 /
    /// <see cref="HostCost"/>)).</summary>
    /// <param name="processors">Logical processors; at least 1.</param>
    /// <param name="memoryBytes">Memory available to the process in bytes; at least 1.</param>
    /// <returns>The limit, at least 2.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="processors"/> or <paramref name="memoryBytes"/> is
    /// not
    /// positive.</exception>
    public static int HostLimit(int processors, long memoryBytes) => _HostLimit(processors, memoryBytes);

    /// <summary>The thread pool's floor of worker threads in a test process: four per logical processor, as many as
    /// TUnit runs tests
    /// at once.</summary>
    /// <param name="processors">Logical processors; at least 1.</param>
    /// <returns>The floor.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="processors"/> is not positive.</exception>
    public static int ThreadFloor(int processors)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(processors);
        return checked(processors * 4);
    }

    /// <summary>Raises the thread pool's floor when the test session starts (never lowers it).</summary>
    /// <remarks>Why: many tests block pool threads on purpose (a barrier that starts eight workers together, a plugin
    /// callback that
    /// hangs until its time limit). Above the floor the pool adds about one thread per half second, so under the load
    /// of a full run,
    /// at below-normal priority, such a test waited tens of seconds for its threads and failed by time, not by
    /// behavior. Threads are
    /// created only when work waits for one; the floor costs nothing while the pool is not starved.</remarks>
    [global::TUnit.Core.Before(global::TUnit.Core.HookType.TestSession)]
    public static void RaiseThreadFloor()
    {
        System.Threading.ThreadPool.GetMinThreads(out int workers, out int io);
        int floor = ThreadFloor(Environment.ProcessorCount);
        if (workers < floor)
        {
            _ = System.Threading.ThreadPool.SetMinThreads(floor, io);
        }
    }

    /// <summary>The parallel test limit of one non-host test module: <c>max(2, UsableProcessors(processors) /
    /// ModuleLimit)</c>, so <see cref="ModuleLimit"/> concurrent modules never oversubscribe the usable
    /// processors.</summary>
    /// <param name="processors">Logical processors; at least 1.</param>
    /// <returns>The limit, at least 2.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="processors"/> is not positive.</exception>
    public static int ModuleParallelLimit(int processors)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(processors);
        return Math.Max(2, TestRunPriority.UsableProcessors(processors) / ModuleLimit);
    }

    /// <summary>See <see cref="HostLimit"/>.</summary>
    /// <param name="processors">Logical processors.</param>
    /// <param name="memoryBytes">Memory in bytes.</param>
    /// <returns>The limit.</returns>
    private static int _HostLimit(int processors, long memoryBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(processors);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(memoryBytes);

        // Both shares are far below int range for any real machine; the long minimum keeps the division exact.
        long byMemory = memoryBytes / 4 / HostCost;
        long limit = Math.Min(processors / 4, byMemory);
        return (int)Math.Max(2, limit);
    }
}

/// <summary>The parallel limit of tests that host an application or drive a browser on this machine.
/// Immutable.</summary>
/// <remarks>Read once per process from the processor count and the memory the runtime reports.</remarks>
public sealed record HostTestLimit : global::TUnit.Core.Interfaces.IParallelLimit
{
    /// <inheritdoc/>
    public int Limit { get; } = TestRunBudget.HostLimit(Environment.ProcessorCount, GC.GetGCMemoryInfo()
        .TotalAvailableMemoryBytes);
}

/// <summary>The parallel limit of tests that start an application process. Immutable.</summary>
public sealed record ProcessTestLimit : global::TUnit.Core.Interfaces.IParallelLimit
{
    /// <inheritdoc/>
    public int Limit => TestRunBudget.ProcessLimit;
}

/// <summary>The parallel limit of a non-host test module so concurrent modules share the usable processors without
/// oversubscription. Immutable.</summary>
public sealed record ModuleTestLimit : global::TUnit.Core.Interfaces.IParallelLimit
{
    /// <inheritdoc/>
    public int Limit { get; } = TestRunBudget.ModuleParallelLimit(Environment.ProcessorCount);
}
