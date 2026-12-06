// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>The entry list on the sample's Gallery: 100,000 entries with a state stripe and word, two lines, facts, and
/// tools; an
/// entry that expands in place and a tool that runs a command with the entry as its target; a card of at most three
/// lines where
/// the list is narrow, decided by the list's own width; the empty list and lists of one and two entries.</summary>
/// <remarks>
/// Contained: an in-process sample and headless Edge. Sync: the class names of
/// NetworkInspector.BaseApp/Lists/EntryList.razor
/// (ni-entry, ni-entry-state, ni-entry-title, ni-entry-detail, ni-entry-facts, ni-entry-more, ni-entry-empty,
/// data-tone,
/// data-test=entry-expand) and the data-test hooks of the sample's GalleryPage.razor (entry-list-card, entry-list-wide,
/// entry-list-narrow, entry-list-size, entry-expanded).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample per test.
public sealed class EntryListTests : JourneyTest
{
    #region Hooks

    /// <summary>The Gallery's entry list in the card's full width.</summary>
    private const string _Wide = "[data-test=entry-list-card] [data-test=entry-list-wide]";

    /// <summary>The Gallery's entry list in the card's 300 px wide box.</summary>
    private const string _Narrow = "[data-test=entry-list-card] [data-test=entry-list-narrow]";

    /// <summary>The tolerance of a measured length in CSS px (sub-pixel layout).</summary>
    private const double _Tolerance = 0.5;

    /// <summary>
    /// The empty text of the Gallery's entry list, in English. Sync: <c>SampleTexts.EntriesEmpty</c>.
    /// </summary>
    private const string _EmptyText = "No entries. Choose one, two, or all entries above.";

    /// <summary>
    /// The tooltip of the Restart tool of the first entry, in English. Sync: <c>SampleTexts.EntryRestartTip</c>.
    /// </summary>
    private const string _RestartTip = "Restart this entry: runs sample.entry.restart with the entry as its target";

    /// <summary>One line per ready entry of a list: index, tone, state word, whether the stripe has the tone's color,
    /// the stripe
    /// color, title, detail, whether the detail is muted, the fact count, the tool count, and the tool tooltips,
    /// separated by
    /// <c>|</c>. The colors of the tones are computed from the tokens on a probe, so a theme value change keeps the
    /// test valid.</summary>
    private const string _PartsScript = """
        (rows) => {
          const color = (token) => {
            const probe = document.createElement('div');
            probe.style.color = `var(${token})`;
            document.body.append(probe);
            const value = getComputedStyle(probe).color;
            probe.remove();
            return value;
          };
          const tokens = { running: '--busy', done: '--ok-line', failed: '--bad-line' };
          return rows.map((row) => {
            const entry = row.querySelector('.ni-entry');
            if (!entry) {
              return row.dataset.index + '|no entry';
            }

            const stripe = getComputedStyle(entry.querySelector('.ni-entry-stripe')).borderLeftColor;
            const detail = entry.querySelector('.ni-entry-detail');
            const tools = [...entry.querySelectorAll('.ni-tool-row [data-tool]')];
            return [row.dataset.index, entry.dataset.tone, entry.querySelector('.ni-entry-state')?.textContent.trim() ?? '',
              stripe === color(tokens[entry.dataset.tone] ?? '--none'), stripe,
              entry.querySelector('.ni-entry-title')?.textContent.trim() ?? '', detail?.textContent.trim() ?? '',
              detail ? getComputedStyle(detail).color === color('--muted') : false,
              entry.querySelectorAll('.ni-entry-fact').length, tools.length,
              tools.map((tool) => tool.getAttribute('data-tip') ?? '').join(';')].join('|');
          });
        }
        """;

