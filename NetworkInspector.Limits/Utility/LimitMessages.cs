// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Limits.Utility;

/// <summary>The sentence every hit of a limit reports. Stateless and thread-safe.</summary>
/// <seealso cref="LimitDefinition"/>
public static class LimitMessages
{
    /// <summary>Builds the one sentence every hit of a limit reports: what happened, the limit in effect, the key, and
    /// how to change it.</summary>
    /// <param name="definition">The limit that was hit.</param>
    /// <param name="eventText">
    /// What happened, with the measured value in the unit form of the limit (<see cref="LimitDefinition.Format"/>), for
    /// example <c>Entry is 300 MiB</c>; leading white space as well as trailing white space and final periods are
    /// dropped, and the sentence period is added. Must contain no control characters or line/paragraph separators.
    /// </param>
    /// <param name="effective">The limit that was in effect.</param>
    /// <param name="changeHint">The application's own sentence that says how the user changes the limit; ends with a
    /// period and contains no control characters or line/paragraph separators.</param>
    /// <returns><c>{event}. Limit: {effective} (setting {key}). {changeHint}</c></returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="definition"/>, <paramref name="eventText"/> or <paramref name="changeHint"/> is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The event text has no words or contains a control character, or the hint is white space, contains a control
    /// character, or does not end in a period.
    /// </exception>
    /// <remarks>
    /// The hint is required on purpose: how a limit is changed (a command, a settings page, a file) is the
    /// application's
    /// knowledge, and a library default would tell the user of another application the wrong way. Rejected: a hint set
    /// once in
    /// a static (global state that a second component in the process overwrites) and an optional parameter (the first
    /// caller
    /// would ship a sentence without a way to change the limit).
    /// </remarks>
    public static string HitMessage(this LimitDefinition definition, string eventText, LimitValue effective,
        string changeHint)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(eventText);
        ArgumentNullException.ThrowIfNull(changeHint);

        // Reject control characters and Unicode line/paragraph separators so hit logs stay single-sentence lines.
        if (_HasControlCharacter(eventText))
        {
            throw new ArgumentException("The event text contains a control character.", nameof(eventText));
        }

        if (_HasControlCharacter(changeHint))
        {
            throw new ArgumentException("The change hint contains a control character.", nameof(changeHint));
        }

        // The hint is the application's text; the library only checks that the sentence ends cleanly, so a hit never
        // ends mid-phrase.
        if (string.IsNullOrWhiteSpace(changeHint) || !changeHint.EndsWith('.'))
        {
            throw new ArgumentException("The change hint ends in a period.", nameof(changeHint));
        }

        // Leading white space and every trailing period and white space go, in any order, so the sentence neither
        // starts indented nor ends with "..", an ellipsis, or ". ."; a text of periods only has no words.
        int start = 0;
        while (start < eventText.Length && char.IsWhiteSpace(eventText[start]))
        {
            start++;
        }

        int end = eventText.Length;
        while (end > start && (char.IsWhiteSpace(eventText[end - 1]) || eventText[end - 1] == '.'))
        {
            end--;
        }

        string trimmed = eventText[start..end];
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("The event text has no words.", nameof(eventText));
        }

        string limit = definition.Format(effective);
        return string.Create(CultureInfo.InvariantCulture, $"{trimmed}. Limit: {limit} (setting {definition.Key}). {changeHint}");
    }

    /// <summary>Tells whether <paramref name="text"/> contains a control character or Unicode line/paragraph
    /// separator.</summary>
    /// <param name="text">The text to inspect.</param>
    /// <returns><see langword="true"/> when a control character, <c>U+2028</c>, or <c>U+2029</c> is present.</returns>
    private static bool _HasControlCharacter(string text)
    {
        for (int index = 0; index < text.Length; index++)
        {
            char c = text[index];
            if (char.IsControl(c) || c is '\u2028' or '\u2029')
            {
                return true;
            }
        }

        return false;
    }
}
