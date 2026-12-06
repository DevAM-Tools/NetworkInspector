// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.UserSettings;

/// <summary>
/// The value rules the settings library does not model, one entry per key: <c>ui.language</c> names a known language;
/// the path
/// lists <c>plugins.paths</c>, <c>access.agentReadFolders</c>, and <c>access.agentWriteFolders</c> hold fully qualified
/// paths
/// without duplicates. <see cref="TryCheck"/> is the one check of every way a value enters: <c>settings.set</c> and the
/// Settings
/// page (<see cref="SettingsService.TrySetPending"/>), a run override (<see cref="RunOverrides.ExtraRule"/>), and the
/// check of
/// stored values when a profile opens. <c>ui.scale</c> needs no entry: its enum choices
/// (<see cref="ScaleRule.Choices"/>) refuse
/// every other value at each of those ways in the library. <see cref="ChoicesOf"/> lists the allowed values of a key
/// whose rule is
/// a closed list (the languages), so the rows offer them as choices.
/// </summary>
/// <param name="texts">The text registry; its languages are the allowed values of <c>ui.language</c>.</param>
/// <remarks>Thread-safe: reads the registry's immutable language snapshot only.</remarks>
/// <seealso cref="ExtraValueRule"/>
internal sealed class ValueRules(TextRegistry texts)
{
    #region Keys

    /// <summary>The language of the user interface.</summary>
    internal const string Language = "ui.language";

    /// <summary>The folders the agents may read.</summary>
    internal const string AgentReadFolders = "access.agentReadFolders";

    /// <summary>The folders the agents may write.</summary>
    internal const string AgentWriteFolders = "access.agentWriteFolders";

    #endregion

    #region Choices

    /// <summary>The values a key's rule allows when they form a closed list: the language codes of <c>ui.language</c>
    /// in registry
    /// order (<c>en</c>, <c>de</c>); null for every other key.</summary>
    /// <param name="key">The setting key.</param>
    /// <returns>A new array of the codes, or null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    /// <remarks>The same list <see cref="TryCheck"/> accepts, read from the same snapshot of
    /// <see cref="TextRegistry.Languages"/>, so a
    /// row never offers a value the check refuses. An enumeration needs no entry: the settings library knows its
    /// names.</remarks>
    internal string[]? ChoicesOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!string.Equals(key, Language, StringComparison.Ordinal))
        {
            return null;
        }

        IReadOnlyList<TextLanguage> languages = texts.Languages;
        string[] codes = new string[languages.Count];
        for (int index = 0; index < codes.Length; index++)
        {
            codes[index] = languages[index].Code;
        }

        return codes;
    }

    /// <summary>The native name of a registered language (<c>Deutsch</c> for <c>de</c>), or the code itself when no
    /// language has it.</summary>
    /// <param name="code">The language code, compared ordinally.</param>
    /// <returns>The name to show.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> is null.</exception>
    /// <remarks>The code itself for an unknown code: a stored value the check refuses still shows as what it
    /// is.</remarks>
    internal string NativeNameOf(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        foreach (TextLanguage language in texts.Languages)
        {
            if (string.Equals(language.Code, code, StringComparison.Ordinal))
            {
                return language.NativeName;
            }
        }

        return code;
    }

    #endregion

    #region Check

    /// <summary>Checks one parsed value against the rule of its key; has the shape of
    /// <see cref="ExtraValueRule"/>.</summary>
    /// <param name="key">The setting key.</param>
    /// <param name="value">The value the library accepted.</param>
    /// <param name="problem"><c>{key}: '{text}' is refused: {rule}.</c>, or null.</param>
    /// <returns><see langword="true"/> when the value is allowed or the key has no rule.</returns>
    internal bool TryCheck(string key, SettingValue value, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(key);
        problem = key switch
        {
            Language => _CheckLanguage(value),
            PluginPathsSetting.Name or AgentReadFolders or AgentWriteFolders => _CheckPaths(key, value),
            _ => null,
        };
        return problem is null;
    }

    /// <summary>The language must be one of <see cref="TextRegistry.Languages"/>.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The refusal, or null.</returns>
    private string? _CheckLanguage(SettingValue value)
    {
        if (!value.TryGetAsString(out string code))
        {
            return null;
        }

        IReadOnlyList<TextLanguage> languages = texts.Languages;
        foreach (TextLanguage language in languages)
        {
            if (string.Equals(language.Code, code, StringComparison.Ordinal))
            {
                return null;
            }
        }

        string known = string.Join(", ", languages.Select(static language => language.Code));
        return Invariant($"{Language}: '{StrictParameters.Clip(code)}' is refused: one of the languages {known}.");
    }

    /// <summary>Every entry must be fully qualified and appear once; the order is kept.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <returns>The refusal naming the first bad entry, or null.</returns>
    /// <remarks>Security: path lists are checked where every client's value enters, so an agent that bypasses the
    /// editor cannot
    /// store a relative path. Threat: a relative path means another folder per working directory (a plugin folder or an
    /// agent
    /// folder that silently moves). Rejected: normalizing silently (the person would not see what is stored). Residual
    /// risk: an
    /// absolute path the user did not mean is the user's choice.</remarks>
    private static string? _CheckPaths(string key, SettingValue value)
    {
        if (!value.TryGetAsStringArray(out string[] entries))
        {
            return null;
        }

        // Windows file systems ignore case by default; elsewhere two spellings are two folders.
        StringComparer comparer = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;
        HashSet<string> seen = new(entries.Length, comparer);
        foreach (string entry in entries)
        {
            if (!Path.IsPathFullyQualified(entry) || !seen.Add(entry))
            {
                return Invariant($"{key}: '{StrictParameters.Clip(entry)}' is refused: absolute paths only, no duplicates.");
            }
        }

        return null;
    }

    #endregion
}
