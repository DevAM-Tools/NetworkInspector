// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using TestLimits = NetworkInspector.BaseApp.Tests.Agents.TestLimits;

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The entry logic of the Messages page: tone by type, the arrival fact, the instance of the badge, the
/// entry's parts and
/// guards, the copy line, and the text of Copy all over a hub's view (empty, one, two, more than one read step, a view
/// the ring
/// overwrote since).</summary>
/// <remarks>Host effect: Contained (in-process hub, no browser).</remarks>
public sealed class MessagesPageTests
{
    #region Helpers

    /// <summary>A fixed first arrival.</summary>
    private static readonly DateTimeOffset _First = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

    /// <summary>A run that does nothing.</summary>
    private static readonly Func<Task> _Nothing = static () => Task.CompletedTask;

    /// <summary>An entry with the given parts and the rest fixed.</summary>
    /// <param name="type">The type.</param>
    /// <param name="text">The text.</param>
    /// <param name="source">The source.</param>
    /// <param name="last">The latest arrival; the first is <see cref="_First"/>.</param>
    /// <param name="instance">The instance text, or null.</param>
    /// <param name="returned">Whether it returned after a delete.</param>
    /// <returns>The entry.</returns>
    private static MessageEntry _Entry(MessageType type = MessageType.Error, string text = "Sample failed", string source = "plugin Sample: disk",
        DateTimeOffset? last = null, string? instance = null, bool returned = false) =>
        new(new MessageId(7), type, source, text, false, null, 5, _First, last ?? _First.AddSeconds(3), instance,
            returned);

    /// <summary>A hub with the given <c>messages.entries</c> text and the default text size.</summary>
    /// <param name="entries">The value of messages.entries.</param>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub(string entries = "10000") =>
        new(TimeProvider.System, TestLimits.Set(BaseAppLimits.MessagesEntries, entries).Limit, new LimitWriter(
            BaseAppLimits.MessagesTextSize).Limit,
            null);

    /// <summary>Emits the distinct Infos <c>m0</c> to <c>m{count - 1}</c> in that order.</summary>
    /// <param name="hub">The hub.</param>
    /// <param name="count">How many.</param>
    /// <param name="start">The number of the first.</param>
    private static void _Emit(MessageHub hub, int count, int start = 0)
    {
        for (int index = start; index < start + count; index++)
        {
            hub.Emit(MessageType.Info, "src", Invariant($"m{index}"));
        }
    }

    #endregion

    #region Tone, arrival, instance

    [Test]
    [Arguments(MessageType.Error, EntryTone.Failed)]
    [Arguments(MessageType.Warning, EntryTone.Warning)]
    [Arguments(MessageType.Info, EntryTone.Info)]
    [Arguments((MessageType)99, EntryTone.Info)]
    public async Task ToneFollowsTheType(MessageType type, EntryTone expected) =>
        await Assert.That(MessagesPage.ToneOf(type)).IsEqualTo(expected);

    [Test]
    public async Task ArrivalShowsOneTimeWhenFirstIsLatest()
    {
        MessageEntry entry = _Entry(last: _First);

        string arrival = MessagesPage.ArrivalOf(entry, TimeZoneInfo.Utc);

        await Assert.That(arrival).IsEqualTo("2026-11-20 08:00:00");
    }

    [Test]
    public async Task ArrivalShowsBothTimesWithinTheSameSecond()
    {
        MessageEntry entry = _Entry(last: _First.AddMilliseconds(1));

        string arrival = MessagesPage.ArrivalOf(entry, TimeZoneInfo.Utc);

        await Assert.That(arrival).IsEqualTo("2026-11-20 08:00:00 · 2026-11-20 08:00:00");
    }

    [Test]
    public async Task ArrivalShowsFirstThenLatestInTheDisplayZone()
    {
        TimeZoneInfo berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

        string arrival = MessagesPage.ArrivalOf(_Entry(), berlin);

        await Assert.That(arrival).IsEqualTo("2026-11-20 09:00:00 · 2026-11-20 09:00:03");
    }

