// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// Runs plugin code on a thread-pool thread and waits at most a limit, so a plugin that blocks its thread, never
/// returns,
/// or throws fails only itself. .NET cannot abort a thread: a call that times out is abandoned and keeps its thread
/// until
/// it ends; a later failure of it is observed (never unobserved), not reported. The instance counts per plugin
/// (ignoring
/// case) the abandoned calls that still run; while that count is at <c>plugins.abandonedCalls</c>, a new call of that
/// plugin is refused at once without starting it, and <see cref="PluginFaulted"/> is raised once so the application can
/// mark the plugin failed. The count falls again when an abandoned call ends. Thread safety: every member is
/// thread-safe;
/// one instance serves the whole application. The loader uses an instance without a limit (it counts, it never
/// refuses).
/// </summary>
/// <remarks>
/// Primitive: per-plugin counters are two single words, so atomics (<see cref="Interlocked"/>, <see cref="Volatile"/>)
/// and a
/// <see cref="ConcurrentDictionary{TKey, TValue}"/> for the lookup; no lock, because no state spans two words and no
/// callback
/// runs while anything is held. The event is raised outside every critical section.
/// </remarks>
public sealed class PluginCalls
{
    #region Configuration and state

    /// <summary>The longest finite wait <see cref="Task.Delay(TimeSpan, CancellationToken)"/> accepts (its timer
    /// maximum).</summary>
    private static readonly TimeSpan _MaxWait = TimeSpan.FromMilliseconds(uint.MaxValue - 1.0);

    /// <summary>
    /// Counters per plugin. Plugin names are validated at the scan and come from the application's own records, so this
    /// dictionary grows with the number of plugins, not with anything a plugin controls at run time.
    /// </summary>
    private readonly ConcurrentDictionary<string, State> _States = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Live holder of <see cref="PluginLimits.AbandonedCalls"/>; <see langword="null"/> counts without
    /// refusing.</summary>
    private readonly Limit? _AbandonedCalls;

    /// <summary>The hit sentences; set when <see cref="_AbandonedCalls"/> is.</summary>
    private readonly PluginLimitTexts? _Texts;

    #endregion

    #region Construction

    /// <summary>Creates the accounting.</summary>
    /// <param name="abandonedCalls">Live holder of <see cref="PluginLimits.AbandonedCalls"/>; <see langword="null"/>
    /// counts without ever refusing.</param>
    /// <param name="texts">The hit sentences; required when <paramref name="abandonedCalls"/> is given.</param>
    /// <exception cref="ArgumentNullException"><paramref name="abandonedCalls"/> is given and <paramref name="texts"/>
    /// is null.</exception>
    /// <exception cref="ArgumentException">The holder's definition is not
    /// <see cref="PluginLimits.AbandonedCalls"/>.</exception>
    public PluginCalls(Limit? abandonedCalls = null, PluginLimitTexts? texts = null)
    {
        if (abandonedCalls is not null)
        {
            ArgumentNullException.ThrowIfNull(texts);
            if (!ReferenceEquals(abandonedCalls.Definition, PluginLimits.AbandonedCalls))
            {
                throw new ArgumentException(
                    Invariant($"The holder is of the limit {abandonedCalls.Definition.Key}, not {PluginLimits.AbandonedCalls.Key}."),
                    nameof(abandonedCalls));
            }
        }

        _AbandonedCalls = abandonedCalls;
        _Texts = texts;
    }

    #endregion

    #region Bounded calls

    /// <summary>
    /// Raised once per plugin, when a call arrives while the plugin's abandoned calls are at the limit (the plugin has
    /// hung
    /// more calls than it may). Raised on the initiating caller's thread and may run concurrently for different
    /// plugins, so handlers writing to single-writer state (such as a registry) must serialize their updates; the
    /// handler must not throw (an exception reaches the caller of the refused call) and must not block. The usual
    /// handler marks the plugin failed and disables its contributions.
    /// </summary>
    public event EventHandler<PluginFaultedEventArgs>? PluginFaulted;

