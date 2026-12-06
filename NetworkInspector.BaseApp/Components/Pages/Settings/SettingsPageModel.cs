// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages.Settings;

/// <summary>One part of a group of the Settings page: the rows of one owner in the Limits group, or every row of any
/// other
/// group.</summary>
/// <param name="Key">The part key, unique in its group: the owner in the Limits group, empty for the one part of any
/// other group.</param>
/// <param name="Title">The owner's title shown above the part (<c>BaseTexts.BaseOwner</c>, the application's owner
/// name, or the
/// plugin's UI name), or null for the one part of any other group, which shows no title.</param>
/// <param name="Rows">The rows in the order of <see cref="SettingsService.Read"/>.</param>
internal sealed record SettingsSectionView(string Key, string? Title, IReadOnlyList<SettingRow> Rows);

/// <summary>One group of the Settings page as shown: rows in declaration order, its parts, and the edited
/// count.</summary>
/// <param name="Key">The group key: the settings group, <c>limits</c>, or <c>plugin:{UI name}</c>.</param>
/// <param name="Title">The title shown.</param>
/// <param name="FromPlugin">Whether the group holds a plugin's rows.</param>
/// <param name="Rows">Every row of the group, in the order of its parts; its count is the group's
/// <c>N settings</c>.</param>
/// <param name="Edited">The rows with a pending value.</param>
/// <param name="Sections">The parts in display order: one per owner in the Limits group, one without a title in any
/// other group.
/// Their rows together are <paramref name="Rows"/>.</param>
/// <param name="Description">The English description of the group, or null when none is declared.</param>
internal sealed record SettingsGroupView(string Key, string Title, bool FromPlugin, IReadOnlyList<SettingRow> Rows,
    int Edited,
    IReadOnlyList<SettingsSectionView> Sections, string? Description = null);

/// <summary>The smallest and the largest accepted value of a setting, in their display forms.</summary>
/// <param name="Min">The smallest value, for example <c>0</c> or <c>1 KiB</c>.</param>
/// <param name="Max">The largest value, for example <c>1 000 000</c>.</param>
internal readonly record struct SettingRange(string Min, string Max);

/// <summary>Groups, search, counts, the hint, the description tooltips, and the target of a link (tab, group, the
/// sentence of an
/// unknown one) of one tab of the Settings page.</summary>
/// <remarks>Pure; thread-safe. Group rules: a row with <see cref="SettingRow.Limit"/> goes to group <c>limits</c>
/// (title
/// <c>BaseTexts.Limits</c>) whoever declared it, in the part of its owner; any other row owned by a plugin goes to the
/// group of that
/// plugin, titled with the plugin's UI name; every other row to its settings group (title
/// <see cref="SettingRow.GroupUiName"/>).
/// Group order: settings groups in first-row order (base before application, as the service reads them), then Limits,
/// then plugin
/// groups; inside each, the order of <see cref="SettingsService.Read"/>. Limits parts: the base first, then the other
/// owners that
/// are no plugin in first-row order, then the plugins by UI name.
/// Sync: the group rules ↔ NetworkInspector.BaseApp/README.md
/// § Settings page.</remarks>
internal static class SettingsPageModel
{
    /// <summary>The key of the limits group.</summary>
    internal const string LimitsKey = "limits";

    /// <summary>
    /// The owner of the rows the base declared. Sync: <c>SettingsDeclarations.BaseOwner</c> in
    /// NetworkInspector.BaseApp.Core
    /// (internal there, so the page repeats the value).</summary>
    internal const string BaseOwner = "Base";

    /// <summary>Builds the groups of one tab.</summary>
    /// <param name="rows">The rows of one scope.</param>
    /// <param name="search">Case-insensitive text matched against UI name, description, and key; empty shows every
    /// row.</param>
    /// <param name="pluginName">Maps an owner to the plugin's UI name, or null when the owner is no plugin.</param>
    /// <param name="limitsTitle">The title of the limits group.</param>
    /// <param name="baseOwnerTitle">The title of the base's part of the limits group.</param>
    /// <returns>The groups with at least one row.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/>, <paramref name="pluginName"/>, or a title is
    /// null.</exception>
    internal static IReadOnlyList<SettingsGroupView> Build(IReadOnlyList<SettingRow> rows, string search, Func<string,
        string?> pluginName,
        string limitsTitle, string baseOwnerTitle)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(pluginName);
        ArgumentNullException.ThrowIfNull(limitsTitle);
        ArgumentNullException.ThrowIfNull(baseOwnerTitle);
        string needle = search?.Trim() ?? string.Empty;

