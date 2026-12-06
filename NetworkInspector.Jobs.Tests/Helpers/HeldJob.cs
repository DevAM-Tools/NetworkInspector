// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs.Tests.Helpers;

/// <summary>
/// A blocking job that stays Running until the test releases it (it then completes) or cancels it (it then ends
/// Cancelled).
/// It hands its <see cref="JobContext"/> to the test, so the test can act as the one progress writer while the work
/// waits.
/// Thread-safe for one test: the work thread only waits; the test thread releases.
/// </summary>
internal sealed class HeldJob : IDisposable
{
    /// <summary>Set by the test to let the work return.</summary>
    private readonly ManualResetEventSlim _Release = new();

    /// <summary>Completed by the work with its context once it runs.</summary>
    private readonly TaskCompletionSource<JobContext> _Context = new(TaskCreationOptions
        .RunContinuationsAsynchronously);

    /// <summary>Creates the holder; only <see cref="StartAsync"/> calls it and starts its job.</summary>
    private HeldJob()
    {
    }

    /// <summary>The handle of the held job.</summary>
    public JobHandle Handle { get; private set; } = null!; // Non-null after StartAsync: assigned before it returns.

    /// <summary>The context the work received; the test writes progress through it.</summary>
    public JobContext Context { get; private set; } = null!; // Non-null after StartAsync: assigned before it returns.

    /// <summary>Starts a held blocking job and waits until its work runs.</summary>
    /// <param name="jobs">The manager.</param>
    /// <param name="name">The job's UI name.</param>
    /// <param name="countUnit">The count unit of the request.</param>
    /// <returns>The holder of the running job.</returns>
    /// <exception cref="InvalidOperationException">The manager refused the start.</exception>
    public static async Task<HeldJob> StartAsync(JobManager jobs, string name = "Held", string? countUnit = null)
    {
        HeldJob held = new();
        if (!jobs.TryStartBlocking(new JobRequest(name, "Waits for the test", "test.held", "Tests", countUnit), held._Work,
            out JobHandle? job, out JobFailure? failure))
        {
            // No job runs, so no thread waits on the event.
            held._Release.Dispose();
            throw new InvalidOperationException(failure.Value.Message);
        }

        held.Handle = job;
        held.Context = await held._Context.Task.WaitAsync(TimeSpan.FromSeconds(10));
        return held;
    }

    /// <summary>Lets the work return and waits for the job's end.</summary>
    /// <returns>A task that completes after the end state is published.</returns>
    public async Task ReleaseAsync()
    {
        _Release.Set();
        await Handle.Completion;
    }

    /// <summary>Releases the work; disposes the event once the job has ended (a thread may still wait on it
    /// before).</summary>
    public void Dispose()
    {
        _Release.Set();
        if (Handle.Completion.IsCompleted)
        {
            _Release.Dispose();
        }
    }

    /// <summary>The work: publishes the context, then waits for the release or the job's cancellation.</summary>
    /// <param name="context">The job's context.</param>
    private void _Work(JobContext context)
    {
        _ = _Context.TrySetResult(context);
        _Release.Wait(context.Cancellation);
    }
}