    /// <summary>The calls of <paramref name="pluginName"/> that timed out and still run.</summary>
    /// <param name="pluginName">The plugin's name.</param>
    /// <returns>The count now; <c>0</c> for an unknown plugin.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pluginName"/> is null.</exception>
    public int AbandonedCount(string pluginName)
    {
        ArgumentNullException.ThrowIfNull(pluginName);
        return _States.TryGetValue(pluginName, out State? state)
            ? Volatile.Read(ref state.Abandoned)
            : 0;
    }

    /// <summary>Runs <paramref name="call"/> bounded by <paramref name="timeout"/>.</summary>
    /// <param name="pluginName">Plugin whose code runs; for the texts and the accounting.</param>
    /// <param name="call">The plugin code.</param>
    /// <param name="timeout">Positive, or <see cref="Timeout.InfiniteTimeSpan"/> (the limit is off).</param>
    /// <param name="timeoutText">Builds the hit sentence: plugin name and the timeout.</param>
    /// <returns>The outcome; never throws for plugin behavior.</returns>
    /// <exception cref="ArgumentException"><paramref name="pluginName"/> is blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> or <paramref name="timeoutText"/> is
    /// null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is zero or negative and not infinite,
    /// or
    /// above 49 days.</exception>
    public async ValueTask<PluginCallResult> RunAsync(string pluginName, Action call, TimeSpan timeout,
        Func<string, TimeSpan, string> timeoutText)
    {
        ArgumentNullException.ThrowIfNull(call);
        PluginCallResult<bool> result = await _RunAsync(pluginName, () => Task.Run(() =>
        {
            call();
            return true;
        }, CancellationToken.None), timeout, timeoutText).ConfigureAwait(false);
        return new PluginCallResult(result.Succeeded, result.TimedOut, result.Refused, result.Reason);
    }

    /// <summary>Runs <paramref name="call"/> bounded by <paramref name="timeout"/> and returns its value.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="pluginName">Plugin whose code runs; for the texts and the accounting.</param>
    /// <param name="call">The plugin code.</param>
    /// <param name="timeout">Positive, or <see cref="Timeout.InfiniteTimeSpan"/> (the limit is off).</param>
    /// <param name="timeoutText">Builds the hit sentence: plugin name and the timeout.</param>
    /// <returns>The outcome; never throws for plugin behavior.</returns>
    /// <exception cref="ArgumentException"><paramref name="pluginName"/> is blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> or <paramref name="timeoutText"/> is
    /// null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is out of range.</exception>
    public async ValueTask<PluginCallResult<T>> RunAsync<T>(string pluginName, Func<T> call, TimeSpan timeout,
        Func<string, TimeSpan, string> timeoutText)
    {
        ArgumentNullException.ThrowIfNull(call);

        // Task.Run(Func<T>) runs the delegate on a pool thread; the shared core starts it only after the admission
        // check.
        return await _RunAsync(pluginName, () => Task.Run(call, CancellationToken.None), timeout, timeoutText)
            .ConfigureAwait(false);
    }

    /// <summary>Runs an asynchronous <paramref name="call"/> bounded by <paramref name="timeout"/>; the delegate itself
    /// starts on a pool thread.</summary>
    /// <param name="pluginName">Plugin whose code runs; for the texts and the accounting.</param>
    /// <param name="call">The plugin code; the call counts as running until its task completes.</param>
    /// <param name="timeout">Positive, or <see cref="Timeout.InfiniteTimeSpan"/> (the limit is off).</param>
    /// <param name="timeoutText">Builds the hit sentence: plugin name and the timeout.</param>
    /// <returns>The outcome; never throws for plugin behavior.</returns>
    /// <exception cref="ArgumentException"><paramref name="pluginName"/> is blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> or <paramref name="timeoutText"/> is
    /// null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is out of range.</exception>
    public async ValueTask<PluginCallResult> RunTaskAsync(string pluginName, Func<Task> call, TimeSpan timeout,
        Func<string, TimeSpan, string> timeoutText)
    {
        ArgumentNullException.ThrowIfNull(call);
        PluginCallResult<bool> result = await _RunAsync(pluginName, () => Task.Run(async () =>
        {
            await call().ConfigureAwait(false);
            return true;
        }, CancellationToken.None), timeout, timeoutText).ConfigureAwait(false);
        return new PluginCallResult(result.Succeeded, result.TimedOut, result.Refused, result.Reason);
    }

