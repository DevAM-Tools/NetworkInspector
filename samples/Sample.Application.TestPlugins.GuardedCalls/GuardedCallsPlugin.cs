// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins.GuardedCalls;

/// <summary>A plugin whose calls fault: a command that throws, one that hangs, and a status reader that never
/// returns.</summary>
[PluginEntry("test.guarded", "Guarded Calls Plugin", "Calls that throw and hang.")]
public sealed class GuardedCallsPlugin : ISamplePlugin
{
    /// <summary><c>test.guarded.throw</c>.</summary>
    public static CommandDefinition<NoParameters, Done> Throw { get; } = new("test.guarded.throw", "Throws.", CommandKind.Change);

    /// <summary><c>test.guarded.hang</c>.</summary>
    public static CommandDefinition<NoParameters, Done> Hang { get; } = new("test.guarded.hang", "Never returns.", CommandKind.Change);

    /// <summary>The gate the status reader waits on; nothing sets it.</summary>
    private static readonly ManualResetEventSlim _Never = new(false);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Throw, static (_, _) => throw new InvalidOperationException("guarded throw"));
        builder.AddCommand(Hang, static async (_, _) =>
        {
            await new TaskCompletionSource().Task.ConfigureAwait(false);
            return CommandResult.Ok<Done>(new());
        });
        builder.AddStatusField<int>("guardedStatus", static () =>
        {
            _Never.Wait();
            return 0;
        });
    }
}
