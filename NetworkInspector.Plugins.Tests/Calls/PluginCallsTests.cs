// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>One bounded call into plugin code: values, failures, timeouts, the abandoned-call accounting, and argument
/// checks.</summary>
internal sealed class PluginCallsTests
{
    #region Helpers

    /// <summary>The hit sentences of the tests.</summary>
    private static readonly PluginLimitTexts _Texts = PluginLimitTexts.WithChangeHint(static _ => "Change it in the test.");

    /// <summary>A short wait for the hang cases; the unit tests stay fast.</summary>
    private static readonly TimeSpan _Short = TimeSpan.FromMilliseconds(20);

    /// <summary>A live <c>plugins.abandonedCalls</c> at a value.</summary>
    private static Limit _Abandoned(long value)
    {
        LimitWriter writer = new(PluginLimits.AbandonedCalls);
        _ = writer.TrySet(LimitValue.Of(value), out _);
        return writer.Limit;
    }

    /// <summary>Waits until the count of a plugin is the expected value (a bounded poll of one counter, not a
    /// sleep).</summary>
    private static bool _CountIs(PluginCalls calls, string plugin, int expected) =>
        SpinWait.SpinUntil(() => calls.AbandonedCount(plugin) == expected, TimeSpan.FromSeconds(5));

    #endregion

    #region Results

    [Test]
    public async Task AValueIsReturned()
    {
        PluginCallResult<int> result = await new PluginCalls().RunAsync("Test.Value", static () => 42, TimeSpan.FromSeconds(5),
            _Texts.CallTimeout);

        await Assert.That(result).IsEqualTo(new PluginCallResult<int>(true, false, false, 42, null));
    }

    [Test]
    public async Task AThrowIsAFailureWithTypeAndMessage()
    {
        PluginCallResult result = await new PluginCalls().RunAsync("Test.Throws", static () => throw new InvalidOperationException(
            "boom"),
            TimeSpan.FromSeconds(5), _Texts.CallTimeout);

        await Assert.That(result).IsEqualTo(new PluginCallResult(false, false, false, "InvalidOperationException: boom"));
    }

    [Test]
    public async Task ThePluginsOwnTimeoutExceptionIsAFailureNotATimeout()
    {
        PluginCallResult result = await new PluginCalls().RunAsync("Test.Throws", static () => throw new TimeoutException("own"),
            TimeSpan.FromSeconds(5), _Texts.CallTimeout);

        await Assert.That(result.TimedOut).IsFalse();
        await Assert.That(result.Reason).IsEqualTo("TimeoutException: own");
    }

    [Test]
    public async Task ATimeoutIsTimedOutWithTheText()
    {
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        PluginCallResult result = await new PluginCalls().RunTaskAsync("Test.Hangs", () => gate.Task, _Short, _Texts.CallTimeout);
        gate.SetResult();

        await Assert.That(result.TimedOut).IsTrue();
        await Assert.That(result.Reason).IsEqualTo(_Texts.CallTimeout("Test.Hangs", _Short));
    }

    [Test]
    public async Task AnInfiniteTimeoutWaitsForTheCall()
    {
        PluginCallResult result = await new PluginCalls().RunTaskAsync("Test.Slow", static () => Task.Delay(50), Timeout
            .InfiniteTimeSpan,
            _Texts.CallTimeout);

        await Assert.That(result.Succeeded).IsTrue();
    }

