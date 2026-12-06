// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The filter bar without a browser: the filter state (empty, pressed values, mode and matcher), a chip press
/// in a multiple
/// and a single-choice facet, the state of a text and mode with its problem, the field's bound per mode, the mode names
/// and words, the
/// stored form and its restore filter (unknown facet, unknown value, mode, long text, long pattern, unreadable text),
/// the check of the
/// page's facets, and the chip cap (20, 21, equal counts, pressed choices beyond the cap). The static render is
/// <see cref="NarrowBarRenderTests"/>.</summary>
/// <remarks>Host effect: Contained (in-process values only).</remarks>
public sealed class NarrowBarTests
{
    #region Facets of the tests

    /// <summary>A multiple-choice facet of three types with counts.</summary>
    private static readonly NarrowFacet _Types = new("type", "Type",
        [new NarrowChoice("error", "Error", 3), new NarrowChoice("warning", "Warning", 2), new NarrowChoice("info", "Info", 4)]);

    /// <summary>A single-choice facet of two instances.</summary>
    private static readonly NarrowFacet _Instances = new("instance", "Instance",
        [new NarrowChoice("counter:1", "1 Front door", 1), new NarrowChoice("counter:2", "2 Back door", 0)], Multiple: false);

    /// <summary>Both facets.</summary>
    private static readonly NarrowFacet[] _Both = [_Types, _Instances];

    /// <summary>A state with pressed values.</summary>
    /// <param name="text">The text.</param>
    /// <param name="picked">Facet id and its pressed values.</param>
    /// <returns>The state.</returns>
    private static NarrowState _State(string text, params (string Facet, string[] Values)[] picked)
    {
        Dictionary<string, IReadOnlySet<string>> map = new(StringComparer.Ordinal);
        foreach ((string facet, string[] values) in picked)
        {
            map[facet] = new HashSet<string>(values, StringComparer.Ordinal);
        }

        return TestMatchers.State(text, map);
    }

    /// <summary>The pressed values of a facet in a stable order, empty when the facet is absent.</summary>
    /// <param name="state">The state.</param>
    /// <param name="facet">The facet id.</param>
    /// <returns>The values, sorted.</returns>
    private static string[] _Pressed(NarrowState state, string facet) => state.Picked.TryGetValue(facet,
        out IReadOnlySet<string>? values)
        ? [.. values.Order(StringComparer.Ordinal)]
        : [];

    /// <summary>Restores a stored text at the default pattern limit.</summary>
    /// <param name="json">The stored text.</param>
    /// <param name="facets">The facets of the bar.</param>
    /// <returns>The restored state.</returns>
    private static NarrowState _Restore(string? json, IReadOnlyList<NarrowFacet> facets) =>
        NarrowBar.Restore(json, facets, TestMatchers.PatternSize, out _);

    #endregion

    #region Narrowing state

    [Test]
    public async Task TheEmptyStateNarrowsNothing()
    {
        await Assert.That(NarrowState.Empty.IsEmpty).IsTrue();
        await Assert.That(NarrowState.Empty.Text).IsEmpty();
        await Assert.That(NarrowState.Empty.Picked).IsEmpty();
    }

    [Test]
    public async Task ATextOrAPressedValueNarrowsAndAnEmptyFacetDoesNot()
    {
        bool text = _State("plugin").IsEmpty;
        bool value = _State(string.Empty, ("type", ["error"])).IsEmpty;
        bool emptyFacet = _State(string.Empty, ("type", [])).IsEmpty;

        await Assert.That(text).IsFalse();
        await Assert.That(value).IsFalse();
        await Assert.That(emptyFacet).IsTrue();
    }

    [Test]
    public async Task HasNamesOnlyAPressedValueOfThatFacet()
    {
        NarrowState state = _State(string.Empty, ("type", ["error"]));

        await Assert.That(state.Has("type", "error")).IsTrue();
        await Assert.That(state.Has("type", "Error")).IsFalse();
        await Assert.That(state.Has("type", "warning")).IsFalse();
        await Assert.That(state.Has("instance", "error")).IsFalse();
    }

