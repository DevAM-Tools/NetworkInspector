// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>The row source of the snapshot pages (Jobs, Commands, Plugins): replace, bounded reads, find by
/// id.</summary>
public sealed class SnapshotRowSourceTests
{
    [Test]
    public async Task ReplaceRaisesOneReplacedChangeWithTheNewCount()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        List<RowSourceChange> changes = [];
        source.Changed += (_, change) => changes.Add(change);
        source.Replace([1, 2, 3]);
        source.Replace([4]);

        await Assert.That(changes).IsEquivalentTo(new[] { new RowSourceChange(3, 1, true), new RowSourceChange(1, 2,
            true) });
        await Assert.That(source.Count).IsEqualTo(1);
        await Assert.That(source.Generation).IsEqualTo(2);
    }

    [Test]
    public async Task ReadCopiesTheRangeAndStopsAtTheEnd()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        source.Replace([10, 20, 30]);
        long[] buffer = new long[5];
        int tail = await source.ReadAsync(1, buffer, CancellationToken.None);
        int beyond = await source.ReadAsync(3, buffer, CancellationToken.None);
        int negative = await source.ReadAsync(-1, buffer, CancellationToken.None);

        await Assert.That(tail).IsEqualTo(2);
        await Assert.That(buffer[..2]).IsEquivalentTo(new long[] { 20, 30 });
        await Assert.That(beyond).IsEqualTo(0);
        await Assert.That(negative).IsEqualTo(0);
    }

    [Test]
    public async Task ReplaceCopiesTheItemsSoTheCallerMayReuseItsList()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        List<long> items = [1, 2];
        source.Replace(items);
        items[0] = 99;
        long[] buffer = new long[2];
        _ = await source.ReadAsync(0, buffer, CancellationToken.None);

        await Assert.That(buffer[0]).IsEqualTo(1);
    }

    [Test]
    public async Task TryFindMatchesByIdNotByReference()
    {
        SnapshotRowSource<(long Id, string State)> source = new(static item => item.Id, new RecordingSink());
        source.Replace([(7, "running"), (8, "running")]);
        bool found = source.TryFind((8, "completed"), out long row);
        bool missing = source.TryFind((9, "running"), out long none);

        await Assert.That(found).IsTrue();
        await Assert.That(row).IsEqualTo(1);
        await Assert.That(missing).IsFalse();
        await Assert.That(none).IsEqualTo(-1);
    }

    [Test]
    public async Task NullArgumentsAreRefused()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());

        await Assert.That(() => new SnapshotRowSource<long>(null!, new RecordingSink()))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new SnapshotRowSource<long>(static item => item, null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => source.Replace(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task WithoutAnOrderEachReplaceKeepsItsOwnOrder()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        source.Replace([3, 1, 2]);

        await Assert.That(await _ShownAsync(source)).IsEquivalentTo(new long[] { 3, 1, 2 }, CollectionOrdering
            .Matching);
        await Assert.That(source.All).IsEquivalentTo(new long[] { 3, 1, 2 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task AnOrderSortsEveryReplace()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink(), static (left, right) => right
            .CompareTo(left));
        source.Replace([1, 3, 2]);
        long[] first = await _ShownAsync(source);
        source.Replace([5, 4, 6]);

        await Assert.That(first).IsEquivalentTo(new long[] { 3, 2, 1 }, CollectionOrdering.Matching);
        await Assert.That(await _ShownAsync(source)).IsEquivalentTo(new long[] { 6, 5, 4 }, CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task WithoutANarrowingNothingIsHidden()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        source.Replace([1, 2]);

        await Assert.That(source.IsNarrowed).IsFalse();
        await Assert.That(source.Hidden).IsEqualTo(0);
        await Assert.That(source.Total).IsEqualTo(2);
        await Assert.That(source.Count).IsEqualTo(2);
    }

    [Test]
    public async Task NarrowShowsTheKeptItemsInOrderAndCountsTheHiddenOnes()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        List<RowSourceChange> changes = [];
        source.Replace([1, 2, 3, 4]);
        source.Changed += (_, change) => changes.Add(change);

        source.Narrow(static item => item % 2 == 0);

        await Assert.That(await _ShownAsync(source)).IsEquivalentTo(new long[] { 2, 4 }, CollectionOrdering.Matching);
        await Assert.That(source.IsNarrowed).IsTrue();
        await Assert.That(source.Hidden).IsEqualTo(2);
        await Assert.That(source.Total).IsEqualTo(4);
        await Assert.That(source.All).IsEquivalentTo(new long[] { 1, 2, 3, 4 }, CollectionOrdering.Matching);
        await Assert.That(changes).IsEquivalentTo(new[] { new RowSourceChange(2, 2, true) });
    }

    [Test]
    public async Task ANarrowingStaysForTheNextReplace()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        source.Narrow(static item => item > 10);
        source.Replace([5, 11, 20, 9]);

        await Assert.That(await _ShownAsync(source)).IsEquivalentTo(new long[] { 11, 20 }, CollectionOrdering.Matching);
        await Assert.That(source.Hidden).IsEqualTo(2);
    }

    [Test]
    public async Task ANarrowingThatKeepsNothingShowsNoRowButStaysNarrowed()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        source.Replace([1, 2]);
        source.Narrow(static _ => false);
        long[] buffer = new long[2];

        await Assert.That(source.Count).IsEqualTo(0);
        await Assert.That(await source.ReadAsync(0, buffer, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(source.IsNarrowed).IsTrue();
        await Assert.That(source.Hidden).IsEqualTo(2);
    }

    [Test]
    public async Task ANarrowingOfAnEmptyListHidesNothing()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        source.Narrow(static _ => true);

        await Assert.That(source.Count).IsEqualTo(0);
        await Assert.That(source.Hidden).IsEqualTo(0);
        await Assert.That(source.IsNarrowed).IsTrue();
    }

    [Test]
    public async Task NarrowNullShowsEveryItemAgain()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        source.Replace([1, 2, 3]);
        source.Narrow(static item => item == 2);
        source.Narrow(null);

        await Assert.That(await _ShownAsync(source)).IsEquivalentTo(new long[] { 1, 2, 3 }, CollectionOrdering
            .Matching);
        await Assert.That(source.IsNarrowed).IsFalse();
        await Assert.That(source.Hidden).IsEqualTo(0);
    }

    [Test]
    public async Task TryFindSeesOnlyTheShownRows()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        source.Replace([1, 2, 3]);
        source.Narrow(static item => item != 2);
        bool hidden = source.TryFind(2, out long none);
        bool shown = source.TryFind(3, out long row);

        await Assert.That(hidden).IsFalse();
        await Assert.That(none).IsEqualTo(-1);
        await Assert.That(shown).IsTrue();
        await Assert.That(row).IsEqualTo(1);
    }

    [Test]
    public async Task AThrowingMatchKeepsThePreviousRows()
    {
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        source.Replace([1, 2]);
        long generation = source.Generation;

        await Assert.That(() => source.Narrow(static _ => throw new InvalidOperationException("match failed")))
            .Throws<InvalidOperationException>();
        await Assert.That(await _ShownAsync(source)).IsEquivalentTo(new long[] { 1, 2 }, CollectionOrdering.Matching);
        await Assert.That(source.Generation).IsEqualTo(generation);
    }

    [Test]
    public async Task ReadersOnOtherThreadsSeeAWholeStateWhileTheOwnerNarrowsAndReplaces()
    {
        // The owner replaces and narrows on one thread; readers on others must see Count, Hidden, and Total from one
        // state: the
        // shown rows are always the even items of a full list of 100, so Count is 50 or 100 and Hidden is 0 or 50.
        SnapshotRowSource<long> source = new(static item => item, new RecordingSink());
        long[] items = [.. Enumerable.Range(0, 100).Select(static value => (long)value)];
        source.Replace(items);
        Func<long, bool> even = static item => item % 2 == 0;
        Task owner = Task.Run(() =>
        {
            for (int round = 0; round < 2_000; round++)
            {
                source.Narrow(round % 2 == 0
                    ? even
                    : null);
                source.Replace(items);
            }
        });
        List<string> torn = [];
        Task reader = Task.Run(async () =>
        {
            long[] buffer = new long[100];
            while (!owner.IsCompleted)
            {
                int read = await source.ReadAsync(0, buffer, CancellationToken.None);
                long total = source.Total;
                if (read is not (50 or 100) || total != 100)
                {
                    torn.Add(Invariant($"read {read}, total {total}"));
                }
            }
        });
        await Task.WhenAll(owner, reader);

        await Assert.That(torn).IsEmpty();
    }

    /// <summary>The shown rows of a source.</summary>
    /// <param name="source">The source.</param>
    /// <returns>Its rows in order.</returns>
    private static async Task<long[]> _ShownAsync(SnapshotRowSource<long> source)
    {
        long[] buffer = new long[source.Count];
        int read = await source.ReadAsync(0, buffer, CancellationToken.None);
        return buffer[..read];
    }
}

