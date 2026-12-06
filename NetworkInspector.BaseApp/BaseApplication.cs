// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp;

/// <summary>Entry point of every application built on the base: reads the command line and creates the builder the
/// application fills.</summary>
/// <remarks>Stateless and thread-safe. Architecture: docs/architecture.md § BaseApp.</remarks>
/// <example><code>
/// BaseApplicationBuilder builder = BaseApplication.CreateBuilder(args, SampleApplication.CreateIdentity());
/// SampleApplication.Configure(builder);
/// return await builder.Build().RunAsync();
/// </code></example>
/// <seealso cref="BaseApplicationBuilder"/>
public static class BaseApplication
{
    /// <summary>Parses <paramref name="args"/> and creates the builder for one run of the application.</summary>
    /// <param name="args">The process arguments, unchanged from <c>Main</c>.</param>
    /// <param name="identity">The application's identity; validated by
    /// <see cref="BaseApp.RunAsync(CancellationToken)"/>.</param>
    /// <returns>A builder; a usage problem in <paramref name="args"/> is kept and reported by <c>RunAsync</c> with exit
    /// code 2.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static BaseApplicationBuilder CreateBuilder(string[] args, ApplicationIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(identity);

        // A usage problem is kept, not thrown: RunAsync reports it after the application filled the builder, so
        // Program.Main stays one
        // straight line without a try block.
        CommandLine commandLine = CommandLineParser.Parse(args);
        return new BaseApplicationBuilder(identity, commandLine);
    }
}

/// <summary>An opaque handle that lets a <see cref="WebPluginBuilder"/> reach the web registrations; only the base
/// creates it.</summary>
/// <remarks>Immutable; thread-safe.</remarks>
public sealed class WebBuilderAccess
{
    /// <summary>Wraps the registrations of one application run.</summary>
    /// <param name="registrations">The registrations.</param>
    internal WebBuilderAccess(WebRegistrations registrations) => Registrations = registrations;

    /// <summary>The registrations this handle reaches.</summary>
    internal WebRegistrations Registrations { get; }
}

/// <summary>The pages of an application: each a declaration plus the component that renders it.</summary>
/// <remarks>Not thread-safe: filled on the thread that runs <c>Main</c>, before
/// <see cref="BaseApplicationBuilder.Build"/>.</remarks>
public sealed class PageBuilder
{
    /// <summary>The core's page registry.</summary>
    private readonly PageRegistry _Pages;

    /// <summary>The web registrations.</summary>
    private readonly WebRegistrations _Web;

    /// <summary>Creates the page builder of one application builder.</summary>
    /// <param name="pages">The core's page registry.</param>
    /// <param name="web">The web registrations.</param>
    internal PageBuilder(PageRegistry pages, WebRegistrations web)
    {
        _Pages = pages;
        _Web = web;
    }

    /// <summary>The start page: shown first and after the open page was removed.</summary>
    /// <exception cref="InvalidOperationException">Set after <see cref="BaseApplicationBuilder.Build"/>.</exception>
    public string StartPage
    {
        get => _Pages.StartPage;
        set
        {
            _ThrowIfFrozen();
            _Pages.StartPage = value;
        }
    }

