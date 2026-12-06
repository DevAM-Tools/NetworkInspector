// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The fold rule of a tool row (which tools leave for the More menu, in which order) and the guarded state
/// checks of its
/// tools.</summary>
public sealed class ToolRowTests
{
    #region Fold order

    [Test]
    public async Task SixToolsOfPrioritiesSixToOneKeepTheTwoHighestAndFoldTheRestHighestFirst()
    {
        Tool[] tools = [_Tool("a", 6), _Tool("b", 5), _Tool("c", 4), _Tool("d", 3), _Tool("e", 2), _Tool("f", 1)];

        IReadOnlyList<Tool> folded = ToolOrder.Fold(tools, 2);

        await Assert.That(folded.Select(static tool => tool.Id)).IsEquivalentTo(["c", "d", "e", "f"], CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task PriorityWinsOverDeclarationOrderAndEqualPrioritiesKeepIt()
    {
        Tool[] tools = [_Tool("a", 1), _Tool("b", 3), _Tool("c", 1), _Tool("d", 3)];

        IReadOnlyList<Tool> folded = ToolOrder.Fold(tools, 0);

        await Assert.That(folded.Select(static tool => tool.Id)).IsEquivalentTo(["b", "d", "a", "c"], CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task OfEqualPrioritiesTheLaterDeclaredFoldsFirst()
    {
        Tool[] tools = [_Tool("a", 0), _Tool("b", 0), _Tool("c", 0)];

        IReadOnlyList<Tool> folded = ToolOrder.Fold(tools, 1);

        await Assert.That(folded.Select(static tool => tool.Id)).IsEquivalentTo(["b", "c"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(0, 0)]
    [Arguments(1, 1)]
    [Arguments(1, 5)]
    [Arguments(2, 2)]
    public async Task WhenEveryToolFitsNoneFolds(int count, int visible)
    {
        Tool[] tools = [.. Enumerable.Range(0, count).Select(static index => _Tool(Invariant($"t{index}"), index))];

        await Assert.That(ToolOrder.Fold(tools, visible)).IsEmpty();
    }

    [Test]
    public async Task OneToolWithoutRoomFolds() =>
        await Assert.That(ToolOrder.Fold([_Tool("a", 0)], 0).Select(static tool => tool.Id)).IsEquivalentTo(["a"]);

    [Test]
    public async Task FoldRefusesNoToolsAndANegativeCount()
    {
        await Assert.That(static () => ToolOrder.Fold(null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ToolOrder.Fold([], -1)).Throws<ArgumentOutOfRangeException>();
    }

    #endregion

    #region State checks

    [Test]
    public async Task EachToolShowsWithTheStateItsCheckAnswers()
    {
        RecordingSink messages = new();
        Tool plain = _Tool("plain", 0);
        Tool reset = _Tool("reset", 0, static () => new ToolState(false, "Already 0"));
        Tool follow = _Tool("follow", 0, static () => new ToolState(Pressed: true));

        IReadOnlyList<ShownTool> shown = ToolRow.Check([plain, reset, follow], new HashSet<string>(StringComparer
            .Ordinal), messages, "Owner");

        await Assert.That(shown.Select(static item => item.Tool.Id)).IsEquivalentTo(["plain", "reset", "follow"], CollectionOrdering
            .Matching);
        await Assert.That(shown[0].State).IsEqualTo(new());
        await Assert.That(shown[1].State).IsEqualTo(new ToolState(false, "Already 0"));
        await Assert.That(shown[2].State.Pressed == true).IsTrue();
        await Assert.That(messages.Entries).IsEmpty();
    }

    [Test]
    public async Task AThrowingCheckLeavesTheToolOutWithOneErrorNamingToolAndOwner()
    {
        RecordingSink messages = new();
        HashSet<string> failed = new(StringComparer.Ordinal);
        int calls = 0;
        Tool broken = _Tool("broken", 0, () =>
        {
            calls++;
            throw new InvalidOperationException("boom");
        });
        Tool[] tools = [_Tool("before", 0), broken, _Tool("after", 0)];

        IReadOnlyList<ShownTool> first = ToolRow.Check(tools, failed, messages, "Sample");
        IReadOnlyList<ShownTool> second = ToolRow.Check(tools, failed, messages, "Sample");

        await Assert.That(first.Select(static item => item.Tool.Id)).IsEquivalentTo(["before", "after"], CollectionOrdering
            .Matching);
        await Assert.That(second.Select(static item => item.Tool.Id)).IsEquivalentTo(["before", "after"], CollectionOrdering
            .Matching);
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(messages.Entries).IsEquivalentTo([(MessageType.Error, "Sample", "Tool broken of Sample failed: boom")]);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    public async Task ADisabledStateWithoutAReasonLeavesTheToolOutWithOneError(string? reason)
    {
        RecordingSink messages = new();

        IReadOnlyList<ShownTool> shown = ToolRow.Check([_Tool("mute", 0, () => new ToolState(false, reason))],
            new HashSet<string>(StringComparer.Ordinal),
            messages, "Sample");

        await Assert.That(shown).IsEmpty();
        await Assert.That(messages.Entries).IsEquivalentTo([(MessageType.Error, "Sample", "Tool mute of Sample failed: it is disabled without a reason.")]);
    }

    [Test]
    public async Task AnEmptyRowShowsNothing() =>
        await Assert.That(ToolRow.Check([], new HashSet<string>(StringComparer.Ordinal), new RecordingSink(), "Sample"))
            .IsEmpty();

    #endregion

    /// <summary>A tool with an id and a priority.</summary>
    /// <param name="id">The id.</param>
    /// <param name="priority">The priority.</param>
    /// <param name="state">The state check, or null.</param>
    /// <returns>The tool.</returns>
    private static Tool _Tool(string id, int priority, Func<ToolState>? state = null) =>
        new(id, id, Icons.Add, Invariant($"Tooltip of {id}"), static () => Task.CompletedTask, priority, state);
}