    /// <summary>Runs an asynchronous <paramref name="call"/> that returns a value, bounded by
    /// <paramref name="timeout"/>.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="pluginName">Plugin whose code runs; for the texts and the accounting.</param>
    /// <param name="call">The plugin code; the call counts as running until its task completes.</param>
    /// <param name="timeout">Positive, or <see cref="Timeout.InfiniteTimeSpan"/> (the limit is off).</param>
    /// <param name="timeoutText">Builds the hit sentence: plugin name and the timeout.</param>
    /// <returns>The outcome; never throws for plugin behavior.</returns>
    /// <exception cref="ArgumentException"><paramref name="pluginName"/> is blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> or <paramref name="timeoutText"/> is
    /// null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is out of range.</exception>
    public async ValueTask<PluginCallResult<T>> RunTaskAsync<T>(string pluginName, Func<Task<T>> call, TimeSpan timeout,
        Func<string, TimeSpan, string> timeoutText)
    {
        ArgumentNullException.ThrowIfNull(call);

        // Task.Run(Func<Task<T>>) unwraps the returned task, so an async handler counts as running until it completes.
        return await _RunAsync(pluginName, () => Task.Run(call, CancellationToken.None), timeout, timeoutText)
            .ConfigureAwait(false);
    }

    #endregion

    #region Waits and timeouts

    /// <summary>
    /// Waits for a plugin call for at most <paramref name="timeout"/> and tells a timeout from a failure of the plugin
    /// by what
    /// the wait itself saw, not by the type of an exception: <c>Task.WaitAsync</c> would throw the same
    /// <c>TimeoutException</c>
    /// for its own timer and for a plugin that throws one, and the plugin would then be reported as too slow although
    /// it failed.
    /// </summary>
    /// <param name="pluginTask">The running plugin call.</param>
    /// <param name="timeout">Longest wait; <see cref="Timeout.InfiniteTimeSpan"/> waits until the call ends.</param>
    /// <param name="cancellationToken">Cancels the wait (the application is shutting down).</param>
    /// <returns>
    /// <see langword="true"/> when the call finished within the timeout, <see langword="false"/> when the timeout ended
    /// the wait.
    /// A failure of the plugin is not returned but thrown, as the exception of the plugin.
    /// </returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled, or the plugin
    /// was cancelled.</exception>
    internal static async ValueTask<bool> WaitWithinAsync(Task pluginTask, TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        // The timer is linked to the caller's token, so a cancelled wait ends the timer as well. It is cancelled by
        // hand when the
        // call finishes first, so that no timer outlives the wait.
        using CancellationTokenSource timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task delay = Task.Delay(timeout, timer.Token);
        Task finished = await Task.WhenAny(pluginTask, delay).ConfigureAwait(false);

        // A call that finishes in the same moment as the timer wins: it was in time, and its outcome is not thrown
        // away.
        if (!ReferenceEquals(finished, pluginTask) && !pluginTask.IsCompleted)
        {
            // The timer ends the wait either because the application cancelled it (the cancellation continues to the
            // caller) or
            // because the time is up.
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }

        await timer.CancelAsync().ConfigureAwait(false);

        // Awaiting the finished call rethrows what the plugin threw, exactly as it was thrown (a TimeoutException of
        // the plugin
        // stays a failure of the plugin).
        await pluginTask.ConfigureAwait(false);
        return true;
    }

