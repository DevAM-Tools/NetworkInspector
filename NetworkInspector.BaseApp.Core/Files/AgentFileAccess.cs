// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Files;

/// <summary>The opt-in restriction of file access by agents: with <c>access.restrictAgentFiles</c> on, a path from
/// origin Rest,
/// Mcp, Cli, or Replay must lie in <c>access.agentReadFolders</c> (reading) or <c>access.agentWriteFolders</c>
/// (writing). Ui and
/// Plugin are never restricted. Open by default.</summary>
/// <remarks>Stateless apart from the bound settings; thread-safe: every call reads the live application settings
/// (lock-free reads
/// of the settings package), so a change applies at once.
/// <para>Security: threat — an agent reads or writes files outside the folders the user allowed, through <c>..</c>, a
/// prefix
/// without separator (<c>allowedX</c> next to <c>allowed</c>), or a link whose target leaves the folder. Mitigation —
/// the path is
/// made absolute, each existing prefix is resolved through symbolic links and junctions
/// (<see cref="FileSystemInfo.ResolveLinkTarget(bool)"/>) before the next segment is appended, the allowed folders are
/// resolved the
/// same way, and the match is "equal, or starts with the folder plus a separator" (ignoring case on Windows and macOS).
/// Rejected —
/// a string prefix test on the raw path. Residual risk — a link created after the check and before the use (a race by a
/// process
/// of the same user), and agents can still read what Ui-origin commands they trigger read.</para></remarks>
public sealed class AgentFileAccess
{
    /// <summary>The comparison of paths on this platform.</summary>
    private static readonly StringComparison _Comparison = OperatingSystem.IsLinux()
        ? StringComparison.Ordinal
        : StringComparison.OrdinalIgnoreCase;

    /// <summary>The application settings, bound once by the composition.</summary>
    private SettingsManager? _Settings;

    /// <summary>The file-system probe seam used by the network classifier and file browser checks.</summary>
    private IFileProbe _Probe = SystemFileProbe.Instance;

    /// <summary>The bounded file-access guard (<c>ui.fileListTimeout</c>), bound once by the composition.</summary>
    private BoundedFileAccess? _Bounded;

    /// <summary>Creates the access rule; the composition binds the settings.</summary>
    /// <param name="probe">Optional file-system probe seam for tests.</param>
    internal AgentFileAccess(IFileProbe? probe = null)
    {
        if (probe is not null)
        {
            _Probe = probe;
        }
    }

    /// <summary>The active file-system probe seam.</summary>
    internal IFileProbe Probe => Volatile.Read(ref _Probe);

    /// <summary>Whether the active platform supports Windows drive enumeration and drive roots.</summary>
    public bool SupportsDrives => Probe.IsWindows;

    /// <summary>Whether the applied value of <c>access.networkPaths</c> is currently on.</summary>
    internal bool NetworkAllowed =>
        Volatile.Read(ref _Settings)?.GetBoolSetting(BaseSettings.AccessNetworkPaths) == true;

    /// <summary>Replaces the probe seam before binding (test seam).</summary>
    /// <param name="probe">The probe, or <see langword="null"/> for <see cref="SystemFileProbe.Instance"/>.</param>
    internal void SetProbe(IFileProbe? probe) =>
        Volatile.Write(ref _Probe, probe ?? SystemFileProbe.Instance);

    /// <summary>Binds the live application settings once.</summary>
    /// <param name="settings">The application settings manager.</param>
    /// <exception cref="InvalidOperationException">Bound twice.</exception>
    internal void Bind(SettingsManager settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (Interlocked.CompareExchange(ref _Settings, settings, null) is not null)
        {
            throw new InvalidOperationException("The agent file access is bound already.");
        }
    }

    /// <summary>Binds the bounded file-access guard once.</summary>
    /// <param name="bounded">The bounded guard.</param>
    internal void BindBounded(BoundedFileAccess bounded)
    {
        ArgumentNullException.ThrowIfNull(bounded);
        _ = Interlocked.CompareExchange(ref _Bounded, bounded, null);
    }

