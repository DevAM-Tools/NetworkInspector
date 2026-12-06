// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.PluginHosting;

/// <summary>Plugin-owned commands run through the pipeline: thrown, hung, blocked, disabled, and the queue goes
/// on.</summary>
internal sealed class PluginCommandContainmentTests
{
    #region Helpers

    /// <summary>The default call options.</summary>
    private static readonly CommandCallOptions _Default = new();

    /// <summary>A pipeline with the base and the plugin fixture commands.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="commands">The fixture commands.</param>
    /// <returns>The pipeline.</returns>
    private static CommandPipeline _Pipeline(CoreHarness harness, TestCommands commands)
    {
        commands.RegisterBase(harness.Commands);
        commands.RegisterPlugin(harness.Commands);
        return harness.BuildPipeline();
    }

    /// <summary>Runs a command from JSON.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="name">The command name.</param>
    /// <param name="json">The parameters.</param>
    /// <returns>The pending answer.</returns>
    private static Task<JsonCommandAnswer> _Run(CommandPipeline pipeline, string name, string json = "{}") =>
        pipeline.RunJsonAsync(name, Encoding.UTF8.GetBytes(json), CommandOrigin.Mcp, _Default, CancellationToken.None)
            .AsTask();

    #endregion

    #region Thrown

    [Test]
    public async Task ThrowingHandlerAnswersFailedAndReportsOnePerContributor()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        JsonCommandAnswer first = await _Run(pipeline, "test.plugin.fail");
        JsonCommandAnswer second = await _Run(pipeline, "test.plugin.fail");

