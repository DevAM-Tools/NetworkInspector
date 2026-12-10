// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values;

/// <summary>
/// The reading options of a <see cref="Timestamp"/> text: strict RFC 3339 date-times only
/// (<see cref="Rfc3339"/>, the default), or also short forms (<see cref="ShortForms"/>).
/// </summary>
/// <remarks>
/// Passed per call to <see cref="Timestamp.TryParse(ReadOnlySpan{char}, TimeParseOptions, out Timestamp)"/>;
/// nothing remembers them across calls.
/// </remarks>
public readonly record struct TimeParseOptions
{
    /// <summary>Initializes a <see cref="TimeParseOptions"/> value.</summary>
    /// <param name="allowShortForms">Whether a space separator and a missing zone (read as UTC) are accepted.</param>
    private TimeParseOptions(bool allowShortForms) => AllowShortForms = allowShortForms;

    /// <summary>RFC 3339 date-times only: <c>T</c> or <c>t</c> between date and time, optional fractional seconds
    /// (1 to 9 digits), and the zone <c>Z</c>, <c>z</c>, or <c>±HH:mm</c>. The default.</summary>
    public static TimeParseOptions Rfc3339 => default;

    /// <summary>Every RFC 3339 date-time, plus short forms: a space instead of <c>T</c>, and a text without a zone
    /// read as UTC (both may appear together, e.g. <c>2023-11-14 22:13:20.5</c>).</summary>
    public static TimeParseOptions ShortForms => new(allowShortForms: true);

    /// <summary>Whether short forms (space separator and missing zone as UTC) are accepted.</summary>
    public bool AllowShortForms { get; }
}
