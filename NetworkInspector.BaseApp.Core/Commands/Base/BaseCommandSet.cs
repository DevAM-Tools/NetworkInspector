// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>
/// What the handlers of the base command families read: the parts of the composition, plus the pipeline and the plugin
/// seam,
/// which are bound once after the registry is frozen. Thread-safe: the bound members are published with
/// compare-exchange.
/// </summary>
/// <param name="identity">Who the application is.</param>
/// <param name="mode">How it runs.</param>
/// <param name="messages">The message hub.</param>
/// <param name="jobs">The job manager.</param>
/// <param name="texts">The text registry.</param>
/// <param name="status">The status fields.</param>
/// <param name="registry">The command registry.</param>
/// <param name="paging">The pager of the list reads.</param>
/// <param name="jobTextLength">The live <c>jobs.textLength</c>: the longest job text an answer carries.</param>
/// <param name="filterPatternSize">The live <c>ui.filterPatternSize</c>: the longest filter pattern an agent read
/// accepts.</param>
internal sealed class BaseServices(ApplicationIdentity identity, StartMode mode, MessageHub messages, JobManager jobs,
    TextRegistry texts,
    StatusRegistry status, CommandRegistry registry, ReadPaging paging, Limit jobTextLength, Limit filterPatternSize)
{
    /// <summary>The pipeline, once bound.</summary>
    private CommandPipeline? _Pipeline;

    /// <summary>The plugin seam, once bound.</summary>
    private PluginContainment? _Containment;

    /// <summary>The license gate, once bound.</summary>
    private LicenseGate? _Gate;

    /// <summary>The plugin host, once bound.</summary>
    private PluginHost? _Plugins;

    /// <summary>The settings service, once bound.</summary>
    private SettingsService? _Settings;

    /// <summary>The profile service, once bound.</summary>
    private ProfileService? _Profiles;

    /// <summary>The UI parts, once bound.</summary>
    private UiRuntime? _Ui;

    /// <summary>The target instances, once bound.</summary>
    private TargetRegistry? _Targets;

    /// <summary>The actions and subject kinds, once bound.</summary>
    private ActionRegistry? _Actions;

    /// <summary>The command registry.</summary>
    internal CommandRegistry Registry { get; } = registry;

    /// <summary>The pager of the list reads (agent.pageRows, agent.pageDataSize, tamper-proof cursors).</summary>
    internal ReadPaging Paging { get; } = paging;

    /// <summary>The live <c>jobs.textLength</c> (<see cref="BaseAppLimits.JobsTextLength"/>): the job answers cut a
    /// longer status text or
    /// failure reason to it.</summary>
    internal Limit JobTextLength { get; } = jobTextLength;

    /// <summary>The live <c>ui.filterPatternSize</c> (<see cref="BaseAppLimits.UiFilterPatternSize"/>): the list reads
    /// refuse a longer
    /// filter pattern (<see cref="TextMatcher.TryCreate"/>).</summary>
    internal Limit FilterPatternSize { get; } = filterPatternSize;

    /// <summary>The license gate.</summary>
    /// <exception cref="InvalidOperationException">Read before it was bound; set twice.</exception>
    internal LicenseGate Gate
    {
        get => _Bound(Volatile.Read(ref _Gate), "license gate");
        set => _BindOnce(ref _Gate, value, "license gate");
    }

    /// <summary>The plugin host.</summary>
    /// <exception cref="InvalidOperationException">Read before it was bound; set twice.</exception>
    internal PluginHost Plugins
    {
        get => _Bound(Volatile.Read(ref _Plugins), "plugin host");
        set => _BindOnce(ref _Plugins, value, "plugin host");
    }

    /// <summary>The settings service.</summary>
    /// <exception cref="InvalidOperationException">Read before it was bound; set twice.</exception>
    internal SettingsService Settings
    {
        get => _Bound(Volatile.Read(ref _Settings), "settings service");
        set => _BindOnce(ref _Settings, value, "settings service");
    }

    /// <summary>The profile service.</summary>
    /// <exception cref="InvalidOperationException">Read before it was bound; set twice.</exception>
    internal ProfileService Profiles
    {
        get => _Bound(Volatile.Read(ref _Profiles), "profile service");
        set => _BindOnce(ref _Profiles, value, "profile service");
    }

    /// <summary>The UI parts: state, pages, popups, dashboard, state file.</summary>
    /// <exception cref="InvalidOperationException">Read before it was bound; set twice.</exception>
    internal UiRuntime Ui
    {
        get => _Bound(Volatile.Read(ref _Ui), "UI");
        set => _BindOnce(ref _Ui, value, "UI");
    }

    /// <summary>The agent file access rule when <see cref="Ui"/> is bound (every composed run), or null in bare
    /// pipeline harnesses.</summary>
    internal AgentFileAccess? FilesOrNull => Volatile.Read(ref _Ui)?.Popups.Files;

    /// <summary>The target instances with their faces; built after the registry is frozen, because it needs the target
    /// kinds.</summary>
    /// <exception cref="InvalidOperationException">Read before it was bound; set twice.</exception>
    internal TargetRegistry Targets
    {
        get => _Bound(Volatile.Read(ref _Targets), "target registry");
        set => _BindOnce(ref _Targets, value, "target registry");
    }

    /// <summary>The actions and subject kinds; bound after the registry is frozen, because the freeze of the actions
    /// needs the
    /// commands and the target kinds.</summary>
    /// <exception cref="InvalidOperationException">Read before it was bound; set twice.</exception>
    internal ActionRegistry Actions
    {
        get => _Bound(Volatile.Read(ref _Actions), "action registry");
        set => _BindOnce(ref _Actions, value, "action registry");
    }

    /// <summary>A bound member, or a composition bug.</summary>
    /// <typeparam name="T">The member type.</typeparam>
    /// <param name="value">The value read.</param>
    /// <param name="what">The member, for the exception.</param>
    /// <returns>The value.</returns>
    private static T _Bound<T>(T? value, string what)
        where T : class
    {
        if (value is null)
        {
            throw new InvalidOperationException(Invariant($"The base commands are not bound to a {what}."));
        }

        return value;
    }

    /// <summary>Who the application is.</summary>
    internal ApplicationIdentity Identity { get; } = identity;

    /// <summary>How it runs.</summary>
    internal StartMode Mode { get; } = mode;

    /// <summary>The message hub.</summary>
    internal MessageHub Messages { get; } = messages;

    /// <summary>The job manager.</summary>
    internal JobManager Jobs { get; } = jobs;

    /// <summary>The text registry.</summary>
    internal TextRegistry Texts { get; } = texts;

    /// <summary>The status fields.</summary>
    internal StatusRegistry Status { get; } = status;

    /// <summary>The pipeline the commands run through.</summary>
    /// <exception cref="InvalidOperationException">Read before it was bound (a command can only run through a bound
    /// pipeline, so
    /// this is a composition bug); set twice.</exception>
    internal CommandPipeline Pipeline
    {
        get
        {
            CommandPipeline? pipeline = Volatile.Read(ref _Pipeline);
            if (pipeline is null)
            {
                throw new InvalidOperationException("The base commands are not bound to a pipeline.");
            }

            return pipeline;
        }

        set => _BindOnce(ref _Pipeline, value, "pipeline");
    }

    /// <summary>The plugin seam that bounds plugin status fields.</summary>
    /// <exception cref="InvalidOperationException">Read before it was bound; set twice.</exception>
    internal PluginContainment Containment
    {
        get
        {
            PluginContainment? containment = Volatile.Read(ref _Containment);
            if (containment is null)
            {
                throw new InvalidOperationException("The base commands are not bound to a plugin containment.");
            }

            return containment;
        }

        set => _BindOnce(ref _Containment, value, "plugin containment");
    }

    /// <summary>Publishes a member once.</summary>
    /// <typeparam name="T">The member type.</typeparam>
    /// <param name="field">The field.</param>
    /// <param name="value">The value.</param>
    /// <param name="what">The member, for the exception.</param>
    private static void _BindOnce<T>(ref T? field, T value, string what)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(value);
        if (Interlocked.CompareExchange(ref field, value, null) is not null)
        {
            throw new InvalidOperationException(Invariant($"The base commands are bound to a {what} already."));
        }
    }
}

