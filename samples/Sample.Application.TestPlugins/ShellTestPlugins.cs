// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins;

/// <summary>A passive test plugin with a status item whose value function throws once <c>testplugins.throwing.arm</c>
/// ran: the
/// shell must leave the item out with one Error and keep the other items.</summary>
/// <remarks>Thread safety: the armed flag is written once by the command and read by the windows' reads; one plugin
/// instance per
/// run, so the flag is the instance's own (a volatile field).</remarks>
[PluginEntry("testplugins.throwingstatus", "Throwing Status Plugin", "A status item whose value function throws after it is armed.")]
public sealed class ThrowingStatusPlugin : ISamplePlugin
{
    /// <summary>Whether the item's value function throws.</summary>
    private volatile bool _Armed;

    /// <summary><c>testplugins.throwing.arm</c>: the status item's value function throws on its next read.</summary>
    public static CommandDefinition<NoParameters, Done> Arm { get; } = new("testplugins.throwing.arm",
        "Arms the throwing status item: its value function throws on its next read.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        StatusItem item = builder.AddStatusItem("testplugins.throwing", 50, _Read);
        builder.AddCommand(Arm, (_, _) =>
        {
            _Armed = true;
            item.Refresh();
            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        });
    }

    /// <summary>The item's value: <c>Armed: no</c> until armed.</summary>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidOperationException">Once armed, on purpose.</exception>
    private StatusValue _Read() => _Armed
        ? throw new InvalidOperationException("status item test failure")
        : new StatusValue("Armed: no");
}

/// <summary>A passive test plugin with a page that throws on its first interactive render only: the fault card and Try
/// again.</summary>
[PluginEntry("testplugins.faultonce", "Fault Once Plugin", "A page that throws on its first render only.")]
public sealed class FaultOncePlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddPage<FaultOncePage>(new PageDeclaration("fault-once", LocalText.Fixed("Fault once"), Icons.Warning, MenuPlace
            .Application, 400,
            ReachableBeforeAcceptance: false, ParametersType: null, builder.Plugin.Name));
    }
}

/// <summary>The page that throws on its first interactive render (one per plugin instance, so one per run).</summary>
public partial class FaultOncePage
{
    /// <summary>1 after the first interactive render threw.</summary>
    private static int _Thrown;

    /// <summary>Throws on the first interactive render.</summary>
    /// <exception cref="InvalidOperationException">The first time.</exception>
    protected override void OnParametersSet()
    {
        if (RendererInfo.IsInteractive && Interlocked.Exchange(ref _Thrown, 1) == 0)
        {
            throw new InvalidOperationException("fault once test failure");
        }
    }
}
