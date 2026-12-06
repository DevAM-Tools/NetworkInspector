// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>The display forms of counts, times, and durations, and the plain editable form of a setting.</summary>
public sealed class DisplayFormatTests
{
    [Test, Property("Card", "TEST-I18N-FORMATS-DIGITS")]
    public async Task CountTimeAndEditableValueForms()
    {
        (long Value, string Text)[] counts =
        [
            (0, "0"), (999, "999"), (1000, "1 000"), (12345, "12 345"), (-1234, "-1 234"), (long.MaxValue, "9 223 372 036 854 775 807"),
            (long.MinValue, "-9 223 372 036 854 775 808"),
        ];
        foreach ((long value, string text) in counts)
        {
            string shown = DisplayFormat.Count(value);
            await Assert.That(shown).IsEqualTo(text);
            await Assert.That(shown.Contains(' ', StringComparison.Ordinal) || shown.Contains(' ', StringComparison
                .Ordinal)).IsFalse();
        }

        // The same forms whatever the thread culture (a German culture groups with '.').
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            await Assert.That(DisplayFormat.Count(12345)).IsEqualTo("12 345");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        TimeZoneInfo berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        await Assert.That(DisplayFormat.Time(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), berlin)).IsEqualTo(
            "2026-01-02 04:04:05");

        // The editable form of a setting is plain digits.
        using TempFolder folder = new();
        await using CoreComposition core = await SampleSettings.BuildAsync(folder.Path);
        SettingRow row = core.Settings.Read(new SettingsQuery(Key: "messages.entries"))[0];
        await Assert.That(row.ValueText).IsEqualTo("10000");
    }

    [Test]
    [Arguments(-5L, "0:00")]
    [Arguments(0L, "0:00")]
    [Arguments(59_999L, "0:59")]
    [Arguments(61_000L, "1:01")]
    [Arguments(3_599_000L, "59:59")]
    [Arguments(3_600_000L, "1:00:00")]
    [Arguments(90_061_000L, "25:01:01")]
    public async Task Durations(long milliseconds, string text) =>
        await Assert.That(DisplayFormat.Duration(TimeSpan.FromMilliseconds(milliseconds))).IsEqualTo(text);

    [Test]
    public async Task LargestDurationPrintsWithoutOverflow() =>
        await Assert.That(DisplayFormat.Duration(TimeSpan.MaxValue)).IsEqualTo("256204778:48:05");

    [Test]
    public async Task ATimeOfTheCurrentLocalDayShowsItsTimeOfDayOnly()
    {
        DateTimeOffset now = new(2026, 11, 24, 19, 30, 0, TimeSpan.Zero);

        string earlier = DisplayFormat.TimeOfDayOrFull(new DateTimeOffset(2026, 11, 24, 19, 10, 59, TimeSpan.Zero),
            TimeZoneInfo.Utc, now);
        string atStart = DisplayFormat.TimeOfDayOrFull(new DateTimeOffset(2026, 11, 24, 0, 0, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc, now);

        await Assert.That(earlier).IsEqualTo("19:10:59");
        await Assert.That(atStart).IsEqualTo("00:00:00");
    }

    [Test]
    public async Task ATimeOfAnotherLocalDayKeepsItsDate()
    {
        DateTimeOffset now = new(2026, 11, 24, 0, 0, 0, TimeSpan.Zero);

        string beforeMidnight = DisplayFormat.TimeOfDayOrFull(new DateTimeOffset(2026, 11, 23, 23, 59, 59, TimeSpan
            .Zero), TimeZoneInfo.Utc, now);
        string previousDay = DisplayFormat.TimeOfDayOrFull(new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc, now);
        string laterDay = DisplayFormat.TimeOfDayOrFull(new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc, now);

        await Assert.That(beforeMidnight).IsEqualTo("2026-11-23 23:59:59");
        await Assert.That(previousDay).IsEqualTo("2026-11-23 12:00:00");
        await Assert.That(laterDay).IsEqualTo("2026-11-25 00:00:00");
    }

    [Test]
    public async Task TheCurrentDayIsTheDisplayZonesLocalDay()
    {
        // 23:30 UTC on the 23rd is 00:30 on the 24th in Berlin: in Berlin it is today's, in UTC yesterday's.
        TimeZoneInfo berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        DateTimeOffset now = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);
        DateTimeOffset time = new(2026, 11, 23, 23, 30, 0, TimeSpan.Zero);

        string inBerlin = DisplayFormat.TimeOfDayOrFull(time, berlin, now);
        string inUtc = DisplayFormat.TimeOfDayOrFull(time, TimeZoneInfo.Utc, now);

        await Assert.That(inBerlin).IsEqualTo("00:30:00");
        await Assert.That(inUtc).IsEqualTo("2026-11-23 23:30:00");
    }

    [Test]
    public async Task TheTimeOfDayFormRefusesAMissingZone() =>
        await Assert.That(() => DisplayFormat.TimeOfDayOrFull(DateTimeOffset.UnixEpoch, null!, DateTimeOffset
            .UnixEpoch)).Throws<ArgumentNullException>();
}
