// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp;

/// <summary>
/// Collects everything an application adds to the base before it runs: commands, settings, texts, pages, plugin kinds,
/// services.
/// Frozen by <see cref="Build"/>; every member throws <see cref="InvalidOperationException"/> afterwards.
/// </summary>
/// <remarks>Not thread-safe: fill it on the thread that runs <c>Main</c>.</remarks>
/// <seealso cref="BaseApp"/>
/// <seealso cref="CoreBuilder"/>
public sealed class BaseApplicationBuilder
{
    #region Configuration and state

    /// <summary>The smallest port.</summary>
    private const int _MinPort = 1024;

    /// <summary>The largest port.</summary>
    private const int _MaxPort = 65535;

    /// <summary>The parsed command line; its problem, if any, is reported by
    /// <see cref="BaseApp.RunAsync(CancellationToken)"/>.</summary>
    private readonly CommandLine _CommandLine;

    /// <summary>Page components, the logger factory, and the run-time parts shared with plugin builders.</summary>
    private readonly WebRegistrations _Web;

    /// <summary>Preferred port; see <see cref="DefaultPort"/>.</summary>
    private int _DefaultPort = 5100;

    /// <summary>Set once by <see cref="Build"/>.</summary>
    private bool _Built;

    /// <summary>Creates the builder for one run; called by <see cref="BaseApplication.CreateBuilder"/> only.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="commandLine">The parsed command line.</param>
    internal BaseApplicationBuilder(ApplicationIdentity identity, CommandLine commandLine)
    {
        Identity = identity;
        _CommandLine = commandLine;
        _Web = new();
        Core = new CoreBuilder(commandLine.ToCoreOptions(identity));
        Pages = new PageBuilder(Core.Pages, _Web);
        Shell = new ShellBuilder(_Web, identity.DisplayName);
        Popups = new PopupBuilder(Core.Popups, _Web);
        Widgets = new WidgetBuilder(Core.Widgets, _Web);

        // The views of the base pages this package renders. The id licenses has none: it is an alias of About, which
        // shows the licenses.
        _Web.Pages.Add(BasePages.WelcomeId, typeof(WelcomePage));
        _Web.Pages.Add(BasePages.AboutId, typeof(AboutPage));
        _Web.Pages.Add("settings", typeof(SettingsPage));
        _Web.Pages.Add("messages", typeof(MessagesPage));
        _Web.Pages.Add("jobs", typeof(JobsPage));
        _Web.Pages.Add("commands", typeof(CommandsPage));
        _Web.Pages.Add("plugins", typeof(PluginsPage));
        Services = new ServiceCollection();
    }

    /// <summary>The application's identity: name, display name, settings folder name, version.</summary>
    public ApplicationIdentity Identity { get; }

    /// <summary>The UI-free part: commands, settings, texts, UI state, status, close impact, plugin kinds.</summary>
    public CoreBuilder Core { get; }

    /// <summary>The shell: the look, icons, app menu entries, submenus, and guides, status items, and the Welcome and
    /// About content.</summary>
    public ShellBuilder Shell { get; }

    /// <summary>Popup types of the application, each with the view that renders it (the base's confirm, file browser,
    /// and close
    /// question come with <see cref="Build"/>).</summary>
    public PopupBuilder Popups { get; }

    /// <summary>Widget types of the application with their views, the default dashboard, and the dashboard page
    /// id.</summary>
    public WidgetBuilder Widgets { get; }

    /// <summary>Pages of the application, each a declaration plus the component that renders it.</summary>
    public PageBuilder Pages { get; }

    /// <summary>The actions of the application per subject kind and the subject kinds it declares (the same registry as
    /// <c>Core.Actions</c>); the start checks every action's kind and command.</summary>
    /// <example><code>
    /// builder.Actions.AddAction(new ActionDefinition("sample.counter.reset", label, Icons.Rotate, tooltip, "counter",
    ///     "sample.counter.reset", parameters, check));</code></example>
    public ActionRegistry Actions => Core.Actions;

    /// <summary>Services the application's components inject; copied into the host's container at start.</summary>
    public IServiceCollection Services { get; }

