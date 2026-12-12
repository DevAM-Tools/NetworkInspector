// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings;

/// <summary>Declaration and value rules for <see cref="SettingType.Path"/> and <see cref="SettingType.PathArray"/>
/// settings: filter syntax, full qualification, lexical normalization without disk access, and duplicate detection.
/// Stateless; thread-safe.</summary>
internal static class PathRules
{
    #region Declaration rules

    /// <summary>Validates <paramref name="kind"/> and <paramref name="filters"/> for a path declaration and returns an
    /// immutable filter array.</summary>
    /// <param name="settingName">The setting name for exception messages.</param>
    /// <param name="kind">The path kind.</param>
    /// <param name="filters">Optional file extension filters (<c>*.ext</c>).</param>
    /// <returns>An immutable array of validated filters (empty when none).</returns>
    /// <exception cref="ArgumentException">The kind is undefined, filters are declared on a folder, a filter does not
    /// match <c>*.&lt;alnum+&gt;</c>, or two filters duplicate ignoring case.</exception>
    internal static IReadOnlyList<string> ValidateDeclaration(string settingName, SettingPathKind kind,
        IReadOnlyList<string>? filters)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"Path setting '{settingName}': unknown path kind '{(int)kind}'."),
                nameof(kind));
        }

        if (filters is null || filters.Count == 0)
        {
            return [];
        }

        if (kind == SettingPathKind.Folder)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"Path setting '{settingName}': folder settings cannot declare file filters."),
                nameof(filters));
        }

        string[] copy = new string[filters.Count];
        HashSet<string> seen = new(filters.Count, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < filters.Count; i++)
        {
            string? filter = filters[i];
            if (!IsValidFilter(filter))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture,
                        $"Path setting '{settingName}': filter '{SettingValidation.Quote(filter ?? string.Empty)}' must match '*.<letters/digits>'."),
                    nameof(filters));
            }

            if (!seen.Add(filter))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture,
                        $"Path setting '{settingName}': duplicate filter '{SettingValidation.Quote(filter)}'."),
                    nameof(filters));
            }

            copy[i] = filter;
        }

        return Array.AsReadOnly(copy);
    }

    /// <summary>Whether a filter matches <c>*.</c> followed by one or more ASCII letters or digits.</summary>
    /// <param name="filter">The candidate filter.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    internal static bool IsValidFilter([NotNullWhen(true)] string? filter)
    {
        if (filter is null || filter.Length < 3 || filter[0] != '*' || filter[1] != '.')
        {
            return false;
        }

        for (int i = 2; i < filter.Length; i++)
        {
            if (!char.IsAsciiLetterOrDigit(filter[i]))
            {
                return false;
            }
        }

        return true;
    }

    #endregion

    #region Value validation

    /// <summary>Checks whether <paramref name="text"/> contains any Unicode control character.</summary>
    /// <param name="text">The text to inspect.</param>
    /// <returns><see langword="true"/> when a control character is present.</returns>
    internal static bool HasControlCharacter(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsControl(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Validates a single <see cref="SettingType.Path"/> value against control-character and qualification
    /// rules.</summary>
    /// <param name="setting">The setting.</param>
    /// <param name="path">The path text (empty is allowed as "not set").</param>
    /// <param name="windows">Whether Windows qualification rules apply.</param>
    /// <returns>The problem, or <see langword="null"/> when valid.</returns>
    internal static SettingProblem? ValidateSingle(IReadOnlySetting setting, string path, bool windows)
    {
        if (HasControlCharacter(path))
        {
            return new SettingProblem(SettingProblemKind.InvalidPath, setting.Name,
                string.Create(CultureInfo.InvariantCulture,
                    $"'{SettingValidation.Quote(path)}' contains a control character"));
        }

        if (path.Length == 0)
        {
            return null;
        }

        if (!setting.AllowsRelativePath && !IsFullyQualified(path, windows))
        {
            return new SettingProblem(SettingProblemKind.InvalidPath, setting.Name,
                string.Create(CultureInfo.InvariantCulture,
                    $"'{SettingValidation.Quote(path)}' must be a fully qualified path"));
        }

        return null;
    }

    /// <summary>Validates a <see cref="SettingType.PathArray"/> value: no control characters, every entry fully
    /// qualified, and no two entries naming the same path after lexical normalization.</summary>
    /// <param name="setting">The setting.</param>
    /// <param name="paths">The array entries.</param>
    /// <param name="windows">Whether Windows qualification and normalization rules apply.</param>
    /// <returns>The first problem found, or <see langword="null"/> when valid.</returns>
    internal static SettingProblem? ValidateArray(IReadOnlySetting setting, string[] paths, bool windows)
    {
        StringComparer comparer = windows
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;
        Dictionary<string, int> seen = new(paths.Length, comparer);
        for (int i = 0; i < paths.Length; i++)
        {
            string entry = paths[i];
            if (HasControlCharacter(entry))
            {
                return new SettingProblem(SettingProblemKind.InvalidPath, setting.Name,
                    string.Create(CultureInfo.InvariantCulture,
                        $"element {i + 1}: '{SettingValidation.Quote(entry)}' contains a control character"));
            }

            if (entry.Length == 0 || !IsFullyQualified(entry, windows))
            {
                return new SettingProblem(SettingProblemKind.InvalidPath, setting.Name,
                    string.Create(CultureInfo.InvariantCulture,
                        $"element {i + 1}: '{SettingValidation.Quote(entry)}' must be a fully qualified path"));
            }

            string normalized = NormalizeLexical(entry, windows);
            if (!seen.TryAdd(normalized, i + 1))
            {
                return new SettingProblem(SettingProblemKind.InvalidPath, setting.Name,
                    string.Create(CultureInfo.InvariantCulture,
                        $"element {i + 1}: '{SettingValidation.Quote(entry)}' names the same path as element {seen[normalized]}"));
            }
        }

        return null;
    }

    #endregion

    #region Qualification and lexical normalization

    /// <summary>Returns whether <paramref name="path"/> is fully qualified under Windows or Unix rules without touching
    /// the file system.</summary>
    /// <param name="path">The path text.</param>
    /// <param name="windows"><see langword="true"/> for Windows rules, <see langword="false"/> for Unix rules.</param>
    /// <returns><see langword="true"/> when fully qualified.</returns>
    internal static bool IsFullyQualified(string path, bool windows)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        if (!windows)
        {
            return path[0] == '/';
        }

        // Drive letter + colon + separator: C:\... or C:/...
        if (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && _IsWinSep(path[2]))
        {
            return true;
        }

        // UNC or device form starting with two separators.
        if (path.Length >= 2 && _IsWinSep(path[0]) && _IsWinSep(path[1]))
        {
            // Device prefixes \\?\ or \\.\
            if (path.Length >= 4 && (path[2] == '?' || path[2] == '.') && _IsWinSep(path[3]))
            {
                ReadOnlySpan<char> rest = path.AsSpan(4);
                if (rest.Length == 0)
                {
                    return false;
                }

                if (rest.StartsWith("UNC", StringComparison.OrdinalIgnoreCase))
                {
                    if (rest.Length == 3)
                    {
                        return false;
                    }

                    if (_IsWinSep(rest[3]))
                    {
                        return _HasServerAndShare(rest[4..]);
                    }
                }

                // Drive form \\?\C:\... or other non-empty device namespace (e.g. \\?\Volume{...}\...).
                int nextSep = _IndexOfWinSep(rest);
                return nextSep < 0
                    ? rest.Length > 0
                    : nextSep > 0;
            }

            // Plain UNC \\server\share (bare \\ and \\server are refused).
            return _HasServerAndShare(path.AsSpan(2));
        }

        return false;
    }

    /// <summary>Lexically normalizes a fully qualified path without touching the file system: canonical separators,
    /// <c>.</c> and <c>..</c> resolved and clamped at the root, and any trailing separator stripped outside the root
    /// itself.</summary>
    /// <param name="path">The fully qualified path.</param>
    /// <param name="windows"><see langword="true"/> for Windows rules, <see langword="false"/> for Unix rules.</param>
    /// <returns>The lexically normalized path.</returns>
    internal static string NormalizeLexical(string path, bool windows)
    {
        if (!windows)
        {
            return _NormalizeSegments("/", path.AsSpan(1), '/');
        }

        string slashFixed = path.Replace('/', '\\');
        (string root, int bodyStart) = _SplitWindowsRoot(slashFixed);
        return _NormalizeSegments(root, slashFixed.AsSpan(bodyStart), '\\');
    }

    /// <summary>Whether <paramref name="c"/> is a Windows path separator.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for backslash or slash.</returns>
    private static bool _IsWinSep(char c) => c is '\\' or '/';

    /// <summary>Index of the first Windows separator in <paramref name="span"/>, or -1.</summary>
    /// <param name="span">The span.</param>
    /// <returns>The index or -1.</returns>
    private static int _IndexOfWinSep(ReadOnlySpan<char> span) => span.IndexOfAny('\\', '/');

    /// <summary>Whether <paramref name="afterSlashes"/> holds a non-empty server segment, a separator, and a non-empty
    /// share segment.</summary>
    /// <param name="afterSlashes">The span immediately after <c>\\</c> or <c>\\?\UNC\</c>.</param>
    /// <returns><see langword="true"/> when both server and share are non-empty.</returns>
    private static bool _HasServerAndShare(ReadOnlySpan<char> afterSlashes)
    {
        int sep = _IndexOfWinSep(afterSlashes);
        if (sep <= 0 || sep + 1 >= afterSlashes.Length)
        {
            return false;
        }

        ReadOnlySpan<char> shareAndRest = afterSlashes[(sep + 1)..];
        int shareEnd = _IndexOfWinSep(shareAndRest);
        return shareEnd < 0
            ? shareAndRest.Length > 0
            : shareEnd > 0;
    }

    /// <summary>Splits a backslash-normalized Windows path into its immutable root prefix and the index where relative
    /// segments begin.</summary>
    /// <param name="path">The backslash-normalized path.</param>
    /// <returns>The root string and body start index.</returns>
    private static (string Root, int BodyStart) _SplitWindowsRoot(string path)
    {
        if (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\')
        {
            return (path[..3], 3);
        }

        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(@"\\.\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            int end = _SkipServerAndShare(path, 8);
            return (path[..end], end);
        }

        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            int sep = path.IndexOf('\\', 4);
            if (sep < 0)
            {
                return (path, path.Length);
            }

            return (path[..(sep + 1)], sep + 1);
        }

        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            int end = _SkipServerAndShare(path, 2);
            return (path[..end], end);
        }

        return (string.Empty, 0);
    }

    /// <summary>Returns the end index of <c>server\share</c> starting at <paramref name="start"/>.</summary>
    /// <param name="path">The backslash-normalized path.</param>
    /// <param name="start">Index after the leading slashes or <c>UNC\</c>.</param>
    /// <returns>The end index of the share segment (excluding any trailing separator).</returns>
    private static int _SkipServerAndShare(string path, int start)
    {
        int serverEnd = path.IndexOf('\\', start);
        if (serverEnd < 0)
        {
            return path.Length;
        }

        int shareEnd = path.IndexOf('\\', serverEnd + 1);
        return shareEnd < 0
            ? path.Length
            : shareEnd;
    }

    /// <summary>Resolves <c>.</c> and <c>..</c> segments clamping at <paramref name="root"/> and joins them with
    /// <paramref name="separator"/>.</summary>
    /// <param name="root">The immutable root prefix.</param>
    /// <param name="body">The remaining path after the root.</param>
    /// <param name="separator">The canonical separator.</param>
    /// <returns>The normalized path.</returns>
    private static string _NormalizeSegments(string root, ReadOnlySpan<char> body, char separator)
    {
        List<string> segments = [];
        int index = 0;
        while (index < body.Length)
        {
            while (index < body.Length && body[index] == separator)
            {
                index++;
            }

            if (index >= body.Length)
            {
                break;
            }

            int start = index;
            while (index < body.Length && body[index] != separator)
            {
                index++;
            }

            ReadOnlySpan<char> part = body[start..index];
            if (part.SequenceEqual("."))
            {
                continue;
            }

            if (part.SequenceEqual(".."))
            {
                if (segments.Count > 0)
                {
                    segments.RemoveAt(segments.Count - 1);
                }

                continue;
            }

            segments.Add(part.ToString());
        }

        if (segments.Count == 0)
        {
            return root;
        }

        bool rootEndsWithSep = root.Length > 0 && root[^1] == separator;
        StringBuilder result = new(root.Length + body.Length);
        _ = result.Append(root);
        for (int i = 0; i < segments.Count; i++)
        {
            if (i > 0 || (root.Length > 0 && !rootEndsWithSep))
            {
                _ = result.Append(separator);
            }

            _ = result.Append(segments[i]);
        }

        return result.ToString();
    }

    #endregion
}
