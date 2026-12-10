// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>
/// The limits of the jobs library. Immutable static data; thread-safe. An application offers all five as settings and
/// passes live holders for <see cref="MaxActive"/>, <see cref="MaxQueued"/>, and <see cref="EndedKept"/> to
/// <see cref="JobManager"/>, <see cref="StopWait"/> to <see cref="JobManager.StopAllAsync"/>, and
/// <see cref="TextLength"/> to <see cref="JobText.BoundText"/> and <see cref="JobText.BoundDescription"/>.
/// </summary>
/// <remarks>Sync: docs/architecture.md § Jobs (Invariants); docs/reference/jobs.md § Jobs limit catalog.</remarks>
public static class JobsLimits
{
    /// <summary>The most jobs allowed to run at the same time; excess starts wait FIFO in
    /// <see cref="JobState.Pending"/>.</summary>
    /// <remarks>
    /// Threat: unbounded concurrent threads or tasks exhaust OS threads, memory, and CPU responsiveness. Configurable:
    /// end user. Posture: secure by default. Value: 128; range 1 to 10,000; off lifts the concurrency cap.
    /// </remarks>
    public static LimitDefinition MaxActive { get; } = new(
        "jobs.maxActive",
        LimitUnits.Count,
        defaultValue: 128,
        minimum: 1,
        maximum: 10_000,
        new LimitTexts(
            Title: "Maximum active jobs",
            Description: "The most jobs allowed to run at the same time; additional starts wait in the pending queue until a running slot opens.",
            Reason: "Starting unbounded background threads or concurrent tasks can exhaust OS thread limits, memory, and CPU responsiveness.",
            Benefit: "Concurrency stays bounded and excess work queues orderly instead of crashing or thrashing the host.",
            SmallerValues: "At 4 only four jobs run in parallel and a fifth waits in pending state until one finishes.",
            LargerValues: "At 512 more concurrent background tasks run in parallel and can reserve more threads and memory.",
            OffEffect: "Every started job dispatches immediately with no concurrency ceiling and can exhaust OS threads or memory."));

    /// <summary>The most pending jobs allowed to wait in the FIFO queue while <see cref="MaxActive"/> is
    /// full.</summary>
    /// <remarks>
    /// Threat: unbounded pending starts retain closures and request metadata without end. Configurable: end user.
    /// Posture: secure by default. Value: 1,000; range 0 to 1,000,000 (0 disables queueing immediately, distinct from
    /// off).
    /// </remarks>
    public static LimitDefinition MaxQueued { get; } = new(
        "jobs.maxQueued",
        LimitUnits.Count,
        defaultValue: 1_000,
        minimum: 0,
        maximum: 1_000_000,
        new LimitTexts(
            Title: "Maximum queued jobs",
            Description: "The most pending jobs allowed to wait in the queue while the active job limit is full; further starts are refused with a limit error.",
            Reason: "If starts arrive faster than running jobs finish, an unbounded pending queue holds closures and request metadata in memory without end.",
            Benefit: "Backpressure fails fast with a clear limit message before memory grows without bound.",
            SmallerValues: "At 0 queueing is disabled so any start above the active limit fails immediately.",
            LargerValues: "At 50000 more waiting jobs can queue during bursts while holding more closures in memory.",
            OffEffect: "Pending jobs can queue without bound and exhaust memory under sustained burst load."));

