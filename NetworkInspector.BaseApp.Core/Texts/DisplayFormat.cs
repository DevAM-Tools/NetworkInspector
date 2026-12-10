// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Texts;

/// <summary>The display forms of numbers and times in the UI; agent answers and editable values never use them (plain
/// digits,
/// UTC ISO 8601).</summary>
/// <remarks>Pure; thread-safe; the group separator is U+0020 in every language, so a number reads the same in English
/// and German
/// and never carries a no-break or culture separator a person cannot type back.</remarks>
public static class DisplayFormat
{
    /// <summary>The longest grouped long: 19 digits, 6 separators, and a sign.</summary>
    private const int _MaxCount = 26;

    /// <summary>Digits in groups of three separated by a plain space: <c>12 345</c>, <c>-1 234</c>.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The display text.</returns>
    /// <remarks>Perf: formats invariantly into a stack buffer and swaps the group comma for U+0020 there, so the result
    /// is the
    /// only allocation.</remarks>
    public static string Count(long value)
    {
        Span<char> text = stackalloc char[_MaxCount];
        _ = value.TryFormat(text, out int written, "#,0", CultureInfo
            .InvariantCulture); // True: 26 characters hold every long.
        text = text[..written];
        text.Replace(',', ' ');
        return new string(text);
    }

    /// <summary>Local time as <c>2026-11-16 14:05:09</c>.</summary>
    /// <param name="time">The instant.</param>
    /// <param name="zone">The display zone (normally <see cref="TimeZoneInfo.Local"/>).</param>
    /// <returns>The display text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="zone"/> is null.</exception>
    public static string Time(DateTimeOffset time, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return TimeZoneInfo.ConvertTime(time, zone).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
    }

    /// <summary>A time of a list entry: the local time of day alone (<c>14:05:09</c>) when the instant falls on the
    /// current local day
    /// of <paramref name="zone"/>, else date and time as <see cref="Time"/> shows them
    /// (<c>2026-11-16 14:05:09</c>).</summary>
    /// <param name="time">The instant.</param>
    /// <param name="zone">The display zone; both the instant and <paramref name="now"/> count in its local
    /// days.</param>
    /// <param name="now">The current instant (the page's clock), which decides the current local day.</param>
    /// <returns>The display text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="zone"/> is null.</exception>
    /// <remarks>Why: the date of today's entries repeats on every entry and fills a phone card's facts line, so the
    /// facts of one entry
    /// no longer fit beside each other. The full form stays in the details, the copy lines, and the agent answers. An
    /// instant on
    /// another local day (before midnight of today, or a later day) keeps its date, so no older time reads as today's.
    /// Pure; the
    /// caller passes the clock, so a test needs no real time.</remarks>
    public static string TimeOfDayOrFull(DateTimeOffset time, TimeZoneInfo zone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(zone);
        DateTimeOffset local = TimeZoneInfo.ConvertTime(time, zone);
        return local.Date == TimeZoneInfo.ConvertTime(now, zone).Date
            ? local.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
            : local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
    }

    /// <summary>The IEC binary units above bytes.</summary>
    private static readonly string[] _IecUnits = ["KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];

    /// <summary>Compact IEC binary file size: <c>0 B</c>–<c>1023 B</c> as ungrouped whole bytes,
    /// <c>KiB</c>/<c>MiB</c>/<c>GiB</c>/<c>TiB</c>/<c>PiB</c>/<c>EiB</c> with one invariant decimal digit rounded away
    /// from zero and promoted when rounding reaches <c>1024.0</c>, or <c>—</c> for <see langword="null"/> or negative
    /// values (for example folders).</summary>
    /// <param name="bytes">The file size in bytes, or <see langword="null"/>.</param>
    /// <returns>The compact size text.</returns>
    public static string FileSize(long? bytes)
    {
        if (bytes is null or < 0)
        {
            return "—";
        }

        if (bytes.Value < 1_024)
        {
            return Invariant($"{bytes.Value} B");
        }

        double value = bytes.Value / 1_024.0;
        int unit = 0;
        while (unit < _IecUnits.Length - 1)
        {
            double rounded = Math.Round(value, 1, MidpointRounding.AwayFromZero);
            if (rounded < 1_024.0)
            {
                return Invariant($"{rounded:0.0} {_IecUnits[unit]}");
            }

            value /= 1_024.0;
            unit++;
        }

        double finalValue = Math.Round(value, 1, MidpointRounding.AwayFromZero);
        return Invariant($"{finalValue:0.0} {_IecUnits[unit]}");
    }

    /// <summary><c>m:ss</c> below one hour, else <c>h:mm:ss</c>; a negative duration shows as <c>0:00</c>.</summary>
    /// <param name="duration">The duration; fractions of a second are cut.</param>
    /// <returns>The display text.</returns>
    public static string Duration(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            return "0:00";
        }

        // Whole seconds; TimeSpan.MaxValue has about 29 million hours, which fits a long and prints without overflow.
        long seconds = duration.Ticks / TimeSpan.TicksPerSecond;
        long hours = seconds / 3600;
        long minutes = seconds / 60 % 60;
        long rest = seconds % 60;
        return hours == 0
            ? Invariant($"{minutes}:{rest:00}")
            : Invariant($"{hours}:{minutes:00}:{rest:00}");
    }
}
