// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values;

/// <summary>Day of the week, Monday first as in ISO 8601.</summary>
public enum Weekday : byte
{
    /// <summary>Monday, first day of the ISO 8601 week.</summary>
    Monday = 0,

    /// <summary>Tuesday.</summary>
    Tuesday = 1,

    /// <summary>Wednesday.</summary>
    Wednesday = 2,

    /// <summary>Thursday (1970-01-01 was a Thursday).</summary>
    Thursday = 3,

    /// <summary>Friday.</summary>
    Friday = 4,

    /// <summary>Saturday.</summary>
    Saturday = 5,

    /// <summary>Sunday, last day of the ISO 8601 week.</summary>
    Sunday = 6,
}

/// <summary>
/// UTC calendar fields of an instant in the proleptic Gregorian calendar: date, time of day, and nanoseconds.
/// </summary>
/// <param name="Year">Calendar year (1677 to 2262 for instants in the <see cref="Timestamp"/> range).</param>
/// <param name="Month">Month of the year, 1 (January) to 12 (December).</param>
/// <param name="Day">Day of the month, 1 to the month length (28 to 31).</param>
/// <param name="Hour">Hour of the day, 0 to 23.</param>
/// <param name="Minute">Minute of the hour, 0 to 59.</param>
/// <param name="Second">Second of the minute, 0 to 59 (no leap seconds).</param>
/// <param name="Nanosecond">Nanosecond within the second, 0 to 999,999,999.</param>
public readonly record struct CivilTime(
    int Year,
    int Month,
    int Day,
    int Hour,
    int Minute,
    int Second,
    int Nanosecond)
{
    #region Calendar constants

    /// <summary>Nanoseconds in one second.</summary>
    private const long _NanosPerSecond = 1_000_000_000L;

    /// <summary>Nanoseconds in one minute.</summary>
    private const long _NanosPerMinute = 60L * _NanosPerSecond;

    /// <summary>Nanoseconds in one hour.</summary>
    private const long _NanosPerHour = 60L * _NanosPerMinute;

    /// <summary>Nanoseconds in one 24-hour day.</summary>
    private const long _NanosPerDay = 24L * _NanosPerHour;

    #endregion

    #region Weekday

    /// <summary>Day of the week of <see cref="Year"/>-<see cref="Month"/>-<see cref="Day"/> (Monday first).</summary>
    public Weekday Weekday
    {
        get
        {
            long days = DaysFromCivil(Year, Month, Day);
            return _WeekdayFromDays(days);
        }
    }

    #endregion

    #region Day-count conversions

    /// <summary>Returns the days from 1970-01-01 to <paramref name="year"/>-<paramref name="month"/>-
    /// <paramref name="day"/> in the proleptic Gregorian calendar (negative before 1970).</summary>
    internal static long DaysFromCivil(long year, long month, long day)
    {
        long shiftedYear = month <= 2
            ? year - 1
            : year;
        long era = (shiftedYear >= 0
            ? shiftedYear
            : shiftedYear - 399) / 400;
        long yearOfEra = shiftedYear - (era * 400);
        long shiftedMonth = month > 2
            ? month - 3
            : month + 9;
        long dayOfYear = (((153 * shiftedMonth) + 2) / 5) + day - 1;
        long dayOfEra = (yearOfEra * 365) + (yearOfEra / 4) - (yearOfEra / 100) + dayOfYear;
        return (era * 146_097) + dayOfEra - 719_468;
    }

    /// <summary>Returns the proleptic Gregorian date <c>(Year, Month, Day)</c> that lies <paramref name="days"/> days
    /// after 1970-01-01 (negative before 1970).</summary>
    internal static (int Year, int Month, int Day) CivilFromDays(long days)
    {
        long shifted = days + 719_468;
        long era = (shifted >= 0
            ? shifted
            : shifted - 146_096) / 146_097;
        long dayOfEra = shifted - (era * 146_097);
        long yearOfEra = (dayOfEra - (dayOfEra / 1_460) + (dayOfEra / 36_524) - (dayOfEra / 146_096)) / 365;
        long dayOfYear = dayOfEra - ((365 * yearOfEra) + (yearOfEra / 4) - (yearOfEra / 100));
        long shiftedMonth = ((5 * dayOfYear) + 2) / 153;
        long day = dayOfYear - (((153 * shiftedMonth) + 2) / 5) + 1;
        long month = shiftedMonth < 10
            ? shiftedMonth + 3
            : shiftedMonth - 9;
        long year = yearOfEra + (era * 400);
        if (month <= 2)
        {
            year++;
        }

        return ((int)year, (int)month, (int)day);
    }

    /// <summary>Returns the number of days in <paramref name="month"/> of <paramref name="year"/>.</summary>
    internal static int DaysInMonth(long year, long month) => month switch
    {
        2 when _IsLeap(year) => 29,
        2 => 28,
        4 or 6 or 9 or 11 => 30,
        _ => 31,
    };

    /// <summary>Validates month through nanosecond in order and returns the first invalid field name, if any.</summary>
    internal static bool TryCheckFields(in CivilTime civil, out string? invalidField)
    {
        if (civil.Month is < 1 or > 12)
        {
            invalidField = nameof(Month);
            return false;
        }

        if (civil.Day < 1 || civil.Day > DaysInMonth(civil.Year, civil.Month))
        {
            invalidField = nameof(Day);
            return false;
        }

        if (civil.Hour is < 0 or > 23)
        {
            invalidField = nameof(Hour);
            return false;
        }

        if (civil.Minute is < 0 or > 59)
        {
            invalidField = nameof(Minute);
            return false;
        }

        if (civil.Second is < 0 or > 59)
        {
            invalidField = nameof(Second);
            return false;
        }

        if (civil.Nanosecond is < 0 or > 999_999_999)
        {
            invalidField = nameof(Nanosecond);
            return false;
        }

        invalidField = null;
        return true;
    }

    /// <summary>Computes the nanoseconds since 1970-01-01T00:00:00Z in 128 bits without range clamping.</summary>
    internal static Int128 LocalNanos(in CivilTime civil)
    {
        long days = DaysFromCivil(civil.Year, civil.Month, civil.Day);
        return ((Int128)days * _NanosPerDay)
            + ((Int128)civil.Hour * _NanosPerHour)
            + ((Int128)civil.Minute * _NanosPerMinute)
            + ((Int128)civil.Second * _NanosPerSecond)
            + civil.Nanosecond;
    }

    /// <summary>Gregorian leap year rule.</summary>
    private static bool _IsLeap(long year) => year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);

    /// <summary>Maps days since 1970-01-01 (Thursday) to ISO 8601 <see cref="Values.Weekday"/>.</summary>
    private static Weekday _WeekdayFromDays(long days)
    {
        long mod = (days + 3) % 7;
        if (mod < 0)
        {
            mod += 7;
        }

        return (Weekday)mod;
    }

    #endregion
}
