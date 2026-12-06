// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.PluginHosting;

/// <summary>The plugin seam: disabled plugins, fault counts, the once-only report, bounded calls, and the
/// answers.</summary>
internal sealed class PluginContainmentTests
{
    #region Helpers

    /// <summary>A delegate that never completes.</summary>
    private static readonly Func<Task<string>> _Never = static () => new TaskCompletionSource<string>().Task;

    /// <summary>A cached delegate that answers at once.</summary>
    private static readonly Func<string> _Answer = static () => "value";

    /// <summary>The Errors of the hub.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The Errors.</returns>
    private static MessageEntry[] _Errors(CoreHarness harness) => [.. harness.Messages.Read().Where(static entry =>
        entry.Type == MessageType.Error)];

    #endregion

    #region Disabled plugins

    [Test]
    public async Task DisabledPluginIsRefusedWithTheReasonText()
    {
        await using CoreHarness harness = new();

        harness.Containment.MarkDisabled("P", "it hung");

        await Assert.That(harness.Containment.IsDisabled("P", out string? text)).IsTrue();
        await Assert.That(text).IsEqualTo("plugin P is disabled: it hung");
        await Assert.That(harness.Containment.IsDisabled("Q", out _)).IsFalse();
        await Assert.That(_Errors(harness).Single().Source).IsEqualTo("plugin P");
    }

    [Test]
    public async Task MarkDisabledRaisesOnceAndFirstReasonWins()
    {
        await using CoreHarness harness = new();
        List<string> reasons = [];
        harness.Containment.Disabled += (_, reason) => reasons.Add(reason);
        harness.Containment.Disabled += static (_, _) => throw new InvalidOperationException("handler boom");

        harness.Containment.MarkDisabled("P", "first");
        harness.Containment.MarkDisabled("P", "second");

        await Assert.That(reasons).IsEquivalentTo(["first"]);
        _ = harness.Containment.IsDisabled("P", out string? text);
        await Assert.That(text).EndsWith("first");
        await Assert.That(_Errors(harness).Count(static error => error.Text.Contains("handler boom", StringComparison.Ordinal)))
            .IsEqualTo(1);
    }

    [Test]
    public async Task RacingDisablesOfOnePluginRaiseOnceAndKeepOneReason()
    {
        await using CoreHarness harness = new();
        int raised = 0;
        harness.Containment.Disabled += (_, _) => Interlocked.Increment(ref raised);

        // Eight threads disable two plugins at once, each with its own reason.
        using Barrier start = new(8);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(thread => Task.Run(() =>
        {
            start.SignalAndWait();
            harness.Containment.MarkDisabled(thread % 2 == 0 ? "P" : "Q", Invariant($"reason {thread}"));
        })));

