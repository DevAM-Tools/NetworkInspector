// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>Parameters of <c>commands.search</c>.</summary>
/// <param name="Text">Words to find in names and descriptions; empty lists every command.</param>
/// <param name="Max">The most commands to answer, at least 1; the answer never holds more than the catalog.</param>
public sealed record CommandSearchParameters(string Text = "", int Max = 20);

/// <summary>The answer of <c>commands.search</c>.</summary>
/// <param name="Commands">The best matches, best first.</param>
public sealed record CommandSearchResult(IReadOnlyList<CommandDescriptor> Commands);

/// <summary>Parameters of <c>commands.describe</c>.</summary>
/// <param name="Name">The command name.</param>
public sealed record CommandNameParameters(string Name);

/// <summary>One submission of a <c>commands.log</c> answer.</summary>
/// <param name="Sequence">The sequence number.</param>
/// <param name="Time">When it was submitted.</param>
/// <param name="Origin">Where it came from.</param>
/// <param name="Target">The target text as given; may come from an agent.</param>
/// <param name="Name">The command name, clipped to 128 characters.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="Error">The error code when it did not end ok.</param>
/// <param name="DurationMilliseconds">From submit to answer.</param>
/// <param name="ParametersJson">The parameters, compact, secrets masked, cut at <c>commands.logEntrySize</c>; may come
/// from an agent.</param>
/// <param name="ParametersShortened">Whether <paramref name="ParametersJson"/> was cut at <c>commands.logEntrySize</c>;
/// the command
/// ran with its full parameters either way (<see cref="CommandLogEntry.ParametersShortened"/>).</param>
/// <param name="ParametersBytes">The UTF-8 size of the compact parameters before any cut
/// (<see cref="CommandLogEntry.ParametersBytes"/>).</param>
public sealed record CommandLogItem(long Sequence, DateTimeOffset Time, CommandOrigin Origin,
    [property: UntrustedText] string? Target, string Name,
    CommandOutcome Outcome, CommandErrorCode? Error, double DurationMilliseconds,
        [property: UntrustedText] string ParametersJson,
    bool ParametersShortened, long ParametersBytes);

/// <summary>Parameters of <c>commands.log</c>.</summary>
/// <param name="Origins">Only the submissions of any of these origins; every origin when null or empty.</param>
/// <param name="Outcomes">Only the submissions with any of these outcomes; every outcome when null or empty.</param>
/// <param name="Instance">Only the submissions whose target is exactly this instance, <c>kind:instance</c> (ordinal);
/// all when
/// null.</param>
/// <param name="Text">Only the submissions whose name, target, logged parameters, or error code matches this text in
/// the mode
/// <paramref name="Match"/>, ignoring case; at most 1,000 characters in the literal modes
/// (<see cref="TextMatcher.MaxTextLength"/>)
/// and the ceiling of <c>ui.filterPatternSize</c> as a pattern; all when null or empty.</param>
/// <param name="PageSize">The most rows of this page, 1 to the ceiling of <c>agent.pageRows</c>; that ceiling when
/// omitted.</param>
/// <param name="Cursor">The cursor of the previous page of the same narrowing; the newest submissions when
/// omitted.</param>
/// <param name="Match">How <paramref name="Text"/> matches: <c>contains</c> (when omitted), <c>startsWith</c>,
/// <c>endsWith</c>, or
/// <c>pattern</c> (a regular expression matched in linear time) (<see cref="TextMatcher.TryParseMode"/>).</param>
/// <remarks>A superset of <see cref="PageParameters"/>: a call with only <c>pageSize</c> and <c>cursor</c> reads as
/// before.
/// Sync: docs/agents.md § Status and connected agents (the narrowing table: names and example).</remarks>
public sealed record CommandLogParameters(IReadOnlyList<CommandOrigin>? Origins = null,
    IReadOnlyList<CommandOutcome>? Outcomes = null,
    string? Instance = null, string? Text = null, int? PageSize = null, string? Cursor = null, string? Match = null);

/// <summary>The commands that describe the commands: the catalog and the log.</summary>
public static class CatalogCommands
{
    /// <summary>
    /// Longest search text. Sync: RestCommands._MaxSearch (the REST query names the same bound <c>search</c>).
    /// </summary>
    private const int _MaxText = 200;

    /// <summary><c>commands.search</c>: finds commands by words.</summary>
    public static CommandDefinition<CommandSearchParameters, CommandSearchResult> Search { get; } = new("commands.search",
        "Finds commands by words in their names and descriptions.", CommandKind.Read, reachableBeforeAcceptance: true,
        validate: static parameters => _CheckSearch(parameters));

