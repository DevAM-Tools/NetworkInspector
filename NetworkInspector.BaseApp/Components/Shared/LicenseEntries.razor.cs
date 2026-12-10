// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The licenses of one admitted plugin: its own entry (null without inventory) and its private
/// dependencies.</summary>
/// <param name="Identity">The plugin.</param>
/// <param name="Entry">Its entry of kind <see cref="LicenseEntryKind.Plugin"/>, or null when it states no
/// licenses.</param>
/// <param name="Dependencies">Its private dependencies (kind <see cref="LicenseEntryKind.PluginDependency"/>) in
/// inventory order.</param>
internal sealed record PluginLicenses(PluginIdentity Identity, LicenseEntry? Entry,
    IReadOnlyList<LicenseEntry> Dependencies);

/// <summary>One entry of the component list: the values its line shows (name, version, license, holder, link) and the
/// facts its
/// opened part adds (required by, text).</summary>
/// <param name="Index">The position in the whole list, 0-based and unique within one list: the element id of the opened
/// part.</param>
/// <param name="Key">The render key and the key of the open state: kind, name, and version; under a plugin prefixed
/// with the plugin's
/// name, so a dependency two plugins ship stays two lines.</param>
/// <param name="Name">The shown name: the entry name, or a plugin's UI name.</param>
/// <param name="PackageId">A plugin line's package id (the inventory name), shown as its name's tooltip; null for every
/// other line.</param>
/// <param name="Version">The shipped version, or a plugin's declared version when it states no licenses.</param>
/// <param name="License">The license expression, or <c>not stated</c> in the window language.</param>
/// <param name="Holder">The copyright holder line, or null when absent (a plugin without inventory).</param>
/// <param name="Link">The project or license page, or null.</param>
/// <param name="RequiredBy">What requires it: the entry's own fact, for a plugin dependency without one the plugin's UI
/// name; or null.</param>
/// <param name="Text">The license text; empty when absent.</param>
/// <param name="Dependency">Whether the line is a plugin's dependency (indented under the plugin).</param>
/// <remarks>Every text is untrusted (a plugin's inventory): the list renders it as text only.</remarks>
internal sealed record LicenseLine(int Index, string Key, string Name, string? PackageId, string Version,
    string License, string? Holder,
    string? Link, string? RequiredBy, string Text, bool Dependency);

/// <summary>One group of the component list with its lines in order.</summary>
/// <param name="Id">The group id and its <c>data-license-group</c>: <c>application</c>, <c>components</c>,
/// <c>runtime</c>,
/// <c>assets</c>, or <c>plugins</c>.</param>
/// <param name="Title">The group title in the window language.</param>
/// <param name="Lines">The lines; never empty (a group without lines is left out).</param>
internal sealed record LicenseGroup(string Id, string Title, IReadOnlyList<LicenseLine> Lines);

/// <summary>One license of the component list with the number of lines that show it: one part of the license popup's
/// summary line.</summary>
/// <param name="License">The license as the lines show it (an expression such as <c>MIT OR Apache-2.0</c>, or
/// <c>not stated</c> in the
/// window language).</param>
/// <param name="Count">The number of lines with exactly this license, 1 or more.</param>
internal readonly record struct LicenseCount(string License, int Count);

