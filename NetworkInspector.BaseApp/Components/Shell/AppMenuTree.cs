// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The ARIA role of an app menu node.</summary>
internal enum MenuItemRole : byte
{
    /// <summary>A plain entry (<c>menuitem</c>) that runs its command.</summary>
    Item,

    /// <summary>One of a group (<c>menuitemradio</c>).</summary>
    Radio,

    /// <summary>An on/off entry (<c>menuitemcheckbox</c>).</summary>
    Checkbox,

    /// <summary>An entry that opens its children.</summary>
    Submenu,

    /// <summary>A line between two groups of one branch (<c>separator</c>); no label, no command, never
    /// focused.</summary>
    Separator,
}

/// <summary>One node of the app menu.</summary>
/// <param name="Key">A stable key for <c>@key</c> and tests, the path of the node (<c>profiles/:manage</c>).</param>
/// <param name="Label">The shown text.</param>
/// <param name="Role">The role.</param>
/// <param name="CommandName">The command a leaf runs, or null for a leaf that does nothing (the active
/// profile).</param>
/// <param name="ParametersJson">Its parameters, or null for <c>{}</c>.</param>
/// <param name="Target">Its target, or null.</param>
/// <param name="Checked">Whether a radio or checkbox is on.</param>
/// <param name="PluginMark">The plugin's UI name on a plugin branch, or null.</param>
/// <param name="Children">The children of a branch or submenu.</param>
/// <param name="Confirm">Whether the command runs confirmed (the click is the person's confirmation).</param>
/// <param name="Icon">A known icon name shown before the label of a leaf or a declared submenu, or null for
/// none.</param>
/// <param name="Tooltip">The tooltip of an enabled leaf or of a declared submenu, or null for none.</param>
/// <param name="Enabled">Whether the leaf runs its command; false shows it disabled with
/// <paramref name="Reason"/>.</param>
/// <param name="Reason">Why a disabled leaf is off (its tooltip); null while enabled.</param>
internal sealed record MenuNode(string Key, string Label, MenuItemRole Role, string? CommandName,
    string? ParametersJson, string? Target,
    bool Checked, string? PluginMark, ImmutableArray<MenuNode> Children, bool Confirm = false, string? Icon = null,
        string? Tooltip = null,
    bool Enabled = true, string? Reason = null);

/// <summary>What the app menu shows now.</summary>
/// <param name="Texts">The base texts of the window language.</param>
/// <param name="Profiles">The profile names in list order.</param>
/// <param name="ActiveProfile">The active profile's name.</param>
/// <param name="Contributions">The application and plugin entries in add order: the build-time ones, then the
/// application's runtime ones.</param>
/// <param name="Guides">The application's guides in add order.</param>
/// <param name="Resolve">Resolves a contribution label in the window language.</param>
internal sealed record AppMenuInput(BaseTexts Texts, IReadOnlyList<string> Profiles, string ActiveProfile,
    ImmutableArray<MenuContribution> Contributions, ImmutableArray<GuideContribution> Guides, Func<LocalText,
        string> Resolve)
{
    /// <summary>The disabled text of a plugin by its unique name (<c>plugin {UiName} is disabled: {reason}</c>), or
    /// null while it
    /// runs; null for none disabled. A disabled plugin's entries show disabled with that text, and its checks are not
    /// called.</summary>
    internal Func<string, string?>? PluginDisabled { get; init; }

    /// <summary>The submenu declarations of the application and the plugins in add order: each gives the submenu its
    /// path names its
    /// label, icon, and tooltip while an entry lies under it; default or empty for none.</summary>
    internal ImmutableArray<SubmenuContribution> Submenus { get; init; }

    /// <summary>The run's record of failed entries and warned icons (one Error or Warning per entry or icon and run),
    /// or null to
    /// report every failure (tests).</summary>
    internal ShellContributions? Failures { get; init; }

    /// <summary>Where the Error of a failed entry and the Warning of an unknown icon go, or null to drop them
    /// (tests).</summary>
    internal IMessageSink? Messages { get; init; }

    /// <summary>The run's icons, the bundled ones and the application's: an icon name they do not know shows the
    /// neutral icon. The
    /// bundled set alone by default (tests).</summary>
    internal IconCatalog Icons { get; init; } = IconCatalog.Bundled;

    /// <summary>Evaluates the action an entry names for its subject (<see cref="ActionRegistry.ForAction"/>), or null
    /// when the run has no
    /// actions (tests). An entry whose action answers nothing is left out with one Error.</summary>
    internal Func<string, Subject?, SubjectAction?>? Actions { get; init; }
}

/// <summary>Builds the app menu, which holds commands only (every page lives on the page rail): the application's
/// branches in add
/// order, one branch per plugin with entries (labelled by the plugin's UI name, badged), Profiles (one radio per
/// profile, then Manage
/// profiles), Help (the application's guides; left out without guides). The application ends through the Exit control
/// at the foot
/// of the page rail (<see cref="RailExit"/>), never through the menu. A branch without entries is left out. Submenus
/// nest up
/// to <see cref="MaxSubmenuDepth"/> levels below their branch and take the parts of their declaration
/// (<see cref="AppMenuSubmenu"/>).</summary>
/// <remarks>Thread-safe; pure apart from the entries' own checks (<see cref="AppMenuEntry.Checked"/>,
/// <see cref="AppMenuEntry.State"/>),
/// which it calls once per entry and build, and the one Error or Warning it reports through
/// <see cref="AppMenuInput.Messages"/>.
/// Branches are keyed by owner (<c>app/…</c> for the application, <c>plugin/…</c> for a plugin), so a
/// plugin whose UI name equals an application branch gets a branch of its own. Intermediate path segments are shown as
/// given (not
/// translated) unless a submenu declaration gives a label. The base keys are <c>profiles</c>,
/// <c>profiles/{escaped name}</c>,
/// <c>profiles/:manage</c>, <c>help</c>, and <c>help/guide/{key}</c>; a separator is keyed
/// <c>{branch key}//{group}</c>,
/// which no entry key can equal (a segment is never empty).
/// Sync: the node keys with the UI tests (AppMenuTests, AppMenuEntriesTests,
/// ProfileTests, OneHomeTests) and the README of the web package (§ Shell, App menu).</remarks>
internal static class AppMenuTree
{
    #region Path rules

