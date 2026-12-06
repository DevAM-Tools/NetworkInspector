// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.PluginHosting;

/// <summary>
/// Runs every delegate a plugin gave the core through a <see cref="PluginGuard"/>, counts its faults, reports each
/// contributor
/// once, and keeps the list of plugins that are disabled (marked failed). Rule: code that a plugin supplied is never
/// called raw
/// after start. Delegates that run on the caller's thread by design go through <see cref="TryRead{T}"/> (exceptions
/// contained, a
/// hang is not); everything that may block goes through <see cref="RunAsync{T}"/> or
/// <see cref="RunTaskAsync{T}(string, string, Func{Task{T}})"/> (bounded by
/// <c>plugins.callTimeout</c>).
/// </summary>
/// <remarks>
/// Thread safety: reads are lock-free snapshots; the disabled list changes under one lock and is published with a
/// Volatile write;
/// counters are Interlocked words.
/// <para>Security: a disabled plugin stays disabled for the rest of the run. Threat: a plugin that keeps hanging
/// threads or
/// throwing consumes pool threads and reports. Rejected: re-enabling after the abandoned calls ended (a plugin that
/// hung twice
/// cannot be trusted with the next call); the user restarts the application to retry. Residual risk: process-level
/// faults cannot
/// be contained in process — an unhandled exception on a thread the plugin created, an <c>async void</c> method of the
/// plugin, a
/// stack overflow, and out of memory end the process; the unhandled-exception handler of the host names the plugin
/// (docs/decisions/plugin-in-process.md).</para>
/// </remarks>
/// <seealso cref="PluginGuard"/>
/// <seealso cref="PluginCalls"/>
internal sealed class PluginContainment
{
    #region State

    /// <summary>The calls of this run: abandoned-call accounting and the fault event.</summary>
    private readonly PluginCalls _Calls;

    /// <summary>Live <c>plugins.callTimeout</c>, read for the timeout sentence.</summary>
    private readonly Limit _CallTimeout;

    /// <summary>Where faults and disables are reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>The display name of a plugin by its unique name.</summary>
    private readonly Func<string, string> _UiNameOf;

    /// <summary>Contained faults per plugin.</summary>
    private readonly ConcurrentDictionary<string, FaultCounter> _Faults = new(StringComparer.Ordinal);

    /// <summary>The cached report delegate per plugin. Perf: a successful call allocates no closure.</summary>
    private readonly ConcurrentDictionary<string, Action<string>> _Reports = new(StringComparer.Ordinal);

    /// <summary>The one factory delegate over <see cref="_BuildReport"/>; built in the constructor so a lookup
    /// allocates nothing.</summary>
    private readonly Func<string, Action<string>> _ReportFactory;

    /// <summary>The disabled plugins with their reason; published by compare-exchange, read with a volatile
    /// read.</summary>
    private FrozenDictionary<string, string> _Disabled = FrozenDictionary<string, string>.Empty;

