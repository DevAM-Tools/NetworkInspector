// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Files;

/// <summary>The handler of <c>files.list</c>: one folder, filtered, sorted, and paged, with the count of the files the
/// filter left out;
/// a folder above <c>ui.fileListEntries</c> is refused with the hit sentence, never cut, and the listing runs off the
/// calling thread bounded by <c>ui.fileListTimeout</c>.</summary>
/// <param name="limit">Live <c>ui.fileListEntries</c>.</param>
/// <param name="paging">The paging of the agent list reads.</param>
/// <param name="files">The agent file rule.</param>
/// <param name="bounded">The timeout and worker concurrency guard.</param>
/// <remarks>Thread-safety: no shared state (the limit, paging, and bounded guard are thread-safe).
/// <para>Security: threat — a folder with millions of entries exhausts memory while a window or an agent lists it, or
/// a slow/unreachable drive freezes the caller. Mitigation — entries are counted against <c>ui.fileListEntries</c> and
/// the entire probe sequence runs off the UI thread bounded by <c>ui.fileListTimeout</c> with <c>LimitExceeded</c>;
/// rejected — a silent cut or unbounded wait. Residual risk — with a limit off the person accepted an unbounded
/// listing or wait.</para></remarks>
internal sealed class FileListing(Limit limit, ReadPaging paging, AgentFileAccess files, BoundedFileAccess bounded)
{
    /// <summary>The list name in the cursor tag.</summary>
    private const string _ListName = "files";

    /// <summary>Lists one page bounded by <c>ui.fileListTimeout</c> and <paramref name="context"/>'s
    /// cancellation token.</summary>
    /// <param name="parameters">Path, filter, cursor, page size.</param>
    /// <param name="context">The call (its origin is checked against the agent rule).</param>
    /// <returns>The page, or the refusal.</returns>
    internal ValueTask<CommandResult<FilesListResult>> ListAsync(FilesListParameters parameters, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);

        // Fast pure validation before scheduling worker work: relative paths never touch the file system.
        string path = parameters.Path;
        if (!Path.IsPathFullyQualified(path))
        {
            return ValueTask.FromResult(CommandResult.Fail<FilesListResult>(new CommandError(
                CommandErrorCode.InvalidParameters,
                Invariant($"{AgentFileAccess.ClipPath(path)} is no fully qualified path."), "path")));
        }

        return bounded.RunAsync(
            Invariant($"Listing {AgentFileAccess.ClipPath(path)}"),
            token => _List(parameters, context.Origin, token),
            context.Cancellation);
    }

    /// <summary>The listing itself, running inside the bounded worker.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="origin">The origin.</param>
    /// <param name="cancellationToken">Cancels the enumeration between entries.</param>
    /// <returns>The result.</returns>
    private CommandResult<FilesListResult> _List(FilesListParameters parameters, CommandOrigin origin,
        CancellationToken cancellationToken)
    {
        // 1. Network rule for every origin, agent rule for agent origins, then an existing folder.
        string path = parameters.Path;
        if (!files.TryCheckNetworkAs(origin, path, NetworkPermission.FollowSwitch, out string? networkRefusal))
        {
            return CommandResult.Fail<FilesListResult>(
                new CommandError(CommandErrorCode.NotAllowed, networkRefusal, "path"));
        }

        // Security: the agent rule before the existence check. Threat: with the restriction on, an agent probes which
        // folders exist anywhere on the machine through different answers. Mitigation: every path outside the lists
        // answers NotAllowed, existing or not. Rejected: one sentence for both cases after the existence check.
        if (!files.TryCheckRead(path, origin, "path", out CommandError? refused))
        {
            return CommandResult.Fail<FilesListResult>(refused.Value);
        }

        cancellationToken.ThrowIfCancellationRequested();
        IFileProbe probe = files.Probe;
        if (!probe.FolderExists(path))
        {
            return CommandResult.Fail<FilesListResult>(new CommandError(CommandErrorCode.NotFound,
                Invariant($"Folder {AgentFileAccess.ClipPath(path)} does not exist."), "path"));
        }

        // 2. Read with the count bound: the ceiling is read once, so a change during the listing applies to the next
        // one. The files the filter leaves out are counted in the same pass.
        long ceiling = limit.Ceiling;
        string[] patterns = (parameters.Filter ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries
            | StringSplitOptions.TrimEntries);
        List<FileEntry> entries = [];
        long counted = 0;
        long filteredOut = 0;
        DateTime writtenUtc;
        try
        {
            foreach (ProbeEntry info in probe.List(path))
            {
                cancellationToken.ThrowIfCancellationRequested();
                counted++;
                if (counted > ceiling)
                {
                    return CommandResult.Fail<FilesListResult>(new CommandError(CommandErrorCode.LimitExceeded,
                        BaseAppLimits.HitMessage(limit, Invariant($"Folder {AgentFileAccess.ClipPath(path)} has more entries than the listing allows"))));
                }

                bool isFolder = info.Folder;
                if (!isFolder && patterns.Length > 0 && !patterns.Any(pattern => FileSystemName.MatchesSimpleExpression(
                    pattern, info.Name, ignoreCase: true)))
                {
                    // Never above counted, which the ceiling bounds; a long holds more entries than a folder can have.
                    filteredOut++;
                    continue;
                }

                entries.Add(new FileEntry(info.Name, isFolder, info.Size, info.LastWriteUtc));
            }

            cancellationToken.ThrowIfCancellationRequested();
            writtenUtc = probe.FolderWrittenUtc(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return CommandResult.Fail<FilesListResult>(new CommandError(CommandErrorCode.Failed,
                Invariant($"Folder {AgentFileAccess.ClipPath(path)} cannot be read: {exception.Message}")));
        }

        // 3. Folders first, then by name ignoring case; the page through the shared cursor (a changed folder refuses
        // an old cursor).
        entries.Sort(static (left, right) => left.Folder != right.Folder
            ? (left.Folder ? -1 : 1)
            : string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));
        long version = _Version(path, parameters.Filter, entries.Count, writtenUtc);
        if (!paging.TryPage(_ListName, version, entries, parameters.PageSize, parameters.Cursor,
            out ReadPage<FileEntry>? page, out CommandError? pageError))
        {
            return CommandResult.Fail<FilesListResult>(pageError.Value);
        }

        return CommandResult.Ok(new FilesListResult(path, page.Entries, entries.Count, page.Cursor, filteredOut));
    }

    /// <summary>The version stamp of one listing: a hash of the folder, the filter, the count, and the folder's write
    /// time, so a cursor of another folder or of a changed folder is refused.</summary>
    /// <param name="path">The folder.</param>
    /// <param name="filter">The filter.</param>
    /// <param name="count">The entries.</param>
    /// <param name="written">The folder's last write time.</param>
    /// <returns>The stamp.</returns>
    private static long _Version(string path, string? filter, int count, DateTime written)
    {
        Span<byte> hash = stackalloc byte[32];
        byte[] text = Encoding.UTF8.GetBytes(Invariant($"{path}\n{filter}\n{count}\n{written.Ticks}"));
        _ = SHA256.HashData(text, hash);
        return BinaryPrimitives.ReadInt64LittleEndian(hash);
    }
}
