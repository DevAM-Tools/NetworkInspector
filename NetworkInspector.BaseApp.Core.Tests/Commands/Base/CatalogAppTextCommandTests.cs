// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands.Base;

/// <summary>The catalog commands: describe, search bounds, and the log item's marks.</summary>
internal sealed class CatalogCommandTests
{
    [Test]
    public async Task DescribeUnknownIsNotFound()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());

        CommandResult<CommandDescriptor> known = await pipeline.Run(CatalogCommands.Describe, new CommandNameParameters(
            "app.status"));
        CommandResult<CommandDescriptor> unknown = await pipeline.Run(CatalogCommands.Describe,
            new CommandNameParameters("app.nothing"));

        await Assert.That(known.Value!.Name).IsEqualTo("app.status");
        await Assert.That(unknown.Error).IsEqualTo(new CommandError(CommandErrorCode.NotFound, "Unknown command 'app.nothing'.", "name"));
    }

    [Test]
    public async Task SearchMaxBelowOneRefusedAndAboveTheCatalogAnswersAll()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());

        CommandResult<CommandSearchResult> zero = await pipeline.Run(CatalogCommands.Search,
            new CommandSearchParameters("jobs", 0));
        CommandResult<CommandSearchResult> negative = await pipeline.Run(CatalogCommands.Search,
            new CommandSearchParameters("jobs", -1));
        CommandResult<CommandSearchResult> large = await pipeline.Run(CatalogCommands.Search,
            new CommandSearchParameters(string.Empty, 10_000));
        CommandResult<CommandSearchResult> two = await pipeline.Run(CatalogCommands.Search, new CommandSearchParameters(
            "jobs", 2));

        await Assert.That(zero.Error.Parameter).IsEqualTo("max");
        await Assert.That(negative.Error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(large.Value!.Commands.Count).IsEqualTo(pipeline.Catalog.All.Count);
        await Assert.That(two.Value!.Commands.Count).IsEqualTo(2);
    }

    [Test]
    public async Task CommandLogItemMarksTargetAndParameters()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _ = await pipeline.Run("sample.counter.add", "{\"amount\":2}");

        CommandResult<ReadPage<CommandLogItem>> log = await pipeline.Run(CatalogCommands.Log, new());

        await Assert.That(PipelineRuns.UntrustedMembers(typeof(CommandLogItem))).IsEquivalentTo(["ParametersJson", "Target"],
            CollectionOrdering.Matching);
        await Assert.That(log.Value!.Entries[0].Name).IsEqualTo("sample.counter.add");
        await Assert.That(log.Value.Entries[0].ParametersJson).IsEqualTo("{\"amount\":2}");
    }

    #region Narrowed log

    /// <summary>The origins of the seed: every read of the log in these tests runs from the command line, so a filter
    /// on these
    /// origins leaves the reads out.</summary>
    private static readonly CommandOrigin[] _SeedOrigins = [CommandOrigin.Ui, CommandOrigin.Rest, CommandOrigin.Mcp];

    /// <summary>Builds the pipeline and logs the seed, oldest first: an ok add from the window, a failed call from the
    /// window, a
    /// refused add over REST, a probe of an agent refused NotFound on <c>counter:1</c>, an add from the window refused
    /// on
    /// <c>counter:2</c>.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The pipeline.</returns>
    private static async Task<CommandPipeline> _SeededAsync(CoreHarness harness)
    {
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _ = await pipeline.Run("sample.counter.add", "{\"amount\":1}", CommandOrigin.Ui);
        _ = await pipeline.Run("sample.counter.fail", "{}", CommandOrigin.Ui);
        _ = await pipeline.Run("sample.counter.add", "{\"amount\":\"x\"}", CommandOrigin.Rest);
        _ = await pipeline.Run("test.order.probe", "{\"label\":\"disk\"}", CommandOrigin.Mcp, new CommandCallOptions("counter:1"));
        _ = await pipeline.Run("sample.counter.add", "{\"amount\":2}", CommandOrigin.Ui, new CommandCallOptions("counter:2"));
        return pipeline;
    }

    /// <summary>Reads the log from the command line and describes each entry as
    /// <c>{name} {origin} {outcome} {target}</c>,
    /// leaving out the reads of the log.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="parameters">The narrowing.</param>
    /// <returns>The entries, newest first.</returns>
    private static async Task<string[]> _LogAsync(CommandPipeline pipeline, CommandLogParameters parameters)
    {
        CommandResult<ReadPage<CommandLogItem>> read = await pipeline.RunAsync(CatalogCommands.Log, parameters,
            CommandOrigin.Cli, new(),
            CancellationToken.None);
        return [.. Expect.NotNull(read.Value).Entries.Where(static entry => entry.Name != "commands.log")
            .Select(static entry => Invariant($"{entry.Name} {entry.Origin} {entry.Outcome} {entry.Target}").TrimEnd())];
    }

    [Test]
    public async Task OriginsNarrowToAnyOfTheGivenOrigins()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = await _SeededAsync(harness);

        string[] all = await _LogAsync(pipeline, new(Origins: []));
        string[] rest = await _LogAsync(pipeline, new(Origins: [CommandOrigin.Rest]));
        string[] uiAndMcp = await _LogAsync(pipeline, new(Origins: [CommandOrigin.Ui, CommandOrigin.Mcp]));

        await Assert.That(all).IsEquivalentTo(["sample.counter.add Ui Refused counter:2", "test.order.probe Mcp Refused counter:1",
            "sample.counter.add Rest Refused", "sample.counter.fail Ui Failed", "sample.counter.add Ui Ok"], CollectionOrdering.Matching);
        await Assert.That(rest).IsEquivalentTo(["sample.counter.add Rest Refused"], CollectionOrdering.Matching);
        await Assert.That(uiAndMcp).IsEquivalentTo(["sample.counter.add Ui Refused counter:2", "test.order.probe Mcp Refused counter:1",
            "sample.counter.fail Ui Failed", "sample.counter.add Ui Ok"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task OutcomesAndInstanceNarrowAndCombineWithOrigins()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = await _SeededAsync(harness);

        string[] failed = await _LogAsync(pipeline, new(Outcomes: [CommandOutcome.Failed]));
        string[] okOrRefused = await _LogAsync(pipeline, new(_SeedOrigins, [CommandOutcome.Ok, CommandOutcome
            .Refused]));
        string[] uiRefused = await _LogAsync(pipeline, new([CommandOrigin.Ui], [CommandOutcome.Refused]));
        string[] counterOne = await _LogAsync(pipeline, new(Instance: "counter:1"));
        string[] counterTwo = await _LogAsync(pipeline, new(Instance: "counter:2"));

        await Assert.That(failed).IsEquivalentTo(["sample.counter.fail Ui Failed"], CollectionOrdering.Matching);
        await Assert.That(okOrRefused).IsEquivalentTo(["sample.counter.add Ui Refused counter:2", "test.order.probe Mcp Refused counter:1",
            "sample.counter.add Rest Refused", "sample.counter.add Ui Ok"], CollectionOrdering.Matching);
        await Assert.That(uiRefused).IsEquivalentTo(["sample.counter.add Ui Refused counter:2"], CollectionOrdering.Matching);
        await Assert.That(counterOne).IsEquivalentTo(["test.order.probe Mcp Refused counter:1"], CollectionOrdering.Matching);
        await Assert.That(counterTwo).IsEquivalentTo(["sample.counter.add Ui Refused counter:2"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("PROBE", "test.order.probe Mcp Refused counter:1")]
    [Arguments("counter:2", "sample.counter.add Ui Refused counter:2")]
    [Arguments("disk", "test.order.probe Mcp Refused counter:1")]
    [Arguments("notfound", "test.order.probe Mcp Refused counter:1")]
    public async Task TextNarrowsByNameTargetParametersAndErrorCode(string text, string expected)
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = await _SeededAsync(harness);

        string[] matched = await _LogAsync(pipeline, new(_SeedOrigins, Text: text));

        await Assert.That(matched).IsEquivalentTo([expected], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("TEST.order", "startsWith", "test.order.probe Mcp Refused counter:1")]
    [Arguments("FAIL", "endsWith", "sample.counter.fail Ui Failed")]
    [Arguments(@"^test\.\w+\.probe$", "pattern", "test.order.probe Mcp Refused counter:1")]
    public async Task MatchModesNarrowTheLog(string text, string match, string expected)
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = await _SeededAsync(harness);

        string[] matched = await _LogAsync(pipeline, new(_SeedOrigins, Text: text, Match: match));

        await Assert.That(matched).IsEquivalentTo([expected], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AnInvalidPatternOfTheLogIsRefusedNamingText()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = await _SeededAsync(harness);

        CommandResult<ReadPage<CommandLogItem>> lookaround = await pipeline.Run(CatalogCommands.Log,
            new CommandLogParameters(Text: "(?=a)", Match: "pattern"));

        await Assert.That(lookaround.Error).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "The pattern uses a construct this filter does not support (backreferences, lookarounds, atomic groups).", "text"));
    }

    [Test]
    public async Task ALogCursorBelongsToItsNarrowing()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = await _SeededAsync(harness);
        CommandResult<ReadPage<CommandLogItem>> first = await pipeline.Run(CatalogCommands.Log,
            new CommandLogParameters([CommandOrigin.Ui], PageSize: 1));
        string cursor = Expect.NotNull(first.Value!.Cursor);

        CommandResult<ReadPage<CommandLogItem>> same = await pipeline.Run(CatalogCommands.Log,
            new CommandLogParameters([CommandOrigin.Ui], PageSize: 1, Cursor: cursor));
        CommandResult<ReadPage<CommandLogItem>> other = await pipeline.Run(CatalogCommands.Log,
            new CommandLogParameters([CommandOrigin.Rest], PageSize: 1, Cursor: cursor));
        CommandResult<ReadPage<CommandLogItem>> unnarrowed = await pipeline.Run(CatalogCommands.Log,
            new CommandLogParameters(PageSize: 1, Cursor: cursor));

        await Assert.That(first.Value.Entries.Single().Target).IsEqualTo("counter:2");
        await Assert.That(same.Value!.Entries.Single().Name).IsEqualTo("sample.counter.fail");
        await Assert.That(other.Error.Parameter).IsEqualTo("cursor");
        await Assert.That(unnarrowed.Error.Parameter).IsEqualTo("cursor");
    }

    [Test]
    public async Task AMalformedInstanceOfTheLogIsRefusedNamingTheForm()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());

        JsonCommandAnswer refused = await pipeline.Run("commands.log", "{\"instance\":\"counter 1\"}");

        await Assert.That(Expect.Error(refused)).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "The instance 'counter 1' is not of the form kind:instance.", "instance"));
    }

    [Test]
    [Arguments("jobs.list", "{\"states\":[\"nope\"]}", "states", "a list of: pending, running, completed, cancelled, failed")]
    [Arguments("commands.log", "{\"origins\":[\"nope\"]}", "origins", "a list of: ui, rest, mcp, cli, plugin, replay")]
    [Arguments("commands.log", "{\"outcomes\":[\"done\"]}", "outcomes", "a list of: ok, refused, failed, cancelled")]
    [Arguments("messages.list", "{\"types\":[\"fatal\"]}", "types", "a list of: error, warning, info")]
    public async Task AnUnknownFacetValueIsRefusedNamingTheAllowedValues(string command, string json, string parameter,
        string expects)
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());

        JsonCommandAnswer refused = await pipeline.Run(command, json);

        await Assert.That(Expect.Error(refused)).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            Invariant($"Parameter '{parameter}' expects {expects}."), parameter));
    }

    #endregion

    #region Shortened mark

    [Test]
    public async Task TheLogMarksParametersCutAtTheEntrySize()
    {
        await using CoreHarness harness = new();
        harness.SetLimit(BaseAppLimits.CommandsLogEntrySize, "4 KiB");
        CommandPipeline pipeline = harness.BuildWithBase(new());

        // The compact log text is {"user":"…","password":"***"}: 28 bytes around the user name.
        foreach (int size in (int[])[4_096, 4_097, 10_240])
        {
            JsonCommandAnswer login = await pipeline.Run("test.app.login",
                JsonSerializer.Serialize(new { user = new string('a', size - 28), password = "x" }));
            await Assert.That(login.Ok).IsTrue();
        }

        JsonCommandAnswer read = await pipeline.Run("commands.log", "{\"pageSize\":3}");
        using JsonDocument page = JsonDocument.Parse(Expect.NotNull(read.ResultJson));
        (bool Shortened, long Bytes, int Length)[] marks = [.. page.RootElement.GetProperty("entries").EnumerateArray().Select(
            static entry =>
            (entry.GetProperty("parametersShortened").GetBoolean(), entry.GetProperty("parametersBytes").GetInt64(),
                Encoding.UTF8.GetByteCount(entry.GetProperty("parametersJson").GetString()!)))];

        // Newest first: 10 KiB and 4,097 bytes cut, 4,096 bytes whole.
        await Assert.That(marks[0].Shortened).IsTrue();
        await Assert.That(marks[0].Bytes).IsEqualTo(10_240);
        await Assert.That(marks[1].Shortened).IsTrue();
        await Assert.That(marks[1].Bytes).IsEqualTo(4_097);
        await Assert.That(marks[2]).IsEqualTo((false, 4_096L, 4_096));
    }

    #endregion
}

