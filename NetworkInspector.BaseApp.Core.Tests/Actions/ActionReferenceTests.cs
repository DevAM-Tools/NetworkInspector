// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Actions;

/// <summary>One action read for a menu entry or a tool (<see cref="ActionRegistry.ForAction"/>), the sentence of a
/// reference that does
/// not hold, the subject as the call's target, the guard of a throwing application function, and the invariant of a
/// state.</summary>
internal sealed class ActionReferenceTests
{
    #region Helpers

    /// <summary><c>test.run</c>: no target kind.</summary>
    private static readonly CommandDefinition<NoParameters, Done> _Run = new("test.run", "Runs.", CommandKind.Change);

    /// <summary><c>test.counter</c>: runs on a counter.</summary>
    private static readonly CommandDefinition<NoParameters, Done> _OnCounter = new("test.counter", "Runs on a counter.", CommandKind.Change,
        targetKind: "counter");

    /// <summary>Counter 1.</summary>
    private static readonly Subject _One = new("counter", "1");

    /// <summary>A registry frozen with the given actions over the commands <c>test.run</c> and <c>test.counter</c>,
    /// attached to the
    /// harness.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="actions">The actions.</param>
    /// <returns>The registry.</returns>
    private static ActionRegistry _Frozen(CoreHarness harness, params ActionDefinition[] actions)
    {
        CommandRegistry commands = new();
        commands.AddTargetKind("counter", LocalText.Fixed("Counter"), "Targets");
        commands.Add(_Run, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())), "App");
        commands.Add(_OnCounter, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())), "App");
        _ = commands.TryFreeze(out _);
        ActionRegistry registry = new("App");
        foreach (ActionDefinition action in actions)
        {
            registry.AddAction(action);
        }

        _ = registry.TryFreeze(commands, out _);
        registry.Attach(harness.Containment, harness.Messages);
        return registry;
    }

    /// <summary>An action that keeps every rule.</summary>
    /// <param name="id">The id.</param>
    /// <param name="kind">The subject kind.</param>
    /// <param name="command">The command.</param>
    /// <returns>The action.</returns>
    private static ActionDefinition _Action(string id, string? kind = "counter", string command = "test.run") =>
        new(id, LocalText.Fixed("Label"), null, LocalText.Fixed("Tooltip"), kind, command, static subject => "{\"v\":\"" + subject.Value
            + "\"}");

    #endregion

    [Test]
    public async Task ForActionAnswersAKnownActionForItsKindAndNullOtherwise()
    {
        await using CoreHarness harness = new();
        ActionRegistry registry = _Frozen(harness, _Action("test.act"), _Action("test.none", kind: null));

        SubjectAction? forCounter = registry.ForAction("test.act", _One);
        SubjectAction? withoutKind = registry.ForAction("test.none", null);

        await Assert.That(forCounter?.Parameters).IsEqualTo("{\"v\":\"1\"}");
        await Assert.That(withoutKind?.Parameters).IsEqualTo("{\"v\":\"\"}");
        await Assert.That(registry.ForAction("test.nosuch", _One)).IsNull();
        await Assert.That(registry.ForAction("test.act", new Subject("job", "1"))).IsNull();
        await Assert.That(registry.ForAction("test.act", null)).IsNull();
        await Assert.That(() => registry.ForAction(null!, _One)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TheSubjectIsTheTargetOnlyWhenTheCommandRunsOnItsKind()
    {
        await using CoreHarness harness = new();
        ActionRegistry registry = _Frozen(harness, _Action("test.plain"), _Action("test.targeted", command: "test.counter"));

        await Assert.That(registry.ForAction("test.plain", _One)?.Target).IsNull();
        await Assert.That(registry.ForAction("test.targeted", _One)?.Target).IsEqualTo("counter:1");
    }

    [Test]
    public async Task ReferenceProblemNamesAMissingActionAndASubjectOfAnotherKind()
    {
        await using CoreHarness harness = new();
        ActionRegistry registry = _Frozen(harness, _Action("test.act"), _Action("test.none", kind: null));

        await Assert.That(registry.ReferenceProblem("test.nosuch", "counter", "The entry X")).IsEqualTo(
            "The entry X names the action test.nosuch, which does not exist.");
        await Assert.That(registry.ReferenceProblem("test.act", "job", "The entry X")).IsEqualTo(
            "The entry X names the action test.act of the subject kind counter with a subject of the kind job.");
        await Assert.That(registry.ReferenceProblem("test.act", null, "The entry X")).IsEqualTo(
            "The entry X names the action test.act of the subject kind counter with a subject of the kind none.");
        await Assert.That(registry.ReferenceProblem("test.act", "counter", "The entry X")).IsNull();
        await Assert.That(registry.ReferenceProblem("test.none", "counter", "The entry X")).IsNull();
    }

    [Test]
    public async Task ThrowingOrBrokenApplicationFunctionsLeaveTheActionOutWithOneErrorPerAction()
    {
        await using CoreHarness harness = new();
        ActionRegistry registry = _Frozen(harness,
            _Action("test.throws") with { Check = static _ => throw new InvalidOperationException("check failed") },
            _Action("test.default") with { Check = static _ => default },
            _Action("test.fine"));

        IReadOnlyList<SubjectAction> first = registry.ForSubject(_One);
        IReadOnlyList<SubjectAction> second = registry.ForSubject(_One);
        string[] errors = [.. harness.Messages.Read().Where(static entry => entry.Type == MessageType.Error).Select(
            static entry => entry.Text)];

        await Assert.That(first.Select(static action => action.Definition.Id)).IsEquivalentTo(["test.fine"]);
        await Assert.That(second.Count).IsEqualTo(1);
        await Assert.That(errors).IsEquivalentTo(
            [
                "The action test.throws of App failed: check failed",
                "The action test.default of App answered no parameters or a disabled state without a reason.",
            ]);
    }

    [Test]
    public async Task ActionStateKeepsItsInvariant()
    {
        LocalText reason = LocalText.Fixed("Already 0");

        ActionState disabled = new(false, reason);

        await Assert.That(new ActionState().IsValid).IsTrue();
        await Assert.That(disabled.IsValid).IsTrue();
        await Assert.That(disabled.Reason).IsSameReferenceAs(reason);
        await Assert.That(default(ActionState).IsValid).IsFalse();
        await Assert.That(new ActionState(true, reason).Enabled).IsTrue();
    }

    [Test]
    public async Task AddActionReferenceRefusesNulls()
    {
        CoreBuilder builder = new(new CoreOptions(TestComposition.Identity, StartMode.NoUi, null, null, [], null));

        await Assert.That(() => builder.AddActionReference(null!, null, "x")).Throws<ArgumentNullException>();
        await Assert.That(() => builder.AddActionReference("a.b", null, null!)).Throws<ArgumentNullException>();
    }
}
