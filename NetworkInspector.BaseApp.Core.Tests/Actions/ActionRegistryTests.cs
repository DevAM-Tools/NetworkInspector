// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Actions;

/// <summary>The action registry: the rules of a kind and an action, the freeze with the target kinds, the
/// all-or-nothing add of a
/// plugin, the reads, and the evaluation of a subject's actions with the plugin containment.</summary>
internal sealed class ActionRegistryTests
{
    #region Helpers

    /// <summary>The owner of what the test application adds.</summary>
    private const string _App = "App";

    /// <summary>The owner of the target kind <c>counter</c>.</summary>
    private const string _TargetOwner = "Targets Owner";

    /// <summary>The unique name of the pretend plugin.</summary>
    private const string _Plugin = "Test.Plugin";

    /// <summary><c>test.run</c>: the command the actions name.</summary>
    private static readonly CommandDefinition<NoParameters, Done> _Run = new("test.run", "Runs.", CommandKind.Change);

    /// <summary>Counter 1.</summary>
    private static readonly Subject _One = new("counter", "1");

    /// <summary>A frozen command registry with the target kind <c>counter</c> and the command
    /// <c>test.run</c>.</summary>
    /// <returns>The registry.</returns>
    private static CommandRegistry _Commands()
    {
        CommandRegistry commands = new();
        commands.AddTargetKind("counter", LocalText.Fixed("Counter"), _TargetOwner);
        commands.Add(_Run, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())), _App);
        _ = commands.TryFreeze(out _);
        return commands;
    }

    /// <summary>The parameters <c>{"counter":"{value}"}</c> of a subject.</summary>
    /// <param name="subject">The subject.</param>
    /// <returns>The JSON text.</returns>
    private static string _Parameters(Subject subject) => JsonSerializer.Serialize(new Dictionary<string, string> { [
        "counter"] = subject.Value });

    /// <summary>An action that keeps every rule.</summary>
    /// <param name="id">The id.</param>
    /// <param name="kind">The subject kind.</param>
    /// <param name="command">The command.</param>
    /// <returns>The action.</returns>
    private static ActionDefinition _Action(string id, string? kind = "counter", string command = "test.run") =>
        new(id, LocalText.Fixed("Label"), null, LocalText.Fixed("Tooltip"), kind, command, _Parameters);

    /// <summary>A registry frozen with <paramref name="actions"/> of the application.</summary>
    /// <param name="actions">The actions.</param>
    /// <returns>The registry.</returns>
    private static ActionRegistry _Frozen(params ActionDefinition[] actions)
    {
        ActionRegistry registry = new(_App);
        foreach (ActionDefinition action in actions)
        {
            registry.AddAction(action);
        }

        _ = registry.TryFreeze(_Commands(), out _);
        return registry;
    }

    /// <summary>A plugin's action entry.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The entry, owner <c>Plugin</c>.</returns>
    private static ActionEntry _PluginEntry(ActionDefinition action) => new(action, "Plugin", _Plugin);

    /// <summary>A command check that knows <c>test.run</c> only.</summary>
    /// <param name="name">The command name.</param>
    /// <returns>Whether it exists.</returns>
    private static bool _OnlyRun(string name) => name == _Run.Name;

    /// <summary>The ids of entries in order.</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The ids.</returns>
    private static string[] _Ids(IEnumerable<ActionEntry> entries) => [.. entries.Select(static entry => entry
        .Definition.Id)];

    #endregion

    #region Registration

    [Test]
    public async Task ConstructorRefusesANullOwner()
    {
        await Assert.That(static () => new ActionRegistry(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task BaseKindsAndTargetKindsAreDeclaredAfterTheFreezeOnly()
    {
        ActionRegistry registry = new(_App);
        bool before = registry.IsDeclared("message");

        bool frozen = registry.TryFreeze(_Commands(), out string? problem);

        await Assert.That(before).IsFalse();
        await Assert.That(frozen).IsTrue().Because(problem ?? string.Empty);
        foreach (string kind in (string[])["message", "job", "command", "plugin", "widget", "counter"])
        {
            await Assert.That(registry.IsDeclared(kind)).IsTrue().Because(kind);
        }

        await Assert.That(registry.IsDeclared("nosuch")).IsFalse();
        await Assert.That(registry.Version).IsEqualTo(1);
    }

    [Test]
    [Arguments("Bad")]
    [Arguments("1abc")]
    [Arguments("")]
    public async Task AddSubjectKindRefusesAKindThatIsNoKindText(string kind)
    {
        ActionRegistry registry = new(_App);

        ArgumentException refused = (await Assert.That(() => registry.AddSubjectKind(kind, LocalText.Fixed("X")))
            .Throws<ArgumentException>())!;

        await Assert.That(refused.Message).StartsWith(Invariant($"The subject kind '{kind}' is not a lower-case letter followed by lower-case letters and digits, at most 64 characters."));
    }

    [Test]
    public async Task AddSubjectKindRefusesAKindOfTheApplicationDeclaredTwice()
    {
        ActionRegistry registry = new(_App);
        registry.AddSubjectKind("packet", LocalText.Fixed("Packet"));

        ArgumentException refused = (await Assert.That(() => registry.AddSubjectKind("packet", LocalText.Fixed("Packet")))
            .Throws<ArgumentException>())!;

        await Assert.That(refused.Message).StartsWith("The subject kind packet of App is declared already by App.");
    }

    [Test]
    public async Task AddSubjectKindRefusesNullsAndAnAddAfterTheFreeze()
    {
        ActionRegistry registry = _Frozen();

        await Assert.That(() => registry.AddSubjectKind(null!, LocalText.Fixed("X"))).Throws<ArgumentNullException>();
        await Assert.That(() => registry.AddSubjectKind("packet", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => registry.AddSubjectKind("packet", LocalText.Fixed("Packet"))).Throws<InvalidOperationException>();
        await Assert.That(registry.IsDeclared("packet")).IsFalse();
    }

    /// <summary>Actions that break one rule each, with the start of the sentence.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<(ActionDefinition Action, string Sentence)>> BrokenActions()
    {
        yield return () => (_Action("Bad"), "The action id 'Bad' is not 2 or more dot-separated parts");
        yield return () => (_Action("single"), "The action id 'single' is not 2 or more dot-separated parts");
        yield return () => (_Action("test.act") with { Label = null! }, "The action test.act needs a label, a tooltip, and a parameters function.");
        yield return () => (_Action("test.act") with { Tooltip = null! }, "The action test.act needs a label, a tooltip, and a parameters function.");
        yield return () => (_Action("test.act") with { Parameters = null! }, "The action test.act needs a label, a tooltip, and a parameters function.");
        yield return () => (_Action("test.act") with { Icon = "Refresh" }, "The icon of the action test.act is not 1 to 64 lower-case letters");
        yield return () => (_Action("test.act") with { Icon = string.Empty }, "The icon of the action test.act is not 1 to 64 lower-case letters");
        yield return () => (_Action("test.act") with { Icon = new string('a', 65) }, "The icon of the action test.act is not 1 to 64 lower-case letters");
        yield return () => (_Action("test.act") with { Icon = "sample..flask" },
            "The icon of the action test.act is not 1 to 64 lower-case letters, digits, dashes, and dots.");
        yield return () => (_Action("test.act") with { Icon = ".flask" }, "The icon of the action test.act is not 1 to 64 lower-case letters");
        yield return () => (_Action("test.act") with { Icon = "flask." }, "The icon of the action test.act is not 1 to 64 lower-case letters");
        yield return () => (_Action("test.act", kind: "Bad kind"), "The action test.act: The subject kind 'Bad kind' is not a lower-case letter");
        yield return () => (_Action("test.act", command: "nodot"), "The command name 'nodot' of the action test.act is not a command name.");
    }

    [Test]
    [MethodDataSource(nameof(BrokenActions))]
    public async Task AddActionRefusesAnActionThatBreaksARule(ActionDefinition action, string sentence)
    {
        ActionRegistry registry = new(_App);

        ArgumentException refused = (await Assert.That(() => registry.AddAction(action)).Throws<ArgumentException>())!;

        await Assert.That(refused.Message).StartsWith(sentence);
    }

    [Test]
    public async Task AddActionAcceptsAnApplicationIconWithDotsBetweenParts()
    {
        ActionRegistry registry = new(_App);

        registry.AddAction(_Action("test.act") with { Icon = "sample.flask-2.x" });
        bool frozen = registry.TryFreeze(_Commands(), out _);

        await Assert.That(frozen).IsTrue();
        await Assert.That(registry.Read(null).Single().Definition.Icon).IsEqualTo("sample.flask-2.x");
    }

    [Test]
    public async Task AddActionAcceptsAnIconOf64CharactersWithDigitsAndDashes()
    {
        ActionRegistry registry = new(_App);
        string icon = "refresh-cw-2" + new string('x', 52);

        registry.AddAction(_Action("test.act") with { Icon = icon });
        bool frozen = registry.TryFreeze(_Commands(), out _);

        await Assert.That(icon.Length).IsEqualTo(64);
        await Assert.That(frozen).IsTrue();
        await Assert.That(registry.Read(null).Single().Definition.Icon).IsEqualTo(icon);
    }

    [Test]
    public async Task AddActionRefusesAnIdDefinedTwiceNamingBothOwners()
    {
        ActionRegistry registry = new(_App);
        registry.Add(_Action("test.act"), "Base", null);

        ArgumentException refused = (await Assert.That(() => registry.AddAction(_Action("test.act")))
            .Throws<ArgumentException>())!;

        await Assert.That(refused.Message).StartsWith("The action test.act of App is defined already by Base.");
    }

    [Test]
    public async Task AddRefusesNullsABlankOwnerAndAnAddAfterTheFreeze()
    {
        ActionRegistry registry = new(_App);
        ActionRegistry frozen = _Frozen();

        await Assert.That(() => registry.AddAction(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => registry.Add(_Action("test.act"), " ", null)).Throws<ArgumentException>();
        await Assert.That(() => frozen.AddAction(_Action("test.late"))).Throws<InvalidOperationException>();
        await Assert.That(frozen.Read(null)).IsEmpty();
    }

    #endregion

    #region Freeze

    [Test]
    public async Task FreezeRefusesASubjectKindThatIsATargetKindNamingBothOwners()
    {
        ActionRegistry registry = new(_App);
        registry.AddSubjectKind("counter", LocalText.Fixed("Counter"));

        bool frozen = registry.TryFreeze(_Commands(), out string? problem);

        await Assert.That(frozen).IsFalse();
        await Assert.That(problem).IsEqualTo("The subject kind counter of Targets Owner is declared already by App.");
        await Assert.That(registry.IsDeclared("counter")).IsFalse();
    }

    [Test]
    public async Task FreezePublishesInRegistrationOrderWithAnActionWithoutKind()
    {
        ActionRegistry registry = _Frozen(_Action("test.second"), _Action("test.first"), _Action("test.none", kind: null));

        string[] all = _Ids(registry.Read(null));
        string[] counters = _Ids(registry.Read("counter"));

        await Assert.That(all).IsEquivalentTo(["test.second", "test.first", "test.none"], CollectionOrdering.Matching);
        await Assert.That(counters).IsEquivalentTo(["test.second", "test.first"], CollectionOrdering.Matching);
        await Assert.That(registry.Read("job")).IsEmpty();
        await Assert.That(registry.Read(null).All(static entry => entry.Owner == _App && entry.PluginName is null))
            .IsTrue();
    }

    [Test]
    public async Task FreezeStopsAtTheFirstBrokenActionAndPublishesNothing()
    {
        ActionRegistry registry = new(_App);
        registry.AddAction(_Action("test.good"));
        registry.AddAction(_Action("test.missing", command: "test.nosuch"));
        registry.AddAction(_Action("test.unknown", kind: "nosuch"));

        bool frozen = registry.TryFreeze(_Commands(), out string? problem);

        await Assert.That(frozen).IsFalse();
        await Assert.That(problem).IsEqualTo("The action test.missing of App names the command test.nosuch, which does not exist.");
        await Assert.That(registry.Read(null)).IsEmpty();
        await Assert.That(registry.Version).IsEqualTo(0);
    }

    [Test]
    public async Task ReadsBeforeTheFreezeAreEmpty()
    {
        ActionRegistry registry = new(_App);
        registry.AddAction(_Action("test.act"));

        await Assert.That(registry.Read(null)).IsEmpty();
        await Assert.That(registry.Read("counter")).IsEmpty();
        await Assert.That(registry.Version).IsEqualTo(0);
        await Assert.That(() => registry.IsDeclared(null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Plugins

    [Test]
    public async Task LateAddBeforeTheStartIsRefused()
    {
        ActionRegistry registry = new(_App);

        string? problem = registry.CheckLate([], [_PluginEntry(_Action("test.act"))], _OnlyRun);

        await Assert.That(problem).IsEqualTo("Plugins add actions after the start.");
    }

    [Test]
    public async Task LateAddAppendsAfterThePublishedActionsAndCountsTheVersion()
    {
        ActionRegistry registry = _Frozen(_Action("test.app"));
        SubjectKindEntry packet = new("packet", LocalText.Fixed("Packet"), "Plugin");

        string? checkedProblem = registry.CheckLate([packet], [_PluginEntry(_Action("test.plugin")), _PluginEntry(_Action("test.packet",
            "packet"))], _OnlyRun);
        bool checkedOnly = registry.IsDeclared("packet");
        bool added = registry.TryAddLate([packet], [_PluginEntry(_Action("test.plugin")), _PluginEntry(_Action("test.packet", "packet"))], _OnlyRun,
            out string? problem);

        await Assert.That(checkedProblem).IsNull();
        await Assert.That(checkedOnly).IsFalse();
        await Assert.That(added).IsTrue().Because(problem ?? string.Empty);
        await Assert.That(_Ids(registry.Read(null))).IsEquivalentTo(["test.app", "test.plugin", "test.packet"], CollectionOrdering.Matching);
        await Assert.That(registry.Read("counter")[^1].PluginName).IsEqualTo(_Plugin);
        await Assert.That(registry.IsDeclared("packet")).IsTrue();
        await Assert.That(registry.Version).IsEqualTo(2);
    }

    /// <summary>A plugin's kinds and actions that are refused, with the sentence.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<(SubjectKindEntry[] Kinds, ActionEntry[] Actions, string Sentence)>> LateRefusals()
    {
        SubjectKindEntry packet = new("packet", LocalText.Fixed("Packet"), "Plugin");
        yield return () => ([new("job", LocalText.Fixed("Job"), "Plugin")], [], "The subject kind job of Plugin is declared already by Base.");
        yield return () => ([new("counter", LocalText.Fixed("Counter"), "Plugin")], [], "The subject kind counter of Plugin is declared already by Targets Owner.");
        yield return () => ([packet, packet], [], "The subject kind packet of Plugin is declared already by Plugin.");
        yield return () => ([], [_PluginEntry(_Action("test.app"))], "The action test.app of Plugin is defined already by App.");
        yield return () => ([], [_PluginEntry(_Action("test.twice")), _PluginEntry(_Action("test.twice"))], "The action test.twice of Plugin is defined already by Plugin.");
        yield return () => ([], [_PluginEntry(_Action("test.act", "nosuch"))], "Subject kind nosuch is not declared.");
        yield return () => ([], [_PluginEntry(_Action("test.act", command: "test.nosuch"))],
            "The action test.act of Plugin names the command test.nosuch, which does not exist.");
    }

    [Test]
    [MethodDataSource(nameof(LateRefusals))]
    public async Task LateAddRefusesAndPublishesNothing(SubjectKindEntry[] kinds, ActionEntry[] actions,
        string sentence)
    {
        ActionRegistry registry = _Frozen(_Action("test.app"));

        string? checkedProblem = registry.CheckLate(kinds, actions, _OnlyRun);
        bool added = registry.TryAddLate(kinds, actions, _OnlyRun, out string? problem);

        await Assert.That(checkedProblem).IsEqualTo(sentence);
        await Assert.That(added).IsFalse();
        await Assert.That(problem).IsEqualTo(sentence);
        await Assert.That(_Ids(registry.Read(null))).IsEquivalentTo(["test.app"]);
        await Assert.That(registry.Version).IsEqualTo(1);
    }

    [Test]
    public async Task AttachRefusesNullsAndASecondAttach()
    {
        await using CoreHarness harness = new();
        ActionRegistry registry = new(_App);

        await Assert.That(() => registry.Attach(null!, harness.Messages)).Throws<ArgumentNullException>();
        await Assert.That(() => registry.Attach(harness.Containment, null!)).Throws<ArgumentNullException>();
        registry.Attach(harness.Containment, harness.Messages);
        await Assert.That(() => registry.Attach(harness.Containment, harness.Messages))
            .Throws<InvalidOperationException>();
    }

    #endregion

    #region Subjects

    /// <summary>A frozen registry attached to the harness, with the pretend plugin's actions added late.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="application">The application's actions.</param>
    /// <param name="plugin">The plugin's actions.</param>
    /// <returns>The registry.</returns>
    private static ActionRegistry _Attached(CoreHarness harness, ActionDefinition[] application,
        params ActionDefinition[] plugin)
    {
        ActionRegistry registry = _Frozen(application);
        registry.Attach(harness.Containment, harness.Messages);
        _ = registry.TryAddLate([], [.. plugin.Select(_PluginEntry)], _OnlyRun, out _);
        return registry;
    }

    /// <summary>The messages of the harness of one type.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="type">The type.</param>
    /// <returns>The texts.</returns>
    private static string[] _Texts(CoreHarness harness, MessageType type) =>
        [.. harness.Messages.Read().Where(entry => entry.Type == type).Select(static entry => entry.Text)];

    [Test]
    public async Task ForSubjectBuildsTheParametersAndReadsTheChecks()
    {
        await using CoreHarness harness = new();
        ActionRegistry registry = _Attached(harness,
        [
            _Action("test.checked") with
            {
                Check = static subject => new ActionState(false, LocalText.Fixed(Invariant($"Counter {subject.Value} is 0"))),
            },
            _Action("test.always"),
        ], _Action("test.plugin") with { Check = static _ => new ActionState(false, LocalText.Fixed("Plugin says no")) });

        IReadOnlyList<SubjectAction> actions = registry.ForSubject(_One);

        await Assert.That(actions.Select(static action => action.Definition.Id)).IsEquivalentTo(["test.checked", "test.always", "test.plugin"],
            CollectionOrdering.Matching);
        await Assert.That(actions.Select(static action => action.Parameters).Distinct()).IsEquivalentTo(["{\"counter\":\"1\"}"]);
        await Assert.That(actions.Select(static action => action.State.Enabled)).IsEquivalentTo([false, true, false],
            CollectionOrdering.Matching);
        await Assert.That(actions[0].State.Reason?.Resolve(harness.Texts, "en")).IsEqualTo("Counter 1 is 0");
        await Assert.That(actions[1].State.Reason).IsNull();
        await Assert.That(actions[2].State.Reason?.Resolve(harness.Texts, "en")).IsEqualTo("Plugin says no");
        await Assert.That(actions.Select(static action => action.Owner)).IsEquivalentTo([_App, _App, "Plugin"],
            CollectionOrdering.Matching);
        await Assert.That(actions.Select(static action => action.PluginUiName)).IsEquivalentTo([null, null, "Plugin"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task FindAnswersThePublishedDefinitionOrNull()
    {
        ActionDefinition action = _Action("test.act");
        ActionRegistry registry = new(_App);
        registry.AddAction(action);
        ActionDefinition? before = registry.Find("test.act");
        _ = registry.TryFreeze(_Commands(), out _);

        await Assert.That(before).IsNull();
        await Assert.That(registry.Find("test.act")).IsSameReferenceAs(action);
        await Assert.That(registry.Find("test.nosuch")).IsNull();
        await Assert.That(() => registry.Find(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task NewActionStateIsEnabledWithoutReason()
    {
        ActionState state = new();

        await Assert.That(state.Enabled).IsTrue();
        await Assert.That(state.Reason).IsNull();
    }

    [Test]
    public async Task ForSubjectOfADeclaredKindWithoutActionsIsEmptyWithoutWarning()
    {
        await using CoreHarness harness = new();
        ActionRegistry registry = _Attached(harness, [_Action("test.act")]);

        IReadOnlyList<SubjectAction> jobs = registry.ForSubject(new Subject("job", "7"));

        await Assert.That(jobs).IsEmpty();
        await Assert.That(_Texts(harness, MessageType.Warning)).IsEmpty();
    }

    [Test]
    public async Task TwoUndeclaredKindsWarnOnceEach()
    {
        await using CoreHarness harness = new();
        ActionRegistry registry = _Attached(harness, []);

        _ = registry.ForSubject(new Subject("nosuch", "1"));
        _ = registry.ForSubject(new Subject("other", "1"));
        _ = registry.ForSubject(new Subject("nosuch", "2"));

        await Assert.That(_Texts(harness, MessageType.Warning)).IsEquivalentTo(
            [
                "Subject kind nosuch is not declared. An element that names it shows no actions.",
                "Subject kind other is not declared. An element that names it shows no actions.",
            ]);
    }

    [Test]
    public async Task ForSubjectRefusesASubjectWithoutKindOrValue()
    {
        await using CoreHarness harness = new();
        ActionRegistry registry = _Attached(harness, []);

        await Assert.That(() => registry.ForSubject(default)).Throws<ArgumentException>();
        await Assert.That(() => registry.ForSubject(new Subject("counter", null!))).Throws<ArgumentException>();
    }

    [Test]
    public async Task ThrowingPluginFunctionsLeaveTheirActionOutWithOneErrorEach()
    {
        await using CoreHarness harness = new();
        ActionRegistry registry = _Attached(harness, [_Action("test.app")],
            _Action("test.parameters") with { Parameters = static _ => throw new InvalidOperationException("parameters failed") },
            _Action("test.check") with { Check = static _ => throw new InvalidOperationException("check failed") },
            _Action("test.fine"));

        IReadOnlyList<SubjectAction> first = registry.ForSubject(_One);
        IReadOnlyList<SubjectAction> second = registry.ForSubject(_One);

        await Assert.That(first.Select(static action => action.Definition.Id)).IsEquivalentTo(["test.app", "test.fine"],
            CollectionOrdering.Matching);
        await Assert.That(second.Count).IsEqualTo(2);
        await Assert.That(_Texts(harness, MessageType.Error).Length).IsEqualTo(2);
    }

    [Test]
    public async Task ActionsOfADisabledPluginAreLeftOut()
    {
        await using CoreHarness harness = new();
        ActionRegistry registry = _Attached(harness, [_Action("test.app")], _Action("test.plugin"));
        harness.Containment.MarkDisabled(_Plugin, "a test disabled it");

        IReadOnlyList<SubjectAction> actions = registry.ForSubject(_One);

        await Assert.That(actions.Select(static action => action.Definition.Id)).IsEquivalentTo(["test.app"]);
    }

    [Test]
    public async Task SubjectTextIsKindColonValue()
    {
        await Assert.That(_One.ToString()).IsEqualTo("counter:1");
    }

    #endregion
}