    /// <summary>The clock of the composition (messages, jobs, command log, UI state); default
    /// <see cref="TimeProvider.System"/>. The
    /// same clock as <c>Core.Time</c>: setting either sets both.</summary>
    /// <exception cref="ArgumentNullException">Set to null.</exception>
    /// <exception cref="InvalidOperationException">Set after <see cref="Build"/>.</exception>
    public TimeProvider Time
    {
        get => Core.Time;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _ThrowIfBuilt();
            Core.Time = value;
        }
    }

    /// <summary>The zone the UI shows times in; default <see cref="TimeZoneInfo.Local"/>. Agent answers stay
    /// UTC.</summary>
    /// <exception cref="ArgumentNullException">Set to null.</exception>
    /// <exception cref="InvalidOperationException">Set after <see cref="Build"/>.</exception>
    public TimeZoneInfo DisplayTimeZone
    {
        get => _DisplayTimeZone;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _ThrowIfBuilt();
            _DisplayTimeZone = value;
        }
    }

    /// <summary>The display zone (see <see cref="DisplayTimeZone"/>).</summary>
    private TimeZoneInfo _DisplayTimeZone = TimeZoneInfo.Local;

    /// <summary>The preferred port when neither <c>--port</c> nor the setting <c>app.port</c> names one; 1024–65535,
    /// default 5100.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 1024–65535.</exception>
    /// <exception cref="InvalidOperationException">The builder is frozen.</exception>
    public int DefaultPort
    {
        get => _DefaultPort;
        set
        {
            _ThrowIfBuilt();
            ArgumentOutOfRangeException.ThrowIfLessThan(value, _MinPort);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, _MaxPort);
            _DefaultPort = value;
        }
    }

    /// <summary>The registrations, for the in-process tests.</summary>
    internal WebRegistrations Web => _Web;

    #endregion

    #region Plugin kinds

    /// <summary>Defines a plugin kind whose builder derives from <see cref="WebPluginBuilder"/>.</summary>
    /// <typeparam name="TPlugin">The application's plugin interface.</typeparam>
    /// <typeparam name="TBuilder">The application's builder; created once per plugin and kind.</typeparam>
    /// <param name="name">The kind name, lowercase identifier, unique in the application (for example
    /// <c>sample</c>).</param>
    /// <param name="createBuilder">Creates the builder from the plugin identity and the two access handles.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">The builder is frozen.</exception>
    /// <remarks>The base builders need the internal registries, which an application cannot create; this method passes
    /// both handles,
    /// so the application's factory stays one constructor call.</remarks>
    public void AddPluginKind<TPlugin, TBuilder>(string name, Func<PluginIdentity, CoreBuilderAccess, WebBuilderAccess,
        TBuilder> createBuilder)
        where TPlugin : class, IPluginModule<TBuilder>
        where TBuilder : WebPluginBuilder
    {
        _ThrowIfBuilt();
        ArgumentNullException.ThrowIfNull(createBuilder);
        WebBuilderAccess web = _Web.Access;
        Core.PluginKinds.Add<TPlugin, TBuilder>(name, (plugin, core) => createBuilder(plugin, core, web));
    }

    #endregion

    #region Build

    /// <summary>Freezes the builder and returns the application, ready to run.</summary>
    /// <returns>The application; run it once with <see cref="BaseApp.RunAsync(CancellationToken)"/>.</returns>
    /// <exception cref="InvalidOperationException"><see cref="Build"/> ran before.</exception>
    /// <remarks>Registers the web package's own commands and settings into <see cref="Core"/> first, so they are part
    /// of the catalog.</remarks>
    public BaseApp Build()
    {
        _ThrowIfBuilt();
        _Built = true;

        // The web package's own surface: app.exit, the token commands, agents.list, the agent status fields, and the
        // three settings
        // only the host reads.
        WebSettings.Declare(Core.Settings, _DefaultPort);
        AppExitCommand.Register(Core.Commands, _Web);
        AccessCommands.Register(Core.Commands, _Web);
        AgentCommands.Register(Core.Commands, _Web);

        // The agent client counts of the status: rows of agents.list, and open agent connections over
        // agent.clientsListed.
        WebRegistrations web = _Web;
        Core.Status.AddField("agentClients", web.ReadAgentClients, WebMessages.Owner);
        Core.Status.AddField("agentClientsUnlisted", web.ReadAgentClientsUnlisted, WebMessages.Owner);
        // The base popup types with their views.
        Popups.Add<ConfirmPopup, ConfirmParameters, ConfirmResult>(BasePopups.Confirm);
        Popups.Add<FileBrowser, FileBrowserParameters, FileBrowserResult>(BasePopups.FileBrowser);
        Popups.Add<CloseQuestionPopup, CloseQuestionParameters, CloseQuestionResult>(BasePopups.CloseQuestion);

        // The base status items the application did not hide: activity, running jobs, connected agents, the active
        // profile, and the
        // language, each information only (priorities 900 to 500, above the application's usual 400). The base adds no
        // app menu
        // entry here: the tree's base branches (Profiles, Help) come from AppMenuTree, every page, the base pages
        // included, is on the
        // rail, and the Exit control stands at the rail's foot.
        BaseStatusItems.Declare(Shell, _Web);

        // The dashboard: one page when the application names its id (a page of the same id makes Pages.Add throw with
        // the
        // registry's problem). Its add control is the one home of adding a widget, so no menu entry offers it a second
        // time.
        if (Widgets.DashboardPageId is { } dashboard)
        {
            Pages.Add<DashboardPage>(new PageDeclaration(dashboard, LocalText.Of<BaseTexts>(static t => t
                .DashboardTitle), Icons.Dashboard,
                MenuPlace.Application, 0, false, null, Identity.DisplayName));
            _Web.DashboardPageId = dashboard;
        }

        // Detached widgets: the process-wide window counts, the per-circuit handler that releases at the circuit's end,
        // and the
        // per-window launcher.
        Services.AddSingleton(static provider =>
        {
            CoreComposition core = provider.GetRequiredService<CoreComposition>();
            DetachedWindows windows = new(widget => _ReturnAsync(core, widget),
                provider.GetRequiredService<WebRegistrations>().Loggers.CreateLogger(DashboardLog.Category));
            return windows;
        });
        Services.AddScoped(static provider => new DetachedCircuitHandler(provider
            .GetRequiredService<DetachedWindows>()));
        Services.AddScoped<CircuitHandler>(static provider => provider.GetRequiredService<DetachedCircuitHandler>());
        Services.AddScoped(static provider =>
        {
            CoreComposition core = provider.GetRequiredService<CoreComposition>();
            ShellCommands commands = provider.GetRequiredService<ShellCommands>();
            ToastService toasts = provider.GetRequiredService<ToastService>();
            return new DetachLauncher(provider.GetRequiredService<IJSRuntime>(),
                async widget => _ = await commands.RunAsync(DashboardCommands.Return.Name, Invariant($"{{\"widget\":{widget.Value}}}"),
                    toastOnRefusal: false).ConfigureAwait(true),
                text => toasts.Show(text, ToastKind.Warning), provider.GetRequiredService<ITexts<BaseTexts>>(),
                provider.GetRequiredService<DesktopHostState>(), widget => _ReturnAsync(core, widget),
                text => core.Messages.Emit(MessageType.Warning, "Desktop", text), core.Identity.DisplayName);
        });

        // The zone the UI shows times in (the clock is Core.Time, set through Time).
        Services.AddSingleton(new DisplayZone(_DisplayTimeZone));

        // The widget status lines by id: injectable for the application's services and components.
        Services.AddSingleton(Widgets.Statuses);

        // The shell: the application's status, menu, welcome, and about contributions, frozen with the builder.
        Shell.Commit();

        // App menu entries that name an action: the start checks each against the frozen actions and refuses an unknown
        // action or a
        // subject of another kind with a sentence naming the entry.
        foreach (MenuContribution contribution in _Web.Shell.Menu)
        {
            if (contribution.Entry.Action is { } action)
            {
                Core.AddActionReference(action, contribution.Entry.Subject?.Kind,
                    Invariant($"The app menu entry {WebMessages.Clip(contribution.Entry.Path)}"));
            }
        }

        // The look: the frozen style choices and the base component sheet, served by the host.
        _Web.Style = Shell.Style.Freeze();
        _Web.BaseSheet = BaseStylesheet.Load();
        _Web.Freeze();
        return new BaseApp(Identity, _CommandLine, _DefaultPort, Core, _Web, Services);
    }

    /// <summary>Runs <c>widget.return</c> with origin Ui and answers its error code, or null when it was ok.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="widget">The widget.</param>
    /// <returns>The error code, or null.</returns>
    private static async Task<CommandErrorCode?> _ReturnAsync(CoreComposition core, WidgetId widget)
    {
        CommandResult<DashboardReadResult> result = await core.Commands.RunAsync(DashboardCommands.Return, new(widget
            .Value), CommandOrigin.Ui, new(),
            CancellationToken.None).ConfigureAwait(false);
        return result.IsOk
            ? null
            : result.Error.Code;
    }

    /// <summary>Throws when <see cref="Build"/> ran.</summary>
    /// <exception cref="InvalidOperationException">The builder is frozen.</exception>
    private void _ThrowIfBuilt()
    {
        if (_Built)
        {
            throw new InvalidOperationException("The application builder is frozen: Build() ran.");
        }
    }

    #endregion
}
