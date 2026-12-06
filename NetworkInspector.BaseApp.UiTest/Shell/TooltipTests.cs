// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Every text the base cuts with an ellipsis shows its full value as tooltip, bounded to 600 characters and 12
/// lines; the
/// copy of a row stays whole. The browser's clipboard is the in-page stand-in (<see cref="PageClipboard"/>), so the
/// person's
/// clipboard stays untouched.</summary>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and one tooltip delay per cut text.
public sealed class TooltipTests : JourneyTest
{
    /// <summary>
    /// The note at the end of a bounded tooltip, in English. Sync: <c>BaseTexts.TooltipContinues</c>.
    /// </summary>
    private const string _Note = "… the text continues.";

    /// <summary>
    /// The most characters a tooltip shows before the note. Sync: <c>TooltipBound.Characters</c> and <c>tipChars</c> of
    /// shell.js.</summary>
    private const int _Characters = 600;

    /// <summary>
    /// The most lines a tooltip shows before the note. Sync: <c>TooltipBound.Lines</c> and <c>tipLines</c> of
    /// shell.js.
    /// </summary>
    private const int _Lines = 12;

    /// <summary>A failing walk stops after this many misses, so a broken layer reports in bounded time instead of one
    /// assertion wait
    /// per cut text.</summary>
    private const int _MaxProblems = 5;

    /// <summary>Waits until no list of the page reads rows any more and a dashboard is measured.</summary>
    private const string _SettledScript = """
        () => [...document.querySelectorAll('.ni-list')].every((list) => list.dataset.loading === '0' && (list.dataset.pending ?? '0') === '0')
          && !document.querySelector('.ni-list-row[aria-busy=true]')
          && [...document.querySelectorAll('.ni-dash')].every((dash) => dash.dataset.measured === 'true')
        """;

    /// <summary>Marks every visible element whose text is cut with an ellipsis (<c>data-cut-probe</c> = its number) and
    /// answers
    /// one entry per element: its class, a unit separator, its full text, a unit separator, and the tooltip the element
    /// declares itself
    /// (<c>data-tip</c>) when that tooltip starts with the full text and adds to it (a Settings description adds the
    /// default and the
    /// range), else nothing. An element counts only where a person can point at it:
    /// inside the window and inside its scroll region, its center not covered.</summary>
    private const string _CollectScript = """
        () => {
          const cut = (element) => element.scrollWidth > element.clientWidth && getComputedStyle(element).textOverflow === 'ellipsis';
          const inside = (element) => {
            const box = element.getBoundingClientRect();
            if (box.top < 0 || box.left < 0 || box.bottom > window.innerHeight || box.right > window.innerWidth) {
              return false;
            }

            for (let parent = element.parentElement; parent; parent = parent.parentElement) {
              const style = getComputedStyle(parent);
              if (/(auto|scroll)/.test(style.overflowY + style.overflowX)) {
                const region = parent.getBoundingClientRect();
                if (box.top < region.top || box.bottom > region.bottom || box.left < region.left || box.right > region.right) {
                  return false;
                }
              }
            }

            const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
            return hit !== null && (hit === element || element.contains(hit));
          };
          document.querySelectorAll('[data-cut-probe]').forEach((element) => element.removeAttribute('data-cut-probe'));
          const found = [];
          for (const element of document.querySelectorAll('body *')) {
            if (element.closest('#ni-tip') || !element.checkVisibility() || !cut(element) || !inside(element)) {
              continue;
            }

            element.setAttribute('data-cut-probe', String(found.length));
            const text = element.textContent.trim();
            const declared = (element.getAttribute('data-tip') ?? '').trim();
            const adds = declared.startsWith(text) && declared !== text;
            found.push(element.className + '\u001f' + element.textContent + '\u001f' + (adds ? declared : ''));
          }

          return found;
        }
        """;

