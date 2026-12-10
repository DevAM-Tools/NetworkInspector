// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Limits.Tests;

/// <summary>End-to-end, concurrency, trust-boundary, and scenario card tests for
/// <c>NetworkInspector.Limits</c>.</summary>
internal sealed class LimitSpecCardTests
{
    private const long _KiB = 1L << 10;

    private const long _MiB = 1L << 20;

    private const long _GiB = 1L << 30;

    private const long _TiB = 1L << 40;

    #region Fixtures

    /// <summary>Creates the canonical <c>archive.maxEntrySize</c> limit declaration.</summary>
    private static LimitDefinition _EntrySize(bool allowOff = true, bool readOnly = false) => new(
        "archive.maxEntrySize",
        LimitUnits.Bytes,
        defaultValue: 128 * _MiB,
        minimum: _KiB,
        maximum: _TiB,
        LimitTestDefinitions.Texts(),
        allowOff: allowOff,
        readOnly: readOnly);

    /// <summary>Creates a composed frames unit matching the specification.</summary>
    private static TableUnit _FramesUnit() => new(
        "frames",
        "10 kframes",
        UnitWordSet.Of("frames").With("kframes", 1_000).With("Mframes", 1_000_000));

    /// <summary>Creates a non-off-allowed frames limit declaration.</summary>
    private static LimitDefinition _FramesLimit() => new(
        "capture.maxFrames",
        _FramesUnit(),
        defaultValue: 100_000,
        minimum: 1_000,
        maximum: 10_000_000_000L,
        LimitTestDefinitions.Texts(),
        allowOff: false);

    /// <summary>A custom percent unit implemented outside the library.</summary>
    private sealed class PercentUnit : ILimitUnit
    {
        public string Example => "50 %";

        public long SmallestMinimum => 0;

        public IReadOnlyList<string> ForbiddenKeySuffixes { get; } = ["Percent", "_percent"];

        public bool TryParse(ReadOnlySpan<char> text, long maximum, out long value, [NotNullWhen(
            false)] out string? problem)
        {
            value = 0;
            ReadOnlySpan<char> trimmed = text.Trim();
            if (!trimmed.EndsWith('%'))
            {
                problem = "expected a percentage such as 50 %";
                return false;
            }

            ReadOnlySpan<char> numberPart = trimmed[..^1].TrimEnd();
            if (!long.TryParse(numberPart, NumberStyles.None, CultureInfo.InvariantCulture, out long parsed))
            {
                problem = "expected a whole percentage such as 50 %";
                return false;
            }

            if (parsed > maximum)
            {
                problem = Invariant($"too large; the largest value is {maximum} %");
                return false;
            }

            value = parsed;
            problem = null;
            return true;
        }

        public string Format(long value) => Invariant($"{value} %");
    }

    #endregion

    #region Declaration and value cards

    [Test, Property("Card", "TEST-LIMIT-DECLARE-THREADS")]
    public async Task SharedDeclarationsParseAndFormatAcrossEightThreads()
    {
        LimitDefinition bytes = _EntrySize();
        LimitDefinition frames = _FramesLimit();
        LimitDefinition percent = new("net.maxRatio", new PercentUnit(), 50, 0, 100, LimitTestDefinitions.Texts());
        using ManualResetEventSlim start = new(false);

        Task[] workers = [.. Enumerable.Range(0, 8).Select(threadIndex => Task.Run(() =>
        {
            _ = threadIndex;
            start.Wait();
            for (int iteration = 0; iteration < 1_000; iteration++)
            {
                if (!bytes.TryParse("256 MiB", out LimitValue b, out _) || bytes.Format(b) != "256 MiB")
                {
                    throw new InvalidOperationException("Byte parse/format mismatch.");
                }

                if (!frames.TryParse("20 kframes", out LimitValue f, out _) || frames.Format(f) != "20 kframes")
                {
                    throw new InvalidOperationException("Frames parse/format mismatch.");
                }

                if (!percent.TryParse("50 %", out LimitValue p, out _) || percent.Format(p) != "50 %")
                {
                    throw new InvalidOperationException("Percent parse/format mismatch.");
                }
            }
        }))];

        start.Set();
        await Task.WhenAll(workers);
    }

