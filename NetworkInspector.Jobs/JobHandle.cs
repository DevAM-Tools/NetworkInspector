// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>
/// The caller's view of one started job. Thread-safe. Stays valid after the job left the manager's list (removed or
/// trimmed):
/// it holds the job itself, not a lookup.
/// </summary>
public sealed class JobHandle
{
    /// <summary>The job.</summary>
    private readonly JobEntry _Entry;

    /// <summary>Creates the handle of an entry; only <see cref="JobEntry"/> calls it.</summary>
    /// <param name="entry">The job this handle shows.</param>
    internal JobHandle(JobEntry entry)
    {
        _Entry = entry;
    }

    /// <summary>The job's id.</summary>
    public JobId Id => _Entry.Id;

    /// <summary>The current state: one volatile read, no allocation (for loops that poll the state).</summary>
    public JobState State => _Entry.State;

    /// <summary>A snapshot of the whole job; allocates one <see cref="JobSnapshot"/>.</summary>
    /// <returns>The snapshot.</returns>
    public JobSnapshot Read() => _Entry.Snapshot();

    /// <summary>Completes after the job's end state is published; never faults, never cancels.</summary>
    public Task Completion => _Entry.Completion;
}

/// <summary>Everything about one job at one moment.</summary>
/// <param name="Id">The id.</param>
/// <param name="Request">What the job is.</param>
/// <param name="State">The state.</param>
/// <param name="EndReason">Why it ended; <see cref="JobEndReason.None"/> while pending or running.</param>
/// <param name="Created">When it was accepted (the manager's clock).</param>
/// <param name="Started">When it became Running; <see langword="null"/> when it never ran.</param>
/// <param name="Ended">When it ended; <see langword="null"/> while pending or running.</param>
/// <param name="FailureReason">For a failed job one sanitized line <c>{exception type}: {message}</c>; else
/// <see langword="null"/>.</param>
/// <param name="Progress">The progress at the time of the snapshot.</param>
/// <param name="IsCancelRequested"><see langword="true"/> once cancellation has been requested for this job.</param>
/// <param name="Elapsed">Monotonic execution duration: <see cref="TimeSpan.Zero"/> while pending (or never started),
/// live while running, and frozen once ended.</param>
public sealed record JobSnapshot(
    JobId Id,
    JobRequest Request,
    JobState State,
    JobEndReason EndReason,
    DateTimeOffset Created,
    DateTimeOffset? Started,
    DateTimeOffset? Ended,
    string? FailureReason,
    JobProgressSnapshot Progress,
    bool IsCancelRequested = false,
    TimeSpan Elapsed = default);