/// <summary>
/// Registers every base command family of the core with owner <c>Base</c>; the one home of the base command set.
/// </summary>
internal static class BaseCommandSet
{
    /// <summary>The owner text of every base command.</summary>
    internal const string Owner = "Base";

    /// <summary>Registers the families of the core: messages, jobs, catalog, journal, application status, texts,
    /// licenses, optional plugins, settings, profiles, instances, actions, UI, popups, dashboard, widgets.</summary>
    /// <param name="registry">The registry, not frozen yet.</param>
    /// <param name="services">What the handlers read.</param>
    /// <param name="plugins">Whether plugins are enabled; when <see langword="false"/>, <c>plugins.list</c> is not
    /// registered.</param>
    /// <param name="layoutPersistence">Whether dashboard layout persistence is enabled; when <see langword="false"/>,
    /// <c>dashboard.reset</c>, <c>dashboard.restoreKept</c>, <c>dashboard.export</c>, <c>dashboard.import</c>, and
    /// <c>dashboard.importUndo</c> are not registered.</param>
    /// <exception cref="ArgumentException">An application command took a base command's name.</exception>
    internal static void RegisterCore(CommandRegistry registry, BaseServices services, bool plugins = true,
        bool layoutPersistence = true)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(services);

        MessageCommandHandlers messages = new(services);
        registry.Add(MessageCommands.List, messages.ListAsync, Owner);
        registry.Add(MessageCommands.Delete, messages.DeleteAsync, Owner);
        registry.Add(MessageCommands.Clear, messages.ClearAsync, Owner);
        registry.Add(MessageCommands.MarkSeen, messages.MarkSeenAsync, Owner);

