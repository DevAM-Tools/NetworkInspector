// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>
/// The composed core of one application run: identity, settings, profiles, messages, log file, texts, licenses,
/// plugins,
/// commands, actions, jobs, and UI state. Created by <see cref="CoreBuilder.BuildAsync"/>; disposed once at exit, which
/// is the
/// one home of the shutdown order.
/// </summary>
/// <remarks>Thread safety: the members are read-only after the build and may be read from any thread;
/// <see cref="DisposeAsync"/>
/// runs once (later calls return at once).
/// <para>Architecture: docs/architecture.md § BaseApp.Core.</para></remarks>
/// <seealso cref="CoreBuilder"/>
public sealed class CoreComposition : IAsyncDisposable
{
    #region State

    /// <summary>The services of this composition.</summary>
    private readonly CoreParts _Parts;

    /// <summary>1 after <see cref="DisposeAsync"/> started.</summary>
    private int _Disposed;

    /// <summary>1 after <see cref="StartPluginsWhenAcceptedAsync"/> started.</summary>
    private int _PluginsStarted;

    /// <summary>1 after <see cref="RunClosingWorkAsync"/> started (by the host, or as the first stage of
    /// <see cref="DisposeAsync"/>).</summary>
    private int _ClosingStarted;

    /// <summary>The report after the plugin start, or null while the start has not run; the stop stage reads
    /// it.</summary>
    private PluginLoadReport? _Started;

    /// <summary>The context of each plugin by unique name, shared by its start and its stop.</summary>
    private readonly ConcurrentDictionary<string, CorePluginContext> _Contexts = new(StringComparer.Ordinal);

    /// <summary>Creates the composition around its parts.</summary>
    /// <param name="parts">The parts, complete.</param>
    internal CoreComposition(CoreParts parts) => _Parts = parts;

    /// <summary>The parts, for internal core collaborators and tests.</summary>
    internal CoreParts Parts => _Parts;

    #endregion

    #region Members

    /// <summary>Who the application is.</summary>
    public ApplicationIdentity Identity => _Parts.Identity;

    /// <summary>The fully qualified settings folder root of this run.</summary>
    public string SettingsFolder => _Parts.SettingsFolder;

    /// <summary>The message hub.</summary>
    public MessageHub Messages => _Parts.Messages;

    /// <summary>The log file, or <see langword="null"/> when it could not be opened (one Warning says why).</summary>
    public LogFile? Log => _Parts.Log;

    /// <summary>The text registry.</summary>
    public TextRegistry Texts => _Parts.Texts;

    /// <summary>The background jobs of this run.</summary>
    public JobManager Jobs => _Parts.Jobs;

    /// <summary>The command pipeline: every origin runs its commands through it.</summary>
    public CommandPipeline Commands => _Parts.Runtime.Pipeline;

    /// <summary>The pager of list reads: applications and plugins page their own lists with the same bounds and
    /// cursors.</summary>
    public ReadPaging Paging => _Parts.Services.Paging;

    /// <summary>The command journal of this run; tests flush it before they read its files.</summary>
    internal CommandJournal Journal => _Parts.Runtime.Journal;

    /// <summary>The license gate of this run.</summary>
    public LicenseGate Licenses => _Parts.Runtime.Gate;

    /// <summary>The plugins of this run.</summary>
    public PluginHost Plugins => _Parts.Runtime.Plugins;

    /// <summary>Whether the application turned plugins on through <see cref="CoreBuilder.EnablePlugins"/>.</summary>
    public bool PluginsEnabled => _Parts.Runtime.Loader is not null;

    /// <summary>The target instances of the commands.</summary>
    public TargetRegistry Targets => _Parts.Runtime.Targets;

    /// <summary>The actions and subject kinds, frozen at the start and extended by plugins; read by <c>actions.list</c>
    /// and the menus.</summary>
    public ActionRegistry Actions => _Parts.Services.Actions;

    /// <summary>The settings of every scope: rows, pending values, apply.</summary>
    public SettingsService Settings => _Parts.Runtime.Settings;

    /// <summary>The profiles and the active one.</summary>
    public ProfileService Profiles => _Parts.Runtime.Profiles;

