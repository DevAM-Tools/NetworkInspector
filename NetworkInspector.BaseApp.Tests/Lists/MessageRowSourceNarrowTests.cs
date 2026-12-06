// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using TestLimits = NetworkInspector.BaseApp.Tests.Agents.TestLimits;

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>The narrowing of the Messages rows: the parts of <see cref="MessageNarrowing"/> and their guards, the
/// narrowed index of
/// <see cref="MessageRowSource"/> (0, 1, 2 matches, all hidden, a new arrival, a deleted entry, the scan step
/// boundary), the chip
/// counts (each chip counts every other part, not its own), the hidden count, the throttled scan without a narrowing,
/// the
/// published state read from another thread, and the narrowed scan's zero bytes per row.</summary>
/// <remarks>Host effect: Contained (in-process hub, no browser).</remarks>
public sealed class MessageRowSourceNarrowTests
{
    #region Helpers

    /// <summary>A hub of up to <paramref name="entries"/> messages.</summary>
    /// <param name="entries">The ring size.</param>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub(string entries = "1000") =>
        new(TimeProvider.System, TestLimits.Set(BaseAppLimits.MessagesEntries, entries).Limit,
            TestLimits.Set(BaseAppLimits.MessagesTextSize, "4096").Limit, null);

    /// <summary>A filter of the given parts.</summary>
    /// <param name="text">The text; empty for none.</param>
    /// <param name="types">The pressed types.</param>
    /// <param name="source">The pressed source.</param>
    /// <param name="instance">The pressed instance.</param>
    /// <param name="mode">How the text matches.</param>
    /// <returns>The filter, with the matcher of the text in the mode.</returns>
    private static MessageNarrowing _By(string text = "", MessageType[]? types = null, string? source = null,
        string? instance = null,
        TextMatchMode mode = TextMatchMode.Contains) =>
        new(TestMatchers.Of(text, mode), types ?? [], source, instance);

    /// <summary>The texts of every shown row, in order.</summary>
    /// <param name="source">The rows.</param>
    /// <returns>The texts.</returns>
    private static string[] _Texts(MessageRowSource source)
    {
        MessageEntry[] rows = new MessageEntry[source.Count];
        int read = source.Read(0, rows);
        return [.. rows.Take(read).Select(static row => row.Text)];
    }

    /// <summary>The seed of the chip tests: Errors <c>Disk full</c> (plugin, counter 1) and <c>Link lost</c> (plugin),
    /// Error
    /// <c>Counter jammed</c> (app), Warning <c>Slow disk</c> (app, counter 1), Info <c>Note</c> (app).</summary>
    /// <returns>The hub.</returns>
    private static MessageHub _Seeded()
    {
        MessageHub hub = _Hub();
        hub.Emit(MessageType.Error, "plugin", "Disk full", "counter:1");
        hub.Emit(MessageType.Error, "plugin", "Link lost");
        hub.Emit(MessageType.Error, "app", "Counter jammed");
        hub.Emit(MessageType.Warning, "app", "Slow disk", "counter:1");
        hub.Emit(MessageType.Info, "app", "Note");
        return hub;
    }

    #endregion

    #region Narrowing parts and guards

    [Test]
    public async Task NarrowingRefusesNullTypesAndAnUndeclaredTypeAndKeepsItsMatcher()
    {
        TextMatcher? matcher = TestMatchers.Of("disk");

        await Assert.That(() => new MessageNarrowing(null, null!, null, null)).Throws<ArgumentNullException>();
        await Assert.That(() => new MessageNarrowing(null, [(MessageType)9], null, null))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(new MessageNarrowing(matcher, [], null, null).Matcher).IsSameReferenceAs(matcher);
        await Assert.That(MessageNarrowing.None.Matcher).IsNull();
    }

