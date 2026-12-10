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
/// accepted it. No plugin code runs and no gated command answers before it opens. Thread-safe: state transitions are
/// delegated to <see cref="LicenseConsentGate"/>, so <see cref="Changed"/> and the plugin load run once.
/// </summary>
/// <remarks>The acceptance is remembered by a marker file per hash (<see cref="FileLicenseConsentStore"/>); another
/// process that accepts opens this gate too: a gate miss re-reads the marker, and a file watcher on the marker folder
/// does the same without a call.
/// <para>Architecture: docs/architecture.md § BaseApp.Core (start sequence, acceptance).</para></remarks>
/// <seealso cref="LicenseAcceptResult"/>
public sealed class LicenseGate : ICommandGate, IDisposable
{
    #region State

    /// <summary>The backing marker store under <c>{settings}/licenses</c>.</summary>
    private readonly FileLicenseConsentStore _Store;

    /// <summary>The underlying standalone consent gate.</summary>
    private readonly LicenseConsentGate _Consent;

    /// <summary>Where the opening, a damaged marker, and an unwritable marker are reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>Completed when the gate opens; continuations run asynchronously.</summary>
    private readonly TaskCompletionSource _Opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Watches the marker folder for an acceptance by another process; null when not watching.</summary>
    private FileSystemWatcher? _Watcher;

    /// <summary>Non-zero once <see cref="Dispose"/> has been called.</summary>
    private int _Disposed;

    /// <summary>The next tick (<see cref="Environment.TickCount64"/>, ms) at which a closed gate with a watcher reads
    /// the marker again.</summary>
    private long _NextPoll;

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

        _Store = LicenseMarker.CreateStore(settingsFolder);
        _Messages = messages;
        Inventory = inventory;

        if (brokenReason is not null)
        {
            _Consent = LicenseConsentGate.CreateBroken(brokenReason, _Store);
            Hash = LicenseHash.Compute(inventory.Entries);
            return;
        }

        _Consent = new LicenseConsentGate(inventory, _Store);
        Hash = _Consent.Hash!; // Non-null: constructed from a valid inventory, never broken.

        if (_Consent.State == LicenseConsentState.Accepted)
        {
            _ = _Opened.TrySetResult();
            return;
        }

        if (_Consent.InitialMarkerDamaged)
        {
            _Messages.Emit(MessageType.Warning, "licenses",
                Invariant($"The acceptance marker {_Store.MarkerPath(Hash)} is damaged; the licenses must be accepted again."));
        }
        else if (_Consent.InitialMarkerWarning is not null)
        {
            _Messages.Emit(MessageType.Warning, "licenses", _Consent.InitialMarkerWarning);
        }

