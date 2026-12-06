// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>Parameters of <c>messages.list</c>.</summary>
/// <param name="Types">Only entries of any of these types; all types when null or empty.</param>
/// <param name="Source">Only entries of exactly this source (ordinal); all when null.</param>
/// <param name="PageSize">The most rows of this page, 1 to the ceiling of <c>agent.pageRows</c>; that ceiling when
/// omitted.</param>
/// <param name="Cursor">The cursor of the previous page of the same narrowing (types, source, instance, and text); the
/// newest
/// entries when omitted.</param>
/// <param name="Instance">Only entries of exactly this instance, <c>kind:instance</c> (ordinal); all when null.</param>
/// <param name="Text">Only entries whose text, source, or exception text matches this text in the mode
/// <paramref name="Match"/>,
/// ignoring case; at most 1,000 characters in the literal modes (<see cref="TextMatcher.MaxTextLength"/>) and the
/// ceiling of
/// <c>ui.filterPatternSize</c> as a pattern; all when null or empty.</param>
/// <param name="Match">How <paramref name="Text"/> matches: <c>contains</c> (when omitted), <c>startsWith</c>,
/// <c>endsWith</c>, or
/// <c>pattern</c> (a regular expression matched in linear time) (<see cref="TextMatcher.TryParseMode"/>).</param>
/// <remarks>Sync: docs/agents.md § Status and connected agents (the narrowing table: names and example).</remarks>
public sealed record MessageListParameters(IReadOnlyList<MessageType>? Types = null, string? Source = null,
    int? PageSize = null,
    string? Cursor = null, string? Instance = null, string? Text = null, string? Match = null);

/// <summary>Parameters of a command on one message.</summary>
/// <param name="Id">The message id (from 1).</param>
public sealed record MessageIdParameters(long Id);

/// <summary>One message of a list answer.</summary>
/// <param name="Id">The message id.</param>
/// <param name="Type">The kind.</param>
/// <param name="Source">Who emitted it; may come from a plugin.</param>
/// <param name="Text">The text, possibly shortened; may come from a plugin, a file, or another client.</param>
/// <param name="Shortened">Whether the text was shortened.</param>
/// <param name="ExceptionText">The exception type and message, or null.</param>
/// <param name="Count">How often it arrived.</param>
/// <param name="First">The first arrival.</param>
/// <param name="Last">The last arrival.</param>
/// <param name="Instance">The instance the message belongs to, <c>kind:instance</c>, or null; kept after the instance
/// ended.</param>
/// <param name="InstanceName">The instance's display name at the read, or null for none and after the instance ended;
/// another
/// client may have typed it.</param>
/// <param name="Returned">Whether the entry started because its message arrived again after a person or an agent
/// deleted the
/// previous entry (<see cref="MessageEntry.Returned"/>).</param>
/// <param name="StackTrace">The stack frames of the exception chain, shortened like the text, or null without an
/// exception, without
/// frames, or while <c>messages.stackTraces</c> was off at the arrival (<see cref="MessageEntry.StackTrace"/>); may
/// come from a plugin.</param>
public sealed record MessageItem(long Id, MessageType Type, [property: UntrustedText] string Source,
    [property: UntrustedText] string Text,
    bool Shortened, [property: UntrustedText] string? ExceptionText, long Count, DateTimeOffset First,
        DateTimeOffset Last, string? Instance,
    [property: UntrustedText] string? InstanceName, bool Returned, [property: UntrustedText] string? StackTrace);

/// <summary>The commands of the message list.</summary>
public static class MessageCommands
{
    /// <summary><c>messages.list</c>: the entries, filtered by types, source, instance, and text.</summary>
    public static CommandDefinition<MessageListParameters, ReadPage<MessageItem>> List { get; } = new("messages.list",
        "Lists the messages, newest first, filtered by types, source, instance (kind:instance), and a text in the message, its source, "
        + "or its exception, matched as contains (default), startsWith, endsWith, or pattern (match), one page at a time.", CommandKind.Read,
        validate: static parameters => BaseCommandSet.CheckLength(parameters.Source, 200, "source") ?? BaseCommandSet
            .CheckInstance(parameters.Instance)
            ?? BaseCommandSet.CheckFilter(parameters.Text, parameters.Match));