    [Test]
    public async Task EachModeMatchesTheTextTheSourceOrTheExceptionText()
    {
        MessageRowFields port = new(new MessageId(1), MessageType.Info, "app", "Port 5100 is taken; Sample Application uses 5101", null,
            "System.Net.Sockets.SocketException: in use");

        await Assert.That(_By("port", mode: TextMatchMode.StartsWith).TextPasses(port)).IsTrue();
        await Assert.That(_By("5100", mode: TextMatchMode.StartsWith).TextPasses(port)).IsFalse();
        await Assert.That(_By("5101", mode: TextMatchMode.EndsWith).TextPasses(port)).IsTrue();
        await Assert.That(_By("IN USE", mode: TextMatchMode.EndsWith).TextPasses(port)).IsTrue();
        await Assert.That(_By("port", mode: TextMatchMode.EndsWith).TextPasses(port)).IsFalse();
        await Assert.That(_By("^port \\d+ is taken", mode: TextMatchMode.Pattern).TextPasses(port)).IsTrue();
        await Assert.That(_By("^APP$", mode: TextMatchMode.Pattern).TextPasses(port)).IsTrue();
        await Assert.That(_By("^taken", mode: TextMatchMode.Pattern).TextPasses(port)).IsFalse();
        await Assert.That(_By("^port").TextPasses(port)).IsFalse();
    }

    [Test]
    [Arguments("", false, null, null, true)]
    [Arguments("a", false, null, null, false)]
    [Arguments("", true, null, null, false)]
    [Arguments("", false, "app", null, false)]
    [Arguments("", false, null, "counter:1", false)]
    public async Task NarrowingIsEmptyOnlyWithoutAnyPart(string text, bool error, string? source, string? instance,
        bool empty)
    {
        MessageNarrowing narrowing = _By(text, error ? [MessageType.Error] : [], source, instance);

        await Assert.That(narrowing.IsEmpty).IsEqualTo(empty);
        await Assert.That(MessageNarrowing.None.IsEmpty).IsTrue();
    }

    [Test]
    public async Task TextMatchesTextSourceAndExceptionIgnoringCaseAsPlainCharacters()
    {
        MessageRowFields plain = new(new MessageId(1), MessageType.Info, "Sample Plugin", "<b>.* bold", null, "System.IO.IOException: Disk");
        MessageRowFields pattern = plain with { Text = "<b>yy bold", Source = "app", ExceptionText = null };

        await Assert.That(_By("PLUGIN").TextPasses(plain)).IsTrue();
        await Assert.That(_By("ioexception").TextPasses(plain)).IsTrue();
        await Assert.That(_By("<b>.*").TextPasses(plain)).IsTrue();
        await Assert.That(_By("<b>.*").TextPasses(pattern)).IsFalse();
        await Assert.That(_By("disk").TextPasses(pattern)).IsFalse();
        await Assert.That(_By().TextPasses(pattern)).IsTrue();
    }

    [Test]
    public async Task TypeSourceAndInstancePartsPassOnlyTheirValuesOrAnyWithoutOne()
    {
        MessageNarrowing none = _By();
        MessageNarrowing picked = _By(types: [MessageType.Error, MessageType.Info], source: "app", instance: "counter:1");

        await Assert.That(none.TypePasses((MessageType)9)).IsTrue();
        await Assert.That(picked.TypePasses(MessageType.Error)).IsTrue();
        await Assert.That(picked.TypePasses(MessageType.Info)).IsTrue();
        await Assert.That(picked.TypePasses(MessageType.Warning)).IsFalse();
        await Assert.That(picked.TypePasses((MessageType)9)).IsFalse();
        await Assert.That(picked.SourcePasses("app")).IsTrue();
        await Assert.That(picked.SourcePasses("App")).IsFalse();
        await Assert.That(picked.InstancePasses("counter:1")).IsTrue();
        await Assert.That(picked.InstancePasses(null)).IsFalse();
        await Assert.That(none.InstancePasses(null)).IsTrue();
    }

    #endregion

    #region Narrowed index