    /// <summary>Branch names an application may not use (ordinal, ignore case): the base's own branches.</summary>
    internal static ImmutableArray<string> Reserved { get; } = ["Profiles", "Help"];

    /// <summary>The longest segment of a path.</summary>
    private const int _MaxSegment = 64;

    /// <summary>The most submenu levels below an application's or plugin's branch.</summary>
    /// <remarks>PRESENT: eight indents of the drawer (below its Menu node's own indent) still fit a 320 px window;
    /// paths are the
    /// application's own code, no trust boundary.
    /// Sync: NetworkInspector.BaseApp/README.md § App menu ("up to 8 submenu levels").</remarks>
    internal const int MaxSubmenuDepth = 8;

    /// <summary>The text <see cref="DepthProblem"/> holds and <see cref="IsDepthProblem"/> looks for.</summary>
    private const string _DepthMark = " submenu levels deep; ";

    /// <summary>Checks an application entry's path: its branch, 0 to 8 submenus, and the entry (2 to 10 segments of 1
    /// to 64 visible
    /// characters); the branch is not reserved.</summary>
    /// <param name="path">The path, for example <c>Sample/New counter</c>.</param>
    /// <returns>The problem sentence, or null.</returns>
    /// <remarks>Shape first, then the depth (<see cref="DepthProblem"/>), then the reserved branches: a path that
    /// breaks the shape never
    /// reads as too deep.</remarks>
    internal static string? CheckApplicationPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "An app menu entry needs a path such as Sample/Name.";
        }

        // The branch and the entry are no levels: Sample/New counter is 0 levels deep.
        string[] segments = path.Split('/');
        if (segments.Length < 2 || !_SegmentsValid(segments))
        {
            return Invariant($"The app menu path '{WebMessages.Clip(path)}' needs a branch and an entry, each segment 1 to {_MaxSegment} characters.");
        }

        return _CheckDepthAndBranch(path, segments, segments.Length - 2);
    }

    /// <summary>Checks the path of an application's submenu declaration: its branch and 0 to 8 submenus, the submenu's
    /// own segment
    /// counting as a level (1 to 9 segments of 1 to 64 visible characters); the branch is not reserved.</summary>
    /// <param name="path">The path, for example <c>Sample/Counters</c>; the branch alone (<c>Sample</c>) declares the
    /// branch's parts.</param>
    /// <returns>The problem sentence, or null.</returns>
    /// <remarks>The same rule as <see cref="CheckApplicationPath"/> for an entry one level below the submenu, so every
    /// submenu a
    /// declaration can name is one that an entry can create; the sentences name the declared path.</remarks>
    internal static string? CheckApplicationSubmenuPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "An app menu submenu needs a path such as Sample/Name.";
        }

        // The branch is no level; the submenu's own segment is one: Sample/Counters is 1 level deep.
        string[] segments = path.Split('/');
        if (!_SegmentsValid(segments))
        {
            return Invariant($"The app menu submenu path '{WebMessages.Clip(path)}' needs segments of 1 to {_MaxSegment} characters.");
        }

        return _CheckDepthAndBranch(path, segments, segments.Length - 1);
    }

    /// <summary>The depth and reserved-branch rules of an application path whose shape holds.</summary>
    /// <param name="path">The path.</param>
    /// <param name="segments">Its segments, each 1 to 64 visible characters.</param>
    /// <param name="depth">Its submenu levels below the branch.</param>
    /// <returns>The problem sentence, or null.</returns>
    private static string? _CheckDepthAndBranch(string path, string[] segments, int depth)
    {
        if (depth > MaxSubmenuDepth)
        {
            return DepthProblem(path, depth);
        }

        // Invariant: the base owns Profiles and Help; an application writes only into a branch of its own.
        string first = segments[0];
        if (Reserved.Contains(first, StringComparer.OrdinalIgnoreCase))
        {
            return Invariant($"The app menu path '{WebMessages.Clip(path)}' starts with the reserved branch {first}; ")
                + Invariant($"an application adds entries under its own branch, for example Sample/{segments[^1]}.");
        }

        return null;
    }

    /// <summary>Checks a plugin entry's path inside the plugin's own branch: 0 to 8 submenus and the entry (1 to 9
    /// segments of 1 to 64
    /// visible characters).</summary>
    /// <param name="path">The path, for example <c>Say hello</c>.</param>
    /// <returns>The problem sentence, or null; <see cref="IsDepthProblem"/> tells the depth rule's sentence
    /// apart.</returns>
    /// <remarks>No reserved names: the base places every plugin entry under the plugin's branch, never at the top
    /// level. Shape first,
    /// then the depth.</remarks>
    internal static string? CheckPluginPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "A plugin's app menu entry needs a path such as Name.";
        }

        // The plugin's branch lies above the path, and the entry is no level: Say hello is 0 levels deep.
        string[] segments = path.Split('/');
        if (!_SegmentsValid(segments))
        {
            return Invariant($"The app menu path '{WebMessages.Clip(path)}' of a plugin needs an entry, each segment 1 to {_MaxSegment} ")
                + "characters, inside the plugin's branch.";
        }

        return segments.Length - 1 > MaxSubmenuDepth
            ? DepthProblem(path, segments.Length - 1)
            : null;
    }

    /// <summary>Checks the path of a plugin's submenu declaration inside the plugin's own branch: 1 to 8 submenus, the
    /// submenu's own
    /// segment counting as a level (1 to 8 segments of 1 to 64 visible characters).</summary>
    /// <param name="path">The path, for example <c>Tools</c>.</param>
    /// <returns>The problem sentence, or null.</returns>
    /// <remarks>The same rule as <see cref="CheckPluginPath"/> for an entry one level below the submenu; the sentences
    /// name the
    /// declared path.</remarks>
    internal static string? CheckPluginSubmenuPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "A plugin's app menu submenu needs a path such as Name.";
        }

        string[] segments = path.Split('/');
        if (!_SegmentsValid(segments))
        {
            return Invariant($"The app menu submenu path '{WebMessages.Clip(path)}' of a plugin needs segments of 1 to {_MaxSegment} ")
                + "characters inside the plugin's branch.";
        }

        return segments.Length > MaxSubmenuDepth
            ? DepthProblem(path, segments.Length)
            : null;
    }

    /// <summary>The sentence of a path deeper than <see cref="MaxSubmenuDepth"/>.</summary>
    /// <param name="path">The path as given; clipped to 64 characters in the sentence.</param>
    /// <param name="depth">Its submenu levels below the branch.</param>
    /// <returns>
    /// <c>The app menu path '{path}' is {depth} submenu levels deep; at most 8 are allowed below its branch.</c>
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal static string DepthProblem(string path, int depth)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Invariant($"The app menu path '{WebMessages.Clip(path)}' is {depth}{_DepthMark}at most {MaxSubmenuDepth} are allowed below its branch.");
    }

    /// <summary>Whether a refusal of <see cref="CheckPluginPath"/> is the depth rule's sentence (the plugin keeps its
    /// other entries).</summary>
    /// <param name="problem">A sentence of <see cref="CheckPluginPath"/>.</param>
    /// <returns><see langword="true"/> for the sentence of <see cref="DepthProblem"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="problem"/> is null.</exception>
    /// <remarks>Reliable for the sentences of <see cref="CheckPluginPath"/>: the shape is checked before the depth, so
    /// a shape sentence
    /// could match only when the plugin's own path holds the words <c> submenu levels deep; </c>, and that path is
    /// refused either
    /// way.</remarks>
    internal static bool IsDepthProblem(string problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        return problem.Contains(_DepthMark, StringComparison.Ordinal);
    }

    /// <summary>Checks the icon name of a submenu declaration: none, or 1 to 64 characters.</summary>
    /// <param name="submenu">The declaration.</param>
    /// <returns>The problem sentence that names the submenu's path, or null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="submenu"/> is null.</exception>
    /// <remarks>Only the length: a name the icon set does not know shows the neutral icon with one Warning, as an
    /// entry's does.</remarks>
    internal static string? CheckSubmenuIcon(AppMenuSubmenu submenu)
    {
        ArgumentNullException.ThrowIfNull(submenu);
        return submenu.Icon is { Length: 0 or > _MaxSegment }
            ? Invariant($"The icon name of the app menu submenu '{WebMessages.Clip(submenu.Path ?? string.Empty)}' has 1 to {_MaxSegment} characters.")
            : null;
    }

    /// <summary>Checks that a new entry names its own menu node: no other entry has the same node key, and no entry is
    /// a leaf whose
    /// key is a submenu of another's path (<c>Sample/More</c> next to <c>Sample/More/Deep</c>).</summary>
    /// <param name="existing">The entries added before (any owner; keys of different owners never meet).</param>
    /// <param name="added">The new entry, its path checked already.</param>
    /// <returns>The problem sentence that names both paths, or null.</returns>
    /// <remarks>Invariant: every node key of one menu is unique, because the menu renders each node with <c>@key</c>
    /// and the UI tests
    /// find it by <c>data-menu</c>; the keys compare as <see cref="Build"/> makes them (lower-cased segments). Cost:
    /// one pass over
    /// the entries, a few dozen; called at each add.</remarks>
    internal static string? CheckKeys(IEnumerable<MenuContribution> existing, MenuContribution added)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(added);
        string key = _LeafKey(added);
        foreach (MenuContribution other in existing)
        {
            string otherKey = _LeafKey(other);
            string path = WebMessages.Clip(added.Entry.Path);
            string otherPath = WebMessages.Clip(other.Entry.Path);
            if (string.Equals(key, otherKey, StringComparison.Ordinal))
            {
                return Invariant($"The app menu path '{path}' names the same entry as the path '{otherPath}'.");
            }

            if (otherKey.StartsWith(key + "/", StringComparison.Ordinal))
            {
                return Invariant($"The app menu path '{path}' is an entry, and the path '{otherPath}' makes it a submenu; give one of them another name.");
            }

            if (key.StartsWith(otherKey + "/", StringComparison.Ordinal))
            {
                return Invariant($"The app menu path '{otherPath}' is an entry, and the path '{path}' makes it a submenu; give one of them another name.");
            }
        }

        return null;
    }

    /// <summary>The node key <see cref="Build"/> gives the leaf of an entry: <c>app/{path}</c> or
    /// <c>plugin/{name}/{path}</c>,
    /// lower-cased.</summary>
    /// <param name="contribution">The entry and its owner.</param>
    /// <returns>The key.</returns>
    private static string _LeafKey(MenuContribution contribution) => contribution.FromPlugin
        ? Invariant($"plugin/{contribution.Entry.Owner.ToLowerInvariant()}/{contribution.Entry.Path.ToLowerInvariant()}")
        : Invariant($"app/{contribution.Entry.Path.ToLowerInvariant()}");

    /// <summary>Whether every segment has 1 to 64 characters and is not blank.</summary>
    /// <param name="segments">The segments.</param>
    /// <returns><see langword="true"/> when all are valid.</returns>
    private static bool _SegmentsValid(string[] segments) =>
        !segments.Any(static segment => segment.Length is 0 or > _MaxSegment || string.IsNullOrWhiteSpace(segment));

    #endregion

    #region Tree building

    /// <summary>Builds the tree.</summary>
    /// <param name="input">What the menu shows now.</param>
    /// <returns>The top-level nodes in menu order: the application's branches, the plugin branches, Profiles, Help
    /// (only with guides).
    /// No node opens a page of the rail, and none ends the application.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> is null.</exception>
    internal static ImmutableArray<MenuNode> Build(AppMenuInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        // Contributions under their owner's branch: the application's by its first segment, a plugin's under its UI
        // name.
        List<Builder> own = [];
        List<Builder> plugins = [];
        foreach (MenuContribution contribution in input.Contributions)
        {
            // The entry's parts first: an entry whose check failed is left out before its branch or submenus exist, so
            // a branch whose
            // entries all failed is left out like an empty one.
            if (!_TryReadState(contribution, input, out bool isChecked, out MenuEntryState state)
                || !_TryReadAction(contribution, input, state, out SubjectAction? named))
            {
                continue;
            }

            string[] segments = contribution.Entry.Path.Split('/');
            Builder node;
            int start;
            if (contribution.FromPlugin)
            {
                // Keyed by the plugin name (Entry.Owner, unique ignoring case), labelled by the UI name, which two
                // plugins may share.
                node = _Branch(plugins, "plugin", contribution.Entry.Owner, contribution.OwnerName, contribution.OwnerName);
                start = 0;
            }
            else
            {
                node = _Branch(own, "app", segments[0], segments[0], null);
                start = 1;
            }

            // Intermediate segments become submenus (shown as given); the last segment keys the leaf.
            for (int i = start; i < segments.Length - 1; i++)
            {
                node = node.Child(segments[i]);
            }

            // An entry with a check mark is an on/off entry; a disabled one keeps its reason as the tooltip it shows
            // instead.
            AppMenuEntry entry = contribution.Entry;
            MenuItemRole role = entry.Checked is null
                ? MenuItemRole.Item
                : MenuItemRole.Checkbox;
            string key = Invariant($"{node.Key}/{segments[^1].ToLowerInvariant()}");
            if (named is not null)
            {
                // The action's parts in the window language: label, icon, tooltip, command, parameters, target, and its
                // state.
                string? actionReason = named.State.Reason is { } why
                    ? input.Resolve(why)
                    : null;
                node.Leaves.Add((entry.Group, new MenuNode(key, input.Resolve(named.Definition.Label), role, named
                    .Definition.CommandName,
                    named.Parameters, named.Target, isChecked, null, [], Icon: _ActionIconOf(named.Definition.Icon,
                        input),
                    Tooltip: input.Resolve(named.Definition.Tooltip), Enabled: named.State.Enabled, Reason: named.State
                        .Enabled
                        ? null
                        : actionReason)));
                continue;
            }

            string? tooltip = entry.Tooltip is { } tip
                ? input.Resolve(tip)
                : null;
            string? reason = state.Enabled
                ? null
                : state.Reason;
            node.Leaves.Add((entry.Group, new MenuNode(key, input.Resolve(entry.Label), role,
                entry.CommandName, entry.ParametersJson, entry.Target, isChecked, null, [],
                Icon: _IconOf(entry.Icon, Invariant($"App menu entry {WebMessages.Clip(entry.Path)}"), contribution.OwnerName, input),
                    Tooltip: tooltip,
                Enabled: state.Enabled, Reason: reason)));
        }

        // The declared parts of the submenus the entries created: label, icon, and tooltip. A declaration without an
        // entry under it
        // finds no node and creates none, so a submenu still shows only while it holds an entry.
        if (!input.Submenus.IsDefaultOrEmpty)
        {
            foreach (SubmenuContribution declared in input.Submenus)
            {
                if (_FindSubmenu(declared, own, plugins) is { } submenu)
                {
                    AppMenuSubmenu parts = declared.Submenu;
                    submenu.Label = input.Resolve(parts.Label);
                    submenu.Icon = _IconOf(parts.Icon, Invariant($"App menu submenu {WebMessages.Clip(parts.Path)}"), declared.OwnerName,
                        input);
                    submenu.Tooltip = parts.Tooltip is { } tip
                        ? input.Resolve(tip)
                        : null;
                }
            }
        }

        // The base branches follow the application's and the plugins' branches; Help shows only when the application
        // has guides.
        MenuNode? help = _Help(input);
        return help is null
            ? [.. own.Select(static branch => branch.ToNode()), .. plugins.Select(static branch => branch.ToNode()),
                _Profiles(input)]
            : [.. own.Select(static branch => branch.ToNode()), .. plugins.Select(static branch => branch.ToNode()),
                _Profiles(input), help];
    }

    /// <summary>Reads the check mark and the enabled state of one entry. A disabled plugin's entry stays, disabled with
    /// the plugin's
    /// disabled text, and none of its code runs; an entry that failed before in this run, whose check throws, or that
    /// is disabled
    /// without a reason is left out, with one Error per entry and run that names its path.</summary>
    /// <param name="contribution">The entry and its owner.</param>
    /// <param name="input">What the menu shows now (the disabled plugins, the failed entries, the message
    /// sink).</param>
    /// <param name="isChecked">Whether an on/off entry is on; false for a plain entry and when left out.</param>
    /// <param name="state">The enabled state; enabled when the entry has no <see cref="AppMenuEntry.State"/>.</param>
    /// <returns><see langword="false"/> when the entry is left out.</returns>
    /// <remarks>Security: a check is code of the application or a plugin, so this is a containment boundary that
    /// catches every
    /// exception but an out-of-memory one; rejected: letting it reach the shell's error boundary, which would take the
    /// whole menu
    /// down for one entry. Residual risk: a check that blocks holds this window's dispatcher (documented on
    /// <see cref="AppMenuEntry.Checked"/>). Cost: two delegate calls per entry and build; a build runs when the menu
    /// opens.</remarks>
    private static bool _TryReadState(MenuContribution contribution, AppMenuInput input, out bool isChecked,
        out MenuEntryState state)
    {
        AppMenuEntry entry = contribution.Entry;
        isChecked = false;
        state = new();

        // Invariant: no code of a disabled plugin runs (the containment's rule), so its checks are not called; the
        // entry stays so a
        // person sees what the plugin would offer and why it does not.
        if (contribution.FromPlugin && input.PluginDisabled?.Invoke(entry.Owner) is { } disabled)
        {
            state = new(false, disabled);
            return true;
        }

        // An entry that failed once stays out for the run: its check is not called again, so a broken check costs one
        // Error.
        string id = _FailureId(contribution);
        if (input.Failures?.IsFailed(id) == true)
        {
            return false;
        }

        try
        {
            isChecked = entry.Checked is { } check && check();
            if (entry.State is { } read)
            {
                state = read();
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            isChecked = false;
            _Fail(contribution, id, input, ContributionBoundary.SafeMessage(exception), exception);
            return false;
        }

        // A disabled entry shows its reason as its tooltip; without one a person could not learn why it does nothing.
        if (!state.Enabled && string.IsNullOrWhiteSpace(state.Reason))
        {
            isChecked = false;
            _Fail(contribution, id, input, "it is disabled without a reason.", null);
            return false;
        }

        return true;
    }

    /// <summary>Evaluates the action an entry names. An entry without an action, or of a disabled plugin (whose code
    /// never runs), needs
    /// none; an entry whose action answers nothing (unknown id, wrong subject kind, a failed function) is left out with
    /// one Error per
    /// entry and run that names its path.</summary>
    /// <param name="contribution">The entry and its owner.</param>
    /// <param name="input">What the menu shows now.</param>
    /// <param name="state">The state <see cref="_TryReadState"/> read; disabled for a disabled plugin.</param>
    /// <param name="named">The evaluated action, or null for an entry without one.</param>
    /// <returns><see langword="false"/> when the entry is left out.</returns>
    private static bool _TryReadAction(MenuContribution contribution, AppMenuInput input, MenuEntryState state,
        out SubjectAction? named)
    {
        named = null;
        AppMenuEntry entry = contribution.Entry;
        if (entry.Action is not { } id || input.Actions is not { } actions
            || (contribution.FromPlugin && !state.Enabled && input.PluginDisabled?.Invoke(entry.Owner) is not null))
        {
            return true;
        }

        named = actions(id, entry.Subject);
        if (named is not null)
        {
            return true;
        }

        _Fail(contribution, _FailureId(contribution), input, Invariant($"its action {id} answers nothing for this subject."), null);
        return false;
    }

    /// <summary>The id of an entry in the run's failed set: apart from status and welcome item ids, which hold no
    /// space.</summary>
    /// <param name="contribution">The entry and its owner.</param>
    /// <returns>The id.</returns>
    private static string _FailureId(MenuContribution contribution) =>
        Invariant($"app-menu {contribution.Entry.Owner}/{contribution.Entry.Path}");

    /// <summary>Marks an entry failed and writes its one Error, which names its path; the source is the owner's
    /// name.</summary>
    /// <param name="contribution">The entry and its owner.</param>
    /// <param name="id">Its id in the failed set.</param>
    /// <param name="input">The failed set and the message sink.</param>
    /// <param name="reason">The sentence after <c>failed:</c>.</param>
    /// <param name="exception">The exception behind it, or null.</param>
    private static void _Fail(MenuContribution contribution, string id, AppMenuInput input, string reason,
        Exception? exception)
    {
        if (input.Failures is null || input.Failures.TryMarkFailed(id))
        {
            input.Messages?.Emit(MessageType.Error, contribution.OwnerName,
                Invariant($"App menu entry {WebMessages.Clip(contribution.Entry.Path)} failed: {reason}"), exception);
        }
    }

    /// <summary>The icon of an entry or a submenu: its name when the run's icons know it (bundled or the
    /// application's), the neutral
    /// icon for an unknown name (reported once per name and run, as the page rail does), or null for none.</summary>
    /// <param name="icon">The declared icon name, or null for none.</param>
    /// <param name="subject">Who declared it, the start of the Warning: <c>App menu entry {path}</c> or
    /// <c>App menu submenu {path}</c>.</param>
    /// <param name="ownerName">The source of the Warning: the application's display name or the plugin's UI
    /// name.</param>
    /// <param name="input">The warned set and the message sink.</param>
    /// <returns>A known icon name, or null.</returns>
    private static string? _IconOf(string? icon, string subject, string ownerName, AppMenuInput input)
    {
        if (icon is null || input.Icons.Contains(icon))
        {
            return icon;
        }

        if (input.Failures is null || input.Failures.TryMarkIconWarned(icon))
        {
            input.Messages?.Emit(MessageType.Warning, ownerName,
                Invariant($"{subject}: unknown icon '{WebMessages.Clip(icon)}'; the neutral icon is shown."));
        }

        return Icons.File;
    }

    /// <summary>The icon of an entry that stands for an action: the action's icon when the run's icons know it, the
    /// neutral icon for an
    /// unknown name (the action registry checked its form, as a tool's), or null for an action without an
    /// icon.</summary>
    /// <param name="icon">The action's icon name, or null.</param>
    /// <param name="input">The run's icons.</param>
    /// <returns>A known icon name, or null.</returns>
    private static string? _ActionIconOf(string? icon, AppMenuInput input) => icon is null || input.Icons.Contains(icon)
        ? icon
        : Icons.File;

    /// <summary>The submenu node a declaration names, when entries created it.</summary>
    /// <param name="declared">The declaration and its owner.</param>
    /// <param name="own">The application's branches.</param>
    /// <param name="plugins">The plugins' branches.</param>
    /// <returns>The node, or null when no entry lies under the declared path (or the path names an entry, not a
    /// submenu).</returns>
    /// <remarks>Keys compare as <see cref="Builder.Child"/> makes them (lower-cased segments), so a declaration matches
    /// its submenu
    /// in any case. Cost: one walk down the path per declaration and build.</remarks>
    private static Builder? _FindSubmenu(SubmenuContribution declared, List<Builder> own, List<Builder> plugins)
    {
        // An application path starts with its branch; a plugin path lies inside the plugin's branch, keyed by the
        // unique name.
        string[] segments = declared.Submenu.Path.Split('/');
        Builder? node;
        int start;
        if (declared.FromPlugin)
        {
            node = _Find(plugins, Invariant($"plugin/{declared.Owner.ToLowerInvariant()}"));
            start = 0;
        }
        else
        {
            node = _Find(own, Invariant($"app/{segments[0].ToLowerInvariant()}"));
            start = 1;
        }

        for (int i = start; node is not null && i < segments.Length; i++)
        {
            node = node.Find(segments[i]);
        }

        return node;
    }

    /// <summary>The branch of a key, or null.</summary>
    /// <param name="branches">The branches of one owner kind.</param>
    /// <param name="key">The branch key.</param>
    /// <returns>The branch, or null.</returns>
    private static Builder? _Find(List<Builder> branches, string key) =>
        branches.Find(existing => string.Equals(existing.Key, key, StringComparison.Ordinal));

    /// <summary>The Profiles branch: one radio per profile in list order, the active one checked, then Manage
    /// profiles.</summary>
    /// <param name="input">What the menu shows now.</param>
    /// <returns>The branch; never empty (Manage profiles always shows).</returns>
    private static MenuNode _Profiles(AppMenuInput input)
    {
        BaseTexts t = input.Texts;

        // The active profile's radio runs nothing: switching to the profile that is active is no change.
        List<MenuNode> profiles = new(input.Profiles.Count + 1);
        foreach (string profile in input.Profiles)
        {
            bool active = string.Equals(profile, input.ActiveProfile, StringComparison.Ordinal);

            // Keys keep the name's case: profile names are folder names, and Linux keeps two folders that differ only
            // in case apart.
            profiles.Add(new MenuNode(Invariant($"profiles/{Uri.EscapeDataString(profile)}"), profile, MenuItemRole.Radio,
                active
                    ? null
                    : ProfileCommands.Switch.Name, active
                    ? null
                    : JsonSerializer.Serialize(new ProfileNameParameters(profile), BaseJson.Options),
                null, active, null, [],
                Tooltip: active
                    ? t.AppMenuProfileActiveTip(profile)
                    : t.AppMenuProfileSwitchTip(profile)));
        }

        // Manage profiles links to the management home: the profile tab of the Settings page. Invariant: its key
        // segment ':manage'
        // never equals a profile key, because Uri.EscapeDataString escapes ':' in a profile name (a profile named
        // manage keeps its
        // own key profiles/manage).
        profiles.Add(new MenuNode("profiles/:manage", t.ManageProfiles, MenuItemRole.Item, "ui.navigate",
            "{\"page\":\"settings\",\"parameters\":{\"tab\":\"profile\"}}", null, false, null, [],
            Tooltip: t.ManageProfilesTip));
        return new MenuNode("profiles", t.AppMenuProfiles, MenuItemRole.Submenu, null, null, null, false, null,
            [.. profiles], Tooltip: t.AppMenuProfilesTip);
    }

    /// <summary>The Help branch: the application's guides in add order.</summary>
    /// <param name="input">What the menu shows now.</param>
    /// <returns>The branch, or null when the application declares no guide (an empty Help is left out).</returns>
    private static MenuNode? _Help(AppMenuInput input)
    {
        if (input.Guides.IsDefaultOrEmpty)
        {
            return null;
        }

        List<MenuNode> children = new(input.Guides.Length);
        foreach (GuideContribution guide in input.Guides)
        {
            children.Add(new MenuNode(Invariant($"help/guide/{guide.Key}"), input.Resolve(guide.Label), MenuItemRole.Item, guide
                .CommandName,
                guide.ParametersJson, null, false, null, []));
        }

        return new MenuNode("help", input.Texts.AppMenuHelp, MenuItemRole.Submenu, null, null, null, false, null, [
            .. children], Tooltip: input.Texts.AppMenuHelpTip);
    }

    /// <summary>The branch of an owner, created on first use in add order.</summary>
    /// <param name="branches">The branches of one owner kind.</param>
    /// <param name="prefix"><c>app</c> or <c>plugin</c>.</param>
    /// <param name="keyName">The name that keys the branch: the application's first segment, or the plugin's unique
    /// name. Lower-cased
    /// in the key, which is safe because plugin names are unique ignoring case.</param>
    /// <param name="label">The shown text: the segment as given, or the plugin's UI name.</param>
    /// <param name="pluginMark">The plugin's UI name for a plugin branch, or null.</param>
    /// <returns>The branch.</returns>
    private static Builder _Branch(List<Builder> branches, string prefix, string keyName, string label,
        string? pluginMark)
    {
        string key = Invariant($"{prefix}/{keyName.ToLowerInvariant()}");
        Builder? branch = _Find(branches, key);
        if (branch is null)
        {
            branch = new Builder(key, label, pluginMark);
            branches.Add(branch);
        }

        return branch;
    }

    /// <summary>A node while the tree is built.</summary>
    /// <param name="key">The key.</param>
    /// <param name="label">The text until a submenu declaration sets <see cref="Label"/>.</param>
    /// <param name="pluginMark">The plugin badge of a plugin branch, or null.</param>
    private sealed class Builder(string key, string label, string? pluginMark = null)
    {
        /// <summary>The submenus by segment, in add order.</summary>
        private readonly List<Builder> _Submenus = [];

        /// <summary>The key.</summary>
        internal string Key { get; } = key;

        /// <summary>The shown text: the segment as given (or the plugin's UI name), or a declaration's label in the
        /// window
        /// language.</summary>
        internal string Label { get; set; } = label;

        /// <summary>The icon a declaration gave, a known icon name, or null for none.</summary>
        internal string? Icon { get; set; }

        /// <summary>The tooltip a declaration gave, in the window language, or null for none.</summary>
        internal string? Tooltip { get; set; }

        /// <summary>The leaves in add order, each with its group.</summary>
        internal List<(int Group, MenuNode Node)> Leaves { get; } = [];

        /// <summary>The submenu of a segment, created on first use.</summary>
        /// <param name="segment">The segment.</param>
        /// <returns>The submenu.</returns>
        internal Builder Child(string segment)
        {
            Builder? child = Find(segment);
            if (child is null)
            {
                child = new Builder(_ChildKey(segment), segment);
                _Submenus.Add(child);
            }

            return child;
        }

        /// <summary>The submenu of a segment, or null when no entry created it.</summary>
        /// <param name="segment">The segment, in any case.</param>
        /// <returns>The submenu, or null.</returns>
        internal Builder? Find(string segment)
        {
            string childKey = _ChildKey(segment);
            return _Submenus.Find(existing => string.Equals(existing.Key, childKey, StringComparison.Ordinal));
        }

        /// <summary>The key of a submenu of this node: this key, then the lower-cased segment.</summary>
        /// <param name="segment">The segment.</param>
        /// <returns>The key.</returns>
        private string _ChildKey(string segment) => Invariant($"{Key}/{segment.ToLowerInvariant()}");

        /// <summary>The finished node: the leaves by group (lower first), then in add order, a separator where the
        /// group changes;
        /// then the submenus.</summary>
        /// <returns>The node.</returns>
        /// <remarks>Perf: a stable sort and one list per branch and build; a build runs when the menu opens (a cold
        /// path).</remarks>
        internal MenuNode ToNode()
        {
            // Invariant: OrderBy is stable, so the entries of one group keep their add order.
            List<MenuNode> children = new((Leaves.Count * 2) + _Submenus.Count);
            int? previous = null;
            foreach ((int group, MenuNode leaf) in Leaves.OrderBy(static leaf => leaf.Group))
            {
                if (previous is { } last && last != group)
                {
                    children.Add(new MenuNode(Invariant($"{Key}//{group}"), string.Empty, MenuItemRole.Separator, null,
                        null, null, false, null, []));
                }

                previous = group;
                children.Add(leaf);
            }

            foreach (Builder submenu in _Submenus)
            {
                children.Add(submenu.ToNode());
            }

            return new(Key, Label, MenuItemRole.Submenu, null, null, null, false, pluginMark, [.. children], Icon: Icon,
                Tooltip: Tooltip);
        }
    }

    #endregion
}

