// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>The texts of the shell's navigation in English and German: the label of the Exit control, which names the
/// application,
/// and the drawer's Menu node and Pages heading.</summary>
public sealed class BaseTextsShellNavTests
{
    [Test]
    public async Task TheDrawerNamesItsMenuNodeAndItsPagesInBothLanguages()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(english.Menu).IsEqualTo("Menu");
        await Assert.That(english.Pages).IsEqualTo("Pages");
        await Assert.That(german.Menu).IsEqualTo("Menü");
        await Assert.That(german.Pages).IsEqualTo("Seiten");
    }

    [Test]
    public async Task TheExitLabelNamesTheApplicationInBothLanguages()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(english.ExitApplication("Sample Application")).IsEqualTo("Exit Sample Application");
        await Assert.That(german.ExitApplication("Sample Application")).IsEqualTo("Sample Application beenden");
    }
}
