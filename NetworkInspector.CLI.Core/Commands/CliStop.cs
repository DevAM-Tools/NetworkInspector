// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Commands;

/// <summary>
/// Two-stage stop-signal coordinator for <c>ni</c> command runs (<c>Ctrl+C</c>, <c>Ctrl+Break</c>, <c>SIGTERM</c>, and
/// caller
/// <see cref="CancellationToken"/>). The first stop signal writes <c>Stopping...</c> to standard error, cancels
/// <see cref="InputStopToken"/> so frame reading stops at the earliest boundary while keeping <see cref="AbortToken"/>
/// uncancelled for exporter finalization, and arms a 1-second waiting hint; a second signal during shutdown writes
/// <c>Ended at once while {step}.</c>, cancels <see cref="AbortToken"/>, and ends the run immediately with exit code
/// <c>130</c>.
/// </summary>
/// <remarks>
/// Thread safety: signals arrive on console or OS signal threads, the waiting hint runs on a <see cref="TimeProvider"/>
/// timer
/// thread, and the command runs on its own thread. State transitions use lock-free
/// <see cref="Interlocked.Exchange(ref int, int)"/>
/// words and <see cref="Volatile"/> references so signal handlers never wait on command locks.
/// Sync: NetworkInspector.CLI/README.md § Exit Codes (0 and 130).
/// </remarks>
internal sealed class CliStop : IDisposable
{
    #region Configuration and state

    /// <summary>Delay after the first stop signal before writing the waiting hint to standard error.</summary>
    /// <remarks>Display rule, not a limit: fast orderly stops finish well below 1 second without printing the
    /// second-signal hint.</remarks>
    private static readonly TimeSpan _WaitingLineDelay = TimeSpan.FromSeconds(1);

    private readonly TextWriter _Error;
    private readonly TimeProvider _Time;
    private readonly bool _OwnsConsole;
    private readonly CancellationTokenSource _InputStopSource;
    private readonly CancellationTokenSource _AbortSource = new();
    private readonly CancellationTokenRegistration _Registration;
    private readonly PosixSignalRegistration? _Terminate;
    private readonly TaskCompletionSource<int> _Forced = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _Ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private int _Stopping;
    private int _ForcedStarted;
    private int _Released;
    private int _WaitingLineWritten;
    private ITimer? _WaitingTimer;
    private string? _Step;

