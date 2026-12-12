// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>The outcome of <see cref="CoreBuilder.BuildAsync"/>: a composition, or the exit code and the problem of a
/// refused start.</summary>
/// <param name="Composition">The composed core; <see langword="null"/> when the start was refused.</param>
/// <param name="ExitCode">0 with a composition; 1 for an invalid identity or an unusable settings folder; 2 for a
/// refused
/// <c>--set</c> value (usage).</param>
/// <param name="Problem">One sentence for the person; <see langword="null"/> with a composition.</param>
public sealed record CoreStartResult(CoreComposition? Composition, int ExitCode, string? Problem);

/// <summary>
/// Collects what an application declares (texts, commands, actions, settings, pages) and composes the core once.
/// </summary>
/// <remarks>Not thread-safe: filled from <c>Main</c> before <see cref="BuildAsync"/>; frozen by it.
/// <para>Architecture: docs/architecture.md § BaseApp.Core.</para></remarks>
/// <seealso cref="CoreComposition"/>
/// <seealso cref="CoreOptions"/>
public sealed class CoreBuilder
{
    #region State and construction

    /// <summary>The options of the run.</summary>
    private readonly CoreOptions _Options;

    /// <summary>1 after the first <see cref="BuildAsync"/>.</summary>
    private int _Built;

    /// <summary>Starts a builder for one application run.</summary>
    /// <param name="options">The options of the run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or its identity is null.</exception>
    public CoreBuilder(CoreOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Identity);
        _Options = options;
        Actions = new ActionRegistry(options.Identity.DisplayName);
        UiState = new UiStateStore(TimeProvider.System);
        Pages = new PageRegistry(UiState);