    /// <summary>The shared UI state.</summary>
    public UiStateStore UiState => _Parts.Runtime.Ui.Store;

    /// <summary>The pages and the open page.</summary>
    public PageRegistry Pages => _Parts.Runtime.Ui.Pages;

    /// <summary>The popup stack.</summary>
    public PopupService Popups => _Parts.Runtime.Ui.Popups;

    /// <summary>The widget types and the default dashboard.</summary>
    public WidgetRegistry Widgets => _Parts.Runtime.Ui.Dashboard.Registry;

    /// <summary>Whether dashboard layout persistence is enabled for this run (<see langword="false"/> when disabled on
    /// the builder before composition).</summary>
    public bool IsLayoutPersistenceEnabled => _Parts.Runtime.Ui.Dashboard.Registry.IsLayoutPersistenceEnabled;

    /// <summary>The shared dashboard layout: read it, or watch it with <see cref="UiStateStore.Watch{T}"/>. Change it
    /// only through
    /// the dashboard and widget commands (<c>dashboard.*</c>, <c>widget.*</c>), so every change has an origin and is
    /// saved.</summary>
    public UiStatePart<DashboardLayout> Dashboard => _Parts.Runtime.Ui.Dashboard.Part;

    /// <summary>The shared height shares of the details panels, one per page id (<c>ui.detailsShares</c>): read the
    /// share of a page
    /// with <see cref="Ui.DetailsShares.ShareOf"/>, or watch the part with <see cref="UiStateStore.Watch{T}"/> so every
    /// window follows
    /// a resize. Change it only through <c>ui.details.resize</c>, so every change has an origin and is saved.</summary>
    /// <seealso cref="DetailsShareRules"/>
    public UiStatePart<DetailsShares> DetailsShares => _Parts.Runtime.Ui.Details.Part;

    /// <summary>The agent file rule: commands that read or write a path an agent gave check it here.</summary>
    public AgentFileAccess Files => _Parts.Runtime.Ui.Popups.Files!;

    /// <summary>What closing would end; <c>app.exit</c> and the close popup await
    /// <see cref="CloseImpactRegistry.ReadAsync"/>.</summary>
    public CloseImpactRegistry CloseImpact => _Parts.Runtime.CloseImpact;

    /// <summary>The step the shutdown of this run is in; a second stop signal names it in its last line.</summary>
    public ShutdownProgress Shutdown { get; } = new();

    /// <summary>Waits until the licenses are accepted (now, by command, or by another process), then loads the plugins
    /// (construct,
    /// configure per defined kind, commit) and starts them in load order with their contexts. Call once after the host
    /// started;
    /// returns when every plugin settled. A plugin whose start fails or times out is disabled like one that hung
    /// later.</summary>
    /// <param name="cancellationToken">Cancels the wait and the load.</param>
    /// <returns>A task that completes when every plugin settled.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    /// <exception cref="InvalidOperationException">Called a second time.</exception>
    public async ValueTask StartPluginsWhenAcceptedAsync(CancellationToken cancellationToken)
    {
        // Once per run: a second load would construct and configure every plugin again.
        if (Interlocked.Exchange(ref _PluginsStarted, 1) == 1)
        {
            throw new InvalidOperationException("The plugins are started once per run.");
        }

        // No plugin code before acceptance: the scan read metadata only; loading starts here, after the gate opened.
        CoreRuntime runtime = _Parts.Runtime;
        await runtime.Gate.Opened.WaitAsync(cancellationToken).ConfigureAwait(false);
        if (runtime.Loader is null)
        {
            return;
        }

        PluginLoadReport loaded = await runtime.Loader.LoadAsync(runtime.Scan, cancellationToken).ConfigureAwait(false);

        // The plugins' widget types registered at their commits, after the UI state file was read: their kept states go
        // through the
        // types' restore steps now, before any plugin starts and before the plugins count as settled.
        await _RestoreKeptWidgetStatesAsync(runtime, cancellationToken).ConfigureAwait(false);

        // The rows show Starting while the starts run, so the loading screen names every plugin that is not in yet.
        runtime.Plugins.SetLoaded(loaded with
        {
            Plugins = [.. loaded.Plugins.Select(static record => record.State == PluginState.Loaded
                ? record with { State = PluginState.Starting }
                : record)],
        });

        // Start: a throw or a timeout disables that plugin through the containment (its commands, pages, and status
        // fields).
        PluginLimitTexts texts = PluginLimitTexts.WithChangeHint(BaseAppLimits.ChangeHint);
        PluginContainment containment = runtime.Containment;
        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, containment.MarkDisabled, _ContextOf,
            PluginLimits.TimeoutOf(_Parts.LimitOf(PluginLimits.StartTimeout)), texts, cancellationToken).ConfigureAwait(
                false);
        Volatile.Write(ref _Started, started);
        runtime.Plugins.SetLoaded(started);
        runtime.Plugins.Settle();

