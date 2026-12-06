// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Messages;

/// <summary>The field read of a message row without its entry (<see cref="MessageView.TryReadFields"/>) and the agent
/// read's peek on
/// top of it: the first and the last row with the hub's own strings, past the end, a negative row, the empty view, a
/// row the ring
/// overwrote since the view was taken, and no allocation per row.</summary>
/// <remarks>Host effect: Contained (in-process hub).</remarks>
internal sealed class MessageViewFieldsTests
{
    #region Helpers

    /// <summary>A hub of up to <paramref name="entries"/> messages.</summary>
    /// <param name="entries">The value of messages.entries.</param>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub(string entries = "1000") =>
        new(new ManualTimeProvider(), TestLimits.Writer(BaseAppLimits.MessagesEntries, entries).Limit, TestLimits.Live(
            BaseAppLimits.MessagesTextSize),
            null);

    /// <summary>Emits Info messages <c>f 1</c> to <c>f {count}</c> from source <c>S</c>.</summary>
    /// <param name="hub">The hub.</param>
    /// <param name="count">How many.</param>
    private static void _Emit(MessageHub hub, int count)
    {
        for (int index = 1; index <= count; index++)
        {
            hub.Emit(MessageType.Info, "S", Invariant($"f {index}"));
        }
    }

    #endregion

    #region Rows

    [Test]
    public async Task TheFirstAndTheLastRowReadTheirFieldsAsTheHubsOwnStrings()
    {
        MessageHub hub = _Hub();
        hub.Emit(MessageType.Warning, "plugin", "oldest", "counter:1");
        hub.Emit(MessageType.Error, "app", "newest", new IOException("Disk"));
        MessageView view = hub.View();
        MessageEntry[] entries = new MessageEntry[2];
        _ = view.Read(0, entries);

        bool first = view.TryReadFields(0, out MessageRowFields newest);
        bool last = view.TryReadFields(1, out MessageRowFields oldest);

        await Assert.That(first).IsTrue();
        await Assert.That(newest).IsEqualTo(new MessageRowFields(entries[0].Id, MessageType.Error, "app", "newest", null,
            entries[0].ExceptionText));
        await Assert.That(newest.ExceptionText).Contains("System.IO.IOException: Disk");
        await Assert.That(last).IsTrue();
        await Assert.That(oldest).IsEqualTo(new MessageRowFields(entries[1].Id, MessageType.Warning, "plugin", "oldest", "counter:1", null));

        // The fields refer to the strings the hub holds: the same instances the entry carries, never copies.
        await Assert.That(ReferenceEquals(newest.Text, entries[0].Text)).IsTrue();
        await Assert.That(ReferenceEquals(newest.ExceptionText, entries[0].ExceptionText)).IsTrue();
        await Assert.That(ReferenceEquals(oldest.Instance, entries[1].Instance)).IsTrue();
    }

    [Test]
    public async Task PastTheEndANegativeRowAndTheEmptyViewReadNothing()
    {
        MessageHub hub = _Hub();
        _Emit(hub, 3);
        MessageView view = hub.View();

        bool atCount = view.TryReadFields(view.Count, out MessageRowFields past);
        bool negative = view.TryReadFields(-1, out MessageRowFields before);
        bool empty = default(MessageView).TryReadFields(0, out MessageRowFields none);

        await Assert.That(atCount).IsFalse();
        await Assert.That(past).IsEqualTo(default(MessageRowFields));
        await Assert.That(negative).IsFalse();
        await Assert.That(before).IsEqualTo(default(MessageRowFields));
        await Assert.That(empty).IsFalse();
        await Assert.That(none).IsEqualTo(default(MessageRowFields));
    }

    [Test]
    public async Task ARowTheRingOverwroteReadsNothingWhereReadStops()
    {
        MessageHub hub = _Hub("64");
        _Emit(hub, 64);
        MessageView before = hub.View();

        // One more message replaces the two oldest positions (the second makes room for the trim Warning of the first).
        hub.Emit(MessageType.Info, "S", "f 65");
        int read = before.Read(0, new MessageEntry[64]);
        bool lastKept = before.TryReadFields(61, out MessageRowFields kept);
        bool firstGone = before.TryReadFields(62, out MessageRowFields gone);
        bool oldestGone = before.TryReadFields(63, out _);

        await Assert.That(read).IsEqualTo(62);
        await Assert.That(lastKept).IsTrue();
        await Assert.That(kept.Text).IsEqualTo("f 3");
        await Assert.That(firstGone).IsFalse();
        await Assert.That(gone).IsEqualTo(default(MessageRowFields));
        await Assert.That(oldestGone).IsFalse();
    }

    [Test]
    public async Task ThePeekOfTheAgentReadAnswersFromTheSameRead()
    {
        MessageHub hub = _Hub();
        hub.Emit(MessageType.Warning, "plugin", "w", "counter:1");
        MessageView view = hub.View();

        bool found = view.TryPeek(0, out MessageType type, out string? source, out string? instance);
        bool past = view.TryPeek(1, out MessageType noType, out string? noSource, out string? noInstance);

        await Assert.That(found).IsTrue();
        await Assert.That(type).IsEqualTo(MessageType.Warning);
        await Assert.That(source).IsEqualTo("plugin");
        await Assert.That(instance).IsEqualTo("counter:1");
        await Assert.That(past).IsFalse();
        await Assert.That(noType).IsEqualTo(default(MessageType));
        await Assert.That(noSource).IsNull();
        await Assert.That(noInstance).IsNull();
    }

    #endregion

    #region Claims

    [Test]
    public async Task ReadingTheFieldsOfEveryRowAllocatesNothing()
    {
        MessageHub hub = _Hub("4096");
        _Emit(hub, 4096);
        MessageView view = hub.View();
        long smallest = long.MaxValue;
        long rows = 0;

        // Several rounds, the smallest counts (the first warms up the code); a real per-row cost would show in every
        // round.
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            rows = 0;
            for (long row = 0; view.TryReadFields(row, out MessageRowFields fields); row++)
            {
                // Reading a field keeps the read from being dropped; every emitted text is not empty.
                if (fields.Text.Length > 0)
                {
                    rows++;
                }
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await Assert.That(rows).IsEqualTo(4096);
        await Assert.That(smallest).IsEqualTo(0L).Because(Invariant($"{smallest} B for {rows} rows"));
    }

    #endregion
}
