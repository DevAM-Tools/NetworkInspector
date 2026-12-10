// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Testing.TestRun;

/// <summary>Keeps every test process out of the person's way from its first instruction: below-normal priority and a
/// quarter of the
/// logical processors left free; every child the tests start (applications, browsers) inherits both on
/// Windows.</summary>
/// <remarks>Why at load: the test framework loads and discovers the tests before any session hook runs; with every test
/// project
/// starting at once, that phase alone took all processors at normal priority and left the desktop unusable. A module
/// initializer runs
/// before the framework's own code. Linux: priority and affinity reach the calling thread only; threads that exist
/// already keep
/// theirs, so a whole run is started with <c>nice -n 10</c> there (README § Build From Source). Stateless; idempotent.
/// Compiled into every test project through <c>Directory.Build.targets</c>, so names are written in full (no file-local
/// usings).
/// Sync: README.md § Build From Source (priority, free processors).</remarks>
public static class TestRunPriority
{
    /// <summary>Lowers the priority and leaves processors free as soon as the test assembly loads.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void YieldAtLoad()
    {
        LowerPriority();
        LeaveProcessorsFree();
    }

    /// <summary>Sets <see cref="System.Diagnostics.ProcessPriorityClass.BelowNormal"/> on the current
    /// process.</summary>
    [global::TUnit.Core.Before(global::TUnit.Core.HookType.TestSession)]
    public static void LowerPriority()
    {
        using System.Diagnostics.Process self = System.Diagnostics.Process.GetCurrentProcess();
        self.PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal;
    }

    /// <summary>The processors a test process may use: all but a quarter (at least one left free); all of them below
    /// four.</summary>
    /// <param name="processors">Logical processors; at least 1.</param>
    /// <returns>The processors for the tests.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="processors"/> is not positive.</exception>
    public static int UsableProcessors(int processors)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(processors);
        return processors < 4
            ? processors
            : processors - Math.Max(1, processors / 4);
    }

    /// <summary>Restricts the current process to the highest <see cref="UsableProcessors"/> processors, so the lowest
    /// ones (including CPU 0 and performance cores on hybrid CPUs) stay free for the person's desktop, editor, and
    /// input.</summary>
    /// <remarks>Skipped above 64 processors (Windows processor groups: one affinity mask covers 64) and on macOS (no
    /// affinity API).
    /// A process already restricted to fewer processors keeps its own mask.</remarks>
    public static void LeaveProcessorsFree()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
        {
            return;
        }

        int processors = Environment.ProcessorCount;
        int usable = UsableProcessors(processors);
        if (usable == processors || processors > 64)
        {
            return;
        }

        using System.Diagnostics.Process self = System.Diagnostics.Process.GetCurrentProcess();
        int free = processors - usable;
        long mask = usable == 64
            ? -1L
            : ((1L << usable) - 1) << free;
        long current = (long)self.ProcessorAffinity;
        long restricted = current & mask;
        if (restricted == 0 || restricted == current)
        {
            return;
        }

        self.ProcessorAffinity = (nint)restricted;
    }
}