    /// <summary><c>messages.delete</c>: deletes one entry.</summary>
    public static CommandDefinition<MessageIdParameters, Done> Delete { get; } = new("messages.delete", "Deletes one message.", CommandKind.Change,
        validate: static parameters => BaseCommandSet.CheckId(parameters.Id));

    /// <summary><c>messages.clear</c>: deletes every entry; a dry run counts them.</summary>
    public static CommandDefinition<NoParameters, CountResult> Clear { get; } = new("messages.clear",
        "Deletes every message; a dry run counts them.", CommandKind.Destructive, supportsDryRun: true);

    /// <summary><c>messages.markSeen</c>: marks every entry seen.</summary>
    public static CommandDefinition<NoParameters, Done> MarkSeen { get; } = new("messages.markSeen", "Marks every message as seen.", CommandKind.Change);
}

/// <summary>The handlers of <see cref="MessageCommands"/>. Thread-safe: the hub is.</summary>
/// <param name="services">What the handlers read.</param>
internal sealed class MessageCommandHandlers(BaseServices services)
{
    /// <summary>The rows read from the view per batch.</summary>
    private const int _Batch = 64;

    /// <summary>Lists one page of the entries.</summary>
    /// <param name="parameters">The filter and the page.</param>
    /// <param name="context">The call.</param>
    /// <returns>The page, or the refusal of the filter text (a pattern that is invalid or over
    /// <c>ui.filterPatternSize</c>), the page
    /// size, or the cursor.</returns>
    /// <remarks>Paged by key (the message id): a flood of new messages at the front never invalidates an agent's
    /// cursor, and
    /// the call reads the rows of one page plus the rows the filter skips, never the whole ring. The list name carries
    /// every filter
    /// (instance, source, types, text, mode), so a cursor of another narrowing is refused. The matcher is built once
    /// per call.</remarks>
    internal ValueTask<CommandResult<ReadPage<MessageItem>>> ListAsync(MessageListParameters parameters,
        CommandContext context)
    {
        if (!BaseCommandSet.TryFilter(parameters.Text, parameters.Match, services.FilterPatternSize,
            out TextMatcher? matcher, out CommandError? refusal))
        {
            return ValueTask.FromResult(CommandResult.Fail<ReadPage<MessageItem>>(refusal.Value));
        }

        MessageView view = services.Messages.View();
        TargetRegistry targets = services.Targets;
        string? key = BaseCommandSet.ListKey(parameters.Instance, parameters.Source, BaseCommandSet.KeyOf(parameters
            .Types),
            parameters.Text, BaseCommandSet.MatchKey(matcher));
        return ValueTask.FromResult(services.Paging.TryPageByKey(BaseCommandSet.ListName("messages", key),
            below => _Rows(view, below, parameters, matcher, targets), parameters.PageSize, parameters.Cursor,
                out ReadPage<MessageItem>? page,
            out CommandError? error)
            ? CommandResult.Ok(page)
            : CommandResult.Fail<ReadPage<MessageItem>>(error.Value));
    }