/// <summary>The application status: counts, jobs, fields, and a throwing field.</summary>
internal sealed class AppCommandTests
{
    [Test]
    public async Task StatusHasCountsJobsAndFields()
    {
        await using CoreHarness harness = new();
        harness.Status.AddField("app.answer", static () => 42, "Test Owner");
        CommandPipeline pipeline = harness.BuildWithBase(new());
        harness.Messages.Emit(MessageType.Error, "a", "one");
        using SemaphoreSlim gate = new(0);
        _ = harness.Jobs.TryStart(new JobRequest("Import", "Waits.", "test", "Test Owner"), async _ => await gate.WaitAsync(CancellationToken
            .None),
            out JobHandle? job, out _);

        CommandResult<AppStatus> status = await pipeline.Run(AppCommands.Status);
        gate.Release();
        await Expect.NotNull(job).Completion.WaitAsync(TimeSpan.FromSeconds(30));

        AppStatus value = status.Value!;
        await Assert.That(value.Name).IsEqualTo("Harness.App");
        await Assert.That(value.Version).IsEqualTo("1.2.3");
        await Assert.That(value.Messages.Errors).IsEqualTo(1);
        await Assert.That(value.JobsRunning).IsEqualTo(1);
        await Assert.That(value.Fields.Single().Value!.Value.GetInt32()).IsEqualTo(42);
    }

