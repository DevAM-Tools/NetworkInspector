// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Actions;

/// <summary>The subject menus as the window's context menu service builds them, the refusals of a forged subject, an
/// undeclared kind,
/// a disabled state without a reason, and an app menu entry that names a missing action.</summary>
/// <remarks>Host effect: contained. The sample runs in process on a loopback port the system picks; the test plugins
/// load from the
/// copies of their folders in the build output.</remarks>
[Category("Slow")] // Slow by design: starts the web host in process and loads plugins.
public sealed class ActionMenuTests
{
    #region Helpers

    /// <summary>Counter 1 of the sample.</summary>
    private static readonly Subject _CounterOne = new("counter", "1");

    /// <summary>The <c>--set</c> arguments that load the test plugins of the sample.</summary>
    private static readonly string[] _TestPlugins = ["--set", TestPluginFolders.PathsOverride(TestPluginFolders.Of("AgentTestPlugin"))];

    /// <summary>One owner entry.</summary>
    private static readonly ContextMenuEntry _Copy = new(LocalText.Fixed("Copy"), Local: static () => ValueTask
        .CompletedTask);

    /// <summary>The label of an entry in English.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>The label.</returns>
    private static string _Label(InProcessSample sample, ContextMenuEntry entry) => entry.Label.Resolve(sample
        .Composition.Texts, "en");

    /// <summary>The labels of entries in English.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="entries">The entries.</param>
    /// <returns>The labels in order.</returns>
    private static string[] _Labels(InProcessSample sample, IEnumerable<ContextMenuEntry> entries) => [.. entries
        .Select(entry => _Label(sample, entry))];

    /// <summary>Runs a command as the window's menu does (origin Ui).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The command.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="target">The target, or null.</param>
    /// <returns>The answer.</returns>
    private static async Task<JsonCommandAnswer> _RunAsUiAsync(InProcessSample sample, string name, string parameters,
        string? target = null) =>
        await sample.Composition.Commands.RunJsonAsync(name, Encoding.UTF8.GetBytes(parameters), CommandOrigin.Ui,
            new CommandCallOptions(target),
            CancellationToken.None);

    #endregion

    [Test]
    [Property("Card", "TEST-ACTION-FORGED-SUBJECT")]
    public async Task ForgedSubjectsAreRefusedByTheKeyAndByThePipelineAndChangeNothing()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        SampleCounter counter = sample.App.Services.GetRequiredService<SampleCounter>();
        long before = counter.Read();
        ContextMenuService menus = new(sample.Composition.Actions);
        string key = menus.RegisterSubject(_CounterOne, null);

        // The browser's channel names a menu only by its key: a key it made up opens nothing.
        bool forgedKey = menus.TryOpenKey("subject-99", 1, 1, string.Empty);
        bool subjectText = menus.TryOpenKey("counter:99", 1, 1, string.Empty);
        bool registered = menus.TryOpenKey(key, 1, 1, string.Empty);

        // The command run the browser would need: counter:99, a job's kind, and a 1 MiB value, each refused by the
        // pipeline.
        JsonCommandAnswer missing = await _RunAsUiAsync(sample, "sample.counter.reset", "{\"counter\":\"99\"}");
        JsonCommandAnswer wrongKind = await _RunAsUiAsync(sample, "sample.counter.reset", "{\"job\":\"1\"}");
        JsonCommandAnswer huge = await _RunAsUiAsync(sample, "sample.counter.reset", "{\"counter\":\"" + new string('1', 1 << 20) + "\"}");
        JsonCommandAnswer missingTarget = await _RunAsUiAsync(sample, "sampleplugin.greet", "{\"counter\":\"99\"}", "counter:99");
        JsonCommandAnswer wrongTarget = await _RunAsUiAsync(sample, "sampleplugin.greet", "{\"counter\":\"1\"}", "job:1");
        JsonCommandAnswer[] refused = [missing, wrongKind, huge, missingTarget, wrongTarget];

