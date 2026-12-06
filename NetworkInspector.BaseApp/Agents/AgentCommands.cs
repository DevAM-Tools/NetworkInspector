// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents;

/// <summary>The base command of the connected agent clients: <c>agents.list</c>. Stateless; thread-safe.</summary>
/// <remarks>A base command, so the UI, REST, MCP, and the command line read the same list. Related:
/// <see cref="AgentClients"/>.</remarks>
internal static class AgentCommands
{
    /// <summary><c>agents.list</c>: one page of the connected agent clients, oldest connection first.</summary>
    internal static CommandDefinition<PageParameters, ReadPage<AgentClientItem>> List { get; } = new("agents.list",
        "Lists the connected agent clients, oldest connection first: surface, stated name, connected since, last request, requests.",
        CommandKind.Read, examples: [new CommandExample("First page", "{}")]);

    /// <summary>Registers the command.</summary>
    /// <param name="commands">The registry.</param>
    /// <param name="web">The web registrations the handler reads.</param>
    public static void Register(CommandRegistry commands, WebRegistrations web)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(web);
        commands.Add(List, (parameters, _) => ValueTask.FromResult(_List(web, parameters)), WebMessages.Owner);
    }

    /// <summary>One page of the list; an empty page before the session started.</summary>
    /// <param name="web">The registrations.</param>
    /// <param name="parameters">The page.</param>
    /// <returns>The page, or the refusal of the page size or the cursor.</returns>
    private static CommandResult<ReadPage<AgentClientItem>> _List(WebRegistrations web, PageParameters parameters)
    {
        if (web.Agents is not { } agents || web.Composition is not { } composition)
        {
            return CommandResult.Ok(new ReadPage<AgentClientItem>([], null, null));
        }

        // The version is read before the snapshot, so a change in between makes the next cursor stale, never wrong.
        long version = agents.Clients.Version;
        return composition.Paging.TryPage("agents", version, agents.Clients.Read(), parameters.PageSize, parameters.Cursor,
            out ReadPage<AgentClientItem>? page, out CommandError? error)
            ? CommandResult.Ok(page)
            : CommandResult.Fail<ReadPage<AgentClientItem>>(error.Value);
    }
}
