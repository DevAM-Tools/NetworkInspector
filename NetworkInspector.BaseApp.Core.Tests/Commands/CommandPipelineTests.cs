// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The order of checks of the pipeline, contained handler failures, and the answers of each check.</summary>
internal sealed class CommandPipelineTests
{
    #region Helpers

    /// <summary>The empty parameters.</summary>
    private static readonly NoParameters _None = new();

    /// <summary>The default call options.</summary>
    private static readonly CommandCallOptions _Default = new();

    /// <summary>Parameters that add one.</summary>
    private static readonly CounterAddParameters _One = new(1);

    /// <summary>A harness with the base fixture commands and the pipeline, with the targets counter:1 and
    /// counter:2.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="commands">The fixture commands.</param>
    /// <returns>The pipeline.</returns>
    private static CommandPipeline _Pipeline(CoreHarness harness, TestCommands commands)
    {
        commands.RegisterBase(harness.Commands);
        CommandPipeline pipeline = harness.BuildPipeline();
        _ = harness.Targets.TryAdd(new TargetInstanceId("counter", "1"), out _);
        return pipeline;
    }

    /// <summary>Runs a command from JSON with default options.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="name">The command name.</param>
    /// <param name="json">The parameters.</param>
    /// <param name="origin">The origin.</param>
    /// <param name="options">The options, or null for none.</param>
    /// <returns>The answer.</returns>
    private static ValueTask<JsonCommandAnswer> _Json(CommandPipeline pipeline, string name, string json,
        CommandOrigin origin = CommandOrigin.Mcp,
        CommandCallOptions? options = null) =>
        pipeline.RunJsonAsync(name, Encoding.UTF8.GetBytes(json), origin, options ?? new CommandCallOptions(),
            CancellationToken.None);

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-BASE-FAULT-HANDLERS")]
    public async Task ThrowingHandlerFailsContainedAndNamesOwner()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        CommandResult<Done> result = await pipeline.RunAsync(TestCommands.Fail, _None, CommandOrigin.Rest, _Default,
            CancellationToken.None);

        await Assert.That(result.IsOk).IsFalse();
        await Assert.That(result.Error.Code).IsEqualTo(CommandErrorCode.Failed);
        await Assert.That(result.Error.Message).IsEqualTo("sample.counter.fail failed: see the Messages page");
        MessageEntry error = harness.Messages.Read().Single();
        await Assert.That(error.Type).IsEqualTo(MessageType.Error);
        await Assert.That(error.Source).IsEqualTo("Test Owner");
        await Assert.That(error.Text).IsEqualTo("sample.counter.fail failed: boom");

