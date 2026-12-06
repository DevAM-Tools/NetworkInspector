// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>The answer of <c>app.status</c>.</summary>
/// <param name="Name">The technical name of the application.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Version">The semantic version.</param>
/// <param name="Mode">How it runs.</param>
/// <param name="Messages">The message counts, including the entries the ring removed.</param>
/// <param name="JobsRunning">Jobs that are running now.</param>
/// <param name="Fields">The status fields of the base, the application, and plugins.</param>
public sealed record AppStatus(string Name, string DisplayName, string Version, StartMode Mode, MessageCounts Messages,
    int JobsRunning,
    IReadOnlyList<StatusField> Fields);

/// <summary>The commands of the application itself.</summary>
public static class AppCommands
{
    /// <summary><c>app.status</c>: who the application is and how it is doing.</summary>
    public static CommandDefinition<NoParameters, AppStatus> Status { get; } = new("app.status",
        "Reads the application's name, version, mode, message counts, running jobs, and status fields.", CommandKind.Read,
        reachableBeforeAcceptance: true);
}

/// <summary>The handler of <see cref="AppCommands"/>.</summary>
/// <param name="services">What the handler reads.</param>
internal sealed class AppCommandHandlers(BaseServices services)
{
    /// <summary>Reads the status; waits at most one <c>plugins.callTimeout</c> for plugin fields.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The status.</returns>
    internal async ValueTask<CommandResult<AppStatus>> StatusAsync(NoParameters parameters, CommandContext context)
    {
        IReadOnlyList<StatusField> fields = await services.Status.ReadAsync(services.Containment).ConfigureAwait(false);
        int running = 0;
        foreach (JobSnapshot job in services.Jobs.Read())
        {
            running += job.State == JobState.Running ? 1 : 0;
        }

        ApplicationIdentity identity = services.Identity;
        return CommandResult.Ok(new AppStatus(identity.Name, identity.DisplayName, identity.Version, services.Mode,
            services.Messages.Counts,
            running, fields));
    }
}
