// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Asc.Format;

/// <summary>
/// Parses the date string from an ASC file header into a Unix epoch timestamp.
/// Handles the Vector CANoe/CANalyzer date format variants.
/// </summary>
internal static class AscDateParser
{
    /// <summary>
    /// Known date formats used by Vector tools in ASC headers.
    /// Covers the US/English locale default from CANoe and CANalyzer, compact ISO
    /// variants, and European numeric formats such as those produced on a German-locale
    /// Windows host where the tool writes "d.M.yyyy HH:mm:ss".
    /// </summary>
    // The day token is "d", not "dd": when parsing, "d" accepts one or two digits and "dd" demands exactly two. A
    // ctime-style
    // date pads a single-digit day with a blank ("Sun Nov  1 …"), and the token normalization below collapses that
    // blank run
    // to one blank, so the day arrives as "1". With "dd" such a header did not parse, the start time became 0, and
    // every
    // frame of the file read back with timestamp 0 on the first nine days of a month. The same holds for "h" (one or
    // two
    // digits) against "hh" (exactly two).
    private static readonly string[] _DateFormats =
    [
        // US formats (CANalyzer/CANoe default)
        "ddd MMM d hh:mm:ss tt yyyy",
        "ddd MMM d h:mm:ss tt yyyy",
        // European formats
        "ddd MMM d HH:mm:ss yyyy",
        // Variants with a millisecond fraction
        "ddd MMM d HH:mm:ss.fff yyyy",
        "ddd MMM d hh:mm:ss.fff tt yyyy",
        "ddd MMM d h:mm:ss.fff tt yyyy",
        // ISO-ish formats
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-ddTHH:mm:ss",
        // German/numeric locale formats (Vector tools on German-locale Windows)
        // e.g. "1.6.2023 10:30:00" or "01.06.2023 10:30:00"
        "d.M.yyyy HH:mm:ss",
        "dd.MM.yyyy HH:mm:ss",
        "d.M.yyyy H:mm:ss",
        "dd.MM.yyyy H:mm:ss",
        // French/other European numeric formats
        "dd/MM/yyyy HH:mm:ss",
        "d/M/yyyy HH:mm:ss",
    ];

    /// <summary>
    /// Tries to parse a date string from an ASC header into nanoseconds since the Unix epoch.
    /// Returns 0 when the string could not be parsed or the instant does not fit in a <see cref="long"/>. Zero doubles
    /// as
    /// the "unknown" sentinel, so a header date of exactly 1970-01-01T00:00:00 in the chosen zone cannot be told from a
    /// failure; <see cref="AscHeader"/> treats zero as "the date did not parse".
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="dateTimeZone"/> is <see langword="null"/>.</exception>
    /// <param name="dateString">The date string from the ASC header (e.g., "Sun Nov 24 11:44:00 AM 2019").</param>
    /// <param name="dateTimeZone">
    /// Timezone in which the date string is interpreted. Pass
    /// <see cref="TimeZoneInfo.Utc"/> for cross-machine reproducibility, or
    /// <see cref="TimeZoneInfo.Local"/> for Vector-compatible behaviour.
    /// </param>
    /// <returns>Nanoseconds since the Unix epoch, or 0 if parsing failed.</returns>
    internal static long TryParseToUnixNanos(string dateString, TimeZoneInfo dateTimeZone)
    {
        ArgumentNullException.ThrowIfNull(dateTimeZone);

        if (string.IsNullOrWhiteSpace(dateString))
        {
            return 0;
        }

        // Runs once per file (header), so the string allocations of the normalization and the three parse attempts
        // below
        // are not a per-frame cost. Vector German abbreviations are not de-DE "ddd" names (Di, Do, …).
        dateString = _NormalizeVectorDateTokens(dateString);

        // Try the known formats with invariant culture first (covers all English/US variants
        // and the explicit numeric formats that are locale-independent).
        if (DateTime.TryParseExact(
                dateString,
                _DateFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime parsed))
        {
            return _CivilToUnixNanos(parsed, dateTimeZone);
        }

        // Fallback 1: check explicit ISO/RFC offset strings via DateTimeOffset (never leaking host local timezone),
        // then fall back to zone-less civil parsing with invariant culture.
        if (_HasExplicitOffset(dateString)
            && DateTimeOffset.TryParse(
                dateString,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out DateTimeOffset offsetParsed))
        {
            long offsetTicks = offsetParsed.UtcDateTime.Ticks - DateTime.UnixEpoch.Ticks;
            if (offsetTicks > long.MaxValue / 100L || offsetTicks < long.MinValue / 100L)
            {
                return 0;
            }

            return offsetTicks * 100L;
        }

        if (DateTime.TryParse(
                dateString,
                CultureInfo.InvariantCulture,
                DateTimeStyles.NoCurrentDateDefault,
                out DateTime fallback)
            && fallback.Year >= 1970)
        {
            return _CivilToUnixNanos(fallback, dateTimeZone);
        }

        // Fallback 2: try the German locale specifically. Vector tools on a
        // German-locale Windows host emit month/day names in German (e.g., "Mo",
        // "Mrz"). The allowed set of formats is the same explicit list, so format
        // injection is not possible, and parsing remains reproducible regardless
        // of the host's CurrentCulture.
        CultureInfo german = CultureInfo.GetCultureInfo("de-DE");
        if (DateTime.TryParseExact(
                dateString,
                _DateFormats,
                german,
                DateTimeStyles.None,
                out DateTime localParsed))
        {
            return _CivilToUnixNanos(localParsed, dateTimeZone);
        }

        return 0;
    }

