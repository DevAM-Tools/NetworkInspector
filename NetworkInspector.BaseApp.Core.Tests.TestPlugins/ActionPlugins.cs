// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.TestPlugins;

/// <summary>Adds a command, a subject kind, and two actions that name the command it adds itself: one for the base kind
/// <c>job</c>,
/// one for its own kind <c>thing</c>.</summary>
[PluginEntry("Test.Action", "Action Plugin", "Adds actions for its own command.")]
public sealed class ActionPlugin : ITestPlugin
{
    /// <summary><c>action.run</c>: the plugin's own command its actions name.</summary>
    public static CommandDefinition<NoParameters, Done> Run { get; } = new("action.run", "Answers done.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Run, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddSubjectKind("thing", LocalText.Fixed("Thing"));
        builder.AddAction(new ActionDefinition("action.job", LocalText.Fixed("Job action"), null, LocalText.Fixed("Runs for a job"), "job", Run.Name,
            static _ => "{}"));
        builder.AddAction(new ActionDefinition("action.thing", LocalText.Fixed("Thing action"), null, LocalText.Fixed("Runs for a thing"), "thing",
            Run.Name, static _ => "{}"));
    }
}

/// <summary>Declares one subject kind twice, which fails its configure call.</summary>
[PluginEntry("Test.ActionKindTwice", "Action Kind Twice Plugin", "Declares a kind twice.")]
public sealed class ActionKindTwicePlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddSubjectKind("twice", LocalText.Fixed("Twice"));
        builder.AddSubjectKind("twice", LocalText.Fixed("Twice"));
    }
}

/// <summary>Declares a subject kind that is no kind text, which fails its configure call.</summary>
[PluginEntry("Test.ActionBadKind", "Action Bad Kind Plugin", "Declares a kind that breaks the rule.")]
public sealed class ActionBadKindPlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddSubjectKind("Bad Kind", LocalText.Fixed("Bad"));
    }
}

/// <summary>Defines one action id twice, which fails its configure call.</summary>
[PluginEntry("Test.ActionTwice", "Action Twice Plugin", "Defines an action twice.")]
public sealed class ActionTwicePlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ActionDefinition action = new("action.twice", LocalText.Fixed("Twice"), null, LocalText.Fixed("Twice"), null, AppCommands.Status.Name,
            static _ => "{}");
        builder.AddAction(action);
        builder.AddAction(action);
    }
}

/// <summary>Defines an action whose id breaks the rule, which fails its configure call.</summary>
[PluginEntry("Test.ActionBadId", "Action Bad Id Plugin", "Defines an action whose id breaks the rule.")]
public sealed class ActionBadIdPlugin : ITestPlugin
{
    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddAction(new ActionDefinition("Bad", LocalText.Fixed("Bad"), null, LocalText.Fixed("Bad"), null, AppCommands
            .Status.Name,
            static _ => "{}"));
    }
}

/// <summary>Adds a command and an action that names a command nobody adds: its commit fails and publishes
/// nothing.</summary>
[PluginEntry("Test.ActionMissingCommand", "Action Missing Command Plugin", "Names a command that does not exist.")]
public sealed class ActionMissingCommandPlugin : ITestPlugin
{
    /// <summary><c>missing.own</c>: must never be published.</summary>
    public static CommandDefinition<NoParameters, Done> Own { get; } = new("missing.own", "Never published.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Own, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddAction(new ActionDefinition("missing.action", LocalText.Fixed("Missing"), null, LocalText.Fixed("Missing"), null,
            "missing.nosuch", static _ => "{}"));
    }
}
