// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Actions;

/// <summary>The web parts of actions in code: subject keys of the window's context menus, a menu entry built from an
/// action, the toast
/// text of a result, tools of actions in a row, and app menu entries that name an action.</summary>
public sealed class ActionShellCodeTests
{
    #region Helpers

    /// <summary>A text registry with the base texts.</summary>
    private static readonly TextRegistry _Registry = _NewRegistry();

    /// <summary>Builds the registry.</summary>
    /// <returns>The registry.</returns>
    private static TextRegistry _NewRegistry()
    {
        TextRegistry registry = new();
        BaseTexts english = new();
        registry.Add(english, "Base");
        return registry;
    }

    /// <summary>An evaluated action.</summary>
    /// <param name="state">Its state.</param>
    /// <param name="icon">Its icon.</param>
    /// <param name="target">Its target.</param>
    /// <returns>The action.</returns>
    private static SubjectAction _Action(ActionState state, string? icon = "refresh-cw", string? target = "counter:1") => new(
        new ActionDefinition("test.reset", LocalText.Fixed("Reset to 0"), icon, LocalText.Fixed("Reset it"), "counter", "test.reset", static _ => "{}"),
        "App", null, state, "{\"counter\":\"1\"}", target);

    /// <summary>A message sink that records texts.</summary>
    private sealed class Recorder : IMessageSink
    {
        /// <summary>The texts in order.</summary>
        public List<string> Texts { get; } = [];

        /// <inheritdoc/>
        public void Emit(MessageType type, string source, string text, Exception? exception = null) => Texts.Add(text);

        /// <inheritdoc/>
        public void Emit(MessageType type, string source, string text, string? instance, Exception? exception = null) =>
            Texts.Add(text);
    }

    #endregion

    [Test]
    public async Task EachRegistrationHasItsOwnKeyAndAnOwnerKeepsItsKeyAcrossRenders()
    {
        ContextMenuService menus = new();
        Subject one = new("counter", "1");

        string row = menus.RegisterSubject(one, null);
        string again = menus.RegisterSubject(one, null, row);
        string header = menus.RegisterSubject(one, null);
        string unknown = menus.RegisterSubject(one, null, "subject-999");
        menus.Unregister(header);
        bool rowStays = menus.TryOpenKey(row, 1, 1, string.Empty);
        bool headerGone = menus.TryOpenKey(header, 1, 1, string.Empty);

        await Assert.That(again).IsEqualTo(row);
        await Assert.That(header).IsNotEqualTo(row);
        await Assert.That(unknown).IsNotEqualTo("subject-999");
        await Assert.That(rowStays).IsTrue();
        await Assert.That(headerGone).IsFalse();
        await Assert.That(() => menus.RegisterSubject(new Subject("counter", null!), null)).Throws<ArgumentException>();
        await Assert.That(() => menus.Register("subject-7", static () => [])).Throws<ArgumentException>();
    }

    [Test]
    public async Task AnActionBecomesAMenuEntryWithItsPartsCommandTargetAndReason()
    {
        LocalText reason = LocalText.Fixed("Already 0");

        ContextMenuEntry enabled = ContextMenuService.ToEntry(_Action(new()));
        ContextMenuEntry disabled = ContextMenuService.ToEntry(_Action(new ActionState(false, reason)));

        await Assert.That(enabled.CommandName).IsEqualTo("test.reset");
        await Assert.That(enabled.ParametersJson).IsEqualTo("{\"counter\":\"1\"}");
        await Assert.That(enabled.Target).IsEqualTo("counter:1");
        await Assert.That(enabled.Icon).IsEqualTo("refresh-cw");
        await Assert.That(enabled.Tooltip?.Resolve(_Registry, "en")).IsEqualTo("Reset it");
        await Assert.That(enabled.DisabledReason).IsNull();
        await Assert.That(enabled.IsAction).IsTrue();
        await Assert.That(disabled.DisabledReason).IsSameReferenceAs(reason);
    }

    [Test]
    [Arguments("{\"text\":\"Hello, counter 1\"}", "Hello, counter 1")]
    [Arguments("{\"value\":0}", "Reset to 0: done")]
    [Arguments("{\"text\":\"\"}", "Reset to 0: done")]
    [Arguments("[1]", "Reset to 0: done")]
    [Arguments("not json", "Reset to 0: done")]
    [Arguments(null, "Reset to 0: done")]
    public async Task ResultTextNamesTheFirstTextOfTheResultElseTheAction(string? result, string expected)
    {
        await Assert.That(ContextMenu.ResultText(result, "Reset to 0", new())).IsEqualTo(expected);
    }

    [Test]
    public async Task ToolOfAnActionRefusesBadArgumentsAndAMissingActionIsLeftOutWithOneError()
    {
        Tool tool = Tool.ForAction("test.reset", new Subject("counter", "1"), priority: 2);
        Recorder messages = new();
        HashSet<string> failed = new(StringComparer.Ordinal);

        IReadOnlyList<ShownTool> withoutActions = ToolRow.Check([tool], failed, messages, "Owner");
        IReadOnlyList<ShownTool> again = ToolRow.Check([tool], failed, messages, "Owner");

        await Assert.That(tool.Id).IsEqualTo("test.reset");
        await Assert.That(tool.Priority).IsEqualTo(2);
        await Assert.That(withoutActions).IsEmpty();
        await Assert.That(again).IsEmpty();
        await Assert.That(messages.Texts).IsEquivalentTo(["Tool test.reset of Owner failed: its action test.reset answers nothing for this subject."]);
        await Assert.That(static () => Tool.ForAction(string.Empty, new Subject("counter", "1"))).Throws<ArgumentException>();
        await Assert.That(static () => Tool.ForAction("test.reset", default)).Throws<ArgumentException>();
    }

