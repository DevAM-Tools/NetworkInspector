// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The name of a setting's choice in the window language: the theme from the base texts, a language by its
/// native name,
/// any other choice as its value.</summary>
public sealed class SettingChoiceLabelsTests
{
    /// <summary>The registered languages of the base.</summary>
    private static readonly TextLanguage[] _Languages = [new("en", "English"), new("de", "Deutsch")];

    [Test]
    [Arguments("dark", "Dark", "Dunkel")]
    [Arguments("light", "Light", "Hell")]
    public async Task ThemeReadsInTheWindowLanguage(string value, string english, string german)
    {
        string inEnglish = SettingChoiceLabels.Label("ui.theme", value, new(), _Languages);
        string inGerman = SettingChoiceLabels.Label("ui.theme", value, new BaseTextsGerman(), _Languages);

        await Assert.That(inEnglish).IsEqualTo(english);
        await Assert.That(inGerman).IsEqualTo(german);
    }

    [Test]
    public async Task AThemeTheBaseDoesNotKnowKeepsItsName()
    {
        string shown = SettingChoiceLabels.Label("ui.theme", "sepia", new BaseTextsGerman(), _Languages);

        await Assert.That(shown).IsEqualTo("sepia");
    }

    [Test]
    [Arguments("en", "English")]
    [Arguments("de", "Deutsch")]
    public async Task ALanguageReadsAsItsNativeNameInEveryWindowLanguage(string code, string name)
    {
        string inEnglish = SettingChoiceLabels.Label("ui.language", code, new(), _Languages);
        string inGerman = SettingChoiceLabels.Label("ui.language", code, new BaseTextsGerman(), _Languages);

        await Assert.That(inEnglish).IsEqualTo(name);
        await Assert.That(inGerman).IsEqualTo(name);
    }

    [Test]
    [Arguments("xx")]
    [Arguments("DE")]
    public async Task ALanguageNoRegistryEntryHasKeepsItsCode(string code)
    {
        string shown = SettingChoiceLabels.Label("ui.language", code, new(), _Languages);
        string none = SettingChoiceLabels.Label("ui.language", code, new(), []);

        await Assert.That(shown).IsEqualTo(code);
        await Assert.That(none).IsEqualTo(code);
    }

    [Test]
    [Arguments("ui.scale", "120 %")]
    [Arguments("log.level", "dark")]
    [Arguments("UI.THEME", "dark")]
    public async Task AnyOtherKeyShowsTheValue(string key, string value)
    {
        string shown = SettingChoiceLabels.Label(key, value, new BaseTextsGerman(), _Languages);

        await Assert.That(shown).IsEqualTo(value);
    }

    [Test]
    public async Task LabelRefusesNull()
    {
        BaseTexts texts = new();

        await Assert.That(() => SettingChoiceLabels.Label(null!, "dark", texts, _Languages))
            .Throws<ArgumentNullException>();
        await Assert.That(() => SettingChoiceLabels.Label("ui.theme", null!, texts, _Languages))
            .Throws<ArgumentNullException>();
        await Assert.That(() => SettingChoiceLabels.Label("ui.theme", "dark", null!, _Languages)).Throws<ArgumentNullException>();
        await Assert.That(() => SettingChoiceLabels.Label("ui.theme", "dark", texts, null!)).Throws<ArgumentNullException>();
    }
}
