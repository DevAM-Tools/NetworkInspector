// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Status;

/// <summary>The closing work registry: the name rule, uniqueness per owner, the order of the pieces, the step it names,
/// failures,
/// the limit, the caller's cancel, and a disabled plugin's pieces; and the shutdown progress it sets.</summary>
/// <remarks>Host effect: contained (in memory only).</remarks>
public sealed class ClosingWorkRegistryTests
{
    #region Helpers

    /// <summary>Collects every emitted message as <c>Type|source|text</c>. Thread-safe: the list is guarded by a
    /// lock.</summary>
    private sealed class RecordingSink : IMessageSink
    {
        /// <summary>Guards <see cref="_Lines"/>.</summary>
        private readonly Lock _Gate = new();

        /// <summary>The messages.</summary>
        private readonly List<string> _Lines = [];

        /// <summary>A copy of the messages in emit order.</summary>
        public string[] Lines
        {
            get
            {
                lock (_Gate)
                {
                    return [.. _Lines];
                }
            }
        }

        /// <inheritdoc/>
        public void Emit(MessageType type, string source, string text, Exception? exception = null)
        {
            lock (_Gate)
            {
                _Lines.Add(Invariant($"{type}|{source}|{text}"));
            }
        }

        /// <inheritdoc/>
        public void Emit(MessageType type, string source, string text, string? instance, Exception? exception = null) =>
            Emit(type, source, text, exception);
    }

    /// <summary>Runs every piece of <paramref name="registry"/> with <c>app.closingWait</c> at
    /// <paramref name="limit"/>.</summary>
    /// <param name="registry">The registry.</param>
    /// <param name="limit">The limit text.</param>
    /// <param name="sink">The messages.</param>
    /// <param name="progress">The progress.</param>
    /// <returns>A task.</returns>
    private static Task _RunAsync(ClosingWorkRegistry registry, string limit, RecordingSink sink,
        ShutdownProgress progress) =>
        registry.RunAsync(TestLimits.Live(BaseAppLimits.AppClosingWait, limit), sink, progress, CancellationToken.None);

    #endregion

