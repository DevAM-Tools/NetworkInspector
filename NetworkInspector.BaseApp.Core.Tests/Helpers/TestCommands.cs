// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>Parameters of <c>sample.counter.add</c>.</summary>
/// <param name="Amount">The amount to add.</param>
public sealed record CounterAddParameters(long Amount);

/// <summary>The counter value.</summary>
/// <param name="Value">The value.</param>
public sealed record CounterValue(long Value);

/// <summary>Parameters of <c>test.counter.slow</c>.</summary>
/// <param name="Step">A number the test uses to tell calls apart.</param>
public sealed record SlowParameters(int Step = 0);

/// <summary>Parameters of <c>test.order.probe</c>: one required member.</summary>
/// <param name="Label">The required member.</param>
public sealed record ProbeParameters(string Label);

/// <summary>A parameters record with a secret.</summary>
/// <param name="User">The user name.</param>
/// <param name="Password">The secret.</param>
public sealed record LoginParameters(string User, [property: CommandSecret] string Password);

/// <summary>
/// The fixture commands of the pipeline tests and their state: a counter, a gate for the slow command, a gate a plugin
/// handler
/// blocks on, and the order of starts and ends. Thread-safe: the counter is Interlocked, the order list is locked.
/// </summary>
internal sealed class TestCommands
{
    #region Definitions

    /// <summary>The unique name of the fixture plugin.</summary>
    internal const string Plugin = "Test.Faulty";

    /// <summary>Adds an amount to the counter (untargeted change).</summary>
    internal static CommandDefinition<CounterAddParameters, CounterValue> Add { get; } = new("sample.counter.add", "Adds an amount to the counter.",
        CommandKind.Change, examples: [new CommandExample("Add one", "{\"amount\":1}")]);

    /// <summary>Throws <c>boom</c>.</summary>
    internal static CommandDefinition<NoParameters, Done> Fail { get; } = new("sample.counter.fail", "Fails on purpose.", CommandKind.Change);

    /// <summary>Waits on the slow gate on its counter target.</summary>
    internal static CommandDefinition<SlowParameters, Done> Slow { get; } = new("test.counter.slow", "Waits until the test releases it.",
        CommandKind.Change, targetKind: "counter");

    /// <summary>The probe of the check order.</summary>
    internal static CommandDefinition<ProbeParameters, Done> Probe { get; } = new("test.order.probe", "Probes the order of the checks.",
        CommandKind.Change, targetKind: "counter", deniedOrigins: CommandOrigins.Rest, deniedHint: "the application window");

    /// <summary>A destructive command without dry run (refused at start).</summary>
    internal static CommandDefinition<NoParameters, Done> Purge { get; } = new("test.items.purge", "Removes every item.", CommandKind.Destructive);

    /// <summary>A destructive command with dry run.</summary>
    internal static CommandDefinition<NoParameters, Done> Clean { get; } = new("test.items.clean", "Removes old items.", CommandKind.Destructive,
        supportsDryRun: true);

    /// <summary>A read of the counter.</summary>
    internal static CommandDefinition<NoParameters, CounterValue> Read { get; } = new("sample.counter.read", "Reads the counter.", CommandKind.Read);

    /// <summary>A command that needs the running application.</summary>
    internal static CommandDefinition<NoParameters, Done> Attach { get; } = new("test.app.attach", "Needs the running application.", CommandKind.Change,
        needsRunningApplication: true);

    /// <summary>A command that returns no answer.</summary>
    internal static CommandDefinition<NoParameters, Done> Silent { get; } = new("test.app.silent", "Returns the default answer.", CommandKind.Change);

    /// <summary>A command with a secret parameter.</summary>
    internal static CommandDefinition<LoginParameters, Done> Login { get; } = new("test.app.login", "Logs in.", CommandKind.Change,
        reachableBeforeAcceptance: true);

