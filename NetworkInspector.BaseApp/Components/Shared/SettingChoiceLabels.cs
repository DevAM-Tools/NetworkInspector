// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The display name of one choice of a setting in a window's language: the theme as
/// <see cref="BaseTexts.ThemeDark"/> and
/// <see cref="BaseTexts.ThemeLight"/>, a language by its native name (<c>English</c>, <c>Deutsch</c>), any other choice
/// as its
/// value. The choice list of <see cref="SettingEditor"/> shows these names and sends the value.</summary>
/// <remarks>Pure; thread-safe. The core's <see cref="SettingRow.ChoiceLabels"/> carries the English names for agents; a
/// window
/// resolves the names of its own language here, because the core does not know a window's language.
/// Sync: the label rules of
/// <c>SettingsService</c> (<c>_ChoiceLabelsOf</c>, <c>_ThemeLabel</c>) in NetworkInspector.BaseApp.Core, the theme
/// names <c>dark</c>
/// and <c>light</c> of <c>BaseSettings</c>, and the keys <c>ui.theme</c> and <c>ui.language</c> (internal there, so the
/// web package
/// repeats them).</remarks>
/// <seealso cref="SettingRow"/>
internal static class SettingChoiceLabels
{
    /// <summary>The key of the theme setting.</summary>
    private const string _ThemeKey = "ui.theme";

    /// <summary>The key of the language setting.</summary>
    private const string _LanguageKey = "ui.language";

    /// <summary>The name of one choice of a setting.</summary>
    /// <param name="key">The setting key.</param>
    /// <param name="value">The choice as the row lists it (a value of <see cref="SettingRow.Choices"/>).</param>
    /// <param name="texts">The base texts of the window's language.</param>
    /// <param name="languages">The registered languages (<see cref="TextRegistry.Languages"/>).</param>
    /// <returns>The name to show; the value itself for a theme or a language the base does not know and for every other
    /// key.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Cost: a linear search of the languages for a language row; a registry holds a few languages.</remarks>
    internal static string Label(string key, string value, BaseTexts texts, IReadOnlyList<TextLanguage> languages)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(languages);
        return key switch
        {
            _ThemeKey => _ThemeLabel(value, texts),
            _LanguageKey => _LanguageLabel(value, languages),
            _ => value,
        };
    }

    /// <summary>The name of a theme in the window's language, or the value for a theme the base does not
    /// know.</summary>
    /// <param name="value">The theme name.</param>
    /// <param name="texts">The base texts of the window's language.</param>
    /// <returns>The name.</returns>
    private static string _ThemeLabel(string value, BaseTexts texts) => value switch
    {
        "dark" => texts.ThemeDark,
        "light" => texts.ThemeLight,
        _ => value,
    };

    /// <summary>The native name of a language, or the code for a language no registry entry has.</summary>
    /// <param name="code">The language code, compared ordinally.</param>
    /// <param name="languages">The registered languages.</param>
    /// <returns>The name.</returns>
    private static string _LanguageLabel(string code, IReadOnlyList<TextLanguage> languages)
    {
        foreach (TextLanguage language in languages)
        {
            if (string.Equals(language.Code, code, StringComparison.Ordinal))
            {
                return language.NativeName;
            }
        }

        return code;
    }
}
