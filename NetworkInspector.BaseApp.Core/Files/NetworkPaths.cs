// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Files;

/// <summary>Whether a caller allows network paths to follow the application switch <c>access.networkPaths</c> or denies
/// them outright regardless of the switch.</summary>
public enum NetworkPermission : byte
{
    /// <summary>Follow the applied value of <c>access.networkPaths</c>.</summary>
    FollowSwitch,

    /// <summary>Refuse network paths even when <c>access.networkPaths</c> is on.</summary>
    Deny,
}

/// <summary>
/// Windows-only network-path classifier: detects UNC shares, extended/device UNC forms, unknown device namespaces
/// (fail closed), mapped network drives, and local symbolic links or junctions that lead to any of them (walking
/// hop-by-hop up to 63 links without contacting the target). Outside Windows, every path is treated as local without
/// calling the probe. Stateless; thread-safe.
/// </summary>
internal static class NetworkPaths
{
    /// <summary>Maximum number of link hops allowed before failing closed (matches Windows symlink limit).</summary>
    internal const int MaxLinkHops = 63;

    /// <summary>Returns whether <paramref name="path"/> is a network path on this operating system.</summary>
    /// <param name="path">The path text to classify.</param>
    /// <param name="probe">The file-system probe seam.</param>
    /// <returns><see langword="true"/> on Windows when the path names or links to a network location or cannot be
    /// proven local; always <see langword="false"/> outside Windows.</returns>
    internal static bool IsNetworkPath(string path, IFileProbe probe) =>
        IsNetworkPath(path, probe, OperatingSystem.IsWindows());

    /// <summary>Returns whether <paramref name="path"/> is a network path under Windows or non-Windows rules.</summary>
    /// <param name="path">The path text to classify.</param>
    /// <param name="probe">The file-system probe seam.</param>
    /// <param name="windows">Whether Windows classification rules apply.</param>
    /// <returns><see langword="true"/> when classified as network (or fail-closed); <see langword="false"/> when proven
    /// local or outside Windows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="probe"/> is null.</exception>
    internal static bool IsNetworkPath(string path, IFileProbe probe, bool windows)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(probe);
        if (!windows || string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string current;
        if (_TryStripPrefixForDirectCheck(path, out bool directNetwork, out string? unwrapped))
        {
            if (directNetwork)
            {
                return true;
            }

            current = unwrapped!;
        }
        else
        {
            current = path;
        }

        if (!_TryNormalizeFull(current, out string? full))
        {
            return true;
        }

        current = full;
        int hops = 0;
        while (true)
        {
            if (!_TryNormalizeToDrivePath(current, out string? drivePath))
            {
                return true;
            }

            string driveRoot = drivePath[..3];
            if (probe.DriveTypeOf(driveRoot) == DriveType.Network)
            {
                return true;
            }

            List<string> segments = _SplitSegments(drivePath.AsSpan(3));
            string prefix = driveRoot;
            bool followed = false;
            for (int i = 0; i < segments.Count; i++)
            {
                prefix = prefix.EndsWith('\\')
                    ? prefix + segments[i]
                    : prefix + "\\" + segments[i];
                PathFact fact = probe.Read(prefix);
                switch (fact.Kind)
                {
                    case PathFactKind.Missing:
                        return false;
                    case PathFactKind.Plain:
                        continue;
                    case PathFactKind.Link:
                        hops++;
                        if (hops > MaxLinkHops)
                        {
                            return true;
                        }

                        string parent = Path.GetDirectoryName(prefix) ?? driveRoot;
                        if (!_TryResolveLinkTarget(fact.LinkTarget, parent, driveRoot, out string? target))
                        {
                            return true;
                        }

                        string combined = _AppendSegments(target, segments, i + 1);
                        if (!_TryNormalizeFull(combined, out string? normalizedNext))
                        {
                            return true;
                        }

                        current = normalizedNext;
                        followed = true;
                        break;
                    default:
                        return true;
                }

                if (followed)
                {
                    break;
                }
            }

            if (!followed)
            {
                return false;
            }
        }
    }