        // One pass: each row to its bucket in first-seen order. A limit goes to the part of its owner whoever declared
        // it, so all
        // limits of the tab sit in one group; a plugin's other settings stay in the plugin's own group.
        List<(string Key, string Title, bool Plugin, List<SettingRow> Rows)> settings = [];
        List<(string Key, string Title, bool Plugin, List<SettingRow> Rows)> limitOwners = [];
        List<(string Key, string Title, bool Plugin, List<SettingRow> Rows)> plugins = [];
        foreach (SettingRow row in rows)
        {
            if (needle.Length > 0 && !_Matches(row, needle))
            {
                continue;
            }

            string? plugin = pluginName(row.Owner);
            if (row.Limit is not null)
            {
                string title = plugin ?? (string.Equals(row.Owner, BaseOwner, StringComparison.Ordinal)
                    ? baseOwnerTitle
                    : row.Owner);
                _Bucket(limitOwners, row.Owner, title, plugin is not null).Add(row);
            }
            else if (plugin is not null)
            {
                _Bucket(plugins, _GroupKey(row, plugin), plugin, true).Add(row);
            }
            else
            {
                _Bucket(settings, _GroupKey(row, null), row.GroupUiName, false).Add(row);
            }
        }

        List<SettingsGroupView> groups = new(settings.Count + plugins.Count + 1);
        foreach ((string key, string title, bool plugin, List<SettingRow> bucket) in settings)
        {
            string? description = bucket.Select(static r => r.GroupDescription)
                .FirstOrDefault(static d => !string.IsNullOrWhiteSpace(d));
            groups.Add(new SettingsGroupView(key, title, plugin, bucket, Edited(bucket), [new SettingsSectionView(string
                .Empty, null, bucket)], description));
        }

        if (limitOwners.Count > 0)
        {
            groups.Add(_LimitsGroup(limitOwners, limitsTitle));
        }

        foreach ((string key, string title, bool plugin, List<SettingRow> bucket) in plugins)
        {
            string? description = bucket.Select(static r => r.GroupDescription)
                .FirstOrDefault(static d => !string.IsNullOrWhiteSpace(d));
            groups.Add(new SettingsGroupView(key, title, plugin, bucket, Edited(bucket), [new SettingsSectionView(string
                .Empty, null, bucket)], description));
        }