/// <summary>
/// The component list: the license inventory in the groups application, components, runtime, assets, and plugins (each
/// admitted
/// plugin with its own dependencies right under it, from its embedded inventory), one line per entry with its name,
/// version,
/// license, copyright holder, and link. Where these columns fit the list is a table with one heading row and columns of
/// one width
/// for all entries; narrower, each entry is a card with the name in full as its title, the link at the end of the
/// name's line, and version, license, and copyright holder in full below the name wrapping without truncation (package
/// names wrap after dots before breaking inside a word; Styles/pages.css decides by a container query on the list, so
/// the popup and About follow their own width). A
/// cut value in the table form
/// shows in full as tooltip. The expander (Show details, Hide details) opens an entry in place: its line shows every
/// value in full,
/// and below it stand what requires it and the license text as paragraphs; an absent value shows <c>—</c>; a plugin
/// without
/// inventory shows <c>not stated</c>. With <see cref="Filter"/> a text box narrows the lines to those whose name,
/// version, license,
/// or holder holds the typed text, and says how many of all entries match, or that none does, with a tool that clears
/// it. Both About and the license popup show it with the filter, the popup below its summary line
/// (<see cref="SummaryOf"/>, built from the same <see cref="GroupsOf(BaseTexts, CoreComposition)"/>).
/// </summary>
/// <remarks>
/// <para>Reachable before and after acceptance: reading the inventory runs no plugin code (the scan read the metadata
/// only).</para>
/// <para>Security: every inventory text, also of an untrusted plugin, is rendered as text (Razor encodes it). A link
/// becomes an anchor
/// only as an absolute http or https address and opens in a new tab without opener or referrer; any other value shows
/// as text. The
/// filter text matches literally (ordinal, ignoring case), never as a pattern. Rejected: trusting the inventory
/// reader's link rule
/// alone, because a plugin's inventory comes from a file nobody vetted. Residual risk: none known.</para>
/// <para>Thread safety: a component; every member runs on the window's circuit (the quiet time awaits on it). Render
/// mode: its
/// parent's (Interactive Server in the shell); the prerender shows the list closed and unfiltered.</para>
/// <para>
/// Sync: Styles/pages.css § Licenses (the class names, the container query of the table); the attributes LicenseHooks
/// reads
/// (NetworkInspector.BaseApp.UiTest: data-test license-headrow with data-column, license-entry with data-license and
/// data-dependency,
/// its line role=row, data-license-group, data-field, entry-expand with aria-expanded, license-filter,
/// license-filter-count,
/// license-filter-none, license-filter-clear); BaseTexts.LicenseColumn and LicenseHeading (the field ids).</para>
/// </remarks>
/// <example><code>
/// &lt;LicenseEntries Filter="true" /&gt;
/// </code></example>
/// <seealso cref="LicenseTextLayout"/>
public sealed partial class LicenseEntries : IDisposable
{
    #region Parameters and state

    /// <summary>The quiet time after the last keystroke before the text narrows: typing a word narrows once, not once
    /// per letter.</summary>
    private static readonly TimeSpan _QuietTime = TimeSpan.FromMilliseconds(150);

    /// <summary>Numbers the lists of the process, so the opened parts of two lists on one page never share an element
    /// id.</summary>
    /// <remarks>Shared by every circuit: <see cref="Interlocked.Increment(ref long)"/> is the one access.</remarks>
    private static long _Lists;

    /// <summary>The prefix of the element ids of this list's opened parts.</summary>
    private readonly string _IdPrefix = Invariant($"ni-license-{Interlocked.Increment(ref _Lists)}");

    /// <summary>The keys of the opened lines (<see cref="LicenseLine.Key"/>, ordinal).</summary>
    private readonly HashSet<string> _Open = new(StringComparer.Ordinal);

    /// <summary>The paragraphs of each license text, laid out on first opening.</summary>
    /// <remarks>Perf: the inventory is immutable for the list's life, so each text is laid out once, not per render.
    /// Reference keys:
    /// the same text instance comes back after a language change rebuilds the lines, and a value comparison would hash
    /// the whole
    /// license text on every lookup.</remarks>
    private readonly Dictionary<string, IReadOnlyList<string>> _Paragraphs = new(ReferenceEqualityComparer.Instance);

    /// <summary>The value columns of the table in order, after the expander's: each is a <c>data-field</c> of the line,
    /// a
    /// <c>data-column</c> of the heading row, and a key of <see cref="BaseTexts.LicenseHeading"/>.</summary>
    /// <remarks>
    /// Sync: the cells of the line in LicenseEntries.razor (same order) and the track list of <c>.ni-license-line</c>
    /// in
    /// Styles/pages.css (one track per column).</remarks>
    private static readonly string[] _Columns = ["name", "version", "license", "holder", "link"];

    /// <summary>Whether the list shows the filter text box with its count; off by default. Both About and the license
    /// popup enable it.</summary>
    [Parameter]
    public bool Filter { get; set; }

    /// <summary>The composition (gate inventory, plugin scan).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The texts the groups were built with; a language change builds them again.</summary>
    private BaseTexts? _BuiltWith;

    /// <summary>Every group with every line.</summary>
    private IReadOnlyList<LicenseGroup> _Groups = [];

    /// <summary>The number of lines of <see cref="_Groups"/>: the <c>m</c> of the count.</summary>
    private int _Total;

    /// <summary>The groups the filter leaves, each with its matching lines only.</summary>
    private IReadOnlyList<LicenseGroup> _Shown = [];

    /// <summary>The number of lines of <see cref="_Shown"/>: the <c>n</c> of the count.</summary>
    private int _Matching;

    /// <summary>The text in the box: ahead of <see cref="_Applied"/> during the quiet time.</summary>
    private string _Text = string.Empty;

