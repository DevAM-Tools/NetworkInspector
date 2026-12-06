// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>A selection of several rows survives the refreshes of the live pages Messages and Jobs, the count under a
/// list shows only
/// from two selected rows, and selected rows that left the list are named in a note.</summary>
/// <remarks>Host effect: Contained (an in-process sample, headless Edge). The clipboard is the in-page stand-in
/// (<see cref="PageClipboard"/>), so the person's clipboard stays untouched.
/// Sync: the hooks <c>data-test=list-selected</c>,
/// <c>data-test=list-selection-left</c>, and <c>data-selected-count</c> of Lists/VirtualList.razor, the hooks of
/// Components/Pages/MessagesPage.razor (messages-clear) and of Lists/EntryList.razor (ni-entry-title), and the texts
/// <c>BaseTexts.ListSelected</c> and <c>BaseTexts.ListSelectionLeft</c>.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and live refreshes.
public sealed class ListSelectionKeptTests : JourneyTest
{
    /// <summary>The script that waits until the list's generation reached a value: the list was replaced that often
    /// since the value
    /// was read, a condition in the page instead of a sleep.</summary>
    private const string _GenerationScript = """
        (wanted) => Number(document.querySelector('.ni-list').dataset.generation) >= wanted
        """;

    /// <summary>The clipboard stand-in for every page of the test's context, before the first navigation.</summary>
    /// <returns>A task.</returns>
    [Before(Test)]
    public Task UseThePageClipboardAsync() => PageClipboard.InstallAsync(Context);

