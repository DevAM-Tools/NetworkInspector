// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The Messages page as an entry list: one counted entry per repeated message with its type, count, arrivals,
/// text, source,
/// and instance; Copy and Delete in each entry's menu, Copy all and a Clear all in two presses; the empty sentence,
/// current counts, the
/// phone card form, plugin markup shown as text, and the mark of a message that arrived again after a delete.</summary>
/// <remarks>Host effect: Contained. Each test runs the sample in the test process and drives headless Edge; the
/// clipboard is the in-page
/// stand-in (<see cref="PageClipboard"/>), so the person's clipboard stays untouched. Sync: the hooks of
/// Components/Pages/MessagesPage.razor (messages-page, messages-hint, data-tool messages-copy-all, messages-clear,
/// messages-clear-cancel), of Lists/EntryList.razor (ni-entry, data-tone, ni-entry-state, ni-entry-title,
/// ni-entry-detail, ni-entry-fact
/// with data-fact-index, entry-mark, ni-entry-empty, list-more), the entry's menu (<see cref="ListPageJourneys"/>), of
/// Components/Shared/InstanceBadge (instance-badge), of Components/Shared/DetailsPanel.razor (details-panel,
/// dd[data-field]), and the
/// texts of BaseTexts named at each constant.</remarks>
[Category("Slow")] // Slow by design: a browser and in-process samples.
public sealed class MessagesPageTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The hint line above the list, in English. Sync: <c>BaseTexts.MessagesHint</c>.</summary>
    private const string _HintText = "Newest first · counts update within a second · first and latest arrival";

    /// <summary>The empty sentence, in English. Sync: <c>BaseTexts.MessagesEmpty</c>.</summary>
    private const string _EmptyText = "No messages. New ones appear here; the Messages entry of the page rail counts errors and warnings.";

    /// <summary>
    /// The reason of a disabled Copy all and Clear all, in English. Sync: <c>BaseTexts.NoMessages</c>.
    /// </summary>
    private const string _NoMessages = "No messages";

    /// <summary>The tooltip of the arrival fact, in English. Sync: <c>BaseTexts.ArrivalTip</c>.</summary>
    private const string _ArrivalTip = "First · latest arrival";

    /// <summary>
    /// The tooltip of Details in an entry's menu, in English. Sync: <c>BaseTexts.ShowEntryDetails</c>.
    /// </summary>
    private const string _DetailsTip = "Show the details of this entry";

    /// <summary>The toast of the list's Copy of one entry, in English. Sync: <c>BaseTexts.ListCopied</c>.</summary>
    private const string _CopiedOne = "Copied 1 row.";

    /// <summary>The tooltip of an entry's Delete, in English. Sync: <c>BaseTexts.MessageDeleteTip</c>.</summary>
    private const string _DeleteTip = "Delete this message; the next equal message starts a new entry";

    /// <summary>The tooltip of Copy all, in English. Sync: <c>BaseTexts</c> (Copy all tooltip).</summary>
    private const string _CopyAllTip = "Copy all messages, one line each";

    /// <summary>The words the delete toast must hold, in English. Sync: <c>BaseTexts.MessageDeleted</c>.</summary>
    private const string _DeletedToastWords = "the next equal message starts a new entry";

    /// <summary>The returned mark, in English. Sync: <c>BaseTexts.ReturnedMark</c>.</summary>
    private const string _ReturnedMark = "new";

    /// <summary>The tooltip of the returned mark, in English. Sync: <c>BaseTexts.ReturnedMarkTip</c>.</summary>
    private const string _ReturnedMarkTip = "Arrived again after it was deleted";

    /// <summary>
    /// The note at the end of a bounded tooltip, in English. Sync: <c>BaseTexts.TooltipContinues</c>.
    /// </summary>
    private const string _TipContinues = "… the text continues.";

    /// <summary>The most characters a tooltip shows before the note. Sync: <c>tipChars</c> of shell.js.</summary>
    private const int _TipChars = 600;

    /// <summary>One arrival time or <c>first · latest</c> as an entry shows it: a time of the current day as its time
    /// of day, an older
    /// one with its date (DisplayFormat.TimeOfDayOrFull).</summary>
    private static readonly Regex _Arrival = new("^(\\d{4}-\\d\\d-\\d\\d )?\\d\\d:\\d\\d:\\d\\d( · (\\d{4}-\\d\\d-\\d\\d )?\\d\\d:\\d\\d:\\d\\d)?$");

    /// <summary>Two arrival times as an entry shows them: <c>first · latest</c>.</summary>
    private static readonly Regex _TwoArrivals = new("^(\\d{4}-\\d\\d-\\d\\d )?\\d\\d:\\d\\d:\\d\\d · (\\d{4}-\\d\\d-\\d\\d )?\\d\\d:\\d\\d:\\d\\d$");

    /// <summary>One time with its date, as the copy line and the details keep it.</summary>
    private static readonly Regex _FullTime = new("^\\d{4}-\\d\\d-\\d\\d \\d\\d:\\d\\d:\\d\\d$");

    /// <summary>The parts of one entry row, separated by <c>|</c>: tone, state word, title, detail, whether the stripe
    /// has the tone's
    /// color, whether the detail is muted, then each fact by its <c>data-fact-index</c>; <c>no entry</c> for a row
    /// without entry.
    /// The colors are computed from the tokens on a probe, so a theme value change keeps the test valid.</summary>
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
          const tokens = { info: '--accent-text', warning: '--busy', failed: '--bad-line' };
          const entry = row.querySelector('.ni-entry');
          if (!entry) {
            return 'no entry';
          }

          const text = (selector) => entry.querySelector(selector)?.textContent.trim() ?? '';
          const stripe = getComputedStyle(entry.querySelector('.ni-entry-stripe')).borderLeftColor;
          const word = entry.querySelector('.ni-entry-state');
          const tone = color(tokens[entry.dataset.tone] ?? '--none');
          const detail = entry.querySelector('.ni-entry-detail');
          const facts = [...entry.querySelectorAll('.ni-entry-fact[data-fact-index]')]
            .sort((a, b) => Number(a.dataset.factIndex) - Number(b.dataset.factIndex)).map((fact) => fact.innerText.trim());
          return [entry.dataset.tone, text('.ni-entry-state'), text('.ni-entry-title'), text('.ni-entry-detail'),
            stripe === tone && word !== null && getComputedStyle(word).color === tone, detail ?getComputedStyle(detail).color === color('--muted') : false,
            ...facts].join('|');
        }
        """;

    /// <summary>The lines one card takes (parts whose vertical centers lie within 6 px share a line) and whether its
    /// state word shows,
    /// separated by <c>|</c>.</summary>
    private const string _CardScript = """
        (row) => {
          const shows = (element) => element !== null && element.getBoundingClientRect().height > 0 && element.checkVisibility();
          const center = (element) => { const box = element.getBoundingClientRect(); return box.top + box.height / 2; };
          const entry = row.querySelector('.ni-entry');
          if (!entry) {
            return 'no entry';
          }

          const parts = ['.ni-entry-state', '.ni-entry-title', '.ni-entry-detail', '.ni-entry-facts', '.ni-tool-row',
            '[data-test=instance-badge]', '[data-test=entry-mark]'].map((selector) => entry.querySelector(selector)).filter(shows);
          const lines = [];
          for (const part of parts) {
            const middle = center(part);
            if (!lines.some((line) => Math.abs(line - middle) < 6)) {
              lines.push(middle);
            }
          }

          return [lines.length, shows(entry.querySelector('.ni-entry-state'))].join('|');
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

    /// <summary>The ready row whose entry title is exactly <paramref name="title"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="title">The entry title (the message text).</param>
    /// <returns>The locator.</returns>
    private static ILocator _Entry(IPage page, string title) =>
        _Rows(page).Filter(new() { Has = page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^" + Regex.Escape(title)
            + "$") }) });

    /// <summary>One fact of an entry row by its position.</summary>
    /// <param name="row">The row.</param>
    /// <param name="index">0 for the count, 1 for the arrivals.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Fact(ILocator row, int index) => row.Locator(Invariant($".ni-entry-fact[data-fact-index='{index}']"));

    /// <summary>A text expectation on the shown text: a fact's element also holds its name (EntryList.FactNames), which
    /// only the card
    /// form shows, so a row's fact reads as its value only through its rendered text.</summary>
    private static readonly LocatorAssertionsToHaveTextOptions _Shown = new() { UseInnerText = true };

    /// <summary>The value of one field in the details panel.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="field">The field id, for example <c>stack</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Field(IPage page, string field) => page.Locator(Invariant($"[data-test=details-panel] dd[data-field={field}]"));

    /// <summary>The badge of the page rail entry of Messages.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _RailBadge(IPage page) => Shells.Entry(page, "messages").Locator(".ni-badge");

    /// <summary>The parts of one entry row (<see cref="_PartsScript"/>), split.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The parts.</returns>
    private static async Task<string[]> _PartsAsync(ILocator row) => (await row.EvaluateAsync<string>(_PartsScript))
        .Split('|');

    /// <summary>Removes every message of the start, so a test sees only its own.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    private static async Task _ClearAsync(UiSample sample)
    {
        using JsonDocument cleared = await sample.PostCommandAsync("messages.clear", "{}", "confirm=true");
        UiSample.ThrowUnlessOk(cleared);
    }

    /// <summary>The start of the Error the Faulty Parts test plugin's status item emits once per run, when a window
    /// first renders the
    /// status bar.
    /// Sync: StatusBar.razor.cs (<c>Status item {id} failed: …</c>), FaultyPartsPlugin (<c>faulty.status</c>).
    /// </summary>
    private const string _FaultyStatusText = "Status item faulty.status failed";

    /// <summary>The <c>--set</c> value that turns <c>messages.stackTraces</c> on for the run, so an error keeps its
    /// stack trace (off by
    /// default); the key is the one an agent or a person sets.</summary>
    private const string _StackTracesOn = "messages.stackTraces=true";

    /// <summary>Starts the sample with the agent test plugin, clears the start messages, and emits the messages of
    /// TEST-MSG-PAGE-ENTRIES: the Error <c>Sample failed</c> from the source <c>Sample plugin</c> with a thrown
    /// exception for counter 1,
    /// five times, then one Info <c>Sample plugin recovered</c> without instance.</summary>
    /// <param name="page">The browser page that renders the window once before the seed.</param>
    /// <param name="stackTraces">Whether the run starts with <c>messages.stackTraces</c> on, so the error keeps its
    /// stack trace; off
    /// like the default otherwise.</param>
    /// <returns>The sample.</returns>
    /// <remarks>The agent test plugin's assembly also holds the Faulty Parts plugin, and no setting loads one plugin of
    /// an assembly alone:
    /// its status item emits one Error per run when a window first renders. So the window renders first, that Error
    /// arrives and is
    /// cleared, and only then the seed runs; the page opened again shows exactly the two seeded entries, which proves
    /// the item does
    /// not emit again.</remarks>
    private static async Task<UiSample> _StartWithEntriesAsync(IPage page, bool stackTraces = false)
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        UiSample sample = stackTraces
            ? await Shells.StartAcceptedAsync("--set", plugins.Set, "--set", _StackTracesOn)
            : await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);

        // The first window renders the status bar: the faulty item's one Error of this run arrives, then everything is
        // cleared.
        await ListPageJourneys.OpenAsync(page, sample, "messages");
        ILocator faulty = _Rows(page).Filter(new() { Has = page.Locator(".ni-entry-title", new() { HasText = _FaultyStatusText }) });
        await Assertions.Expect(faulty).ToHaveCountAsync(1);
        await _ClearAsync(sample);
        await ListPageJourneys.CountAsync(page, 0);

        // The seed of the card.
        _ = await Shells.RunAsync(sample, "test.messages.raise",
            "{\"text\":\"Sample failed\",\"source\":\"Sample plugin\",\"count\":5,\"exception\":\"sample failure\",\"instance\":\"counter:1\"}");
        _ = await Shells.RunAsync(sample, "test.messages.raise", "{\"text\":\"Sample plugin recovered\",\"source\":\"Sample plugin\",\"type\":\"info\"}");

        // The window rendered again: the two seeded entries and nothing from the faulty item.
        await ListPageJourneys.OpenAsync(page, sample, "messages");
        await ListPageJourneys.CountAsync(page, 2);
        await Assertions.Expect(faulty).ToHaveCountAsync(0);
        return sample;
    }

    /// <summary>Empties the clipboard stand-in, clicks a tool that copies, and returns the text once the page wrote
    /// it.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="tool">The tool.</param>
    /// <returns>The copied text with <c>\n</c> line ends.</returns>
    private static Task<string> _CopyAsync(IPage page, ILocator tool) => _CopyAsync(page, () => tool.ClickAsync());

    /// <summary>Empties the clipboard stand-in, runs a copy, and returns the text once the page wrote it.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="copy">The copy: a tool's click or an entry's menu.</param>
    /// <returns>The copied text with <c>\n</c> line ends.</returns>
    private static async Task<string> _CopyAsync(IPage page, Func<Task> copy)
    {
        await PageClipboard.WriteAsync(page, string.Empty);
        await copy();
        _ = await PageClipboard.WaitForTextAsync(page);
        return (await PageClipboard.ReadAsync(page)).ReplaceLineEndings("\n");
    }

    /// <summary>The tooltip of an action in the open menu: its own, or for the list's Copy the tooltip of its submenu's
    /// Text (the line it
    /// copies).</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="label">The action's label.</param>
    /// <returns>The tooltip, or null for none.</returns>
    private static Task<string?> _MenuTipAsync(IPage page, string label)
    {
        ILocator item = ListPageJourneys.MenuItem(page, label);
        return label == "Copy"
            ? ListPageJourneys.Menu(page).Locator(".ni-context-submenu [role=menuitem]", new() { HasText = "Text" }).GetAttributeAsync("data-tip")
            : item.GetAttributeAsync("data-tip");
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

    #endregion

    #region Collapse of a burst

    [Test, Property("Card", "TEST-MSG-EMIT")]
    public async Task BurstCollapsesToOneRowCountedThousand()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("Burst");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        ILocator rows = _Rows(Page).Filter(new() { HasText = "Disk slow" });
        await Assertions.Expect(rows).ToHaveCountAsync(1);
        string count = (await _Fact(rows, 0).InnerTextAsync()).Trim();
        string[] arrivals = (await _Fact(rows, 1).InnerTextAsync()).Trim().Split(" · ");
        string source = (await rows.Locator(".ni-entry-detail").InnerTextAsync()).Trim();

        await Assert.That(count).IsEqualTo("1 000");
        await Assert.That(string.CompareOrdinal(arrivals[^1], arrivals[0])).IsGreaterThanOrEqualTo(0);
        // A plugin's message source carries its plugin first (no plugin can pose as another source).
        await Assert.That(source).IsEqualTo("plugin Burst Plugin: Burst Plugin");
    }

    #endregion

    #region Rail counter, details, copy, delete, clear

    [Test, Property("Card", "TEST-MSG-PAGE")]
    public async Task RailCounterDetailsCopyDeleteAndTwoPressClear()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await _ClearAsync(sample);
        _ = await Shells.RunAsync(sample, "sampleplugin.fail");
        await Assertions.Expect(_RailBadge(Page)).ToHaveTextAsync("1");

        // Messages: both entries newest first; the open page marks them seen, so the rail counter goes.
        await Shells.Entry(Page, "messages").ClickAsync();
        await Page.Locator("[data-test=messages-page]").WaitForAsync();
        ILocator error = _Entry(Page, "Sample failed");
        ILocator info = _Entry(Page, "Sample plugin recovered");
        await Assertions.Expect(error).ToHaveAttributeAsync("data-index", "1");
        await Assertions.Expect(info).ToHaveAttributeAsync("data-index", "0");
        string[] errorParts = await _PartsAsync(error);
        string[] infoParts = await _PartsAsync(info);
        await Assertions.Expect(_RailBadge(Page)).ToHaveCountAsync(0);

        // The error's details show the exception.
        await error.ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(_Field(Page, "exception")).ToContainTextAsync("sample failure");

        // Copy in the entry's menu puts its line on the clipboard.
        string copied = await _CopyAsync(Page, () => ListPageJourneys.CopyFromMenuAsync(error));

        // Delete removes the error; Clear all asks with its first press and clears with the second.
        await ListPageJourneys.RunFromMenuAsync(error, "Delete");
        await Assertions.Expect(error).ToHaveCountAsync(0);
        ILocator clear = Page.Locator("[data-tool=messages-clear]");
        await clear.ClickAsync();
        await Assertions.Expect(clear).ToHaveAttributeAsync("aria-pressed", "true");
        await ListPageJourneys.CountAsync(Page, 1);
        await clear.ClickAsync();
        await ListPageJourneys.CountAsync(Page, 0);
        int badges = await _RailBadge(Page).CountAsync();

        await Assert.That(errorParts.Length).IsGreaterThanOrEqualTo(8).Because(string.Join('|', errorParts));
        await Assert.That(errorParts[..3]).IsEquivalentTo(["failed", "Error", "Sample failed"], CollectionOrdering.Matching);
        await Assert.That(errorParts[3]).StartsWith("plugin ");
        await Assert.That(errorParts[6]).IsEqualTo("1");
        await Assert.That(_Arrival.IsMatch(errorParts[7])).IsTrue().Because(errorParts[7]);
        await Assert.That(infoParts.Length).IsGreaterThanOrEqualTo(8).Because(string.Join('|', infoParts));
        await Assert.That(infoParts[..3]).IsEquivalentTo(["info", "Info", "Sample plugin recovered"], CollectionOrdering.Matching);
        await Assert.That(copied).Contains("Sample failed");
        await Assert.That(badges).IsEqualTo(0);
    }

    #endregion

    #region Entry parts, tools, copy lines, toasts, stack trace

    [Test, Property("Card", "TEST-MSG-PAGE-ENTRIES")]
    public async Task EntriesShowTheirPartsToolsCopyLinesToastsAndStackTrace()
    {
        // With messages.stackTraces on, so the error keeps the stack trace its details show.
        await Page.SetViewportSizeAsync(1920, 1080);
        await using UiSample sample = await _StartWithEntriesAsync(Page, stackTraces: true);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        ILocator error = _Entry(Page, "Sample failed");
        ILocator info = _Entry(Page, "Sample plugin recovered");

        // The parts of both entries; the error's arrivals name both times in one cell with their tooltip; the badge of
        // counter 1.
        await Assertions.Expect(error).ToHaveCountAsync(1);
        string[] errorParts = await _PartsAsync(error);
        string[] infoParts = await _PartsAsync(info);
        string arrivalTip = await _TipAsync(Page, _Fact(error, 1));
        ILocator badge = error.Locator("[data-test=instance-badge]");
        await Assertions.Expect(badge).ToHaveAttributeAsync("data-instance", "counter:1");
        string badgeText = (await badge.InnerTextAsync()).ReplaceLineEndings(" ");
        int infoBadges = await info.Locator("[data-test=instance-badge]").CountAsync();

        // The head: the hint line, Copy all, Clear all; every tool states what it does.
        await Assertions.Expect(Page.Locator("[data-test=messages-hint]")).ToHaveTextAsync(_HintText);
        ILocator copyAll = Page.Locator("[data-tool=messages-copy-all]");
        ILocator clear = Page.Locator("[data-tool=messages-clear]");
        await Assertions.Expect(copyAll).ToBeVisibleAsync();
        await Assertions.Expect(clear).ToBeVisibleAsync();
        string? copyAllTip = await copyAll.GetAttributeAsync("data-tip");
        string? clearTip = await clear.GetAttributeAsync("data-tip");
        IReadOnlyList<string> emptyTips = await Page.Locator("[data-test=messages-page] [data-tool]")
            .EvaluateAllAsync<string[]>("(tools) => tools.filter((tool) => !tool.getAttribute('data-tip')).map((tool) => tool.dataset.tool)");

        // Every action of the error's menu states what it does: Copy (its Text names the line it copies), Delete,
        // Details.
        await ListPageJourneys.OpenMenuAsync(error);
        string? copyTip = await _MenuTipAsync(Page, "Copy");
        string? deleteTip = await _MenuTipAsync(Page, "Delete");
        string? detailsTip = await _MenuTipAsync(Page, "Details");
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(ListPageJourneys.Menu(Page)).ToHaveCountAsync(0);

        // Copy in the error's menu: one tab-separated line and a toast that names the copy. Copy all: two lines, newest
        // first.
        string line = await _CopyAsync(Page, () => ListPageJourneys.CopyFromMenuAsync(error));
        await Assertions.Expect(Page.Locator("#ni-toast")).ToHaveTextAsync(_CopiedOne);
        string all = await _CopyAsync(Page, copyAll);
        await Assertions.Expect(Page.Locator("#ni-toast")).ToHaveTextAsync("2 lines copied");

        // The details panel: the full text, the exception, and its stack trace.
        await error.ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync("Sample failed");
        await Assertions.Expect(_Field(Page, "exception")).ToContainTextAsync("sample failure");
        await Assertions.Expect(_Field(Page, "stack")).ToContainTextAsync("at ");

        // Delete in the entry's menu removes the entry; its toast says that the next equal message starts a new entry.
        await ListPageJourneys.RunFromMenuAsync(error, "Delete");
        await Assertions.Expect(error).ToHaveCountAsync(0);
        await Assertions.Expect(Page.Locator("#ni-toast")).ToContainTextAsync(_DeletedToastWords);

        string[] fields = line.TrimEnd('\n').Split('\t');
        string[] lines = all.TrimEnd('\n').Split('\n');
        await Assert.That(errorParts.Length).IsEqualTo(8).Because(string.Join('|', errorParts));
        await Assert.That(errorParts[..3]).IsEquivalentTo(["failed", "Error", "Sample failed"], CollectionOrdering.Matching);
        await Assert.That(errorParts[3]).EndsWith("Sample plugin");
        await Assert.That(errorParts[4..6]).IsEquivalentTo(["true", "true"], CollectionOrdering.Matching).Because("stripe and type word in the error color, muted source");
        await Assert.That(errorParts[6]).IsEqualTo("5");
        await Assert.That(_TwoArrivals.IsMatch(errorParts[7])).IsTrue().Because(errorParts[7]);
        await Assert.That(arrivalTip).IsEqualTo(_ArrivalTip);
        await Assert.That(badgeText).Contains("Front door");
        await Assert.That(infoParts.Length).IsEqualTo(8).Because(string.Join('|', infoParts));
        await Assert.That(infoParts[..3]).IsEquivalentTo(["info", "Info", "Sample plugin recovered"], CollectionOrdering.Matching);
        await Assert.That(infoParts[3]).EndsWith("Sample plugin");
        await Assert.That(infoParts[6]).IsEqualTo("1");
        await Assert.That(_Arrival.IsMatch(infoParts[7]) && !infoParts[7].Contains(" · ", StringComparison.Ordinal))
            .IsTrue().Because(infoParts[7]);
        await Assert.That(infoBadges).IsEqualTo(0);
        await Assert.That(copyTip).IsEqualTo(line.TrimEnd('\n')).Because("Copy ▸ Text names the line it copies");
        await Assert.That(deleteTip).IsEqualTo(_DeleteTip);
        await Assert.That(detailsTip).IsEqualTo(_DetailsTip);
        await Assert.That(copyAllTip).IsEqualTo(_CopyAllTip);
        await Assert.That(clearTip).IsEqualTo("Clear all 2 messages (asks once more); the log file keeps them");
        await Assert.That(emptyTips).IsEmpty().Because(string.Join(',', emptyTips));
        await Assert.That(line.TrimEnd('\n')).DoesNotContain("\n").Because("one line per entry");
        await Assert.That(fields.Length).IsEqualTo(6).Because(line);
        await Assert.That(fields[0]).IsEqualTo("Error");
        await Assert.That(fields[1]).IsEqualTo("5");
        await Assert.That(_FullTime.IsMatch(fields[2]) && _FullTime.IsMatch(fields[3])).IsTrue().Because(line);
        await Assert.That(fields[4]).EndsWith("Sample plugin");
        await Assert.That(fields[5]).IsEqualTo("Sample failed");
        await Assert.That(lines.Length).IsEqualTo(2).Because(all);
        await Assert.That(lines[0]).StartsWith("Info\t");
        await Assert.That(lines[1]).StartsWith("Error\t");
    }

    #endregion

    #region Counts current

    [Test, Property("Card", "TEST-MSG-PAGE-ENTRIES-COUNT")]
    [NotInParallel] // A timing card: the one-second bound holds only without other journeys loading the machine.
    public async Task CountFollowsWithinOneSecondWhileInViewAndAtOnceAfterReopening()
    {
        await using UiSample sample = await UiSample.StartAsync(static builder => builder.DisplayTimeZone = TimeZoneInfo
            .Utc);
        await sample.AcceptLicensesAsync();
        await Shells.WaitSettledAsync(sample);
        await _ClearAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"w\",\"count\":3,\"type\":\"warning\"}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        ILocator w = _Entry(Page, "w");
        await Assertions.Expect(_Fact(w, 0)).ToHaveTextAsync("3", _Shown);

        // 1,000 more: the hub notifies only at the powers of two; within one second the entry shows the count and the
        // last arrival.
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"w\",\"count\":1000,\"type\":\"warning\"}");
        string expected = NetworkInspector.BaseApp.Core.Texts.DisplayFormat.Count(1_003);
        await Assertions.Expect(_Fact(w, 0)).ToHaveTextAsync(expected, new() { Timeout = 1_000, UseInnerText = true });
        // The entry ends with the latest arrival's time of day (with its date only when it is no time of the current
        // day).
        string latest = NetworkInspector.BaseApp.Core.Texts.DisplayFormat.Time(await _LastAsync(sample, "w"),
            TimeZoneInfo.Utc)[^8..];
        await Assertions.Expect(_Fact(w, 1)).ToHaveTextAsync(new Regex(Regex.Escape(latest) + "$"), new() { Timeout =
            1_000, UseInnerText = true });

        // The same with the page closed: v at 3 in view, 1,000 more while closed; opened again, the entry shows 1,003
        // at once.
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"v\",\"count\":3,\"type\":\"warning\"}");
        ILocator v = _Entry(Page, "v");
        await Assertions.Expect(_Fact(v, 0)).ToHaveTextAsync("3", _Shown);
        await LeaveAsync(Page);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"v\",\"count\":1000,\"type\":\"warning\"}");
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await v.WaitForAsync();
        string reopened = (await _Fact(v, 0).InnerTextAsync()).Trim();

        await Assert.That(reopened).IsEqualTo(expected);
    }

    /// <summary>The latest arrival of the message with the text <paramref name="text"/>, read with
    /// <c>messages.list</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="text">The message text.</param>
    /// <returns>The time.</returns>
    /// <exception cref="InvalidOperationException">No message has the text.</exception>
    private static async Task<DateTimeOffset> _LastAsync(ISampleRun sample, string text)
    {
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "messages.list", "{\"pageSize\":1000}"));
        foreach (JsonElement entry in list.RootElement.GetProperty("entries").EnumerateArray())
        {
            if (entry.GetProperty("text").GetString() == text)
            {
                string last = entry.GetProperty("last")
                    .GetString()!; // Non-null: last is a required field of a message item.
                return DateTimeOffset.Parse(last, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            }
        }

        throw new InvalidOperationException(Invariant($"No message has the text {text}."));
    }

    #endregion

    #region Phone card form

    [Test, Property("Card", "TEST-MSG-PAGE-ENTRIES-PHONE")]
    public async Task EachEntryIsACardWithItsTypeWordAndReachableToolsOnAPhone()
    {
        await using UiSample sample = await _StartWithEntriesAsync(Page);
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 390, Height = 844 } });
        IPage phone = await touch.NewPageAsync();
        await ListPageJourneys.OpenAsync(phone, sample, "messages");
        await Assertions.Expect(_Rows(phone).Locator(".ni-entry")).ToHaveCountAsync(2);

        // Each card: at most three lines, its type word shown, Copy and Delete reachable through its More button with a
        // 40 × 40 px
        // target.
        List<string> problems = [];
        int count = await _Rows(phone).CountAsync();
        for (int i = 0; i < count; i++)
        {
            ILocator row = _Rows(phone).Nth(i);
            string[] card = (await row.EvaluateAsync<string>(_CardScript)).Split('|');
            string word = (await row.Locator(".ni-entry-state").InnerTextAsync()).Trim();
            if (card.Length != 2 || int.Parse(card[0], CultureInfo.InvariantCulture) > 3 || card[1] != "true"
                || word is not ("Error" or "Warning" or "Info"))
            {
                problems.Add(Invariant($"row {i}: card {string.Join('|', card)}, word '{word}'"));
            }

            foreach (string action in await _UnreachableAsync(phone, row, "Copy", "Delete"))
            {
                problems.Add(Invariant($"row {i}: {action} not reachable through More with a 40 × 40 px target"));
            }
        }

        // The error's card keeps its badge; the page does not scroll sideways.
        int errorBadges = await _Entry(phone, "Sample failed").Locator("[data-test=instance-badge]:visible").CountAsync();
        int sideways = await phone.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");

        await Assert.That(problems).IsEmpty().Because(string.Join('\n', problems));
        await Assert.That(errorBadges).IsEqualTo(1);
        await Assert.That(sideways).IsLessThanOrEqualTo(0);
    }

    /// <summary>The actions a card does not offer through its More button: all of them when More is not shown or is no
    /// 40 × 40 px
    /// target, else those its menu does not list. The menu opened here is closed again.</summary>
    /// <param name="page">The phone page.</param>
    /// <param name="row">The card's row.</param>
    /// <param name="actions">The labels of the actions, for example <c>Copy</c>.</param>
    /// <returns>The labels of the unreachable actions; empty when all are reachable.</returns>
    private static async Task<string[]> _UnreachableAsync(IPage page, ILocator row, params string[] actions)
    {
        ILocator more = row.Locator("[data-test=list-more]:visible");
        if (await more.CountAsync() != 1 || !await _TargetAsync(more))
        {
            return actions;
        }

        await more.TapAsync();
        ILocator menu = ListPageJourneys.Menu(page);
        await menu.WaitForAsync();
        IReadOnlyList<string> labels = await menu.Locator(".ni-context-label").AllInnerTextsAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(menu).ToHaveCountAsync(0);
        return [.. actions.Where(action => !labels.Any(text => text.Trim() == action))];
    }

    /// <summary>Whether a shown element is a touch target of at least 40 × 40 px.</summary>
    /// <param name="target">The element.</param>
    /// <returns>True when its box is at least 40 × 40 px (sub-pixel tolerance 0.5 px).</returns>
    private static async Task<bool> _TargetAsync(ILocator target)
    {
        LocatorBoundingBoxResult? box = await target.BoundingBoxAsync();
        return box is not null && box.Width >= 39.5 && box.Height >= 39.5;
    }

    #endregion

    #region Empty page

    [Test, Property("Card", "TEST-MSG-PAGE-EMPTY")]
    public async Task AfterClearAllTheSentenceShowsAndTheToolsAreDisabledWithTheirReason()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSettledAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"note\",\"count\":1}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await Assertions.Expect(_Entry(Page, "note")).ToHaveCountAsync(1);

        // Clear all in two presses.
        ILocator clear = Page.Locator("[data-tool=messages-clear]");
        await clear.ClickAsync();
        await Assertions.Expect(clear).ToHaveAttributeAsync("aria-pressed", "true");
        await clear.ClickAsync();
        await ListPageJourneys.CountAsync(Page, 0);

        // The sentence, and both tools disabled with the reason as their tooltip.
        await Assertions.Expect(Page.Locator(".ni-entry-empty")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator(".ni-entry-empty")).ToHaveTextAsync(_EmptyText);
        ILocator copyAll = Page.Locator("[data-tool=messages-copy-all]");
        await Assertions.Expect(copyAll).ToHaveAttributeAsync("aria-disabled", "true");
        await Assertions.Expect(clear).ToHaveAttributeAsync("aria-disabled", "true");
        string? copyAllTip = await copyAll.GetAttributeAsync("data-tip");
        string? clearTip = await clear.GetAttributeAsync("data-tip");
        string shownTip = await _TipAsync(Page, copyAll);

        await Assert.That(copyAllTip).IsEqualTo(_NoMessages);
        await Assert.That(clearTip).IsEqualTo(_NoMessages);
        await Assert.That(shownTip).IsEqualTo(_NoMessages);
    }

    #endregion

    #region Plugin markup

    [Test, Property("Card", "TEST-MSG-PAGE-HOSTILE")]
    public async Task PluginMarkupShowsAsTextAndTheTooltipIsBounded()
    {
        // With messages.stackTraces on, so the details show the exception's stack trace as text too.
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set, "--set", _StackTracesOn);
        await Shells.WaitSettledAsync(sample);
        await _ClearAsync(sample);
        string text = "<img src=x onerror=alert(1)>" + new string('x', 5_000);
        _ = await Shells.RunAsync(sample, "test.messages.raise", JsonSerializer.Serialize(new { text, source = "<b>src</b>", exception = "</pre><script>" }));
        int dialogs = 0;
        Page.Dialog += (_, dialog) =>
        {
            _ = Interlocked.Increment(ref dialogs);
            _ = dialog.DismissAsync();
        };
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");

        // The entry: the text as characters, cut to one line with a bounded tooltip and the note; the source literally.
        ILocator row = _Rows(Page).Filter(new() { Has = Page.Locator(".ni-entry-title", new() { HasText = "<img src=x onerror=alert(1)>" }) });
        await Assertions.Expect(row).ToHaveCountAsync(1);
        ILocator title = row.Locator(".ni-entry-title");
        string titleText = await title.TextContentAsync() ?? string.Empty;
        bool oneCutLine = await title.EvaluateAsync<bool>(
            "(t) => t.scrollWidth > t.clientWidth && t.getBoundingClientRect().height <= parseFloat(getComputedStyle(t).lineHeight) * 1.5");
        string tip = await _TipAsync(Page, title);
        string source = await row.Locator(".ni-entry-detail").TextContentAsync() ?? string.Empty;

        // The details: the exception and the stack trace as text.
        await row.ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(_Field(Page, "exception")).ToContainTextAsync("</pre><script>");
        await Assertions.Expect(_Field(Page, "stack")).ToContainTextAsync("at ");
        int added = await Page.EvaluateAsync<int>(
            "() => document.querySelectorAll('img[src=\"x\"], .ni-entry b, .ni-entry img, .ni-entry script, [data-test=details-panel] script').length");

        await Assert.That(titleText).IsEqualTo(text);
        await Assert.That(oneCutLine).IsTrue();
        await Assert.That(tip).StartsWith("<img src=x onerror=alert(1)>");
        await Assert.That(tip).EndsWith("\n" + _TipContinues);
        await Assert.That(tip.Length).IsLessThanOrEqualTo(_TipChars + 1 + _TipContinues.Length);
        await Assert.That(source).EndsWith("<b>src</b>");
        await Assert.That(added).IsEqualTo(0);
        await Assert.That(Volatile.Read(ref dialogs)).IsEqualTo(0);
    }

    #endregion

    #region Returned mark

    [Test, Property("Card", "TEST-MSG-RETURNED")]
    public async Task AMessageAfterItsDeleteIsANewMarkedEntryAndAgentsReadTheMark()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await _ClearAsync(sample);
        _ = await Shells.RunAsync(sample, "sampleplugin.fail");
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");

        // The user deletes the error's entry; the plugin emits it again.
        ILocator error = _Entry(Page, "Sample failed");
        await Assertions.Expect(error).ToHaveCountAsync(1);
        await ListPageJourneys.RunFromMenuAsync(error, "Delete");
        await Assertions.Expect(error).ToHaveCountAsync(0);
        _ = await Shells.RunAsync(sample, "sampleplugin.fail");

        // A new entry on top with count 1 and the mark new; the never deleted Info shows no mark.
        await Assertions.Expect(error).ToHaveAttributeAsync("data-index", "0");
        await Assertions.Expect(_Fact(error, 0)).ToHaveTextAsync("1", _Shown);
        ILocator mark = error.Locator("[data-test=entry-mark]");
        await Assertions.Expect(mark).ToHaveTextAsync(_ReturnedMark);
        string markTip = await _TipAsync(Page, mark);
        int infoMarks = await _Entry(Page, "Sample plugin recovered").Locator("[data-test=entry-mark]").CountAsync();

        // Agents read the mark: the returned entry and no other.
        List<string> reads = [];
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "messages.list", "{\"pageSize\":1000}"));
        foreach (JsonElement entry in list.RootElement.GetProperty("entries").EnumerateArray())
        {
            string? returned = entry.TryGetProperty("returned", out JsonElement value)
                ? value.ValueKind.ToString()
                : "missing";
            reads.Add(Invariant($"{entry.GetProperty("text").GetString()}={returned}"));
        }

        await Assert.That(markTip).IsEqualTo(_ReturnedMarkTip);
        await Assert.That(infoMarks).IsEqualTo(0);
        await Assert.That(reads).Contains("Sample failed=True");
        await Assert.That(reads.Where(static read => !read.StartsWith("Sample failed=", StringComparison.Ordinal))
            .All(static read => read.EndsWith("=False", StringComparison.Ordinal))).IsTrue().Because(string.Join(',', reads));
    }

    #endregion
}
