// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Messages;

/// <summary>The message hub: keys, repeats, limits, deletes, the seen mark, the change notice, stack traces, and the
/// memory of
/// deleted entries.</summary>
internal sealed class MessageHubTests
{
    #region Helpers

    /// <summary>A hub with the given limit texts and an optional log.</summary>
    /// <param name="time">The clock.</param>
    /// <param name="entries">The value of messages.entries, or null for the default.</param>
    /// <param name="textSize">The value of messages.textSize, or null for the default.</param>
    /// <param name="log">The log file, or null.</param>
    /// <param name="stackTraces">Whether <c>messages.stackTraces</c> is on; off like its default.</param>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub(TimeProvider time, string? entries = null, string? textSize = null, LogFile? log =
        null, bool stackTraces = false) =>
        new(time, TestLimits.Live(BaseAppLimits.MessagesEntries, entries), TestLimits.Live(BaseAppLimits
            .MessagesTextSize, textSize), log,
            stackTraces
                ? static () => true
                : static () => false);

    /// <summary>Opens a log file in <paramref name="folder"/> with default limits.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="time">The clock.</param>
    /// <returns>The log file.</returns>
    private static LogFile _Log(TempFolder folder, TimeProvider time)
    {
        if (!LogFile.TryOpen(folder.Combine("logs"), "app", TestLimits.Live(BaseAppLimits.LogFileSize), TestLimits.Live(
            BaseAppLimits.LogFiles),
            time, out LogFile? log, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return log;
    }

    /// <summary>Every line of every log file in the folder, in file name order.</summary>
    /// <param name="folder">The test folder.</param>
    /// <returns>The lines.</returns>
    private static string[] _LogLines(TempFolder folder) =>
        [.. Directory.GetFiles(folder.Combine("logs")).Order(StringComparer.Ordinal).SelectMany(File.ReadAllLines)];

    /// <summary>The Warnings of the hub that name a key.</summary>
    /// <param name="hub">The hub.</param>
    /// <param name="key">The key.</param>
    /// <returns>The warnings.</returns>
    private static MessageEntry[] _WarningsNaming(MessageHub hub, string key) =>
        [.. hub.Read().Where(entry => entry.Type == MessageType.Warning && entry.Text.Contains(key, StringComparison
            .Ordinal))];

    #endregion

    #region Keys and repeats

    [Test, Property("Card", "TEST-MSG-EMIT-CONCURRENT")]
    [Category("Slow")] // Slow by design: eight threads emit 160,000 messages.
    public async Task EightThreadsCountEveryRepeatOfTwoKeys()
    {
        RecordingClock clock = new();
        MessageHub hub = _Hub(clock);
        using Barrier barrier = new(8);

        // Each thread alternates the two keys, so its clock reads at even positions belong to the Warning, odd to the
        // Error.
        Thread[] threads = [.. Enumerable.Range(0, 8).Select(_ => new Thread(() =>
        {
            barrier.SignalAndWait();
            for (int index = 0; index < 10_000; index++)
            {
                hub.Emit(MessageType.Warning, "Burst", "Disk slow");
                hub.Emit(MessageType.Error, "Net", "Port closed");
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

        IReadOnlyList<MessageEntry> entries = hub.Read();
        await Assert.That(entries.Count).IsEqualTo(2);
        MessageEntry warning = entries.Single(static entry => entry.Type == MessageType.Warning);
        MessageEntry error = entries.Single(static entry => entry.Type == MessageType.Error);
        await Assert.That(warning.Count).IsEqualTo(80_000);
        await Assert.That(error.Count).IsEqualTo(80_000);
        (long warningFirst, long warningLast) = clock.Range(even: true);
        (long errorFirst, long errorLast) = clock.Range(even: false);
        await Assert.That(warning.First.UtcTicks).IsEqualTo(warningFirst);
        await Assert.That(warning.Last.UtcTicks).IsEqualTo(warningLast);
        await Assert.That(error.First.UtcTicks).IsEqualTo(errorFirst);
        await Assert.That(error.Last.UtcTicks).IsEqualTo(errorLast);
    }

    [Test, Property("Card", "TEST-MSG-EMIT-EQUALITY")]
    public async Task EachKeyFieldSeparatesEntries()
    {
        MessageHub hub = _Hub(new ManualTimeProvider());
        (MessageType Type, string Source, string Text, Exception? Exception)[] keys =
        [
            (MessageType.Warning, "Burst", "Disk slow", null),
            (MessageType.Error, "Burst", "Disk slow", null),
            (MessageType.Warning, "Burst2", "Disk slow", null),
            (MessageType.Warning, "Burst", "Disk slow!", null),
            (MessageType.Warning, "Burst", "Disk slow", new IOException("x")),
            (MessageType.Warning, "Burst", "Disk slow", new IOException("y")),
        ];

        foreach ((MessageType type, string source, string text, Exception? exception) in keys)
        {
            hub.Emit(type, source, text, exception);
        }

        IReadOnlyList<MessageEntry> once = hub.Read();
        foreach ((MessageType type, string source, string text, Exception? exception) in keys)
        {
            hub.Emit(type, source, text, exception);
        }

        await Assert.That(once.Count).IsEqualTo(6);
        await Assert.That(once.All(static entry => entry.Count == 1)).IsTrue();
        IReadOnlyList<MessageEntry> twice = hub.Read();
        await Assert.That(twice.Count).IsEqualTo(6);
        await Assert.That(twice.All(static entry => entry.Count == 2)).IsTrue();
    }

    [Test, Property("Card", "TEST-MSG-REPEAT-CHEAP")]
    public async Task RepeatsAllocateNothingAndNotifyAtPowersOfTwo()
    {
        using TempFolder folder = new();
        ManualTimeProvider time = new();
        LogFile log = _Log(folder, time);
        MessageHub hub = _Hub(time, log: log);
        int changed = 0;
        hub.Changed += (_, _) => changed++;

        hub.Emit(MessageType.Info, "Loop", "Same message");
        long smallest = long.MaxValue;
        for (int round = 0; round < 9; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < 11_111; index++)
            {
                hub.Emit(MessageType.Info, "Loop", "Same message");
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await log.DisposeAsync();

        // One insert and the repeats at 2, 4, …, 65,536.
        await Assert.That(smallest).IsEqualTo(0);
        await Assert.That(changed).IsEqualTo(17);
        string[] lines = [.. _LogLines(folder).Where(static line => line.Contains("Same message", StringComparison.Ordinal))];
        string[] expected = [.. Enumerable.Range(0, 17).Select(static power => power == 0
            ? "Info Loop: Same message"
            : Invariant($"Info Loop: Same message (count {1L << power})"))];
        await Assert.That(lines.Select(static line => line[(line.IndexOf(' ', StringComparison.Ordinal) + 1)..])
            .ToArray())
            .IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(hub.Read().Single().Count).IsEqualTo(100_000);
    }

    [Test]
    public async Task DeleteRetiresBeforeARepeat()
    {
        MessageHub hub = _Hub(new ManualTimeProvider());
        hub.Emit(MessageType.Warning, "S", "Again");
        hub.Emit(MessageType.Warning, "S", "Again");
        MessageEntry first = hub.Read().Single();

        bool deleted = hub.TryDelete(first.Id);
        hub.Emit(MessageType.Warning, "S", "Again");

        await Assert.That(deleted).IsTrue();
        MessageEntry second = hub.Read().Single();
        await Assert.That(second.Count).IsEqualTo(1);
        await Assert.That(second.Id.Value).IsGreaterThan(first.Id.Value);
        await Assert.That(hub.TryDelete(first.Id)).IsFalse();
    }

    [Test]
    public async Task ClearReturnsCountAndEmptiesRead()
    {
        MessageHub hub = _Hub(new ManualTimeProvider());
        hub.Emit(MessageType.Error, "S", "a");
        hub.Emit(MessageType.Warning, "S", "b");
        hub.Emit(MessageType.Info, "S", "c");

        int cleared = hub.Clear();

        await Assert.That(cleared).IsEqualTo(3);
        await Assert.That(hub.Read()).IsEmpty();
        await Assert.That(hub.Counts).IsEqualTo(new MessageCounts(0, 0, 0, 0, 0, 0));
        hub.Emit(MessageType.Error, "S", "a");
        await Assert.That(hub.Read().Single().Count).IsEqualTo(1);
    }

    [Test]
    public async Task MarkSeenResetsUnseenCounts()
    {
        MessageHub hub = _Hub(new ManualTimeProvider());
        hub.Emit(MessageType.Error, "S", "e");
        hub.Emit(MessageType.Warning, "S", "w");
        hub.Emit(MessageType.Info, "S", "i");
        MessageCounts before = hub.Counts;

        hub.MarkSeen();

        await Assert.That(before).IsEqualTo(new MessageCounts(1, 1, 1, 1, 1, 0));
        await Assert.That(hub.Counts).IsEqualTo(new MessageCounts(1, 1, 1, 0, 0, 0));
        hub.Emit(MessageType.Error, "S", "e");
        await Assert.That(hub.Counts.UnseenErrors).IsEqualTo(1);
    }

    [Test]
    public async Task ReadIsNewestFirst()
    {
        ManualTimeProvider time = new();
        MessageHub hub = _Hub(time);
        hub.Emit(MessageType.Info, "S", "first");
        time.Advance(TimeSpan.FromSeconds(1));
        hub.Emit(MessageType.Info, "S", "second");
        time.Advance(TimeSpan.FromSeconds(1));
        hub.Emit(MessageType.Info, "S", "first");

        string[] texts = [.. hub.Read().Select(static entry => entry.Text)];

        // A repeat never moves its entry: the order is the order of first arrival.
        await Assert.That(texts).IsEquivalentTo(["second", "first"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ThrowingChangedHandlerGivesOneErrorWithoutLoop()
    {
        MessageHub hub = _Hub(new ManualTimeProvider());
        int calls = 0;
        hub.Changed += (_, _) =>
        {
            calls++;
            throw new InvalidOperationException("handler broke");
        };

        hub.Emit(MessageType.Info, "S", "x");

        MessageEntry[] errors = [.. hub.Read().Where(static entry => entry.Type == MessageType.Error)];
        await Assert.That(errors.Length).IsEqualTo(1);
        await Assert.That(errors[0].Text).IsEqualTo("A handler of MessageHub.Changed failed: handler broke");
        await Assert.That(calls).IsEqualTo(1);
    }

    [Test]
    public async Task HostileExceptionMessageIsGuarded()
    {
        MessageHub hub = _Hub(new ManualTimeProvider());

        hub.Emit(MessageType.Error, "S", "x", new HostileException());

        MessageEntry entry = hub.Read().Single();
        await Assert.That(entry.ExceptionText).IsEqualTo(typeof(HostileException).FullName + ": (message unavailable)");
    }

    [Test]
    public async Task VersionMovesOnInsertPowerOfTwoDeleteClear()
    {
        MessageHub hub = _Hub(new ManualTimeProvider());
        long start = hub.Version;
        hub.Emit(MessageType.Info, "S", "x");
        long afterInsert = hub.Version;
        hub.Emit(MessageType.Info, "S", "x");
        long afterTwo = hub.Version;
        hub.Emit(MessageType.Info, "S", "x");
        long afterThree = hub.Version;
        _ = hub.TryDelete(hub.Read().Single().Id);
        long afterDelete = hub.Version;
        hub.Emit(MessageType.Info, "S", "y");
        long afterSecond = hub.Version;
        _ = hub.Clear();

        await Assert.That(afterInsert).IsGreaterThan(start);
        await Assert.That(afterTwo).IsGreaterThan(afterInsert);
        await Assert.That(afterThree).IsEqualTo(afterTwo);
        await Assert.That(afterDelete).IsGreaterThan(afterThree);
        await Assert.That(afterSecond).IsGreaterThan(afterDelete);
        await Assert.That(hub.Version).IsGreaterThan(afterSecond);
    }

    [Test]
    public async Task EmitRefusesNullAndUndefinedType()
    {
        MessageHub hub = _Hub(new ManualTimeProvider());

        await Assert.That(() => hub.Emit(MessageType.Info, null!, "x")).Throws<ArgumentNullException>();
        await Assert.That(() => hub.Emit(MessageType.Info, "S", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => hub.Emit((MessageType)3, "S", "x")).Throws<ArgumentOutOfRangeException>();
        await Assert.That(hub.Read()).IsEmpty();
    }

    #endregion

    #region Limits

    [Test, Property("Card", "TEST-MSG-LIMITS")]
    public async Task EntriesAndTextAreBoundedWithTheFullTextInTheLog()
    {
        using TempFolder folder = new();
        ManualTimeProvider time = new();
        LogFile log = _Log(folder, time);
        MessageHub hub = _Hub(time, entries: "10", log: log);
        string large = new('x', 100 * 1024);

        for (int index = 1; index <= 11; index++)
        {
            hub.Emit(MessageType.Info, "S", Invariant($"m {index}"));
        }

        hub.Emit(MessageType.Info, "S", large);
        await log.DisposeAsync();

        IReadOnlyList<MessageEntry> entries = hub.Read();
        await Assert.That(entries.Count).IsEqualTo(10);
        await Assert.That(entries.Any(static entry => entry.Text == "m 1")).IsFalse();
        await Assert.That(_LogLines(folder).Count(static line => line.Contains("Warning messages:", StringComparison.Ordinal)
            && line.Contains("messages.entries", StringComparison.Ordinal))).IsEqualTo(1);
        MessageEntry shortened = entries.Single(static entry => entry.Text.StartsWith("xxx", StringComparison.Ordinal));
        await Assert.That(shortened.Shortened).IsTrue();
        await Assert.That(shortened.Text).EndsWith("… (shortened)");
        await Assert.That(_LogLines(folder).Any(line => line.EndsWith(": " + large, StringComparison.Ordinal))).IsTrue();
    }

    [Test, Property("Card", "TEST-MSG-LIMIT-ENTRIES")]
    public async Task EntriesLimitAtOverAndOff()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), entries: "10");
        for (int index = 1; index <= 10; index++)
        {
            hub.Emit(MessageType.Info, "S", Invariant($"m {index}"));
        }

        int keptAtLimit = hub.Read().Count;
        int warningsAtLimit = _WarningsNaming(hub, "messages.entries").Length;
        hub.Emit(MessageType.Info, "S", "m 11");
        MessageEntry[] warningsOver = _WarningsNaming(hub, "messages.entries");
        bool firstGone = hub.Read().All(static entry => entry.Text != "m 1");
        for (int index = 12; index <= 16; index++)
        {
            hub.Emit(MessageType.Info, "S", Invariant($"m {index}"));
        }

        await Assert.That(keptAtLimit).IsEqualTo(10);
        await Assert.That(warningsAtLimit).IsEqualTo(0);
        await Assert.That(warningsOver.Length).IsEqualTo(1);
        await Assert.That(warningsOver[0].Text).Contains("10");
        await Assert.That(firstGone).IsTrue();
        await Assert.That(hub.Counts.Warnings).IsEqualTo(1);
        // m 1, then m 2 for the Warning itself, then one for each of the five more.
        await Assert.That(hub.Counts.Removed).IsEqualTo(7);

        MessageHub off = _Hub(new ManualTimeProvider(), entries: "off");
        for (int index = 0; index < 20_000; index++)
        {
            off.Emit(MessageType.Info, "S", Invariant($"n {index}"));
        }

        await Assert.That(off.Read().Count).IsEqualTo(20_000);
        await Assert.That(off.Counts.Removed).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-MSG-LIMIT-TEXT")]
    public async Task TextLimitAtOverEmojiAndOff()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), textSize: "256 B");
        string at = new('a', 256);
        string over = new('b', 257);
        string emoji = new string('c', 255) + "😀";

        hub.Emit(MessageType.Info, "S", at);
        hub.Emit(MessageType.Info, "S", over);
        hub.Emit(MessageType.Info, "S", emoji);

        IReadOnlyList<MessageEntry> entries = hub.Read();
        MessageEntry atEntry = entries.Single(static entry => entry.Text.StartsWith('a'));
        MessageEntry overEntry = entries.Single(static entry => entry.Text.StartsWith('b'));
        MessageEntry emojiEntry = entries.Single(static entry => entry.Text.StartsWith('c'));
        await Assert.That(atEntry.Text).IsEqualTo(at);
        await Assert.That(atEntry.Shortened).IsFalse();
        await Assert.That(overEntry.Text).IsEqualTo(new string('b', 256) + "… (shortened)");
        await Assert.That(emojiEntry.Text).IsEqualTo(new string('c', 255) + "… (shortened)");

        MessageHub off = _Hub(new ManualTimeProvider(), textSize: "off");
        string huge = new('d', 1024 * 1024);
        off.Emit(MessageType.Info, "S", huge);
        await Assert.That(off.Read().Single().Text).IsEqualTo(huge);
    }

    [Test]
    public async Task ShortenedTextsWithTheSamePrefixStayApartAndRepeatsCount()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), textSize: "256 B");
        string first = new string('p', 300) + "one";
        string second = new string('p', 300) + "two";

        hub.Emit(MessageType.Info, "S", first);
        hub.Emit(MessageType.Info, "S", second);
        hub.Emit(MessageType.Info, "S", first);

        IReadOnlyList<MessageEntry> entries = hub.Read();
        await Assert.That(entries.Count).IsEqualTo(2);
        await Assert.That(entries.Select(static entry => entry.Count).Order().ToArray()).IsEquivalentTo([1L, 2L],
            CollectionOrdering.Matching);
    }

    #endregion

    #region Stack trace

    [Test]
    public async Task AnInstanceAndAnExceptionTravelTogetherAndABadInstanceIsRefusedWithItsException()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), stackTraces: true);
        IOException thrown = _Thrown(new IOException("disk"));

        // Both on one message, five times: one entry with the instance, the exception, and the frames.
        for (int i = 0; i < 5; i++)
        {
            hub.Emit(MessageType.Error, "S", "x", "counter:1", thrown);
        }

        // No instance with an exception is the plain exception form: the same key, so it counts on its own entry.
        hub.Emit(MessageType.Error, "S", "x", (string?)null, thrown);
        hub.Emit(MessageType.Error, "S", "x", thrown);

        IReadOnlyList<MessageEntry> entries = hub.Read();
        MessageEntry withInstance = entries.Single(static entry => entry.Instance is not null);
        MessageEntry without = entries.Single(static entry => entry.Instance is null);
        ArgumentException? bad = null;
        try
        {
            hub.Emit(MessageType.Error, "S", "x", "no instance", thrown);
        }
        catch (ArgumentException exception)
        {
            bad = exception;
        }

        await Assert.That(entries.Count).IsEqualTo(2);
        await Assert.That(withInstance.Instance).IsEqualTo("counter:1");
        await Assert.That(withInstance.Count).IsEqualTo(5);
        await Assert.That(withInstance.ExceptionText).IsEqualTo("System.IO.IOException: disk");
        await Assert.That(withInstance.StackTrace).IsEqualTo(thrown.StackTrace!.TrimEnd());
        await Assert.That(without.Count).IsEqualTo(2);
        await Assert.That(without.StackTrace).IsEqualTo(thrown.StackTrace!.TrimEnd());
        await Assert.That(bad?.ParamName).IsEqualTo("instance");
        await Assert.That(hub.Read().Count).IsEqualTo(2).Because("a refused instance emits nothing");
    }

    [Test]
    public async Task StackTraceKeepsTheFramesOfAThrownExceptionWithoutRepeatingItsText()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), stackTraces: true);
        IOException thrown = _Thrown(new IOException("disk"));

        hub.Emit(MessageType.Error, "S", "x", thrown);

        MessageEntry entry = hub.Read().Single();
        await Assert.That(entry.ExceptionText).IsEqualTo("System.IO.IOException: disk");
        await Assert.That(entry.StackTrace).IsEqualTo(thrown.StackTrace!.TrimEnd());
        await Assert.That(entry.StackTrace).StartsWith("   at ");
        await Assert.That(entry.StackTrace).Contains(nameof(_Thrown));
    }

    [Test]
    public async Task StackTraceIsNullWithoutAnExceptionForOneNeverThrownAndForBlankFrames()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), stackTraces: true);

        hub.Emit(MessageType.Error, "S", "none");
        hub.Emit(MessageType.Error, "S", "never thrown", new IOException("x"));
        hub.Emit(MessageType.Error, "S", "blank", new FramesException("\r\n  \n  "));

        IReadOnlyList<MessageEntry> entries = hub.Read();
        await Assert.That(entries.Count).IsEqualTo(3);
        await Assert.That(entries.All(static entry => entry.StackTrace is null)).IsTrue();
    }

    [Test]
    public async Task StackTraceOfAChainKeepsTheInnerLevelTextBetweenTheFrames()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), stackTraces: true);
        IOException inner = _Thrown(new IOException("disk"));
        InvalidOperationException outer = _Thrown(new InvalidOperationException("op", inner));
        InvalidOperationException wrapper = new("wrap", inner);

        hub.Emit(MessageType.Error, "S", "thrown chain", outer);
        hub.Emit(MessageType.Error, "S", "wrapped", wrapper);

        IReadOnlyList<MessageEntry> entries = hub.Read();
        MessageEntry chain = entries.Single(static entry => entry.Text == "thrown chain");
        MessageEntry wrapped = entries.Single(static entry => entry.Text == "wrapped");

        // The outer frames, the inner level's text, the inner frames; the outer text is not repeated.
        await Assert.That(chain.StackTrace).IsEqualTo((outer.StackTrace + " ---> System.IO.IOException: disk\n" + inner.StackTrace).TrimEnd());

        // An outer level that was never thrown has no frames: its text and the inner text are the exception text
        // already.
        await Assert.That(wrapped.ExceptionText).IsEqualTo("System.InvalidOperationException: wrap ---> System.IO.IOException: disk");
        await Assert.That(wrapped.StackTrace).IsEqualTo(inner.StackTrace!.TrimEnd());
    }

    [Test]
    public async Task StackTraceIsShortenedAtTheTextSizeWithTheMarkAndKeptWholeWhenOff()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), textSize: "256 B", stackTraces: true);
        string at = new('a', 256);
        string over = new('b', 257);
        string emoji = new string('c', 255) + "😀";

        hub.Emit(MessageType.Error, "S", "at", new FramesException(at));
        hub.Emit(MessageType.Error, "S", "over", new FramesException(over));
        hub.Emit(MessageType.Error, "S", "emoji", new FramesException(emoji));

        IReadOnlyList<MessageEntry> entries = hub.Read();
        await Assert.That(entries.Single(static entry => entry.Text == "at").StackTrace).IsEqualTo(at);
        await Assert.That(entries.Single(static entry => entry.Text == "over").StackTrace).IsEqualTo(new string('b', 256)
            + "… (shortened)");
        await Assert.That(entries.Single(static entry => entry.Text == "emoji").StackTrace).IsEqualTo(new string('c', 255)
            + "… (shortened)");

        MessageHub off = _Hub(new ManualTimeProvider(), textSize: "off", stackTraces: true);
        string huge = new('d', 1024 * 1024);
        off.Emit(MessageType.Error, "S", "huge", new FramesException(huge));
        await Assert.That(off.Read().Single().StackTrace).IsEqualTo(huge);
    }

    [Test]
    public async Task StackTraceGetterThatThrowsIsShownAsUnavailable()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), stackTraces: true);

        hub.Emit(MessageType.Error, "S", "x", new HostileFramesException());

        await Assert.That(hub.Read().Single().StackTrace).IsEqualTo("(message unavailable)");
    }

    [Test]
    public async Task TheLogFileKeepsTheWholeStackTraceWhileTheEntryIsShortened()
    {
        using TempFolder folder = new();
        ManualTimeProvider time = new();
        LogFile log = _Log(folder, time);
        MessageHub hub = _Hub(time, textSize: "256 B", log: log, stackTraces: true);
        string frames = "   at " + new string('f', 300);

        hub.Emit(MessageType.Error, "S", "x", new FramesException(frames));
        await log.DisposeAsync();

        await Assert.That(hub.Read().Single().StackTrace).EndsWith("… (shortened)");
        string line = _LogLines(folder).Single(static line => line.Contains("Error S: x", StringComparison.Ordinal));
        await Assert.That(line).Contains(typeof(FramesException).FullName + ": frames");
        await Assert.That(line).EndsWith(frames);
    }

    [Test]
    public async Task WhileStackTracesAreOffTheEntryKeepsTypeAndMessageAndTheLogFileTheFrames()
    {
        using TempFolder folder = new();
        ManualTimeProvider time = new();
        LogFile log = _Log(folder, time);
        MessageHub hub = _Hub(time, log: log);
        IOException thrown = _Thrown(new IOException("disk"));

        hub.Emit(MessageType.Error, "S", "x", thrown);
        await log.DisposeAsync();

        MessageEntry entry = hub.Read().Single();
        await Assert.That(entry.ExceptionText).IsEqualTo("System.IO.IOException: disk");
        await Assert.That(entry.StackTrace).IsNull();
        string line = _LogLines(folder).Single(static line => line.Contains("Error S: x", StringComparison.Ordinal));
        await Assert.That(line).Contains("System.IO.IOException: disk");
        await Assert.That(line).Contains(nameof(_Thrown));
    }

    [Test]
    public async Task WithoutTheSwitchTheHubKeepsNoStackTrace()
    {
        MessageHub hub = new(new ManualTimeProvider(), TestLimits.Live(BaseAppLimits.MessagesEntries), TestLimits.Live(
            BaseAppLimits.MessagesTextSize), null);

        hub.Emit(MessageType.Error, "S", "x", _Thrown(new IOException("disk")));

        await Assert.That(hub.Read().Single().StackTrace).IsNull();
    }

    [Test]
    public async Task TheSwitchIsReadOncePerNewEntryWithAnExceptionAndAnEntryKeepsWhatItGotAtItsArrival()
    {
        int reads = 0;
        bool on = false;
        MessageHub hub = new(new ManualTimeProvider(), TestLimits.Live(BaseAppLimits.MessagesEntries), TestLimits.Live(
            BaseAppLimits.MessagesTextSize), null,
            () =>
            {
                reads++;
                return on;
            });
        IOException thrown = _Thrown(new IOException("disk"));

        hub.Emit(MessageType.Info, "S", "plain");
        int afterPlain = reads;
        hub.Emit(MessageType.Error, "S", "off", thrown);
        on = true;
        hub.Emit(MessageType.Error, "S", "off", thrown);
        int afterRepeat = reads;
        hub.Emit(MessageType.Error, "S", "on", thrown);

        IReadOnlyList<MessageEntry> entries = hub.Read();
        await Assert.That(afterPlain).IsEqualTo(0);
        await Assert.That(afterRepeat).IsEqualTo(1);
        await Assert.That(reads).IsEqualTo(2);
        await Assert.That(entries.Single(static entry => entry.Text == "off").Count).IsEqualTo(2);
        await Assert.That(entries.Single(static entry => entry.Text == "off").StackTrace).IsNull();
        await Assert.That(entries.Single(static entry => entry.Text == "on").StackTrace).IsEqualTo(thrown.StackTrace!
            .TrimEnd());
    }

    [Test]
    public async Task WithoutLogFileAndWithStackTracesOffTheFramesAreNeverRead()
    {
        MessageHub hub = _Hub(new ManualTimeProvider());
        CountingFramesException exception = new();

        hub.Emit(MessageType.Error, "S", "x", exception);

        await Assert.That(exception.Reads).IsEqualTo(0);
        await Assert.That(hub.Read().Single().ExceptionText).IsEqualTo(typeof(CountingFramesException).FullName + ": counted");
    }

    #endregion

    #region Deletion memory

    [Test]
    public async Task ADeletedMessageReturnsMarkedItsRepeatsStayOutOfTheLockAndANeverDeletedOneIsNotMarked()
    {
        MessageHub hub = _Hub(new ManualTimeProvider());
        hub.Emit(MessageType.Info, "S", "a");
        hub.Emit(MessageType.Info, "S", "b");
        _ = hub.TryDelete(hub.Read().Single(static entry => entry.Text == "a").Id);
        int rememberedAfterDelete = hub.DeletedRemembered;

        hub.Emit(MessageType.Info, "S", "a");
        int rememberedAfterReturn = hub.DeletedRemembered;
        long lockBefore = hub.LockEntries;
        for (int index = 0; index < 100; index++)
        {
            hub.Emit(MessageType.Info, "S", "a");
        }

        long lockAfter = hub.LockEntries;
        IReadOnlyList<MessageEntry> entries = hub.Read();
        MessageEntry a = entries.Single(static entry => entry.Text == "a");
        MessageEntry b = entries.Single(static entry => entry.Text == "b");
        await Assert.That(rememberedAfterDelete).IsEqualTo(1);
        await Assert.That(rememberedAfterReturn).IsEqualTo(0);
        await Assert.That(a.Returned).IsTrue();
        await Assert.That(a.Count).IsEqualTo(101);
        await Assert.That(lockAfter).IsEqualTo(lockBefore);
        await Assert.That(b.Returned).IsFalse();
    }

    [Test]
    public async Task TheMemoryHoldsTheNewestDeletionsUpToTheEntriesLimitAndAllWhenOff()
    {
        // At the limit: ten deletions, all remembered. One above: the oldest of eleven is forgotten.
        (bool[] atLimit, int maxAtLimit) = _DeleteAndReturn("10", 10);
        (bool[] overLimit, int maxOverLimit) = _DeleteAndReturn("10", 11);
        (bool[] off, int maxOff) = _DeleteAndReturn("off", 1_000);

        await Assert.That(atLimit.All(static returned => returned)).IsTrue();
        await Assert.That(maxAtLimit).IsEqualTo(10);
        await Assert.That(overLimit[0]).IsFalse();
        await Assert.That(overLimit.Skip(1).All(static returned => returned)).IsTrue();
        await Assert.That(maxOverLimit).IsEqualTo(10);
        await Assert.That(off.All(static returned => returned)).IsTrue();
        await Assert.That(maxOff).IsEqualTo(1_000);
    }

    [Test]
    public async Task ALoweredEntriesLimitShrinksTheMemoryAtTheNextDelete()
    {
        LimitWriter entries = TestLimits.Writer(BaseAppLimits.MessagesEntries, "20");
        MessageHub hub = new(new ManualTimeProvider(), entries.Limit, TestLimits.Live(BaseAppLimits.MessagesTextSize),
            null);
        for (int index = 0; index < 15; index++)
        {
            hub.Emit(MessageType.Info, "S", Invariant($"m {index}"));
            _ = hub.TryDelete(hub.View().Newest);
        }

        TestLimits.Set(entries, "10");
        int beforeNextDelete = hub.DeletedRemembered;
        hub.Emit(MessageType.Info, "S", "m 15");
        _ = hub.TryDelete(hub.View().Newest);
        int afterNextDelete = hub.DeletedRemembered;
        hub.Emit(MessageType.Info, "S", "m 5");
        hub.Emit(MessageType.Info, "S", "m 6");
        IReadOnlyList<MessageEntry> back = hub.Read();

        // Sixteen deletions, ten remembered: m 6 to m 15; m 0 to m 5 were forgotten oldest first.
        await Assert.That(beforeNextDelete).IsEqualTo(15);
        await Assert.That(afterNextDelete).IsEqualTo(10);
        await Assert.That(back.Single(static entry => entry.Text == "m 5").Returned).IsFalse();
        await Assert.That(back.Single(static entry => entry.Text == "m 6").Returned).IsTrue();
    }

    [Test]
    public async Task ClearKeepsTheMemoryAndAddsNothing()
    {
        MessageHub hub = _Hub(new ManualTimeProvider());
        hub.Emit(MessageType.Info, "S", "a");
        hub.Emit(MessageType.Info, "S", "b");
        _ = hub.TryDelete(hub.Read().Single(static entry => entry.Text == "a").Id);

        _ = hub.Clear();
        int rememberedAfterClear = hub.DeletedRemembered;
        hub.Emit(MessageType.Info, "S", "a");
        hub.Emit(MessageType.Info, "S", "b");

        IReadOnlyList<MessageEntry> entries = hub.Read();
        await Assert.That(rememberedAfterClear).IsEqualTo(1);
        await Assert.That(entries.Single(static entry => entry.Text == "a").Returned).IsTrue();
        await Assert.That(entries.Single(static entry => entry.Text == "b").Returned).IsFalse();
    }

    [Test]
    public async Task ASecondDeleteAfterAReturnIsRememberedOnceAndAsTheNewest()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), entries: "10");
        hub.Emit(MessageType.Info, "S", "a");
        _ = hub.TryDelete(hub.View().Newest);
        hub.Emit(MessageType.Info, "S", "a");
        _ = hub.TryDelete(hub.View().Newest);
        int rememberedAfterSecondDelete = hub.DeletedRemembered;

        // Nine more deletions fill the memory of ten; the second deletion of a is newer than all but these nine.
        for (int index = 1; index <= 9; index++)
        {
            hub.Emit(MessageType.Info, "S", Invariant($"m {index}"));
            _ = hub.TryDelete(hub.View().Newest);
        }

        int rememberedFull = hub.DeletedRemembered;
        hub.Emit(MessageType.Info, "S", "a");

        await Assert.That(rememberedAfterSecondDelete).IsEqualTo(1);
        await Assert.That(rememberedFull).IsEqualTo(10);
        await Assert.That(hub.Read().Single(static entry => entry.Text == "a").Returned).IsTrue();
    }

    [Test]
    public async Task OnlyADeleteIsRemembered()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), entries: "10");
        for (int index = 1; index <= 12; index++)
        {
            hub.Emit(MessageType.Info, "S", Invariant($"m {index}"));
        }

        bool unknownDeleted = hub.TryDelete(new MessageId(999));
        int remembered = hub.DeletedRemembered;
        hub.Emit(MessageType.Info, "S", "m 1");

        // The ring removed m 1 for m 11, m 2 for its trim Warning, and m 3 for m 12: a removal is no delete by a
        // person.
        await Assert.That(unknownDeleted).IsFalse();
        await Assert.That(remembered).IsEqualTo(0);
        await Assert.That(hub.Read().Single(static entry => entry.Text == "m 1").Returned).IsFalse();
    }

    [Test]
    public async Task TheRememberedIdentityTellsInstancesAndShortenedTextsApart()
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), textSize: "256 B");
        string first = new string('p', 300) + "one";
        string second = new string('p', 300) + "two";
        hub.Emit(MessageType.Info, "S", first);
        hub.Emit(MessageType.Info, "S", "a", "counter:1");
        foreach (MessageEntry entry in hub.Read())
        {
            _ = hub.TryDelete(entry.Id);
        }

        hub.Emit(MessageType.Info, "S", second);
        hub.Emit(MessageType.Info, "S", "a", "counter:2");
        hub.Emit(MessageType.Info, "S", first);
        hub.Emit(MessageType.Info, "S", "a", "counter:1");

        IReadOnlyList<MessageEntry> entries = hub.Read();
        bool[] returned = [.. entries.Select(static entry => entry.Returned)];

        // Newest first: counter:1 a, first, counter:2 a, second.
        await Assert.That(returned).IsEquivalentTo([true, true, false, false], CollectionOrdering.Matching);
        await Assert.That(entries[2].Instance).IsEqualTo("counter:2");
    }

    /// <summary>Emits <paramref name="count"/> distinct messages, deleting each at once, then emits them again in the
    /// same
    /// order and reads each mark right after its arrival.</summary>
    /// <param name="entries">The value of messages.entries.</param>
    /// <param name="count">How many messages are deleted.</param>
    /// <returns>The mark of each message in deletion order, and the most deletions the hub remembered at
    /// once.</returns>
    private static (bool[] Returned, int MaxRemembered) _DeleteAndReturn(string entries, int count)
    {
        MessageHub hub = _Hub(new ManualTimeProvider(), entries: entries);
        int maxRemembered = 0;
        for (int index = 0; index < count; index++)
        {
            hub.Emit(MessageType.Info, "S", Invariant($"m {index}"));
            _ = hub.TryDelete(hub.View().Newest);
            maxRemembered = Math.Max(maxRemembered, hub.DeletedRemembered);
        }

        // The entry is among the two newest: a full ring may add its trim Warning after it.
        bool[] returned = new bool[count];
        MessageEntry[] newest = new MessageEntry[2];
        for (int index = 0; index < count; index++)
        {
            string text = Invariant($"m {index}");
            hub.Emit(MessageType.Info, "S", text);
            int read = hub.View().Read(0, newest);
            returned[index] = newest.AsSpan(0, read).ToArray().Single(entry => entry.Text == text).Returned;
        }

        return (returned, maxRemembered);
    }

    /// <summary>Throws <paramref name="exception"/> and returns it caught, so it carries the frames of this
    /// method.</summary>
    /// <typeparam name="T">The exception type.</typeparam>
    /// <param name="exception">A new exception.</param>
    /// <returns>The same exception with a stack trace.</returns>
    private static T _Thrown<T>(T exception)
        where T : Exception
    {
        try
        {
            throw exception;
        }
        catch (T caught)
        {
            return caught;
        }
    }

    #endregion

    #region Test doubles

    /// <summary>An exception with the message <c>frames</c> whose stack trace is a given text, as a plugin's exception
    /// type may
    /// override it.</summary>
    /// <param name="frames">The stack trace text.</param>
    private sealed class FramesException(string frames) : Exception("frames")
    {
        /// <inheritdoc/>
        public override string StackTrace => frames;
    }

    /// <summary>An exception with the message <c>counted</c> that counts the reads of its stack trace.</summary>
    private sealed class CountingFramesException() : Exception("counted")
    {
        /// <summary>How often <see cref="StackTrace"/> was read.</summary>
        internal int Reads { get; private set; }

        /// <inheritdoc/>
        public override string StackTrace
        {
            get
            {
                Reads++;
                return "   at Frame()";
            }
        }
    }

    /// <summary>An exception whose stack trace getter throws.</summary>
    private sealed class HostileFramesException : Exception
    {
        /// <inheritdoc/>
        public override string StackTrace => throw new InvalidOperationException("no frames");
    }

    /// <summary>An exception whose message getter throws.</summary>
    private sealed class HostileException : Exception
    {
        /// <inheritdoc/>
        public override string Message => throw new InvalidOperationException("no message");
    }

    /// <summary>A clock whose every read returns a new, larger time, recording the reads per thread in call
    /// order.</summary>
    private sealed class RecordingClock : TimeProvider
    {
        /// <summary>The reads of each thread by managed thread id; each list is written by its own thread
        /// only.</summary>
        private readonly System.Collections.Concurrent.ConcurrentDictionary<int, List<long>> _ByThread = new();

        /// <summary>The last time handed out, in ticks above the base.</summary>
        private long _Next;

        /// <inheritdoc/>
        public override DateTimeOffset GetUtcNow()
        {
            long ticks = 638_000_000_000_000_000 + Interlocked.Increment(ref _Next);
            _ByThread.GetOrAdd(Environment.CurrentManagedThreadId, static _ => []).Add(ticks);
            return new DateTimeOffset(ticks, TimeSpan.Zero);
        }

        /// <summary>The earliest and latest read at even (or odd) positions of every thread.</summary>
        /// <param name="even">Whether the even positions are wanted.</param>
        /// <returns>The range.</returns>
        internal (long First, long Last) Range(bool even)
        {
            int remainder = even
                ? 0
                : 1;
            long[] reads = [.. _ByThread.Values.SelectMany(list => list.Where((_, index) => index % 2 == remainder))];
            return (reads.Min(), reads.Max());
        }
    }

    #endregion
}
