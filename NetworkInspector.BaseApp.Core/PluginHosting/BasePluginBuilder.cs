// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.PluginHosting;

/// <summary>
/// The base part of every application's plugin builder: stages the plugin's contributions and publishes them only in
/// <see cref="Commit"/> (all or nothing). It is the only door through which plugin-supplied delegates reach the core,
/// so it marks
/// every one of them for the containment where it takes it. Not thread-safe: the loader calls one plugin's builder from
/// one thread.
/// </summary>
/// <remarks>
/// Delegates a plugin supplies, where they run, and their guard (Sync: the guard rows of docs/plugins/guide.md § 10):
/// <list type="bullet">
/// <item>
/// command handler (<see cref="AddCommand{TParameters, TResult}"/>): pipeline consumer, <c>RunTaskAsync</c> bounded by
/// <c>plugins.callTimeout</c>; a fault answers <c>Failed</c> and the queue goes on.</item>
/// <item>
/// command validator (<c>CommandDefinition.Validate</c>): pipeline before the queue, <c>RunAsync</c>; <c>Failed</c>.
/// </item>
/// <item>
/// status field reader (<see cref="AddStatusField{T}"/>): <c>StatusRegistry.ReadAsync</c>, side by side, one busy flag
/// per
/// field; the field shows a problem.</item>
/// <item>
/// settings registration (<see cref="AddSettings"/>): on a scratch manager when staged (to record its groups; a throw
/// is recorded,
/// never raised) and at commit (a throw refuses the commit), then on each manager of the scope (a profile switch, a new
/// instance); a
/// throw there disables the plugin. Not bounded in time.</item>
/// <item>
/// settings applied handler (<c>IPluginContext.SettingsApplied</c>): <c>RunAsync</c>, fire and forget; one Error per
/// fault.
/// </item>
/// <item>
/// page availability (<see cref="AddPage"/>): <c>TryRead</c> on the caller's thread (exceptions only); the page is not
/// available with a reason.</item>
/// <item>
/// popup answer check (<see cref="AddPopupType"/>): <c>TryRead</c> on the handler thread (exceptions only); the answer
/// answers <c>Failed</c> and the popup stays open.</item>
/// <item>
/// close-impact provider (<see cref="AddCloseImpact"/>): <c>RunAsync</c> side by side; left out of the list.
/// </item>
/// <item>
/// closing work (<see cref="AddClosingWork"/>): first in the shutdown, one piece after another on a pool thread,
/// bounded by
/// <c>app.closingWait</c> (<see cref="ClosingWorkRegistry"/>); an overrun is one Warning, a throw one Error, the
/// shutdown goes on; a
/// disabled plugin's work is left out.</item>
/// <item>
/// action parameters and check (<see cref="AddAction"/>): <c>TryRead</c> on the caller's thread when the actions of a
/// subject
/// are read (exceptions only); the action is left out, reported once.</item>
/// </list>
/// A delegate that is not in this list does not exist in the API; a later member that adds one adds its row and its
/// guard in the
/// same change.
/// </remarks>
/// <seealso cref="PluginKindRegistry"/>
public abstract class BasePluginBuilder : IPluginBuilderStage
{
    #region State

    /// <summary>What the core gave this plugin and kind.</summary>
    private readonly CoreBuilderAccess _Core;

    /// <summary>The unique plugin name: the key of every containment decision (never the display name).</summary>
    private readonly string _PluginName;

    /// <summary>The staged commands.</summary>
    private readonly List<RegisteredCommand> _Commands = [];

    /// <summary>The staged text registrations, run in order at commit.</summary>
    private readonly List<Action<TextRegistry>> _Texts = [];

    /// <summary>The staged status fields: name and registration.</summary>
    private readonly List<(string Name, Action<StatusRegistry> Add)> _Fields = [];

    /// <summary>The staged settings declarations: scope kind and registration.</summary>
    private readonly List<(SettingScopeId Scope, Action<SettingsRegistrar> Register)> _Settings = [];

    /// <summary>The staged pages.</summary>
    private readonly List<PageDeclaration> _Pages = [];

    /// <summary>The staged popup types.</summary>
    private readonly List<PopupType> _Popups = [];

    /// <summary>The staged widget types.</summary>
    private readonly List<WidgetType> _Widgets = [];

    /// <summary>The staged close-impact providers.</summary>
    private readonly List<Func<IReadOnlyList<CloseImpactLine>>> _CloseImpacts = [];

    /// <summary>The staged closing work in registration order: name and work.</summary>
    private readonly List<(string Name, Func<CancellationToken, Task> Work)> _ClosingWork = [];

