// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The guard around application calls into plugin delegates: containment, time bound, refusal, and once-only
/// reports.</summary>
internal sealed class PluginGuardTests
{
    #region Helpers

    /// <summary>The hit sentences of the guard tests.</summary>
    private static readonly PluginLimitTexts _Texts = PluginLimitTexts.WithChangeHint(static _ => "Change it in the test.");

    /// <summary>A live limit at a value.</summary>
    private static Limit _Limit(LimitDefinition definition, LimitValue value)
    {
        LimitWriter writer = new(definition);
        _ = writer.TrySet(value, out _);
        return writer.Limit;
    }

    /// <summary>A guard with the default limits.</summary>
    private static PluginGuard _Guard() => new(new PluginCalls(), new LimitWriter(PluginLimits.CallTimeout).Limit,
        _Texts);

    /// <summary>An out-of-memory exception made by reflection: the runtime reserves the type for itself, and the test
    /// only needs
    /// an instance to prove the guard lets it pass.</summary>
    private static OutOfMemoryException _OutOfMemory() => Activator.CreateInstance<OutOfMemoryException>();

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-PLUGIN-CALLS-GUARDED")]
    [NotInParallel(nameof(PluginGuardTests))]
    [Category("Slow")] // Slow by design: two hung calls wait one second each.
    public async Task AThrowingAHangingAndARepeatedlyHangingCallbackCostOnlyThatPlugin()
    {
        PluginCalls calls = new(_Limit(PluginLimits.AbandonedCalls, LimitValue.Of(2)), _Texts);
        int faulted = 0;
        calls.PluginFaulted += (_, _) => Interlocked.Increment(ref faulted);
        PluginGuard guard = new(calls, _Limit(PluginLimits.CallTimeout, LimitValue.Of(1_000)), _Texts);
        List<string> reports = [];
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            // A throw: a failed result with its reason and one report naming the plugin.
            PluginCallResult thrown = await guard.RunAsync("Test.Guarded", "command throw", () => throw new InvalidOperationException("boom"),
                reports.Add);
            await Assert.That(thrown.Succeeded).IsFalse();
            await Assert.That(thrown.Reason).IsEqualTo("InvalidOperationException: boom");
            await Assert.That(reports.Single()).Contains("Test.Guarded");

            // A hang: TimedOut after about one second; the next call of the plugin returns at once.
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            PluginCallResult first = await guard.RunAsync("Test.Guarded", "command hang", () => gate.Task, reports.Add);
            await Assert.That(first.TimedOut).IsTrue();
            await Assert.That(watch.Elapsed).IsBetween(TimeSpan.FromMilliseconds(900), TimeSpan.FromMilliseconds(
                2_000));
            watch.Restart();
            PluginCallResult quick = await guard.RunAsync("Test.Guarded", "command ping", static () => Task.CompletedTask, reports.Add);
            await Assert.That(quick.Succeeded).IsTrue();
            await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromMilliseconds(500));

