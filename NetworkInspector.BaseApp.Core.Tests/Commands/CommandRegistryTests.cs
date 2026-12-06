// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The command registry: duplicates, freeze, examples, secrets, and late plugin commands.</summary>
internal sealed class CommandRegistryTests
{
    /// <summary>A handler that answers ok.</summary>
    /// <typeparam name="TParameters">The parameters type.</typeparam>
    /// <returns>The handler.</returns>
    private static CommandHandler<TParameters, Done> _Ok<TParameters>()
        where TParameters : class => static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new()));

    [Test]
    public async Task DuplicateNameNamesBothOwners()
    {
        CommandRegistry registry = new();
        registry.Add(TestCommands.Clean, _Ok<NoParameters>(), "First Owner");

        await Assert.That(() => registry.Add(TestCommands.Clean, _Ok<NoParameters>(), "Second Owner")).Throws<ArgumentException>()
            .WithMessageMatching("*test.items.clean of Second Owner is registered already by First Owner*");
        await Assert.That(() => registry.Add(TestCommands.Clean, _Ok<NoParameters>(), "")).Throws<ArgumentException>();
        await Assert.That(() => registry.AddTargetKind("Bad", LocalText.Fixed("Bad"), "Owner")).Throws<ArgumentException>();
    }

    [Test]
    public async Task AddAfterFreezeThrows()
    {
        CommandRegistry registry = new();
        _ = registry.TryFreeze(out _);

        await Assert.That(() => registry.Add(TestCommands.Clean, _Ok<NoParameters>(), "Owner"))
            .Throws<InvalidOperationException>();
        await Assert.That(() => registry.AddTargetKind("counter", LocalText.Fixed("Counter"), "Owner"))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task ExampleIsReadStrictly()
    {
        CommandRegistry registry = new();
        CommandDefinition<CounterAddParameters, CounterValue> broken = new("sample.counter.broken", "A broken example.", CommandKind.Change,
            examples: [new CommandExample("Wrong member", "{\"amout\":1}")]);
        registry.Add(broken, static (parameters, _) => ValueTask.FromResult(CommandResult.Ok<CounterValue>(new(
            parameters.Amount))), "Owner");

        bool frozen = registry.TryFreeze(out string? problem);

        await Assert.That(frozen).IsFalse();
        await Assert.That(problem).IsEqualTo("The example 'Wrong member' of sample.counter.broken: Unknown parameter 'amout'; sample.counter.broken takes: amount.");
    }

    [Test]
    public async Task TargetKindCarriesItsUiName()
    {
        CommandRegistry registry = new();
        LocalText counter = LocalText.Fixed("Counter");
        registry.AddTargetKind("counter", counter, "Owner");

        IReadOnlyDictionary<string, LocalText> names = registry.TargetKindNames;

        await Assert.That(names.Count).IsEqualTo(1);
        await Assert.That(names["counter"]).IsSameReferenceAs(counter);
        await Assert.That(() => registry.AddTargetKind("bus", null!, "Owner")).Throws<ArgumentNullException>();
        await Assert.That(() => registry.AddTargetKind("counter", counter, "Other")).Throws<ArgumentException>()
            .WithMessageMatching("*counter of Other is registered already by Owner*");
    }

    [Test]
    public async Task UnknownTargetKindRefusesFreeze()
    {
        CommandRegistry registry = new();
        registry.Add(TestCommands.Slow, _Ok<SlowParameters>(), "Owner");

        bool frozen = registry.TryFreeze(out string? problem);

        await Assert.That(frozen).IsFalse();
        await Assert.That(problem).IsEqualTo("The command test.counter.slow names the target kind counter, which no one registered.");
    }

    [Test]
    public async Task SecretOnNumberRefused()
    {
        CommandRegistry registry = new();
        CommandDefinition<SecretNumberParameters, Done> secret = new("test.secret.number", "A secret number.", CommandKind.Change);
        registry.Add(secret, _Ok<SecretNumberParameters>(), "Owner");

        bool frozen = registry.TryFreeze(out string? problem);

        await Assert.That(frozen).IsFalse();
        await Assert.That(problem).IsEqualTo("SecretNumberParameters.pin: a secret parameter must be text.");
    }

    [Test]
    public async Task ForeignDefinitionIsUnknown()
    {
        CommandRegistry registry = new();
        registry.Add(TestCommands.Clean, _Ok<NoParameters>(), "Owner");
        _ = registry.TryFreeze(out _);
        CommandDefinition<NoParameters, Done> foreign = new("test.items.clean", "Another object.", CommandKind.Destructive, supportsDryRun: true);

        await Assert.That(registry.TryGet(TestCommands.Clean, out _)).IsTrue();
        await Assert.That(registry.TryGet(foreign, out _)).IsFalse();
    }

    [Test]
    public async Task LateCommandsAreAllOrNothingAndRaiseCatalogChanged()
    {
        CommandRegistry registry = new();
        registry.Add(TestCommands.Clean, _Ok<NoParameters>(), "Owner");
        _ = registry.TryFreeze(out _);
        int changed = 0;
        registry.CatalogChanged += () => changed++;

        bool duplicate = registry.TryAddLate([RegisteredCommand.ForPlugin(TestCommands.PluginOk, _Ok<NoParameters>(),
            "Plugin", "P"),
            RegisteredCommand.ForPlugin(TestCommands.Clean, _Ok<NoParameters>(), "Plugin", "P")], out string? problem);
        bool added = registry.TryAddLate([RegisteredCommand.ForPlugin(TestCommands.PluginOk, _Ok<NoParameters>(), "Plugin",
            "P")], out _);

        await Assert.That(duplicate).IsFalse();
        await Assert.That(problem).IsEqualTo("The command test.items.clean of Plugin is registered already.");
        await Assert.That(added).IsTrue();
        await Assert.That(changed).IsEqualTo(1);
        await Assert.That(Expect.NotNull(registry.Catalog.All.Single(static descriptor => descriptor.Name == "test.plugin.ok"))
            .FromPlugin).IsTrue();
    }

    [Test]
    public async Task KindResetTargetedAtTheKindPassesFreezeAndIsListed()
    {
        CommandRegistry registry = new();
        registry.AddTargetKind("counter", LocalText.Fixed("Counter"), "Owner", resetCommand: TestCommands.Slow.Name);
        registry.AddTargetKind("bus", LocalText.Fixed("Bus"), "Owner");
        registry.Add(TestCommands.Slow, _Ok<SlowParameters>(), "Owner");

        bool frozen = registry.TryFreeze(out string? problem);
        IReadOnlyDictionary<string, string> resets = registry.TargetKindResets;

        await Assert.That(frozen).IsTrue().Because(problem ?? string.Empty);
        await Assert.That(resets.Count).IsEqualTo(1);
        await Assert.That(resets["counter"]).IsEqualTo("test.counter.slow");
    }

    [Test]
    public async Task KindResetThatDoesNotExistRefusesFreeze()
    {
        CommandRegistry registry = new();
        registry.AddTargetKind("counter", LocalText.Fixed("Counter"), "Owner", resetCommand: "test.counter.reset");
        registry.Add(TestCommands.Slow, _Ok<SlowParameters>(), "Owner");

        bool frozen = registry.TryFreeze(out string? problem);

        await Assert.That(frozen).IsFalse();
        await Assert.That(problem).IsEqualTo("The reset command test.counter.reset of the kind counter does not exist or is not targeted at counter.");
    }

    [Test]
    public async Task KindResetOfAnotherKindOrWithoutTargetRefusesFreeze()
    {
        CommandRegistry other = new();
        other.AddTargetKind("counter", LocalText.Fixed("Counter"), "Owner");
        other.AddTargetKind("bus", LocalText.Fixed("Bus"), "Owner", resetCommand: TestCommands.Slow.Name);
        other.Add(TestCommands.Slow, _Ok<SlowParameters>(), "Owner");
        CommandRegistry untargeted = new();
        untargeted.AddTargetKind("counter", LocalText.Fixed("Counter"), "Owner", resetCommand: TestCommands.Clean.Name);
        untargeted.Add(TestCommands.Clean, _Ok<NoParameters>(), "Owner");

        bool otherFrozen = other.TryFreeze(out string? otherProblem);
        bool untargetedFrozen = untargeted.TryFreeze(out string? untargetedProblem);

        await Assert.That(otherFrozen).IsFalse();
        await Assert.That(otherProblem).IsEqualTo("The reset command test.counter.slow of the kind bus does not exist or is not targeted at bus.");
        await Assert.That(untargetedFrozen).IsFalse();
        await Assert.That(untargetedProblem).IsEqualTo("The reset command test.items.clean of the kind counter does not exist or is not targeted at counter.");
    }

    [Test]
    public async Task KindResetThatIsNoCommandNameIsRefusedAtOnce()
    {
        CommandRegistry registry = new();

        await Assert.That(() => registry.AddTargetKind("counter", LocalText.Fixed("Counter"), "Owner", resetCommand: "reset"))
            .Throws<ArgumentException>()
            .WithMessageMatching("The reset command 'reset' of the kind counter is not a command name.*");
        await Assert.That(() => registry.AddTargetKind("counter", LocalText.Fixed("Counter"), "Owner", resetCommand: string.Empty))
            .Throws<ArgumentException>();
        await Assert.That(registry.TargetKindResets.Count).IsEqualTo(0);
        await Assert.That(registry.TargetKindNames.Count).IsEqualTo(0).Because("a refused declaration adds no kind");
    }

    /// <summary>Parameters with a secret number.</summary>
    /// <param name="Pin">The number.</param>
    public sealed record SecretNumberParameters([property: CommandSecret] int Pin);
}
