// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application;

/// <summary>The sample's closing work <c>sample.flush</c>: when the application ends, by any way, it writes one line to
/// the log that
/// says it closed cleanly and names the open page and the running jobs, read while both are still there.</summary>
/// <remarks>Shows what closing work is for: the base runs it first in the shutdown, before the jobs are cancelled and
/// the UI state is
/// saved, so an application can still read and save its own state. Thread safety: the composition is published once
/// with a volatile
/// write before any closing work can run.</remarks>
public sealed class SampleClosing
{
    /// <summary>The name of the closing work.</summary>
    internal const string Name = "sample.flush";

    /// <summary>The composition of the run, once composed.</summary>
    private CoreComposition? _Composition;

    /// <summary>Keeps the composition of the run (the <see cref="CoreBuilder.Composed"/> handler).</summary>
    /// <param name="composition">The composition.</param>
    public void Attach(CoreComposition composition) => Volatile.Write(ref _Composition, composition);

    /// <summary>Writes the line <c>Sample Application closed cleanly (open page counter, 1 running job).</c> as an Info
    /// message, which the
    /// base writes to the log file.</summary>
    /// <param name="cancellationToken">Cancelled at the limit <c>app.closingWait</c>; this work never waits.</param>
    /// <returns>A completed task.</returns>
    /// <remarks>Nothing happens when the composition never existed (a start that was refused before it
    /// composed).</remarks>
    public Task FlushAsync(CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _Composition) is not { } composition)
        {
            return Task.CompletedTask;
        }

        // The UI state and the jobs are still there: closing work runs before the jobs are cancelled and the state is
        // saved.
        string page = composition.Pages.OpenPage.Value.Id;
        int running = composition.Jobs.Read().Count(static job => job.State is JobState.Pending or JobState.Running);
        string jobs = running == 1
            ? "1 running job"
            : Invariant($"{running} running jobs");
        composition.Messages.Emit(MessageType.Info, "sample", Invariant($"{SampleOwner.Name} closed cleanly (open page {page}, {jobs})."));
        return Task.CompletedTask;
    }
}
