// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>The counted texts of the Messages page in English and German: singular for one, plural with the display
/// count (a space
/// groups the thousands) for more.</summary>
public sealed class BaseTextsMessagesTests
{
    [Test]
    public async Task TheEnglishClearTooltipsNameOneInTheSingularAndMoreInThePlural()
    {
        BaseTexts t = new();

        await Assert.That(t.ClearMessagesIdle(1)).IsEqualTo("Clear the 1 message (asks once more); the log file keeps it");
        await Assert.That(t.ClearMessagesIdle(2)).IsEqualTo("Clear all 2 messages (asks once more); the log file keeps them");
        await Assert.That(t.ClearMessagesArmed(1)).IsEqualTo("Click again to clear the 1 message; the log file keeps it");
        await Assert.That(t.ClearMessagesArmed(12_345)).IsEqualTo("Click again to clear all 12 345 messages; the log file keeps them");
    }

    [Test]
    public async Task TheGermanClearTooltipsNameOneInTheSingularAndMoreInThePlural()
    {
        BaseTextsGerman t = new();

        await Assert.That(t.ClearMessagesIdle(1)).IsEqualTo("Die 1 Meldung leeren (fragt noch einmal); die Protokolldatei behält sie");
        await Assert.That(t.ClearMessagesIdle(2)).IsEqualTo("Alle 2 Meldungen leeren (fragt noch einmal); die Protokolldatei behält sie");
        await Assert.That(t.ClearMessagesArmed(1)).IsEqualTo("Noch einmal klicken, um die 1 Meldung zu leeren; die Protokolldatei behält sie");
        await Assert.That(t.ClearMessagesArmed(1_000))
            .IsEqualTo("Noch einmal klicken, um alle 1 000 Meldungen zu leeren; die Protokolldatei behält sie");
    }

    [Test]
    public async Task CopiedLinesNamesOneInTheSingularAndMoreInThePlural()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(english.CopiedLines(1)).IsEqualTo("1 line copied");
        await Assert.That(english.CopiedLines(2)).IsEqualTo("2 lines copied");
        await Assert.That(english.CopiedLines(10_000)).IsEqualTo("10 000 lines copied");
        await Assert.That(german.CopiedLines(1)).IsEqualTo("1 Zeile kopiert");
        await Assert.That(german.CopiedLines(2)).IsEqualTo("2 Zeilen kopiert");
    }
}
