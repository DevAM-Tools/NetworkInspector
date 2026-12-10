// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values;

/// <summary>
/// Shortens untrusted input that a failure message quotes. Stateless and thread-safe.
/// </summary>
/// <remarks>
/// Security: parse input comes from users, files, and remote clients and ends up in logs and terminals. Threat: forged
/// log lines, terminal control sequences, bidirectional text spoofing, and messages that grow with the input.
/// Mitigation: at most 32 Unicode scalar values (never splitting surrogate pairs), each control character, line or
/// paragraph separator (<c>U+2028</c>/<c>U+2029</c>), bidirectional formatting control (<c>U+202A</c>–<c>U+202E</c>,
/// <c>U+2066</c>–<c>U+2069</c>), or unpaired surrogate replaced by <c>U+FFFD</c>, and an ellipsis when cut. Rejected:
/// quoting as given. Residual risk: none beyond a shortened quote. Sync: NetworkInspector.Limits/Utility/TableUnit.cs
/// _Quote (same rule).
/// </remarks>
internal static class InputQuote
{
    #region Quoting

    /// <summary>The most Unicode scalar values of the input a message quotes.</summary>
    private const int _MaxLength = 32;

    /// <summary>Returns the quotable form of <paramref name="text"/>.</summary>
    /// <param name="text">The refused input; any length, any characters.</param>
    /// <returns>
    /// At most 32 Unicode scalar values without control, line/paragraph separator, or bidi characters, followed by an
    /// ellipsis when cut.
    /// </returns>
    /// <remarks>Cost: one string of at most 65 UTF-16 code units; the work is bounded by the quote, not by the
    /// input.</remarks>
    internal static string Of(ReadOnlySpan<char> text)
    {
        // Walk Unicode scalar values so surrogate pairs stay intact and unpaired surrogates turn into U+FFFD; replace
        // controls, line/paragraph separators, and bidi controls so untrusted text cannot forge lines or reorder text.
        Span<char> buffer = stackalloc char[(_MaxLength * 2) + 1];
        int written = 0;
        int count = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (count == _MaxLength)
            {
                buffer[written++] = '…';
                break;
            }

            Rune output = _IsUnsafeRune(rune)
                ? Rune.ReplacementChar
                : rune;
            written += output.EncodeToUtf16(buffer[written..]);
            count++;
        }

        return new string(buffer[..written]);
    }

    /// <summary>Tells whether <paramref name="rune"/> must be replaced by <c>U+FFFD</c> when quoted.</summary>
    /// <param name="rune">The scalar value to check.</param>
    /// <returns><see langword="true"/> for controls, <c>U+2028</c>/<c>U+2029</c>, and bidi formatting
    /// controls.</returns>
    private static bool _IsUnsafeRune(Rune rune)
    {
        int value = rune.Value;
        return Rune.IsControl(rune)
            || value is 0x2028 or 0x2029
            || (value >= 0x202A && value <= 0x202E)
            || (value >= 0x2066 && value <= 0x2069);
    }

    #endregion
}