    [Test]
    public async Task AStateRefusesNullParts()
    {
        await Assert.That(static () => new NarrowState(null!, FrozenDictionary<string, IReadOnlySet<string>>.Empty,
            TextMatchMode.Contains, null))
            .Throws<ArgumentNullException>();
        await Assert.That(static () => new NarrowState(string.Empty, null!, TextMatchMode.Contains, null))
            .Throws<ArgumentNullException>();
        await Assert.That(static () => NarrowState.Empty.Has(null!, "x")).Throws<ArgumentNullException>();
        await Assert.That(static () => NarrowState.Empty.Has("type", null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AStateRefusesAnUndefinedModeAndAMatcherOfAnotherTextOrMode()
    {
        FrozenDictionary<string, IReadOnlySet<string>> none = FrozenDictionary<string, IReadOnlySet<string>>.Empty;
        TextMatcher disk = TestMatchers.Of("disk")!;

        await Assert.That(() => new NarrowState("disk", none, (TextMatchMode)4, null))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new NarrowState("Disk", none, TextMatchMode.Contains, disk)).Throws<ArgumentException>();
        await Assert.That(() => new NarrowState("disk", none, TextMatchMode.StartsWith, disk)).Throws<ArgumentException>();
        await Assert.That(() => new NarrowState(string.Empty, none, TextMatchMode.Contains, TestMatchers.Of("x")))
            .Throws<ArgumentException>();
        await Assert.That(new NarrowState("disk", none, TextMatchMode.Contains, disk).Matcher).IsSameReferenceAs(disk);
        await Assert.That(new NarrowState("disk", none, TextMatchMode.Contains, null).IsEmpty).IsFalse();
        await Assert.That(new NarrowState(string.Empty, none, TextMatchMode.Pattern, null).IsEmpty).IsTrue();
    }

    #endregion

    #region Text, mode, and matcher

    [Test]
    public async Task TheStateOfATextBuildsItsMatcherOnceAndAnEmptyTextNone()
    {
        NarrowState empty = NarrowBar.StateOf(string.Empty, NarrowState.Empty.Picked, TextMatchMode.Pattern,
            TestMatchers.PatternSize, out string? none);
        NarrowState port = NarrowBar.StateOf("^port", NarrowState.Empty.Picked, TextMatchMode.Pattern, TestMatchers
            .PatternSize, out string? fine);

        await Assert.That(empty.Matcher).IsNull();
        await Assert.That(none).IsNull();
        await Assert.That(port.Matcher!.Mode).IsEqualTo(TextMatchMode.Pattern);
        await Assert.That(port.Matcher.Matches("Port 5100 is taken")).IsTrue();
        await Assert.That(fine).IsNull();
    }

    [Test]
    public async Task AnInvalidPatternATooLongOneAndATooLongTextHaveNoMatcherAndAProblem()
    {
        string tooLong = new('a', 1_025);

        NarrowState invalid = NarrowBar.StateOf("(", NarrowState.Empty.Picked, TextMatchMode.Pattern, TestMatchers
            .PatternSize, out string? parse);
        NarrowState longPattern = NarrowBar.StateOf(tooLong, NarrowState.Empty.Picked, TextMatchMode.Pattern,
            TestMatchers.PatternSize, out string? hit);
        NarrowState longText = NarrowBar.StateOf(new string('a', 1_001), NarrowState.Empty.Picked, TextMatchMode
            .Contains, TestMatchers.PatternSize,
            out string? length);
        _ = TextMatcher.TryCreate(tooLong, TextMatchMode.Pattern, TestMatchers.PatternSize, out _,
            out string? expectedHit);

        await Assert.That(invalid.Matcher).IsNull();
        await Assert.That(invalid.Text).IsEqualTo("(");
        await Assert.That(parse).StartsWith("The pattern is not valid: ");
        await Assert.That(longPattern.Matcher).IsNull();
        await Assert.That(hit).IsEqualTo(expectedHit);
        await Assert.That(hit).Contains("ui.filterPatternSize");
        await Assert.That(longText.Matcher).IsNull();
        await Assert.That(length).IsNotNull();
        await Assert.That(length).Contains("text");
    }

    [Test]
    public async Task TheStateOfATextRefusesNullParts()
    {
        await Assert.That(static () => NarrowBar.StateOf(null!, NarrowState.Empty.Picked, TextMatchMode.Contains,
            TestMatchers.PatternSize, out _))
            .Throws<ArgumentNullException>();
        await Assert.That(static () => NarrowBar.StateOf("a", NarrowState.Empty.Picked, TextMatchMode.Contains, null!,
            out _))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TheFieldsBoundIsAThousandInTheLiteralModesAndOnePastTheLimitForAPattern()
    {
        Limit low = Agents.TestLimits.Set(BaseAppLimits.UiFilterPatternSize, "16").Limit;
        Limit off = Agents.TestLimits.Set(BaseAppLimits.UiFilterPatternSize, "off").Limit;

        await Assert.That(NarrowBar.BoundOf(TextMatchMode.Contains, TestMatchers.PatternSize)).IsEqualTo(1_000L);
        await Assert.That(NarrowBar.BoundOf(TextMatchMode.StartsWith, off)).IsEqualTo(1_000L);
        await Assert.That(NarrowBar.BoundOf(TextMatchMode.EndsWith, low)).IsEqualTo(1_000L);
        await Assert.That(NarrowBar.BoundOf(TextMatchMode.Pattern, TestMatchers.PatternSize)).IsEqualTo(1_025L);
        await Assert.That(NarrowBar.BoundOf(TextMatchMode.Pattern, low)).IsEqualTo(17L);
        await Assert.That(NarrowBar.BoundOf(TextMatchMode.Pattern, off)).IsNull();
        await Assert.That(static () => NarrowBar.BoundOf(TextMatchMode.Pattern, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task EachModeHasItsAgentNameAndItsWordInBothLanguages()
    {
        TextMatchMode[] modes = [TextMatchMode.Contains, TextMatchMode.StartsWith, TextMatchMode.EndsWith, TextMatchMode
            .Pattern];
        BaseTexts english = new();
        BaseTexts german = new BaseTextsGerman();

        string[] names = [.. modes.Select(NarrowBar.ModeName)];
        string[] englishWords = [.. modes.Select(mode => NarrowBar.ModeWord(english, mode))];
        string[] germanWords = [.. modes.Select(mode => NarrowBar.ModeWord(german, mode))];
        bool[] parsed = new bool[names.Length];
        TextMatchMode[] roundTrip = new TextMatchMode[names.Length];
        for (int index = 0; index < names.Length; index++)
        {
            parsed[index] = TextMatcher.TryParseMode(names[index], out roundTrip[index]);
        }

        await Assert.That(names).IsEquivalentTo(["contains", "startsWith", "endsWith", "pattern"], CollectionOrdering.Matching);
        await Assert.That(englishWords).IsEquivalentTo(["Contains", "Starts with", "Ends with", "Pattern"], CollectionOrdering.Matching);
        await Assert.That(germanWords).IsEquivalentTo(["Enthält", "Beginnt mit", "Endet mit", "Muster"], CollectionOrdering.Matching);
        await Assert.That(parsed.All(static ok => ok)).IsTrue();
        await Assert.That(roundTrip).IsEquivalentTo(modes, CollectionOrdering.Matching);
        await Assert.That(NarrowBar.ModeWord(english, (TextMatchMode)9)).IsEqualTo("Contains");
        await Assert.That(static () => NarrowBar.ModeName((TextMatchMode)4)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => NarrowBar.ModeWord(null!, TextMatchMode.Contains))
            .Throws<ArgumentNullException>();
    }

    #endregion

    #region Chip press

    [Test]
    public async Task AChipOfAMultipleFacetAddsItsValueAndReleasesItOnTheSecondPress()
    {
        NarrowState start = _State("disk", ("type", ["error"]));

        NarrowState added = NarrowBar.Toggle(start, _Types, "warning");
        NarrowState released = NarrowBar.Toggle(added, _Types, "error");
        NarrowState none = NarrowBar.Toggle(released, _Types, "warning");

        await Assert.That(_Pressed(added, "type")).IsEquivalentTo(["error", "warning"], CollectionOrdering.Matching);
        await Assert.That(_Pressed(released, "type")).IsEquivalentTo(["warning"], CollectionOrdering.Matching);
        await Assert.That(none.Picked.ContainsKey("type")).IsFalse().Because("a facet without a pressed value leaves the map");
        await Assert.That(none.Text).IsEqualTo("disk");
        await Assert.That(_Pressed(start, "type")).IsEquivalentTo(["error"]).Because("the state before stays unchanged");
    }

    [Test]
    public async Task AChipOfASingleFacetReplacesThePressedOneAndReleasesItself()
    {
        NarrowState first = NarrowBar.Toggle(NarrowState.Empty, _Instances, "counter:1");
        NarrowState replaced = NarrowBar.Toggle(first, _Instances, "counter:2");
        NarrowState released = NarrowBar.Toggle(replaced, _Instances, "counter:2");

        await Assert.That(_Pressed(first, "instance")).IsEquivalentTo(["counter:1"]);
        await Assert.That(_Pressed(replaced, "instance")).IsEquivalentTo(["counter:2"]);
        await Assert.That(released.IsEmpty).IsTrue();
    }

    [Test]
    public async Task AChipPressKeepsTheOtherFacets()
    {
        NarrowState start = _State(string.Empty, ("instance", ["counter:1"]));

        NarrowState pressed = NarrowBar.Toggle(start, _Types, "error");

        await Assert.That(_Pressed(pressed, "instance")).IsEquivalentTo(["counter:1"]);
        await Assert.That(_Pressed(pressed, "type")).IsEquivalentTo(["error"]);
    }

    [Test]
    public async Task AChipPressKeepsTheTextTheModeAndTheSameMatcher()
    {
        NarrowState start = TestMatchers.State("^port", NarrowState.Empty.Picked, TextMatchMode.Pattern);

        NarrowState pressed = NarrowBar.Toggle(start, _Types, "error");

        await Assert.That(pressed.Text).IsEqualTo("^port");
        await Assert.That(pressed.Mode).IsEqualTo(TextMatchMode.Pattern);
        await Assert.That(pressed.Matcher).IsSameReferenceAs(start.Matcher);
        await Assert.That(pressed.Matcher).IsNotNull();
    }

    #endregion

    #region Stored form and restore

    [Test]
    public async Task AnEmptyStateStoresNothing() =>
        await Assert.That(NarrowBar.Serialize(_State(string.Empty, ("type", [])))).IsNull();

    [Test]
    public async Task TheStoredFormRestoresTheSameNarrowing()
    {
        NarrowState state = _State("<b>.*", ("type", ["error", "info"]), ("instance", ["counter:1"]));

        string? json = NarrowBar.Serialize(state);
        NarrowState restored = _Restore(json, _Both);

        await Assert.That(json).Contains("\"text\":\"\\u003Cb\\u003E.*\"");
        await Assert.That(json).Contains("\"match\":\"contains\"");
        await Assert.That(restored.Text).IsEqualTo("<b>.*");
        await Assert.That(restored.Mode).IsEqualTo(TextMatchMode.Contains);
        await Assert.That(restored.Matcher!.Matches("a <B>.* b")).IsTrue();
        await Assert.That(_Pressed(restored, "type")).IsEquivalentTo(["error", "info"], CollectionOrdering.Matching);
        await Assert.That(_Pressed(restored, "instance")).IsEquivalentTo(["counter:1"]);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("null")]
    [Arguments("{")]
    [Arguments("[1,2]")]
    [Arguments("{\"text\":5}")]
    [Arguments("{\"picked\":{\"type\":[[[\"error\"]]]}}")]
    public async Task NothingOrAnUnreadableStoredTextRestoresNoNarrowing(string? json) =>
        await Assert.That(_Restore(json, _Both).IsEmpty).IsTrue();

    [Test]
    public async Task TheRestoreDropsUnknownFacetsAndValuesAndKeepsTheRest()
    {
        const string Json = "{\"text\":\"disk\",\"picked\":{\"source\":[\"Sample\"],\"type\":[\"error\",\"fatal\",null],\"instance\":null}}";

        NarrowState restored = _Restore(Json, _Both);

        await Assert.That(restored.Text).IsEqualTo("disk");
        await Assert.That(restored.Picked.Keys).IsEquivalentTo(["type"]);
        await Assert.That(_Pressed(restored, "type")).IsEquivalentTo(["error"]);
    }

    [Test]
    public async Task TheRestoreKeepsOneValueOfASingleFacet()
    {
        const string Json = "{\"picked\":{\"instance\":[\"counter:9\",\"counter:2\",\"counter:1\"]}}";

        NarrowState restored = _Restore(Json, _Both);

        await Assert.That(_Pressed(restored, "instance")).IsEquivalentTo(["counter:2"]);
    }

    [Test]
    public async Task ATextAtTheBoundRestoresAndOneAboveRestoresEmptyWithTheChips()
    {
        string atBound = new('x', NarrowBar.MaxTextLength);
        string above = new('x', NarrowBar.MaxTextLength + 1);

        NarrowState kept = _Restore(NarrowBar.Serialize(_State(atBound)), _Both);
        NarrowState dropped = _Restore(NarrowBar.Serialize(_State(above, ("type", ["error"]))), _Both);

        await Assert.That(atBound.Length).IsEqualTo(1_000).Because("the bound of the agent reads, TextMatcher.MaxTextLength");
        await Assert.That(kept.Text).IsEqualTo(atBound);
        await Assert.That(dropped.Text).IsEmpty().Because("a text over the bound restores as empty, never cut");
        await Assert.That(_Pressed(dropped, "type")).IsEquivalentTo(["error"]);
    }

    [Test]
    public async Task AnEmptyFilterInAnotherModeIsStoredAndRestoresItsMode()
    {
        NarrowState pattern = new(string.Empty, NarrowState.Empty.Picked, TextMatchMode.Pattern, null);

        string? json = NarrowBar.Serialize(pattern);
        NarrowState restored = _Restore(json, _Both);

        await Assert.That(json).IsEqualTo("{\"text\":\"\",\"match\":\"pattern\",\"picked\":{}}");
        await Assert.That(restored.Mode).IsEqualTo(TextMatchMode.Pattern);
        await Assert.That(restored.IsEmpty).IsTrue();
        await Assert.That(restored.Matcher).IsNull();
    }

    [Test]
    [Arguments("{\"text\":\"5101\",\"match\":\"endsWith\"}", TextMatchMode.EndsWith)]
    [Arguments("{\"text\":\"5101\",\"match\":\"STARTSWITH\"}", TextMatchMode.StartsWith)]
    [Arguments("{\"text\":\"5101\"}", TextMatchMode.Contains)]
    [Arguments("{\"text\":\"5101\",\"match\":null}", TextMatchMode.Contains)]
    [Arguments("{\"text\":\"5101\",\"match\":\"regex\"}", TextMatchMode.Contains)]
    [Arguments("{\"text\":\"5101\",\"match\":\"\"}", TextMatchMode.Contains)]
    public async Task TheStoredModeRestoresWithItsMatcherAndAnAbsentOrUnknownOneReadsAsContains(string json,
        TextMatchMode expected)
    {
        NarrowState restored = _Restore(json, _Both);

        await Assert.That(restored.Mode).IsEqualTo(expected);
        await Assert.That(restored.Matcher!.Mode).IsEqualTo(expected);
        await Assert.That(restored.Matcher.Text).IsEqualTo("5101");
    }

    [Test]
    public async Task AStoredPatternKeepsItsTextAndNamesWhyItCannotMatch()
    {
        string longPattern = new('a', 1_025);
        string withinLimit = new('a', 1_024);
        string json = JsonSerializer.Serialize(new { text = longPattern, match = "pattern" });

        NarrowState tooLong = NarrowBar.Restore(json, _Both, TestMatchers.PatternSize, out string? hit);
        NarrowState kept = NarrowBar.Restore(JsonSerializer.Serialize(new { text = withinLimit, match = "pattern" }), _Both,
            TestMatchers.PatternSize,
            out string? none);
        NarrowState invalid = NarrowBar.Restore("{\"text\":\"(\",\"match\":\"pattern\"}", _Both, TestMatchers.PatternSize, out string? parse);

        await Assert.That(tooLong.Text).IsEqualTo(longPattern).Because("a pattern is never cut; the limit names it");
        await Assert.That(tooLong.Matcher).IsNull();
        await Assert.That(hit).Contains("ui.filterPatternSize");
        await Assert.That(kept.Matcher).IsNotNull().Because("1,024 characters are a pattern within the default limit, over the literal bound");
        await Assert.That(none).IsNull();
        await Assert.That(invalid.Matcher).IsNull();
        await Assert.That(parse).StartsWith("The pattern is not valid: ");
        await Assert.That(static () => NarrowBar.Restore("{}", _Both, null!, out _)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TheRestoreWithoutFacetsKeepsOnlyTheText()
    {
        NarrowState restored = _Restore("{\"text\":\"a\",\"picked\":{\"type\":[\"error\"]}}", []);

        await Assert.That(restored.Text).IsEqualTo("a");
        await Assert.That(restored.Picked).IsEmpty();
    }

    #endregion

    #region Facet check

    [Test]
    public async Task NoOneAndTwoFacetsWithUniqueIdsAndValuesPass()
    {
        NarrowBar.CheckFacets([]);
        NarrowBar.CheckFacets([_Types]);
        NarrowBar.CheckFacets(_Both);
        NarrowBar.CheckFacets([new NarrowFacet("state", "State", [])]);

        await Assert.That(_Both).Count().IsEqualTo(2);
    }

    [Test]
    public async Task ARepeatedFacetIdIsRefused()
    {
        ArgumentException? refused = await Assert.That(static () => NarrowBar.CheckFacets([_Types, _Types]))
            .Throws<ArgumentException>();

        await Assert.That(refused!.Message).StartsWith("The narrow bar has the facet type twice.");
    }

    [Test]
    public async Task ARepeatedChoiceValueIsRefused()
    {
        NarrowFacet twice = new("type", "Type", [new NarrowChoice("error", "Error", 1), new NarrowChoice("error", "Fault", 2)]);

        ArgumentException? refused = await Assert.That(() => NarrowBar.CheckFacets([twice]))
            .Throws<ArgumentException>();

        await Assert.That(refused!.Message).StartsWith("The facet type has the choice error twice.");
    }

    [Test]
    public async Task EmptyIdsValuesAndLabelsANegativeCountAndNullPartsAreRefused()
    {
        NarrowChoice ok = new("error", "Error", 0);
        await Assert.That(static () => NarrowBar.CheckFacets(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => NarrowBar.CheckFacets([null!])).Throws<ArgumentNullException>();
        await Assert.That(() => NarrowBar.CheckFacets([new NarrowFacet("", "Type", [ok])])).Throws<ArgumentException>();
        await Assert.That(() => NarrowBar.CheckFacets([new NarrowFacet("type", " ", [ok])])).Throws<ArgumentException>();
        await Assert.That(static () => NarrowBar.CheckFacets([new NarrowFacet("type", "Type", null!)]))
            .Throws<ArgumentNullException>();
        await Assert.That(static () => NarrowBar.CheckFacets([new NarrowFacet("type", "Type", [null!])]))
            .Throws<ArgumentNullException>();
        await Assert.That(static () => NarrowBar.CheckFacets([new NarrowFacet("type", "Type", [new NarrowChoice("", "Error", 0)])]))
            .Throws<ArgumentException>();
        await Assert.That(static () => NarrowBar.CheckFacets([new NarrowFacet("type", "Type", [new NarrowChoice("error", "", 0)])]))
            .Throws<ArgumentException>();
        await Assert.That(static () => NarrowBar.CheckFacets([new NarrowFacet("type", "Type", [new NarrowChoice("error", "Error", -1)])]))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task AChoiceHasNoColorByDefault() => await Assert.That(new NarrowChoice("error", "Error", 1).Color).IsNull();

    [Test]
    [Arguments(1)]
    [Arguments(10)]
    public async Task AChoiceInThePaletteIsAccepted(int color)
    {
        NarrowFacet colored = new("origin", "Origin", [new NarrowChoice("ui", "ui", 1, color), new NarrowChoice("rest", "rest", 0)]);

        NarrowBar.CheckFacets([colored]);

        await Assert.That(colored.Choices[0].Color).IsEqualTo(color);
    }

    [Test]
    [Arguments(0)]
    [Arguments(11)]
    [Arguments(-1)]
    public async Task AChoiceColorOutsideThePaletteIsRefused(int color)
    {
        NarrowFacet colored = new("origin", "Origin", [new NarrowChoice("ui", "ui", 1, color)]);

        ArgumentOutOfRangeException? refused = await Assert.That(() => NarrowBar.CheckFacets([colored]))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(refused!.Message).StartsWith("The color of the choice ui of the facet origin is no data palette color.");
    }

    #endregion

    #region Chip cap

    /// <summary>A facet of <paramref name="count"/> choices <c>c0</c>, <c>c1</c>, … with the counts
    /// <paramref name="countOf"/> gives.</summary>
    /// <param name="count">How many choices.</param>
    /// <param name="countOf">The count of the choice at an index.</param>
    /// <returns>The facet (id <c>source</c>, single choice).</returns>
    private static NarrowFacet _Sources(int count, Func<int, long> countOf) => new("source", "Source",
        [.. Enumerable.Range(0, count).Select(index => new NarrowChoice(Invariant($"c{index}"), Invariant($"C{index}"),
            countOf(index)))],
        Multiple: false);

    /// <summary>The values of shown choices, in their order.</summary>
    /// <param name="shown">The shown choices.</param>
    /// <returns>The values.</returns>
    private static string[] _Values(IReadOnlyList<NarrowChoice> shown) => [.. shown.Select(static choice => choice
        .Value)];

    [Test]
    public async Task AFacetOfTwentyChoicesShowsItsOwnListAndNoMore()
    {
        NarrowFacet facet = _Sources(NarrowBar.MaxChoicesShown, static index => index);

        IReadOnlyList<NarrowChoice> shown = NarrowBar.ShownChoices(facet, NarrowState.Empty, out int more);

        await Assert.That(facet.Choices.Count).IsEqualTo(20);
        await Assert.That(ReferenceEquals(shown, facet.Choices)).IsTrue();
        await Assert.That(more).IsEqualTo(0);
    }

    [Test]
    public async Task AFacetOfTwentyOneShowsTheTwentyHighestCountsInTheFacetsOrder()
    {
        // c0 has the lowest count; c20 the highest: c0 leaves, the rest keeps the facet's order, not the count order.
        NarrowFacet facet = _Sources(21, static index => index);

        IReadOnlyList<NarrowChoice> shown = NarrowBar.ShownChoices(facet, NarrowState.Empty, out int more);

        await Assert.That(_Values(shown)).IsEquivalentTo([.. Enumerable.Range(1, 20).Select(static index => Invariant(
            $"c{index}"))],
            CollectionOrdering.Matching);
        await Assert.That(more).IsEqualTo(1);
    }

    [Test]
    public async Task OnEqualCountsTheEarlierChoicesShow()
    {
        NarrowFacet facet = _Sources(22, static _ => 5);

        IReadOnlyList<NarrowChoice> shown = NarrowBar.ShownChoices(facet, NarrowState.Empty, out int more);

        await Assert.That(_Values(shown)[^1]).IsEqualTo("c19");
        await Assert.That(shown.Count).IsEqualTo(20);
        await Assert.That(more).IsEqualTo(2);
    }

    [Test]
    public async Task APressedChoiceBeyondTheCapShowsInItsPlaceAndTakesOnePlace()
    {
        // c0 has the highest count, c24 the lowest; the pressed c24 shows, so only the 19 highest others fit.
        NarrowFacet facet = _Sources(25, static index => 25 - index);

        IReadOnlyList<NarrowChoice> shown = NarrowBar.ShownChoices(facet, _State("", ("source", ["c24"])), out int more);

        await Assert.That(_Values(shown)).IsEquivalentTo([.. Enumerable.Range(0, 19).Select(static index => Invariant(
            $"c{index}")), "c24"],
            CollectionOrdering.Matching);
        await Assert.That(more).IsEqualTo(5);
    }

    [Test]
    public async Task MorePressedChoicesThanTheCapAllShowAndNoOtherDoes()
    {
        NarrowFacet facet = _Sources(30, static index => index);
        string[] pressed = [.. Enumerable.Range(0, 22).Select(static index => Invariant($"c{index}"))];

        IReadOnlyList<NarrowChoice> shown = NarrowBar.ShownChoices(facet, _State("", ("source", pressed)), out int more);

        await Assert.That(_Values(shown)).IsEquivalentTo(pressed, CollectionOrdering.Matching);
        await Assert.That(more).IsEqualTo(8);
    }

    [Test]
    public async Task TheShownChoicesRefuseANullFacetOrState()
    {
        await Assert.That(static () => NarrowBar.ShownChoices(null!, NarrowState.Empty, out _))
            .Throws<ArgumentNullException>();
        await Assert.That(() => NarrowBar.ShownChoices(_Types, null!, out _)).Throws<ArgumentNullException>();
    }

    #endregion
}
