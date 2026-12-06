// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands.Base;

/// <summary>The message commands: filters, delete, a dry-run clear, the item's marks, and the returned mark and stack
/// trace of a
/// listed item.</summary>
internal sealed class MessageCommandTests
{
    [Test]
    public async Task FilterByTypesAndSource()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        harness.Messages.Emit(MessageType.Error, "a", "one");
        harness.Messages.Emit(MessageType.Warning, "b", "two");
        harness.Messages.Emit(MessageType.Info, "a", "three");

        MessageListParameters everything = new();
        CommandResult<ReadPage<MessageItem>> all = await pipeline.Run(MessageCommands.List, everything);
        CommandResult<ReadPage<MessageItem>> errorsAndInfos = await pipeline.Run(MessageCommands.List,
            new MessageListParameters([MessageType.Error, MessageType.Info]));
        CommandResult<ReadPage<MessageItem>> sourceB = await pipeline.Run(MessageCommands.List,
            new MessageListParameters(Source: "b"));

        await Assert.That(all.Value!.Entries.Select(static item => item.Text).ToArray()).IsEquivalentTo(["three", "two", "one"],
            CollectionOrdering.Matching);
        await Assert.That(errorsAndInfos.Value!.Entries.Select(static item => item.Text).ToArray()).IsEquivalentTo(["three",
            "one"], CollectionOrdering.Matching);
        await Assert.That(sourceB.Value!.Entries.Single().Text).IsEqualTo("two");
    }

    [Test]
    public async Task DeleteUnknownIsNotFound()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        harness.Messages.Emit(MessageType.Warning, "a", "one");
        long id = harness.Messages.Read()[0].Id.Value;

        CommandResult<Done> deleted = await pipeline.Run(MessageCommands.Delete, new MessageIdParameters(id));
        CommandResult<Done> again = await pipeline.Run(MessageCommands.Delete, new MessageIdParameters(id));

        await Assert.That(deleted.IsOk).IsTrue();
        await Assert.That(again.Error).IsEqualTo(new CommandError(CommandErrorCode.NotFound, Invariant($"Message {id} does not exist."), "id"));
    }

    [Test]
    public async Task ClearDryRunRemovesNothing()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        harness.Messages.Emit(MessageType.Warning, "a", "one");
        harness.Messages.Emit(MessageType.Warning, "a", "two");

        JsonCommandAnswer dryRun = await pipeline.Run("messages.clear", options: new CommandCallOptions(DryRun: true));
        int kept = harness.Messages.Read().Count;
        JsonCommandAnswer cleared = await pipeline.Run("messages.clear", options: new CommandCallOptions(Confirm: true));

        await Assert.That(dryRun.ResultJson).IsEqualTo("{\"count\":2}");
        await Assert.That(kept).IsEqualTo(2);
        await Assert.That(cleared.ResultJson).IsEqualTo("{\"count\":2}");
        await Assert.That(harness.Messages.Read().Count).IsEqualTo(0);
    }

    [Test]
    public async Task MessageItemMarksSourceTextExceptionTextInstanceNameAndStackTrace()
    {
        string[] marked = PipelineRuns.UntrustedMembers(typeof(MessageItem));

        await Assert.That(marked).IsEquivalentTo(["ExceptionText", "InstanceName", "Source", "StackTrace", "Text"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ListReadsTheReturnedMarkAndTheStackTrace()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        harness.Set(BaseSettings.MessagesStackTraces, "true");
        Exception thrown = _Thrown(new InvalidOperationException("broke"));
        harness.Messages.Emit(MessageType.Error, "a", "failed", thrown);
        harness.Messages.Emit(MessageType.Info, "a", "plain");
        long failedId = harness.Messages.Read().Single(static entry => entry.Text == "failed").Id.Value;

        CommandResult<Done> deleted = await pipeline.Run(MessageCommands.Delete, new MessageIdParameters(failedId));
        harness.Messages.Emit(MessageType.Error, "a", "failed", thrown);
        CommandResult<ReadPage<MessageItem>> list = await pipeline.Run(MessageCommands.List, new());
        JsonCommandAnswer json = await pipeline.Run("messages.list");

        await Assert.That(deleted.IsOk).IsTrue();
        MessageItem failed = list.Value!.Entries.Single(static item => item.Text == "failed");
        MessageItem plain = list.Value!.Entries.Single(static item => item.Text == "plain");
        await Assert.That(failed.Returned).IsTrue();
        await Assert.That(failed.StackTrace).IsEqualTo(thrown.StackTrace!.TrimEnd());
        await Assert.That(plain.Returned).IsFalse();
        await Assert.That(plain.StackTrace).IsNull();
        await Assert.That(json.ResultJson).Contains("\"returned\":true");
        await Assert.That(json.ResultJson).Contains("\"returned\":false");
        await Assert.That(json.ResultJson).Contains("\"stackTrace\":null");
    }

    /// <summary>Emits the narrowing seed: a match in the text, one in the text in other case, one in the exception, one
    /// in the
    /// source, and one without the word.</summary>
    /// <param name="harness">The harness.</param>
    private static void _EmitNarrowingSeed(CoreHarness harness)
    {
        harness.Messages.Emit(MessageType.Error, "Sample plugin", "Disk full");
        harness.Messages.Emit(MessageType.Warning, "app", "Slow DISK");
        harness.Messages.Emit(MessageType.Info, "app", "Write failed", new InvalidOperationException("disk broke"));
        harness.Messages.Emit(MessageType.Info, "disk watcher", "Ready");
        harness.Messages.Emit(MessageType.Info, "app", "Note");
    }

    /// <summary>The texts of a list answer, in its order.</summary>
    /// <param name="result">The answer.</param>
    /// <returns>The texts.</returns>
    private static string[] _Texts(CommandResult<ReadPage<MessageItem>> result) => [.. result.Value!.Entries.Select(
        static item => item.Text)];

    [Test]
    public async Task TextNarrowsByTextSourceAndExceptionIgnoringCase()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _EmitNarrowingSeed(harness);

        CommandResult<ReadPage<MessageItem>> disk = await pipeline.Run(MessageCommands.List, new MessageListParameters(
            Text: "disk"));
        CommandResult<ReadPage<MessageItem>> note = await pipeline.Run(MessageCommands.List, new MessageListParameters(
            Text: "NOTE"));
        CommandResult<ReadPage<MessageItem>> none = await pipeline.Run(MessageCommands.List, new MessageListParameters(
            Text: "zzz"));
        CommandResult<ReadPage<MessageItem>> empty = await pipeline.Run(MessageCommands.List, new MessageListParameters(
            Text: string.Empty));

        await Assert.That(_Texts(disk)).IsEquivalentTo(["Ready", "Write failed", "Slow DISK", "Disk full"], CollectionOrdering.Matching);
        await Assert.That(_Texts(note)).IsEquivalentTo(["Note"], CollectionOrdering.Matching);
        await Assert.That(_Texts(none)).IsEmpty();
        await Assert.That(none.Value!.Cursor).IsNull();
        await Assert.That(_Texts(empty).Length).IsEqualTo(5);
    }

    [Test]
    public async Task TextNarrowsTogetherWithTypesAndSource()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _EmitNarrowingSeed(harness);

        CommandResult<ReadPage<MessageItem>> errors = await pipeline.Run(MessageCommands.List,
            new MessageListParameters([MessageType.Error], Text: "disk"));
        CommandResult<ReadPage<MessageItem>> appInfos = await pipeline.Run(MessageCommands.List,
            new MessageListParameters([MessageType.Info], "app", Text: "disk"));

        await Assert.That(_Texts(errors)).IsEquivalentTo(["Disk full"], CollectionOrdering.Matching);
        await Assert.That(_Texts(appInfos)).IsEquivalentTo(["Write failed"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ACursorBelongsToItsNarrowing()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _EmitNarrowingSeed(harness);

        CommandResult<ReadPage<MessageItem>> first = await pipeline.Run(MessageCommands.List, new MessageListParameters(
            PageSize: 1, Text: "disk"));
        string cursor = Expect.NotNull(first.Value!.Cursor);
        CommandResult<ReadPage<MessageItem>> same = await pipeline.Run(MessageCommands.List,
            new MessageListParameters(PageSize: 1, Cursor: cursor, Text: "disk"));
        CommandResult<ReadPage<MessageItem>> otherText = await pipeline.Run(MessageCommands.List,
            new MessageListParameters(PageSize: 1, Cursor: cursor, Text: "note"));
        CommandResult<ReadPage<MessageItem>> otherTypes = await pipeline.Run(MessageCommands.List,
            new MessageListParameters([MessageType.Error], PageSize: 1, Cursor: cursor, Text: "disk"));
        CommandResult<ReadPage<MessageItem>> unnarrowed = await pipeline.Run(MessageCommands.List,
            new MessageListParameters(PageSize: 1, Cursor: cursor));

        await Assert.That(_Texts(same)).IsEquivalentTo(["Write failed"], CollectionOrdering.Matching);
        await Assert.That(otherText.Error.Parameter).IsEqualTo("cursor");
        await Assert.That(otherTypes.Error.Parameter).IsEqualTo("cursor");
        await Assert.That(unnarrowed.Error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(unnarrowed.Error.Parameter).IsEqualTo("cursor");
    }

    [Test]
    [Arguments("messages.list")]
    [Arguments("jobs.list")]
    [Arguments("commands.log")]
    public async Task TextIsBoundAtOneThousandCharacters(string command)
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());

        JsonCommandAnswer atBound = await pipeline.Run(command, JsonSerializer.Serialize(new { text = new string('a',
            1_000) }));
        JsonCommandAnswer above = await pipeline.Run(command, JsonSerializer.Serialize(new { text = new string('a',
            1_001) }));

        await Assert.That(atBound.Ok).IsTrue();
        await Assert.That(Expect.Error(above)).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "The parameter text holds 1001 characters; the most is 1000.", "text"));
    }

    [Test, Property("Card", "TEST-UI-FILTER-PATTERN-BAD")]
    public async Task AnInvalidOrTooLongPatternIsRefusedNamingText()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _EmitNarrowingSeed(harness);

        JsonCommandAnswer invalid = await pipeline.Run("messages.list", JsonSerializer.Serialize(new { text = "(", match = "pattern" }));
        JsonCommandAnswer tooLong = await pipeline.Run("messages.list", JsonSerializer.Serialize(new { text = new string('a', 1_025),
            match = "pattern" }));

        CommandError invalidError = Expect.Error(invalid);
        await Assert.That(invalidError.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(invalidError.Parameter).IsEqualTo("text");
        await Assert.That(invalidError.Message).StartsWith("The pattern is not valid: ");
        await Assert.That(Expect.Error(tooLong)).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "The pattern holds 1025 characters. Limit: 1024 (setting ui.filterPatternSize). Change it on the Settings page, with the command "
            + "settings.set, or for one run with --set ui.filterPatternSize=<value>.", "text"));
    }

    [Test, Property("Card", "TEST-UI-FILTER-PATTERN-BAD")]
    [Arguments("messages.list")]
    [Arguments("jobs.list")]
    [Arguments("commands.log")]
    public async Task AnUnknownMatchIsRefusedNamingMatch(string command)
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());

        JsonCommandAnswer answer = await pipeline.Run(command, JsonSerializer.Serialize(new { text = "a", match = "regex" }));

        await Assert.That(Expect.Error(answer)).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "Parameter 'match' expects one of: contains, startsWith, endsWith, pattern.", "match"));
    }

    [Test, Property("Card", "TEST-UI-FILTER-PATTERN-BAD")]
    public async Task ABacktrackingPatternOverFiftyThousandCharactersReturnsWithinOneHundredMilliseconds()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        harness.Messages.Emit(MessageType.Info, "app", new string('a', 50_000) + "b");
        string json = JsonSerializer.Serialize(new { text = "(a+)+$", match = "pattern" });

        // The smallest of three rounds: the first round also pays for the start of the regex engine, and one round can
        // lose the
        // processor to another test; a backtracking engine would not end any round.
        long fastest = long.MaxValue;
        JsonCommandAnswer? answer = null;
        for (int round = 0; round < 3; round++)
        {
            Stopwatch watch = Stopwatch.StartNew();
            answer = await pipeline.Run("messages.list", json);
            fastest = Math.Min(fastest, watch.ElapsedMilliseconds);
        }

        await Assert.That(answer!.Ok).IsTrue();
        await Assert.That(answer.ResultJson).DoesNotContain("aaaa");
        await Assert.That(fastest).IsLessThan(100);
    }

    [Test]
    public async Task EachMatchModeFiltersTheAgentReadLikeTheMatcher()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _EmitNarrowingSeed(harness);
        harness.Messages.Emit(MessageType.Info, "app", "Port 5100 is taken; Sample Application uses 5101");

        CommandResult<ReadPage<MessageItem>> pattern = await pipeline.Run(MessageCommands.List,
            new MessageListParameters(Text: @"^port \d+", Match: "pattern"));
        CommandResult<ReadPage<MessageItem>> starts = await pipeline.Run(MessageCommands.List,
            new MessageListParameters(Text: "port", Match: "startsWith"));
        CommandResult<ReadPage<MessageItem>> ends = await pipeline.Run(MessageCommands.List, new MessageListParameters(
            Text: "5101", Match: "endsWith"));
        CommandResult<ReadPage<MessageItem>> contains = await pipeline.Run(MessageCommands.List,
            new MessageListParameters(Text: "^port"));
        CommandResult<ReadPage<MessageItem>> upper = await pipeline.Run(MessageCommands.List, new MessageListParameters(
            Text: "NOTE", Match: "Contains"));

        string[] port = ["Port 5100 is taken; Sample Application uses 5101"];
        await Assert.That(_Texts(pattern)).IsEquivalentTo(port, CollectionOrdering.Matching);
        await Assert.That(_Texts(starts)).IsEquivalentTo(port, CollectionOrdering.Matching);
        await Assert.That(_Texts(ends)).IsEquivalentTo(port, CollectionOrdering.Matching);
        await Assert.That(_Texts(contains)).IsEmpty();
        await Assert.That(_Texts(upper)).IsEquivalentTo(["Note"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ACursorBelongsToItsMatchMode()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _EmitNarrowingSeed(harness);

        CommandResult<ReadPage<MessageItem>> first = await pipeline.Run(MessageCommands.List, new MessageListParameters(
            PageSize: 1, Text: "disk"));
        string cursor = Expect.NotNull(first.Value!.Cursor);
        CommandResult<ReadPage<MessageItem>> explicitContains = await pipeline.Run(MessageCommands.List,
            new MessageListParameters(PageSize: 1, Cursor: cursor, Text: "disk", Match: "contains"));
        CommandResult<ReadPage<MessageItem>> pattern = await pipeline.Run(MessageCommands.List,
            new MessageListParameters(PageSize: 1, Cursor: cursor, Text: "disk", Match: "pattern"));

        await Assert.That(_Texts(explicitContains)).IsEquivalentTo(["Write failed"], CollectionOrdering.Matching);
        await Assert.That(pattern.Error.Parameter).IsEqualTo("cursor");
    }

    /// <summary>Throws <paramref name="exception"/> and returns it caught, so it carries the frames of this
    /// method.</summary>
    /// <typeparam name="T">The exception type.</typeparam>
    /// <param name="exception">A new exception.</param>
    /// <returns>The same exception with a stack trace.</returns>
    private static T _Thrown<T>(T exception)
        where T : Exception
    {
        try
        {
            throw exception;
        }
        catch (T caught)
        {
            return caught;
        }
    }
}
