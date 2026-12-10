// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>Why a request to the <see cref="JobManager"/> was refused.</summary>
public enum JobFailureCode : byte
{
    /// <summary>No job with the id is in the list (never started, removed, or trimmed by
    /// <c>jobs.endedKept</c>).</summary>
    NotFound,

    /// <summary>The job has ended; a cancel has nothing to stop.</summary>
    AlreadyEnded,

    /// <summary>The job is pending or running; only an ended job can be removed.</summary>
    StillRunning,

    /// <summary>The manager stops or was disposed and starts no new jobs.</summary>
    NotAccepting,

    /// <summary>The request breaks a rule of <see cref="JobRequest"/> (a name empty, too long, or containing forbidden
    /// controls, or an instance not of the form <c>kind:instance</c>).</summary>
    InvalidRequest,

    /// <summary>Starting the job would exceed <see cref="JobsLimits.MaxQueued"/> while
    /// <see cref="JobsLimits.MaxActive"/> is full.</summary>
    LimitExceeded,
}

/// <summary>A refused request: the code for programs and one English sentence for people.</summary>
/// <param name="Code">What kind of refusal.</param>
/// <param name="Message">One line without a line break, for example
/// <c>Job 7 (Import) has already ended: cancelled</c>.</param>
public readonly record struct JobFailure(JobFailureCode Code, string Message);