    /// <summary>Initializes the stop coordinator for one CLI command run.</summary>
    /// <param name="io">Writers, clock, and process-ownership flags of the run.</param>
    /// <param name="cancellationToken">Outer cancellation token linked into <see cref="InputStopToken"/>.</param>
    private CliStop(CliIo io, CancellationToken cancellationToken)
    {
        _Error = io.Error;
        _Time = io.Time;
        _OwnsConsole = io.OwnsProcess;
        _InputStopSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _Registration = _InputStopSource.Token.Register(static state => ((CliStop)state!)._OnInputStopped(),
            this); // Invariant: state is this.
        ForcedEnd = io.OwnsProcess
            ? _ExitProcess
            : code => _Forced.TrySetResult(code);

        if (io.OwnsProcess)
        {
            Console.CancelKeyPress += _OnCancelKey;
            _Terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                Signal();
            });
        }
    }

    /// <summary>Creates a <see cref="CliStop"/> for <paramref name="io"/> and notifies
    /// <see cref="CliIo.OnStopCreated"/>.</summary>
    /// <param name="io">Writers, clock, and seams of the command.</param>
    /// <param name="cancellationToken">Outer cancellation token.</param>
    /// <returns>The created stop coordinator.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="io"/> is <see langword="null"/>.</exception>
    internal static CliStop Create(CliIo io, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(io);
        CliStop stop = new(io, cancellationToken);
        io.OnStopCreated?.Invoke(stop);
        return stop;
    }

    /// <summary>Cancelled on the first stop signal (or outer cancellation) to stop input reading cleanly.</summary>
    internal CancellationToken InputStopToken => _InputStopSource.Token;

    /// <summary>Cancelled only on the second stop signal so exporter finalization completes cleanly on the first
    /// signal.</summary>
    internal CancellationToken AbortToken => _AbortSource.Token;

    /// <summary>Whether the first stop signal or outer cancellation has been triggered.</summary>
    internal bool IsStopSignaled => Volatile.Read(ref _Stopping) == 1 || _InputStopSource.IsCancellationRequested;

    /// <summary>Action invoked with <see cref="ExitCode.Interrupted"/> (<c>130</c>) after the forced-stop message is
    /// written.</summary>
    internal Action<int> ForcedEnd { get; set; }

    /// <summary>Completes with <c>130</c> when a second stop signal aborts an in-process run
    /// (<c>OwnsProcess == false</c>).</summary>
    internal Task<int> Forced => _Forced.Task;

    /// <summary>Completes once <see cref="Dispose"/> has run after the command body unwound.</summary>
    internal Task RunEnded => _Ended.Task;

    /// <summary>Updates the human-readable name of the active step reported by the waiting hint and forced
    /// exit.</summary>
    /// <param name="step">The step description (for example <c>"finalizing output"</c>), or
    /// <see langword="null"/>.</param>
    internal void SetStep(string? step) => Volatile.Write(ref _Step, step);

    #endregion

    #region Stop signals

    /// <summary>
    /// Delivers a stop signal (<c>Ctrl+C</c>, <c>Ctrl+Break</c>, <c>SIGTERM</c>, or test seam): starts orderly stop on
    /// the first
    /// signal and forces exit <c>130</c> on a subsequent signal during shutdown.
    /// </summary>
    internal void Signal()
    {
        if (Interlocked.Exchange(ref _Stopping, 1) == 0)
        {
            _WriteError("Stopping...");
            _ArmWaitingLine();
            _CancelSource(_InputStopSource);
            return;
        }

        _EndAtOnce();
    }

    /// <summary>Intercepts console <c>Ctrl+C</c> / <c>Ctrl+Break</c> and routes them through
    /// <see cref="Signal"/>.</summary>
    private void _OnCancelKey(object? sender, ConsoleCancelEventArgs args)
    {
        args.Cancel = true;
        Signal();
    }

    /// <summary>Marks the run as stopping when the outer <see cref="CancellationToken"/> cancels.</summary>
    private void _OnInputStopped() => _ = Interlocked.Exchange(ref _Stopping, 1);

    /// <summary>Cancels <paramref name="source"/> safely from any signal thread without letting callback exceptions
    /// escape.</summary>
    private void _CancelSource(CancellationTokenSource source)
    {
        try
        {
            source.Cancel();
        }
        catch (AggregateException ex)
        {
            _WriteError("Warning: a cancellation callback failed: " + ex.InnerException?.Message);
        }
        catch (ObjectDisposedException)
        {
            // The run already finished and disposed its token sources.
        }
    }

    #endregion

    #region Waiting hint

    /// <summary>Arms the one-shot 1-second timer that prints the waiting hint while shutdown is still
    /// running.</summary>
    private void _ArmWaitingLine()
    {
        // Invariant: publishing _WaitingTimer with Interlocked.Exchange before checking _Released and _ForcedStarted
        // pairs with
        // Dispose and _EndAtOnce setting those flags before taking _WaitingTimer, so no armed timer outlives release or
        // forced exit.
        ITimer timer = _Time.CreateTimer(
            static state => ((CliStop)state!)._WriteWaitingLine(), // Invariant: state is this.
            this,
            _WaitingLineDelay,
            Timeout.InfiniteTimeSpan);
        _ = Interlocked.Exchange(ref _WaitingTimer, timer);
        if (Volatile.Read(ref _Released) == 1 || Volatile.Read(ref _ForcedStarted) == 1)
        {
            _DisarmWaitingLine();
        }
    }

    /// <summary>Writes the 1-second waiting hint to standard error at most once while shutdown is still in
    /// progress.</summary>
    private void _WriteWaitingLine()
    {
        if (Volatile.Read(ref _Released) == 1
            || Volatile.Read(ref _ForcedStarted) == 1
            || Interlocked.Exchange(ref _WaitingLineWritten, 1) == 1)
        {
            return;
        }

        string? step = Volatile.Read(ref _Step);
        _WriteError(step is null
            ? "Still stopping. Press Ctrl+C again to end at once."
            : Invariant($"Still stopping while {step}. Press Ctrl+C again to end at once."));
    }

    /// <summary>Takes and disposes the waiting-hint timer if armed.</summary>
    private void _DisarmWaitingLine() => Interlocked.Exchange(ref _WaitingTimer, null)?.Dispose();

    #endregion

    #region Forced end

    /// <summary>Disarms the waiting timer, writes the interrupted step to standard error, cancels
    /// <see cref="AbortToken"/>, and exits <c>130</c>.</summary>
    private void _EndAtOnce()
    {
        if (Interlocked.Exchange(ref _ForcedStarted, 1) == 1)
        {
            return;
        }

        _DisarmWaitingLine();
        string step = Volatile.Read(ref _Step)
            ?? "shutting down";
        _WriteError(Invariant($"Ended at once while {step}."));
        _CancelSource(_AbortSource);
        ForcedEnd((int)ExitCode.Interrupted);
    }

    /// <summary>Calls <see cref="Environment.Exit(int)"/> on a dedicated background thread so signal handlers return
    /// immediately.</summary>
    private static void _ExitProcess(int code)
    {
        Thread exit = new(() => Environment.Exit(code))
        {
            IsBackground = true,
            Name = "ni-forced-exit",
        };
        exit.Start();
    }

    /// <summary>Writes and flushes one diagnostic line under the shared <see cref="_Error"/> lock, ignoring closed
    /// streams.</summary>
    private void _WriteError(string line)
    {
        try
        {
            lock (_Error)
            {
                _Error.WriteLine(line);
                _Error.Flush();
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // Standard error is already closed; nothing else can receive the line.
        }
    }

    #endregion

    #region Release

    /// <summary>Unregisters signal handlers, disarms the waiting timer, disposes token sources, and signals
    /// <see cref="RunEnded"/>.</summary>
    public void Dispose()
    {
        _ = Interlocked.Exchange(ref _Released, 1);
        _DisarmWaitingLine();
        if (_OwnsConsole)
        {
            Console.CancelKeyPress -= _OnCancelKey;
        }

        _Terminate?.Dispose();
        _Registration.Dispose();
        _InputStopSource.Dispose();
        _AbortSource.Dispose();
        _ = _Ended.TrySetResult();
    }

    /// <summary>Awaits <paramref name="run"/> or an in-process forced exit (<c>130</c>), whichever completes
    /// first.</summary>
    /// <param name="run">The command task that disposes this <see cref="CliStop"/> in its <c>finally</c> block.</param>
    /// <returns>The command exit code, or <c>130</c> on a forced second stop signal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    internal async Task<int> UntilEndAsync(Task<int> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        Task<int> first = await Task.WhenAny(run, Forced).ConfigureAwait(false);
        if (first != run)
        {
            _ = run.ContinueWith(
                static ended => _ = ended.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        return await first.ConfigureAwait(false);
    }

    #endregion
}