    /// <summary>The most ended jobs the list keeps.</summary>
    /// <remarks>
    /// Threat: a program that runs many short jobs keeps every ended job in memory and grows without end. Configurable:
    /// end user, as a setting of the application. Posture: secure by default (memory). Value: 1,000, ten times the jobs
    /// of a busy session; range 1 to 1,000,000; off keeps all. A hit removes the oldest ended job and is reported once
    /// per manager life.
    /// </remarks>
    public static LimitDefinition EndedKept { get; } = new(
        "jobs.endedKept",
        LimitUnits.Count,
        defaultValue: 1_000,
        minimum: 1,
        maximum: 1_000_000,
        new LimitTexts(
            Title: "Ended jobs kept",
            Description: "The most ended jobs that the job list keeps; the oldest ended job is removed first.",
            Reason: "Every ended job stays in memory with its name, times, and progress, so a program that runs many short jobs would grow without end.",
            Benefit: "Memory stays bounded while the newest results stay visible.",
            SmallerValues: "Older results disappear sooner: 10 keeps only the last 10 ended jobs.",
            LargerValues: "More history stays visible and uses more memory: 100000 keeps 100000 ended jobs of about 1 KiB each.",
            OffEffect: "Ended jobs are never removed by themselves and a long run can use all memory."));

    /// <summary>The longest wait at exit for jobs that were asked to stop.</summary>
    /// <remarks>
    /// Threat: a job that ignores its cancellation keeps the application from exiting. Configurable: end user. Posture:
    /// secure by default (exit must end). Value: 30 s, ten times the save of an ordinary export; range 1 s to 1 h; off
    /// waits without end. A hit continues the shutdown and names the jobs that did not end.
    /// </remarks>
    public static LimitDefinition StopWait { get; } = new(
        "jobs.stopWait",
        LimitUnits.Duration,
        defaultValue: 30_000,
        minimum: 1_000,
        maximum: 3_600_000,
        new LimitTexts(
            Title: "Job stop wait",
            Description: "The longest time the application waits at exit for running jobs to end after they were asked to stop.",
            Reason: "A job that ignores the request to stop would otherwise keep the application from exiting.",
            Benefit: "The application exits in a bounded time and names the jobs that did not end.",
            SmallerValues: "Exit is faster but cuts slow jobs short: 2 s abandons a job that needs 5 s to save its work.",
            LargerValues: "Slow jobs get time to finish: 5 min lets a large export complete its file before the exit.",
            OffEffect: "The exit waits without end for a job that never stops."));

    /// <summary>The longest status, description, or failure text of a job that windows and agents read, counted in
    /// Unicode scalar values (<see cref="Rune"/>s).</summary>
    /// <remarks>
    /// Threat: a job reporting a huge status text would flood window refreshes and agent responses. Configurable: end
    /// user. Posture: secure by default. Value: 2,000 scalar values; range 100 to 1,000,000; off reads texts whole.
    /// Applied at readers (<see cref="JobText"/>) so running jobs are neither stopped nor slowed.
    /// </remarks>
    public static LimitDefinition TextLength { get; } = new(
        "jobs.textLength",
        LimitUnits.Count,
        defaultValue: 2_000,
        minimum: 100,
        maximum: 1_000_000,
        new LimitTexts(
            Title: "Longest job text",
            Description: "The longest status, description, or failure text of a job that windows and agents read; longer texts are shortened with a visible mark.",
            Reason: "A job that reports a huge text would send it to every window ten times a second and into every agent answer.",
            Benefit: "Windows stay responsive however a job reports.",
            SmallerValues: "At 100 a status of 300 characters shows its first 100.",
            LargerValues: "At 1000000 a job can send 1 MB to each window ten times a second.",
            OffEffect: "Job texts reach windows and agents whole, however large."));

    /// <summary>Every limit of the library, for <see cref="LimitCatalog.Check"/> and front ends that register
    /// them.</summary>
    public static IReadOnlyList<LimitDefinition> All { get; } = [MaxActive, MaxQueued, EndedKept, StopWait, TextLength];

    /// <summary>
    /// The default change hint of a hit the library reports itself when no custom application hint formatter is
    /// configured.
    /// </summary>
    /// <param name="definition">The limit that was hit.</param>
    /// <returns>A sentence ending with a period, as <see cref="LimitMessages.HitMessage"/> requires.</returns>
    internal static string ChangeHint(LimitDefinition definition) => string.Create(
        CultureInfo.InvariantCulture,
        $"Change the setting {definition.Key}, or the value the application passes when it creates the job manager.");
}
