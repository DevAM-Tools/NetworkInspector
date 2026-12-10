// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>Parameters of <c>jobs.list</c>.</summary>
/// <param name="Instance">Only the jobs of exactly this instance, <c>kind:instance</c> (ordinal); every job when
/// null.</param>
/// <param name="PageSize">The most rows of this page, 1 to the ceiling of <c>agent.pageRows</c>; that ceiling when
/// omitted.</param>
/// <param name="Cursor">The cursor of the previous page of the same list and the same narrowing (instance, states, and
/// text); the
/// first page when omitted.</param>
/// <param name="States">Only the jobs in any of these states; every state when null or empty.</param>
/// <param name="Text">Only the jobs whose display name, kind, status text, or failure reason matches this text in the
/// mode
/// <paramref name="Match"/>, ignoring case; at most 1,000 characters in the literal modes
/// (<see cref="TextMatcher.MaxTextLength"/>)
/// and the ceiling of <c>ui.filterPatternSize</c> as a pattern; every job when null or empty.</param>
/// <param name="Match">How <paramref name="Text"/> matches: <c>contains</c> (when omitted), <c>startsWith</c>,
/// <c>endsWith</c>, or
/// <c>pattern</c> (a regular expression matched in linear time) (<see cref="TextMatcher.TryParseMode"/>).</param>
/// <remarks>Sync: docs/agents.md § Status and connected agents (the narrowing table: names and example).</remarks>
public sealed record JobListParameters(string? Instance = null, int? PageSize = null, string? Cursor = null,
    IReadOnlyList<JobState>? States = null, string? Text = null, string? Match = null);

/// <summary>Parameters of a command on one job.</summary>
/// <param name="Id">The job id (from 1).</param>
public sealed record JobIdParameters(long Id);

/// <summary>One job of a list or read answer.</summary>
/// <param name="Id">The job id.</param>
/// <param name="UiName">The display name; may come from a plugin or a file name.</param>
/// <param name="Description">What the job does; may come from a plugin or a file name.</param>
/// <param name="Kind">The job kind.</param>
/// <param name="Owner">Who started it.</param>
/// <param name="State">The state.</param>
/// <param name="EndReason">Why it ended.</param>
/// <param name="Created">When it was accepted.</param>
/// <param name="Started">When it started, or null.</param>
/// <param name="Ended">When it ended, or null.</param>
/// <param name="FailureReason">Why it failed, or null; may carry foreign text. At most <c>jobs.textLength</c>
/// characters: a longer
/// reason is its first characters, and <see cref="FailureReasonShortened"/> says so.</param>
/// <param name="Status">The progress status text, or null; may carry foreign text. At most <c>jobs.textLength</c>
/// characters: a
/// longer text is its first characters, and <see cref="StatusShortened"/> says so.</param>
/// <param name="Fraction">The progress fraction 0–1, or null.</param>
/// <param name="Count">Items done.</param>
/// <param name="Total">Items in total, or -1 when unknown.</param>
/// <param name="CountUnit">The unit of the count, or null.</param>
/// <param name="RatePerSecond">Items per second.</param>
/// <param name="Instance">The instance the job belongs to, <c>kind:instance</c>, or null; kept after the instance
/// ended.</param>
/// <param name="InstanceName">The instance's display name at the read, or null for none and after the instance ended;
/// another
/// client may have typed it.</param>
/// <remarks>Sync: docs/agents.md (the job answer fields).</remarks>
public sealed record JobItem(long Id, [property: UntrustedText] string UiName,
    [property: UntrustedText] string Description, string Kind,
    string Owner, JobState State, JobEndReason EndReason, DateTimeOffset Created, DateTimeOffset? Started,
        DateTimeOffset? Ended,
    [property: UntrustedText] string? FailureReason, [property: UntrustedText] string? Status, double? Fraction,
        long Count, long Total,
    string? CountUnit, double RatePerSecond, string? Instance, [property: UntrustedText] string? InstanceName)
{
    /// <summary>The mark of a <see cref="Status"/> that <c>jobs.textLength</c> shortened, in English
    /// (<c>shortened · 2 000 of 1 000 000 characters kept · jobs.textLength</c>); null when the status is
    /// whole.</summary>
    public string? StatusShortened { get; init; }

    /// <summary>The mark of a <see cref="FailureReason"/> that <c>jobs.textLength</c> shortened, in English; null when
    /// the reason is
    /// whole.</summary>
    public string? FailureReasonShortened { get; init; }

    /// <summary>The mark of a <see cref="Description"/> that <c>jobs.textLength</c> shortened, in English; null when
    /// the description is whole.</summary>
    public string? DescriptionShortened { get; init; }
}

