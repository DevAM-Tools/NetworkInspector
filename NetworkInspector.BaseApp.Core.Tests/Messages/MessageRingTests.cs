// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Messages;

/// <summary>The ring of the message hub: floods, resizes, views, counters, and the unseen mark.</summary>
internal sealed class MessageRingTests
{
    #region Helpers

    /// <summary>A hub whose messages.entries is the given writer's live value.</summary>
    /// <param name="entries">The writer of messages.entries.</param>
    /// <param name="log">The log file, or null.</param>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub(LimitWriter entries, LogFile? log = null) =>
        new(new ManualTimeProvider(), entries.Limit, TestLimits.Live(BaseAppLimits.MessagesTextSize), log);

    /// <summary>Emits Info messages <c>{prefix} {first}</c> to <c>{prefix} {last}</c>.</summary>
    /// <param name="hub">The hub.</param>
    /// <param name="prefix">The text prefix.</param>
    /// <param name="first">The first number.</param>
    /// <param name="last">The last number.</param>
    private static void _EmitRange(MessageHub hub, string prefix, int first, int last)
    {
        for (int index = first; index <= last; index++)
        {
            hub.Emit(MessageType.Info, "S", Invariant($"{prefix} {index}"));
        }
    }

    /// <summary>The texts of all rows of a view, newest first.</summary>
    /// <param name="view">The view.</param>
    /// <returns>The texts.</returns>
    private static string[] _Texts(MessageView view)
    {
        MessageEntry[] rows = new MessageEntry[view.Count];
        int read = view.Read(0, rows);
        return [.. rows.Take(read).Select(static entry => entry.Text)];
    }

    #endregion

    #region Flood and resize

