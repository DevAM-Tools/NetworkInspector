// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>The note of selected rows that left a list, in English and German: one row, more rows, and
/// thousands.</summary>
public sealed class ListTextsTests
{
    [Test]
    public async Task TheSelectionLeftNoteNamesOneMoreAndThousandsInEnglish()
    {
        BaseTexts t = new();

        await Assert.That(t.ListSelectionLeft(1)).IsEqualTo("1 selected row left the list");
        await Assert.That(t.ListSelectionLeft(2)).IsEqualTo("2 selected rows left the list");
        await Assert.That(t.ListSelectionLeft(49_801)).IsEqualTo("49,801 selected rows left the list");
    }

    [Test]
    public async Task TheSelectionLeftNoteNamesOneAndMoreInGerman()
    {
        BaseTextsGerman t = new();

        await Assert.That(t.ListSelectionLeft(1)).IsEqualTo("1 ausgewählte Zeile ist nicht mehr in der Liste");
        await Assert.That(t.ListSelectionLeft(3)).IsEqualTo("3 ausgewählte Zeilen sind nicht mehr in der Liste");
    }
}
