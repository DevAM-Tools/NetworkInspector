// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>The counted and composed texts of the narrow bar in English and German: the hidden count for none, one,
/// more, and
/// thousands (a space groups them), the sentence of a narrowing that hides every entry, and the more line of a capped
/// chip group
/// (one and more).</summary>
public sealed class BaseTextsNarrowTests
{
    [Test]
    public async Task TheEnglishHiddenCountNamesNoneOneMoreAndThousands()
    {
        BaseTexts t = new();

        await Assert.That(t.Hidden(0)).IsEqualTo("0 hidden");
        await Assert.That(t.Hidden(1)).IsEqualTo("1 hidden");
        await Assert.That(t.Hidden(6)).IsEqualTo("6 hidden");
        await Assert.That(t.Hidden(12_345)).IsEqualTo("12 345 hidden");
    }

    [Test]
    public async Task TheGermanHiddenCountNamesOneAndMore()
    {
        BaseTextsGerman t = new();

        await Assert.That(t.Hidden(1)).IsEqualTo("1 ausgeblendet");
        await Assert.That(t.Hidden(1_000)).IsEqualTo("1 000 ausgeblendet");
    }

    [Test]
    public async Task TheNoMatchSentenceNamesTheEntriesInBothLanguages()
    {
        await Assert.That(new BaseTexts().NoMatch("messages")).IsEqualTo("No messages match; clear the filter to see all.");
        await Assert.That(new BaseTextsGerman().NoMatch("Meldungen"))
            .IsEqualTo("Keine Meldungen passen; heben Sie den Filter auf, um alle zu sehen.");
    }

    [Test]
    public async Task TheMoreLineNamesOneAndMoreInBothLanguages()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(english.MoreChoices(1)).IsEqualTo("1 more — filter to reach it");
        await Assert.That(english.MoreChoices(2)).IsEqualTo("2 more — filter to reach them");
        await Assert.That(english.MoreChoices(1_234)).IsEqualTo("1 234 more — filter to reach them");
        await Assert.That(german.MoreChoices(1)).IsEqualTo("1 weitere — filtern Sie, um sie zu erreichen");
        await Assert.That(german.MoreChoices(12)).IsEqualTo("12 weitere — filtern Sie, um sie zu erreichen");
    }

    [Test]
    public async Task TheBarTextsHaveTheirEnglishAndGermanWords()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(new[] { english.FilterPlaceholder, english.NarrowClear, english.NarrowClearTip, english
            .NothingNarrowed, english.NarrowTool })
            .IsEquivalentTo(["Filter", "Clear filter", "Show every entry again", "Nothing is filtered", "Filter"], CollectionOrdering.Matching);
        await Assert.That(new[] { german.FilterPlaceholder, german.NarrowClear, german.NarrowClearTip, german
            .NothingNarrowed, german.NarrowTool })
            .IsEquivalentTo(["Filter", "Filter aufheben", "Wieder alle Einträge zeigen", "Nichts ist gefiltert", "Filter"],
                CollectionOrdering.Matching);
    }

    [Test]
    public async Task TheFilterModeTextsHaveTheirEnglishAndGermanWords()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(new[] { english.FilterModes, english.FilterContains, english.FilterStartsWith, english
            .FilterEndsWith, english.FilterPattern,
            english.FilterPatternTip, english.FilterMode(english.FilterStartsWith) })
            .IsEquivalentTo(["Filter modes", "Contains", "Starts with", "Ends with", "Pattern", "A regular expression; case is ignored",
                "Filter mode: Starts with"], CollectionOrdering.Matching);
        await Assert.That(new[] { german.FilterModes, german.FilterContains, german.FilterStartsWith, german
            .FilterEndsWith, german.FilterPattern,
            german.FilterPatternTip, german.FilterMode(german.FilterPattern) })
            .IsEquivalentTo(["Filtermodi", "Enthält", "Beginnt mit", "Endet mit", "Muster", "Ein regulärer Ausdruck; Groß- und Kleinschreibung zählen nicht",
                "Filtermodus: Muster"], CollectionOrdering.Matching);
    }
}
