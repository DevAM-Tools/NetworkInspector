// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>
/// Result of bounding and sanitizing a job status text, failure reason, or description on the reader side under
/// <see cref="JobsLimits.TextLength"/>.
/// </summary>
/// <param name="Text">The sanitized text kept within the limit (the original reference unchanged when clean and not
/// shortened).</param>
/// <param name="KeptCount">Number of Unicode scalar values (<see cref="Rune"/>s) in <paramref name="Text"/>.</param>
/// <param name="OriginalCount">Number of Unicode scalar values in the normalized input before shortening.</param>
/// <param name="Shortened"><see langword="true"/> when the input exceeded the active limit.</param>
/// <param name="Mark">Culture-independent English shortening mark
/// (<c>shortened · &lt;kept&gt; of &lt;original&gt; characters kept · jobs.textLength</c>) when
/// <paramref name="Shortened"/> is <see langword="true"/>; otherwise <see langword="null"/>.</param>
public readonly record struct BoundedJobText(
    string Text,
    int KeptCount,
    int OriginalCount,
    bool Shortened,
    string? Mark);

/// <summary>
/// Reader-side bounding and sanitization helpers for job status texts, failure reasons, and descriptions governed by
/// <see cref="JobsLimits.TextLength"/>. Stateless and thread-safe.
/// </summary>
/// <remarks>
/// Why at the readers: <see cref="JobManager"/> keeps a job's status text as reported so running jobs are never
/// stopped or slowed; UI hosts and agent surfaces bound and sanitize texts on read using one shared implementation.
/// Security: untrusted job text may contain terminal escapes, line separators, or bidi overrides; both helpers replace
/// forbidden controls with single ASCII spaces while counting Unicode scalar values so UTF-16 surrogate pairs are
/// never split.
/// </remarks>
/// <seealso cref="JobsLimits.TextLength"/>
public static class JobText
{
    #region Public API

    /// <summary>
    /// Bounds and sanitizes a single-line job status text or failure reason to at most <paramref name="limit"/>
    /// Unicode scalar values (<see cref="Rune"/>s), replacing every <c>Cc</c> control character,
    /// <c>U+2028</c>/<c>U+2029</c>, bidirectional control (<c>U+202A</c>–<c>U+202E</c>, <c>U+2066</c>–<c>U+2069</c>),
    /// and unpaired UTF-16 surrogate with a single ASCII space (<c>' '</c>).
    /// </summary>
    /// <param name="text">The job status text or failure reason.</param>
    /// <param name="limit">The active <see cref="JobsLimits.TextLength"/> value (<see cref="LimitValue.Off"/> or a
    /// finite value of at least 1).</param>
    /// <returns>The bounded, sanitized text and counts; returns <paramref name="text"/> unchanged with zero copy when
    /// already clean and within <paramref name="limit"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is finite and less than 1.</exception>
    public static BoundedJobText BoundText(string text, LimitValue limit)
    {
        ArgumentNullException.ThrowIfNull(text);
        long ceiling = _ValidateLimit(limit);
        return _Bound(text, ceiling, allowNewlines: false);
    }

    /// <summary>
    /// Bounds and sanitizes a multi-line job description to at most <paramref name="limit"/> Unicode scalar values
    /// (<see cref="Rune"/>s): normalizes <c>\r\n</c> and lone <c>\r</c> to <c>\n</c> before counting and slicing (so a
    /// <c>\r\n</c> pair is never split across the ceiling) and replaces all other <c>Cc</c> control characters,
    /// <c>U+2028</c>/<c>U+2029</c>, bidirectional controls (<c>U+202A</c>–<c>U+202E</c>,
    /// <c>U+2066</c>–<c>U+2069</c>), and unpaired UTF-16 surrogates with a single ASCII space (<c>' '</c>).
    /// </summary>
    /// <param name="text">The job description.</param>
    /// <param name="limit">The active <see cref="JobsLimits.TextLength"/> value (<see cref="LimitValue.Off"/> or a
    /// finite value of at least 1).</param>
    /// <returns>The bounded, sanitized description and counts; returns <paramref name="text"/> unchanged with zero copy
    /// when already clean and within <paramref name="limit"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is finite and less than 1.</exception>
    public static BoundedJobText BoundDescription(string text, LimitValue limit)
    {
        ArgumentNullException.ThrowIfNull(text);
        long ceiling = _ValidateLimit(limit);
        return _Bound(text, ceiling, allowNewlines: true);
    }

    #endregion

    #region Implementation

