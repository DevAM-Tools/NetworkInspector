// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>A job that floods its status with 1,000,000 characters while the Jobs page is open: the page refreshes at
/// most ten
/// times a second and keeps answering clicks, the entry shows the start of the text on one line, the details show 2,000
/// characters
/// and the mark, and the job finishes its reports in time.</summary>
/// <remarks>Host effect: Contained. The sample runs in the test process and headless Edge draws it; the flood job keeps
/// one thread
/// of the test process busy for two seconds (Slow by design). Not in parallel: the test measures the input time.
/// Sync: the hooks of
/// Lists/EntryList.razor (ni-entry-title, ni-entry-detail), of Components/Shared/DetailsPanel.razor (dd[data-field]),
/// the agent test
/// plugin's <c>test.job.flood</c> and <c>test.job.make</c>, and <c>BaseTexts.JobTextShortened</c>.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and two seconds of load on one thread.
[NotInParallel]
public sealed class JobsTextBoundTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The longest time a click may take to select an entry: the input time of REQ-LIST-FLUID, in
    /// milliseconds.</summary>
    private const double _InputMs = 200;

    /// <summary>The mark of a status of 1,000,000 characters at the default <c>jobs.textLength</c>, in English. Sync:
    /// <c>BaseTexts.JobTextShortened</c>.</summary>
    private static readonly string _Mark = Invariant(
        $"shortened · {NetworkInspector.BaseApp.Core.Texts.DisplayFormat.Count(2_000)} of "
        + $"{NetworkInspector.BaseApp.Core.Texts.DisplayFormat.Count(1_000_000)} characters kept · jobs.textLength");

    /// <summary>Counts every change of the second line of the entry titled <c>test.job · Flood</c> and records when a
    /// press on the entry
    /// titled <c>test.job · Other</c> began and when that entry's row became selected, on
    /// <c>window.__niFlood</c>.</summary>
    private const string _ProbeScript = """
        () => {
          const state = { changes: 0, started: performance.now(), down: 0, selected: 0 };
          window.__niFlood = state;
          const rowOf = (title) => [...document.querySelectorAll('.ni-list-row')].find((row) =>
            row.querySelector('.ni-entry-title')?.textContent === title);
          new MutationObserver((records) => {
            for (const record of records) {
              const node = record.target.nodeType === Node.ELEMENT_NODE ? record.target : record.target.parentElement;
              const row = node?.closest('.ni-list-row');
              if (record.type === 'attributes' && record.attributeName === 'aria-selected' && row
                && row.getAttribute('aria-selected') === 'true' && row.querySelector('.ni-entry-title')?.textContent === 'test.job · Other'
                && state.selected === 0) {
                state.selected = performance.now();
              }

              if (record.type !== 'attributes' && node?.closest('.ni-entry-detail')
                && row?.querySelector('.ni-entry-title')?.textContent === 'test.job · Flood') {
                state.changes++;
              }
            }
          }).observe(document.querySelector('.ni-list'), { subtree: true, childList: true, characterData: true, attributes: true,
            attributeFilter: ['aria-selected'] });
          document.addEventListener('pointerdown', (event) => {
            if (event.target.closest('.ni-list-row') === rowOf('test.job · Other') && state.down === 0) {
              state.down = performance.now();
            }
          }, true);
        }
        """;

    /// <summary>The ready row whose entry title is exactly <paramref name="title"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="title">The entry title.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Entry(IPage page, string title) =>
        page.Locator(".ni-list-row[data-state='ready']").Filter(new()
        {
            Has = page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^" + Regex.Escape(title) + "$") }),
        });

    /// <summary>Reads a job as an agent does.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="id">The job id.</param>
    /// <returns>The state and the count of the job.</returns>
    private static async Task<(string State, long Count)> _ReadAsync(UiSample sample, long id)
    {
        using JsonDocument job = JsonDocument.Parse(await Shells.RunAsync(sample, "jobs.read", Invariant($"{{\"id\":{id}}}")));
        return (job.RootElement.GetProperty("state").GetString() ?? string.Empty, job.RootElement.GetProperty("count")
            .GetInt64());
    }

    /// <summary>Waits until a job ended, at most <paramref name="budget"/>.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="id">The job id.</param>
    /// <param name="budget">The longest wait.</param>
    /// <returns>The state and the count at the end, and how long the wait took.</returns>
    private static async Task<(string State, long Count, TimeSpan Took)> _EndedAsync(UiSample sample, long id,
        TimeSpan budget)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (true)
        {
            (string state, long count) = await _ReadAsync(sample, id);
            if (state is not ("running" or "pending") || watch.Elapsed > budget)
            {
                return (state, count, watch.Elapsed);
            }
        }
    }

    #endregion

    #region Flood

    [Test, Property("Card", "TEST-JOBS-TEXT-FLOOD")]
    public async Task AFloodOfAMillionCharactersKeepsThePageAnsweringAndShowsTheBoundedText()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "test.job.make", JsonSerializer.Serialize(new { name = "Other", state = "percent:10" }));
        await Page.SetViewportSizeAsync(1280, 900);
        await ListPageJourneys.OpenAsync(Page, sample, "jobs");
        await Assertions.Expect(_Entry(Page, "test.job · Other")).ToHaveCountAsync(1);
        await Page.EvaluateAsync(_ProbeScript);

        // The flood: a status of 1,000,000 characters as fast as the job can for two seconds.
        using JsonDocument started = JsonDocument.Parse(await Shells.RunAsync(sample, "test.job.flood",
            JsonSerializer.Serialize(new { name = "Flood", characters = 1_000_000, seconds = 2 })));
        long flood = started.RootElement.GetProperty("job").GetInt64();
        ILocator floodRow = _Entry(Page, "test.job · Flood");
        await Assertions.Expect(floodRow.Locator(".ni-entry-detail")).Not.ToBeEmptyAsync();

        // While it floods, a click on the other entry selects it within the input time.
        await _Entry(Page, "test.job · Other").ClickAsync();
        await Assertions.Expect(_Entry(Page, "test.job · Other")).ToHaveAttributeAsync("aria-selected", "true");
        string line = await floodRow.Locator(".ni-entry-detail").TextContentAsync() ?? string.Empty;
        bool oneLine = await floodRow.Locator(".ni-entry-detail").EvaluateAsync<bool>(
            "(detail) => detail.getBoundingClientRect().height <= parseFloat(getComputedStyle(detail).lineHeight) * 1.5");

        // The job ends within its budget; the page's refreshes over the flood are counted.
        (string floodState, long floodReports, TimeSpan _) = await _EndedAsync(sample, flood, TimeSpan.FromSeconds(10));
        double[] probe = await Page.EvaluateAsync<double[]>(
            "() => { const s = window.__niFlood; return [s.changes, (performance.now() - s.started) / 1000, s.down, s.selected]; }");

        // The details of the flooded job: 2,000 characters after the mark.
        await floodRow.ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        ILocator status = Page.Locator("[data-test=details-panel] dd[data-field=status]");
        await Assertions.Expect(status).ToContainTextAsync(_Mark);
        string shown = await status.Locator("pre").First.TextContentAsync() ?? string.Empty;
        string[] parts = shown.Split('\n', 2);

        // A fixed number of reports finishes within its time budget while the page is open.
        using JsonDocument counted = JsonDocument.Parse(await Shells.RunAsync(sample, "test.job.flood",
            JsonSerializer.Serialize(new { name = "Counted", characters = 1_000_000, seconds = 10, count = 1_000 })));
        (string countedState, long countedReports, TimeSpan countedTook) =
            await _EndedAsync(sample, counted.RootElement.GetProperty("job").GetInt64(), TimeSpan.FromSeconds(10));

        await Assert.That(probe[3] - probe[2]).IsLessThanOrEqualTo(_InputMs).Because(Invariant(
            $"press at {probe[2]}, selected at {probe[3]}"));
        await Assert.That(probe[2]).IsGreaterThan(0).Because("the press on the other entry was seen");
        await Assert.That(probe[0]).IsLessThanOrEqualTo((probe[1] * 10) + 2).Because(Invariant(
            $"{probe[0]} changes in {probe[1]:F1} s"));
        await Assert.That(line.Length).IsLessThanOrEqualTo(2_000);
        await Assert.That(Regex.IsMatch(line, "^[AB]+$")).IsTrue().Because("the start of the flooded status: " + line[..Math.Min(40, line.Length)]);
        await Assert.That(oneLine).IsTrue();
        await Assert.That(floodState).IsEqualTo("completed");
        await Assert.That(floodReports).IsGreaterThan(0);
        await Assert.That(parts[0]).IsEqualTo(_Mark);
        await Assert.That(parts.Length == 2 ? parts[1].Length : 0).IsEqualTo(2_000);
        await Assert.That(countedState).IsEqualTo("completed");
        await Assert.That(countedReports).IsEqualTo(1_000);
        await Assert.That(countedTook).IsLessThan(TimeSpan.FromSeconds(10));
    }

    #endregion
}
