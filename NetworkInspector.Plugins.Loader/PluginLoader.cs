// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// Scans plugin files by metadata and loads the admitted plugins of the application's kinds, in one fixed order:
/// <list type="number">
/// <item>
/// <see cref="Scan"/>: identity, version, host requirement, kinds, and licenses of the built-ins and the configured
/// paths, then one plugin per name (the host requirement is checked, a built-in beats a file, the highest version
/// wins);
/// no plugin code runs. Only the winners are <c>Waiting</c>.</item>
/// <item><see cref="LoadAsync"/>: per admitted plugin in load order, its assembly in its own collectible load context
/// (newer-contract refusal before any plugin code), then its construction, bounded by <c>plugins.callTimeout</c>;
/// </item>
/// <item>
/// configure for every constructed plugin in load order, once per defined kind it implements, each bounded;
/// </item>
/// <item>commit of each plugin's builders in load order: all, or discard all.</item>
/// </list>
/// A plugin failure is a record, never an exception. Cancellation is checked up to the configure calls; once the
/// commits
/// begin, the load runs to its end. Plugins cannot be unloaded while the process runs; an assembly without a loaded
/// plugin is unloaded at once. Thread safety: one <see cref="Scan"/> or <see cref="LoadAsync"/> at a time per instance.
/// </summary>
/// <remarks>Architecture: docs/architecture.md § Plugins.Loader.</remarks>
public sealed class PluginLoader
{
    #region Configuration and state

    /// <summary>
    /// The load contexts of files with a loaded plugin, for the life of the process. Invariant: a collectible context
    /// whose managed
    /// object becomes unreachable is unloaded by its finalizer, which breaks every later load of the plugin (a private
    /// dependency,
    /// a satellite assembly); this list is the strong reference. Plugins cannot be unloaded, so the list only grows, by
    /// one entry
    /// per file with a loaded plugin. Thread safety: guarded by <see cref="_LiveContextsLock"/>; one add per file, no
    /// I/O under the lock.
    /// </summary>
    private static readonly List<PluginLoadContext> _LiveContexts = [];

    /// <summary>Guards <see cref="_LiveContexts"/>: loaders of several applications in one process may finish a load at
    /// the same time.</summary>
    private static readonly Lock _LiveContextsLock = new();

    /// <summary>The longest application name.</summary>
    private const int _MaxApplicationNameLength = 200;

    /// <summary>The fixed inputs.</summary>
    private readonly PluginLoaderOptions _Options;

    /// <summary>Built from the options (kinds, limits, texts, application name, host version); its Scan applies the
    /// selection.</summary>
    private readonly PluginScanner _Scanner;

    /// <summary>
    /// The loader's own accounting without a limit: construction and configure calls are one per plugin and a timeout
    /// fails
    /// that plugin, so counting abandoned calls never refuses here; the application's <see cref="PluginGuard"/> has the
    /// limit.
    /// </summary>
    private readonly PluginCalls _Calls = new();

    /// <summary>Built-in entry types by full name: the built-in rows of a scan name their type, the loader constructs
    /// it from here.</summary>
    private readonly FrozenDictionary<string, Type> _BuiltIns;

    #endregion

    #region Construction

    /// <summary>Creates a loader and validates the options (programming errors of the application throw
    /// here).</summary>
    /// <param name="options">The fixed inputs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or one of its members is null.</exception>
    /// <exception cref="ArgumentException">Blank cache file; blank or longer than 200 application name; a null kind or
    /// built-in; duplicate kind names (ignoring case); a built-in that is not a public non-abstract class with
    /// <see cref="PluginEntryAttribute"/> and a public parameterless constructor; a limit holder whose definition is
    /// not
    /// <see cref="PluginLimits.MetadataSize"/> / <see cref="PluginLimits.CallTimeout"/>.</exception>
    public PluginLoader(PluginLoaderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.ScanCacheFile, nameof(options));
        ArgumentException.ThrowIfNullOrWhiteSpace(options.ApplicationName, nameof(options));
        ArgumentNullException.ThrowIfNull(options.Kinds, nameof(options));
        ArgumentNullException.ThrowIfNull(options.BuiltInPlugins, nameof(options));
        ArgumentNullException.ThrowIfNull(options.Limits, nameof(options));
        ArgumentNullException.ThrowIfNull(options.Limits.MetadataSize, nameof(options));
        ArgumentNullException.ThrowIfNull(options.Limits.CallTimeout, nameof(options));
        ArgumentNullException.ThrowIfNull(options.Texts, nameof(options));
        if (options.ApplicationName.Length > _MaxApplicationNameLength)
        {
            throw new ArgumentException(Invariant($"The application name has {options.ApplicationName.Length} characters; the most is 200."), nameof(options));
        }

