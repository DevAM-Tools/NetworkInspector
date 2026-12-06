// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The shared UI state: changes only in handlers, coalescing watches, the JSON read.</summary>
public sealed class UiStateStoreTests
{
    #region Helpers

    /// <summary>Runs an action as if inside a changing command handler (the async-local scope of the
    /// pipeline).</summary>
    /// <param name="action">The action.</param>
    private static void _InHandler(Action action)
    {
        CommandScope? before = CommandScope.Current.Value;
        CommandScope.Current.Value = new CommandScope("app", "test.change", CommandKind.Change, null, CommandOrigin.Ui);
        try
        {
            action();
        }
        finally
        {
            CommandScope.Current.Value = before;
        }
    }

    /// <summary>A store with one part.</summary>
    /// <param name="time">The clock.</param>
    /// <param name="part">The part.</param>
    /// <returns>The store.</returns>
    private static UiStateStore _Store(TimeProvider time, out UiStatePart<SampleFilterPart> part)
    {
        UiStateStore store = new(time);
        part = store.AddPart<SampleFilterPart>("sample.filter", new SampleFilterPart(string.Empty), "Test");
        return store;
    }

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-STATE-COMMANDS-ONLY")]
    [Category("Slow")] // Slow by design: composes the whole core once.
    public async Task SetOnlyInsideAHandler()
    {
        using TempFolder folder = new();
        SampleUi sample = new();
        await using CoreComposition core = await sample.OpenAsync(folder.Path);
        UiStatePart<SampleFilterPart> filter = Expect.NotNull(sample.Filter);

        // Outside a handler: refused, nothing changes.
        InvalidOperationException? refused = Assert.Throws<InvalidOperationException>(() => core.UiState.Set(filter,
            new SampleFilterPart("x")));
        await Assert.That(refused?.Message).IsEqualTo("UI state changes only inside a command handler; submit a command instead.");
        await Assert.That(filter.Value.Filter).IsEqualTo(string.Empty);
        await Assert.That(filter.Version).IsEqualTo(0);

        // ui.navigate changes the open page and raises its version by one.
        long version = core.Pages.OpenPage.Version;
        await Assert.That((await core.Commands.Run("ui.navigate", "{\"page\":\"jobs\"}")).Ok).IsTrue();
        await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo("jobs");
        await Assert.That(core.Pages.OpenPage.Version).IsEqualTo(version + 1);
        await Assert.That(core.UiState.ReadJson()).Contains("\"sample.filter\"");
    }

    [Test, Property("Card", "TEST-STATE-REFRESH-COALESCE")]
    public async Task WatchCoalescesToTenPerSecond()
    {
        ManualTimeProvider time = new();
        UiStateStore store = _Store(time, out UiStatePart<SampleFilterPart> part);
        UiStatePart<SampleFilterPart> other = store.AddPart<SampleFilterPart>("sample.other", new SampleFilterPart(string.Empty),
            "Test");
        List<string> delivered = [];
        IDisposable watch = store.Watch(part, value => delivered.Add(value.Filter));
        await Assert.That(time.ArmedTimers).IsEqualTo(0);

        // 10,000 sets in one simulated second: at most ten deliveries, the last with the final value.
        for (int i = 1; i <= 10_000; i++)
        {
            string text = i.ToString(CultureInfo.InvariantCulture);
            _InHandler(() => store.Set(part, new SampleFilterPart(text)));
            time.Advance(TimeSpan.FromTicks(TimeSpan.TicksPerMillisecond / 10));
        }

        time.Advance(TimeSpan.FromSeconds(1));
        await Assert.That(delivered.Count).IsLessThanOrEqualTo(10);
        await Assert.That(delivered[^1]).IsEqualTo("10000");
        await Assert.That(time.ArmedTimers).IsEqualTo(0);

        // Another part and a disposed watch deliver nothing.
        int before = delivered.Count;
        _InHandler(() => store.Set(other, new SampleFilterPart("o")));
        time.Advance(TimeSpan.FromSeconds(1));
        watch.Dispose();
        _InHandler(() => store.Set(part, new SampleFilterPart("after")));
        time.Advance(TimeSpan.FromSeconds(1));
        await Assert.That(delivered.Count).IsEqualTo(before);
        await Assert.That(time.ArmedTimers).IsEqualTo(0);
    }

