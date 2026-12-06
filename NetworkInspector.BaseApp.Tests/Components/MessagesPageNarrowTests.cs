// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using TestLimits = NetworkInspector.BaseApp.Tests.Agents.TestLimits;

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The narrowing of the Messages page: the bar's state as a narrowing of the rows
/// (<see cref="MessagesPage.NarrowingOf"/>)
/// and the chip groups with their counts (<see cref="MessagesPage.FacetsOf"/>), and the entries word of the no-match
/// sentence.</summary>
/// <remarks>Host effect: Contained (in-process hub, no browser).</remarks>
public sealed class MessagesPageNarrowTests
{
    #region Helpers

    /// <summary>The English texts.</summary>
    private static readonly BaseTexts _En = new();

    /// <summary>A hub with the default text size.</summary>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub() =>
        new(TimeProvider.System, TestLimits.Set(BaseAppLimits.MessagesEntries, "1000").Limit,
            TestLimits.Set(BaseAppLimits.MessagesTextSize, "4096").Limit, null);

    /// <summary>A bar state of a text and pressed values.</summary>
    /// <param name="text">The text.</param>
    /// <param name="picked">Facet id and value pairs.</param>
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

    /// <summary>An instance label that names the text.</summary>
    private static readonly Func<string, string> _Label = static instance => "label of " + instance;

    #endregion

    #region The bar's state as a narrowing