    /// <summary>
    /// Converts a parsed civil time to Unix nanoseconds using the supplied timezone.
    /// <see cref="DateTime"/> ticks are 100 ns, so the scale is exact for values that fit in <see cref="long"/>.
    /// Strips any <see cref="DateTimeKind"/> set by the parser and reinterprets the
    /// fields in <paramref name="dateTimeZone"/> so the result is independent of the
    /// host's local timezone.
    /// </summary>
    private static long _CivilToUnixNanos(DateTime civil, TimeZoneInfo dateTimeZone)
    {
        // The header date is a wall-clock time without zone: attach the configured zone's offset for that civil time.
        DateTime unspecified = DateTime.SpecifyKind(civil, DateTimeKind.Unspecified);
        long ticks = unspecified.Ticks - dateTimeZone.GetUtcOffset(unspecified).Ticks - DateTime.UnixEpoch.Ticks;

        // 1 tick = 100 ns; reject a tick count whose nanosecond value would not fit in a long instead of wrapping.
        if (ticks > long.MaxValue / 100L || ticks < long.MinValue / 100L)
        {
            return 0;
        }

        return ticks * 100L;
    }

    /// <summary>
    /// Replaces Vector's German weekday and month tokens with the English tokens the format list uses.
    /// <c>Mon</c> is already English. The meridian is uppercased so <c>tt</c> matches.
    /// </summary>
    private static string _NormalizeVectorDateTokens(string dateString)
    {
        // Splitting on spaces and tabs collapses runs of blanks to one, so the output has single spaces between tokens.
        string[] parts = dateString.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = parts[i] switch
            {
                "Die" or "die" => "Tue",
                "Mit" or "mit" => "Wed",
                "Don" or "don" => "Thu",
                "Fre" or "fre" => "Fri",
                "Sam" or "sam" => "Sat",
                "Son" or "son" => "Sun",
                "Mär" or "mär" or "Mrz" or "mrz" or "MÃ¤r" or "mÃ¤r" => "Mar",
                "Mai" or "mai" => "May",
                "Okt" or "okt" => "Oct",
                "Dez" or "dez" => "Dec",
                "am" or "AM" or "Am" => "AM",
                "pm" or "PM" or "Pm" => "PM",
                _ => parts[i],
            };
        }

        return string.Join(' ', parts);
    }

    /// <summary>Returns whether <paramref name="text"/> ends with a Zulu indicator or carries a signed time-zone
    /// offset after the clock portion (never mistaking calendar date hyphens for an offset).</summary>
    private static bool _HasExplicitOffset(string text)
    {
        if (text.EndsWith('Z') || text.EndsWith('z'))
        {
            return true;
        }

        int clockStart = text.IndexOf(':');
        if (clockStart < 0)
        {
            return false;
        }

        int sign = text.LastIndexOfAny(['+', '-']);
        return sign > clockStart;
    }
}