/// <summary>The row source of the Messages page: a view per refresh, newest first, find by id.</summary>
public sealed class MessageRowSourceTests
{
    /// <summary>A hub of up to <paramref name="entries"/> messages.</summary>
    /// <param name="entries">The ring size.</param>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub(string entries = "1000") =>
        new(TimeProvider.System, Agents.TestLimits.Set(BaseAppLimits.MessagesEntries, entries).Limit,
            Agents.TestLimits.Set(BaseAppLimits.MessagesTextSize, "4096").Limit, null);

    [Test]
    public async Task CountFollowsTheViewUntilRefresh()
    {
        MessageHub hub = _Hub();
        hub.Emit(MessageType.Info, "test", "one");
        MessageRowSource source = new(hub);
        long before = source.Count;
        hub.Emit(MessageType.Info, "test", "two");
        long stale = source.Count;
        List<RowSourceChange> changes = [];
        source.Changed += (_, change) => changes.Add(change);
        source.Refresh();

        await Assert.That(before).IsEqualTo(stale);
        await Assert.That(source.Count).IsEqualTo(before + 1);
        await Assert.That(changes).IsEquivalentTo(new[] { new RowSourceChange(before + 1, 1, true) });
    }

    [Test]
    public async Task RowsAreNewestFirstAndFoundById()
    {
        MessageHub hub = _Hub();
        hub.Emit(MessageType.Warning, "test", "older");
        hub.Emit(MessageType.Error, "test", "newer");
        MessageRowSource source = new(hub);
        MessageEntry[] rows = new MessageEntry[2];
        int read = await source.ReadAsync(0, rows, CancellationToken.None);
        bool found = source.TryFind(rows[1], out long row);

        await Assert.That(read).IsEqualTo(2);
        await Assert.That(rows[0].Text).IsEqualTo("newer");
        await Assert.That(rows[1].Text).IsEqualTo("older");
        await Assert.That(found).IsTrue();
        await Assert.That(row).IsEqualTo(1);
    }