    [Test, Property("Card", "TEST-MSG-HIGH-RATE")]
    [Category("Slow")] // Slow by design: one million emits take longer than 100 ms.
    public async Task MillionDistinctFromEightThreadsKeepTheNewestAndCountTheRest()
    {
        using TempFolder folder = new();
        ManualTimeProvider time = new();
        if (!LogFile.TryOpen(folder.Combine("logs"), "app", TestLimits.Live(BaseAppLimits.LogFileSize, "off"), TestLimits.Live(
            BaseAppLimits.LogFiles),
            time, out LogFile? log, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        MessageHub hub = _Hub(TestLimits.Writer(BaseAppLimits.MessagesEntries, "10000"), log);
        using Barrier barrier = new(8);
        Exception?[] failures = new Exception?[8];
        Thread[] threads = [.. Enumerable.Range(0, 8).Select(thread => new Thread(() =>
        {
            try
            {
                barrier.SignalAndWait();
                for (int index = 0; index < 125_000; index++)
                {
                    hub.Emit(MessageType.Info, "Flood", Invariant($"t{thread} m{index}"));
                }
            }
            catch (Exception exception)
            {
                failures[thread] = exception;
            }
        }))];
        foreach (Thread thread in threads)
        {
            thread.Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        await log.DisposeAsync();

        IReadOnlyList<MessageEntry> entries = hub.Read();
        await Assert.That(failures.All(static failure => failure is null)).IsTrue();
        await Assert.That(entries.Count).IsEqualTo(10_000);
        await Assert.That(entries[0].Id.Value).IsEqualTo(1_000_001);
        await Assert.That(entries[^1].Id.Value).IsEqualTo(990_002);
        await Assert.That(entries.Select(static entry => entry.Text).Distinct().Count()).IsEqualTo(10_000);
        await Assert.That(entries.Zip(entries.Skip(1)).All(static pair => pair.First.Id.Value > pair.Second.Id.Value))
            .IsTrue();
        MessageCounts counts = hub.Counts;
        await Assert.That(counts.Infos).IsEqualTo(entries.Count(static entry => entry.Type == MessageType.Info));
        await Assert.That(counts.Removed + entries.Count).IsEqualTo(1_000_001);

        // Every inserted entry reached the log file or was counted as lost by its bounded queue.
        long written = Directory.GetFiles(folder.Combine("logs")).SelectMany(File.ReadLines)
            .LongCount(static line => line.Contains(" Info Flood: ", StringComparison.Ordinal) || line.Contains(" Warning messages: ", StringComparison
                .Ordinal));
        await Assert.That(written + log.Dropped).IsEqualTo(1_000_001);
    }

    [Test, Property("Card", "TEST-MSG-RING-RESIZE")]
    [Category("Slow")] // Slow by design: the off case keeps 20,000 entries.
    public async Task LiveResizeKeepsTheNewestAndOldViewsStayIntact()
    {
        // The values are twice those of the card (10, 5, 20): the minimum of messages.entries is 10.
        LimitWriter entries = TestLimits.Writer(BaseAppLimits.MessagesEntries, "20");
        MessageHub hub = _Hub(entries);
        _EmitRange(hub, "m", 1, 20);
        MessageView before = hub.View();
        string[] beforeTexts = _Texts(before);

        // Lowered to 10: the next message trims to the newest. The trim Warning takes one of the ten places.
        TestLimits.Set(entries, "10");
        _EmitRange(hub, "m", 21, 21);
        string[] lowered = [.. hub.Read().Select(static entry => entry.Text)];
        long removedAfterLower = hub.Counts.Removed;

        await Assert.That(beforeTexts.Length).IsEqualTo(20);
        await Assert.That(lowered.Length).IsEqualTo(10);
        await Assert.That(lowered.Count(static text => text.Contains("messages.entries", StringComparison.Ordinal))).IsEqualTo(1);
        await Assert.That(lowered.Where(static text => text.StartsWith("m ", StringComparison.Ordinal)).ToArray())
            .IsEquivalentTo([.. Enumerable.Range(13, 9).Reverse().Select(static index => Invariant($"m {index}"))],
                CollectionOrdering.Matching);
        await Assert.That(_Texts(before)).IsEquivalentTo(beforeTexts, CollectionOrdering.Matching);
        await Assert.That(removedAfterLower).IsEqualTo(12);

        // Raised to 40: forty more are all kept, up to 40 entries in all, newest first.
        TestLimits.Set(entries, "40");
        _EmitRange(hub, "r", 1, 40);
        string[] raised = [.. hub.Read().Select(static entry => entry.Text)];
        await Assert.That(raised).IsEquivalentTo([.. Enumerable.Range(1, 40).Reverse().Select(static index => Invariant(
            $"r {index}"))],
            CollectionOrdering.Matching);
        await Assert.That(hub.Counts.Removed).IsEqualTo(removedAfterLower + 10);

        // Off: the ring grows for every message.
        TestLimits.Set(entries, "off");
        _EmitRange(hub, "o", 1, 20_000);
        await Assert.That(hub.Read().Count).IsEqualTo(20_040);
        await Assert.That(hub.Counts.Removed).IsEqualTo(removedAfterLower + 10);
    }

    [Test]
    public async Task RingGrowsByDoublingUpToTheCeiling()
    {
        MessageHub hub = _Hub(TestLimits.Writer(BaseAppLimits.MessagesEntries, "300"));
        List<int> lengths = [hub.RingLength];

        for (int index = 1; index <= 400; index++)
        {
            hub.Emit(MessageType.Info, "S", Invariant($"g {index}"));
            if (hub.RingLength != lengths[^1])
            {
                lengths.Add(hub.RingLength);
            }
        }

        await Assert.That(lengths).IsEquivalentTo([64, 128, 256, 300], CollectionOrdering.Matching);
        await Assert.That(hub.Read().Count).IsEqualTo(300);
    }

    [Test]
    public async Task FullRingOverwritesInPlaceAndOldViewDetectsIt()
    {
        MessageHub hub = _Hub(TestLimits.Writer(BaseAppLimits.MessagesEntries, "64"));
        _EmitRange(hub, "f", 1, 64);
        MessageView before = hub.View();

        // Two overwrites of the oldest positions (the second makes room for the trim Warning of the first).
        _EmitRange(hub, "f", 65, 65);

        string[] texts = _Texts(before);
        await Assert.That(before.Count).IsEqualTo(64);
        await Assert.That(texts.Length).IsEqualTo(62);
        await Assert.That(texts[0]).IsEqualTo("f 64");
        await Assert.That(texts[^1]).IsEqualTo("f 3");
    }

    [Test]
    public async Task DeleteBuildsANewRingAndAnOldViewKeepsItsRows()
    {
        MessageHub hub = _Hub(TestLimits.Writer(BaseAppLimits.MessagesEntries));
        _EmitRange(hub, "d", 1, 5);
        MessageView before = hub.View();
        MessageEntry third = hub.Read().Single(static entry => entry.Text == "d 3");

        bool deleted = hub.TryDelete(third.Id);

        await Assert.That(deleted).IsTrue();
        await Assert.That(_Texts(before)).IsEquivalentTo(["d 5", "d 4", "d 3", "d 2", "d 1"], CollectionOrdering.Matching);
        await Assert.That(_Texts(hub.View())).IsEquivalentTo(["d 5", "d 4", "d 2", "d 1"], CollectionOrdering.Matching);
    }

    #endregion

    #region Counters and unseen

    [Test]
    public async Task ClearKeepsRemovedAndResetsTheOtherCounters()
    {
        MessageHub hub = _Hub(TestLimits.Writer(BaseAppLimits.MessagesEntries, "10"));
        _EmitRange(hub, "c", 1, 12);
        hub.Emit(MessageType.Error, "S", "e");
        long removed = hub.Counts.Removed;

        int cleared = hub.Clear();

        await Assert.That(removed).IsGreaterThan(0);
        await Assert.That(cleared).IsEqualTo(10);
        await Assert.That(hub.Counts).IsEqualTo(new MessageCounts(0, 0, 0, 0, 0, removed));
    }

    [Test]
    public async Task CountsAreExactAfterInsertTrimDeleteClear()
    {
        MessageHub hub = _Hub(TestLimits.Writer(BaseAppLimits.MessagesEntries, "10"));
        hub.Emit(MessageType.Error, "S", "e1");
        hub.Emit(MessageType.Warning, "S", "w1");
        _EmitRange(hub, "i", 1, 3);
        MessageCounts afterInsert = hub.Counts;

        _EmitRange(hub, "j", 1, 6);
        MessageCounts afterTrim = hub.Counts;
        _ = hub.TryDelete(hub.Read().Single(static entry => entry.Text == "i 2").Id);
        MessageCounts afterDelete = hub.Counts;

        await Assert.That(afterInsert).IsEqualTo(new MessageCounts(1, 1, 3, 1, 1, 0));

        // Eleven messages plus the trim Warning in a ring of ten: e1 and w1 left (the oldest two); the trim Warning
        // arrived.
        await Assert.That(afterTrim).IsEqualTo(new MessageCounts(0, 1, 9, 0, 1, 2));
        await Assert.That(afterDelete).IsEqualTo(new MessageCounts(0, 1, 8, 0, 1, 2));
        await Assert.That(afterTrim.Errors + afterTrim.Warnings + afterTrim.Infos + afterTrim.Removed).IsEqualTo(12);
    }

    [Test]
    public async Task UnseenFlipsOncePerEntryBetweenTwoMarks()
    {
        MessageHub hub = _Hub(TestLimits.Writer(BaseAppLimits.MessagesEntries));
        hub.Emit(MessageType.Error, "S", "e");
        hub.MarkSeen();
        long locksBefore = hub.LockEntries;

        for (int index = 0; index < 1_000; index++)
        {
            hub.Emit(MessageType.Error, "S", "e");
        }

        await Assert.That(hub.Counts.UnseenErrors).IsEqualTo(1);
        await Assert.That(hub.LockEntries - locksBefore).IsEqualTo(1);
    }

    [Test]
    public async Task RepeatRacingMarkSeenNeverCountsTwice()
    {
        MessageHub hub = _Hub(TestLimits.Writer(BaseAppLimits.MessagesEntries));
        string[] texts = [.. Enumerable.Range(0, 10).Select(static index => Invariant($"err {index}"))];
        foreach (string text in texts)
        {
            hub.Emit(MessageType.Error, "S", text);
        }

        using Barrier barrier = new(9);
        Thread[] repeaters = [.. Enumerable.Range(0, 8).Select(_ => new Thread(() =>
        {
            barrier.SignalAndWait();
            for (int round = 0; round < 2_000; round++)
            {
                hub.Emit(MessageType.Error, "S", texts[round % texts.Length]);
            }
        }))];
        Thread marker = new(() =>
        {
            barrier.SignalAndWait();
            for (int round = 0; round < 1_000; round++)
            {
                hub.MarkSeen();
            }
        });
        foreach (Thread thread in repeaters.Append(marker))
        {
            thread.Start();
        }

        foreach (Thread thread in repeaters.Append(marker))
        {
            thread.Join();
        }

        hub.MarkSeen();
        foreach (string text in texts)
        {
            hub.Emit(MessageType.Error, "S", text);
        }

        await Assert.That(hub.Counts.UnseenErrors).IsEqualTo(10);
    }

    [Test]
    public async Task InfosNeverCountAsUnseen()
    {
        MessageHub hub = _Hub(TestLimits.Writer(BaseAppLimits.MessagesEntries));

        hub.Emit(MessageType.Info, "S", "i");
        hub.Emit(MessageType.Info, "S", "i");

        await Assert.That(hub.Counts).IsEqualTo(new MessageCounts(0, 0, 1, 0, 0, 0));
    }

    #endregion

    #region Views

    [Test]
    public async Task ViewFindsEveryKeptIdAndNoRemovedOne()
    {
        MessageHub hub = _Hub(TestLimits.Writer(BaseAppLimits.MessagesEntries, "10"));
        _EmitRange(hub, "v", 1, 20);
        MessageView view = hub.View();
        MessageEntry[] kept = [.. hub.Read()];

        for (long row = 0; row < kept.Length; row++)
        {
            await Assert.That(view.TryFindRow(kept[row].Id, out long found)).IsTrue();
            await Assert.That(found).IsEqualTo(row);
        }

        await Assert.That(view.TryFindRow(new MessageId(1), out _)).IsFalse();
        await Assert.That(view.TryFindRow(new MessageId(long.MaxValue), out _)).IsFalse();
        await Assert.That(default(MessageView).TryFindRow(new MessageId(1), out _)).IsFalse();
        await Assert.That(default(MessageView).Read(0, new MessageEntry[1])).IsEqualTo(0);
    }

    [Test]
    public async Task FirstRowOlderThanIsTheCursorStart()
    {
        MessageHub hub = _Hub(TestLimits.Writer(BaseAppLimits.MessagesEntries));
        _EmitRange(hub, "p", 1, 10);
        MessageView view = hub.View();

        await Assert.That(view.FirstRowOlderThan(new MessageId(5))).IsEqualTo(6);
        await Assert.That(view.FirstRowOlderThan(new MessageId(11))).IsEqualTo(0);
        await Assert.That(view.FirstRowOlderThan(new MessageId(1))).IsEqualTo(10);
        await Assert.That(() => view.Read(-1, new MessageEntry[1])).Throws<ArgumentOutOfRangeException>();
    }

    #endregion
}
