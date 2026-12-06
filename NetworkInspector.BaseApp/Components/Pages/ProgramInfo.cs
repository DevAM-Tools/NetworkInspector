// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages;

/// <summary>One row of the About page's program card and one line of the copied program information.</summary>
/// <param name="Key">What the row is, independent of the window language: one of the keys of <see cref="ProgramInfo"/>
/// (<see cref="ProgramInfo.LicenseKey"/>, <see cref="ProgramInfo.PluginKey"/>, …). The page finds a row by it, never by
/// its
/// position or its label.</param>
/// <param name="Name">The row label in the window language; for a plugin row the plugin's UI name.</param>
/// <param name="Value">The value.</param>
internal sealed record AboutRow(string Key, string Name, string Value);

/// <summary>The rows of the About page's program card and their copy text, which the page shows as its
/// preview.</summary>
/// <remarks>Pure; thread-safe.
/// <para>Security: the copy goes into bug reports that people paste in public places. Threat: disclosure of a secret or
/// of personal
/// facts through a pasted report. Mitigation: the rows are built from a fixed list of facts that never includes the
/// access token,
/// the start key, the session id, the settings path, or user and machine names; a plugin's failure reason, the one free
/// text in the
/// list, has every absolute path reduced to its file name (<see cref="WithoutPaths"/>). Rejected: a filter over a full
/// dump (a
/// filter misses what it does not know). Residual risk: a reason that names a user or machine in words rather than in a
/// path keeps
/// it; rows an application adds itself through its about content are not part of the copy.</para></remarks>
internal static class ProgramInfo
{
    #region Row keys

    /// <summary>The key of the version row.</summary>
    internal const string VersionKey = "version";

    /// <summary>The key of the application name row.</summary>
    internal const string ApplicationKey = "application";

    /// <summary>The key of the display name row.</summary>
    internal const string DisplayNameKey = "displayName";

    /// <summary>The key of the runtime row.</summary>
    internal const string RuntimeKey = "runtime";

    /// <summary>The key of the operating system row.</summary>
    internal const string OperatingSystemKey = "operatingSystem";

    /// <summary>The key of the start mode row.</summary>
    internal const string StartModeKey = "startMode";

    /// <summary>The key of the license state row (it carries the link to the components on the page).</summary>
    internal const string LicenseKey = "license";

    /// <summary>The key of the plugin counts row.</summary>
    internal const string PluginsKey = "plugins";

    /// <summary>The key of each plugin's row: its UI name and its state, with a path-free reason.</summary>
    internal const string PluginKey = "plugin";

    #endregion

    #region Rows

    /// <summary>The rows in order: version, application name, display name, runtime, operating system and architecture,
    /// start mode, license state, and when <paramref name="plugins"/> is not <see langword="null"/>, plugin counts
    /// followed by one row per plugin with its state.</summary>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="identity">The identity.</param>
    /// <param name="mode">The start mode.</param>
    /// <param name="gate">The license gate: its hash.</param>
    /// <param name="plugins">The plugin rows in list order, or <see langword="null"/> when plugins are off.</param>
    /// <returns>The rows.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <remarks>Omitted validation: the state of <paramref name="gate"/> is not checked. About is the only caller and
    /// renders only after acceptance (no window shows a page before; <c>Shell._ShowPage</c>), and the gate never closes
    /// again, so the license row always states <see cref="BaseTexts.Accepted"/> (accepted for good or for this run
    /// alike).</remarks>
    internal static IReadOnlyList<AboutRow> Rows(BaseTexts t, ApplicationIdentity identity, StartMode mode,
        LicenseGate gate, IReadOnlyList<PluginRow>? plugins)
    {
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(gate);

        int capacity = plugins is null
            ? 7
            : 8 + plugins.Count;
        List<AboutRow> rows = new(capacity)
        {
            new(VersionKey, t.Version, identity.Version),
            new(ApplicationKey, t.ApplicationName, identity.Name),
            new(DisplayNameKey, t.DisplayName, identity.DisplayName),
            new(RuntimeKey, t.Runtime, RuntimeInformation.FrameworkDescription),
            new(OperatingSystemKey, t.OperatingSystem, Invariant(
                $"{RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture}")),
            new(StartModeKey, t.StartMode, mode.ToString()),

            // The short hash carries its own sha256 prefix (LicenseHash.Short), so the row names the algorithm once.
            new(LicenseKey, t.LicenseState, Invariant($"{t.Accepted} · {LicenseHash.Short(gate.Hash)}")),
        };

        if (plugins is not null)
        {
            string counts = t.PluginCounts(
                _Count(plugins, PluginState.Loaded),
                _Count(plugins, PluginState.Failed),
                _Count(plugins, PluginState.Skipped));
            rows.Add(new AboutRow(PluginsKey, t.PluginsTitle, counts));

            // Each plugin as people know it: its UI name and its state word, then a failure or skip reason without any
            // path.
            foreach (PluginRow plugin in plugins)
            {
                string word = t.Word(PluginsPage.StateValueOf(plugin.State));
                string value = string.IsNullOrWhiteSpace(plugin.Reason)
                    ? word
                    : Invariant($"{word} · {WithoutPaths(plugin.Reason)}");
                rows.Add(new AboutRow(PluginKey, plugin.UiName, value));
            }
        }

        return rows;
    }

