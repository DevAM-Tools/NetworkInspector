// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>The guide of the Settings page: the hint under the search, the count of each group, one row per setting
/// with its full
/// description in a tooltip, the limits split by owner, the sentence of a search without a hit, the marks of tabs that
/// hold edits in
/// every window, and the refusal line that says what Apply does.</summary>
/// <remarks>Host effect: Contained. Each test runs the sample in the test process and drives headless Edge; a second
/// window is a page of
/// a new browser context, never a second page of the same context.
/// Sync: the hooks of Components/Pages/Settings/SettingsPage.razor
/// (settings-hint, settings-no-match, group-count, limit-owner, tab-edited, ni-field-description, state-chip,
/// ni-problem), the tooltip
/// element of the shell (<c>#ni-tip</c>), and the texts of BaseTexts named at each constant.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class SettingsGuideTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The end of the refusal line on the page. Sync: <c>BaseTexts.RefusedApplyKeeps</c>.</summary>
    private const string _ApplyKeeps = " Apply keeps the old value.";

    /// <summary>The hint under the search.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Hint(IPage page) => page.Locator("[data-test=settings-hint]");

    /// <summary>The sentence of a search without a hit.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _NoMatch(IPage page) => page.Locator("[data-test=settings-no-match]");

    /// <summary>The search box.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Search(IPage page) => page.Locator("[data-test=settings-search]");

    /// <summary>The edit mark of the tab of a scope.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="scope">The scope text, for example <c>counter:1</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Mark(IPage page, string scope) => page.Locator(Invariant($".ni-tab[data-scope='{scope}'] [data-test=tab-edited]"));

    /// <summary>A count with its noun in the singular for one and the plural otherwise (zero included).</summary>
    /// <param name="count">The count.</param>
    /// <param name="one">The singular noun, for example <c>group</c>.</param>
    /// <param name="many">The plural noun, for example <c>groups</c>.</param>
    /// <returns>
    /// The text, for example <c>3 groups</c>. Sync: <c>BaseTexts.SettingsGroupsHint</c>, <c>SettingsHitsHint</c>,
    /// <c>SettingCount</c>.</returns>
    private static string _Count(int count, string one, string many) => count == 1
        ? Invariant($"{count} {one}")
        : Invariant($"{count} {many}");

    /// <summary>Opens every group with the Expand all tool and waits until none is closed.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>A task.</returns>
    private static async Task _ExpandAllAsync(IPage page)
    {
        if (await page.Locator(".ni-settings-group-head[aria-expanded='false']").CountAsync() > 0)
        {
            await page.Locator(".ni-settings-bar button[aria-label='Expand all']").ClickAsync();
        }

        await Assertions.Expect(page.Locator(".ni-settings-group-head[aria-expanded='false']")).ToHaveCountAsync(0);
    }

    #endregion

    #region Hint, counts, rows, tooltip, limit owners

    /// <summary>The hint names the groups and, while searching, the hits; each group counts its settings; each setting
    /// takes a row of
    /// its own with a one-line description whose tooltip holds the full text, the default, and the range; the limits
    /// show one
    /// sub-group per owner.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-PAGE-GUIDE")]
    public async Task HintCountsOneRowPerSettingFullTooltipAndLimitOwners()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1920, 1080);
        await SettingsJourneys.OpenAsync(Page, sample);

        // Without a search: the hint names the groups; with every group open, each head counts the rows it shows.
        await _ExpandAllAsync(Page);
        int groups = await Page.Locator(".ni-settings-group").CountAsync();
        await Assertions.Expect(_Hint(Page)).ToHaveTextAsync(_Count(groups, "group", "groups"));
        string[] countMismatches = await Page.Locator(".ni-settings-group").EvaluateAllAsync<string[]>(
            "(all) => all.flatMap((group) => { const rows = group.querySelectorAll('.ni-settings-row').length;"
            + " const expected = rows === 1 ? '1 setting' : rows + ' settings';"
            + " const shown = group.querySelector('[data-test=group-count]')?.textContent.trim() ?? '';"
            + " return shown === expected ? [] : [group.dataset.group + ': \"' + shown + '\" for ' + rows + ' rows']; })");

        // One row per setting: no two rows share a line, at a width where two would fit side by side.
        int sharedLines = await Page.EvaluateAsync<int>(
            "() => { const boxes = [...document.querySelectorAll('.ni-settings-row')].map((row) => row.getBoundingClientRect()); let shared = 0;"
            + " for (let i = 0; i < boxes.length; i++) { for (let j = i + 1; j < boxes.length; j++) {"
            + " if (boxes[i].top < boxes[j].bottom - 1 && boxes[j].top < boxes[i].bottom - 1) { shared++; } } } return shared; }");

        // The row of sample.counter.startValue: name, key and type, control, Restore default, and a description of one
        // line.
        ILocator row = SettingsJourneys.Row(Page, "sample.counter.startValue");
        string name = await row.Locator(".ni-field-label").InnerTextAsync();
        string key = await row.Locator(".ni-settings-key").InnerTextAsync();
        int controls = await row.Locator(".ni-field input.ni-input").CountAsync();
        bool restore = await row.Locator("button[aria-label='Restore default']").IsVisibleAsync();
        ILocator description = row.Locator(".ni-field-description");
        await Assertions.Expect(description).ToBeVisibleAsync();
        int descriptionLines = await description.EvaluateAsync<int>("e => { const r = document.createRange(); r.selectNodeContents(e); "
            + "return new Set([...r.getClientRects()].filter(b => b.width > 0).map(b => Math.round(b.top))).size; }");

        // Hovering the description shows the full description, the default, and the range.
        ILocator tip = Page.Locator("#ni-tip");
        await description.HoverAsync();
        await Assertions.Expect(tip).ToContainTextAsync("The value a new counter starts with.");
        await Assertions.Expect(tip).ToContainTextAsync("Default: 0");
        await Assertions.Expect(tip).ToContainTextAsync(new Regex(@"Range: 0 to 1[ ,.  ]?000[ ,.  ]?000"));

        // The search sample: the hint names the hits and the groups they are in (the hint and the rows render in one
        // batch). The word
        // hits several settings in several groups on this tab, so the hint's numbers are proven above one.
        await _Search(Page).FillAsync("sample");
        await Assertions.Expect(_Hint(Page)).ToHaveTextAsync(new Regex(@"^\d+ hits? in \d+ groups?$"));
        string hitsHint = await _Hint(Page).InnerTextAsync();
        int hits = await Page.Locator(".ni-settings-row").CountAsync();
        int hitGroups = await Page.Locator(".ni-settings-group").CountAsync();

        // The limits: one sub-group for the base first, then one for the sample plugin.
        await _Search(Page).FillAsync(string.Empty);
        await _ExpandAllAsync(Page);
        ILocator owners = Page.Locator(".ni-settings-group[data-group='limits'] [data-test=limit-owner]");
        await Assertions.Expect(owners).ToHaveCountAsync(2);
        IReadOnlyList<string> ownerTitles = await owners.AllInnerTextsAsync();

        await Assert.That(groups).IsGreaterThan(1);
        await Assert.That(countMismatches).IsEmpty().Because(string.Join("; ", countMismatches));
        await Assert.That(sharedLines).IsEqualTo(0).Because("each setting takes a row of its own");
        await Assert.That(name).IsEqualTo("Start value");
        await Assert.That(key).Contains("sample.counter.startValue · ");
        await Assert.That(controls).IsEqualTo(1);
        await Assert.That(restore).IsTrue();
        await Assert.That(descriptionLines).IsEqualTo(1).Because("the description is cut to one line");
        await Assert.That(hitsHint.Trim()).IsEqualTo(_Count(hits, "hit", "hits") + " in " + _Count(hitGroups, "group", "groups"));
        await Assert.That(hits).IsGreaterThanOrEqualTo(2).Because(hitsHint);
        await Assert.That(hitGroups).IsGreaterThanOrEqualTo(2).Because(hitsHint);
        await Assert.That(ownerTitles[0]).DoesNotContain("Sample plugin");
        await Assert.That(ownerTitles[1]).Contains("Sample plugin");
    }

    #endregion

    #region No hit, literal search

    /// <summary>A search without a hit shows no group, a sentence that names the search, and a hint of zero hits;
    /// markup in the search
    /// shows as text.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-GUIDE-NO-HIT")]
    public async Task NoHitSaysSoAndShowsTheSearchLiterally()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample);

        await _Search(Page).FillAsync("zzz");
        await Assertions.Expect(_NoMatch(Page)).ToHaveTextAsync("No setting matches \"zzz\".");
        await Assertions.Expect(_Hint(Page)).ToHaveTextAsync("0 hits in 0 groups");
        int groups = await Page.Locator(".ni-settings-group").CountAsync();

        await _Search(Page).FillAsync("<b>x</b>");
        await Assertions.Expect(_NoMatch(Page)).ToHaveTextAsync("No setting matches \"<b>x</b>\".");
        int markup = await Page.Locator("[data-test=settings] b").CountAsync();

        await Assert.That(groups).IsEqualTo(0);
        await Assert.That(markup).IsEqualTo(0);
    }

    #endregion

    #region Tab marks in every window

    /// <summary>Every tab with edits carries a mark whose tooltip counts them, in every window; Apply and Discard
    /// remove only the
    /// mark of their own tab.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-GUIDE-TAB-MARK")]
    public async Task EditedTabsCarryMarksInEveryWindowUntilApplyOrDiscard()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "counter:1", "step");
        int marksAtStart = await Page.Locator("[data-test=tab-edited]").CountAsync();

        // One edit on the tab of counter 1 and one on the Profile tab, then the Application tab.
        await SettingsJourneys.TypeAsync(Page, "sample.counter.step", "3");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("1 edited in this tab");
        await SettingsJourneys.TabAsync(Page, "profile");
        await SettingsJourneys.SearchAsync(Page, "scale");
        _ = await SettingsJourneys.Row(Page, "ui.scale").Locator("select").SelectOptionAsync("120 %");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("1 edited in this tab");
        await SettingsJourneys.TabAsync(Page, "application");
        await Assertions.Expect(_Mark(Page, "counter:1")).ToHaveCountAsync(1);
        await Assertions.Expect(_Mark(Page, "profile")).ToHaveCountAsync(1);
        string? counterTip = await _Mark(Page, "counter:1").GetAttributeAsync("data-tip");
        string? profileTip = await _Mark(Page, "profile").GetAttributeAsync("data-tip");
        int applicationMarks = await _Mark(Page, "application").CountAsync();

        // A second window (its own context) shows the same marks.
        await using IBrowserContext secondContext = await Browser.NewContextAsync(new() { ViewportSize = new() { Width =
            1280, Height = 900 } });
        secondContext.SetDefaultTimeout(60_000);
        IPage second = await secondContext.NewPageAsync();
        await SettingsJourneys.OpenAsync(second, sample);
        await Assertions.Expect(_Mark(second, "counter:1")).ToHaveCountAsync(1);
        await Assertions.Expect(_Mark(second, "profile")).ToHaveCountAsync(1);

        // The second window's address is a deep link every window follows (the shared open page): the first window must
        // have
        // followed it before the test picks a tab there, or its late follow switches back to Application.
        await Page.WaitForURLAsync(new System.Text.RegularExpressions.Regex("tab=application"));

        // Apply on the Profile tab removes only its mark, in both windows.
        await SettingsJourneys.TabAsync(Page, "profile");
        await SettingsJourneys.ApplyAsync(Page);
        await Assertions.Expect(_Mark(Page, "profile")).ToHaveCountAsync(0);
        await Assertions.Expect(_Mark(second, "profile")).ToHaveCountAsync(0);
        int counterAfterApply = await _Mark(Page, "counter:1").CountAsync();
        int secondCounterAfterApply = await _Mark(second, "counter:1").CountAsync();

        // Discard on the tab of counter 1 removes the other mark, in both windows.
        await SettingsJourneys.TabAsync(Page, "counter:1");
        await Page.Locator("[data-test=discard]").ClickAsync();
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("0 edited in this tab");
        await Assertions.Expect(_Mark(Page, "counter:1")).ToHaveCountAsync(0);
        await Assertions.Expect(_Mark(second, "counter:1")).ToHaveCountAsync(0);

        await Assert.That(marksAtStart).IsEqualTo(0);
        await Assert.That(counterTip).Matches(new Regex("^1 edits? waiting for Apply$"));
        await Assert.That(profileTip).Matches(new Regex("^1 edits? waiting for Apply$"));
        await Assert.That(applicationMarks).IsEqualTo(0);
        await Assert.That(counterAfterApply).IsEqualTo(1);
        await Assert.That(secondCounterAfterApply).IsEqualTo(1);
    }

    #endregion

    #region Refusal line

    /// <summary>A refused text shows <c>invalid</c> and the refusal sentence ending with what Apply does; Apply stores
    /// nothing for that
    /// row.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-PAGE-INVALID-LINE")]
    public async Task RefusalEndsWithWhatApplyDoesAndApplyKeepsTheOldValue()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "sample.");
        ILocator row = SettingsJourneys.Row(Page, "sample.counter.startValue");

        await SettingsJourneys.TypeAsync(Page, "sample.counter.startValue", "abc");
        await Assertions.Expect(row.Locator("[data-test=state-chip]")).ToHaveTextAsync("invalid");
        await Assertions.Expect(row.Locator(".ni-problem")).ToBeVisibleAsync();
        string refusal = (await row.Locator(".ni-problem").InnerTextAsync()).Trim();

        // Apply with another edit: the refused row keeps its old value.
        await SettingsJourneys.TypeAsync(Page, "sample.greeting", "Hi");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("1 edited in this tab");
        await SettingsJourneys.ApplyAsync(Page);
        JsonElement start = await SettingsJourneys.ReadRowAsync(sample, "application", "sample.counter.startValue");
        JsonElement greeting = await SettingsJourneys.ReadRowAsync(sample, "application", "sample.greeting");

        await Assert.That(refusal).StartsWith("sample.counter.startValue: 'abc' is refused: a whole number from 0 to ");
        await Assert.That(refusal).EndsWith(_ApplyKeeps);
        await Assert.That(start.GetProperty("valueText").GetString()).IsEqualTo("0");
        await Assert.That(start.GetProperty("pendingText").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(greeting.GetProperty("valueText").GetString()).IsEqualTo("Hi");
    }

    #endregion
}
