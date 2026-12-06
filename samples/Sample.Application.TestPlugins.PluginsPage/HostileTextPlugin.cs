// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins.PluginsPage;

/// <summary>A test plugin whose action carries a hostile description: markup followed by 5,000 characters. The Plugins
/// page must show
/// it as characters on one line with a bounded tooltip.</summary>
/// <remarks>
/// The action names no subject kind, so no context menu of a subject lists it. Its command is the one it runs. Sync:
/// PluginsPageTests (the UI name and <see cref="Description"/>).</remarks>
[PluginEntry("testplugins.pluginspage.hostile", "Hostile Text Plugin", "An action whose description is markup followed by 5,000 characters.")]
public sealed class HostileTextPlugin : ISamplePlugin
{
    /// <summary>The description of the action: <c>&lt;script&gt;alert(1)&lt;/script&gt;</c> followed by 5,000
    /// letters.</summary>
    public static string Description { get; } = "<script>alert(1)</script>" + new string('x', 5_000);

    /// <summary><c>pluginspage.hostile.run</c>: answers done; the action runs it.</summary>
    public static CommandDefinition<NoParameters, Done> Run { get; } = new("pluginspage.hostile.run",
        "Answers done; the action of the Hostile Text Plugin runs it.", CommandKind.Read);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Run, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddAction(new ActionDefinition("pluginspage.hostile.act", LocalText.Fixed("Hostile action"), null, LocalText.Fixed(Description),
            null, Run.Name, static _ => "{}"));
    }
}
