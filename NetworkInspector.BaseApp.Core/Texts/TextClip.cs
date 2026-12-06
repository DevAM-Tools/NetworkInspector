// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Texts;

/// <summary>Shortens untrusted or long display texts without splitting UTF-16 surrogate pairs. Stateless;
/// thread-safe.</summary>
/// <remarks>Every cut preserves valid UTF-16 so JSON and Blazor JS interop UTF-8 encoding never throws on a lone high
/// surrogate.</remarks>
public static class TextClip
{
    /// <summary>Returns <paramref name="text"/> when its length is at most <paramref name="maxChars"/>, else at most
    /// <paramref name="maxChars"/> UTF-16 code units (one fewer when the cut falls after a high surrogate) followed by
    /// <c>…</c>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="maxChars">The maximum prefix length, 1 or more.</param>
    /// <returns>The whole or shortened text, without a trailing lone high surrogate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxChars"/> is less than 1.</exception>
    public static string WithEllipsis(string text, int maxChars)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxChars, 1);
        if (text.Length <= maxChars)
        {
            return text;
        }

        // Invariant: never leave a lone high surrogate at the end of the prefix; UTF-8 JSON encoding rejects ill-formed
        // UTF-16.
        int keep = char.IsHighSurrogate(text[maxChars - 1])
            ? maxChars - 1
            : maxChars;
        return string.Concat(text.AsSpan(0, keep), "…");
    }

    /// <summary>Returns <paramref name="text"/> when its length is at most <paramref name="keep"/>, else its first
    /// <paramref name="keep"/>
    /// UTF-16 code units (one more when the cut falls inside a surrogate pair, so a bound check below
    /// <paramref name="keep"/> still
    /// triggers).</summary>
    /// <param name="text">The text.</param>
    /// <param name="keep">The prefix length, 1 or more.</param>
    /// <returns>The whole or shortened text, without a trailing lone high surrogate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="keep"/> is less than 1.</exception>
    public static string Prefix(string text, int keep)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(keep, 1);
        if (text.Length <= keep)
        {
            return text;
        }

        // Invariant: include the low surrogate of a split pair so length stays past the tooltip bound and UTF-8
        // encoding stays valid.
        if (char.IsHighSurrogate(text[keep - 1]))
        {
            keep = char.IsLowSurrogate(text[keep])
                ? keep + 1
                : keep - 1;
        }

        return text[..keep];
    }

    /// <summary>Returns <paramref name="text"/> when its length is at most <paramref name="maxChars"/>, else at most
    /// <paramref name="maxChars"/> UTF-16 code units (one fewer when the cut falls after a high surrogate) without an
    /// ellipsis.</summary>
    /// <param name="text">The text.</param>
    /// <param name="maxChars">The maximum length, 1 or more.</param>
    /// <returns>The whole or shortened text, without a trailing lone high surrogate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxChars"/> is less than 1.</exception>
    internal static string Within(string text, int maxChars)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxChars, 1);
        if (text.Length <= maxChars)
        {
            return text;
        }

        int keep = char.IsHighSurrogate(text[maxChars - 1])
            ? maxChars - 1
            : maxChars;
        return text[..keep];
    }
}
