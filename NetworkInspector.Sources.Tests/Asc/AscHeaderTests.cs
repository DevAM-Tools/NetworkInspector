// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Asc;

/// <summary>
/// Unit tests for <see cref="AscHeader"/> covering base parsing,
/// timestamp format, date/epoch computation, version comments, and defaults.
/// <para>This type is not thread-safe.</para>
/// </summary>
internal sealed class AscHeaderTests
{
    // ========================================================================
    // Base parsing
    // ========================================================================

    [Test]
    public async Task BaseHex_SetsNumericBase16()
    {
        AscHeader header = new();
        bool consumed = header.TryParseLine("base hex"u8);

        await Assert.That(consumed).IsTrue();
        await Assert.That(header.NumericBase).IsEqualTo(16);
    }

    [Test]
    public async Task BaseDec_SetsNumericBase10()
    {
        AscHeader header = new();
        bool consumed = header.TryParseLine("base dec"u8);

        await Assert.That(consumed).IsTrue();
        await Assert.That(header.NumericBase).IsEqualTo(10);
    }

    [Test]
    public async Task BaseHexTimestampsAbsolute_SetsBaseAndFormat()
    {
        AscHeader header = new();
        bool consumed = header.TryParseLine("base hex timestamps absolute"u8);

        await Assert.That(consumed).IsTrue();
        await Assert.That(header.NumericBase).IsEqualTo(16);
        await Assert.That(header.TimestampFormat).IsEqualTo("absolute");
    }

    [Test]
    public async Task BaseDecTimestampsRelative_SetsBaseAndFormat()
    {
        AscHeader header = new();
        bool consumed = header.TryParseLine("base dec timestamps relative"u8);

        await Assert.That(consumed).IsTrue();
        await Assert.That(header.NumericBase).IsEqualTo(10);
        await Assert.That(header.TimestampFormat).IsEqualTo("relative");
    }

    // ========================================================================
    // Date parsing
    // ========================================================================

    [Test]
    public async Task DateLine_SetsDateString()
    {
        AscHeader header = new();
        bool consumed = header.TryParseLine("date Sun Nov 24 11:44:00 AM 2019"u8);

        await Assert.That(consumed).IsTrue();
        await Assert.That(header.DateString).IsNotNull();
    }

    [Test]
    public async Task DateLine_ComputesStartTimeEpoch()
    {
        AscHeader header = new();
        header.TryParseLine("date Sun Nov 24 11:44:00 AM 2019"u8);

        // Epoch should be non-zero for a valid date
        await Assert.That(header.StartUnixNanos).IsNotEqualTo(0L);
    }

    [Test, Property("Card", "TEST-SOURCES-ASC-HEADER")]
    public async Task SpaceSeparatedFractionalIsoDateUsesConfiguredTimeZoneNotHostZone()
    {
        TimeZoneInfo utc = TimeZoneInfo.Utc;
        TimeZoneInfo plusThree = TimeZoneInfo.CreateCustomTimeZone(
            "Fixed+03", TimeSpan.FromHours(3), "Fixed+03", "Fixed+03");

        long utcSpace = AscDateParser.TryParseToUnixNanos("2020-03-15 12:00:00.125", utc);
        long plusThreeSpace = AscDateParser.TryParseToUnixNanos("2020-03-15 12:00:00.125", plusThree);
        long utcT = AscDateParser.TryParseToUnixNanos("2020-03-15T12:00:00.125", utc);
        long plusThreeT = AscDateParser.TryParseToUnixNanos("2020-03-15T12:00:00.125", plusThree);

        // 12:00 UTC+03 is 09:00 UTC — exactly 3 hours earlier than 12:00 UTC.
        await Assert.That(utcSpace - plusThreeSpace).IsEqualTo(3L * 3600L * 1_000_000_000L);
        await Assert.That(utcT - plusThreeT).IsEqualTo(3L * 3600L * 1_000_000_000L);
        await Assert.That(utcSpace).IsEqualTo(utcT);

        // Explicit negative offset still parses as an absolute instant regardless of configured zone.
        long explicitUtc = AscDateParser.TryParseToUnixNanos("2020-03-15 12:00:00.125-05:00", utc);
        long explicitPlusThree = AscDateParser.TryParseToUnixNanos("2020-03-15 12:00:00.125-05:00", plusThree);
        await Assert.That(explicitUtc).IsEqualTo(explicitPlusThree);
        await Assert.That(explicitUtc - utcSpace).IsEqualTo(5L * 3600L * 1_000_000_000L);
    }

