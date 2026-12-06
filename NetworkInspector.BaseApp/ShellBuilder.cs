// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp;

/// <summary>Whether an app menu entry can run now, and why not: the answer of
/// <see cref="AppMenuEntry.State"/>.</summary>
/// <param name="Enabled">Whether the entry runs its command; a disabled entry runs nothing on click or Enter.</param>
/// <param name="Reason">Why a disabled entry is off, shown as its tooltip (for example <c>Already 0</c>); required when
/// <paramref name="Enabled"/> is false, ignored otherwise.</param>
/// <remarks>A disabled entry without a reason is a bug of its owner: the menu leaves the entry out with one Error,
/// because a person
/// could not learn why it does nothing; <see langword="default"/>(<see cref="MenuEntryState"/>) is such a
/// state.</remarks>
public readonly record struct MenuEntryState(bool Enabled = true, string? Reason = null)
{
    /// <summary>An enabled state.</summary>
    /// <remarks>Invariant: <c>new MenuEntryState()</c> and <c>new()</c> mean enabled, as the parameter defaults say;
    /// without this
    /// constructor C# would zero the struct and make them disabled without a reason.</remarks>
    public MenuEntryState()
        : this(true, null)
    {
    }
}

/// <summary>One app-menu entry an application or a plugin adds. For an application the first path segment is its own
/// branch
/// (not Application, Help, or Exit); for a plugin the path lies inside the plugin's branch, which the base labels with
/// the
/// plugin's UI name.</summary>
/// <param name="Path">Segments joined by <c>/</c>, each 1 to 64 characters; up to 8 submenus, then the entry's key. An
/// application:
/// its branch first, 2 to 10 segments (<c>Sample/New counter</c>). A plugin: 1 to 9 segments inside its branch
/// (<c>Say hello</c>). A
/// deeper path is refused with
/// <c>The app menu path '{path}' is {n} submenu levels deep; at most 8 are allowed below its branch.</c>
/// </param>
/// <param name="Label">The shown text of the entry.</param>
/// <param name="CommandName">The command the entry runs with origin Ui, or null for none.</param>
/// <param name="ParametersJson">Its parameters as JSON, or null for <c>{}</c>.</param>
/// <param name="Owner">The owner text (the application's owner; a plugin's entries are owned by the plugin).</param>
/// <param name="Target">The target instance <c>kind:instance</c>, or null.</param>
/// <remarks>The optional parts (<see cref="Icon"/>, <see cref="Tooltip"/>, <see cref="Checked"/>, <see cref="State"/>,
/// <see cref="Group"/>) are read each time the menu opens, so a check mark or an enabled state follows the application
/// without any
/// refresh call. Every entry is a leaf: a path segment that other entries continue is a submenu, which carries the
/// parts of its
/// declaration (<see cref="AppMenuSubmenu"/>), or none without one.
/// Sync: NetworkInspector.BaseApp/README.md § App menu (the parts and the snippet).</remarks>
/// <example>
/// <code>
/// builder.Shell.AddMenuEntry(new AppMenuEntry("Sample/New counter", LocalText.Of&lt;SampleTexts&gt;(t =>
/// t.NewCounter), "ui.popup.open",
///     "{\"type\":\"sample.newCounter\"}", builder.Identity.DisplayName));
/// builder.Shell.AddMenuEntry(new AppMenuEntry("Sample/Count on start", LocalText.Of&lt;SampleTexts&gt;(t =>
/// t.CountOnStart),
///     "sample.countOnStart.toggle", null, SampleOwner.Name)
/// {
///     Icon = Icons.Add,
///     Tooltip = LocalText.Of&lt;SampleTexts&gt;(t => t.CountOnStartTip),
///     Checked = () => settings.View(SettingScopeId.Application).GetBoolSetting("sample.countOnStart") == true,
///     Group = 1,
/// });
/// </code>
/// </example>
/// <seealso cref="ShellBuilder.AddMenuEntry"/>
/// <seealso cref="MenuEntryState"/>
/// <seealso cref="AppMenuSubmenu"/>
public sealed record AppMenuEntry(string Path, LocalText Label, string? CommandName, string? ParametersJson,
    string Owner, string? Target = null)
{
    /// <summary>The icon shown before the label, a name of <see cref="Icons"/> or an application icon
    /// (<see cref="ShellBuilder.AddIcon"/>), or null for none; an unknown name shows the neutral icon with one Warning
    /// per name and
    /// run.</summary>
    public string? Icon { get; init; }

    /// <summary>The tooltip of the enabled entry (on hover and on keyboard focus), or null for none; a disabled entry
    /// shows its
    /// reason instead.</summary>
    public LocalText? Tooltip { get; init; }

    /// <summary>Makes the entry an on/off entry (<c>menuitemcheckbox</c>) and answers whether it is on now, or null for
    /// a plain
    /// entry. Read on the window's dispatcher each time the menu opens, in several windows at once: thread-safe and
    /// cheap.</summary>
    /// <remarks>An exception leaves the entry out for the run with one Error that names its path.</remarks>
    public Func<bool>? Checked { get; init; }

    /// <summary>Answers whether the entry runs now and, when not, why; null for always enabled. Read like
    /// <see cref="Checked"/>, with
    /// the same thread-safety and failure rule.</summary>
    public Func<MenuEntryState>? State { get; init; }

    /// <summary>The group of the entry within its branch: the entries of one branch show by group (lower first), then
    /// in add order,
    /// with a separator where the group changes. 0 by default.</summary>
    public int Group { get; init; }

    /// <summary>The action the entry stands for, or null for none. With an action the entry takes its label, icon,
    /// tooltip, command,
    /// parameters, target, and state from the action for <see cref="Subject"/> each time the menu opens (the entry's
    /// own
    /// <see cref="Label"/>, <see cref="CommandName"/>, <see cref="Icon"/>, <see cref="Tooltip"/>, and
    /// <see cref="State"/> are not used),
    /// so a menu entry and a tool that name one action never drift apart. The start refuses an entry that names an
    /// action that does not
    /// exist, or one with a subject of another kind, with a sentence naming the entry.</summary>
    /// <example><code>new AppMenuEntry("Sample/Reset counter 1", label, null, null, owner)
    /// { Action = "sample.counter.reset", Subject = new("counter", "1") }</code></example>
    public string? Action { get; init; }

    /// <summary>The subject the action runs for (<c>counter:1</c>), or null for an action without a subject
    /// kind.</summary>
    public Subject? Subject { get; init; }
}