    /// <summary>A plugin command that throws.</summary>
    internal static CommandDefinition<NoParameters, Done> PluginFail { get; } = new("test.plugin.fail", "Throws.", CommandKind.Change);

    /// <summary>A plugin command whose validator throws.</summary>
    internal static CommandDefinition<NoParameters, Done> PluginInvalid { get; } = new("test.plugin.invalid", "Its validator throws.", CommandKind.Change,
        validate: static _ => throw new InvalidOperationException("validator boom"));

    /// <summary>A plugin command that never returns.</summary>
    internal static CommandDefinition<NoParameters, Done> PluginNever { get; } = new("test.plugin.never", "Never returns.", CommandKind.Change);

    /// <summary>A plugin command that blocks its thread.</summary>
    internal static CommandDefinition<NoParameters, Done> PluginBlock { get; } = new("test.plugin.block", "Blocks its thread.", CommandKind.Change);

    /// <summary>A plugin command that answers.</summary>
    internal static CommandDefinition<NoParameters, Done> PluginOk { get; } = new("test.plugin.ok", "Answers ok.", CommandKind.Change);

    /// <summary>A plugin read that never returns.</summary>
    internal static CommandDefinition<NoParameters, Done> PluginRead { get; } = new("test.plugin.read", "A read that never returns.", CommandKind.Read);

    #endregion

    #region State

    /// <summary>Guards <see cref="_Order"/>.</summary>
    private readonly Lock _Lock = new();

    /// <summary>Starts and ends of the slow command.</summary>
    private readonly List<string> _Order = [];

    /// <summary>The counter.</summary>
    private long _Counter;

    /// <summary>The gate of each step of the slow command; created on first use.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, TaskCompletionSource> _Gates = new();

    /// <summary>Releases the slow command of one step.</summary>
    /// <param name="step">The step.</param>
    internal void ReleaseSlow(int step) => _GateOf(step).TrySetResult();