    /// <summary>The text the shown lines are narrowed by; empty for none.</summary>
    private string _Applied = string.Empty;

    /// <summary>Ends the running quiet time when the person types again, clears, or the list goes away.</summary>
    private CancellationTokenSource? _Quiet;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    #endregion

    #region Building the groups

    /// <summary>Builds the groups for the window language (once per language) and narrows them by the applied
    /// text.</summary>
    protected override void OnParametersSet()
    {
        BaseTexts t = _T;
        if (ReferenceEquals(t, _BuiltWith))
        {
            return;
        }

        _BuiltWith = t;
        _Groups = GroupsOf(t, _Composition);
        _Total = CountLines(_Groups);
        _Shown = Narrow(_Groups, _Applied, out _Matching);
    }

    /// <summary>The groups of the composition's licenses: the gate inventory's entries and the admitted plugins of the
    /// scan. The one
    /// build both this list and the license popup's summary line use, so the summary counts exactly the lines the list
    /// shows.</summary>
    /// <param name="t">The texts of the window language (group titles, <c>not stated</c>).</param>
    /// <param name="composition">The composition; its inventory and plugin scan are immutable for its life.</param>
    /// <returns>The groups
    /// (<see cref="GroupsOf(BaseTexts, IReadOnlyList{LicenseEntry}, IReadOnlyList{PluginLicenses})"/>).</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static IReadOnlyList<LicenseGroup> GroupsOf(BaseTexts t, CoreComposition composition)
    {
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(composition);
        return GroupsOf(t, composition.Licenses.Inventory.Entries, PluginsOf(composition.Plugins.Scan.Plugins));
    }

    /// <summary>The licenses of the admitted plugins (scan state <see cref="PluginState.Waiting"/> with an identity),
    /// in scan order.</summary>
    /// <param name="scanned">The rows of the plugin scan.</param>
    /// <returns>Each admitted plugin with its plugin entry (the first of that kind, null without inventory) and its
    /// dependencies.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scanned"/> is null.</exception>
    internal static IReadOnlyList<PluginLicenses> PluginsOf(IReadOnlyList<ScannedPlugin> scanned)
    {
        ArgumentNullException.ThrowIfNull(scanned);
        List<PluginLicenses> plugins = new(scanned.Count);
        foreach (ScannedPlugin plugin in scanned)
        {
            // Only an admitted row is a plugin a person accepts; a skipped or failed row loads nothing and lists
            // nothing.
            if (plugin is not { State: PluginState.Waiting, Identity: { } identity })
            {
                continue;
            }

            LicenseEntry? own = null;
            List<LicenseEntry> dependencies = [];
            foreach (LicenseEntry entry in plugin.Licenses?.Entries ?? [])
            {
                if (entry.Kind == LicenseEntryKind.Plugin)
                {
                    own ??= entry;
                }
                else if (entry.Kind == LicenseEntryKind.PluginDependency)
                {
                    dependencies.Add(entry);
                }
            }

            plugins.Add(new PluginLicenses(identity, own, dependencies));
        }

        return plugins;
    }

    /// <summary>The groups of the list in their fixed order: application, components, runtime, assets (the inventory's
    /// entries of
    /// that kind in inventory order), then plugins (each plugin's line, then its dependencies). A group without lines
    /// is left out.</summary>
    /// <param name="t">The texts of the window language (group titles, <c>not stated</c>).</param>
    /// <param name="entries">The application's inventory entries.</param>
    /// <param name="plugins">The admitted plugins with their licenses.</param>
    /// <returns>The groups; the lines numbered 0 to n-1 across all groups.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Cost: two passes over the entries per base group (a short fixed number) and one over the plugins; runs
    /// once per
    /// language, never per render.</remarks>
    internal static IReadOnlyList<LicenseGroup> GroupsOf(BaseTexts t, IReadOnlyList<LicenseEntry> entries,
        IReadOnlyList<PluginLicenses> plugins)
    {
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(plugins);
        List<LicenseGroup> groups = new(5);
        int index = 0;
        _AddKind(groups, "application", t.GroupApplication, entries, LicenseEntryKind.Application, ref index);
        _AddKind(groups, "components", t.GroupComponents, entries, LicenseEntryKind.Component, ref index);
        _AddKind(groups, "runtime", t.GroupRuntime, entries, LicenseEntryKind.Runtime, ref index);
        _AddKind(groups, "assets", t.GroupAssets, entries, LicenseEntryKind.Asset, ref index);

        // Plugins: the plugin as a person knows it (its UI name, the package id as tooltip), then its private
        // dependencies under it.
        List<LicenseLine> lines = [];
        foreach (PluginLicenses plugin in plugins)
        {
            PluginIdentity identity = plugin.Identity;
            string prefix = "plugin/" + identity.Name;
            lines.Add(plugin.Entry is { } own
                ? new LicenseLine(index++, prefix, identity.UiName, own.Name, own.Version, own.License, own.Holder, own
                    .Link, own.RequiredBy,
                    own.Text, Dependency: false)
                : new LicenseLine(index++, prefix, identity.UiName, null, identity.Version, t.NotStated, null, null,
                    null, string.Empty,
                    Dependency: false));
            foreach (LicenseEntry dependency in plugin.Dependencies)
            {
                lines.Add(_LineOf(index++, prefix + "/" + _KeyOf(dependency), dependency, dependency.RequiredBy
                    ?? identity.UiName, true));
            }
        }

        if (lines.Count > 0)
        {
            groups.Add(new LicenseGroup("plugins", t.GroupPlugins, lines));
        }

        return groups;
    }

