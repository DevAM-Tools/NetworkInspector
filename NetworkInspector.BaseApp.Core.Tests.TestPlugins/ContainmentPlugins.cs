// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.TestPlugins;

/// <summary>Commands that throw: a handler, a validator, and one that answers ok.</summary>
[PluginEntry("Test.ThrowingCommand", "Throwing Command Plugin", "Commands that throw.")]
public sealed class ThrowingCommandPlugin : ITestPlugin
{
    /// <summary><c>throwing.fail</c>: the handler throws.</summary>
    public static CommandDefinition<NoParameters, Done> Fail { get; } = new("throwing.fail", "Throws.", CommandKind.Change);

    /// <summary><c>throwing.invalid</c>: the validator throws.</summary>
    public static CommandDefinition<NoParameters, Done> Invalid { get; } = new("throwing.invalid", "Its validator throws.", CommandKind.Change,
        validate: static _ => throw new InvalidOperationException("bad parameters"));

    /// <summary><c>throwing.ok</c>: answers ok.</summary>
    public static CommandDefinition<NoParameters, Done> Ok { get; } = new("throwing.ok", "Answers ok.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Fail, static (_, _) => throw new InvalidOperationException("boom"));
        builder.AddCommand(Invalid, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddCommand(Ok, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddStatusField<int>("throwing.status", static () => throw new InvalidOperationException("status boom"));
    }
}

/// <summary>Commands that hang: one never returns, one blocks its thread, one honors the token, one answers
/// ok.</summary>
[PluginEntry("Test.HangingCommand", "Hanging Command Plugin", "Commands that hang.")]
public sealed class HangingCommandPlugin : ITestPlugin
{
    /// <summary><c>hanging.never</c>: awaits a task that never completes and ignores the token.</summary>
    public static CommandDefinition<NoParameters, Done> Never { get; } = new("hanging.never", "Never returns.", CommandKind.Change);

    /// <summary><c>hanging.block</c>: blocks its thread on <see cref="HangingGate"/>.</summary>
    public static CommandDefinition<NoParameters, Done> Block { get; } = new("hanging.block", "Blocks its thread.", CommandKind.Change);

    /// <summary><c>hanging.watch</c>: ends when its token is cancelled.</summary>
    public static CommandDefinition<NoParameters, Done> Watch { get; } = new("hanging.watch", "Ends when cancelled.", CommandKind.Change);

    /// <summary><c>hanging.ok</c>: answers ok.</summary>
    public static CommandDefinition<NoParameters, Done> Ok { get; } = new("hanging.ok", "Answers ok.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Never, static async (_, _) =>
        {
            await new TaskCompletionSource().Task.ConfigureAwait(false);
            return CommandResult.Ok<Done>(new());
        });
        builder.AddCommand(Block, static (_, _) =>
        {
            _ = HangingGate.Wait();
            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        });
        builder.AddCommand(Watch, static async (_, context) =>
        {
            await Task.Delay(Timeout.Infinite, context.Cancellation).ConfigureAwait(false);
            return CommandResult.Ok<Done>(new());
        });
        builder.AddCommand(Ok, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
    }
}

/// <summary>A status field that blocks on <see cref="HangingGate"/> and one that answers 7.</summary>
[PluginEntry("Test.HangingStatus", "Hanging Status Plugin", "A status field that hangs.")]
public sealed class HangingStatusPlugin : ITestPlugin
{
    /// <summary>How often the hanging reader started.</summary>
    private static int _ReaderStarts;

    /// <summary>How often the hanging reader started.</summary>
    public static int ReaderStarts => Volatile.Read(ref _ReaderStarts);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddStatusField("hangingstatus.value", static () =>
        {
            _ = Interlocked.Increment(ref _ReaderStarts);
            _ = HangingGate.Wait();
            return 1;
        });
        builder.AddStatusField("hangingstatus.ok", static () => 7);
    }
}

/// <summary>A plugin that needs host 2.0.0, so a host of version 1.0.0 skips it.</summary>
[PluginEntry("Test.NeedsNewerHost", "Needs Newer Host Plugin", "Needs a newer host.")]
[PluginRequiresHost("2.0.0")]
public sealed class NeedsNewerHostPlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);
}

/// <summary>A plugin found by the path scan.</summary>
[PluginEntry("Test.Paths", "Paths plugin", "Found by the path scan.")]
public sealed class PathsPlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);
}

/// <summary>A plugin whose start fails; it registers <c>startfails.ping</c> in its configure call (the start follows
/// later).</summary>
[PluginEntry("Test.StartFails", "Start Fails Plugin", "Its start fails.")]
public sealed class StartFailsPlugin : ITestPlugin
{
    /// <summary><c>startfails.ping</c>.</summary>
    public static CommandDefinition<NoParameters, Done> Ping { get; } = new("startfails.ping", "Answers ok.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Ping, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
    }

    /// <inheritdoc/>
    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("the start fails on purpose");
}

/// <summary>A plugin whose start waits until the test releases <see cref="Gate"/>.</summary>
[PluginEntry("Test.StartGated", "Start Gated Plugin", "Its start waits for the test.")]
public sealed class StartGatedPlugin : ITestPlugin
{
    /// <summary>The gate the start waits on; a test replaces it before the start.</summary>
    public static TaskCompletionSource Gate { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);

    /// <inheritdoc/>
    public async ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken) =>
        await Gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
}