/// <summary>The commands of background jobs.</summary>
public static class JobCommands
{
    /// <summary><c>jobs.list</c>: every listed job, narrowed by instance, states, and text.</summary>
    public static CommandDefinition<JobListParameters, ReadPage<JobItem>> List { get; } = new("jobs.list",
        "Lists the jobs, one page at a time: pending and running first in start order, then ended jobs newest first; instance, states, "
        + "and a text in the name, kind, status, or failure reason narrow, matched as contains (default), startsWith, endsWith, or "
        + "pattern (match).",
        CommandKind.Read, validate: static parameters => BaseCommandSet.CheckInstance(parameters.Instance)
            ?? BaseCommandSet.CheckFilter(parameters.Text, parameters.Match));

    /// <summary><c>jobs.read</c>: one job.</summary>
    public static CommandDefinition<JobIdParameters, JobItem> Read { get; } = new("jobs.read", "Reads one job.", CommandKind.Read,
        validate: static parameters => BaseCommandSet.CheckId(parameters.Id));

    /// <summary><c>jobs.cancel</c>: asks a job to stop; answers at once with the job as it is now.</summary>
    public static CommandDefinition<JobIdParameters, JobItem> Cancel { get; } = new("jobs.cancel",
        "Asks a job to stop; it ends at its next check.", CommandKind.Change, validate: static parameters => BaseCommandSet.CheckId(parameters.Id));

    /// <summary><c>jobs.remove</c>: removes an ended job from the list.</summary>
    public static CommandDefinition<JobIdParameters, JobItem> Remove { get; } = new("jobs.remove", "Removes an ended job from the list.",
        CommandKind.Change, validate: static parameters => BaseCommandSet.CheckId(parameters.Id));

    /// <summary><c>jobs.clearEnded</c>: removes every ended job; a dry run counts them.</summary>
    public static CommandDefinition<NoParameters, CountResult> ClearEnded { get; } = new("jobs.clearEnded",
        "Removes every ended job from the list; a dry run counts them.", CommandKind.Destructive, supportsDryRun: true);
}

/// <summary>The handlers of <see cref="JobCommands"/>. Thread-safe: the job manager is.</summary>
/// <param name="services">What the handlers read.</param>
internal sealed class JobCommandHandlers(BaseServices services)
{
    /// <summary>Lists one page of the jobs.</summary>
    /// <param name="parameters">The narrowing (instance, states, text, mode) and the page.</param>
    /// <param name="context">The call.</param>
    /// <returns>The page, or the refusal of the filter text (a pattern that is invalid or over
    /// <c>ui.filterPatternSize</c>), the page
    /// size, or the cursor.</returns>
    /// <remarks>The version is read before the snapshot: a change in between makes the next cursor stale (refused),
    /// never a
    /// cursor that silently points into a shifted list. A rename changes no job, so the version stays and the next page
    /// shows the
    /// new name. The list name carries every filter, so a cursor of another narrowing is refused. Perf: the filter
    /// reads the
    /// snapshot in place; only a job that passes becomes an item; the matcher is built once per call.</remarks>
    internal ValueTask<CommandResult<ReadPage<JobItem>>> ListAsync(JobListParameters parameters, CommandContext context)
    {
        if (!BaseCommandSet.TryFilter(parameters.Text, parameters.Match, services.FilterPatternSize,
            out TextMatcher? matcher, out CommandError? refusal))
        {
            return ValueTask.FromResult(CommandResult.Fail<ReadPage<JobItem>>(refusal.Value));
        }

        long version = services.Jobs.Version;
        IReadOnlyList<JobSnapshot> jobs = services.Jobs.Read();
        List<JobItem> items = new(jobs.Count);
        LimitValue limit = services.JobTextLength.Value;
        foreach (JobSnapshot job in jobs)
        {
            if (_Passes(job, parameters, matcher, limit))
            {
                items.Add(ToItem(job));
            }
        }

        string? key = BaseCommandSet.ListKey(parameters.Instance, BaseCommandSet.KeyOf(parameters.States), parameters
            .Text,
            BaseCommandSet.MatchKey(matcher));
        return ValueTask.FromResult(services.Paging.TryPage(BaseCommandSet.ListName("jobs", key), version, items,
            parameters.PageSize, parameters.Cursor, out ReadPage<JobItem>? page, out CommandError? error)
            ? CommandResult.Ok(page)
            : CommandResult.Fail<ReadPage<JobItem>>(error.Value));
    }

