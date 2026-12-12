// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values.Tests;

/// <summary>
/// The time obligations of <see cref="Timestamp"/>: the range of its factories, its parts, the exact difference, the
/// duration arithmetic in 100 ns ticks, and the current time.
/// </summary>
internal sealed class TimeArithmeticTests
{
    #region Range

    [Test, Property("Card", "TEST-VALUES-TIME-RANGE")]
    public async Task EachFactoryAcceptsTheLastFittingCountAndRefusesTheNext()
    {
        long maxMicros = long.MaxValue / 1_000;
        long minMicros = long.MinValue / 1_000;
        long maxMillis = long.MaxValue / 1_000_000;
        long minMillis = long.MinValue / 1_000_000;
        long maxSecs = long.MaxValue / 1_000_000_000;
        long minSecs = long.MinValue / 1_000_000_000;

        await Assert.That(Timestamp.TryFromMicros(maxMicros, out Timestamp micros)).IsTrue();
        await Assert.That(micros.AsNanos).IsEqualTo(maxMicros * 1_000);
        await Assert.That(Timestamp.TryFromMicros(maxMicros + 1, out _)).IsFalse();
        await Assert.That(Timestamp.TryFromMicros(minMicros, out _)).IsTrue();
        await Assert.That(Timestamp.TryFromMicros(minMicros - 1, out _)).IsFalse();
        await Assert.That(Timestamp.TryFromMillis(maxMillis, out _)).IsTrue();
        await Assert.That(Timestamp.TryFromMillis(maxMillis + 1, out _)).IsFalse();
        await Assert.That(Timestamp.TryFromMillis(minMillis, out _)).IsTrue();
        await Assert.That(Timestamp.TryFromMillis(minMillis - 1, out _)).IsFalse();
        await Assert.That(Timestamp.TryFromSecs(maxSecs, out _)).IsTrue();
        await Assert.That(Timestamp.TryFromSecs(maxSecs + 1, out _)).IsFalse();
        await Assert.That(Timestamp.TryFromSecs(minSecs, out _)).IsTrue();
        await Assert.That(Timestamp.TryFromSecs(minSecs - 1, out _)).IsFalse();
        await Assert.That(() => Timestamp.FromMicros(maxMicros + 1)).Throws<OverflowException>();
    }

    [Test, Property("Card", "TEST-VALUES-TIME-RANGE")]
    public async Task SecondsPlusNanosecondsReachTheLastNanosecondAndNoFurther()
    {
        bool lastOk = Timestamp.TryFromSecsAndNanos(9_223_372_036L, 854_775_807, out Timestamp last);
        bool beyondOk = Timestamp.TryFromSecsAndNanos(9_223_372_036L, 854_775_808, out _);

        await Assert.That(lastOk).IsTrue();
        await Assert.That(last.AsNanos).IsEqualTo(long.MaxValue);
        await Assert.That(beyondOk).IsFalse();
    }

    #endregion

    #region Parts

    [Test, Property("Card", "TEST-VALUES-TIME-PARTS")]
    [Arguments(-1_500_000_000L, -1L, -1_500L, -1_500_000L, -500_000_000)]
    [Arguments(1_500_000_000L, 1L, 1_500L, 1_500_000L, 500_000_000)]
    public async Task ThePartsAreCutTowardZeroAndAddUpToTheValue(long nanos, long secs, long millis, long micros,
        int subsecNanos)
    {
        Timestamp time = new(nanos);

        await Assert.That(time.Secs).IsEqualTo(secs);
        await Assert.That(time.AsMillis).IsEqualTo(millis);
        await Assert.That(time.AsMicros).IsEqualTo(micros);
        await Assert.That(time.SubsecNanos).IsEqualTo(subsecNanos);
        await Assert.That((time.Secs * 1_000_000_000L) + time.SubsecNanos).IsEqualTo(nanos);
    }

    #endregion

    #region Difference and duration

