// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>
/// What the web package needs at run time, reached by plugin builders through <see cref="WebBuilderAccess"/>: the page
/// components,
/// the logger factory, the window count, and the run-time parts set when the session starts.
/// </summary>
/// <remarks>Thread safety: each run-time part is written once with <c>Volatile.Write</c> before the host listens and
/// read with
/// <c>Volatile.Read</c> by request and command threads; the page map is copy-on-write. <c>Token</c>, <c>StartLinks</c>,
/// and
/// <c>Sessions</c> stay null without an HTTP listener.</remarks>
internal sealed class WebRegistrations
{
    #region State

    /// <summary>The composition, once composed.</summary>
    private CoreComposition? _Composition;

    /// <summary>The stop of the run.</summary>
    private AppStop? _Stop;

    /// <summary>The access token, with a listener.</summary>
    private AccessToken? _Token;

    /// <summary>The start links, with a listener.</summary>
    private StartLinks? _StartLinks;

    /// <summary>The sessions, with a listener.</summary>
    private AccessSessions? _Sessions;

    /// <summary>The agent parts, once the session started.</summary>
    private AgentParts? _Agents;

    /// <summary>The loopback root the host listens on, once it listens.</summary>
    private Uri? _Root;

    /// <summary>1 after <see cref="Freeze"/>.</summary>
    private int _Frozen;

    /// <summary>The value of <see cref="ListProbes"/>.</summary>
    private bool _ListProbes;

    /// <summary>Creates the registrations of one builder: the redactor and the logger factory exist before the
    /// host.</summary>
    internal WebRegistrations()
    {
        Redactor = new();
        LoggerProvider = new BaseLoggerProvider(TimeProvider.System, Redactor);
        Loggers = new LoggerFactory([LoggerProvider]);
        Access = new WebBuilderAccess(this);
        MenuEntries = new AppMenuEntries(Shell, () => Composition);
    }

    /// <summary>The application's app menu entries added while it runs (one per run, injected as a singleton by the web
    /// host).</summary>
    internal AppMenuEntries MenuEntries { get; }

    /// <summary>The handle plugin builders get.</summary>
    internal WebBuilderAccess Access { get; }

    /// <summary>Page id → component type.</summary>
    internal WebPageMap Pages { get; } = new();

    /// <summary>The status, app menu, guide, welcome, and about contributions.</summary>
    internal ShellContributions Shell { get; } = new();

    /// <summary>Popup type id → view.</summary>
    internal PopupViewMap Popups { get; } = new();

    /// <summary>The widget types with their views (the application's at build, a plugin's at its commit).</summary>
    internal WidgetCatalog Widgets { get; } = new();

    /// <summary>The latest status line of every widget, for every window.</summary>
    internal WidgetStatusBoard WidgetStatus { get; } = new();

    /// <summary>The dashboard page id the application set, or null; fixed at build.</summary>
    internal string? DashboardPageId { get; set; }

    /// <summary>The start mode of this run; set before the host starts.</summary>
    internal StartMode Mode { get; set; } = StartMode.Web;

    /// <summary>The redactor of the live secrets.</summary>
    internal SecretRedactor Redactor { get; }

    /// <summary>The one provider of diagnostic logging.</summary>
    internal BaseLoggerProvider LoggerProvider { get; }

    /// <summary>The logger factory over the provider; plugin builders get it before the host exists.</summary>
    internal ILoggerFactory Loggers { get; }

    /// <summary>The open windows (circuits).</summary>
    internal WindowCounter Windows { get; } = new();

    /// <summary>The open window connections, aborted at the stop.</summary>
    internal WindowConnections Connections { get; } = new();

    /// <summary>Whether <see cref="Freeze"/> ran.</summary>
    internal bool IsFrozen => Volatile.Read(ref _Frozen) == 1;

    /// <summary>The frozen style choices; set by <c>Build</c>.</summary>
    internal StyleChoices Style { get; set; } = new([], [], null);

    /// <summary>The base component sheet; set by <c>Build</c>.</summary>
    internal BaseStylesheet? BaseSheet { get; set; }

    /// <summary>The icons of this application, the bundled ones and its own; set by <c>Build</c>
    /// (<see cref="ShellBuilder"/>) and
    /// registered as a singleton by the web host. The bundled set alone until then.</summary>
    /// <remarks>Thread safety: written once on the building thread before <see cref="Freeze"/>, whose volatile write
    /// publishes it;
    /// the catalog is immutable.</remarks>
    internal IconCatalog Icons { get; set; } = IconCatalog.Bundled;

    /// <summary>Whether every <see cref="Lists.VirtualList{TItem}"/> of the run emits its probe output for UI tests:
    /// the
    /// <c>data-pending</c> attribute (calls of the browser module not answered yet) and the <c>ni-list-ack</c> event
    /// per answered
    /// call. Off by default, so a normal run renders neither; the base's own UI tests turn it on in code through
    /// <c>InternalsVisibleTo</c> (there is no command-line or setting switch).</summary>
    /// <exception cref="InvalidOperationException">Set after <see cref="Freeze"/> (<c>Build</c> ran).</exception>
    /// <remarks>Thread safety: written only on the building thread before <see cref="Freeze"/>, whose volatile write
    /// publishes it;
    /// the circuits read it after the host started, so they see the final value (immutable after build). Each list
    /// renders it as
    /// <c>data-probes</c> for its browser module.</remarks>
    internal bool ListProbes
    {
        get => _ListProbes;
        set
        {
            if (IsFrozen)
            {
                throw new InvalidOperationException("The list probes are fixed when the application is built: Build() ran.");
            }

            _ListProbes = value;
        }
    }

