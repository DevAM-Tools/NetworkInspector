// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands.Base;

/// <summary>The <c>instances.*</c> family: the list with kind names and color names, rename and color with their
/// refusals.</summary>
internal sealed class InstanceCommandTests
{
    /// <summary>Counter 1.</summary>
    private static readonly TargetInstanceId _One = new("counter", "1");

    /// <summary>Builds the base commands over the fixture kind <c>counter</c> (UI name <c>Counter</c>) with counter 1
    /// named
    /// <c>Front door</c> in color 4 and counter 2 without a face.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The pipeline.</returns>
    private static CommandPipeline _Build(CoreHarness harness)
    {
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _ = harness.Targets.TryAdd(_One, new InstanceFace("Front door", 4), out _);
        _ = harness.Targets.TryAdd(new TargetInstanceId("counter", "2"), out _);
        return pipeline;
    }

    [Test]
    public async Task ListAnswersKindNameNameColorAndColorName()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        CommandResult<ReadPage<InstanceItem>> all = await pipeline.Run(InstanceCommands.List, new());
        CommandResult<ReadPage<InstanceItem>> counters = await pipeline.Run(InstanceCommands.List,
            new InstanceListParameters("counter"));
        CommandResult<ReadPage<InstanceItem>> unknown = await pipeline.Run(InstanceCommands.List,
            new InstanceListParameters("bus"));

