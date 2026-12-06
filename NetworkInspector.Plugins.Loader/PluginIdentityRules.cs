// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// The rules a plugin identity read from metadata must satisfy before a row is admitted, and the grammar of kind names.
/// The values come from an untrusted file, so a violation fails that row and never throws. Stateless; thread-safe.
/// </summary>
internal static class PluginIdentityRules
{
    /// <summary>Longest plugin name: the length every storage name shares (a format fact of
    /// <see cref="StorageNames"/>).</summary>
    internal const int MaxNameLength = StorageNames.MaxNameLength;

    /// <summary>Longest UI name: a display rule (one table cell, one menu entry).</summary>
    internal const int MaxUiNameLength = 100;

    /// <summary>Longest description: a display rule (a page cell and an agent answer).</summary>
    internal const int MaxDescriptionLength = 1_000;

    /// <summary>Longest kind name: a display rule (one column cell).</summary>
    internal const int MaxKindNameLength = 64;

    /// <summary>The longest part of an untrusted value that a reason text repeats.</summary>
    private const int _MaxEchoLength = 64;

    /// <summary>
    /// Checks the three values of <c>[PluginEntry]</c>: the name (identifier grammar, ≤ 256), the UI name (the
    /// display-name
    /// rule of Network Inspector, ≤ 100), the description (≤ 1,000, no control character except <c>\n</c> and
    /// <c>\r</c>,
    /// never null). Uniqueness is not checked here: names are made unique by the selection (PluginSelection), UI names
    /// and
    /// descriptions need not be unique.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when all three are valid; else <paramref name="problem"/> names the first broken value
    /// and
    /// the rule it breaks (a name and a UI name are repeated shortened and escaped, a description only by its length).
    /// </returns>
    internal static bool TryValidate(string? name, string? uiName, string? description, [NotNullWhen(
        false)] out string? problem)
    {
        // Name: the dot-separated identifier grammar of setting names, called, not copied (its one home is
        // SettingNames, which
        // keeps its own Sync pair with Core's NameValidation; the loader cannot reference Core), at most the storage
        // name length.
        if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength || !SettingNames.IsValidName(name))
        {
            problem = Invariant($"the name '{Echo(name)}' is not 1–{MaxNameLength} characters of dot-separated identifiers (letters, digits, underscores)");
            return false;
        }

        // UI name: the display-name rule that protocol and field names follow (non-empty, no control character), plus a
        // length.
        if (string.IsNullOrEmpty(uiName) || uiName.Length > MaxUiNameLength || !SettingNames.IsValidUiName(uiName))
        {
            problem = Invariant($"the UI name '{Echo(uiName)}' is not 1–{MaxUiNameLength} characters without control characters");
            return false;
        }

        if (description is null)
        {
            problem = "the description is missing";
            return false;
        }

        // Description: free text for people; line breaks are the only control characters a text may hold. The value is
        // never repeated (up to 1,000 characters of a stranger's text in a status line is the injection this avoids).
        if (description.Length > MaxDescriptionLength)
        {
            problem = Invariant($"the description holds {description.Length} characters; the most is {MaxDescriptionLength}");
            return false;
        }

        foreach (char c in description)
        {
            if (char.IsControl(c) && c is not ('\n' or '\r'))
            {
                problem = Invariant($"the description holds the control character U+{(int)c:X4}; only line breaks are allowed");
                return false;
            }
        }

        problem = null;
        return true;
    }

    /// <summary>
    /// A value from an untrusted file as it may appear in a reason text, a log line, or a table: at most 64 characters
    /// (then
    /// an ellipsis), every control character written as <c>\uXXXX</c>, so a hostile value can neither flood nor forge a
    /// line.
    /// </summary>
    /// <param name="value">The value; <see langword="null"/> gives <c>(none)</c>.</param>
    /// <returns>The safe text.</returns>
    internal static string Echo(string? value)
    {
        if (value is null)
        {
            return "(none)";
        }

        StringBuilder text = new(Math.Min(value.Length, _MaxEchoLength + 1));
        foreach (char c in value.AsSpan(0, Math.Min(value.Length, _MaxEchoLength)))
        {
            if (char.IsControl(c))
            {
                _ = text.Append(Invariant($"\\u{(int)c:X4}"));
            }
            else
            {
                _ = text.Append(c);
            }
        }

        return value.Length > _MaxEchoLength
            ? text.Append('…').ToString()
            : text.ToString();
    }

    /// <summary>Kind names: 1–64 characters, a lower-case ASCII letter, then lower-case ASCII letters or
    /// digits.</summary>
    internal static bool IsValidKindName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxKindNameLength || !char.IsAsciiLetterLower(name[0]))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}
