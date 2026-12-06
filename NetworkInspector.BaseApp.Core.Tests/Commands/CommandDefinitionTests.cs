// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The rules of a command declaration.</summary>
internal sealed class CommandDefinitionTests
{
    /// <summary>One broken declaration per row.</summary>
    /// <returns>The rows.</returns>
    public static IEnumerable<Func<Action>> Refusals()
    {
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("single", "One part.", CommandKind.Change);
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("Upper.case", "Upper case.", CommandKind.Change);
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("a..b", "Empty part.", CommandKind.Change);
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("a.b.", "Trailing dot.", CommandKind.Change);
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("a.1b", "Digit first.", CommandKind.Change);
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("a." + new string('b', 127), "Too long.",
            CommandKind.Change);
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("a.b", "", CommandKind.Change);
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("a.b", new string('d', 301),
            CommandKind.Change);
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("a.b", "Tab\there.", CommandKind.Change);
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("a.b", "Bad kind.", CommandKind.Change,
            targetKind: "Counter");
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("a.b", "No hint.", CommandKind.Change,
            deniedOrigins: CommandOrigins.Rest);
        yield return () => static () => _ = new CommandDefinition<NoParameters, Done>("a.b", "Read dry run.", CommandKind.Read,
            supportsDryRun: true);
    }

    [Test]
    [MethodDataSource(nameof(Refusals))]
    public async Task EachBrokenRuleIsRefused(Action construct)
    {
        await Assert.That(construct).Throws<ArgumentException>();
    }

    [Test]
    public async Task ValidDeclarationKeepsEveryValue()
    {
        CommandDefinition<SlowParameters, Done> definition = new("a.b2.c", "Valid.", CommandKind.Destructive, "counter", CommandOrigins
            .Rest | CommandOrigins.Mcp,
            "the window", reachableBeforeAcceptance: true, needsRunningApplication: true, supportsDryRun: true, examples: [new("One",
                "{}")]);

        await Assert.That(definition.Name).IsEqualTo("a.b2.c");
        await Assert.That(definition.TargetKind).IsEqualTo("counter");
        await Assert.That(definition.DeniedOrigins).IsEqualTo(CommandOrigins.Rest | CommandOrigins.Mcp);
        await Assert.That(definition.ReachableBeforeAcceptance).IsTrue();
        await Assert.That(definition.NeedsRunningApplication).IsTrue();
        await Assert.That(definition.SupportsDryRun).IsTrue();
        await Assert.That(definition.Examples.Count).IsEqualTo(1);
        await Assert.That(definition.ParametersType).IsEqualTo(typeof(SlowParameters));
        await Assert.That(definition.ResultType).IsEqualTo(typeof(Done));
    }

    [Test]
    public async Task ReadWithoutDryRunIsAccepted()
    {
        CommandDefinition<NoParameters, Done> read = new("a.read", "Reads.", CommandKind.Read);

        await Assert.That(read.SupportsDryRun).IsFalse();
        await Assert.That(read.Examples).IsEmpty();
    }
}