            // A second hang: two abandoned; the third call is refused at once and the plugin is faulted once.
            PluginCallResult second = await guard.RunAsync("Test.Guarded", "command hang", () => gate.Task, reports.Add);
            await Assert.That(second.TimedOut).IsTrue();
            watch.Restart();
            PluginCallResult refused = await guard.RunAsync("Test.Guarded", "command ping", static () => Task.CompletedTask, reports.Add);
            await Assert.That(refused.Refused).IsTrue();
            await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromMilliseconds(500));
            await Assert.That(Expect.NotNull(refused.Reason)).Contains("plugins.abandonedCalls");
            await Assert.That(refused.Reason!).Contains("Test.Guarded");
            await Assert.That(Volatile.Read(ref faulted)).IsEqualTo(1);

            // A bystander is not affected.
            PluginCallResult bystander = await guard.RunAsync("Test.Bystander", "command ping", static () => Task.CompletedTask, reports.Add);
            await Assert.That(bystander.Succeeded).IsTrue();
        }
        finally
        {
            gate.TrySetResult();
        }

        await Assert.That(SpinWait.SpinUntil(() => calls.AbandonedCount("Test.Guarded") == 0, TimeSpan.FromSeconds(5))).IsTrue();
    }

    [Test, Property("Card", "TEST-PLUGIN-CALLS-GUARDED-ONCE")]
    public async Task ACallbackThatAlwaysThrowsIsReportedOncePerContributor()
    {
        PluginGuard guard = _Guard();
        List<string> reports = [];

        for (int round = 0; round < 3; round++)
        {
            await Assert.That(guard.TryCall("Test.Guarded", "status item", static () => throw new InvalidOperationException("boom"), reports.Add))
                .IsFalse();
        }

        await Assert.That(reports.Count).IsEqualTo(1);
        await Assert.That(guard.FaultCount("Test.Guarded")).IsEqualTo(3);
        _ = guard.TryCall("Test.Guarded", "menu entry", static () => throw new InvalidOperationException("boom"), reports.Add);
        await Assert.That(reports.Count).IsEqualTo(2);
        _ = guard.TryCall("Test.Other", "status item", static () => throw new InvalidOperationException("boom"), reports.Add);
        await Assert.That(reports.Count).IsEqualTo(3);
        _ = guard.TryCall("TEST.GUARDED", "status item", static () => throw new InvalidOperationException("boom"), reports.Add);
        await Assert.That(reports.Count).IsEqualTo(3);
        await Assert.That(guard.FaultCount("Test.Guarded")).IsEqualTo(5);

        // An out-of-memory condition is not swallowed and makes no report.
        List<string> oomReports = [];
        await Assert.That(() => guard.TryCall("Test.Oom", "status item", static () => throw _OutOfMemory(), oomReports.Add))
            .Throws<OutOfMemoryException>();
        await Assert.That(oomReports).IsEmpty();

        // A value only when the callback returned.
        await Assert.That(guard.TryCall("Test.Value", "reader", static () => 42, out int value, reports.Add)).IsTrue();
        await Assert.That(value).IsEqualTo(42);
        await Assert.That(guard.TryCall<int>("Test.Value", "reader", static () => throw new InvalidOperationException("boom"),
            out int failed, reports.Add))
            .IsFalse();
        await Assert.That(failed).IsEqualTo(0);

        // Argument guards.
        await Assert.That(() => guard.TryCall(" ", "status item", static () => { }, reports.Add)).Throws<ArgumentException>();
        await Assert.That(() => guard.TryCall("Test.Guarded", " ", static () => { }, reports.Add)).Throws<ArgumentException>();
        await Assert.That(() => guard.TryCall("Test.Guarded", "status item", null!, reports.Add))
            .Throws<ArgumentNullException>(); // deliberate null
        await Assert.That(() => guard.TryCall("Test.Guarded", "status item", static () => { }, null!))
            .Throws<ArgumentNullException>(); // deliberate null
    }

    #endregion

    #region Code tests

    [Test]
    public async Task RunAsyncReportsAThrowOnce()
    {
        PluginGuard guard = _Guard();
        List<string> reports = [];

        _ = await guard.RunAsync("Test.Guarded", "handler", static () => throw new InvalidOperationException("boom"), reports.Add);
        _ = await guard.RunAsync("Test.Guarded", "handler", static () => throw new InvalidOperationException("boom"), reports.Add);

        await Assert.That(reports.Count).IsEqualTo(1);
        await Assert.That(guard.FaultCount("Test.Guarded")).IsEqualTo(2);
    }

    [Test]
    [NotInParallel(nameof(PluginGuardTests))]
    [Category("Slow")] // Slow by design: two timeouts of one second.
    public async Task RunAsyncReportsATimeoutOnce()
    {
        PluginGuard guard = new(new PluginCalls(), _Limit(PluginLimits.CallTimeout, LimitValue.Of(1_000)), _Texts);
        List<string> reports = [];
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            PluginCallResult<int> first = await guard.RunAsync("Test.Guarded", "reader", async () => { await gate.Task; return 1; },
                reports.Add);
            PluginCallResult<int> second = await guard.RunAsync("Test.Guarded", "reader", async () => { await gate.Task; return 1; },
                reports.Add);

            await Assert.That(first.TimedOut && second.TimedOut).IsTrue();
            await Assert.That(reports.Single()).Contains("plugins.callTimeout");
        }
        finally
        {
            gate.TrySetResult();
        }
    }

    [Test]
    public async Task RunAsyncReportsARefusalOnceAndPassesTheValue()
    {
        PluginCalls calls = new(_Limit(PluginLimits.AbandonedCalls, LimitValue.Of(1)), _Texts);
        PluginGuard guard = new(calls, new LimitWriter(PluginLimits.CallTimeout).Limit, _Texts);
        List<string> reports = [];

        PluginCallResult<int> value = await guard.RunAsync("Test.Value", "reader", static () => Task.FromResult(7), reports.Add);

        await Assert.That(value.Succeeded).IsTrue();
        await Assert.That(value.Value).IsEqualTo(7);
        await Assert.That(reports).IsEmpty();
    }

    [Test]
    public async Task ReportTextNamesPluginAndContributor()
    {
        PluginGuard guard = _Guard();
        List<string> reports = [];

        _ = guard.TryCall("Test.Guarded", "status item clock", static () => throw new InvalidOperationException("boom"), reports.Add);

        await Assert.That(reports.Single()).IsEqualTo("status item clock of plugin 'Test.Guarded': InvalidOperationException: boom");
    }

    [Test]
    public async Task FaultCountIsZeroForAPluginWithoutAProblem() =>
        await Assert.That(_Guard().FaultCount("Test.Clean")).IsEqualTo(0);

    [Test]
    [NotInParallel(nameof(PluginGuardTests))]
    [Category("Slow")] // Slow by design: one timeout of one second.
    public async Task TheLimitIsReadLive()
    {
        LimitWriter writer = new(PluginLimits.CallTimeout);
        PluginGuard guard = new(new PluginCalls(), writer.Limit, _Texts);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            _ = writer.TrySet(LimitValue.Of(1_000), out _);
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            PluginCallResult result = await guard.RunAsync("Test.Live", "handler", () => gate.Task, static _ => { });

            await Assert.That(result.TimedOut).IsTrue();
            await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(10));
        }
        finally
        {
            gate.TrySetResult();
        }
    }

    [Test]
    public async Task ConstructorArgumentGuards()
    {
        Limit callTimeout = new LimitWriter(PluginLimits.CallTimeout).Limit;

        await Assert.That(() => new PluginGuard(null!, callTimeout, _Texts))
            .Throws<ArgumentNullException>(); // deliberate null
        await Assert.That(() => new PluginGuard(new(), null!, _Texts))
            .Throws<ArgumentNullException>(); // deliberate null
        await Assert.That(() => new PluginGuard(new(), callTimeout, null!))
            .Throws<ArgumentNullException>(); // deliberate null
        await Assert.That(() => new PluginGuard(new(), new LimitWriter(PluginLimits.StartTimeout).Limit, _Texts))
            .Throws<ArgumentException>();
    }

    #endregion
}
