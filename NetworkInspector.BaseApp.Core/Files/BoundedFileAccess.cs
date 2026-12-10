// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Files;

/// <summary>Runs blocking file-system probe operations off the calling thread with bounded worker concurrency and the
/// configurable duration limit <c>ui.fileListTimeout</c>.</summary>
/// <remarks>Thread-safe: uses a pre-filled bounded <see cref="Channel{T}"/> of worker tokens (non-disposable, so a late
/// abandoned worker can always return its token safely) and a per-call <see cref="CancellationTokenSource"/> whose
/// lifetime stays valid until the worker exits.
/// <para>Security: threat — a stalled drive, sleeping disk, or unreachable network share freezes the UI render thread
/// or starves the thread pool with unbounded abandoned calls. Mitigation — every drive lookup, folder listing, and
/// file-browser answer probe runs off the UI thread behind a bounded worker pool and races against
/// <c>ui.fileListTimeout</c> (abandoning the blocked OS call and returning <c>LimitExceeded</c> with the hit
/// sentence). Residual risk — an abandoned OS call holds one worker slot until the OS returns.</para></remarks>
internal sealed class BoundedFileAccess
{
    /// <summary>Live <c>ui.fileListTimeout</c> limit.</summary>
    private readonly Limit _TimeoutLimit;

    /// <summary>Clock used to schedule timeouts and measure elapsed time.</summary>
    private readonly TimeProvider _Time;

    /// <summary>Bounded concurrency pool of worker slots (never disposed; safe for late abandoned returns).</summary>
    private readonly Channel<byte> _Slots;

