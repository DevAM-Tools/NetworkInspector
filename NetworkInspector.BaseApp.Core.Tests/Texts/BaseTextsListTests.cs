// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>The counted texts of the lists in English and German: the toast after a list copy names one row in the
/// singular and every
/// other count in the plural; the column titles that head the list tables; the tooltips of the details field names, per
/// page.</summary>
public sealed class BaseTextsListTests
{
    [Test]
    [Arguments(0L, "Copied 0 rows.", "0 Zeilen kopiert.")]
    [Arguments(1L, "Copied 1 row.", "1 Zeile kopiert.")]
    [Arguments(2L, "Copied 2 rows.", "2 Zeilen kopiert.")]
    [Arguments(1_000L, "Copied 1,000 rows.", "1,000 Zeilen kopiert.")]
    public async Task ListCopiedNamesOneRowInTheSingularAndEveryOtherCountInThePlural(long count, string english,
        string german)
    {
        string shownEnglish = new BaseTexts().ListCopied(count);
        string shownGerman = new BaseTextsGerman().ListCopied(count);

        await Assert.That(shownEnglish).IsEqualTo(english);
        await Assert.That(shownGerman).IsEqualTo(german);
    }

    [Test]
    [Arguments("message", "Message", "Meldung")]
    [Arguments("job", "Job", "Auftrag")]
    [Arguments("state", "State", "Zustand")]
    [Arguments("unknown", "unknown", "unknown")]
    public async Task ColumnTitlesHeadTheMainColumnsOfTheListTablesInBothLanguages(string column, string english,
        string german)
    {
        string shownEnglish = new BaseTexts().Column(column);
        string shownGerman = new BaseTextsGerman().Column(column);

        await Assert.That(shownEnglish).IsEqualTo(english);
        await Assert.That(shownGerman).IsEqualTo(german);
    }

    [Test]
    [Arguments("messages", "count", "Counts the arrivals of equal messages: an equal message adds to this entry instead of starting a new one",
        "Zählt das Eintreffen gleicher Meldungen: eine gleiche Meldung zählt zu diesem Eintrag, statt einen neuen zu beginnen")]
    [Arguments("jobs", "count", "What the job counted so far, with its total when it knows one",
        "Was der Auftrag bisher gezählt hat, mit seiner Summe, wenn er sie kennt")]
    [Arguments("commands", "origin", "Where the call came from: the window, REST, MCP, or the command line",
        "Woher der Aufruf kam: das Fenster, REST, MCP oder die Befehlszeile")]
    [Arguments("plugins", "origin",
        "Where the plugin came from: built into the application, an application plugin folder, or the setting plugins.paths",
        "Woher das Plugin kam: in die Anwendung eingebaut, ein Plugin-Ordner der Anwendung oder die Einstellung plugins.paths")]
    public async Task FieldTipSaysWhatTheValueMeansOnItsPageInBothLanguages(string page, string field, string english,
        string german)
    {
        string? shownEnglish = new BaseTexts().FieldTip(page, field);
        string? shownGerman = new BaseTextsGerman().FieldTip(page, field);

        await Assert.That(shownEnglish).IsEqualTo(english);
        await Assert.That(shownGerman).IsEqualTo(german);
    }

    [Test]
    [Arguments("messages", "text")]
    [Arguments("messages", "type")]
    [Arguments("jobs", "name")]
    [Arguments("commands", "name")]
    [Arguments("plugins", "reason")]
    [Arguments("settings", "count")]
    [Arguments("messages", "unknown")]
    [Arguments("", "")]
    public async Task FieldTipIsNullForANameThatExplainsItselfAndForAnUnknownPageOrField(string page, string field)
    {
        string? shownEnglish = new BaseTexts().FieldTip(page, field);
        string? shownGerman = new BaseTextsGerman().FieldTip(page, field);

        await Assert.That(shownEnglish).IsNull();
        await Assert.That(shownGerman).IsNull();
    }
}
