// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Files;

/// <summary>The handler of <c>files.drives</c>: enumerates permitted Windows drives off the calling thread under
/// <c>ui.fileListTimeout</c>, honoring <c>access.networkPaths</c> and <c>access.restrictAgentFiles</c>; returns an
/// empty list on Linux and macOS.</summary>
/// <param name="files">The agent file access rule and probe seam.</param>
/// <param name="bounded">The timeout and worker concurrency guard.</param>
/// <remarks>Thread-safe: stateless beyond its thread-safe dependencies.</remarks>
internal sealed class DriveListing(AgentFileAccess files, BoundedFileAccess bounded)
{
    /// <summary>Lists permitted drives.</summary>
    /// <param name="parameters">Empty parameters.</param>
    /// <param name="context">The command context (origin and cancellation token).</param>
    /// <returns>The sorted permitted drives, or a timeout/cancellation/failure error.</returns>
    internal ValueTask<CommandResult<FilesDrivesResult>> ListAsync(NoParameters parameters, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        return bounded.RunAsync("Drive listing", token => _List(context.Origin, token), context.Cancellation);
    }

    /// <summary>Maps an OS <see cref="DriveType"/> to its stable lowercase English wire string.</summary>
    /// <param name="kind">The OS drive type.</param>
    /// <returns>The wire string (<c>fixed</c>, <c>removable</c>, <c>network</c>, <c>cdRom</c>, <c>ram</c>, or
    /// <c>unknown</c>).</returns>
    internal static string WireKind(DriveType kind) => kind switch
    {
        DriveType.Fixed => "fixed",
        DriveType.Removable => "removable",
        DriveType.Network => "network",
        DriveType.CDRom => "cdRom",
        DriveType.Ram => "ram",
        _ => "unknown",
    };

    /// <summary>Performs the synchronous drive enumeration inside the bounded worker.</summary>
    private CommandResult<FilesDrivesResult> _List(CommandOrigin origin, CancellationToken cancellationToken)
    {
        IFileProbe probe = files.Probe;
        if (!probe.IsWindows)
        {
            return CommandResult.Ok(new FilesDrivesResult([]));
        }

        IReadOnlyList<ProbeDrive> raw;
        try
        {
            raw = probe.ListDrives();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return CommandResult.Fail<FilesDrivesResult>(new CommandError(CommandErrorCode.Failed,
                Invariant($"Drives cannot be listed: {exception.Message}")));
        }

        cancellationToken.ThrowIfCancellationRequested();
        bool networkAllowed = files.NetworkAllowed;
        List<DriveEntry> entries = new(raw.Count);
        foreach (ProbeDrive drive in raw)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (drive.Kind == DriveType.Network && !networkAllowed)
            {
                continue;
            }

            if (!files.IsDriveReadable(drive.Path, drive.Kind, origin))
            {
                continue;
            }

            string? label = drive.Kind == DriveType.Network ? null : drive.Label;
            entries.Add(new DriveEntry(drive.Path, WireKind(drive.Kind), label));
        }

        entries.Sort(static (left, right) => string.Compare(left.Path, right.Path, StringComparison.OrdinalIgnoreCase));
        return CommandResult.Ok(new FilesDrivesResult(entries));
    }
}