    /// <summary>Adds a page and the component that renders it.</summary>
    /// <typeparam name="TComponent">The page component.</typeparam>
    /// <param name="page">The declaration.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The declaration is refused (an application bug at build time), or
    /// the builder is frozen.</exception>
    public void Add<TComponent>(PageDeclaration page)
        where TComponent : IComponent
    {
        ArgumentNullException.ThrowIfNull(page);
        _ThrowIfFrozen();
        if (!_Pages.TryAdd(page, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        _Web.Pages.Add(page.Id, typeof(TComponent));
    }

    /// <summary>Registers the view of a page that is declared elsewhere: a base page of the core, or a page the
    /// application adds
    /// later at run time through <see cref="PageRegistry.TryAdd"/>.</summary>
    /// <typeparam name="TComponent">The page component.</typeparam>
    /// <param name="pageId">The page id; it follows the page id rule (lower-case words of letters and digits joined by
    /// <c>-</c> or
    /// <c>.</c>, at most 64 characters).</param>
    /// <exception cref="ArgumentException">The id breaks the rule.</exception>
    /// <exception cref="InvalidOperationException">The builder is frozen.</exception>
    public void AddView<TComponent>(string pageId)
        where TComponent : IComponent
    {
        _ThrowIfFrozen();
        if (!PageRegistry.IsValidPageId(pageId))
        {
            throw new ArgumentException(Invariant($"The page id '{WebMessages.Clip(pageId ?? string.Empty)}' is not lower-case words of letters and digits joined by - or . (at most 64 characters)."),
                nameof(pageId));
        }

        _Web.Pages.Add(pageId, typeof(TComponent));
    }

    /// <summary>Hides a base page; About (which holds the licenses) must stay reachable, so <c>about</c> and its alias
    /// <c>licenses</c> are
    /// refused.</summary>
    /// <param name="baseId">The base page id.</param>
    /// <exception cref="ArgumentException">The page cannot be hidden or is no base page.</exception>
    /// <exception cref="InvalidOperationException">The builder is frozen.</exception>
    public void Hide(string baseId)
    {
        _ThrowIfFrozen();
        _Pages.Hide(baseId);
    }

    /// <summary>Throws when the builder is frozen.</summary>
    private void _ThrowIfFrozen()
    {
        if (_Web.IsFrozen)
        {
            throw new InvalidOperationException("The application builder is frozen: Build() ran.");
        }
    }
}

/// <summary>The base of every application's plugin builder: core contributions plus pages and logging of the web
/// package.</summary>
/// <remarks>One instance per plugin and kind. Contributions are staged and become visible only in <see cref="Commit"/>;
/// <see cref="Discard"/> drops them. Not thread-safe: the loader calls it on one thread.</remarks>
/// <seealso cref="BasePluginBuilder"/>
public abstract class WebPluginBuilder : BasePluginBuilder
{
    /// <summary>Page components staged by <see cref="AddPage{TComponent}"/> until <see cref="Commit"/>.</summary>
    private readonly List<KeyValuePair<string, Type>> _StagedPages = [];

    /// <summary>Status items staged until <see cref="Commit"/>.</summary>
    private readonly List<StatusItem> _StagedStatus = [];

    /// <summary>App menu entries staged until <see cref="Commit"/>.</summary>
    private readonly List<MenuContribution> _StagedMenu = [];

    /// <summary>App menu submenu declarations staged until <see cref="Commit"/>.</summary>
    private readonly List<SubmenuContribution> _StagedSubmenus = [];

    /// <summary>Welcome contents staged until <see cref="Commit"/>.</summary>
    private readonly List<ItemContribution> _StagedWelcome = [];

    /// <summary>Popup views staged until <see cref="Commit"/>.</summary>
    private readonly List<KeyValuePair<string, PopupViewEntry>> _StagedPopups = [];

    /// <summary>Widget views staged until <see cref="Commit"/>.</summary>
    private readonly List<WidgetRegistration> _StagedWidgets = [];

    /// <summary>The web registrations of this run.</summary>
    private readonly WebRegistrations _Web;

    /// <summary>Creates the builder for one plugin and kind.</summary>
    /// <param name="plugin">The plugin this builder configures.</param>
    /// <param name="core">The core handle the loader passes.</param>
    /// <param name="web">The web handle the loader passes.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    protected WebPluginBuilder(PluginIdentity plugin, CoreBuilderAccess core, WebBuilderAccess web)
        : base(plugin, core)
    {
        ArgumentNullException.ThrowIfNull(web);
        _Web = web.Registrations;
    }

    /// <summary>Creates loggers whose lines go to the application's log file at the level of
    /// <c>log.level</c>.</summary>
    public ILoggerFactory Logging => _Web.Loggers;

    /// <summary>Stages a page and the component that renders it; both appear on <see cref="Commit"/>.</summary>
    /// <typeparam name="TComponent">The page component.</typeparam>
    /// <param name="page">The declaration; its owner becomes the plugin's unique name at commit.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    public void AddPage<TComponent>(PageDeclaration page)
        where TComponent : IComponent
    {
        ArgumentNullException.ThrowIfNull(page);
        AddPage(page);
        _StagedPages.Add(new KeyValuePair<string, Type>(page.Id, typeof(TComponent)));
    }

    /// <summary>Stages an app menu entry in the plugin's own branch, which the base labels with the plugin's UI name
    /// and badges; its
    /// owner is the plugin.</summary>
    /// <param name="entry">The entry; its path lies inside the plugin's branch (up to 8 submenus, then the entry: 1 to
    /// 9 segments of
    /// 1 to 64 characters).</param>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is null.</exception>
    /// <exception cref="ArgumentException">The path breaks the segment rule, or it names the same menu node as an entry
    /// the plugin
    /// staged before (the same path in any case, or an entry that another path would make a submenu; the sentence names
    /// both
    /// paths). The plugin fails to load.</exception>
    /// <remarks>A path deeper than 8 submenu levels does not fail the plugin: the entry is left out and one Error
    /// (<c>Plugin {UiName}: The app menu path '{path}' is {n} submenu levels deep; at most 8 are allowed below its
    /// branch.</c>)
    /// goes to
    /// Messages with the plugin as its source, so the plugin keeps its other entries.</remarks>
    /// <example>
    /// <code>
    /// builder.AddMenuEntry(new AppMenuEntry("Say hello", LocalText.Fixed("Say hello"), "sampleplugin.hello", null,
    /// builder.Plugin.Name));
    /// </code>
    /// </example>
    public void AddMenuEntry(AppMenuEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (AppMenuTree.CheckPluginPath(entry.Path) is { } problem)
        {
            // A too-deep entry costs the plugin that entry only: the depth is a display rule of the drawer, not a fault
            // of the
            // plugin's other contributions. Messages is the plugin's own sink, so the Error names the plugin as its
            // source and the
            // plugin stays loaded. Every other path problem is a bug of the plugin and fails its load as before.
            if (AppMenuTree.IsDepthProblem(problem))
            {
                Messages.Emit(MessageType.Error, string.Empty, Invariant($"Plugin {Plugin.UiName}: {problem}"));
                return;
            }

            throw new ArgumentException(problem, nameof(entry));
        }

        // Invariant: a plugin's node keys lie under its own branch, keyed by its unique name, so only its own entries
        // can collide.
        MenuContribution staged = new(entry with { Owner = Plugin.Name }, Plugin.UiName, FromPlugin: true);
        if (AppMenuTree.CheckKeys(_StagedMenu, staged) is { } collision)
        {
            throw new ArgumentException(collision, nameof(entry));
        }

        _StagedMenu.Add(staged);
        RecordContribution("menuentry", entry.Path, _MenuEntryDescription(entry));
    }

    /// <summary>Stages the parts of a submenu in the plugin's own branch: its label, icon, and tooltip, shown while an
    /// entry of the
    /// plugin lies under it.</summary>
    /// <param name="submenu">The declaration; its path lies inside the plugin's branch (1 to 8 submenus of 1 to 64
    /// characters, the
    /// submenu's own segment the last).</param>
    /// <exception cref="ArgumentNullException"><paramref name="submenu"/> or its label is null.</exception>
    /// <exception cref="ArgumentException">The path breaks the rule of an entry's path one level below it, the icon
    /// name is empty or
    /// longer than 64 characters, or the plugin staged the path already in any case (<c>The app menu submenu '{path}'
    /// is declared
    /// twice.</c>). The plugin fails to load.</exception>
    /// <example>
    /// <code>
    /// builder.AddMenuSubmenu(new AppMenuSubmenu("Tools", LocalText.Fixed("Tools")) { Icon = Icons.Plugins });
    /// </code>
    /// </example>
    public void AddMenuSubmenu(AppMenuSubmenu submenu)
    {
        ArgumentNullException.ThrowIfNull(submenu);
        ArgumentNullException.ThrowIfNull(submenu.Label, nameof(submenu));
        if ((AppMenuTree.CheckPluginSubmenuPath(submenu.Path) ?? AppMenuTree.CheckSubmenuIcon(submenu)) is { } problem)
        {
            throw new ArgumentException(problem, nameof(submenu));
        }

        // Invariant: the plugin's submenus lie under its own branch, so only its own declarations can name the same
        // submenu.
        if (_StagedSubmenus.Exists(staged => string.Equals(staged.Submenu.Path, submenu.Path, StringComparison
            .OrdinalIgnoreCase)))
        {
            throw new ArgumentException(Invariant($"The app menu submenu '{WebMessages.Clip(submenu.Path)}' is declared twice."), nameof(submenu));
        }

        _StagedSubmenus.Add(new SubmenuContribution(submenu, Plugin.UiName, FromPlugin: true, Plugin.Name));
        RecordContribution("menusubmenu", submenu.Path, Invariant($"{EnglishText(submenu.Label, submenu.Path)}: a submenu of the app menu"));
    }

    /// <summary>The description of a plugin's app menu entry: its English label (the path when the label has none) and
    /// what it runs.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns><c>{label}: runs the command {name}</c>, <c>Runs the action {id}</c> (an action brings its own label),
    /// or
    /// <c>{label}: an entry of the app menu</c> for an entry that runs neither.</returns>
    /// <remarks>The label alone is often the path itself (<c>Say hello</c>), so the description adds what the entry
    /// runs.</remarks>
    private string _MenuEntryDescription(AppMenuEntry entry)
    {
        if (entry.Action is { } action)
        {
            return Invariant($"Runs the action {action}");
        }

        string label = EnglishText(entry.Label, entry.Path);
        return entry.CommandName is { } command
            ? Invariant($"{label}: runs the command {command}")
            : Invariant($"{label}: an entry of the app menu");
    }

    /// <summary>Stages a status bar item owned by the plugin, the same declaration as
    /// <see cref="ShellBuilder.AddStatusItem"/>: it
    /// shows once the plugin commits; its one Error, if its read throws, names the plugin's UI name as the
    /// source.</summary>
    /// <param name="id">1 to 64 characters of <c>[a-z0-9._-]</c>, unique in the status bar.</param>
    /// <param name="priority">0 to 1000; a higher priority shows further left and stays visible longer.</param>
    /// <param name="read">Reads what the item shows now, or null to hide it; thread-safe and cheap (see
    /// <see cref="ShellBuilder.AddStatusItem"/>).</param>
    /// <returns>The item's handle; <see cref="StatusItem.Refresh"/> before the commit shows nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="read"/> is null.</exception>
    /// <exception cref="ArgumentException">The id breaks its rule or is staged twice (the plugin fails to load); an id
    /// taken by the
    /// application or another plugin refuses the commit, naming both owners.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="priority"/> is outside 0 to 1000.</exception>
    public StatusItem AddStatusItem(string id, int priority, Func<StatusValue?> read)
    {
        StatusItem item = new(id, priority, read, Plugin.Name, Plugin.UiName, _Web.Shell.SignalStatus);
        ShellContributions.CheckStatusIds(_StagedStatus, [item]);
        _StagedStatus.Add(item);

        // The item declares no tooltip of its own (its read answers one per moment, and plugin code is not called to
        // describe it).
        RecordContribution("statusitem", id, "Status item shown in the status bar");
        return item;
    }

    /// <summary>Stages a popup type and its view; both appear on <see cref="Commit"/>.</summary>
    /// <typeparam name="TComponent">The view.</typeparam>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The answer record.</typeparam>
    /// <param name="type">The popup type.</param>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
    public void AddPopup<TComponent, TParameters, TResult>(PopupType<TParameters, TResult> type)
        where TComponent : PopupView<TParameters, TResult>
        where TParameters : class
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(type);
        AddPopupType(type);
        _StagedPopups.Add(new KeyValuePair<string, PopupViewEntry>(type.Id, new PopupViewEntry(typeof(TComponent),
            null)));
    }

    /// <summary>Stages an option form with the generic option form view.</summary>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="form">The form type.</param>
    /// <exception cref="ArgumentNullException"><paramref name="form"/> is null.</exception>
    public void AddOptionForm<TResult>(OptionFormType<TResult> form)
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(form);
        AddPopupType(form.Popup);
        _StagedPopups.Add(new KeyValuePair<string, PopupViewEntry>(form.Popup.Id, new PopupViewEntry(
            typeof(OptionForm<TResult>), form)));
    }