/// <summary>Rail order: Welcome; application pages; plugin pages; other base pages (the rail's fixed lower
/// block).</summary>
/// <remarks>Pure; thread-safe.</remarks>
/// <seealso cref="BasePages"/>
internal static class MenuOrder
{
    /// <summary>The rank of every base page but Welcome: the pages of the rail's fixed lower block, below the scrolling
    /// working pages
    /// (ranks 0 to 2).</summary>
    internal const int BaseRank = 3;

    /// <summary>Rank 0 Welcome, 1 application page, 2 plugin page, <see cref="BaseRank"/> other base page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="ownerIsPlugin">Whether its owner is a plugin.</param>
    /// <returns>The rank.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    internal static int Rank(PageDeclaration page, bool ownerIsPlugin)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (string.Equals(page.Id, BasePages.WelcomeId, StringComparison.Ordinal) && string.Equals(page.Owner, BasePages
            .Owner, StringComparison.Ordinal))
        {
            return 0;
        }

        if (ownerIsPlugin)
        {
            return 2;
        }

        return string.Equals(page.Owner, BasePages.Owner, StringComparison.Ordinal)
            ? BaseRank
            : 1;
    }

    /// <summary>Sorts the visible pages: by rank, then by Order, then by their sequence in <paramref name="pages"/>
    /// (stable).</summary>
    /// <param name="pages">The visible pages in the registry's order.</param>
    /// <param name="isPlugin">Whether an owner is a plugin.</param>
    /// <returns>The pages in rail order.</returns>
    internal static IReadOnlyList<PageDeclaration> Sort(IReadOnlyList<PageDeclaration> pages, Func<string,
        bool> isPlugin)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(isPlugin);
        return [.. pages.Select((page, index) => (page, index, rank: Rank(page, isPlugin(page.Owner))))
            .OrderBy(static entry => entry.rank).ThenBy(static entry => entry.page.Order).ThenBy(static entry => entry
                .index)
            .Select(static entry => entry.page)];
    }
}

