// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>What a job is, for people and filters. Validated by <see cref="JobManager.TryStart"/>, not here.</summary>
/// <param name="UiName">
/// The name people see; 1 to 200 characters. Sync: Job.cs of NetworkInspector.Sessions (_ManagerNameLength).
/// </param>
/// <param name="Description">One line about what the job does; may be empty.</param>
/// <param name="Kind">A stable category for filters and thread names, for example <c>sample.import</c>; 1 to 200
/// characters.</param>
/// <param name="Owner">Who started the job, for people, for example <c>Sample Application</c>; 1 to 200
/// characters.</param>
/// <param name="CountUnit">The unit of <see cref="JobProgress.SetCount"/> (for example <c>rows</c>);
/// <see langword="null"/> or 1 to 200 characters.</param>
/// <example>
/// <code>
/// JobRequest request = new("Count to 10", "Adds one per step.", "sample.count", "Sample Application", "steps") {
/// Instance = "counter:1" };
/// </code>
/// </example>
public sealed record JobRequest(string UiName, string Description, string Kind, string Owner, string? CountUnit = null)
{
    /// <summary>The one instance the job belongs to, as text <c>kind:instance</c> (for example <c>counter:1</c>), or
    /// <see langword="null"/> for none.</summary>
    /// <remarks>The library checks only the form (<see cref="JobManager.TryStart"/>), never whether the instance exists
    /// or what it
    /// is: it knows no application. The application reads it back from <see cref="JobSnapshot.Request"/> to name and
    /// filter its
    /// jobs.</remarks>
    public string? Instance { get; init; }
}

/// <summary>Asynchronous job work; runs on the thread pool and observes
/// <see cref="JobContext.Cancellation"/>.</summary>
/// <param name="context">The job's id, cancellation, and progress.</param>
/// <returns>Completes when the work is done; an exception fails the job, its own cancellation cancels it.</returns>
public delegate ValueTask JobWork(JobContext context);

/// <summary>Blocking job work; runs on a dedicated background thread and observes
/// <see cref="JobContext.Cancellation"/>.</summary>
/// <param name="context">The job's id, cancellation, and progress.</param>
public delegate void BlockingJobWork(JobContext context);