    /// <summary>Creates the bounded file-access guard.</summary>
    /// <param name="timeoutLimit">Live <c>ui.fileListTimeout</c> limit.</param>
    /// <param name="time">The clock used to schedule timeouts and measure elapsed time.</param>
    /// <param name="maxConcurrentWorkers">Maximum number of concurrent OS file-probe worker slots (1 or more).</param>
    internal BoundedFileAccess(Limit timeoutLimit, TimeProvider time, int maxConcurrentWorkers = 8)
    {
        ArgumentNullException.ThrowIfNull(timeoutLimit);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrentWorkers);
        _TimeoutLimit = timeoutLimit;
        _Time = time;
        _Slots = Channel.CreateBounded<byte>(maxConcurrentWorkers);
        for (int index = 0; index < maxConcurrentWorkers; index++)
        {
            _ = _Slots.Writer.TryWrite(0);
        }
    }

    /// <summary>Runs <paramref name="work"/> off the calling thread bounded by <c>ui.fileListTimeout</c> and
    /// <paramref name="cancellationToken"/>.</summary>
    /// <typeparam name="TResult">The command result type.</typeparam>
    /// <param name="operationName">Short operation description used in timeout and cancellation sentences.</param>
    /// <param name="work">The synchronous probe work returning a <see cref="CommandResult{TResult}"/>.</param>
    /// <param name="cancellationToken">Cancels the call on caller pivot or popup close.</param>
    /// <returns>The work result, <c>LimitExceeded</c> on timeout, or <c>Cancelled</c> on caller
    /// cancellation.</returns>
    internal async ValueTask<CommandResult<TResult>> RunAsync<TResult>(string operationName,
        Func<CancellationToken, CommandResult<TResult>> work, CancellationToken cancellationToken)
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(operationName);
        ArgumentNullException.ThrowIfNull(work);
        if (cancellationToken.IsCancellationRequested)
        {
            return _Cancelled<TResult>(operationName);
        }

        LimitValue effective = _TimeoutLimit.Value;
        long startTimestamp = _Time.GetTimestamp();
        CancellationTokenSource? timeoutCts = effective.IsOff
            ? null
            : new CancellationTokenSource(TimeSpan.FromMilliseconds(effective.Value), _Time);
        CancellationTokenSource? linkedCts = timeoutCts is null
            ? null
            : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
        CancellationToken effectiveToken = linkedCts?.Token ?? cancellationToken;

        try
        {
            _ = await _Slots.Reader.ReadAsync(effectiveToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            CommandResult<TResult> result = _HandleCancellation<TResult>(
                operationName, startTimestamp, effective, timeoutCts, cancellationToken);
            linkedCts?.Dispose();
            timeoutCts?.Dispose();
            return result;
        }

        // Once launched, the worker owns linkedCts/timeoutCts disposal so effectiveToken stays valid even if
        // abandoned after timeout; CancellationToken.None ensures the finally block always returns the worker slot.
        Task<CommandResult<TResult>> worker = Task.Run(() =>
        {
            try
            {
                return work(effectiveToken);
            }
            finally
            {
                linkedCts?.Dispose();
                timeoutCts?.Dispose();
                _ = _Slots.Writer.TryWrite(0);
            }
        }, CancellationToken.None);

        try
        {
            return await worker.WaitAsync(effectiveToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _ObserveLater(worker);
            return _HandleCancellation<TResult>(
                operationName, startTimestamp, effective, timeoutCts, cancellationToken);
        }
    }

    /// <summary>Runs a validation check returning an optional <see cref="CommandError"/> bounded by
    /// <c>ui.fileListTimeout</c> and <paramref name="cancellationToken"/>.</summary>
    /// <param name="operationName">Short operation description used in timeout and cancellation sentences.</param>
    /// <param name="check">The synchronous check returning <see langword="null"/> when valid, or an error.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns><see langword="null"/> when valid; otherwise the refusal, timeout, or cancellation error.</returns>
    internal async ValueTask<CommandError?> RunCheckAsync(string operationName,
        Func<CancellationToken, CommandError?> check, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(check);
        CommandResult<Done> outcome = await RunAsync<Done>(operationName, token =>
        {
            CommandError? error = check(token);
            if (error is { } refused)
            {
                return CommandResult.Fail<Done>(refused);
            }

            return CommandResult.Ok<Done>(new());
        }, cancellationToken).ConfigureAwait(false);
        if (outcome.IsOk)
        {
            return null;
        }

        return outcome.Error;
    }

    /// <summary>Distinguishes caller cancellation from <c>ui.fileListTimeout</c> expiration.</summary>
    private CommandResult<TResult> _HandleCancellation<TResult>(string operationName, long startTimestamp,
        LimitValue effective, CancellationTokenSource? timeoutCts, CancellationToken callerToken)
        where TResult : class
    {
        if (callerToken.IsCancellationRequested)
        {
            return _Cancelled<TResult>(operationName);
        }

        if (timeoutCts is { IsCancellationRequested: true })
        {
            TimeSpan elapsed = _Time.GetElapsedTime(startTimestamp);
            long measuredMs = Math.Max(effective.Value, (long)Math.Ceiling(elapsed.TotalMilliseconds));
            string measured = LimitUnits.Duration.Format(measuredMs);
            string sentence = BaseAppLimits.HitMessage(
                _TimeoutLimit.Definition,
                Invariant($"{operationName} timed out after {measured}"),
                effective);
            return CommandResult.Fail<TResult>(new CommandError(CommandErrorCode.LimitExceeded, sentence));
        }

        return _Cancelled<TResult>(operationName);
    }

    /// <summary>Builds a <c>Cancelled</c> command refusal.</summary>
    private static CommandResult<TResult> _Cancelled<TResult>(string operationName)
        where TResult : class =>
        CommandResult.Fail<TResult>(
            new CommandError(CommandErrorCode.Cancelled, Invariant($"{operationName} was cancelled.")));

    /// <summary>Observes any fault on an abandoned worker task so it never becomes an unobserved task
    /// exception.</summary>
    private static void _ObserveLater(Task task) =>
        _ = task.ContinueWith(
            static finished => _ = finished.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