/// <summary>A submenu's display parts; the submenu itself exists while an entry lies under it. The application declares
/// one with
/// <see cref="ShellBuilder.AddMenuSubmenu"/>, a plugin with <see cref="WebPluginBuilder.AddMenuSubmenu"/>.</summary>
/// <param name="Path">The submenu's path: for an application its branch, then up to 8 submenus, the submenu's own
/// segment the last
/// (<c>Sample/Counters</c>; the branch alone, <c>Sample</c>, gives the branch its parts); for a plugin 1 to 8 submenus
/// inside its
/// branch (<c>Tools</c>). Each segment 1 to 64 characters; segments compare ignoring case, as the menu's node keys
/// do.</param>
/// <param name="Label">The shown text in place of the path segment, in the window language.</param>
/// <remarks>The parts are read each time the menu opens, like an entry's. A declaration without an entry under its path
/// shows
/// nothing: the menu leaves a submenu without entries out.
/// Sync: NetworkInspector.BaseApp/README.md § App menu (the snippet).
/// </remarks>
/// <example>
/// <code>
/// builder.Shell.AddMenuSubmenu(new AppMenuSubmenu("Sample/Counters", LocalText.Of&lt;SampleTexts&gt;(t => t.Counters))
/// {
///     Icon = "sample.flask",
///     Tooltip = LocalText.Of&lt;SampleTexts&gt;(t => t.CountersTip),
/// });
/// </code>
/// </example>
/// <seealso cref="AppMenuEntry"/>
public sealed record AppMenuSubmenu(string Path, LocalText Label)
{
    /// <summary>The icon shown before the label, a name of <see cref="Icons"/> or an application icon
    /// (<see cref="ShellBuilder.AddIcon"/>) of 1 to 64 characters, or null for none; an unknown name shows the neutral
    /// icon with one
    /// Warning per name and run.</summary>
    public string? Icon { get; init; }

