// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The Commands page's code: what an entry shows (<see cref="CommandsPage.EntryOf"/> and its parts), the plain
/// fields of the
/// details, the shortened mark, the hint line, the copy line, the narrowing of the rows and its chips, and the find of
/// the selected call
/// by its sequence number.</summary>
/// <remarks>Host effect: Contained (in-process values, no browser).</remarks>
public sealed class CommandsPageEntryTests
{
    #region Helpers

    /// <summary>The English texts.</summary>
    private static readonly BaseTexts _En = new();

    /// <summary>The German texts.</summary>
    private static readonly BaseTexts _De = new BaseTextsGerman();

    /// <summary>A fixed instant.</summary>
    private static readonly DateTimeOffset _At = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

    /// <summary>The label of an instance chip in these tests.</summary>
    private static readonly Func<string, string> _Label = static instance => "label of " + instance;

    /// <summary>A log entry.</summary>
    /// <param name="sequence">The sequence number.</param>
    /// <param name="origin">The origin.</param>
    /// <param name="outcome">The outcome.</param>
    /// <param name="error">The error code, or null.</param>
    /// <param name="target">The target text, or null.</param>
    /// <param name="name">The command name.</param>
    /// <param name="parameters">The stored parameters.</param>
    /// <returns>The entry, 3.4 ms long, at <see cref="_At"/>.</returns>
    private static CommandLogEntry _Entry(long sequence, CommandOrigin origin = CommandOrigin.Ui,
        CommandOutcome outcome = CommandOutcome.Ok,
        CommandErrorCode? error = null, string? target = null, string name = "sample.counter.add", string parameters = "{\"amount\":1}") =>
        new(sequence, _At, origin, target, name, outcome, error, TimeSpan.FromMilliseconds(3.4), parameters);

    /// <summary>A state of the narrow bar.</summary>
    /// <param name="text">The text.</param>
    /// <param name="picked">The pressed values by facet.</param>
    /// <returns>The state.</returns>
    private static NarrowState _State(string text, params (string Facet, string Value)[] picked)
    {
        Dictionary<string, IReadOnlySet<string>> map = new(StringComparer.Ordinal);
        foreach (IGrouping<string, (string Facet, string Value)> facet in picked.GroupBy(static pair => pair.Facet))
        {
            map[facet.Key] = facet.Select(static pair => pair.Value).ToHashSet(StringComparer.Ordinal);
        }

        return TestMatchers.State(text, map);
    }

    /// <summary>The chips of a facet as <c>value=label count</c>.</summary>
    /// <param name="facets">The facets.</param>
    /// <param name="id">The facet id.</param>
    /// <returns>The chips, or null when the facet is absent.</returns>
    private static string[]? _Chips(IReadOnlyList<NarrowFacet> facets, string id) =>
        facets.FirstOrDefault(facet => facet.Id == id) is { } found
            ? [.. found.Choices.Select(static choice => Invariant($"{choice.Value}={choice.Label} {choice.Count}"))]
            : null;

    #endregion

    #region Entry parts

    [Test]
    public async Task ACallOfTheCurrentDayShowsItsTimeOfDayAndAnOlderOneItsDate()
    {
        EntryView today = CommandsPage.EntryOf(_Entry(1), _En, TimeZoneInfo.Utc, [], _At.AddHours(3));
        EntryView later = CommandsPage.EntryOf(_Entry(1), _En, TimeZoneInfo.Utc, [], _At.AddDays(2));
        EntryView whole = CommandsPage.EntryOf(_Entry(1), _En, TimeZoneInfo.Utc, []);

        await Assert.That(today.Facts[0]).IsEqualTo("08:00:00");
        await Assert.That(later.Facts[0]).IsEqualTo("2026-11-20 08:00:00");
        await Assert.That(whole.Facts[0]).IsEqualTo("2026-11-20 08:00:00");
    }

    [Test]
    public async Task AWindowCallShowsOkAsStateTheNameAndTimeOriginAndDurationAsFacts()
    {
        EntryView view = CommandsPage.EntryOf(_Entry(1), _En, TimeZoneInfo.Utc, []);

        await Assert.That(view.Tone).IsEqualTo(EntryTone.Done);
        await Assert.That(view.StateWord).IsEqualTo("ok");
        await Assert.That(view.Title).IsEqualTo("sample.counter.add");
        await Assert.That(view.Detail).IsNull();
        await Assert.That(view.Instance).IsNull();
        await Assert.That(view.Mark).IsNull();
        await Assert.That(view.MarkTone).IsNull();
        await Assert.That(view.Facts).IsEquivalentTo([DisplayFormat.Time(_At, TimeZoneInfo.Utc), "ui", "3 ms"],
            CollectionOrdering.Matching);
        await Assert.That(view.Progress).IsNull();
        await Assert.That(view.Tools).IsEmpty();
    }

