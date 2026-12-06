// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Messages;

/// <summary>The returned mark of the message hub: a message that arrives again after its entry was deleted starts a new
/// entry marked
/// <see cref="MessageEntry.Returned"/>; the memory of deleted messages is bounded by the ring, and a delete that races
/// with repeats
/// leaves one entry and loses no arrival.</summary>
/// <remarks>Host effect: Contained (in-process hub, fake clock).</remarks>
internal sealed class MessageReturnedTests
{
    #region Helpers

    /// <summary>A hub on a fake clock with the given <c>messages.entries</c> text and the default
    /// <c>messages.textSize</c>.</summary>
    /// <param name="entries">The value of messages.entries, for example <c>10</c> or <c>off</c>; null for the
    /// default.</param>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub(string? entries = null) =>
        new(new ManualTimeProvider(), TestLimits.Live(BaseAppLimits.MessagesEntries, entries), TestLimits.Live(
            BaseAppLimits.MessagesTextSize), null);

    /// <summary>The newest entry of the hub with the text <paramref name="text"/>.</summary>
    /// <param name="hub">The hub.</param>
    /// <param name="text">The text.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="InvalidOperationException">No entry has the text.</exception>
    private static MessageEntry _EntryOf(MessageHub hub, string text) => hub.Read().First(entry => entry.Text == text);

    #endregion

    #region Bound

    [Test, Property("Card", "TEST-MSG-RETURNED-BOUND")]
    public async Task TheTenMostRecentDeletionsReturnMarkedAndOffRemembersAll()
    {
        // messages.entries at its minimum of 10.
        MessageHub hub = _Hub("10");

        // Eleven different messages arrive one after another, and each is deleted right after it arrives, oldest first:
        // one
        // deletion more than the ring holds. The memory is read after every delete.
        string[] texts = [.. Enumerable.Range(1, 11).Select(static i => Invariant($"m{i}"))];
        int mostRemembered = 0;
        foreach (string text in texts)
        {
            hub.Emit(MessageType.Info, "S", text);
            await Assert.That(hub.TryDelete(_EntryOf(hub, text).Id)).IsTrue();
            mostRemembered = Math.Max(mostRemembered, hub.DeletedRemembered);
        }

        // All eleven arrive again: each is read at once, before the ring could remove it.
        List<bool> returned = [];
        List<long> counts = [];
        foreach (string text in texts)
        {
            hub.Emit(MessageType.Info, "S", text);
            MessageEntry entry = _EntryOf(hub, text);
            returned.Add(entry.Returned);
            counts.Add(entry.Count);
        }

        // With the limit off, 10,000 deletions are all remembered.
        MessageHub off = _Hub("off");
        for (int i = 0; i < 10_000; i++)
        {
            string text = Invariant($"m {i}");
            off.Emit(MessageType.Info, "S", text);
            _ = off.TryDelete(off.View().Newest);
        }

        for (int i = 0; i < 10_000; i++)
        {
            off.Emit(MessageType.Info, "S", Invariant($"m {i}"));
        }

        IReadOnlyList<MessageEntry> again = off.Read();

        // The first deletion (m1) was forgotten when m11 was deleted: the memory never holds more than the ring's ten.
        await Assert.That(mostRemembered).IsEqualTo(10);
        await Assert.That(returned).IsEquivalentTo([false, .. Enumerable.Repeat(true, 10)], CollectionOrdering
            .Matching);
        await Assert.That(counts).IsEquivalentTo(Enumerable.Repeat(1L, 11).ToArray(), CollectionOrdering.Matching);
        await Assert.That(again.Count).IsEqualTo(10_000);
        await Assert.That(again.Count(static entry => entry.Returned)).IsEqualTo(10_000);
    }

    #endregion

    #region Concurrency

    [Test, Property("Card", "TEST-MSG-RETURNED-CONCURRENT")]
    [Category("Slow")] // Slow by design: 100 rounds of eight threads emitting 80,000 messages around a delete.
    public async Task ADeleteDuringEightEmittersLeavesOneReturnedEntryAndLosesNoArrival()
    {
        List<string> failures = [];
        for (int round = 0; round < 100; round++)
        {
            string? failure = _DeleteDuringEmitters();
            if (failure is not null)
            {
                failures.Add(Invariant($"round {round}: {failure}"));
            }
        }

        await Assert.That(failures).IsEmpty().Because(string.Join('\n', failures));
    }

    /// <summary>One round: the Warning <c>w</c> exists once; one thread deletes its entry while eight threads emit
    /// <c>w</c> 10,000
    /// times each. Thread 0 waits for the delete after its first 5,000 emits, so at least its last 5,000 arrive after
    /// the delete and
    /// the new entry exists for certain; the other seven race with the delete freely.</summary>
    /// <returns>Null when the round holds; else what broke.</returns>
    private static string? _DeleteDuringEmitters()
    {
        MessageHub hub = _Hub();
        hub.Emit(MessageType.Warning, "S", "w");
        MessageEntry before = hub.Read().Single();

        // A view taken before the delete keeps the old entry's slot: after the round it reads the deleted entry's final
        // count.
        MessageView oldView = hub.View();
        using Barrier start = new(9);
        using ManualResetEventSlim halfway = new();
        using ManualResetEventSlim deleted = new();
        bool deleteDone = false;
        Thread deleter = new(() =>
        {
            start.SignalAndWait();
            halfway.Wait();
            deleteDone = hub.TryDelete(before.Id);
            deleted.Set();
        });
        Thread[] emitters = [.. Enumerable.Range(0, 8).Select(index => new Thread(() =>
        {
            start.SignalAndWait();
            for (int i = 0; i < 10_000; i++)
            {
                if (index == 0 && i == 5_000)
                {
                    halfway.Set();
                    deleted.Wait();
                }

                hub.Emit(MessageType.Warning, "S", "w");
            }
        }))];
        deleter.Start();
        foreach (Thread emitter in emitters)
        {
            emitter.Start();
        }

        deleter.Join();
        foreach (Thread emitter in emitters)
        {
            emitter.Join();
        }

        // The deleted entry's final count, read through the old view; the hub's entries now.
        MessageEntry[] old = new MessageEntry[1];
        int oldRead = oldView.Read(0, old);
        MessageEntry[] now = [.. hub.Read().Where(static entry => entry.Text == "w")];
        return (deleteDone, oldRead, now) switch
        {
            (false, _, _) => "the delete found no entry",
            (_, not 1, _) => "the old view lost the deleted entry",
            (_, _, { Length: not 1 }) => Invariant($"{now.Length} entries w"),
            _ when !now[0].Returned => "the entry created after the delete is not marked returned",
            _ when old[0].Count + now[0].Count != 80_000 + before.Count => Invariant(
                $"deleted {old[0].Count} + new {now[0].Count} != {80_000 + before.Count}"),
            _ => null,
        };
    }

    #endregion
}
