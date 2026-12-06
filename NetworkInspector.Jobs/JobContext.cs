// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>
/// What a job's work receives: its id, the token that a cancel fires, and the progress it reports. Created by the
/// manager once
/// per job. Thread-safe: the members are immutable; <see cref="Progress"/> has its own contract (one writer).
/// </summary>
public sealed class JobContext
{
    /// <summary>Creates the context of one job; only <see cref="JobManager"/> calls it.</summary>
    /// <param name="id">The job's id.</param>
    /// <param name="progress">The job's progress.</param>
    /// <param name="cancellation">The token of the job's own cancellation source (last, as CA1068 requires).</param>
    internal JobContext(JobId id, JobProgress progress, CancellationToken cancellation)
    {
        Id = id;
        Cancellation = cancellation;
        Progress = progress;
    }

    /// <summary>The job's id.</summary>
    public JobId Id { get; }

    /// <summary>Fires when the job is cancelled (a caller, a stop of all jobs, or the owner).</summary>
    public CancellationToken Cancellation { get; }

    /// <summary>The progress the work reports; written by the work only.</summary>
    public JobProgress Progress { get; }
}