    [Test, Property("Card", "TEST-LIMIT-KEY-LEGACY-REFUSED")]
    public async Task LegacyKeyDeclarationsStillEnforceGroupShapeRangeAndTextRules()
    {
        LimitTexts valid = LimitTestDefinitions.Texts();

        await Assert.That(() => LimitDefinition.FromLegacyKey("SomeIp.tp_max_buffered_bytes", LimitUnits.Bytes,
            64 * _MiB, _MiB, 16 * _GiB, valid)).Throws<ArgumentException>();
        await Assert.That(() => LimitDefinition.FromLegacyKey("tp_max_buffered_bytes", LimitUnits.Bytes,
            64 * _MiB, _MiB, 16 * _GiB, valid)).Throws<ArgumentException>();
        await Assert.That(() => LimitDefinition.FromLegacyKey("someip.tp_max_buffered_bytes", LimitUnits.Bytes,
            32 * _GiB, _MiB, 16 * _GiB, valid)).Throws<ArgumentException>();
        await Assert.That(() => LimitDefinition.FromLegacyKey("someip.tp_max_buffered_bytes", LimitUnits.Bytes,
            64 * _MiB, _MiB, 16 * _GiB, valid with { Title = "Period." })).Throws<ArgumentException>();
    }

    [Test, Property("Card", "TEST-LIMIT-RANGE")]
    public async Task InvalidRangesAndOutOfRangeDefaultsAreRefusedWithExactDetails()
    {
        ArgumentException negMin = Assert.Throws<ArgumentException>(() => LimitTestDefinitions.Bytes(minimum: -1));
        ArgumentException reversed = Assert.Throws<ArgumentException>(() => LimitTestDefinitions.Bytes(defaultValue: 10,
            minimum: 10, maximum: 5));
        ArgumentException zeroDur = Assert.Throws<ArgumentException>(() => LimitTestDefinitions.Duration(minimum: 0));
        ArgumentException highDefault = Assert.Throws<ArgumentException>(() => LimitTestDefinitions.Bytes(
            defaultValue: 2 * _TiB, minimum: _KiB, maximum: _TiB));

        await Assert.That(negMin.Message).Contains("the minimum is negative");
        await Assert.That(reversed.Message).Contains("the minimum is above the maximum");
        await Assert.That(zeroDur.Message).Contains("the minimum for this unit is at least 1");
        await Assert.That(highDefault.Message).Contains("the default is outside the range of the limit");
    }

    [Test, Property("Card", "TEST-LIMIT-VALUE-OFF")]
    public async Task LimitValueZeroUnsetActiveAndOffBehaveDistinctly()
    {
        LimitValue zero = LimitValue.Of(0);
        LimitValue unset = default;
        LimitValue oneKiB = LimitValue.Of(_KiB);
        LimitValue off = LimitValue.Off;

        await Assert.That(zero).IsEqualTo(unset);
        await Assert.That(zero.GetHashCode()).IsEqualTo(unset.GetHashCode());
        await Assert.That(1L > zero.Ceiling).IsTrue();
        await Assert.That(1L > unset.Ceiling).IsTrue();
        await Assert.That(zero.ToString()).IsEqualTo("0");
        await Assert.That(oneKiB.ToString()).IsEqualTo("1024");
        await Assert.That(_KiB + 1 > oneKiB.Ceiling).IsTrue();
        await Assert.That(off).IsEqualTo(LimitValue.Off);
        await Assert.That(off).IsNotEqualTo(zero);
        await Assert.That(off).IsNotEqualTo(oneKiB);
        await Assert.That(off.ToString()).IsEqualTo("off");
        await Assert.That(off.Ceiling).IsEqualTo(long.MaxValue);
        await Assert.That((_KiB + 1) > off.Ceiling).IsFalse();
        await Assert.That(() => off.Value).Throws<InvalidOperationException>();
    }

