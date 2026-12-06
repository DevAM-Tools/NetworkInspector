// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Actions;

/// <summary>The actions of the base, owner <c>Base</c>: the one home of the base action set.</summary>
/// <remarks>
/// Stateless; the checks read the job manager, which is thread-safe. Sync: NetworkInspector.BaseApp/README.md § Actions
/// (the base actions).</remarks>
/// <seealso cref="ActionRegistry"/>
internal static class BaseActions
{
    /// <summary>The id of the action that removes the ended jobs.</summary>
    internal const string ClearEndedJobsId = "base.jobs.clearEnded";

    /// <summary>Why <c>base.jobs.clearEnded</c> is disabled; one instance, so two disabled states compare
    /// equal.</summary>
    internal static readonly LocalText NoEndedJobs = LocalText.Of<BaseTexts>(static t => t.NoEndedJobs);

    /// <summary>Adds the base actions; the start calls it before the actions are frozen.</summary>
    /// <param name="actions">The action registry, not frozen yet.</param>
    /// <param name="jobs">The job manager the checks read.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The application took a base action's id (the sentence names both
    /// owners).</exception>
    internal static void Register(ActionRegistry actions, JobManager jobs)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(jobs);

        // Clear ended jobs: no subject (it acts on the whole job list); disabled while no job has ended, so it never
        // runs for nothing.
        actions.Add(new ActionDefinition(ClearEndedJobsId, LocalText.Of<BaseTexts>(static t => t.ClearEndedJobs), null,
            LocalText.Of<BaseTexts>(static t => t.ClearEndedJobsTip), null, JobCommands.ClearEnded.Name, static _ => "{}",
            _ => ClearEndedState(jobs)), BaseCommandSet.Owner, null);
    }

    /// <summary>The state of <c>base.jobs.clearEnded</c>: enabled once a job has ended (completed, cancelled, or
    /// failed).</summary>
    /// <param name="jobs">The job manager.</param>
    /// <returns>The state; disabled with <c>No ended jobs</c> while none has.</returns>
    /// <remarks>Cost: one snapshot of the job list, which <c>jobs.endedKept</c> bounds.</remarks>
    internal static ActionState ClearEndedState(JobManager jobs)
    {
        foreach (JobSnapshot job in jobs.Read())
        {
            if (job.State is JobState.Completed or JobState.Cancelled or JobState.Failed)
            {
                return new();
            }
        }

        return new ActionState(false, NoEndedJobs);
    }
}