    /// <summary>Adds the group of one entry kind, when the inventory has entries of that kind.</summary>
    /// <param name="groups">The groups so far.</param>
    /// <param name="id">The group id.</param>
    /// <param name="title">The group title.</param>
    /// <param name="entries">The inventory entries.</param>
    /// <param name="kind">The kind of the group.</param>
    /// <param name="index">The next line number; advanced by the lines added.</param>
    private static void _AddKind(List<LicenseGroup> groups, string id, string title,
        IReadOnlyList<LicenseEntry> entries, LicenseEntryKind kind,
        ref int index)
    {
        List<LicenseLine> lines = [];
        foreach (LicenseEntry entry in entries)
        {
            if (entry.Kind == kind)
            {
                lines.Add(_LineOf(index++, _KeyOf(entry), entry, entry.RequiredBy, false));
            }
        }

        if (lines.Count > 0)
        {
            groups.Add(new LicenseGroup(id, title, lines));
        }
    }

    /// <summary>The line of an inventory entry shown under its own name.</summary>
    /// <param name="index">The line number.</param>
    /// <param name="key">The line key.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="requiredBy">What requires it, or null.</param>
    /// <param name="dependency">Whether it is a plugin's dependency.</param>
    /// <returns>The line.</returns>
    private static LicenseLine _LineOf(int index, string key, LicenseEntry entry, string? requiredBy,
        bool dependency) =>
        new(index, key, entry.Name, null, entry.Version, entry.License, entry.Holder, entry.Link, requiredBy, entry
            .Text, dependency);

    /// <summary>The key of an entry within its group: kind, name, and version.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The key.</returns>
    private static string _KeyOf(LicenseEntry entry) => Invariant($"{entry.Kind}/{entry.Name}/{entry.Version}");

    /// <summary>The number of lines in the groups.</summary>
    /// <param name="groups">The groups.</param>
    /// <returns>The sum of their line counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="groups"/> is null.</exception>
    internal static int CountLines(IReadOnlyList<LicenseGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        int count = 0;
        foreach (LicenseGroup group in groups)
        {
            count += group.Lines.Count;
        }

        return count;
    }

    #endregion

    #region Summary

    /// <summary>The licenses of the lines with how many lines show each: the most frequent first; equal counts by
    /// license name
    /// (ignoring case, then ordinal, so the order is the same on every run).</summary>
    /// <param name="groups">The groups of the list (all lines, not narrowed).</param>
    /// <returns>One count per distinct license (ordinal: <c>MIT</c> and <c>mit</c> are two); empty for no
    /// lines.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="groups"/> is null.</exception>
    /// <remarks>Cost: one dictionary update per line and one sort of the distinct licenses (a handful); runs once per
    /// language. A count
    /// cannot overflow: it is at most the number of lines, itself an <see cref="int"/> list count.</remarks>
    internal static IReadOnlyList<LicenseCount> CountLicenses(IReadOnlyList<LicenseGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        // Count per license as the line shows it, so the summary agrees with what a person reads in the license column.
        Dictionary<string, int> counts = new(StringComparer.Ordinal);
        foreach (LicenseGroup group in groups)
        {
            foreach (LicenseLine line in group.Lines)
            {
                counts[line.License] = counts.GetValueOrDefault(line.License) + 1;
            }
        }

        // Most frequent first; ties by name so two runs never swap equal licenses.
        List<LicenseCount> ordered = new(counts.Count);
        foreach (KeyValuePair<string, int> pair in counts)
        {
            ordered.Add(new LicenseCount(pair.Key, pair.Value));
        }

        ordered.Sort(static (left, right) => _CompareCounts(left, right));
        return ordered;
    }