    /// <summary>Whether a job passes the narrowing of a list read.</summary>
    /// <param name="job">The snapshot.</param>
    /// <param name="filter">Instance (exact, ordinal) and states (any of them); an absent or empty filter passes every
    /// job.</param>
    /// <param name="matcher">The text filter (in the display name, kind, or the answered part of the status text or
    /// failure reason),
    /// or null without one.</param>
    /// <param name="limit">The active value of <c>jobs.textLength</c>: the text matches only the part of a status text
    /// or failure reason the answer carries, so a job never passes for text the agent cannot see.</param>
    /// <returns><see langword="true"/> when the job passes every filter that is set.</returns>
    /// <remarks>
    /// Sync: <c>JobNarrowing.TextPasses</c> of NetworkInspector.BaseApp (the Jobs page matches the same shown part).
    /// </remarks>
    private static bool _Passes(JobSnapshot job, JobListParameters filter, TextMatcher? matcher, LimitValue limit)
    {
        if (filter.Instance is not null && !string.Equals(job.Request.Instance, filter.Instance, StringComparison
            .Ordinal))
        {
            return false;
        }

        if (filter.States is { Count: > 0 } states && !states.Contains(job.State))
        {
            return false;
        }

        if (matcher is null)
        {
            return true;
        }

        string? status = job.Progress.Status is { } statusText
            ? JobText.BoundText(statusText, limit).Text
            : null;
        string? failure = job.FailureReason is { } failureText
            ? JobText.BoundText(failureText, limit).Text
            : null;
        return matcher.Matches(job.Request.UiName) || matcher.Matches(job.Request.Kind)
            || matcher.Matches(status) || matcher.Matches(failure);
    }

    /// <summary>Reads one job.</summary>
    /// <param name="parameters">The id.</param>
    /// <param name="context">The call.</param>
    /// <returns>The job, or NotFound.</returns>
    internal ValueTask<CommandResult<JobItem>> ReadAsync(JobIdParameters parameters, CommandContext context) =>
        ValueTask.FromResult(services.Jobs.TryRead(new JobId(parameters.Id), out JobSnapshot? snapshot)
            ? CommandResult.Ok(ToItem(snapshot))
            : CommandResult.Fail<JobItem>(_NotFound(parameters.Id)));

    /// <summary>Asks a job to stop and answers at once: cancellation is a request, the job ends at its next token
    /// check.</summary>
    /// <param name="parameters">The id.</param>
    /// <param name="context">The call.</param>
    /// <returns>The job as it is now, or the mapped failure.</returns>
    internal ValueTask<CommandResult<JobItem>> CancelAsync(JobIdParameters parameters, CommandContext context)
    {
        JobId id = new(parameters.Id);
        if (!services.Jobs.TryCancel(id, JobEndReason.Cancelled, out JobFailure? failure))
        {
            return ValueTask.FromResult(CommandResult.Fail<JobItem>(_Map(id, failure.Value)));
        }

        return ValueTask.FromResult(services.Jobs.TryRead(id, out JobSnapshot? snapshot)
            ? CommandResult.Ok(ToItem(snapshot))
            : CommandResult.Fail<JobItem>(_NotFound(parameters.Id)));
    }

    /// <summary>Removes an ended job; answers the job as it was.</summary>
    /// <param name="parameters">The id.</param>
    /// <param name="context">The call.</param>
    /// <returns>The removed job, or the mapped failure.</returns>
    internal ValueTask<CommandResult<JobItem>> RemoveAsync(JobIdParameters parameters, CommandContext context)
    {
        JobId id = new(parameters.Id);
        if (!services.Jobs.TryRead(id, out JobSnapshot? snapshot))
        {
            return ValueTask.FromResult(CommandResult.Fail<JobItem>(_NotFound(parameters.Id)));
        }

        return ValueTask.FromResult(services.Jobs.TryRemove(id, out JobFailure? failure)
            ? CommandResult.Ok(ToItem(snapshot))
            : CommandResult.Fail<JobItem>(_Map(id, failure.Value)));
    }

    /// <summary>Removes every ended job; a dry run counts them.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The count.</returns>
    internal ValueTask<CommandResult<CountResult>> ClearEndedAsync(NoParameters parameters, CommandContext context) =>
        ValueTask.FromResult(CommandResult.Ok(new CountResult(context.DryRun
            ? services.Jobs.Read().Count(static job => job.State is JobState.Completed or JobState.Cancelled or JobState
                .Failed)
            : services.Jobs.RemoveEnded())));