    [Test, Property("Card", "TEST-VALUES-TIME-DIFF")]
    public async Task TheDifferenceIsExactInNanosecondsAndRefusesAnOverflow()
    {
        Timestamp latest = new(long.MaxValue);
        Timestamp minusOne = new(-1L);

        await Assert.That(Timestamp.SubtractNanos(new Timestamp(150L), new Timestamp(0L))).IsEqualTo(150L);
        await Assert.That(Timestamp.SubtractNanos(new Timestamp(0L), new Timestamp(150L))).IsEqualTo(-150L);
        await Assert.That(() => Timestamp.SubtractNanos(latest, minusOne)).Throws<OverflowException>();
    }

    [Test, Property("Card", "TEST-VALUES-TIME-SPAN")]
    public async Task ADurationIsAddedExactlyAndADifferenceIsCutTowardZeroToTicks()
    {
        TimeSpan oneTick = TimeSpan.FromTicks(1);

        await Assert.That(Timestamp.Add(new Timestamp(0L), oneTick).AsNanos).IsEqualTo(100L);
        await Assert.That(Timestamp.Subtract(new Timestamp(0L), oneTick).AsNanos).IsEqualTo(-100L);
        await Assert.That(Timestamp.Subtract(new Timestamp(150L), new Timestamp(0L))).IsEqualTo(TimeSpan.FromTicks(1));
        await Assert.That(Timestamp.Subtract(new Timestamp(0L), new Timestamp(150L))).IsEqualTo(TimeSpan.FromTicks(-1));
    }

    [Test]
    public async Task DurationArithmeticHandlesIntermediateOverflowWhenResultFits()
    {
        // 92,233,720,368,547,759 ticks * 100 ns exceeds long.MaxValue, yet adding to MinValue lands at 92 ns.
        TimeSpan largePositive = TimeSpan.FromTicks(92_233_720_368_547_759L);
        TimeSpan largeNegative = TimeSpan.FromTicks(-92_233_720_368_547_759L);
        Timestamp min = new(long.MinValue);
        Timestamp max = new(long.MaxValue);

        await Assert.That(Timestamp.Add(min, largePositive).AsNanos).IsEqualTo(92L);
        await Assert.That((min + largePositive).AsNanos).IsEqualTo(92L);
        await Assert.That(Timestamp.Subtract(max, largePositive).AsNanos).IsEqualTo(-93L);
        await Assert.That((max - largePositive).AsNanos).IsEqualTo(-93L);
        await Assert.That(Timestamp.Add(max, largeNegative).AsNanos).IsEqualTo(-93L);
        await Assert.That(Timestamp.Subtract(min, largeNegative).AsNanos).IsEqualTo(92L);

        // True out-of-range results still throw OverflowException.
        await Assert.That(() => Timestamp.Add(max, TimeSpan.FromTicks(1))).Throws<OverflowException>();
        await Assert.That(() => Timestamp.Subtract(min, TimeSpan.FromTicks(1))).Throws<OverflowException>();
        await Assert.That(() => Timestamp.Add(min, TimeSpan.MaxValue)).Throws<OverflowException>();
        await Assert.That(() => Timestamp.Subtract(max, TimeSpan.MaxValue)).Throws<OverflowException>();
    }

    #endregion

    #region Current time

    [Test, Property("Card", "TEST-VALUES-TIME-NOW")]
    public async Task TheCurrentTimestampLiesWithinOneSecondOfTheSystemClock()
    {
        const long OneSecond = 1_000_000_000L;
        long before = _UnixNanos(TimeProvider.System.GetUtcNow());

        Timestamp now = Timestamp.Now;

        long after = _UnixNanos(TimeProvider.System.GetUtcNow());
        await Assert.That(now.AsNanos).IsGreaterThan(1_700_000_000L * OneSecond);
        await Assert.That(now.AsNanos).IsGreaterThanOrEqualTo(before - OneSecond);
        await Assert.That(now.AsNanos).IsLessThanOrEqualTo(after + OneSecond);
    }

    /// <summary>The nanoseconds since 1970-01-01T00:00:00Z of a clock reading, at 100 ns resolution.</summary>
    /// <param name="instant">The clock reading.</param>
    /// <returns>The nanosecond count; no overflow for any date the clock can return before the year 2262.</returns>
    private static long _UnixNanos(DateTimeOffset instant) =>
        (instant.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) * 100L;

    #endregion
}
