// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.PluginHosting;

/// <summary>Guarded plugin calls in the composed core: throwing and hanging commands, a hanging status field, and the
/// disable.</summary>
[NotInParallel("HangingGate")] // The hanging plugins share one static gate.
[Category(
    "Slow")] // Slow by design: every test composes the whole core with a settings folder, a log file, and a plugin scan.
internal sealed class PluginCallsCompositionTests
{
    #region Helpers

    /// <summary>The sample counter command of the application.</summary>
    private static readonly CommandDefinition<CounterAddParameters, CounterValue> _Add = new("sample.counter.add", "Adds an amount.", CommandKind
        .Change);

    /// <summary>A wait long enough for a slow machine.</summary>
    private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(30);

    /// <summary>Composes the core with the test kind, the given built-ins, and the sample counter; accepts and
    /// loads.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="plugins">Adds the built-ins.</param>
    /// <param name="abandonedCalls">The value of <c>plugins.abandonedCalls</c>.</param>
    /// <returns>The composition.</returns>
    private static async Task<CoreComposition> _ComposeAsync(TempFolder folder, Action<PluginKindRegistry> plugins,
        string abandonedCalls = "8")
    {
        long counter = 0;
        CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder =>
        {
            TestComposition.WithTestKind(builder, plugins);
            builder.Commands.Add(_Add,
                (parameters, _) => ValueTask.FromResult(CommandResult.Ok<CounterValue>(new(Interlocked.Add(ref counter,
                    parameters.Amount)))),
                "Sample Application");
        }, overrides: [new RunOverride("plugins.callTimeout", "1 s"), new RunOverride("plugins.abandonedCalls", abandonedCalls)]);
        await TestComposition.AcceptAndLoadAsync(core);
        return core;
    }

    /// <summary>The Errors of one source.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="source">The source.</param>
    /// <returns>The entries.</returns>
    private static MessageEntry[] _Errors(CoreComposition core, string source) =>
        [.. core.Messages.Read().Where(entry => entry.Type == MessageType.Error && entry.Source == source)];

    /// <summary>The row of a plugin.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="name">The unique name.</param>
    /// <returns>The row.</returns>
    private static PluginRow _Row(CoreComposition core, string name) => core.Plugins.Rows().Single(row => row.Name
        == name);

    /// <summary>Runs a command and measures how long the answer took.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="name">The command.</param>
    /// <param name="json">The parameters.</param>
    /// <returns>The answer and the time.</returns>
    private static async Task<(JsonCommandAnswer Answer, TimeSpan Took)> _Timed(CoreComposition core, string name,
        string json = "{}")
    {
        Stopwatch watch = Stopwatch.StartNew();
        JsonCommandAnswer answer = await core.Commands.Run(name, json, CommandOrigin.Ui).WaitAsync(_Wait);
        return (answer, watch.Elapsed);
    }

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-BASE-CALLS-THROW")]
    public async Task ThrowingCommandAndValidatorFailContainedWithOneErrorEach()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
            .AddBuiltIn<ThrowingCommandPlugin>());

        JsonCommandAnswer[] fails = [await core.Commands.Run("throwing.fail"), await core.Commands.Run("throwing.fail"), await core.Commands.Run(
            "throwing.fail")];
        JsonCommandAnswer invalid = await core.Commands.Run("throwing.invalid");
        JsonCommandAnswer ok = await core.Commands.Run("throwing.ok");
        JsonCommandAnswer add = await core.Commands.Run("sample.counter.add", "{\"amount\":1}");

        await Assert.That(fails.All(static answer => Expect.Error(answer) == new CommandError(CommandErrorCode.Failed,
            "throwing.fail failed: see the Messages page")))
            .IsTrue();
        await Assert.That(Expect.Error(invalid).Message).IsEqualTo("throwing.invalid failed: see the Messages page");
        MessageEntry[] errors = _Errors(core, "plugin Throwing Command Plugin");
        await Assert.That(errors.Length).IsEqualTo(2);
        await Assert.That(errors.Any(static error => error.Text.StartsWith("throwing.invalid validator", StringComparison.Ordinal))).IsTrue();
        PluginRow row = _Row(core, "Test.ThrowingCommand");
        await Assert.That(row.Faults).IsEqualTo(4);
        await Assert.That(row.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(ok.Ok).IsTrue();
        await Assert.That(add.Ok).IsTrue();
    }

    [Test, Property("Card", "TEST-BASE-CALLS-HANG")]
    [Category("Slow")] // Slow by design: three calls hang until the 1 s call limit.
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task HangingCommandAnswersAtTheLimitAndTheQueueContinues()
    {
        HangingGate.Reset();
        try
        {
            using TempFolder folder = new();
            await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
                .AddBuiltIn<HangingCommandPlugin>());

            Stopwatch watch = Stopwatch.StartNew();
            Task<JsonCommandAnswer> never = core.Commands.Run("hanging.never", origin: CommandOrigin.Ui);
            Task<JsonCommandAnswer> add = core.Commands.Run("sample.counter.add", "{\"amount\":1}", CommandOrigin.Ui);
            JsonCommandAnswer neverAnswer = await never.WaitAsync(_Wait);
            TimeSpan neverTook = watch.Elapsed;
            JsonCommandAnswer addAnswer = await add.WaitAsync(_Wait);
            TimeSpan addTook = watch.Elapsed - neverTook;
            int errorsAfterNever = _Errors(core, "plugin Hanging Command Plugin").Length;
            (JsonCommandAnswer block, _) = await _Timed(core, "hanging.block");
            (JsonCommandAnswer watchAnswer, _) = await _Timed(core, "hanging.watch");

            await Assert.That(Expect.Error(neverAnswer)).IsEqualTo(new CommandError(CommandErrorCode.Failed,
                "hanging.never did not answer within 1 s: Hanging Command Plugin may be stuck"));
            // The limit's timer may fire up to one clock tick before the test's stopwatch reaches 1 s: 50 ms of slack.
            await Assert.That(neverTook).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(950));
            await Assert.That(neverTook).IsLessThanOrEqualTo(TimeSpan.FromSeconds(5));
            await Assert.That(addAnswer.Ok).IsTrue();
            await Assert.That(addTook).IsLessThan(TimeSpan.FromMilliseconds(500));
            await Assert.That(errorsAfterNever).IsEqualTo(1);
            await Assert.That(Expect.Error(block).Message).IsEqualTo("hanging.block did not answer within 1 s: Hanging Command Plugin may be stuck");
            await Assert.That(Expect.Error(watchAnswer).Message).IsEqualTo("hanging.watch did not answer within 1 s: Hanging Command Plugin may be stuck");
        }
        finally
        {
            HangingGate.Release();
        }
    }

    [Test]
    [Category("Slow")] // Slow by design: the answer check hangs until the 1 s call limit.
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task HangingAvailabilityAndAnswerCheckDoNotBlockQueueApp()
    {
        HangingGate.Reset();
        try
        {
            using TempFolder folder = new();
            await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
                .AddBuiltIn<HangingUiPlugin>());

            // Page availability: ui.pages reads the last answer while the plugin's call hangs in the background.
            Stopwatch watch = Stopwatch.StartNew();
            JsonCommandAnswer pages = await core.Commands.Run("ui.pages", origin: CommandOrigin.Ui).WaitAsync(_Wait);
            TimeSpan pagesTook = watch.Elapsed;

            // Answer check: the answer fails at the limit, and the next command of queue app runs right after it.
            long id = Ui.PopupCommandTests.IdOf(await core.Commands.Run("ui.popup.open", "{\"type\":\"hanging.popup\",\"parameters\":{}}"));
            watch.Restart();
            JsonCommandAnswer answer = await core.Commands.Run("ui.popup.answer",
                Invariant($"{{\"id\":{id},\"button\":\"OK\",\"values\":{{}}}}")).WaitAsync(_Wait);
            TimeSpan answerTook = watch.Elapsed;
            JsonCommandAnswer add = await core.Commands.Run("sample.counter.add", "{\"amount\":1}", CommandOrigin.Ui).WaitAsync(_Wait);

            await Assert.That(pages.Ok).IsTrue();
            await Assert.That(pagesTook).IsLessThan(TimeSpan.FromMilliseconds(500));
            await Assert.That(Expect.Error(answer).Message).IsEqualTo("popup hanging.popup answer check did not answer within 1 s: Hanging UI Plugin may be stuck");
            // The limit's timer may fire up to one clock tick before the test's stopwatch reaches 1 s: 50 ms of slack.
            await Assert.That(answerTook).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(950));
            await Assert.That(answerTook).IsLessThanOrEqualTo(TimeSpan.FromSeconds(5));
            await Assert.That(add.Ok).IsTrue();
            await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(1);
        }
        finally
        {
            HangingGate.Release();
        }
    }

    [Test, Property("Card", "TEST-BASE-CALLS-STATUS")]
    [Category("Slow")] // Slow by design: the field hangs until the 1 s call limit.
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task HungStatusFieldIsNotAvailableAndStatusStaysFast()
    {
        HangingGate.Reset();
        try
        {
            using TempFolder folder = new();
            await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
                .AddBuiltIn<HangingStatusPlugin>());
            int startsBefore = HangingStatusPlugin.ReaderStarts;

            (JsonCommandAnswer first, TimeSpan firstTook) = await _Timed(core, "app.status");
            (JsonCommandAnswer second, TimeSpan secondTook) = await _Timed(core, "app.status");

            AppStatus firstStatus = Expect.NotNull(JsonSerializer.Deserialize<AppStatus>(Expect.NotNull(first
                .ResultJson), BaseJson.Options));
            AppStatus secondStatus = Expect.NotNull(JsonSerializer.Deserialize<AppStatus>(Expect.NotNull(second
                .ResultJson), BaseJson.Options));
            await Assert.That(firstTook).IsLessThan(TimeSpan.FromSeconds(3));
            await Assert.That(firstStatus.Fields.Single(static field => field.Name == "hangingstatus.ok").Value!.Value.GetInt32())
                .IsEqualTo(7);
            StatusField hung = firstStatus.Fields.Single(static field => field.Name == "hangingstatus.value");
            await Assert.That(hung.Value).IsNull();
            await Assert.That(hung.Problem).IsEqualTo("The status field hangingstatus.value did not answer within 1 s.");
            await Assert.That(secondTook).IsLessThan(TimeSpan.FromMilliseconds(500));
            await Assert.That(secondStatus.Fields.Single(static field => field.Name == "hangingstatus.value").Problem)
                .IsEqualTo("The status field hangingstatus.value is still running its previous read.");
            await Assert.That(HangingStatusPlugin.ReaderStarts - startsBefore).IsEqualTo(1);
            await Assert.That(_Errors(core, "plugin Hanging Status Plugin").Length).IsEqualTo(1);
        }
        finally
        {
            HangingGate.Release();
        }
    }

    [Test, Property("Card", "TEST-BASE-CALLS-DISABLED")]
    [Category("Slow")] // Slow by design: two calls hang until the 1 s call limit.
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task PluginIsDisabledAfterTheAbandonedCallLimit()
    {
        HangingGate.Reset();
        try
        {
            using TempFolder folder = new();
            await using CoreComposition core = await _ComposeAsync(folder, static kinds =>
            {
                kinds.AddBuiltIn<HangingCommandPlugin>();
                kinds.AddBuiltIn<ThrowingCommandPlugin>();
            }, abandonedCalls: "2");

            (JsonCommandAnswer firstNever, TimeSpan firstTook) = await _Timed(core, "hanging.never");
            (JsonCommandAnswer secondNever, _) = await _Timed(core, "hanging.never");
            (JsonCommandAnswer block, TimeSpan blockTook) = await _Timed(core, "hanging.block");
            (JsonCommandAnswer ok, TimeSpan okTook) = await _Timed(core, "hanging.ok");
            JsonCommandAnswer otherPlugin = await core.Commands.Run("throwing.ok");
            JsonCommandAnswer add = await core.Commands.Run("sample.counter.add", "{\"amount\":1}");

            // The call waited for the 1 s limit rather than failing at once. The limit's timer may fire up to one clock
            // tick
            // before the test's stopwatch reaches 1 s (measured: 999.5 ms), so the bound leaves 50 ms for that.
            await Assert.That(firstTook).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(950));
            await Assert.That(Expect.Error(firstNever).Code).IsEqualTo(CommandErrorCode.Failed);
            await Assert.That(Expect.Error(secondNever).Code).IsEqualTo(CommandErrorCode.Failed);
            await Assert.That(Expect.Error(block).Code).IsEqualTo(CommandErrorCode.Failed);
            await Assert.That(blockTook).IsLessThan(TimeSpan.FromMilliseconds(500));
            PluginRow hanging = _Row(core, "Test.HangingCommand");
            await Assert.That(hanging.State).IsEqualTo(PluginState.Failed);
            await Assert.That(hanging.Reason).Contains("plugins.abandonedCalls");
            await Assert.That(hanging.Faults).IsEqualTo(2);
            await Assert.That(_Errors(core, "plugin Hanging Command Plugin").Count(static error => error.Text.Contains("is disabled", StringComparison
                .Ordinal)))
                .IsEqualTo(1);
            await Assert.That(Expect.Error(ok).Message).IsEqualTo(Invariant($"plugin Hanging Command Plugin is disabled: {hanging.Reason}"));
            await Assert.That(okTook).IsLessThan(TimeSpan.FromMilliseconds(500));
            await Assert.That(otherPlugin.Ok).IsTrue();
            await Assert.That(add.Ok).IsTrue();
            await Assert.That(_Row(core, "Test.ThrowingCommand").State).IsEqualTo(PluginState.Loaded);

            HangingGate.Release();
            await Assert.That(_Row(core, "Test.HangingCommand").State).IsEqualTo(PluginState.Failed);
        }
        finally
        {
            HangingGate.Release();
        }
    }

    #endregion

    #region Code tests

    [Test]
    public async Task ThrowingStatusFieldGivesProblemAndCountsAFault()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
            .AddBuiltIn<ThrowingCommandPlugin>());

        JsonCommandAnswer status = await core.Commands.Run("app.status");

        AppStatus value = Expect.NotNull(JsonSerializer.Deserialize<AppStatus>(Expect.NotNull(status.ResultJson),
            BaseJson.Options));
        await Assert.That(value.Fields.Single(static field => field.Name == "throwing.status").Problem).IsEqualTo("The status field throwing.status could not be read.");
        await Assert.That(_Row(core, "Test.ThrowingCommand").Faults).IsEqualTo(1);
    }

    [Test]
    public async Task BaseStatusFieldsAreThere()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds.AddBuiltIn<PathsPlugin>());

        JsonCommandAnswer status = await core.Commands.Run("app.status");

        AppStatus value = Expect.NotNull(JsonSerializer.Deserialize<AppStatus>(Expect.NotNull(status.ResultJson),
            BaseJson.Options));
        await Assert.That(value.Fields.Single(static field => field.Name == "licenses.state").Value!.Value.GetString()).IsEqualTo("accepted");
        await Assert.That(value.Fields.Single(static field => field.Name == "licenses.hash").Value!.Value.GetString())
            .IsEqualTo(LicenseHash.Short(core.Licenses.Hash));
        await Assert.That(value.Fields.Single(static field => field.Name == "plugins.settled").Value!.Value.GetBoolean()).IsTrue();
    }

    #endregion
}