    /// <summary>The first row with a key.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="key">The key, for example <see cref="LicenseKey"/>.</param>
    /// <returns>The row, or null when no row has the key.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static AboutRow? Find(IReadOnlyList<AboutRow> rows, string key)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(key);
        foreach (AboutRow row in rows)
        {
            if (string.Equals(row.Key, key, StringComparison.Ordinal))
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>How many plugins are in a state.</summary>
    /// <param name="plugins">The plugin rows.</param>
    /// <param name="state">The state.</param>
    /// <returns>The count.</returns>
    private static int _Count(IReadOnlyList<PluginRow> plugins, PluginState state)
    {
        int count = 0;
        foreach (PluginRow plugin in plugins)
        {
            if (plugin.State == state)
            {
                count++;
            }
        }

        return count;
    }

    #endregion

    #region Copy text

    /// <summary>The copy text and the preview: exactly the rows as <c>name: value</c> lines; a plugin's line is
    /// indented by two
    /// spaces, so it reads as part of the plugins and never as a base row of the same name.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The text with LF line ends, one line per row.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> is null.</exception>
    internal static string Build(IReadOnlyList<AboutRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        StringBuilder text = new();
        foreach (AboutRow row in rows)
        {
            if (string.Equals(row.Key, PluginKey, StringComparison.Ordinal))
            {
                _ = text.Append("  ");
            }

            _ = text.Append(row.Name).Append(": ").Append(row.Value).Append('\n');
        }

        return text.ToString();
    }

    #endregion

    #region Path reduction

    /// <summary>A text with every absolute path reduced to its file name: a Windows drive path (<c>C:\…</c>,
    /// <c>C:/…</c>), a UNC
    /// path (<c>\\server\share\…</c>, <c>//server/share/…</c>), and a Unix path (<c>/home/…</c>) lose everything up to
    /// their last
    /// separator; a path that ends in a separator becomes <c>…</c>.</summary>
    /// <param name="text">The text, for example a plugin's failure reason.</param>
    /// <returns><paramref name="text"/> itself when it holds no absolute path; else the reduced text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <remarks>
    /// <para>Security: Threat: a failure reason names the plugin file's full path, whose folders carry the user name,
    /// the settings
    /// folder, or a share's server, and the copy lands in a public bug report. Mitigation: the copy keeps only what
    /// follows the last
    /// separator of each path. A path may hold spaces (<c>C:\Users\Jane Doe\…</c>), so a path goes on over a space
    /// while the next
    /// word holds a separator and does not start a path of its own; it ends at a line break. Rejected: keeping the
    /// reason out of the
    /// copy (the reason is what a bug report needs); a regular expression (a pattern over untrusted text needs a time
    /// bound, and the
    /// rules for spaces read clearer as a scan). Residual risk: a text after a path that holds a separator
    /// (<c>x.dll and/or y</c>)
    /// loses its words up to that separator, which hides more than needed and never shows a folder; a relative path
    /// (<c>Users\jane\x.dll</c>) is not absolute and stays.</para>
    /// <para>Cost: one pass over the text; allocates only when a path is found.</para>
    /// </remarks>
    internal static string WithoutPaths(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        StringBuilder? reduced = null;
        int copied = 0;
        int index = 0;
        while (index < text.Length)
        {
            if (!_StartsPath(text, index))
            {
                index++;
                continue;
            }

            // Keep the text before the path; drop the path up to its last separator, keep its file name (the scan goes
            // on there).
            int lastSeparator = _LastSeparatorOfPath(text, index);
            reduced ??= new StringBuilder(text.Length);
            _ = reduced.Append(text, copied, index - copied);
            int name = lastSeparator + 1;
            if (name >= text.Length || char.IsWhiteSpace(text[name]))
            {
                _ = reduced.Append('…');
            }

            copied = name;
            index = name;
        }

        return reduced is null
            ? text
            : reduced.Append(text, copied, text.Length - copied).ToString();
    }

    /// <summary>Whether an absolute path starts at a position: a drive letter with a colon and a separator, two
    /// separators and a
    /// name (UNC), or one separator and a name (Unix); each only at the start of the text or after white space or an
    /// opening mark.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The position, inside the text.</param>
    /// <returns><see langword="true"/> when a path starts there.</returns>
    /// <remarks>The opening marks keep words (<c>a/b</c>, <c>3/4</c>) and addresses (<c>https://host/path</c>: the
    /// colon precedes
    /// two slashes, which is no UNC start) out; a Unix path may follow a colon (<c>error:/home/…</c>).</remarks>
    private static bool _StartsPath(string text, int index)
    {
        char previous = index == 0
            ? ' '
            : text[index - 1];
        bool opens = char.IsWhiteSpace(previous) || previous is '"' or '\'' or '(' or '[' or '<' or '{' or '=' or ',' or ';';

        // C:\ or C:/ after an opening mark (a letter before it makes a scheme such as file:/).
        if (char.IsAsciiLetter(text[index]) && index + 2 < text.Length && text[index + 1] == ':' && _IsSeparator(text[
            index + 2]))
        {
            return opens || previous == '/';
        }

        if (!_IsSeparator(text[index]))
        {
            return false;
        }

        // \\server or //server: two separators and a name.
        if (index + 2 < text.Length && _IsSeparator(text[index + 1]) && _IsNameChar(text[index + 2]))
        {
            return opens;
        }

        // /home: one separator and a name, also after a colon.
        return index + 1 < text.Length && _IsNameChar(text[index + 1]) && (opens || previous == ':');
    }

    /// <summary>The position of the last separator of the path that starts at a position: the path goes on to the next
    /// white space,
    /// and over a run of spaces while the next word holds a separator and starts no path of its own.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">Where the path starts (<see cref="_StartsPath"/> is true there).</param>
    /// <returns>The position of the path's last separator.</returns>
    private static int _LastSeparatorOfPath(string text, int start)
    {
        int lastSeparator = -1;
        int index = start;
        while (true)
        {
            // One word: up to the next white space.
            int wordSeparator = -1;
            while (index < text.Length && !char.IsWhiteSpace(text[index]))
            {
                if (_IsSeparator(text[index]))
                {
                    wordSeparator = index;
                }

                index++;
            }

            // Every word after the first counts only when it holds a separator; the first always does (it starts with
            // the path).
            if (wordSeparator < 0)
            {
                return lastSeparator;
            }

            lastSeparator = wordSeparator;

            // A run of spaces (never a line break) and a next word that goes on with this path.
            int next = index;
            while (next < text.Length && text[next] == ' ')
            {
                next++;
            }

            if (next == index || next >= text.Length || _StartsPath(text, next) || !_WordHasSeparator(text, next))
            {
                return lastSeparator;
            }

            index = next;
        }
    }

    /// <summary>Whether the word that starts at a position holds a separator before the next white space.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The word's first position.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool _WordHasSeparator(string text, int index)
    {
        for (; index < text.Length && !char.IsWhiteSpace(text[index]); index++)
        {
            if (_IsSeparator(text[index]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a character separates folders: <c>\</c> or <c>/</c> (Windows takes both).</summary>
    /// <param name="value">The character.</param>
    /// <returns><see langword="true"/> for a separator.</returns>
    private static bool _IsSeparator(char value) => value is '\\' or '/';

    /// <summary>Whether a character can begin a folder or file name after a separator.</summary>
    /// <param name="value">The character.</param>
    /// <returns><see langword="true"/> for anything but white space and a separator.</returns>
    private static bool _IsNameChar(char value) => !char.IsWhiteSpace(value) && !_IsSeparator(value);

    #endregion
}
