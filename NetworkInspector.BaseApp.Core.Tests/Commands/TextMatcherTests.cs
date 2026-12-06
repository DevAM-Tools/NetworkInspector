// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The shared filter matcher: the four modes, case, absent texts, pattern characters as text in the literal
/// modes, the
/// limit <c>ui.filterPatternSize</c>, the display bound of the literal modes, refused patterns, and the mode names of
/// agents.</summary>
internal sealed class TextMatcherTests
{
    #region Modes

    [Test, Property("Card", "TEST-UI-PAGE-FILTER-MATCH")]
    [Arguments(TextMatchMode.Contains)]
    [Arguments(TextMatchMode.StartsWith)]
    [Arguments(TextMatchMode.EndsWith)]
    [Arguments(TextMatchMode.Pattern)]
    public async Task AnEmptyTextMatchesEveryEntryInEachMode(TextMatchMode mode)
    {
        bool created = TextMatcher.TryCreate(string.Empty, mode, _DefaultLimit(), out TextMatcher? matcher,
            out string? problem);

        await Assert.That(created).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(matcher!.Matches("Disk full")).IsTrue();
        await Assert.That(matcher.Matches(string.Empty)).IsTrue();
    }

    [Test, Property("Card", "TEST-UI-PAGE-FILTER-MATCH")]
    [Arguments(TextMatchMode.Contains, "Disk full", "DISK", true)]
    [Arguments(TextMatchMode.Contains, "Disk full", "lost", false)]
    [Arguments(TextMatchMode.Contains, "error 42", ".*", false)]
    [Arguments(TextMatchMode.Contains, "a .* b", ".*", true)]
    [Arguments(TextMatchMode.Contains, "Straße", "STRASSE", false)]
    [Arguments(TextMatchMode.StartsWith, "Port 5100 is taken", "port", true)]
    [Arguments(TextMatchMode.StartsWith, "The port 5100 is taken", "port", false)]
    [Arguments(TextMatchMode.StartsWith, "error 42", ".*", false)]
    [Arguments(TextMatchMode.StartsWith, ".* first", ".*", true)]
    [Arguments(TextMatchMode.EndsWith, "Sample Application uses 5101", "5101", true)]
    [Arguments(TextMatchMode.EndsWith, "5101 is used", "5101", false)]
    [Arguments(TextMatchMode.EndsWith, "error 42", ".*", false)]
    [Arguments(TextMatchMode.EndsWith, "last .*", ".*", true)]
    public async Task LiteralModesIgnoreCaseOrdinallyAndTreatPatternCharactersAsText(TextMatchMode mode, string value,
        string text, bool expected)
    {
        TextMatcher matcher = _Create(text, mode);

        bool matches = matcher.Matches(value);

        await Assert.That(matches).IsEqualTo(expected);
    }

    [Test, Property("Card", "TEST-UI-PAGE-FILTER-MATCH")]
    [Arguments("Port 5100 is taken; Sample Application uses 5101", true)]
    [Arguments("PORT 7 IS TAKEN", true)]
    [Arguments("The port 5100 is taken", false)]
    [Arguments("Port is taken", false)]
    public async Task PatternIgnoresCase(string value, bool expected)
    {
        TextMatcher matcher = _Create(@"^port \d+ is taken", TextMatchMode.Pattern);

        bool matches = matcher.Matches(value);

        await Assert.That(matches).IsEqualTo(expected);
    }

    [Test, Property("Card", "TEST-UI-PAGE-FILTER-MATCH")]
    [Arguments(TextMatchMode.Contains, "a")]
    [Arguments(TextMatchMode.StartsWith, "a")]
    [Arguments(TextMatchMode.EndsWith, "a")]
    [Arguments(TextMatchMode.Pattern, "a")]
    [Arguments(TextMatchMode.Contains, "")]
    [Arguments(TextMatchMode.Pattern, "")]
    public async Task AMissingTextOfAnEntryNeverMatches(TextMatchMode mode, string text)
    {
        TextMatcher matcher = _Create(text, mode);

        bool matches = matcher.Matches(null);

        await Assert.That(matches).IsFalse();
    }

    #endregion

    #region Pattern limit