        _Consent.Opened += _OnConsentOpened;
        _Watch();
    }

    /// <summary>The state now.</summary>
    public LicenseGateState State => _MapState(_Consent.State);

    /// <summary>The hash of <see cref="Inventory"/>: 64 lower-case hexadecimal characters.</summary>
    public string Hash { get; }

    /// <summary>Why the inventory cannot be accepted, or <see langword="null"/>.</summary>
    public string? BrokenReason => _Consent.BrokenReason;

    /// <summary>The inventory of the application plus its admitted plugins.</summary>
    public LicenseInventory Inventory { get; }

    /// <summary>Whether the licenses are accepted (remembered or for this run). A closed gate re-reads the marker when
    /// no watcher runs, else at most once per second, so an acceptance by another process opens it at the next call or
    /// within a second.</summary>
    /// <remarks>Perf: before acceptance every refused command and every render asks; the watcher reports a new marker
    /// at once, so the poll only covers file systems whose watcher misses events. Cost while closed: one tick read per
    /// call.</remarks>
    public bool IsOpen
    {
        get
        {
            LicenseGateState state = State;
            if (state == LicenseGateState.Closed && _PollDue())
            {
                _ = _Consent.Refresh();
                state = State;
            }

            return state is LicenseGateState.Accepted or LicenseGateState.AcceptedThisRunOnly;
        }
    }

    /// <summary>Why the marker could not be written, after an acceptance for this run only; otherwise null.</summary>
    public string? MarkerProblem => _Consent.MarkerProblem;

    /// <summary>Raised once when the gate opens. Handlers must not block.</summary>
    public event EventHandler? Changed;

    /// <summary>Completes when the gate opens.</summary>
    internal Task Opened => _Opened.Task;

    #endregion

    #region Accept

    /// <summary>Accepts the inventory of <paramref name="hash"/>; there is no implicit acceptance: the caller names the
    /// hash it showed.</summary>
    /// <param name="hash">The hash, 64 lower-case hexadecimal characters.</param>
    /// <param name="origin">Who accepts; the pipeline records it in the command log of license.accept.</param>
    /// <returns>The state afterwards, or InvalidParameters (format), InvalidState (broken, other hash).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hash"/> is null.</exception>
    public ValueTask<CommandResult<LicenseAcceptResult>> AcceptAsync(string hash, CommandOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(hash);
        _ = origin;

        if (!_Consent.TryAccept(hash, out LicenseConsentOutcome? outcome, out LicenseConsentFailure? failure))
        {
            CommandError error = failure.Code switch
            {
                LicenseConsentFailureCode.InvalidHash => new CommandError(
                    CommandErrorCode.InvalidParameters,
                    failure.Message,
                    "hash"),
                LicenseConsentFailureCode.InventoryBroken => new CommandError(
                    CommandErrorCode.InvalidState,
                    failure.Message),
                _ => new CommandError(
                    CommandErrorCode.InvalidState,
                    Invariant($"The hash {LicenseHash.Short(hash)} is not the hash of the shown licenses ({LicenseHash.Short(Hash)}); read them again with license.read."),
                    "hash"),
            };
            return ValueTask.FromResult(CommandResult.Fail<LicenseAcceptResult>(error));
        }

        if (outcome.State == LicenseConsentState.AcceptedThisRunOnly
            && outcome.OpenedNow
            && outcome.MarkerProblem is not null)
        {
            _Messages.Emit(MessageType.Warning, "licenses",
                Invariant($"{outcome.MarkerProblem}; the licenses are accepted for this run only."));
        }

        return ValueTask.FromResult(CommandResult.Ok(
            new LicenseAcceptResult(outcome.Hash, _MapState(outcome.State), outcome.MarkerProblem)));
    }

    /// <summary>Stops watching the marker folder (shutdown). Idempotent.</summary>
    public void Dispose()
    {
        _ = Interlocked.Exchange(ref _Disposed, 1);
        _StopWatcher();
    }

    #endregion

    #region Marker watch

    /// <summary>Maps a standalone <see cref="LicenseConsentState"/> to <see cref="LicenseGateState"/>.</summary>
    /// <param name="state">The standalone consent state.</param>
    /// <returns>The matching gate state.</returns>
    private static LicenseGateState _MapState(LicenseConsentState state) => state switch
    {
        LicenseConsentState.Closed => LicenseGateState.Closed,
        LicenseConsentState.Accepted => LicenseGateState.Accepted,
        LicenseConsentState.AcceptedThisRunOnly => LicenseGateState.AcceptedThisRunOnly,
        _ => LicenseGateState.Broken,
    };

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

    /// <summary>Handles the single-shot opening transition from <see cref="LicenseConsentGate"/>.</summary>
    /// <param name="sender">The consent gate.</param>
    /// <param name="arguments">Empty arguments.</param>
    private void _OnConsentOpened(object? sender, EventArgs arguments)
    {
        _ = sender;
        _ = arguments;
        _Messages.Emit(MessageType.Info, "licenses", Invariant($"Licenses accepted ({LicenseHash.Short(Hash)})."));
        SafeEvents.Raise(Changed, this, _Messages, "licenses", "LicenseGate.Changed");
        _ = _Opened.TrySetResult();
        _StopWatcher();
    }

    /// <summary>Stops and disposes the active file watcher, if any.</summary>
    private void _StopWatcher() => Interlocked.Exchange(ref _Watcher, null)?.Dispose();

    /// <summary>Starts the watcher on the marker folder; without the folder the per-call re-read stays the only
    /// check.</summary>
    private void _Watch()
    {
        string folder = _Store.RootFolder;
        try
        {
            if (Volatile.Read(ref _Disposed) != 0)
            {
                return;
            }

            string leaf = Path.TrimEndingDirectorySeparator(folder);
            if (Directory.Exists(leaf) && (File.GetAttributes(leaf) & FileAttributes.ReparsePoint) != 0)
            {
                return;
            }

            _ = Directory.CreateDirectory(folder);
            FileSystemWatcher watcher = new(folder, Invariant($"accepted-{Hash}.txt"))
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            watcher.Created += (_, _) => _ = _Consent.Refresh();
            watcher.Changed += (_, _) => _ = _Consent.Refresh();
            watcher.Renamed += (_, _) => _ = _Consent.Refresh();
            watcher.Error += (_, _) => _StopWatcher();

            // Publish the watcher before enabling events so an immediate event or concurrent Dispose never leaks it.
            Volatile.Write(ref _Watcher, watcher);
            if (Volatile.Read(ref _Disposed) != 0)
            {
                _StopWatcher();
                return;
            }

            watcher.EnableRaisingEvents = true;
            if (Volatile.Read(ref _Disposed) != 0 || _Consent.IsAccepted)
            {
                _StopWatcher();
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or PlatformNotSupportedException)
        {
            // No watcher: IsOpen still re-reads the marker on every miss, so an acceptance by another process is seen
            // at the next call.
            _StopWatcher();
            _ = exception;
        }
    }

    #endregion
}
