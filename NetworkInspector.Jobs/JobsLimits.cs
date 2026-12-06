// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>
/// The limits of the jobs library. Immutable static data; thread-safe. An application offers both as settings and
/// passes the live
/// value of <see cref="EndedKept"/> to <see cref="JobManager"/> and the value of <see cref="StopWait"/> to
/// <see cref="JobManager.StopAllAsync"/>.
/// </summary>
/// <remarks>Sync: docs/architecture.md § Jobs (Invariants); README.md § Limits.</remarks>
public static class JobsLimits
{
    /// <summary>The most ended jobs the list keeps.</summary>
    /// <remarks>
    /// Threat: a program that runs many short jobs keeps every ended job in memory and grows without end. Configurable:
    /// end user,
    /// as a setting of the application. Posture: secure by default (memory). Value: 1,000, ten times the jobs of a busy
    /// session;
    /// range 1 to 1,000,000; off keeps all. A hit removes the oldest ended job and is reported once per manager life.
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
    /// secure by
    /// default (exit must end). Value: 30 s, ten times the save of an ordinary export; range 1 s to 1 h; off waits
    /// without end.
    /// A hit continues the shutdown and names the jobs that did not end (the caller of StopAllAsync reports them).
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

    /// <summary>Every limit of the library, for LimitCatalog.Check and for a front end that lists them.</summary>
    public static IReadOnlyList<LimitDefinition> All { get; } = [EndedKept, StopWait];

    /// <summary>
    /// The change hint of a hit the library reports itself. The library does not know the front end, so the sentence
    /// says who
    /// decides (the same rule as SettingsLimits.ChangeHint of the settings library).
    /// </summary>
    /// <param name="definition">The limit that was hit.</param>
    /// <returns>A sentence that ends with a period, as LimitMessages.HitMessage requires.</returns>
    internal static string ChangeHint(LimitDefinition definition) => string.Create(
        CultureInfo.InvariantCulture,
        $"Change the setting {definition.Key}, or the value the application passes when it creates the job manager.");
}