    /// <summary>Checks whether <paramref name="path"/> is allowed under the network-paths rule off the calling thread,
    /// bounded by <c>ui.fileListTimeout</c> and <paramref name="cancellationToken"/>.</summary>
    /// <param name="path">The path to check.</param>
    /// <param name="permission">Whether to follow <c>access.networkPaths</c> or deny network paths outright.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns><see langword="null"/> when allowed; otherwise <c>NotAllowed</c>, <c>LimitExceeded</c>, or
    /// <c>Cancelled</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public ValueTask<CommandError?> CheckNetworkAsync(string path, NetworkPermission permission,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        BoundedFileAccess? bounded = Volatile.Read(ref _Bounded);
        if (bounded is null)
        {
            if (TryCheckNetwork(path, permission, out string? syncRefusal))
            {
                return ValueTask.FromResult<CommandError?>(null);
            }

            return ValueTask.FromResult<CommandError?>(
                new CommandError(CommandErrorCode.NotAllowed, syncRefusal, "path"));
        }

        return bounded.RunCheckAsync(
            Invariant($"Checking {ClipPath(path)}"),
            token =>
            {
                token.ThrowIfCancellationRequested();
                if (TryCheckNetwork(path, permission, out string? refusal))
                {
                    return null;
                }

                return new CommandError(CommandErrorCode.NotAllowed, refusal, "path");
            },
            cancellationToken);
    }

    /// <summary>Checks whether <paramref name="path"/> is allowed under the network-paths rule for a window caller
    /// (<see cref="CommandOrigin.Ui"/>).</summary>
    /// <param name="path">The path to check.</param>
    /// <param name="permission">Whether to follow <c>access.networkPaths</c> or deny network paths outright.</param>
    /// <param name="refusal">One sentence explaining the refusal when returning <see langword="false"/>; otherwise
    /// <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the path is allowed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool TryCheckNetwork(string path, NetworkPermission permission, [NotNullWhen(false)] out string? refusal) =>
        TryCheckNetworkAs(CommandOrigin.Ui, path, permission, out refusal);

    /// <summary>Checks whether <paramref name="path"/> is allowed under the network-paths rule for a given origin
    /// and caller permission.</summary>
    /// <param name="origin">Who asks.</param>
    /// <param name="path">The path to check.</param>
    /// <param name="permission">The caller's permission (<see cref="NetworkPermission.Deny"/> refuses network paths
    /// whatever the switch says; <see cref="NetworkPermission.FollowSwitch"/> follows the applied switch).</param>
    /// <param name="refusal">The refusal sentence when returning <see langword="false"/>; otherwise
    /// <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    internal bool TryCheckNetworkAs(CommandOrigin origin, string path, NetworkPermission permission,
        [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(path);
        _ = origin;
        if (!NetworkPaths.IsNetworkPath(path, Probe, Probe.IsWindows))
        {
            refusal = null;
            return true;
        }

        if (permission == NetworkPermission.Deny)
        {
            refusal = NetworkDenied(path);
            return false;
        }

        if (NetworkAllowed)
        {
            refusal = null;
            return true;
        }

        refusal = NetworkRefusal(path);
        return false;
    }

    /// <summary>Refusal sentence when <c>access.networkPaths</c> is off.</summary>
    /// <param name="path">The network path.</param>
    /// <returns>One sentence naming the clipped path and <c>access.networkPaths</c>.</returns>
    internal static string NetworkRefusal(string path) =>
        Invariant($"{ClipPath(path)} is a network path; turn on {BaseSettings.AccessNetworkPaths} in the application settings to use it.");

    /// <summary>Refusal sentence when a caller explicitly denied network paths via
    /// <see cref="NetworkPermission.Deny"/>.</summary>
    /// <param name="path">The network path.</param>
    /// <returns>One sentence naming the clipped path.</returns>
    internal static string NetworkDenied(string path) =>
        Invariant($"{ClipPath(path)} is a network path and is not allowed here.");

    /// <summary>Checks a path an origin wants to read.</summary>
    /// <param name="path">The path (untrusted).</param>
    /// <param name="origin">Who asks.</param>
    /// <param name="parameter">The parameter the refusal names, for example <c>paths</c>.</param>
    /// <param name="error"><c>NotAllowed</c> naming the path and <c>access.agentReadFolders</c>.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    public bool TryCheckRead(string path, CommandOrigin origin, string parameter, [NotNullWhen(
        false)] out CommandError? error) =>
        _TryCheck(path, origin, parameter, ValueRules.AgentReadFolders, out error);

    /// <summary>Checks a path an origin wants to write.</summary>
    /// <param name="path">The path (untrusted).</param>
    /// <param name="origin">Who asks.</param>
    /// <param name="parameter">The parameter the refusal names.</param>
    /// <param name="error"><c>NotAllowed</c> naming the path and <c>access.agentWriteFolders</c>.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    public bool TryCheckWrite(string path, CommandOrigin origin, string parameter, [NotNullWhen(
        false)] out CommandError? error) =>
        _TryCheck(path, origin, parameter, ValueRules.AgentWriteFolders, out error);

    /// <summary>The longest path echoed in a sentence; longer ones end with an ellipsis.</summary>
    private const int _MaxEcho = 1024;

    /// <summary>Path separators used when walking segments without allocating a Split array.</summary>
    private static readonly SearchValues<char> _Separators =
        SearchValues.Create([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);

    /// <summary>A path for a sentence: whole up to 1,024 characters (a refusal must name the path), else its
    /// start.</summary>
    /// <param name="path">The path (untrusted).</param>
    /// <returns>The text.</returns>
    internal static string ClipPath(string path) => TextClip.WithEllipsis(path, _MaxEcho);

    /// <summary>Whether an origin is an agent's (restricted when the switch is on).</summary>
    /// <param name="origin">The origin.</param>
    /// <returns><see langword="true"/> for Rest, Mcp, Cli, and Replay.</returns>
    internal static bool IsAgent(CommandOrigin origin) => origin is CommandOrigin.Rest or CommandOrigin
        .Mcp or CommandOrigin.Cli or CommandOrigin.Replay;

    /// <summary>Resolves a path through every link on its way: each existing prefix is replaced by its final link
    /// target before the
    /// next segment is appended.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The resolved, absolute path without a trailing separator (except a root).</returns>
    /// <exception cref="ArgumentException">The path is not valid.</exception>
    /// <exception cref="IOException">A link cannot be read.</exception>
    internal static string Resolve(string path)
    {
        string full = Path.GetFullPath(path);
        string root = Path.GetPathRoot(full) ?? string.Empty;
        string current = root;
        ReadOnlySpan<char> remaining = full.AsSpan(root.Length);
        while (!remaining.IsEmpty)
        {
            int slash = remaining.IndexOfAny(_Separators);
            ReadOnlySpan<char> segment = slash < 0
                ? remaining
                : remaining[..slash];
            remaining = slash < 0
                ? ReadOnlySpan<char>.Empty
                : remaining[(slash + 1)..];
            if (segment.IsEmpty)
            {
                continue;
            }

            string next = Path.Join(current.AsSpan(), segment);
            // Perf: check FileAttributes once; allocate FileSystemInfo only when an existing entry is a symbolic link
            // or junction.
            if (_TryGetReparseTarget(next, out string? resolvedTarget))
            {
                next = resolvedTarget;
            }

            current = next;
        }

        return current.Length > root.Length
            ? current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            : current;
    }

    /// <summary>Resolves the final target when <paramref name="path"/> exists and is a reparse point (symbolic link or
    /// junction).</summary>
    /// <param name="path">The absolute prefix to inspect.</param>
    /// <param name="targetPath">The resolved absolute target when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="path"/> is a link whose final target resolved.</returns>
    private static bool _TryGetReparseTarget(string path, [NotNullWhen(true)] out string? targetPath)
    {
        targetPath = null;
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }

        if ((attributes & FileAttributes.ReparsePoint) == 0)
        {
            return false;
        }

        FileSystemInfo info = (attributes & FileAttributes.Directory) != 0
            ? new DirectoryInfo(path)
            : new FileInfo(path);
        if (info.LinkTarget is not null && info.ResolveLinkTarget(returnFinalTarget: true) is { } target)
        {
            targetPath = Path.GetFullPath(target.FullName);
            return true;
        }

        return false;
    }

    /// <summary>Whether a resolved path equals a resolved folder or lies below it.</summary>
    /// <param name="path">The resolved path.</param>
    /// <param name="folder">The resolved folder.</param>
    /// <returns><see langword="true"/> when inside.</returns>
    internal static bool IsInside(string path, string folder)
    {
        if (string.Equals(path, folder, _Comparison))
        {
            return true;
        }

        string prefix = Path.EndsInDirectorySeparator(folder)
            ? folder
            : folder + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, _Comparison);
    }

    /// <summary>Checks one path against one folder list.</summary>
    /// <param name="path">The path.</param>
    /// <param name="origin">Who asks.</param>
    /// <param name="parameter">The parameter the refusal names.</param>
    /// <param name="listKey">The folder list setting.</param>
    /// <param name="error">The refusal.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    private bool _TryCheck(string path, CommandOrigin origin, string parameter, string listKey, [NotNullWhen(
        false)] out CommandError? error)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(parameter);
        error = null;
        if (!IsAgent(origin))
        {
            return true;
        }

        // Security: network check runs before folder lists and before Resolve, regardless of access.restrictAgentFiles
        // or whether settings have been bound (fail closed when unbound).
        if (!TryCheckNetworkAs(origin, path, NetworkPermission.FollowSwitch, out string? networkRefusal))
        {
            error = new CommandError(CommandErrorCode.NotAllowed, networkRefusal, parameter);
            return false;
        }

        SettingsManager? settings = Volatile.Read(ref _Settings);
        if (settings is null || settings.GetBoolSetting(BaseSettings.AccessRestrictAgentFiles) != true)
        {
            return true;
        }

        string clipped = ClipPath(path);
        string resolved;
        try
        {
            resolved = Resolve(path);
        }
        catch (Exception exception) when (exception is ArgumentException
            or IOException
            or UnauthorizedAccessException
            or NotSupportedException)
        {
            error = new CommandError(
                CommandErrorCode.NotAllowed,
                Invariant($"{clipped} is outside the folders of {listKey}."),
                parameter);
            return false;
        }

        bool networkAllowed = NetworkAllowed;
        IFileProbe probe = Probe;
        foreach (string folder in settings.GetStringArraySetting(listKey) ?? [])
        {
            if (!networkAllowed && NetworkPaths.IsNetworkPath(folder, probe, probe.IsWindows))
            {
                // Skip stored network folders while the switch is off so Resolve never contacts them.
                continue;
            }

            try
            {
                if (IsInside(resolved, Resolve(folder)))
                {
                    return true;
                }
            }
            catch (Exception exception) when (exception is ArgumentException
                or IOException
                or UnauthorizedAccessException
                or NotSupportedException)
            {
                // A folder of the list that cannot be resolved allows nothing; the other folders still count.
            }
        }

        error = new CommandError(CommandErrorCode.NotAllowed, Invariant($"{clipped} is outside the folders of {listKey}."), parameter);
        return false;
    }

    /// <summary>Whether <paramref name="driveRoot"/> may appear in <c>files.drives</c> for <paramref name="origin"/>
    /// under <c>access.restrictAgentFiles</c> and <c>access.agentReadFolders</c>.</summary>
    /// <param name="driveRoot">The Windows drive root (for example <c>C:\</c>).</param>
    /// <param name="kind">The drive's OS classification.</param>
    /// <param name="origin">The command origin.</param>
    /// <returns><see langword="true"/> when the drive is permitted for <paramref name="origin"/>.</returns>
    internal bool IsDriveReadable(string driveRoot, DriveType kind, CommandOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(driveRoot);
        if (!IsAgent(origin))
        {
            return true;
        }

        SettingsManager? settings = Volatile.Read(ref _Settings);
        if (settings is null || settings.GetBoolSetting(BaseSettings.AccessRestrictAgentFiles) != true)
        {
            return true;
        }

        string[] allowed = settings.GetStringArraySetting(ValueRules.AgentReadFolders) ?? [];
        if (allowed.Length == 0)
        {
            return false;
        }

        bool networkAllowed = NetworkAllowed;
        IFileProbe probe = Probe;
        foreach (string folder in allowed)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                continue;
            }

            bool folderIsNetwork = NetworkPaths.IsNetworkPath(folder, probe, probe.IsWindows);
            if (!networkAllowed && folderIsNetwork)
            {
                continue;
            }

            // Never contact a network drive or share during enumeration: compare the normalized prefix directly.
            if (kind == DriveType.Network || folderIsNetwork)
            {
                try
                {
                    if (IsInside(Path.GetFullPath(folder), driveRoot))
                    {
                        return true;
                    }
                }
                catch (Exception exception) when (exception is ArgumentException
                    or NotSupportedException
                    or PathTooLongException)
                {
                    // Skip malformed configured paths so one bad entry does not break drive enumeration.
                    continue;
                }

                continue;
            }

            try
            {
                if (IsInside(Resolve(folder), driveRoot))
                {
                    return true;
                }
            }
            catch (Exception exception) when (exception is ArgumentException
                or IOException
                or UnauthorizedAccessException
                or NotSupportedException)
            {
                // Skip unreadable or malformed configured paths; fail closed for this entry.
                continue;
            }
        }

        return false;
    }
}
