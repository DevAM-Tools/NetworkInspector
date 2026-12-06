// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents;

/// <summary>Where an agent client talks to the application.</summary>
public enum AgentSurface
{
    /// <summary>REST under /api/ without the command-line label.</summary>
    Rest,

    /// <summary>MCP over HTTP (/mcp) or over standard streams.</summary>
    Mcp,

    /// <summary>The application's own command line attached to this instance (label X-Ni-Client: cli).</summary>
    Cli,
}

/// <summary>One connected agent client as agents read it.</summary>
/// <param name="Surface">Where the client talks to the application.</param>
/// <param name="Name">The name the client states (User-Agent header, or the MCP client name of a stdio session); at
/// most 100
/// characters, control and format characters replaced; <c>(not stated)</c> when absent. Untrusted: the client chooses
/// it.</param>
/// <param name="ConnectedSince">When the first agent request of the connection arrived.</param>
/// <param name="LastRequest">When its latest agent request arrived.</param>
/// <param name="Requests">Agent requests served on this connection so far, the current one included.</param>
public sealed record AgentClientItem(AgentSurface Surface, [property: UntrustedText] string Name,
    DateTimeOffset ConnectedSince,
    DateTimeOffset LastRequest, long Requests);

/// <summary>The connected agent clients of this run.</summary>
/// <remarks>
/// Thread safety: a ConcurrentDictionary keyed by connection id (requests of many connections arrive in parallel; adds
/// and
/// removals are rare against reads of one row per request); per row the count and the last time change with Interlocked
/// (count) and a compare-exchange maximum (ticks), so a request costs one dictionary read and two atomics, no lock and
/// no
/// allocation after the row exists. Adds, removals, the connection items mark, and the unlisted count change under one
/// Lock
/// (<see cref="_RowsLock"/>) with a short section (no I/O, no callback), because the check against agent.clientsListed
/// and the
/// add must be one step (else two connections could both take the last free row); a connection takes it at most a few
/// times in
/// its life. Version moves on every add, remove, and unlisted change; Changed is raised on those only (never per
/// request), each
/// handler in its own try, outside any lock.
/// <para>Security: a local client could open many connections to grow the list (memory). Mitigation: the limit
/// agent.clientsListed (default 1,000 rows of about 200 bytes; end user in Settings, settings.set, --set; secure by
/// default: any
/// local process can open connections). A connection over it is served but gets no row: its connection items carry an
/// unlisted
/// mark, the count Unlisted rises, and the first refusal of a run of refusals emits one Warning with the hit sentence;
/// the mark
/// is cleared, and the row added, at the connection's next request once a row is free; a close lowers Unlisted. A name
/// is cut to
/// 100 characters. Rejected: no limit (the list would grow with every connection a local process keeps open); evicting
/// the
/// oldest row (it would hide a client that is still connected while the list claims to be complete). Residual risk:
/// below the
/// limit the list memory follows the open connections. The name is attacker-chosen: control and format characters
/// (Unicode
/// categories Cc and Cf, among them U+202E) become U+FFFD, so it cannot forge lines or reverse the text around it, and
/// agents
/// see it marked untrusted.</para>
/// </remarks>
/// <param name="time">The clock of the times.</param>
/// <param name="messages">Where the limit Warning and failing handlers go.</param>
/// <param name="listed">The live holder of agent.clientsListed.</param>
internal sealed class AgentClients(TimeProvider time, IMessageSink messages, Limit listed)
{
    #region State

    /// <summary>The source of the Warning and of handler failures.</summary>
    internal const string Source = "Agent access";

    /// <summary>The shown name of a client that states none.</summary>
    internal const string NotStated = "(not stated)";

    /// <summary>The longest shown name in UTF-16 code units.</summary>
    private const int _MaxName = 100;

    /// <summary>The key of the unlisted mark in the connection items; an object only this class holds.</summary>
    private static readonly object _UnlistedMark = new();

    /// <summary>Rows by connection id (or a session key).</summary>
    private readonly ConcurrentDictionary<string, Row> _Rows = new(StringComparer.Ordinal);

