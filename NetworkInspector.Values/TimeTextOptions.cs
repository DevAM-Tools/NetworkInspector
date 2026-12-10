// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values;

/// <summary>
/// Formatting switches of a <see cref="Timestamp"/> text, both off by default: a space instead of <c>T</c> between
/// date and time, and omitting the closing zone mark <c>Z</c>.
/// </summary>
public readonly record struct TimeTextOptions
{
    /// <summary>Initializes a <see cref="TimeTextOptions"/> value.</summary>
    /// <param name="spaceSeparator">Whether to write a space instead of <c>T</c>.</param>
    /// <param name="noZoneMark">Whether to omit the closing <c>Z</c> (29 characters instead of 30).</param>
    private TimeTextOptions(bool spaceSeparator, bool noZoneMark)
    {
        SpaceSeparator = spaceSeparator;
        NoZoneMark = noZoneMark;
    }

    /// <summary>Default ISO 8601 / RFC 3339 UTC options: <c>T</c> separator and closing <c>Z</c> (30 chars).</summary>
    public static TimeTextOptions Default => default;

    /// <summary>Whether a space is written instead of <c>T</c> between date and time.</summary>
    public bool SpaceSeparator { get; }

    /// <summary>Whether the closing <c>Z</c> is omitted (length 29 instead of 30).</summary>
    public bool NoZoneMark { get; }

    /// <summary>Returns these options with a space separator instead of <c>T</c>.</summary>
    /// <returns>Updated options with <see cref="SpaceSeparator"/> set to <see langword="true"/>.</returns>
    public TimeTextOptions WithSpaceSeparator() => new(spaceSeparator: true, NoZoneMark);

    /// <summary>Returns these options without the closing <c>Z</c> zone mark.</summary>
    /// <returns>Updated options with <see cref="NoZoneMark"/> set to <see langword="true"/>.</returns>
    public TimeTextOptions WithNoZoneMark() => new(SpaceSeparator, noZoneMark: true);
}
