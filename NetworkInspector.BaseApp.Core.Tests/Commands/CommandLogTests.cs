// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The command log ring.</summary>
internal sealed class CommandLogTests
{
    /// <summary>A hub that collects the trim Warning.</summary>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub() =>
        new(new ManualTimeProvider(), TestLimits.Live(BaseAppLimits.MessagesEntries), TestLimits.Live(BaseAppLimits
            .MessagesTextSize), null);

    /// <summary>An entry with a sequence number.</summary>
    /// <param name="sequence">The sequence number.</param>
    /// <returns>The entry.</returns>
    private static CommandLogEntry _Entry(long sequence) =>
        new(sequence, DateTimeOffset.UnixEpoch, CommandOrigin.Ui, null, "sample.counter.add", CommandOutcome.Ok, null, TimeSpan.Zero, "{}");

    /// <summary>A pipeline with the fixture and the base commands, and the target <c>counter:1</c>.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="commands">The fixture commands.</param>
    /// <returns>The pipeline.</returns>
    private static CommandPipeline _Pipeline(CoreHarness harness, TestCommands commands)
    {
        commands.RegisterBase(harness.Commands);
        harness.RegisterBaseCommands();
        CommandPipeline pipeline = harness.BuildPipeline();
        _ = harness.Targets.TryAdd(new TargetInstanceId("counter", "1"), out _);
        return pipeline;
    }

    /// <summary>Runs a command from JSON.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="name">The name.</param>
    /// <param name="json">The parameters.</param>
    /// <param name="target">The target, or null.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The answer.</returns>
    private static Task<JsonCommandAnswer> _Run(CommandPipeline pipeline, string name, string json = "{}",
        string? target = null,
        CancellationToken cancellationToken = default) =>
        pipeline.RunJsonAsync(name, Encoding.UTF8.GetBytes(json), CommandOrigin.Mcp, new CommandCallOptions(target),
            cancellationToken).AsTask();

