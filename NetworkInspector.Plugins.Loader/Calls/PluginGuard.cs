// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// Contains calls from the application into delegates a plugin supplied (command handlers and validators, event
/// handlers,
/// status, menu, and toolbar contributions, readers, factories): an exception is caught and reported as one line per
/// (plugin, contributor); a call that does not end within <c>plugins.callTimeout</c> is abandoned; a plugin whose
/// abandoned
/// calls reach <c>plugins.abandonedCalls</c> is refused further calls. Use <see cref="TryCall"/> only for callbacks
/// that
/// must be cheap and cannot wait (it runs on the caller's thread and has no time limit: a callback that never returns
/// blocks that caller); use <see cref="RunAsync"/> for everything that may block, wait, or take long.
/// Thread safety: every member is thread-safe.
/// </summary>
/// <remarks>
/// Security: this contains plugin faults inside the process; it is not a sandbox. Plugin code that runs in the process
/// can
/// still end it: an unhandled exception on a thread the plugin created, an <c>async void</c> method that throws, a
/// stack
/// overflow, and an out-of-memory condition cannot be caught here (the runtime ends the process;
/// <see cref="OutOfMemoryException"/>
/// is deliberately not swallowed). Mitigation: the application's unhandled-exception handler names the plugin when the
/// stack identifies one. Accepted: plugins are code the user added to the plugin paths and accepted by license, loaded
/// in process for speed and simplicity (one address space for settings, sources, and rows). Rejected for now: running
/// each
/// plugin in its own process (every contribution would cross a process boundary, and the plugin API passes delegates).
/// Residual risk is documented in the plugin guide and the architecture ("Easy to miss").
/// Primitive: counters in a <see cref="ConcurrentDictionary{TKey, TValue}"/> with <see cref="Interlocked"/> increments,
/// and
/// the once-only reports by <c>TryAdd</c>; no lock.
/// </remarks>
public sealed class PluginGuard
{
    #region Configuration and state

    /// <summary>The shared accounting of abandoned calls.</summary>
    private readonly PluginCalls _Calls;

    /// <summary>Live holder of <c>plugins.callTimeout</c>, read once per call.</summary>
    private readonly Limit _CallTimeout;

    /// <summary>The hit sentences.</summary>
    private readonly PluginLimitTexts _Texts;

    /// <summary>Problems per plugin (ignoring case). Grows with the plugins the application loaded, never with run-time
    /// input.</summary>
    private readonly ConcurrentDictionary<string, FaultCounter> _Faults = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The (plugin, contributor) keys already reported. Why once per key: a status item that throws on every refresh
    /// must not
    /// write one Error per refresh. The key set grows with the contributors the application registered, never with
    /// plugin
    /// input at run time.
    /// </summary>
    private readonly ConcurrentDictionary<string, byte> _Reported = new(StringComparer.Ordinal);

    #endregion

    #region Construction

    /// <summary>Creates the guard over one shared <see cref="PluginCalls"/>.</summary>
    /// <param name="calls">The accounting of abandoned calls; the application also subscribes its
    /// <see cref="PluginCalls.PluginFaulted"/>.</param>
    /// <param name="callTimeout">Live holder of <see cref="PluginLimits.CallTimeout"/>, read once per call.</param>
    /// <param name="texts">The hit sentences (the call time limit).</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The holder is not of <see cref="PluginLimits.CallTimeout"/>.</exception>
    public PluginGuard(PluginCalls calls, Limit callTimeout, PluginLimitTexts texts)
    {
        ArgumentNullException.ThrowIfNull(calls);
        ArgumentNullException.ThrowIfNull(callTimeout);
        ArgumentNullException.ThrowIfNull(texts);
        if (!ReferenceEquals(callTimeout.Definition, PluginLimits.CallTimeout))
        {
            throw new ArgumentException(
                Invariant($"The holder is of the limit {callTimeout.Definition.Key}, not {PluginLimits.CallTimeout.Key}."), nameof(callTimeout));
        }

        _Calls = calls;
        _CallTimeout = callTimeout;
        _Texts = texts;
    }

    #endregion

    #region Guarded calls

