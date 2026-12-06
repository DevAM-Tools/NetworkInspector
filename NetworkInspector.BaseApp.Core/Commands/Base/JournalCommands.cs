// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>Parameters of <c>journal.replay</c>.</summary>
/// <param name="Path">The journal file, fully qualified.</param>
public sealed record JournalReplayParameters(string Path);

/// <summary>The commands of the command journal.</summary>
public static class JournalCommands
{
    /// <summary>The queue of <c>journal.replay</c>: its lines run on the queues of their own commands, so the replay
    /// must not
    /// hold one of them (the re-entrancy refusal would stop every line of queue <c>app</c>).</summary>
    internal const string Queue = "journal";

    /// <summary>The longest journal path, matching <c>files.list</c> and <c>dashboard.import</c>.</summary>
    private const int _MaxPath = 4096;

    /// <summary><c>journal.replay</c>: runs a journal file through the pipeline, line by line.</summary>
    public static CommandDefinition<JournalReplayParameters, ReplayResult> Replay { get; } = new("journal.replay",
        "Replays a command journal file line by line through every check; the first refused line stops it; an agent's path obeys "
        + "access.agentReadFolders while the restriction is on.",
        CommandKind.Change,
        validate: static parameters => _CheckPath(parameters.Path))
    {
        OwnQueue = Queue,
    };

    /// <summary>Checks the path length and qualification.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The refusal, or null.</returns>
    private static CommandError? _CheckPath(string path)
    {
        if (BaseCommandSet.CheckLength(path, _MaxPath, "path") is { } lengthError)
        {
            return lengthError;
        }

        return Path.IsPathFullyQualified(path)
            ? null
            : new CommandError(CommandErrorCode.InvalidParameters,
                Invariant($"The journal path must be fully qualified: {StrictParameters.Clip(path)}."), "path");
    }
}

/// <summary>The handler of <see cref="JournalCommands"/>.</summary>
/// <param name="services">What the handler reads.</param>
internal sealed class JournalCommandHandlers(BaseServices services)
{
    /// <summary>Replays a journal file; an agent path outside <c>access.agentReadFolders</c> is refused with
    /// <c>NotAllowed</c>, while a
    /// stopped replay is an ok answer whose result says where and why it stopped.</summary>
    /// <param name="parameters">The path.</param>
    /// <param name="context">The call.</param>
    /// <returns>The outcome.</returns>
    internal async ValueTask<CommandResult<ReplayResult>> ReplayAsync(JournalReplayParameters parameters,
        CommandContext context)
    {
        // Security: check the agent read-folder allow-list before Pass 1 opens the file or counts its lines.
        // Threat: an agent probes arbitrary file existence/line counts or replays journals outside
        // access.agentReadFolders.
        // Mitigation: fail closed with NotAllowed before touching the filesystem. Rejected: checking after Pass 1.
        // Residual risk: a link retargeted between check and open by a same-user process.
        if (services.FilesOrNull is { } files && !files.TryCheckRead(parameters.Path, context.Origin, "path",
            out CommandError? denied))
        {
            return CommandResult.Fail<ReplayResult>(denied.Value);
        }

        return CommandResult.Ok(await services.Pipeline.Journal
            .ReplayAsync(parameters.Path, CommandPipeline.FlagOf(context.Origin), context.Cancellation)
            .ConfigureAwait(false));
    }
}
