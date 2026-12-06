// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>The texts of the dashboard's layout transfer in English and German: the import question for one and more
/// widgets with and
/// without hidden ones, the toast after an import with 0, 1, and more Warnings, and the sentence of an export above the
/// import
/// limit.</summary>
public sealed class BaseTextsLayoutTransferTests
{
    [Test]
    public async Task TheEnglishQuestionCountsWhatGoesComesAndCannotBeShown()
    {
        BaseTexts t = new();

        await Assert.That(t.ImportQuestion(4, 3, 0)).IsEqualTo("4 widgets go, 3 come.");
        await Assert.That(t.ImportQuestion(1, 1, 0)).IsEqualTo("1 widget goes, 1 comes.");
        await Assert.That(t.ImportQuestion(0, 2, 1)).IsEqualTo("0 widgets go, 2 come, 1 cannot be shown.");
    }

    [Test]
    public async Task TheGermanQuestionCountsWhatGoesComesAndCannotBeShown()
    {
        BaseTextsGerman t = new();

        await Assert.That(t.ImportQuestion(4, 3, 0)).IsEqualTo("4 Widgets gehen, 3 kommen.");
        await Assert.That(t.ImportQuestion(1, 1, 1)).IsEqualTo("1 Widget geht, 1 kommt, 1 kann nicht angezeigt werden.");
        await Assert.That(t.ImportQuestion(2, 0, 2)).IsEqualTo("2 Widgets gehen, 0 kommen, 2 können nicht angezeigt werden.");
    }

    [Test]
    public async Task TheImportToastCountsTheWarnings()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(english.LayoutImported(0)).IsEqualTo("Layout imported.");
        await Assert.That(english.LayoutImported(1)).IsEqualTo("Layout imported; 1 Warning on the Messages page.");
        await Assert.That(english.LayoutImported(2)).IsEqualTo("Layout imported; 2 Warnings on the Messages page.");
        await Assert.That(german.LayoutImported(0)).IsEqualTo("Layout importiert.");
        await Assert.That(german.LayoutImported(1)).IsEqualTo("Layout importiert; 1 Warnung auf der Seite Meldungen.");
        await Assert.That(german.LayoutImported(3)).IsEqualTo("Layout importiert; 3 Warnungen auf der Seite Meldungen.");
    }

    [Test]
    public async Task TheExportSentencesNameTheFileAndTheLimit()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(english.LayoutExported("C:\\t\\team.layout.json")).IsEqualTo("Layout exported to C:\\t\\team.layout.json.");
        await Assert.That(english.LayoutAboveImportLimit("17 KiB", "16 KiB"))
            .IsEqualTo("At 17 KiB it is larger than ui.layoutImportSize (16 KiB): an import would refuse it.");
        await Assert.That(german.LayoutExported("a.json")).IsEqualTo("Layout nach a.json exportiert.");
        await Assert.That(german.LayoutAboveImportLimit("17 KiB", "16 KiB"))
            .IsEqualTo("Mit 17 KiB ist es größer als ui.layoutImportSize (16 KiB): ein Import würde es ablehnen.");
    }
}