        // The job manager runs every Changed handler, whatever the first one throws.
        JobManager jobs = new(TimeProvider.System, TestLimits.Live(JobsLimits.EndedKept));
        int second = 0;
        int failed = 0;
        jobs.Changed += static (_, _) => throw new InvalidOperationException("handler boom");
        jobs.Changed += (_, _) => Interlocked.Increment(ref second);
        jobs.HandlerFailed += (_, _) => Interlocked.Increment(ref failed);
        _ = jobs.TryStart(new JobRequest("Job", "A test job.", "test", "Test Owner"), static _ => ValueTask.CompletedTask, out JobHandle? job,
            out _);
        await Expect.NotNull(job).Completion;
        await Assert.That(Volatile.Read(ref second)).IsGreaterThanOrEqualTo(1);
        await Assert.That(Volatile.Read(ref failed)).IsEqualTo(Volatile.Read(ref second));
    }

    [Test, Property("Card", "TEST-CMD-PIPELINE-ORDER")]
    public async Task FirstFailingCheckAnswersInOrder()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());
        harness.Gate.Set(false);
        CommandCallOptions unknownTarget = new(Target: "counter:9");

        JsonCommandAnswer unknown = await _Json(pipeline, "test.order.missing", "{\"bogus\":1}", CommandOrigin.Rest, unknownTarget);
        JsonCommandAnswer denied = await _Json(pipeline, "test.order.probe", "{\"bogus\":1}", CommandOrigin.Rest, unknownTarget);
        JsonCommandAnswer gated = await _Json(pipeline, "test.order.probe", "{\"bogus\":1}", CommandOrigin.Mcp, unknownTarget);
        harness.Gate.Set(true);
        JsonCommandAnswer parameters = await _Json(pipeline, "test.order.probe", "{}", CommandOrigin.Mcp, unknownTarget);
        JsonCommandAnswer target = await _Json(pipeline, "test.order.probe", "{\"label\":\"x\"}", CommandOrigin.Mcp, unknownTarget);

        await Assert.That(Expect.Error(unknown).Code).IsEqualTo(CommandErrorCode.UnknownCommand);
        await Assert.That(Expect.Error(denied).Code).IsEqualTo(CommandErrorCode.NotAllowed);
        await Assert.That(Expect.Error(gated).Code).IsEqualTo(CommandErrorCode.LicenseNotAccepted);
        await Assert.That(Expect.Error(parameters).Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(Expect.Error(parameters).Parameter).IsEqualTo("label");
        await Assert.That(Expect.Error(target).Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(Expect.Error(target).Message).IsEqualTo("Target counter:9 does not exist.");
    }

    #endregion

    #region Answers of each check

    [Test]
    public async Task OriginDeniedNamesHint()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        JsonCommandAnswer answer = await _Json(pipeline, "test.order.probe", "{\"label\":\"x\"}", CommandOrigin.Rest, new CommandCallOptions("counter:1"));

        await Assert.That(Expect.Error(answer).Message).IsEqualTo("test.order.probe is not allowed from origin rest: it can only be done in the application window.");
    }

    [Test]
    public async Task DestructiveNeedsConfirmFromAgents()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        JsonCommandAnswer refused = await _Json(pipeline, "test.items.clean", "{}");
        JsonCommandAnswer confirmed = await _Json(pipeline, "test.items.clean", "{}", options: new CommandCallOptions(Confirm: true));
        JsonCommandAnswer dryRun = await _Json(pipeline, "test.items.clean", "{}", options: new CommandCallOptions(DryRun: true));

        await Assert.That(Expect.Error(refused).Parameter).IsEqualTo("confirm");
        await Assert.That(Expect.Error(refused).Message).IsEqualTo(
            "test.items.clean removes data: repeat it with confirm true, or with dryRun true to see what it would do.");
        await Assert.That(confirmed.Ok).IsTrue();
        await Assert.That(dryRun.Ok).IsTrue();
    }

    [Test]
    public async Task UiOriginNeedsNoConfirm()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        JsonCommandAnswer answer = await _Json(pipeline, "test.items.clean", "{}", CommandOrigin.Ui);

        await Assert.That(answer.Ok).IsTrue();
    }

    [Test]
    public async Task NeedsRunningApplicationRefusedInToolMode()
    {
        await using CoreHarness harness = new(StartMode.Tool);
        CommandPipeline pipeline = _Pipeline(harness, new());

        JsonCommandAnswer answer = await _Json(pipeline, "test.app.attach", "{}");

        await Assert.That(Expect.Error(answer).Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(Expect.Error(answer).Message).IsEqualTo("test.app.attach needs a running Harness App; start it and repeat the command there (attach).");
    }

    [Test]
    public async Task DryRunWithoutSupportRefused()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        JsonCommandAnswer answer = await _Json(pipeline, "sample.counter.add", "{\"amount\":1}", options: new CommandCallOptions(DryRun: true));

        await Assert.That(Expect.Error(answer).Parameter).IsEqualTo("dryRun");
        await Assert.That(Expect.Error(answer).Message).IsEqualTo("sample.counter.add offers no dry run.");
    }

    [Test]
    public async Task ReadRunsInline()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands);
        _ = await _Json(pipeline, "sample.counter.add", "{\"amount\":5}");

        JsonCommandAnswer read = await _Json(pipeline, "sample.counter.read", "{}");

        await Assert.That(read.ResultJson).IsEqualTo("{\"value\":5}");
        await Assert.That(pipeline.WaitingOn(CommandPipeline.AppQueue)).IsEqualTo(0);
    }

    [Test]
    public async Task DefaultResultIsFailed()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        JsonCommandAnswer answer = await _Json(pipeline, "test.app.silent", "{}");

        await Assert.That(Expect.Error(answer).Code).IsEqualTo(CommandErrorCode.Failed);
        await Assert.That(Expect.Error(answer).Message).IsEqualTo("test.app.silent returned no answer.");
        await Assert.That(harness.Messages.Read().Single().Source).IsEqualTo("Test Owner");
    }

    [Test]
    public async Task TypedCallOfAForeignDefinitionIsUnknown()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());
        CommandDefinition<CounterAddParameters, CounterValue> foreign = new("sample.counter.add", "The same name, another object.", CommandKind.Change);

        CommandResult<CounterValue> answer = await pipeline.RunAsync(foreign, _One, CommandOrigin.Ui, _Default,
            CancellationToken.None);

        await Assert.That(answer.Error.Code).IsEqualTo(CommandErrorCode.UnknownCommand);
    }

    [Test]
    public async Task OversizedParametersAreRefusedBeforeParsing()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());
        harness.SetLimit(BaseAppLimits.CommandsParametersSize, "1 KiB");
        string body = "{\"amount\":1,\"pad\":\"" + new string('x', 2_000) + "\"}";

        JsonCommandAnswer answer = await _Json(pipeline, "sample.counter.add", body);

        await Assert.That(Expect.Error(answer).Code).IsEqualTo(CommandErrorCode.LimitExceeded);
        await Assert.That(Expect.Error(answer).Message).Contains("(setting commands.parametersSize)");
        await Assert.That(pipeline.Log.Read()[0].ParametersJson).StartsWith("\"(not read: ");
    }

    [Test]
    public async Task AnEarlyRefusalDoesNotParseABodyAboveTheParametersSize()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());
        harness.SetLimit(BaseAppLimits.CommandsParametersSize, "1 KiB");
        harness.Gate.Set(false);
        string large = "{\"amount\":1,\"pad\":\"" + new string('x', 2_000) + "\"}";

        JsonCommandAnswer refusedLarge = await _Json(pipeline, "sample.counter.add", large);
        JsonCommandAnswer refusedSmall = await _Json(pipeline, "sample.counter.add", "{\"amount\":1}");

        await Assert.That(Expect.Error(refusedLarge).Code).IsEqualTo(CommandErrorCode.LicenseNotAccepted);
        await Assert.That(Expect.Error(refusedSmall).Code).IsEqualTo(CommandErrorCode.LicenseNotAccepted);
        IReadOnlyList<CommandLogEntry> log = pipeline.Log.Read();
        await Assert.That(log.Single(static entry => entry.Sequence == 1).ParametersJson).StartsWith("\"(not read: ");
        await Assert.That(log.Single(static entry => entry.Sequence == 2).ParametersJson).IsEqualTo("{\"amount\":1}");
    }

    [Test]
    public async Task EveryAnswerIsLoggedWithItsOutcome()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        _ = await _Json(pipeline, "sample.counter.add", "{\"amount\":1}");
        _ = await _Json(pipeline, "sample.counter.fail", "{}");
        _ = await _Json(pipeline, "nope.nothing", "{}");

        CommandLogEntry[] entries = [.. pipeline.Log.Read()];
        await Assert.That(entries.Select(static entry => entry.Outcome).ToArray()).IsEquivalentTo(
            [CommandOutcome.Refused, CommandOutcome.Failed, CommandOutcome.Ok], CollectionOrdering.Matching);
        await Assert.That(entries[2].ParametersJson).IsEqualTo("{\"amount\":1}");
        await Assert.That(entries[0].ParametersJson).IsEqualTo("null");
        await Assert.That(entries[0].Error).IsEqualTo(CommandErrorCode.UnknownCommand);
    }

    [Test]
    public async Task CompleteAllRefusesNewCommands()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        pipeline.CompleteAll();
        JsonCommandAnswer answer = await _Json(pipeline, "sample.counter.add", "{\"amount\":1}");

        await Assert.That(Expect.Error(answer).Message).IsEqualTo("The application is shutting down; the command did not run.");
    }

    #endregion
}