    [Test]
    public async Task NullHubIsRefused() => await Assert.That(() => new MessageRowSource(null!))
        .Throws<ArgumentNullException>();
}

/// <summary>Agent answers write times as UTC with Z and read any ISO offset form.</summary>
public sealed class UtcTimeJsonTests
{
    [Test]
    public async Task OffsetTimeIsWrittenAsUtcWithZ()
    {
        DateTimeOffset berlin = new(2026, 11, 16, 14, 5, 9, TimeSpan.FromHours(1));
        string json = JsonSerializer.Serialize(berlin, BaseJson.Options);

        await Assert.That(json).IsEqualTo("\"2026-11-16T13:05:09Z\"");
    }

    [Test]
    public async Task FractionIsWrittenOnlyWhenPresent()
    {
        DateTimeOffset whole = new(2026, 11, 16, 13, 5, 9, TimeSpan.Zero);
        DateTimeOffset time = whole.AddTicks(1_234_500);
        DateTimeOffset?[] values = [time, null];
        string json = JsonSerializer.Serialize(values, BaseJson.Options);

        await Assert.That(json).IsEqualTo("[\"2026-11-16T13:05:09.12345Z\",null]");
    }

    [Test]
    public async Task OffsetFormIsReadToTheSameInstant()
    {
        DateTimeOffset read = JsonSerializer.Deserialize<DateTimeOffset>("\"2026-11-16T14:05:09+01:00\"", BaseJson.Options);
        DateTimeOffset utc = JsonSerializer.Deserialize<DateTimeOffset>("\"2026-11-16T13:05:09Z\"", BaseJson.Options);

        await Assert.That(read).IsEqualTo(utc);
    }

    [Test]
    public async Task TextThatIsNoTimeIsRefused() =>
        await Assert.That(() => JsonSerializer.Deserialize<DateTimeOffset>("\"yesterday\"", BaseJson.Options))
            .Throws<JsonException>();
}

/// <summary>The badges of the base pages: unseen Errors and Warnings for Messages, running jobs for Jobs.</summary>
[Category("Slow")] // Slow by design: a whole application in process.
public sealed class BaseBadgesTests
{
    [Test]
    public async Task MessagesCountsUnseenErrorsAndWarningsOnly()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        CoreComposition composition = sample.Composition;
        composition.Messages.MarkSeen();
        composition.Messages.Emit(MessageType.Info, "test", "info");
        composition.Messages.Emit(MessageType.Warning, "test", "warning");
        composition.Messages.Emit(MessageType.Error, "test", "error");
        long unseen = BaseBadges.CountOf(composition, "messages");
        composition.Messages.MarkSeen();
        long seen = BaseBadges.CountOf(composition, "messages");
        long other = BaseBadges.CountOf(composition, "welcome");

        await Assert.That(unseen).IsEqualTo(2);
        await Assert.That(seen).IsEqualTo(0);
        await Assert.That(other).IsEqualTo(0);
    }

    [Test]
    public async Task JobsCountsRunningAndPendingJobs()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await sample.WaitJobsEndedAsync();
        int before = BaseBadges.RunningJobs(sample.Composition);
        (int status, JsonDocument body) = await sample.PostCommandAsync("sample.job.count", "{\"to\":0,\"stepMilliseconds\":50}");
        body.Dispose();
        int running = BaseBadges.RunningJobs(sample.Composition);
        long badge = BaseBadges.CountOf(sample.Composition, "jobs");

        await Assert.That(status).IsEqualTo(200);
        await Assert.That(running).IsEqualTo(before + 1);
        await Assert.That(badge).IsEqualTo(running);
    }

    [Test]
    public async Task NullCompositionIsRefused()
    {
        await Assert.That(() => BaseBadges.CountOf(null!, "jobs")).Throws<ArgumentNullException>();
        await Assert.That(() => BaseBadges.RunningJobs(null!)).Throws<ArgumentNullException>();
    }
}
