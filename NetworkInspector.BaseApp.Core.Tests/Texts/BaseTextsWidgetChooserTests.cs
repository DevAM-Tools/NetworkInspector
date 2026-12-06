// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>The texts of the dashboard's widget chooser in English and German: the count beside its icon, its tooltip
/// for one and for
/// more widgets, the reason it is disabled, and the word read for the shown mark.</summary>
public sealed class BaseTextsWidgetChooserTests
{
    [Test]
    public async Task TheCountIsShownOverTotalWithoutSpaces()
    {
        await Assert.That(new BaseTexts().ChooserCount(3, 7)).IsEqualTo("3/7");
        await Assert.That(new BaseTexts().ChooserCount(0, 0)).IsEqualTo("0/0");
        await Assert.That(new BaseTextsGerman().ChooserCount(1, 64)).IsEqualTo("1/64");
    }

    [Test]
    public async Task TheEnglishTooltipNamesOneAndMoreWidgets()
    {
        BaseTexts t = new();

        await Assert.That(t.ChooserTip(1, 1)).IsEqualTo("1 of 1 widget shown");
        await Assert.That(t.ChooserTip(3, 4)).IsEqualTo("3 of 4 widgets shown");
    }

    [Test]
    public async Task TheGermanTooltipNamesOneAndMoreWidgets()
    {
        BaseTextsGerman t = new();

        await Assert.That(t.ChooserTip(1, 1)).IsEqualTo("1 von 1 Widget sichtbar");
        await Assert.That(t.ChooserTip(3, 4)).IsEqualTo("3 von 4 Widgets sichtbar");
    }

    [Test]
    public async Task TheEmptyReasonAndTheShownWordExistInBothLanguages()
    {
        await Assert.That(new BaseTexts().NoWidgets).IsEqualTo("No widget on the dashboard");
        await Assert.That(new BaseTextsGerman().NoWidgets).IsEqualTo("Kein Widget auf dem Dashboard");
        await Assert.That(new BaseTexts().ChooserShown).IsEqualTo("shown");
        await Assert.That(new BaseTextsGerman().ChooserShown).IsEqualTo("sichtbar");
    }
}
