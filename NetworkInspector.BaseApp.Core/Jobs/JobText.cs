// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Jobs;

/// <summary>The bound of a job's status text and failure reason as windows and agents read them
/// (<c>jobs.textLength</c>): a longer
/// text keeps its first characters, never half of a surrogate pair. Stateless; thread-safe.</summary>
/// <remarks>Why at the readers: the jobs library keeps a job's text as the job reported it, so the job is neither
/// stopped nor slowed;
/// each reader cuts what it hands on.
/// Sync: <c>JobsPage.CutLength</c> of NetworkInspector.BaseApp (the same rule, repeated because this
/// assembly grants the web package no access to its internals; both must stay equal, or the page and the agent answers
/// of the same
/// job disagree).</remarks>
/// <seealso cref="BaseAppLimits.JobsTextLength"/>
internal static class JobText
{
    /// <summary>Cuts a text to <paramref name="limit"/> UTF-16 units, one less when the cut would split a surrogate
    /// pair.</summary>
    /// <param name="text">The text, or null for a job without one.</param>
    /// <param name="limit">The most units kept: the <see cref="Limit.Ceiling"/> of <c>jobs.textLength</c>
    /// (<see cref="long.MaxValue"/>
    /// when the limit is off), at least 1 (the definition's minimum is 100).</param>
    /// <param name="originalLength">The length of <paramref name="text"/> in UTF-16 units; 0 for null.</param>
    /// <param name="shortened">Whether the text was cut.</param>
    /// <returns>The text itself when it is null or within the limit (no copy), else its first units.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is below 1.</exception>
    /// <remarks>Cost: one substring of at most <paramref name="limit"/> units for a cut text; nothing for a text within
    /// the limit.</remarks>
    internal static string? Cut(string? text, long limit, out int originalLength, out bool shortened)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        originalLength = text?.Length ?? 0;
        if (text is null || text.Length <= limit)
        {
            shortened = false;
            return text;
        }

        // Invariant: limit < text.Length <= int.MaxValue here, so the narrowing cannot overflow. A cut right after a
        // high surrogate
        // would show half a character (a replacement glyph, or a broken UTF-8 answer); one unit less keeps the pair out
        // whole.
        int kept = (int)limit;
        if (char.IsHighSurrogate(text[kept - 1]))
        {
            kept--;
        }

        shortened = true;
        return text[..kept];
    }
}