        await Assert.That(Expect.Error(first)).IsEqualTo(new CommandError(CommandErrorCode.Failed, "test.plugin.fail failed: see the Messages page"));
        await Assert.That(Expect.Error(second).Code).IsEqualTo(CommandErrorCode.Failed);
        MessageEntry error = harness.Messages.Read().Single();
        await Assert.That(error.Source).IsEqualTo("plugin Test.Faulty");
        await Assert.That(error.Text).StartsWith("test.plugin.fail of plugin 'Test.Faulty': ");
        await Assert.That(harness.Containment.FaultsOf(TestCommands.Plugin)).IsEqualTo(2);
    }

    [Test]
    public async Task ThrowingValidatorAnswersFailedWithoutRunningTheHandler()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        JsonCommandAnswer answer = await _Run(pipeline, "test.plugin.invalid");

        await Assert.That(Expect.Error(answer)).IsEqualTo(new CommandError(CommandErrorCode.Failed, "test.plugin.invalid failed: see the Messages page"));
        await Assert.That(pipeline.Log.Read()[0].Outcome).IsEqualTo(CommandOutcome.Failed);
        await Assert.That(harness.Messages.Read().Single().Text).StartsWith("test.plugin.invalid validator of plugin 'Test.Faulty': ");
    }

    #endregion

    #region Cancelled by the caller

    /// <summary>A wait long enough for a slow machine.</summary>
    private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(30);

    /// <summary><c>test.plugin.wait</c>: a plugin read that waits on its token, so its caller's cancel ends
    /// it.</summary>
    private static readonly CommandDefinition<NoParameters, Done> _WaitOnToken = new("test.plugin.wait", "Waits on its token.", CommandKind.Read);

    /// <summary><c>test.plugin.stuck</c>: a plugin read that ignores its token, so only the bound ends it.</summary>
    private static readonly CommandDefinition<NoParameters, Done> _Stuck = new("test.plugin.stuck", "Ignores its token.", CommandKind.Read);

    /// <summary>Registers a plugin read of <see cref="TestCommands.Plugin"/> that releases <paramref name="started"/>
    /// and then waits
    /// on its token or forever.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="definition">The definition.</param>
    /// <param name="started">Released when the handler runs.</param>
    /// <param name="observeToken">Whether the handler ends when its token is cancelled.</param>
    private static void _AddWaiting(CoreHarness harness, CommandDefinition<NoParameters, Done> definition,
        SemaphoreSlim started, bool observeToken) =>
        harness.Commands.Add(RegisteredCommand.ForPlugin(definition, (_, context) => _WaitingAsync(started,
            observeToken, context), "Test Faulty",
            TestCommands.Plugin));

    /// <summary>The handler of <see cref="_AddWaiting"/>.</summary>
    /// <param name="started">Released when the handler runs.</param>
    /// <param name="observeToken">Whether the handler ends when its token is cancelled.</param>
    /// <param name="context">The call.</param>
    /// <returns>Never ok: the wait ends only by the token.</returns>
    private static async ValueTask<CommandResult<Done>> _WaitingAsync(SemaphoreSlim started, bool observeToken,
        CommandContext context)
    {
        _ = started.Release();
        CancellationToken token = observeToken
            ? context.Cancellation
            : CancellationToken.None;
        await new TaskCompletionSource().Task.WaitAsync(token);
        return CommandResult.Ok<Done>(new());
    }

    /// <summary>Starts a command, waits until its handler runs, and cancels the caller's token.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="name">The command.</param>
    /// <param name="started">Released by the handler.</param>
    /// <returns>The answer.</returns>
    private static async Task<JsonCommandAnswer> _RunAndCancelAsync(CommandPipeline pipeline, string name,
        SemaphoreSlim started)
    {
        using CancellationTokenSource caller = new();
        Task<JsonCommandAnswer> answer = pipeline.RunJsonAsync(name, "{}"u8.ToArray(), CommandOrigin.Mcp, _Default, caller
            .Token).AsTask();
        if (!await started.WaitAsync(_Wait))
        {
            throw new TimeoutException(Invariant($"{name} did not start."));
        }

        await caller.CancelAsync();
        return await answer.WaitAsync(_Wait);
    }

    [Test]
    public async Task CallerCancelledPluginCommandIsCancelledLoggedSoAndNoFault()
    {
        await using CoreHarness harness = new();
        using SemaphoreSlim started = new(0);
        _AddWaiting(harness, _WaitOnToken, started, observeToken: true);
        CommandPipeline pipeline = harness.BuildPipeline();

        // Three cancels in a row: none counts as a fault, so none can add up to a disable.
        List<JsonCommandAnswer> answers = [];
        for (int call = 0; call < 3; call++)
        {
            answers.Add(await _RunAndCancelAsync(pipeline, "test.plugin.wait", started));
        }

        foreach (JsonCommandAnswer answer in answers)
        {
            await Assert.That(Expect.Error(answer)).IsEqualTo(new CommandError(CommandErrorCode.Cancelled, "test.plugin.wait was cancelled."));
        }

        await Assert.That(pipeline.Log.Read().Select(static entry => entry.Outcome).ToArray())
            .IsEquivalentTo([CommandOutcome.Cancelled, CommandOutcome.Cancelled, CommandOutcome.Cancelled],
                CollectionOrdering.Matching);
        await Assert.That(pipeline.Log.Read()[0].Error).IsEqualTo(CommandErrorCode.Cancelled);
        await Assert.That(harness.Containment.FaultsOf(TestCommands.Plugin)).IsEqualTo(0);
        await Assert.That(harness.Containment.IsDisabled(TestCommands.Plugin, out _)).IsFalse();
    }

    [Test]
    [Category("Slow")] // Slow by design: the handler ignores its token until the 1 s call limit.
    public async Task CallerCancelledButStuckPluginCommandStaysFailedAtTheBound()
    {
        await using CoreHarness harness = new();
        using SemaphoreSlim started = new(0);
        _AddWaiting(harness, _Stuck, started, observeToken: false);
        CommandPipeline pipeline = harness.BuildPipeline();

        JsonCommandAnswer answer = await _RunAndCancelAsync(pipeline, "test.plugin.stuck", started);

        await Assert.That(Expect.Error(answer)).IsEqualTo(new CommandError(CommandErrorCode.Failed,
            "test.plugin.stuck did not answer within 1 s: Test.Faulty may be stuck"));
        await Assert.That(pipeline.Log.Read()[0].Outcome).IsEqualTo(CommandOutcome.Failed);
        await Assert.That(harness.Containment.FaultsOf(TestCommands.Plugin)).IsEqualTo(1);
    }

    #endregion

    #region Hung and blocked

    [Test]
    [Category("Slow")] // Slow by design: the handler hangs until the 1 s call limit.
    public async Task NeverReturningHandlerAnswersAtTheLimitAndTheQueueGoesOn()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands);

        Task<JsonCommandAnswer> never = _Run(pipeline, "test.plugin.never");
        Task<JsonCommandAnswer> next = _Run(pipeline, "sample.counter.add", "{\"amount\":1}");
        JsonCommandAnswer neverAnswer = await never.WaitAsync(TimeSpan.FromSeconds(30));
        JsonCommandAnswer nextAnswer = await next.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(Expect.Error(neverAnswer)).IsEqualTo(new CommandError(CommandErrorCode.Failed,
            "test.plugin.never did not answer within 1 s: Test.Faulty may be stuck"));
        await Assert.That(nextAnswer.Ok).IsTrue();
        await Assert.That(commands.Counter).IsEqualTo(1);
    }

    [Test]
    [Category("Slow")] // Slow by design: the handler blocks until the 1 s call limit.
    public async Task BlockedThreadHandlerAnswersAtTheLimit()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands);
        try
        {
            JsonCommandAnswer answer = await _Run(pipeline, "test.plugin.block").WaitAsync(TimeSpan.FromSeconds(30));

            await Assert.That(Expect.Error(answer).Message).IsEqualTo("test.plugin.block did not answer within 1 s: Test.Faulty may be stuck");
        }
        finally
        {
            commands.BlockGate.Set();
        }
    }

    [Test]
    [Category("Slow")] // Slow by design: the handler hangs until the 1 s call limit.
    public async Task AbandonedHandlerTokenIsCancelledAtTheBound()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands);

        _ = await _Run(pipeline, "test.plugin.never").WaitAsync(TimeSpan.FromSeconds(30));

        // The release after the token write orders it before this read; a handler that never started fails here, not
        // later.
        await Assert.That(await commands.NeverStarted.WaitAsync(TimeSpan.FromSeconds(30))).IsTrue();
        await Assert.That(commands.LastPluginToken.IsCancellationRequested).IsTrue();
    }

    [Test]
    [Category("Slow")] // Slow by design: the read hangs until the 1 s call limit.
    public async Task ReadCommandOfAPluginIsBoundedToo()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        JsonCommandAnswer answer = await _Run(pipeline, "test.plugin.read").WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(Expect.Error(answer).Message).IsEqualTo("test.plugin.read did not answer within 1 s: Test.Faulty may be stuck");
    }

    #endregion

    #region Disabled

    [Test]
    public async Task DisabledPluginCommandIsRefusedBeforeQueueing()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands);
        harness.Containment.MarkDisabled(TestCommands.Plugin, "it hung");

        JsonCommandAnswer answer = await _Run(pipeline, "test.plugin.ok");

        await Assert.That(Expect.Error(answer)).IsEqualTo(new CommandError(CommandErrorCode.Failed, "plugin Test.Faulty is disabled: it hung"));
        await Assert.That(commands.PluginRuns).IsEqualTo(0);
        await Assert.That(pipeline.WaitingOn(CommandPipeline.AppQueue)).IsEqualTo(0);
    }

    [Test]
    [Category("Slow")] // Slow by design: the first command holds the queue until the 1 s call limit.
    public async Task CommandQueuedBeforeDisableIsAnsweredNotRun()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands);
        Task<JsonCommandAnswer> holding = _Run(pipeline, "test.plugin.never");
        Task<JsonCommandAnswer> queued = _Run(pipeline, "test.plugin.ok");
        await Assert.That(await commands.NeverStarted.WaitAsync(TimeSpan.FromSeconds(30))).IsTrue();

        harness.Containment.MarkDisabled(TestCommands.Plugin, "marked while queued");
        _ = await holding.WaitAsync(TimeSpan.FromSeconds(30));
        JsonCommandAnswer answer = await queued.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(Expect.Error(answer).Message).IsEqualTo("plugin Test.Faulty is disabled: marked while queued");
        await Assert.That(commands.PluginRuns).IsEqualTo(1);
    }

    [Test]
    public async Task BaseCommandsAreNotAffectedByADisabledPlugin()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());
        harness.Containment.MarkDisabled(TestCommands.Plugin, "it hung");

        JsonCommandAnswer answer = await _Run(pipeline, "sample.counter.add", "{\"amount\":2}");

        await Assert.That(answer.ResultJson).IsEqualTo("{\"value\":2}");
    }

    [Test]
    public async Task ScopeFlowsIntoThePoolThreadSoUiStateSetStillWorks()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands);

        JsonCommandAnswer answer = await _Run(pipeline, "test.plugin.ok");

        await Assert.That(answer.Ok).IsTrue();
        await Assert.That(commands.LastPluginScope).IsEqualTo("test.plugin.ok");
    }

    #endregion
}
