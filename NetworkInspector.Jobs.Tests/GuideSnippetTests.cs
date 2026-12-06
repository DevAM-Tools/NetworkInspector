// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs.Tests;

/// <summary>The code of the package README, run as a test so that the documented example cannot go stale.</summary>
/// <remarks>
/// Sync: <c>NetworkInspector.Jobs/README.md</c> § Quickstart shows the body of
/// <see cref="TheQuickstartCompletesTheImport"/>
/// line by line; only its first line differs (the README writes to <see cref="Console.Out"/>, the test to a
/// <see cref="StringWriter"/>). A change of the snippet is made in the test and the README together.
/// </remarks>
internal sealed class GuideSnippetTests
{
    #region Quickstart

    [Test, Property("Card", "TEST-DOC-README")]
    public async Task TheQuickstartCompletesTheImport()
    {
        StringWriter output = new();

        // A manager keeps ended jobs up to jobs.endedKept; the writer owns the live value (Limit has no public
        // constructor).
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);

        // The work is not async: an async lambda without await is warning CS1998.
        if (jobs.TryStart(new JobRequest("Import", "Import counters", "sample.import", "Sample Application", "rows"),
            context =>
            {
                for (long i = 0; i < 1_000_000; i++)
                {
                    context.Cancellation.ThrowIfCancellationRequested();
                    context.Progress.AddCount(1);
                }

                return ValueTask.CompletedTask;
            }, out JobHandle? job, out JobFailure? failure))
        {
            await job.Completion;
            output.WriteLine(job.Read().State);
        }
        else
        {
            output.WriteLine(failure.Value.Message);
        }

        await Assert.That(output.ToString()).IsEqualTo("Completed" + Environment.NewLine);
    }

    #endregion
}