    #region Name rule and uniqueness

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("tab\there")]
    public async Task NameThatBreaksTheRuleIsRefused(string name)
    {
        ClosingWorkRegistry registry = new();

        await Assert.That(() => registry.Add(name, static _ => Task.CompletedTask, "Owner")).Throws<ArgumentException>();
    }

    [Test]
    public async Task NameOfSixtyFourCharactersIsAcceptedAndSixtyFiveRefused()
    {
        ClosingWorkRegistry registry = new();

        registry.Add(new string('a', 64), static _ => Task.CompletedTask, "Owner");

        await Assert.That(() => registry.Add(new string('b', 65), static _ => Task.CompletedTask, "Owner"))
            .Throws<ArgumentException>()
            .WithMessageContaining("holds 65 characters; the most is 64");
    }

    [Test]
    public async Task NullNameWorkOrOwnerIsRefused()
    {
        ClosingWorkRegistry registry = new();

        await Assert.That(() => registry.Add(null!, static _ => Task.CompletedTask, "Owner")).Throws<ArgumentException>();
        await Assert.That(() => registry.Add("a", null!, "Owner")).Throws<ArgumentNullException>();
        await Assert.That(() => registry.Add("a", static _ => Task.CompletedTask, " ")).Throws<ArgumentException>();
    }

    [Test]
    public async Task SameNameIsRefusedForOneOwnerAndAcceptedForAnother()
    {
        ClosingWorkRegistry registry = new();
        registry.Add("flush", static _ => Task.CompletedTask, "First");

        registry.Add("flush", static _ => Task.CompletedTask, "Second");

        await Assert.That(() => registry.Add("flush", static _ => Task.CompletedTask, "First")).Throws<ArgumentException>()
            .WithMessageContaining("The closing work flush of First is registered already.");
    }

    #endregion

    #region Run

    [Test]
    public async Task NoPieceLeavesNoMessageAndNoStep()
    {
        ClosingWorkRegistry registry = new();
        RecordingSink sink = new();
        ShutdownProgress progress = new();

        await _RunAsync(registry, "5 s", sink, progress);

        await Assert.That(sink.Lines).IsEmpty();
        await Assert.That(progress.Current).IsNull();
    }

    [Test]
    public async Task PiecesRunOneAfterAnotherInRegistrationOrderAndNameTheirStep()
    {
        ClosingWorkRegistry registry = new();
        RecordingSink sink = new();
        ShutdownProgress progress = new();
        List<string> ran = [];
        registry.Add("first", async _ =>
        {
            // A real pause: the second piece must not start before the first ended.
            await Task.Delay(20, CancellationToken.None);
            ran.Add("first " + progress.Current);
        }, "Owner");
        registry.Add("second", _ =>
        {
            ran.Add("second " + progress.Current);
            return Task.CompletedTask;
        }, "Owner");

        await _RunAsync(registry, "5 s", sink, progress);

        await Assert.That(ran).IsEquivalentTo(["first running the closing work first", "second running the closing work second"],
            CollectionOrdering.Matching);
        await Assert.That(sink.Lines).IsEmpty();
        await Assert.That(progress.Current).IsEqualTo("running the closing work second");
    }

    [Test]
    public async Task ThrowingPieceIsNamedAndTheNextStillRuns()
    {
        ClosingWorkRegistry registry = new();
        RecordingSink sink = new();
        bool after = false;
        registry.Add("boom", static _ => throw new InvalidOperationException("broken on purpose"), "Owner");
        registry.Add("faulted", static _ => Task.FromException(new IOException("disk gone")), "Owner");
        registry.Add("none", static _ => null!, "Owner");
        registry.Add("timeout", static _ => Task.FromException(new TimeoutException("device slow")), "Owner");
        registry.Add("after", _ =>
        {
            after = true;
            return Task.CompletedTask;
        }, "Owner");

        await _RunAsync(registry, "5 s", sink, new());

        await Assert.That(after).IsTrue();
        await Assert.That(sink.Lines).IsEquivalentTo([
            "Error|app|Closing work boom of Owner failed: broken on purpose",
            "Error|app|Closing work faulted of Owner failed: disk gone",
            "Error|app|Closing work none of Owner failed: The closing work returned no task.",
            "Error|app|Closing work timeout of Owner failed: device slow",
        ], CollectionOrdering.Matching);
    }

    [Test]
    [Category("Slow")] // Slow by design: waits for the smallest closing wait, 1 s.
    public async Task PieceThatHonoursItsTokenEndsAtTheLimitWithTheHitSentence()
    {
        ClosingWorkRegistry registry = new();
        RecordingSink sink = new();
        registry.Add("slow", static async cancel => await Task.Delay(Timeout.InfiniteTimeSpan, cancel), "Owner");
        Stopwatch watch = Stopwatch.StartNew();

        await _RunAsync(registry, "1 s", sink, new());

        await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(3));
        await Assert.That(sink.Lines).IsEquivalentTo([
            "Warning|app|Closing work slow of Owner did not end and was left. Limit: 1 s (setting app.closingWait). Change it on the Settings "
            + "page, with the command settings.set, or for one run with --set app.closingWait=<value>.",
        ], CollectionOrdering.Matching);
    }

    [Test]
    public async Task LimitOffWaitsForThePiece()
    {
        ClosingWorkRegistry registry = new();
        RecordingSink sink = new();
        bool ended = false;
        registry.Add("late", async cancel =>
        {
            // The token is never cancelled while the limit is off.
            await Task.Delay(30, cancel);
            ended = true;
        }, "Owner");

        await _RunAsync(registry, "off", sink, new());

        await Assert.That(ended).IsTrue();
        await Assert.That(sink.Lines).IsEmpty();
    }

    [Test]
    public async Task CallerCancelEndsTheClosingWorkWithoutAMessage()
    {
        ClosingWorkRegistry registry = new();
        RecordingSink sink = new();
        using CancellationTokenSource cancel = new();
        registry.Add("waits", async token => await Task.Delay(Timeout.InfiniteTimeSpan, token), "Owner");
        Task run = registry.RunAsync(TestLimits.Live(BaseAppLimits.AppClosingWait, "off"), sink, new(), cancel.Token);

        await cancel.CancelAsync();

        await Assert.That(async () => await run).Throws<OperationCanceledException>();
        await Assert.That(sink.Lines).IsEmpty();
    }

    [Test]
    public async Task DisabledPluginsPiecesAreLeftOut()
    {
        await using CoreHarness harness = new();
        ClosingWorkRegistry registry = new();
        RecordingSink sink = new();
        List<string> ran = [];
        registry.Attach(harness.Containment);
        registry.Add("app", _ =>
        {
            ran.Add("app");
            return Task.CompletedTask;
        }, "Application");
        registry.Add("plugin.save", _ =>
        {
            ran.Add("plugin");
            return Task.CompletedTask;
        }, "Broken Plugin", "Test.Broken");
        harness.Containment.MarkDisabled("Test.Broken", "it hung");

        await _RunAsync(registry, "5 s", sink, new());

        await Assert.That(ran).IsEquivalentTo(["app"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task PluginPiecesOfTwoPluginsWithOneUiNameDoNotCollide()
    {
        ClosingWorkRegistry registry = new();
        RecordingSink sink = new();
        int ran = 0;
        registry.Add("save", _ =>
        {
            ran++;
            return Task.CompletedTask;
        }, "Same Name", "Test.First");
        registry.Add("save", _ =>
        {
            ran++;
            return Task.CompletedTask;
        }, "Same Name", "Test.Second");

        await _RunAsync(registry, "5 s", sink, new());

        await Assert.That(ran).IsEqualTo(2);
        await Assert.That(() => registry.Add("save", static _ => Task.CompletedTask, "Same Name", "Test.First")).Throws<ArgumentException>();
    }

    #endregion

    #region Shutdown progress

    [Test]
    public async Task ProgressHoldsTheLastStepAndRefusesAnEmptyOne()
    {
        ShutdownProgress progress = new();
        string? before = progress.Current;

        progress.Set("stopping the web host");
        progress.Set("saving the UI state");

        await Assert.That(before).IsNull();
        await Assert.That(progress.Current).IsEqualTo("saving the UI state");
        await Assert.That(() => progress.Set(" ")).Throws<ArgumentException>();
        await Assert.That(() => progress.Set(null!)).Throws<ArgumentException>();
    }

    [Test]
    public async Task ProgressReadOnAnotherThreadSeesAWholeStep()
    {
        ShutdownProgress progress = new();
        string[] steps = ["stopping the commands", "saving the UI state", "waiting for jobs"];
        Task writer = Task.Run(() =>
        {
            for (int round = 0; round < 10_000; round++)
            {
                progress.Set(steps[round % steps.Length]);
            }
        });

        HashSet<string?> seen = [];
        while (!writer.IsCompleted)
        {
            _ = seen.Add(progress.Current);
        }

        await writer;
        _ = seen.Remove(null);

        await Assert.That(seen.All(step => steps.Contains(step))).IsTrue();
    }

    #endregion
}