    /// <summary><c>commands.describe</c>: one command with its schemas and examples.</summary>
    public static CommandDefinition<CommandNameParameters, CommandDescriptor> Describe { get; } = new("commands.describe",
        "Describes one command with its parameter and result schemas and examples.", CommandKind.Read, reachableBeforeAcceptance: true,
        validate: static parameters => BaseCommandSet.CheckLength(parameters.Name, _MaxText, "name"));

    /// <summary><c>commands.log</c>: the newest submissions, narrowed by origins, outcomes, instance, and
    /// text.</summary>
    public static CommandDefinition<CommandLogParameters, ReadPage<CommandLogItem>> Log { get; } = new("commands.log",
        "Lists the newest command submissions with their outcomes, one page at a time; origins, outcomes, the target instance "
        + "(kind:instance), and a text in the name, target, parameters, or error code narrow, matched as contains (default), startsWith, "
        + "endsWith, or pattern (match).", CommandKind.Read,
        validate: static parameters => BaseCommandSet.CheckInstance(parameters.Instance) ?? BaseCommandSet.CheckFilter(
            parameters.Text, parameters.Match));

    /// <summary>Checks the search parameters.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The refusal, or null.</returns>
    /// <remarks>No upper bound: the answer is bounded by the catalog, which only the application and its plugins fill;
    /// REST bounds
    /// max by agent.pageRows.</remarks>
    private static CommandError? _CheckSearch(CommandSearchParameters parameters) => parameters.Max < 1
        ? new CommandError(CommandErrorCode.InvalidParameters, Invariant($"The parameter max is {parameters.Max}; it must be at least 1."), "max")
        : BaseCommandSet.CheckLength(parameters.Text, _MaxText, "text");
}

/// <summary>The handlers of <see cref="CatalogCommands"/>. Thread-safe: catalog and log are.</summary>
/// <param name="services">What the handlers read.</param>
internal sealed class CatalogCommandHandlers(BaseServices services)
{
    /// <summary>Finds commands.</summary>
    /// <param name="parameters">The words and the most matches.</param>
    /// <param name="context">The call.</param>
    /// <returns>The matches.</returns>
    internal ValueTask<CommandResult<CommandSearchResult>> SearchAsync(CommandSearchParameters parameters,
        CommandContext context) =>
        ValueTask.FromResult(CommandResult.Ok(new CommandSearchResult(services.Pipeline.Catalog.Search(parameters.Text,
            parameters.Max))));

    /// <summary>Describes one command.</summary>
    /// <param name="parameters">The name.</param>
    /// <param name="context">The call.</param>
    /// <returns>The descriptor, or NotFound.</returns>
    internal ValueTask<CommandResult<CommandDescriptor>> DescribeAsync(CommandNameParameters parameters,
        CommandContext context) =>
        ValueTask.FromResult(services.Pipeline.Catalog.TryGet(parameters.Name, out CommandDescriptor? descriptor)
            ? CommandResult.Ok(descriptor)
            : CommandResult.Fail<CommandDescriptor>(new CommandError(CommandErrorCode.NotFound,
                Invariant($"Unknown command '{StrictParameters.Clip(parameters.Name)}'."), "name")));

    /// <summary>Lists one page of the newest submissions.</summary>
    /// <param name="parameters">The narrowing and the page.</param>
    /// <param name="context">The call.</param>
    /// <returns>The page, newest first, or the refusal of the filter text (a pattern that is invalid or over
    /// <c>ui.filterPatternSize</c>), the page size, or the cursor.</returns>
    /// <remarks>Paged by key (the sequence number), not by list version: every call of this command is itself logged,
    /// so a
    /// version cursor would be stale at the very next call. The keys only decrease, so no entry appears twice. The list
    /// name
    /// carries every filter, so a cursor of another narrowing is refused. The matcher is built once per call.</remarks>
    internal ValueTask<CommandResult<ReadPage<CommandLogItem>>> LogAsync(CommandLogParameters parameters,
        CommandContext context)
    {
        if (!BaseCommandSet.TryFilter(parameters.Text, parameters.Match, services.FilterPatternSize,
            out TextMatcher? matcher, out CommandError? refusal))
        {
            return ValueTask.FromResult(CommandResult.Fail<ReadPage<CommandLogItem>>(refusal.Value));
        }

        CommandLog log = services.Pipeline.Log;
        string? key = BaseCommandSet.ListKey(BaseCommandSet.KeyOf(parameters.Origins), BaseCommandSet.KeyOf(parameters
            .Outcomes),
            parameters.Instance, parameters.Text, BaseCommandSet.MatchKey(matcher));
        return ValueTask.FromResult(services.Paging.TryPageByKey(BaseCommandSet.ListName("commands.log", key), below => _Below(log,
            below, parameters, matcher),
            parameters.PageSize, parameters.Cursor, out ReadPage<CommandLogItem>? page, out CommandError? error)
            ? CommandResult.Ok(page)
            : CommandResult.Fail<ReadPage<CommandLogItem>>(error.Value));
    }