    /// <summary>Guards the limit check with the add, removals, the marks, <see cref="_HttpRows"/>, and
    /// <see cref="_Unlisted"/>.</summary>
    private readonly Lock _RowsLock = new();

    /// <summary>HTTP rows listed (sessions excluded: they never count against the limit). Written under the
    /// lock.</summary>
    private int _HttpRows;

    /// <summary>Open connections with the unlisted mark. Written under the lock, read with Volatile.</summary>
    private int _Unlisted;

    /// <summary>The version of the list.</summary>
    private long _Version;

    /// <summary>The arrival order of rows, for the oldest-first read; taken with Interlocked before the lock.</summary>
    private long _Order;

    /// <summary>1 while the next refusal may emit the Warning; re-armed when a row is added.</summary>
    private int _NoticeArmed = 1;

    #endregion

    #region Reads

    /// <summary>Open agent connections that carry the unlisted mark: served, but over
    /// <c>agent.clientsListed</c>.</summary>
    public int Unlisted => Volatile.Read(ref _Unlisted);

    /// <summary>Rows listed now (sessions included).</summary>
    public int Count => _Rows.Count;

    /// <summary>Moves on every add and remove and every unlisted change; the version of the paged read.</summary>
    public long Version => Interlocked.Read(ref _Version);

    /// <summary>Raised after a row was added or removed, or <see cref="Unlisted"/> changed; never per
    /// request.</summary>
    public event EventHandler? Changed;

    /// <summary>The rows, oldest connection first, as a snapshot.</summary>
    /// <returns>A new list.</returns>
    public IReadOnlyList<AgentClientItem> Read() => [.. _Rows.Values.OrderBy(static row => row.Order).Select(
        static row => row.ToItem())];

    #endregion

    #region HTTP connections

    /// <summary>Records an agent request on connection <paramref name="connectionId"/>: adds its row at the first
    /// request
    /// (surface and name taken from this request) when fewer than <c>agent.clientsListed</c> rows are listed, else
    /// marks the
    /// connection unlisted in <paramref name="connectionItems"/>; raises the count and the last time of a listed
    /// row.</summary>
    /// <param name="connectionId">The connection id.</param>
    /// <param name="connectionItems">The items of the connection, which hold the unlisted mark until the connection
    /// closes.</param>
    /// <param name="surface">The surface of this request.</param>
    /// <param name="statedName">The User-Agent value, or null.</param>
    public void Touch(string connectionId, IDictionary<object, object?> connectionItems, AgentSurface surface,
        string? statedName)
    {
        ArgumentNullException.ThrowIfNull(connectionId);
        ArgumentNullException.ThrowIfNull(connectionItems);
        long now = time.GetUtcNow().UtcTicks;

        // Hot path: a listed connection is counted lock-free.
        if (_Rows.TryGetValue(connectionId, out Row? listedRow))
        {
            listedRow.Touch(now);
            return;
        }

        // The limit check and the add are one step under the lock; the name is cleaned before it.
        Row candidate = new(surface, CleanName(statedName), null, now, Interlocked.Increment(ref _Order));
        long ceiling = listed.Ceiling;
        bool changed = false;
        bool refused = false;
        int countAtRefusal = 0;
        lock (_RowsLock)
        {
            if (_Rows.TryGetValue(connectionId, out Row? raced))
            {
                raced.Touch(now);
                return;
            }

            if (_HttpRows < ceiling)
            {
                _Rows[connectionId] = candidate;
                _HttpRows++;
                if (connectionItems.Remove(_UnlistedMark))
                {
                    _Unlisted--;
                }

                Volatile.Write(ref _NoticeArmed, 1);
                changed = true;
            }
            else if (!connectionItems.ContainsKey(_UnlistedMark))
            {
                connectionItems[_UnlistedMark] = _UnlistedMark;
                _Unlisted++;
                changed = true;
                refused = true;
                countAtRefusal = _HttpRows;
            }

            if (changed)
            {
                _ = Interlocked.Increment(ref _Version);
            }
        }

        // After the lock: one Warning per run of refusals, then the change notice.
        if (refused && Interlocked.Exchange(ref _NoticeArmed, 0) == 1)
        {
            messages.Emit(MessageType.Warning, Source, BaseAppLimits.HitMessage(listed,
                Invariant($"An agent client connected while {countAtRefusal} clients were listed")));
        }

        if (changed)
        {
            _RaiseChanged();
        }
    }

