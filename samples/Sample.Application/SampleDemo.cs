// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application;

/// <summary>The sample's demo jobs: <c>sample.demo.start</c> starts a job that counts until it is cancelled,
/// <c>sample.job.fail</c> one
/// that fails after three steps.</summary>
/// <remarks>Shows how an application reaches the jobs of its run: it keeps the composition from
/// <see cref="CoreBuilder.Composed"/>.
/// Thread safety: the composition is published once with a volatile write before any command runs.</remarks>
public sealed class SampleDemo
{
    /// <summary>The composition of the run, once composed.</summary>
    private CoreComposition? _Composition;

    /// <summary>Keeps the composition of the run (the <see cref="CoreBuilder.Composed"/> handler).</summary>
    /// <param name="composition">The composition.</param>
    public void Attach(CoreComposition composition) => Volatile.Write(ref _Composition, composition);

    /// <summary>Starts the job Demo.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The job id, or Failed when the jobs refuse new work (the run is ending).</returns>
    public ValueTask<CommandResult<DemoStarted>> StartAsync(NoParameters parameters, CommandContext context)
    {
        JobManager? jobs = Volatile.Read(ref _Composition)?.Jobs;
        JobRequest request = new("Demo", "Counts until it is stopped.", "sample.demo", "Sample Application", "steps");
        if (jobs is null || !jobs.TryStart(request, static async job =>
        {
            // Cooperative: the delay observes the cancellation, so a cancel ends the job at its next step.
            while (true)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), job.Cancellation).ConfigureAwait(false);
                job.Progress.AddCount(1);
            }
        }, out JobHandle? handle, out _))
        {
            return ValueTask.FromResult(CommandResult.Fail<DemoStarted>(new CommandError(CommandErrorCode.InvalidState,
                "The job Demo did not start: the application is ending.")));
        }

        return ValueTask.FromResult(CommandResult.Ok(new DemoStarted(handle.Id.Value)));
    }

    /// <summary>Starts the job Failing demo, which fails after three steps of 100 ms with a message (the job list shows
    /// it failed,
    /// with the message as its failure).</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The job id, or Failed when the jobs refuse new work (the run is ending).</returns>
    public ValueTask<CommandResult<DemoStarted>> FailAsync(NoParameters parameters, CommandContext context)
    {
        JobManager? jobs = Volatile.Read(ref _Composition)?.Jobs;
        JobRequest request = new("Failing demo", "Fails on purpose after three steps.", "sample.demo", "Sample Application", "steps");
        if (jobs is null || !jobs.TryStart(request, static async job =>
        {
            for (int step = 0; step < 3; step++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), job.Cancellation).ConfigureAwait(false);
                job.Progress.AddCount(1);
            }

            throw new InvalidOperationException("The failing demo job failed after three steps, as it was asked to.");
        }, out JobHandle? handle, out _))
        {
            return ValueTask.FromResult(CommandResult.Fail<DemoStarted>(new CommandError(CommandErrorCode.InvalidState,
                "The job Failing demo did not start: the application is ending.")));
        }

        return ValueTask.FromResult(CommandResult.Ok(new DemoStarted(handle.Id.Value)));
    }
}