    [Test, Property("Card", "TEST-CMD-LOG-OUTCOMES")]
    public async Task FourOutcomesNewestFirst()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands);

        _ = await _Run(pipeline, "sample.counter.add", "{\"amount\":\"x\"}");
        using CancellationTokenSource cancel = new();
        Task<JsonCommandAnswer> slow = _Run(pipeline, "test.counter.slow", "{\"step\":1}", "counter:1", cancel.Token);
        await commands.SlowStarted.WaitAsync(TimeSpan.FromSeconds(30));
        await cancel.CancelAsync();
        _ = await slow.WaitAsync(TimeSpan.FromSeconds(30));
        _ = await _Run(pipeline, "sample.counter.fail");
        _ = await _Run(pipeline, "app.status");

        IReadOnlyList<CommandLogEntry> entries = pipeline.Log.Read();
        await Assert.That(entries.Count).IsEqualTo(4);
        await Assert.That(entries.Select(static entry => entry.Outcome).ToArray())
            .IsEquivalentTo([CommandOutcome.Ok, CommandOutcome.Failed, CommandOutcome.Cancelled, CommandOutcome
                .Refused], CollectionOrdering.Matching);
        await Assert.That(entries.Select(static entry => entry.Name).ToArray())
            .IsEquivalentTo(["app.status", "sample.counter.fail", "test.counter.slow", "sample.counter.add"], CollectionOrdering.Matching);
        await Assert.That(entries[0].Sequence > entries[1].Sequence && entries[1].Sequence > entries[2].Sequence
            && entries[2].Sequence > entries[3].Sequence)
            .IsTrue();
        await Assert.That(entries[3].Error).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(entries[3].ParametersJson).IsEqualTo("{\"amount\":\"x\"}");
        await Assert.That(entries[2].Target).IsEqualTo("counter:1");
        await Assert.That(entries[2].ParametersJson).IsEqualTo("{\"step\":1}");
        await Assert.That(entries.All(static entry => entry.Origin == CommandOrigin.Mcp && entry.Duration >= TimeSpan
            .Zero)).IsTrue();
    }

    [Test, Property("Card", "TEST-CMD-LIMIT-LOG-ENTRIES")]
    [Category("Slow")] // Slow by design: 2,011 status commands through the pipeline.
    public async Task LogEntriesLimitAtOverAndOff()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());
        harness.SetLimit(BaseAppLimits.CommandsLogEntries, "10");

        for (int index = 0; index < 10; index++)
        {
            _ = await _Run(pipeline, "app.status");
        }

        long oldest = pipeline.Log.Read()[^1].Sequence;
        int atLimit = pipeline.Log.Read().Count;
        _ = await _Run(pipeline, "app.status");
        IReadOnlyList<CommandLogEntry> over = pipeline.Log.Read();

        await Assert.That(atLimit).IsEqualTo(10);
        await Assert.That(over.Count).IsEqualTo(10);
        await Assert.That(over.Any(entry => entry.Sequence == oldest)).IsFalse();
        MessageEntry warning = harness.Messages.Read().Single(static entry => entry.Type == MessageType.Warning);
        await Assert.That(warning.Text).Contains("Limit: 10 (setting commands.logEntries)");

        // Off, on a fresh log: every call stays.
        await using CoreHarness off = new();
        CommandPipeline unbounded = _Pipeline(off, new());
        off.SetLimit(BaseAppLimits.CommandsLogEntries, "off");
        for (int index = 0; index < 2_000; index++)
        {
            _ = await _Run(unbounded, "app.status");
        }

        await Assert.That(unbounded.Log.Read().Count).IsEqualTo(2_000);
    }

    [Test]
    public async Task GrowsByDoubling()
    {
        CommandLog log = new(TestLimits.Live(BaseAppLimits.CommandsLogEntries, "300"), _Hub());
        List<int> capacities = [log.Capacity];

        for (int index = 1; index <= 400; index++)
        {
            log.Append(_Entry(index));
            if (log.Capacity != capacities[^1])
            {
                capacities.Add(log.Capacity);
            }
        }

        await Assert.That(capacities).IsEquivalentTo([64, 128, 256, 300], CollectionOrdering.Matching);
        await Assert.That(log.Read().Count).IsEqualTo(300);
    }

    [Test]
    public async Task LoweredLimitDropsOldest()
    {
        LimitWriter entries = TestLimits.Writer(BaseAppLimits.CommandsLogEntries, "20");
        MessageHub hub = _Hub();
        CommandLog log = new(entries.Limit, hub);
        for (int index = 1; index <= 20; index++)
        {
            log.Append(_Entry(index));
        }

        TestLimits.Set(entries, "10");
        log.Append(_Entry(21));
        log.Append(_Entry(22));

        IReadOnlyList<CommandLogEntry> kept = log.Read();
        await Assert.That(kept.Count).IsEqualTo(10);
        await Assert.That(kept[^1].Sequence).IsEqualTo(13);
        MessageEntry warning = hub.Read().Single();
        await Assert.That(warning.Text).Contains("(setting commands.logEntries)");
        await Assert.That(warning.Source).IsEqualTo("commands");
    }

    [Test]
    public async Task ReadIsNewestFirst()
    {
        CommandLog log = new(TestLimits.Live(BaseAppLimits.CommandsLogEntries), _Hub());
        int changed = 0;
        log.Changed += (_, _) => changed++;
        long before = log.Version;

        log.Append(_Entry(2));
        log.Append(_Entry(1));
        log.Append(_Entry(3));

        await Assert.That(log.Read().Select(static entry => entry.Sequence).ToArray()).IsEquivalentTo([3L, 2L, 1L],
            CollectionOrdering.Matching);
        await Assert.That(log.Version - before).IsEqualTo(3);
        await Assert.That(changed).IsEqualTo(3);
    }

    [Test]
    public async Task LateFinishersAreReadInSequenceOrder()
    {
        CommandLog log = new(TestLimits.Live(BaseAppLimits.CommandsLogEntries), _Hub());

        // Sequence 2 finishes after 3 and 4: the log still reads newest first by sequence.
        foreach (long sequence in new long[] { 1, 3, 4, 2, 5 })
        {
            log.Append(_Entry(sequence));
        }

        await Assert.That(log.Read().Select(static entry => entry.Sequence)).IsEquivalentTo([5L, 4L, 3L, 2L, 1L],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task ReadBelowPagesNewestFirstAndStopsAtTheOldest()
    {
        CommandLog log = new(TestLimits.Live(BaseAppLimits.CommandsLogEntries), _Hub());
        foreach (long sequence in new long[] { 1, 2, 4, 3, 5, 6 })
        {
            log.Append(_Entry(sequence));
        }

        CommandLogEntry[] page = new CommandLogEntry[2];
        int first = log.ReadBelow(null, page);
        long[] firstPage = [.. page[..first].Select(static entry => entry.Sequence)];
        int second = log.ReadBelow(5, page);
        long[] secondPage = [.. page[..second].Select(static entry => entry.Sequence)];
        int last = log.ReadBelow(2, page);
        int none = log.ReadBelow(1, page);

        await Assert.That(firstPage).IsEquivalentTo([6L, 5L], CollectionOrdering.Matching);
        await Assert.That(secondPage).IsEquivalentTo([4L, 3L], CollectionOrdering.Matching);
        await Assert.That(last).IsEqualTo(1);
        await Assert.That(page[0].Sequence).IsEqualTo(1L);
        await Assert.That(none).IsEqualTo(0);
    }

    [Test]
    public async Task ALowerLimitTrimsTheOldestSequenceOfLateFinishers()
    {
        CommandLog log = new(TestLimits.Live(BaseAppLimits.CommandsLogEntries, "10"), _Hub());
        foreach (long sequence in new long[] { 2, 1, 3, 4, 5, 6, 7, 8, 9, 10, 11 })
        {
            log.Append(_Entry(sequence));
        }

        IReadOnlyList<CommandLogEntry> kept = log.Read();
        await Assert.That(kept.Count).IsEqualTo(10);
        await Assert.That(kept[0].Sequence).IsEqualTo(11L);
        await Assert.That(kept[^1].Sequence).IsEqualTo(2L);
    }
}