    [Test]
    [Arguments("zzz", new string[0])]
    [Arguments("one", new[] { "one" })]
    [Arguments("o", new[] { "two", "one" })]
    public async Task NarrowedIndexHoldsTheMatchingRowsNewestFirst(string text, string[] expected)
    {
        MessageHub hub = _Hub();
        hub.Emit(MessageType.Info, "src", "one");
        hub.Emit(MessageType.Info, "src", "two");
        hub.Emit(MessageType.Info, "src", "three");
        MessageRowSource source = new(hub);
        source.Narrow(_By(text));

        // "o" matches "two" and "one" but not "three": the expectation lists them newest first.
        string[] shown = _Texts(source);

        await Assert.That(source.IsNarrowed).IsTrue();
        await Assert.That(source.Count).IsEqualTo(expected.Length);
        await Assert.That(source.Total).IsEqualTo(3);
        await Assert.That(source.Hidden).IsEqualTo(3 - expected.Length);
        await Assert.That(shown).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    [Test]
    public async Task WithoutNarrowingEveryRowShowsAndNoneIsHidden()
    {
        MessageHub hub = _Seeded();
        MessageRowSource source = new(hub);
        source.Narrow(_By("disk"));
        source.Narrow(null);

        await Assert.That(source.IsNarrowed).IsFalse();
        await Assert.That(source.Count).IsEqualTo(5);
        await Assert.That(source.Hidden).IsEqualTo(0);
        await Assert.That(_Texts(source)[0]).IsEqualTo("Note");
    }

    [Test]
    public async Task ANarrowingThatHidesEveryRowShowsNoneAndHidesAll()
    {
        MessageRowSource source = new(_Seeded());
        source.Narrow(_By(types: [MessageType.Info], source: "plugin"));
        MessageEntry[] buffer = new MessageEntry[4];

        await Assert.That(source.Count).IsEqualTo(0);
        await Assert.That(source.Hidden).IsEqualTo(5);
        await Assert.That(source.Read(0, buffer)).IsEqualTo(0);
    }

    [Test]
    public async Task ARefreshAfterANewArrivalShowsItWhenItMatches()
    {
        MessageHub hub = _Hub();
        hub.Emit(MessageType.Info, "src", "m");
        MessageRowSource source = new(hub);
        source.Narrow(_By("zzz"));
        long before = source.Count;
        hub.Emit(MessageType.Info, "src", "zzz found");
        hub.Emit(MessageType.Info, "src", "other");
        source.Refresh();

        await Assert.That(before).IsEqualTo(0);
        await Assert.That(_Texts(source)).IsEquivalentTo(["zzz found"], CollectionOrdering.Matching);
        await Assert.That(source.Hidden).IsEqualTo(2);
    }

    [Test]
    public async Task ADeletedEntryLeavesTheNarrowedRowsAtTheNextRefresh()
    {
        MessageHub hub = _Seeded();
        MessageRowSource source = new(hub);
        source.Narrow(_By(types: [MessageType.Error]));
        MessageEntry[] first = new MessageEntry[1];
        _ = source.Read(0, first);
        bool deleted = hub.TryDelete(first[0].Id);
        source.Refresh();
        bool found = source.TryFind(first[0], out long row);

        await Assert.That(deleted).IsTrue();
        await Assert.That(_Texts(source)).IsEquivalentTo(["Link lost", "Disk full"], CollectionOrdering.Matching);
        await Assert.That(found).IsFalse();
        await Assert.That(row).IsEqualTo(-1);
    }

    [Test]
    [Arguments(255)]
    [Arguments(256)]
    [Arguments(257)]
    [Arguments(513)]
    public async Task TheScanCrossesItsStepBoundaryAndTheIndexGrows(int count)
    {
        MessageHub hub = _Hub();
        for (int index = 0; index < count; index++)
        {
            hub.Emit(index % 2 == 0 ? MessageType.Info : MessageType.Warning, "src", Invariant($"m{index}"));
        }

        MessageRowSource source = new(hub);
        source.Narrow(_By(types: [MessageType.Info, MessageType.Warning]));
        string[] all = _Texts(source);
        source.Narrow(_By(types: [MessageType.Info]));
        string[] infos = _Texts(source);
        int expectedInfos = (count + 1) / 2;

        await Assert.That(all.Length).IsEqualTo(count);
        await Assert.That(all[0]).IsEqualTo(Invariant($"m{count - 1}"));
        await Assert.That(all[^1]).IsEqualTo("m0");
        await Assert.That(infos.Length).IsEqualTo(expectedInfos);
        await Assert.That(infos[^1]).IsEqualTo("m0");
        await Assert.That(infos.All(static text => int.Parse(text[1..], CultureInfo.InvariantCulture) % 2 == 0))
            .IsTrue();
    }

    [Test]
    public async Task ReadMapsFromAMiddleRowAndStopsAtTheEndAndFindGivesTheNarrowedRow()
    {
        MessageRowSource source = new(_Seeded());
        source.Narrow(_By(types: [MessageType.Error]));
        MessageEntry[] buffer = new MessageEntry[5];
        int read = source.Read(1, buffer);
        bool found = source.TryFind(buffer[1], out long row);
        MessageEntry[] all = new MessageEntry[5];
        _ = new MessageRowSource(_Seeded()).Read(0, all);
        bool hidden = source.TryFind(all[0], out long none);

        await Assert.That(read).IsEqualTo(2);
        await Assert.That(buffer[0].Text).IsEqualTo("Link lost");
        await Assert.That(buffer[1].Text).IsEqualTo("Disk full");
        await Assert.That(found).IsTrue();
        await Assert.That(row).IsEqualTo(2);
        await Assert.That(hidden).IsFalse();
        await Assert.That(none).IsEqualTo(-1);
        await Assert.That(() => source.Read(-1, buffer)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(source.Read(3, buffer)).IsEqualTo(0);
    }

    [Test]
    public async Task ARefreshWithoutAChangeKeepsTheScanButStillRaisesANewGeneration()
    {
        MessageHub hub = _Seeded();
        MessageRowSource source = new(hub);
        source.Narrow(_By("disk"));
        long scans = source.Scans;
        List<RowSourceChange> changes = [];
        source.Changed += (_, change) => changes.Add(change);
        source.Refresh();
        long unchanged = source.Scans;
        hub.Emit(MessageType.Info, "app", "Disk ok");
        source.Refresh();

        await Assert.That(unchanged).IsEqualTo(scans);
        await Assert.That(source.Scans).IsEqualTo(scans + 1);
        await Assert.That(changes.Select(static change => change.Count)).IsEquivalentTo([2L, 3L], CollectionOrdering
            .Matching);
        await Assert.That(changes[1].Generation).IsEqualTo(changes[0].Generation + 1);
    }

    #endregion

    #region Chip counts

    [Test]
    public async Task EachChipCountsTheEntriesThatPassEveryOtherPartButNotItsOwn()
    {
        MessageRowSource source = new(_Seeded());
        source.Narrow(_By("disk", [MessageType.Error], instance: "counter:1"));

        // Types count text and instance ("Disk full", "Slow disk"); sources count text, type, instance; instances text,
        // type, source.
        await Assert.That(source.Count).IsEqualTo(1);
        await Assert.That(source.TypeCount(MessageType.Error)).IsEqualTo(1);
        await Assert.That(source.TypeCount(MessageType.Warning)).IsEqualTo(1);
        await Assert.That(source.TypeCount(MessageType.Info)).IsEqualTo(0);
        await Assert.That(source.TypeCount((MessageType)9)).IsEqualTo(0);
        await Assert.That(source.SourceCounts["plugin"]).IsEqualTo(1);
        await Assert.That(source.SourceCounts["app"]).IsEqualTo(0);
        await Assert.That(source.InstanceCounts["counter:1"]).IsEqualTo(1);
        await Assert.That(source.InstanceCounts.Count).IsEqualTo(1);
    }

    [Test]
    public async Task WithoutNarrowingTypesReadTheHubAndSourcesAndInstancesCountAll()
    {
        MessageHub hub = _Seeded();
        MessageRowSource source = new(hub);
        source.Refresh();
        hub.Emit(MessageType.Error, "app", "Late");

        await Assert.That(source.TypeCount(MessageType.Error)).IsEqualTo(4);
        await Assert.That(source.TypeCount(MessageType.Warning)).IsEqualTo(1);
        await Assert.That(source.TypeCount(MessageType.Info)).IsEqualTo(1);
        await Assert.That(source.TypeCount((MessageType)9)).IsEqualTo(0);
        await Assert.That(source.SourceCounts["plugin"]).IsEqualTo(2);
        await Assert.That(source.SourceCounts["app"]).IsEqualTo(3);
        await Assert.That(source.InstanceCounts["counter:1"]).IsEqualTo(2);
    }

    [Test]
    public async Task WithoutNarrowingTheChipsFollowAtMostOncePerSecondAndAtOnceAfterANarrowingEnds()
    {
        ManualTime time = new();
        MessageHub hub = _Hub();
        hub.Emit(MessageType.Info, "first", "a");
        MessageRowSource source = new(hub, time);
        source.Refresh();
        hub.Emit(MessageType.Info, "second", "b");
        source.Refresh();
        bool soon = source.SourceCounts.ContainsKey("second");
        time.Advance(TimeSpan.FromSeconds(1));
        source.Refresh();
        bool later = source.SourceCounts.ContainsKey("second");
        source.Narrow(_By(source: "first"));
        hub.Emit(MessageType.Info, "third", "c");
        source.Narrow(null);
        bool afterNarrowing = source.SourceCounts.ContainsKey("third");

        await Assert.That(soon).IsFalse();
        await Assert.That(later).IsTrue();
        await Assert.That(afterNarrowing).IsTrue();
        await Assert.That(source.Count).IsEqualTo(3);
    }

    #endregion

    #region Claims

    [Test]
    public async Task ThePublishedStateReadsConsistentlyFromAnotherThread()
    {
        MessageRowSource source = new(_Seeded());
        MessageNarrowing errors = _By(types: [MessageType.Error]);
        using CancellationTokenSource stop = new();
        int broken = 0;
        Task reader = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                // Count, Total, and Hidden of one state: never more shown than total, never a negative hidden count.
                long count = source.Count;
                long hidden = source.Hidden;
                if (hidden < 0 || count > 5 || hidden > 5)
                {
                    _ = Interlocked.Increment(ref broken);
                }
            }
        });
        for (int round = 0; round < 2_000; round++)
        {
            source.Narrow(round % 2 == 0 ? errors : null);
        }

