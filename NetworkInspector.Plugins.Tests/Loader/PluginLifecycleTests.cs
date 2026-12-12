// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// Start and stop of loaded plugins: order, failures, and timeouts. A plugin that throws or hangs is marked failed
/// (start) or
/// logged (stop), its contributions are refused, and no other plugin is affected.
/// </summary>
internal sealed class PluginLifecycleTests
{
    #region Constants

    private static readonly string[] _OrderedCalls =
    [
        "A.Configure", "B.Configure", "C.Configure", "A.Start", "B.Start", "C.Start", "C.Stop", "B.Stop", "A.Stop",
    ];

    private static readonly string[] _StopCalls = ["Life.C.Stop", "Life.StopHangs.Stop", "Life.StopThrows.Stop", "Life.A.Stop"];

    private static readonly string[] _SingleCalls = ["A.Configure", "A.Start", "A.Stop"];

    #endregion

    #region Start

    [Test]
    public async Task AThrowingStartMarksThePluginFailedLogsOneErrorAndRefusesItsSource()
    {
        using LoaderHarness harness = new("life-start-throws");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        PluginLoadReport loaded = await harness.LoadAsync([], [
            new LifePlugin("Life.A", calls),
            new LifePlugin("Life.StartThrows", calls, StartBehavior.Throw, sourceKind: "LifeStartThrows"),
            new LifePlugin("Life.C", calls),
        ]);

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);

        PluginRecord failed = started.Plugins.Single(static record => record.Identity.Name == "Life.StartThrows");
        await Assert.That(failed.State).IsEqualTo(PluginState.Failed);
        await Assert.That(failed.Reason).IsEqualTo("StartAsync failed: InvalidOperationException: start boom");
        await Assert.That(failed.Instance).IsNull();
        IReadOnlyList<LogEntry> log = contexts.LogOf("Life.StartThrows");
        await Assert.That(log.Count).IsEqualTo(1);
        await Assert.That(log[0].Level).IsEqualTo("Error");
        await Assert.That(harness.Registry.TryGetSource("LifeStartThrows", out _, out string? problem)).IsFalse();
        await Assert.That(problem).IsEqualTo("Source kind 'LifeStartThrows' is not available: plugin Life.StartThrows failed to start.");
        await Assert.That(contexts.LogOf("Life.A").Single().Text).IsEqualTo("started");
        await Assert.That(contexts.LogOf("Life.C").Single().Text).IsEqualTo("started");

        // The input report is unchanged; the result is a new instance.
        await Assert.That(loaded.Plugins.Single(static record => record.Identity.Name == "Life.StartThrows").State).IsEqualTo(
            PluginState.Loaded);
        await Assert.That(started).IsNotSameReferenceAs(loaded);