    [Test, Property("Card", "TEST-LIMIT-STORE-FORMS")]
    public async Task StoreFormsOmitKeyAndValidateShapeIndependentlyFromRange()
    {
        LimitDefinition bytes = _EntrySize();
        LimitDefinition frames = _FramesLimit();

        bool bytesRange = bytes.TryValidateRange(LimitValue.Of(512), out string? bytesRangeProblem);
        bool framesRange = frames.TryValidateRange(LimitValue.Off, out string? framesRangeProblem);
        bool shapeTwoTiB = bytes.TryParseShape("2 TiB", out LimitValue twoTiB, out string? shapeProblem);
        bool shapeEmpty = bytes.TryParseShape("", out _, out string? emptyProblem);
        bool shapeFramesOff = frames.TryParseShape("off", out _, out string? offProblem);

        await Assert.That(bytesRange).IsFalse();
        await Assert.That(bytesRangeProblem).IsEqualTo("allowed 1 KiB – 1 TiB, or off");
        await Assert.That(framesRange).IsFalse();
        await Assert.That(framesRangeProblem).IsEqualTo("off is not accepted; allowed 1 kframes – 10000 Mframes");
        await Assert.That(shapeTwoTiB).IsTrue();
        await Assert.That(shapeProblem).IsNull();
        await Assert.That(twoTiB).IsEqualTo(LimitValue.Of(2 * _TiB));
        await Assert.That(shapeEmpty).IsFalse();
        await Assert.That(emptyProblem).IsEqualTo("empty value; write a whole number such as 256 MiB, or off");
        await Assert.That(shapeFramesOff).IsFalse();
        await Assert.That(offProblem).IsEqualTo("off is not accepted for this limit; write a whole number such as 10 kframes");
    }

    #endregion

    #region Parsing, grammar, and cost cards

    [Test, Property("Card", "TEST-LIMIT-PARSE-REFUSED")]
    public async Task ParseRefusesDisallowedOffBlankNonTrimmedWhitespaceAndOutOfRange()
    {
        LimitDefinition bytes = _EntrySize();
        LimitDefinition frames = _FramesLimit();

        bool framesOff = frames.TryParse("off", out _, out string? framesOffProblem);
        bool framesBlank = frames.TryParse("   ", out _, out string? framesBlankProblem);
        bool bytesEmpty = bytes.TryParse("", out _, out string? bytesEmptyProblem);
        bool nbspLead = bytes.TryParse("\u00A0256 MiB", out _, out _);
        bool nbspTrail = bytes.TryParse("256 MiB\u00A0", out _, out _);
        bool formFeed = bytes.TryParse("\u000C256 MiB", out _, out _);
        bool outOfRange = bytes.TryParse("2 TiB", out _, out string? rangeProblem);

        await Assert.That(framesOff).IsFalse();
        await Assert.That(framesOffProblem)
            .IsEqualTo("capture.maxFrames: off is not accepted for this limit; write a whole number such as 10 kframes");
        await Assert.That(framesBlank).IsFalse();
        await Assert.That(framesBlankProblem)
            .IsEqualTo("capture.maxFrames: empty value; write a whole number such as 10 kframes");
        await Assert.That(bytesEmpty).IsFalse();
        await Assert.That(bytesEmptyProblem)
            .IsEqualTo("archive.maxEntrySize: empty value; write a whole number such as 256 MiB, or off");
        await Assert.That(nbspLead).IsFalse();
        await Assert.That(nbspTrail).IsFalse();
        await Assert.That(formFeed).IsFalse();
        await Assert.That(outOfRange).IsFalse();
        await Assert.That(rangeProblem).IsEqualTo("archive.maxEntrySize: allowed 1 KiB – 1 TiB, or off");
    }

    [Test, Property("Card", "TEST-LIMIT-PARSE-ANY-TEXT")]
    public async Task ParseHandlesTenThousandArbitraryStringsWithinMessageCap()
    {
        LimitDefinition bytes = _EntrySize();
        LimitDefinition duration = LimitTestDefinitions.Duration();
        LimitDefinition count = LimitTestDefinitions.Count();
        string[] tokens = ["0", "1", "9", "_", ".", ",", "e", "E", "x", "MiB", "MB", "s", " ", "\t", "\n", "\u001b", "\u202E", "\U0001F600", "off", "+", "-"];
        Random random = new(20260401);

        for (int index = 0; index < 10_000; index++)
        {
            int parts = random.Next(0, 8);
            string candidate = string.Concat(Enumerable.Range(0, parts).Select(_ => tokens[random.Next(tokens
                .Length)]));

            if (!bytes.TryParse(candidate, out _, out string? bytesProblem))
            {
                await Assert.That(bytesProblem!.Length).IsLessThanOrEqualTo(200);
            }

            if (!duration.TryParse(candidate, out _, out string? durationProblem))
            {
                await Assert.That(durationProblem!.Length).IsLessThanOrEqualTo(200);
            }

            if (!count.TryParse(candidate, out _, out string? countProblem))
            {
                await Assert.That(countProblem!.Length).IsLessThanOrEqualTo(200);
            }
        }
    }

