// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>The one stop of a run: Ctrl+C, SIGTERM (real process only), <c>app.exit</c>, the desktop window, and the
/// caller's token,
/// linked into one. The first stop signal (Ctrl+C, Ctrl+Break, SIGTERM) writes <c>{name} is stopping.</c> and starts
/// the orderly
/// shutdown; when the run is still stopping one second later, one more line names the step it waits for and says that a
/// second signal
/// ends it at once; a signal while the run is stopping, by any source, ends it at once with
/// <see cref="ExitCodes.Interrupted"/> after
/// one line that names the step of the shutdown it interrupted.</summary>
/// <remarks>Thread safety: the signals arrive on the thread of the console or the operating system,
/// <see cref="Request"/> on any
/// thread, the waiting line on a timer thread, the shutdown runs on its own. Primitives: the stopping, forced,
/// released, and
/// waiting-line flags are words changed with <see cref="Interlocked.Exchange(ref int, int)"/>, so exactly one caller
/// wins the first
/// signal, the forced end, and the waiting line (no lock, so a signal never waits for the shutdown); the attached
/// composition and the
/// waiting timer are references published with <see cref="Volatile.Write{T}(ref T, T)"/> and taken with
/// <see cref="Interlocked.Exchange{T}(ref T, T)"/>, so exactly one caller disposes the timer;
/// <see cref="CancellationTokenSource.Cancel()"/>
/// is thread-safe, so <see cref="Request"/> stays idempotent. Waiting needs no exception.
/// <para>
/// Sync: NetworkInspector.BaseApp/README.md § Shutdown and § Exit codes (the three lines and the code 130).
/// </para>
/// </remarks>
/// <seealso cref="ShutdownProgress"/>
internal sealed class AppStop : IDisposable
{
    #region Configuration and state

    /// <summary>The longest wait for the line of a forced end to reach the log file: the end must come within a
    /// second.</summary>
    /// <remarks>Internal tuning, not a limit: it bounds how long a forced end waits for its own log line, and the
    /// process ends
    /// either way (the line is on standard error first).</remarks>
    private static readonly TimeSpan _LogWait = TimeSpan.FromMilliseconds(200);

    /// <summary>How long after the first signal the run may still be stopping before the waiting line says what it
    /// waits for.</summary>
    /// <remarks>A display rule, not a limit: an orderly shutdown without stubborn work ends well within it, so the
    /// person reads the
    /// hint to press Ctrl+C again only when there is something to cut short.</remarks>
    private static readonly TimeSpan _WaitingLineDelay = TimeSpan.FromSeconds(1);

    /// <summary>The source of the stop's log lines.</summary>
    private const string _LogSource = "app";

    /// <summary>The source of <see cref="Token"/>.</summary>
    private readonly CancellationTokenSource _StopSource;