    /// <summary>Stages a widget type and its view; both appear on <see cref="Commit"/>, and the dashboard's add control
    /// offers it.</summary>
    /// <typeparam name="TComponent">The view.</typeparam>
    /// <typeparam name="TState">The state.</typeparam>
    /// <param name="type">The type, plain (<see cref="WidgetType{TState}"/>) or persistent
    /// (<see cref="PersistentWidgetType{TState}"/>);
    /// its owner names the plugin (the plugin's UI name is the badge of its frames).</param>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
    public void AddWidget<TComponent, TState>(WidgetType<TState> type)
        where TComponent : WidgetView<TState>
        where TState : class
    {
        ArgumentNullException.ThrowIfNull(type);
        AddWidgetType(type);
        _StagedWidgets.Add(new WidgetRegistration<TComponent, TState>(type));
    }

    /// <summary>Stages the plugin's part of the Welcome page (one card after the application's); the Plugins page lists
    /// it under the
    /// component's type name.</summary>
    /// <typeparam name="TComponent">The component.</typeparam>
    public void AddWelcomeContent<TComponent>()
        where TComponent : IComponent
    {
        _StagedWelcome.Add(new ItemContribution(Invariant($"{Plugin.Name}.welcome.{_StagedWelcome.Count}"), 0,
            typeof(TComponent), Plugin.Name,
            Plugin.UiName));
        RecordContribution("welcome", typeof(TComponent).Name, "Content on the Welcome page");
    }

