// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.TestPlugins;

/// <summary>Calls <see cref="BasePluginBuilder.Commit"/> inside its own configure call, which the builder
/// refuses.</summary>
[PluginEntry("Test.CommitInConfigure", "Commit In Configure Plugin", "Commits early.")]
public sealed class CommitInConfigurePlugin : ITestPlugin
{
    /// <summary><c>early.command</c>: must never be published.</summary>
    public static CommandDefinition<NoParameters, Done> Early { get; } = new("early.command", "Never published.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Early, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.Commit();
    }
}

/// <summary>Adds one command name twice, which fails its configure call.</summary>
[PluginEntry("Test.DuplicateCommand", "Duplicate Command Plugin", "Adds a name twice.")]
public sealed class DuplicateCommandPlugin : ITestPlugin
{
    /// <summary><c>duplicate.command</c>.</summary>
    public static CommandDefinition<NoParameters, Done> Twice { get; } = new("duplicate.command", "Added twice.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Twice, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddCommand(Twice, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
    }
}

/// <summary>First of two plugins with the same display name.</summary>
[PluginEntry("Test.SameA", "Same Name", "Shares its display name.")]
public sealed class SameUiNameAPlugin : ITestPlugin
{
    /// <summary><c>same.a</c>.</summary>
    public static CommandDefinition<NoParameters, Done> Command { get; } = new("same.a", "Answers ok.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Command, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
    }
}

/// <summary>Second of two plugins with the same display name.</summary>
[PluginEntry("Test.SameB", "Same Name", "Shares its display name.")]
public sealed class SameUiNameBPlugin : ITestPlugin
{
    /// <summary><c>same.b</c>.</summary>
    public static CommandDefinition<NoParameters, Done> Command { get; } = new("same.b", "Answers ok.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Command, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
    }
}

/// <summary>Runs a command of the application through its builder's runner, which forces origin Plugin.</summary>
[PluginEntry("Test.OriginProbe", "Origin Probe Plugin", "Runs a command of the application.")]
public sealed class OriginProbePlugin : ITestPlugin
{
    /// <summary><c>probe.run</c>: runs <c>sample.origin</c> through the builder's runner.</summary>
    public static CommandDefinition<NoParameters, Done> Run { get; } = new("probe.run", "Runs sample.origin.", CommandKind.Read);

    /// <summary>The application command the probe runs; the test registers it and records the origin.</summary>
    public static CommandDefinition<NoParameters, Done> Target { get; } = new("sample.origin", "Records its origin.", CommandKind.Read);

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ICommandRunner runner = builder.Commands;
        CommandCallOptions options = new();
        ProbeTexts texts = new();
        builder.AddCommand(Run, async (parameters, _) =>
            await runner.RunAsync(Target, parameters, CommandOrigin.Ui, options, CancellationToken.None).ConfigureAwait(
                false));
        builder.AddTexts(texts);
    }
}

/// <summary>The texts of <see cref="OriginProbePlugin"/>.</summary>
public class ProbeTexts : NetworkInspector.BaseApp.Core.Texts.TextSet
{
    /// <summary>A title.</summary>
    public virtual string Title => "Probe";
}
