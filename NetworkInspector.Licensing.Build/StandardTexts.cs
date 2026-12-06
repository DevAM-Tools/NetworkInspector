// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>The standard license texts shipped with the tool (<c>texts/{SPDX id}.txt</c>), filled with a holder. Cached
/// for one collection.</summary>
/// <remarks>Sources and digests: docs/decisions/bundled-assets.md (Sync with StandardTextsTests).</remarks>
internal sealed class StandardTexts(string textsFolder)
{
    private readonly Dictionary<string, string[]> _Templates = new(StringComparer.Ordinal);

    /// <summary>The line of a template that the holder replaces.</summary>
    private const string _HolderLine = "{holder}";

    /// <summary>The standard text of a license, filled with the holder.</summary>
    /// <param name="license">The license; one SPDX id, for example <c>MIT</c>.</param>
    /// <param name="holder">The holder line or name.</param>
    /// <param name="text">The text when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the license is no single SPDX id or no text file exists for it.</returns>
    /// <remarks>
    /// Security: the license comes from a package. The id is checked against <c>[A-Za-z0-9.-]+</c> before any path is
    /// built, so
    /// no value from a package reaches the file system as a path (a value like <c>../MIT</c> or
    /// <c>MIT OR Apache-2.0</c> has
    /// no text). Rejected: a path check after joining (the check would have to normalize first; the id rule is
    /// simpler).
    /// </remarks>
    internal bool TryGet(string license, string holder, [NotNullWhen(true)] out string? text)
    {
        text = null;
        if (!_IsSingleId(license))
        {
            return false;
        }

        if (!_Templates.TryGetValue(license, out string[]? parts))
        {
            string path = Path.Join(textsFolder, string.Concat(license, ".txt"));
            if (!File.Exists(path))
            {
                return false;
            }

            string template = File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n", StringComparison.Ordinal);
            List<string> segments = [];
            int start = 0;
            int offset = 0;
            foreach (ReadOnlySpan<char> line in template.AsSpan().EnumerateLines())
            {
                if (line.SequenceEqual(_HolderLine))
                {
                    segments.Add(template[start..offset]);
                    start = offset + line.Length;
                }

                offset += line.Length + 1;
            }

            segments.Add(template[start..]);
            parts = [.. segments];
            _Templates.Add(license, parts);
        }

        text = string.Join(HolderLine(holder), parts);
        return true;
    }

    /// <summary>
    /// The holder line of a text: the holder itself when it starts with <c>Copyright</c>, <c>©</c>, or <c>(c)</c>
    /// (ordinal
    /// ignore-case), else <c>Copyright (c) {holder}</c>.
    /// </summary>
    /// <param name="holder">The holder.</param>
    /// <returns>The line.</returns>
    internal static string HolderLine(string holder) =>
        holder.StartsWith("Copyright", StringComparison.OrdinalIgnoreCase)
        || holder.StartsWith('©')
        || holder.StartsWith("(c)", StringComparison.OrdinalIgnoreCase)
            ? holder
            : string.Concat("Copyright (c) ", holder);

    /// <summary>Whether a license is one SPDX id: letters, digits, dots, and hyphens only.</summary>
    /// <param name="license">The license.</param>
    /// <returns><see langword="true"/> for a single id.</returns>
    private static bool _IsSingleId(string license)
    {
        if (license.Length == 0)
        {
            return false;
        }

        foreach (char character in license)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('.' or '-'))
            {
                return false;
            }
        }

        return true;
    }
}