    [Test, Property("Card", "TEST-UI-PAGE-FILTER-MATCH")]
    public async Task APatternAtTheDefaultLimitIsAcceptedAndOneAboveIsRefusedWithTheHitSentence()
    {
        Limit limit = _DefaultLimit();

        bool atLimit = TextMatcher.TryCreate(new string('a', 1_024), TextMatchMode.Pattern, limit,
            out TextMatcher? matcher, out string? atProblem);
        bool above = TextMatcher.TryCreate(new string('a', 1_025), TextMatchMode.Pattern, limit, out TextMatcher? none,
            out string? problem);

        await Assert.That(atLimit).IsTrue();
        await Assert.That(atProblem).IsNull();
        await Assert.That(matcher!.Matches(new string('A', 1_024))).IsTrue();
        await Assert.That(above).IsFalse();
        await Assert.That(none).IsNull();
        await Assert.That(problem).IsEqualTo("The pattern holds 1025 characters. Limit: 1024 (setting ui.filterPatternSize). Change it on the "
            + "Settings page, with the command settings.set, or for one run with --set ui.filterPatternSize=<value>.");
    }

    [Test, Property("Card", "TEST-UI-PAGE-FILTER-MATCH")]
    public async Task APatternAtASetLimitIsAcceptedAndOneAboveIsRefused()
    {
        Limit limit = TestLimits.Live(BaseAppLimits.UiFilterPatternSize, "16");

        bool atLimit = TextMatcher.TryCreate(new string('a', 16), TextMatchMode.Pattern, limit, out _, out _);
        bool above = TextMatcher.TryCreate(new string('a', 17), TextMatchMode.Pattern, limit, out _,
            out string? problem);

        await Assert.That(atLimit).IsTrue();
        await Assert.That(above).IsFalse();
        await Assert.That(problem).StartsWith("The pattern holds 17 characters. Limit: 16 (setting ui.filterPatternSize).");
    }

    [Test, Property("Card", "TEST-UI-PAGE-FILTER-MATCH")]
    public async Task APatternOfAnySizeIsAcceptedWhenTheLimitIsOff()
    {
        Limit limit = TestLimits.Live(BaseAppLimits.UiFilterPatternSize, "off");

        bool created = TextMatcher.TryCreate(new string('a', 4_096), TextMatchMode.Pattern, limit,
            out TextMatcher? matcher, out string? problem);

        await Assert.That(created).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(matcher!.Matches(new string('a', 4_096))).IsTrue();
    }

    [Test]
    [Arguments(TextMatchMode.Contains)]
    [Arguments(TextMatchMode.StartsWith)]
    [Arguments(TextMatchMode.EndsWith)]
    public async Task TheLiteralModesKeepTheDisplayBoundAndIgnoreThePatternLimit(TextMatchMode mode)
    {
        Limit limit = TestLimits.Live(BaseAppLimits.UiFilterPatternSize, "16");

        bool atBound = TextMatcher.TryCreate(new string('a', TextMatcher.MaxTextLength), mode, limit,
            out TextMatcher? matcher, out _);
        bool above = TextMatcher.TryCreate(new string('a', TextMatcher.MaxTextLength + 1), mode, limit, out _,
            out string? problem);

        await Assert.That(atBound).IsTrue();
        await Assert.That(matcher!.Mode).IsEqualTo(mode);
        await Assert.That(matcher.Text.Length).IsEqualTo(1_000);
        await Assert.That(above).IsFalse();
        await Assert.That(problem).IsEqualTo("The parameter text holds 1001 characters; the most is 1000.");
    }

    #endregion

    #region Refused patterns and guards

    [Test]
    [Arguments("(")]
    [Arguments("[a-")]
    [Arguments("a{2,1}")]
    public async Task AnInvalidPatternIsNamedWithTheReasonOfTheParser(string text)
    {
        bool created = TextMatcher.TryCreate(text, TextMatchMode.Pattern, _DefaultLimit(), out TextMatcher? matcher,
            out string? problem);

        await Assert.That(created).IsFalse();
        await Assert.That(matcher).IsNull();
        await Assert.That(problem).StartsWith("The pattern is not valid: ");
        await Assert.That(problem!.Length).IsGreaterThan("The pattern is not valid: ".Length);
    }

    [Test]
    [Arguments("(?=port)")]
    [Arguments("(?<!x)port")]
    [Arguments(@"(a)\1")]
    [Arguments("(?>a+)b")]
    public async Task ABacktrackingConstructIsNamedAsUnsupported(string text)
    {
        bool created = TextMatcher.TryCreate(text, TextMatchMode.Pattern, _DefaultLimit(), out _, out string? problem);

        await Assert.That(created).IsFalse();
        await Assert.That(problem).IsEqualTo("The pattern uses a construct this filter does not support (backreferences, lookarounds, atomic groups).");
    }