    /// <summary>Publishes the page components, then the staged core contributions, then the shell contributions, so a
    /// page or
    /// menu entry never shows before what it opens or runs exists. All or nothing: a status item id or a page or popup
    /// id that is
    /// taken already refuses the plugin before anything changes, and a refusal of the core commit withdraws the views
    /// it added.</summary>
    /// <exception cref="ArgumentException">A status item id is taken (the sentence names both owners); nothing
    /// changed.</exception>
    /// <exception cref="InvalidOperationException">An id is taken, or the core commit refused; no view of another page
    /// or popup
    /// changed.</exception>
    public override void Commit()
    {
        // A status item id taken by the application or another plugin refuses the plugin before anything changes: the
        // loader commits
        // on one thread, so the bar cannot gain that id between this check and the add below.
        ShellContributions.CheckStatusIds(_Web.Shell.Status, _StagedStatus);

        // An app menu entry that names an action this plugin does not stage and nobody published refuses the plugin,
        // naming the entry.
        foreach (MenuContribution staged in _StagedMenu)
        {
            if (staged.Entry.Action is { } action && ActionReferenceProblem(action, staged.Entry.Subject?.Kind,
                Invariant($"The app menu entry {WebMessages.Clip(staged.Entry.Path)} of {Plugin.UiName}")) is { } problem)
            {
                throw new InvalidOperationException(problem);
            }
        }

        // Invariant: a refused plugin never replaces the view of an existing page or popup. The views go first (a
        // window must
        // never see a page without its view), each map refuses a taken id without a change, and a core refusal
        // withdraws them.
        _Web.Pages.AddNew(_StagedPages);
        try
        {
            _Web.Popups.AddNew(_StagedPopups);
        }
        catch (InvalidOperationException)
        {
            _Web.Pages.Remove(_Keys(_StagedPages));
            throw;
        }

        try
        {
            base.Commit();
        }
        catch (InvalidOperationException)
        {
            _Web.Pages.Remove(_Keys(_StagedPages));
            _Web.Popups.Remove(_Keys(_StagedPopups));
            throw;
        }

        // After the core commit: the core refused a duplicate type already, so the catalog add cannot fail half way.
        _Web.Widgets.Add(_StagedWidgets);
        _Web.Shell.Add(_StagedStatus, _StagedMenu, _StagedWelcome, raise: true, _StagedSubmenus);
        _Clear();
    }

    /// <summary>Seals the builder and drops the staged parts; the guards of the base apply first.</summary>
    public override void Discard()
    {
        base.Discard();
        _Clear();
    }

    /// <summary>The ids of staged views, for the withdrawal after a refusal.</summary>
    /// <typeparam name="TValue">The view type.</typeparam>
    /// <param name="staged">The staged views.</param>
    /// <returns>The ids; a copy (a cold path that runs only for a refused plugin).</returns>
    private static List<string> _Keys<TValue>(List<KeyValuePair<string, TValue>> staged) => staged.ConvertAll(
        static entry => entry.Key);

    /// <summary>Drops every staged web part.</summary>
    private void _Clear()
    {
        _StagedPages.Clear();
        _StagedStatus.Clear();
        _StagedMenu.Clear();
        _StagedSubmenus.Clear();
        _StagedWelcome.Clear();
        _StagedPopups.Clear();
        _StagedWidgets.Clear();
    }
}