/// <summary>One entry of the page rail: a page, and the heading of its rail group when it is the group's first
/// page.</summary>
/// <param name="Page">The page.</param>
/// <param name="Group">The group's text when the rail shows the heading above this page; null otherwise.</param>
/// <param name="GroupKey">The group's English text (its identity) when <paramref name="Group"/> is set; null
/// otherwise.</param>
internal readonly record struct RailEntry(PageDeclaration Page, LocalText? Group, string? GroupKey);

/// <summary>Rail groups (<see cref="PageDeclaration.Group"/>): per owner block (Welcome and the application's pages,
/// then the plugins'
/// pages) the pages without a group first, then each group in the order of its first page, its pages in rail order, its
/// heading once
/// above its first page.</summary>
/// <remarks>Pure; thread-safe. Groups compare by their English text, so two declarations of "Demo" (one per page) are
/// one group.
/// Sync: Styles/shell.css (.ni-rail-group) and PageRail.razor (the heading and the collapsed rail's divider).</remarks>
internal static class RailGroups
{
    /// <summary>Arranges pages that are already in rail order (<see cref="MenuOrder.Sort"/>) into rail
    /// entries.</summary>
    /// <param name="pages">The pages in rail order.</param>
    /// <param name="keyOf">The English text of a group (its identity).</param>
    /// <returns>The entries: ungrouped pages first, then the groups; the first entry of each group carries its
    /// heading.</returns>
    /// <remarks>Cost: two passes and one dictionary of groups; called on each rail refresh (at most ten a
    /// second).</remarks>
    internal static IReadOnlyList<RailEntry> Arrange(IReadOnlyList<PageDeclaration> pages, Func<LocalText,
        string> keyOf)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(keyOf);