    /// <summary>Removes the row of a closed connection, or lowers <see cref="Unlisted"/> when the items carry the
    /// unlisted mark;
    /// no-op when the connection carried no agent request.</summary>
    /// <param name="connectionId">The connection id.</param>
    /// <param name="connectionItems">The items of the connection.</param>
    public void Closed(string connectionId, IDictionary<object, object?> connectionItems)
    {
        ArgumentNullException.ThrowIfNull(connectionId);
        ArgumentNullException.ThrowIfNull(connectionItems);

        // Fast path for every connection that carried no agent request (the window, its files): no lock. The
        // connection's
        // requests have ended when Kestrel calls this, so its items are not touched concurrently.
        if (!_Rows.ContainsKey(connectionId) && !connectionItems.ContainsKey(_UnlistedMark))
        {
            return;
        }

        bool changed = false;
        lock (_RowsLock)
        {
            if (connectionItems.Remove(_UnlistedMark))
            {
                _Unlisted--;
                changed = true;
            }
            else if (_Rows.TryRemove(connectionId, out _))
            {
                _HttpRows--;
                changed = true;
            }

            if (changed)
            {
                _ = Interlocked.Increment(ref _Version);
            }
        }

        if (changed)
        {
            _RaiseChanged();
        }
    }

    #endregion

    #region Sessions

    /// <summary>Lists a stdio session while the returned handle is not disposed; <paramref name="name"/> is read at
    /// each list
    /// read (the MCP client name is known only after the session's initialize call). Sessions never count against the
    /// limit.</summary>
    /// <param name="surface">The surface.</param>
    /// <param name="name">Reads the stated name.</param>
    /// <returns>The handle; dispose it when the session ends.</returns>
    public IDisposable AddSession(AgentSurface surface, Func<string?> name)
    {
        ArgumentNullException.ThrowIfNull(name);
        long now = time.GetUtcNow().UtcTicks;
        long order = Interlocked.Increment(ref _Order);
        string key = Invariant($"session:{order}");
        Row row = new(surface, NotStated, name, now, order);
        lock (_RowsLock)
        {
            _Rows[key] = row;
            _ = Interlocked.Increment(ref _Version);
        }

        _RaiseChanged();
        return new SessionHandle(this, key);
    }

    /// <summary>Records one request of a stdio session (the tool calls), for its count and last time.</summary>
    /// <param name="session">The handle of <see cref="AddSession"/>.</param>
    public void TouchSession(IDisposable session)
    {
        if (session is SessionHandle handle && _Rows.TryGetValue(handle.Key, out Row? row))
        {
            row.Touch(time.GetUtcNow().UtcTicks);
        }
    }

    /// <summary>Removes a session row.</summary>
    /// <param name="key">The session key.</param>
    private void _RemoveSession(string key)
    {
        bool removed;
        lock (_RowsLock)
        {
            removed = _Rows.TryRemove(key, out _);
            if (removed)
            {
                _ = Interlocked.Increment(ref _Version);
            }
        }

        if (removed)
        {
            _RaiseChanged();
        }
    }

    #endregion

    #region Rules

    /// <summary>Whether the request carries exactly one <c>X-Ni-Client</c> value equal to <c>cli</c> (ordinal): a
    /// label, never a
    /// proof (the access gate still applies). One home of the rule for the surface here and the command origin
    /// (<see cref="CommandOrigin.Cli"/>).</summary>
    /// <param name="request">The request.</param>
    /// <returns><see langword="true"/> for the command-line label.</returns>
    internal static bool IsCliLabel(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        StringValues label = request.Headers["X-Ni-Client"];
        return label.Count == 1 && string.Equals(label[0], "cli", StringComparison.Ordinal);
    }

