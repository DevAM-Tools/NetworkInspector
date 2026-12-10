// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>The standard license texts shipped with the tool (<c>texts/{SPDX id}.txt</c>), filled with a holder and
/// composed deterministically for compound <c>OR</c> / <c>AND</c> expressions. Cached for one collection.</summary>
/// <remarks>Sources and digests: docs/decisions/bundled-assets.md (Sync with StandardTextsTests).</remarks>
internal sealed class StandardTexts(string textsFolder)
{
    private readonly Dictionary<string, string[]> _Templates = new(StringComparer.Ordinal);

    /// <summary>Exact-case template file names present in <c>textsFolder</c>, so SPDX matching is case-sensitive
    /// identically on Windows, macOS, and Linux.</summary>
    private HashSet<string>? _AvailableFiles;

    /// <summary>The line of a template that the holder replaces.</summary>
    private const string _HolderLine = "{holder}";

    /// <summary>Separator between composed templates for compound SPDX expressions.</summary>
    private const string _CompoundSeparator = "\n\n---\n\n";

    /// <summary>The standard text of a license (single SPDX id or compound <c>OR</c>/<c>AND</c> expression of known
    /// bundled templates), filled with the holder.</summary>
    /// <param name="license">The license expression, for example <c>MIT</c> or <c>MIT OR Apache-2.0</c>.</param>
    /// <param name="holder">The holder line or name.</param>
    /// <param name="text">The text when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the expression contains any unknown id, unsupported operator, or invalid
    /// token.</returns>
    /// <remarks>
    /// Security: the license expression comes from a package. Every component identifier is checked against
    /// <c>[A-Za-z0-9.-]+</c> before any path is built, so no value from a package reaches the file system as a path
    /// (values such as <c>../MIT</c> or <c>MIT OR ../Apache-2.0</c> are refused).
    /// </remarks>
    internal bool TryGet(string license, string holder, [NotNullWhen(true)] out string? text)
    {
        text = null;
        if (!_TryParseExpressionIds(license, out List<string>? ids))
        {
            return false;
        }

        if (ids.Count == 1)
        {
            return _TryRenderSingle(ids[0], holder, out text);
        }

        List<string> rendered = new(ids.Count);
        foreach (string id in ids)
        {
            if (!_TryRenderSingle(id, holder, out string? part))
            {
                return false;
            }

            rendered.Add(part);
        }

        text = string.Join(_CompoundSeparator, rendered);
        return true;
    }

    /// <summary>
    /// The holder line of a text: the holder itself when it starts with <c>Copyright</c>, <c>©</c>, or <c>(c)</c>
    /// (ordinal ignore-case), else <c>Copyright (c) {holder}</c>.
    /// </summary>
    /// <param name="holder">The holder.</param>
    /// <returns>The line.</returns>
    internal static string HolderLine(string holder) =>
        holder.StartsWith("Copyright", StringComparison.OrdinalIgnoreCase)
        || holder.StartsWith('©')
        || holder.StartsWith("(c)", StringComparison.OrdinalIgnoreCase)
            ? holder
            : string.Concat("Copyright (c) ", holder);

    /// <summary>Loads (with per-run cache) and renders one single SPDX template id.</summary>
    /// <param name="id">A validated single SPDX identifier.</param>
    /// <param name="holder">The holder line or name.</param>
    /// <param name="text">The rendered text on success.</param>
    /// <returns><see langword="true"/> when a bundled template file exists for <paramref name="id"/>.</returns>
    private bool _TryRenderSingle(string id, string holder, [NotNullWhen(true)] out string? text)
    {
        text = null;
        if (!_Templates.TryGetValue(id, out string[]? parts))
        {
            string fileName = string.Concat(id, ".txt");
            if (!_HasExactTemplateFile(fileName))
            {
                return false;
            }

            string path = Path.Join(textsFolder, fileName);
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
            _Templates.Add(id, parts);
        }

        text = string.Join(HolderLine(holder), parts);
        return true;
    }

    /// <summary>Checks exact ordinal file-name membership in <c>textsFolder</c> so case-insensitive file systems never
    /// accept lowercase SPDX identifiers like <c>mit</c>.</summary>
    /// <param name="fileName">The exact <c>{id}.txt</c> file name.</param>
    /// <returns><see langword="true"/> when a file with that exact casing exists in <c>textsFolder</c>.</returns>
    private bool _HasExactTemplateFile(string fileName)
    {
        if (_AvailableFiles is null)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            if (Directory.Exists(textsFolder))
            {
                foreach (string entry in Directory.EnumerateFiles(textsFolder, "*.txt", SearchOption.TopDirectoryOnly))
                {
                    _ = names.Add(Path.GetFileName(entry));
                }
            }

            _AvailableFiles = names;
        }

        return _AvailableFiles.Contains(fileName);
    }

    /// <summary>Parses a single SPDX id or a parenthesized <c>OR</c>/<c>AND</c> compound expression into unique valid
    /// SPDX identifiers in deterministic appearance order.</summary>
    /// <param name="expression">The SPDX license expression.</param>
    /// <param name="ids">The unique identifiers when valid.</param>
    /// <returns><see langword="true"/> when the expression contains only valid identifiers, balanced parentheses, and
    /// <c>OR</c>/<c>AND</c> operators.</returns>
    private static bool _TryParseExpressionIds(string expression, [NotNullWhen(true)] out List<string>? ids)
    {
        ids = null;
        if (string.IsNullOrWhiteSpace(expression))
        {
            return false;
        }

        List<string> tokens = _Tokenize(expression);
        if (tokens.Count == 0)
        {
            return false;
        }

        List<string> result = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        int depth = 0;
        bool expectOperand = true;

        foreach (string token in tokens)
        {
            if (token == "(")
            {
                if (!expectOperand)
                {
                    return false;
                }

                depth++;
                continue;
            }

            if (token == ")")
            {
                if (expectOperand || depth == 0)
                {
                    return false;
                }

                depth--;
                continue;
            }

            if (expectOperand)
            {
                if (token is "OR" or "AND" or "WITH" || !_IsSingleId(token))
                {
                    return false;
                }

                if (seen.Add(token))
                {
                    result.Add(token);
                }

                expectOperand = false;
            }
            else
            {
                if (token is not ("OR" or "AND"))
                {
                    return false;
                }

                expectOperand = true;
            }
        }

        if (depth != 0 || expectOperand || result.Count == 0)
        {
            return false;
        }

        ids = result;
        return true;
    }

    /// <summary>Splits an SPDX expression into parentheses and whitespace-delimited tokens.</summary>
    /// <param name="expression">The raw expression.</param>
    /// <returns>The token list.</returns>
    private static List<string> _Tokenize(string expression)
    {
        List<string> tokens = [];
        int index = 0;
        while (index < expression.Length)
        {
            char current = expression[index];
            if (char.IsWhiteSpace(current))
            {
                index++;
                continue;
            }

            if (current is '(' or ')')
            {
                tokens.Add(current.ToString());
                index++;
                continue;
            }

            int start = index;
            while (index < expression.Length
                && !char.IsWhiteSpace(expression[index])
                && expression[index] is not ('(' or ')'))
            {
                index++;
            }

            tokens.Add(expression[start..index]);
        }

        return tokens;
    }

    /// <summary>Whether a token is one safe SPDX id: ASCII letters, digits, dots, and hyphens only.</summary>
    /// <param name="license">The token.</param>
    /// <returns><see langword="true"/> for a single safe id.</returns>
    private static bool _IsSingleId(string license)
    {
        if (license.Length == 0 || license[0] == '.' || license[^1] == '.')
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