        await Assert.That(forgedKey).IsFalse();
        await Assert.That(subjectText).IsFalse();
        await Assert.That(registered).IsTrue();
        await Assert.That(missing.Error?.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(wrongKind.Error?.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(huge.Error?.Code is CommandErrorCode.LimitExceeded or CommandErrorCode.InvalidParameters)
            .IsTrue()
            .Because(huge.Error?.Message ?? "ok");
        await Assert.That(missingTarget.Error?.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(wrongTarget.Error?.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(refused.All(static answer => answer.Error is { } error && !error.Message.Contains(" at ",
            StringComparison.Ordinal)
            && !error.Message.Contains("Exception", StringComparison.Ordinal))).IsTrue();
        await Assert.That(counter.Read()).IsEqualTo(before);
    }

    [Test]
    [Property("Card", "TEST-ACTION-MENU-COLLECTION")]
    public async Task SubmenusFollowThePluginsInLoadOrderAndNoneIsEmpty()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: _TestPlugins);
        await sample.AcceptLicensesAsync();
        ContextMenuService menus = new(sample.Composition.Actions);

        // A kind without actions: the owner's entries only, no empty submenu.
        IReadOnlyList<ContextMenuEntry> entryKind = menus.SubjectEntries(new Subject("entry", "1"), [_Copy]);

        // Counter 1 with the owner's Copy: the sample's action, then Sample plugin (one action), then Two Actions
        // Plugin (two actions
        // in definition order); the plugin whose check throws has no submenu.
        IReadOnlyList<ContextMenuEntry> counter = menus.SubjectEntries(_CounterOne, [_Copy]);
        ContextMenuEntry twoActions = counter.Single(entry => _Label(sample, entry) == "Two Actions Plugin");

        // An owner without entries: the actions come first, with nothing above them.
        IReadOnlyList<ContextMenuEntry> ownerless = menus.SubjectEntries(_CounterOne, []);

        // The load order of the two plugins with counter actions, as the plugin list reports it.
        string[] loadOrder = [.. sample.Composition.Plugins.Rows().Select(static row => row.UiName)
            .Where(static name => name is "Sample plugin" or "Two Actions Plugin")];

        await Assert.That(_Labels(sample, entryKind)).IsEquivalentTo(["Copy"], CollectionOrdering.Matching);
        await Assert.That(_Labels(sample, counter)).IsEquivalentTo(["Copy", "Reset to 0", .. loadOrder], CollectionOrdering.Matching);
        await Assert.That(loadOrder.Length).IsEqualTo(2);
        await Assert.That(_Labels(sample, counter.Single(entry => _Label(sample, entry) == "Sample plugin").Children!))
            .IsEquivalentTo(["Say hello to this counter"], CollectionOrdering.Matching);
        await Assert.That(_Labels(sample, twoActions.Children!)).IsEquivalentTo(["First action", "Second action"], CollectionOrdering.Matching);
        await Assert.That(_Labels(sample, ownerless)[0]).IsEqualTo("Reset to 0");
        await Assert.That(ownerless.Count).IsEqualTo(3);
    }

    [Test]
    public async Task MessageRowMenuPutsThePluginsMessageActionBeforeDetailsAndItRunsOnlyForAMessageId()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: _TestPlugins);
        await sample.AcceptLicensesAsync();
        ContextMenuService menus = new(sample.Composition.Actions);
        MessageEntry entry = new(new MessageId(7), MessageType.Info, "Test", "seven", false, null, 1, DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch);

        // The row of message 7: Delete, the plugin's submenu with its one action, Details last.
        IReadOnlyList<ContextMenuEntry> menu = MessagesPage.RowMenuOf(entry, menus, static () => ValueTask
            .CompletedTask, static () => ValueTask.CompletedTask);
        ContextMenuEntry mark = menu.Single(item => _Label(sample, item) == "Message Action Plugin").Children!
            .Single(); // Non-null: a submenu.

        // The action's command with the parameters the base built, then values that are no message id.
        JsonCommandAnswer marked = await _RunAsUiAsync(sample, mark.CommandName!, mark
            .ParametersJson!); // Non-null: an action entry.
        JsonCommandAnswer[] refused =
        [
            await _RunAsUiAsync(sample, "testplugins.messageaction.mark", "{\"message\":\"0\"}"),
            await _RunAsUiAsync(sample, "testplugins.messageaction.mark", "{\"message\":\"-7\"}"),
            await _RunAsUiAsync(sample, "testplugins.messageaction.mark", "{\"message\":\"seven\"}"),
            await _RunAsUiAsync(sample, "testplugins.messageaction.mark", "{\"message\":\"99999999999999999999\"}"),
        ];