    /// <summary>The staged subject kinds, owner the plugin's UI name.</summary>
    private readonly List<SubjectKindEntry> _SubjectKinds = [];

    /// <summary>The staged actions in definition order, owner the plugin's UI name.</summary>
    private readonly List<ActionEntry> _Actions = [];

    /// <summary>The English text sets this plugin staged with <see cref="AddTexts{TTexts}"/>, so a
    /// <see cref="LocalText"/> of its own sets
    /// has an English text at record time (the sets reach the application's registry only at commit); null until the
    /// first set.</summary>
    private TextRegistry? _StagedEnglish;

    /// <summary>Set after commit or discard.</summary>
    private bool _Sealed;

    /// <summary>Set after a successful commit; a later discard withdraws.</summary>
    private bool _Committed;

    /// <summary>Creates the builder of one plugin and kind.</summary>
    /// <param name="plugin">The plugin.</param>
    /// <param name="core">What the core gives the builder.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    protected BasePluginBuilder(PluginIdentity plugin, CoreBuilderAccess core)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        ArgumentNullException.ThrowIfNull(core);
        Plugin = plugin;
        _Core = core;
        _PluginName = plugin.Name;
        Messages = new PluginMessageSink(core.Parts.Messages, Invariant($"plugin {plugin.UiName}"));
        Commands = new PluginCommandRunner(core.Parts.Services);
    }

    /// <summary>The plugin this builder configures.</summary>
    public PluginIdentity Plugin { get; }

    /// <summary>The message hub; every message carries the source <c>plugin {UiName}</c>.</summary>
    public IMessageSink Messages { get; }

    /// <summary>Runs commands with origin <see cref="CommandOrigin.Plugin"/>, whatever origin the caller
    /// passes.</summary>
    public ICommandRunner Commands { get; }

    /// <summary>The background jobs of the application.</summary>
    public JobManager Jobs => _Core.Parts.Jobs;

    /// <summary>The agent file rule: a plugin command that reads or writes a path an agent gave checks it here
    /// first.</summary>
    public AgentFileAccess Files => _Core.Parts.Runtime.Ui.Popups.Files!;

    #endregion

    #region Add

    /// <summary>Stages a command whose handler and validator run through the plugin containment (a pool thread bounded
    /// by
    /// <c>plugins.callTimeout</c>; a throwing or hanging handler answers <c>Failed</c> and its queue goes
    /// on).</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="definition">The declaration.</param>
    /// <param name="handler">The handler.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">The name is taken, or a destructive command offers no dry run; the
    /// loader fails
    /// the plugin.</exception>
    public void AddCommand<TParameters, TResult>(CommandDefinition<TParameters, TResult> definition,
        CommandHandler<TParameters, TResult> handler)
        where TParameters : class
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(handler);
        _ThrowIfSealed();
        string name = definition.Name;
        if (_Core.Parts.Services.Registry.TryGet(name, out RegisteredCommand? existing))
        {
            throw new InvalidOperationException(Invariant($"The command {name} of {Plugin.UiName} is registered already by {existing.Owner}."));
        }

        if (_Commands.Exists(command => string.Equals(command.Definition.Name, name, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(Invariant($"The command {name} is added twice by {Plugin.UiName}."));
        }

        if (definition.Kind == CommandKind.Destructive && !definition.SupportsDryRun)
        {
            throw new InvalidOperationException(Invariant($"The destructive command {name} offers no dry run; declare supportsDryRun and handle CommandContext.DryRun."));
        }

        // Security: the command carries the unique plugin name, so the pipeline runs its handler and validator through
        // the
        // containment. Threat: a hanging or throwing plugin handler would block its queue or reach the answer.
        // Rejected: the owner
        // text as the key (a display name may repeat). Residual risk: process-ending faults (see the plugin-in-process
        // decision).
        _Commands.Add(RegisteredCommand.ForPlugin(definition, handler, Plugin.UiName, _PluginName));
        _Core.Recorder.Record(new ContributionKind("command"), name, definition.Description);
    }

    /// <summary>Stages the English texts of a text set.</summary>
    /// <typeparam name="TTexts">The text set type.</typeparam>
    /// <param name="english">The English set.</param>
    /// <exception cref="ArgumentNullException"><paramref name="english"/> is null.</exception>
    public void AddTexts<TTexts>(TTexts english)
        where TTexts : TextSet
    {
        ArgumentNullException.ThrowIfNull(english);
        _ThrowIfSealed();
        string owner = Plugin.UiName;
        _Texts.Add(texts => texts.Add(english, owner));

        // The staged copy answers the English text of the plugin's own LocalText titles until the commit publishes the
        // set. A
        // translation passed as the English set is left to the commit, which refuses it as before (the copy would throw
        // now).
        if (english.GetType() == typeof(TTexts))
        {
            _StagedEnglish ??= new();
            _StagedEnglish.Add(english, owner);
        }

        _Core.Recorder.Record(new ContributionKind("texts"), typeof(TTexts).Name, Invariant($"English texts of {typeof(TTexts).Name}"));
    }

    /// <summary>Stages a translation of a text set.</summary>
    /// <typeparam name="TTexts">The English text set type.</typeparam>
    /// <param name="languageCode">The language code.</param>
    /// <param name="translation">The translation.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public void AddTranslation<TTexts>(string languageCode, TTexts translation)
        where TTexts : TextSet
    {
        ArgumentNullException.ThrowIfNull(languageCode);
        ArgumentNullException.ThrowIfNull(translation);
        _ThrowIfSealed();
        string owner = Plugin.UiName;
        _Texts.Add(texts => texts.AddTranslation(languageCode, translation, owner));
        _Core.Recorder.Record(new ContributionKind("texts"), Invariant($"{typeof(TTexts).Name}.{languageCode}"),
            Invariant($"{languageCode} texts of {typeof(TTexts).Name}"));
    }

    /// <summary>Stages a status field whose reader runs bounded and side by side with the other plugin readers; a field
    /// that throws
    /// or hangs shows as not available and counts as a fault of this plugin.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="name">The field name: dot-separated camel-case words.</param>
    /// <param name="read">The reader.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">The name breaks the rule or is staged twice.</exception>
    public void AddStatusField<T>(string name, Func<T> read)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(read);
        _ThrowIfSealed();
        if (!StatusRegistry.IsValidName(name) || _Fields.Exists(field => string.Equals(field.Name, name,
            StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(Invariant($"The status field name '{StrictParameters.Clip(name)}' of {Plugin.UiName} is invalid or added twice."));
        }

        // Security: a plugin field; StatusRegistry.ReadAsync reads it through the containment (bounded, not restarted
        // while busy).
        string owner = Plugin.UiName;
        string plugin = _PluginName;
        _Fields.Add((name, status => status.AddPluginField(name, read, owner, plugin)));

        // A status field declares no label or description of its own; the description names where it shows and its
        // value type.
        _Core.Recorder.Record(new ContributionKind("status"), name, Invariant($"Status value reported by app.status (type {typeof(T).Name})"));
    }

    /// <summary>Stages settings of one scope kind; the commit checks them on a scratch manager first, so a throw or a
    /// key or group
    /// that exists already refuses the whole commit.</summary>
    /// <param name="scope"><see cref="SettingScopeId.Application"/>, <see cref="SettingScopeId.Profile"/>, or a scope
    /// kind of the
    /// application.</param>
    /// <param name="register">Registers the plugin's own group and settings; runs once per manager of the
    /// scope.</param>
    /// <exception cref="ArgumentNullException"><paramref name="register"/> is null.</exception>
    public void AddSettings(SettingScopeId scope, Action<SettingsRegistrar> register)
    {
        ArgumentNullException.ThrowIfNull(register);
        _ThrowIfSealed();
        _Settings.Add((scope, register));
        _RecordSettingsGroups(scope, register);
    }

    /// <summary>Records one <c>settings</c> contribution per group the registration declares: the group's name and how
    /// many
    /// settings it holds (<c>1 setting</c>, <c>3 settings</c>).</summary>
    /// <param name="scope">The scope kind, the name of the settings outside a group of their own.</param>
    /// <param name="register">The plugin's registration.</param>
    /// <remarks>Runs the registration once on a scratch manager, as the commit check does (the declaration is built to
    /// run once per
    /// manager). The default group is recorded only when it holds a setting, under the scope's name. A registration
    /// that throws is
    /// recorded as one entry with the error; the commit check runs it again and refuses the commit with its sentence,
    /// as before.</remarks>
    private void _RecordSettingsGroups(SettingScopeId scope, Action<SettingsRegistrar> register)
    {
        ContributionKind kind = new("settings");
        using SettingsManager scratch = new();
        try
        {
            register(new SettingsRegistrar(scratch));
        }
        catch (Exception exception)
        {
            // Plugin code: any exception is the plugin's. Recording must not change the outcome, so the commit check
            // stays the one
            // place that refuses the declaration (SettingsService.CheckLate catches the same way).
            _Core.Recorder.Record(kind, scope.ToString(), Invariant($"Settings that cannot be registered: {SafeExceptionText.Message(exception)}"));
            return;
        }

        foreach (string group in scratch.AllGroups)
        {
            int count = scratch.GetSettingsInGroup(group).Count;
            string description = count == 1
                ? "1 setting"
                : Invariant($"{count} settings");
            if (group.Length > 0)
            {
                _Core.Recorder.Record(kind, group, description);
            }
            else if (count > 0)
            {
                _Core.Recorder.Record(kind, scope.ToString(), Invariant($"{description} outside a group of their own"));
            }
        }
    }

    /// <summary>Stages a page; at commit its owner becomes the unique plugin name and its availability runs
    /// contained.</summary>
    /// <param name="page">The declaration.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    public void AddPage(PageDeclaration page)
    {
        ArgumentNullException.ThrowIfNull(page);
        _ThrowIfSealed();
        _Pages.Add(page);
        _Core.Recorder.Record(new ContributionKind("page"), page.Id, EnglishText(page.Title, "A page without an English title"));
    }

    /// <summary>Stages a popup type; at commit its answer check is bound to the containment.</summary>
    /// <param name="popup">The popup type.</param>
    /// <exception cref="ArgumentNullException"><paramref name="popup"/> is null.</exception>
    public void AddPopupType(PopupType popup)
    {
        ArgumentNullException.ThrowIfNull(popup);
        _ThrowIfSealed();
        _Popups.Add(popup);
        _Core.Recorder.Record(new ContributionKind("popup"), popup.Id, EnglishText(popup.Title, "A popup without an English title"));
    }

    /// <summary>Stages a widget type (data only: its default state was written once when it was created).</summary>
    /// <param name="widget">The widget type.</param>
    /// <exception cref="ArgumentNullException"><paramref name="widget"/> is null.</exception>
    public void AddWidgetType(WidgetType widget)
    {
        ArgumentNullException.ThrowIfNull(widget);
        _ThrowIfSealed();
        _Widgets.Add(widget);
        _Core.Recorder.Record(new ContributionKind("widget"), widget.Id, EnglishText(widget.Title, "A widget without an English title"));
    }

    /// <summary>Stages a close-impact provider; it runs bounded through the containment when the application
    /// closes.</summary>
    /// <param name="lines">The provider.</param>
    /// <exception cref="ArgumentNullException"><paramref name="lines"/> is null.</exception>
    public void AddCloseImpact(Func<IReadOnlyList<CloseImpactLine>> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        _ThrowIfSealed();
        _CloseImpacts.Add(lines);

        // The provider runs only when the application closes, so the description says what its lines are for, not what
        // they say.
        _Core.Recorder.Record(new ContributionKind("closeimpact"), Invariant($"closeimpact{_CloseImpacts.Count}"),
            "Lines that say what closing the application would end");
    }

    /// <summary>Stages closing work: it runs first when the application ends, on every exit, after the application's
    /// own closing work
    /// and one piece after another, while the jobs, the settings, and the UI state are still usable.</summary>
    /// <param name="name">The name in log lines and in the line of a forced end: 1 to 64 characters, no control
    /// characters, unique
    /// inside this plugin, for example <c>sampleplugin.save</c>.</param>
    /// <param name="work">The work; its token is cancelled at the limit <c>app.closingWait</c>, after which the
    /// shutdown leaves it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="work"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> breaks its rule or is staged twice; the loader fails
    /// the plugin.</exception>
    /// <example><code>builder.AddClosingWork("sampleplugin.save", cancel => SaveAsync(cancel));</code></example>
    public void AddClosingWork(string name, Func<CancellationToken, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        _ThrowIfSealed();
        if (ClosingWorkRegistry.NameProblem(name) is { } problem)
        {
            throw new ArgumentException(problem, nameof(name));
        }

        if (_ClosingWork.Exists(entry => string.Equals(entry.Name, name, StringComparison.Ordinal)))
        {
            throw new ArgumentException(Invariant($"The closing work {name} is added twice by {Plugin.UiName}."), nameof(name));
        }

        _ClosingWork.Add((name, work));
        _Core.Recorder.Record(new ContributionKind("closingwork"), name, "Work that runs first when the application ends");
    }

    /// <summary>Stages a subject kind of the plugin, so its actions and elements may name it; the commit refuses a kind
    /// that is
    /// declared already.</summary>
    /// <param name="kind">The kind: <c>[a-z][a-z0-9]*</c>, at most 64 characters.</param>
    /// <param name="uiName">The name a person reads for the kind.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">The kind breaks its rule or is staged twice; the plugin fails to
    /// load.</exception>
    public void AddSubjectKind(string kind, LocalText uiName)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(uiName);
        _ThrowIfSealed();
        if (ActionRegistry.KindProblem(kind) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        if (_SubjectKinds.Exists(entry => string.Equals(entry.Kind, kind, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(Invariant($"The subject kind {kind} is declared twice by {Plugin.UiName}."));
        }

        _SubjectKinds.Add(new SubjectKindEntry(kind, uiName, Plugin.UiName));
        _Core.Recorder.Record(new ContributionKind("subjectkind"), kind, EnglishText(uiName, "A subject kind without an English name"));
    }

    /// <summary>Stages an action of the plugin; the base shows it in the plugin's own submenu of a subject's context
    /// menu. The commit
    /// refuses an id that is defined already (naming both owners), an undeclared subject kind, and a command that does
    /// not exist.</summary>
    /// <param name="action">The action; its command may be one this plugin adds.</param>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The action breaks a rule of <see cref="ActionDefinition"/> or its id
    /// is staged twice;
    /// the plugin fails to load.</exception>
    /// <example><code>
    /// builder.AddAction(new ActionDefinition("sample.plugin.greet", LocalText.Fixed("Say hello to this counter"),
    /// null,
    ///     LocalText.Fixed("Greets this counter in Messages"), "counter", "sampleplugin.greet", parameters));
    /// </code></example>
    public void AddAction(ActionDefinition action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _ThrowIfSealed();
        if (ActionRegistry.ShapeProblem(action) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        if (_Actions.Exists(entry => string.Equals(entry.Definition.Id, action.Id, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(Invariant($"The action {action.Id} is defined twice by {Plugin.UiName}."));
        }

        // Security: the action carries the unique plugin name, so its parameters and check functions run through the
        // containment.
        // Threat: a throwing plugin function would break the menu of every window. Rejected: the owner text as the key
        // (a display name
        // may repeat). Residual risk: the synchronous call is not bounded in time.
        _Actions.Add(new ActionEntry(action, Plugin.UiName, _PluginName));

        // Named as a person meets it in a menu (its label; the id when the label has no English text), described by its
        // tooltip.
        _Core.Recorder.Record(new ContributionKind("action"), EnglishText(action.Label, action.Id),
            EnglishText(action.Tooltip, Invariant($"Runs the command {action.CommandName}")));
    }

    #endregion

    #region Contribution record

    /// <summary>The language code whose text a description takes: descriptions are recorded once, in English.</summary>
    private const string _EnglishCode = "en";

    /// <summary>Records one named contribution of a kind a derived builder adds (the web package records
    /// <c>menuentry</c>,
    /// <c>menusubmenu</c>, <c>statusitem</c>, and <c>welcome</c>), so the Plugins page and <c>plugins.list</c> list it
    /// beside the base's kinds.</summary>
    /// <param name="kind">The kind id: one lower-case word, not one of the base's kinds unless it is that kind.</param>
    /// <param name="name">The name of the contribution (an id, a path, a component name); plugin text, kept as
    /// written.</param>
    /// <param name="description">What it is or does, in English; never the name or the id alone.</param>
    /// <exception cref="ArgumentException"><paramref name="kind"/> or <paramref name="name"/> is null, empty, or white
    /// space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="description"/> is null.</exception>
    /// <remarks>The record belongs to this plugin only (one recorder per plugin), so a builder cannot name another
    /// plugin's
    /// contributions. Call it where the contribution is staged; a record after a discard is dropped.</remarks>
    /// <example><code>RecordContribution("statusitem", id, "Status item shown in the status bar");</code></example>
    /// <seealso cref="ContributionItem"/>
    protected void RecordContribution(string kind, string name, string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        _Core.Recorder.Record(new ContributionKind(kind), name, description);
    }

    /// <summary>The English text of a plugin's <see cref="LocalText"/> now, for the name or the description of a
    /// contribution.</summary>
    /// <param name="text">A fixed text, or a member of a text set that is published or that this plugin staged with
    /// <see cref="AddTexts{TTexts}"/>.</param>
    /// <param name="fallback">What stands instead when the text names a set nobody added or is empty or white
    /// space.</param>
    /// <returns>The English text exactly as the plugin wrote it (never trimmed or cut), or
    /// <paramref name="fallback"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>The text set's selector is plugin code and runs here, inside the plugin's configure call, which the
    /// loader bounds and
    /// contains: an exception other than the one of a missing set fails the plugin like any exception of its configure
    /// call. A
    /// missing set (<see cref="TextRegistry.Get{TTexts}"/> throws <see cref="InvalidOperationException"/>) gives the
    /// fallback, so a
    /// description never fails a load. Cost: one lookup per registry, one string per call; a cold path, once per
    /// contribution.</remarks>
    protected string EnglishText(LocalText text, string fallback)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(fallback);

        // The application's registry answers the base, the application, and plugins committed before; this plugin's own
        // sets are
        // published only at its commit, so its staged copy answers those.
        string? english = _TryEnglish(text, _Core.Parts.Texts);
        if (english is null && _StagedEnglish is { } staged)
        {
            english = _TryEnglish(text, staged);
        }

        return string.IsNullOrWhiteSpace(english)
            ? fallback
            : english;
    }

    /// <summary>The English text of <paramref name="text"/> in one registry.</summary>
    /// <param name="text">The text.</param>
    /// <param name="texts">The registry.</param>
    /// <returns>The text; null when the registry does not hold its set (or the plugin's selector answered
    /// null).</returns>
    private static string? _TryEnglish(LocalText text, TextRegistry texts)
    {
        try
        {
            return text.Resolve(texts, _EnglishCode);
        }
        catch (InvalidOperationException)
        {
            // The set is not in this registry (TextRegistry.Get); the caller asks the next registry or takes the
            // fallback.
            return null;
        }
    }

    #endregion

    #region Commit and discard

    /// <summary>Publishes what was staged: commands (all or nothing), subject kinds and actions, status fields, texts,
    /// settings, pages,
    /// popups, widgets, close impact, closing work. The application calls it after every configure call of the plugin
    /// succeeded.</summary>
    /// <exception cref="InvalidOperationException">A configure call of the plugin is running, the builder is sealed, a
    /// command, a
    /// status field name, a settings key or group, an action id, or a subject kind is taken (the sentence names both
    /// owners), an
    /// action names an undeclared subject kind or a command that does not exist, or a settings registration throws;
    /// nothing was
    /// published.</exception>
    public virtual void Commit()
    {
        if (_Core.Recorder.IsConfiguring)
        {
            throw new InvalidOperationException("Commit is the application's call after every configure call of the plugin succeeded; a plugin must not call it.");
        }

        _ThrowIfSealed();
        _Sealed = true;
        CoreParts parts = _Core.Parts;

        // Check everything that can refuse before publishing anything, so a refusal publishes nothing.
        foreach ((string name, _) in _Fields)
        {
            if (parts.Status.Contains(name))
            {
                throw new InvalidOperationException(Invariant($"The status field {name} of {Plugin.UiName} exists already."));
            }
        }

        SettingsService settings = parts.Runtime.Settings;
        foreach ((SettingScopeId scope, Action<SettingsRegistrar> register) in _Settings)
        {
            if (settings.CheckLate(scope, register, Plugin.UiName) is { } refused)
            {
                throw new InvalidOperationException(refused);
            }
        }

        UiRuntime ui = parts.Runtime.Ui;
        _CheckUiFree(ui);

        // Actions: a taken id or kind, an undeclared kind, or a missing command (published or staged here) refuses the
        // commit.
        ActionRegistry actions = parts.Services.Actions;
        if ((_SubjectKinds.Count > 0 || _Actions.Count > 0) && actions.CheckLate(_SubjectKinds, _Actions,
            _CommandExists) is { } refusedAction)
        {
            throw new InvalidOperationException(refusedAction);
        }

        if (_Commands.Count > 0 && !parts.Services.Registry.TryAddLate(_Commands, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        _Committed = true;

        // After the commands, so an action never shows before its command exists. The loader commits on one thread, so
        // the check
        // above still holds; a refusal here would be a bug, and the plugin is disabled rather than left half published.
        if ((_SubjectKinds.Count > 0 || _Actions.Count > 0) && !actions.TryAddLate(_SubjectKinds, _Actions,
            _CommandExists, out string? actionProblem))
        {
            parts.Services.Containment.MarkDisabled(_PluginName, actionProblem);
        }

        PluginContainment containment = parts.Services.Containment;
        string pluginName = _PluginName;
        SettingsDeclarationPlugin side = new(() => containment.IsDisabled(pluginName, out _), reason => containment
            .MarkDisabled(pluginName, reason));
        foreach ((SettingScopeId scope, Action<SettingsRegistrar> register) in _Settings)
        {
            settings.AddLate(new SettingsDeclaration(scope, Plugin.UiName, register, side));
        }

        _PublishUi(ui, parts);

        foreach ((_, Action<StatusRegistry> add) in _Fields)
        {
            add(parts.Status);
        }

        foreach (Action<TextRegistry> add in _Texts)
        {
            add(parts.Texts);
        }
    }

    /// <summary>Drops what was staged and seals the builder. After a successful commit it withdraws what was published:
    /// the
    /// containment disables the plugin, so its commands answer the disabled text and its status fields are left
    /// out.</summary>
    /// <exception cref="InvalidOperationException">A configure call of the plugin is running.</exception>
    public virtual void Discard()
    {
        if (_Core.Recorder.IsConfiguring)
        {
            throw new InvalidOperationException("Discard is the application's call; a plugin must not drop its own builder.");
        }

        _Sealed = true;
        if (_Committed)
        {
            _Committed = false;
            _Core.Parts.Services.Containment.MarkDisabled(_PluginName, "another part of its commit failed");
        }
    }

    /// <summary>Refuses the commit when a staged page, popup, or widget id is taken (checked before anything is
    /// published).</summary>
    /// <param name="ui">The UI parts.</param>
    /// <exception cref="InvalidOperationException">An id is taken.</exception>
    private void _CheckUiFree(UiRuntime ui)
    {
        foreach (PageDeclaration page in _Pages)
        {
            if (ui.Pages.TryGetVisible(page.Id, out PageDeclaration? existing))
            {
                throw new InvalidOperationException(Invariant($"Page '{page.Id}' of {Plugin.UiName} exists already (owner {existing.Owner})."));
            }
        }

        foreach (PopupType popup in _Popups)
        {
            if (ui.Popups.Registry.TryGet(popup.Id, out PopupType? existing))
            {
                throw new InvalidOperationException(Invariant($"Popup type '{popup.Id}' of {Plugin.UiName} exists already (owner {existing.Owner})."));
            }
        }

        foreach (WidgetType widget in _Widgets)
        {
            if (ui.Dashboard.TryFindType(widget.Id, out WidgetType? existing))
            {
                throw new InvalidOperationException(Invariant($"Widget type '{widget.Id}' of {Plugin.UiName} exists already (owner {existing.Owner})."));
            }
        }
    }

    /// <summary>Publishes the staged pages (owner = unique plugin name, guarded availability), popups (bound to the
    /// containment),
    /// widgets, close-impact providers, and closing work.</summary>
    /// <param name="ui">The UI parts.</param>
    /// <param name="parts">The composition.</param>
    /// <remarks>Security: every plugin delegate of these contributions is marked here, where the core takes it. Threat:
    /// a throwing
    /// availability, answer check, or provider breaks a page, a popup, or the exit. Rejected: calling the author's
    /// delegates raw.
    /// Availability and answer checks run bounded by plugins.callTimeout (GuardedAvailability,
    /// PopupType.RunCheckAsync). Residual
    /// risk: an abandoned call keeps its pool thread until it returns.</remarks>
    private void _PublishUi(UiRuntime ui, CoreParts parts)
    {
        PluginContainment containment = parts.Services.Containment;
        foreach (PageDeclaration page in _Pages)
        {
            Func<PageAvailability> availability = ui.Pages.Guarded(containment, _PluginName, page.Id, page
                .Availability);
            PageDeclaration guarded = page with { Owner = _PluginName, Availability = availability };
            if (!ui.Pages.TryAdd(guarded, out string? problem))
            {
                containment.MarkDisabled(_PluginName, problem);
            }
        }

        foreach (PopupType popup in _Popups)
        {
            popup.AttachContainment(containment, _PluginName);
            if (!ui.Popups.Registry.TryAdd(popup, out string? problem))
            {
                containment.MarkDisabled(_PluginName, problem);
            }
        }

        foreach (WidgetType widget in _Widgets)
        {
            // The plugin's unique name travels with the type, so a layout export names the plugin a colleague needs for
            // it.
            if (!ui.Dashboard.Registry.TryAdd(widget, _PluginName, out string? problem))
            {
                containment.MarkDisabled(_PluginName, problem);
            }
        }

        foreach (Func<IReadOnlyList<CloseImpactLine>> lines in _CloseImpacts)
        {
            parts.Runtime.CloseImpact.Add(lines, Plugin.UiName, _PluginName);
        }

        // Security: the closing work carries the unique plugin name, so a disabled plugin's work is left out and its
        // owner key never
        // collides with another plugin of the same UI name. Its own bound is app.closingWait (ClosingWorkRegistry).
        foreach ((string name, Func<CancellationToken, Task> work) in _ClosingWork)
        {
            parts.Runtime.Closing.Add(name, work, Plugin.UiName, _PluginName);
        }
    }

    /// <summary>The sentence of something of this plugin (an app menu entry, a tool) that names an action which neither
    /// this plugin stages
    /// nor anyone published, or whose subject is of another kind than the action's; derived builders check their own
    /// contributions with
    /// it before <see cref="Commit"/>.</summary>
    /// <param name="id">The action id.</param>
    /// <param name="subjectKind">The kind of the referrer's subject, or null for none.</param>
    /// <param name="referrer">Who names it, for example <c>The app menu entry Greet of Sample plugin</c>.</param>
    /// <returns>The sentence, or <see langword="null"/> when the reference holds.</returns>
    protected string? ActionReferenceProblem(string id, string? subjectKind, string referrer)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(referrer);
        ActionEntry? staged = _Actions.Find(entry => string.Equals(entry.Definition.Id, id, StringComparison.Ordinal));
        if (staged is null)
        {
            return _Core.Parts.Services.Actions.ReferenceProblem(id, subjectKind, referrer);
        }

        string? kind = staged.Definition.SubjectKind;
        return kind is null || string.Equals(kind, subjectKind, StringComparison.Ordinal)
            ? null
            : Invariant($"{referrer} names the action {id} of the subject kind {kind} with a subject of the kind {subjectKind ?? "none"}.");
    }

    /// <summary>Whether a command an action names exists: published by anyone, or staged by this plugin.</summary>
    /// <param name="name">The command name.</param>
    /// <returns><see langword="true"/> when it exists.</returns>
    private bool _CommandExists(string name) => _Core.Parts.Services.Registry.TryGet(name, out _)
        || _Commands.Exists(command => string.Equals(command.Definition.Name, name, StringComparison.Ordinal));

    /// <summary>Refuses a change after commit or discard.</summary>
    private void _ThrowIfSealed()
    {
        if (_Sealed)
        {
            throw new InvalidOperationException("The builder was already committed or discarded.");
        }
    }

    #endregion

    #region Wrappers

    /// <summary>The hub with the plugin's source on every message. Thread-safe: the hub is.</summary>
    /// <param name="hub">The hub.</param>
    /// <param name="source">The source <c>plugin {UiName}</c>.</param>
    private sealed class PluginMessageSink(IMessageSink hub, string source) : IMessageSink
    {
        /// <summary>Emits with the plugin's source; a source the plugin names follows after a colon.</summary>
        /// <param name="type">The type.</param>
        /// <param name="source1">The plugin's own source, or empty.</param>
        /// <param name="text">The text.</param>
        /// <param name="exception">The exception, or null.</param>
        public void Emit(MessageType type, string source1, string text, Exception? exception = null) =>
            hub.Emit(type, _Source(source1), text, exception);

        /// <summary>Emits with the plugin's source and the instance the message belongs to.</summary>
        /// <param name="type">The type.</param>
        /// <param name="source1">The plugin's own source, or empty.</param>
        /// <param name="text">The text.</param>
        /// <param name="instance">The instance <c>kind:instance</c>, or null.</param>
        /// <param name="exception">The exception, or null.</param>
        /// <exception cref="ArgumentException"><paramref name="instance"/> is not of the form
        /// <c>kind:instance</c>.</exception>
        public void Emit(MessageType type, string source1, string text, string? instance, Exception? exception =
            null) =>
            hub.Emit(type, _Source(source1), text, instance, exception);

        /// <summary>The plugin's source, followed by the source the plugin names.</summary>
        /// <param name="source1">The plugin's own source, or empty.</param>
        /// <returns>The source.</returns>
        private string _Source(string source1) => string.IsNullOrEmpty(source1)
            ? source
            : Invariant($"{source}: {source1}");
    }

    /// <summary>Runs commands with origin Plugin through the composed pipeline. Thread-safe: the pipeline is.</summary>
    /// <param name="services">Where the pipeline is bound.</param>
    private sealed class PluginCommandRunner(BaseServices services) : ICommandRunner
    {
        /// <inheritdoc/>
        public ValueTask<CommandResult<TResult>> RunAsync<TParameters, TResult>(CommandDefinition<TParameters,
            TResult> command, TParameters parameters,
            CommandOrigin origin, CommandCallOptions options, CancellationToken cancellationToken)
            where TParameters : class
            where TResult : class =>
            services.Pipeline.RunAsync(command, parameters, CommandOrigin.Plugin, options, cancellationToken);
    }

    #endregion
}
