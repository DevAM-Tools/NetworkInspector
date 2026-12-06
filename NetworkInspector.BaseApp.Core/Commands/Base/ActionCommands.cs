// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>Parameters of <c>actions.list</c>.</summary>
/// <param name="Kind">Only the actions of this subject kind, or null for every action (those without a subject kind
/// included).</param>
/// <param name="PageSize">The most rows of this page, 1 to the ceiling of <c>agent.pageRows</c>; that ceiling when
/// omitted.</param>
/// <param name="Cursor">The cursor of the previous page of the same list and the same <paramref name="Kind"/>; the
/// first page when
/// omitted.</param>
public sealed record ActionListParameters(string? Kind = null, int? PageSize = null, string? Cursor = null);

/// <summary>One action as agents read it.</summary>
/// <param name="Id">The action id, for example <c>sample.counter.reset</c>.</param>
/// <param name="Label">The label in English.</param>
/// <param name="Tooltip">The tooltip in English.</param>
/// <param name="Command">The command the action runs; <c>catalog.describe</c> names its parameters.</param>
/// <param name="Owner">Who defined it: <c>Base</c>, the application's display name, or a plugin's UI name.</param>
/// <param name="Kind">The subject kind it applies to, or null for an action without a subject.</param>
public sealed record ActionItem(string Id, string Label, string Tooltip, string Command, string Owner, string? Kind);

/// <summary>The command of the actions: agents read which actions exist for a subject kind and run their
/// commands.</summary>
/// <remarks>Sync: NetworkInspector.BaseApp/README.md § Actions and docs/agents.md (name, parameters, fields).</remarks>
/// <seealso cref="ActionRegistry"/>
public static class ActionCommands
{
    /// <summary><c>actions.list</c>: one page of the actions, in their order (the base's and the application's, then
    /// each plugin's in
    /// load order); kind narrows to one subject kind.</summary>
    public static CommandDefinition<ActionListParameters, ReadPage<ActionItem>> List { get; } = new("actions.list",
        "Lists the actions a person can run on a thing, one page at a time: id, English label and tooltip, the command it runs, owner, and "
        + "subject kind; kind narrows to one subject kind (counter, message, job, ...).",
        CommandKind.Read, validate: static parameters => _CheckKind(parameters.Kind),
        examples: [new CommandExample("Actions of a counter", "{\"kind\":\"counter\"}")]);

    /// <summary>The refusal of a kind that is no valid kind text.</summary>
    /// <param name="kind">The kind, or null.</param>
    /// <returns><c>InvalidParameters</c> naming <c>kind</c>, or null; a valid kind nobody declared is refused by the
    /// handler.</returns>
    private static CommandError? _CheckKind(string? kind) => kind is null || ActionRegistry.KindProblem(
        kind) is not { } problem
        ? null
        : new CommandError(CommandErrorCode.InvalidParameters, problem, "kind");
}

/// <summary>The handler of <see cref="ActionCommands"/>. Thread-safe: the action registry is.</summary>
/// <param name="services">What the handler reads.</param>
internal sealed class ActionCommandHandlers(BaseServices services)
{
    /// <summary>The language of the texts agents read.</summary>
    private const string _AgentLanguage = "en";

    /// <summary>Lists one page of the actions.</summary>
    /// <param name="parameters">The kind filter, the page size, and the cursor.</param>
    /// <param name="context">The call.</param>
    /// <returns>The page; NotFound naming <c>kind</c> for a kind nobody declared; the refusal of the page size or the
    /// cursor.</returns>
    /// <remarks>The version is read before the snapshot, so a plugin that adds actions in between makes the next cursor
    /// stale (refused).
    /// The list name carries the kind filter as its per-process hash, so a cursor of another filter is refused too (the
    /// pattern of
    /// <c>instances.list</c>).</remarks>
    internal ValueTask<CommandResult<ReadPage<ActionItem>>> ListAsync(ActionListParameters parameters,
        CommandContext context)
    {
        ActionRegistry actions = services.Actions;
        long version = actions.Version;
        if (parameters.Kind is { } kind && !actions.IsDeclared(kind))
        {
            return ValueTask.FromResult(CommandResult.Fail<ReadPage<ActionItem>>(new CommandError(CommandErrorCode
                .NotFound,
                Invariant($"{ActionRegistry.KindNotDeclared(kind)} actions.list without kind lists every action."), "kind")));
        }

        IReadOnlyList<ActionEntry> entries = actions.Read(parameters.Kind);
        ActionItem[] items = new ActionItem[entries.Count];
        for (int index = 0; index < items.Length; index++)
        {
            items[index] = _Item(entries[index]);
        }

        string listName = parameters.Kind is { } filter
            ? Invariant($"actions.{StringComparer.Ordinal.GetHashCode(filter):x8}")
            : "actions";
        return ValueTask.FromResult(services.Paging.TryPage(listName, version, items, parameters.PageSize, parameters
            .Cursor,
            out ReadPage<ActionItem>? page, out CommandError? error)
            ? CommandResult.Ok(page)
            : CommandResult.Fail<ReadPage<ActionItem>>(error.Value));
    }

    /// <summary>One row of the answer, with the texts in English.</summary>
    /// <param name="entry">The action.</param>
    /// <returns>The row.</returns>
    private ActionItem _Item(ActionEntry entry)
    {
        ActionDefinition action = entry.Definition;
        return new ActionItem(action.Id, action.Label.Resolve(services.Texts, _AgentLanguage), action.Tooltip.Resolve(
            services.Texts, _AgentLanguage),
            action.CommandName, entry.Owner, action.SubjectKind);
    }
}