        JobCommandHandlers jobs = new(services);
        registry.Add(JobCommands.List, jobs.ListAsync, Owner);
        registry.Add(JobCommands.Read, jobs.ReadAsync, Owner);
        registry.Add(JobCommands.Cancel, jobs.CancelAsync, Owner);
        registry.Add(JobCommands.Remove, jobs.RemoveAsync, Owner);
        registry.Add(JobCommands.ClearEnded, jobs.ClearEndedAsync, Owner);

        CatalogCommandHandlers catalog = new(services);
        registry.Add(CatalogCommands.Search, catalog.SearchAsync, Owner);
        registry.Add(CatalogCommands.Describe, catalog.DescribeAsync, Owner);
        registry.Add(CatalogCommands.Log, catalog.LogAsync, Owner);

        JournalCommandHandlers journal = new(services);
        registry.Add(JournalCommands.Replay, journal.ReplayAsync, Owner);

        AppCommandHandlers app = new(services);
        registry.Add(AppCommands.Status, app.StatusAsync, Owner);

        TextCommandHandlers texts = new(services);
        registry.Add(TextCommands.Languages, texts.LanguagesAsync, Owner);
        registry.Add(TextCommands.Coverage, texts.CoverageAsync, Owner);

        LicenseCommandHandlers licenses = new(services);
        registry.Add(LicenseCommands.Read, licenses.ReadAsync, Owner);
        registry.Add(LicenseCommands.Text, licenses.TextAsync, Owner);
        registry.Add(LicenseCommands.Accept, licenses.AcceptAsync, Owner);

        if (plugins)
        {
            PluginCommandHandlers pluginHandlers = new(services);
            registry.Add(PluginCommands.List, pluginHandlers.ListAsync, Owner);
        }