    [Test, Property("Card", "TEST-LIMIT-GRAMMAR-ZEROS")]
    public async Task LeadingZerosAreRefusedWithCanonicalSuggestionsWhileOverflowAndMissingUnitWin()
    {
        LimitDefinition bytes = _EntrySize();
        LimitDefinition duration = LimitTestDefinitions.Duration();

        await Assert.That(bytes.TryParse("010", out _, out string? p1)).IsFalse();
        await Assert.That(p1).EndsWith("no leading zero; write 10");
        await Assert.That(bytes.TryParse("00", out _, out string? p2)).IsFalse();
        await Assert.That(p2).EndsWith("no leading zero; write 0");
        await Assert.That(bytes.TryParse("0_100", out _, out string? p3)).IsFalse();
        await Assert.That(p3).EndsWith("no leading zero; write 100");
        await Assert.That(bytes.TryParse("007 MiB", out _, out string? p4)).IsFalse();
        await Assert.That(p4).EndsWith("no leading zero; write 7 MiB");
        await Assert.That(bytes.TryParse("09_000_000 TiB", out _, out string? p5)).IsFalse();
        await Assert.That(p5).EndsWith("too large; the largest value is 1 TiB");
        await Assert.That(duration.TryParse("007 s", out _, out string? p6)).IsFalse();
        await Assert.That(p6).EndsWith("no leading zero; write 7 s");
        await Assert.That(duration.TryParse("090", out _, out string? p7)).IsFalse();
        await Assert.That(p7).EndsWith("add a unit: 90 s or 90 ms");
    }

    [Test, Property("Card", "TEST-LIMIT-GRAMMAR-SEPARATOR")]
    public async Task MisplacedSeparatorsBareDurationAndLineBreakBeforeWordAreRefused()
    {
        foreach (string bad in new[] { "1__000", "_1", "1_", "1_ MiB" })
        {
            bool parsed = LimitUnits.Bytes.TryParse(bad, long.MaxValue, out _, out string? sepProblem);
            await Assert.That(parsed).IsFalse();
            await Assert.That(sepProblem)
                .IsEqualTo("misplaced digit separator; use _ only between two digits, for example 1_000");
        }

        await Assert.That(LimitUnits.Duration.TryParse("90", long.MaxValue, out _, out string? bareProblem)).IsFalse();
        await Assert.That(bareProblem).IsEqualTo("add a unit: 90 s or 90 ms");
        await Assert.That(LimitUnits.Duration.TryParse("90\ns", long.MaxValue, out _, out string? nlProblem)).IsFalse();
        await Assert.That(nlProblem).IsEqualTo("unexpected text '\uFFFDs' after the value");
    }

    [Test, Property("Card", "TEST-LIMIT-REFUSAL-FRACTION")]
    public async Task FractionRefusalsSuggestExactSmallerUnitOrDedicatedWordlessMessage()
    {
        await Assert.That(LimitUnits.Bytes.TryParse("1.5 GiB", long.MaxValue, out _, out string? f1)).IsFalse();
        await Assert.That(f1).IsEqualTo("whole number expected; use 1536 MiB");
        await Assert.That(LimitUnits.Bytes.TryParse("0.5 KiB", long.MaxValue, out _, out string? f2)).IsFalse();
        await Assert.That(f2).IsEqualTo("whole number expected; use 512 B");
        await Assert.That(LimitUnits.Bytes.TryParse("1.3 B", long.MaxValue, out _, out string? f3)).IsFalse();
        await Assert.That(f3).IsEqualTo("whole number expected; write a whole number in a smaller unit");
        await Assert.That(LimitUnits.Bytes.TryParse("1.5 MB", long.MaxValue, out _, out string? f4)).IsFalse();
        await Assert.That(f4).Contains("express the full quantity as a whole number in a binary unit");
        await Assert.That(LimitUnits.Duration.TryParse("1.25 s", long.MaxValue, out _, out string? f5)).IsFalse();
        await Assert.That(f5).IsEqualTo("whole number expected; use 1250 ms");
        await Assert.That(LimitUnits.Bytes.TryParse("1.0000000000000000001 GiB", long.MaxValue, out _, out string? f6))
            .IsFalse();
        await Assert.That(f6).IsEqualTo("whole number expected; write a whole number in a smaller unit");
        await Assert.That(LimitUnits.Duration.TryParse("1.5", long.MaxValue, out _, out string? f7)).IsFalse();
        await Assert.That(f7).IsEqualTo("whole number with a unit expected, for example 90 s");
        await Assert.That(LimitUnits.Count.TryParse("1.5", long.MaxValue, out _, out string? f8)).IsFalse();
        await Assert.That(f8).IsEqualTo("whole number expected");
    }