    /// <summary>Converts <paramref name="limit"/> into an active ceiling, rejecting finite values below 1.</summary>
    private static long _ValidateLimit(LimitValue limit)
    {
        if (limit.IsOff)
        {
            return long.MaxValue;
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(limit.Value, 1, nameof(limit));
        return limit.Value;
    }

    /// <summary>Single-pass scan with fast zero-copy return for clean texts within
    /// <paramref name="ceiling"/>.</summary>
    private static BoundedJobText _Bound(string text, long ceiling, bool allowNewlines)
    {
        ReadOnlySpan<char> span = text.AsSpan();
        int index = 0;
        int totalScalars = 0;
        int keptScalars = 0;
        int keptUtf16End = 0;
        bool needsRewrite = false;

        // First scan counts Unicode scalar values, locates the exact UTF-16 cut offset at ceiling, and detects whether
        // any control/bidi replacement or CR normalization is required. Clean inputs within ceiling return zero-copy.
        while (index < span.Length)
        {
            char c = span[index];
            int step;
            bool unsafeChar;

            if (allowNewlines && c == '\r')
            {
                // Normalize CRLF as one scalar ('\n') and lone CR as '\n', preventing a split across the ceiling.
                step = (index + 1 < span.Length && span[index + 1] == '\n')
                    ? 2
                    : 1;
                if (totalScalars < ceiling)
                {
                    needsRewrite = true;
                }

                unsafeChar = false;
            }
            else if (c < 0x80)
            {
                step = 1;
                unsafeChar = _IsForbiddenAscii(c, allowNewlines);
            }
            else
            {
                OperationStatus status = Rune.DecodeFromUtf16(span[index..], out Rune rune, out int consumed);
                step = consumed > 0
                    ? consumed
                    : 1;
                unsafeChar = status != OperationStatus.Done || IsForbiddenNonAsciiRune(rune);
            }

            if (unsafeChar && totalScalars < ceiling)
            {
                needsRewrite = true;
            }

            totalScalars++;
            if (totalScalars <= ceiling)
            {
                keptScalars = totalScalars;
                keptUtf16End = index + step;
            }

            index += step;
        }

        bool shortened = totalScalars > ceiling;
        string resultText;
        if (!shortened && !needsRewrite)
        {
            resultText = text;
        }
        else if (!needsRewrite)
        {
            resultText = text[..keptUtf16End];
        }
        else
        {
            resultText = _SanitizePrefix(span[..keptUtf16End], allowNewlines);
        }

        string? mark = shortened
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"shortened · {keptScalars} of {totalScalars} characters kept · {JobsLimits.TextLength.Key}")
            : null;
        return new BoundedJobText(resultText, keptScalars, totalScalars, shortened, mark);
    }

    /// <summary>Builds the sanitized prefix for a span known to need character replacement or CR
    /// normalization.</summary>
    private static string _SanitizePrefix(ReadOnlySpan<char> prefix, bool allowNewlines)
    {
        StringBuilder builder = new(prefix.Length);
        int index = 0;
        while (index < prefix.Length)
        {
            char c = prefix[index];
            if (allowNewlines && c == '\r')
            {
                _ = builder.Append('\n');
                index += (index + 1 < prefix.Length && prefix[index + 1] == '\n')
                    ? 2
                    : 1;
                continue;
            }

            if (c < 0x80)
            {
                _ = builder.Append(_IsForbiddenAscii(c, allowNewlines) ? ' ' : c);
                index++;
                continue;
            }

            OperationStatus status = Rune.DecodeFromUtf16(prefix[index..], out Rune rune, out int consumed);
            int step = consumed > 0
                ? consumed
                : 1;
            if (status != OperationStatus.Done || IsForbiddenNonAsciiRune(rune))
            {
                _ = builder.Append(' ');
            }
            else
            {
                _ = builder.Append(prefix.Slice(index, step));
            }

            index += step;
        }

        return builder.ToString();
    }

    /// <summary>Whether an ASCII character is a forbidden control for the chosen mode.</summary>
    internal static bool IsForbiddenAscii(char c, bool allowNewlines) => _IsForbiddenAscii(c, allowNewlines);

    /// <summary>Whether an ASCII character is a forbidden control for the chosen mode.</summary>
    private static bool _IsForbiddenAscii(char c, bool allowNewlines)
    {
        if (allowNewlines && (c == '\n' || c == '\r'))
        {
            return false;
        }

        return c < 0x20 || c == 0x7F;
    }

    /// <summary>Whether a non-ASCII scalar value is a <c>Cc</c> control, line/paragraph separator, or bidi
    /// formatting control.</summary>
    internal static bool IsForbiddenNonAsciiRune(Rune rune)
    {
        int value = rune.Value;
        return Rune.IsControl(rune)
            || value is 0x2028 or 0x2029
            || (value >= 0x202A && value <= 0x202E)
            || (value >= 0x2066 && value <= 0x2069);
    }

    #endregion
}