    [Test, Property("Card", "TEST-LIST-SELECT-KEPT-PAGE")]
    public async Task TwoCtrlSelectedMessagesStaySelectedWhileMessagesArriveAndCopyAsTwoLines()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"Kept\",\"count\":3,\"distinct\":true}");
        await Page.SetViewportSizeAsync(1280, 900);
        await Pages.ListPageJourneys.OpenAsync(Page, sample, "messages");
        await Assertions.Expect(_Entry(Page, "Kept 3")).ToHaveCountAsync(1);

        // Kept 1 and Kept 3 by click and Ctrl-click: two entries with one between them.
        await _Entry(Page, "Kept 1").ClickAsync();
        await _Entry(Page, "Kept 3").ClickAsync(new() { Modifiers = [_Toggle] });
        await Assertions.Expect(ListJourneys.List(Page)).ToHaveAttributeAsync("data-selected-count", "2");

        // Ten messages, each after the list shows the previous one: every one arrives on top in a new generation and
        // moves the
        // selected entries down.
        for (int tick = 1; tick <= 10; tick++)
        {
            long generation = await _GenerationAsync(Page);
            _ = await Shells.RunAsync(sample, "sample.messages.emit", Invariant($"{{\"text\":\"Tick {tick}\",\"count\":1}}"));
            _ = await Page.WaitForFunctionAsync(_GenerationScript, generation + 1, new() { Timeout = 15_000 });
            await Assertions.Expect(_Entry(Page, Invariant($"Tick {tick}"))).ToHaveCountAsync(1);
        }

        string? selectedCount = await ListJourneys.List(Page).GetAttributeAsync("data-selected-count");
        string[] selected = await _SelectedTitlesAsync(Page);

        // Copy of the selection: the copy line of each selected entry, newest first.
        await ListJourneys.FocusAsync(Page);
        await Page.Keyboard.PressAsync("Control+C");
        string[] lines = (await PageClipboard.WaitForTextAsync(Page)).ReplaceLineEndings("\n").Split('\n');

        await Assert.That(selectedCount).IsEqualTo("2").Because(await ListJourneys.StateAsync(Page));
        await Assert.That(selected).IsEquivalentTo(["Kept 3", "Kept 1"], CollectionOrdering.Matching);
        await Assert.That(lines.Length).IsEqualTo(2).Because(string.Join(" NL ", lines));
        await Assert.That(lines[0]).EndsWith("\tKept 3");
        await Assert.That(lines[1]).EndsWith("\tKept 1");
    }

    [Test, Property("Card", "TEST-LIST-SELECT-KEPT-PAGE")]
    public async Task TwoCtrlSelectedJobsStaySelectedWhileAJobRunsAndCopyAsTwoLines()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "test.job.make", JsonSerializer.Serialize(new { name = "Kept A", state = "percent:20" }));
        _ = await Shells.RunAsync(sample, "test.job.make", JsonSerializer.Serialize(new { name = "Kept B", state = "percent:60" }));
        await Page.SetViewportSizeAsync(1280, 900);
        await Pages.ListPageJourneys.OpenAsync(Page, sample, "jobs");
        await Assertions.Expect(_Entry(Page, "test.job · Kept B")).ToHaveCountAsync(1);

        // Both jobs by click and Ctrl-click, then the Demo job runs: it counts every 100 ms, so the page replaces its
        // rows; ten
        // replaces are waited for by the list's generation.
        await _Entry(Page, "test.job · Kept A").ClickAsync();
        await _Entry(Page, "test.job · Kept B").ClickAsync(new() { Modifiers = [_Toggle] });
        await Assertions.Expect(ListJourneys.List(Page)).ToHaveAttributeAsync("data-selected-count", "2");
        long generation = await _GenerationAsync(Page);
        _ = await Shells.RunAsync(sample, "sample.demo.start");
        _ = await Page.WaitForFunctionAsync(_GenerationScript, generation + 10, new() { Timeout = 15_000 });
        string? selectedCount = await ListJourneys.List(Page).GetAttributeAsync("data-selected-count");
        string[] selected = await _SelectedTitlesAsync(Page);

        // Copy of the selection: one copy line per selected job, in row order.
        await ListJourneys.FocusAsync(Page);
        await Page.Keyboard.PressAsync("Control+C");
        string[] lines = (await PageClipboard.WaitForTextAsync(Page)).ReplaceLineEndings("\n").Split('\n');

        await Assert.That(selectedCount).IsEqualTo("2").Because(await ListJourneys.StateAsync(Page));
        await Assert.That(selected).IsEquivalentTo(["test.job · Kept A", "test.job · Kept B"]);
        await Assert.That(lines.Length).IsEqualTo(2).Because(string.Join(" NL ", lines));
        await Assert.That(lines.Count(static line => line.StartsWith("test.job · Kept A\t", StringComparison.Ordinal))).IsEqualTo(1);
        await Assert.That(lines.Count(static line => line.StartsWith("test.job · Kept B\t", StringComparison.Ordinal))).IsEqualTo(1);
    }

    [Test, Property("Card", "TEST-LIST-SELECTED-COUNT")]
    public async Task TheCountShowsOnlyWhileTwoOrMoreRowsAreSelected()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await ListJourneys.OpenAsync(Page, sample);
        ILocator list = ListJourneys.List(Page);
        ILocator count = Page.Locator("[data-test=list-selected]");
        int none = await count.CountAsync();

        // One row: the highlight says it all.
        await ListJourneys.Row(Page, 1).ClickAsync();
        await Assertions.Expect(list).ToHaveAttributeAsync("data-selected-count", "1");
        int one = await count.CountAsync();

        // Two rows: the count reads 2 selected.
        await ListJourneys.Row(Page, 3).ClickAsync(new() { Modifiers = [_Toggle] });
        await Assertions.Expect(list).ToHaveAttributeAsync("data-selected-count", "2");
        string two = await count.InnerTextAsync();

        // Back to one: the count is gone again.
        await ListJourneys.Row(Page, 3).ClickAsync(new() { Modifiers = [_Toggle] });
        await Assertions.Expect(list).ToHaveAttributeAsync("data-selected-count", "1");
        int backToOne = await count.CountAsync();

        await Assert.That(none).IsEqualTo(0);
        await Assert.That(one).IsEqualTo(0);
        await Assert.That(two.Trim()).IsEqualTo("2 selected");
        await Assert.That(backToOne).IsEqualTo(0);
    }

    [Test]
    public async Task SelectedMessagesThatAClearRemovesAreNamedInTheNote()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"Gone\",\"count\":3,\"distinct\":true}");
        await Page.SetViewportSizeAsync(1280, 900);
        await Pages.ListPageJourneys.OpenAsync(Page, sample, "messages");
        await Assertions.Expect(_Entry(Page, "Gone 3")).ToHaveCountAsync(1);
        await _Entry(Page, "Gone 1").ClickAsync();
        await _Entry(Page, "Gone 3").ClickAsync(new() { Modifiers = [_Toggle] });
        await Assertions.Expect(ListJourneys.List(Page)).ToHaveAttributeAsync("data-selected-count", "2");
        int noteBefore = await Page.Locator("[data-test=list-selection-left]").CountAsync();

        // Clear all in two presses: the two selected entries leave with every other message.
        ILocator clear = Page.Locator("[data-tool=messages-clear]");
        await clear.ClickAsync();
        await Assertions.Expect(clear).ToHaveAttributeAsync("aria-pressed", "true");
        await clear.ClickAsync();
        await Pages.ListPageJourneys.CountAsync(Page, 0);
        ILocator note = Page.Locator("[data-test=list-selection-left]");
        await Assertions.Expect(note).ToHaveCountAsync(1);
        string text = await note.InnerTextAsync();
        int count = await Page.Locator("[data-test=list-selected]").CountAsync();

        await Assert.That(noteBefore).IsEqualTo(0);
        await Assert.That(text.Trim()).IsEqualTo("2 selected rows left the list");
        await Assert.That(count).IsEqualTo(0);
    }

    /// <summary>The modifier of a Ctrl-click: Cmd on macOS.</summary>
    private static KeyboardModifier _Toggle => OperatingSystem.IsMacOS()
        ? KeyboardModifier.Meta
        : KeyboardModifier.Control;

    /// <summary>A read entry row by its exact title.</summary>
    /// <param name="page">The page.</param>
    /// <param name="title">The title.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Entry(IPage page, string title) =>
        page.Locator(".ni-list-row[data-state='ready']").Filter(new()
        {
            Has = page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^" + Regex.Escape(title) + "$") }),
        });

    /// <summary>The list's generation now.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The generation.</returns>
    private static async Task<long> _GenerationAsync(IPage page) =>
        long.Parse((await ListJourneys.List(page).GetAttributeAsync("data-generation"))!, CultureInfo
            .InvariantCulture); // The list always renders it.

    /// <summary>The titles of the selected rows in row order.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The titles.</returns>
    private static async Task<string[]> _SelectedTitlesAsync(IPage page)
    {
        IReadOnlyList<string> titles = await page.Locator(".ni-list-row[aria-selected=true] .ni-entry-title").AllInnerTextsAsync();
        return [.. titles.Select(static title => title.Trim())];
    }
}