    /// <summary>One line per ready entry that lies fully inside its list's view: index, the number of lines its parts
    /// take
    /// (parts whose vertical centers lie within 6 px share a line), its height, how far it overflows sideways, whether
    /// the state
    /// word, the main line, and the tools (the tool row, or in a card the card's More, whose row menu holds the tools a
    /// card hides)
    /// show, and how far the facts' center lies below the main line's center, separated by <c>|</c>.</summary>
    private const string _CardScript = """
        (rows) => {
          const shows = (element) => element !== null && element.getBoundingClientRect().height > 0 && element.checkVisibility();
          const center = (element) => { const box = element.getBoundingClientRect(); return box.top + box.height / 2; };
          const list = rows.length > 0 ? rows[0].closest('.ni-list') : null;
          const view = list ? list.querySelector('.ni-list-viewport').getBoundingClientRect() : null;
          return rows.filter((row) => {
            const box = row.getBoundingClientRect();
            return box.top >= view.top - 0.5 && box.bottom <= view.bottom + 0.5;
          }).map((row) => {
            const entry = row.querySelector('.ni-entry');
            const parts = ['.ni-entry-state', '.ni-entry-title', '.ni-entry-detail', '.ni-entry-facts', '.ni-tool-row']
              .map((selector) => entry.querySelector(selector)).filter(shows);
            const lines = [];
            for (const part of parts) {
              const middle = center(part);
              if (!lines.some((line) => Math.abs(line - middle) < 6)) {
                lines.push(middle);
              }
            }

            const title = entry.querySelector('.ni-entry-title');
            const facts = entry.querySelector('.ni-entry-facts');
            return [row.dataset.index, lines.length, entry.getBoundingClientRect().height, entry.scrollWidth - entry.clientWidth,
              shows(entry.querySelector('.ni-entry-state')), shows(title),
              shows(entry.querySelector('.ni-tool-row')) || shows(entry.querySelector('[data-test=list-more]')),
              shows(facts) ? center(facts) - center(title) : -1].join('|');
          });
        }
        """;

    #endregion

    #region Entries, expansion, tools

    [Test, Property("Card", "TEST-UI-ENTRY-LIST")]
    public async Task EntriesShowTheirStateLinesFactsAndToolsAndTheLastOneExpandsAndRunsItsTool()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        ILocator list = await _OpenAsync(sample, _Wide);
        await Assertions.Expect(list).ToHaveAttributeAsync("data-count", "100000");
        await _SettledAsync(list);

        // The parts of the first entries: the states cycle running, done, failed; only the rows near the view are
        // rendered.
        int rendered = await list.Locator(".ni-list-row").CountAsync();
        string[] parts = await list.Locator(".ni-list-row[data-state=ready]").EvaluateAllAsync<string[]>(_PartsScript);
        await list.Locator(".ni-list-row[data-index='0'] [data-tool]").First.HoverAsync();
        await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync(_RestartTip);

        // The user scrolls to the last entry inside the list (End on the focused list selects it, as in the virtual
        // list).
        await list.FocusAsync();
        await Page.Keyboard.PressAsync("End");
        await _SettledAsync(list);
        ILocator last = _Row(list, 99_999);
        await Assertions.Expect(last).ToHaveAttributeAsync("aria-selected", "true");
        bool lastInView = await _InViewAsync(last);

        // The last entry expands in place; then the one before it, whose expanded part must stay above the last entry.
        await last.Locator("[data-test=entry-expand]").ClickAsync();
        await Assertions.Expect(last.Locator("[data-test=entry-expand]")).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(last.Locator("[data-test=entry-expanded]")).ToBeVisibleAsync();
        await _SettledAsync(list);
        ILocator beforeLast = _Row(list, 99_998);
        await beforeLast.Locator("[data-test=entry-expand]").ClickAsync();
        await Assertions.Expect(beforeLast.Locator("[data-test=entry-expanded]")).ToBeVisibleAsync();
        await _SettledAsync(list);
        double[] overlap = await beforeLast.EvaluateAsync<double[]>("""
            (row) => {
              const more = row.querySelector('.ni-entry-more').getBoundingClientRect();
              const lines = row.querySelector('.ni-entry-title').getBoundingClientRect();
              const next = row.nextElementSibling.getBoundingClientRect();
              return [more.top - lines.bottom, next.top - more.bottom, row.getBoundingClientRect().bottom - more.bottom];
            }
            """);

        // Its Restart tool runs the command with that entry as its target.
        await last.Locator("[data-tool=restart]").ClickAsync();
        JsonElement? run = await _LoggedAsync(sample, "sample.entry.restart");