    /// <summary>The tooltip of the submenu (on hover and on keyboard focus), or null for none.</summary>
    public LocalText? Tooltip { get; init; }
}

/// <summary>What the application adds to or changes in the shell before <see cref="BaseApplicationBuilder.Build"/>: the
/// look
/// (<see cref="Style"/>), its own icons, app menu entries, submenu parts, and guides, status items (and which base
/// items to hide), and
/// its parts of the Welcome and About pages. Page tools live in each page's own top row
/// (<see cref="PageTopRow"/>).</summary>
/// <remarks>Not thread-safe: use from <c>Main</c> before <c>Build</c>; every call after <c>Build</c> throws
/// <see cref="InvalidOperationException"/>. A component that throws while rendering, or a status item whose read
/// throws, is left out
/// with one Error message (the item's id names it); the rest of the shell keeps working.</remarks>
public sealed class ShellBuilder
{
    /// <summary>The longest guide key.</summary>
    private const int _MaxId = 64;

    /// <summary>The staged status items: the application's, then the base items <c>Build</c> adds.</summary>
    private readonly List<StatusItem> _Status = [];

    /// <summary>The base status items the application hides.</summary>
    private readonly HashSet<string> _HiddenStatus = new(StringComparer.Ordinal);

    /// <summary>The staged app menu entries.</summary>
    private readonly List<MenuContribution> _Menu = [];

    /// <summary>The staged app menu submenu declarations.</summary>
    private readonly List<SubmenuContribution> _Submenus = [];

    /// <summary>The staged guides.</summary>
    private readonly List<GuideContribution> _Guides = [];

    /// <summary>The staged welcome content.</summary>
    private readonly List<ItemContribution> _Welcome = [];

    /// <summary>The application's own icons, checked and re-serialized, by name.</summary>
    private readonly Dictionary<string, IconDrawing> _Icons = new(StringComparer.Ordinal);

    /// <summary>The application's display name (the owner name in messages).</summary>
    private readonly string _OwnerName;

    /// <summary>Creates the builder of one application.</summary>
    /// <param name="web">The web registrations.</param>
    /// <param name="ownerName">The application's display name.</param>
    internal ShellBuilder(WebRegistrations web, string ownerName)
    {
        ArgumentNullException.ThrowIfNull(web);
        ArgumentNullException.ThrowIfNull(ownerName);
        Web = web;
        _OwnerName = ownerName;
    }

    /// <summary>The look: token overrides, extra sheets, or a replaced base sheet.</summary>
    public StyleBuilder Style { get; } = new();

    /// <summary>The web registrations.</summary>
    internal WebRegistrations Web { get; }

    /// <summary>Adds an entry to the app menu under the application's own branch, the first segment of its path; the
    /// application's
    /// branches come first in the menu, in add order, before the plugins' branches and the base's Profiles and
    /// Help.</summary>
    /// <param name="entry">The entry.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is null.</exception>
    /// <exception cref="ArgumentException">The first segment is reserved (Profiles or Help, in any case), the path
    /// breaks the
    /// segment rule, or it names the same menu node as an entry added before (the same path in any case, or an entry
    /// that another
    /// path would make a submenu; the sentence names both paths).</exception>
    /// <exception cref="InvalidOperationException">Called after <c>Build</c>.</exception>
    public void AddMenuEntry(AppMenuEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _ThrowIfFrozen();
        if (AppMenuTree.CheckApplicationPath(entry.Path) is { } problem)
        {
            throw new ArgumentException(problem, nameof(entry));
        }

        MenuContribution added = new(entry, _OwnerName, FromPlugin: false);
        if (AppMenuTree.CheckKeys(_Menu, added) is { } collision)
        {
            throw new ArgumentException(collision, nameof(entry));
        }

        _Menu.Add(added);
    }

