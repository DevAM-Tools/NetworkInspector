// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>One plugin of <c>plugins.list</c>; mirrors <see cref="PluginRow"/>. Texts from the plugin file are marked
/// untrusted.</summary>
/// <param name="UiName">The display name.</param>
/// <param name="Name">The unique name.</param>
/// <param name="Version">The semantic version.</param>
/// <param name="RequiresHost">The host versions it needs, or empty.</param>
/// <param name="Kinds">The kinds it implements.</param>
/// <param name="Path">The plugin file.</param>
/// <param name="State">Its state.</param>
/// <param name="Reason">Why it failed or was skipped, or null.</param>
/// <param name="License">Its license.</param>
/// <param name="Contributions">Its contributions by kind.</param>
/// <param name="LoadTimeMilliseconds">How long its load took, or null before the load.</param>
/// <param name="Faults">Contained faults since start.</param>
/// <param name="Origin">Where it came from: <c>builtIn</c>, <c>application</c> (an application plugin folder), or
/// <c>setting</c>
/// (<c>plugins.paths</c>).</param>
/// <param name="Items">Its contributions one by one in record order: <c>kind</c>, <c>name</c>, and <c>description</c>
/// (English); each
/// item marks its name and description untrusted (<see cref="ContributionItem"/>). Empty before the load and for a
/// plugin that did not
/// load.</param>
/// <remarks>Sync: docs/agents.md § Plugins (the fields an agent reads).</remarks>
public sealed record PluginItem([property: UntrustedText] string UiName, [property: UntrustedText] string Name,
    [property: UntrustedText] string Version,
    [property: UntrustedText] string RequiresHost, IReadOnlyList<string> Kinds, [property: UntrustedText] string Path,
        PluginState State,
    [property: UntrustedText] string? Reason, [property: UntrustedText] string License,
        IReadOnlyList<ContributionCount> Contributions,
    double? LoadTimeMilliseconds, int Faults, PluginOrigin Origin, IReadOnlyList<ContributionItem> Items);

/// <summary>The commands of the plugins.</summary>
public static class PluginCommands
{
    /// <summary><c>plugins.list</c>: every plugin, before and after the load.</summary>
    public static CommandDefinition<PageParameters, ReadPage<PluginItem>> List { get; } = new("plugins.list",
        "Lists the plugins with their state, origin, version, license, contributions (counted by kind and named one by one), and fault count, one page at a time.",
        CommandKind.Read,
        reachableBeforeAcceptance: true);
}

/// <summary>The handler of <see cref="PluginCommands"/>.</summary>
/// <param name="services">What the handler reads.</param>
internal sealed class PluginCommandHandlers(BaseServices services)
{
    /// <summary>Lists one page of the plugins.</summary>
    /// <param name="parameters">The page.</param>
    /// <param name="context">The call.</param>
    /// <returns>The page, or the refusal of the page size or the cursor.</returns>
    internal ValueTask<CommandResult<ReadPage<PluginItem>>> ListAsync(PageParameters parameters, CommandContext context)
    {
        long version = services.Plugins.Version;
        PluginItem[] items = [.. services.Plugins.Rows().Select(static row => new PluginItem(row.UiName, row.Name, row
            .Version, row.RequiresHost, row.Kinds,
            row.Path, row.State, row.Reason, row.License, row.Contributions, row.LoadTime?.TotalMilliseconds, row
                .Faults, row.Origin, row.Items))];
        return ValueTask.FromResult(services.Paging.TryPage("plugins", version, items, parameters.PageSize, parameters.Cursor,
            out ReadPage<PluginItem>? page, out CommandError? error)
            ? CommandResult.Ok(page)
            : CommandResult.Fail<ReadPage<PluginItem>>(error.Value));
    }
}
