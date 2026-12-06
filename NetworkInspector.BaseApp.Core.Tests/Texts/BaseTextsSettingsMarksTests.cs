// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>The composed texts of the Settings page in English and German: the activation mark that names a reset
/// action, and the
/// tooltips of the profile tools that name the profile.</summary>
public sealed class BaseTextsSettingsMarksTests
{
    [Test]
    public async Task TheActivationMarkNamesTheResetActionInBothLanguages()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(english.ActivationAfter(english.ResetInstance("counter 1"))).IsEqualTo("Takes effect after Reset counter 1");
        await Assert.That(german.ActivationAfter(german.ResetInstance("counter 1"))).IsEqualTo("Wirkt nach: counter 1 zurücksetzen");
        await Assert.That(german.ActivationRestart).IsEqualTo("Wirkt nach einem Neustart");
        await Assert.That(german.ActivationNextReset).IsEqualTo("Wirkt beim nächsten Zurücksetzen");
    }

    [Test]
    public async Task TheProfileToolsNameTheProfileInBothLanguages()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();

        await Assert.That(english.SwitchToProfile("work")).IsEqualTo("Switch to profile work");
        await Assert.That(english.RenameProfile("work")).IsEqualTo("Rename profile work");
        await Assert.That(english.DeleteProfile("work")).IsEqualTo("Delete profile work");
        await Assert.That(german.SwitchToProfile("work")).IsEqualTo("Zu Profil work wechseln");
        await Assert.That(german.RenameProfile("work")).IsEqualTo("Profil work umbenennen");
        await Assert.That(german.DeleteProfile("work")).IsEqualTo("Profil work löschen");
        await Assert.That(german.ProfileIsActive).IsEqualTo("Dieses Profil ist aktiv");
    }
}
