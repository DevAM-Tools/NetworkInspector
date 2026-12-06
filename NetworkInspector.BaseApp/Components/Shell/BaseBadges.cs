// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The count badges of the base menu entries: unseen errors plus warnings on Messages, running jobs on
/// Jobs.</summary>
/// <remarks>Stateless over the composition; thread-safe (both counts are reads of thread-safe parts).</remarks>
internal static class BaseBadges
{
    /// <summary>The badge count of a base page, or 0.</summary>
    /// <param name="composition">The composition.</param>
    /// <param name="pageId">The page id.</param>
    /// <returns>The count.</returns>
    internal static long CountOf(CoreComposition composition, string pageId)
    {
        ArgumentNullException.ThrowIfNull(composition);
        MessageCounts counts = composition.Messages.Counts;
        return pageId switch
        {
            "messages" => counts.UnseenErrors + counts.UnseenWarnings,
            "jobs" => RunningJobs(composition),
            _ => 0,
        };
    }

    /// <summary>The running and pending jobs.</summary>
    /// <param name="composition">The composition.</param>
    /// <returns>The count.</returns>
    internal static int RunningJobs(CoreComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        int running = 0;
        foreach (JobSnapshot job in composition.Jobs.Read())
        {
            if (job.State is JobState.Running or JobState.Pending)
            {
                running++;
            }
        }

        return running;
    }
}

/// <summary>The zone the UI shows times in (agent answers stay UTC).</summary>
/// <param name="Zone">The zone.</param>
internal sealed record DisplayZone(TimeZoneInfo Zone);