    #endregion

    #region Code tests

    [Test]
    public async Task ForeignPartThrows()
    {
        UiStateStore first = _Store(TimeProvider.System, out _);
        _ = _Store(TimeProvider.System, out UiStatePart<SampleFilterPart> foreign);
        ArgumentException? refused = null;
        _InHandler(() => refused = Assert.Throws<ArgumentException>(() => first.Set(foreign, new SampleFilterPart(
            "x"))));
        await Assert.That(refused).IsNotNull();
    }

    [Test]
    public async Task EqualValueKeepsVersion()
    {
        UiStateStore store = _Store(TimeProvider.System, out UiStatePart<SampleFilterPart> part);
        _InHandler(() => store.Set(part, new SampleFilterPart("a")));
        _InHandler(() => store.Set(part, new SampleFilterPart("a")));
        await Assert.That(part.Version).IsEqualTo(1);
    }

    [Test]
    public async Task ReservedPrefixRefused()
    {
        UiStateStore store = new(TimeProvider.System);
        ArgumentException? reserved = Assert.Throws<ArgumentException>(() => store.AddPart<SampleFilterPart>("ui.mine",
            new SampleFilterPart(string.Empty), "Test"));
        await Assert.That(reserved?.Message).Contains("reserved");
        _ = Assert.Throws<ArgumentException>(() => store.AddPart<SampleFilterPart>("Bad Name", new SampleFilterPart(string
            .Empty), "Test"));
        _ = store.AddPart<SampleFilterPart>("sample.a", new SampleFilterPart(string.Empty), "Test");
        _ = Assert.Throws<ArgumentException>(() => store.AddPart<SampleFilterPart>("sample.a", new SampleFilterPart(string
            .Empty), "Test"));
    }

    [Test]
    public async Task ThrowingWatcherGivesOneErrorAndContinues()
    {
        ManualTimeProvider time = new();
        UiStateStore store = _Store(time, out UiStatePart<SampleFilterPart> part);
        MessageHub hub = new(time, TestLimits.Live(BaseAppLimits.MessagesEntries), TestLimits.Live(BaseAppLimits
            .MessagesTextSize), null);
        store.AttachMessages(hub);
        int calls = 0;
        using IDisposable watch = store.Watch(part, _ =>
        {
            calls++;
            throw new InvalidOperationException("watch boom");
        });
        for (int i = 0; i < 3; i++)
        {
            string text = i.ToString(CultureInfo.InvariantCulture);
            _InHandler(() => store.Set(part, new SampleFilterPart(text)));
            time.Advance(TimeSpan.FromSeconds(1));
        }

        await Assert.That(calls).IsEqualTo(3);
        await Assert.That(hub.Read().Count(static entry => entry.Type == MessageType.Error && entry.Source == "ui"))
            .IsEqualTo(1);
    }

    [Test]
    public async Task ChangeDuringDeliveryDeliversOnceMore()
    {
        ManualTimeProvider time = new();
        UiStateStore store = _Store(time, out UiStatePart<SampleFilterPart> part);
        List<string> delivered = [];
        using IDisposable watch = store.Watch(part, value =>
        {
            delivered.Add(value.Filter);
            if (value.Filter == "first")
            {
                _InHandler(() => store.Set(part, new SampleFilterPart("second")));
            }
        });
        _InHandler(() => store.Set(part, new SampleFilterPart("first")));
        time.Advance(TimeSpan.FromSeconds(1));
        time.Advance(TimeSpan.FromSeconds(1));
        await Assert.That(delivered).IsEquivalentTo(["first", "second"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ReadJsonHoldsAllParts()
    {
        UiStateStore store = _Store(TimeProvider.System, out UiStatePart<SampleFilterPart> part);
        _InHandler(() => store.Set(part, new SampleFilterPart("abc")));
        using JsonDocument document = JsonDocument.Parse(store.ReadJson());
        JsonElement filter = document.RootElement.GetProperty("parts").GetProperty("sample.filter");
        await Assert.That(filter.GetProperty("version").GetInt64()).IsEqualTo(1);
        await Assert.That(filter.GetProperty("value").GetProperty("filter").GetString()).IsEqualTo("abc");
    }

    #endregion
}