    /// <summary>Refuses a wait that is neither positive nor infinite, or longer than a timer can hold.</summary>
    /// <param name="timeout">The wait; <c>PluginLimits.TimeoutOf</c> of a live time limit.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is zero, negative and not infinite, or
    /// above 49 days.</exception>
    internal static void CheckTimeout(TimeSpan timeout)
    {
        if (timeout != Timeout.InfiniteTimeSpan && (timeout <= TimeSpan.Zero || timeout > _MaxWait))
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout,
                "The wait is a positive time of at most 49 days, or infinite.");
        }
    }

    #endregion

    #region Abandoning a call

    /// <summary>The shared core: admission, start, bounded wait, abandonment.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="pluginName">Plugin whose code runs.</param>
    /// <param name="startOnPool">Starts the plugin code on a pool thread; called only after the admission
    /// check.</param>
    /// <param name="timeout">The wait.</param>
    /// <param name="timeoutText">Builds the hit sentence of a timeout.</param>
    /// <returns>The outcome.</returns>
    private async ValueTask<PluginCallResult<T>> _RunAsync<T>(string pluginName, Func<Task<T>> startOnPool,
        TimeSpan timeout,
        Func<string, TimeSpan, string> timeoutText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginName);
        ArgumentNullException.ThrowIfNull(timeoutText);
        CheckTimeout(timeout);
        State state = _States.GetOrAdd(pluginName, static _ => new State());

        // 1. Admission. One read of the limit per decision (off is long.MaxValue). The check is not atomic with the
        // start:
        // callers that arrive together may overshoot the limit by the number of concurrent callers; that is
        // accepted,
        // because the limit protects the thread pool from a plugin that hangs again and again, not from one extra
        // call.
        long ceiling = _AbandonedCalls?.Ceiling ?? long.MaxValue;
        if (Volatile.Read(ref state.Abandoned) >= ceiling)
        {
            // Non-null: a finite ceiling exists only with a holder, and the constructor requires texts with a holder.
            string refusal = _Texts!.AbandonedCalls(pluginName, LimitValue.Of(ceiling));
            if (Interlocked.CompareExchange(ref state.Faulted, 1, 0) == 0)
            {
                PluginFaulted?.Invoke(this, new PluginFaultedEventArgs(pluginName, refusal));
            }

            return new PluginCallResult<T>(false, false, true, default, refusal);
        }

        // 2. Start on a pool thread: a plugin that blocks before it returns (a lock, sync-over-async, a sleep) cannot
        // block
        //    the caller; then the bounded wait.
        Task<T> task = startOnPool();
        try
        {
            if (!await WaitWithinAsync(task, timeout, CancellationToken.None).ConfigureAwait(false))
            {
                _Abandon(task, state);
                return new PluginCallResult<T>(false, true, false, default, timeoutText(pluginName, timeout));
            }

            T value = await task.ConfigureAwait(false);
            return new PluginCallResult<T>(true, false, false, value, null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The containment boundary: whatever plugin code throws becomes the reason of this call only. An
            // OutOfMemoryException is not swallowed: after it nothing the process does next is known to be sound.
            return new PluginCallResult<T>(false, false, false, default, PluginFailures.Describe(ex));
        }
    }

    /// <summary>
    /// Counts an abandoned call and arranges that its end is observed: the count falls when the task ends and a later
    /// fault
    /// of it is read (never an unobserved task exception). The increment comes first, so the decrement cannot run
    /// before it.
    /// </summary>
    /// <param name="task">The abandoned call.</param>
    /// <param name="state">The plugin's counters.</param>
    private static void _Abandon(Task task, State state)
    {
        _ = Interlocked.Increment(ref state.Abandoned);
        _ = task.ContinueWith(static (ended, s) =>
        {
            // Reading Exception is what marks a failure as observed.
            _ = ended.Exception;
            _ = Interlocked.Decrement(ref ((State)s!).Abandoned);
        }, state, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    #endregion

    #region Call states

    /// <summary>Per-plugin counters; fields are touched only with <see cref="Interlocked"/> and
    /// <see cref="Volatile"/>.</summary>
    private sealed class State
    {
        /// <summary>Abandoned calls that still run.</summary>
        internal int Abandoned;

        /// <summary>1 after <see cref="PluginFaulted"/> was raised for the plugin.</summary>
        internal int Faulted;
    }

    #endregion
}
