// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The Jobs page as an entry list: one entry per job with its state word and tone, <c>kind · name</c>, the
/// instance badge, a
/// bar with its percent or a pulse with <c>no total</c>, the status text or failure reason, the duration, and Cancel
/// and Remove in the
/// entry's menu; the hint line, the order (pending and running first, then ended newest first), the details of a failed
/// job, the empty
/// sentence, and the count of running jobs on the rail entry.</summary>
/// <remarks>
/// Host effect: Contained. Each test runs the sample in the test process and drives headless Edge. Sync: the hooks of
/// Components/Pages/JobsPage.razor (jobs-page, jobs-hint, data-tool jobs-clear-ended), of Lists/EntryList.razor
/// (ni-entry, data-tone,
/// ni-entry-stripe, ni-entry-state, ni-entry-title, ni-entry-detail, ni-entry-fact, ni-entry-empty,
/// data-test=entry-progress with its
/// progress element or the BusyPulse's ni-pulse and ni-entry-progress-text), the entry's menu
/// (<see cref="ListPageJourneys"/>), of
/// Components/Shared/InstanceBadge (instance-badge), of Components/Shared/DetailsPanel.razor (details-panel,
/// dd[data-field]), the
/// agent test plugin's <c>test.job.make</c>, and the texts of BaseTexts named at each constant.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and running jobs.
public sealed class JobsPageTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The hint line above the list, in English. Sync: <c>BaseTexts.JobsHint</c>.</summary>
    private const string _HintText = "Running first, then ended newest first · progress every quarter second";

    /// <summary>The empty sentence, in English. Sync: <c>BaseTexts.JobsEmpty</c>.</summary>
    private const string _EmptyText = "No jobs. Started jobs appear here; the Jobs entry of the page rail counts the running ones.";

    /// <summary>The reason of a disabled Clear ended, in English. Sync: <c>BaseTexts.NoEndedJobs</c>.</summary>
    private const string _NoEndedJobs = "No ended jobs";

    /// <summary>The tooltip of an entry's Cancel, in English. Sync: <c>BaseTexts.JobCancelTip</c>.</summary>
    private const string _CancelTip = "Cancel this job; its partial result is dropped";

    /// <summary>The reason of a disabled Cancel, in English. Sync: <c>BaseTexts.JobEnded</c>.</summary>
    private const string _JobEnded = "The job has ended";

    /// <summary>The reason of a disabled Remove, in English. Sync: <c>BaseTexts.JobStillRunning</c>.</summary>
    private const string _StillRunning = "The job is still running";

    /// <summary>The progress text of a job without a total, in English. Sync: <c>BaseTexts.NoTotal</c>.</summary>
    private const string _NoTotal = "no total";

    /// <summary>
    /// The tooltip of the progress text of a job without a total, in English. Sync: <c>BaseTexts.NoTotalTip</c>.
    /// </summary>
    private const string _NoTotalTip = "The job does not know how much is left";

    /// <summary>
    /// The description every job of <c>test.job.make</c> carries. Sync: AgentTestPlugin <c>_MakeJobAsync</c>.
    /// </summary>
    private const string _MadeDescription = "Settles in the state the test asked for.";

    /// <summary>
    /// The owner every job of <c>test.job.make</c> carries. Sync: AgentTestPlugin <c>_MakeJobAsync</c>.
    /// </summary>
    private const string _MadeOwner = "Agent test plugin";

    /// <summary>The gate that holds the pending job of the state test.</summary>
    private const string _PendingGate = "jobs-page-pending";

    /// <summary>A time in the display format, at the start of a text.</summary>
    private static readonly Regex _Time = new("^\\d{4}-\\d\\d-\\d\\d \\d\\d:\\d\\d:\\d\\d");

    /// <summary>The parts of one entry row, separated by <c>|</c>: tone, state word, title, detail, and whether the
    /// stripe and the state
    /// word have the tone's color; <c>no entry</c> for a row without entry. The colors are computed from the tokens on
    /// a probe, so a
    /// theme value change keeps the test valid. Sync: the tone tokens of EntryTone (Lists/EntryView.cs).</summary>
    private const string _PartsScript = """
        (row) => {
          const color = (token) => {
            const probe = document.createElement('div');
            probe.style.color = `var(${token})`;
            document.body.append(probe);
            const value = getComputedStyle(probe).color;
            probe.remove();
            return value;
          };
          const tokens = { info: '--accent-text', idle: '--muted', running: '--busy', done: '--ok-line', warning: '--busy', failed: '--bad-line' };
          const entry = row.querySelector('.ni-entry');
          if (!entry) {
            return 'no entry';
          }

          const text = (selector) => entry.querySelector(selector)?.textContent.trim() ?? '';
          const tone = color(tokens[entry.dataset.tone] ?? '--none');
          const stripe = getComputedStyle(entry.querySelector('.ni-entry-stripe')).borderLeftColor;
          const word = entry.querySelector('.ni-entry-state');
          return [entry.dataset.tone, text('.ni-entry-state'), text('.ni-entry-title'), text('.ni-entry-detail'),
            stripe === tone && word !== null && getComputedStyle(word).color === tone].join('|');
        }
        """;

    /// <summary>The ready rows of the list.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Rows(IPage page) => page.Locator(".ni-list-row[data-state='ready']");

    /// <summary>The ready row whose entry title is exactly <paramref name="title"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="title">The entry title, <c>kind · name</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Entry(IPage page, string title) =>
        _Rows(page).Filter(new() { Has = page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^" + Regex.Escape(title)
            + "$") }) });

    /// <summary>The ready row at a list position.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="index">The position from 0.</param>
    /// <returns>The locator.</returns>
    private static ILocator _At(IPage page, int index) => page.Locator(Invariant($".ni-list-row[data-index='{index}'][data-state='ready']"));

    /// <summary>The value of one field in the details panel.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="field">The field id, for example <c>failure</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Field(IPage page, string field) => page.Locator(Invariant($"[data-test=details-panel] dd[data-field={field}]"));

    /// <summary>The parts of one entry row (<see cref="_PartsScript"/>), split.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The parts.</returns>
    private static async Task<string[]> _PartsAsync(ILocator row) => (await row.EvaluateAsync<string>(_PartsScript))
        .Split('|');

    /// <summary>Hovers an element and returns the text of the shared tooltip once it shows.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="target">The element.</param>
    /// <returns>The tooltip text.</returns>
    private static async Task<string> _TipAsync(IPage page, ILocator target)
    {
        await page.Mouse.MoveAsync(0, 0);
        await target.HoverAsync();
        ILocator tip = page.Locator("#ni-tip");
        await Assertions.Expect(tip).ToBeVisibleAsync();
        return await tip.InnerTextAsync();
    }

    /// <summary>Starts the sample and waits until its plugin's warm-up job ended, then removes the ended jobs, so a
    /// test sees only its
    /// own jobs.</summary>
    /// <param name="arguments">More arguments of the start.</param>
    /// <returns>The sample.</returns>
    private static async Task<UiSample> _StartWithoutJobsAsync(params string[] arguments)
    {
        UiSample sample = await Shells.StartAcceptedAsync(arguments);
        await Shells.WaitSamplePluginStartedAsync(sample);
        using JsonDocument cleared = await sample.PostCommandAsync("jobs.clearEnded", "{}", "confirm=true");
        UiSample.ThrowUnlessOk(cleared);
        return sample;
    }

    /// <summary>Runs <c>test.job.make</c> for one job.</summary>
    /// <param name="sample">The sample with the agent test plugin.</param>
    /// <param name="name">The job name.</param>
    /// <param name="state">The settled state, for example <c>failed:disk full</c>.</param>
    /// <param name="gate">The gate of a pending job, or null.</param>
    /// <returns>A task.</returns>
    private static async Task _MakeAsync(UiSample sample, string name, string state, string? gate = null) =>
        _ = await Shells.RunAsync(sample, "test.job.make", JsonSerializer.Serialize(new { name, state, gate }));

    #endregion

    #region Running job, Cancel, Remove, rail count

    [Test, Property("Card", "TEST-JOBS-PAGE")]
    public async Task RunningJobEntryCancelRemoveAndRailCount()
    {
        await using UiSample sample = await _StartWithoutJobsAsync();
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":1,\"stepMilliseconds\":1}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // The demo job for counter 1 from the Counter page: the rail counts it.
        await Page.Locator("[data-test=start-counting]").ClickAsync();
        ILocator railCount = Shells.Entry(Page, "jobs").Locator(".ni-badge-count");
        await Assertions.Expect(railCount).ToHaveTextAsync("1");
        await Shells.OpenFromRailAsync(Page, "jobs");
        await Page.Locator("[data-test=jobs-page]").WaitForAsync();
        await ListPageJourneys.CountAsync(Page, 2);

        // The running job first, as an entry with its parts; the ended job follows.
        ILocator running = _At(Page, 0);
        await Assertions.Expect(running.Locator(".ni-entry")).ToHaveAttributeAsync("data-tone", "running");
        string[] runningParts = await _PartsAsync(running);
        await Assertions.Expect(running.Locator("[data-test=instance-badge]")).ToHaveTextAsync("1 Front door");
        ILocator bar = running.Locator("[data-test=entry-progress] progress");
        await Assertions.Expect(bar).ToBeVisibleAsync();
        string percentText = (await running.Locator(".ni-entry-progress-text").InnerTextAsync()).Trim();
        int before = int.Parse((await bar.GetAttributeAsync("value"))!, CultureInfo
            .InvariantCulture); // Non-null: a shown bar has a value.
        _ = await Page.WaitForFunctionAsync(
            "(before) => Number(document.querySelector(\".ni-list-row[data-index='0'] [data-test=entry-progress] progress\")?.getAttribute('value')) > before",
            before);
        string duration = (await running.Locator(".ni-entry-fact").First.InnerTextAsync()).Trim();
        string[] endedParts = await _PartsAsync(_At(Page, 1));

        // The head: the hint line and Clear ended.
        await Assertions.Expect(Page.Locator("[data-test=jobs-hint]")).ToHaveTextAsync(_HintText);
        await Assertions.Expect(Page.Locator("[data-tool=jobs-clear-ended]")).ToBeVisibleAsync();

        // Cancel in the entry's menu: its tooltip, then the entry is cancelled, the rail count goes, Cancel is disabled
        // with its reason.
        ILocator demo = _Entry(Page, "sample.count · Count to 100");
        await ListPageJourneys.OpenMenuAsync(demo);
        string cancelTip = await _TipAsync(Page, ListPageJourneys.MenuItem(Page, "Cancel"));
        await ListPageJourneys.MenuItem(Page, "Cancel").ClickAsync();
        await Assertions.Expect(demo.Locator(".ni-entry-state")).ToHaveTextAsync("cancelled");
        await Assertions.Expect(railCount).ToHaveCountAsync(0);
        await ListPageJourneys.OpenMenuAsync(demo);
        ILocator cancel = ListPageJourneys.MenuItem(Page, "Cancel");
        await Assertions.Expect(cancel).ToHaveAttributeAsync("aria-disabled", "true");
        string? cancelReason = await cancel.GetAttributeAsync("data-tip");

        // Remove in the entry's menu removes it.
        await ListPageJourneys.MenuItem(Page, "Remove").ClickAsync();
        await Assertions.Expect(demo).ToHaveCountAsync(0);

        await Assert.That(runningParts.Length).IsEqualTo(5).Because(string.Join('|', runningParts));
        await Assert.That(runningParts[..3]).IsEquivalentTo(["running", "running", "sample.count · Count to 100"], CollectionOrdering.Matching);
        await Assert.That(runningParts[3]).IsNotEmpty().Because("the status text of the running job");
        await Assert.That(runningParts[4]).IsEqualTo("true").Because("stripe and state word in the running color");
        await Assert.That(Regex.IsMatch(percentText, "^\\d{1,3} %$")).IsTrue().Because(percentText);
        await Assert.That(duration).IsNotEmpty();
        await Assert.That(endedParts.Length).IsEqualTo(5).Because(string.Join('|', endedParts));
        await Assert.That(endedParts[1..3]).IsEquivalentTo(["completed", "sample.count · Count to 1"], CollectionOrdering.Matching);
        await Assert.That(cancelTip).IsEqualTo(_CancelTip);
        await Assert.That(cancelReason).IsEqualTo(_JobEnded);
    }

    #endregion

    #region Order, pulse, 100 %, failure reason, disabled Remove

    [Test, Property("Card", "TEST-JOBS-PAGE-STATES")]
    public async Task StatesShowInOrderWithPulseFullBarFailureReasonAndDisabledRemove()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await _StartWithoutJobsAsync("--set", plugins.Set);
        try
        {
            // Two ended jobs (the cancelled one ends later), then the pending and the two running jobs in creation
            // order.
            await _MakeAsync(sample, "Copy logs", "failed:disk full");
            await _MakeAsync(sample, "Old import", "cancelled");
            await _MakeAsync(sample, "Waiting copy", "pending", _PendingGate);
            await _MakeAsync(sample, "Live capture", "running-no-total");
            await _MakeAsync(sample, "Final pass", "percent:100");
            await Page.SetViewportSizeAsync(1920, 1080);
            await ListPageJourneys.OpenAsync(Page, sample, "jobs");
            await ListPageJourneys.CountAsync(Page, 5);
            await Assertions.Expect(_At(Page, 4).Locator(".ni-entry")).ToHaveCountAsync(1);

            // The order of the titles.
            List<string> titles = [];
            for (int index = 0; index < 5; index++)
            {
                titles.Add((await _At(Page, index).Locator(".ni-entry-title").InnerTextAsync()).Trim());
            }

            // The job without a total: a pulse and no total with its tooltip; with reduced motion the pulse stands
            // still.
            ILocator live = _Entry(Page, "test.job · Live capture");
            ILocator pulse = live.Locator("[data-test=entry-progress] .ni-pulse");
            await Assertions.Expect(pulse).ToBeVisibleAsync();
            ILocator noTotal = live.Locator(".ni-entry-progress-text");
            string noTotalText = (await noTotal.InnerTextAsync()).Trim();
            string noTotalTip = await _TipAsync(Page, noTotal);
            await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
            int stillAnimations = await pulse.EvaluateAsync<int>("(p) => p.getAnimations({ subtree: true }).length");
            await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.NoPreference });

            // The job at 100 %: the full bar and its text uncut.
            ILocator full = _Entry(Page, "test.job · Final pass");
            ILocator fullText = full.Locator(".ni-entry-progress-text");
            await Assertions.Expect(fullText).ToHaveTextAsync("100 %");
            bool fullUncut = await fullText.EvaluateAsync<bool>("(t) => t.scrollWidth <= t.clientWidth");
            string? fullValue = await full.Locator("[data-test=entry-progress] progress").GetAttributeAsync("value");

            // The failed job: its state word and the reason as its status text.
            string[] failed = await _PartsAsync(_Entry(Page, "test.job · Copy logs"));

            // Remove in the entry's menu is disabled with its reason on the pending and running jobs.
            List<string> removes = [];
            foreach (string title in (string[])["test.job · Waiting copy", "test.job · Live capture", "test.job · Final pass"])
            {
                await ListPageJourneys.OpenMenuAsync(_Entry(Page, title));
                ILocator remove = ListPageJourneys.MenuItem(Page, "Remove");
                string? disabled = await remove.GetAttributeAsync("aria-disabled");
                string? reason = await remove.GetAttributeAsync("data-tip");
                removes.Add(Invariant($"{title}: {disabled} {reason}"));
                await Page.Keyboard.PressAsync("Escape");
                await Assertions.Expect(ListPageJourneys.Menu(Page)).ToHaveCountAsync(0);
            }

            await Assert.That(titles).IsEquivalentTo(["test.job · Waiting copy", "test.job · Live capture", "test.job · Final pass",
                "test.job · Old import", "test.job · Copy logs"], CollectionOrdering.Matching);
            await Assert.That(noTotalText).IsEqualTo(_NoTotal);
            await Assert.That(noTotalTip).IsEqualTo(_NoTotalTip);
            await Assert.That(stillAnimations).IsEqualTo(0);
            await Assert.That(fullUncut).IsTrue();
            await Assert.That(fullValue).IsEqualTo("100");
            await Assert.That(failed.Length).IsEqualTo(5).Because(string.Join('|', failed));
            await Assert.That(failed[1]).IsEqualTo("failed");
            await Assert.That(failed[3]).Contains("disk full");
            await Assert.That(removes).IsEquivalentTo([
                Invariant($"test.job · Waiting copy: true {_StillRunning}"),
                Invariant($"test.job · Live capture: true {_StillRunning}"),
                Invariant($"test.job · Final pass: true {_StillRunning}")], CollectionOrdering.Matching);
        }
        finally
        {
            // The held pending job's thread leaves before the sample stops.
            using JsonDocument opened = await sample.PostCommandAsync("test.gate.open", Invariant($"{{\"gate\":\"{_PendingGate}\"}}"));
        }
    }

    #endregion

    #region Details of a failed job

    [Test, Property("Card", "TEST-JOBS-PAGE-DETAILS")]
    public async Task DetailsOfTheFailedJobShowEveryFieldAndTheFullReason()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await _StartWithoutJobsAsync("--set", plugins.Set);
        // The failure reason reads "IOException: {reason}" (AgentTestPlugin _FailWith): 2,000 characters in all, the
        // default of
        // jobs.textLength, so the panel shows it complete.
        string reason = "disk full: " + new string('x', 1_976);
        await _MakeAsync(sample, "Copy logs", "failed:" + reason);
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "jobs");

        // The details panel of the failed job.
        ILocator failed = _Entry(Page, "test.job · Copy logs");
        await Assertions.Expect(failed).ToHaveCountAsync(1);
        await failed.ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(_Field(Page, "description")).ToHaveTextAsync(_MadeDescription);
        await Assertions.Expect(_Field(Page, "owner")).ToHaveTextAsync(_MadeOwner);
        await Assertions.Expect(_Field(Page, "created")).ToHaveTextAsync(_Time);
        await Assertions.Expect(_Field(Page, "started")).ToHaveTextAsync(_Time);
        await Assertions.Expect(_Field(Page, "ended")).ToHaveTextAsync(_Time);
        await Assertions.Expect(_Field(Page, "count")).ToHaveTextAsync(new Regex("\\d"));
        await Assertions.Expect(_Field(Page, "rate")).ToHaveTextAsync(new Regex("\\S"));
        string shownReason = await _Field(Page, "failure").InnerTextAsync();

        await Assert.That(("IOException: " + reason).Length).IsEqualTo(2_000);
        await Assert.That(shownReason).Contains(reason);
    }

    #endregion

    #region Empty page

    [Test, Property("Card", "TEST-JOBS-PAGE-EMPTY")]
    public async Task WithoutJobsTheSentenceShowsAndClearEndedIsDisabledWithItsReason()
    {
        await using UiSample sample = await _StartWithoutJobsAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "jobs");
        await ListPageJourneys.CountAsync(Page, 0);

        // The sentence, and Clear ended disabled with the reason as its tooltip.
        await Assertions.Expect(Page.Locator(".ni-entry-empty")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator(".ni-entry-empty")).ToHaveTextAsync(_EmptyText);
        ILocator clear = Page.Locator("[data-tool=jobs-clear-ended]");
        await Assertions.Expect(clear).ToHaveAttributeAsync("aria-disabled", "true");
        string? clearTip = await clear.GetAttributeAsync("data-tip");

        await Assert.That(clearTip).IsEqualTo(_NoEndedJobs);
    }

    #endregion
}
