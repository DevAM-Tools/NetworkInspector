// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// A plugin whose start, stop, and configure take a given time or wait on a gate (ignoring its token), and which adds
/// one
/// source kind when it configures. The waits are busy spins or gate waits, never sleeps. Single-threaded by the
/// loader's
/// contract; the gate is released by the test.
/// </summary>
/// <param name="name">The plugin name.</param>
/// <param name="gate">The gate a hanging member waits on.</param>
internal sealed class TimedPlugin(string name, Task gate) : INamedTestPlugin
{
    /// <inheritdoc/>
    public string Name => name;

    /// <summary>Time the start takes; zero for none.</summary>
    internal TimeSpan StartTime { get; init; }

    /// <summary>Time the stop takes.</summary>
    internal TimeSpan StopTime { get; init; }

    /// <summary>Time the configure call takes.</summary>
    internal TimeSpan ConfigureTime { get; init; }

    /// <summary>Whether the start waits on the gate.</summary>
    internal bool HangStart { get; init; }

    /// <summary>Whether the stop waits on the gate.</summary>
    internal bool HangStop { get; init; }

    /// <summary>Whether configure waits on the gate (after it added its source kind).</summary>
    internal bool HangConfigure { get; init; }

    /// <summary>The context of the start, for the stop line.</summary>
    private IPluginContext? _Context;

    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
        builder.AddSource(ScriptedPlugin.Source("Timed" + name.Replace(".", string.Empty, StringComparison.Ordinal)));
        _Spin(ConfigureTime);
        if (HangConfigure)
        {
            // A blocked thread, as a plugin that waits synchronously would leave it; SpinWait yields, the test releases
            // the gate.
            _ = SpinWait.SpinUntil(() => gate.IsCompleted, Timeout.Infinite);
        }
    }

    /// <inheritdoc/>
    public async ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _Context = context;
        if (HangStart)
        {
            await gate;
        }

        await Task.Delay(StartTime, CancellationToken.None);
    }

    /// <inheritdoc/>
    public async ValueTask StopAsync(CancellationToken cancellationToken)
    {
        if (HangStop)
        {
            await gate;
        }

        await Task.Delay(StopTime, CancellationToken.None);
        _Context?.Log.Info("stop " + name);
    }

    /// <summary>Busy-waits for a time (the plugin's own work; no sleep).</summary>
    /// <param name="time">The time.</param>
    private static void _Spin(TimeSpan time)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        while (System.Diagnostics.Stopwatch.GetElapsedTime(start) < time)
        {
        }
    }
}

/// <summary>The start, stop, and call time limits on real waits: a slow call within the limit passes, a hang ends at
/// the limit, off waits.</summary>
[NotInParallel(nameof(PluginTimeLimitTests))] // wall-clock waits
[Category("Slow")] // Slow by design: every case waits about one second.
internal sealed class PluginTimeLimitTests
{
    /// <summary>A live time limit at a value.</summary>
    private static Limit _Limit(LimitDefinition definition, LimitValue value)
    {
        LimitWriter writer = new(definition);
        _ = writer.TrySet(value, out _);
        return writer.Limit;
    }

    [Test, Property("Card", "TEST-PLUGIN-LIMIT-START")]
    // Measures elapsed time: tests beside it would stretch the measured time and the 0.5 s start past the limit.
    [NotInParallel]
    public async Task AHungStartFailsAtTheStartLimitAndTheOthersStart()
    {
        using LoaderHarness harness = new("limit-start");
        using LifecycleContexts contexts = new();
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            PluginLoadReport loaded = await harness.LoadAsync([], [
                new TimedPlugin("Time.Fast", gate.Task) { StartTime = TimeSpan.FromMilliseconds(500) },
                new TimedPlugin("Time.Hang", gate.Task) { HangStart = true },
                new TimedPlugin("Time.After", gate.Task),
            ]);
            TimeSpan limit = PluginLimits.TimeoutOf(_Limit(PluginLimits.StartTimeout, LimitValue.Of(1_000)));
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();

            PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
                limit,
                LoaderHarness.Texts, CancellationToken.None);
            TimeSpan elapsed = watch.Elapsed;

