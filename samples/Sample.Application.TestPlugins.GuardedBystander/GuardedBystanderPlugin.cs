// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins.GuardedBystander;

/// <summary>A plugin that must stay unaffected next to a faulting one: a command and a page.</summary>
[PluginEntry("test.bystander", "Guarded Bystander Plugin", "Stays unaffected next to a faulting plugin.")]
public sealed class GuardedBystanderPlugin : ISamplePlugin
{
    /// <summary><c>test.bystander.ping</c>.</summary>
    public static CommandDefinition<NoParameters, Done> Ping { get; } = new("test.bystander.ping", "Emits one Info.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        IMessageSink messages = builder.Messages;
        builder.AddCommand(Ping, (_, _) =>
        {
            messages.Emit(MessageType.Info, string.Empty, "bystander ping");
            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        });
        builder.AddPage<BystanderPage>(new PageDeclaration("bystander", LocalText.Fixed("Bystander"), "user", MenuPlace.Application, 900,
            false, null,
            "Guarded Bystander Plugin"));
    }
}