    // ========================================================================
    // Internal events
    // ========================================================================

    [Test]
    public async Task InternalEventsLogged_SetsFlag()
    {
        AscHeader header = new();
        bool consumed = header.TryParseLine("internal events logged"u8);

        await Assert.That(consumed).IsTrue();
        await Assert.That(header.InternalEventsLogged).IsTrue();
    }

    // ========================================================================
    // Header termination
    // ========================================================================

    [Test]
    public async Task NonHeaderLine_ReturnsFalse()
    {
        AscHeader header = new();
        // A CAN data line should not be consumed as header
        bool consumed = header.TryParseLine("0.100000 1 123 Rx d 8 AA BB CC DD EE FF 00 11"u8);

        await Assert.That(consumed).IsFalse();
    }

    [Test]
    public async Task BeginTriggerblock_ReturnsFalse()
    {
        AscHeader header = new();
        // "Begin Triggerblock" ends the header, should return false
        bool consumed = header.TryParseLine("Begin Triggerblock"u8);

        await Assert.That(consumed).IsFalse();
    }

    // ========================================================================
    // Defaults
    // ========================================================================

    [Test]
    public async Task Defaults_HexBase_AbsoluteTimestamps()
    {
        AscHeader header = new();

        await Assert.That(header.NumericBase).IsEqualTo(16);
        await Assert.That(header.TimestampFormat).IsEqualTo("absolute");
        await Assert.That(header.InternalEventsLogged).IsFalse();
        await Assert.That(header.DateString).IsNull();
        await Assert.That(header.StartUnixNanos).IsEqualTo(0L);
    }

    // ========================================================================
    // Full header sequence
    // ========================================================================

    [Test]
    public async Task FullHeaderSequence_AllFieldsParsed()
    {
        AscHeader header = new();

        await Assert.That(header.TryParseLine("date Sun Nov 24 11:44:00 AM 2019"u8)).IsTrue();
        await Assert.That(header.TryParseLine("base hex timestamps absolute"u8)).IsTrue();
        await Assert.That(header.TryParseLine("internal events logged"u8)).IsTrue();

        // Next line should not be consumed (trigger block or data)
        await Assert.That(header.TryParseLine("Begin Triggerblock"u8)).IsFalse();

        await Assert.That(header.NumericBase).IsEqualTo(16);
        await Assert.That(header.TimestampFormat).IsEqualTo("absolute");
        await Assert.That(header.InternalEventsLogged).IsTrue();
        await Assert.That(header.DateString).IsNotNull();
        await Assert.That(header.StartUnixNanos).IsNotEqualTo(0L);
    }

    // ========================================================================
    // Comments in header
    // ========================================================================

    [Test]
    public async Task CommentLine_ConsumedAsHeader()
    {
        AscHeader header = new();
        bool consumed = header.TryParseLine("; This is a comment"u8);

        // Comments before data are part of the header section
        await Assert.That(consumed).IsTrue();
    }

    [Test]
    public async Task DoubleSlashComment_ConsumedAsHeader()
    {
        AscHeader header = new();
        bool consumed = header.TryParseLine("// Another comment"u8);

        await Assert.That(consumed).IsTrue();
    }

    [Test]
    public async Task RelativeHeaderAccumulatesTwoFrames()
    {
        using AscSource source = AscSource.FromText(
            "date Sun Nov 24 11:44:00 AM 2019\n" +
            "base dec timestamps relative\n" +
            "Begin Triggerblock\n" +
            "0.001 1 100 Rx d 1 1\n" +
            "0.001 1 100 Rx d 1 2\n" +
            "End TriggerBlock\n");
        FrameInterfaceRegistry registry = new();
        FrameSourceId sourceId = registry.RegisterSource(source);
        source.Start(sourceId, registry);
        long start = AscDateParser.TryParseToUnixNanos("Sun Nov 24 11:44:00 AM 2019", TimeZoneInfo.Utc);

        Frame first = source.NextFrame()!.Value;
        Frame second = source.NextFrame()!.Value;

        await Assert.That(first.Timestamp.AsNanos).IsEqualTo(start + 1_000_000L);
        await Assert.That(second.Timestamp.AsNanos).IsEqualTo(start + 2_000_000L);
    }