        string? problem = _HolderProblem(options.Limits.MetadataSize, PluginLimits.MetadataSize)
            ?? _HolderProblem(options.Limits.CallTimeout, PluginLimits.CallTimeout);
        if (problem is not null)
        {
            throw new ArgumentException(problem, nameof(options));
        }

        Dictionary<string, Type> builtIns = new(StringComparer.Ordinal);
        foreach (Type? type in options.BuiltInPlugins)
        {
            if (_BuiltInProblem(type) is { } builtInProblem)
            {
                throw new ArgumentException(builtInProblem, nameof(options));
            }

            // Non-null: _BuiltInProblem refused null, and a public non-generic class has a full name.
            if (!builtIns.TryAdd(type!.FullName!, type))
            {
                throw new ArgumentException(Invariant($"The built-in plugin {type.FullName} is listed twice."), nameof(options));
            }
        }

        // The scanner validates the kinds (null entries and duplicate names throw ArgumentException there).
        _Options = options;
        _BuiltIns = builtIns.ToFrozenDictionary(StringComparer.Ordinal);
        _Scanner = new PluginScanner(options.ScanCacheFile, options.ApplicationName, options.HostVersion, options.Kinds,
            options.Limits.MetadataSize, options.Texts, options.PathRefusal, options.Files);
    }

    #endregion

    #region Scan and load

    /// <summary>Scans the built-ins and <paramref name="pluginPaths"/>; see the class summary. No plugin code
    /// runs.</summary>
    /// <param name="pluginPaths">Full paths of plugin folders (searched non-recursively) and files.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The rows in load order and the summary.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pluginPaths"/> is null.</exception>
    /// <exception cref="ArgumentException">A path is null or blank.</exception>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public PluginScan Scan(IReadOnlyList<string> pluginPaths, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pluginPaths);
        foreach (string path in pluginPaths)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path, nameof(pluginPaths));
        }

        return _Scanner.Scan(_Options.BuiltInPlugins, pluginPaths, cancellationToken);
    }

    /// <summary>Loads the admitted rows of <paramref name="scan"/>; rows not admitted keep their state and
    /// reason.</summary>
    /// <param name="scan">A scan of this loader.</param>
    /// <param name="cancellationToken">Cancels the load before the commits begin.</param>
    /// <returns>One record per scan row, in the scan's order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scan"/> is null.</exception>
    /// <exception cref="ArgumentException">A built-in row names an entry type this loader does not have (the scan came
    /// from
    /// another loader).</exception>
    /// <exception cref="OperationCanceledException">Cancelled before the commits began; nothing was
    /// published.</exception>
    public async ValueTask<PluginLoadReport> LoadAsync(PluginScan scan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scan);
        foreach (ScannedPlugin row in scan.Plugins)
        {
            // A programming error of the application, refused before anything loads: a built-in is constructed from
            // this
            // loader's own list, never from a type name a scan carries.
            if (row.State == PluginState.Waiting && row.Identity is { BuiltIn: true } identity && !_BuiltIns
                .ContainsKey(identity.EntryType))
            {
                throw new ArgumentException(Invariant($"The scan names the built-in {identity.EntryType}, which this loader does not have."), nameof(scan));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        // 1. One pending entry per row; only Waiting rows are constructed. Entry types of one file share one load
        // context,
        //    created when the first of them is constructed (its time is booked on that one).
        List<Pending> pending = new(scan.Plugins.Count);
        Dictionary<string, AssemblySlot> files = new(ScanCache.PathComparer);
        try
        {
            foreach (ScannedPlugin row in scan.Plugins)
            {
                Pending item = new(row);
                pending.Add(item);
                if (row.State == PluginState.Waiting)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await _ConstructAsync(item, files).ConfigureAwait(false);
                }
            }

            // 2. Configure in load order, once per defined kind; nothing is published, the builders only stage. Each
            // call is
            // awaited before the next begins, so the builders stay single-threaded (the task completion orders the
            // memory).
            // After a timeout the abandoned call may still touch its builder; Fail only seals and flags (the
            // builders'
            //    Discard, ContributionRecorder.Discard), so nothing it touches is read again.
            foreach (Pending item in pending)
            {
                if (item.IsActive)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await _ConfigureAsync(item).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled before any commit: discard every builder so nothing staged can be published later, then release
            // the load contexts of the files whose plugins will never run.
            foreach (Pending item in pending)
            {
                item.Fail("the load was cancelled");
            }

            foreach (AssemblySlot slot in files.Values)
            {
                slot.UnloadIfUnused();
            }

            throw;
        }

        // 3. Commit in load order on this thread: built-ins and earlier plugins own a contested name. A throw fails
        // only
        // that plugin, and Fail discards every builder of it (a committed builder withdraws,
        // IPluginBuilderStage.Discard).
        foreach (Pending item in pending)
        {
            if (item.IsActive)
            {
                item.Commit();
            }
        }

        // 4. A file without a loaded plugin is of no use: start the release of its load context. A file with one keeps
        // its
        //    context for the process (AssemblySlot.UnloadIfUnused, _LiveContexts).
        foreach (AssemblySlot slot in files.Values)
        {
            slot.UnloadIfUnused();
        }

        PluginRecord[] records = new PluginRecord[pending.Count];
        for (int index = 0; index < pending.Count; index++)
        {
            records[index] = pending[index].ToRecord();
        }

        return new PluginLoadReport(records, scan.Summary);
    }

    #endregion

    #region Construction and configure

    /// <summary>Loads the plugin's assembly when needed and constructs its entry type, bounded by the call
    /// limit.</summary>
    /// <param name="item">A Waiting row.</param>
    /// <param name="files">The load contexts of the files so far, by path.</param>
    /// <returns>A task that completes when the plugin is constructed or failed.</returns>
    private async ValueTask _ConstructAsync(Pending item, Dictionary<string, AssemblySlot> files)
    {
        long start = Stopwatch.GetTimestamp();
        PluginIdentity identity = item.Identity;
        Func<(IPluginModule? Plugin, string? Reason)> create;
        AssemblySlot? slot = null;
        if (identity.BuiltIn)
        {
            // 1. A built-in: the type is part of the application; the scan named it by full name.
            Type type = _BuiltIns[identity.EntryType];
            create = () => PluginActivator.TryCreate(type, out IPluginModule? plugin, out string? reason)
                ? (plugin, null)
                : (null, reason);
        }
        else
        {
            // 2. A file: one collectible context per file, shared by its entry types; a file that cannot load fails
            // them all.
            if (!files.TryGetValue(item.Row.Path, out slot))
            {
                slot = AssemblySlot.Open(item.Row.Path);
                files.Add(item.Row.Path, slot);
            }

            if (slot.LoadProblem is not null)
            {
                item.Fail(slot.LoadProblem);
                item.AddTime(start);
                return;
            }

            Assembly assembly = slot.Assembly!; // Non-null: a slot without a load problem holds its assembly.
            create = () => PluginActivator.TryCreate(assembly, identity.EntryType, out IPluginModule? plugin,
                out string? reason)
                ? (plugin, null)
                : (null, reason);
        }

        // 3. Construction (plugin code: static and instance constructor) on a pool thread, bounded by the live call
        // limit.
        PluginCallResult<(IPluginModule? Plugin, string? Reason)> created = await _Calls.RunAsync(identity.Name, create,
            PluginLimits.TimeoutOf(_Options.Limits.CallTimeout), _Options.Texts.CallTimeout).ConfigureAwait(false);
        if (created.TimedOut)
        {
            item.Fail(created.Reason!); // Non-null: a timed-out result carries the hit sentence.
        }
        else if (!created.Succeeded)
        {
            item.Fail("constructor could not run: " + created.Reason);
        }
        else if (created.Value.Plugin is not { } plugin)
        {
            item.Fail(created.Value.Reason!); // Non-null: TryCreate sets a reason when it returns no plugin.
        }
        else
        {
            item.Activate(plugin, slot);
        }

        item.AddTime(start);
    }

    /// <summary>Configures one constructed plugin once per defined kind it implements; stops at the first
    /// failure.</summary>
    /// <param name="item">An active plugin.</param>
    /// <returns>A task that completes when every configure call ended or the plugin failed.</returns>
    private async ValueTask _ConfigureAsync(Pending item)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            PluginIdentity identity = item.Identity;
            IPluginModule instance = item.Instance!; // Non-null: the caller passes active plugins only.
            ContributionRecorder recorder = item.CreateRecorder();
            foreach (PluginKind kind in _Options.Kinds)
            {
                // The by-name match of the scan, then the type identity: a plugin that ships its own copy of a contract
                // implements another interface type and is not configured for the kind.
                if (!identity.Kinds.Contains(kind.Name, StringComparer.Ordinal) || !kind.PluginInterface
                    .IsInstanceOfType(instance))
                {
                    continue;
                }

                IPluginBuilderStage builder;
                try
                {
                    builder = kind.CreateBuilder(identity, recorder);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // The application's factory: a failure is still reported on this plugin's row, not as a crash of
                    // the load.
                    item.Fail(Invariant($"the builder of kind {kind.Name} could not be created: {PluginFailures.Describe(ex)}"));
                    return;
                }

                item.Builders.Add(builder);

                // The configure window: a plugin that calls Commit or Discard on its builder while it configures gets
                // an
                // InvalidOperationException (the builders check the recorder's flag).
                PluginCallResult result;
                recorder.BeginConfigure();
                try
                {
                    result = await _Calls.RunAsync(identity.Name, () => kind.Configure(instance, builder),
                        PluginLimits.TimeoutOf(_Options.Limits.CallTimeout), _Options.Texts.CallTimeout).ConfigureAwait(
                            false);
                }
                finally
                {
                    recorder.EndConfigure();
                }

                if (result.TimedOut)
                {
                    item.Fail(result.Reason!); // Non-null: a timed-out result carries the hit sentence.
                    return;
                }

                if (!result.Succeeded)
                {
                    item.Fail(Invariant($"Configure ({kind.Name}) failed: {result.Reason}"));
                    return;
                }
            }

            if (item.Builders.Count == 0)
            {
                item.Fail(Invariant($"Entry type '{identity.EntryType}' does not implement the loaded plugin interface of kind {string.Join(", ", identity.Kinds)}; the plugin ships its own copy of the contract."));
            }
        }
        finally
        {
            item.AddTime(start);
        }
    }

    #endregion

    #region Argument checks

    /// <summary>Describes a holder of another limit than <paramref name="definition"/>.</summary>
    /// <param name="holder">The live holder.</param>
    /// <param name="definition">The expected limit.</param>
    /// <returns>The problem; <see langword="null"/> when the holder belongs to the limit.</returns>
    private static string? _HolderProblem(Limit holder, LimitDefinition definition) =>
        ReferenceEquals(holder.Definition, definition)
            ? null
            : Invariant($"The holder for {definition.Key} is of the limit {holder.Definition.Key}.");

    /// <summary>Describes a built-in entry type the loader cannot construct (a programming error of the
    /// application).</summary>
    /// <param name="type">The listed type.</param>
    /// <returns>The problem; <see langword="null"/> for a public non-abstract non-generic class with
    /// <see cref="PluginEntryAttribute"/> and a public parameterless constructor.</returns>
    private static string? _BuiltInProblem(Type? type)
    {
        if (type is null)
        {
            return "A built-in plugin type is null.";
        }

        if (!type.IsClass || type.IsAbstract || (!type.IsPublic && !type.IsNestedPublic) || type
            .ContainsGenericParameters)
        {
            return Invariant($"The built-in plugin {type.FullName} must be a public non-abstract non-generic class.");
        }

        if (type.GetCustomAttribute<PluginEntryAttribute>() is null)
        {
            return Invariant($"The built-in plugin {type.FullName} has no [PluginEntry].");
        }

        return type.GetConstructor(BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes) is null
            ? Invariant($"The built-in plugin {type.FullName} needs a public parameterless constructor.")
            : null;
    }

    #endregion

    #region Load bookkeeping

    /// <summary>
    /// One plugin row on its way through the load: constructed, configured, committed. Single-threaded per load (the
    /// loading
    /// thread between awaits); the state moves only forward.
    /// </summary>
    /// <param name="row">The scan row.</param>
    private sealed class Pending(ScannedPlugin row)
    {
        /// <summary>Stopwatch ticks of all phases (assembly load, construction, configure, commit).</summary>
        private long _Ticks;

        /// <summary>The scan row.</summary>
        internal ScannedPlugin Row { get; } = row;

        /// <summary>The identity from the scan, or the display identity of a path.</summary>
        internal PluginIdentity Identity { get; } = row.Identity ?? PluginIdentities.ForPath(row.Path);

        /// <summary>The plugin object once constructed; cleared by a failure.</summary>
        internal IPluginModule? Instance { get; private set; }

        /// <summary>The plugin's recorder, shared by all its kinds; set at the first configure.</summary>
        internal ContributionRecorder? Recorder { get; private set; }

        /// <summary>The builders created for the plugin's kinds, in kind order.</summary>
        internal List<IPluginBuilderStage> Builders { get; } = [];

        /// <summary>The row's state until construction, then Loaded until a failure.</summary>
        internal PluginState State { get; private set; } = row.State;

        /// <summary>Why the plugin failed or was skipped.</summary>
        internal string? Reason { get; private set; } = row.Reason;

        /// <summary>The file's slot; <see langword="null"/> for a built-in.</summary>
        private AssemblySlot? _Slot;

        /// <summary>Whether the plugin still takes part in configure and commit.</summary>
        internal bool IsActive => State == PluginState.Loaded && Instance is not null;

        /// <summary>Adds the time since a phase began.</summary>
        /// <param name="startTimestamp"><see cref="Stopwatch.GetTimestamp"/> when the phase began.</param>
        internal void AddTime(long startTimestamp) => _Ticks += Stopwatch.GetTimestamp() - startTimestamp;

        /// <summary>Takes over the constructed plugin and counts it on its file.</summary>
        /// <param name="instance">The plugin object.</param>
        /// <param name="slot">The file's slot; <see langword="null"/> for a built-in.</param>
        internal void Activate(IPluginModule instance, AssemblySlot? slot)
        {
            Instance = instance;
            State = PluginState.Loaded;
            _Slot = slot;
            if (slot is not null)
            {
                // The file's load time is booked on its first constructed entry type.
                _Ticks += slot.TakeLoadTicks();
                slot.AddActive();
            }
        }

        /// <summary>Creates the recorder for the configure calls.</summary>
        /// <returns>The recorder.</returns>
        internal ContributionRecorder CreateRecorder() => Recorder = new ContributionRecorder(Identity.Name);

        /// <summary>
        /// Marks the plugin as failed: discards every builder (each in its own try; a throwing Discard is an
        /// application bug
        /// made visible in the reason, never silent), then the recorder; releases its count on the file.
        /// </summary>
        /// <param name="reason">One-line reason.</param>
        internal void Fail(string reason)
        {
            foreach (IPluginBuilderStage builder in Builders)
            {
                try
                {
                    builder.Discard();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    reason += "; discard failed: " + PluginFailures.Describe(ex);
                }
            }

            Recorder?.Discard();
            if (State == PluginState.Loaded && Instance is not null)
            {
                _Slot?.RemoveActive();
            }

            State = PluginState.Failed;
            Reason = reason;
            Instance = null;
        }

        /// <summary>Commits every builder, then the recorder; a throw fails the plugin and withdraws what was
        /// committed.</summary>
        internal void Commit()
        {
            long start = Stopwatch.GetTimestamp();
            try
            {
                foreach (IPluginBuilderStage builder in Builders)
                {
                    builder.Commit();
                }

                Recorder!.Commit(); // Non-null: an active plugin was configured, which created the recorder.
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // The containment boundary for the commit (a contested name, a failing probe): this plugin fails, the
                // others continue.
                Fail("Registration failed: " + PluginFailures.Describe(ex));
            }
            finally
            {
                AddTime(start);
            }
        }

        /// <summary>The record of the final state.</summary>
        /// <returns>The record; contributions and instance only when Loaded.</returns>
        internal PluginRecord ToRecord()
        {
            bool loaded = State == PluginState.Loaded && Instance is not null;
            IReadOnlyList<ContributionEntry> contributions = loaded && Recorder is not null
                ? Recorder.Snapshot()
                : [];
            return new PluginRecord(Identity, State, loaded
                ? null
                : Reason, Stopwatch.GetElapsedTime(0, _Ticks), contributions,
                Row.Licenses, loaded ? Instance : null);
        }
    }

    /// <summary>The load context of one plugin file and how many of its plugins are loaded. Single-threaded per
    /// load.</summary>
    private sealed class AssemblySlot
    {
        /// <summary>The load context; <see langword="null"/> after a load problem.</summary>
        private PluginLoadContext? _Context;

        /// <summary>The file's load time not yet booked on a plugin.</summary>
        private long _LoadTicks;

        /// <summary>Loaded plugins of the file.</summary>
        private int _Active;

        /// <summary>The loaded assembly; <see langword="null"/> after a load problem.</summary>
        internal Assembly? Assembly { get; private set; }

        /// <summary>Why the file cannot load; <see langword="null"/> when it loaded.</summary>
        internal string? LoadProblem { get; private set; }

        /// <summary>Loads the file into its own collectible context and checks it against the application's
        /// contract.</summary>
        /// <param name="path">The plugin file.</param>
        /// <returns>The slot, with an assembly or a load problem.</returns>
        internal static AssemblySlot Open(string path)
        {
            AssemblySlot slot = new();
            long start = Stopwatch.GetTimestamp();
            PluginLoadContext context = new(path);
            try
            {
                slot.Assembly = context.LoadFromAssemblyPath(path);
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                // The assembly is a file somebody else wrote: whatever the runtime says about it (a damaged image, a
                // missing
                // dependency, a locked file) fails the plugins of this file and nobody else.
                context.Unload();
                slot.LoadProblem = "assembly could not be loaded: " + PluginFailures.Describe(ex);
                return slot;
            }

            // A plugin built against a newer contract or framework than this application cannot bind its references,
            // and the
            // runtime would only say later that the entry type was "not found". The check reads metadata only, before
            // any
            // plugin code runs, and fails every entry type of the file with one reason that names both versions.
            if (PluginLoadContext.TryFindNewerSharedReference(slot.Assembly, out string? versionProblem))
            {
                context.Unload();
                slot.Assembly = null;
                slot.LoadProblem = versionProblem;
                return slot;
            }

            slot._Context = context;
            slot._LoadTicks = Stopwatch.GetTimestamp() - start;
            return slot;
        }

        /// <summary>Returns the unbooked load time and clears it.</summary>
        /// <returns>Stopwatch ticks.</returns>
        internal long TakeLoadTicks()
        {
            long ticks = _LoadTicks;
            _LoadTicks = 0;
            return ticks;
        }

        /// <summary>Counts a constructed plugin of the file.</summary>
        internal void AddActive() => _Active++;

        /// <summary>Counts a plugin of the file that failed after it was constructed.</summary>
        internal void RemoveActive() => _Active--;

        /// <summary>
        /// Starts the release of the load context when no plugin of the file is loaded, or keeps it for the process in
        /// <see cref="_LiveContexts"/> when the file has one. Called once per slot, at the end of a load.
        /// </summary>
        internal void UnloadIfUnused()
        {
            if (_Context is null)
            {
                return;
            }

            // A file without a loaded plugin is of no use: release its context. A file with one must stay loadable: the
            // runtime
            // unloads a collectible context whose object nobody references, so the process-lifetime list keeps it.
            if (_Active == 0)
            {
                _Context.Unload();
            }
            else
            {
                lock (_LiveContextsLock)
                {
                    _LiveContexts.Add(_Context);
                }
            }

            _Context = null;
        }
    }

    #endregion
}