        await Assert.That(_Labels(sample, menu)).IsEquivalentTo(["Delete", "Message Action Plugin", "Details"], CollectionOrdering.Matching);
        await Assert.That(_Label(sample, mark)).IsEqualTo("Mark this message");
        await Assert.That(mark.ParametersJson).IsEqualTo("{\"message\":\"7\"}");
        await Assert.That(mark.Target).IsNull();
        await Assert.That(marked.ResultJson).IsEqualTo("{\"text\":\"Marked message 7\"}");
        await Assert.That(refused.All(static answer => answer.Error?.Code == CommandErrorCode.InvalidParameters))
            .IsTrue()
            .Because(string.Join(", ", refused.Select(static answer => answer.Error?.Message ?? "ok")));
    }

    [Test]
    [Property("Card", "TEST-ACTION-SUBJECT-UNKNOWN")]
    public async Task ElementOfAnUndeclaredKindShowsNoActionsAndWritesOneWarning()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        ContextMenuService menus = new(sample.Composition.Actions);
        string bare = menus.RegisterSubject(new Subject("nosuch", "1"), null);
        string owned = menus.RegisterSubject(new Subject("nosuch", "2"), () => [_Copy]);

        bool opened = menus.TryOpenKey(bare, 1, 1, string.Empty);
        OpenContextMenu? shown = menus.Current;
        _ = menus.TryOpenKey(owned, 1, 1, string.Empty);
        IReadOnlyList<ContextMenuEntry>? ownedEntries = menus.Current?.Entries;
        MessageEntry[] warnings = [.. MessageReads.ReadAll(sample.Composition.Messages)
            .Where(static message => message.Type == MessageType.Warning && message.Text.Contains("nosuch", StringComparison
                .Ordinal))];

        await Assert.That(opened).IsTrue();
        await Assert.That(shown).IsNull();
        await Assert.That(_Labels(sample, ownedEntries!)).IsEquivalentTo(["Copy"], CollectionOrdering.Matching);
        await Assert.That(warnings.Length).IsEqualTo(1);
    }

    [Test]
    [Property("Card", "TEST-ACTION-MENU-DISABLED")]
    public async Task DisabledActionShowsItsReasonInTheWindowLanguageAndADisabledStateNeedsAReason()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        _ = await sample.App.Services.GetRequiredService<SampleCounter>().ResetAsync(new(),
            null!); // The handler reads no context.
        ContextMenuService menus = new(sample.Composition.Actions);

        ContextMenuEntry reset = menus.SubjectEntries(_CounterOne, []).Single(entry => _Label(sample, entry) == "Reset to 0");
        ArgumentException refused = (await Assert.That(static () => new ActionState(false))
            .Throws<ArgumentException>())!;

        await Assert.That(reset.DisabledReason?.Resolve(sample.Composition.Texts, "en")).IsEqualTo("Already 0");
        await Assert.That(reset.DisabledReason?.Resolve(sample.Composition.Texts, "de")).IsEqualTo("Bereits 0");
        await Assert.That(refused.Message).StartsWith("A disabled action state needs a reason");
    }

    [Test]
    [Property("Card", "TEST-ACTION-TOOLS")]
    public async Task AppMenuEntryNamingAMissingActionRefusesTheStartNamingTheEntry()
    {
        using TempFolder folder = new();
        BaseApp app = InProcessSample.Build(folder.Combine("s"), static builder => builder.Shell.AddMenuEntry(
            new AppMenuEntry("Sample/Ghost", LocalText.Fixed("Ghost"), null, null, SampleOwner.Name) { Action = "sample.ghost.run" }));
        StringWriter error = new();
        HostSeams seams = new(TextWriter.Synchronized(new StringWriter()), TextWriter.Synchronized(error), TextReader
            .Null, new NoBrowser(),
            TimeProvider.System, OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, null);
        using CancellationTokenSource stop = new(TimeSpan.FromSeconds(30));

        int code = await Task.Run(() => app.RunAsync(seams, stop.Token));

        await Assert.That(code).IsEqualTo(ExitCodes.Failed);
        await Assert.That(error.ToString()).Contains("The app menu entry Sample/Ghost names the action sample.ghost.run, which does not exist.");
    }
}
