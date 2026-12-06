// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands.Base;

/// <summary><c>actions.list</c>: the rows with English texts, the kind filter and its refusals, and the cursor that
/// belongs to one
/// filter and one version of the list.</summary>
internal sealed class ActionCommandTests
{
    /// <summary>Builds the base commands over the fixture kind <c>counter</c> with two counter actions and one without
    /// a kind.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The pipeline.</returns>
    private static CommandPipeline _Build(CoreHarness harness)
    {
        harness.Actions.AddAction(new ActionDefinition("test.reset", LocalText.Fixed("Reset"), "refresh-cw", LocalText.Fixed("Resets it"), "counter",
            AppCommands.Status.Name, static _ => "{}"));
        harness.Actions.Add(new ActionDefinition("test.greet", LocalText.Fixed("Greet"), null, LocalText.Fixed("Greets it"), "counter",
            AppCommands.Status.Name, static _ => "{}"), "Base", null);
        harness.Actions.AddAction(new ActionDefinition("test.status", LocalText.Fixed("Status"), null, LocalText.Fixed("Reads the status"), null,
            AppCommands.Status.Name, static _ => "{}"));
        return harness.BuildWithBase(new());
    }

    [Test]
    public async Task ListAnswersEveryActionOrOneKindWithTextsCommandOwnerAndKind()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        CommandResult<ReadPage<ActionItem>> all = await pipeline.Run(ActionCommands.List, new());
        CommandResult<ReadPage<ActionItem>> counters = await pipeline.Run(ActionCommands.List, new ActionListParameters(
            "counter"));
        CommandResult<ReadPage<ActionItem>> jobs = await pipeline.Run(ActionCommands.List, new ActionListParameters(
            "job"));

        await Assert.That(all.Value!.Entries).IsEquivalentTo(
            [
                new ActionItem("test.reset", "Reset", "Resets it", "app.status", "Harness App", "counter"),
                new ActionItem("test.greet", "Greet", "Greets it", "app.status", "Base", "counter"),
                new ActionItem("test.status", "Status", "Reads the status", "app.status", "Harness App", null),
            ], CollectionOrdering.Matching);
        await Assert.That(counters.Value!.Entries.Select(static item => item.Id)).IsEquivalentTo(["test.reset", "test.greet"],
            CollectionOrdering.Matching);
        await Assert.That(jobs.Value!.Entries).IsEmpty();
    }

    [Test]
    public async Task ListRefusesAnUndeclaredKindAsNotFoundAndAKindThatIsNoKindText()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        CommandResult<ReadPage<ActionItem>> unknown = await pipeline.Run(ActionCommands.List, new ActionListParameters(
            "nosuch"));
        CommandResult<ReadPage<ActionItem>> broken = await pipeline.Run(ActionCommands.List, new ActionListParameters(
            "Bad kind"));

        await Assert.That(unknown.Error).IsEqualTo(new CommandError(CommandErrorCode.NotFound,
            "Subject kind nosuch is not declared. actions.list without kind lists every action.", "kind"));
        await Assert.That(broken.Error).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "The subject kind 'Bad kind' is not a lower-case letter followed by lower-case letters and digits, at most 64 characters.", "kind"));
    }

    [Test]
    public async Task ListPagesWithACursorOfTheSameKindAndVersion()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        CommandResult<ReadPage<ActionItem>> first = await pipeline.Run(ActionCommands.List, new ActionListParameters(
            PageSize: 1));
        string cursor = first.Value!.Cursor!; // Three actions, page size 1: a cursor follows.
        CommandResult<ReadPage<ActionItem>> second = await pipeline.Run(ActionCommands.List, new ActionListParameters(
            PageSize: 1, Cursor: cursor));
        CommandResult<ReadPage<ActionItem>> otherKind = await pipeline.Run(ActionCommands.List,
            new ActionListParameters("counter", PageSize: 1, Cursor: cursor));
        _ = harness.Actions.TryAddLate([], [new ActionEntry(new ActionDefinition("test.late", LocalText.Fixed("Late"), null,
            LocalText.Fixed("Late"),
            "counter", AppCommands.Status.Name, static _ => "{}"), "Plugin", "Test.Plugin")], static _ => true, out _);
        CommandResult<ReadPage<ActionItem>> stale = await pipeline.Run(ActionCommands.List, new ActionListParameters(
            PageSize: 1, Cursor: cursor));

        await Assert.That(first.Value.Entries.Single().Id).IsEqualTo("test.reset");
        await Assert.That(second.Value!.Entries.Single().Id).IsEqualTo("test.greet");
        await Assert.That(otherKind.Error.Parameter).IsEqualTo("cursor");
        await Assert.That(stale.Error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(stale.Error.Parameter).IsEqualTo("cursor");
    }
}
