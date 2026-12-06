// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values;

/// <summary>
/// Shortens untrusted input that a failure message quotes. Stateless and thread-safe.
/// </summary>
/// <remarks>
/// Security: parse input comes from users, files, and remote clients and ends up in logs and terminals. Threat: forged
/// log
/// lines and terminal control sequences, and messages that grow with the input. Mitigation: at most 32 characters, each
/// control character replaced by U+FFFD, an ellipsis when cut. Rejected: quoting as given. Residual risk: none beyond a
/// shortened quote. Sync: NetworkInspector.Limits/Utility/TableUnit.cs _Quote (same rule).
/// </remarks>
internal static class InputQuote
{
    #region Quoting

    /// <summary>The most characters of the input a message quotes.</summary>
    private const int _MaxLength = 32;

    /// <summary>Returns the quotable form of <paramref name="text"/>.</summary>
    /// <param name="text">The refused input; any length, any characters.</param>
    /// <returns>At most 32 characters without control characters, followed by an ellipsis when cut.</returns>
    /// <remarks>Cost: one string of at most 33 characters; the work is bounded by the quote, not by the
    /// input.</remarks>
    internal static string Of(ReadOnlySpan<char> text)
    {
        // Copy at most the quoted prefix into a stack buffer and replace every control character on the way, so a line
        // feed or an escape sequence of the input never reaches the message.
        int length = Math.Min(text.Length, _MaxLength);
        Span<char> buffer = stackalloc char[_MaxLength + 1];
        for (int index = 0; index < length; index++)
        {
            buffer[index] = char.IsControl(text[index])
                ? '\uFFFD'
                : text[index];
        }

        // A cut input says so, so the reader never takes the prefix for the whole input.
        if (text.Length > _MaxLength)
        {
            buffer[length++] = '…';
        }

        return new string(buffer[..length]);
    }

    #endregion
}