        SettingsCommandHandlers settings = new(services);
        registry.Add(SettingsCommands.Read, settings.ReadAsync, Owner);
        registry.Add(SettingsCommands.Set, settings.SetAsync, Owner);
        registry.Add(SettingsCommands.Apply, settings.ApplyAsync, Owner);
        registry.Add(SettingsCommands.Discard, settings.DiscardAsync, Owner);
        registry.Add(SettingsCommands.RestoreDefault, settings.RestoreDefaultAsync, Owner);

        ProfileCommandHandlers profiles = new(services);
        registry.Add(ProfileCommands.List, profiles.ListAsync, Owner);
        registry.Add(ProfileCommands.Switch, profiles.SwitchAsync, Owner);
        registry.Add(ProfileCommands.Create, profiles.CreateAsync, Owner);
        registry.Add(ProfileCommands.Rename, profiles.RenameAsync, Owner);
        registry.Add(ProfileCommands.Delete, profiles.DeleteAsync, Owner);

        InstanceCommandHandlers instances = new(services);
        registry.Add(InstanceCommands.List, instances.ListAsync, Owner);
        registry.Add(InstanceCommands.Rename, instances.RenameAsync, Owner);
        registry.Add(InstanceCommands.SetColor, instances.SetColorAsync, Owner);

        ActionCommandHandlers actions = new(services);
        registry.Add(ActionCommands.List, actions.ListAsync, Owner);

        UiCommandHandlers ui = new(services);
        registry.Add(UiCommands.State, ui.StateAsync, Owner);
        registry.Add(UiCommands.Pages, ui.PagesAsync, Owner);
        registry.Add(UiCommands.Navigate, ui.NavigateAsync, Owner);
        registry.Add(UiCommands.SetTheme, ui.SetThemeAsync, Owner);
        registry.Add(UiCommands.SetLanguage, ui.SetLanguageAsync, Owner);
        registry.Add(UiCommands.SetScale, ui.SetScaleAsync, Owner);
        registry.Add(UiCommands.SetMenuCollapsed, ui.SetMenuCollapsedAsync, Owner);
        registry.Add(UiCommands.ResizeDetails, ui.ResizeDetailsAsync, Owner);

        PopupCommandHandlers popups = new(services);
        registry.Add(PopupCommands.Open, popups.OpenAsync, Owner);
        registry.Add(PopupCommands.Answer, popups.AnswerAsync, Owner);
        registry.Add(PopupCommands.Cancel, popups.CancelAsync, Owner);

        DashboardCommandHandlers dashboard = new(services);
        registry.Add(DashboardCommands.Read, dashboard.ReadAsync, Owner);
        registry.Add(DashboardCommands.Move, dashboard.MoveAsync, Owner);
        registry.Add(DashboardCommands.Resize, dashboard.ResizeAsync, Owner);
        registry.Add(DashboardCommands.Detach, dashboard.DetachAsync, Owner);
        registry.Add(DashboardCommands.Return, dashboard.ReturnAsync, Owner);
        if (layoutPersistence)
        {
            registry.Add(DashboardCommands.Reset, dashboard.ResetAsync, Owner);
            registry.Add(DashboardCommands.RestoreKept, dashboard.RestoreKeptAsync, Owner);
            registry.Add(DashboardCommands.Export, dashboard.ExportAsync, Owner);
            registry.Add(DashboardCommands.Import, dashboard.ImportAsync, Owner);
            registry.Add(DashboardCommands.ImportUndo, dashboard.ImportUndoAsync, Owner);
        }