    /// <summary>The log entries below a sequence number that pass the narrowing, newest first, as items, read from the
    /// log in
    /// chunks.</summary>
    /// <param name="log">The command log.</param>
    /// <param name="below">Only sequence numbers below this one; every entry when null.</param>
    /// <param name="filter">Origins, outcomes, and instance.</param>
    /// <param name="matcher">The text filter, or null without one.</param>
    /// <returns>The items with their sequence numbers, read lazily.</returns>
    /// <remarks>Perf: each chunk is one binary search and at most <see cref="_LogChunk"/> entries copied under the
    /// log's lock, so a
    /// page costs O(page + log n) and allocates one chunk array, not a copy and a sort of the whole log. The filter
    /// reads each entry
    /// in place; only an entry that passes becomes an item. The pager stops reading after its page, so later chunks are
    /// never
    /// read.</remarks>
    private static IEnumerable<(long Key, CommandLogItem Entry)> _Below(CommandLog log, long? below,
        CommandLogParameters filter, TextMatcher? matcher)
    {
        CommandLogEntry[] chunk = new CommandLogEntry[_LogChunk];
        long? next = below;
        while (true)
        {
            int read = log.ReadBelow(next, chunk);
            for (int index = 0; index < read; index++)
            {
                CommandLogEntry entry = chunk[index];
                if (!_Passes(entry, filter, matcher))
                {
                    continue;
                }

                yield return (entry.Sequence, new CommandLogItem(entry.Sequence, entry.Time, entry.Origin, entry.Target,
                    entry.Name, entry.Outcome,
                    entry.Error, entry.Duration.TotalMilliseconds, entry.ParametersJson, entry.ParametersShortened,
                        entry.ParametersBytes));
            }

            if (read < _LogChunk)
            {
                yield break;
            }

            next = chunk[read - 1].Sequence;
        }
    }

    /// <summary>Whether a log entry passes the narrowing of <c>commands.log</c>.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="filter">Origins and outcomes (any of them) and instance (the target, exact, ordinal); an absent or
    /// empty filter
    /// passes every entry.</param>
    /// <param name="matcher">The text filter (in the name, the target, the logged parameters, or the error code name),
    /// or null
    /// without one.</param>
    /// <returns><see langword="true"/> when the entry passes every filter that is set.</returns>
    /// <remarks>Perf: no allocation; the error code is matched by its precomputed name
    /// (<see cref="_ErrorNames"/>).</remarks>
    private static bool _Passes(CommandLogEntry entry, CommandLogParameters filter, TextMatcher? matcher)
    {
        if (filter.Origins is { Count: > 0 } origins && !origins.Contains(entry.Origin))
        {
            return false;
        }

        if (filter.Outcomes is { Count: > 0 } outcomes && !outcomes.Contains(entry.Outcome))
        {
            return false;
        }

        if (filter.Instance is not null && !string.Equals(entry.Target, filter.Instance, StringComparison.Ordinal))
        {
            return false;
        }

        return matcher is null || matcher.Matches(entry.Name) || matcher.Matches(entry.Target) || matcher.Matches(entry
            .ParametersJson)
            || matcher.Matches(_ErrorName(entry.Error));
    }

    /// <summary>The name of an error code as the command log page shows it (<c>InvalidParameters</c>), or null without
    /// a code.</summary>
    /// <param name="code">The code, or null.</param>
    /// <returns>The name, or null for null and for a value outside the enum.</returns>
    private static string? _ErrorName(CommandErrorCode? code) => code is { } value && (int)value < _ErrorNames.Length
        ? _ErrorNames[(int)value]
        : null;

    /// <summary>The names of <see cref="CommandErrorCode"/> by value. Perf: built once, so the text filter never
    /// formats an enum per
    /// row. Invariant: the codes run from 0 without gaps, so the value is the index.</summary>
    private static readonly string[] _ErrorNames = Enum.GetNames<CommandErrorCode>();

    /// <summary>The entries one read of <see cref="_Below"/> copies from the log. Tuning: big enough for a usual page,
    /// small
    /// enough to stay off the large object heap and to hold the log's lock briefly.</summary>
    private const int _LogChunk = 128;
}