    [Test]
    public async Task RunTaskAsyncWaitsForTheReturnedTask()
    {
        PluginCallResult<int> result = await new PluginCalls().RunTaskAsync("Test.Async", static async () =>
        {
            await Task.Delay(50);
            return 7;
        }, TimeSpan.FromSeconds(5), _Texts.CallTimeout);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Value).IsEqualTo(7);
    }

    #endregion

    #region Arguments

    [Test]
    public async Task ArgumentsAreChecked()
    {
        PluginCalls calls = new();

        await Assert.That(async () => await calls.RunAsync("Test.Zero", static () => { }, TimeSpan.Zero, _Texts.CallTimeout))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await calls.RunAsync(" ", static () => { }, TimeSpan.FromSeconds(1), _Texts
            .CallTimeout))
            .Throws<ArgumentException>();
        await Assert.That(async () => await calls.RunAsync("Test.Null", null!, TimeSpan.FromSeconds(1), _Texts
            .CallTimeout)) // deliberate null
            .Throws<ArgumentNullException>();
        await Assert.That(async () => await calls.RunAsync("Test.Null", static () => { }, TimeSpan.FromSeconds(1),
            null!)) // deliberate null
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ALimitWithoutTextsIsRefused() =>
        await Assert.That(() => new PluginCalls(_Abandoned(8))).Throws<ArgumentNullException>();

    [Test]
    public async Task AWrongLimitDefinitionIsRefused() =>
        await Assert.That(() => new PluginCalls(new LimitWriter(PluginLimits.CallTimeout).Limit, _Texts))
            .Throws<ArgumentException>();

    #endregion

    #region Accounting

    [Test]
    public async Task ARefusedCallIsNotStartedAndCarriesTheHitSentence()
    {
        PluginCalls calls = new(_Abandoned(1), _Texts);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int started = 0;
        try
        {
            _ = await calls.RunTaskAsync("Test.Refused", () => gate.Task, _Short, _Texts.CallTimeout);
            PluginCallResult refused = await calls.RunAsync("Test.Refused", () => { _ = Interlocked.Increment(ref started); },
                _Short, _Texts.CallTimeout);

            await Assert.That(refused.Refused).IsTrue();
            await Assert.That(Volatile.Read(ref started)).IsEqualTo(0);
            await Assert.That(refused.Reason).IsEqualTo(_Texts.AbandonedCalls("Test.Refused", LimitValue.Of(1)));
        }
        finally
        {
            gate.SetResult();
        }
    }

    [Test]
    public async Task TheCountFallsWhenAnAbandonedCallEnds()
    {
        PluginCalls calls = new();
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = await calls.RunTaskAsync("Test.Count", () => gate.Task, _Short, _Texts.CallTimeout);
        await Assert.That(calls.AbandonedCount("Test.Count")).IsEqualTo(1);
        gate.SetResult();

        await Assert.That(_CountIs(calls, "Test.Count", 0)).IsTrue();
    }

    [Test]
    public async Task AnAbandonedCallThatThrowsLaterStillDecrementsAndIsObserved()
    {
        PluginCalls calls = new();
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int unobserved = 0;
        EventHandler<UnobservedTaskExceptionEventArgs> handler = (_, args) =>
        {
            if (args.Exception.InnerExceptions.Any(static inner => inner.Message == "late boom"))
            {
                Interlocked.Increment(ref unobserved);
            }
        };
        TaskScheduler.UnobservedTaskException += handler;
        try
        {
            _ = await calls.RunTaskAsync("Test.Late", () => gate.Task, _Short, _Texts.CallTimeout);
            gate.SetException(new InvalidOperationException("late boom"));

            await Assert.That(_CountIs(calls, "Test.Late", 0)).IsTrue();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Assert.That(Volatile.Read(ref unobserved)).IsEqualTo(0);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= handler;
        }
    }

    [Test]
    public async Task TheEventIsRaisedOncePerPluginAndPluginsCountApartIgnoringCase()
    {
        PluginCalls calls = new(_Abandoned(1), _Texts);
        List<string> faulted = [];
        calls.PluginFaulted += (_, args) => faulted.Add(args.PluginName);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            _ = await calls.RunTaskAsync("Test.A", () => gate.Task, _Short, _Texts.CallTimeout);
            _ = await calls.RunAsync("TEST.A", static () => { }, _Short, _Texts.CallTimeout);
            _ = await calls.RunAsync("test.a", static () => { }, _Short, _Texts.CallTimeout);
            // The other plugin's call gets a generous limit: it proves that Test.B is not refused, not how fast the
            // pool is.
            PluginCallResult other = await calls.RunAsync("Test.B", static () => { }, TimeSpan.FromSeconds(30), _Texts
                .CallTimeout);

            await Assert.That(faulted).IsEquivalentTo(["TEST.A"]);
            await Assert.That(calls.AbandonedCount("test.A")).IsEqualTo(1);
            await Assert.That(calls.AbandonedCount("Test.B")).IsEqualTo(0);
            await Assert.That(other.Succeeded).IsTrue();
        }
        finally
        {
            gate.SetResult();
        }
    }

    [Test]
    public async Task WithoutALimitNothingIsRefused()
    {
        PluginCalls calls = new();
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            PluginCallResult[] results = await Task.WhenAll(Enumerable.Range(0, 12)
                .Select(_ => calls.RunTaskAsync("Test.Many", () => gate.Task, _Short, _Texts.CallTimeout).AsTask()));

            await Assert.That(results.All(static result => result.TimedOut)).IsTrue();
            await Assert.That(calls.AbandonedCount("Test.Many")).IsEqualTo(12);
        }
        finally
        {
            gate.SetResult();
        }
    }

    #endregion
}
