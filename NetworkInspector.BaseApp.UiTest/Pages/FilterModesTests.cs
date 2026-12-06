// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using BaseAppLimits = NetworkInspector.BaseApp.Core.BaseAppLimits;
using LimitWriter = NetworkInspector.Limits.LimitWriter;
using TextMatcher = NetworkInspector.BaseApp.Core.Commands.TextMatcher;
using TextMatchMode = NetworkInspector.BaseApp.Core.Commands.TextMatchMode;

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The filter modes of the entry lists: the field reads <c>Filter</c>, its mode button offers Contains, Starts
/// with, Ends with,
/// and Pattern, each mode filters Messages as the agent read <c>messages.list</c> does, the window keeps text and mode
/// after a reload,
/// and an invalid or too long pattern is named under the field while every entry stays.</summary>
/// <remarks>
/// Host effect: Contained. Each test runs the sample in the test process and drives headless Edge. Sync: the hooks of
/// Components/Shared/NarrowBar.razor (narrow-text, data-tool filter-mode with its tooltip, the mode menu's data-mode
/// entries with
/// aria-checked, data-test filter-problem), of Lists/EntryList.razor (ni-entry-title, ni-entry-empty), and the texts of
/// BaseTexts
/// named at each constant.</remarks>
[Category("Slow")] // Slow by design: a browser and in-process samples.
public sealed class FilterModesTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The Info of the card that only the anchored and the pattern filters single out.</summary>
    private const string _PortMessage = "Port 5100 is taken; Sample Application uses 5101";

    /// <summary>The placeholder and accessible name of the field. Sync: <c>BaseTexts.FilterPlaceholder</c>.</summary>
    private const string _FilterWord = "Filter";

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

    /// <summary>The filter field.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Text(IPage page) => page.Locator("[data-test=narrow-text]");

    /// <summary>The mode button of the filter.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _ModeButton(IPage page) => page.Locator("[data-tool=filter-mode]");

    /// <summary>The problem line under the filter field.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Problem(IPage page) => page.Locator("p.ni-filter-problem[role=alert][data-test=filter-problem]");

    /// <summary>Picks a mode from the mode button's menu and waits until the button names it.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="mode">The agent name of the mode (<c>startsWith</c>).</param>
    /// <param name="label">The mode's word in English (<c>Starts with</c>).</param>
    /// <returns>A task.</returns>
    private static async Task _PickModeAsync(IPage page, string mode, string label)
    {
        await _ModeButton(page).ClickAsync();
        ILocator entry = page.Locator(Invariant($".ni-filter-modes [role=menuitemradio][data-mode='{mode}']"));
        await Assertions.Expect(entry).ToBeVisibleAsync();
        await entry.ClickAsync();
        await Assertions.Expect(_ModeButton(page)).ToHaveAttributeAsync("data-tip", new Regex(Regex.Escape(label)));
    }

    /// <summary>The titles of every ready row, trimmed.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The titles in list order.</returns>
    private static async Task<string[]> _TitlesAsync(IPage page) =>
        [.. (await _Rows(page).Locator(".ni-entry-title").AllInnerTextsAsync()).Select(static title => title.Trim())];

    /// <summary>Waits until the list shows exactly the port message.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The shown titles.</returns>
    private static async Task<string[]> _OnlyPortAsync(IPage page)
    {
        await ListPageJourneys.CountAsync(page, 1);
        await Assertions.Expect(_Rows(page).Locator(".ni-entry-title")).ToHaveTextAsync(_PortMessage);
        return await _TitlesAsync(page);
    }

    /// <summary>Removes every message with <c>messages.clear</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    private static async Task _ClearMessagesAsync(UiSample sample)
    {
        using JsonDocument cleared = await sample.PostCommandAsync("messages.clear", "{}", "confirm=true");
        UiSample.ThrowUnlessOk(cleared);
    }

    /// <summary>Starts the sample with the agent test plugin and seeds the nine messages of the narrowing card (three
    /// Errors, two of
    /// them from a plugin, two Warnings, four Infos) and the port Info: ten entries.</summary>
    /// <param name="page">The browser page that renders the window once before the seed.</param>
    /// <returns>The sample.</returns>
    /// <remarks>The agent test plugin's assembly also holds the Faulty Parts plugin, whose status item emits one Error
    /// per run when a
    /// window first renders: the window renders first, that Error arrives and is cleared, and only then the seed
    /// runs.</remarks>
    private static async Task<UiSample> _StartWithTenMessagesAsync(IPage page)
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSamplePluginStartedAsync(sample);
        await ListPageJourneys.OpenAsync(page, sample, "messages");
        ILocator faulty = _Rows(page).Filter(new() { Has = page.Locator(".ni-entry-title", new() { HasText = _FaultyStatusText }) });
        await Assertions.Expect(faulty).ToHaveCountAsync(1);
        await _ClearMessagesAsync(sample);
        await ListPageJourneys.CountAsync(page, 0);

        _ = await Shells.RunAsync(sample, "test.messages.raise", "{\"text\":\"Disk full\",\"source\":\"Sample plugin\",\"instance\":\"counter:1\"}");
        _ = await Shells.RunAsync(sample, "test.messages.raise", "{\"text\":\"Link lost\",\"source\":\"Sample plugin\"}");
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"Counter jammed\",\"count\":1,\"type\":\"error\"}");
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"Slow disk\",\"count\":1,\"type\":\"warning\"}");
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"Low memory\",\"count\":1,\"type\":\"warning\"}");
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"Note\",\"count\":4,\"distinct\":true}");
        _ = await Shells.RunAsync(sample, "sample.messages.emit", JsonSerializer.Serialize(new { text = _PortMessage, count = 1 }));
        await ListPageJourneys.CountAsync(page, 10);
        return sample;
    }

    /// <summary>The message texts of <c>messages.list</c> with a filter text and mode.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="text">The filter text.</param>
    /// <param name="match">The agent name of the mode.</param>
    /// <returns>The texts.</returns>
    private static async Task<string[]> _ListedAsync(UiSample sample, string text, string match)
    {
        using JsonDocument list = await sample.PostCommandAsync("messages.list", JsonSerializer.Serialize(new { text, match,
            pageSize = 100 }));
        UiSample.ThrowUnlessOk(list);
        return [.. list.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
            .Select(static entry => entry.GetProperty("text").GetString() ?? string.Empty)];
    }

    /// <summary>Whether a list read accepts a match value.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="command">The read: <c>jobs.list</c> or <c>commands.log</c>.</param>
    /// <param name="match">The agent name of the mode.</param>
    /// <returns><see langword="true"/> when the read answers ok.</returns>
    private static async Task<bool> _AcceptsAsync(UiSample sample, string command, string match)
    {
        using JsonDocument answer = await sample.PostCommandAsync(command, JsonSerializer.Serialize(new { text = "a",
            match }));
        return answer.RootElement.TryGetProperty("ok", out JsonElement ok) && ok.GetBoolean();
    }

    #endregion

    #region Modes on the page and over REST

    [Test, Property("Card", "TEST-UI-PAGE-FILTER-MODES")]
    public async Task EachModeFiltersAsTheAgentReadDoesAndAReloadKeepsTextAndMode()
    {
        await Page.SetViewportSizeAsync(1920, 1080);
        await using UiSample sample = await _StartWithTenMessagesAsync(Page);

        // The field reads Filter and its mode reads Contains.
        await Assertions.Expect(_Text(Page)).ToBeVisibleAsync();
        string? placeholder = await _Text(Page).GetAttributeAsync("placeholder");
        string? accessibleName = await _Text(Page).GetAttributeAsync("aria-label");
        string? firstMode = await _ModeButton(Page).GetAttributeAsync("data-tip");

        // Starts with port, Ends with 5101, and Pattern ^port \d+ is taken each leave only the port message (case
        // ignored). Every step
        // waits for a count the step before did not show, so no step passes on the list of the step before.
        await _PickModeAsync(Page, "startsWith", "Starts with");
        await _Text(Page).FillAsync("port");
        string[] startsWith = await _OnlyPortAsync(Page);
        await _PickModeAsync(Page, "endsWith", "Ends with");
        await ListPageJourneys.CountAsync(Page,
            0); // No message ends with port: the new mode filters the field's text at once.
        await _Text(Page).FillAsync("5101");
        string[] endsWith = await _OnlyPortAsync(Page);
        await _Text(Page).FillAsync("zzz");
        await ListPageJourneys.CountAsync(Page, 0);
        await _PickModeAsync(Page, "pattern", "Pattern");
        await _Text(Page).FillAsync("^port \\d+ is taken");
        string[] pattern = await _OnlyPortAsync(Page);

        // Contains reads the pattern and ^port literally: nothing matches, and no problem is named.
        await _PickModeAsync(Page, "contains", "Contains");
        await ListPageJourneys.CountAsync(Page, 0);
        await _Text(Page).FillAsync("port");
        _ = await _OnlyPortAsync(Page);
        await _Text(Page).FillAsync("^port");
        await ListPageJourneys.CountAsync(Page, 0);
        int problemsWhileContains = await _Problem(Page).CountAsync();

        // After a reload the window keeps the text and the mode.
        await _PickModeAsync(Page, "pattern", "Pattern");
        _ = await _OnlyPortAsync(Page);
        await _Text(Page).FillAsync("zzz");
        await ListPageJourneys.CountAsync(Page, 0);
        await _Text(Page).FillAsync("^port \\d+ is taken");
        _ = await _OnlyPortAsync(Page);
        _ = await Page.ReloadAsync();
        await Page.Locator(InteractiveShell).First.WaitForAsync();
        await Page.Locator("[data-test=messages-page]").WaitForAsync();
        string[] afterReload = await _OnlyPortAsync(Page);
        string keptText = await _Text(Page).InputValueAsync();
        string? keptMode = await _ModeButton(Page).GetAttributeAsync("data-tip");
        await _ModeButton(Page).ClickAsync();
        ILocator checkedEntry = Page.Locator(".ni-filter-modes [role=menuitemradio][aria-checked=true]");
        await Assertions.Expect(checkedEntry).ToHaveAttributeAsync("data-mode", "pattern");
        string? checkedMode = await checkedEntry.GetAttributeAsync("data-mode");
        await Page.Keyboard.PressAsync("Escape");

        // The agent reads the same: messages.list with a pattern, and jobs.list and commands.log take every match
        // value.
        string[] agentPattern = await _ListedAsync(sample, "^port \\d+", "pattern");
        string[] modes = ["contains", "startsWith", "endsWith", "pattern"];
        List<string> refused = [];
        foreach (string mode in modes)
        {
            foreach (string command in (string[])["jobs.list", "commands.log"])
            {
                if (!await _AcceptsAsync(sample, command, mode))
                {
                    refused.Add(Invariant($"{command} {mode}"));
                }
            }
        }

        await Assert.That(placeholder).IsEqualTo(_FilterWord);
        await Assert.That(accessibleName).IsEqualTo(_FilterWord);
        await Assert.That(firstMode).Contains("Contains");
        await Assert.That(startsWith).IsEquivalentTo([_PortMessage], CollectionOrdering.Matching);
        await Assert.That(endsWith).IsEquivalentTo([_PortMessage], CollectionOrdering.Matching);
        await Assert.That(pattern).IsEquivalentTo([_PortMessage], CollectionOrdering.Matching);
        await Assert.That(problemsWhileContains).IsEqualTo(0);
        await Assert.That(afterReload).IsEquivalentTo([_PortMessage], CollectionOrdering.Matching);
        await Assert.That(keptText).IsEqualTo("^port \\d+ is taken");
        await Assert.That(keptMode).Contains("Pattern");
        await Assert.That(checkedMode).IsEqualTo("pattern");
        await Assert.That(agentPattern).IsEquivalentTo([_PortMessage], CollectionOrdering.Matching);
        await Assert.That(refused).IsEmpty();
    }

    #endregion

    #region Invalid and too long patterns

    [Test, Property("Card", "TEST-UI-FILTER-PATTERN-BAD")]
    public async Task AnInvalidOrTooLongPatternIsNamedUnderTheFieldAndHidesNothing()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await _ClearMessagesAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"m\",\"count\":3,\"distinct\":true}");
        await ListPageJourneys.CountAsync(Page, 3);

        // ( is no pattern: the line under the field names it, and all three entries stay.
        await _PickModeAsync(Page, "pattern", "Pattern");
        await _Text(Page).FillAsync("(");
        await Assertions.Expect(_Problem(Page)).ToBeVisibleAsync();
        string invalid = (await _Problem(Page).InnerTextAsync()).Trim();
        await ListPageJourneys.CountAsync(Page, 3);
        bool fieldBeforeProblem = await Page.EvaluateAsync<bool>(
            "() => { const field = document.querySelector('[data-test=narrow-text]'); const line = document.querySelector('[data-test=filter-problem]');"
            + " return field.getBoundingClientRect().bottom <= line.getBoundingClientRect().top + 1; }");

        // A pattern of 1,025 characters names the limit ui.filterPatternSize with its hit sentence, and all entries
        // stay.
        string tooLong = new('a', 1_025);
        await _Text(Page).FillAsync(tooLong);
        await Assertions.Expect(_Problem(Page)).ToContainTextAsync("ui.filterPatternSize");
        string hit = (await _Problem(Page).InnerTextAsync()).Trim();
        await ListPageJourneys.CountAsync(Page, 3);
        bool matchable = TextMatcher.TryCreate(tooLong, TextMatchMode.Pattern, new LimitWriter(BaseAppLimits
            .UiFilterPatternSize).Limit, out _,
            out string? expectedHit);

        // A valid pattern ends the problem.
        await _Text(Page).FillAsync("^m");
        await Assertions.Expect(_Problem(Page)).ToHaveCountAsync(0);

        await Assert.That(invalid).StartsWith("The pattern is not valid: ");
        await Assert.That(fieldBeforeProblem).IsTrue().Because("the problem line is under the field");
        await Assert.That(matchable).IsFalse();
        await Assert.That(hit).IsEqualTo(expectedHit);
    }

    #endregion
}
