// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Licenses;

/// <summary>The state of the license gate.</summary>
public enum LicenseGateState : byte
{
    /// <summary>The licenses of this inventory are not accepted yet.</summary>
    Closed,

    /// <summary>Accepted and remembered by the marker file.</summary>
    Accepted,

    /// <summary>Accepted, but the marker could not be written: the next start asks again.</summary>
    AcceptedThisRunOnly,

    /// <summary>The inventory cannot be read; nothing can be accepted (the reason says why).</summary>
    Broken,
}

/// <summary>The answer of an acceptance.</summary>
/// <param name="Hash">The hash of the accepted inventory.</param>
/// <param name="State">The gate state afterwards.</param>
/// <param name="MarkerProblem">Why the marker could not be written, or <see langword="null"/>.</param>
public sealed record LicenseAcceptResult(string Hash, LicenseGateState State, string? MarkerProblem);

/// <summary>
/// The license gate: the inventory of the application and its admitted plugins, its hash, and whether this person
/// accepted it.
/// No plugin code runs and no gated command answers before it opens. Thread-safe: the state changes only by
/// compare-exchange
/// from <see cref="LicenseGateState.Closed"/>, so <see cref="Changed"/> and the plugin load run once.
/// </summary>
/// <remarks>The acceptance is remembered by a marker file per hash (<see cref="LicenseMarker"/>); another process that
/// accepts
/// opens this gate too: a gate miss re-reads the marker, and a file watcher on the marker folder does the same without
/// a call.
/// <para>Architecture: docs/architecture.md § BaseApp.Core (start sequence, acceptance).</para></remarks>
/// <seealso cref="LicenseAcceptResult"/>
public sealed class LicenseGate : ICommandGate
{
    #region State

    /// <summary>The settings folder.</summary>
    private readonly string _SettingsFolder;

    /// <summary>Where the opening, a damaged marker, and an unwritable marker are reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>Completed when the gate opens; continuations run asynchronously.</summary>
    private readonly TaskCompletionSource _Opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The state as <see cref="LicenseGateState"/>; changed only by compare-exchange from Closed.</summary>
    private int _State;

    /// <summary>Why the marker could not be written, after an acceptance for this run only.</summary>
    private volatile string? _MarkerProblem;

    /// <summary>Watches the marker folder for an acceptance by another process; null when not watching.</summary>
    private FileSystemWatcher? _Watcher;

    /// <summary>Creates the gate and reads the marker once.</summary>
    /// <param name="settingsFolder">The settings folder.</param>
    /// <param name="inventory">The application inventory merged with the admitted plugins.</param>
    /// <param name="brokenReason">Why the inventory is unusable, or null.</param>
    /// <param name="messages">The hub.</param>
    /// <exception cref="ArgumentNullException">An argument except <paramref name="brokenReason"/> is null.</exception>
    internal LicenseGate(string settingsFolder, LicenseInventory inventory, string? brokenReason, IMessageSink messages)
    {
        ArgumentNullException.ThrowIfNull(settingsFolder);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(messages);
        _SettingsFolder = settingsFolder;
        _Messages = messages;
        Inventory = inventory;
        Hash = LicenseHash.Compute(inventory.Entries);
        BrokenReason = brokenReason;
        if (brokenReason is not null)
        {
            _State = (int)LicenseGateState.Broken;
            return;
        }

        if (LicenseMarker.IsValid(settingsFolder, Hash, out bool damaged))
        {
            _State = (int)LicenseGateState.Accepted;
            _ = _Opened.TrySetResult();
            return;
        }

        if (damaged)
        {
            _Messages.Emit(MessageType.Warning, "licenses",
                Invariant($"The acceptance marker {LicenseMarker.PathOf(settingsFolder, Hash)} is damaged; the licenses must be accepted again."));
        }

        _Watch();
    }

    /// <summary>The state now.</summary>
    public LicenseGateState State => (LicenseGateState)Volatile.Read(ref _State);

    /// <summary>The hash of <see cref="Inventory"/>: 64 lower-case hexadecimal characters.</summary>
    public string Hash { get; }

    /// <summary>Why the inventory cannot be accepted, or <see langword="null"/>.</summary>
    public string? BrokenReason { get; }

    /// <summary>The inventory of the application plus its admitted plugins.</summary>
    public LicenseInventory Inventory { get; }

    /// <summary>Whether the licenses are accepted (remembered or for this run). A closed gate re-reads the marker when
    /// no watcher
    /// runs, else at most once per second, so an acceptance by another process opens it at the next call or within a
    /// second.</summary>
    /// <remarks>Perf: before acceptance every refused command and every render asks; the watcher reports a new marker
    /// at once, so
    /// the poll only covers file systems whose watcher misses events. Cost while closed: one tick read per
    /// call.</remarks>
    public bool IsOpen
    {
        get
        {
            LicenseGateState state = State;
            if (state == LicenseGateState.Closed && _PollDue())
            {
                _CheckMarker();
                state = State;
            }

            return state is LicenseGateState.Accepted or LicenseGateState.AcceptedThisRunOnly;
        }
    }

    /// <summary>The next tick (<see cref="Environment.TickCount64"/>, ms) at which a closed gate with a watcher reads
    /// the marker again.</summary>
    private long _NextPoll;