        // A failed plugin is not stopped later.
        await PluginLifecycle.StopAsync(started, contexts.For, TimeSpan.FromSeconds(5), LoaderHarness.Texts);
        await Assert.That(calls.Contains("Life.StartThrows.Stop")).IsFalse();
    }

    [Test]
    [Category("Slow")]
    public async Task AStartThatExceedsTheTimeoutIsFailedWithTheSettingNamedInTheError()
    {
        using LoaderHarness harness = new("life-start-timeout");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        PluginLoadReport loaded = await harness.LoadAsync([], [
            new LifePlugin("Life.StartHangs", calls, StartBehavior.WaitForToken, sourceKind: "LifeStartHangs"),
            new LifePlugin("Life.StartIgnoresToken", calls, StartBehavior.NeverComplete),
            new LifePlugin("Life.After", calls),
        ]);

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromMilliseconds(200), LoaderHarness.Texts, CancellationToken.None);

        foreach (string name in (string[])["Life.StartHangs", "Life.StartIgnoresToken"])
        {
            string expected = LoaderHarness.Texts.StartTimeout(name, TimeSpan.FromMilliseconds(200));
            await Assert.That(started.Plugins.Single(record => record.Identity.Name == name).State).IsEqualTo(
                PluginState.Failed);
            await Assert.That(started.Plugins.Single(record => record.Identity.Name == name).Reason).IsEqualTo(
                expected);
            IReadOnlyList<LogEntry> log = contexts.LogOf(name);
            await Assert.That(log.Count).IsEqualTo(1);
            await Assert.That(log[0].Text).IsEqualTo(expected);
        }

        await Assert.That(harness.Registry.TryGetSource("LifeStartHangs", out _, out _)).IsFalse();
        await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Life.After").State).IsEqualTo(
            PluginState.Loaded);
        await Assert.That(contexts.LogOf("Life.After").Single().Text).IsEqualTo("started");
    }

    [Test, Property("Card", "TEST-PLUGIN-LIMIT-STOP")]
    public async Task SlowStoppingCallbackDoesNotStallShutdownOfHealthyPlugin()
    {
        using LoaderHarness harness = new("life-slow-cancel-cb");
        using LifecycleContexts contexts = new();
        using ManualResetEventSlim releaseCallback = new(false);
        using ManualResetEventSlim callbackEntered = new(false);
        TaskCompletionSource healthyStopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

        PluginLoadReport loaded = await harness.LoadAsync([], [
            new CallbackStopPlugin(
                "Life.Healthy",
                static (_, _) => ValueTask.CompletedTask,
                ct =>
                {
                    _ = ct;
                    _ = healthyStopped.TrySetResult();
                    return ValueTask.CompletedTask;
                }),
            new CallbackStopPlugin(
                "Life.SlowCallback",
                (ctx, ct) =>
                {
                    _ = ct;
                    _ = ctx.Stopping.Register(() =>
                    {
                        callbackEntered.Set();
                        releaseCallback.Wait(TimeSpan.FromSeconds(5));
                    });
                    return ValueTask.CompletedTask;
                },
                static _ => ValueTask.CompletedTask),
        ]);

        try
        {
            PluginLoadReport started = await PluginLifecycle.StartAsync(
                loaded, harness.Registry.Disable, contexts.For, TimeSpan.FromSeconds(5),
                LoaderHarness.Texts, CancellationToken.None);

            // Stop runs in reverse load order: Life.SlowCallback gets SignalStopping first.
            // Life.Healthy must stop even while Life.SlowCallback's cancellation callback is still blocked.
            Task stopTask = PluginLifecycle.StopAsync(
                started, contexts.For, TimeSpan.FromSeconds(5), LoaderHarness.Texts).AsTask();
            await healthyStopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await stopTask.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            releaseCallback.Set();
        }
    }

    /// <summary>Minimal plugin allowing custom StartAsync and StopAsync callbacks.</summary>
    private sealed class CallbackStopPlugin(
        string name,
        Func<IPluginContext, CancellationToken, ValueTask> onStart,
        Func<CancellationToken, ValueTask> onStop) : INamedTestPlugin
    {
        public string Name => name;
        public void Configure(IPluginBuilder builder) => _ = builder;
        public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken) =>
            onStart(context, cancellationToken);
        public ValueTask StopAsync(CancellationToken cancellationToken) => onStop(cancellationToken);
    }

    [Test]
    public async Task ACancelledStartTokenStopsTheWholeStart()
    {
        using LoaderHarness harness = new("life-start-cancel");
        using LifecycleContexts contexts = new();
        PluginLoadReport loaded = await harness.LoadAsync([], [new LifePlugin("Life.A", [])]);
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();

        await Assert.That(async () => await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, cancelled.Token)).Throws<OperationCanceledException>();
    }

    [Test]
    public async Task StartRefusesAnInvalidTimeoutAndMissingArguments()
    {
        using LoaderHarness harness = new("life-start-args");
        using LifecycleContexts contexts = new();
        PluginLoadReport loaded = await harness.LoadAsync([]);

        await Assert.That(async () => await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.Zero,
            LoaderHarness.Texts, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        // deliberate null: proves the guard
        await Assert.That(async () => await PluginLifecycle.StartAsync(null!, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(1),
            LoaderHarness.Texts, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task InfiniteStartAndStopTimeoutsAreAccepted()
    {
        using LoaderHarness harness = new("lifecycle-infinite");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        PluginLoadReport loaded = await harness.LoadAsync([], [new LifePlugin("Life.Infinite", calls)]);

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            Timeout.InfiniteTimeSpan,
            LoaderHarness.Texts, CancellationToken.None);
        await PluginLifecycle.StopAsync(started, contexts.For, Timeout.InfiniteTimeSpan, LoaderHarness.Texts);

        await Assert.That(started.Plugins.Single().State).IsEqualTo(PluginState.Loaded);
        await Assert.That(calls).Contains("Life.Infinite.Stop");
    }

    #endregion

    #region Stop

    [Test]
    [Category("Slow")]
    public async Task AThrowingOrHangingStopIsLoggedAndTheOthersStillStopInReverseOrder()
    {
        using LoaderHarness harness = new("life-stop");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        PluginLoadReport loaded = await harness.LoadAsync([], [
            new LifePlugin("Life.A", calls),
            new LifePlugin("Life.StopThrows", calls, stop: StopBehavior.Throw),
            new LifePlugin("Life.StopHangs", calls, stop: StopBehavior.WaitForToken),
            new LifePlugin("Life.C", calls),
        ]);
        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);

        // Two seconds, not less: under a full run at below-normal priority the throwing plugin's stop was once
        // scheduled after a
        // 200 ms limit and logged a timeout instead of its error. The hanging plugin costs this wait once.
        TimeSpan stopLimit = TimeSpan.FromSeconds(2);
        await PluginLifecycle.StopAsync(started, contexts.For, stopLimit, LoaderHarness.Texts);

        LogEntry thrown = contexts.LogOf("Life.StopThrows").Single(static entry => entry.Level == "Error");
        await Assert.That(thrown.Text).IsEqualTo("StopAsync failed: InvalidOperationException: stop boom");
        string expectedTimeout = LoaderHarness.Texts.StopTimeout("Life.StopHangs", stopLimit);
        await Assert.That(contexts.LogOf("Life.StopHangs").Single(static entry => entry.Level == "Error").Text).IsEqualTo(expectedTimeout);

        // Reverse load order, every plugin visited: C, StopHangs, StopThrows, A.
        string[] stops = [.. calls.Where(static call => call.EndsWith(".Stop", StringComparison.Ordinal))];
        await Assert.That(stops).IsEquivalentTo(_StopCalls, CollectionOrdering.Matching);

    }

    #endregion

    #region Isolation

    // A context whose log fails on every call; everything else is never used by the lifecycle tests.
    private sealed class ThrowingLogContext : IPluginContext
    {
        private sealed class ThrowingLog : IPluginLog
        {
            public void Info(string text) => throw new InvalidOperationException("log boom");

            public void Warning(string text) => throw new InvalidOperationException("log boom");

            public void Error(string text, Exception? exception = null) => throw new InvalidOperationException("log boom");
        }

        public string PluginName => "Life.LogThrows";

        public IPluginLog Log { get; } = new ThrowingLog();

        public string DataDirectory => throw new NotSupportedException();

        public ReadOnlySettingsManagerView ApplicationSettings => throw new NotSupportedException();

        public ReadOnlySettingsManagerView ProfileSettings => throw new NotSupportedException();

        public event EventHandler<SettingsAppliedEventArgs>? SettingsApplied
        {
            add { }
            remove { }
        }

        public CancellationToken Stopping => CancellationToken.None;
    }

    // A context whose log keeps every entry and completes a task when the lifecycle reports the failure of an abandoned
    // call,
    // so that a test waits for that event instead of for a fixed time.
    private sealed class AbandonedCallContext : IPluginContext
    {
        private sealed class SignalingLog(CapturingPluginLog inner, TaskCompletionSource<string> abandoned) : IPluginLog
        {
            public void Info(string text) => inner.Info(text);

            public void Warning(string text) => inner.Warning(text);

            public void Error(string text, Exception? exception = null)
            {
                inner.Error(text, exception);
                if (text.Contains("abandoned", StringComparison.Ordinal))
                {
                    abandoned.TrySetResult(text);
                }
            }
        }

        private readonly CapturingPluginLog _Captured = new();

        public AbandonedCallContext()
        {
            Log = new SignalingLog(_Captured, Abandoned);
        }

        public TaskCompletionSource<string> Abandoned { get; } = new(TaskCreationOptions
            .RunContinuationsAsynchronously);

        public IReadOnlyList<LogEntry> Entries => _Captured.Entries;

        public string PluginName => "Life.Late";

        public IPluginLog Log { get; }

        public string DataDirectory => throw new NotSupportedException();

        public ReadOnlySettingsManagerView ApplicationSettings => throw new NotSupportedException();

        public ReadOnlySettingsManagerView ProfileSettings => throw new NotSupportedException();

        public event EventHandler<SettingsAppliedEventArgs>? SettingsApplied
        {
            add { }
            remove { }
        }

        public CancellationToken Stopping => CancellationToken.None;
    }

    [Test]
    public async Task AStartThatThrowsATimeoutExceptionItselfIsAPluginFailureAndNotATimeout()
    {
        using LoaderHarness harness = new("life-start-own-timeout");
        using LifecycleContexts contexts = new();
        PluginLoadReport loaded = await harness.LoadAsync([], [new LifePlugin("Life.OwnTimeout", [], StartBehavior
            .ThrowTimeoutException)]);

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);

        PluginRecord failed = started.Plugins.Single();
        await Assert.That(failed.State).IsEqualTo(PluginState.Failed);
        await Assert.That(failed.Reason).IsEqualTo("StartAsync failed: TimeoutException: start gave up");
        await Assert.That(contexts.LogOf("Life.OwnTimeout").Single().Text).IsEqualTo("StartAsync failed: TimeoutException: start gave up");
    }

    [Test]
    public async Task AStopThatThrowsATimeoutExceptionItselfIsAPluginFailureAndNotATimeout()
    {
        using LoaderHarness harness = new("life-stop-own-timeout");
        using LifecycleContexts contexts = new();
        PluginLoadReport loaded = await harness.LoadAsync([], [new LifePlugin("Life.OwnTimeout", [], stop: StopBehavior
            .ThrowTimeoutException)]);
        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);

        await PluginLifecycle.StopAsync(started, contexts.For, TimeSpan.FromSeconds(5), LoaderHarness.Texts);

        LogEntry error = contexts.LogOf("Life.OwnTimeout").Single(static entry => entry.Level == "Error");
        await Assert.That(error.Text).IsEqualTo("StopAsync failed: TimeoutException: stop gave up");
    }

    [Test]
    [Category("Slow")]
    public async Task ALaterFailureOfAnAbandonedStartIsLoggedOnceInsteadOfBeingLeftUnobserved()
    {
        using LoaderHarness harness = new("life-start-late");
        LifePlugin late = new("Life.Late", [], StartBehavior.WaitForReleaseThenThrow);
        PluginLoadReport loaded = await harness.LoadAsync([], [late]);
        AbandonedCallContext context = new();

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, _ => context,
            TimeSpan.FromMilliseconds(50), LoaderHarness.Texts, CancellationToken.None);
        late.ReleaseWithFailure();
        string entry = await context.Abandoned.Task.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(started.Plugins.Single().State).IsEqualTo(PluginState.Failed);
        await Assert.That(entry).IsEqualTo("StartAsync failed after its call was abandoned: InvalidOperationException: late boom");
        await Assert.That(context.Entries.Count(static item => item.Level == "Error")).IsEqualTo(2);
    }

    [Test]
    [Category("Slow")]
    public async Task AnAbandonedStartCanStillUseItsTokenAfterTheTimeout()
    {
        using LoaderHarness harness = new("life-start-token");
        LifePlugin late = new("Life.LateToken", [], StartBehavior.WaitForReleaseThenUseToken);
        PluginLoadReport loaded = await harness.LoadAsync([], [late]);
        AbandonedCallContext context = new();

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, _ => context,
            TimeSpan.FromMilliseconds(50), LoaderHarness.Texts, CancellationToken.None);
        late.Release();
        string state = await late.TokenUse.Task.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(started.Plugins.Single().State).IsEqualTo(PluginState.Failed);
        await Assert.That(state).IsEqualTo("usable");
    }

    [Test]
    [Category("Slow")]
    public async Task ALaterFailureOfAnAbandonedStopIsLoggedOnceInsteadOfBeingLeftUnobserved()
    {
        using LoaderHarness harness = new("life-stop-late");
        LifePlugin late = new("Life.Late", [], stop: StopBehavior.WaitForReleaseThenThrow);
        PluginLoadReport loaded = await harness.LoadAsync([], [late]);
        AbandonedCallContext context = new();
        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, _ => context,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);

        await PluginLifecycle.StopAsync(started, _ => context, TimeSpan.FromMilliseconds(50), LoaderHarness.Texts);
        late.ReleaseWithFailure();
        string entry = await context.Abandoned.Task.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(entry).IsEqualTo("StopAsync failed after its call was abandoned: InvalidOperationException: late boom");
        await Assert.That(context.Entries.Count(static item => item.Level == "Error")).IsEqualTo(2);
    }

    [Test]
    [Category("Slow")]
    public async Task AStartThatBlocksItsThreadIsCutAtTheTimeoutAndTheOthersStillStart()
    {
        using LoaderHarness harness = new("life-start-blocks");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        PluginLoadReport loaded = await harness.LoadAsync([], [
            new LifePlugin("Life.Before", calls),
            new LifePlugin("Life.BlocksThread", calls, StartBehavior.BlockThread),
            new LifePlugin("Life.After", calls),
        ]);

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromMilliseconds(200), LoaderHarness.Texts, CancellationToken.None);

        PluginRecord blocked = started.Plugins.Single(static record => record.Identity.Name == "Life.BlocksThread");
        await Assert.That(blocked.State).IsEqualTo(PluginState.Failed);
        await Assert.That(Expect.NotNull(blocked.Reason)).Contains("did not start within 200 ms");
        await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Life.Before").State).IsEqualTo(
            PluginState.Loaded);
        await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Life.After").State).IsEqualTo(
            PluginState.Loaded);
        await Assert.That(contexts.LogOf("Life.After").Single().Text).IsEqualTo("started");
    }

    [Test]
    [Category("Slow")]
    public async Task AThrowingCallbackOnTheStartTokenIsALogEntryAndNeverEndsTheProcess()
    {
        using LoaderHarness harness = new("life-start-callback");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        PluginLoadReport loaded = await harness.LoadAsync([], [
            new LifePlugin("Life.CallbackThrows", calls, StartBehavior.ThrowingCallbackThenWait),
            new LifePlugin("Life.After", calls),
        ]);

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromMilliseconds(200), LoaderHarness.Texts, CancellationToken.None);

        await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Life.CallbackThrows").State).IsEqualTo(
            PluginState.Failed);
        string[] errors = [.. contexts.LogOf("Life.CallbackThrows").Where(static entry => entry.Level == "Error").Select(static entry => entry
            .Text)];
        await Assert.That(errors.Length).IsEqualTo(2);
        await Assert.That(errors).Contains("A cancellation callback failed: InvalidOperationException: callback boom");
        await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Life.After").State).IsEqualTo(
            PluginState.Loaded);
    }

    [Test]
    public async Task AContextThatCannotBeMadeFailsOnlyThatPlugin()
    {
        using LoaderHarness harness = new("life-start-context");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        PluginLoadReport loaded = await harness.LoadAsync([], [
            new LifePlugin("Life.NoContext", calls, sourceKind: "LifeNoContext"),
            new LifePlugin("Life.After", calls),
        ]);

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable,
            record => record.Identity.Name == "Life.NoContext"
                ? throw new IOException("disk gone")
                : contexts.For(record),
            TimeSpan.FromSeconds(5), LoaderHarness.Texts, CancellationToken.None);

        PluginRecord failed = started.Plugins.Single(static record => record.Identity.Name == "Life.NoContext");
        await Assert.That(failed.State).IsEqualTo(PluginState.Failed);
        await Assert.That(failed.Reason).IsEqualTo("context could not be created: IOException: disk gone");
        await Assert.That(calls.Contains("Life.NoContext.Start")).IsFalse();
        await Assert.That(harness.Registry.TryGetSource("LifeNoContext", out _, out _)).IsFalse();
        await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Life.After").State).IsEqualTo(
            PluginState.Loaded);
    }

    [Test]
    public async Task ALogThatThrowsDoesNotKeepAFailedPluginFromBeingDisabledOrTheOthersFromStarting()
    {
        using LoaderHarness harness = new("life-start-log");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        PluginLoadReport loaded = await harness.LoadAsync([], [
            new LifePlugin("Life.LogThrows", calls, StartBehavior.Throw, sourceKind: "LifeLogThrows"),
            new LifePlugin("Life.After", calls),
        ]);

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable,
            record => record.Identity.Name == "Life.LogThrows"
                ? new ThrowingLogContext()
                : contexts.For(record),
            TimeSpan.FromSeconds(5), LoaderHarness.Texts, CancellationToken.None);

        await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Life.LogThrows").State).IsEqualTo(
            PluginState.Failed);
        await Assert.That(harness.Registry.TryGetSource("LifeLogThrows", out _, out _)).IsFalse();
        await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Life.After").State).IsEqualTo(
            PluginState.Loaded);
    }

    [Test]
    [Category("Slow")]
    public async Task AStopThatBlocksItsThreadIsCutAtTheTimeoutAndTheOthersStillStop()
    {
        using LoaderHarness harness = new("life-stop-blocks");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        PluginLoadReport loaded = await harness.LoadAsync([], [
            new LifePlugin("Life.A", calls),
            new LifePlugin("Life.BlocksThread", calls, stop: StopBehavior.BlockThread),
            new LifePlugin("Life.C", calls),
        ]);
        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);

        await PluginLifecycle.StopAsync(started, contexts.For, TimeSpan.FromMilliseconds(200), LoaderHarness.Texts);

        string[] stops = [.. calls.Where(static call => call.EndsWith(".Stop", StringComparison.Ordinal))];
        await Assert.That(stops).IsEquivalentTo(["Life.C.Stop", "Life.BlocksThread.Stop", "Life.A.Stop"], CollectionOrdering.Matching);
        await Assert.That(contexts.LogOf("Life.BlocksThread").Single(static entry => entry.Level == "Error").Text)
            .Contains("did not stop within 200 ms");
        await Assert.That(contexts.LogOf("Life.A").Any(static entry => entry.Text == "stopped")).IsTrue();
    }

    [Test]
    public async Task AThrowingStoppingCallbackDoesNotKeepTheOtherPluginsFromStopping()
    {
        using LoaderHarness harness = new("life-stop-callback");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        PluginLoadReport loaded = await harness.LoadAsync([], [
            new LifePlugin("Life.A", calls),
            new LifePlugin("Life.CallbackThrows", calls),
            new LifePlugin("Life.C", calls),
        ]);
        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);
        PluginRecord thrower = started.Plugins.Single(static record => record.Identity.Name == "Life.CallbackThrows");
        using CancellationTokenRegistration registration = contexts.For(thrower).Stopping.Register(
            static () => throw new InvalidOperationException("callback boom"));

        await PluginLifecycle.StopAsync(started, contexts.For, TimeSpan.FromSeconds(5), LoaderHarness.Texts);

        string[] stops = [.. calls.Where(static call => call.EndsWith(".Stop", StringComparison.Ordinal))];
        await Assert.That(stops).IsEquivalentTo(["Life.C.Stop", "Life.CallbackThrows.Stop", "Life.A.Stop"], CollectionOrdering.Matching);
        // Stopping callbacks run asynchronously via CancelAsync so slow callbacks never stall shutdown.
        await Assert.That(SpinWait.SpinUntil(
            () => contexts.LogOf("Life.CallbackThrows").Any(static entry =>
                entry.Text.StartsWith("A Stopping callback failed", StringComparison.Ordinal)),
            TimeSpan.FromSeconds(5))).IsTrue();
    }

    #endregion

    #region Order

    [Test]
    public async Task ConfigureAllThenStartInLoadOrderThenStopInReverseOrder()
    {
        using LoaderHarness harness = new("life-order");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        LifePlugin[] plugins = [new("A", calls), new("B", calls), new("C", calls)];
        PluginLoadReport loaded = await harness.LoadAsync([], plugins);

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);
        await PluginLifecycle.StopAsync(started, contexts.For, TimeSpan.FromSeconds(5), LoaderHarness.Texts);

        await Assert.That(calls).IsEquivalentTo(_OrderedCalls, CollectionOrdering.Matching);

        // Every plugin heard "stopping" before its StopAsync ran.
        await Assert.That(plugins.All(static plugin => plugin.StoppingWasCancelledAtStop == true)).IsTrue();
    }

    [Test]
    public async Task FailedAndSkippedRecordsAreNeitherStartedNorStoppedAndAnEmptyReportDoesNothing()
    {
        using LoaderHarness harness = new("life-skip");
        using LifecycleContexts contexts = new();
        List<string> calls = [];
        string missing = harness.Folder.FilePath("missing");
        PluginLoadReport loaded = await harness.LoadAsync([missing], [new LifePlugin("A", calls)]);

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);
        await PluginLifecycle.StopAsync(started, contexts.For, TimeSpan.FromSeconds(5), LoaderHarness.Texts);
        PluginLoadReport empty = await harness.LoadAsync([]);
        await PluginLifecycle.StartAsync(empty, harness.Registry.Disable, contexts.For, TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);
        await PluginLifecycle.StopAsync(empty, contexts.For, TimeSpan.FromSeconds(5), LoaderHarness.Texts);

        string[] aCalls = [.. calls.Where(static call => call.StartsWith("A.", StringComparison.Ordinal))];
        await Assert.That(aCalls).IsEquivalentTo(_SingleCalls, CollectionOrdering.Matching);
        await Assert.That(started.Plugins.Count(static record => record.State == PluginState.Failed)).IsEqualTo(1);
    }

    #endregion
}