    /// <summary>The gate of one step.</summary>
    /// <param name="step">The step.</param>
    /// <returns>The gate.</returns>
    private TaskCompletionSource _GateOf(int step) =>
        _Gates.GetOrAdd(step, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

    /// <summary>Set when a slow command started.</summary>
    internal SemaphoreSlim SlowStarted { get; } = new(0);

    /// <summary>Released when a never-answering plugin handler started, so a test can act while it holds its
    /// queue.</summary>
    internal SemaphoreSlim NeverStarted { get; } = new(0);

    /// <summary>The gate a blocking plugin handler waits on; the test releases it at its end.</summary>
    internal ManualResetEventSlim BlockGate { get; } = new(false);

    /// <summary>The token the last plugin handler received.</summary>
    internal CancellationToken LastPluginToken { get; private set; }

    /// <summary>The scope the last plugin handler saw.</summary>
    internal string? LastPluginScope { get; private set; }

    /// <summary>The counter now.</summary>
    internal long Counter => Interlocked.Read(ref _Counter);

    /// <summary>Plugin handlers that ran to the point of running.</summary>
    internal int PluginRuns => Volatile.Read(ref _PluginRuns);

    /// <summary>Plugin handlers that ran.</summary>
    private int _PluginRuns;

    /// <summary>The starts and ends of the slow command, in order.</summary>
    internal string[] Order
    {
        get
        {
            lock (_Lock)
            {
                return [.. _Order];
            }
        }
    }

    #endregion

    #region Registration

    /// <summary>Registers the base fixture commands and the target kind <c>counter</c>.</summary>
    /// <param name="registry">The registry.</param>
    internal void RegisterBase(CommandRegistry registry)
    {
        registry.AddTargetKind("counter", LocalText.Fixed("Counter"), "Test Owner");
        registry.Add(Add, (parameters, _) => ValueTask.FromResult(CommandResult.Ok<CounterValue>(new(Interlocked.Add(
            ref _Counter, parameters.Amount)))),
            "Test Owner");
        registry.Add(Fail, static (_, _) => throw new InvalidOperationException("boom"), "Test Owner");
        registry.Add(Slow, _SlowAsync, "Test Owner");
        registry.Add(Probe, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())), "Test Owner");
        registry.Add(Clean, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())), "Test Owner");
        registry.Add(Read, (_, _) => ValueTask.FromResult(CommandResult.Ok<CounterValue>(new(Counter))), "Test Owner");
        registry.Add(Attach, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())), "Test Owner");
        registry.Add(Silent, static (_, _) => ValueTask.FromResult(default(CommandResult<Done>)), "Test Owner");
        registry.Add(Login, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())), "Test Owner");
    }

    /// <summary>Registers the plugin-owned fixture commands of <see cref="Plugin"/>.</summary>
    /// <param name="registry">The registry.</param>
    internal void RegisterPlugin(CommandRegistry registry)
    {
        registry.Add(RegisteredCommand.ForPlugin(PluginFail, static (_, _) => throw new InvalidOperationException("boom"),
            "Test Faulty", Plugin));
        registry.Add(RegisteredCommand.ForPlugin(PluginInvalid, static (_, _) => ValueTask.FromResult(CommandResult
            .Ok<Done>(new())), "Test Faulty", Plugin));
        registry.Add(RegisteredCommand.ForPlugin(PluginNever, _NeverAsync, "Test Faulty", Plugin));
        registry.Add(RegisteredCommand.ForPlugin(PluginBlock, _Block, "Test Faulty", Plugin));
        registry.Add(RegisteredCommand.ForPlugin(PluginOk, _PluginOk, "Test Faulty", Plugin));
        registry.Add(RegisteredCommand.ForPlugin(PluginRead, _NeverAsync, "Test Faulty", Plugin));
    }

    #endregion

    #region Handlers

    /// <summary>Records the start, waits on the slow gate (honoring the token), records the end.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="context">The call.</param>
    /// <returns>The answer.</returns>
    private async ValueTask<CommandResult<Done>> _SlowAsync(SlowParameters parameters, CommandContext context)
    {
        _Note(Invariant($"start {context.Target} {parameters.Step}"));
        _ = SlowStarted.Release();
        await _GateOf(parameters.Step).Task.WaitAsync(context.Cancellation);
        _Note(Invariant($"end {context.Target} {parameters.Step}"));
        return CommandResult.Ok<Done>(new());
    }

    /// <summary>Never answers; the token is recorded so a test can see it cancelled at the bound.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="context">The call.</param>
    /// <returns>A task that never completes.</returns>
    private async ValueTask<CommandResult<Done>> _NeverAsync(NoParameters parameters, CommandContext context)
    {
        _ = Interlocked.Increment(ref _PluginRuns);
        LastPluginToken = context.Cancellation;
        _ = NeverStarted.Release();
        TaskCompletionSource never = new();
        await never.Task;
        return CommandResult.Ok<Done>(new());
    }

    /// <summary>Blocks its thread on <see cref="BlockGate"/>.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="context">The call.</param>
    /// <returns>The answer after the release.</returns>
    private ValueTask<CommandResult<Done>> _Block(NoParameters parameters, CommandContext context)
    {
        _ = Interlocked.Increment(ref _PluginRuns);
        BlockGate.Wait(TimeSpan.FromMinutes(5));
        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>Answers ok and records the scope it saw.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="context">The call.</param>
    /// <returns>The answer.</returns>
    private ValueTask<CommandResult<Done>> _PluginOk(NoParameters parameters, CommandContext context)
    {
        _ = Interlocked.Increment(ref _PluginRuns);
        LastPluginScope = CommandScope.Current.Value?.Name;
        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>Adds a line to the order.</summary>
    /// <param name="line">The line.</param>
    private void _Note(string line)
    {
        lock (_Lock)
        {
            _Order.Add(line);
        }
    }

    #endregion
}