    [Test]
    public async Task AnEmptyStateNarrowsNothing()
    {
        MessageNarrowing narrowing = MessagesPage.NarrowingOf(NarrowState.Empty);

        await Assert.That(narrowing.IsEmpty).IsTrue();
        await Assert.That(() => MessagesPage.NarrowingOf(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TheStateGivesTextTypesSourceAndInstanceAndIgnoresAnotherFacet()
    {
        NarrowState state = _State("disk", ("type", "error"), ("type", "info"), ("source", "app"), ("instance", "counter:1"), ("other", "x"));
        MessageNarrowing narrowing = MessagesPage.NarrowingOf(state);

        await Assert.That(narrowing.Matcher).IsSameReferenceAs(state.Matcher);
        await Assert.That(state.Matcher?.Text).IsEqualTo("disk");
        await Assert.That(narrowing.TypePasses(MessageType.Error)).IsTrue();
        await Assert.That(narrowing.TypePasses(MessageType.Info)).IsTrue();
        await Assert.That(narrowing.TypePasses(MessageType.Warning)).IsFalse();
        await Assert.That(narrowing.Source).IsEqualTo("app");
        await Assert.That(narrowing.Instance).IsEqualTo("counter:1");
    }

    [Test]
    public async Task AStateWithAnInvalidPatternHidesNothingAndAValidOneMatchesItsMode()
    {
        NarrowState invalid = TestMatchers.State("(", FrozenDictionary<string, IReadOnlySet<string>>.Empty, TextMatchMode.Pattern);
        NarrowState anchored = TestMatchers.State("^disk", FrozenDictionary<string, IReadOnlySet<string>>.Empty, TextMatchMode.Pattern);
        MessageRowFields disk = new(new MessageId(1), MessageType.Error, "app", "Disk full", null, null);
        MessageRowFields slow = disk with { Text = "Slow disk" };

        MessageNarrowing none = MessagesPage.NarrowingOf(invalid);
        MessageNarrowing pattern = MessagesPage.NarrowingOf(anchored);

        await Assert.That(none.IsEmpty).IsTrue();
        await Assert.That(none.TextPasses(slow)).IsTrue();
        await Assert.That(pattern.IsEmpty).IsFalse();
        await Assert.That(pattern.TextPasses(disk)).IsTrue();
        await Assert.That(pattern.TextPasses(slow)).IsFalse();
    }

    [Test]
    public async Task AStateWithOnlyAWarningPassesOnlyWarnings()
    {
        MessageNarrowing narrowing = MessagesPage.NarrowingOf(_State(string.Empty, ("type", "warning")));

        await Assert.That(narrowing.IsEmpty).IsFalse();
        await Assert.That(narrowing.TypePasses(MessageType.Warning)).IsTrue();
        await Assert.That(narrowing.TypePasses(MessageType.Error)).IsFalse();
        await Assert.That(narrowing.Source).IsNull();
        await Assert.That(narrowing.Instance).IsNull();
    }

    #endregion

    #region Chip groups

    [Test]
    public async Task ChipsShowThreeTypesAndEachSourceAndInstanceInOrderWithTheirCounts()
    {
        MessageHub hub = _Hub();
        hub.Emit(MessageType.Error, "plugin", "Disk full", "counter:1");
        hub.Emit(MessageType.Error, "app", "Jammed");
        hub.Emit(MessageType.Warning, "app", "Slow", "counter:2");
        MessageRowSource source = new(hub);
        source.Narrow(MessagesPage.NarrowingOf(_State(string.Empty, ("type", "error"))));
        IReadOnlyList<NarrowFacet> facets = MessagesPage.FacetsOf(source, _State(string.Empty, ("type", "error")), _En, _Label);

        await Assert.That(facets.Select(static facet => facet.Id)).IsEquivalentTo(["type", "source", "instance"], CollectionOrdering.Matching);
        await Assert.That(facets.Select(static facet => facet.Label)).IsEquivalentTo(["Type", "Source", "Instance"], CollectionOrdering.Matching);
        await Assert.That(facets.Select(static facet => facet.Multiple)).IsEquivalentTo([true, false, false], CollectionOrdering.Matching);
        await Assert.That(_Chips(facets, "type")).IsEquivalentTo(["error=Error 2", "warning=Warning 1", "info=Info 0"], CollectionOrdering.Matching);
        await Assert.That(_Chips(facets, "source")).IsEquivalentTo(["app=app 1", "plugin=plugin 1"], CollectionOrdering.Matching);
        await Assert.That(_Chips(facets, "instance"))
            .IsEquivalentTo(["counter:1=label of counter:1 1", "counter:2=label of counter:2 0"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task WithoutSourcesOrInstancesOnlyTheTypeGroupShows()
    {
        MessageRowSource source = new(_Hub());
        source.Refresh();
        IReadOnlyList<NarrowFacet> facets = MessagesPage.FacetsOf(source, NarrowState.Empty, _En, _Label);

        await Assert.That(facets.Count).IsEqualTo(1);
        await Assert.That(_Chips(facets, "type")).IsEquivalentTo(["error=Error 0", "warning=Warning 0", "info=Info 0"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task APressedValueTheListNoLongerHoldsStaysWithZeroAndBlankOrEmptyValuesGetNoWord()
    {
        MessageHub hub = _Hub();
        hub.Emit(MessageType.Info, "  ", "blank source");
        hub.Emit(MessageType.Info, string.Empty, "empty source");
        MessageRowSource source = new(hub);
        source.Refresh();
        NarrowState state = _State(string.Empty, ("source", "gone"), ("instance", "counter:9"));
        IReadOnlyList<NarrowFacet> facets = MessagesPage.FacetsOf(source, state, _En, static _ => " ");

        await Assert.That(_Chips(facets, "source")).IsEquivalentTo(["  =— 1", "gone=gone 0"], CollectionOrdering.Matching);
        await Assert.That(_Chips(facets, "instance")).IsEquivalentTo(["counter:9=— 0"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task FacetsRefuseNullArguments()
    {
        MessageRowSource source = new(_Hub());

        await Assert.That(() => MessagesPage.FacetsOf(null!, NarrowState.Empty, _En, _Label)).Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.FacetsOf(source, null!, _En, _Label)).Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.FacetsOf(source, NarrowState.Empty, null!, _Label)).Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.FacetsOf(source, NarrowState.Empty, _En, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TheNoMatchSentenceNamesMessagesInBothLanguages()
    {
        BaseTextsGerman german = new();

        await Assert.That(_En.NoMatch(_En.MessagesWord)).IsEqualTo("No messages match; clear the filter to see all.");
        await Assert.That(german.NoMatch(german.MessagesWord)).IsEqualTo("Keine Meldungen passen; heben Sie den Filter auf, um alle zu sehen.");
    }

    #endregion
}