    /// <summary>The item of one snapshot, with the display name of its instance as the registry holds it now and its
    /// status text and
    /// failure reason bounded by <c>jobs.textLength</c>.</summary>
    /// <param name="job">The snapshot.</param>
    /// <returns>The item; <see cref="JobItem.InstanceName"/> is null without an instance and after the instance ended;
    /// a text longer
    /// than the limit is its first characters (never half a surrogate pair) with its mark in
    /// <see cref="JobItem.StatusShortened"/> or
    /// <see cref="JobItem.FailureReasonShortened"/>.</returns>
    /// <remarks>The one place every job answer is built (list, read, cancel, remove), so no agent read passes a text
    /// unbounded.
    /// Security: job texts come from plugins and may be any size; the bound keeps each answer and each page of
    /// <c>jobs.list</c>
    /// small. The live limit is read once per item. Cost: a text within the limit passes without a copy; a cut text
    /// costs one
    /// substring and the mark.</remarks>
    internal JobItem ToItem(JobSnapshot job)
    {
        LimitValue limit = services.JobTextLength.Value;
        BoundedJobText? status = job.Progress.Status is { } statusText
            ? JobText.BoundText(statusText, limit)
            : null;
        BoundedJobText? reason = job.FailureReason is { } reasonText
            ? JobText.BoundText(reasonText, limit)
            : null;
        BoundedJobText description = JobText.BoundDescription(job.Request.Description, limit);
        return new JobItem(job.Id.Value, job.Request.UiName, description.Text, job.Request.Kind,
            job.Request.Owner, job.State, job.EndReason, job.Created, job.Started, job.Ended, reason?.Text,
            status?.Text, job.Progress.Fraction, job.Progress.Count, job.Progress.Total, job.Request.CountUnit,
            job.Progress.RatePerSecond, job.Request.Instance,
            BaseCommandSet.InstanceNameOf(services.Targets, job.Request.Instance))
        {
            StatusShortened = status is { Shortened: true }
                ? _Mark(status.Value.KeptCount, status.Value.OriginalCount)
                : null,
            FailureReasonShortened = reason is { Shortened: true }
                ? _Mark(reason.Value.KeptCount, reason.Value.OriginalCount)
                : null,
            DescriptionShortened = description.Shortened
                ? _Mark(description.KeptCount, description.OriginalCount)
                : null,
        };
    }

    /// <summary>The English base texts: agent answers carry English texts, the base's own, whatever the window
    /// language.</summary>
    private static readonly BaseTexts _English = new();

    /// <summary>The English mark of a shortened job text, as agents read it.</summary>
    /// <param name="kept">The characters kept.</param>
    /// <param name="original">The characters of the whole text.</param>
    /// <returns>The mark of <see cref="BaseTexts.JobTextShortened"/>.</returns>
    private static string _Mark(long kept, long original) => _English.JobTextShortened(kept, original);

    /// <summary>The NotFound answer of an id.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The error.</returns>
    private static CommandError _NotFound(long id) => new(CommandErrorCode.NotFound, Invariant($"Job {id} does not exist."), "id");

    /// <summary>Maps a failure of the job library to the answer of a command.</summary>
    /// <param name="id">The job.</param>
    /// <param name="failure">The failure.</param>
    /// <returns>The error.</returns>
    private CommandError _Map(JobId id, JobFailure failure) => failure.Code switch
    {
        JobFailureCode.NotFound => _NotFound(id.Value),
        JobFailureCode.AlreadyEnded => new CommandError(CommandErrorCode.InvalidState, _AlreadyEnded(id, failure)),
        JobFailureCode.InvalidRequest => new CommandError(CommandErrorCode.InvalidParameters, failure.Message),
        JobFailureCode.LimitExceeded => new CommandError(CommandErrorCode.LimitExceeded, failure.Message),
        _ => new CommandError(CommandErrorCode.InvalidState, failure.Message),
    };

    /// <summary><c>Job {id} ({UiName}) has already ended: {state}</c>, the state in lower case.</summary>
    /// <param name="id">The job.</param>
    /// <param name="failure">The library failure, used when the job left the list meanwhile.</param>
    /// <returns>The text.</returns>
    private string _AlreadyEnded(JobId id, JobFailure failure) => services.Jobs.TryRead(id, out JobSnapshot? snapshot)
        ? Invariant($"Job {id.Value} ({snapshot.Request.UiName}) has already ended: {snapshot.State.ToString().ToLowerInvariant()}")
        : failure.Message;
}