    [Test, Property("Card", "TEST-LIMIT-PARSE-COST")]
    public async Task AcceptedParsesAllocateZeroBytesAndHugeFractionsFailBounded()
    {
        long smallest = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < 10_000; index++)
            {
                LimitUnits.Bytes.TryParse("256 MiB", long.MaxValue, out _, out _);
                LimitUnits.Duration.TryParse("90 s", long.MaxValue, out _, out _);
                LimitUnits.Count.TryParse("10_000", long.MaxValue, out _, out _);
            }

            long after = GC.GetAllocatedBytesForCurrentThread();
            smallest = Math.Min(smallest, after - before);
        }

        string hugeFraction = "1." + new string('5', 10_000) + " GiB";
        bool parsedHuge = LimitUnits.Bytes.TryParse(hugeFraction, long.MaxValue, out _, out string? hugeProblem);

        await Assert.That(smallest).IsEqualTo(0L);
        await Assert.That(parsedHuge).IsFalse();
        await Assert.That(hugeProblem).IsEqualTo("whole number expected; write a whole number in a smaller unit");
    }

    [Test, Property("Card", "TEST-LIMIT-FORMAT-ROUNDTRIP")]
    public async Task FormattedValuesRoundTripAcrossBoundariesAndTenThousandSamples()
    {
        TableUnit[] units = [LimitUnits.Bytes, LimitUnits.Duration, LimitUnits.Count];
        long[] edges = [0, 1, 1_023, 1_024, 1_025, long.MaxValue];
        Random random = new(424242);

        foreach (TableUnit unit in units)
        {
            foreach (long edge in edges)
            {
                string text = unit.Format(edge);
                await Assert.That(unit.TryParse(text, long.MaxValue, out long back, out _)).IsTrue();
                await Assert.That(back).IsEqualTo(edge);
            }

            for (int index = 0; index < 10_000; index++)
            {
                long sample = random.NextInt64(0, long.MaxValue);
                string text = unit.Format(sample);
                await Assert.That(unit.TryParse(text, long.MaxValue, out long back, out _)).IsTrue();
                await Assert.That(back).IsEqualTo(sample);
            }
        }

        LimitDefinition entrySize = _EntrySize();
        foreach (LimitValue value in new[]
        {
            LimitValue.Of(entrySize.Minimum),
            entrySize.DefaultValue,
            LimitValue.Of(entrySize.Maximum),
            LimitValue.Off,
        })
        {
            string formatted = entrySize.Format(value);
            await Assert.That(entrySize.TryParse(formatted, out LimitValue roundTripped, out _)).IsTrue();
            await Assert.That(roundTripped).IsEqualTo(value);
        }
    }

    #endregion

    #region Composition, live holder, hit, catalog, and scenario cards

    [Test, Property("Card", "TEST-LIMIT-UNIT-COMPOSE")]
    public async Task ComposedUnitsSupportDefaultsImmutabilityLaddersAndSingleWordHints()
    {
        UnitWordSet twoWords = UnitWordSet.Of("frames").With("kframes", 1_000);
        UnitWordSet threeWords = twoWords.With("Mframes", 1_000_000);
        TableUnit frames = new("frames", "10 kframes", threeWords);
        TableUnit bitRate = new("bit rates", "100 Mbit/s", UnitWordSet.Decimal("bit/s"), wordRequired: true);
        TableUnit extendedBytes = new("bytes", "256 MiB", UnitWordSet.Binary("B").With("PiB", 1L << 50));
        TableUnit percent = new("percents", "50 %", UnitWordSet.Of("%"), wordRequired: true);

        await Assert.That(twoWords.Words.Count).IsEqualTo(2);
        await Assert.That(threeWords.Words.Count).IsEqualTo(3);
        await Assert.That(frames.Name).IsEqualTo("frames");
        await Assert.That(frames.SmallestMinimum).IsEqualTo(0L);
        await Assert.That(frames.ForbiddenKeySuffixes.Count).IsEqualTo(0);
        await Assert.That(frames.TryParse("50", long.MaxValue, out long bareFrames, out _)).IsTrue();
        await Assert.That(bareFrames).IsEqualTo(50L);
        await Assert.That(frames.Format(50_000_000)).IsEqualTo("50 Mframes");
        await Assert.That(bitRate.TryParse("1500 Mbit/s", long.MaxValue, out long rate, out _)).IsTrue();
        await Assert.That(rate).IsEqualTo(1_500_000_000L);
        await Assert.That(bitRate.TryParse("1500 mbit/s", long.MaxValue, out long rateLower, out _)).IsTrue();
        await Assert.That(rateLower).IsEqualTo(rate);
        await Assert.That(bitRate.TryParse("1.5 Gbit/s", long.MaxValue, out _, out string? rateFrac)).IsFalse();
        await Assert.That(rateFrac).Contains("use 1500 Mbit/s");
        await Assert.That(extendedBytes.TryParse("5 MB", long.MaxValue, out _, out string? decRefusal)).IsFalse();
        await Assert.That(decRefusal).Contains("use 5 MiB");
        await Assert.That(percent.TryParse("50", long.MaxValue, out _, out string? pctMissing)).IsFalse();
        await Assert.That(pctMissing).IsEqualTo("add a unit: 50 %");
    }

    [Test, Property("Card", "TEST-LIMIT-UNIT-REFUSED")]
    public async Task BrokenUnitCompositionsAndNegativeUnitCallsAreRefused()
    {
        await Assert.That(() => UnitWordSet.Of("eframes")).Throws<ArgumentException>();
        await Assert.That(() => UnitWordSet.Of("k-frames")).Throws<ArgumentException>();
        await Assert.That(() => UnitWordSet.None.With("frames", 2)).Throws<ArgumentException>();
        await Assert.That(() => UnitWordSet.Of("frames").With("kframes", 1_000).With("mframes", 500))
            .Throws<ArgumentException>();
        await Assert.That(() => UnitWordSet.Of("frames").With("Frames", 1_000)).Throws<ArgumentException>();
        await Assert.That(() => UnitWordSet.Binary("B").With("tb", 1L << 50)).Throws<ArgumentException>();
        await Assert.That(() => new TableUnit("counts", "1", UnitWordSet.None, smallestMinimum: -1))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new TableUnit("bad\u2028unit", "1", UnitWordSet.None)).Throws<ArgumentException>();
        await Assert.That(() => new TableUnit("counts", "1", UnitWordSet.None, wordRequired: true))
            .Throws<ArgumentException>();
        await Assert.That(() => new TableUnit("counts", "1", UnitWordSet.None, forbiddenKeySuffixes: [""]))
            .Throws<ArgumentException>();
        await Assert.That(() => new TableUnit("counts", "1", UnitWordSet.None, forbiddenKeySuffixes: ["max-x"]))
            .Throws<ArgumentException>();
        await Assert.That(() => new TableUnit("frames", "5 parsecs", _FramesUnit() is not null
            ? UnitWordSet.Of("frames")
            : UnitWordSet.None))
            .Throws<ArgumentException>();
        await Assert.That(() => new TableUnit("durations", "0 ms", UnitWordSet.Of("ms"), wordRequired: true,
            smallestMinimum: 1)).Throws<ArgumentException>();
        await Assert.That(() => new TableUnit("counts", " 10 ", UnitWordSet.None)).Throws<ArgumentException>();
        await Assert.That(() => new TableUnit("counts", "10\n", UnitWordSet.None)).Throws<ArgumentException>();
        await Assert.That(() => LimitUnits.Bytes.TryParse("10 B", -1, out _, out _))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => LimitUnits.Bytes.Format(-1)).Throws<ArgumentOutOfRangeException>();
    }

    [Test, Property("Card", "TEST-LIMIT-LIVE-SPLIT")]
    public async Task LiveOwnersAreIndependentAndReadSideSurvivesOwnerRelease()
    {
        LimitDefinition definition = _EntrySize();
        Limit readOne = _CreateSetAndReleaseWriter(definition, LimitValue.Of(256 * _MiB));
        LimitWriter writerTwo = new(definition);

        await Assert.That(readOne.Ceiling).IsEqualTo(256 * _MiB);
        await Assert.That(writerTwo.Limit.Ceiling).IsEqualTo(128 * _MiB);
    }

    /// <summary>Creates a writer, sets a value, and returns only the read side so the writer goes out of
    /// scope.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Limit _CreateSetAndReleaseWriter(LimitDefinition definition, LimitValue value)
    {
        LimitWriter writer = new(definition);
        writer.TrySet(value, out _);
        return writer.Limit;
    }

    [Test, Property("Card", "TEST-LIMIT-WRITE-CONCURRENT")]
    public async Task ConcurrentWritersKeepOnlyPublishedValuesWithoutTearing()
    {
        LimitDefinition definition = _EntrySize();
        LimitWriter writer = new(definition);
        LimitValue[] candidates =
        [
            LimitValue.Of(_KiB),
            LimitValue.Of((8 * _GiB) + (2 * _KiB)),
            LimitValue.Of((16 * _GiB) + (3 * _KiB)),
            LimitValue.Off,
        ];
        using ManualResetEventSlim start = new(false);
        using CancellationTokenSource done = new();

        Task[] writers = [.. Enumerable.Range(0, 4).Select(threadIndex => Task.Run(() =>
        {
            start.Wait();
            LimitValue target = candidates[threadIndex];
            for (int iteration = 0; iteration < 50_000; iteration++)
            {
                writer.TrySet(target, out _);
            }
        }))];

        Task<long> reader = Task.Run(() =>
        {
            start.Wait();
            long invalid = 0;
            while (!done.IsCancellationRequested)
            {
                LimitValue observed = writer.Limit.Value;
                bool ok = observed == definition.DefaultValue
                    || observed == candidates[0]
                    || observed == candidates[1]
                    || observed == candidates[2]
                    || observed == candidates[3];
                if (!ok)
                {
                    invalid++;
                }
            }

            return invalid;
        });

        start.Set();
        await Task.WhenAll(writers);
        done.Cancel();
        long invalidReads = await reader;

        await Assert.That(invalidReads).IsEqualTo(0L);
        await Assert.That(candidates).Contains(writer.Limit.Value);
    }

    [Test, Property("Card", "TEST-LIMIT-HIT-CAPTURED")]
    public async Task HitMessageUsesCapturedEffectiveValueEvenAfterLiveChange()
    {
        LimitDefinition definition = _EntrySize();
        LimitWriter writer = new(definition);

        LimitValue captured = writer.Limit.Value;
        writer.TrySet(LimitValue.Off, out _);
        string sentence = definition.HitMessage(
            "Entry is 300 MiB",
            captured,
            "Change it with app set archive.maxEntrySize <value>.");

        await Assert.That(sentence).Contains("Limit: 128 MiB");
        await Assert.That(writer.Limit.Ceiling).IsEqualTo(long.MaxValue);
    }

    [Test, Property("Card", "TEST-LIMIT-CATALOG")]
    public async Task CatalogCheckReportsOrderedCaseSensitiveDuplicateProblems()
    {
        LimitDefinition[] definitions =
        [
            LimitTestDefinitions.Count(key: "a.maxItems"),
            LimitTestDefinitions.Count(key: "b.y"),
            LimitTestDefinitions.Count(key: "a.maxItems"),
            LimitTestDefinitions.Count(key: "b.y"),
            LimitTestDefinitions.Count(key: "a.maxItems"),
            LimitTestDefinitions.Count(key: "a.maxitems"),
        ];

        IReadOnlyList<LimitCatalogProblem> problems = LimitCatalog.Check(definitions);

        await Assert.That(problems.Count).IsEqualTo(2);
        await Assert.That(problems[0].Key).IsEqualTo("a.maxItems");
        await Assert.That(problems[0].Message).IsEqualTo("The key 'a.maxItems' appears 3 times; a key names one limit.");
        await Assert.That(problems[1].Key).IsEqualTo("b.y");
        await Assert.That(problems[1].Message).IsEqualTo("The key 'b.y' appears twice; a key names one limit.");
    }

    [Test, Property("Card", "TEST-LIMIT-NO-MACHINE")]
    public async Task LimitsLibrarySourceContainsNoMachineOrEnvironmentQueries()
    {
        string repoRoot = _FindRepoRoot();
        string limitsDir = Path.Combine(repoRoot, "NetworkInspector.Limits");
        string[] forbidden =
        [
            "ProcessorCount",
            "GetGCMemoryInfo",
            "GetEnvironmentVariable",
            "GetEnvironmentVariables",
            "TotalAvailableMemoryBytes",
        ];

        string objSegment = Invariant($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}");
        string binSegment = Invariant($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");
        foreach (string file in Directory.EnumerateFiles(limitsDir, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains(objSegment, StringComparison.Ordinal)
                || file.Contains(binSegment, StringComparison.Ordinal))
            {
                continue;
            }

            string content = await File.ReadAllTextAsync(file);
            foreach (string token in forbidden)
            {
                await Assert.That(content.Contains(token, StringComparison.Ordinal)).IsFalse();
            }
        }

        LimitDefinition entrySize = _EntrySize();
        await Assert.That(entrySize.Format(entrySize.DefaultValue)).IsEqualTo("128 MiB");
    }

    [Test, Property("Card", "TEST-LIMIT-SCENARIO-DECLARE")]
    public async Task ScenarioComponentPublishesAndChecksCatalogOfThreeLimits()
    {
        LimitDefinition bytes = _EntrySize();
        LimitDefinition duration = LimitTestDefinitions.Duration(key: "net.readTimeout");
        LimitDefinition frames = _FramesLimit();

        await Assert.That(LimitCatalog.Check([bytes, duration, frames]).Count).IsEqualTo(0);
        await Assert.That(LimitCatalog.Check([bytes, duration, frames, bytes]).Count).IsEqualTo(1);
    }

    [Test, Property("Card", "TEST-LIMIT-SCENARIO-USER-VALUE")]
    public async Task ScenarioStoreParsesFormatsAndPreservesRefusalsForUserText()
    {
        LimitDefinition entrySize = _EntrySize();

        await Assert.That(entrySize.TryParseShape("256 MiB", out LimitValue chosen, out _)).IsTrue();
        await Assert.That(entrySize.Format(chosen)).IsEqualTo("256 MiB");
        await Assert.That(entrySize.TryParseShape("256 MB", out _, out string? bad)).IsFalse();
        await Assert.That(bad).Contains("use 256 MiB");
        await Assert.That(entrySize.TryParseShape("off", out LimitValue off, out _)).IsTrue();
        await Assert.That(entrySize.Format(off)).IsEqualTo("off");
    }

    [Test, Property("Card", "TEST-LIMIT-SCENARIO-ENFORCE")]
    public async Task ScenarioEnforcerReadsLiveLimitAndFormatsHitSentence()
    {
        LimitDefinition entrySize = _EntrySize();
        LimitWriter store = new(entrySize);
        Limit enforcer = store.Limit;

        bool firstPasses = (100 * _MiB) <= enforcer.Ceiling;
        LimitValue captured = enforcer.Value;
        bool secondPasses = (300 * _MiB) <= captured.Ceiling;
        string hit = entrySize.HitMessage("Entry is 300 MiB", captured, "Change it with app set archive.maxEntrySize <value>.");

        store.TrySet(LimitValue.Off, out _);
        bool afterOffPasses = (300 * _MiB) <= enforcer.Ceiling;

        await Assert.That(firstPasses).IsTrue();
        await Assert.That(secondPasses).IsFalse();
        await Assert.That(hit).Contains("Limit: 128 MiB (setting archive.maxEntrySize)");
        await Assert.That(afterOffPasses).IsTrue();
    }

    [Test, Property("Card", "TEST-LIMIT-SCENARIO-UNIT")]
    public async Task ScenarioComposedAndCustomUnitsBehaveLikeReadyUnits()
    {
        LimitDefinition frames = _FramesLimit();
        LimitDefinition percent = new("net.maxRatio", new PercentUnit(), 50, 0, 100, LimitTestDefinitions.Texts());

        await Assert.That(frames.TryParse("20 kframes", out LimitValue framesValue, out _)).IsTrue();
        await Assert.That(framesValue).IsEqualTo(LimitValue.Of(20_000));
        await Assert.That(frames.Format(framesValue)).IsEqualTo("20 kframes");
        await Assert.That(percent.TryParse("50 %", out LimitValue pctValue, out _)).IsTrue();
        await Assert.That(pctValue).IsEqualTo(LimitValue.Of(50));
        await Assert.That(percent.Format(pctValue)).IsEqualTo("50 %");
    }

    /// <summary>Walks upward from the test binary folder until <c>NetworkInspector.slnx</c> is found.</summary>
    private static string _FindRepoRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "NetworkInspector.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Repository root containing NetworkInspector.slnx was not found.");
    }

    #endregion
}