    /// <summary>The shown name of a stated client name: Cc and Cf characters → U+FFFD, at most 100 UTF-16 code units
    /// without
    /// splitting a surrogate pair, <c>(not stated)</c> when null or empty.</summary>
    /// <param name="statedName">The name as stated.</param>
    /// <returns>The shown name.</returns>
    internal static string CleanName(string? statedName)
    {
        if (string.IsNullOrEmpty(statedName))
        {
            return NotStated;
        }

        int length = Math.Min(statedName.Length, _MaxName);
        if (length < statedName.Length && char.IsHighSurrogate(statedName[length - 1]))
        {
            length--;
        }

        return string.Create(length, statedName, static (span, source) =>
        {
            for (int index = 0; index < span.Length; index++)
            {
                char c = source[index];
                UnicodeCategory category = char.GetUnicodeCategory(c);
                span[index] = category is UnicodeCategory.Control or UnicodeCategory.Format
                    ? '�'
                    : c;
            }
        });
    }

    #endregion

    /// <summary>Raises <see cref="Changed"/>, each handler in its own try; a failing handler is one Error
    /// message.</summary>
    private void _RaiseChanged()
    {
        if (Changed is not { } handlers)
        {
            return;
        }

        foreach (EventHandler handler in handlers.GetInvocationList().Cast<EventHandler>())
        {
            try
            {
                handler(this, EventArgs.Empty);
            }
            catch (Exception exception)
            {
                messages.Emit(MessageType.Error, Source, Invariant($"A handler of the agent client list failed: {exception.GetType().Name}"), exception);
            }
        }
    }

    /// <summary>One listed client. Thread safety: the count and the last time change with atomics only.</summary>
    /// <param name="surface">The surface.</param>
    /// <param name="name">The cleaned name of an HTTP client.</param>
    /// <param name="sessionName">Reads the name of a stdio session, or null.</param>
    /// <param name="first">The ticks of the first request.</param>
    /// <param name="order">The arrival order.</param>
    private sealed class Row(AgentSurface surface, string name, Func<string?>? sessionName, long first, long order)
    {
        /// <summary>Requests so far.</summary>
        private long _Requests = sessionName is null ? 1 : 0;

        /// <summary>The ticks of the first request.</summary>
        private readonly long _First = first;

        /// <summary>The ticks of the latest request.</summary>
        private long _LastTicks = first;

        /// <summary>The arrival order.</summary>
        public long Order { get; } = order;

        /// <summary>Counts one request and moves the last time forward (never back).</summary>
        /// <param name="now">The ticks of the request.</param>
        public void Touch(long now)
        {
            _ = Interlocked.Increment(ref _Requests);
            long seen = Volatile.Read(ref _LastTicks);
            while (now > seen)
            {
                long previous = Interlocked.CompareExchange(ref _LastTicks, now, seen);
                if (previous == seen)
                {
                    return;
                }

                seen = previous;
            }
        }

        /// <summary>The item agents read.</summary>
        /// <returns>The item.</returns>
        public AgentClientItem ToItem() => new(surface, sessionName is null ? name : CleanName(sessionName()),
            new DateTimeOffset(_First, TimeSpan.Zero), new DateTimeOffset(Volatile.Read(ref _LastTicks), TimeSpan.Zero),
                Interlocked.Read(ref _Requests));
    }

    /// <summary>The handle of a listed stdio session.</summary>
    /// <param name="owner">The list.</param>
    /// <param name="key">The row key.</param>
    private sealed class SessionHandle(AgentClients owner, string key) : IDisposable
    {
        /// <summary>1 after dispose.</summary>
        private int _Disposed;

        /// <summary>The row key.</summary>
        public string Key { get; } = key;

        /// <summary>Removes the row once.</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _Disposed, 1) == 0)
            {
                owner._RemoveSession(Key);
            }
        }
    }
}