    /// <summary>The order of the summary: the higher count first, then the license name ignoring case, then
    /// ordinal.</summary>
    /// <param name="left">One count.</param>
    /// <param name="right">The other count.</param>
    /// <returns>Negative when <paramref name="left"/> comes first, positive when <paramref name="right"/> does, 0 for
    /// the same.</returns>
    private static int _CompareCounts(LicenseCount left, LicenseCount right)
    {
        int byCount = right.Count.CompareTo(left.Count);
        if (byCount != 0)
        {
            return byCount;
        }

        int byName = StringComparer.OrdinalIgnoreCase.Compare(left.License, right.License);
        return byName != 0
            ? byName
            : StringComparer.Ordinal.Compare(left.License, right.License);
    }

    /// <summary>The license popup's summary line: the number of lines, then each license with its count in the order of
    /// <see cref="CountLicenses"/>, joined with <c> · </c>, for example
    /// <c>312 entries · MIT 190 · Apache-2.0 80</c>.</summary>
    /// <param name="t">The texts of the window language (<see cref="BaseTexts.EntryCount"/>).</param>
    /// <param name="groups">The groups of the list (all lines, not narrowed).</param>
    /// <returns>The line; <c>0 entries</c> alone for no lines. Every license is listed (none cut): the line wraps where
    /// it is long.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static string SummaryOf(BaseTexts t, IReadOnlyList<LicenseGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(groups);
        IReadOnlyList<LicenseCount> counts = CountLicenses(groups);
        StringBuilder line = new(t.EntryCount(CountLines(groups)), 16 + (counts.Count * 24));
        foreach (LicenseCount count in counts)
        {
            _ = line.Append(" · ").Append(count.License).Append(' ').Append(DisplayFormat.Count(count.Count));
        }