        registry.Add(WidgetCommands.Create, dashboard.CreateAsync, Owner);
        registry.Add(WidgetCommands.SetState, dashboard.SetStateAsync, Owner);
        registry.Add(WidgetCommands.SetColor, dashboard.SetColorAsync, Owner);
        registry.Add(WidgetCommands.SetStatus, dashboard.SetStatusAsync, Owner);
        registry.Add(WidgetCommands.Close, dashboard.CloseAsync, Owner);
    }

    /// <summary>The refusal of an id below 1.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The refusal, or null.</returns>
    internal static CommandError? CheckId(long id) => id >= 1
        ? null
        : new CommandError(CommandErrorCode.InvalidParameters, Invariant($"The id {id} is not valid; ids start at 1."), "id");

    /// <summary>The refusal of an instance filter that is not of the form <c>kind:instance</c>.</summary>
    /// <param name="instance">The filter, or null for none.</param>
    /// <returns><c>InvalidParameters</c> naming <c>instance</c>, or null for none and for a well-formed text.</returns>
    internal static CommandError? CheckInstance(string? instance) => instance is null || TargetInstanceId.TryParse(
        instance, out _, out _)
        ? null
        : new CommandError(CommandErrorCode.InvalidParameters,
            Invariant($"The instance '{StrictParameters.Clip(instance)}' is not of the form kind:instance."), "instance");

    /// <summary>The list name of a narrowed paged read, so a cursor belongs to its narrowing.</summary>
    /// <param name="list">The list, for example <c>jobs</c>.</param>
    /// <param name="key">Every filter value of the read joined by <see cref="ListKey"/>, or null without a
    /// filter.</param>
    /// <returns><paramref name="list"/>, or <c>{list}.{hash}</c> with the per-process hash of the key.</returns>
    /// <remarks>The hash keeps the name under the 64 characters of a list name (an instance text alone may have 193);
    /// cursors live
    /// in one process only, and a collision only lets a cursor through whose position and version must still
    /// fit.</remarks>
    /// <seealso cref="ListKey"/>
    internal static string ListName(string list, string? key) => key is null
        ? list
        : Invariant($"{list}.{StringComparer.Ordinal.GetHashCode(key):x8}");

    /// <summary>The key of a narrowing for <see cref="ListName"/>: the filter values joined with the unit separator
    /// U+001F.</summary>
    /// <param name="parts">The filter values in a fixed order per list; null or empty for a filter that is not
    /// set.</param>
    /// <returns>The joined values, or null when no part is set (the read is not narrowed).</returns>
    /// <remarks>Cost: one string per call, none without a filter. The separator cannot be typed in a filter a page
    /// offers, so
    /// two narrowings differ in their key unless their values are equal.</remarks>
    internal static string? ListKey(params ReadOnlySpan<string?> parts)
    {
        bool any = false;
        foreach (string? part in parts)
        {
            any |= !string.IsNullOrEmpty(part);
        }

        return any
            ? string.Join('\u001f', parts)
            : null;
    }

    /// <summary>The filter values of an enum list as one key part: the names joined with commas, in the caller's
    /// order.</summary>
    /// <typeparam name="TEnum">The enum.</typeparam>
    /// <param name="values">The values, or null.</param>
    /// <returns>The joined names, or null for null and for an empty list.</returns>
    /// <remarks>Cost: once per read, never per row.</remarks>
    internal static string? KeyOf<TEnum>(IReadOnlyList<TEnum>? values)
        where TEnum : struct, Enum => values is { Count: > 0 }
        ? string.Join(',', values)
        : null;

    /// <summary>The display name of the instance a job or a message names, read now.</summary>
    /// <param name="targets">The target registry.</param>
    /// <param name="instance">The instance text, or null.</param>
    /// <returns>The display name, or null for none and for an instance that ended (or never existed).</returns>
    internal static string? InstanceNameOf(TargetRegistry targets, string? instance) =>
        instance is not null && TargetInstanceId.TryParse(instance, out TargetInstanceId id, out _) && targets
            .TryGetFace(id, out InstanceFace? face)
            ? face.Name
            : null;

    /// <summary>The refusal of a text above a length.</summary>
    /// <param name="text">The text.</param>
    /// <param name="maxLength">The most characters.</param>
    /// <param name="parameter">The parameter name.</param>
    /// <returns>The refusal, or null.</returns>
    internal static CommandError? CheckLength(string? text, int maxLength, string parameter) => text is null || text
        .Length <= maxLength
        ? null
        : new CommandError(CommandErrorCode.InvalidParameters,
            Invariant($"The parameter {parameter} holds {text.Length} characters; the most is {maxLength}."), parameter);

    /// <summary>The static check of the text filter of a list read: the mode name, and the display bound of the literal
    /// modes.</summary>
    /// <param name="text">The filter text, or null for none.</param>
    /// <param name="match">The mode name (<c>contains</c>, <c>startsWith</c>, <c>endsWith</c>, <c>pattern</c>), or null
    /// for
    /// Contains.</param>
    /// <returns><c>InvalidParameters</c> naming <c>match</c> with the allowed names, or naming <c>text</c> above
    /// <see cref="TextMatcher.MaxTextLength"/> in a literal mode; null otherwise.</returns>
    /// <remarks>A pattern is checked in the handler (<see cref="TryFilter"/>): its bound is a live limit, which a
    /// static check
    /// cannot read. The refusal of <c>match</c> uses the words of a refused enum value
    /// (<see cref="StrictParameters"/>).</remarks>
    internal static CommandError? CheckFilter(string? text, string? match)
    {
        if (!TextMatcher.TryParseMode(match, out TextMatchMode mode))
        {
            return _MatchRefusal();
        }

        return mode == TextMatchMode.Pattern
            ? null
            : CheckLength(text, TextMatcher.MaxTextLength, "text");
    }

    /// <summary>The matcher of the text filter of a list read, built once per read.</summary>
    /// <param name="text">The filter text, or null or empty for none.</param>
    /// <param name="match">The mode name, or null for Contains.</param>
    /// <param name="patternSize">The live <c>ui.filterPatternSize</c>.</param>
    /// <param name="matcher">The matcher; null when the read has no text filter.</param>
    /// <param name="error">When the method returns <see langword="false"/>: <c>InvalidParameters</c> naming
    /// <c>match</c> for an
    /// unknown mode, or naming <c>text</c> with the sentence of <see cref="TextMatcher.TryCreate"/>.</param>
    /// <returns><see langword="true"/> when the read may run.</returns>
    internal static bool TryFilter(string? text, string? match, Limit patternSize, out TextMatcher? matcher,
        [NotNullWhen(false)] out CommandError? error)
    {
        matcher = null;
        error = null;
        if (!TextMatcher.TryParseMode(match, out TextMatchMode mode))
        {
            error = _MatchRefusal();
            return false;
        }

        // No text, no filter: the read skips the matcher instead of matching every entry against an empty text.
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        if (!TextMatcher.TryCreate(text, mode, patternSize, out matcher, out string? problem))
        {
            error = new CommandError(CommandErrorCode.InvalidParameters, problem, "text");
            return false;
        }

        return true;
    }

    /// <summary>The key part of the filter mode for <see cref="ListKey"/>, so a cursor of one mode is refused in
    /// another.</summary>
    /// <param name="matcher">The matcher of the read, or null without a text filter.</param>
    /// <returns>The mode name, or null without a matcher and for Contains (the default, the same key as an omitted
    /// mode).</returns>
    internal static string? MatchKey(TextMatcher? matcher) => matcher is null || matcher.Mode == TextMatchMode.Contains
        ? null
        : TextMatcher.NameOf(matcher.Mode);

    /// <summary>The refusal of an unknown filter mode.</summary>
    /// <returns><c>InvalidParameters</c> naming <c>match</c> and the four names.</returns>
    private static CommandError _MatchRefusal() =>
        new(CommandErrorCode.InvalidParameters, Invariant($"Parameter 'match' expects one of: {TextMatcher.ModeNames}."), "match");
}