        // Pass 1: ungrouped pages keep their order; grouped pages collect per group, the groups in the order of their
        // first page.
        List<RailEntry> entries = new(pages.Count);
        List<(string Key, LocalText Text, List<PageDeclaration> Pages)> groups = [];
        Dictionary<string, int> indexOf = new(StringComparer.Ordinal);
        foreach (PageDeclaration page in pages)
        {
            if (page.Group is not { } group)
            {
                entries.Add(new RailEntry(page, null, null));
                continue;
            }

            string key = keyOf(group);
            if (!indexOf.TryGetValue(key, out int index))
            {
                index = groups.Count;
                indexOf.Add(key, index);
                groups.Add((key, group, []));
            }

            groups[index].Pages.Add(page);
        }

        // Pass 2: each group after the ungrouped pages, the heading on its first page.
        foreach ((string key, LocalText text, List<PageDeclaration> members) in groups)
        {
            for (int i = 0; i < members.Count; i++)
            {
                entries.Add(i == 0
                    ? new RailEntry(members[i], text, key)
                    : new RailEntry(members[i], null, null));
            }
        }

        return entries;
    }

    /// <summary>Arranges the working pages owner block by owner block: Welcome with the application's pages (ranks 0
    /// and 1), then
    /// the plugins' pages (rank 2), each block by <see cref="Arrange"/> (its ungrouped pages first, then its groups),
    /// so a plugin's page
    /// never comes before a group of the application.</summary>
    /// <param name="pages">The working pages in rail order (<see cref="MenuOrder.Sort"/>), ranks below
    /// <see cref="MenuOrder.BaseRank"/>.</param>
    /// <param name="isPlugin">Whether an owner is a plugin.</param>
    /// <param name="keyOf">The English text of a group (its identity).</param>
    /// <returns>The entries of the application block, then those of the plugin block. A group that pages of both blocks
    /// name shows its
    /// heading once per block.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Cost: one split and two <see cref="Arrange"/> passes; called on each rail refresh (at most ten a
    /// second).</remarks>
    internal static IReadOnlyList<RailEntry> ArrangeByBlock(IReadOnlyList<PageDeclaration> pages, Func<string,
        bool> isPlugin,
        Func<LocalText, string> keyOf)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(isPlugin);
        ArgumentNullException.ThrowIfNull(keyOf);

        // The owner blocks of the working pages: the rank of a plugin page is 2, Welcome's 0 and an application page's
        // 1.
        List<PageDeclaration> application = new(pages.Count);
        List<PageDeclaration> plugins = [];
        foreach (PageDeclaration page in pages)
        {
            if (MenuOrder.Rank(page, isPlugin(page.Owner)) < _PluginRank)
            {
                application.Add(page);
            }
            else
            {
                plugins.Add(page);
            }
        }

        return [.. Arrange(application, keyOf), .. Arrange(plugins, keyOf)];
    }

    /// <summary>The rank of a plugin page in <see cref="MenuOrder.Rank"/>: the first rank of the plugin
    /// block.</summary>
    private const int _PluginRank = 2;
}