    [Test]
    public async Task TriggerblockDateWithGermanMonthIsDecodedLikeTheDateLine()
    {
        // The month is written with the Latin-1 byte 0xE4, as German Vector tools do.
        const string germanDate = "Mit Mär 11 10:00:00 2020";
        AscHeader header = new();
        _ = header.TryParseLine(Encoding.Latin1.GetBytes("date " + germanDate));
        long fromDateLine = header.StartUnixNanos;
        AscHeader viaTrigger = new();

        bool consumed = viaTrigger.TryParseLine(Encoding.Latin1.GetBytes("Begin Triggerblock " + germanDate));

        await Assert.That(consumed).IsFalse();
        await Assert.That(fromDateLine).IsNotEqualTo(0L);
        await Assert.That(viaTrigger.StartUnixNanos).IsEqualTo(fromDateLine);
    }

    [Test]
    public async Task GermanWeekdayParsesToNonZero()
    {
        long nanos = AscDateParser.TryParseToUnixNanos("Die Dez 21 11:29:01 2004", TimeZoneInfo.Utc);
        DateTime civil = new(2004, 12, 21, 11, 29, 1, DateTimeKind.Unspecified);
        long expected = (new DateTimeOffset(civil, TimeSpan.Zero).UtcDateTime.Ticks - DateTime.UnixEpoch.Ticks) * 100L;

        await Assert.That(nanos).IsEqualTo(expected);
    }

    [Test]
    public async Task EnglishMillisecondMeridianKeepsFraction()
    {
        long nanos = AscDateParser.TryParseToUnixNanos("Wed Apr 16 09:21:13.159 am 2014", TimeZoneInfo.Utc);
        DateTime civil = new(2014, 4, 16, 9, 21, 13, 159, DateTimeKind.Unspecified);
        long expected = (new DateTimeOffset(civil, TimeSpan.Zero).UtcDateTime.Ticks - DateTime.UnixEpoch.Ticks) * 100L;

        await Assert.That(nanos).IsEqualTo(expected);
    }

    [Test]
    [Arguments("Sun Nov  1 10:00:00.250 2026", 2026, 11, 1, 10, 0, 0, 250)]
    [Arguments("Sun Nov 1 10:00:00.250 2026", 2026, 11, 1, 10, 0, 0, 250)]
    [Arguments("Sun Nov  1 10:00:00 2026", 2026, 11, 1, 10, 0, 0, 0)]
    [Arguments("Sun Nov  1 9:05:07 AM 2026", 2026, 11, 1, 9, 5, 7, 0)]
    [Arguments("Sun Nov  1 09:05:07.500 PM 2026", 2026, 11, 1, 21, 5, 7, 500)]
    [Arguments("Tue Nov 24 11:44:00.007 2026", 2026, 11, 24, 11, 44, 0, 7)]
    public async Task ASingleDigitDayParsesWithAndWithoutPaddingAndFraction(
        string text, int year, int month, int day, int hour, int minute, int second, int millisecond)
    {
        // The writer pads a single-digit day with a blank (ctime style); the reader must read that back, with and
        // without a
        // fraction and in both clock styles, or a file written on the first nine days of a month reads back with start
        // 0.
        long nanos = AscDateParser.TryParseToUnixNanos(text, TimeZoneInfo.Utc);
        DateTime civil = new(year, month, day, hour, minute, second, millisecond, DateTimeKind.Unspecified);
        long expected = (new DateTimeOffset(civil, TimeSpan.Zero).UtcDateTime.Ticks - DateTime.UnixEpoch.Ticks) * 100L;

        await Assert.That(nanos).IsEqualTo(expected);
    }

    [Test]
    public async Task PreviousLogCommentStoresAbsoluteSeconds()
    {
        AscHeader header = new();
        bool consumed = header.TryParseLine("// 60.0000 previous log file: Inc_L1.asc"u8);

        await Assert.That(consumed).IsTrue();
        await Assert.That(header.PreviousLogAbsolute.HasValue).IsTrue();
        await Assert.That(header.PreviousLogAbsolute!.Value.WholeSeconds).IsEqualTo(60L);
    }
}
