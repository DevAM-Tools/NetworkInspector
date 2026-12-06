// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The cards of the base list pages on a phone: the first line holds the state word, the main text, and More
/// and nothing else;
/// each fact below starts with its name, in the window language; in the one-line form of a wide window the facts show
/// their values and
/// name themselves in their tooltips.</summary>
/// <remarks>Host effect: Contained. The sample runs in the test process and headless Edge draws it; the phone is a
/// touch context of
/// the same browser.
/// Sync: the hooks of Lists/EntryList.razor (ni-entry, ni-entry-state, ni-entry-head, ni-entry-title,
/// ni-entry-detail,
/// ni-entry-note, ni-entry-facts, ni-entry-fact with data-fact-index, ni-entry-fact-name, ni-entry-progress,
/// ni-entry-expand,
/// data-test=list-more), of Components/Shared/ToolRow.razor (data-tool, data-test=tools-more), and the fact names of
/// BaseTexts
/// (<c>FactNameCount</c>, <c>FactNameArrivals</c>, <c>FactNameDuration</c>, <c>FactNameTime</c>, <c>FactNameOrigin</c>)
/// named at each
/// constant.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and a running job.
public sealed class EntryCardFactsTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The text of the message that arrives four times.</summary>
    private const string _MessageText = "Card facts message";

    /// <summary>The name of the running job.</summary>
    private const string _JobName = "Card facts job";

    /// <summary>The parts of one entry as JSON: the parts whose vertical centers lie within 6 px of the main text's
    /// center (the first
    /// line), each fact's shown name (empty while hidden) and value (the fact's text without its name), and the share
    /// of the line's
    /// room the main line's cell takes (the room: from the state word's end to the start of More, less the column
    /// gaps).</summary>
    private const string _CardScript = """
        (row) => {
          const shows = (element) => element !== null && element.getBoundingClientRect().height > 0 && element.checkVisibility();
          const center = (element) => { const box = element.getBoundingClientRect(); return box.top + box.height / 2; };
          const entry = row.querySelector('.ni-entry');
          if (!entry) {
            return JSON.stringify({ first: ['no entry'], facts: [], head: 0 });
          }

          const line = center(entry.querySelector('.ni-entry-title'));
          const first = [];
          const parts = [['state', '.ni-entry-state'], ['title', '.ni-entry-head'], ['detail', '.ni-entry-detail'], ['note', '.ni-entry-note'],
            ['facts', '.ni-entry-facts'], ['progress', '.ni-entry-progress'], ['expand', '.ni-entry-expand'], ['more', '[data-test=list-more]'],
            ['tools-more', '[data-test=tools-more]']];
          for (const [name, selector] of parts) {
            const part = entry.querySelector(selector);
            if (shows(part) && Math.abs(center(part) - line) < 6) {
              first.push(name);
            }
          }

          for (const tool of entry.querySelectorAll('.ni-tool-row > [data-tool]')) {
            if (shows(tool) && Math.abs(center(tool) - line) < 6) {
              first.push('tool:' + tool.dataset.tool);
            }
          }

          const facts = [...entry.querySelectorAll('.ni-entry-fact[data-fact-index]')]
            .sort((a, b) => Number(a.dataset.factIndex) - Number(b.dataset.factIndex)).map((fact) => {
              const name = fact.querySelector('.ni-entry-fact-name');
              const value = [...fact.childNodes].filter((node) => !(node.classList && node.classList.contains('ni-entry-fact-name')))
                .map((node) => node.textContent).join('').trim();
              return { name: shows(name) ? name.textContent.trim() : '', value, cut: fact.scrollWidth > fact.clientWidth + 0.5 };
            });
          // The width the line leaves the main text: from the state word's end to the start of More, less the two column gaps around
          // the main text's cell (empty cells between them add their gaps to the room the main text does not get).
          const gap = parseFloat(getComputedStyle(entry).columnGap) || 0;
          const end = entry.querySelector('[data-test=list-more]').getBoundingClientRect().left;
          const room = end - entry.querySelector('.ni-entry-state').getBoundingClientRect().right - 2 * gap;
          const head = entry.querySelector('.ni-entry-head').getBoundingClientRect().width / room;
          return JSON.stringify({ first: first.sort(), facts, head });
        }
        """;

    /// <summary>The first line every card must hold, sorted: More, the state word, and the main text.</summary>
    private static readonly string[] _FirstLine = ["more", "state", "title"];

    /// <summary>A time as an entry shows it: the time of day, with its date only when it is no time of the current
    /// day.</summary>
    private static readonly Regex _Time = new("^(\\d{4}-\\d\\d-\\d\\d )?\\d\\d:\\d\\d:\\d\\d$");

    /// <summary>Two arrival times as an entry shows them: <c>first · latest</c>.</summary>
    private static readonly Regex _TwoTimes = new("^(\\d{4}-\\d\\d-\\d\\d )?\\d\\d:\\d\\d:\\d\\d · (\\d{4}-\\d\\d-\\d\\d )?\\d\\d:\\d\\d:\\d\\d$");

    /// <summary>A duration as the pages show it: a number and a unit.</summary>
    private static readonly Regex _Duration = new("^\\d[\\d ,.]*\\s?\\S+");

    /// <summary>The JSON options of the card script's answer (camel-case names).</summary>
    private static readonly JsonSerializerOptions _Json = new(JsonSerializerDefaults.Web);

    /// <summary>One entry as the card script reads it.</summary>
    /// <param name="First">The parts on the first line, sorted.</param>
    /// <param name="Facts">The facts in position order.</param>
    /// <param name="Head">The share of the line's room the main line's cell takes; 1 when nothing but the state word
    /// and More shares the
    /// line with it.</param>
    private sealed record CardParts(string[] First, CardFact[] Facts, double Head);

    /// <summary>One fact of an entry.</summary>
    /// <param name="Name">The shown name, empty while hidden.</param>
    /// <param name="Value">The value without the name.</param>
    /// <param name="Cut">Whether the fact is cut by its ellipsis (its text is wider than its box).</param>
    private sealed record CardFact(string Name, string Value, bool Cut);

    /// <summary>The ready row whose entry title is exactly <paramref name="title"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="title">The entry title.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Entry(IPage page, string title) =>
        page.Locator(".ni-list-row[data-state='ready']").Filter(new()
        {
            Has = page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^" + Regex.Escape(title) + "$") }),
        });

    /// <summary>Reads one entry with <see cref="_CardScript"/>.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The parts.</returns>
    private static async Task<CardParts> _PartsAsync(ILocator row)
    {
        string json = await row.EvaluateAsync<string>(_CardScript);
        return JsonSerializer.Deserialize<CardParts>(json, _Json)!; // Non-null: the script answers an object.
    }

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

    /// <summary>Opens a base page and returns the ready row of the entry titled <paramref name="title"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="sample">The sample.</param>
    /// <param name="id">The page id.</param>
    /// <param name="title">The entry title.</param>
    /// <returns>The row.</returns>
    private static async Task<ILocator> _OpenEntryAsync(IPage page, UiSample sample, string id, string title)
    {
        await ListPageJourneys.OpenAsync(page, sample, id);
        ILocator row = _Entry(page, title);
        await Assertions.Expect(row).ToHaveCountAsync(1);
        return row;
    }

    /// <summary>The refused command's row on the Commands page: the entry of <c>sample.counter.add</c> with the state
    /// word
    /// <paramref name="word"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="sample">The sample.</param>
    /// <param name="word">The outcome word in the window language.</param>
    /// <returns>The row.</returns>
    /// <remarks>The log grows with every page the test opens, so on a phone the entry may lie below the view: the keys
    /// page down the
    /// focused list until the entry's row is rendered, at most 20 pages.</remarks>
    private static async Task<ILocator> _OpenRefusedAsync(IPage page, UiSample sample, string word)
    {
        await ListPageJourneys.OpenAsync(page, sample, "commands");
        ILocator row = _Entry(page, "sample.counter.add").Filter(new() { Has = page.Locator(".ni-entry-state", new() { HasText = word }) });
        await Assertions.Expect(page.Locator(".ni-list-row[data-state='ready']").First).ToBeVisibleAsync();
        await page.Locator(".ni-list").First.FocusAsync();
        for (int pages = 0; pages < 20 && await row.CountAsync() == 0; pages++)
        {
            await page.Keyboard.PressAsync("PageDown");
            await NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.SettledAsync(page);
        }

        await Assertions.Expect(row).ToHaveCountAsync(1);
        await row.ScrollIntoViewIfNeededAsync();
        return row;
    }

    /// <summary>Starts the sample with the agent test plugin and seeds the three entries of the card: a warning that
    /// arrived four
    /// times, a running job at 40 %, and a refused command (an agent's call over REST with a wrong
    /// parameter).</summary>
    /// <returns>The sample.</returns>
    private static async Task<UiSample> _StartWithEntriesAsync()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        _ = await Shells.RunAsync(sample, "test.messages.raise",
            JsonSerializer.Serialize(new { text = _MessageText, source = "Sample plugin", type = "warning", count = 4 }));
        _ = await Shells.RunAsync(sample, "test.job.make", JsonSerializer.Serialize(new { name = _JobName, state = "percent:40" }));
        using JsonDocument refused = await sample.PostCommandAsync("sample.counter.add", "{\"amount\":\"x\"}");
        return sample;
    }

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-UI-CARD-FACTS")]
    public async Task CardsNameTheirFactsAndHoldOnlyStateTextAndMoreOnTheFirstLine()
    {
        await using UiSample sample = await _StartWithEntriesAsync();
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 390, Height = 844 } });
        IPage phone = await touch.NewPageAsync();

        // The phone in English: the message, the job, and the refused command as cards.
        CardParts message = await _PartsAsync(await _OpenEntryAsync(phone, sample, "messages", _MessageText));
        CardParts job = await _PartsAsync(await _OpenEntryAsync(phone, sample, "jobs", "test.job · " + _JobName));
        CardParts command = await _PartsAsync(await _OpenRefusedAsync(phone, sample, "refused"));

        // The phone in German: the names are German.
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        CardParts messageDe = await _PartsAsync(await _OpenEntryAsync(phone, sample, "messages", _MessageText));
        CardParts jobDe = await _PartsAsync(await _OpenEntryAsync(phone, sample, "jobs", "test.job · " + _JobName));
        CardParts commandDe = await _PartsAsync(await _OpenRefusedAsync(phone, sample, "abgelehnt"));

        // The first line of every card: state word, main text, More, and nothing else; the main text takes all the
        // width those leave
        // (half a pixel of sub-pixel layout per cell).
        foreach ((string what, CardParts card) in new[] { ("message", message), ("job", job), ("command", command), ("message de", messageDe),
            ("job de", jobDe), ("command de", commandDe) })
        {
            await Assert.That(card.First).IsEquivalentTo(_FirstLine, CollectionOrdering.Matching).Because(what + ": "
                + string.Join(',', card.First));
            await Assert.That(card.Head).IsGreaterThanOrEqualTo(0.99).Because(what + ": the main text is not squeezed by tools");
        }

        // Each fact starts with its name: Count 4, First · latest with two times, Duration, Time, Origin, Duration.
        await Assert.That(message.Facts.Select(static fact => fact.Name)).IsEquivalentTo(["Count", "First · latest"], CollectionOrdering
            .Matching);
        await Assert.That(message.Facts[0].Value).IsEqualTo("4");
        await Assert.That(_TwoTimes.IsMatch(message.Facts[1].Value)).IsTrue().Because(message.Facts[1].Value);
        await Assert.That(job.Facts.Select(static fact => fact.Name)).IsEquivalentTo(["Duration"], CollectionOrdering.Matching);
        await Assert.That(_Duration.IsMatch(job.Facts[0].Value)).IsTrue().Because(job.Facts[0].Value);
        await Assert.That(command.Facts.Select(static fact => fact.Name)).IsEquivalentTo(["Time", "Origin", "Duration"],
            CollectionOrdering.Matching);
        await Assert.That(_Time.IsMatch(command.Facts[0].Value)).IsTrue().Because(command.Facts[0].Value);
        await Assert.That(command.Facts[1].Value).IsEqualTo("rest");

        // On a phone the facts of a command and of a repeated message fit their line: no fact ends in an ellipsis.
        foreach ((string what, CardParts card) in new[] { ("command", command), ("message", message), ("command de", commandDe),
            ("message de", messageDe) })
        {
            string[] cut = [.. card.Facts.Where(static fact => fact.Cut).Select(static fact => fact.Name + " " + fact
                .Value)];
            await Assert.That(cut).IsEmpty().Because(what + ": cut facts " + string.Join(" | ", cut));
        }

        // German names in German.
        await Assert.That(messageDe.Facts.Select(static fact => fact.Name)).IsEquivalentTo(["Anzahl", "Erste · letzte"], CollectionOrdering
            .Matching);
        await Assert.That(jobDe.Facts.Select(static fact => fact.Name)).IsEquivalentTo(["Dauer"], CollectionOrdering
            .Matching);
        await Assert.That(commandDe.Facts.Select(static fact => fact.Name)).IsEquivalentTo(["Zeit", "Herkunft", "Dauer"],
            CollectionOrdering.Matching);
    }

    #endregion

    #region Rows

    /// <summary>In the one-line form of a wide window the same entries are rows: their facts show their values only,
    /// and each fact's
    /// name is its tooltip (the arrivals keep their own tooltip).</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RowsShowTheFactValuesAndNameThemInTheirTooltips()
    {
        await using UiSample sample = await _StartWithEntriesAsync();
        await Page.SetViewportSizeAsync(1280, 900);

        ILocator messageRow = await _OpenEntryAsync(Page, sample, "messages", _MessageText);
        CardParts messageWide = await _PartsAsync(messageRow);
        string countTip = await _TipAsync(Page, messageRow.Locator(".ni-entry-fact[data-fact-index='0']"));
        ILocator jobRow = await _OpenEntryAsync(Page, sample, "jobs", "test.job · " + _JobName);
        CardParts jobWide = await _PartsAsync(jobRow);
        string durationTip = await _TipAsync(Page, jobRow.Locator(".ni-entry-fact[data-fact-index='0']"));
        ILocator commandRow = await _OpenRefusedAsync(Page, sample, "refused");
        CardParts commandWide = await _PartsAsync(commandRow);
        string originTip = await _TipAsync(Page, commandRow.Locator(".ni-entry-fact[data-fact-index='1']"));

        foreach ((string what, CardParts row) in new[] { ("message", messageWide), ("job", jobWide), ("command", commandWide) })
        {
            await Assert.That(row.Facts.All(static fact => fact.Name.Length == 0)).IsTrue().Because(what + ": a row shows values only");
        }

        await Assert.That(messageWide.Facts[0].Value).IsEqualTo("4");
        await Assert.That(countTip).IsEqualTo("Count");
        await Assert.That(durationTip).IsEqualTo("Duration");
        await Assert.That(originTip).IsEqualTo("Origin");
    }

    #endregion
}