    /// <summary>Declares the parts of a submenu of the application's own branches: its label, icon, and tooltip. The
    /// submenu shows
    /// while an entry lies under it (added at build or while running); without one the declaration shows
    /// nothing.</summary>
    /// <param name="submenu">The declaration.</param>
    /// <exception cref="ArgumentNullException"><paramref name="submenu"/> or its label is null.</exception>
    /// <exception cref="ArgumentException">The path breaks the rule of an entry's path one level below it (the branch
    /// first and not
    /// reserved, segments of 1 to 64 characters, at most 8 submenu levels with the submenu's own), the icon name is
    /// empty or longer than
    /// 64 characters, or the path is declared already in any case
    /// (<c>The app menu submenu '{path}' is declared twice.</c>).</exception>
    /// <exception cref="InvalidOperationException">Called after <c>Build</c>.</exception>
    /// <example>
    /// <code>
    /// builder.Shell.AddMenuSubmenu(new AppMenuSubmenu("Sample/Counters", LocalText.Of&lt;SampleTexts&gt;(t =>
    /// t.Counters))
    ///     { Icon = "sample.flask", Tooltip = LocalText.Of&lt;SampleTexts&gt;(t => t.CountersTip) });
    /// </code>
    /// </example>
    public void AddMenuSubmenu(AppMenuSubmenu submenu)
    {
        ArgumentNullException.ThrowIfNull(submenu);
        ArgumentNullException.ThrowIfNull(submenu.Label, nameof(submenu));
        _ThrowIfFrozen();
        if ((AppMenuTree.CheckApplicationSubmenuPath(submenu.Path) ?? AppMenuTree.CheckSubmenuIcon(
            submenu)) is { } problem)
        {
            throw new ArgumentException(problem, nameof(submenu));
        }

        // One declaration per submenu: a second one would leave which parts show to the order of the adds.
        if (_Submenus.Exists(staged => string.Equals(staged.Submenu.Path, submenu.Path, StringComparison
            .OrdinalIgnoreCase)))
        {
            throw new ArgumentException(Invariant($"The app menu submenu '{WebMessages.Clip(submenu.Path)}' is declared twice."), nameof(submenu));
        }

        _Submenus.Add(new SubmenuContribution(submenu, _OwnerName, FromPlugin: false, WebMessages.ApplicationOwner));
    }

    /// <summary>Adds an icon of the application: every place that takes an icon name (rail pages, app menu entries and
    /// submenus, tools,
    /// status items, context menus) can then name it, and it draws inline in the text colour of its place like a
    /// bundled icon. The
    /// SVG passes an allow list of drawing elements and attributes and is re-serialized from what passed, so nothing
    /// else reaches a
    /// page.</summary>
    /// <param name="name">Lower-case letters, digits, and dashes in parts joined by dots, 1 to 64 characters; by
    /// convention the
    /// application's prefix first (<c>sample.flask</c>). Not a name of the bundled set (<see cref="Icons.Names"/>:
    /// every Lucide name,
    /// such as <c>flask-conical</c>), and not added before.</param>
    /// <param name="svg">One <c>svg</c> element of drawing elements (<c>g</c>, <c>path</c>, <c>circle</c>,
    /// <c>ellipse</c>,
    /// <c>line</c>, <c>polyline</c>, <c>polygon</c>, <c>rect</c>, <c>title</c>) whose <c>fill</c> and <c>stroke</c> are
    /// <c>none</c> or <c>currentColor</c>; without a <c>viewBox</c> it draws in <c>0 0 24 24</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="svg"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The name breaks its rule (<c>The icon name '{name}' must be lower-case letters, digits, dashes, and dots, at
    /// most 64 characters.</c>), is taken (<c>The icon {name} is taken: a base icon.</c> or <c>… added
    /// before.</c>), or the SVG is not one plain SVG image (<c>The icon {name} {reason}.</c>: it is not one SVG image,
    /// holds a script
    /// element, an event attribute, an external reference, an embedded document, another element or attribute, or a
    /// colour other than
    /// none or currentColor).</exception>
    /// <exception cref="InvalidOperationException">Called after <c>Build</c>.</exception>
    /// <remarks>The check runs here, once per icon, so a refused icon stops the start with a sentence naming it.
    /// Plugins add no icons;
    /// they name the application's or the bundled ones.
    /// Sync: NetworkInspector.BaseApp/README.md § Application icons.
    /// </remarks>
    /// <example>
    /// <code>
    /// builder.Shell.AddIcon("sample.flask", "&lt;svg viewBox=\"0 0 24 24\"&gt;&lt;path d=\"M9
    /// 3h6\"/&gt;…&lt;/svg&gt;");
    /// builder.Pages.Add&lt;CounterPage&gt;(new PageDeclaration("counter", title, "sample.flask", …));
    /// </code>
    /// </example>
    /// <seealso cref="IconCatalog"/>
    public void AddIcon(string name, string svg)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(svg);
        _ThrowIfFrozen();
        if (IconCatalog.NameProblem(name) is { } invalid)
        {
            throw new ArgumentException(invalid, nameof(name));
        }