    /// <summary>Whether a closed gate reads the marker now: always without a watcher; with one, once per
    /// second.</summary>
    /// <returns><see langword="true"/> to read now.</returns>
    /// <remarks>Two threads may both read at the edge of a second; the read is idempotent, so that is
    /// harmless.</remarks>
    private bool _PollDue()
    {
        if (Volatile.Read(ref _Watcher) is null)
        {
            return true;
        }

        long now = Environment.TickCount64;
        if (now < Volatile.Read(ref _NextPoll))
        {
            return false;
        }

        Volatile.Write(ref _NextPoll, now + 1_000);
        return true;
    }

    /// <summary>Why the marker could not be written, after an acceptance for this run only; otherwise null.</summary>
    public string? MarkerProblem => _MarkerProblem;

    /// <summary>Raised once when the gate opens. Handlers must not block.</summary>
    public event EventHandler? Changed;

    /// <summary>Completes when the gate opens.</summary>
    internal Task Opened => _Opened.Task;

    #endregion

    #region Accept

    /// <summary>The short form of a hash a caller gave; a text that is no hash is clipped instead (it came from
    /// outside).</summary>
    /// <param name="hash">The given hash.</param>
    /// <returns>The short form.</returns>
    private static string _ShortOf(string hash) => LicenseMarker.IsHash(hash)
        ? LicenseHash.Short(hash)
        : StrictParameters.Clip(hash);

    /// <summary>Accepts the inventory of <paramref name="hash"/>; there is no implicit acceptance: the caller names the
    /// hash it
    /// showed.</summary>
    /// <param name="hash">The hash, 64 lower-case hexadecimal characters.</param>
    /// <param name="origin">Who accepts; the pipeline records it in the command log of license.accept.</param>
    /// <returns>The state afterwards, or InvalidParameters (format), InvalidState (broken, other hash).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hash"/> is null.</exception>
    public ValueTask<CommandResult<LicenseAcceptResult>> AcceptAsync(string hash, CommandOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(hash);
        if (!LicenseMarker.IsHash(hash))
        {
            return ValueTask.FromResult(CommandResult.Fail<LicenseAcceptResult>(new CommandError(CommandErrorCode
                .InvalidParameters,
                "The hash must be 64 lower-case hexadecimal characters.", "hash")));
        }

        if (State == LicenseGateState.Broken)
        {
            return ValueTask.FromResult(CommandResult.Fail<LicenseAcceptResult>(new CommandError(CommandErrorCode
                .InvalidState,
                Invariant($"The licenses cannot be accepted: {BrokenReason}"))));
        }

        if (!string.Equals(hash, Hash, StringComparison.Ordinal))
        {
            return ValueTask.FromResult(CommandResult.Fail<LicenseAcceptResult>(new CommandError(CommandErrorCode
                .InvalidState,
                Invariant($"The hash {_ShortOf(hash)} is not the hash of the shown licenses ({LicenseHash.Short(Hash)}); read them again with license.read."),
                "hash")));
        }

        if (!IsOpen)
        {
            if (LicenseMarker.TryWrite(_SettingsFolder, Hash, out string? problem))
            {
                _Open(LicenseGateState.Accepted);
            }
            else
            {
                _MarkerProblem = problem;
                _Messages.Emit(MessageType.Warning, "licenses", Invariant($"{problem}; the licenses are accepted for this run only."));
                _Open(LicenseGateState.AcceptedThisRunOnly);
            }
        }

        return ValueTask.FromResult(CommandResult.Ok(new LicenseAcceptResult(Hash, State, MarkerProblem)));
    }

    /// <summary>Stops watching the marker folder (shutdown). Idempotent.</summary>
    internal void Dispose() => Interlocked.Exchange(ref _Watcher, null)?.Dispose();

    #endregion

    #region Marker watch

    /// <summary>Opens the gate when a valid marker of this hash appeared.</summary>
    private void _CheckMarker()
    {
        if (State == LicenseGateState.Closed && LicenseMarker.IsValid(_SettingsFolder, Hash, out _))
        {
            _Open(LicenseGateState.Accepted);
        }
    }

    /// <summary>Moves from Closed to <paramref name="state"/> once: the event, one Info, the opened task, the watcher
    /// stops.</summary>
    /// <param name="state">Accepted or AcceptedThisRunOnly.</param>
    private void _Open(LicenseGateState state)
    {
        if (Interlocked.CompareExchange(ref _State, (int)state, (int)LicenseGateState.Closed) != (int)LicenseGateState
            .Closed)
        {
            return;
        }

        _Messages.Emit(MessageType.Info, "licenses", Invariant($"Licenses accepted ({LicenseHash.Short(Hash)})."));
        SafeEvents.Raise(Changed, this, _Messages, "licenses", "LicenseGate.Changed");
        _ = _Opened.TrySetResult();
        Dispose();
    }

    /// <summary>Starts the watcher on the marker folder; without the folder the per-call re-read stays the only
    /// check.</summary>
    private void _Watch()
    {
        string folder = Path.Combine(_SettingsFolder, LicenseMarker.Folder);
        try
        {
            _ = Directory.CreateDirectory(folder);
            FileSystemWatcher watcher = new(folder, Invariant($"accepted-{Hash}.txt"))
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            watcher.Created += (_, _) => _CheckMarker();
            watcher.Changed += (_, _) => _CheckMarker();
            watcher.Renamed += (_, _) => _CheckMarker();
            watcher.Error += (_, _) => Dispose();
            watcher.EnableRaisingEvents = true;
            _Watcher = watcher;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or PlatformNotSupportedException)
        {
            // No watcher: IsOpen still re-reads the marker on every miss, so an acceptance by another process is seen
            // at the next call.
            _ = exception;
        }
    }

    #endregion
}