    [Test]
    public async Task TryCreateRefusesNullArgumentsAndAnUndefinedMode()
    {
        Limit limit = _DefaultLimit();

        await Assert.That(() => TextMatcher.TryCreate(null!, TextMatchMode.Contains, limit, out _, out _))
            .Throws<ArgumentNullException>();
        await Assert.That(() => TextMatcher.TryCreate("a", TextMatchMode.Contains, null!, out _, out _))
            .Throws<ArgumentNullException>();
        await Assert.That(() => TextMatcher.TryCreate("a", (TextMatchMode)4, limit, out _, out _))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => TextMatcher.TryCreate("a", (TextMatchMode)(-1), limit, out _, out _))
            .Throws<ArgumentOutOfRangeException>();
    }

    #endregion

    #region Mode names

    [Test]
    [Arguments("contains", TextMatchMode.Contains)]
    [Arguments("startsWith", TextMatchMode.StartsWith)]
    [Arguments("endsWith", TextMatchMode.EndsWith)]
    [Arguments("pattern", TextMatchMode.Pattern)]
    [Arguments("PATTERN", TextMatchMode.Pattern)]
    [Arguments("startswith", TextMatchMode.StartsWith)]
    public async Task TryParseModeReadsTheFourNamesIgnoringCase(string value, TextMatchMode expected)
    {
        bool parsed = TextMatcher.TryParseMode(value, out TextMatchMode mode);

        await Assert.That(parsed).IsTrue();
        await Assert.That(mode).IsEqualTo(expected);
    }

    [Test]
    public async Task TryParseModeTakesNullAsContainsAndRefusesOtherTexts()
    {
        bool absent = TextMatcher.TryParseMode(null, out TextMatchMode absentMode);
        bool empty = TextMatcher.TryParseMode(string.Empty, out TextMatchMode emptyMode);
        bool regex = TextMatcher.TryParseMode("regex", out TextMatchMode regexMode);
        bool padded = TextMatcher.TryParseMode(" pattern", out _);

        await Assert.That(absent).IsTrue();
        await Assert.That(absentMode).IsEqualTo(TextMatchMode.Contains);
        await Assert.That(empty).IsFalse();
        await Assert.That(emptyMode).IsEqualTo(TextMatchMode.Contains);
        await Assert.That(regex).IsFalse();
        await Assert.That(regexMode).IsEqualTo(TextMatchMode.Contains);
        await Assert.That(padded).IsFalse();
    }

    [Test]
    public async Task EveryModeHasItsAgentName()
    {
        string[] names = [.. Enum.GetValues<TextMatchMode>().Select(TextMatcher.NameOf)];

        await Assert.That(names).IsEquivalentTo(["contains", "startsWith", "endsWith", "pattern"], CollectionOrdering.Matching);
        await Assert.That(TextMatcher.ModeNames).IsEqualTo("contains, startsWith, endsWith, pattern");
    }

    #endregion

    #region Thread safety

    [Test]
    public async Task OneMatcherAnswersTheSameOnConcurrentThreads()
    {
        TextMatcher matcher = _Create(@"^port \d+", TextMatchMode.Pattern);
        string[] values = ["Port 5100 is taken", "the port 5100", "PORT 1", "port x"];
        bool[] expected = [true, false, true, false];
        int wrong = 0;

        // Four threads share the one matcher, as the page refresh and an agent read do.
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            for (int round = 0; round < 500; round++)
            {
                for (int index = 0; index < values.Length; index++)
                {
                    if (matcher.Matches(values[index]) != expected[index])
                    {
                        _ = Interlocked.Increment(ref wrong);
                    }
                }
            }
        })));

        await Assert.That(wrong).IsEqualTo(0);
    }

    #endregion

    /// <summary>The live <c>ui.filterPatternSize</c> at its default.</summary>
    /// <returns>The holder.</returns>
    private static Limit _DefaultLimit() => TestLimits.Live(BaseAppLimits.UiFilterPatternSize);

    /// <summary>A matcher the test expects to be accepted, at the default limit.</summary>
    /// <param name="text">The filter text.</param>
    /// <param name="mode">The mode.</param>
    /// <returns>The matcher.</returns>
    /// <exception cref="InvalidOperationException">The matcher was refused.</exception>
    private static TextMatcher _Create(string text, TextMatchMode mode) =>
        TextMatcher.TryCreate(text, mode, _DefaultLimit(), out TextMatcher? matcher, out string? problem)
            ? matcher
            : throw new InvalidOperationException(problem);
}