    /// <summary>Creates the seam: builds the <see cref="PluginCalls"/> (live <c>plugins.abandonedCalls</c>) and the
    /// <see cref="PluginGuard"/> (live <c>plugins.callTimeout</c>) and subscribes to
    /// <see cref="PluginCalls.PluginFaulted"/>, so the
    /// plugin whose hung calls reached <c>plugins.abandonedCalls</c> is disabled without any wiring in the
    /// composition.</summary>
    /// <param name="abandonedCalls">Live holder of <see cref="PluginLimits.AbandonedCalls"/>.</param>
    /// <param name="callTimeout">Live holder of <see cref="PluginLimits.CallTimeout"/>.</param>
    /// <param name="texts">The hit sentences, <c>PluginLimitTexts.WithChangeHint(BaseAppLimits.ChangeHint)</c>.</param>
    /// <param name="messages">The hub: one Error per fault contributor, source <c>plugin {UiName}</c>.</param>
    /// <param name="uiNameOf">The display name of a plugin by its unique name (the name itself when unknown).</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal PluginContainment(Limit abandonedCalls, Limit callTimeout, PluginLimitTexts texts, IMessageSink messages,
        Func<string, string> uiNameOf)
    {
        ArgumentNullException.ThrowIfNull(abandonedCalls);
        ArgumentNullException.ThrowIfNull(callTimeout);
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(uiNameOf);
        _CallTimeout = callTimeout;
        _Messages = messages;
        _UiNameOf = uiNameOf;
        _ReportFactory = _BuildReport;
        _Calls = new PluginCalls(abandonedCalls, texts);
        _Calls.PluginFaulted += (_, fault) => MarkDisabled(fault.PluginName, fault.Reason);
        Guard = new PluginGuard(_Calls, callTimeout, texts);
    }

    /// <summary>The guard over the one <see cref="PluginCalls"/> of this run, for the web package's contribution
    /// factories.</summary>
    internal PluginGuard Guard { get; }

    /// <summary>Raised once per plugin, after the list changed, with the plugin name and the reason. Handlers must not
    /// block.</summary>
    internal event Action<string, string>? Disabled;

    /// <summary>Raised after a fault was counted, with the plugin name.</summary>
    internal event Action<string>? FaultCounted;

    #endregion

    #region Disabled plugins

    /// <summary>Whether the plugin is marked failed; its contributions are then refused, hidden, or shown as not
    /// available.</summary>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <param name="text">Then <c>plugin {UiName} is disabled: {reason}</c>.</param>
    /// <returns><see langword="true"/> when disabled.</returns>
    internal bool IsDisabled(string pluginName, [NotNullWhen(true)] out string? text)
    {
        if (Volatile.Read(ref _Disabled).TryGetValue(pluginName, out string? reason))
        {
            text = Invariant($"plugin {_UiNameOf(pluginName)} is disabled: {reason}");
            return true;
        }

        text = null;
        return false;
    }

    /// <summary>Marks a plugin failed once (the first reason wins), raises <see cref="Disabled"/>, and emits one
    /// Error.</summary>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <param name="reason">Why, one sentence.</param>
    internal void MarkDisabled(string pluginName, string reason)
    {
        ArgumentNullException.ThrowIfNull(pluginName);
        ArgumentNullException.ThrowIfNull(reason);
        // Copy-on-write by compare-exchange, no lock: reads on every plugin call stay lock-free, a disable happens at
        // most once
        // per plugin and run, and the copy is built outside any lock. Of two racing disables of one plugin exactly one
        // publishes (the first reason wins); the other sees the name on its retry and returns.
        while (true)
        {
            FrozenDictionary<string, string> current = Volatile.Read(ref _Disabled);
            if (current.ContainsKey(pluginName))
            {
                return;
            }

            Dictionary<string, string> next = new(current, StringComparer.Ordinal) { [pluginName] = reason };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Disabled, next.ToFrozenDictionary(StringComparer
                .Ordinal), current), current))
            {
                break;
            }
        }

        // After the lock: each handler in its own try, then the one Error that reports the disable.
        foreach (Delegate handler in Disabled?.GetInvocationList() ?? [])
        {
            try
            {
                ((Action<string, string>)handler)(pluginName, reason);
            }
            catch (Exception exception)
            {
                _Messages.Emit(MessageType.Error, "plugins", Invariant($"A handler of PluginContainment.Disabled failed: {SafeExceptionText.Message(exception)}"),
                    exception);
            }
        }

        _Messages.Emit(MessageType.Error, _Source(pluginName), Invariant($"plugin {_UiNameOf(pluginName)} is disabled: {reason}"));
    }

    #endregion

    #region Faults

    /// <summary>Contained faults of one plugin since start: exceptions and timeouts, not refusals.</summary>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <returns>The count.</returns>
    internal int FaultsOf(string pluginName) => _Faults.TryGetValue(pluginName, out FaultCounter? counter)
        ? Volatile.Read(ref counter.Count)
        : 0;

    /// <summary>Counts one fault and raises <see cref="FaultCounted"/>.</summary>
    /// <param name="pluginName">The plugin's unique name.</param>
    private void _CountFault(string pluginName)
    {
        _ = Interlocked.Increment(ref _Faults.GetOrAdd(pluginName, static _ => new FaultCounter()).Count);
        FaultCounted?.Invoke(pluginName);
    }

    /// <summary>The report delegate of a plugin: one Error per fault contributor; nothing once the plugin is disabled
    /// (the disable
    /// already emitted the one Error that names it).</summary>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <returns>The cached delegate.</returns>
    /// <remarks>Perf: the factory is one cached delegate (<see cref="_ReportFactory"/>), so a lookup of an existing
    /// plugin allocates
    /// nothing; a new delegate is built once per plugin.</remarks>
    private Action<string> _ReportOf(string pluginName) => _Reports.GetOrAdd(pluginName, _ReportFactory);

    /// <summary>Builds the report delegate of one plugin; called once per plugin through
    /// <see cref="_ReportFactory"/>.</summary>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <returns>The delegate that emits one Error unless the plugin is disabled.</returns>
    private Action<string> _BuildReport(string pluginName) => text =>
    {
        if (!IsDisabled(pluginName, out _))
        {
            _Messages.Emit(MessageType.Error, _Source(pluginName), text);
        }
    };

    /// <summary>The message source of a plugin: <c>plugin {UiName}</c>.</summary>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <returns>The source.</returns>
    private string _Source(string pluginName) => Invariant($"plugin {_UiNameOf(pluginName)}");

    #endregion

    #region Calls

    /// <summary>Calls a cheap synchronous plugin delegate on the caller's thread; an exception is contained and
    /// reported once per
    /// contributor. Not bounded in time (use only where the caller cannot await).</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <param name="contributor">What is called; the key of the once-only report.</param>
    /// <param name="read">The delegate.</param>
    /// <param name="value">The value when the call succeeded.</param>
    /// <returns><see langword="false"/> when the plugin is disabled or the call threw.</returns>
    internal bool TryRead<T>(string pluginName, string contributor, Func<T> read, [NotNullWhen(true)] out T? value)
    {
        value = default;
        if (IsDisabled(pluginName, out _))
        {
            return false;
        }

        if (!Guard.TryCall(pluginName, contributor, read, out T? result, _ReportOf(pluginName)))
        {
            _CountFault(pluginName);
            return false;
        }

        // A delegate that answered null gave no value; that is no fault.
        value = result;
        return value is not null;
    }

    /// <summary>Runs a synchronous plugin delegate on a pool thread, bounded by <c>plugins.callTimeout</c>.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <param name="contributor">What is called.</param>
    /// <param name="call">The delegate.</param>
    /// <returns>The outcome.</returns>
    internal ValueTask<PluginCallResult<T>> RunAsync<T>(string pluginName, string contributor, Func<T> call)
    {
        ArgumentNullException.ThrowIfNull(call);
        return RunTaskAsync(pluginName, contributor, () => Task.FromResult(call()));
    }

    /// <summary>Runs an asynchronous plugin delegate on a pool thread, bounded by <c>plugins.callTimeout</c>: the wait
    /// ends at the
    /// bound, the call is abandoned (and counted by <see cref="PluginCalls"/>), the caller goes on.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <param name="contributor">What is called.</param>
    /// <param name="call">The delegate.</param>
    /// <returns>The outcome.</returns>
    internal ValueTask<PluginCallResult<T>> RunTaskAsync<T>(string pluginName, string contributor,
        Func<Task<T>> call) =>
        RunTaskAsync(pluginName, contributor, call, CancellationToken.None);

    /// <summary>The same as <see cref="RunTaskAsync{T}(string, string, Func{Task{T}})"/> for a call made on behalf of a
    /// caller that
    /// may cancel it: a call that did not succeed while that caller's token is cancelled, and that the bound did not
    /// end, is not
    /// counted as a fault of the plugin.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <param name="contributor">What is called.</param>
    /// <param name="call">The delegate.</param>
    /// <param name="callerCancellation">The caller's token; only read after the call, never passed on (the bounded wait
    /// runs to the
    /// end of the call or the bound), so it is not named as a token of this method.</param>
    /// <returns>The outcome.</returns>
    /// <remarks>A handler that observes its token throws when its caller cancels; that is the caller's decision, not a
    /// fault of the
    /// plugin, so it neither shows in <see cref="FaultsOf"/> nor raises <see cref="FaultCounted"/>. A timeout stays a
    /// fault even
    /// when the caller cancelled too: the plugin ignored the bound. Disabling is unaffected either way: only abandoned
    /// calls
    /// disable a plugin, and a call that ended is not abandoned.</remarks>
    internal async ValueTask<PluginCallResult<T>> RunTaskAsync<T>(string pluginName, string contributor,
        Func<Task<T>> call,
        CancellationToken callerCancellation)
    {
        PluginCallResult<T> result = await Guard.RunAsync(pluginName, contributor, call, _ReportOf(pluginName))
            .ConfigureAwait(false);
        bool callerCancelled = callerCancellation.IsCancellationRequested && !result.TimedOut;
        if (!result.Succeeded && !result.Refused && !callerCancelled)
        {
            _CountFault(pluginName);
        }

        return result;
    }

    #endregion

    #region Answers

    /// <summary>The answer of a plugin command whose bounded call did not succeed: refused → the call's reason or the
    /// disabled
    /// text; timed out → <see cref="TimeoutText"/>; threw → <c>{command} failed: see the Messages page</c>. Always code
    /// <c>Failed</c>; no exception text reaches the caller.</summary>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="commandName">The command name.</param>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <param name="call">The failed call.</param>
    /// <returns>The answer.</returns>
    internal CommandResult<TResult> ToAnswer<TResult>(string commandName, string pluginName,
        PluginCallResult<CommandResult<TResult>> call)
        where TResult : class => CommandResult.Fail<TResult>(FailureOf(commandName, pluginName, call.Refused, call
            .TimedOut, call.Reason));

    /// <summary>The error of a failed plugin call of a command (its handler or its validator), by the rules of
    /// <see cref="ToAnswer{TResult}"/>.</summary>
    /// <param name="commandName">The command name.</param>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <param name="refused">Whether the call was refused.</param>
    /// <param name="timedOut">Whether the call was abandoned at the bound.</param>
    /// <param name="reason">The reason of a refusal.</param>
    /// <returns>An error with code <c>Failed</c>.</returns>
    internal CommandError FailureOf(string commandName, string pluginName, bool refused, bool timedOut, string? reason)
    {
        string text;
        if (refused)
        {
            text = IsDisabled(pluginName, out string? disabled)
                ? disabled
                : reason ?? Invariant($"{commandName} was refused");
        }
        else if (timedOut)
        {
            text = TimeoutText(commandName, pluginName);
        }
        else
        {
            text = Invariant($"{commandName} failed: see the Messages page");
        }

        return new CommandError(CommandErrorCode.Failed, text, null);
    }

    /// <summary><c>{command} did not answer within {n} s: {UiName} may be stuck</c>; n is the live timeout in seconds,
    /// formatted
    /// <c>0.###</c> in the invariant culture.</summary>
    /// <param name="commandName">The command name.</param>
    /// <param name="pluginName">The plugin's unique name.</param>
    /// <returns>The sentence.</returns>
    internal string TimeoutText(string commandName, string pluginName) =>
        Invariant($"{commandName} did not answer within {TimeoutSeconds} s: {_UiNameOf(pluginName)} may be stuck");

    /// <summary>The live <c>plugins.callTimeout</c> in seconds, formatted <c>0.###</c> in the invariant culture
    /// (<c>1</c>,
    /// <c>1.5</c>); the one formatting of every timeout sentence of plugin calls.</summary>
    internal string TimeoutSeconds => (_CallTimeout.Ceiling / 1_000d).ToString("0.###", CultureInfo.InvariantCulture);

    #endregion

    #region Counter

    /// <summary>One counter word per plugin; Interlocked access.</summary>
    private sealed class FaultCounter
    {
        /// <summary>The count.</summary>
        internal int Count;
    }

    #endregion
}