    /// <summary>Completes when the stop was requested.</summary>
    private readonly TaskCompletionSource _Stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes with the exit code of a forced end in a process this run does not own (the in-process
    /// tests).</summary>
    private readonly TaskCompletionSource<int> _Forced = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when the run released the stop, after its whole shutdown.</summary>
    private readonly TaskCompletionSource _Ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The registration that marks the stop and completes <see cref="_Stopped"/>.</summary>
    private readonly CancellationTokenRegistration _Registration;

    /// <summary>The SIGTERM registration of a real process, or null.</summary>
    private readonly PosixSignalRegistration? _Terminate;

    /// <summary>Whether Ctrl+C is handled.</summary>
    private readonly bool _OwnsConsole;

    /// <summary>The application's display name in both lines.</summary>
    private readonly string _DisplayName;

    /// <summary>Standard error: both lines go here first.</summary>
    private readonly TextWriter _Error;

    /// <summary>1 once the run is stopping (any source); a stop signal after that ends the run at once.</summary>
    private int _Stopping;

    /// <summary>1 once the forced end began; later signals do nothing.</summary>
    private int _ForcedStarted;

    /// <summary>1 once the run released the stop (<see cref="Dispose"/>): the shutdown is over, so no waiting line
    /// follows.</summary>
    private int _Released;

    /// <summary>1 once the waiting line was written (or its moment passed); it is written at most once.</summary>
    private int _WaitingLineWritten;

    /// <summary>The one-shot timer of the waiting line, armed by the first signal; null before it and once
    /// disposed.</summary>
    private ITimer? _WaitingTimer;

    /// <summary>The composition once it exists: its log, its messages, and its shutdown step; null while the core
    /// composes.</summary>
    private CoreComposition? _Composition;

    /// <summary>The step a verb run is in before <see cref="ShutdownProgress"/> takes over during disposal, or
    /// null.</summary>
    private string? _Activity;

    /// <summary>The clock of the log line of a forced end and the timer of the waiting line.</summary>
    private readonly TimeProvider _Time;

    /// <summary>Creates the stop.</summary>
    /// <param name="seams">The seams: whether the run owns the process, standard error, the clock.</param>
    /// <param name="displayName">The application's display name.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    private AppStop(HostSeams seams, string displayName, CancellationToken cancellationToken)
    {
        _DisplayName = displayName;
        _Error = seams.Error;
        _Time = seams.Time;
        _StopSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _Registration = _StopSource.Token.Register(static state => ((AppStop)state!)._OnStopped(),
            this); // Non-null: the state is this.
        ForcedEnd = seams.OwnsProcess
            ? _ExitProcess
            : code => _Forced.TrySetResult(code);
        _OwnsConsole = seams.OwnsProcess;
        if (seams.OwnsProcess)
        {
            Console.CancelKeyPress += _OnCancelKey;
            _Terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                Signal();
            });
        }
    }

    /// <summary>Creates the stop of one run.</summary>
    /// <param name="seams">The seams of the run: <see cref="HostSeams.OwnsProcess"/> decides whether Ctrl+C and SIGTERM
    /// are handled
    /// and whether a forced end ends the process; both lines go to <see cref="HostSeams.Error"/>.</param>
    /// <param name="displayName">The application's display name in the two lines.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The stop.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="seams"/> or <paramref name="displayName"/> is
    /// null.</exception>
    public static AppStop Create(HostSeams seams, string displayName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(seams);
        ArgumentNullException.ThrowIfNull(displayName);
        return new AppStop(seams, displayName, cancellationToken);
    }

    /// <summary>Gives the stop the composition of the run once it exists: the first line then also goes to its log, and
    /// a forced end
    /// names its shutdown step and writes its line to the log file.</summary>
    /// <param name="composition">The composition.</param>
    public void Attach(CoreComposition composition) => Volatile.Write(ref _Composition, composition);

    /// <summary>Names the active verb step before composition disposal begins, or clears it with
    /// <see langword="null"/>.</summary>
    /// <param name="step">The step text, or <see langword="null"/>.</param>
    internal void SetActivity(string? step) => Volatile.Write(ref _Activity, step);

    /// <summary>Cancelled when the run should end.</summary>
    public CancellationToken Token => _StopSource.Token;

    /// <summary>Ends the run at once with an exit code, after the line was written: in a process the run owns,
    /// <see cref="Environment.Exit(int)"/> on a thread of its own; otherwise the run's result completes with the code
    /// and the
    /// shutdown's threads finish on their own (the in-process tests). A test may replace it to record the
    /// code.</summary>
    internal Action<int> ForcedEnd { get; set; }

    /// <summary>Completes with <see cref="ExitCodes.Interrupted"/> when a forced end happened in a process the run does
    /// not own; never
    /// completes otherwise.</summary>
    internal Task<int> Forced => _Forced.Task;

    /// <summary>Completes when the run released the stop, after the whole shutdown: a forced end in process completes
    /// the run's result
    /// earlier, so an in-process test waits here before it deletes the settings folder.</summary>
    internal Task RunEnded => _Ended.Task;

    #endregion

    #region Stop sources

    /// <summary>Asks the run to end (<c>app.exit</c>, the desktop window, a caller); idempotent, never ends the run at
    /// once.</summary>
    public void Request()
    {
        try
        {
            _StopSource.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The run already ended.
        }
    }

    /// <summary>A stop signal (Ctrl+C, Ctrl+Break, SIGTERM; the in-process tests call it as the host's stop seam): the
    /// first, while
    /// the run is not stopping, writes <c>{name} is stopping.</c>, starts the orderly shutdown, and arms the waiting
    /// line one second
    /// later; a signal while the run is stopping (by any source) ends it at once.</summary>
    internal void Signal()
    {
        // The first signal wins the flag: one line, then the orderly shutdown. A later one (or one after app.exit or
        // the window's
        // close started the shutdown) ends the run at once.
        if (Interlocked.Exchange(ref _Stopping, 1) == 0)
        {
            _WriteLine(Invariant($"{_DisplayName} is stopping."));
            _ArmWaitingLine();
            Request();
            return;
        }

        _EndAtOnce();
    }

    /// <summary>Completes when the run should end.</summary>
    /// <returns>The task.</returns>
    public Task WaitAsync() => _Stopped.Task;

    /// <summary>Ctrl+C or Ctrl+Break (the console's stop signals; a process in its own group gets only Ctrl+Break on
    /// Windows): a stop
    /// signal instead of the end of the process.</summary>
    /// <param name="sender">The console.</param>
    /// <param name="args">The event.</param>
    private void _OnCancelKey(object? sender, ConsoleCancelEventArgs args)
    {
        args.Cancel = true;
        Signal();
    }

    /// <summary>The token was cancelled (any source): the run is stopping from now on.</summary>
    private void _OnStopped()
    {
        _ = Interlocked.Exchange(ref _Stopping, 1);
        _ = _Stopped.TrySetResult();
    }

    #endregion

    #region Waiting line

    /// <summary>Arms the one-shot timer of the waiting line on the run's clock (<see cref="HostSeams.Time"/>). Called
    /// once, by the first
    /// signal.</summary>
    /// <remarks>Invariant: a stop that was released or forced meanwhile never keeps an armed timer. The release and the
    /// forced end each
    /// set their flag and then take the timer; this method publishes the timer and then reads both flags. Both sides
    /// pass a full fence
    /// (<see cref="Interlocked.Exchange{T}(ref T, T)"/>) between their write and their read, so at least one of them
    /// sees the other's
    /// write and disposes the timer.</remarks>
    private void _ArmWaitingLine()
    {
        ITimer timer = _Time.CreateTimer(static state => ((AppStop)state!)._WriteWaitingLine(), this, _WaitingLineDelay,
            // Non-null: the state is this.
            Timeout.InfiniteTimeSpan);
        _ = Interlocked.Exchange(ref _WaitingTimer, timer);
        if (Volatile.Read(ref _Released) == 1 || Volatile.Read(ref _ForcedStarted) == 1)
        {
            _DisarmWaitingLine();
        }
    }

    /// <summary>The timer's callback one second after the first signal: while the run is still stopping, writes
    /// <c>{name} is still stopping while {step}. Press Ctrl+C again to end it at once.</c> (without <c>while {step}</c>
    /// before the
    /// shutdown named its first step) to standard error and as an Info message. Writes at most once; nothing after the
    /// release or a
    /// forced end.</summary>
    /// <remarks>Runs on a timer thread (in the tests inside the fake clock's advance). The step is the one a forced end
    /// would name now,
    /// read the same way (<see cref="ShutdownProgress.Current"/>), so the hint names exactly what a second signal would
    /// cut short.</remarks>
    private void _WriteWaitingLine()
    {
        if (Volatile.Read(ref _Released) == 1 || Volatile.Read(ref _ForcedStarted) == 1 || Interlocked.Exchange(
            ref _WaitingLineWritten, 1) == 1)
        {
            return;
        }

        string? step = Volatile.Read(ref _Composition)?.Shutdown.Current
            ?? Volatile.Read(ref _Activity);
        _WriteLine(step is null
            ? Invariant($"{_DisplayName} is still stopping. Press Ctrl+C again to end it at once.")
            : Invariant($"{_DisplayName} is still stopping while {step}. Press Ctrl+C again to end it at once."));
    }

    /// <summary>Takes the waiting timer and disposes it; a second caller finds none. Idempotent and
    /// thread-safe.</summary>
    private void _DisarmWaitingLine() => Interlocked.Exchange(ref _WaitingTimer, null)?.Dispose();

    #endregion

    #region Forced end

    /// <summary>Writes the line that names the interrupted step to standard error and, bounded, to the log file, then
    /// ends the run with
    /// <see cref="ExitCodes.Interrupted"/>. Runs once; a third signal does nothing. The waiting line is disarmed first,
    /// so it never
    /// follows the forced end.</summary>
    private void _EndAtOnce()
    {
        if (Interlocked.Exchange(ref _ForcedStarted, 1) == 1)
        {
            return;
        }

        _DisarmWaitingLine();

        // The step the shutdown is in; before the composition exists the run is still starting, and between the stop
        // and the first
        // stage it is beginning the shutdown (unless a verb run named its active command or startup step).
        CoreComposition? composition = Volatile.Read(ref _Composition);
        string? activeStep = composition?.Shutdown.Current
            ?? Volatile.Read(ref _Activity);
        string step = activeStep is not null
            ? activeStep
            : composition is null
                ? "starting"
                : "beginning the shutdown";
        string line = Invariant($"{_DisplayName} ended at once while {step}.");
        _WriteError(line);

        // The log line is written now and waited for at most 200 ms: the hub's queue would be lost with the process.
        if (composition?.Log is { } log)
        {
            _ = log.TryWriteNow(_Time.GetUtcNow(), "Warning", _LogSource, line, _LogWait);
        }

        ForcedEnd(ExitCodes.Interrupted);
    }

    /// <summary>Ends the process this run owns with <paramref name="code"/> on a thread of its own, so the signal's
    /// handler returns at
    /// once and never waits inside <see cref="Environment.Exit(int)"/>.</summary>
    /// <param name="code">The exit code.</param>
    /// <remarks>Rejected: <see cref="Environment.Exit(int)"/> on the handler's thread (the runtime may wait for that
    /// thread while it
    /// exits) and on the thread pool (the pool may be busy with the shutdown the person wants to cut short).</remarks>
    private static void _ExitProcess(int code)
    {
        Thread exit = new(() => Environment.Exit(code)) { IsBackground = true, Name = "Forced end" };
        exit.Start();
    }

    /// <summary>Writes one line to standard error and flushes it; a closed writer is ignored, because the line has
    /// nowhere else to go.</summary>
    /// <param name="line">The line.</param>
    private void _WriteError(string line)
    {
        try
        {
            _Error.WriteLine(line);
            _Error.Flush();
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // Standard error is gone (a closed console): the log still gets the line.
            _ = exception;
        }
    }

    /// <summary>Writes one line of the orderly stop (the first line, the waiting line) to standard error and, once the
    /// composition
    /// exists, as an Info message, which also reaches the log file.</summary>
    /// <param name="line">The line.</param>
    private void _WriteLine(string line)
    {
        _WriteError(line);
        Volatile.Read(ref _Composition)?.Messages.Emit(MessageType.Info, _LogSource, line);
    }

    #endregion

    #region Release

    /// <summary>Unregisters the handlers and disarms the waiting line; the run's shutdown is over.</summary>
    public void Dispose()
    {
        // Released first, then the timer is taken: a callback that starts after this sees the flag and writes nothing.
        _ = Interlocked.Exchange(ref _Released, 1);
        _DisarmWaitingLine();
        if (_OwnsConsole)
        {
            Console.CancelKeyPress -= _OnCancelKey;
        }

        _Terminate?.Dispose();
        _Registration.Dispose();
        _StopSource.Dispose();
        _ = _Ended.TrySetResult();
    }

    /// <summary>Runs <paramref name="run"/> and answers its exit code, or <see cref="ExitCodes.Interrupted"/> as soon
    /// as a forced end
    /// happened in a process the run does not own; the run's threads then finish on their own and dispose the
    /// stop.</summary>
    /// <param name="run">The run; it disposes this stop when it ends.</param>
    /// <returns>The exit code.</returns>
    /// <remarks>In a process the run owns <see cref="Forced"/> never completes: the forced end ends the
    /// process.</remarks>
    internal async Task<int> UntilEndAsync(Task<int> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        Task<int> first = await Task.WhenAny(run, Forced).ConfigureAwait(false);
        if (first != run)
        {
            // The run goes on without a reader: its fault, if any, is observed here so it never surfaces as unobserved.
            _ = run.ContinueWith(static ended => _ = ended.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler
                    .Default);
        }

        return await first.ConfigureAwait(false);
    }

    #endregion
}