            await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Time.Fast").State).IsEqualTo(
                PluginState.Loaded);
            PluginRecord hung = started.Plugins.Single(static record => record.Identity.Name == "Time.Hang");
            await Assert.That(hung.State).IsEqualTo(PluginState.Failed);
            await Assert.That(Expect.NotNull(hung.Reason)).Contains("plugins.startTimeout");
            await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Time.After").State).IsEqualTo(
                PluginState.Loaded);
            // The limit's timer may fire up to one clock tick before the stopwatch reaches 1 s: 50 ms of slack below.
            await Assert.That(elapsed).IsBetween(TimeSpan.FromMilliseconds(950), TimeSpan.FromMilliseconds(2_500));

            // Off: a start of 1.5 s is awaited.
            using LoaderHarness offHarness = new("limit-start-off");
            using LifecycleContexts offContexts = new();
            PluginLoadReport slow = await offHarness.LoadAsync([], [new TimedPlugin("Time.Slow", gate.Task) { StartTime =
                TimeSpan.FromMilliseconds(1_500) }]);
            PluginLoadReport slowStarted = await PluginLifecycle.StartAsync(slow, offHarness.Registry.Disable,
                offContexts.For,
                PluginLimits.TimeoutOf(_Limit(PluginLimits.StartTimeout, LimitValue.Off)), LoaderHarness.Texts,
                    CancellationToken.None);
            await Assert.That(slowStarted.Plugins.Single().State).IsEqualTo(PluginState.Loaded);
        }
        finally
        {
            gate.TrySetResult();
        }
    }

    [Test, Property("Card", "TEST-PLUGIN-LIMIT-STOP")]
    // Measures elapsed time: tests beside it would stretch the measured time and the 0.5 s stop past the limit.
    [NotInParallel]
    public async Task AHungStopIsLeftAtTheStopLimitAndTheOthersStillStop()
    {
        using LoaderHarness harness = new("limit-stop");
        using LifecycleContexts contexts = new();
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            PluginLoadReport loaded = await harness.LoadAsync([], [
                new TimedPlugin("Stop.Before", gate.Task),
                new TimedPlugin("Stop.Fast", gate.Task) { StopTime = TimeSpan.FromMilliseconds(500) },
                new TimedPlugin("Stop.Hang", gate.Task) { HangStop = true },
            ]);
            PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
                TimeSpan.FromSeconds(5),
                LoaderHarness.Texts, CancellationToken.None);
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();

            await PluginLifecycle.StopAsync(started, contexts.For, PluginLimits.TimeoutOf(_Limit(PluginLimits
                .StopTimeout, LimitValue.Of(1_000))),
                LoaderHarness.Texts);
            TimeSpan elapsed = watch.Elapsed;

            LogEntry error = contexts.LogOf("Stop.Hang").Single(static entry => entry.Level == "Error");
            await Assert.That(error.Text).Contains("plugins.stopTimeout");
            await Assert.That(contexts.LogOf("Stop.Fast").Any(static entry => entry.Level == "Error")).IsFalse();
            await Assert.That(contexts.LogOf("Stop.Fast").Select(static entry => entry.Text)).Contains("stop Stop.Fast");
            await Assert.That(contexts.LogOf("Stop.Before").Select(static entry => entry.Text)).Contains("stop Stop.Before");
            // The limit's timer may fire up to one clock tick before the stopwatch reaches 1 s: 50 ms of slack below.
            await Assert.That(elapsed).IsBetween(TimeSpan.FromMilliseconds(950), TimeSpan.FromMilliseconds(2_500));

            // Off: a stop of 1.5 s is awaited.
            using LoaderHarness offHarness = new("limit-stop-off");
            using LifecycleContexts offContexts = new();
            PluginLoadReport slow = await offHarness.LoadAsync([], [new TimedPlugin("Stop.Slow", gate.Task) { StopTime = TimeSpan
                .FromMilliseconds(1_500) }]);
            PluginLoadReport slowStarted = await PluginLifecycle.StartAsync(slow, offHarness.Registry.Disable,
                offContexts.For, TimeSpan.FromSeconds(5),
                LoaderHarness.Texts, CancellationToken.None);
            await PluginLifecycle.StopAsync(slowStarted, offContexts.For, PluginLimits.TimeoutOf(_Limit(PluginLimits
                .StopTimeout, LimitValue.Off)),
                LoaderHarness.Texts);
            await Assert.That(offContexts.LogOf("Stop.Slow").Select(static entry => entry.Text)).Contains("stop Stop.Slow");
        }
        finally
        {
            gate.TrySetResult();
        }
    }

    [Test, Property("Card", "TEST-PLUGIN-LIMIT-CALL")]
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task AHungConfigureFailsAtTheCallLimitAndCommitsNothing()
    {
        using LoaderHarness harness = new("limit-call");
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            TimedPlugin[] plugins =
            [
                new("Call.Fast", gate.Task) { ConfigureTime = TimeSpan.FromMilliseconds(500) },
                new("Call.Hang", gate.Task) { HangConfigure = true },
            ];

            // The forwarding entry types are compiled with Roslyn once per name; compiling them before the watch starts
            // keeps
            // the measured time the load's own, whatever else the test run compiles in parallel.
            _ = InstanceBridge.Register(plugins);
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            PluginLoadReport report = await harness.LoadAsync([], plugins, callTimeout: _Limit(PluginLimits.CallTimeout,
                LimitValue.Of(1_000)));
            TimeSpan elapsed = watch.Elapsed;

            await Assert.That(report.Plugins.Single(static record => record.Identity.Name == "Call.Fast").State).IsEqualTo(
                PluginState.Loaded);
            PluginRecord hung = report.Plugins.Single(static record => record.Identity.Name == "Call.Hang");
            await Assert.That(hung.State).IsEqualTo(PluginState.Failed);
            await Assert.That(Expect.NotNull(hung.Reason)).Contains("plugins.callTimeout");
            await Assert.That(hung.Contributions).IsEmpty();
            await Assert.That(harness.Registry.TryGetSource("TimedCallHang", out _, out _)).IsFalse();
            await Assert.That(harness.Registry.TryGetSource("TimedCallFast", out _, out _)).IsTrue();
            await Assert.That(elapsed).IsLessThan(TimeSpan.FromSeconds(5));

            // Off: a configure of 1.5 s ends Loaded.
            using LoaderHarness offHarness = new("limit-call-off");
            PluginLoadReport slow = await offHarness.LoadAsync([], [new TimedPlugin("Call.Slow", gate.Task) { ConfigureTime =
                TimeSpan.FromMilliseconds(1_500) }],
                callTimeout: _Limit(PluginLimits.CallTimeout, LimitValue.Off));
            await Assert.That(slow.Plugins.Single().State).IsEqualTo(PluginState.Loaded);
        }
        finally
        {
            gate.TrySetResult();
        }
    }
}
