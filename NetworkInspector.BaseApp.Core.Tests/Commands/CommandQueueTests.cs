// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The serial queues: one per target instance, the queue limit, re-entrancy, ended targets, and
/// shutdown.</summary>
internal sealed class CommandQueueTests
{
    #region Helpers

    /// <summary>The empty parameters.</summary>
    private static readonly NoParameters _None = new();

    /// <summary>The default call options.</summary>
    private static readonly CommandCallOptions _Default = new();

    /// <summary>A wait long enough for a slow machine, short enough to end a broken test.</summary>
    private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(30);

    /// <summary>A pipeline with the base fixture commands and the given counter targets.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="commands">The fixture commands.</param>
    /// <param name="targets">The instances of kind counter.</param>
    /// <returns>The pipeline.</returns>
    private static CommandPipeline _Pipeline(CoreHarness harness, TestCommands commands, params string[] targets)
    {
        commands.RegisterBase(harness.Commands);
        CommandPipeline pipeline = harness.BuildPipeline();
        foreach (string target in targets)
        {
            _ = harness.Targets.TryAdd(new TargetInstanceId("counter", target), out _);
        }

        return pipeline;
    }

    /// <summary>Submits the slow command for one target and step.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="target">The target text.</param>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The pending answer.</returns>
    private static Task<JsonCommandAnswer> _Slow(CommandPipeline pipeline, string target, int step,
        CancellationToken cancellationToken = default) =>
        pipeline.RunJsonAsync("test.counter.slow", Encoding.UTF8.GetBytes(Invariant($"{{\"step\":{step}}}")), CommandOrigin.Mcp,
            new CommandCallOptions(target), cancellationToken).AsTask();

    /// <summary>Waits until a slow command started.</summary>
    /// <param name="commands">The fixture commands.</param>
    /// <returns>A task that completes at the start.</returns>
    private static async Task _Started(TestCommands commands)
    {
        if (!await commands.SlowStarted.WaitAsync(_Wait))
        {
            throw new TimeoutException("The slow command did not start.");
        }
    }

    #endregion

    #region Cancel while queued