    [Test]
    [Arguments(null, Icons.File)]
    [Arguments(Icons.Rotate, Icons.Rotate)]
    [Arguments("test.nothing", "test.nothing")]
    public async Task ToolOfAnActionTakesTheActionsIconNameAndTheNeutralIconForNone(string? icon, string shown)
    {
        CommandRegistry commands = new();
        commands.AddTargetKind("counter", LocalText.Fixed("Counter"), "Targets");
        commands.Add(new CommandDefinition<NoParameters, Done>("test.run", "Runs.", CommandKind.Change),
            static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())), "App");
        _ = commands.TryFreeze(out _);
        ActionRegistry registry = new("App");
        registry.AddAction(new ActionDefinition("test.act", LocalText.Fixed("Act"), icon, LocalText.Fixed("Acts"), "counter", "test.run",
            static _ => "{}"));
        _ = registry.TryFreeze(commands, out _);
        ActionTools tools = new(registry, static text => text.Resolve(_Registry, "en"), static _ => Task.CompletedTask);

        Tool? resolved = tools.ToolOf(Tool.ForAction("test.act", new Subject("counter", "1")));

        // A name no one added stays the tool's name: IconView draws the neutral icon for it (IconCatalogTests).
        await Assert.That(resolved?.Icon).IsEqualTo(shown);
    }

    [Test]
    public async Task AppMenuEntryOfAnActionTakesTheActionsPartsAndOneWithoutActionIsLeftOutWithOneError()
    {
        LocalText reason = LocalText.Fixed("Already 0");
        MenuContribution named = new(new AppMenuEntry("Sample/Reset counter 1", LocalText.Fixed("Own label"), null, null, "Sample")
        {
            Action = "test.reset",
            Subject = new Subject("counter", "1"),
        }, "Sample Application", FromPlugin: false);
        MenuContribution missing = new(new AppMenuEntry("Sample/Ghost", LocalText.Fixed("Ghost"), null, null, "Sample") { Action = "test.ghost" },
            "Sample Application", FromPlugin: false);
        List<string> errors = [];
        AppMenuInput input = new(new BaseTexts(), ["default"], "default", [named, missing], [], static text => text.Resolve(_Registry,
            "en"))
        {
            Actions = (id, _) => id == "test.reset"
                ? _Action(new ActionState(false, reason))
                : null,
            Messages = new RecordingSink(errors),
        };

        ImmutableArray<MenuNode> top = AppMenuTree.Build(input);
        MenuNode[] sample = [.. top.Single(static node => node.Key == "app/sample").Children];

        await Assert.That(sample.Select(static node => node.Key)).IsEquivalentTo(["app/sample/reset counter 1"]);
        await Assert.That(sample[0]).IsEqualTo(sample[0] with
        {
            Label = "Reset to 0", CommandName = "test.reset", ParametersJson = "{\"counter\":\"1\"}", Target = "counter:1", Icon = "refresh-cw",
            Tooltip = "Reset it", Enabled = false, Reason = "Already 0",
        });
        await Assert.That(errors).IsEquivalentTo(["App menu entry Sample/Ghost failed: its action test.ghost answers nothing for this subject."]);
    }

    [Test]
    public async Task MessageRowStandsForItsMessageAndWithoutActionsItsMenuIsDeleteThenDetails()
    {
        MessageEntry entry = new(new MessageId(7), MessageType.Warning, "Test", "seven", false, null, 1, DateTimeOffset
            .UnixEpoch, DateTimeOffset.UnixEpoch);
        ContextMenuService menus = new();
        int deleted = 0;
        int opened = 0;
        Func<ValueTask> none = static () => ValueTask.CompletedTask;

        IReadOnlyList<ContextMenuEntry> menu = MessagesPage.RowMenuOf(entry, menus, () =>
        {
            deleted++;
            return ValueTask.CompletedTask;
        }, () =>
        {
            opened++;
            return ValueTask.CompletedTask;
        });
        await menu[0].Local!(); // Non-null: Delete is the page's local entry.
        await menu[^1].Local!(); // Non-null: Details is a local entry.
        string[] labels = [.. menu.Select(static item => item.Label.Resolve(_Registry, "en"))];
        string[] tips = [.. menu.Select(static item => item.Tooltip?.Resolve(_Registry, "en") ?? "none")];

        await Assert.That(MessagesPage.SubjectOf(entry)).IsEqualTo(new Subject("message", "7"));
        await Assert.That(labels).IsEquivalentTo(["Delete", "Details"], CollectionOrdering.Matching);
        await Assert.That(tips).IsEquivalentTo(["Delete this message; the next equal message starts a new entry", "Show the details of this entry"],
            CollectionOrdering.Matching);
        await Assert.That(menu[0].CommandName).IsNull().Because("the page's delete runs messages.delete and names the result in a toast");
        await Assert.That(deleted).IsEqualTo(1);
        await Assert.That(opened).IsEqualTo(1);
        await Assert.That(() => MessagesPage.SubjectOf(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.RowMenuOf(null!, menus, none, none)).Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.RowMenuOf(entry, null!, none, none)).Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.RowMenuOf(entry, menus, null!, none)).Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.RowMenuOf(entry, menus, none, null!)).Throws<ArgumentNullException>();
    }

    /// <summary>A message sink that adds each text to a list.</summary>
    /// <param name="texts">The list.</param>
    private sealed class RecordingSink(List<string> texts) : IMessageSink
    {
        /// <inheritdoc/>
        public void Emit(MessageType type, string source, string text, Exception? exception = null) => texts.Add(text);

        /// <inheritdoc/>
        public void Emit(MessageType type, string source, string text, string? instance, Exception? exception = null) =>
            texts.Add(text);
    }
}
