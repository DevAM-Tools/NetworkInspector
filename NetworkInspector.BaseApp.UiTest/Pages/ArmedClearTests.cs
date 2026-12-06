// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The two-press clear of the list pages: Clear all on Messages and Clear ended on Jobs arm with the first
/// press (no popup,
/// the dangerous pressed state, a tooltip that says what the second press clears, Cancel beside it) and clear with the
/// second; Cancel,
/// leaving the page, and an empty list disarm.</summary>
/// <remarks>
/// Host effect: Contained. Each test runs the sample in the test process and drives headless Edge. Sync: the hooks of
/// Components/Shared/ArmedClear.cs (the pressed destructive tool and its <c>{id}-cancel</c>), of
/// Components/Pages/MessagesPage.razor
/// (messages-clear, messages-clear-cancel, message entries), of Components/Pages/JobsPage.razor (jobs-clear-ended), of
/// Components/Shared/ConfirmPopup.razor (confirm-popup), and the texts of BaseTexts named at each constant.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and running jobs.
public sealed class ArmedClearTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>
    /// The tooltip of the armed Clear all over three messages, in English. Sync: <c>BaseTexts.ClearMessagesArmed</c>.
    /// </summary>
    private const string _ArmedTip = "Click again to clear all 3 messages; the log file keeps them";

    /// <summary>The reason of a disabled Clear all, in English. Sync: <c>BaseTexts.NoMessages</c>.</summary>
    private const string _NoMessages = "No messages";

    /// <summary>Whether a tool shows the dangerous armed state: pressed, marked destructive, and filled with the danger
    /// color (computed
    /// from the token on a probe, so a theme value change keeps the test valid).
    /// Sync: Styles/foundation.css (the armed destructive
    /// tool).</summary>
    private const string _DangerScript = """
        (tool) => {
          const probe = document.createElement('div');
          probe.style.backgroundColor = 'var(--danger)';
          document.body.append(probe);
          const danger = getComputedStyle(probe).backgroundColor;
          probe.remove();
          return tool.getAttribute('aria-pressed') === 'true' && tool.classList.contains('ni-destructive')
            && getComputedStyle(tool).backgroundColor === danger;
        }
        """;

    /// <summary>The ready rows of the list.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Rows(IPage page) => page.Locator(".ni-list-row[data-state='ready']");

    /// <summary>The ready rows whose entry state word is exactly <paramref name="word"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="word">The state word, for example <c>running</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _InState(IPage page, string word) =>
        _Rows(page).Filter(new() { Has = page.Locator(".ni-entry-state", new() { HasTextRegex = new Regex("^" + Regex.Escape(word)
            + "$") }) });

    /// <summary>A popup on the page: the confirm popup or any dialog.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Popups(IPage page) => page.Locator("[data-test=confirm-popup]:visible, [role=dialog]:visible");

    /// <summary>The number of <c>messages.clear</c> entries in the command log, read with
    /// <c>commands.log</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The count.</returns>
    private static async Task<int> _ClearEntriesAsync(UiSample sample)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        return log.RootElement.GetProperty("entries").EnumerateArray().Count(static entry => entry.GetProperty("name").GetString()
            == "messages.clear");
    }

    /// <summary>Deletes every message one by one with <c>messages.delete</c>, so the command log holds no
    /// <c>messages.clear</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    private static async Task _DeleteAllAsync(UiSample sample)
    {
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "messages.list", "{\"pageSize\":1000}"));
        foreach (JsonElement entry in list.RootElement.GetProperty("entries").EnumerateArray())
        {
            _ = await Shells.RunAsync(sample, "messages.delete", Invariant($"{{\"id\":{entry.GetProperty("id").GetInt64()}}}"));
        }
    }

    /// <summary>Starts the sample, waits until its plugin's start ended, removes every message without
    /// <c>messages.clear</c>, and emits
    /// the three messages <c>m 1</c> to <c>m 3</c>.</summary>
    /// <returns>The sample.</returns>
    private static async Task<UiSample> _StartWithThreeMessagesAsync()
    {
        UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        await _DeleteAllAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"m\",\"count\":3,\"distinct\":true}");
        return sample;
    }

    #endregion

    #region Two presses on Messages and Jobs

    [Test, Property("Card", "TEST-UI-ARMED-CLEAR")]
    public async Task TwoPressesClearMessagesAndTheEndedJobsWithoutAPopup()
    {
        await using UiSample sample = await _StartWithThreeMessagesAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await ListPageJourneys.CountAsync(Page, 3);
        int clearsBefore = await _ClearEntriesAsync(sample);

        // The first press of Clear all: no popup, the dangerous state, the armed tooltip, Cancel beside it; nothing
        // cleared yet.
        ILocator clear = Page.Locator("[data-tool=messages-clear]");
        await clear.ClickAsync();
        await Assertions.Expect(clear).ToHaveAttributeAsync("aria-pressed", "true");
        int popupsAfterArm = await _Popups(Page).CountAsync();
        bool danger = await clear.EvaluateAsync<bool>(_DangerScript);
        string? armedTip = await clear.GetAttributeAsync("data-tip");
        await Assertions.Expect(Page.Locator("[data-tool=messages-clear-cancel]")).ToBeVisibleAsync();
        await ListPageJourneys.CountAsync(Page, 3);

        // The second press empties the list and adds one messages.clear entry to the command log.
        await clear.ClickAsync();
        await ListPageJourneys.CountAsync(Page, 0);
        int clearsAfter = await _ClearEntriesAsync(sample);

        // Jobs: one ended and one running job; two presses of Clear ended remove the ended one and keep the running
        // one.
        using (JsonDocument cleared = await sample.PostCommandAsync("jobs.clearEnded", "{}", "confirm=true"))
        {
            UiSample.ThrowUnlessOk(cleared);
        }

        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":1,\"stepMilliseconds\":1}");
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":0,\"stepMilliseconds\":50}");
        await ListPageJourneys.OpenAsync(Page, sample, "jobs");
        await ListPageJourneys.CountAsync(Page, 2);
        await Assertions.Expect(_InState(Page, "completed")).ToHaveCountAsync(1);
        ILocator clearEnded = Page.Locator("[data-tool=jobs-clear-ended]");
        await clearEnded.ClickAsync();
        await Assertions.Expect(clearEnded).ToHaveAttributeAsync("aria-pressed", "true");
        int jobPopupsAfterArm = await _Popups(Page).CountAsync();
        await ListPageJourneys.CountAsync(Page, 2);
        await clearEnded.ClickAsync();
        await ListPageJourneys.CountAsync(Page, 1);
        int running = await _InState(Page, "running").CountAsync();

        await Assert.That(popupsAfterArm).IsEqualTo(0);
        await Assert.That(danger).IsTrue().Because("the armed Clear all is pressed, destructive, and in the danger fill");
        await Assert.That(armedTip).IsEqualTo(_ArmedTip);
        await Assert.That(clearsAfter - clearsBefore).IsEqualTo(1);
        await Assert.That(jobPopupsAfterArm).IsEqualTo(0);
        await Assert.That(running).IsEqualTo(1);
    }

    #endregion

    #region Cancel, leaving the page, empty list

    [Test, Property("Card", "TEST-UI-ARMED-CLEAR-CANCEL")]
    public async Task CancelLeavingThePageAndAnEmptyListDisarmWithoutAClear()
    {
        await using UiSample sample = await _StartWithThreeMessagesAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await ListPageJourneys.CountAsync(Page, 3);
        ILocator clear = Page.Locator("[data-tool=messages-clear]");

        // Armed, then Cancel: disarmed, all three remain.
        await clear.ClickAsync();
        await Assertions.Expect(clear).ToHaveAttributeAsync("aria-pressed", "true");
        await Page.Locator("[data-tool=messages-clear-cancel]").ClickAsync();
        await Assertions.Expect(clear).Not.ToHaveAttributeAsync("aria-pressed", "true");
        await ListPageJourneys.CountAsync(Page, 3);

        // Armed again, Jobs opened, Messages again: disarmed; one press only arms it.
        await clear.ClickAsync();
        await Assertions.Expect(clear).ToHaveAttributeAsync("aria-pressed", "true");
        await Shells.OpenFromRailAsync(Page, "jobs");
        await Shells.OpenFromRailAsync(Page, "messages");
        await ListPageJourneys.CountAsync(Page, 3);
        string? pressedOnReturn = await clear.GetAttributeAsync("aria-pressed");
        await clear.ClickAsync();
        await Assertions.Expect(clear).ToHaveAttributeAsync("aria-pressed", "true");
        await ListPageJourneys.CountAsync(Page, 3);

        // The list emptied one message at a time: Clear all is disabled with its reason.
        await _DeleteAllAsync(sample);
        await ListPageJourneys.CountAsync(Page, 0);
        await Assertions.Expect(clear).ToHaveAttributeAsync("aria-disabled", "true");
        string? emptyTip = await clear.GetAttributeAsync("data-tip");
        string? pressedWhenEmpty = await clear.GetAttributeAsync("aria-pressed");
        int clears = await _ClearEntriesAsync(sample);

        await Assert.That(pressedOnReturn).IsNotEqualTo("true");
        await Assert.That(emptyTip).IsEqualTo(_NoMessages);
        await Assert.That(pressedWhenEmpty).IsNotEqualTo("true");
        await Assert.That(clears).IsEqualTo(0);
    }

    #endregion
}
