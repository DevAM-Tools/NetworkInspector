// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages;

/// <summary>Turns a license text into readable paragraphs: blank lines separate paragraphs; inside one, a hard line
/// break is
/// joined with one space unless the next line is a list item or indented (those keep their own line). Line ends of any
/// kind
/// (CR LF, CR, LF) are accepted. Pure and thread-safe.</summary>
/// <remarks>Why: plain-text license files are hard-wrapped at a fixed column, which a page of another width shows as
/// ragged short
/// lines; joining the plain lines lets the text flow to the width. Lists and indented blocks (the BSD clause list, the
/// Apache
/// appendix) keep their lines, because joining them would destroy their layout.
/// Sync: <c>Styles/pages.css</c> § Licenses
/// (<c>.ni-license-text p</c> keeps the remaining line breaks and the indents with
/// <c>white-space: pre-wrap</c>).</remarks>
internal static class LicenseTextLayout
{
    #region Paragraphs

    /// <summary>The paragraphs of a text, in order; empty for an empty or whitespace-only text.</summary>
    /// <param name="text">The license text; not null.</param>
    /// <returns>The paragraphs; a paragraph holds "\n" only where a list item or an indented line starts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <remarks>Cost: one pass over the text; allocates the builder and the result strings only (the lines are span
    /// slices). Each
    /// kept line has its trailing whitespace removed.</remarks>
    public static IReadOnlyList<string> Paragraphs(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<string> paragraphs = [];
        StringBuilder paragraph = new(Math.Min(text.Length, 4096));
        bool pending = false;
        ReadOnlySpan<char> rest = text;

        // Walk the lines. Perf: each line is a slice of the text; CR LF, a lone CR, and LF all end a line, which is the
        // normalization to LF without a normalized copy of the text.
        while (true)
        {
            int end = rest.IndexOfAny('\r', '\n');
            ReadOnlySpan<char> line = end < 0
                ? rest
                : rest[..end];

            // A blank line ends the paragraph, if it holds anything; several blank lines in a row end it once.
            if (line.IsWhiteSpace())
            {
                if (pending)
                {
                    paragraphs.Add(paragraph.ToString());
                    _ = paragraph.Clear();
                    pending = false;
                }
            }
            else
            {
                // A list item or an indented line keeps its own line; a plain line continues the sentence of the line
                // above.
                ReadOnlySpan<char> kept = line.TrimEnd();
                if (pending)
                {
                    char joint = char.IsWhiteSpace(kept[0]) || _IsListItem(kept)
                        ? '\n'
                        : ' ';
                    _ = paragraph.Append(joint);
                }

                _ = paragraph.Append(kept);
                pending = true;
            }

            if (end < 0)
            {
                break;
            }

            // Step over the line end: CR LF counts as one.
            int step = rest[end] == '\r' && end + 1 < rest.Length && rest[end + 1] == '\n'
                ? 2
                : 1;
            rest = rest[(end + step)..];
        }

        if (pending)
        {
            paragraphs.Add(paragraph.ToString());
        }

        return paragraphs;
    }

    #endregion

    #region List markers

    /// <summary>Whether a line starts with a list marker followed by a space: <c>-</c>, <c>*</c>, or <c>•</c>; one to
    /// three ASCII
    /// digits or one ASCII letter followed by <c>.</c> or <c>)</c>; or <c>(</c>, one to three ASCII letters or digits,
    /// and
    /// <c>)</c>.</summary>
    /// <param name="line">The line without its line end; it does not start with whitespace (the caller checks that
    /// first).</param>
    /// <returns><see langword="true"/> for a list item.</returns>
    /// <remarks>Why one letter only before <c>.</c>: a word such as <c>Copyright.</c> at the start of a hard-wrapped
    /// line is not a
    /// list item, while <c>a.</c> and <c>b)</c> are the clause markers license texts use.</remarks>
    private static bool _IsListItem(ReadOnlySpan<char> line)
    {
        // A bullet: one marker character and a space.
        if (line.Length >= 2 && (line[0] is '-' or '*' or '•') && line[1] == ' ')
        {
            return true;
        }

        // A parenthesized marker: "(a) ", "(12) ", "(iv) ".
        if (line.Length >= 4 && line[0] == '(')
        {
            int inner = 1;
            while (inner < line.Length && inner <= 3 && char.IsAsciiLetterOrDigit(line[inner]))
            {
                inner++;
            }

            return inner > 1 && inner + 1 < line.Length && line[inner] == ')' && line[inner + 1] == ' ';
        }

        // A numbered or lettered marker: "1. ", "12) ", "a. ", "b) ".
        int marker = 0;
        while (marker < line.Length && marker < 3 && char.IsAsciiDigit(line[marker]))
        {
            marker++;
        }

        if (marker == 0 && line.Length > 0 && char.IsAsciiLetter(line[0]))
        {
            marker = 1;
        }

        return marker > 0 && marker + 1 < line.Length && (line[marker] is '.' or ')') && line[marker + 1] == ' ';
    }

    #endregion
}