    [Test]
    public async Task AnEntryCarriesTheToolsItWasGivenInTheirOrder()
    {
        Tool details = new("first", "First", Icons.About, "First tool", static () => Task.CompletedTask);
        Tool other = new("other", "Other", Icons.Copy, "Other tool", static () => Task.CompletedTask);

        EntryView view = CommandsPage.EntryOf(_Entry(1), _En, TimeZoneInfo.Utc, [details, other]);

        await Assert.That(view.Tools).IsEquivalentTo([details, other], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ARefusedRestCallShowsItsCodeAndItsTargetAsBadge()
    {
        EntryView view = CommandsPage.EntryOf(_Entry(1, CommandOrigin.Rest, CommandOutcome.Refused, CommandErrorCode
            .InvalidParameters, "counter:1"),
            _En, TimeZoneInfo.Utc, []);

        await Assert.That(view.Tone).IsEqualTo(EntryTone.Warning);
        await Assert.That(view.StateWord).IsEqualTo("refused");
        await Assert.That(view.Detail).IsEqualTo("InvalidParameters");
        await Assert.That(view.Instance).IsEqualTo(new TargetInstanceId("counter", "1"));
        await Assert.That(view.Mark).IsNull();
        await Assert.That(view.Facts[1]).IsEqualTo("rest");
    }

    [Test]
    public async Task AFailedCallShowsItsCodeAndACancelledOneNone()
    {
        EntryView failed = CommandsPage.EntryOf(_Entry(1, CommandOrigin.Plugin, CommandOutcome.Failed, CommandErrorCode
            .Failed), _En, TimeZoneInfo.Utc, []);
        EntryView cancelled = CommandsPage.EntryOf(_Entry(2, CommandOrigin.Mcp, CommandOutcome.Cancelled,
            CommandErrorCode.Cancelled), _En,
            TimeZoneInfo.Utc, []);

        await Assert.That(failed.Detail).IsEqualTo("Failed");
        await Assert.That(failed.Tone).IsEqualTo(EntryTone.Failed);
        await Assert.That(failed.StateWord).IsEqualTo("failed");
        await Assert.That(failed.Facts[1]).IsEqualTo("plugin");
        await Assert.That(cancelled.Detail).IsNull();
        await Assert.That(cancelled.StateWord).IsEqualTo("cancelled");
        await Assert.That(cancelled.Tone).IsEqualTo(EntryTone.Idle);
        await Assert.That(cancelled.Facts[1]).IsEqualTo("mcp");
    }

    [Test]
    public async Task ARefusedCallWithoutACodeHasNoSecondLine()
    {
        await Assert.That(CommandsPage.DetailOf(_Entry(1, outcome: CommandOutcome.Refused))).IsNull();
        await Assert.That(() => CommandsPage.DetailOf(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ATargetTextThatIsNoInstanceShowsNoBadgeAndABlankNameTheDash()
    {
        EntryView view = CommandsPage.EntryOf(_Entry(1, target: "not an instance", name: "   "), _En, TimeZoneInfo.Utc, []);

        await Assert.That(view.Instance).IsNull();
        await Assert.That(view.Title).IsEqualTo(DetailsField.Absent);
    }

    [Test]
    public async Task GermanOutcomeWordsComeFromTheBaseWordsAndTheOriginStaysItsValue()
    {
        EntryView view = CommandsPage.EntryOf(_Entry(1, outcome: CommandOutcome.Refused), _De, TimeZoneInfo.Utc, []);

        await Assert.That(view.StateWord).IsEqualTo("abgelehnt");
        await Assert.That(view.Facts[1]).IsEqualTo("ui");
    }

    [Test]
    public async Task EntryOfRefusesNullArguments()
    {
        await Assert.That(() => CommandsPage.EntryOf(null!, _En, TimeZoneInfo.Utc, [])).Throws<ArgumentNullException>();
        await Assert.That(() => CommandsPage.EntryOf(_Entry(1), null!, TimeZoneInfo.Utc, []))
            .Throws<ArgumentNullException>();
        await Assert.That(() => CommandsPage.EntryOf(_Entry(1), _En, null!, [])).Throws<ArgumentNullException>();
        await Assert.That(() => CommandsPage.EntryOf(_Entry(1), _En, TimeZoneInfo.Utc, null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments(CommandOrigin.Ui, "ui")]
    [Arguments(CommandOrigin.Rest, "rest")]
    [Arguments(CommandOrigin.Mcp, "mcp")]
    [Arguments(CommandOrigin.Cli, "cli")]
    [Arguments(CommandOrigin.Plugin, "plugin")]
    [Arguments(CommandOrigin.Replay, "replay")]
    [Arguments((CommandOrigin)99, "replay")]
    public async Task OriginValueIsTheLowerCaseName(CommandOrigin origin, string value)
    {
        await Assert.That(CommandsPage.OriginValueOf(origin)).IsEqualTo(value);
    }

    [Test]
    [Arguments("ui", 1)]
    [Arguments("rest", 2)]
    [Arguments("mcp", 3)]
    [Arguments("cli", 4)]
    [Arguments("plugin", 5)]
    [Arguments("replay", 6)]
    [Arguments("application", null)]
    [Arguments("UI", null)]
    [Arguments("", null)]
    public async Task OriginColorIsFixedPerOriginAndNoneForAnyOtherText(string origin, int? color) =>
        await Assert.That(CommandsPage.OriginColor(origin)).IsEqualTo(color);

    [Test]
    [Arguments(CommandOrigin.Ui, 1)]
    [Arguments(CommandOrigin.Rest, 2)]
    [Arguments(CommandOrigin.Mcp, 3)]
    [Arguments(CommandOrigin.Cli, 4)]
    [Arguments(CommandOrigin.Plugin, 5)]
    [Arguments(CommandOrigin.Replay, 6)]
    public async Task OnlyTheOriginFactCarriesTheOriginsColor(CommandOrigin origin, int color)
    {
        EntryView view = CommandsPage.EntryOf(_Entry(1, origin), _En, TimeZoneInfo.Utc, []);

        int?[] colors = [.. view.FactColors];

        await Assert.That(colors).IsEquivalentTo(new int?[] { null, color, null }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task TwoEntriesOfOneOriginShareTheirColorList()
    {
        EntryView first = CommandsPage.EntryOf(_Entry(1, CommandOrigin.Rest), _En, TimeZoneInfo.Utc, []);
        EntryView second = CommandsPage.EntryOf(_Entry(2, CommandOrigin.Rest), _En, TimeZoneInfo.Utc, []);

        await Assert.That(ReferenceEquals(first.FactColors, second.FactColors)).IsTrue().Because("a render builds no color list per entry");
    }

    [Test]
    [Arguments(CommandOutcome.Ok, EntryTone.Done, "ok")]
    [Arguments(CommandOutcome.Refused, EntryTone.Warning, "refused")]
    [Arguments(CommandOutcome.Failed, EntryTone.Failed, "failed")]
    [Arguments(CommandOutcome.Cancelled, EntryTone.Idle, "cancelled")]
    [Arguments((CommandOutcome)99, EntryTone.Idle, "cancelled")]
    public async Task ToneAndValueFollowTheOutcome(CommandOutcome outcome, EntryTone tone, string value)
    {
        await Assert.That(CommandsPage.OutcomeToneOf(outcome)).IsEqualTo(tone);
        await Assert.That(CommandsPage.OutcomeValueOf(outcome)).IsEqualTo(value);
    }

    [Test]
    public async Task ErrorNamesAreTheCodeNamesAndNullOutsideTheEnum()
    {
        await Assert.That(CommandsPage.ErrorNameOf(CommandErrorCode.UnknownCommand)).IsEqualTo("UnknownCommand");
        await Assert.That(CommandsPage.ErrorNameOf(CommandErrorCode.Failed)).IsEqualTo("Failed");
        await Assert.That(CommandsPage.ErrorNameOf(null)).IsNull();
        await Assert.That(CommandsPage.ErrorNameOf((CommandErrorCode)200)).IsNull();
    }

    [Test]
    public async Task DurationIsWholeMilliseconds()
    {
        await Assert.That(CommandsPage.DurationOf(_Entry(1))).IsEqualTo("3 ms");
        await Assert.That(() => CommandsPage.DurationOf(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task CopyLineHoldsEveryFieldTabSeparated()
    {
        string line = CommandsPage.CopyLineOf(_Entry(12, CommandOrigin.Rest, CommandOutcome.Refused, CommandErrorCode
            .InvalidParameters), _En,
            TimeZoneInfo.Utc);

        await Assert.That(line).IsEqualTo(string.Join('\t', "12", DisplayFormat.Time(_At, TimeZoneInfo.Utc), "rest", "", "sample.counter.add",
            "refused · InvalidParameters", "3 ms", "{\"amount\":1}"));
        await Assert.That(() => CommandsPage.CopyLineOf(null!, _En, TimeZoneInfo.Utc)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Parameters and the shortened mark

    [Test]
    public async Task TheShortenedMarkNamesTheKeptAndTheOriginalSizeInTheLimitUnit()
    {
        CommandLogEntry entry = new(1, _At, CommandOrigin.Rest, null, "sampleplugin.emit", CommandOutcome.Refused, CommandErrorCode
            .InvalidParameters,
            TimeSpan.Zero, "{\"text\":\"b…", ParametersShortened: true, ParametersBytes: 10_240);

        string english = CommandsPage.ShortenedTextOf(entry, _En, LimitValue.Of(4_096));
        string german = CommandsPage.ShortenedTextOf(entry, _De, LimitValue.Of(4_096));
        string odd = CommandsPage.ShortenedTextOf(entry with { ParametersBytes = 10_241 }, _En, LimitValue.Of(4_096));
        string negative = CommandsPage.ShortenedTextOf(entry with { ParametersBytes = -5 }, _En, LimitValue.Of(4_096));
        string off = CommandsPage.ShortenedTextOf(entry, _En, LimitValue.Off);

        await Assert.That(english).IsEqualTo("shortened · 4 KiB of 10 KiB kept · The command ran with its full parameters.");
        await Assert.That(german).IsEqualTo("gekürzt · 4 KiB von 10 KiB behalten · Der Befehl lief mit seinen vollständigen Parametern.");
        await Assert.That(odd).Contains("4 KiB of 10241 B kept");
        await Assert.That(negative).Contains("4 KiB of 0 B kept");
        await Assert.That(off).Contains("off of 10 KiB kept");
        await Assert.That(() => CommandsPage.ShortenedTextOf(null!, _En, LimitValue.Of(1)))
            .Throws<ArgumentNullException>();
        await Assert.That(() => CommandsPage.ShortenedTextOf(entry, null!, LimitValue.Of(1)))
            .Throws<ArgumentNullException>();
    }

    #endregion

    #region Hint

    [Test]
    public async Task TheHintNamesBothBoundsAndTheCount()
    {
        string english = CommandsPage.HintOf(_En, LimitValue.Of(1_000), LimitValue.Of(4_096), 1_234);
        string german = CommandsPage.HintOf(_De, LimitValue.Of(1_000), LimitValue.Of(4_096), 0);

        await Assert.That(english).IsEqualTo("Newest first · keeps the last 1 000 calls, 4 KiB each · 1 234 now");
        await Assert.That(german).IsEqualTo("Neueste zuerst · behält die letzten 1 000 Aufrufe, je 4 KiB · 0 jetzt");
    }

    [Test]
    public async Task AnOffBoundShowsOffAndNullTextsAreRefused()
    {
        string hint = CommandsPage.HintOf(_En, LimitValue.Off, LimitValue.Off, 3);

        await Assert.That(hint).IsEqualTo("Newest first · keeps the last off calls, off each · 3 now");
        await Assert.That(() => CommandsPage.HintOf(null!, LimitValue.Of(1), LimitValue.Of(1), 0))
            .Throws<ArgumentNullException>();
    }

    #endregion

    #region The bar's state as a narrowing

    [Test]
    public async Task AnEmptyStateNarrowsNothingAndHasNoMatch()
    {
        CommandNarrowing narrowing = CommandsPage.NarrowingOf(NarrowState.Empty);

        await Assert.That(narrowing.IsEmpty).IsTrue();
        await Assert.That(CommandsPage.MatchOf(narrowing)).IsNull();
        await Assert.That(() => CommandsPage.NarrowingOf(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => CommandsPage.MatchOf(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task PressedOriginsOutcomesInstanceAndTextNarrow()
    {
        CommandNarrowing narrowing = CommandsPage.NarrowingOf(_State("aDd", ("origin", "ui"), ("origin", "rest"), ("outcome", "failed"),
            ("instance", "counter:1")));

        await Assert.That(narrowing.IsEmpty).IsFalse();
        await Assert.That(CommandsPage.MatchOf(narrowing)).IsNotNull();
        await Assert.That(narrowing.Matcher?.Text).IsEqualTo("aDd");
        await Assert.That(narrowing.Instance).IsEqualTo("counter:1");
        await Assert.That(narrowing.OriginPasses(CommandOrigin.Ui)).IsTrue();
        await Assert.That(narrowing.OriginPasses(CommandOrigin.Rest)).IsTrue();
        await Assert.That(narrowing.OriginPasses(CommandOrigin.Mcp)).IsFalse();
        await Assert.That(narrowing.OriginPasses((CommandOrigin)99)).IsFalse();
        await Assert.That(narrowing.OutcomePasses(CommandOutcome.Failed)).IsTrue();
        await Assert.That(narrowing.OutcomePasses(CommandOutcome.Ok)).IsFalse();
        await Assert.That(narrowing.OutcomePasses((CommandOutcome)99)).IsFalse();
    }

    [Test]
    public async Task ValuesThePageDoesNotOfferAreIgnored()
    {
        CommandNarrowing narrowing = CommandsPage.NarrowingOf(_State("", ("origin", "nope"), ("outcome", "Ok"), ("other", "x")));
        CommandNarrowing undeclared = new(null, [(CommandOrigin)99], [(CommandOutcome)99], null);

        await Assert.That(narrowing.IsEmpty).IsTrue();
        await Assert.That(undeclared.IsEmpty).IsTrue();
    }

    [Test]
    public async Task TheTextMatchesNameTargetParametersAndCodeIgnoringCaseAsPlainCharacters()
    {
        CommandLogEntry entry = _Entry(1, CommandOrigin.Rest, CommandOutcome.Refused, CommandErrorCode.InvalidParameters, "counter:7",
            parameters: "{\"text\":\"<b>x\"}");

        await Assert.That(new CommandNarrowing(TestMatchers.Of("COUNTER.ADD"), [], [], null).TextPasses(entry)).IsTrue();
        await Assert.That(new CommandNarrowing(TestMatchers.Of("counter:7"), [], [], null).TextPasses(entry)).IsTrue();
        await Assert.That(new CommandNarrowing(TestMatchers.Of("<b>"), [], [], null).TextPasses(entry)).IsTrue();
        await Assert.That(new CommandNarrowing(TestMatchers.Of("invalidparam"), [], [], null).TextPasses(entry)).IsTrue();
        await Assert.That(new CommandNarrowing(TestMatchers.Of(".*"), [], [], null).TextPasses(entry)).IsFalse();
        await Assert.That(new CommandNarrowing(TestMatchers.Of("Failed"), [], [], null).TextPasses(_Entry(2))).IsFalse();
        await Assert.That(CommandNarrowing.None.TextPasses(entry)).IsTrue();
    }

    [Test]
    public async Task EachModeMatchesTheNameTheTargetTheParametersOrTheCode()
    {
        CommandLogEntry entry = _Entry(1, CommandOrigin.Rest, CommandOutcome.Refused, CommandErrorCode.InvalidParameters, "counter:7",
            parameters: "{\"text\":\"<b>x\"}");

        await Assert.That(new CommandNarrowing(TestMatchers.Of("COUNTER:", TextMatchMode.StartsWith), [], [], null).TextPasses(entry)).IsTrue();
        await Assert.That(new CommandNarrowing(TestMatchers.Of("add", TextMatchMode.StartsWith), [], [], null).TextPasses(entry)).IsFalse();
        await Assert.That(new CommandNarrowing(TestMatchers.Of(".ADD", TextMatchMode.EndsWith), [], [], null).TextPasses(entry)).IsTrue();
        await Assert.That(new CommandNarrowing(TestMatchers.Of("sample", TextMatchMode.EndsWith), [], [], null).TextPasses(entry)).IsFalse();
        await Assert.That(new CommandNarrowing(TestMatchers.Of("^invalid\\w+$", TextMatchMode.Pattern), [], [], null).TextPasses(entry)).IsTrue();
        await Assert.That(new CommandNarrowing(TestMatchers.Of("^add", TextMatchMode.Pattern), [], [], null).TextPasses(entry)).IsFalse();
    }

    [Test]
    public async Task APressedInstancePassesOnlyItsOwnTarget()
    {
        CommandNarrowing narrowing = new(null, [], [], "counter:1");

        await Assert.That(narrowing.InstancePasses("counter:1")).IsTrue();
        await Assert.That(narrowing.InstancePasses("Counter:1")).IsFalse();
        await Assert.That(narrowing.InstancePasses(null)).IsFalse();
        await Assert.That(CommandNarrowing.None.InstancePasses(null)).IsTrue();
    }

    [Test]
    public async Task PassesNeedsEveryPart()
    {
        CommandNarrowing narrowing = new(TestMatchers.Of("greet"), [CommandOrigin.Rest], [CommandOutcome.Ok], "counter:1");
        CommandLogEntry match = _Entry(1, CommandOrigin.Rest, target: "counter:1", name: "sampleplugin.greet");

        await Assert.That(narrowing.Passes(match)).IsTrue();
        await Assert.That(narrowing.Passes(match with { Origin = CommandOrigin.Ui })).IsFalse();
        await Assert.That(narrowing.Passes(match with { Outcome = CommandOutcome.Failed })).IsFalse();
        await Assert.That(narrowing.Passes(match with { Target = "counter:2" })).IsFalse();
        await Assert.That(narrowing.Passes(match with { Name = "sample.counter.add" })).IsFalse();
    }

    [Test]
    public async Task TheNarrowingRefusesNullOriginsAndOutcomesAndIsEmptyWithoutAMatcher()
    {
        await Assert.That(() => new CommandNarrowing(null, null!, [], null)).Throws<ArgumentNullException>();
        await Assert.That(() => new CommandNarrowing(null, [], null!, null)).Throws<ArgumentNullException>();
        await Assert.That(new CommandNarrowing(null, [], [], null).IsEmpty).IsTrue();
        await Assert.That(new CommandNarrowing(TestMatchers.Of("a"), [], [], null).IsEmpty).IsFalse();
    }

    #endregion

    #region Chip counts

    [Test]
    public async Task NoCallsCountNothing()
    {
        CommandCounts counts = CommandsPage.CountsOf([], CommandNarrowing.None);

        await Assert.That(counts.Origins).IsEquivalentTo([0L, 0L, 0L, 0L, 0L, 0L], CollectionOrdering.Matching);
        await Assert.That(counts.Outcomes).IsEquivalentTo([0L, 0L, 0L, 0L], CollectionOrdering.Matching);
        await Assert.That(counts.Targets).IsEmpty();
    }

    [Test]
    public async Task EachChipCountsTheCallsThatPassEveryOtherPart()
    {
        CommandLogEntry[] entries =
        [
            _Entry(4, CommandOrigin.Ui, CommandOutcome.Failed, CommandErrorCode.Failed, "counter:1"),
            _Entry(3, CommandOrigin.Rest, CommandOutcome.Ok, target: "counter:1"),
            _Entry(2, CommandOrigin.Rest, CommandOutcome.Failed, CommandErrorCode.Failed, "counter:2"),
            _Entry(1, CommandOrigin.Ui, CommandOutcome.Ok),
        ];

        CommandCounts counts = CommandsPage.CountsOf(entries, new CommandNarrowing(null, [CommandOrigin.Rest], [CommandOutcome.Failed], null));

        // Origins count the failed calls (the outcome part), outcomes the rest calls (the origin part), targets both.
        await Assert.That(counts.Origins).IsEquivalentTo([1L, 1L, 0L, 0L, 0L, 0L], CollectionOrdering.Matching);
        await Assert.That(counts.Outcomes).IsEquivalentTo([1L, 0L, 1L, 0L], CollectionOrdering.Matching);
        await Assert.That(counts.Targets["counter:1"]).IsEqualTo(0L);
        await Assert.That(counts.Targets["counter:2"]).IsEqualTo(1L);
        await Assert.That(counts.Targets.Count).IsEqualTo(2);
    }

    [Test]
    public async Task TheTextAndTheInstancePartsNarrowEveryChip()
    {
        CommandLogEntry[] entries = [_Entry(2, target: "counter:1", name: "sampleplugin.greet"), _Entry(1, target: "counter:2")];

        CommandCounts counts = CommandsPage.CountsOf(entries, new CommandNarrowing(TestMatchers.Of("greet"), [], [], "counter:2"));

        await Assert.That(counts.Origins[0]).IsEqualTo(0L);
        await Assert.That(counts.Outcomes[0]).IsEqualTo(0L);
        await Assert.That(counts.Targets["counter:1"]).IsEqualTo(1L);
        await Assert.That(counts.Targets["counter:2"]).IsEqualTo(0L);
    }

    [Test]
    public async Task APatternCountsTheChipsWithTheSameMatcher()
    {
        CommandLogEntry[] entries = [_Entry(3, target: "counter:1", name: "sampleplugin.greet"), _Entry(2, CommandOrigin.Rest, target: "counter:2"),
            _Entry(1, target: "counter:2", name: "sample.greeting")];

        CommandCounts counts = CommandsPage.CountsOf(entries, new CommandNarrowing(TestMatchers.Of("\\.greet$", TextMatchMode.Pattern), [], [], null));

        // Only sampleplugin.greet ends with .greet: one Ui call, one Ok, target counter:1; counter:2 keeps its chip at 0.
        await Assert.That(counts.Origins[(int)CommandOrigin.Ui]).IsEqualTo(1L);
        await Assert.That(counts.Origins[(int)CommandOrigin.Rest]).IsEqualTo(0L);
        await Assert.That(counts.Outcomes[(int)CommandOutcome.Ok]).IsEqualTo(1L);
        await Assert.That(counts.Targets["counter:1"]).IsEqualTo(1L);
        await Assert.That(counts.Targets["counter:2"]).IsEqualTo(0L);
    }

    [Test]
    public async Task CountsOfRefusesNullArguments()
    {
        await Assert.That(() => CommandsPage.CountsOf(null!, CommandNarrowing.None)).Throws<ArgumentNullException>();
        await Assert.That(() => CommandsPage.CountsOf([], null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Chip groups

    [Test]
    public async Task SixOriginAndFourOutcomeChipsAndNoInstanceGroupWithoutTargets()
    {
        CommandCounts counts = CommandsPage.CountsOf([_Entry(2, CommandOrigin.Rest, CommandOutcome.Refused), _Entry(1)], CommandNarrowing.None);

        IReadOnlyList<NarrowFacet> facets = CommandsPage.FacetsOf(counts, NarrowState.Empty, _En, _Label);

        await Assert.That(facets.Select(static facet => facet.Id)).IsEquivalentTo(["origin", "outcome"], CollectionOrdering.Matching);
        await Assert.That(facets.Select(static facet => facet.Label)).IsEquivalentTo(["Origin", "Outcome"], CollectionOrdering.Matching);
        await Assert.That(facets.All(static facet => facet.Multiple)).IsTrue();
        await Assert.That(_Chips(facets, "origin")).IsEquivalentTo(["ui=ui 1", "rest=rest 1", "mcp=mcp 0", "cli=cli 0", "plugin=plugin 0",
            "replay=replay 0"], CollectionOrdering.Matching);
        await Assert.That(_Chips(facets, "outcome")).IsEquivalentTo(["ok=ok 1", "refused=refused 1", "failed=failed 0", "cancelled=cancelled 0"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task OriginChipsCarryTheColorsOfTheirEntriesAndOutcomeAndInstanceChipsNone()
    {
        CommandCounts counts = CommandsPage.CountsOf([_Entry(1, target: "counter:1")], CommandNarrowing.None);

        IReadOnlyList<NarrowFacet> facets = CommandsPage.FacetsOf(counts, NarrowState.Empty, _En, _Label);

        NarrowFacet origins = facets.Single(static facet => facet.Id == "origin");
        int?[] chipColors = [.. origins.Choices.Select(static choice => choice.Color)];
        int?[] entryColors = [.. origins.Choices.Select(static choice => CommandsPage.OriginColor(choice.Value))];
        bool othersPlain = facets.Where(static facet => facet.Id != "origin").SelectMany(static facet => facet.Choices).All(static choice => choice.Color is null);
        await Assert.That(chipColors).IsEquivalentTo(new int?[] { 1, 2, 3, 4, 5, 6 }, CollectionOrdering.Matching);
        await Assert.That(entryColors).IsEquivalentTo(chipColors, CollectionOrdering.Matching);
        await Assert.That(othersPlain).IsTrue();
        await Assert.That(facets.Select(static facet => facet.Id)).IsEquivalentTo(["origin", "outcome", "instance"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task InstanceChipsAreSingleChoiceInOrdinalOrderOnlyForInstanceTargets()
    {
        CommandCounts counts = CommandsPage.CountsOf([_Entry(3, target: "counter:2"), _Entry(2, target: "counter:1"),
            _Entry(1, target: "no instance")], CommandNarrowing.None);

        IReadOnlyList<NarrowFacet> facets = CommandsPage.FacetsOf(counts, NarrowState.Empty, _En, _Label);
        NarrowFacet instance = facets.Single(static facet => facet.Id == "instance");

        await Assert.That(instance.Multiple).IsFalse();
        await Assert.That(instance.Label).IsEqualTo("Instance");
        await Assert.That(_Chips(facets, "instance")).IsEquivalentTo(["counter:1=label of counter:1 1", "counter:2=label of counter:2 1"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task APressedInstanceTheLogNoLongerHoldsStaysAtZeroAndABlankLabelShowsTheDash()
    {
        CommandCounts counts = CommandsPage.CountsOf([_Entry(1, target: "counter:2")], CommandNarrowing.None);

        IReadOnlyList<NarrowFacet> facets = CommandsPage.FacetsOf(counts, _State("", ("instance", "counter:9")), _En, static _ => " ");

        await Assert.That(_Chips(facets, "instance")).IsEquivalentTo(["counter:2=— 1", "counter:9=— 0"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task GermanChipsUseTheGermanOutcomeWordsAndGroupLabels()
    {
        IReadOnlyList<NarrowFacet> facets = CommandsPage.FacetsOf(CommandCounts.Empty, NarrowState.Empty, _De, _Label);

        await Assert.That(_Chips(facets, "outcome")![1]).IsEqualTo("refused=abgelehnt 0");
        await Assert.That(_Chips(facets, "origin")![0]).IsEqualTo("ui=ui 0");
        await Assert.That(facets[0].Label).IsEqualTo(_De.Column("origin"));
    }

    [Test]
    public async Task FacetsOfRefusesNullArguments()
    {
        await Assert.That(() => CommandsPage.FacetsOf(null!, NarrowState.Empty, _En, _Label)).Throws<ArgumentNullException>();
        await Assert.That(() => CommandsPage.FacetsOf(CommandCounts.Empty, null!, _En, _Label)).Throws<ArgumentNullException>();
        await Assert.That(() => CommandsPage.FacetsOf(CommandCounts.Empty, NarrowState.Empty, null!, _Label)).Throws<ArgumentNullException>();
        await Assert.That(() => CommandsPage.FacetsOf(CommandCounts.Empty, NarrowState.Empty, _En, null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region The selected call across refreshes

    [Test]
    public async Task FindBySequenceFindsFirstMiddleAndLastAndNothingMissing()
    {
        CommandLogEntry[] entries = [_Entry(9), _Entry(7), _Entry(4), _Entry(2), _Entry(1)];

        await Assert.That(CommandsPage.FindBySequence(entries, 9)).IsSameReferenceAs(entries[0]);
        await Assert.That(CommandsPage.FindBySequence(entries, 4)).IsSameReferenceAs(entries[2]);
        await Assert.That(CommandsPage.FindBySequence(entries, 1)).IsSameReferenceAs(entries[4]);
        await Assert.That(CommandsPage.FindBySequence(entries, 5)).IsNull();
        await Assert.That(CommandsPage.FindBySequence(entries, 10)).IsNull();
        await Assert.That(CommandsPage.FindBySequence(entries, 0)).IsNull();
        await Assert.That(CommandsPage.FindBySequence([], 1)).IsNull();
        await Assert.That(CommandsPage.FindBySequence([_Entry(3)], 3)).IsNotNull();
        await Assert.That(() => CommandsPage.FindBySequence(null!, 1)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TheSelectedCallIsFoundAgainAfterNewCallsArriveOnTopAndGoneOnceDropped()
    {
        CommandLogEntry selected = _Entry(5, outcome: CommandOutcome.Refused);
        CommandLogEntry[] before = [_Entry(6), selected, _Entry(4)];
        CommandLogEntry[] after = [_Entry(8, name: "ui.navigate", parameters: "{}"), _Entry(7, name: "ui.details.resize", parameters: "{}"), .. before];
        CommandLogEntry[] dropped = [_Entry(8), _Entry(7), _Entry(6)];

        await Assert.That(CommandsPage.FindBySequence(after, selected.Sequence)).IsSameReferenceAs(selected);
        await Assert.That(CommandsPage.FindBySequence(dropped, selected.Sequence)).IsNull();
    }

    #endregion
}