        await Assert.That(all.Value!.Entries).IsEquivalentTo(
            [
                new InstanceItem("counter:1", "counter", "Counter", "1", "Front door", 4, "orange"),
                new InstanceItem("counter:2", "counter", "Counter", "2", "2", null, null),
            ], CollectionOrdering.Matching);
        await Assert.That(counters.Value!.Entries.Count).IsEqualTo(2);
        await Assert.That(unknown.Value!.Entries).IsEmpty();
    }

    [Test]
    public async Task ListRefusesAKindThatIsNoKindText()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        CommandResult<ReadPage<InstanceItem>> refused = await pipeline.Run(InstanceCommands.List,
            new InstanceListParameters("Bad kind"));

        await Assert.That(refused.Error).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "The kind 'Bad kind' is not a lower-case letter followed by lower-case letters and digits.", "kind"));
    }

    [Test]
    public async Task RenameAnswersTheInstanceAfterTheChange()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        CommandResult<InstanceItem> renamed = await pipeline.Run(InstanceCommands.Rename, new InstanceRenameParameters(
            "counter:1", "Back door"));

        await Assert.That(renamed.Value).IsEqualTo(new InstanceItem("counter:1", "counter", "Counter", "1", "Back door", 4, "orange"));
    }

    [Test]
    [Arguments("counter", "Target 'counter' is not of the form kind:instance.", "target")]
    [Arguments("Counter:1", "Target 'Counter:1' is not of the form kind:instance.", "target")]
    public async Task RenameRefusesATargetThatIsNoTargetText(string target, string sentence, string parameter)
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        CommandResult<InstanceItem> refused = await pipeline.Run(InstanceCommands.Rename, new InstanceRenameParameters(
            target, "Back door"));

        await Assert.That(refused.Error).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters, sentence,
            parameter));
    }

    [Test]
    public async Task RenameRefusesTheRuleTheTakenNameAndAMissingInstance()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        CommandResult<InstanceItem> rule = await pipeline.Run(InstanceCommands.Rename, new InstanceRenameParameters("counter:1",
            "a<b"));
        CommandResult<InstanceItem> taken = await pipeline.Run(InstanceCommands.Rename, new InstanceRenameParameters("counter:2",
            "front door"));
        CommandResult<InstanceItem> missing = await pipeline.Run(InstanceCommands.Rename, new InstanceRenameParameters(
            "counter:9", "Nine"));
        CommandResult<InstanceItem> otherKind = await pipeline.Run(InstanceCommands.Rename,
            new InstanceRenameParameters("bus:1", "Bus"));

        await Assert.That(rule.Error).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "An instance name may hold letters, digits, spaces, and . _ - ( ) # only.", "name"));
        await Assert.That(taken.Error).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "An instance name must be unique within its kind; counter:1 has the name Front door.", "name"));
        await Assert.That(missing.Error).IsEqualTo(new CommandError(CommandErrorCode.NotFound, "There is no instance counter:9.", "target"));
        await Assert.That(otherKind.Error).IsEqualTo(new CommandError(CommandErrorCode.NotFound, "There is no instance bus:1.", "target"));
    }

    [Test]
    public async Task SetColorAnswersTheInstanceAndRefusesOutsideThePalette()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        CommandResult<InstanceItem> green = await pipeline.Run(InstanceCommands.SetColor, new InstanceColorParameters(
            "counter:1", 2));
        CommandResult<InstanceItem> none = await pipeline.Run(InstanceCommands.SetColor, new InstanceColorParameters("counter:1",
            null));
        CommandResult<InstanceItem> eleven = await pipeline.Run(InstanceCommands.SetColor, new InstanceColorParameters(
            "counter:1", 11));
        CommandResult<InstanceItem> missing = await pipeline.Run(InstanceCommands.SetColor, new InstanceColorParameters(
            "counter:9", 1));
        CommandResult<InstanceItem> badTarget = await pipeline.Run(InstanceCommands.SetColor,
            new InstanceColorParameters(":1", 1));

        await Assert.That(green.Value).IsEqualTo(new InstanceItem("counter:1", "counter", "Counter", "1", "Front door", 2, "green"));
        await Assert.That(none.Value).IsEqualTo(new InstanceItem("counter:1", "counter", "Counter", "1", "Front door", null, null));
        await Assert.That(eleven.Error).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "The color 11 is not in the palette; use 1 to 10, or null for none.", "color"));
        await Assert.That(missing.Error).IsEqualTo(new CommandError(CommandErrorCode.NotFound, "There is no instance counter:9.", "target"));
        await Assert.That(badTarget.Error).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "Target ':1' is not of the form kind:instance.", "target"));
    }

    [Test]
    public async Task TheNameIsMarkedUntrusted()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        JsonCommandAnswer list = await pipeline.Run("instances.list");

        await Assert.That(list.Ok).IsTrue();
        await Assert.That(list.ResultJson).Contains("\"untrusted\":[\"name\"]");
    }

    [Test]
    public async Task ListPagesWithACursorOfTheSameKindAndVersion()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        CommandResult<ReadPage<InstanceItem>> first = await pipeline.Run(InstanceCommands.List,
            new InstanceListParameters(PageSize: 1));
        string cursor = first.Value!.Cursor!; // Two instances, page size 1: a cursor follows.
        CommandResult<ReadPage<InstanceItem>> second = await pipeline.Run(InstanceCommands.List,
            new InstanceListParameters(PageSize: 1, Cursor: cursor));
        CommandResult<ReadPage<InstanceItem>> otherKind = await pipeline.Run(InstanceCommands.List,
            new InstanceListParameters("counter", PageSize: 1, Cursor: cursor));
        _ = harness.Targets.TrySetName(_One, "Back door", out _);
        CommandResult<ReadPage<InstanceItem>> stale = await pipeline.Run(InstanceCommands.List,
            new InstanceListParameters(PageSize: 1, Cursor: cursor));

        await Assert.That(first.Value.Entries.Single().Target).IsEqualTo("counter:1");
        await Assert.That(first.Value.Cut).IsEqualTo("Page ends at pageSize 1. Read on with the cursor.");
        await Assert.That(second.Value!.Entries.Single().Target).IsEqualTo("counter:2");
        await Assert.That(second.Value.Cursor).IsNull();
        await Assert.That(otherKind.Error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(otherKind.Error.Parameter).IsEqualTo("cursor");
        await Assert.That(stale.Error.Parameter).IsEqualTo("cursor");
    }

    [Test]
    public async Task ListRefusesAPageSizeBelowOne()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Build(harness);

        CommandResult<ReadPage<InstanceItem>> refused = await pipeline.Run(InstanceCommands.List,
            new InstanceListParameters(PageSize: 0));

        await Assert.That(refused.Error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(refused.Error.Parameter).IsEqualTo("pageSize");
    }
}
