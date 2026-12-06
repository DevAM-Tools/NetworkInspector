// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The table form of the base list pages Messages, Jobs, Commands, and Plugins: where all columns fit, one
/// heading row names
/// each column and every column starts at one x in every entry; a cut cell shows its full value in a tooltip; on a
/// phone the same pages
/// show cards; at 1280 px beside the expanded rail no entry paints outside its list.</summary>
/// <remarks>Host effect: Contained. The sample runs in the test process and headless Edge draws it; the phone is a
/// touch context of
/// the same browser.
/// Sync: the hooks of Lists/EntryList.razor (ni-entry-list, ni-entry-headrow with role=columnheader and data-column,
/// ni-entry, ni-entry-stripe, ni-entry-state, ni-entry-head, ni-entry-title, ni-entry-fact with data-fact-index,
/// ni-entry-fact-name,
/// ni-entry-progress, ni-entry-tools), the agent test plugin's <c>test.messages.raise</c> and <c>test.job.make</c>, and
/// the column titles
/// of BaseTexts (<c>Column</c>, <c>FactName…</c>) named at each constant.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and every base list page at two widths.
public sealed class EntryTableTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The text of the long message, longer than the main column of a 1920 px window, so its cell is cut
    /// (under the
    /// tooltip's 600 characters).</summary>
    private static readonly string _LongText = "Entry table long message " + string.Concat(Enumerable.Repeat("with many words that never end ", 12)).TrimEnd();

    /// <summary>
    /// The headings each page shows in English, in column order. Sync: <c>BaseTexts.Column</c> (state, type, message,
    /// job, command,
    /// uiName, progress, kinds, license, contributions, loadTime) and the fact names <c>FactNameCount</c>,
    /// <c>FactNameArrivals</c>,
    /// <c>FactNameDuration</c>, <c>FactNameTime</c>, <c>FactNameOrigin</c>.</summary>
    private static readonly (string Page, string[] Headings)[] _Pages =
    [
        ("commands", ["State", "Command", "Time", "Origin", "Duration"]),
        ("messages", ["Type", "Message", "Count", "First · latest"]),
        ("jobs", ["State", "Job", "Duration", "Progress"]),
        ("plugins", ["State", "Plugin", "Kinds", "License", "Contributions", "Load time"]),
    ];

    /// <summary>The table of one page as JSON: the shown heading texts (the cells with role columnheader), the count of
    /// shown entries,
    /// and one problem per cell whose left edge differs by more than half a pixel from its heading-row cell. Each cell
    /// of the heading row
    /// names its column by <c>data-column</c>: <c>stripe</c>, <c>expand</c>, <c>state</c>, <c>title</c>,
    /// <c>fact-{n}</c>,
    /// <c>progress</c>, <c>tools</c> (the stripe, expand, and More cells have no title).</summary>
    private const string _TableScript = """
        (root) => {
          const shows = (element) => element !== null && element.getBoundingClientRect().width > 0 && element.checkVisibility();
          const cellOf = { stripe: '.ni-entry-stripe', expand: '.ni-entry-expand', state: '.ni-entry-state', title: '.ni-entry-head',
            progress: '.ni-entry-progress', tools: '.ni-entry-tools' };
          const heads = [...root.querySelectorAll('.ni-entry-headrow > [data-column]')].filter(shows);
          const entries = [...root.querySelectorAll(".ni-list-row[data-state='ready'] .ni-entry")].filter(shows);
          const problems = [];
          for (const head of heads) {
            const column = head.dataset.column ?? '';
            const selector = column.startsWith('fact-') ? `.ni-entry-fact[data-fact-index='${column.slice(5)}']` : cellOf[column];
            if (!selector) {
              problems.push(`heading '${head.textContent.trim()}' names no column`);
              continue;
            }

            const left = head.getBoundingClientRect().left;
            entries.forEach((entry, row) => {
              const cell = entry.querySelector(selector);
              if (shows(cell) && Math.abs(cell.getBoundingClientRect().left - left) > 0.5) {
                problems.push(`${column} row ${row}: ${cell.getBoundingClientRect().left.toFixed(1)} vs heading ${left.toFixed(1)}`);
              }
            });
          }

          const headings = heads.filter((head) => head.getAttribute('role') === 'columnheader').map((head) => head.textContent.trim());
          return JSON.stringify({ headings, entries: entries.length, problems });
        }
        """;

    /// <summary>The form of one page on a phone as JSON: the shown headings, whether the page scrolls sideways, and the
    /// shown names of the
    /// facts of its entries (a card leads each fact by its name).</summary>
    private const string _CardScript = """
        (root) => {
          const shows = (element) => element !== null && element.getBoundingClientRect().width > 0 && element.checkVisibility();
          const headings = [...root.querySelectorAll('[role=columnheader]')].filter(shows).length;
          const names = [...root.querySelectorAll(".ni-list-row[data-state='ready'] .ni-entry-fact-name")].filter(shows).length;
          const sideways = document.documentElement.scrollWidth > window.innerWidth;
          return JSON.stringify({ headings, names, sideways });
        }
        """;

    /// <summary>The boxes inside a page's entry list that end past the list's own end, as sentences.</summary>
    private const string _OverflowScript = """
        (root) => {
          const end = root.getBoundingClientRect().right + 0.5;
          const shows = (element) => element.getBoundingClientRect().width > 0 && element.checkVisibility();
          const out = [...root.querySelectorAll('.ni-entry-headrow, .ni-entry, .ni-entry *')].filter(shows)
            .filter((element) => element.getBoundingClientRect().right > end)
            .map((element) => `${element.className || element.tagName} ends at ${element.getBoundingClientRect().right.toFixed(1)}`);
          if (document.documentElement.scrollWidth > window.innerWidth) {
            out.push('the page scrolls sideways');
          }

          return out;
        }
        """;

    /// <summary>The JSON options of the scripts' answers (camel-case names).</summary>
    private static readonly JsonSerializerOptions _Json = new(JsonSerializerDefaults.Web);

    /// <summary>One page's table as <see cref="_TableScript"/> reads it.</summary>
    /// <param name="Headings">The shown heading texts, in column order, without the empty ones.</param>
    /// <param name="Entries">The shown entries.</param>
    /// <param name="Problems">One sentence per cell off its column.</param>
    private sealed record TableParts(string[] Headings, int Entries, string[] Problems);

    /// <summary>One page's form on a phone as <see cref="_CardScript"/> reads it.</summary>
    /// <param name="Headings">The shown headings.</param>
    /// <param name="Names">The shown fact names.</param>
    /// <param name="Sideways">Whether the page scrolls sideways.</param>
    private sealed record CardForm(int Headings, int Names, bool Sideways);

    /// <summary>Opens a base page and waits until its list shows at least two ready entries.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="sample">The sample.</param>
    /// <param name="id">The page id.</param>
    /// <returns>The page's entry list.</returns>
    private static async Task<ILocator> _OpenAsync(IPage page, UiSample sample, string id)
    {
        await ListPageJourneys.OpenAsync(page, sample, id);
        ILocator list = page.Locator(".ni-entry-list").First;
        await Assertions.Expect(list.Locator(".ni-list-row[data-state='ready'] .ni-entry").Nth(1)).ToBeVisibleAsync();
        await NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.SettledAsync(page);
        return list;
    }

    /// <summary>Starts the sample with the agent test plugin and seeds two entries per page: a long warning and an info
    /// on Messages, a
    /// job at 40 % and a failed one on Jobs, the calls that seeded them (ok) and a refused call on Commands; Plugins
    /// lists the sample's
    /// plugins.</summary>
    /// <returns>The sample.</returns>
    private static async Task<UiSample> _StartWithEntriesAsync()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        _ = await Shells.RunAsync(sample, "test.messages.raise",
            JsonSerializer.Serialize(new { text = _LongText, source = "Sample plugin", type = "warning" }));
        _ = await Shells.RunAsync(sample, "test.messages.raise",
            JsonSerializer.Serialize(new { text = "Entry table short", source = "Sample plugin", type = "info" }));
        _ = await Shells.RunAsync(sample, "test.job.make", JsonSerializer.Serialize(new { name = "Entry table running", state = "percent:40" }));
        _ = await Shells.RunAsync(sample, "test.job.make", JsonSerializer.Serialize(new { name = "Entry table failed", state = "failed:disk full" }));
        using JsonDocument refused = await sample.PostCommandAsync("sample.counter.add", "{\"amount\":\"x\"}");
        return sample;
    }

    #endregion

    #region Table where the columns fit

    [Test, Property("Card", "TEST-UI-LIST-COLUMNS-WIDE")]
    public async Task WideListsAreTablesWithHeadingsAndOneEdgePerColumnAndPhonesShowCards()
    {
        await using UiSample sample = await _StartWithEntriesAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        List<string> problems = [];

        // At 1920 × 1080 each page names its columns above the entries, and every cell starts where its heading starts.
        foreach ((string pageId, string[] headings) in _Pages)
        {
            ILocator list = await _OpenAsync(Page, sample, pageId);
            TableParts table = JsonSerializer.Deserialize<TableParts>(await list.EvaluateAsync<string>(_TableScript),
                _Json)!; // Non-null: an object.
            if (!table.Headings.SequenceEqual(headings))
            {
                problems.Add(Invariant($"{pageId}: headings [{string.Join(", ", table.Headings)}], expected [{string.Join(", ", headings)}]"));
            }

            if (table.Entries < 2)
            {
                problems.Add(Invariant($"{pageId}: {table.Entries} entries shown"));
            }

            problems.AddRange(table.Problems.Select(problem => pageId + ": " + problem));
        }

        // A cut cell: the long message's main text ends in an ellipsis, and its tooltip holds the whole text.
        ILocator messages = await _OpenAsync(Page, sample, "messages");
        ILocator longTitle = messages.Locator(".ni-entry-title", new() { HasText = "Entry table long message" });
        bool cut = await longTitle.EvaluateAsync<bool>("(title) => title.scrollWidth > title.clientWidth");
        await Page.Mouse.MoveAsync(0, 0);
        await longTitle.HoverAsync();
        ILocator tip = Page.Locator("#ni-tip");
        await Assertions.Expect(tip).ToBeVisibleAsync();
        string tipText = (await tip.InnerTextAsync()).Trim();

        // At 390 × 844 with a finger the same pages show cards: no heading, each fact led by its name, nothing
        // sideways.
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 390, Height = 844 } });
        IPage phone = await touch.NewPageAsync();
        foreach ((string pageId, _) in _Pages)
        {
            ILocator list = await _OpenAsync(phone, sample, pageId);
            CardForm card = JsonSerializer.Deserialize<CardForm>(await list.EvaluateAsync<string>(_CardScript),
                _Json)!; // Non-null: an object.
            if (card.Headings > 0 || card.Names == 0 || card.Sideways)
            {
                problems.Add(Invariant($"{pageId} 390: {card.Headings} headings, {card.Names} fact names, sideways {card.Sideways}"));
            }
        }

        await Assert.That(problems).IsEmpty().Because(string.Join('\n', problems));
        await Assert.That(cut).IsTrue().Because("the long message's main text is cut at 1920 px");
        await Assert.That(tipText).IsEqualTo(_LongText);
    }

    #endregion

    #region Headings inside the grid

    /// <summary>In the table form at 1920 × 1080 the column headers are part of the list's grid: its first row holds
    /// <c>columnheader</c> cells with the titles, before the first data row, and the cells of the rows still start
    /// under their headings.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TheHeadingsAreTheFirstRowOfTheGridAndTheCellsStayUnderThem()
    {
        await using UiSample sample = await _StartWithEntriesAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        ILocator list = await _OpenAsync(Page, sample, "commands");
        ILocator grid = Page.GetByRole(AriaRole.Grid, new() { Name = "Commands" });

        // The accessibility roles: column headers inside the grid, in a row that comes before every data row.
        IReadOnlyList<string> titles = await grid.GetByRole(AriaRole.Columnheader).AllInnerTextsAsync();
        bool headsFirst = await grid.EvaluateAsync<bool>("""
            (grid) => {
              const rows = [...grid.querySelectorAll('[role=row]')];
              return rows.length > 1 && rows[0].querySelector('[role=columnheader]') !== null
                && rows.slice(1).every((row) => row.querySelector('[role=columnheader]') === null);
            }
            """);
        TableParts table = JsonSerializer.Deserialize<TableParts>(await list.EvaluateAsync<string>(_TableScript),
            _Json)!; // Non-null: an object.

        await Assert.That(titles.Select(static title => title.Trim())).IsEquivalentTo(["State", "Command", "Time", "Origin", "Duration"],
            CollectionOrdering.Matching);
        await Assert.That(headsFirst).IsTrue();
        await Assert.That(table.Problems).IsEmpty().Because(string.Join('\n', table.Problems));
    }

    #endregion

    #region Never wider than the list

    /// <summary>At 1280 × 900 beside the expanded rail each page shows a table or cards, and nothing of an entry or the
    /// heading row ends
    /// past its list.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task At1280BesideTheExpandedRailNoEntryEndsPastItsList()
    {
        await using UiSample sample = await _StartWithEntriesAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await ListPageJourneys.OpenAsync(Page, sample, "commands");
        await Shells.ExpandRailAsync(sample, Page);
        List<string> problems = [];

        foreach ((string pageId, _) in _Pages)
        {
            ILocator list = await _OpenAsync(Page, sample, pageId);
            string[] outside = await list.EvaluateAsync<string[]>(_OverflowScript);
            problems.AddRange(outside.Select(line => pageId + ": " + line));
        }

        await Assert.That(problems).IsEmpty().Because(string.Join('\n', problems));
    }

    #endregion
}