        // An application icon never replaces a bundled one or an earlier one of its own: one name, one drawing for the
        // whole run.
        bool bundled = Icons.TryGetDrawing(name, out _);
        if (bundled || _Icons.ContainsKey(name))
        {
            string taken = bundled
                ? "a base icon"
                : "added before";
            throw new ArgumentException(Invariant($"The icon {name} is taken: {taken}."), nameof(name));
        }

        if (!ApplicationIconCheck.TryClean(name, svg, out IconDrawing? drawing, out string? problem))
        {
            throw new ArgumentException(problem, nameof(svg));
        }

        _Icons.Add(name, drawing);
    }

    /// <summary>Adds a guide to Help, in add order: the guides are Help's content, and Help shows only when the
    /// application declares at
    /// least one.</summary>
    /// <param name="key">1 to 64 characters without control characters, unique among guides.</param>
    /// <param name="label">The shown text.</param>
    /// <param name="commandName">The command the entry runs with origin Ui, for example <c>ui.navigate</c>.</param>
    /// <param name="parametersJson">Its parameters as JSON, or null for <c>{}</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is null.</exception>
    /// <exception cref="ArgumentException">The key breaks the rule or is taken, or <paramref name="commandName"/> is
    /// empty.</exception>
    /// <exception cref="InvalidOperationException">Called after <c>Build</c>.</exception>
    /// <example>
    /// <code>
    /// builder.Shell.AddGuide("tour", LocalText.Of&lt;SampleTexts&gt;(t => t.GalleryTour), "ui.navigate",
    /// "{\"page\":\"gallery\"}");
    /// </code>
    /// </example>
    public void AddGuide(string key, LocalText label, string commandName, string? parametersJson = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(commandName);
        _ThrowIfFrozen();
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Length > _MaxId || key.Any(char.IsControl))
        {
            throw new ArgumentException(Invariant($"A guide key has 1 to {_MaxId} characters without control characters."), nameof(key));
        }

        if (_Guides.Exists(guide => string.Equals(guide.Key, key, StringComparison.Ordinal)))
        {
            throw new ArgumentException(Invariant($"The guide key {key} is taken."), nameof(key));
        }

        _Guides.Add(new GuideContribution(key, label, commandName, parametersJson, WebMessages.ApplicationOwner));
    }

    /// <summary>Declares a status bar item: information only, never a control. Each window reads it through
    /// <paramref name="read"/>
    /// and shows its text, icon, state dot, and tooltip; <see cref="StatusItem.Refresh"/> of the returned handle asks
    /// every window to
    /// read it again.</summary>
    /// <param name="id">1 to 64 characters of <c>[a-z0-9._-]</c>, unique in the status bar (the base's ids start with
    /// <c>base.</c>).</param>
    /// <param name="priority">0 to 1000; a higher priority shows further left and stays visible longer when the bar
    /// lacks room. The
    /// base items take 500 to 900; an application's own items normally take 400.</param>
    /// <param name="read">Reads what the item shows now, or null to hide it. Runs on each window's dispatcher, in
    /// several windows at
    /// once: thread-safe and cheap. An exception leaves the item out for the run with one Error that names it.</param>
    /// <returns>The item's handle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="read"/> is null.</exception>
    /// <exception cref="ArgumentException">The id breaks its rule or is taken (the sentence names both
    /// owners).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="priority"/> is outside 0 to 1000.</exception>
    /// <exception cref="InvalidOperationException">Called after <c>Build</c>.</exception>
    /// <example>
    /// <code>
    /// StatusItem counter = builder.Shell.AddStatusItem("sample.counter", 400,
    ///     () =&gt; new StatusValue(Invariant($"Counter {service.Value}"), Tooltip: "The sample counter's value"));
    /// service.Changed += (_, _) =&gt; counter.Refresh();
    /// </code>
    /// </example>
    public StatusItem AddStatusItem(string id, int priority, Func<StatusValue?> read)
    {
        _ThrowIfFrozen();
        return _AddStatus(new StatusItem(id, priority, read, WebMessages.ApplicationOwner, _OwnerName, Web.Shell
            .SignalStatus));
    }

    /// <summary>Hides a base status item (an id of <see cref="BaseStatusItems"/>); the base then never declares it.
    /// Hiding twice is
    /// allowed.</summary>
    /// <param name="id">One of <see cref="BaseStatusItems.Activity"/>, <see cref="BaseStatusItems.Jobs"/>,
    /// <see cref="BaseStatusItems.Agents"/>, <see cref="BaseStatusItems.Profile"/>,
    /// <see cref="BaseStatusItems.Language"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> names no base item.</exception>
    /// <exception cref="InvalidOperationException">Called after <c>Build</c>.</exception>
    public void HideStatusItem(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        _ThrowIfFrozen();
        if (!BaseStatusItems.IsBase(id))
        {
            string bases = string.Join(", ", BaseStatusItems.All);
            throw new ArgumentException(Invariant($"Only a base status item can be hidden ({bases}): '{WebMessages.Clip(id)}' is none of them."),
                nameof(id));
        }

        _ = _HiddenStatus.Add(id);
    }

    /// <summary>Declares a base status item unless the application hid it; called by
    /// <see cref="BaseStatusItems.Declare"/> in
    /// <c>Build</c>.</summary>
    /// <param name="id">The base id.</param>
    /// <param name="priority">Its priority.</param>
    /// <param name="read">Its read function.</param>
    /// <exception cref="ArgumentException">The application declared an item of the same id (the sentence names both
    /// owners).</exception>
    internal void AddBaseStatusItem(string id, int priority, Func<StatusValue?> read)
    {
        if (!_HiddenStatus.Contains(id))
        {
            _ = _AddStatus(new StatusItem(id, priority, read, WebMessages.Owner, WebMessages.Owner, Web.Shell
                .SignalStatus));
        }
    }

    /// <summary>Stages a checked item after refusing a taken id.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentException">The id is taken.</exception>
    private StatusItem _AddStatus(StatusItem item)
    {
        ShellContributions.CheckStatusIds(_Status, [item]);
        _Status.Add(item);
        return item;
    }

    /// <summary>Sets the application's part of the Welcome page (one card).</summary>
    /// <typeparam name="TComponent">The component.</typeparam>
    /// <exception cref="InvalidOperationException">Called after <c>Build</c> or a second time.</exception>
    public void SetWelcomeContent<TComponent>()
        where TComponent : IComponent
    {
        _ThrowIfFrozen();
        if (_Welcome.Count > 0)
        {
            throw new InvalidOperationException("The application's welcome content is set already.");
        }

        _Welcome.Add(new ItemContribution("application.welcome", 0, typeof(TComponent), WebMessages.ApplicationOwner, _OwnerName));
    }

    /// <summary>Sets the application's part of the About page (rows under the base rows).</summary>
    /// <typeparam name="TComponent">The component.</typeparam>
    /// <exception cref="InvalidOperationException">Called after <c>Build</c>.</exception>
    public void SetAboutContent<TComponent>()
        where TComponent : IComponent
    {
        _ThrowIfFrozen();
        Web.Shell.SetAbout(typeof(TComponent));
    }

    /// <summary>Publishes the staged contributions and the application's icon catalog; called once by
    /// <c>Build</c>.</summary>
    internal void Commit()
    {
        Web.Shell.Add(_Status, _Menu, _Welcome, raise: false, _Submenus);
        Web.Shell.AddGuides(_Guides);
        Web.Icons = new IconCatalog(_Icons);
    }

    /// <summary>Throws after <c>Build</c>.</summary>
    /// <exception cref="InvalidOperationException">The builder is frozen.</exception>
    private void _ThrowIfFrozen()
    {
        if (Web.IsFrozen)
        {
            throw new InvalidOperationException("The application builder is frozen: Build() ran.");
        }
    }
}
