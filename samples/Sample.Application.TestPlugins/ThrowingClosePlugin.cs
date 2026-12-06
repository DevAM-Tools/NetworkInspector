// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using CloseImpactLine = NetworkInspector.BaseApp.Core.Status.CloseImpactLine;

namespace Sample.Application.TestPlugins;

/// <summary>A passive test plugin with a close line whose provider throws once <c>testplugins.throwingclose.arm</c>
/// ran: the close
/// question and <c>app.exit</c> must leave the line out with one Error and keep every other line.</summary>
/// <remarks>Unarmed, the provider answers no line, so the other tests that load this assembly see nothing of it in the
/// close question.
/// Thread safety: the armed flag is written once by the command and read by the close-impact reads on pool threads; one
/// plugin
/// instance per run, so the flag is the instance's own (a volatile field).</remarks>
[PluginEntry("testplugins.throwingclose", "Throwing Close Plugin", "A close line whose provider throws after it is armed.")]
public sealed class ThrowingClosePlugin : ISamplePlugin
{
    /// <summary>Whether the close line provider throws.</summary>
    private volatile bool _Armed;

    /// <summary><c>testplugins.throwingclose.arm</c>: the close line provider throws on its next read.</summary>
    public static CommandDefinition<NoParameters, Done> Arm { get; } = new("testplugins.throwingclose.arm",
        "Arms the throwing close line: its provider throws on its next read.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCloseImpact(_Lines);
        builder.AddCommand(Arm, (_, _) =>
        {
            _Armed = true;
            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        });
    }

    /// <summary>The plugin's close lines: none until armed.</summary>
    /// <returns>An empty list.</returns>
    /// <exception cref="InvalidOperationException">Once armed, on purpose.</exception>
    private IReadOnlyList<CloseImpactLine> _Lines() => _Armed
        ? throw new InvalidOperationException("close line test failure")
        : [];
}
