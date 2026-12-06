// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The limit <c>plugins.abandonedCalls</c>: refusal at the bound, recovery when a call ends, off never
/// refuses, the range.</summary>
[NotInParallel(nameof(PluginCallLimitTests))] // wall-clock waits
[Category("Slow")] // Slow by design: rounds of one-second timeouts.
internal sealed class PluginCallLimitTests
{
    /// <summary>The hit sentences of the tests.</summary>
    private static readonly PluginLimitTexts _Texts = PluginLimitTexts.WithChangeHint(static _ => "Change it in the test.");

    /// <summary>A hanging call on its own gate.</summary>
    private static Task<PluginCallResult> _Hang(PluginCalls calls, Task gate) =>
        calls.RunTaskAsync("Test.Hangs", () => gate, TimeSpan.FromSeconds(1), _Texts.CallTimeout).AsTask();

    [Test, Property("Card", "TEST-PLUGIN-LIMIT-ABANDONED")]
    public async Task TheThirdHungCallIsRefusedAtTwoAndOffNeverRefuses()
    {
        LimitWriter writer = new(PluginLimits.AbandonedCalls);
        _ = writer.TrySet(LimitValue.Of(2), out _);
        PluginCalls calls = new(writer.Limit, _Texts);
        TaskCompletionSource first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource second = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource rest = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            // Two hanging calls together: one second for both.
            PluginCallResult[] hung = await Task.WhenAll(_Hang(calls, first.Task), _Hang(calls, second.Task));
            await Assert.That(hung.All(static result => result.TimedOut)).IsTrue();

            PluginCallResult refused = await _Hang(calls, rest.Task);
            await Assert.That(refused.Refused).IsTrue();
            await Assert.That(Expect.NotNull(refused.Reason)).Contains("plugins.abandonedCalls");
            await Assert.That(refused.Reason!).Contains("Limit: 2");

            // One abandoned call ends: the count is 1 and a new call is accepted (and hangs again).
            first.SetResult();
            await Assert.That(SpinWait.SpinUntil(() => calls.AbandonedCount("Test.Hangs") == 1, TimeSpan.FromSeconds(5)))
                .IsTrue();
            PluginCallResult accepted = await _Hang(calls, rest.Task);
            await Assert.That(accepted.TimedOut).IsTrue();

            // Off: six hanging calls, none refused.
            _ = writer.TrySet(LimitValue.Off, out _);
            PluginCallResult[] off = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => _Hang(calls, rest.Task)));
            await Assert.That(off.Any(static result => result.Refused)).IsFalse();
        }
        finally
        {
            first.TrySetResult();
            second.TrySetResult();
            rest.TrySetResult();
        }

        // The definition: default 8, range 1 to 1,000.
        await Assert.That(PluginLimits.AbandonedCalls.Default).IsEqualTo(8L);
        await Assert.That(PluginLimits.AbandonedCalls.TryValidate(LimitValue.Of(0), out _)).IsFalse();
        await Assert.That(PluginLimits.AbandonedCalls.TryValidate(LimitValue.Of(1_001), out _)).IsFalse();
        await Assert.That(PluginLimits.AbandonedCalls.TryValidate(LimitValue.Of(1), out _)).IsTrue();
        await Assert.That(PluginLimits.AbandonedCalls.TryValidate(LimitValue.Of(1_000), out _)).IsTrue();
    }
}