    /// <summary>Freezes the builder-time registrations.</summary>
    internal void Freeze() => Volatile.Write(ref _Frozen, 1);

    #endregion

    #region Run-time parts

    /// <summary>The composition of this run.</summary>
    internal CoreComposition? Composition
    {
        get => Volatile.Read(ref _Composition);
        set => Volatile.Write(ref _Composition, value);
    }

    /// <summary>The stop of this run.</summary>
    internal AppStop? Stop
    {
        get => Volatile.Read(ref _Stop);
        set => Volatile.Write(ref _Stop, value);
    }

    /// <summary>The access token, or null without a listener.</summary>
    internal AccessToken? Token
    {
        get => Volatile.Read(ref _Token);
        set => Volatile.Write(ref _Token, value);
    }

    /// <summary>The start links, or null without a listener.</summary>
    internal StartLinks? StartLinks
    {
        get => Volatile.Read(ref _StartLinks);
        set => Volatile.Write(ref _StartLinks, value);
    }

    /// <summary>The sessions, or null without a listener.</summary>
    internal AccessSessions? Sessions
    {
        get => Volatile.Read(ref _Sessions);
        set => Volatile.Write(ref _Sessions, value);
    }

    /// <summary>The agent parts (client list, slots, HTTP limits), or null before the session started.</summary>
    internal AgentParts? Agents
    {
        get => Volatile.Read(ref _Agents);
        set => Volatile.Write(ref _Agents, value);
    }

    /// <summary>The loopback root <c>http://127.0.0.1:{port}/</c> the host listens on (the printed address without a
    /// start key), or
    /// null before it listens. The Welcome page shows it.</summary>
    internal Uri? Root
    {
        get => Volatile.Read(ref _Root);
        set => Volatile.Write(ref _Root, value);
    }

    /// <summary>The status field <c>agentClients</c>: the rows of the agent client list; 0 before the
    /// session.</summary>
    /// <returns>The count.</returns>
    internal int ReadAgentClients() => Agents is { } agents
        ? agents.Clients.Count
        : 0;

    /// <summary>The status field <c>agentClientsUnlisted</c>: open agent connections over agent.clientsListed; 0 before
    /// the session.</summary>
    /// <returns>The count.</returns>
    internal int ReadAgentClientsUnlisted() => Agents is { } agents
        ? agents.Clients.Unlisted
        : 0;

    #endregion
}

/// <summary>Page id → component type; copy-on-write. Thread-safe.</summary>
internal sealed class WebPageMap
{
    /// <summary>The map.</summary>
    private ImmutableDictionary<string, Type> _Map = ImmutableDictionary.Create<string, Type>(StringComparer.Ordinal);

    /// <summary>Adds one page component.</summary>
    /// <param name="id">The page id.</param>
    /// <param name="component">The component type.</param>
    public void Add(string id, Type component) => ImmutableInterlocked.Update(ref _Map, static (map, entry) => map
        .SetItem(entry.Key, entry.Value),
        new KeyValuePair<string, Type>(id, component));

    /// <summary>Adds the page components of a plugin's commit, all or none: an id that has a component already refuses
    /// the whole
    /// set, so a refused plugin never replaces the view of an existing page.</summary>
    /// <param name="pages">The pages.</param>
    /// <exception cref="InvalidOperationException">An id has a component already; nothing was added.</exception>
    public void AddNew(IReadOnlyList<KeyValuePair<string, Type>> pages) =>
        ImmutableInterlocked.Update(ref _Map, static (map, entries) => ViewMaps.AddNew(map, entries, "page"), pages);

    /// <summary>Withdraws page components that <see cref="AddNew"/> added, when the core then refused the
    /// plugin.</summary>
    /// <param name="ids">The page ids.</param>
    public void Remove(IEnumerable<string> ids) => ImmutableInterlocked.Update(ref _Map, static (map, keys) => map
        .RemoveRange(keys), ids);

    /// <summary>The component of a page.</summary>
    /// <param name="id">The page id.</param>
    /// <param name="component">The component type.</param>
    /// <returns><see langword="true"/> when known.</returns>
    public bool TryGet(string id, [NotNullWhen(true)] out Type? component) => Volatile.Read(ref _Map).TryGetValue(id,
        out component);
}