    /// <summary>Runs a cheap synchronous callback on the caller's thread and contains an exception.</summary>
    /// <param name="plugin">The plugin's name.</param>
    /// <param name="contributor">What was called (a command name, <c>status item x</c>); the key of the once-only
    /// report.</param>
    /// <param name="call">The plugin's callback.</param>
    /// <param name="report">Receives the one-line text of the first failure of this (plugin, contributor); called at
    /// most once per key.</param>
    /// <returns><see langword="true"/> when the callback returned; <see langword="false"/> when it threw.</returns>
    /// <exception cref="ArgumentException">A name is blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> or <paramref name="report"/> is
    /// null.</exception>
    public bool TryCall(string plugin, string contributor, Action call, Action<string> report)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plugin);
        ArgumentException.ThrowIfNullOrWhiteSpace(contributor);
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(report);
        try
        {
            call();
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The containment boundary for plugin callbacks: every other exception is the plugin's, never the
            // application's.
            _Fault(plugin, contributor, PluginFailures.Describe(ex), report);
            return false;
        }
    }

    /// <summary>Runs a cheap synchronous callback that returns a value on the caller's thread and contains an
    /// exception.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="plugin">The plugin's name.</param>
    /// <param name="contributor">What was called; the key of the once-only report.</param>
    /// <param name="call">The plugin's callback.</param>
    /// <param name="value">The callback's result when it returned; default when it threw.</param>
    /// <param name="report">Receives the one-line text of the first failure of this key.</param>
    /// <returns><see langword="true"/> when the callback returned; <see langword="false"/> when it threw.</returns>
    /// <exception cref="ArgumentException">A name is blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> or <paramref name="report"/> is
    /// null.</exception>
    public bool TryCall<T>(string plugin, string contributor, Func<T> call, [MaybeNullWhen(false)] out T value,
        Action<string> report)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plugin);
        ArgumentException.ThrowIfNullOrWhiteSpace(contributor);
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(report);
        try
        {
            value = call();
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Same boundary as TryCall without a value.
            _Fault(plugin, contributor, PluginFailures.Describe(ex), report);
            value = default;
            return false;
        }
    }

    /// <summary>
    /// Runs an asynchronous or possibly blocking callback on a pool thread, bounded by the live call limit, and reports
    /// a
    /// failure, a timeout, or a refusal once per (plugin, contributor).
    /// </summary>
    /// <param name="plugin">The plugin's name.</param>
    /// <param name="contributor">What was called; the key of the once-only report.</param>
    /// <param name="call">The plugin's callback.</param>
    /// <param name="report">Receives the one-line text of the first problem of this key.</param>
    /// <returns>
    /// The outcome of
    /// <see cref="PluginCalls.RunTaskAsync(string, Func{Task}, TimeSpan, Func{string, TimeSpan, string})"/>; the
    /// caller words its own answer from <see cref="PluginCallResult.TimedOut"/>,
    /// <see cref="PluginCallResult.Refused"/>, and
    /// <see cref="PluginCallResult.Reason"/>.
    /// </returns>
    /// <exception cref="ArgumentException">A name is blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> or <paramref name="report"/> is
    /// null.</exception>
    public async ValueTask<PluginCallResult> RunAsync(string plugin, string contributor, Func<Task> call,
        Action<string> report)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plugin);
        ArgumentException.ThrowIfNullOrWhiteSpace(contributor);
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(report);
        PluginCallResult result = await _Calls.RunTaskAsync(plugin, call, PluginLimits.TimeoutOf(_CallTimeout), _Texts
            .CallTimeout)
            .ConfigureAwait(false);
        if (!result.Succeeded)
        {
            _Fault(plugin, contributor, result.Reason ?? string.Empty, report);
        }

        return result;
    }

    /// <summary>The same as <see cref="RunAsync(string, string, Func{Task}, Action{string})"/> for a callback that
    /// returns a value.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="plugin">The plugin's name.</param>
    /// <param name="contributor">What was called; the key of the once-only report.</param>
    /// <param name="call">The plugin's callback.</param>
    /// <param name="report">Receives the one-line text of the first problem of this key.</param>
    /// <returns>The outcome with the value when it succeeded.</returns>
    /// <exception cref="ArgumentException">A name is blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> or <paramref name="report"/> is
    /// null.</exception>
    public async ValueTask<PluginCallResult<T>> RunAsync<T>(string plugin, string contributor, Func<Task<T>> call,
        Action<string> report)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plugin);
        ArgumentException.ThrowIfNullOrWhiteSpace(contributor);
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(report);
        PluginCallResult<T> result = await _Calls.RunTaskAsync(plugin, call, PluginLimits.TimeoutOf(_CallTimeout),
            _Texts.CallTimeout)
            .ConfigureAwait(false);
        if (!result.Succeeded)
        {
            _Fault(plugin, contributor, result.Reason ?? string.Empty, report);
        }

        return result;
    }

    /// <summary>The number of problems (failures, timeouts, refusals) the guard saw for a plugin, for the Plugins
    /// page.</summary>
    /// <param name="plugin">The plugin's name.</param>
    /// <returns>The count; <c>0</c> for a plugin without a problem.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plugin"/> is null.</exception>
    public int FaultCount(string plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        return _Faults.TryGetValue(plugin, out FaultCounter? counter)
            ? Volatile.Read(ref counter.Count)
            : 0;
    }

    #endregion

    #region Fault reporting

    /// <summary>Counts a problem and reports it once per (plugin, contributor).</summary>
    /// <param name="plugin">The plugin's name.</param>
    /// <param name="contributor">What was called.</param>
    /// <param name="reason">The problem's one-line reason.</param>
    /// <param name="report">The report sink.</param>
    private void _Fault(string plugin, string contributor, string reason, Action<string> report)
    {
        _ = Interlocked.Increment(ref _Faults.GetOrAdd(plugin, static _ => new FaultCounter()).Count);

        // The key folds the plugin name's case (names compare ignoring case) and keeps the contributor as given; '\n'
        // cannot be
        // part of a validated plugin name, so the two parts never run together.
        string key = plugin.ToUpperInvariant() + "\n" + contributor;
        if (_Reported.TryAdd(key, 0))
        {
            report(Invariant($"{contributor} of plugin '{plugin}': {reason}"));
        }
    }

    #endregion

    #region Fault counting

    /// <summary>One plugin's problem count; touched only with <see cref="Interlocked"/> and
    /// <see cref="Volatile"/>.</summary>
    private sealed class FaultCounter
    {
        /// <summary>The count.</summary>
        internal int Count;
    }

    #endregion
}