        // The base texts (page titles) in English and German, owner Base.
        BaseTexts english = new();
        BaseTextsGerman german = new();
        Texts.Add(english, BaseCommandSet.Owner);
        Texts.AddTranslation<BaseTexts>("de", german, BaseCommandSet.Owner);
    }

    /// <summary>The explicit settings folder chosen by the application through <see cref="UseSettingsFolder"/>, or
    /// <see langword="null"/> when the identity's default folder is used. <c>--settings-path</c> overrides this value
    /// for one run.</summary>
    public string? SettingsFolder { get; private set; }

    /// <summary>Sets the settings folder of the application to a fully qualified path; <c>--settings-path</c> overrides
    /// it for one run.</summary>
    /// <param name="fullPath">A fully qualified folder path.</param>
    /// <exception cref="InvalidOperationException">Called after <see cref="BuildAsync"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="fullPath"/> is null, empty, white space, or not fully
    /// qualified.</exception>
    public void UseSettingsFolder(string fullPath)
    {
        if (Volatile.Read(ref _Built) != 0)
        {
            throw new InvalidOperationException("UseSettingsFolder must be called before BuildAsync.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        if (!Path.IsPathFullyQualified(fullPath))
        {
            throw new ArgumentException("The settings folder must be a fully qualified path.", nameof(fullPath));
        }

        SettingsFolder = Path.GetFullPath(fullPath);
    }

    /// <summary>The shared UI state; the application adds its parts before <see cref="BuildAsync"/>.</summary>
    public UiStateStore UiState { get; }

    /// <summary>The pages: the base pages, the application's, and the start page.</summary>
    public PageRegistry Pages { get; }

    /// <summary>The popup types.</summary>
    public PopupRegistry Popups { get; } = new();

    /// <summary>The agent file rule (<c>access.restrictAgentFiles</c>, <c>access.networkPaths</c>, and the folder
    /// lists); one instance, bound to the live application settings by <see cref="BuildAsync"/>. A command that reads
    /// or writes a path an agent gave checks it here.</summary>
    public AgentFileAccess Files { get; } = new();

    /// <summary>Default value of the application setting <c>access.networkPaths</c>; <see langword="false"/> unless
    /// the application opts in before <see cref="BuildAsync"/>.</summary>
    public bool NetworkPathsDefault { get; set; }

    /// <summary>Test seam: replaces the file-system probe used by <see cref="Files"/> and <c>files.list</c>.</summary>
    internal IFileProbe? FileProbe
    {
        get => Files.Probe;
        set => Files.SetProbe(value);
    }

    /// <summary>The widget types and the default dashboard.</summary>
    public WidgetRegistry Widgets { get; } = new();

    /// <summary>What closing the application would end; read by <c>app.exit</c> and the close popup.</summary>
    public CloseImpactRegistry CloseImpact { get; } = new();

    /// <summary>The closing work: pieces that run first in the orderly shutdown of every exit, each bounded by
    /// <c>app.closingWait</c>; the application adds its own here, plugins through their builder.</summary>
    public ClosingWorkRegistry Closing { get; } = new();

    /// <summary>The text sets of the application, its translations, and the languages.</summary>
    public TextRegistry Texts { get; } = new();

    /// <summary>The commands and target kinds of the application; frozen by <see cref="BuildAsync"/>.</summary>
    public CommandRegistry Commands { get; } = new();

    /// <summary>The actions and subject kinds of the application, owner its display name; frozen by
    /// <see cref="BuildAsync"/>, which
    /// refuses the start for an undeclared subject kind or a command that does not exist.</summary>
    public ActionRegistry Actions { get; }

    /// <summary>The action references the start checks after the freeze: action id, the referrer's subject kind or
    /// none, and the
    /// referrer's name for the sentence.</summary>
    private readonly List<(string Id, string? SubjectKind, string Referrer)> _ActionReferences = [];

    /// <summary>Records that something names an action (an app menu entry): the start refuses it (exit 1) with a
    /// sentence when the action
    /// does not exist or takes a subject of another kind.</summary>
    /// <param name="id">The action id.</param>
    /// <param name="subjectKind">The kind of the subject the referrer gives, or null for none.</param>
    /// <param name="referrer">Who names it, for example <c>The app menu entry Sample/Reset counter 1</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="referrer"/> is
    /// null.</exception>
    public void AddActionReference(string id, string? subjectKind, string referrer)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(referrer);
        _ActionReferences.Add((id, subjectKind, referrer));
    }

    /// <summary>The fields of <c>app.status</c>; the application adds its own before
    /// <see cref="BuildAsync"/>.</summary>
    public StatusRegistry Status { get; } = new();

    /// <summary>The refusal sentence when <see cref="EnablePlugins"/> was called without declaring a plugin
    /// kind.</summary>
    internal const string NoPluginKindsSentence =
        "Plugins are turned on with EnablePlugins, but no plugin kind is declared; "
        + "declare one with AddKind, or do not turn plugins on.";

    /// <summary>The plugin setup when <see cref="EnablePlugins"/> was called, or <see langword="null"/> while plugins
    /// are off.</summary>
    private CorePluginSetup? _PluginSetup;

    /// <summary>Whether plugins were turned on through <see cref="EnablePlugins"/>.</summary>
    public bool PluginsEnabled => _PluginSetup is not null;

    /// <summary>Turns the plugin system on and returns the setup used to declare plugin kinds, built-ins, and
    /// application plugin folders. Calling this method again returns the same setup.</summary>
    /// <returns>The plugin setup.</returns>
    /// <exception cref="InvalidOperationException">Called after <see cref="BuildAsync"/>.</exception>
    public CorePluginSetup EnablePlugins()
    {
        if (Volatile.Read(ref _Built) != 0)
        {
            throw new InvalidOperationException("EnablePlugins must be called before BuildAsync.");
        }

        _PluginSetup ??= new();
        return _PluginSetup;
    }

    /// <summary>The settings the application declares per scope kind; frozen by <see cref="BuildAsync"/>.</summary>
    public SettingsDeclarations Settings { get; } = new();

    /// <summary>Raised once on the composing thread after the composition is complete and before any plugin starts: the
    /// application keeps the composition to reach the jobs, the messages, and the settings of this run from its
    /// handlers.
    /// A throwing handler refuses the start with exit 1.</summary>
    public event Action<CoreComposition>? Composed;

    /// <summary>Test seam: the application's embedded license inventory (default: the resource of the entry
    /// assembly).</summary>
    internal Func<Stream?> ApplicationInventory { get; set; } =
        static () => Assembly.GetEntryAssembly()?.GetManifestResourceStream(LicenseInventory.ResourceName);

    /// <summary>Clock of the composition (messages, jobs, command log, UI state watches); default
    /// <see cref="TimeProvider.System"/>.
    /// The web package sets it from <c>BaseApplicationBuilder.Time</c>; tests pass a manual clock.</summary>
    /// <exception cref="ArgumentNullException">Set to null.</exception>
    public TimeProvider Time
    {
        get => UiState.Time;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            UiState.Time = value;
        }
    }

    /// <summary>Test seam: opens the log file (a test passes a folder that fails or a liveness answer from a
    /// set).</summary>
    internal Func<string, string, Limit, Limit, TimeProvider, (LogFile? Log, string? Problem)> OpenLog { get; set; } =
        _OpenLog;

    /// <summary>Opens the log file with
    /// <see cref="LogFile.TryOpen(string, string, Limit, Limit, TimeProvider, out LogFile?, out string?)"/>.</summary>
    /// <param name="folder">The log folder.</param>
    /// <param name="baseName">The file name stem.</param>
    /// <param name="fileBytes">Live <c>log.fileSize</c>.</param>
    /// <param name="files">Live <c>log.files</c>.</param>
    /// <param name="time">The clock.</param>
    /// <returns>The log or the problem.</returns>
    private static (LogFile? Log, string? Problem) _OpenLog(string folder, string baseName, Limit fileBytes,
        Limit files, TimeProvider time) =>
        LogFile.TryOpen(folder, baseName, fileBytes, files, time, out LogFile? log, out string? problem)
            ? (log, null)
            : (null, problem);

    #endregion

    #region Build

    /// <summary>Composes the core in the order of the start sequence (identity, settings folder, application settings
    /// and limits,
    /// messages and log, registries) and returns it, or the exit code and problem of a refused start.</summary>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>Exit code 0 with a composition; 1 with a problem (invalid identity, unusable settings folder or
    /// settings); 2 with a
    /// problem for a refused <c>--set</c> value (usage).</returns>
    /// <exception cref="InvalidOperationException">Called a second time.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async ValueTask<CoreStartResult> BuildAsync(CancellationToken cancellationToken)
    {
        // Freeze: one composition per builder.
        if (Interlocked.Exchange(ref _Built, 1) == 1)
        {
            throw new InvalidOperationException("BuildAsync runs once per builder.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        return await _BuildAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Refuses network plugin paths while <c>access.networkPaths</c> is off, exempting the application's own
    /// declared plugin folders and files directly inside them.</summary>
    /// <param name="path">The full path of the configured entry or discovered <c>.dll</c>.</param>
    /// <param name="applicationFolders">The application's own plugin folders.</param>
    /// <param name="files">The bound file access rule.</param>
    /// <returns>The refusal sentence, or <see langword="null"/> when allowed.</returns>
    private static string? _PluginPathRefusal(string path, IReadOnlyList<string> applicationFolders,
        AgentFileAccess files)
    {
        if (_IsInApplicationFolder(path, applicationFolders))
        {
            return null;
        }

        return files.TryCheckNetwork(path, NetworkPermission.FollowSwitch, out string? refusal)
            ? null
            : refusal;
    }

    /// <summary>Whether <paramref name="path"/> equals one of the application's own plugin folders or is a file
    /// directly inside one.</summary>
    /// <param name="path">The full path.</param>
    /// <param name="applicationFolders">The application's own plugin folders.</param>
    /// <returns><see langword="true"/> when exempt.</returns>
    private static bool _IsInApplicationFolder(string path, IReadOnlyList<string> applicationFolders)
    {
        if (applicationFolders.Count == 0)
        {
            return false;
        }

        StringComparison comparison = OperatingSystem.IsLinux()
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;
        string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string? parent = Path.GetDirectoryName(trimmed);
        foreach (string appFolder in applicationFolders)
        {
            string normalized = Path.GetFullPath(appFolder)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(trimmed, normalized, comparison)
                || (parent is not null && string.Equals(parent, normalized, comparison)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The start sequence; every expected failure returns a refused result.</summary>
    /// <param name="cancellationToken">Cancels the plugin scan.</param>
    /// <returns>The result.</returns>
    private async ValueTask<CoreStartResult> _BuildAsync(CancellationToken cancellationToken)
    {
        ApplicationIdentity identity = _Options.Identity;

        // Identity: the version must be a semantic version, because plugins compare it with the host version they
        // require.
        if (!identity.TryValidate(out string? identityProblem))
        {
            return new CoreStartResult(null, 1, identityProblem);
        }

        // Plugin opt-in check: EnablePlugins without any kind refuses the start before touching disk.
        if (_PluginSetup is { HasKinds: false })
        {
            return new CoreStartResult(null, 1, NoPluginKindsSentence);
        }

        bool pluginsEnabled = _PluginSetup is not null;

        // Declarations: frozen now; a scope kind must be a target kind, or the instances it means would never exist.
        if (!Settings.TryFreeze(Commands.TargetKinds, out string? declarationProblem))
        {
            return new CoreStartResult(null, 1, declarationProblem);
        }

        // Default dashboard: validated, snapshotted into immutable storage, and frozen before touching disk.
        if (!Widgets.TryCheckDefault(out string? defaultLayoutProblem))
        {
            return new CoreStartResult(null, 1, defaultLayoutProblem);
        }

        bool layoutPersistence = Widgets.IsLayoutPersistenceEnabled;

        // Settings folder: profiles live only under profiles/ and application settings under application/.
        SettingsStorageLayout layout = SettingsStorageLayout.Create(
            identity.SettingsFolderName,
            ".settings.lock",
            ".settings-owned");
        // Precedence: --settings-path > UseSettingsFolder > identity default; an unusable path ends the start.
        string requested = _Options.SettingsPath ?? SettingsFolder ?? SettingsManagerFactory.ResolvePath(layout);
        string folder = requested;
        string profilesPath;
        try
        {
            folder = Path.GetFullPath(requested);
            _ = Directory.CreateDirectory(folder);
            profilesPath = Path.Combine(folder, SettingsStorageLayout.ProfilesFolderName);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            return new CoreStartResult(null, 1, Invariant($"Settings folder {folder} cannot be used: {exception.Message}"));
        }

        if (File.Exists(profilesPath))
        {
            return new CoreStartResult(
                null,
                1,
                Invariant($"Settings folder {folder} cannot be used: {profilesPath} is a file, not a folder."));
        }

        // Application settings and limits: groups first (no member creates one implicitly), then the limits, then the
        // settings.
        SettingsManager app = new(
            SettingsManagerFactory.ResolveApplicationPath(layout, folder),
            layout,
            SettingsLimitValues.Default);
        Files.Bind(app);
        List<SettingsLoadWarning> warnings = [];
        RunOverrides overrides = new(_Options.RunOverrides);

        // One rule table checks a value wherever it enters: the page, settings.set, and --set.
        ValueRules rules = new(Texts);
        overrides.ExtraRule = rules.TryCheck;
        try
        {
            BaseSettings.RegisterGroups(app, pluginsEnabled);
            warnings.AddRange(app.RegisterOwnLimits());
            SettingsRegistrar registrar = new(app);
            foreach ((LimitDefinition definition, SettingActivation activation) in BaseAppLimits.Registrations)
            {
                if (!pluginsEnabled && PluginLimits.All.Contains(definition))
                {
                    continue;
                }

                if (!layoutPersistence && ReferenceEquals(definition, BaseAppLimits.UiLayoutImportSize))
                {
                    continue;
                }

                // Registered before Load: no stored value is read yet, so the result carries no warning to report.
                _ = registrar.RegisterLimit(definition, activation);
            }

            BaseSettings.RegisterApplication(registrar, NetworkPathsDefault);
            if (pluginsEnabled)
            {
                PluginPathsSetting.Register(app);
            }

            Settings.RecordBase(SettingScopeId.Application, app);

            // The application's declarations: its limits first (activation at once), then its settings, all before the
            // load.
            foreach ((LimitDefinition definition, string owner) in Settings.Limits)
            {
                _ = registrar.RegisterLimit(definition, SettingActivation.Immediate);
                Settings.RecordOwner(SettingScopeId.Application, definition.Key, owner);
            }

            Settings.RunOn(SettingScopeId.Application, app);
            warnings.AddRange(app.Load());
        }
        catch (PersistenceSettingsException exception)
        {
            app.Dispose();
            return new CoreStartResult(null, 1, Invariant($"The settings in {folder} cannot be read: {exception.Message}"));
        }
        catch (Exception exception) when (exception is SettingsException
            or ArgumentException
            or InvalidOperationException)
        {
            // A declaration of the application that breaks a rule (a name taken twice, a group missing) is a bug of the
            // application.
            app.Dispose();
            return new CoreStartResult(null, 1, Invariant($"The application settings cannot be registered: {exception.Message}"));
        }

        if (!overrides.TryApplyTo(app, out string? overrideProblem))
        {
            app.Dispose();
            return new CoreStartResult(null, 2, overrideProblem);
        }

        // Messages and log: the log follows log.fileEnabled live; its failures and its file limit are Warnings of the
        // hub.
        Limit Live(LimitDefinition definition) => app.GetLiveLimit(definition.Key)!; // Non-null: registered above.
        (LogFile? log, string? logProblem) = OpenLog(Path.Combine(folder, BaseFolders.Logs), identity
            .SettingsFolderName,
            Live(BaseAppLimits.LogFileSize), Live(BaseAppLimits.LogFiles), Time);
        // messages.stackTraces is read through its Setting, which reads the value lock-free; the manager's
        // GetBoolSetting would take the
        // manager lock at every new entry with an exception.
        Setting stackTraces = app.GetSetting(BaseSettings
            .MessagesStackTraces)!; // Non-null: BaseSettings.RegisterApplication registered it above.
        MessageHub hub = new(Time, Live(BaseAppLimits.MessagesEntries), Live(BaseAppLimits.MessagesTextSize), log,
            () => stackTraces.TryGetAsBool(out bool keep) && keep);
        if (log is null)
        {
            hub.Emit(MessageType.Warning, "log", logProblem ?? "The log file cannot be opened.");
        }
        else
        {
            log.Enabled = _LogEnabled(app);
            app.SettingsApplied += (_, args) =>
            {
                foreach (string key in args.ChangedSettings)
                {
                    if (string.Equals(key, BaseSettings.LogFileEnabled, StringComparison.Ordinal))
                    {
                        log.Enabled = _LogEnabled(app);
                    }
                }
            };
            log.Failed += problem => hub.Emit(MessageType.Warning, "log", problem);
            log.FilesLimitHit += sentence => hub.Emit(MessageType.Warning, "log", sentence);
        }

        // Startup warnings: every refused stored value, one Warning each.
        foreach (SettingsLoadWarning warning in warnings)
        {
            hub.Emit(MessageType.Warning, "settings", Invariant($"{warning.GroupName}/{warning.SettingName}: {warning.Message}"));
        }

        // Texts: problems found while the application added its texts are reported now.
        Texts.AttachMessages(hub);
        Status.AttachMessages(hub);

        // Jobs: the manager enforces jobs.maxActive, jobs.maxQueued, and jobs.endedKept with base change hints.
        JobManager jobs = new(
            Time,
            Live(JobsLimits.EndedKept),
            Live(JobsLimits.MaxActive),
            Live(JobsLimits.MaxQueued),
            BaseAppLimits.ChangeHint);
        jobs.LimitHit += (_, sentence) => hub.Emit(MessageType.Warning, "jobs", sentence);
        jobs.HandlerFailed += (_, exception) => hub.Emit(MessageType.Error, "jobs",
            Invariant($"A handler of the job list failed: {SafeExceptionText.Message(exception)}"), exception);

        // Earlier layout: active-profile.txt exists at the top, while profiles/ holds no profile yet. Leave earlier
        // folders untouched and report once before opening the default profile.
        if (File.Exists(Path.Combine(folder, ProfileService.ActiveFileName))
            && SettingsProfiles.List(folder, layout).Count == 0)
        {
            hub.Emit(
                MessageType.Info,
                "settings",
                Invariant(
                    $"Profiles now live in {profilesPath}; earlier profile folders at the top of {folder} "
                    + $"are left untouched, and a fresh '{SettingsProfiles.DefaultProfile}' profile is created."));
        }

        // Profile: the requested or remembered profile opens with its declarations, its stored-value checks, and the
        // overrides of
        // the profile scope; a missing --profile or a refused override is a usage error (exit 2).
        ProfileOpener opener = new(folder, layout, () => app.Limits, Settings, rules, overrides, hub);
        ProfileService? profiles;
        string? profileProblem;
        int profileExit;
        try
        {
            _ = ProfileService.TryOpen(folder, layout, opener, hub, _Options.Profile, out profiles, out profileProblem,
                out profileExit);
        }
        catch (Exception exception) when (exception is SettingsException
            or ArgumentException
            or InvalidOperationException)
        {
            (profiles, profileProblem, profileExit) = (null, Invariant($"The profile settings cannot be registered: {exception.Message}"), 1);
        }

        if (profiles is null)
        {
            return await _RefuseAsync(profileProblem ?? "The profile cannot be opened.", jobs, log, app, null, null, null, profileExit)
                .ConfigureAwait(false);
        }

        // Commands: the base families join the application's commands, then every declaration is checked once; a name
        // taken
        // twice or a destructive command without dry run refuses the start.
        BaseServices services = new(identity, _Options.Mode, hub, jobs, Texts, Status, Commands,
            new ReadPaging(Live(BaseAppLimits.AgentPageRows), Live(BaseAppLimits.AgentPageDataSize), BaseJson.Options),
            Live(BaseAppLimits.JobsTextLength), Live(BaseAppLimits.UiFilterPatternSize));
        BoundedFileAccess fileAccess = new(Live(BaseAppLimits.UiFileListTimeout), Time);
        Files.BindBounded(fileAccess);
        string? commandProblem = null;
        try
        {
            BaseCommandSet.RegisterCore(Commands, services, pluginsEnabled, layoutPersistence);
            Commands.Add(FileCommands.List, new FileListing(Live(BaseAppLimits.UiFileListEntries), services.Paging,
                Files, fileAccess).ListAsync, BaseCommandSet.Owner);
            Commands.Add(FileCommands.Drives, new DriveListing(Files, fileAccess).ListAsync, BaseCommandSet.Owner);
        }
        catch (ArgumentException exception)
        {
            commandProblem = exception.Message;
        }

        if (commandProblem is not null || !Commands.TryFreeze(out commandProblem))
        {
            return await _RefuseAsync(commandProblem, jobs, log, app, profiles, null, null, 1).ConfigureAwait(false);
        }

        // Actions: the base's join the application's, then every one is checked once every command and target kind is
        // known; an id
        // taken twice, an undeclared subject kind, or a missing command refuses the start, so an action never fails
        // only when a person
        // clicks it.
        string? actionProblem = null;
        try
        {
            BaseActions.Register(Actions, jobs);
        }
        catch (ArgumentException exception)
        {
            actionProblem = exception.Message;
        }

        if (actionProblem is not null || !Actions.TryFreeze(Commands, out actionProblem))
        {
            return await _RefuseAsync(actionProblem, jobs, log, app, profiles, null, null, 1).ConfigureAwait(false);
        }

        // What names an action (an app menu entry of the web package): checked once the actions are frozen, so an entry
        // never names an
        // action that does not exist or a subject of another kind.
        foreach ((string id, string? subjectKind, string referrer) in _ActionReferences)
        {
            if (Actions.ReferenceProblem(id, subjectKind, referrer) is { } referenceProblem)
            {
                return await _RefuseAsync(referenceProblem, jobs, log, app, profiles, null, null, 1).ConfigureAwait(
                    false);
            }
        }

        services.Actions = Actions;

        TargetRegistry targets = new(Commands.TargetKindNames, Commands.TargetKindResets, hub);
        services.Targets = targets;

        // Plugin scan: metadata only, no plugin code runs before the licenses are accepted. While plugins are off, no
        // plugin file is read, no scan cache is created, and the empty host starts settled.
        PluginLimitTexts limitTexts = PluginLimitTexts.WithChangeHint(BaseAppLimits.ChangeHint);
        System.Runtime.CompilerServices.StrongBox<CoreParts?> composed = new();
        PluginLoader? loader = null;
        PluginScan scan;
        bool pluginsAdmitted;
        PluginHost plugins;
        PluginContainment containment;
        if (pluginsEnabled)
        {
            CorePluginSetup pluginSetup = _PluginSetup!; // Non-null: pluginsEnabled is _PluginSetup is not null.
            IReadOnlyList<string> paths = [.. pluginSetup.ApplicationFolders,
                .. PluginPathsSetting.Read(app.ReadOnly, warning => hub.Emit(MessageType.Warning, "plugins", warning))];
            _ = identity.TryGetSemanticVersion(
                out SemanticVersion hostVersion); // True: the identity passed TryValidate above.
            IReadOnlyList<PluginKind> kinds = pluginSetup.Build(() => composed
                .Value!); // Non-null: builders exist only in the load, after the build.
            IReadOnlyList<string> applicationFolders = pluginSetup.ApplicationFolders;
            loader = new PluginLoader(new PluginLoaderOptions(
                Path.Combine(folder, "plugin-scan-cache.json"),
                identity.DisplayName,
                hostVersion,
                kinds,
                pluginSetup.BuiltIns,
                new PluginLoaderLimits(Live(PluginLimits.MetadataSize), Live(PluginLimits.CallTimeout)),
                limitTexts)
            {
                PathRefusal = path => _PluginPathRefusal(path, applicationFolders, Files),
            });
            try
            {
                scan = loader.Scan(paths, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                _ = await _RefuseAsync("The start was cancelled.", jobs, log, app, profiles, null, null, 1)
                    .ConfigureAwait(false);
                throw;
            }

            pluginsAdmitted = scan.Plugins.Any(static plugin => plugin.State == PluginState.Waiting);
            plugins = new PluginHost(scan, pluginSetup.ApplicationFolders);
            containment = new PluginContainment(
                Live(PluginLimits.AbandonedCalls),
                Live(PluginLimits.CallTimeout),
                limitTexts,
                hub,
                plugins.UiNameOf);
        }
        else
        {
            scan = new PluginScan([], new PrescanSummary(0, 0, 0, 0, TimeSpan.Zero));
            pluginsAdmitted = false;
            plugins = new PluginHost(scan, []);
            plugins.Settle();
            containment = new PluginContainment(
                new LimitWriter(PluginLimits.AbandonedCalls).Limit,
                new LimitWriter(PluginLimits.CallTimeout).Limit,
                limitTexts,
                hub,
                plugins.UiNameOf);
        }

        // Unknown overrides: a key no open scope holds is refused like settings.set refuses it. With admitted plugins,
        // a key whose first word no setting uses may belong to a plugin; it waits for the load and then becomes one
        // Warning.
        if (_UnknownOverride(overrides, app, profiles.Current.Manager, Settings.InstanceKeys(),
            pluginsAdmitted) is { } unknown)
        {
            return await _RefuseAsync(unknown, jobs, log, app, profiles, null, null, 2).ConfigureAwait(false);
        }

        plugins.Attach(containment, hub);
        Actions.Attach(containment, hub);
        services.Containment = containment;
        services.Plugins = plugins;

        // Licenses: the application inventory (read bounded) plus the admitted plugins; an explicit hash of the run
        // accepts.
        string? broken = _ReadInventory(Live(BaseAppLimits.LicensesInventorySize),
            out LicenseInventory applicationInventory);
        if (broken is not null)
        {
            hub.Emit(MessageType.Error, "licenses", broken);
        }

        LicenseGate gate = new(folder, applicationInventory.Merge(scan.AdmittedLicenses()), broken, hub);
        services.Gate = gate;
        if (_Options.AcceptLicensesHash is { } acceptHash)
        {
            CommandResult<LicenseAcceptResult> accepted = await gate.AcceptAsync(acceptHash, CommandOrigin.Cli)
                .ConfigureAwait(false);
            if (!accepted.IsOk)
            {
                return await _RefuseAsync(Invariant(
                    $"--accept-licenses {StrictParameters.Clip(acceptHash)}: {accepted.Error.Message} The licenses of this installation have the hash {LicenseHash.Short(gate.Hash)}; read them with license show and accept that hash."),
                    jobs, log, app, profiles, gate, null, 1).ConfigureAwait(false);
            }
        }

        // Pipeline: every origin runs through it; the journal follows commands.journalEnabled live.
        CommandJournal journal = new(Path.Combine(folder, BaseFolders.Journal), () => app.GetBoolSetting(BaseSettings
            .CommandsJournalEnabled) == true,
            Live(BaseAppLimits.CommandsJournalFileSize), Live(BaseAppLimits.CommandsJournalFiles), Live(BaseAppLimits
                .CommandsJournalLineSize), hub, Time);
        CommandPipeline pipeline = new(new CommandPipelineParts(Commands, targets, hub, gate, Time, Live(BaseAppLimits
            .CommandsQueuePerTarget),
            Live(BaseAppLimits.CommandsParametersSize), Live(BaseAppLimits.CommandsLogEntries), Live(BaseAppLimits
                .CommandsLogEntrySize), _Options.Mode,
            containment, journal, identity.DisplayName));
        services.Pipeline = pipeline;

        // Settings service: one pending model for every window and agent; the log file also follows a restored default.
        SettingsService settingsService = new(app, profiles, Settings, overrides, rules, targets, hub);
        services.Settings = settingsService;
        services.Profiles = profiles;
        if (log is not null)
        {
            settingsService.Applied += (_, args) =>
            {
                if (args.ChangedSettings.Contains(BaseSettings.LogFileEnabled, StringComparer.Ordinal))
                {
                    log.Enabled = _LogEnabled(app);
                }
            };
        }

        // UI: the start page and the default dashboard are checked, the base parts join the store, the store freezes,
        // and the
        // state file restores the open page, the dashboard, the details shares, and the application parts (in a window
        // mode only).
        if (!pluginsEnabled)
        {
            Pages.Hide(BasePages.PluginsId);
        }

        if (!Pages.TryFreeze(out string? uiProblem))
        {
            return await _RefuseAsync(uiProblem, jobs, log, app, profiles, gate, journal, 1).ConfigureAwait(false);
        }

        PopupService popupService = new(UiState, Popups, Live(BaseAppLimits.UiPopupsOpen), Pages);
        popupService.Files = Files;
        popupService.FileAccess = fileAccess;
        Limit layoutImportLimit = layoutPersistence
            ? Live(BaseAppLimits.UiLayoutImportSize)
            : new LimitWriter(BaseAppLimits.UiLayoutImportSize).Limit;
        DashboardState dashboard = new(UiState, Widgets, Live(BaseAppLimits.UiWidgets), layoutImportLimit);
        DetailsSharesState details = new(UiState);
        UiState.AttachMessages(hub);
        UiState.Freeze();
        UiStateFile uiFile = new(folder, _Options.Mode, UiState, Pages, dashboard, details, Live(BaseAppLimits
            .UiStateFileSize), hub, Time, persistDashboard: layoutPersistence);
        if (layoutPersistence)
        {
            dashboard.ScheduleSave = uiFile.ScheduleSave;
        }

        details.ScheduleSave = uiFile.ScheduleSave;
        uiFile.Restore();
        Pages.Attach(hub, containment);
        CloseImpact.Attach(containment, hub);
        CloseImpact.Add(() => _RunningJobs(jobs), BaseCommandSet.Owner);
        Closing.Attach(containment);
        UiRuntime ui = new(UiState, Pages, popupService, dashboard, uiFile, details);
        services.Ui = ui;

        // A removed open page: every window goes to the start page through ui.navigate (one command, so every window
        // hears it).
        Pages.PagesChanged += (_, _) => _ReturnToStart(Pages, pipeline, hub);

        // Status fields of the base: an application field of the same name refuses the start.
        try
        {
            Status.AddField("licenses.state", () => gate.State, BaseCommandSet.Owner);
            Status.AddField("licenses.hash", () => LicenseHash.Short(gate.Hash), BaseCommandSet.Owner);
            if (pluginsEnabled)
            {
                Status.AddField("plugins.settled", () => plugins.AllSettled, BaseCommandSet.Owner);
            }

            Status.AddField("profile.active", () => profiles.Active, BaseCommandSet.Owner);
        }
        catch (ArgumentException exception)
        {
            return await _RefuseAsync(exception.Message, jobs, log, app, profiles, gate, journal, 1).ConfigureAwait(
                false);
        }

        CoreParts parts = new(identity, _Options.Mode, Time, folder, layout, app, overrides, hub, log, Texts, jobs,
            Status, services,
            new CoreRuntime(targets, pipeline, gate, loader, scan, plugins, containment, journal, settingsService,
                profiles, ui, CloseImpact,
                Closing));
        composed.Value = parts;
        CoreComposition composition = new(parts);

        // The answer commands of popups run on their own loop from now on (stopped in the shutdown).
        popupService.StartAnswers(pipeline, hub);

        // The application's run-time hook: its handlers reach the jobs, the messages, and the settings of this run. A
        // throwing
        // handler is a bug of the application: the start is refused with exit 1 and its message.
        try
        {
            Composed?.Invoke(composition);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await composition.DisposeAsync().ConfigureAwait(false);
            return new CoreStartResult(null, 1, Invariant($"A Composed handler of the application failed: {SafeExceptionText.Message(exception)}"));
        }

        return new CoreStartResult(composition, 0, null);
    }

    /// <summary>Releases what a refused start created and answers the exit code with the problem.</summary>
    /// <param name="problem">The full sentence for the person.</param>
    /// <param name="jobs">The job manager.</param>
    /// <param name="log">The log file, or null.</param>
    /// <param name="app">The application settings.</param>
    /// <param name="profiles">The profile service once the profile opened, else null; released like at
    /// shutdown.</param>
    /// <param name="gate">The gate, or null.</param>
    /// <param name="journal">The journal, or null.</param>
    /// <param name="exitCode">1, or 2 for a usage error.</param>
    /// <returns>The refused result.</returns>
    private static async ValueTask<CoreStartResult> _RefuseAsync(string problem, JobManager jobs, LogFile? log,
        SettingsManager app,
        ProfileService? profiles, LicenseGate? gate, CommandJournal? journal, int exitCode)
    {
        gate?.Dispose();
        if (journal is not null)
        {
            await journal.DisposeAsync().ConfigureAwait(false);
        }

        await jobs.DisposeAsync().ConfigureAwait(false);
        if (log is not null)
        {
            await log.DisposeAsync().ConfigureAwait(false);
        }

        profiles?.Dispose();
        app.Dispose();
        return new CoreStartResult(null, exitCode, problem);
    }

    /// <summary>The close-impact line of the running jobs.</summary>
    /// <param name="jobs">The job manager.</param>
    /// <returns>One line, or none.</returns>
    private static IReadOnlyList<CloseImpactLine> _RunningJobs(JobManager jobs)
    {
        int running = jobs.Read().Count(static job => job.State is JobState.Running or JobState.Pending);
        if (running == 0)
        {
            return [];
        }

        string text = running == 1
            ? "1 running job will be stopped."
            : Invariant($"{running} running jobs will be stopped.");
        return [new CloseImpactLine("Jobs", text)];
    }

    /// <summary>Opens the start page when the open page was removed.</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="hub">The hub.</param>
    private static void _ReturnToStart(PageRegistry pages, CommandPipeline pipeline, MessageHub hub)
    {
        string open = pages.OpenPage.Value.Id;
        if (pages.TryGetVisible(open, out _))
        {
            return;
        }

        // Fire and forget on purpose: the event is raised by the remover, which must not wait for queue app. The
        // message follows
        // the answer, so it never claims a start page that the command could not open (the closed license gate refuses
        // it).
        // The flow of the remover's execution context is suppressed: a remover that is itself a command on queue app
        // (for example
        // sample.page.remove) would otherwise hand its queue marker to the navigate, which the pipeline then refuses as
        // a call that
        // waits for itself. Without the flow the navigate simply queues behind the remover.
        string start = pages.StartPage;
        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(() => _ReturnToStartAsync(start, open, pipeline, hub));
        }
    }

    /// <summary>Runs <c>ui.navigate</c> to the start page and says what happened.</summary>
    /// <param name="start">The start page.</param>
    /// <param name="removed">The removed page.</param>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="hub">The hub.</param>
    /// <returns>A task that completes after the message.</returns>
    private static async Task _ReturnToStartAsync(string start, string removed, CommandPipeline pipeline,
        MessageHub hub)
    {
        CommandResult<PageRef> result = await pipeline.RunAsync(UiCommands.Navigate, new NavigateParameters(start),
            CommandOrigin.Ui, _NoOptions,
            CancellationToken.None).ConfigureAwait(false);
        if (result.IsOk)
        {
            hub.Emit(MessageType.Info, "ui", Invariant($"The page {removed} was removed; the start page is shown."));
            return;
        }

        hub.Emit(MessageType.Warning, "ui", Invariant($"The page {removed} was removed; the start page cannot be shown: {result.Error.Message}"));
    }

    /// <summary>The default call options.</summary>
    private static readonly CommandCallOptions _NoOptions = new();

    /// <summary>The first run override no open scope holds, as the sentence of <c>settings.set</c>; null when every key
    /// is known
    /// or may belong to a plugin that is not loaded yet.</summary>
    /// <param name="overrides">The run overrides.</param>
    /// <param name="app">The application settings.</param>
    /// <param name="profile">The active profile's settings.</param>
    /// <param name="instanceKeys">The keys of the instance scopes (applied when an instance starts).</param>
    /// <param name="pluginsAdmitted">Whether plugins wait for their load.</param>
    /// <returns>The refusal, or null.</returns>
    private static string? _UnknownOverride(RunOverrides overrides, SettingsManager app, SettingsManager profile,
        HashSet<string> instanceKeys,
        bool pluginsAdmitted)
    {
        foreach (RunOverride item in overrides.Unapplied)
        {
            if (instanceKeys.Contains(item.Key))
            {
                continue;
            }

            // A key whose first word no setting uses may be a plugin's; it is checked after the load.
            int dot = item.Key.IndexOf('.', StringComparison.Ordinal);
            string word = dot > 0
                ? item.Key[..(dot + 1)]
                : item.Key;
            bool knownWord = app.AllSettings.Any(setting => setting.Name.StartsWith(word, StringComparison.Ordinal))
                || profile.AllSettings.Any(setting => setting.Name.StartsWith(word, StringComparison.Ordinal));
            if (pluginsAdmitted && !knownWord)
            {
                continue;
            }

            return SettingsService.UnknownKey(item.Key, _BestSimilar(item.Key, word, app.FindSimilar(item.Key, 1),
                profile.FindSimilar(item.Key, 1)));
        }

        return null;
    }

    /// <summary>Picks the closer of the best application suggestion and the best profile suggestion of an unknown
    /// key.</summary>
    /// <param name="key">The unknown key.</param>
    /// <param name="word">The key's first word with its dot.</param>
    /// <param name="app">The best application suggestion, or none.</param>
    /// <param name="profile">The best profile suggestion, or none.</param>
    /// <returns>At most one suggestion.</returns>
    /// <remarks>Each manager ranks only its own keys, so the two winners are compared here: a suggestion that starts
    /// with the key
    /// beats one that does not (<c>ui.scal</c> → the profile's <c>ui.scale</c>, not an application key that only looks
    /// alike), then
    /// one with the key's first word; otherwise the application's wins.</remarks>
    private static IReadOnlyList<string> _BestSimilar(string key, string word, IReadOnlyList<string> app,
        IReadOnlyList<string> profile)
    {
        if (app.Count == 0 || profile.Count == 0)
        {
            return app.Count > 0
                ? app
                : profile;
        }

        int appRank = _SimilarRank(key, word, app[0]);
        int profileRank = _SimilarRank(key, word, profile[0]);
        return profileRank < appRank
            ? profile
            : app;
    }

    /// <summary>The rank of one suggestion: 0 starts with the key, 1 shares its first word, 2 otherwise.</summary>
    /// <param name="key">The unknown key.</param>
    /// <param name="word">The key's first word with its dot.</param>
    /// <param name="candidate">The suggestion.</param>
    /// <returns>The rank; lower is closer.</returns>
    private static int _SimilarRank(string key, string word, string candidate)
    {
        if (candidate.StartsWith(key, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        return candidate.StartsWith(word, StringComparison.Ordinal)
            ? 1
            : 2;
    }

    /// <summary>Reads the application's embedded license inventory, bounded by <c>licenses.inventorySize</c>.</summary>
    /// <param name="ceiling">Live <c>licenses.inventorySize</c>.</param>
    /// <param name="inventory">The inventory; empty when broken.</param>
    /// <returns>Why the inventory is unusable, or null.</returns>
    /// <remarks>Security: the embedded inventory is read bounded. Threat: a damaged resource exhausts memory at start.
    /// Rejected:
    /// reading the whole resource. Residual risk: a non-seekable stream is read up to the ceiling.</remarks>
    private string? _ReadInventory(Limit ceiling, out LicenseInventory inventory)
    {
        inventory = LicenseInventory.Empty;
        using Stream? stream = ApplicationInventory();
        if (stream is null)
        {
            return Invariant($"The application carries no {LicenseInventory.ResourceName}; it was built without NetworkInspector.Licensing.Build.");
        }

        try
        {
            if (stream.CanSeek && stream.Length > ceiling.Ceiling)
            {
                return BaseAppLimits.HitMessage(ceiling, Invariant(
                    $"The license inventory is {ceiling.Definition.Format(LimitValue.Of(stream.Length))}"));
            }

            if (!LicenseInventory.TryRead(stream, ceiling.Ceiling, out LicenseInventory? read, out string? problem))
            {
                return problem;
            }

            inventory = read;
            return null;
        }
        catch (IOException exception)
        {
            return Invariant($"The license inventory cannot be read: {exception.Message}");
        }
    }

    /// <summary>The value of <c>log.fileEnabled</c>.</summary>
    /// <param name="app">The application settings manager.</param>
    /// <returns>Whether the log file writes; the default (on) when the setting cannot be read.</returns>
    private static bool _LogEnabled(SettingsManager app) => app.GetBoolSetting(BaseSettings.LogFileEnabled) != false;

    #endregion
}