        // Overrides that waited for the plugins: a key still no scope holds is one Warning (the start is over, no exit
        // code).
        HashSet<string> instanceKeys = _Parts.Runtime.Settings.InstanceKeys();
        foreach (RunOverride item in _Parts.Overrides.Unapplied)
        {
            if (instanceKeys.Contains(item.Key))
            {
                continue;
            }

            IReadOnlyList<string> similar = _Parts.ApplicationSettings.FindSimilar(item.Key, 1);
            _Parts.Messages.Emit(MessageType.Warning, "settings", Invariant(
                $"{SettingsService.UnknownKey(item.Key, similar)} The --set value is ignored."));
        }
    }

    /// <summary>Runs <c>dashboard.restoreKept</c> when a column still holds the file's text for a type that is
    /// registered now; a
    /// refused run (the application is closing) is one Warning, and the columns keep their text and version for the
    /// next start.</summary>
    /// <param name="runtime">The runtime.</param>
    /// <param name="cancellationToken">Cancels the wait for the command.</param>
    /// <returns>A task that completes when the command answered or nothing was kept.</returns>
    /// <remarks>Every change of the UI state is a command on queue <c>app</c>, so this one is too: the queue serializes
    /// it against
    /// the dashboard and widget commands of open windows, which may already run (rejected: changing the part from this
    /// thread, which
    /// would lose a change that a command made in between). The command is awaited here, not inside a plugin's commit,
    /// because a
    /// commit is synchronous and must not wait for a queue. Security: a plugin's restore step runs on the queue thread
    /// without a
    /// time bound, as it does at the start; the plugin call bound (<c>plugins.callTimeout</c>) is not applied, because
    /// an abandoned
    /// restore could not be undone and the queue would wait for its result anyway. A throw is caught in the type's
    /// restore path.
    /// Residual risk: a restore step that hangs holds queue <c>app</c>; the step is trusted in-process code (plugin
    /// guide § 11).</remarks>
    private async Task _RestoreKeptWidgetStatesAsync(CoreRuntime runtime, CancellationToken cancellationToken)
    {
        if (!IsLayoutPersistenceEnabled || !runtime.Ui.Dashboard.HasKept())
        {
            return;
        }

        CommandResult<Done> result = await runtime.Pipeline.RunAsync(DashboardCommands.RestoreKept, new(), CommandOrigin
            .Plugin,
            new(), cancellationToken).ConfigureAwait(false);
        if (!result.IsOk)
        {
            _Parts.Messages.Emit(MessageType.Warning, "ui",
                Invariant($"The stored states of plugin widgets were not restored: {result.Error.Message} They stay stored for the next start."));
        }
    }

    /// <summary>The context of a plugin, created once and shared by its start and its stop.</summary>
    /// <param name="record">The plugin record.</param>
    /// <returns>The context.</returns>
    private CorePluginContext _ContextOf(PluginRecord record) => _Contexts.GetOrAdd(record.Identity.Name, (name,
        identity) =>
        new CorePluginContext(name, identity.UiName, _Parts.SettingsFolder, _Parts.ApplicationSettings, _Parts.Runtime
            .Settings,
            _Parts.Runtime.Profiles, _Parts.Runtime.Containment, _Parts.Messages), record.Identity);

    #endregion

    #region Shutdown

    /// <summary>Runs the closing work of the application and the plugins (<see cref="CoreBuilder.Closing"/>) one piece
    /// after another,
    /// each bounded by <c>app.closingWait</c>, while the jobs, the settings, the UI state, and the commands are still
    /// usable. The host
    /// calls it first when the run ends, before it stops serving; <see cref="DisposeAsync"/> calls it as its first
    /// stage when no host
    /// did. Runs once per composition: a later call returns at once.</summary>
    /// <param name="cancellationToken">Ends the closing work early (the running piece's token is cancelled).</param>
    /// <returns>A task that completes when every piece ended or was left.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    /// <remarks>A piece that overruns is left with one Warning (the hit sentence of <c>app.closingWait</c>), a piece
    /// that throws gives
    /// one Error that names it; neither stops the shutdown. <see cref="Shutdown"/> names the running piece.</remarks>
    /// <seealso cref="ClosingWorkRegistry"/>
    public async ValueTask RunClosingWorkAsync(CancellationToken cancellationToken)
    {
        // Once per run: the host's call and the fallback in DisposeAsync must not run a piece twice.
        if (Interlocked.Exchange(ref _ClosingStarted, 1) == 1)
        {
            return;
        }

        await _Parts.Runtime.Closing.RunAsync(_Parts.LimitOf(BaseAppLimits.AppClosingWait), _Parts.Messages, Shutdown,
            cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Shuts the core down in order: the closing work when no host ran it, stop accepting commands, save the
    /// UI state, stop the
    /// jobs, stop the plugins (reverse load order), close the journal, flush the log file, release the settings. Each
    /// stage runs in its
    /// own <c>try</c>; an exception becomes one Error (source <c>app</c>) and the next stage still runs.
    /// <see cref="Shutdown"/> names
    /// each stage before it runs.</summary>
    /// <returns>A task that completes when every stage ran.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) == 1)
        {
            return;
        }

        // Closing work first, while everything below is still usable; a host ran it already when the run ended (then
        // this returns at
        // once). A core without a host (a tool, a command-line run) gets the same order here.
        await RunClosingWorkAsync(CancellationToken.None).ConfigureAwait(false);

        // Stop accepting commands: queued commands answer that the application shuts down; running ones finish. The
        // gate stops
        // watching for an acceptance by another process.
        Shutdown.Set("stopping the commands");
        _Parts.Runtime.Pipeline.CompleteAll();
        _Parts.Runtime.Gate.Dispose();

        // The answer loop of the popups ends (a pending answer command answers that the application shuts down).
        await _Parts.Runtime.Ui.Popups.StopAnswersAsync().ConfigureAwait(false);

        // Save UI state: the timer stops and drains, then the file is written once more (a no-op outside the window
        // modes).
        Shutdown.Set("saving the UI state");
        try
        {
            await _Parts.Runtime.Ui.File.CloseAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // Catch everything: a shutdown stage must not stop the next one.
            _Parts.Messages.Emit(MessageType.Error, "app", Invariant($"Saving the UI state failed: {SafeExceptionText.Message(exception)}"),
                exception);
        }

        // Stop jobs: each is asked to stop and gets jobs.stopWait in total; one still running is named, then the run
        // goes on. The step
        // names the jobs the shutdown waits for, so a forced end says which work it did not wait for.
        Shutdown.Set(_JobsStep(_Parts.Jobs.Read()));
        try
        {
            // Off waits as long as the jobs take: StopAllAsync takes Timeout.InfiniteTimeSpan for that and refuses
            // TimeSpan.MaxValue.
            Limit stopLimit = _Parts.LimitOf(JobsLimits.StopWait);
            TimeSpan stopWait = stopLimit.IsOff
                ? Timeout.InfiniteTimeSpan
                : TimeSpan.FromMilliseconds(Math.Min(stopLimit.Ceiling, (long)TimeSpan.FromDays(49).TotalMilliseconds));
            IReadOnlyList<JobSnapshot> left = await _Parts.Jobs.StopAllAsync(stopWait).ConfigureAwait(false);
            foreach (JobSnapshot job in left)
            {
                // The standard hit sentence: what was left, the limit with its key, and how to change it.
                _Parts.Messages.Emit(MessageType.Warning, "jobs", BaseAppLimits.HitMessage(_Parts.LimitOf(JobsLimits
                    .StopWait),
                    Invariant($"Job {job.Id.Value} ({job.Request.UiName}) did not end and is left running")));
            }

            await _Parts.Jobs.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // Catch everything: a shutdown stage must not stop the next one.
            _Parts.Messages.Emit(MessageType.Error, "app", Invariant($"Stopping the jobs failed: {SafeExceptionText.Message(exception)}"),
                exception);
        }

        // Stop plugins: every started plugin hears Stopping first, then each stops in reverse load order, bounded by
        // its limit.
        if (Volatile.Read(ref _Started) is { } started)
        {
            Shutdown.Set("stopping the plugins");
            try
            {
                foreach (CorePluginContext context in _Contexts.Values)
                {
                    context.SignalStopping();
                }

                await PluginLifecycle.StopAsync(started, _ContextOf, PluginLimits.TimeoutOf(_Parts.LimitOf(PluginLimits
                    .StopTimeout)),
                    PluginLimitTexts.WithChangeHint(BaseAppLimits.ChangeHint)).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                // Catch everything: a shutdown stage must not stop the next one.
                _Parts.Messages.Emit(MessageType.Error, "app", Invariant($"Stopping the plugins failed: {SafeExceptionText.Message(exception)}"),
                    exception);
            }

            foreach (CorePluginContext context in _Contexts.Values)
            {
                context.Dispose();
            }
        }

        // Close the journal: its queued lines are written, then the file closes.
        Shutdown.Set("closing the command journal");
        try
        {
            await _Parts.Runtime.Journal.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // Catch everything: a shutdown stage must not stop the next one.
            _Parts.Messages.Emit(MessageType.Error, "app", Invariant($"Closing the command journal failed: {SafeExceptionText.Message(exception)}"),
                exception);
        }

        // Flush the log file: every queued line is written before the settings close, so a late Warning still reaches
        // the file.
        if (_Parts.Log is not null)
        {
            Shutdown.Set("flushing the log");

            // Catch everything: a shutdown stage must not stop the next one.
            try
            {
                await _Parts.Log.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                _Parts.Messages.Emit(MessageType.Error, "app", Invariant($"Closing the log file failed: {SafeExceptionText.Message(exception)}"),
                    exception);
            }
        }

        // Release the settings: nothing is saved here; applied values were saved when they were applied.
        Shutdown.Set("releasing the settings");
        try
        {
            _Parts.Runtime.Profiles.Dispose();
            _Parts.ApplicationSettings.Dispose();
        }
        catch (Exception exception)
        {
            _Parts.Messages.Emit(MessageType.Error, "app", Invariant($"Releasing the settings failed: {SafeExceptionText.Message(exception)}"),
                exception);
        }
    }

    /// <summary>The most jobs the step of the job stage names; the others are counted. A display rule: the step is one
    /// line.</summary>
    private const int _NamedJobs = 5;

    /// <summary>The step of the job stage: <c>waiting for jobs</c> and the pending or running jobs by UI name and id,
    /// for example
    /// <c>waiting for jobs: Export (job 3)</c>; at most five are named, the rest counted (<c>and 2 more</c>).</summary>
    /// <param name="jobs">The job snapshots before the stop.</param>
    /// <returns>The step.</returns>
    /// <remarks>Cost: one pass over the listed jobs and one string, once per run.</remarks>
    private static string _JobsStep(IReadOnlyList<JobSnapshot> jobs)
    {
        StringBuilder step = new("waiting for jobs");
        int named = 0;
        int more = 0;
        foreach (JobSnapshot job in jobs)
        {
            if (job.State is not (JobState.Pending or JobState.Running))
            {
                continue;
            }

            if (named == _NamedJobs)
            {
                more++;
                continue;
            }

            _ = step.Append(named == 0
                ? ": "
                : ", ");
            _ = step.Append(CultureInfo.InvariantCulture, $"{job.Request.UiName} (job {job.Id.Value})");
            named++;
        }

        if (more > 0)
        {
            _ = step.Append(CultureInfo.InvariantCulture, $" and {more} more");
        }

        return step.ToString();
    }

    #endregion
}
