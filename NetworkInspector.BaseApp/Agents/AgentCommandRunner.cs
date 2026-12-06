// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents;

/// <summary>Runs one command for an agent surface (REST, MCP, attached command line) through the one
/// pipeline.</summary>
/// <remarks>The only addition to the pipeline: after an accepted <c>license.accept</c> the answer waits until the
/// plugins of the
/// accepted set settled, so the agent's next call sees their commands. Thread-safe: stateless apart from the shared
/// plugin start.</remarks>
/// <param name="composition">The composition.</param>
/// <param name="pluginStartup">The plugin start.</param>
internal sealed class AgentCommandRunner(CoreComposition composition, PluginStartup pluginStartup)
{
    /// <summary>The command whose success makes the runner wait for the plugins.</summary>
    private const string _LicenseAccept = "license.accept";

    /// <summary>The composition.</summary>
    internal CoreComposition Composition => composition;

    /// <summary>Runs <paramref name="name"/> with UTF-8 JSON parameters.</summary>
    /// <param name="name">The command name.</param>
    /// <param name="utf8Parameters">The parameters.</param>
    /// <param name="origin">The origin.</param>
    /// <param name="options">The call options.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answer.</returns>
    public async ValueTask<JsonCommandAnswer> RunAsync(string name, ReadOnlyMemory<byte> utf8Parameters,
        CommandOrigin origin, CommandCallOptions options,
        CancellationToken cancellationToken)
    {
        JsonCommandAnswer answer = await composition.Commands.RunJsonAsync(name, utf8Parameters, origin, options,
            cancellationToken).ConfigureAwait(false);
        if (answer.Ok && !options.DryRun && string.Equals(name, _LicenseAccept, StringComparison.Ordinal))
        {
            await pluginStartup.WaitSettledAsync(cancellationToken).ConfigureAwait(false);
        }

        return answer;
    }
}