    [Test]
    public async Task ThrowingFieldGivesProblemAndOneError()
    {
        await using CoreHarness harness = new();
        harness.Status.AddField<int>("app.broken", static () => throw new InvalidOperationException("boom"), "Test Owner");
        CommandPipeline pipeline = harness.BuildWithBase(new());

        CommandResult<AppStatus> first = await pipeline.Run(AppCommands.Status);
        CommandResult<AppStatus> second = await pipeline.Run(AppCommands.Status);

        StatusField field = second.Value!.Fields.Single();
        await Assert.That(first.IsOk).IsTrue();
        await Assert.That(field.Value).IsNull();
        await Assert.That(field.Problem).IsEqualTo("The status field app.broken could not be read.");
        MessageEntry error = harness.Messages.Read().Single();
        await Assert.That(error.Source).IsEqualTo("Test Owner");
    }

    [Test]
    public async Task StatusCarriesMessageDroppedCount()
    {
        await using CoreHarness harness = new();
        harness.SetLimit(BaseAppLimits.MessagesEntries, "10");
        CommandPipeline pipeline = harness.BuildWithBase(new());
        for (int index = 0; index < 15; index++)
        {
            harness.Messages.Emit(MessageType.Info, "a", Invariant($"m {index}"));
        }

        JsonCommandAnswer status = await pipeline.Run("app.status");

        await Assert.That(status.ResultJson).Contains("\"removed\":");
        await Assert.That(JsonDocument.Parse(status.ResultJson!).RootElement.GetProperty("messages").GetProperty("removed").GetInt64())
            .IsGreaterThan(0);
    }
}

/// <summary>The text commands.</summary>
internal sealed class TextCommandTests
{
    [Test]
    public async Task CoverageOfUnknownLanguageListsCodes()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());

        CommandResult<TextCoverageResult> unknown = await pipeline.Run(TextCommands.Coverage,
            new TextCoverageParameters("fr"));
        CommandResult<TextCoverageResult> german = await pipeline.Run(TextCommands.Coverage, new TextCoverageParameters(
            "de"));
        CommandResult<TextLanguagesResult> languages = await pipeline.Run(TextCommands.Languages);

        await Assert.That(unknown.Error).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "Unknown language 'fr'; the languages are: en, de.", "language"));
        await Assert.That(german.IsOk).IsTrue();
        await Assert.That(languages.Value!.Languages.Select(static language => language.Code).ToArray()).IsEquivalentTo(
            ["en", "de"], CollectionOrdering.Matching);
    }
}