        await stop.CancelAsync();
        await reader;

        await Assert.That(broken).IsEqualTo(0);
    }

    [Test]
    public async Task ANarrowedScanAllocatesNothingPerScannedRowAfterWarmUp()
    {
        long small = _SmallestScanBytes(1_024);
        long large = _SmallestScanBytes(4_096);

        // The two scans differ only in their rows: any byte per row would make the larger scan allocate 3,072 times
        // that much more.
        // What both allocate (the published state of the refresh) is the same per scan.
        await Assert.That(large).IsEqualTo(small).Because(Invariant($"{small} B for 1,024 rows, {large} B for 4,096 rows"));
        await Assert.That(large).IsLessThanOrEqualTo(256L).Because(Invariant($"a scan allocates {large} B besides the rows"));
    }

    /// <summary>The fewest bytes one narrowed rescan of <paramref name="rows"/> rows allocated on this thread, over
    /// five rounds after
    /// one warm-up scan; each round sets a new narrowing (a new reference), so each round scans the whole
    /// view.</summary>
    /// <param name="rows">The rows of the view.</param>
    /// <returns>The bytes of the smallest round.</returns>
    private static long _SmallestScanBytes(int rows)
    {
        MessageHub hub = _Hub(rows.ToString(CultureInfo.InvariantCulture));
        for (int index = 0; index < rows; index++)
        {
            hub.Emit(index % 3 == 0
                ? MessageType.Warning
                : MessageType.Info, index % 2 == 0
                ? "a"
                : "b", Invariant($"m{index}"),
                index % 5 == 0 ? "counter:1" : null);
        }

        // Built before the measurement: the warm-up narrowing matches the most rows, so the index never grows in a
        // measured round.
        MessageNarrowing[] narrowings = [_By("m1"), _By("m2"), _By("m1", [MessageType.Info]), _By("m2", source: "a"), _By("m1"),
            _By("m2")];
        MessageRowSource source = new(hub);
        source.Narrow(narrowings[0]);
        long smallest = long.MaxValue;
        for (int round = 1; round < narrowings.Length; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            source.Narrow(narrowings[round]);
            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return source.Total == rows
            ? smallest
            : throw new InvalidOperationException(Invariant($"The scan read {source.Total} of {rows} rows."));
    }

    #endregion
}