        return line.ToString();
    }

    #endregion

    #region Filter

    /// <summary>Whether a line matches a filter text: its shown name, its package id, its version, its license, or its
    /// holder holds the
    /// text, ignoring case. The link, required by, and the license text are not searched.</summary>
    /// <param name="line">The line.</param>
    /// <param name="text">The filter text, not empty; matched literally.</param>
    /// <returns><see langword="true"/> when one of the facts holds <paramref name="text"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Security: an ordinal comparison, never a pattern, so a typed text cannot cost more than one scan per
    /// fact.</remarks>
    internal static bool Matches(LicenseLine line, string text)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(text);
        return line.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
            || (line.PackageId?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)
            || line.Version.Contains(text, StringComparison.OrdinalIgnoreCase)
            || line.License.Contains(text, StringComparison.OrdinalIgnoreCase)
            || (line.Holder?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    /// <summary>The groups narrowed by a filter text: each group with its matching lines in order, a group without a
    /// match left out.</summary>
    /// <param name="groups">Every group.</param>
    /// <param name="text">The filter text; empty narrows nothing.</param>
    /// <param name="matching">The number of matching lines (all lines for an empty text).</param>
    /// <returns>The narrowed groups; <paramref name="groups"/> itself for an empty text.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Cost: one <see cref="Matches"/> per line over the in-memory list, after the quiet time, never per
    /// keystroke.</remarks>
    internal static IReadOnlyList<LicenseGroup> Narrow(IReadOnlyList<LicenseGroup> groups, string text,
        out int matching)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            matching = CountLines(groups);
            return groups;
        }

        matching = 0;
        List<LicenseGroup> shown = [];
        foreach (LicenseGroup group in groups)
        {
            List<LicenseLine>? lines = null;
            foreach (LicenseLine line in group.Lines)
            {
                if (Matches(line, text))
                {
                    (lines ??= []).Add(line);
                }
            }

            if (lines is not null)
            {
                matching += lines.Count;
                shown.Add(group with { Lines = lines });
            }
        }

        return shown;
    }

    /// <summary>Takes a typed text and narrows by it after the quiet time; a newer keystroke or a clear ends the
    /// wait.</summary>
    /// <param name="args">The input event; its value is the box's text.</param>
    /// <returns>A task that ends after the narrowing, or at once when the wait was ended.</returns>
    private async Task _OnFilterInputAsync(ChangeEventArgs args)
    {
        // Security: the value comes from the browser. The box's maxlength stops a person at the bound, so a longer
        // value comes only
        // from a modified client: it is refused (the list keeps its text), never cut, which would narrow by a text
        // nobody typed.
        string text = args.Value as string ?? string.Empty;
        if (text.Length > NarrowBar.MaxTextLength)
        {
            return;
        }

        _Text = text;
        CancellationToken quiet = _StartQuiet();
        await Task.Delay(_QuietTime, quiet).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext
            | ConfigureAwaitOptions.SuppressThrowing);

        // Another keystroke, a clear, or the dispose ended this quiet time; that one decides.
        if (quiet.IsCancellationRequested)
        {
            return;
        }

        _Apply(_Text);
    }

    /// <summary>Clears the filter text and shows every line again at once.</summary>
    private void _ClearFilter()
    {
        _EndQuiet();
        _Text = string.Empty;
        _Apply(string.Empty);
    }

    /// <summary>Narrows the shown lines by a text.</summary>
    /// <param name="text">The text; empty for none.</param>
    private void _Apply(string text)
    {
        _Applied = text;
        _Shown = Narrow(_Groups, text, out _Matching);
    }

    /// <summary>Ends a running quiet time and starts a new one.</summary>
    /// <returns>The token of the new quiet time.</returns>
    private CancellationToken _StartQuiet()
    {
        _EndQuiet();
        CancellationTokenSource quiet = new();
        _Quiet = quiet;
        return quiet.Token;
    }

    /// <summary>Ends the running quiet time, if any.</summary>
    private void _EndQuiet()
    {
        if (_Quiet is { } quiet)
        {
            _Quiet = null;
            quiet.Cancel();
            quiet.Dispose();
        }
    }

    #endregion

    #region Opening in place

    /// <summary>Opens a closed line or closes an opened one; other lines keep their state.</summary>
    /// <param name="key">The line key.</param>
    private void _Toggle(string key)
    {
        if (!_Open.Remove(key))
        {
            _ = _Open.Add(key);
        }
    }

    /// <summary>The element id of a line's opened part.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The id, unique on the page.</returns>
    private string _DetailsId(LicenseLine line) => Invariant($"{_IdPrefix}-{line.Index}");

    /// <summary>The paragraphs of a license text (<see cref="LicenseTextLayout.Paragraphs"/>), laid out on the first
    /// call for this text
    /// and cached for the list's life.</summary>
    /// <param name="text">The text; one of the list's lines.</param>
    /// <returns>The paragraphs, in order; empty for an empty text.</returns>
    private IReadOnlyList<string> _ParagraphsOf(string text)
    {
        if (!_Paragraphs.TryGetValue(text, out IReadOnlyList<string>? paragraphs))
        {
            paragraphs = LicenseTextLayout.Paragraphs(text);
            _Paragraphs.Add(text, paragraphs);
        }

        return paragraphs;
    }

    #endregion

    #region Display helpers

    /// <summary>Splits a component name right after each interior dot so the markup can place <c>&lt;wbr&gt;</c>
    /// break opportunities between dot-separated segments without altering text content or copy/paste.</summary>
    /// <param name="name">The shown name.</param>
    /// <returns>One or more contiguous segments whose concatenation equals <paramref name="name"/>; a name without an
    /// interior dot returns a single-element list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    internal static IReadOnlyList<string> BreakableNameParts(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int dot = name.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0 || dot + 1 >= name.Length)
        {
            return [name];
        }

        List<string> parts = [];
        int start = 0;
        while (dot >= 0 && dot + 1 < name.Length)
        {
            int end = dot + 1;
            parts.Add(name[start..end]);
            start = end;
            dot = name.IndexOf('.', start);
        }

        parts.Add(name[start..]);
        return parts;
    }

    /// <summary>The address of a link that may become an anchor: an absolute http or https address.</summary>
    /// <param name="link">The link of an entry, or null.</param>
    /// <returns>The parsed address, or null for an absent link or any other value (shown as text).</returns>
    /// <remarks>Security: a <c>javascript:</c>, <c>data:</c>, or <c>file:</c> address in an untrusted inventory never
    /// becomes a link.</remarks>
    internal static Uri? SafeLink(string? link) =>
        link is not null && Uri.TryCreate(link, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttps
            || uri.Scheme == Uri.UriSchemeHttp)
            ? uri
            : null;

    #endregion

    #region Dispose

    /// <summary>Ends a running quiet time.</summary>
    public void Dispose() => _EndQuiet();

    #endregion
}