    [Test]
    public async Task ACallerCancelledWhileQueuedIsAnsweredAtOnceAndItsCommandNeverRuns()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands, "1");
        using CancellationTokenSource giveUp = new();

        Task<JsonCommandAnswer> holding = _Slow(pipeline, "counter:1", 1);
        await _Started(commands);
        Task<JsonCommandAnswer> queued = _Slow(pipeline, "counter:1", 2, giveUp.Token);
        await giveUp.CancelAsync();
        JsonCommandAnswer queuedAnswer = await queued.WaitAsync(_Wait);
        bool holdingStillRuns = !holding.IsCompleted;
        commands.ReleaseSlow(1);
        _ = await holding.WaitAsync(_Wait);
        Task<JsonCommandAnswer> next = _Slow(pipeline, "counter:1", 3);
        await _Started(commands);
        commands.ReleaseSlow(3);
        _ = await next.WaitAsync(_Wait);

        await Assert.That(holdingStillRuns).IsTrue();
        await Assert.That(Expect.Error(queuedAnswer).Code).IsEqualTo(CommandErrorCode.Cancelled);
        await Assert.That(Expect.Error(queuedAnswer).Message).IsEqualTo("test.counter.slow was cancelled before it ran.");
        await Assert.That(commands.Order.Contains("start counter:1 2")).IsFalse();
        await Assert.That(pipeline.Log.Read().Count(static entry => entry.Sequence == 2)).IsEqualTo(1);
    }

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-CMD-TARGETS")]
    public async Task TargetsRunSeriallyPerInstanceAndInParallelAcross()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands, "1", "2");

        // Two calls for counter:1, one for counter:2: counter:2 runs and ends while the first counter:1 call holds its
        // gate.
        Task<JsonCommandAnswer> first = _Slow(pipeline, "counter:1", 1);
        await _Started(commands);
        Task<JsonCommandAnswer> second = _Slow(pipeline, "counter:1", 2);
        Task<JsonCommandAnswer> other = _Slow(pipeline, "counter:2", 3);
        await _Started(commands);
        commands.ReleaseSlow(3);
        JsonCommandAnswer otherAnswer = await other.WaitAsync(_Wait);
        bool firstStillRuns = !first.IsCompleted;
        commands.ReleaseSlow(1);
        _ = await first.WaitAsync(_Wait);
        await _Started(commands);
        commands.ReleaseSlow(2);
        _ = await second.WaitAsync(_Wait);

        await Assert.That(otherAnswer.Ok).IsTrue();
        await Assert.That(firstStillRuns).IsTrue();
        string[] counterOne = [.. commands.Order.Where(static line => line.Contains("counter:1", StringComparison.Ordinal))];
        await Assert.That(counterOne).IsEquivalentTo(["start counter:1 1", "end counter:1 1", "start counter:1 2", "end counter:1 2"],
            CollectionOrdering.Matching);

        // An ended target: the queued call and a new call both answer NotFound.
        Task<JsonCommandAnswer> holding = _Slow(pipeline, "counter:2", 4);
        await _Started(commands);
        Task<JsonCommandAnswer> queued = _Slow(pipeline, "counter:2", 5);
        bool removed = harness.Targets.Remove(new TargetInstanceId("counter", "2"));
        JsonCommandAnswer queuedAnswer = await queued.WaitAsync(_Wait);
        JsonCommandAnswer newAnswer = await _Slow(pipeline, "counter:2", 6).WaitAsync(_Wait);
        commands.ReleaseSlow(4);
        _ = await holding.WaitAsync(_Wait);

        await Assert.That(removed).IsTrue();
        await Assert.That(Expect.Error(queuedAnswer).Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(Expect.Error(newAnswer).Code).IsEqualTo(CommandErrorCode.NotFound);
    }

    [Test, Property("Card", "TEST-CMD-LIMIT-QUEUE")]
    [Category("Slow")] // Slow by design: 3,000 queued commands.
    public async Task QueueLimitAtOverAndOff()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands, "1");
        Task<JsonCommandAnswer> blocking = _Slow(pipeline, "counter:1", 0);
        await _Started(commands);

        // At the default 1,000 waiting commands the next one is refused with the hit sentence.
        List<Task<JsonCommandAnswer>> accepted = [.. Enumerable.Range(0, 1_000).Select(_ => _Slow(pipeline, "counter:1", 0))];
        JsonCommandAnswer over = await _Slow(pipeline, "counter:1", 0).WaitAsync(_Wait);

        await Assert.That(accepted.All(static task => !task.IsCompleted)).IsTrue();
        await Assert.That(Expect.Error(over).Code).IsEqualTo(CommandErrorCode.LimitExceeded);
        await Assert.That(Expect.Error(over).Message).Contains("The queue counter:1 holds 1000 waiting commands");
        await Assert.That(Expect.Error(over).Message).Contains("Limit: 1000 (setting commands.queuePerTarget)");

        // Off: 2,000 more are accepted, and all run after the gate opens.
        harness.SetLimit(BaseAppLimits.CommandsQueuePerTarget, "off");
        accepted.AddRange(Enumerable.Range(0, 2_000).Select(_ => _Slow(pipeline, "counter:1", 0)));
        commands.ReleaseSlow(0);
        JsonCommandAnswer[] answers = await Task.WhenAll(accepted).WaitAsync(TimeSpan.FromMinutes(2));
        _ = await blocking.WaitAsync(_Wait);

        await Assert.That(answers.Length).IsEqualTo(3_000);
        await Assert.That(answers.All(static answer => answer.Ok)).IsTrue();
    }

    #endregion

    #region Re-entrancy, ended queues, cancel

    [Test]
    public async Task ReentrantSubmitIsRefused()
    {
        await using CoreHarness harness = new();
        CommandPipeline? pipeline = null;
        CommandDefinition<NoParameters, Done> outer = new("test.reentry.outer", "Runs a change on its own queue.", CommandKind.Change);
        CommandError inner = default;
        harness.Commands.Add(outer, async (_, _) =>
        {
            CommandResult<CounterValue> nested = await Expect.NotNull(pipeline).RunAsync(TestCommands.Add,
                new CounterAddParameters(1), CommandOrigin.Ui,
                _Default, CancellationToken.None);
            inner = nested.Error;
            return CommandResult.Ok<Done>(new());
        }, "Test Owner");
        pipeline = _Pipeline(harness, new());

        CommandResult<Done> result = await pipeline.RunAsync(outer, _None, CommandOrigin.Ui, _Default, CancellationToken
            .None);

        await Assert.That(result.IsOk).IsTrue();
        await Assert.That(inner.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(inner.Message).IsEqualTo("sample.counter.add cannot run while test.reentry.outer runs on the queue app: it would wait for itself.");
    }

    [Test]
    public async Task ChainABAIsRefused()
    {
        await using CoreHarness harness = new();
        CommandPipeline? pipeline = null;
        CommandDefinition<NoParameters, Done> a = new("test.chain.a", "Starts the chain on the queue app.", CommandKind.Change);
        CommandDefinition<NoParameters, Done> b = new("test.chain.b", "Runs on counter:1 and calls back.", CommandKind.Change, targetKind: "counter");
        CommandError back = default;
        harness.Commands.Add(a, async (parameters, context) =>
        {
            if (context.Origin == CommandOrigin.Ui)
            {
                _ = await Expect.NotNull(pipeline).RunAsync(b, _None, CommandOrigin.Plugin, new CommandCallOptions("counter:1"),
                    CancellationToken.None);
            }

            return CommandResult.Ok<Done>(new());
        }, "Test Owner");
        harness.Commands.Add(b, async (_, _) =>
        {
            back = (await Expect.NotNull(pipeline).RunAsync(a, _None, CommandOrigin.Plugin, _Default, CancellationToken
                .None)).Error;
            return CommandResult.Ok<Done>(new());
        }, "Test Owner");
        pipeline = _Pipeline(harness, new(), "1");

        CommandResult<Done> result = await pipeline.RunAsync(a, _None, CommandOrigin.Ui, _Default, CancellationToken
            .None);

        await Assert.That(result.IsOk).IsTrue();
        await Assert.That(back.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(back.Message).Contains("runs on the queue app");
    }

    [Test]
    public async Task RemovedTargetAnswersQueued()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands, "1");
        Task<JsonCommandAnswer> running = _Slow(pipeline, "counter:1", 11);
        await _Started(commands);
        Task<JsonCommandAnswer> queued = _Slow(pipeline, "counter:1", 12);

        _ = harness.Targets.Remove(new TargetInstanceId("counter", "1"));
        JsonCommandAnswer queuedAnswer = await queued.WaitAsync(_Wait);
        bool runningStillRuns = !running.IsCompleted;
        commands.ReleaseSlow(11);
        JsonCommandAnswer runningAnswer = await running.WaitAsync(_Wait);

        // The queued call is answered at the removal, not after the running one; the running one finishes normally.
        await Assert.That(Expect.Error(queuedAnswer)).IsEqualTo(new CommandError(CommandErrorCode.NotFound, "Target counter:1 has ended.", "target"));
        await Assert.That(runningStillRuns).IsTrue();
        await Assert.That(runningAnswer.Ok).IsTrue();
        await Assert.That(pipeline.WaitingOn("counter:1")).IsEqualTo(0);
    }

    [Test]
    public async Task RacingFirstSubmitsShareOneQueue()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands, "1");
        commands.ReleaseSlow(15);

        // Sixteen threads submit the first commands of counter:1 at once; one queue must win, so the runs never
        // overlap.
        using Barrier start = new(16);
        Task<JsonCommandAnswer>[] runs = [.. Enumerable.Range(0, 16).Select(_ => Task.Run(() =>
        {
            start.SignalAndWait();
            return _Slow(pipeline, "counter:1", 15);
        }))];
        JsonCommandAnswer[] answers = await Task.WhenAll(runs).WaitAsync(_Wait);

        await Assert.That(answers.All(static answer => answer.Ok)).IsTrue();
        string[] order = commands.Order;
        await Assert.That(order.Length).IsEqualTo(32);
        await Assert.That(order.Where((line, index) => !line.StartsWith(index % 2 == 0
            ? "start"
            : "end", StringComparison.Ordinal)).Count())
            .IsEqualTo(0);
    }

    [Test]
    public async Task RemovalRacingShutdownAnswersEveryQueuedCommandWithOneReason()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands, "1");
        Task<JsonCommandAnswer> running = _Slow(pipeline, "counter:1", 13);
        await _Started(commands);
        Task<JsonCommandAnswer>[] queued = [.. Enumerable.Range(0, 50).Select(_ => _Slow(pipeline, "counter:1", 14))];

        using Barrier start = new(2);
        Task remove = Task.Run(() =>
        {
            start.SignalAndWait();
            _ = harness.Targets.Remove(new TargetInstanceId("counter", "1"));
        });
        Task shutdown = Task.Run(() =>
        {
            start.SignalAndWait();
            pipeline.CompleteAll();
        });
        await Task.WhenAll(remove, shutdown).WaitAsync(_Wait);
        JsonCommandAnswer[] answers = await Task.WhenAll(queued).WaitAsync(_Wait);
        commands.ReleaseSlow(13);
        _ = await running.WaitAsync(_Wait);

        // Either reason may win the race, but one wins for every queued command.
        await Assert.That(answers.Select(static answer => Expect.Error(answer).Message).Distinct().Count()).IsEqualTo(
            1);
    }

    [Test]
    public async Task CompleteAllAnswersShuttingDown()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands, "1");
        Task<JsonCommandAnswer> running = _Slow(pipeline, "counter:1", 7);
        await _Started(commands);
        Task<JsonCommandAnswer> queued = _Slow(pipeline, "counter:1", 8);

        pipeline.CompleteAll();
        JsonCommandAnswer queuedAnswer = await queued.WaitAsync(_Wait);
        commands.ReleaseSlow(7);
        JsonCommandAnswer runningAnswer = await running.WaitAsync(_Wait);

        await Assert.That(Expect.Error(queuedAnswer).Message).IsEqualTo("The application is shutting down; the command did not run.");
        await Assert.That(runningAnswer.Ok).IsTrue();
    }

    [Test]
    public async Task CancelledBeforeRunIsLogged()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands, "1");
        Task<JsonCommandAnswer> running = _Slow(pipeline, "counter:1", 9);
        await _Started(commands);
        using CancellationTokenSource cancel = new();
        Task<JsonCommandAnswer> queued = _Slow(pipeline, "counter:1", 10, cancel.Token);

        await cancel.CancelAsync();
        commands.ReleaseSlow(9);
        _ = await running.WaitAsync(_Wait);
        JsonCommandAnswer answer = await queued.WaitAsync(_Wait);

        await Assert.That(Expect.Error(answer).Code).IsEqualTo(CommandErrorCode.Cancelled);
        await Assert.That(Expect.Error(answer).Message).IsEqualTo("test.counter.slow was cancelled before it ran.");
        await Assert.That(pipeline.Log.Read()[0].Outcome).IsEqualTo(CommandOutcome.Cancelled);
    }

    #endregion
}