        string[] first = [.. parts.Take(3)];
        await Assert.That(rendered).IsLessThan(200).Because("an entry list renders the rows of its view, not every entry");
        await Assert.That(first.Select(static line => string.Join('|', line.Split('|')[1..3])))
            .IsEquivalentTo(["running|running", "done|done", "failed|failed"], CollectionOrdering.Matching);
        await Assert.That(first.Select(static line => line.Split('|')[3])).IsEquivalentTo(["true", "true", "true"]).Because(string
            .Join('\n', first));
        await Assert.That(first.Select(static line => line.Split('|')[4]).Distinct().Count()).IsEqualTo(3).Because(string
            .Join('\n', first));
        await Assert.That(first.All(static line => line.Split('|')[5].Length > 0 && line.Split('|')[6].Length > 0))
            .IsTrue().Because(string.Join('\n', first));
        await Assert.That(first.Select(static line => string.Join('|', line.Split('|')[7..10])))
            .IsEquivalentTo(["true|2|2", "true|2|2", "true|2|2"]).Because(string.Join('\n', first));
        await Assert.That(first.All(static line => line.Split('|')[10].Split(';').All(static tip => tip.Length > 0)))
            .IsTrue();
        await Assert.That(lastInView).IsTrue().Because("the last entry shows inside the list's view after End");
        await Assert.That(overlap[0]).IsGreaterThanOrEqualTo(-_Tolerance).Because("the expanded part starts below the entry's lines");
        await Assert.That(overlap[1]).IsGreaterThanOrEqualTo(-_Tolerance).Because("the next entry starts below the expanded part");
        await Assert.That(overlap[2]).IsGreaterThanOrEqualTo(-_Tolerance).Because("the expanded part lies inside its row");
        await Assert.That(run).IsNotNull().Because("commands.log holds sample.entry.restart");
        await Assert.That(run!.Value.GetProperty("target").GetString()).IsEqualTo("entry:100000");
        await Assert.That(run.Value.GetProperty("origin").GetString()).IsEqualTo("ui");
    }

    #endregion

    #region Card form

    [Test, Property("Card", "TEST-UI-ENTRY-LIST-CARD")]
    public async Task EachEntryIsACardOfAtMostThreeLinesWhereTheListIsNarrow()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();

        // A phone window: the list in the card's full width is narrow.
        await Page.SetViewportSizeAsync(390, 844);
        ILocator phone = await _OpenAsync(sample, _Wide);
        await _SettledAsync(phone);
        string[] phoneCards = await phone.Locator(".ni-list-row[data-state=ready]").EvaluateAllAsync<string[]>(_CardScript);
        bool pageScrolls = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth");

        // A wide window: the list in the 300 px box is narrow, the list in the full width is not.
        await Page.SetViewportSizeAsync(1920, 1080);
        ILocator column = Page.Locator(_Narrow).Locator(".ni-list");
        await _SettledAsync(column);
        double columnWidth = await Page.Locator(_Narrow).EvaluateAsync<double>("e => e.getBoundingClientRect().width");
        string[] columnCards = await column.Locator(".ni-list-row[data-state=ready]").EvaluateAllAsync<string[]>(_CardScript);
        ILocator wide = Page.Locator(_Wide).Locator(".ni-list");
        await _SettledAsync(wide);
        string[] wideRows = await wide.Locator(".ni-list-row[data-state=ready]").EvaluateAllAsync<string[]>(_CardScript);

        await Assert.That(phoneCards).IsNotEmpty();
        await Assert.That(columnCards).IsNotEmpty();
        await Assert.That(columnWidth).IsEqualTo(300).Within(_Tolerance);
        await Assert.That(pageScrolls).IsFalse().Because("the page scrolls sideways at 390 px");
        foreach (string card in phoneCards.Select(static card => "390 × 844: " + card).Concat(columnCards.Select(static card => "300 px column: "
            + card)))
        {
            string[] values = card[(card.IndexOf(": ", StringComparison.Ordinal) + 2)..].Split('|');
            await Assert.That(int.Parse(values[1], CultureInfo.InvariantCulture)).IsLessThanOrEqualTo(3).Because(card);
            await Assert.That(double.Parse(values[2], CultureInfo.InvariantCulture)).IsLessThanOrEqualTo(120).Because(
                card);
            await Assert.That(double.Parse(values[3], CultureInfo.InvariantCulture)).IsLessThanOrEqualTo(_Tolerance)
                .Because(card);
            await Assert.That(string.Join('|', values[4..7])).IsEqualTo("true|true|true").Because(card);
            await Assert.That(double.Parse(values[7], CultureInfo.InvariantCulture)).IsGreaterThan(6).Because("facts below the main line: "
                + card);
        }

        // The switch follows the list's width: at 1920 px the full-width list keeps the facts on the main line.
        await Assert.That(wideRows).IsNotEmpty();
        await Assert.That(wideRows.All(static row => Math.Abs(double.Parse(row.Split('|')[7], CultureInfo
            .InvariantCulture)) <= 6))
            .IsTrue().Because(string.Join('\n', wideRows));
    }

    [Test]
    public async Task CardsMoreButtonShowsTheListRootsTooltipAndCarriesNoTipAttribute()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await _OpenAsync(sample, _Narrow);
        ILocator column = Page.Locator(_Narrow).Locator(".ni-list");
        await _SettledAsync(column);
        ILocator more = _Row(column, 0).Locator("[data-test=list-more]");

        // The tooltip of the More button comes from the list root's one data-more-tip text, not from the button.
        await more.HoverAsync();
        await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync("More actions");
        string? rootText = await column.GetAttributeAsync("data-more-tip");
        int tipAttributes = await more.EvaluateAsync<int>("(e) => [...e.attributes].filter((a) => a.name.startsWith('data-tip')).length");
        string? name = await more.GetAttributeAsync("aria-label");

        await Assert.That(rootText).IsEqualTo("More actions");
        await Assert.That(tipAttributes).IsEqualTo(0);
        await Assert.That(name).IsEqualTo("More");
    }

    #endregion

    #region None, one, two

    [Test, Property("Card", "TEST-UI-ENTRY-LIST-EMPTY")]
    public async Task NoneOneAndTwoEntriesShowTheEmptyTextOrCompleteEntries()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        ILocator list = await _OpenAsync(sample, _Wide);
        ILocator area = Page.Locator(_Wide);
        ILocator size = Page.Locator("[data-test=entry-list-card] [data-test=entry-list-size]");

        // None: the empty text in place of the rows, and no header.
        _ = await size.SelectOptionAsync("none");
        await Assertions.Expect(list).ToHaveAttributeAsync("data-count", "0");
        await Assertions.Expect(area.Locator(".ni-entry-empty")).ToHaveTextAsync(_EmptyText);
        bool baseTextShows = await area.Locator(".ni-list-empty").IsVisibleAsync();
        int headers = await area.Locator("[role=columnheader], .ni-list-head").CountAsync();

        // One: a complete entry, and the list fills its area.
        _ = await size.SelectOptionAsync("one");
        await Assertions.Expect(list).ToHaveAttributeAsync("data-count", "1");
        await _SettledAsync(list);
        await Assertions.Expect(area.Locator(".ni-entry-empty")).ToBeHiddenAsync();
        string[] one = await list.Locator(".ni-list-row[data-state=ready]").EvaluateAllAsync<string[]>(_PartsScript);
        double[] fill = await area.EvaluateAsync<double[]>(
            "e => [e.getBoundingClientRect().height, e.querySelector('.ni-list-frame').getBoundingClientRect().height]");

        // Two: the second entry has no second line and no facts and is one row high.
        _ = await size.SelectOptionAsync("two");
        await Assertions.Expect(list).ToHaveAttributeAsync("data-count", "2");
        await _SettledAsync(list);
        string[] two = await list.Locator(".ni-list-row[data-state=ready]").EvaluateAllAsync<string[]>(_PartsScript);
        ILocator bare = _Row(list, 1);
        int bareDetails = await bare.Locator(".ni-entry-detail").CountAsync();
        int bareFacts = await bare.Locator(".ni-entry-facts").CountAsync();
        // The line inside the entry's card: the card's frame and the gap to the next card lie around it
        // (Styles/lists.css).
        double bareHeight = await bare.Locator(".ni-entry").EvaluateAsync<double>("e => e.clientHeight");
        double rowHeight = await Page.EvaluateAsync<double>("() => { const probe = document.createElement('div');"
            + " probe.style.height = 'var(--list-row)'; document.body.append(probe); const height = probe.getBoundingClientRect().height;"
            + " probe.remove(); return height; }");

        await Assert.That(baseTextShows).IsFalse().Because("the list's own empty text gives way to the entry list's");
        await Assert.That(headers).IsEqualTo(0);
        await Assert.That(one).Count().IsEqualTo(1);
        await Assert.That(string.Join('|', one[0].Split('|')[7..10])).IsEqualTo("true|2|2").Because(one[0]);
        await Assert.That(one[0].Split('|')[2]).IsEqualTo("running").Because(one[0]);
        await Assert.That(fill[1]).IsEqualTo(fill[0]).Within(1).Because("the list fills its area");
        await Assert.That(two).Count().IsEqualTo(2);
        await Assert.That(string.Join('|', two[0].Split('|')[7..10])).IsEqualTo("true|2|2").Because(two[0]);
        await Assert.That(two[1].Split('|')[5]).IsNotEmpty().Because(two[1]);
        await Assert.That(bareDetails).IsEqualTo(0);
        await Assert.That(bareFacts).IsEqualTo(0);
        await Assert.That(bareHeight).IsEqualTo(rowHeight).Within(_Tolerance).Because("an entry of one line is one row high");
    }

    #endregion

    #region Helpers

    /// <summary>Opens the Gallery interactive and waits until the entry list in <paramref name="area"/>
    /// shows.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="area">The selector of the list's area.</param>
    /// <returns>The list root.</returns>
    private async Task<ILocator> _OpenAsync(UiSample sample, string area)
    {
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "gallery").AbsoluteUri);
        ILocator list = Page.Locator(area).Locator(".ni-list");
        await list.WaitForAsync();
        return list;
    }

    /// <summary>A rendered row of a list by its 0-based index.</summary>
    /// <param name="list">The list root.</param>
    /// <param name="index">The index.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Row(ILocator list, long index) => list.Locator(Invariant($".ni-list-row[data-index='{index}']"));

    /// <summary>Waits until every call of one list's module is answered and none of its rendered rows is still
    /// read.</summary>
    /// <param name="list">The list root.</param>
    /// <returns>A task.</returns>
    private static async Task _SettledAsync(ILocator list)
    {
        await list.WaitForAsync();
        await Assertions.Expect(list).ToHaveAttributeAsync("data-loading", "0", new() { Timeout = 15_000 });
        await Assertions.Expect(list).Not.ToHaveAttributeAsync("data-pending", new Regex("^[1-9]"), new() { Timeout = 15_000 });
    }

    /// <summary>Whether a row lies inside its list's view.</summary>
    /// <param name="row">The row.</param>
    /// <returns>True when its box is inside the view.</returns>
    private static Task<bool> _InViewAsync(ILocator row) => row.EvaluateAsync<bool>("""
        (row) => {
          const view = row.closest('.ni-list').querySelector('.ni-list-viewport').getBoundingClientRect();
          const box = row.getBoundingClientRect();
          return box.top >= view.top - 0.5 && box.bottom <= view.bottom + 0.5;
        }
        """);

    /// <summary>The newest entry of <c>commands.log</c> with a name, once it is logged; bounded, 20 s.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The command name.</param>
    /// <returns>The entry, or null when none was logged in time.</returns>
    /// <remarks>Polls: the command runs in the application; REST has no event of its end.</remarks>
    private static async Task<JsonElement?> _LoggedAsync(UiSample sample, string name)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":100}"));
            foreach (JsonElement entry in log.RootElement.GetProperty("entries").EnumerateArray())
            {
                if (entry.GetProperty("name").GetString() == name)
                {
                    return entry.Clone();
                }
            }

            // A bounded wait for the command in the application.
            await Task.Delay(50);
        }

        return null;
    }

    #endregion
}