    /// <summary>Focuses the closest keyboard-focusable element of every marked cut text (itself or an ancestor), once
    /// each, and
    /// answers a line for each whose tooltip does not show the full text of a cut text it holds. Runs synchronously in
    /// the page: the
    /// focus path of the tooltip layer shows at once, so no hover timer can interleave.</summary>
    private const string _FocusScript = """
        () => {
          const tip = document.getElementById('ni-tip');
          const focusable = 'a[href], button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea:not(:disabled), '
            + '[tabindex]:not([tabindex="-1"])';
          const cut = (element) => element.scrollWidth > element.clientWidth && getComputedStyle(element).textOverflow === 'ellipsis';
          const flat = (text) => (text ?? '').replace(/\s+/g, ' ').trim();
          const problems = [];
          const done = new Set();
          for (const element of document.querySelectorAll('[data-cut-probe]')) {
            const owner = element.closest(focusable);
            if (!owner || done.has(owner)) {
              continue;
            }

            done.add(owner);
            document.activeElement?.blur?.();
            owner.focus();
            const shown = tip.hidden ? '' : flat(tip.textContent);
            // A cut text matches its full text, or the tooltip it declares itself when that one starts with the full text and adds to
            // it (a Settings description: the full text, the default, and the range).
            const own = (inner) => {
              const text = flat(inner.textContent);
              const declared = flat(inner.getAttribute('data-tip'));
              return declared.startsWith(text) && declared !== text ? declared : text;
            };
            const texts = [owner, ...owner.querySelectorAll('*')].filter(cut).map(own);
            const matches = (text) => text === shown || (shown.length > 0 && shown.startsWith(text.slice(0, 600)) && text.length > 600);
            if (document.activeElement === owner && !texts.some(matches)) {
              problems.push('focus ' + owner.tagName + '.' + owner.className + ': "' + shown + '"');
            }
          }

          document.activeElement?.blur?.();
          return problems;
        }
        """;

    /// <summary>Focuses every visible element styled to ellipsize whose text is not cut (and that holds no cut text and
    /// sits in none)
    /// and answers a line for each whose tooltip shows its own text; an ancestor's explicit tooltip of the same words
    /// is no miss.
    /// Each element gets <c>tabindex=-1</c> for the moment of its focus. Runs synchronously in the page, like the focus
    /// walk.</summary>
    private const string _UncutScript = """
        () => {
          const tip = document.getElementById('ni-tip');
          const ellipsis = (element) => getComputedStyle(element).textOverflow === 'ellipsis';
          const cut = (element) => element.scrollWidth > element.clientWidth && ellipsis(element);
          const problems = [];
          for (const element of document.querySelectorAll('body *')) {
            const own = (element.textContent ?? '').trim();
            if (own.length === 0 || element.closest('#ni-tip') || !element.checkVisibility() || !ellipsis(element) || cut(element)
              || [...element.querySelectorAll('*')].some(cut)) {
              continue;
            }

            let ancestorCut = false;
            for (let parent = element.parentElement, level = 0; parent && level < 4; parent = parent.parentElement, level++) {
              ancestorCut ||= cut(parent);
            }

            if (ancestorCut) {
              continue;
            }

            document.activeElement?.blur?.();
            const added = !element.hasAttribute('tabindex');
            if (added) {
              element.setAttribute('tabindex', '-1');
            }

            element.focus();
            const shown = tip.hidden ? '' : (tip.textContent ?? '').trim();
            const explicit = element.closest('[data-tip]')?.getAttribute('data-tip');
            if (shown === own && explicit !== own) {
              problems.push('uncut ' + element.tagName + '.' + element.className + ': "' + own + '"');
            }

            element.blur();
            if (added) {
              element.removeAttribute('tabindex');
            }
          }

          return problems;
        }
        """;

    /// <summary>True once the clipboard stand-in holds a text: each call starts a read and answers what the previous
    /// read found.
    /// Before a copy the test empties the stand-in and the stored answer, so an earlier copy cannot end the
    /// wait.</summary>
    private const string _CopiedScript = """
        () => {
          navigator.clipboard.readText().then((text) => { window.__tipCopied = text; });
          return (window.__tipCopied ?? '') !== '';
        }
        """;