    /// <summary>Inspects raw Windows UNC/device prefixes before calling <see cref="Path.GetFullPath(string)"/> so
    /// device paths like <c>\\?\Volume{...}</c> or <c>\\?\GLOBALROOT\...</c> fail closed immediately without ever
    /// touching the probe.</summary>
    /// <param name="raw">The raw input text.</param>
    /// <param name="network">Set to <see langword="true"/> when the raw text is immediately network or
    /// fail-closed.</param>
    /// <param name="unwrapped">When <paramref name="network"/> is <see langword="false"/>, the unwrapped drive path
    /// (for example <c>C:\...</c> from <c>\\?\C:\...</c>).</param>
    /// <returns><see langword="true"/> when a leading prefix was recognized.</returns>
    private static bool _TryStripPrefixForDirectCheck(string raw, out bool network, out string? unwrapped)
    {
        network = false;
        unwrapped = null;
        string s = raw.Replace('/', '\\');
        if (s.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith(@"\\.\UNC\", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith(@"\??\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            network = true;
            return true;
        }

        if (s.StartsWith(@"\\?\", StringComparison.Ordinal)
            || s.StartsWith(@"\\.\", StringComparison.Ordinal)
            || s.StartsWith(@"\??\", StringComparison.Ordinal))
        {
            string rest = s[4..];
            if (rest.Length >= 2 && char.IsAsciiLetter(rest[0]) && rest[1] == ':'
                && (rest.Length == 2 || rest[2] == '\\'))
            {
                unwrapped = rest.Length == 2
                    ? rest + "\\"
                    : rest;
                return true;
            }

            // Fail closed on Volume{...}, GLOBALROOT, pipes, or any non-drive device namespace.
            network = true;
            return true;
        }

        if (s.StartsWith(@"\\", StringComparison.Ordinal))
        {
            network = true;
            return true;
        }

        return false;
    }

    /// <summary>Normalizes a non-UNC path to a canonical drive path <c>X:\...</c>; returns <see langword="false"/>
    /// for UNC, unknown device forms, or non-drive paths (fail closed).</summary>
    /// <param name="path">The normalized path.</param>
    /// <param name="drivePath">The resulting <c>X:\...</c> path.</param>
    /// <returns><see langword="true"/> when <paramref name="drivePath"/> is a plain drive path.</returns>
    private static bool _TryNormalizeToDrivePath(string path, [NotNullWhen(true)] out string? drivePath)
    {
        drivePath = null;
        string s = path.Replace('/', '\\');
        if (_TryStripPrefixForDirectCheck(s, out bool network, out string? unwrapped))
        {
            if (network)
            {
                return false;
            }

            s = unwrapped!;
        }

        if (s.Length >= 3 && char.IsAsciiLetter(s[0]) && s[1] == ':' && s[2] == '\\')
        {
            drivePath = s;
            return true;
        }

        return false;
    }

    /// <summary>Resolves one raw link target text without contacting the target. Fails closed on empty, UNC, device,
    /// volume, GLOBALROOT, or drive-relative targets.</summary>
    /// <param name="rawTarget">The raw <c>LinkTarget</c> string.</param>
    /// <param name="linkParent">The parent folder of the link.</param>
    /// <param name="linkDriveRoot">The drive root of the link (for example <c>C:\</c>).</param>
    /// <param name="resolved">The resolved local drive path when returning <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the target resolved to a local candidate path.</returns>
    private static bool _TryResolveLinkTarget(string? rawTarget, string linkParent, string linkDriveRoot,
        [NotNullWhen(true)] out string? resolved)
    {
        resolved = null;
        if (string.IsNullOrWhiteSpace(rawTarget))
        {
            return false;
        }

        string target = rawTarget.Replace('/', '\\');
        if (_TryStripPrefixForDirectCheck(target, out bool network, out string? unwrapped))
        {
            if (network)
            {
                return false;
            }

            resolved = unwrapped!;
            return true;
        }

        // NT object manager paths such as \Device\Mup\... fail closed.
        if (target.StartsWith(@"\Device\", StringComparison.OrdinalIgnoreCase)
            || target.StartsWith(@"\GLOBALROOT\", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Drive-letter target: X:\... is absolute; X:sub (drive-relative) fails closed.
        if (target.Length >= 2 && char.IsAsciiLetter(target[0]) && target[1] == ':')
        {
            if (target.Length >= 3 && target[2] == '\\')
            {
                resolved = target;
                return true;
            }

            return false;
        }

        // Rooted target (\foo or /foo): resolves on the link's own drive.
        if (target[0] == '\\')
        {
            resolved = linkDriveRoot + target[1..];
            return true;
        }

        // Relative target: resolves against the link's parent folder.
        try
        {
            resolved = Path.GetFullPath(target, linkParent);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>Calls <see cref="Path.GetFullPath(string)"/>, returning <see langword="false"/> on malformed
    /// paths.</summary>
    private static bool _TryNormalizeFull(string path, [NotNullWhen(true)] out string? full)
    {
        try
        {
            full = Path.GetFullPath(path);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            full = null;
            return false;
        }
    }

    /// <summary>Splits a drive-relative span into non-empty path segments.</summary>
    private static List<string> _SplitSegments(ReadOnlySpan<char> body)
    {
        List<string> segments = [];
        int index = 0;
        while (index < body.Length)
        {
            while (index < body.Length && body[index] == '\\')
            {
                index++;
            }

            if (index >= body.Length)
            {
                break;
            }

            int start = index;
            while (index < body.Length && body[index] != '\\')
            {
                index++;
            }

            segments.Add(body[start..index].ToString());
        }

        return segments;
    }

    /// <summary>Appends remaining segments starting at <paramref name="startIndex"/> onto
    /// <paramref name="target"/>.</summary>
    private static string _AppendSegments(string target, List<string> segments, int startIndex)
    {
        if (startIndex >= segments.Count)
        {
            return target;
        }

        StringBuilder sb = new(target);
        for (int i = startIndex; i < segments.Count; i++)
        {
            if (sb.Length > 0 && sb[^1] != '\\')
            {
                _ = sb.Append('\\');
            }

            _ = sb.Append(segments[i]);
        }

        return sb.ToString();
    }
}
