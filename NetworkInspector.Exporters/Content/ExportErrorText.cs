// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Content;

/// <summary>
/// Sanitizes untrusted strings before quoting them in export error messages: caps length at 32 Unicode scalar values
/// (appending <c>…</c>) and replaces control characters, line/paragraph separators, and Unicode bidirectional control
/// characters with <c>U+FFFD</c>.
/// </summary>
internal static class ExportErrorText
{
    /// <summary>Maximum number of Unicode scalar values echoed from an untrusted input string.</summary>
    internal const int MaxEchoScalars = 32;

    /// <summary>
    /// Returns a sanitized, bounded snippet of <paramref name="input"/> safe to embed in single-line export error
    /// messages.
    /// </summary>
    /// <param name="input">Untrusted text (for example a field name or capture header token).</param>
    /// <returns>At most 32 sanitized Unicode scalar values, suffixed with <c>…</c> when truncated.</returns>
    internal static string SanitizeQuote(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        ReadOnlySpan<char> span = input.AsSpan();
        StringBuilder sb = new(Math.Min(span.Length, MaxEchoScalars) + 1);
        int scalars = 0;
        int index = 0;

        while (index < span.Length)
        {
            if (scalars == MaxEchoScalars)
            {
                sb.Append('…');
                break;
            }

            OperationStatus status = Rune.DecodeFromUtf16(span[index..], out Rune rune, out int consumed);
            if (status != OperationStatus.Done || _IsForbiddenControl(rune))
            {
                sb.Append('\uFFFD');
                index += Math.Max(1, consumed);
            }
            else
            {
                sb.Append(span.Slice(index, consumed));
                index += consumed;
            }

            scalars++;
        }

        return sb.ToString();
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="rune"/> is a control character, line/paragraph separator, or
    /// Unicode bidirectional control character.
    /// </summary>
    /// <param name="rune">Decoded Unicode scalar value.</param>
    /// <returns><see langword="true"/> when the scalar must be replaced or escaped.</returns>
    internal static bool _IsForbiddenControl(Rune rune)
    {
        int value = rune.Value;
        return Rune.IsControl(rune)
            || value == 0x2028
            || value == 0x2029
            || value == 0x061C
            || value == 0x200E
            || value == 0x200F
            || (value >= 0x202A && value <= 0x202E)
            || (value >= 0x2066 && value <= 0x2069);
    }
}