        return groups;
    }

    /// <summary>The limits group from its owner buckets: the base first, then the owners that are no plugin in
    /// first-row order, then the
    /// plugins by UI name (ignoring case, then ordinal, so the order never depends on the load order).</summary>
    /// <param name="owners">The owner buckets in first-row order; at least one.</param>
    /// <param name="title">The title of the group.</param>
    /// <returns>The group; its rows are the parts' rows in part order.</returns>
    private static SettingsGroupView _LimitsGroup(List<(string Key, string Title, bool Plugin,
        List<SettingRow> Rows)> owners, string title)
    {
        // A stable sort by rank keeps the first-row order inside the base and the application ranks.
        List<(string Key, string Title, bool Plugin, List<SettingRow> Rows)> ordered = [.. owners.Select(static (owner,
            index) => (owner, index))
            .OrderBy(static item => item.owner.Plugin
                ? 2
                : string.Equals(item.owner.Key, BaseOwner, StringComparison.Ordinal)
                    ? 0
                    : 1)
            .ThenBy(static item => item.owner.Plugin
                ? item.owner.Title
                : string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static item => item.owner.Plugin
                ? item.owner.Title
                : string.Empty, StringComparer.Ordinal)
            .ThenBy(static item => item.index)
            .Select(static item => item.owner)];

        List<SettingsSectionView> sections = new(ordered.Count);
        List<SettingRow> rows = [];
        foreach ((string key, string ownerTitle, bool _, List<SettingRow> bucket) in ordered)
        {
            sections.Add(new SettingsSectionView(key, ownerTitle, bucket));
            rows.AddRange(bucket);
        }

        return new SettingsGroupView(LimitsKey, title, false, rows, Edited(rows), sections);
    }

    /// <summary>The settings a tab shows: the sum of the groups' rows, the hits of a search.</summary>
    /// <param name="groups">The groups shown.</param>
    /// <returns>The count, 0 for no group.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="groups"/> is null.</exception>
    internal static int Hits(IReadOnlyList<SettingsGroupView> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        int hits = 0;
        foreach (SettingsGroupView group in groups)
        {
            hits += group.Rows.Count;
        }

        return hits;
    }

    /// <summary>The hint under the search: the groups without a search, the hits and their groups while
    /// searching.</summary>
    /// <param name="texts">The texts of the window's language.</param>
    /// <param name="groups">The groups shown.</param>
    /// <param name="searching">Whether a search (other than white space) is typed.</param>
    /// <returns>The hint, for example <c>5 groups</c> or <c>3 hits in 2 groups</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="texts"/> or <paramref name="groups"/> is
    /// null.</exception>
    internal static string Hint(BaseTexts texts, IReadOnlyList<SettingsGroupView> groups, bool searching)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(groups);
        return searching
            ? texts.SettingsHitsHint(Hits(groups), groups.Count)
            : texts.SettingsGroupsHint(groups.Count);
    }

    /// <summary>The most characters of an address text the page shows in a sentence before it ends the text with
    /// <c>…</c>.</summary>
    /// <remarks>A display rule, not a limit: the link's text was already read whole and bounded by the address size of
    /// the deep link;
    /// the cut only keeps the sentence readable (a 2,000-character tab would fill the page).
    /// Sync: <c>PageRegistry.DisplayCut</c> in
    /// NetworkInspector.BaseApp.Core, the same cut in the refusal of <c>ui.navigate</c> (internal there, so the page
    /// repeats the
    /// value).</remarks>
    internal const int AddressDisplayCut = 64;

    /// <summary>An address text for a sentence: whole up to <see cref="AddressDisplayCut"/> characters, else its first
    /// 64 characters
    /// and <c>…</c> without splitting a UTF-16 surrogate pair.</summary>
    /// <param name="text">The text from a link (untrusted).</param>
    /// <returns>The text to show.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    internal static string CutForDisplay(string text) => TextClip.WithEllipsis(text, AddressDisplayCut);

    /// <summary>The scope of a tab text among the scopes that have a tab now.</summary>
    /// <param name="text">The text form of a scope (<c>application</c>, <c>profile</c>, <c>counter:1</c>), compared
    /// ordinally.</param>
    /// <param name="scopes">The scopes that have a tab now.</param>
    /// <param name="scope">The scope when found, else <see cref="SettingScopeId.Profile"/>, the first tab the page
    /// falls back to.</param>
    /// <returns><see langword="true"/> when a scope has that text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="scopes"/> is
    /// null.</exception>
    /// <remarks>
    /// Sync: <c>PageRegistry.CheckSettingsParameters</c>, which compares a tab of <c>ui.navigate</c> the same way.
    /// </remarks>
    internal static bool TryFindScope(string text, IReadOnlyList<SettingScopeId> scopes, out SettingScopeId scope)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(scopes);
        foreach (SettingScopeId candidate in scopes)
        {
            if (string.Equals(candidate.ToString(), text, StringComparison.Ordinal))
            {
                scope = candidate;
                return true;
            }
        }

        scope = SettingScopeId.Profile;
        return false;
    }

    /// <summary>The keys of every group a tab has without a search, in first-row order: what a link may name as its
    /// group.</summary>
    /// <param name="rows">The rows of one scope.</param>
    /// <param name="pluginName">Maps an owner to the plugin's UI name, or null when the owner is no plugin.</param>
    /// <returns>The distinct keys (<c>counter</c>, <c>limits</c>, <c>plugin:{UI name}</c>), empty for no row.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>The same rules as <see cref="Build"/>, so a key found here is a group the page can show. Cost: one pass
    /// with a linear
    /// check per row; a tab has a few dozen groups at most.</remarks>
    internal static IReadOnlyList<string> GroupKeys(IReadOnlyList<SettingRow> rows, Func<string, string?> pluginName)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(pluginName);
        List<string> keys = [];
        foreach (SettingRow row in rows)
        {
            string key = _GroupKey(row, pluginName(row.Owner));
            // Invariant: string equality is ordinal, the comparison the page uses for every group key.
            if (!keys.Contains(key))
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    /// <summary>The sentence of a link to Settings whose tab or group was not found, or null when both were
    /// found.</summary>
    /// <param name="texts">The texts of the window's language.</param>
    /// <param name="unknownTab">The link's tab text that no scope has, or null.</param>
    /// <param name="unknownGroup">The link's group text that the shown tab does not have, or null.</param>
    /// <returns>The tab sentence, the group sentence, or both joined by a space (each text cut by
    /// <see cref="CutForDisplay"/>), for
    /// example <c>There is no settings tab "nope".</c>; null when neither is given.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="texts"/> is null.</exception>
    /// <remarks>Security: both texts come from the address or an agent; the page renders the result as text (Razor
    /// encodes it), never
    /// as markup or inside a selector. Rejected: refusing such a link without a page (the person would not learn what
    /// was wrong).
    /// Residual risk: none beyond 64 characters of arbitrary text shown literally.</remarks>
    internal static string? LinkSentence(BaseTexts texts, string? unknownTab, string? unknownGroup)
    {
        ArgumentNullException.ThrowIfNull(texts);
        string? tab = unknownTab is null
            ? null
            : texts.NoSettingsTab(CutForDisplay(unknownTab));
        string? group = unknownGroup is null
            ? null
            : texts.NoSettingsGroup(CutForDisplay(unknownGroup));
        if (tab is not null && group is not null)
        {
            return tab + " " + group;
        }

        return tab
            ?? group;
    }

    /// <summary>The range of a setting in display form: the hard range of a limit (in its unit), the bounds of a number
    /// setting that
    /// has both, else null.</summary>
    /// <param name="setting">The setting of the shown scope.</param>
    /// <returns>The range, or null when the setting has none.</returns>
    /// <remarks>A limit formats its bounds with its unit and groups the digits like its facts
    /// (<see cref="GroupDigits"/>); a whole
    /// number groups its digits with <see cref="DisplayFormat.Count"/>; any other value keeps the settings library's
    /// text form.</remarks>
    internal static SettingRange? RangeOf(IReadOnlySetting setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        if (setting.LimitDefinition is { } limit)
        {
            return new SettingRange(GroupDigits(limit.Unit.Format(limit.Minimum)), GroupDigits(limit.Unit.Format(limit
                .Maximum)));
        }

        if (setting.MinValue is not { } min || setting.MaxValue is not { } max)
        {
            return null;
        }

        return new SettingRange(_NumberDisplay(SettingValueText.Format(setting, min)), _NumberDisplay(SettingValueText
            .Format(setting, max)));
    }

    /// <summary>The tooltip of a row's description: the full description, the default, and the range when the setting
    /// has one, one
    /// per line.</summary>
    /// <param name="texts">The texts of the window's language.</param>
    /// <param name="row">The row.</param>
    /// <param name="range">The range from <see cref="RangeOf"/>, or null.</param>
    /// <returns>The tooltip text, for example
    /// <c>The value a new counter starts with.\nDefault: 0\nRange: 0 to 1 000 000</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="texts"/> or <paramref name="row"/> is null.</exception>
    internal static string Tip(BaseTexts texts, SettingRow row, SettingRange? range)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(row);

        // The default in the form the person reads elsewhere on the row: a limit's default in its unit, a whole number
        // grouped, an
        // empty text as two quotes (an empty line would read as no default at all).
        string defaultText = row.Limit is { } limit
            ? GroupDigits(limit.Default)
            : row.Type is "I64" or "U64"
                ? _NumberDisplay(row.DefaultText)
                : row.DefaultText.Length == 0
                    ? "\"\""
                    : row.DefaultText;
        string defaultLine = texts.DefaultIs(defaultText);
        string? rangeLine = range is { } bounds
            ? texts.RangeIs(bounds.Min, bounds.Max)
            : null;
        StringBuilder tip = new(row.Description.Length + defaultLine.Length + (rangeLine?.Length ?? 0) + 2);
        if (row.Description.Length > 0)
        {
            _ = tip.Append(row.Description).Append('\n');
        }

        _ = tip.Append(defaultLine);
        if (rangeLine is not null)
        {
            _ = tip.Append('\n').Append(rangeLine);
        }

        return tip.ToString();
    }

    /// <summary>A whole number in display form (digits grouped by a space); any other text unchanged.</summary>
    /// <param name="text">The text form of a value.</param>
    /// <returns>The display text.</returns>
    private static string _NumberDisplay(string text) => long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo
        .InvariantCulture, out long number)
        ? DisplayFormat.Count(number)
        : text;

    /// <summary>Rows of the tab with a pending value: the number in <c>N edited in this tab</c>.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The count.</returns>
    internal static int Edited(IReadOnlyList<SettingRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        int edited = 0;
        foreach (SettingRow row in rows)
        {
            if (row.PendingText is not null)
            {
                edited++;
            }
        }

        return edited;
    }

    /// <summary>Display form of a limit value: a plain number becomes grouped digits plus the unit word
    /// (<c>10 000 entries</c>); a
    /// unit-formatted text keeps its unit and gets grouped digits; <c>off</c> stays.</summary>
    /// <param name="valueText">The value text.</param>
    /// <param name="facts">The limit facts.</param>
    /// <returns>The display text.</returns>
    internal static string LimitDisplay(string valueText, LimitRowFacts facts)
    {
        ArgumentNullException.ThrowIfNull(valueText);
        ArgumentNullException.ThrowIfNull(facts);
        if (string.Equals(valueText, "off", StringComparison.OrdinalIgnoreCase))
        {
            return "off";
        }

        bool plain = valueText.Length > 0 && valueText.All(char.IsAsciiDigit);
        // The count unit of the limits package is named "counts"; a person reads a count of things as entries.
        string word = string.Equals(facts.Unit, "counts", StringComparison.Ordinal)
            ? "entries"
            : facts.Unit;
        return plain && word.Length > 0
            ? GroupDigits(valueText) + " " + word
            : GroupDigits(valueText);
    }

    /// <summary>Groups every run of four or more digits of a text with a space every three digits
    /// (<c>10 – 10 000 000</c>); shorter runs and other characters stay.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The grouped text.</returns>
    internal static string GroupDigits(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        StringBuilder result = new(text.Length + 8);
        int index = 0;
        while (index < text.Length)
        {
            if (!char.IsAsciiDigit(text[index]))
            {
                _ = result.Append(text[index]);
                index++;
                continue;
            }

            int end = index;
            while (end < text.Length && char.IsAsciiDigit(text[end]))
            {
                end++;
            }

            // A run of digits: a separator before each group of three, counted from the end.
            int length = end - index;
            for (int i = 0; i < length; i++)
            {
                if (length >= 4 && i > 0 && (length - i) % 3 == 0)
                {
                    _ = result.Append(' ');
                }

                _ = result.Append(text[index + i]);
            }

            index = end;
        }

        return result.ToString();
    }

    /// <summary>Whether a row matches the search in its UI name, description, or key.</summary>
    /// <param name="row">The row.</param>
    /// <param name="needle">The search.</param>
    /// <returns><see langword="true"/> on a match.</returns>
    private static bool _Matches(SettingRow row, string needle) => row.UiName.Contains(needle, StringComparison
        .OrdinalIgnoreCase)
        || row.Description.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || row.Key.Contains(needle, StringComparison.OrdinalIgnoreCase);

    /// <summary>The key of the group a row belongs to, by the group rules of <see cref="Build"/>.</summary>
    /// <param name="row">The row.</param>
    /// <param name="plugin">The plugin's UI name when a plugin owns the row, else null.</param>
    /// <returns><see cref="LimitsKey"/> for a limit, <c>plugin:{UI name}</c> for another row of a plugin, else the
    /// settings group.</returns>
    private static string _GroupKey(SettingRow row, string? plugin) => row.Limit is not null
        ? LimitsKey
        : plugin is not null
            ? "plugin:" + plugin
            : row.Group;

    /// <summary>The bucket of a key, added at the end when new.</summary>
    /// <remarks>Cost: a linear search; a tab has a few dozen groups and owners at most.</remarks>
    /// <param name="buckets">The buckets.</param>
    /// <param name="key">The key.</param>
    /// <param name="title">The title.</param>
    /// <param name="plugin">Whether it is a plugin group.</param>
    /// <returns>The rows of the bucket.</returns>
    private static List<SettingRow> _Bucket(List<(string Key, string Title, bool Plugin,
        List<SettingRow> Rows)> buckets, string key, string title,
        bool plugin)
    {
        foreach ((string Key, string Title, bool Plugin, List<SettingRow> Rows) bucket in buckets)
        {
            if (string.Equals(bucket.Key, key, StringComparison.Ordinal))
            {
                return bucket.Rows;
            }
        }

        List<SettingRow> rows = [];
        buckets.Add((key, title, plugin, rows));
        return rows;
    }
}
