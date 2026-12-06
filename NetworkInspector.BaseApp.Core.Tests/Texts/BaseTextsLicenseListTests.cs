// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>The counted and composed texts of the component list's filter in English and German: the match count for
/// one of one,
/// some of many, and thousands (a space groups them), and the sentence of a text no entry matches, which carries the
/// text as typed.</summary>
public sealed class BaseTextsLicenseListTests
{
    [Test]
    public async Task TheEnglishMatchCountNamesOneOfOneSomeOfManyAndThousands()
    {
        BaseTexts t = new();

        await Assert.That(t.EntriesMatch(1, 1)).IsEqualTo("1 of 1 entry matches");
        await Assert.That(t.EntriesMatch(1, 2)).IsEqualTo("1 of 2 entries match");
        await Assert.That(t.EntriesMatch(3, 312)).IsEqualTo("3 of 312 entries match");
        await Assert.That(t.EntriesMatch(1_200, 12_345)).IsEqualTo("1 200 of 12 345 entries match");
    }

    [Test]
    public async Task TheGermanMatchCountNamesOneOfOneAndSomeOfMany()
    {
        BaseTextsGerman t = new();

        await Assert.That(t.EntriesMatch(1, 1)).IsEqualTo("1 von 1 Eintrag passt");
        await Assert.That(t.EntriesMatch(3, 312)).IsEqualTo("3 von 312 Einträgen passen");
    }

    [Test]
    public async Task TheNoMatchSentenceCarriesTheTextAsTypedInBothLanguages()
    {
        await Assert.That(new BaseTexts().NoEntryMatches("zzz")).IsEqualTo("No entry matches \"zzz\".");
        await Assert.That(new BaseTexts().NoEntryMatches("<b>{0}</b>")).IsEqualTo("No entry matches \"<b>{0}</b>\".");
        await Assert.That(new BaseTextsGerman().NoEntryMatches("zzz")).IsEqualTo("Kein Eintrag passt zu „zzz“.");
    }
}