    /// <summary>Replaces the browser clipboard before the first page loads.</summary>
    /// <returns>A task.</returns>
    [Before(Test)]
    public Task UseThePageClipboardAsync() => PageClipboard.InstallAsync(Context);

    [Test, Property("Card", "TEST-UI-TEXT-SHORTENED")]
    public async Task EveryCutTextShowsItsFullTextOnHoverAndFocus()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        string message = string.Concat(Enumerable.Repeat("A long message the list shortens; its tooltip shows it whole. ", 3)).TrimEnd();
        _ = await Shells.RunAsync(sample, "sample.messages.emit", JsonSerializer.Serialize(new { text = message, count = 3, distinct =
            true }));
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":0,\"stepMilliseconds\":50}");
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator tip = Page.Locator("#ni-tip");
        List<string> problems = [];
        List<string> kinds = [];
        int hovered = 0;

        // Every base page, the dashboard, and the sample's Lists page, at a notebook and at a phone width.
        foreach ((int width, int height) in new[] { (1280, 900), (390, 844) })
        {
            await Page.SetViewportSizeAsync(width, height);
            foreach (string id in (string[])[.. NetworkInspector.BaseApp.UiTest.Pages.BasePages.Ids, "dashboard", "lists"])
            {
                await NetworkInspector.BaseApp.UiTest.Pages.BasePages.ShowAsync(sample, Page, id);
                _ = await Page.WaitForFunctionAsync(_SettledScript);
                string[] found = await Page.EvaluateAsync<string[]>(_CollectScript);
                string where = Invariant($"{id} at {width}");

                // Hover: each cut text shows its full text (bounded) once the pointer rests; a text whose own tooltip
                // starts with the
                // full text and adds to it shows exactly that tooltip.
                for (int index = 0; index < found.Length && problems.Count < _MaxProblems; index++)
                {
                    string[] parts = found[index].Split('\u001f', 3);
                    string full = parts[2].Length > 0
                        ? parts[2]
                        : parts[1];
                    kinds.Add(parts[0]);
                    await Page.Locator(Invariant($"[data-cut-probe='{index}']")).HoverAsync();
                    hovered++;
                    try
                    {
                        await Assertions.Expect(tip).ToHaveTextAsync(_Bounded(full));
                    }
                    catch (PlaywrightException)
                    {
                        string shown = await tip.EvaluateAsync<string>("e => e.hidden ? '(hidden)' : e.textContent");
                        problems.Add(Invariant($"hover {where} {parts[0]}: \"{shown}\" instead of \"{full}\""));
                    }
                }

                // Keyboard focus on the element or its focusable ancestor, and no tooltip of its own text on an uncut
                // element.
                problems.AddRange((await Page.EvaluateAsync<string[]>(_FocusScript)).Select(problem => where + ": "
                    + problem));
                problems.AddRange((await Page.EvaluateAsync<string[]>(_UncutScript)).Select(problem => where + ": "
                    + problem));
                if (problems.Count >= _MaxProblems)
                {
                    break;
                }
            }
        }

        await Assert.That(problems).IsEmpty().Because(string.Join(Environment.NewLine, problems));
        await Assert.That(hovered).IsGreaterThan(0);
        await Assert.That(kinds).Contains("ni-list-text").Because(string.Join(", ", kinds.Distinct()));
        await Assert.That(kinds).Contains("ni-list-coltitle").Because(string.Join(", ", kinds.Distinct()));
    }

    [Test, Property("Card", "TEST-UI-TEXT-SHORTENED-BOUND")]
    public async Task BoundAt600CharactersAnd12LinesCopyStaysWhole()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "gallery").AbsoluteUri);
        ILocator list = Page.Locator("[data-test=tip-bound-list] .ni-list");
        await Assertions.Expect(list).ToHaveAttributeAsync("data-count", "4");
        ILocator away = Page.Locator("[data-test=tip-bound-card] .ni-card-title");
        List<string> copies = [];
        List<string> tips = [];
        float tallest = 0;

        // Per row: copy it through the row's copy action (Ctrl+C on the selected row), then rest the pointer on its cut
        // text.
        for (int row = 0; row < 4; row++)
        {
            ILocator text = list.Locator(Invariant($".ni-list-row[data-index='{row}'] .ni-list-text"));
            await text.ClickAsync();
            await list.FocusAsync();
            await PageClipboard.WriteAsync(Page, string.Empty);
            _ = await Page.EvaluateAsync("() => { window.__tipCopied = ''; }");
            await Page.Keyboard.PressAsync("Control+C");

            // The wait's predicate must answer synchronously (a promise would count as true at once): each poll starts
            // a read and
            // answers the text the previous read stored.
            _ = await Page.WaitForFunctionAsync(_CopiedScript);
            string copy = (await PageClipboard.ReadAsync(Page)).ReplaceLineEndings("\n");
            copies.Add(copy);

            await away.HoverAsync();
            await text.HoverAsync();

            // Text and height in one read of the shown tooltip: under load a re-render under the pointer may hide it
            // for a moment
            // between two separate reads.
            string expected = _Bounded(copy);
            IJSHandle height = await Page.WaitForFunctionAsync(
                "(text) => { const tip = document.getElementById('ni-tip'); "
                + "return !tip.hidden && tip.textContent === text && tip.getBoundingClientRect().height; }",
                expected, new() { Timeout = 15_000 });
            tips.Add(expected);
            tallest = Math.Max(tallest, await height.JsonValueAsync<float>());
        }

        await Assert.That(copies.Select(static copy => copy.Length)).IsEquivalentTo([600, 601, 5000, copies[3].Length],
            CollectionOrdering.Matching);
        await Assert.That(copies[3].Split('\n').Length).IsEqualTo(13);
        await Assert.That(tips[0]).IsEqualTo(copies[0]);
        await Assert.That(tips[1]).IsEqualTo(copies[1][.._Characters] + "\n" + _Note);
        await Assert.That(tips[2]).IsEqualTo(copies[2][.._Characters] + "\n" + _Note);
        await Assert.That(tips[3]).IsEqualTo(string.Join('\n', copies[3].Split('\n')[.._Lines]) + "\n" + _Note);
        await Assert.That(tallest).IsLessThanOrEqualTo(900 / 2f);
    }

    [Test, Property("Card", "TEST-UI-TOOLTIP-CONTENT")]
    public async Task TextWhenShownLineBreaksBoundedBoxAndNoRowCost()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.counter.reset");
        _ = await Shells.RunAsync(sample, "sample.counter.add", "{\"amount\":3}");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "gallery").AbsoluteUri);
        ILocator tip = Page.Locator("#ni-tip");
        ILocator counter = Page.Locator("[data-test=tip-counter]");

        // The counter's tooltip is computed when it shows: 3, then 4 after Add on the Counter page.
        await counter.HoverAsync();
        string atThree = await ShownAsync(Page, "Counter ");
        await Shells.OpenFromRailAsync(Page, "counter");
        await Page.Locator("[data-tool=counter-add-tool]").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-counter-value]")).ToHaveTextAsync("4");
        await Shells.OpenFromRailAsync(Page, "gallery");
        await counter.HoverAsync();
        string atFour = await ShownAsync(Page, "Counter 4");

        // Three lines show as three line boxes.
        await Page.Locator("[data-test=tip-lines]").HoverAsync();
        string lines = await ShownAsync(Page, "First line");
        int lineBoxes = await tip.EvaluateAsync<int>("e => { const r = document.createRange(); r.selectNodeContents(e); "
            + "return new Set([...r.getClientRects()].filter(b => b.width > 0).map(b => Math.round(b.top))).size; }");

        // 5,000 characters on a phone: inside the window, at most the tooltip width wide and half the window high.
        await Page.SetViewportSizeAsync(390, 844);
        ILocator longTip = Page.Locator("[data-test=tip-long]");
        await longTip.ScrollIntoViewIfNeededAsync();
        await longTip.HoverAsync();
        string longShown = await ShownAsync(Page, "A text of 5,000 characters");
        double[] box = await tip.EvaluateAsync<double[]>(
            "e => { const b = e.getBoundingClientRect(); return [b.left, b.top, b.right, b.bottom, b.width, parseFloat(getComputedStyle(e).maxWidth)]; }");

        // The list of 100,000 rows with a row tooltip: one attribute on the list, none and no listener on any row
        // before the
        // pointer rests; then the row under the pointer shows its tooltip.
        await Page.SetViewportSizeAsync(1280, 900);
        await NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.OpenAsync(Page, sample);
        await NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.SetCountAsync(Page, 100_000);
        ILocator list = NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.List(Page);
        int rowTipAttributes = await list.EvaluateAsync<int>(
            "l => [...l.querySelectorAll('.ni-list-row, .ni-list-row *')].filter(e => [...e.attributes].some(a => a.name.startsWith('data-tip'))).length");
        string? listFlag = await list.GetAttributeAsync("data-tip-rows");
        int rowListeners = await _ListenersAsync(await Context.NewCDPSessionAsync(Page), ".ni-list .ni-list-row");
        await NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.Row(Page, 2).Locator(".ni-list-cell").First.HoverAsync();
        string rowTip = await ShownAsync(Page, "Row ");

        await Assert.That(atThree).IsEqualTo("Counter 3");
        await Assert.That(atFour).IsEqualTo("Counter 4");
        await Assert.That(longShown).EndsWith("\n" + _Note);
        await Assert.That(rowTip).IsEqualTo("Row 3 of the synthetic list, 42 bytes");
        await Assert.That(lines).IsEqualTo("First line\nSecond line\nThird line");
        await Assert.That(lineBoxes).IsEqualTo(3);
        await Assert.That(box[0]).IsGreaterThanOrEqualTo(0);
        await Assert.That(box[1]).IsGreaterThanOrEqualTo(0);
        await Assert.That(box[2]).IsLessThanOrEqualTo(390);
        await Assert.That(box[3]).IsLessThanOrEqualTo(844);
        await Assert.That(box[4]).IsLessThanOrEqualTo(box[5] + 0.5);
        await Assert.That(box[3] - box[1]).IsLessThanOrEqualTo(844 / 2.0);
        await Assert.That(rowTipAttributes).IsEqualTo(0);
        await Assert.That(listFlag).IsEqualTo("true");
        await Assert.That(rowListeners).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-UI-TOOLTIP-CONTENT-HOSTILE")]
    public async Task MarkupShowsAsTextAndAThrowingSourceShowsNothing()
    {
        const string Markup = "<img src=x onerror=alert(1)><b>x</b>";
        string text = Markup + "\n" + new string('w', 2000);
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "testtips.hostile");
        int dialogs = 0;
        Page.Dialog += (_, dialog) =>
        {
            Interlocked.Increment(ref dialogs);
            _ = dialog.DismissAsync();
        };
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        _ = await Page.EvaluateAsync("""
            () => {
              window.__tipAdded = 0;
              new MutationObserver((records) => {
                for (const record of records) {
                  window.__tipAdded += [...record.addedNodes].filter((node) => node instanceof HTMLImageElement || node.querySelector?.('img')).length;
                }
              }).observe(document.body, { childList: true, subtree: true });
            }
            """);
        ILocator tip = Page.Locator("#ni-tip");
        List<string> shown = [];
        List<double[]> boxes = [];

        // A message text, a job's name, and a tool tooltip of the test plugin's page: each shows its characters as
        // text.
        await NetworkInspector.BaseApp.UiTest.Pages.BasePages.ShowAsync(sample, Page, "messages");
        await Page.Locator(".ni-list-row .ni-entry-title", new() { HasText = "onerror=alert(1)" }).First.HoverAsync();
        shown.Add(await ShownAsync(Page, Markup));
        boxes.Add(await _TipBoxAsync(tip));
        await NetworkInspector.BaseApp.UiTest.Pages.BasePages.ShowAsync(sample, Page, "jobs");
        await Page.Locator(".ni-list-row .ni-entry-title", new() { HasText = "onerror=alert(1)" }).First.HoverAsync();
        shown.Add(await ShownAsync(Page, "test.tips · " + Markup + " "));
        await NetworkInspector.BaseApp.UiTest.Pages.BasePages.ShowAsync(sample, Page, "testtips.page");
        await Page.Locator("[data-test=tip-hostile-tool]").HoverAsync();
        shown.Add(await ShownAsync(Page, Markup + "\n"));
        boxes.Add(await _TipBoxAsync(tip));
        int tipElements = await tip.EvaluateAsync<int>("e => e.children.length");

        // A throwing source shows nothing, twice, and the tooltip keeps working. Every text the tooltip shows from here
        // is recorded.
        // First the pointer rests on it until its Error is listed (its answer is then back); then keyboard focus asks
        // it once more,
        // and a working source asked after it shows: one window's calls are answered in order, so both throwing calls
        // have run.
        _ = await Page.EvaluateAsync("""
            () => {
              const tip = document.getElementById('ni-tip');
              window.__tipShown = [];
              new MutationObserver(() => { if (!tip.hidden) { window.__tipShown.push(tip.textContent); } })
                .observe(tip, { attributes: true, attributeFilter: ['hidden'], childList: true, characterData: true, subtree: true });
            }
            """);
        await Page.Locator("[data-test=tip-throwing]").HoverAsync();
        IReadOnlyList<ListedMessage> afterOne = await _OwnerErrorsAsync(sample);
        await Page.Locator("[data-test=tip-throwing]").FocusAsync();
        await Page.Locator("[data-test=tip-working]").FocusAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("Working tooltip");
        IReadOnlyList<ListedMessage> afterTwo = await _OwnerErrorsAsync(sample);
        string[] recorded = await Page.EvaluateAsync<string[]>("() => window.__tipShown");
        int added = await Page.EvaluateAsync<int>("() => window.__tipAdded");

        await Assert.That(shown[0]).IsEqualTo(_Bounded(text)).Because(JsonSerializer.Serialize(shown[0]));
        await Assert.That(shown[1]).IsEqualTo("test.tips · " + Markup + " " + new string('w', 150));
        await Assert.That(shown[2]).IsEqualTo(_Bounded(text)).Because(JsonSerializer.Serialize(shown[2]));
        await Assert.That(tipElements).IsEqualTo(0);
        await Assert.That(added).IsEqualTo(0);
        await Assert.That(dialogs).IsEqualTo(0);
        foreach (double[] box in boxes)
        {
            await Assert.That(box[2] - box[0]).IsLessThanOrEqualTo(box[4] + 0.5).Because("width within the tooltip width");
            await Assert.That(box[2]).IsLessThanOrEqualTo(1280);
        }

        await Assert.That(recorded.Distinct()).IsEquivalentTo(["Working tooltip"]).Because(string.Join(" | ", recorded));
        await Assert.That(afterOne.Count).IsEqualTo(1);
        await Assert.That(afterTwo.Count).IsEqualTo(1).Because(string.Join(Environment.NewLine, afterTwo.Select(
            static m => m.Source + ": " + m.Text)));
    }

    /// <summary>Waits until the run lists at least one Error of the test plugin's throwing tooltip, then answers all of
    /// them;
    /// bounded, 15 s.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The Errors whose text names the owner.</returns>
    private static Task<IReadOnlyList<ListedMessage>> _OwnerErrorsAsync(UiSample sample) =>
        ErrorsAsync(sample, "Tooltip of Tooltip Test Plugin failed:");

    /// <summary>Waits until the run lists at least one Error whose text starts with <paramref name="start"/>, then
    /// answers all of
    /// them; bounded, 15 s (then answers none).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="start">The start of the Error text.</param>
    /// <returns>The matching Errors.</returns>
    /// <remarks>Polls: the message list lives in the core and has no event a test can subscribe to.</remarks>
    internal static async Task<IReadOnlyList<ListedMessage>> ErrorsAsync(UiSample sample, string start)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (true)
        {
            ListedMessage[] errors = [.. (await Shells.MessagesAsync(sample)).Where(message => message.Type == "error"
                && message.Text.StartsWith(start, StringComparison.Ordinal))];
            if (errors.Length > 0 || watch.Elapsed > TimeSpan.FromSeconds(15))
            {
                return errors;
            }

            // A bounded wait between two reads of the list.
            await Task.Delay(50);
        }
    }

    /// <summary>Waits until the tooltip is shown with a text that starts with <paramref name="start"/> and answers that
    /// text, read
    /// in the same moment (a hidden tooltip keeps its last text, so a text check alone could match the previous
    /// tooltip).</summary>
    /// <param name="page">The page.</param>
    /// <param name="start">The expected start of the text.</param>
    /// <returns>The shown text.</returns>
    internal static async Task<string> ShownAsync(IPage page, string start)
    {
        ArgumentNullException.ThrowIfNull(page);
        IJSHandle shown = await page.WaitForFunctionAsync(
            "(start) => { const tip = document.getElementById('ni-tip'); return !tip.hidden && tip.textContent.startsWith(start) && tip.textContent; }",
            start, new() { Timeout = 15_000 });
        return await shown.JsonValueAsync<string>();
    }

    /// <summary>The tooltip's box: left, top, right, bottom, and its maximal width, in CSS pixels.</summary>
    /// <param name="tip">The tooltip.</param>
    /// <returns>The five values.</returns>
    private static Task<double[]> _TipBoxAsync(ILocator tip) => tip.EvaluateAsync<double[]>(
        "e => { const b = e.getBoundingClientRect(); return [b.left, b.top, b.right, b.bottom, parseFloat(getComputedStyle(e).maxWidth)]; }");

    /// <summary>Counts the event listeners on the elements of <paramref name="selector"/> and their
    /// descendants.</summary>
    /// <param name="cdp">A session of the page.</param>
    /// <param name="selector">The elements.</param>
    /// <returns>The listener count.</returns>
    private static async Task<int> _ListenersAsync(ICDPSession cdp, string selector)
    {
        // The elements as one array object; each element's listeners are read by its own object id.
        JsonElement? array = await cdp.SendAsync("Runtime.evaluate", new Dictionary<string, object>
        {
            ["expression"] = Invariant($"[...document.querySelectorAll(\"{selector}\")].flatMap(e => [e, ...e.querySelectorAll('*')])"),
        });
        string arrayId = array!.Value.GetProperty("result").GetProperty("objectId").GetString()!; // Non-null: an array is an object.
        JsonElement? properties = await cdp.SendAsync("Runtime.getProperties",
            new Dictionary<string, object> { ["objectId"] = arrayId, ["ownProperties"] = true });
        int count = 0;
        foreach (JsonElement property in properties!.Value.GetProperty("result")
            .EnumerateArray()) // Non-null: the call answers a result.
        {
            if (!int.TryParse(property.GetProperty("name").GetString(), CultureInfo.InvariantCulture, out _)
                || !property.GetProperty("value").TryGetProperty("objectId", out JsonElement id))
            {
                continue;
            }

            string objectId = id.GetString()!; // Non-null: an object id is a string.
            JsonElement? listeners = await cdp.SendAsync("DOMDebugger.getEventListeners", new Dictionary<string, object> { ["objectId"] = objectId });
            count += listeners!.Value.GetProperty("listeners").GetArrayLength(); // Non-null: the call answers a list.
        }

        return count;
    }

    /// <summary>The tooltip a person should read for a full text: the text itself up to <see cref="_Characters"/>
    /// characters and
    /// <see cref="_Lines"/> lines, else the first of them, a line break, and <see cref="_Note"/>.</summary>
    /// <param name="text">The full text.</param>
    /// <returns>The expected tooltip.</returns>
    private static string _Bounded(string text)
    {
        // The cut sits at the character bound or before the line break that would start line 13, whichever comes first.
        int end = Math.Min(text.Length, _Characters);
        int lines = 1;
        for (int index = 0; index < end; index++)
        {
            if (text[index] == '\n' && ++lines > _Lines)
            {
                end = index;
                break;
            }
        }

        return end < text.Length
            ? text[..end] + "\n" + _Note
            : text;
    }
}
