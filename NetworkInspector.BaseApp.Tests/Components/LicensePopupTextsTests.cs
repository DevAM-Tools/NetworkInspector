// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The texts of the license popup in English and German: the entry count of the summary line (one, none, many,
/// thousands),
/// the statement, which asks to read and accept and promises no page before acceptance, and the headings of the license
/// table.</summary>
/// <remarks>Pure functions in the test process (Contained).</remarks>
public sealed class LicensePopupTextsTests
{
    [Test]
    public async Task TheEnglishEntryCountIsSingularForOneAndGroupsThousands()
    {
        BaseTexts t = new();

        await Assert.That(t.EntryCount(0)).IsEqualTo("0 entries");
        await Assert.That(t.EntryCount(1)).IsEqualTo("1 entry");
        await Assert.That(t.EntryCount(2)).IsEqualTo("2 entries");
        await Assert.That(t.EntryCount(12_345)).IsEqualTo("12 345 entries");
    }

    [Test]
    public async Task TheGermanEntryCountIsSingularForOneAndGroupsThousands()
    {
        BaseTextsGerman t = new();

        await Assert.That(t.EntryCount(0)).IsEqualTo("0 Einträge");
        await Assert.That(t.EntryCount(1)).IsEqualTo("1 Eintrag");
        await Assert.That(t.EntryCount(312)).IsEqualTo("312 Einträge");
        await Assert.That(t.EntryCount(12_345)).IsEqualTo("12 345 Einträge");
    }

    [Test]
    public async Task TheHeadingsNameTheHolderInFullAndTakeTheOtherLabels()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(english.LicenseHeading("holder")).IsEqualTo("Copyright holder");
        await Assert.That(english.LicenseColumn("holder")).IsEqualTo("Holder");
        await Assert.That(english.LicenseHeading("license")).IsEqualTo("License");
        await Assert.That(english.LicenseHeading("unknown")).IsEqualTo("unknown");
        await Assert.That(german.LicenseHeading("holder")).IsEqualTo("Urheberrechtsinhaber");
        await Assert.That(german.LicenseHeading("license")).IsEqualTo("Lizenz");
    }

    [Test]
    public async Task TheStatementAsksToReadAndAcceptAndPromisesNoPage()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(english.LicenseStatement).IsEqualTo("Read the licenses of this application and its components, then accept them to use it.");
        await Assert.That(german.LicenseStatement).IsEqualTo(
            "Lesen Sie die Lizenzen dieser Anwendung und ihrer Bestandteile und nehmen Sie sie an, um sie zu verwenden.");
    }
}
