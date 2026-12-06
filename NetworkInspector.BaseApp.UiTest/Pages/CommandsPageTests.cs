// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The Commands page: the log live, newest first, with origins and masked secrets; each call as an entry with
/// its outcome as
/// stripe and word, the name, the target as badge, and the time, origin, and duration as facts, the origin in a palette
/// color of its own
/// that its filter chip shares; the details panel shows the
/// parameters as a structure with folds and a Copy tool; a shortened entry says how much was kept; the hint names the
/// limits and the
/// current count; parameters show as text, also when they are large or deep.</summary>
/// <remarks>Host effect: Contained. Each test runs the sample in the test process and drives headless Edge; the
/// clipboard is the in-page
/// stand-in (<see cref="PageClipboard"/>), so the person's clipboard stays untouched. Sync: the hooks of
/// Components/Pages/CommandsPage.razor (commands-page, commands-hint, dd[data-field=parameters], data-tool
/// command-copy-parameters,
/// parameters-shortened), of Components/Shared/JsonTree.razor (json-tree, json-fold with data-path and aria-expanded,
/// ni-json-line,
/// ni-json-name, ni-json-string, ni-json-long), of Components/Shared/DetailsPanel.razor (details-panel), of
/// Lists/EntryList.razor
/// (ni-entry, data-tone, ni-entry-stripe, ni-entry-state, ni-entry-title, ni-entry-detail, ni-entry-fact with
/// data-fact-index,
/// entry-mark), Details in the entry's menu (ListPageJourneys), of Components/Shared/InstanceBadge (instance-badge),
/// the log text of
/// ParameterLog (StrictParameters.cs: the encoder and the compact form), and the texts of BaseTexts named at each
/// constant.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class CommandsPageTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>
    /// The hint line: newest first, the entry limit, the size limit, and the current count.
    /// Sync: <c>BaseTexts.CommandsHint</c>
    /// and the formats of <c>commands.logEntries</c> and <c>commands.logEntrySize</c>.</summary>
    private static readonly Regex _Hint = new("^Newest first · keeps the last 1[\\s,.\u00a0\u202f]?000 calls, 4 KiB each · (?<count>[\\d\\s,.\u00a0\u202f]+) now$");

    /// <summary>
    /// The part of the shortened mark that names the sizes, in English. Sync: <c>BaseTexts.ParametersShortened</c>.
    /// </summary>
    private const string _ShortenedSizes = "4 KiB of 10 KiB kept";

    /// <summary>The start of the shortened mark, in English. Sync: <c>BaseTexts.ParametersShortened</c>.</summary>
    private const string _ShortenedWord = "shortened";

    /// <summary>
    /// The part of the shortened mark that says the call was not changed, in English.
    /// Sync: <c>BaseTexts.ParametersShortened</c>.
    /// </summary>
    private const string _RanFull = "The command ran with its full parameters.";

    /// <summary>The markup an agent puts into parameters.</summary>
    private const string _Markup = "<img src=x onerror=alert(1)>";

    /// <summary>A time in the display format.</summary>
    private static readonly Regex _Time = new("\\d\\d:\\d\\d:\\d\\d");

    /// <summary>
    /// The position of the origin among an entry's facts (time, origin, duration). Sync: <c>CommandsPage.EntryOf</c>.
    /// </summary>
    private const int _OriginFact = 1;

    /// <summary>The name of the origin fact, in English: the fact's element holds it before the value, shown in the
    /// card form only.
    /// Sync: <c>BaseTexts.FactNameOrigin</c>.</summary>
    private const string _OriginName = "Origin";

    /// <summary>The text of an origin fact with the value <paramref name="origin"/>: the value, after the fact's name,
    /// which the
    /// element holds in every form.</summary>
    /// <param name="origin">The origin word, for example <c>ui</c>.</param>
    /// <returns>The pattern.</returns>
    private static Regex _OriginText(string origin) => new("^(?:" + _OriginName + ")?" + Regex.Escape(origin) + "$");

    /// <summary>The parts of one entry row, separated by <c>|</c>: tone, state word, title, detail, whether the stripe
    /// and the state
    /// word have the tone's color, and the stripe color; <c>no entry</c> for a row without entry. The colors are
    /// computed from the tokens
    /// on a probe, so a theme value change keeps the test valid.
    /// Sync: the tone tokens of EntryTone (Lists/EntryView.cs).
    /// </summary>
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
            stripe === tone && word !== null && getComputedStyle(word).color === tone, stripe].join('|');
        }
        """;

    /// <summary>Replaces the browser clipboard with the in-page stand-in before the first page loads.</summary>
    /// <returns>A task.</returns>
    [Before(Test)]
    public Task UseThePageClipboardAsync() => PageClipboard.InstallAsync(Context);

    /// <summary>The ready rows of the list.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Rows(IPage page) => page.Locator(".ni-list-row[data-state='ready']");

    /// <summary>The ready rows whose entry title is exactly <paramref name="name"/> and whose origin fact is exactly
    /// <paramref name="origin"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="name">The command name.</param>
    /// <param name="origin">The origin word, for example <c>ui</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Entry(IPage page, string name, string origin) => _Rows(page)
        .Filter(new() { Has = page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^" + Regex.Escape(name) + "$") }) })
        .Filter(new() { Has = page.Locator(Invariant($".ni-entry-fact[data-fact-index='{_OriginFact}']"),
            new() { HasTextRegex = _OriginText(origin) }) });

    /// <summary>The ready rows of a command whose state word (the outcome) is exactly
    /// <paramref name="outcome"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="name">The command name.</param>
    /// <param name="outcome">The outcome word, for example <c>refused</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _WithOutcome(IPage page, string name, string outcome) => _Rows(page)
        .Filter(new() { Has = page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^" + Regex.Escape(name) + "$") }) })
        .Filter(new() { Has = page.Locator(".ni-entry-state", new() { HasTextRegex = new Regex("^" + Regex.Escape(outcome) + "$") }) });

    /// <summary>One fact of an entry row by its position.</summary>
    /// <param name="row">The row.</param>
    /// <param name="index">0 for the time, 1 for the origin, 2 for the duration.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Fact(ILocator row, int index) => row.Locator(Invariant($".ni-entry-fact[data-fact-index='{index}']"));

    /// <summary>The parts of one entry row (<see cref="_PartsScript"/>), split.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The parts.</returns>
    private static async Task<string[]> _PartsAsync(ILocator row) => (await row.EvaluateAsync<string>(_PartsScript))
        .Split('|');

    /// <summary>The chip of an origin in the filter bar's origin group.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="origin">The origin word, for example <c>ui</c>.</param>
    /// <returns>
    /// The locator. Sync: <c>CommandsPage.OriginFacet</c> and the chip hooks of NarrowBar.razor (data-facet,
    /// data-choice).
    /// </returns>
    private static ILocator _OriginChip(IPage page, string origin) => page.Locator(Invariant($"[data-facet='origin'] [data-choice='{origin}']"));

    /// <summary>The computed text color of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The color as the browser computes it (<c>rgb(…)</c>).</returns>
    private static Task<string> _TextColorAsync(ILocator element) => element.EvaluateAsync<string>("e => getComputedStyle(e).color");

    /// <summary>The computed color of a color token in the current theme, read on a probe as <see cref="_PartsScript"/>
    /// does, so a theme
    /// value change keeps the test valid.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="token">The custom property, for example <c>--data-1</c>.</param>
    /// <returns>The color as the browser computes it.</returns>
    private static Task<string> _TokenColorAsync(IPage page, string token) => page.EvaluateAsync<string>(
        "(token) => { const probe = document.createElement('div'); probe.style.color = `var(${token})`; document.body.append(probe);"
        + " const value = getComputedStyle(probe).color; probe.remove(); return value; }", token);

    /// <summary>The details panel at the bottom of the page.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Panel(IPage page) => page.Locator("[data-test=details-panel]");

    /// <summary>The parameters field of the open details.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Parameters(IPage page) => _Panel(page).Locator("dd[data-field=parameters]");

    /// <summary>Opens the details of an entry with Details in its menu and waits until the panel shows its parameters
    /// field.</summary>
    /// <param name="row">The row.</param>
    /// <returns>A task.</returns>
    private static async Task _OpenDetailsAsync(ILocator row)
    {
        string sequence = (await row.GetAttributeAsync("data-index")) ?? string.Empty;
        await ListPageJourneys.OpenDetailsAsync(row);
        await Assertions.Expect(row.Page.Locator(Invariant($".ni-list-row[data-index='{sequence}']"))).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(_Parameters(row.Page)).ToBeVisibleAsync();
    }

    /// <summary>The lines of the shown parameters structure, each as its text without the fold buttons
    /// (<c>amount:1</c>); the outermost
    /// object or array is a line of its own with its name empty.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The lines in document order.</returns>
    private static async Task<string[]> _TreeLinesAsync(IPage page) => await _Parameters(page).Locator(".ni-json-line")
        .EvaluateAllAsync<string[]>(
        "lines => lines.map((line) => [...line.childNodes].filter((n) => n.nodeType === Node.TEXT_NODE || (n instanceof Element && !n.matches('button'))).map((n) => n.textContent).join('').trim()).filter((text) => text.length > 0)");

    /// <summary>Copies the shown parameters with their Copy tool and returns what the clipboard stand-in
    /// received.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The copied text.</returns>
    private static async Task<string> _CopyParametersAsync(IPage page)
    {
        await PageClipboard.WriteAsync(page, string.Empty);
        await _Parameters(page).Locator("[data-tool=command-copy-parameters]").ClickAsync();
        _ = await PageClipboard.WaitForTextAsync(page);
        return await PageClipboard.ReadAsync(page);
    }

    /// <summary>The count of the hint line, or -1 when the line does not have the hint's form.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The count.</returns>
    private static async Task<long> _HintCountAsync(IPage page)
    {
        Match match = _Hint.Match((await page.Locator("[data-test=commands-hint]").InnerTextAsync()).Trim());
        return match.Success
            ? long.Parse(Regex.Replace(match.Groups["count"].Value, "\\D", string.Empty), CultureInfo.InvariantCulture)
            : -1;
    }

    /// <summary>The entries of <c>commands.log</c> of one command, newest first.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The command name.</param>
    /// <returns>The entries, cloned.</returns>
    private static async Task<JsonElement[]> _LogAsync(UiSample sample, string name)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        return [.. log.RootElement.GetProperty("entries").EnumerateArray().Where(entry => entry.GetProperty("name").GetString()
            == name)
            .Select(static entry => entry.Clone())];
    }

    /// <summary>The size of the compact UTF-8 log text of <c>{"text":…}</c>, written like the command log writes
    /// it.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The size in bytes.</returns>
    /// <remarks>
    /// Sync: ParameterLog._LogWriter of StrictParameters.cs (the encoder that keeps letters and escapes HTML
    /// characters).
    /// </remarks>
    private static long _LoggedBytes(string text)
    {
        System.Buffers.ArrayBufferWriter<byte> buffer = new(16_384);
        using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
        }))
        {
            writer.WriteStartObject();
            writer.WriteString("text", text);
            writer.WriteEndObject();
        }

        return buffer.WrittenCount;
    }

    /// <summary>Counts the dialogs a page opens and dismisses each.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>A box whose value counts the dialogs.</returns>
    private static System.Runtime.CompilerServices.StrongBox<int> _CountDialogs(IPage page)
    {
        System.Runtime.CompilerServices.StrongBox<int> dialogs = new(0);
        page.Dialog += (_, dialog) =>
        {
            _ = Interlocked.Increment(ref dialogs.Value);
            _ = dialog.DismissAsync();
        };
        return dialogs;
    }

    #endregion

    #region Log live with origins and masked secrets

    [Test, Property("Card", "TEST-CMD-LOG")]
    public async Task UiAndRestEntriesLiveWithSecretMasked()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Page.Locator("[data-counter-add]").ClickAsync();
        await ListPageJourneys.OpenAsync(Page, sample, "commands");
        // Opening Commands is itself the newest entry (ui.navigate); the Add entry is the newest below it.
        ILocator top = Page.Locator(".ni-list-row[data-index='0']");
        await Assertions.Expect(top.Locator(".ni-entry-title")).ToHaveTextAsync("ui.navigate");
        // The sample plugin's start runs sample.counter.add too (origin plugin): the click is the one entry of origin
        // ui.
        ILocator add = _Entry(Page, "sample.counter.add", "ui");
        await Assertions.Expect(add).ToHaveCountAsync(1);
        string[] ui = [(await _Fact(add, _OriginFact).InnerTextAsync()).Trim(), (await add.Locator(".ni-entry-title").InnerTextAsync())
            .Trim(),
            (await add.Locator(".ni-entry-state").InnerTextAsync()).Trim()];
        await _OpenDetailsAsync(add);
        string[] addParameters = await _TreeLinesAsync(Page);

        _ = await Shells.RunAsync(sample, "sample.counter.add", "{\"amount\":1}");
        await Assertions.Expect(_Fact(top, _OriginFact)).ToHaveTextAsync("rest", new() { UseInnerText = true });
        _ = await Shells.RunAsync(sample, "sample.secret.set", "{\"secret\":\"hunter2\"}");
        await Assertions.Expect(top.Locator(".ni-entry-title")).ToHaveTextAsync("sample.secret.set");
        await _OpenDetailsAsync(top);
        await Assertions.Expect(_Panel(Page).Locator("dd[data-field=name]")).ToHaveTextAsync("sample.secret.set");
        string[] secret = await _TreeLinesAsync(Page);

        await Assert.That(ui).IsEquivalentTo(["ui", "sample.counter.add", "ok"], CollectionOrdering.Matching);
        await Assert.That(addParameters).IsEquivalentTo(["amount:1"], CollectionOrdering.Matching)
            .Because(string.Join(" ¦ ", addParameters.Select(static l => "[" + l + "]")));
        await Assert.That(secret).IsEquivalentTo(["secret:\"***\""], CollectionOrdering.Matching);
    }

    #endregion

    #region Outcome as state, origin as colored fact, parameters as a structure, Copy, hint

    [Test, Property("Card", "TEST-CMD-PAGE-ROWS")]
    public async Task OutcomeIsTheStateOriginAColoredFactAndTheDetailsFoldTheParametersAndCopyThem()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Page.SetViewportSizeAsync(1920, 1080);

        // The user adds to the counter; an agent sends a call that is refused, and a call with nested parameters
        // (refused for its
        // extra member, logged with every parameter).
        const string Nested = "{\"text\":\"hi\",\"nested\":{\"inner\":{\"a\":1,\"b\":\"two\"},\"list\":[1,2]}}";
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Page.Locator("[data-counter-add]").ClickAsync();
        using JsonDocument refusedAnswer = await sample.PostCommandAsync("sample.counter.add", "{\"amount\":\"x\"}");
        using JsonDocument nestedAnswer = await sample.PostCommandAsync("sampleplugin.emit", Nested);
        await ListPageJourneys.OpenAsync(Page, sample, "commands");

        // The window's call: ok as stripe and word in the done tone, origin ui. The refused call: refused with its
        // code, origin rest.
        ILocator add = _WithOutcome(Page, "sample.counter.add", "ok").Filter(new() { Has = Page.Locator(".ni-entry-fact", new() { HasTextRegex =
            _OriginText("ui") }) });
        ILocator refused = _WithOutcome(Page, "sample.counter.add", "refused");
        await Assertions.Expect(add).ToHaveCountAsync(1);
        await Assertions.Expect(refused).ToHaveCountAsync(1);
        string[] addParts = await _PartsAsync(add);
        string[] refusedParts = await _PartsAsync(refused);
        string[] addFacts = [.. (await add.Locator(".ni-entry-fact").AllInnerTextsAsync()).Select(static fact => fact.Trim())];
        string refusedOrigin = (await _Fact(refused, _OriginFact).InnerTextAsync()).Trim();
        int pills = await Page.Locator(".ni-list-row [data-test=entry-mark], .ni-list-row .ni-entry .ni-chip").CountAsync();

        // Each origin word in its own color of the data palette, the same on its filter chip, whose word stays. The
        // pointer rests off
        // the chips first: it stayed where the counter's Add button was, and a hovered chip takes the plain chip color.
        await Page.Mouse.MoveAsync(0, 0);
        await Assertions.Expect(_OriginChip(Page, "rest")).ToBeVisibleAsync();
        string[] originColors = [await _TextColorAsync(_Fact(add, _OriginFact)), await _TextColorAsync(_Fact(refused,
            _OriginFact)),
            await _TextColorAsync(_OriginChip(Page, "ui")), await _TextColorAsync(_OriginChip(Page, "rest")),
            await _TokenColorAsync(Page, "--data-1"), await _TokenColorAsync(Page, "--data-2")];
        string[] chipWords = [(await _OriginChip(Page, "ui").Locator(".ni-narrow-label").InnerTextAsync()).Trim(),
            (await _OriginChip(Page, "rest").Locator(".ni-narrow-label").InnerTextAsync()).Trim()];

        // The nested call's details: one property per line, names and string values in different colors.
        ILocator nested = _WithOutcome(Page, "sampleplugin.emit", "refused");
        await Assertions.Expect(nested).ToHaveCountAsync(1);
        await _OpenDetailsAsync(nested);
        string[] lines = await _TreeLinesAsync(Page);
        string[] colors = await _Parameters(Page).EvaluateAsync<string[]>(
            "dd => [getComputedStyle(dd.querySelector('.ni-json-name')).color, getComputedStyle(dd.querySelector('.ni-json-string')).color]");

        // Folding one object hides its lines: by a click, then by the arrow keys with a visible focus ring.
        ILocator fold = _Parameters(Page).Locator("[data-test=json-fold][data-path='$/1']");
        ILocator innerName = _Parameters(Page).Locator(".ni-json-name", new() { HasTextRegex = new Regex("^inner$") });
        await Assertions.Expect(fold).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(innerName).ToHaveCountAsync(1);
        await fold.ClickAsync();
        await Assertions.Expect(fold).ToHaveAttributeAsync("aria-expanded", "false");
        int innerAfterClick = await innerName.CountAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(fold).ToHaveAttributeAsync("aria-expanded", "true");
        int innerAfterRight = await innerName.CountAsync();
        bool ring = await fold.EvaluateAsync<bool>(
            "b => b === document.activeElement && b.matches(':focus-visible') && (getComputedStyle(b).outlineStyle !== 'none' || getComputedStyle(b).boxShadow !== 'none')");
        await Page.Keyboard.PressAsync("ArrowLeft");
        await Assertions.Expect(fold).ToHaveAttributeAsync("aria-expanded", "false");
        int innerAfterLeft = await innerName.CountAsync();

        // Copy puts the complete JSON as the log keeps it on the clipboard stand-in, with a toast.
        string copied = await _CopyParametersAsync(Page);
        await Assertions.Expect(Page.Locator("#ni-toast")).ToContainTextAsync("Copied");
        JsonElement[] emitLog = await _LogAsync(sample, "sampleplugin.emit");
        string logged = emitLog.Length == 0
            ? "missing"
            : emitLog[0].GetProperty("parametersJson").GetString() ?? "null";

        // The hint names both limits and the current count, which grows with the next call.
        await Assertions.Expect(Page.Locator("[data-test=commands-hint]")).ToHaveTextAsync(_Hint);
        _ = await Page.WaitForFunctionAsync(
            "() => { const hint = document.querySelector('[data-test=commands-hint]')?.textContent ?? ''; const m = hint.match(/· ([\\d\\s,.\\u00a0\\u202f]+) now/);"
            + " const list = document.querySelector('.ni-list'); return m !== null && list !== null && Number(m[1].replace(/\\D/g, '')) === Number(list.dataset.count); }");
        long countBefore = await _HintCountAsync(Page);
        _ = await Shells.RunAsync(sample, "app.status");
        _ = await Page.WaitForFunctionAsync(
            "(before) => { const m = (document.querySelector('[data-test=commands-hint]')?.textContent ?? '').match(/· ([\\d\\s,.\\u00a0\\u202f]+) now/);"
            + " return m !== null && Number(m[1].replace(/\\D/g, '')) > before; }", countBefore);

        await Assert.That(refusedAnswer.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
        await Assert.That(addParts.Length).IsEqualTo(6).Because(string.Join('|', addParts));
        await Assert.That(addParts[..3]).IsEquivalentTo(["done", "ok", "sample.counter.add"], CollectionOrdering.Matching);
        await Assert.That(addParts[4]).IsEqualTo("true").Because("stripe and outcome word in the outcome's color, as on Jobs and Messages");
        await Assert.That(addFacts.Length).IsEqualTo(3).Because(string.Join('|', addFacts));
        await Assert.That(_Time.IsMatch(addFacts[0])).IsTrue().Because(addFacts[0]);
        await Assert.That(addFacts[1]).IsEqualTo("ui");
        await Assert.That(Regex.IsMatch(addFacts[2], "^\\d+ ms$")).IsTrue().Because(addFacts[2]);
        await Assert.That(refusedParts[..4]).IsEquivalentTo(["warning", "refused", "sample.counter.add", "InvalidParameters"], CollectionOrdering.Matching);
        await Assert.That(refusedParts[4]).IsEqualTo("true").Because("stripe and outcome word in the outcome's color");
        await Assert.That(refusedOrigin).IsEqualTo("rest");
        await Assert.That(pills).IsEqualTo(0).Because("no entry carries a pill");
        string colorParts = string.Join(" | ", originColors);
        await Assert.That(originColors[0]).IsNotEqualTo(originColors[1]).Because("ui and rest each in a color of its own: " + colorParts);
        await Assert.That(originColors[0]).IsEqualTo(originColors[4]).Because("ui in palette color 1: " + colorParts);
        await Assert.That(originColors[1]).IsEqualTo(originColors[5]).Because("rest in palette color 2: " + colorParts);
        await Assert.That(originColors[2]).IsEqualTo(originColors[0]).Because("the ui chip in the color of the ui entries: " + colorParts);
        await Assert.That(originColors[3]).IsEqualTo(originColors[1]).Because("the rest chip in the color of the rest entries: " + colorParts);
        await Assert.That(chipWords).IsEquivalentTo(["ui", "rest"], CollectionOrdering.Matching);
        await Assert.That(lines).IsEquivalentTo(["text:\"hi\"", "nested:", "inner:{2}", "list:[2]"],
            CollectionOrdering.Matching);
        await Assert.That(colors[0]).IsNotEqualTo(colors[1]).Because("names and values in different colors");
        await Assert.That(innerAfterClick).IsEqualTo(0);
        await Assert.That(innerAfterRight).IsEqualTo(1);
        await Assert.That(ring).IsTrue().Because("the fold button shows its focus ring after a key");
        await Assert.That(innerAfterLeft).IsEqualTo(0);
        await Assert.That(copied).IsEqualTo(Nested);
        await Assert.That(logged).IsEqualTo(Nested);
    }

    #endregion

    #region Refused, cancelled, failed with codes

    [Test, Property("Card", "TEST-CMD-PAGE-OUTCOMES")]
    public async Task RefusedCancelledAndFailedShowTheirOutcomeCodeAndParameters()
    {
        // A request timer of 2 s ends the held test.counter.slow call: the agent's request gives up and the call's
        // token fires.
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set, "--set", "agent.requestTime=2 s");
        await Shells.WaitSettledAsync(sample);
        // The answers are refusals by design; the log below is what the seed checks.
        using JsonDocument refusedAnswer = await sample.PostCommandAsync("sample.counter.add", "{\"amount\":\"x\"}");
        using JsonDocument cancelledAnswer = await sample.PostCommandAsync("test.counter.slow", "{\"gate\":\"never\"}");
        using JsonDocument failedAnswer = await sample.PostCommandAsync("sample.counter.fail", "{}");

        // Wait until the pipeline finished unwinding the timed-out test.counter.slow call and wrote its log entry:
        // AgentLimitsMiddleware
        // answers HTTP 408 as soon as the 2 s request token fires, before CommandPipeline appends the entry to
        // CommandLog.
        Stopwatch settle = Stopwatch.StartNew();
        JsonElement[] slowLog = await _LogAsync(sample, "test.counter.slow");
        while (slowLog.Length == 0 && settle.Elapsed < TimeSpan.FromSeconds(5))
        {
            await Task.Yield();
            slowLog = await _LogAsync(sample, "test.counter.slow");
        }

        JsonElement[] refusedLog = await _LogAsync(sample, "sample.counter.add");
        JsonElement[] failLog = await _LogAsync(sample, "sample.counter.fail");
        if (failLog.Length != 1 || slowLog.Length != 1
            || !refusedLog.Any(static entry => string.Equals(entry.GetProperty("outcome").GetString(), "refused", StringComparison
                .OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                Invariant($"The seed did not log all three calls: fail {failLog.Length}, slow {slowLog.Length}."));
        }

        string failCode = failLog[0].GetProperty("error").GetString() ?? string.Empty;
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "commands");

        // Each entry: its outcome word in the outcome color, the code where it has one, its parameters in its details.
        ILocator refusedEntry = _WithOutcome(Page, "sample.counter.add", "refused");
        ILocator cancelledEntry = _WithOutcome(Page, "test.counter.slow", "cancelled");
        ILocator failedEntry = _WithOutcome(Page, "sample.counter.fail", "failed");
        await Assertions.Expect(refusedEntry).ToHaveCountAsync(1);
        await Assertions.Expect(cancelledEntry).ToHaveCountAsync(1);
        await Assertions.Expect(failedEntry).ToHaveCountAsync(1);
        string[] refusedParts = await _PartsAsync(refusedEntry);
        string[] cancelledParts = await _PartsAsync(cancelledEntry);
        string[] failedParts = await _PartsAsync(failedEntry);
        await _OpenDetailsAsync(refusedEntry);
        string[] refusedParameters = await _TreeLinesAsync(Page);
        await _OpenDetailsAsync(cancelledEntry);
        await Assertions.Expect(_Panel(Page).Locator("dd[data-field=name]")).ToHaveTextAsync("test.counter.slow");
        string[] cancelledParameters = await _TreeLinesAsync(Page);
        await _OpenDetailsAsync(failedEntry);
        await Assertions.Expect(_Panel(Page).Locator("dd[data-field=name]")).ToHaveTextAsync("sample.counter.fail");
        string[] failedParameters = await _TreeLinesAsync(Page);

        await Assert.That(refusedParts[1..5]).IsEquivalentTo(["refused", "sample.counter.add", "InvalidParameters", "true"], CollectionOrdering.Matching);
        await Assert.That(string.Join("|", cancelledParts[1..5])).IsEqualTo("cancelled|test.counter.slow||true");
        await Assert.That(failedParts[1..3]).IsEquivalentTo(["failed", "sample.counter.fail"], CollectionOrdering.Matching);
        await Assert.That(failedParts[4]).IsEqualTo("true");
        await Assert.That(new[] { refusedParts[0], cancelledParts[0], failedParts[0] }.Distinct().Count()).IsEqualTo(3)
            .Because("each outcome has its own tone");
        // The page names the code as the Done-when does (InvalidParameters); commands.log writes the same code in its
        // JSON enum form.
        await Assert.That(failedParts[3]).IsEqualTo(failCode, StringComparison.OrdinalIgnoreCase).Because("the failed entry names its error code");
        await Assert.That(refusedParameters).IsEquivalentTo(["amount:\"x\""], CollectionOrdering.Matching);
        await Assert.That(cancelledParameters).IsEquivalentTo(["gate:\"never\""], CollectionOrdering.Matching);
        await Assert.That(failedParameters).IsEmpty().Because("an empty object has no property line");
    }

    #endregion

    #region 4 KiB boundary, mark, agent read

    [Test, Property("Card", "TEST-CMD-PAGE-SHORTENED")]
    public async Task ParametersOverTheEntrySizeCarryTheMarkAndAgentsReadIt()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", "commands.logEntrySize=4 KiB");
        await Shells.WaitSamplePluginStartedAsync(sample);

        // Exactly 4,096 bytes: 680 escaped '<' (6 bytes each) and 5 letters, 685 characters, within the command's
        // 1,000. 10,240 bytes:
        // 10,229 letters; the command refuses that text, and the log keeps its parameters all the same.
        string atLimit = new string('<', 680) + "aaaaa";
        string over = new('b', 10_229);
        if (_LoggedBytes(atLimit) != 4_096 || _LoggedBytes(over) != 10_240)
        {
            throw new InvalidOperationException(Invariant($"The seed sizes are {_LoggedBytes(atLimit)} and {_LoggedBytes(over)} bytes."));
        }

        _ = await Shells.RunAsync(sample, "sampleplugin.emit", JsonSerializer.Serialize(new { text = atLimit }));
        using JsonDocument refusedAnswer = await sample.PostCommandAsync("sampleplugin.emit", JsonSerializer.Serialize(new { text =
            over }));
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "commands");

        // At the limit: no mark. Over it: the details' mark names both sizes and says the command ran with its full
        // parameters.
        ILocator atLimitEntry = _WithOutcome(Page, "sampleplugin.emit", "ok");
        ILocator overEntry = _WithOutcome(Page, "sampleplugin.emit", "refused");
        await Assertions.Expect(atLimitEntry).ToHaveCountAsync(1);
        await Assertions.Expect(overEntry).ToHaveCountAsync(1);
        await _OpenDetailsAsync(atLimitEntry);
        await Assertions.Expect(_Parameters(Page).Locator("[data-test=json-tree]")).ToBeVisibleAsync();
        int atLimitMarks = await _Parameters(Page).Locator("[data-test=parameters-shortened]").CountAsync();
        await _OpenDetailsAsync(overEntry);
        ILocator mark = _Parameters(Page).Locator("[data-test=parameters-shortened]");
        await Assertions.Expect(mark).ToBeVisibleAsync();
        string markText = (await mark.InnerTextAsync()).Trim();

        // The agent read: the second entry shortened with its original size, the first not shortened.
        JsonElement[] log = await _LogAsync(sample, "sampleplugin.emit");
        List<string> reads = [];
        foreach (JsonElement entry in log)
        {
            string shortened = entry.TryGetProperty("parametersShortened", out JsonElement flag)
                ? flag.ValueKind.ToString()
                : "missing";
            string bytes = entry.TryGetProperty("parametersBytes", out JsonElement size)
                ? size.GetRawText()
                : "missing";
            reads.Add(Invariant($"{entry.GetProperty("outcome").GetString()} shortened={shortened} bytes={bytes}"));
        }

        await Assert.That(atLimitMarks).IsEqualTo(0);
        await Assert.That(markText).Contains(_ShortenedSizes);
        await Assert.That(markText).Contains(_RanFull);
        await Assert.That(reads).Contains("refused shortened=True bytes=10240").Because(string.Join(',', reads));
        await Assert.That(reads.Any(static read => read.StartsWith("ok shortened=False", StringComparison.Ordinal))).IsTrue()
            .Because(string.Join(',', reads));
    }

    #endregion

    #region Hostile, large, and deep parameters

    [Test, Property("Card", "TEST-CMD-PAGE-PARAMETERS-HOSTILE")]
    public async Task HostileLargeAndDeepParametersOpenFastAsTextAndAShortenedCallKeepsItsMark()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", "commands.logEntrySize=off");
        await Shells.WaitSamplePluginStartedAsync(sample);

        // The markup as a name and as a value, one string of 100,000 characters, and an object nested so the document
        // reaches 64
        // levels, the most the log and the panel read. The command refuses the extra members; the log keeps every
        // parameter.
        string longText = new('q', 100_000);
        string deep = string.Concat(Enumerable.Repeat("{\"level\":", 62)) + "{}" + new string('}', 62);
        string hostile = "{" + JsonSerializer.Serialize(_Markup) + ":" + JsonSerializer.Serialize(_Markup) + ",\"long\":\"" + longText
            + "\",\"deep\":" + deep + "}";
        using (JsonDocument check = JsonDocument.Parse(hostile, new JsonDocumentOptions { MaxDepth = 64 }))
        {
            _ = check.RootElement;
        }

        using JsonDocument hostileAnswer = await sample.PostCommandAsync("sampleplugin.emit", hostile);
        JsonElement[] hostileLog = await _LogAsync(sample, "sampleplugin.emit");
        string logged = hostileLog.Length == 0
            ? "missing"
            : hostileLog[0].GetProperty("parametersJson").GetString() ?? "null";

        // A second call of 10 KiB with the limit back at 4 KiB; commands.log returns it shortened.
        _ = await Shells.RunAsync(sample, "settings.set", "{\"scope\":\"application\",\"key\":\"commands.logEntrySize\",\"value\":\"4 KiB\"}");
        _ = await Shells.RunAsync(sample, "settings.apply", "{\"scope\":\"application\"}");
        string over = new('b', 10_229);
        using JsonDocument overAnswer = await sample.PostCommandAsync("sampleplugin.emit", JsonSerializer.Serialize(new { text =
            over }));
        JsonElement[] log = await _LogAsync(sample, "sampleplugin.emit");
        bool agentMark = log.Length > 0 && log[0].GetProperty("parametersShortened").GetBoolean() && log[0].GetProperty("parametersBytes").GetInt64()
            == 10_240;

        System.Runtime.CompilerServices.StrongBox<int> dialogs = _CountDialogs(Page);
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "commands");

        // Newest first: the shortened call above the hostile one.
        ILocator calls = _WithOutcome(Page, "sampleplugin.emit", "refused");
        await Assertions.Expect(calls).ToHaveCountAsync(2);
        ILocator entry = calls.Nth(1);

        // The hostile call's details open within one second of Details in its menu, with the markup as text, the long
        // string in its own
        // scroll area, the deep levels folded.
        await ListPageJourneys.OpenMenuAsync(entry);
        Stopwatch watch = Stopwatch.StartNew();
        await ListPageJourneys.MenuItem(Page, "Details").ClickAsync();
        await Assertions.Expect(_Parameters(Page).Locator("pre.ni-json-long")).ToBeVisibleAsync(new() { Timeout = 5_000 });
        TimeSpan opened = watch.Elapsed;
        string[] names = [.. (await _Parameters(Page).Locator(".ni-json-name").AllTextContentsAsync())];
        string[] strings = [.. (await _Parameters(Page).Locator(".ni-json-string").AllTextContentsAsync())];
        int images = await Page.EvaluateAsync<int>("() => document.querySelectorAll('img[src=\"x\"], [data-test=details-panel] img').length");
        string[] longArea = await _Parameters(Page).Locator("pre.ni-json-long").EvaluateAsync<string[]>(
            "p => [String(p.textContent.length), getComputedStyle(p).overflowY, String(p.scrollHeight > p.clientHeight), String(p.scrollWidth <= p.clientWidth + 1)]");
        string[] folds = await _Parameters(Page).Locator("[data-test=json-fold]").EvaluateAllAsync<string[]>(
            "buttons => buttons.map((b) => b.dataset.path + '=' + b.getAttribute('aria-expanded'))");
        int sideways = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        string copied = await _CopyParametersAsync(Page);

        // The shortened call's details carry the mark.
        await _OpenDetailsAsync(calls.First);
        ILocator mark = _Parameters(Page).Locator("[data-test=parameters-shortened]");
        await Assertions.Expect(mark).ToBeVisibleAsync();
        string markText = (await mark.InnerTextAsync()).Trim();

        await Assert.That(hostileAnswer.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
        await Assert.That(opened).IsLessThanOrEqualTo(TimeSpan.FromSeconds(1)).Because(Invariant(
            $"the details opened after {opened.TotalMilliseconds:F0} ms"));
        await Assert.That(names).Contains(_Markup);
        await Assert.That(strings).Contains("\"" + _Markup + "\"");
        await Assert.That(images).IsEqualTo(0);
        await Assert.That(Volatile.Read(ref dialogs.Value)).IsEqualTo(0);
        await Assert.That(longArea).IsEquivalentTo(["100000", "auto", "true", "true"], CollectionOrdering.Matching);
        await Assert.That(folds).Contains("$/2=true").Because(string.Join(',', folds));
        await Assert.That(folds).Contains("$/2/0=false").Because(string.Join(',', folds));
        await Assert.That(folds.Length).IsLessThanOrEqualTo(3).Because("only the open levels render: " + string.Join(',', folds));
        await Assert.That(sideways).IsLessThanOrEqualTo(0);
        await Assert.That(copied).IsEqualTo(logged);
        await Assert.That(copied.Length).IsGreaterThan(100_000);
        await Assert.That(markText).StartsWith(_ShortenedWord);
        await Assert.That(markText).Contains(_ShortenedSizes);
        await Assert.That(markText).Contains(_RanFull);
        await Assert.That(agentMark).IsTrue().Because("commands.log returns the same mark");
    }

    #endregion
}