    [Test]
    public async Task ArrivalOfTheCurrentDayShowsTimesOfDayAndAnOlderOneItsDate()
    {
        MessageEntry entry = _Entry();

        string today = MessagesPage.ArrivalOf(entry, TimeZoneInfo.Utc, _First.AddHours(2));
        string later = MessagesPage.ArrivalOf(entry, TimeZoneInfo.Utc, _First.AddDays(1));
        EntryView view = MessagesPage.EntryOf(entry, new(), TimeZoneInfo.Utc, [], _First.AddHours(2));

        await Assert.That(today).IsEqualTo("08:00:00 · 08:00:03");
        await Assert.That(later).IsEqualTo("2026-11-20 08:00:00 · 2026-11-20 08:00:03");
        await Assert.That(view.Facts[1]).IsEqualTo("08:00:00 · 08:00:03");
    }

    [Test]
    public async Task ArrivalRefusesMissingArguments()
    {
        await Assert.That(() => MessagesPage.ArrivalOf(null!, TimeZoneInfo.Utc)).Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.ArrivalOf(_Entry(), null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task InstanceOfReadsKindAndInstance()
    {
        TargetInstanceId? none = MessagesPage.InstanceOf(null);
        TargetInstanceId? counter = MessagesPage.InstanceOf("counter:1");
        TargetInstanceId? malformed = MessagesPage.InstanceOf("not an instance");

        await Assert.That(none).IsNull();
        await Assert.That(counter).IsEqualTo(new TargetInstanceId("counter", "1"));
        await Assert.That(malformed).IsNull();
    }

    #endregion

    #region Entry

    [Test]
    public async Task EntryShowsTypeTextSourceFactsToolsBadgeAndMark()
    {
        BaseTexts t = new();
        Tool[] tools = [new("message-copy", "Copy", Icons.Copy, "Copy it", _Nothing)];

        EntryView view = MessagesPage.EntryOf(_Entry(instance: "counter:1", returned: true), t, TimeZoneInfo.Utc, tools);

        await Assert.That(view.Tone).IsEqualTo(EntryTone.Failed);
        await Assert.That(view.StateWord).IsEqualTo("Error");
        await Assert.That(view.Title).IsEqualTo("Sample failed");
        await Assert.That(view.Detail).IsEqualTo("plugin Sample: disk");
        await Assert.That(view.Facts).IsEquivalentTo(["5", "2026-11-20 08:00:00 · 2026-11-20 08:00:03"], CollectionOrdering.Matching);
        await Assert.That(view.Tools).IsEquivalentTo(tools, CollectionOrdering.Matching);
        await Assert.That(view.Instance).IsEqualTo(new TargetInstanceId("counter", "1"));
        await Assert.That(view.Mark).IsEqualTo("new");
        await Assert.That(view.MarkTip).IsEqualTo("Arrived again after it was deleted");
    }

    [Test]
    public async Task EntryNeverDeletedHasNoMarkAndWithoutInstanceNoBadge()
    {
        EntryView view = MessagesPage.EntryOf(_Entry(MessageType.Info), new(), TimeZoneInfo.Utc, []);

        await Assert.That(view.Tone).IsEqualTo(EntryTone.Info);
        await Assert.That(view.StateWord).IsEqualTo("Info");
        await Assert.That(view.Mark).IsNull();
        await Assert.That(view.MarkTip).IsNull();
        await Assert.That(view.Instance).IsNull();
        await Assert.That(view.Tools).IsEmpty();
    }

    [Test]
    public async Task EntryOfABlankTextShowsADashAndAnEmptySourceNoSecondLine()
    {
        EntryView view = MessagesPage.EntryOf(_Entry(text: "  \n", source: ""), new(), TimeZoneInfo.Utc, []);

        await Assert.That(view.Title).IsEqualTo("—");
        await Assert.That(view.Detail).IsNull();
    }

    [Test]
    public async Task EntryWordsFollowTheLanguage()
    {
        EntryView view = MessagesPage.EntryOf(_Entry(MessageType.Warning, returned: true), new BaseTextsGerman(),
            TimeZoneInfo.Utc, []);

        await Assert.That(view.StateWord).IsEqualTo(new BaseTextsGerman().Word("warning"));
        await Assert.That(view.Mark).IsEqualTo("neu");
    }

    [Test]
    public async Task EntryRefusesMissingArguments()
    {
        await Assert.That(() => MessagesPage.EntryOf(null!, new(), TimeZoneInfo.Utc, []))
            .Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.EntryOf(_Entry(), null!, TimeZoneInfo.Utc, []))
            .Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.EntryOf(_Entry(), new(), null!, [])).Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.EntryOf(_Entry(), new(), TimeZoneInfo.Utc, null!))
            .Throws<ArgumentNullException>();
    }

    #endregion

    #region Copy line and Copy all

    [Test]
    public async Task CopyLineHoldsTypeCountFirstLastSourceTextTabSeparated()
    {
        string line = MessagesPage.CopyLineOf(_Entry(), new(), TimeZoneInfo.Utc);

        await Assert.That(line).IsEqualTo("Error\t5\t2026-11-20 08:00:00\t2026-11-20 08:00:03\tplugin Sample: disk\tSample failed");
    }

    [Test]
    public async Task CopyLineRefusesMissingArguments()
    {
        await Assert.That(() => MessagesPage.CopyLineOf(null!, new(), TimeZoneInfo.Utc))
            .Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.CopyLineOf(_Entry(), null!, TimeZoneInfo.Utc))
            .Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.CopyLineOf(_Entry(), new(), null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task CopyAllOfAnEmptyViewIsEmpty()
    {
        string text = MessagesPage.CopyAllOf(_Hub().View(), new(), TimeZoneInfo.Utc, out long lines);

        await Assert.That(text).IsEmpty();
        await Assert.That(lines).IsEqualTo(0);
    }

    [Test]
    public async Task CopyAllOfOneMessageIsItsLineWithoutLineEnd()
    {
        MessageHub hub = _Hub();
        _Emit(hub, 1);
        MessageEntry only = hub.Read()[0];

        string text = MessagesPage.CopyAllOf(hub.View(), new(), TimeZoneInfo.Utc, out long lines);

        await Assert.That(text).IsEqualTo(MessagesPage.CopyLineOf(only, new(), TimeZoneInfo.Utc));
        await Assert.That(lines).IsEqualTo(1);
    }

    [Test]
    public async Task CopyAllWritesOneLinePerMessageNewestFirst()
    {
        MessageHub hub = _Hub();
        _Emit(hub, 2);

        string[] split = MessagesPage.CopyAllOf(hub.View(), new(), TimeZoneInfo.Utc, out long lines).Split('\n');

        await Assert.That(lines).IsEqualTo(2);
        await Assert.That(split.Select(static line => line.Split('\t')[^1])).IsEquivalentTo(["m1", "m0"], CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task CopyAllReadsPastOneReadStep()
    {
        MessageHub hub = _Hub();
        _Emit(hub, 300);

        string[] split = MessagesPage.CopyAllOf(hub.View(), new(), TimeZoneInfo.Utc, out long lines).Split('\n');

        await Assert.That(lines).IsEqualTo(300);
        await Assert.That(split.Length).IsEqualTo(300);
        await Assert.That(split[0]).EndsWith("\tm299");
        await Assert.That(split[255]).EndsWith("\tm44");
        await Assert.That(split[256]).EndsWith("\tm43");
        await Assert.That(split[^1]).EndsWith("\tm0");
    }

    [Test]
    public async Task CopyAllStopsAtTheRowsTheRingReplacedSinceTheView()
    {
        // A full ring of 64 (the hub's first array length) overwrites its oldest positions in place: the view taken
        // before the
        // five new messages loses its oldest rows (how many the trim takes is the hub's rule), and the copy ends at the
        // oldest row
        // still there.
        MessageHub hub = _Hub("64");
        _Emit(hub, 64);
        MessageView view = hub.View();
        _Emit(hub, 5, start: 64);

        string[] split = MessagesPage.CopyAllOf(view, new(), TimeZoneInfo.Utc, out long lines).Split('\n');

        await Assert.That(lines).IsGreaterThanOrEqualTo(1).And.IsLessThanOrEqualTo(59);
        await Assert.That(split.Length).IsEqualTo((int)lines);
        await Assert.That(split[0]).EndsWith("\tm63");
        await Assert.That(split[^1]).EndsWith(Invariant($"\tm{64 - lines}"));
    }

    [Test]
    public async Task CopyAllRefusesMissingArguments()
    {
        MessageView view = _Hub().View();

        await Assert.That(() => MessagesPage.CopyAllOf(view, null!, TimeZoneInfo.Utc, out _))
            .Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.CopyAllOf(view, new(), null!, out _)).Throws<ArgumentNullException>();
    }

    #endregion
}