        _ = harness.Containment.IsDisabled("P", out string? first);
        _ = harness.Containment.IsDisabled("Q", out string? second);
        await Assert.That(raised).IsEqualTo(2);
        await Assert.That(_Errors(harness).Length).IsEqualTo(2);
        await Assert.That(first).StartsWith("plugin P is disabled: reason ");
        await Assert.That(second).StartsWith("plugin Q is disabled: reason ");
    }

    [Test]
    [Category("Slow")] // Slow by design: a call hangs until the 1 s call limit.
    public async Task PluginFaultedDisablesThePlugin()
    {
        await using CoreHarness harness = new();
        harness.SetLimit(PluginLimits.AbandonedCalls, "1");

        PluginCallResult<string> hung = await harness.Containment.RunTaskAsync("P", "c1", _Never);
        PluginCallResult<string> refused = await harness.Containment.RunTaskAsync("P", "c2", _Never);

        await Assert.That(hung.TimedOut).IsTrue();
        await Assert.That(refused.Refused).IsTrue();
        await Assert.That(harness.Containment.IsDisabled("P", out _)).IsTrue();
    }

    [Test]
    [Category("Slow")] // Slow by design: a call hangs until the 1 s call limit.
    public async Task TheRefusedCallAfterThePluginFaultedAddsNoSecondError()
    {
        await using CoreHarness harness = new();
        harness.SetLimit(PluginLimits.AbandonedCalls, "1");

        _ = await harness.Containment.RunTaskAsync("P", "c1", _Never);
        _ = await harness.Containment.RunTaskAsync("P", "c2", _Never);

        MessageEntry[] errors = _Errors(harness);
        await Assert.That(errors.Count(static error => error.Text.Contains("is disabled", StringComparison.Ordinal))).IsEqualTo(1);
        await Assert.That(errors.Length).IsEqualTo(2);
    }

    [Test]
    [Category("Slow")] // Slow by design: a call hangs until the 1 s call limit.
    public async Task GuardAndCallsAreBuiltFromTheLiveLimits()
    {
        await using CoreHarness harness = new();
        harness.SetLimit(PluginLimits.AbandonedCalls, "2");
        _ = await harness.Containment.RunTaskAsync("P", "c1", _Never);
        bool disabledAtTwo = harness.Containment.IsDisabled("P", out _);

        harness.SetLimit(PluginLimits.AbandonedCalls, "1");
        PluginCallResult<string> next = await harness.Containment.RunTaskAsync("P", "c2", _Never);

        await Assert.That(disabledAtTwo).IsFalse();
        await Assert.That(next.Refused).IsTrue();
    }

    #endregion

    #region Faults

    [Test]
    public async Task FaultsAreCountedEveryTimeButReportedOncePerContributor()
    {
        await using CoreHarness harness = new();
        int counted = 0;
        harness.Containment.FaultCounted += _ => counted++;

        for (int index = 0; index < 3; index++)
        {
            _ = await harness.Containment.RunTaskAsync<string>("P", "c1", static () => throw new InvalidOperationException(
                "boom"));
        }

        _ = await harness.Containment.RunAsync<string>("P", "c2", static () => throw new InvalidOperationException("boom"));

        await Assert.That(harness.Containment.FaultsOf("P")).IsEqualTo(4);
        await Assert.That(counted).IsEqualTo(4);
        await Assert.That(_Errors(harness).Length).IsEqualTo(2);
        await Assert.That(harness.Containment.FaultsOf("Q")).IsEqualTo(0);
    }

    [Test]
    public async Task AFailedCallIsNoFaultWhenItsCallerCancelled()
    {
        await using CoreHarness harness = new();
        int counted = 0;
        harness.Containment.FaultCounted += _ => counted++;
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();
        using CancellationTokenSource live = new();

        PluginCallResult<string> byCancelledCaller = await harness.Containment.RunTaskAsync<string>("P", "c1",
            static () => throw new OperationCanceledException(), cancelled.Token);
        int afterCancelled = harness.Containment.FaultsOf("P");
        PluginCallResult<string> byLiveCaller = await harness.Containment.RunTaskAsync<string>("P", "c1",
            static () => throw new OperationCanceledException(), live.Token);

        await Assert.That(byCancelledCaller.Succeeded).IsFalse();
        await Assert.That(byLiveCaller.Succeeded).IsFalse();
        await Assert.That(afterCancelled).IsEqualTo(0);
        await Assert.That(harness.Containment.FaultsOf("P")).IsEqualTo(1);
        await Assert.That(counted).IsEqualTo(1);
    }

    [Test]
    public async Task RefusalsAreNotCountedAsFaults()
    {
        await using CoreHarness harness = new();
        harness.SetLimit(PluginLimits.AbandonedCalls, "1");
        harness.Containment.MarkDisabled("P", "manual");

        bool read = harness.Containment.TryRead("P", "c1", _Answer, out string? value);

        await Assert.That(read).IsFalse();
        await Assert.That(value).IsNull();
        await Assert.That(harness.Containment.FaultsOf("P")).IsEqualTo(0);
    }

    [Test]
    public async Task TryReadContainsAnExceptionAndReports()
    {
        await using CoreHarness harness = new();

        bool read = harness.Containment.TryRead<string>("P", "status item", static () => throw new InvalidOperationException("boom"),
            out _);
        bool ok = harness.Containment.TryRead("P", "other", _Answer, out string? value);

        await Assert.That(read).IsFalse();
        await Assert.That(ok).IsTrue();
        await Assert.That(value).IsEqualTo("value");
        await Assert.That(harness.Containment.FaultsOf("P")).IsEqualTo(1);
        await Assert.That(_Errors(harness).Single().Source).IsEqualTo("plugin P");
    }

    [Test]
    public async Task TryReadOfADisabledPluginReturnsFalseWithoutCalling()
    {
        await using CoreHarness harness = new();
        harness.Containment.MarkDisabled("P", "manual");
        int calls = 0;

        bool read = harness.Containment.TryRead("P", "c", () => ++calls, out int _);

        await Assert.That(read).IsFalse();
        await Assert.That(calls).IsEqualTo(0);
    }

    [Test]
    public async Task SuccessPathAllocatesNothing()
    {
        await using CoreHarness harness = new();
        _ = harness.Containment.TryRead("P", "c", _Answer, out string? _);
        long smallest = long.MaxValue;

        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < 1_000; index++)
            {
                _ = harness.Containment.TryRead("P", "c", _Answer, out string? _);
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await Assert.That(smallest).IsEqualTo(0);
    }

    #endregion

    #region Answers

    [Test]
    public async Task TimeoutTextFormatsSecondsWithoutTrailingZeros()
    {
        await using CoreHarness harness = new();
        string whole = harness.Containment.TimeoutText("a.b", "P");

        harness.SetLimit(PluginLimits.CallTimeout, "1500 ms");
        string fraction = harness.Containment.TimeoutText("a.b", "P");

        await Assert.That(whole).IsEqualTo("a.b did not answer within 1 s: P may be stuck");
        await Assert.That(fraction).IsEqualTo("a.b did not answer within 1.5 s: P may be stuck");
    }

    [Test]
    public async Task ToAnswerMapsRefusedTimedOutAndThrown()
    {
        await using CoreHarness harness = new();

        CommandResult<Done> refused = harness.Containment.ToAnswer<Done>("a.b", "P", new(false, false, true, default, "refused by the limit"));
        CommandResult<Done> timedOut = harness.Containment.ToAnswer<Done>("a.b", "P", new(false, true, false, default,
            null));
        CommandResult<Done> thrown = harness.Containment.ToAnswer<Done>("a.b", "P", new(false, false, false, default, "boom"));
        harness.Containment.MarkDisabled("P", "hung");
        CommandResult<Done> disabled = harness.Containment.ToAnswer<Done>("a.b", "P", new(false, false, true, default, "refused by the limit"));

        await Assert.That(refused.Error).IsEqualTo(new CommandError(CommandErrorCode.Failed, "refused by the limit"));
        await Assert.That(timedOut.Error.Message).IsEqualTo("a.b did not answer within 1 s: P may be stuck");
        await Assert.That(thrown.Error.Message).IsEqualTo("a.b failed: see the Messages page");
        await Assert.That(disabled.Error.Message).IsEqualTo("plugin P is disabled: hung");
    }

    #endregion
}
