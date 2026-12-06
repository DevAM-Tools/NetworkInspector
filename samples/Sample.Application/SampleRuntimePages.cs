// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application;

/// <summary>The sample's run-time pages: <c>sample.page.add</c> and <c>sample.page.remove</c> add and remove pages
/// whose views the
/// sample registered at build (<c>counter-2</c>, <c>long-title</c>), so a person can watch the menu follow a page list
/// that changes.</summary>
/// <param name="pages">The page registry of the run.</param>
/// <remarks>Thread-safe: the registry is.</remarks>
internal sealed class SampleRuntimePages(PageRegistry pages)
{
    /// <summary>The ids that have a view.</summary>
    internal static IReadOnlyList<string> Ids { get; } = ["counter-2", "long-title"];

    /// <summary>The longest title.</summary>
    private const int _MaxTitle = 200;

    /// <summary>The icon of a page added without one: the Lucide <c>file-plus</c>. Sync: SampleIconsTests.</summary>
    internal const string DefaultIcon = "file-plus";

    /// <summary>Adds a page: application group, order 200, owner the sample.</summary>
    /// <param name="parameters">Id, title, optional icon (<see cref="DefaultIcon"/> when null).</param>
    /// <param name="context">The call.</param>
    /// <returns>Done, or InvalidParameters naming the parameter.</returns>
    internal ValueTask<CommandResult<Done>> AddAsync(SamplePageAddParameters parameters, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (!Ids.Contains(parameters.Id, StringComparer.Ordinal))
        {
            return _Refuse(Invariant($"id must be one of {string.Join(", ", Ids)}."), "id");
        }

        if (parameters.Title.Length is < 1 or > _MaxTitle)
        {
            return _Refuse(Invariant($"title must have 1 to {_MaxTitle} characters."), "title");
        }

        // Without an icon the page takes file-plus, an icon no base page and no other sample page uses, so it stands
        // apart in the rail.
        PageDeclaration page = new(parameters.Id, LocalText.Fixed(parameters.Title), parameters.Icon ?? DefaultIcon,
            MenuPlace.Application, 200,
            ReachableBeforeAcceptance: false, ParametersType: null, SampleOwner.Name);
        return pages.TryAdd(page, out string? problem)
            ? ValueTask.FromResult(CommandResult.Ok<Done>(new()))
            : _Refuse(problem, "id");
    }

    /// <summary>Removes a page the sample added.</summary>
    /// <param name="parameters">The id.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done, or InvalidParameters.</returns>
    internal ValueTask<CommandResult<Done>> RemoveAsync(SamplePageRemoveParameters parameters, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return pages.TryRemove(parameters.Id, SampleOwner.Name, out string? problem)
            ? ValueTask.FromResult(CommandResult.Ok<Done>(new()))
            : _Refuse(problem, "id");
    }

    /// <summary>A refusal with InvalidParameters.</summary>
    /// <param name="message">The sentence.</param>
    /// <param name="parameter">The parameter.</param>
    /// <returns>The refusal.</returns>
    private static ValueTask<CommandResult<Done>> _Refuse(string message, string parameter) =>
        ValueTask.FromResult(CommandResult.Fail<Done>(new CommandError(CommandErrorCode.InvalidParameters, message,
            parameter)));
}
