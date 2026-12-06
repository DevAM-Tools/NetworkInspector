// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>Where a job is in its life. Transitions only move forward: Pending, Running, then one end state.</summary>
public enum JobState : byte
{
    /// <summary>Accepted, not yet handed to its thread; a cancel now ends it without running the work.</summary>
    Pending,

    /// <summary>The work was handed to its thread and has not ended.</summary>
    Running,

    /// <summary>The work returned.</summary>
    Completed,

    /// <summary>The job was cancelled before it ran, or its work ended with its own cancellation.</summary>
    Cancelled,

    /// <summary>The work threw, or its thread could not be started.</summary>
    Failed,
}

/// <summary>
/// Why a job ended. The first requested reason wins (a job asked to end with <see cref="Superseded"/> that then
/// completes shows
/// <see cref="JobState.Completed"/> with <see cref="Superseded"/>); <see cref="Failed"/> always wins.
/// </summary>
public enum JobEndReason : byte
{
    /// <summary>The job has not ended.</summary>
    None,

    /// <summary>The work returned and nobody asked it to end.</summary>
    Completed,

    /// <summary>A caller cancelled it (<see cref="JobManager.TryCancel"/> with this reason).</summary>
    Cancelled,

    /// <summary>The work threw or its thread could not be started.</summary>
    Failed,

    /// <summary>The application stopped all jobs (<see cref="JobManager.StopAllAsync"/> or
    /// <see cref="JobManager.DisposeAsync"/>).</summary>
    Shutdown,

    /// <summary>The owner replaced what the job worked on (for example a session restart that replaced the
    /// stack).</summary>
    Superseded,
}
