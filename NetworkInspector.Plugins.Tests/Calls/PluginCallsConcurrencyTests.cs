// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The abandoned-call counter under 64 concurrent callers: exact, never negative, and one fault
/// event.</summary>
[NotInParallel(nameof(PluginCallsConcurrencyTests))] // wall-clock waits and many pool threads
[Category("Slow")] // Slow by design: two rounds of one-second timeouts.
internal sealed class PluginCallsConcurrencyTests
{
    /// <summary>The hit sentences of the tests.</summary>
    private static readonly PluginLimitTexts _Texts = PluginLimitTexts.WithChangeHint(static _ => "Change it in the test.");

    /// <summary>A live limit at a value.</summary>
    private static Limit _Limit(LimitDefinition definition, LimitValue value)
    {
        LimitWriter writer = new(definition);
        _ = writer.TrySet(value, out _);
        return writer.Limit;
    }

    /// <summary>Starts 64 hanging calls together through a barrier and returns their results.</summary>
    private static async Task<PluginCallResult[]> _HangSixtyFourAsync(PluginCalls calls, Task gate)
    {
        // The gate is awaited (a pool thread is only held while the call starts); the barrier releases all callers
        // together.
        using Barrier barrier = new(64);
        Task<PluginCallResult>[] tasks = new Task<PluginCallResult>[64];
        for (int index = 0; index < tasks.Length; index++)
        {
            tasks[index] = Task.Run(async () =>
            {
                barrier.SignalAndWait();
                return await calls.RunTaskAsync("Test.Guarded", () => gate, TimeSpan.FromSeconds(1), _Texts.CallTimeout);
            });
        }

        return await Task.WhenAll(tasks);
    }

    [Test, Property("Card", "TEST-PLUGIN-CALLS-COUNTER")]
    public async Task TheCounterIsExactUnderConcurrencyAndTheFaultIsRaisedOnce()
    {
        // Round 1: limit 1,000, every call accepted and abandoned.
        TaskCompletionSource firstGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        PluginCalls wide = new(_Limit(PluginLimits.AbandonedCalls, LimitValue.Of(1_000)), _Texts);
        PluginCallResult[] first = await _HangSixtyFourAsync(wide, firstGate.Task);
        await Assert.That(first.All(static result => result.TimedOut)).IsTrue();
        await Assert.That(wide.AbandonedCount("Test.Guarded")).IsEqualTo(64);
        firstGate.SetResult();
        await Assert.That(SpinWait.SpinUntil(() => wide.AbandonedCount("Test.Guarded") <= 0, TimeSpan.FromSeconds(5))).IsTrue();
        await Assert.That(wide.AbandonedCount("Test.Guarded")).IsEqualTo(0);

        // Round 2: limit 8; the admission is not atomic with the start, so concurrent callers may overshoot by their
        // number.
        TaskCompletionSource secondGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        PluginCalls narrow = new(_Limit(PluginLimits.AbandonedCalls, LimitValue.Of(8)), _Texts);
        int faulted = 0;
        narrow.PluginFaulted += (_, _) => Interlocked.Increment(ref faulted);
        PluginCallResult[] second = await _HangSixtyFourAsync(narrow, secondGate.Task);
        int timedOut = second.Count(static result => result.TimedOut);
        int refused = second.Count(static result => result.Refused);
        secondGate.SetResult();

        await Assert.That(timedOut).IsBetween(8, 64);
        await Assert.That(timedOut + refused).IsEqualTo(64);
        if (refused > 0)
        {
            await Assert.That(Volatile.Read(ref faulted)).IsEqualTo(1);
        }

        // A later call of a plugin at the limit is refused, so the fault event is raised for sure, and only once.
        TaskCompletionSource thirdGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        PluginCalls bounded = new(_Limit(PluginLimits.AbandonedCalls, LimitValue.Of(8)), _Texts);
        int boundedFaults = 0;
        bounded.PluginFaulted += (_, _) => Interlocked.Increment(ref boundedFaults);
        _ = await _HangSixtyFourAsync(bounded, thirdGate.Task);
        PluginCallResult late = await bounded.RunAsync("Test.Guarded", static () => { }, TimeSpan.FromSeconds(1), _Texts
            .CallTimeout);
        PluginCallResult later = await bounded.RunAsync("Test.Guarded", static () => { }, TimeSpan.FromSeconds(1), _Texts
            .CallTimeout);
        thirdGate.SetResult();
        await Assert.That(late.Refused && later.Refused).IsTrue();
        await Assert.That(Volatile.Read(ref boundedFaults)).IsEqualTo(1);
        await Assert.That(SpinWait.SpinUntil(() => narrow.AbandonedCount("Test.Guarded") == 0 && bounded.AbandonedCount("Test.Guarded") == 0,
            TimeSpan.FromSeconds(5))).IsTrue();
    }

    [Test]
    public async Task SerializedFaultHandlerDisablesBothConcurrentlyFaultingPlugins()
    {
        using LoaderHarness harness = new("calls-concurrent-faults");
        await harness.LoadAsync([], [
            new ScriptedPlugin("Fault.A", static b => b.AddSource(ScriptedPlugin.Source("FaultKindA"))),
            new ScriptedPlugin("Fault.B", static b => b.AddSource(ScriptedPlugin.Source("FaultKindB"))),
        ]);

        PluginCalls calls = new(_Limit(PluginLimits.AbandonedCalls, LimitValue.Of(1)), _Texts);
        Lock faultWriter = new();
        calls.PluginFaulted += (_, fault) =>
        {
            lock (faultWriter)
            {
                harness.Registry.Disable(fault.PluginName, fault.Reason);
            }
        };

        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Task.WhenAll(
            calls.RunTaskAsync("Fault.A", () => gate.Task, TimeSpan.FromMilliseconds(50), _Texts.CallTimeout).AsTask(),
            calls.RunTaskAsync("Fault.B", () => gate.Task, TimeSpan.FromMilliseconds(50), _Texts.CallTimeout).AsTask());

        using Barrier barrier = new(2);
        await Task.WhenAll(
            Task.Run(async () =>
            {
                barrier.SignalAndWait();
                return await calls.RunAsync("Fault.A", static () => { }, TimeSpan.FromSeconds(1), _Texts.CallTimeout);
            }),
            Task.Run(async () =>
            {
                barrier.SignalAndWait();
                return await calls.RunAsync("Fault.B", static () => { }, TimeSpan.FromSeconds(1), _Texts.CallTimeout);
            }));

        gate.SetResult();
        await Assert.That(harness.Registry.TryGetSource("FaultKindA", out _, out _)).IsFalse();
        await Assert.That(harness.Registry.TryGetSource("FaultKindB", out _, out _)).IsFalse();
        await Assert.That(SpinWait.SpinUntil(
            () => calls.AbandonedCount("Fault.A") == 0 && calls.AbandonedCount("Fault.B") == 0,
            TimeSpan.FromSeconds(5))).IsTrue();
    }
}