/// <summary>The open windows (Blazor circuits): their number, and the circuits whose connection is up, so the stop can
/// wait until the
/// windows that were connected when it began have ended (<see cref="EndConnectedAsync"/>).</summary>
/// <remarks>Thread safety: the circuit handlers of all windows call in from their own threads. The number is one
/// interlocked
/// counter. The connected set, the ending set, and its completion live under one <see cref="Lock"/> whose sections only
/// touch the
/// sets (no I/O, no callback); the completion is signalled after the lock is left and runs its continuations
/// asynchronously.
/// Rejected: a concurrent dictionary (the snapshot of the stop and the removal of a closed circuit must be one step
/// against each
/// other, or a circuit that closes during the snapshot would be waited for in vain).</remarks>
/// <seealso cref="WindowCircuitHandler"/>
internal sealed class WindowCounter
{
    #region State

    /// <summary>The count.</summary>
    private int _Count;

    /// <summary>Guards <see cref="_Connected"/>, <see cref="_Ending"/>, and <see cref="_Ended"/>.</summary>
    private readonly Lock _Gate = new();

    /// <summary>The circuits whose connection is up.</summary>
    private readonly HashSet<string> _Connected = new(StringComparer.Ordinal);

    /// <summary>The circuits that were connected when the stop began and have not closed yet; null before the
    /// stop.</summary>
    private HashSet<string>? _Ending;

    /// <summary>Completes when <see cref="_Ending"/> is empty; null before the stop.</summary>
    private TaskCompletionSource? _Ended;

    #endregion

    #region Count

    /// <summary>The open windows now, a disconnected window the server still keeps for a reconnect included.</summary>
    public int Count => Volatile.Read(ref _Count);

    /// <summary>One window opened.</summary>
    public void Opened() => Interlocked.Increment(ref _Count);

    /// <summary>One window closed: its circuit was disposed. Completes <see cref="EndConnectedAsync"/> when it was the
    /// last window that
    /// was connected when the stop began.</summary>
    /// <param name="circuit">The circuit id (<see cref="Circuit.Id"/>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="circuit"/> is null.</exception>
    public void Closed(string circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        _ = Interlocked.Decrement(ref _Count);
        TaskCompletionSource? ended = null;
        lock (_Gate)
        {
            _ = _Connected.Remove(circuit);
            if (_Ending is { } ending && ending.Remove(circuit) && ending.Count == 0)
            {
                ended = _Ended;
            }
        }

        _ = ended?.TrySetResult();
    }

    #endregion

    #region Connections and the end at the stop

    /// <summary>The connection of a circuit is up: at its start and after a reconnect.</summary>
    /// <param name="circuit">The circuit id.</param>
    /// <exception cref="ArgumentNullException"><paramref name="circuit"/> is null.</exception>
    public void ConnectionUp(string circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        lock (_Gate)
        {
            _ = _Connected.Add(circuit);
        }
    }

    /// <summary>The connection of a circuit went down; the server may keep the circuit for a reconnect.</summary>
    /// <param name="circuit">The circuit id.</param>
    /// <exception cref="ArgumentNullException"><paramref name="circuit"/> is null.</exception>
    /// <remarks>A circuit in <see cref="_Ending"/> stays there: at the stop the connection goes down first and the
    /// circuit closes
    /// after it.</remarks>
    public void ConnectionDown(string circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        lock (_Gate)
        {
            _ = _Connected.Remove(circuit);
        }
    }

    /// <summary>Takes the circuits connected now as the ones the stop waits for; call it once, before the window
    /// connections are
    /// aborted. A later call returns the same task.</summary>
    /// <returns>A task that completes when each of those circuits has closed; completed when none is connected. A
    /// circuit that was
    /// already disconnected is not waited for: the server keeps it until its retention ends, and nothing public ends it
    /// sooner.</returns>
    public Task EndConnectedAsync()
    {
        TaskCompletionSource ended;
        lock (_Gate)
        {
            if (_Ended is { } started)
            {
                return started.Task;
            }

            _Ending = new HashSet<string>(_Connected, StringComparer.Ordinal);
            _Ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ended = _Ended;
            if (_Ending.Count == 0)
            {
                _ = ended.TrySetResult();
            }
        }

        return ended.Task;
    }

    #endregion
}

/// <summary>The all-or-none add of the view maps a plugin's commit writes. Stateless.</summary>
internal static class ViewMaps
{
    /// <summary>Adds entries whose keys are all new, or throws without a change.</summary>
    /// <typeparam name="TValue">The view type.</typeparam>
    /// <param name="map">The current map.</param>
    /// <param name="entries">The entries to add.</param>
    /// <param name="kind">The kind for the sentence: <c>page</c> or <c>popup</c>.</param>
    /// <returns>The new map.</returns>
    /// <exception cref="InvalidOperationException">A key is in the map already; the caller's map stays as it
    /// was.</exception>
    internal static ImmutableDictionary<string, TValue> AddNew<TValue>(ImmutableDictionary<string, TValue> map,
        IReadOnlyList<KeyValuePair<string, TValue>> entries, string kind)
    {
        // Check every key before adding any, so a refusal leaves the published map untouched.
        foreach (KeyValuePair<string, TValue> entry in entries)
        {
            if (map.ContainsKey(entry.Key))
            {
                throw new InvalidOperationException(Invariant($"The {kind} view {entry.Key} exists already."));
            }
        }

        return map.AddRange(entries);
    }
}