    /// <summary>The rows of a view below a key that pass the filter, newest first, read in batches.</summary>
    /// <param name="view">The view of this call.</param>
    /// <param name="below">Only ids below this one; every row when null.</param>
    /// <param name="filter">Types, source, and instance.</param>
    /// <param name="matcher">The text filter, or null without one.</param>
    /// <param name="targets">The registry that names the instances at this read.</param>
    /// <returns>The rows with their ids, read lazily.</returns>
    /// <remarks>Perf: the filter reads the type, the source, and the instance of each row in place
    /// (<see cref="MessageView.TryPeek"/>); only a row that passes is copied into the one-slot batch (a reference, no
    /// allocation),
    /// matched against the text, and only a row that passes that too becomes an item, so a filter that matches rarely
    /// scans the
    /// ring without allocating per row. Without a filter the rows are copied in batches.</remarks>
    private static IEnumerable<(long Key, MessageItem Entry)> _Rows(MessageView view, long? below,
        MessageListParameters filter,
        TextMatcher? matcher, TargetRegistry targets)
    {
        long row = below is { } key
            ? view.FirstRowOlderThan(new MessageId(key))
            : 0;
        bool filtered = filter.Types is { Count: > 0 } || filter.Source is not null || filter.Instance is not null
            || matcher is not null;
        MessageEntry[] batch = new MessageEntry[filtered ? 1 : _Batch];
        while (row < view.Count)
        {
            if (filtered)
            {
                // The ring overwrote the rest of the view since it was taken: the oldest rows are gone.
                if (!view.TryPeek(row, out MessageType type, out string? source, out string? instance))
                {
                    yield break;
                }

                bool typeOk = filter.Types is not { Count: > 0 } types || types.Contains(type);
                bool sourceOk = filter.Source is null || string.Equals(source, filter.Source, StringComparison.Ordinal);
                bool instanceOk = filter.Instance is null || string.Equals(instance, filter.Instance, StringComparison
                    .Ordinal);
                if (typeOk && sourceOk && instanceOk)
                {
                    if (view.Read(row, batch) == 0)
                    {
                        yield break;
                    }

                    // The text is matched on the shown texts of the row (the text, the source, the exception), after
                    // the cheap
                    // in-place checks, so only rows that pass them are read whole.
                    MessageEntry entry = batch[0];
                    if (matcher is null || matcher.Matches(entry.Text) || matcher.Matches(entry.Source) || matcher
                        .Matches(entry.ExceptionText))
                    {
                        yield return (entry.Id.Value, ToItem(entry, targets));
                    }
                }

                row++;
                continue;
            }

            int read = view.Read(row, batch);
            if (read == 0)
            {
                yield break;
            }

            for (int index = 0; index < read; index++)
            {
                yield return (batch[index].Id.Value, ToItem(batch[index], targets));
            }

            row += read;
        }
    }

    /// <summary>Deletes one entry.</summary>
    /// <param name="parameters">The id.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done, or NotFound.</returns>
    internal ValueTask<CommandResult<Done>> DeleteAsync(MessageIdParameters parameters, CommandContext context) =>
        ValueTask.FromResult(services.Messages.TryDelete(new MessageId(parameters.Id))
            ? CommandResult.Ok<Done>(new())
            : CommandResult.Fail<Done>(new CommandError(CommandErrorCode.NotFound, Invariant($"Message {parameters.Id} does not exist."), "id")));

    /// <summary>Deletes every entry; a dry run counts them.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The count.</returns>
    internal ValueTask<CommandResult<CountResult>> ClearAsync(NoParameters parameters, CommandContext context) =>
        ValueTask.FromResult(CommandResult.Ok(new CountResult(context.DryRun
            ? (int)Math.Min(services.Messages.View().Count, int.MaxValue)
            : services.Messages.Clear())));

    /// <summary>Marks every entry seen.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done.</returns>
    internal ValueTask<CommandResult<Done>> MarkSeenAsync(NoParameters parameters, CommandContext context)
    {
        services.Messages.MarkSeen();
        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>The item of one entry, with the display name of its instance as the registry holds it now.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="targets">The target registry.</param>
    /// <returns>The item; <see cref="MessageItem.InstanceName"/> is null without an instance and after the instance
    /// ended.</returns>
    /// <remarks>Perf: one dictionary read per row that carries an instance.</remarks>
    internal static MessageItem ToItem(MessageEntry entry, TargetRegistry targets) => new(entry.Id.Value, entry.Type,
        entry.Source, entry.Text,
        entry.Shortened, entry.ExceptionText, entry.Count, entry.First, entry.Last, entry.Instance, BaseCommandSet
            .InstanceNameOf(targets, entry.Instance),
        entry.Returned, entry.StackTrace);
}
