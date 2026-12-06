// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The narrowing of the entry lists: Messages, Jobs, and Commands narrow by a text and by chips with counts,
/// show how many
/// entries the narrowing hides, clear it with one tool, keep it in the window after a reload and out of other windows;
/// a narrowing that
/// hides everything says so, follows new arrivals, and reads its text literally.</summary>
/// <remarks>Host effect: Contained. Each test runs the sample in the test process and drives headless Edge; a second
/// window is a page of
/// a new browser context (its own session storage), never a second page of the same context. Sync: the hooks of
/// Components/Shared/NarrowBar.razor (narrow-text, data-facet with data-choice and aria-pressed, narrow-hidden,
/// data-tool narrow-clear),
/// of Lists/EntryList.razor (ni-entry-title, ni-entry-state, ni-entry-fact with data-fact-index (a call's origin is its
/// second fact),
/// ni-entry-empty), of Components/Shared/InstanceBadge
/// (instance-badge), the facet ids of the pages (Messages: type, source, instance; Jobs: state, instance; Commands:
/// origin, outcome,
/// instance), and the texts of BaseTexts named at each constant.</remarks>
[Category("Slow")] // Slow by design: a browser, in-process samples, and running jobs.
public sealed class NarrowingTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>
    /// The sentence of a narrowed Messages list that hides every entry, in English. Sync: <c>BaseTexts.NoMatch</c>
    /// with
    /// <c>MessagesWord</c>.</summary>
    private const string _NoMessageMatches = "No messages match; clear the filter to see all.";

    /// <summary>The start of the Error the Faulty Parts test plugin's status item emits once per run, when a window
    /// first renders the
    /// status bar.
    /// Sync: StatusBar.razor.cs (<c>Status item {id} failed: …</c>), FaultyPartsPlugin (<c>faulty.status</c>).
    /// </summary>
    private const string _FaultyStatusText = "Status item faulty.status failed";

    /// <summary>The ready rows of the list.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Rows(IPage page) => page.Locator(".ni-list-row[data-state='ready']");

    /// <summary>The ready row whose entry title is exactly <paramref name="title"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="title">The entry title.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Entry(IPage page, string title) =>
        _Rows(page).Filter(new() { Has = page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^" + Regex.Escape(title)
            + "$") }) });

    /// <summary>The chip of a facet whose text starts with <paramref name="label"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="facet">The facet id, for example <c>type</c>.</param>
    /// <param name="label">The start of the chip's text, for example <c>Error</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Chip(IPage page, string facet, string label) => page.Locator(Invariant($"[data-facet='{facet}'] [data-choice]"))
        .Filter(new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(label) + "\\b") });

    /// <summary>The chip of the instance facet for counter 1 (its label names the instance's name).</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _CounterOneChip(IPage page) =>
        page.Locator("[data-facet='instance'] [data-choice]").Filter(new() { HasText = "Front door" });

    /// <summary>The text of a chip with every run of white space as one space.</summary>
    /// <param name="chip">The chip.</param>
    /// <returns>The text, for example <c>Error 3</c>.</returns>
    private static async Task<string> _ChipTextAsync(ILocator chip) =>
        Regex.Replace(await chip.InnerTextAsync(), "\\s+", " ").Trim();

    /// <summary>The narrowing text box.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Text(IPage page) => page.Locator("[data-test=narrow-text]");

    /// <summary>The hidden count.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Hidden(IPage page) => page.Locator("[data-test=narrow-hidden]");

    /// <summary>The one tool that clears the narrowing.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Clear(IPage page) => page.Locator("[data-tool=narrow-clear]");

    /// <summary>The texts of every ready row's element <paramref name="selector"/>, for a failure message and a check
    /// over all rows.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="selector">The selector inside a row, for example <c>.ni-entry-state</c>.</param>
    /// <returns>The trimmed texts without a fact's name, one per row; an empty text for a row without the
    /// element.</returns>
    private static async Task<string[]> _RowTextsAsync(IPage page, string selector) => await _Rows(page)
        .EvaluateAllAsync<string[]>(
        "(rows, selector) => rows.map((row) => { const part = row.querySelector(selector); return part ? [...part.childNodes]"
        + ".filter((node) => !(node.classList && node.classList.contains('ni-entry-fact-name'))).map((node) => node.textContent).join('').trim()"
        + " : ''; })", selector);

    /// <summary>Removes every message with <c>messages.clear</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    private static async Task _ClearMessagesAsync(UiSample sample)
    {
        using JsonDocument cleared = await sample.PostCommandAsync("messages.clear", "{}", "confirm=true");
        UiSample.ThrowUnlessOk(cleared);
    }

    /// <summary>Starts the sample with the agent test plugin and seeds the nine messages of TEST-UI-PAGE-NARROW: three
    /// Errors (two from
    /// a plugin, one of them for counter 1, and one of the application), two Warnings, and four Infos.</summary>
    /// <param name="page">The browser page that renders the window once before the seed.</param>
    /// <returns>The sample.</returns>
    /// <remarks>The agent test plugin's assembly also holds the Faulty Parts plugin, whose status item emits one Error
    /// per run when a
    /// window first renders: the window renders first, that Error arrives and is cleared, and only then the seed
    /// runs.</remarks>
    private static async Task<UiSample> _StartWithNineMessagesAsync(IPage page)
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSamplePluginStartedAsync(sample);
        await ListPageJourneys.OpenAsync(page, sample, "messages");
        ILocator faulty = _Rows(page).Filter(new() { Has = page.Locator(".ni-entry-title", new() { HasText = _FaultyStatusText }) });
        await Assertions.Expect(faulty).ToHaveCountAsync(1);
        await _ClearMessagesAsync(sample);
        await ListPageJourneys.CountAsync(page, 0);

        // The seed: plugin Errors through the agent test plugin (its source names the plugin), the rest from the
        // application.
        _ = await Shells.RunAsync(sample, "test.messages.raise", "{\"text\":\"Disk full\",\"source\":\"Sample plugin\",\"instance\":\"counter:1\"}");
        _ = await Shells.RunAsync(sample, "test.messages.raise", "{\"text\":\"Link lost\",\"source\":\"Sample plugin\"}");
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"Counter jammed\",\"count\":1,\"type\":\"error\"}");
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"Slow disk\",\"count\":1,\"type\":\"warning\"}");
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"Low memory\",\"count\":1,\"type\":\"warning\"}");
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"Note\",\"count\":4,\"distinct\":true}");
        await ListPageJourneys.CountAsync(page, 9);
        return sample;
    }

    #endregion

    #region Chips with counts, hidden count, clear, per window, reload

    [Test, Property("Card", "TEST-UI-PAGE-NARROW")]
    public async Task ChipsCountNarrowHideClearStayInTheirWindowAndSurviveAReload()
    {
        await Page.SetViewportSizeAsync(1920, 1080);
        await using UiSample sample = await _StartWithNineMessagesAsync(Page);

        // Messages: the type chips count; Error narrows to three and six hidden; the text plugin to two; counter 1 to
        // one.
        ILocator error = _Chip(Page, "type", "Error");
        await Assertions.Expect(error).ToHaveCountAsync(1);
        string[] typeChips = [await _ChipTextAsync(error), await _ChipTextAsync(_Chip(Page, "type", "Warning")),
            await _ChipTextAsync(_Chip(Page, "type", "Info"))];
        await error.ClickAsync();
        await Assertions.Expect(error).ToHaveAttributeAsync("aria-pressed", "true");
        await ListPageJourneys.CountAsync(Page, 3);
        await Assertions.Expect(_Hidden(Page)).ToHaveTextAsync("6 hidden");
        await Assertions.Expect(_Text(Page)).ToBeVisibleAsync();
        await _Text(Page).FillAsync("plugin");
        await ListPageJourneys.CountAsync(Page, 2);
        string[] pluginTitles = await _RowTextsAsync(Page, ".ni-entry-title");
        await _CounterOneChip(Page).ClickAsync();
        await ListPageJourneys.CountAsync(Page, 1);
        await Assertions.Expect(_Entry(Page, "Disk full")).ToHaveCountAsync(1);

        // A second window (its own context) shows all nine while the first narrows.
        await using IBrowserContext secondContext = await Browser.NewContextAsync(new() { ViewportSize = new() { Width =
            1920, Height = 1080 } });
        secondContext.SetDefaultTimeout(60_000);
        IPage second = await secondContext.NewPageAsync();
        await ListPageJourneys.OpenAsync(second, sample, "messages");
        await ListPageJourneys.CountAsync(second, 9);
        int secondHidden = await second.Locator("[data-test=narrow-hidden]:visible").CountAsync();

        // After a reload the first window keeps its narrowing.
        _ = await Page.ReloadAsync();
        await Page.Locator(InteractiveShell).First.WaitForAsync();
        await Page.Locator("[data-test=messages-page]").WaitForAsync();
        await ListPageJourneys.CountAsync(Page, 1);
        string keptText = await _Text(Page).InputValueAsync();
        string? keptError = await _Chip(Page, "type", "Error").GetAttributeAsync("aria-pressed");

        // One tool clears it: all nine again, nothing hidden.
        await _Clear(Page).ClickAsync();
        await ListPageJourneys.CountAsync(Page, 9);
        await Assertions.Expect(_Hidden(Page)).ToBeHiddenAsync();
        string clearedText = await _Text(Page).InputValueAsync();

        // Jobs: two running jobs (one for counter 1) and one ended; state running narrows to the two, counter 1 to its
        // one.
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":0,\"stepMilliseconds\":50,\"counter\":1}");
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":0,\"stepMilliseconds\":50}");
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":1,\"stepMilliseconds\":1}");
        await ListPageJourneys.OpenAsync(Page, sample, "jobs");
        await Assertions.Expect(_Rows(Page).Filter(new() { Has = Page.Locator(".ni-entry-title", new() { HasText = "Count to 1" }) })
            .Locator(".ni-entry-state")).ToHaveTextAsync("completed");
        await _Chip(Page, "state", "running").ClickAsync();
        await ListPageJourneys.CountAsync(Page, 2);
        string[] runningStates = await _RowTextsAsync(Page, ".ni-entry-state");
        await _CounterOneChip(Page).ClickAsync();
        await ListPageJourneys.CountAsync(Page, 1);
        string? runningInstance = await _Rows(Page).Locator("[data-test=instance-badge]").GetAttributeAsync("data-instance");

        // Commands: origin ui, outcome failed, and instance counter 1, each on its own.
        // The window reopens its last page (Jobs), so the Counter page is reached through its rail entry.
        await Shells.Entry(Page, "counter").ClickAsync();
        await Page.Locator("[data-counter-add]").ClickAsync();
        using JsonDocument failedAnswer = await sample.PostCommandAsync("sample.counter.fail", "{}"); // Fails by design.
        using (JsonDocument greeted = await sample.PostCommandAsync("sampleplugin.greet", "{\"counter\":\"1\"}", "target=counter:1"))
        {
            UiSample.ThrowUnlessOk(greeted);
        }

        await ListPageJourneys.OpenAsync(Page, sample, "commands");
        await _Chip(Page, "origin", "ui").ClickAsync();
        await Assertions.Expect(_Entry(Page, "sample.counter.fail")).ToHaveCountAsync(0);
        await Assertions.Expect(_Entry(Page, "sample.counter.add").First).ToBeVisibleAsync();
        // Each part waits for its own narrowing to apply (no foreign entry left), not only for an entry that was there
        // before.
        // A fact's element holds its name before the value (EntryList.FactNames; shown in the card form only).
        await Assertions.Expect(Page.Locator(".ni-entry-fact[data-fact-index='1']", new() { HasNotTextRegex = new Regex(@"^\s*(?:Origin)?ui\s*$") }))
            .ToHaveCountAsync(0);
        string[] uiOrigins = await _RowTextsAsync(Page, ".ni-entry-fact[data-fact-index='1']");
        await _Clear(Page).ClickAsync();
        await _Chip(Page, "outcome", "failed").ClickAsync();
        await Assertions.Expect(_Entry(Page, "sample.counter.fail")).ToHaveCountAsync(1);
        await Assertions.Expect(Page.Locator(".ni-entry-state", new() { HasNotTextRegex = new Regex(@"^\s*failed\s*$") }))
            .ToHaveCountAsync(0);
        string[] failedOutcomes = await _RowTextsAsync(Page, ".ni-entry-state");
        await _Clear(Page).ClickAsync();
        await _CounterOneChip(Page).ClickAsync();
        await Assertions.Expect(_Entry(Page, "sampleplugin.greet")).ToHaveCountAsync(1);
        await Assertions.Expect(_Rows(Page).Filter(new() { HasNot = Page.Locator("[data-test=instance-badge][data-instance='counter:1']") }))
            .ToHaveCountAsync(0);
        IReadOnlyList<string?> targets = await _Rows(Page).EvaluateAllAsync<string?[]>(
            "(rows) => rows.map((row) => row.querySelector('[data-test=instance-badge]')?.dataset.instance ?? null)");

        await Assert.That(typeChips).IsEquivalentTo(["Error 3", "Warning 2", "Info 4"], CollectionOrdering.Matching);
        await Assert.That(pluginTitles).IsEquivalentTo(["Link lost", "Disk full"], CollectionOrdering.Matching);
        await Assert.That(secondHidden).IsEqualTo(0).Because("the second window narrows nothing");
        await Assert.That(keptText).IsEqualTo("plugin");
        await Assert.That(keptError).IsEqualTo("true");
        await Assert.That(clearedText).IsEmpty();
        await Assert.That(runningStates).IsEquivalentTo(["running", "running"], CollectionOrdering.Matching);
        await Assert.That(runningInstance).IsEqualTo("counter:1");
        await Assert.That(uiOrigins.All(static origin => origin == "ui")).IsTrue().Because(string.Join(',', uiOrigins));
        await Assert.That(failedOutcomes.All(static outcome => outcome == "failed")).IsTrue().Because(string.Join(',',
            failedOutcomes));
        await Assert.That(targets.All(static target => target == "counter:1")).IsTrue().Because(string.Join(',', targets));
    }

    #endregion

    #region No match, new arrival, literal text

    [Test, Property("Card", "TEST-UI-PAGE-NARROW-EMPTY")]
    [NotInParallel] // A timing card: the one-second bound holds only without other journeys loading the machine.
    public async Task NoMatchSaysSoFollowsNewArrivalsAndReadsTheTextLiterally()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);

        // The window renders first, as in the seed of the nine messages: a message the first render causes on a loaded
        // machine
        // arrives before the clear, so the list holds exactly the three seeded ones.
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await _ClearMessagesAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"m\",\"count\":3,\"distinct\":true}");
        await ListPageJourneys.CountAsync(Page, 3);

        // zzz hides every entry: the sentence names how to clear, the hidden count is all entries.
        await Assertions.Expect(_Text(Page)).ToBeVisibleAsync();
        await _Text(Page).FillAsync("zzz");
        await ListPageJourneys.CountAsync(Page, 0);
        await Assertions.Expect(Page.Locator(".ni-entry-empty")).ToBeVisibleAsync();
        string sentence = (await Page.Locator(".ni-entry-empty").InnerTextAsync()).Trim();
        await Assertions.Expect(_Hidden(Page)).ToHaveTextAsync("3 hidden");

        // A new matching message shows within one second.
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"zzz found\",\"count\":1}");
        await Assertions.Expect(_Entry(Page, "zzz found")).ToHaveCountAsync(1, new() { Timeout = 1_000 });

        // 300 characters with <b> and a pattern: shown as typed, matched literally (the pattern reading would match the
        // second message too).
        string literal = "<b>.*" + new string('x', 295);
        string patternOnly = "<b>yy" + new string('x', 295);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", JsonSerializer.Serialize(new { text = literal, count = 1 }));
        _ = await Shells.RunAsync(sample, "sample.messages.emit", JsonSerializer.Serialize(new { text = patternOnly, count = 1 }));
        await _Text(Page).FillAsync(literal);
        await ListPageJourneys.CountAsync(Page, 1);
        await Assertions.Expect(_Entry(Page, literal)).ToHaveCountAsync(1);
        string typed = await _Text(Page).InputValueAsync();
        int markup = await Page.Locator("[data-test=messages-page] b").CountAsync();

        await Assert.That(sentence).IsEqualTo(_NoMessageMatches);
        await Assert.That(literal.Length).IsEqualTo(300);
        await Assert.That(typed).IsEqualTo(literal);
        await Assert.That(markup).IsEqualTo(0);
    }

    #endregion
}
