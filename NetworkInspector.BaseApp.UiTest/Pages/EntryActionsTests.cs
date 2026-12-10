// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The actions of an entry on the base pages Messages, Jobs, Commands, and Plugins: each entry shows one
/// button, More, at every
/// width; More, a right click, and a long press open the same menu, which lists each action once with its tooltip; the
/// menu of an entry
/// names no row number, while the row menu of the sample's virtual list keeps its <c>Row 7</c>.</summary>
/// <remarks>Host effect: Contained. The sample runs in the test process and headless Edge draws it; the phone is a
/// touch context of the
/// same browser, and the long press is a touch held through the browser's own input channel until the menu shows.
/// Sync: data-test=list-more
/// of Lists/EntryList.razor, the classes of Components/Shared/ContextMenu.razor (context-menu, ni-context-header,
/// ni-context-label,
/// ni-context-submenu), the agent test plugin's <c>test.messages.raise</c> and <c>test.job.make</c>, and the texts of
/// BaseTexts named at
/// each constant.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and every base list page at two widths.
public sealed class EntryActionsTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>
    /// The tooltip of Details in an entry's menu, in English. Sync: <c>BaseTexts.ShowEntryDetails</c>.
    /// </summary>
    private const string _DetailsTip = "Show the details of this entry";

    /// <summary>The tooltip of a message's Delete, in English. Sync: <c>BaseTexts.MessageDeleteTip</c>.</summary>
    private const string _DeleteTip = "Delete this message; the next equal message starts a new entry";

    /// <summary>The tooltip of a job's Cancel, in English. Sync: <c>BaseTexts.JobCancelTip</c>.</summary>
    private const string _CancelTip = "Cancel this job; its partial result is dropped";

    /// <summary>
    /// The reason of a running job's disabled Remove, in English. Sync: <c>BaseTexts.JobStillRunning</c>.
    /// </summary>
    private const string _StillRunning = "The job is still running";

    /// <summary>The visible buttons of every rendered entry, one line per entry: each button's <c>data-test</c>, else
    /// its
    /// <c>data-tool</c>, else its accessible name, joined by <c>,</c>.</summary>
    private const string _ButtonsScript = """
        (entries) => entries.map((entry) => [...entry.querySelectorAll('button')]
          .filter((button) => button.getBoundingClientRect().height > 0 && button.checkVisibility())
          .map((button) => button.dataset.test ?? button.dataset.tool ?? button.getAttribute('aria-label')).join(','))
        """;

    /// <summary>The top-level items of the open menu as <c>label|tooltip</c>, the tooltip of a submenu opener being the
    /// tooltip of its
    /// first item (the list's <c>Copy ▸ Text</c> names the line it copies); a header line or a text block as
    /// <c>header|…</c>.</summary>
    private const string _MenuScript = """
        (menu) => [...menu.children].map((child) => {
          if (child.classList.contains('ni-context-header') || child.classList.contains('ni-context-text')) {
            return 'header|' + child.textContent.trim();
          }

          const item = child.classList.contains('ni-context-group') ? child.querySelector(':scope > .ni-context-entry') : child;
          const tipOf = child.classList.contains('ni-context-group')
            ? child.querySelector('.ni-context-submenu [role=menuitem]')
            : item;
          return item.querySelector('.ni-context-label').textContent.trim() + '|' + (tipOf?.getAttribute('data-tip') ?? '');
        })
        """;

    /// <summary>The base list pages in rail order with the entry each test opens: the start of its title, or null for
    /// the newest entry
    /// (the command log grows with every call, so its newest entry is the one in view).</summary>
    private static readonly (string Page, string? Title)[] _Pages =
        [("messages", "Entry actions message"), ("jobs", "test.job · Entry actions job"), ("commands", null), ("plugins", "Agent test plugin")];

    /// <summary>The ready row of a page whose entry title starts with <paramref name="title"/>, or the topmost ready
    /// row inside the list's
    /// box.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="title">The start of the entry title, or null for the topmost ready row in view (the list renders
    /// rows above and
    /// below its box too, which no pointer reaches).</param>
    /// <returns>The locator of the row.</returns>
    private static async Task<ILocator> _EntryAsync(IPage page, string? title)
    {
        ILocator rows = page.Locator(".ni-list-row[data-state='ready']");
        if (title is not null)
        {
            return rows.Filter(new() { Has = page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(
                title)) }) }).First;
        }

        await rows.First.WaitForAsync();
        string index = await page.Locator(".ni-list").First.EvaluateAsync<string>("""
            list => {
              const box = list.getBoundingClientRect();
              return [...list.querySelectorAll(".ni-list-row[data-state='ready']")]
                .map((row) => [row, row.getBoundingClientRect()])
                .filter(([, at]) => at.top >= box.top - 0.5 && at.bottom <= box.bottom + 0.5)
                .sort((a, b) => a[1].top - b[1].top)[0]?.[0].dataset.index ?? '';
            }
            """);
        return page.Locator(Invariant($".ni-list-row[data-index='{index}'][data-state='ready']"));
    }

    /// <summary>Starts the sample with the agent test plugin and seeds an entry on Messages, a running job without a
    /// total, and the
    /// calls on Commands that seed them.</summary>
    /// <returns>The sample.</returns>
    private static async Task<UiSample> _StartWithEntriesAsync()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        _ = await Shells.RunAsync(sample, "test.messages.raise", "{\"text\":\"Entry actions message\",\"source\":\"Sample plugin\",\"type\":\"warning\"}");
        _ = await Shells.RunAsync(sample, "test.job.make", "{\"name\":\"Entry actions job\",\"state\":\"running-no-total\"}");
        return sample;
    }

    /// <summary>Reads the open menu with <see cref="_MenuScript"/>, then closes it with Escape.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The items as <c>label|tooltip</c>.</returns>
    private static async Task<string[]> _ReadAndCloseMenuAsync(IPage page)
    {
        ILocator menu = ListPageJourneys.Menu(page);
        await Assertions.Expect(menu).ToBeVisibleAsync();
        string[] items = await menu.EvaluateAsync<string[]>(_MenuScript);
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(menu).ToHaveCountAsync(0);
        return items;
    }

    /// <summary>Holds a finger on an entry's title until its menu shows, then lifts it.</summary>
    /// <param name="touch">The touch context.</param>
    /// <param name="phone">Its page.</param>
    /// <param name="row">The entry's row.</param>
    /// <returns>A task.</returns>
    /// <remarks>The list opens the menu while the touch is still held (its long-press timer), so the wait is for the
    /// menu itself, never a
    /// fixed time.</remarks>
    private static async Task _LongPressAsync(IBrowserContext touch, IPage phone, ILocator row)
    {
        LocatorBoundingBoxResult box = (await row.Locator(".ni-entry-title").BoundingBoxAsync())!; // Non-null: the row is rendered.
        ICDPSession cdp = await touch.NewCDPSessionAsync(phone);
        Dictionary<string, object> point = new() { ["x"] = box.X + (box.Width / 2), ["y"] = box.Y + (box.Height / 2) };
        _ = await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchStart", ["touchPoints"] = new[] { point } });
        await Assertions.Expect(ListPageJourneys.Menu(phone)).ToBeVisibleAsync();
        _ = await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchEnd", ["touchPoints"] = Array.Empty<object>() });
    }

    /// <summary>The problems of one menu: an item that shows twice, a missing or repeated action, an action without its
    /// tooltip, a
    /// tooltip that differs from the expected one.</summary>
    /// <param name="where">The page, width, and way of opening, named in each problem.</param>
    /// <param name="pageId">The page.</param>
    /// <param name="items">The menu's items as <c>label|tooltip</c>.</param>
    /// <returns>One line per problem.</returns>
    private static IEnumerable<string> _MenuProblems(string where, string pageId, string[] items)
    {
        // The actions this page's entry must offer once each, with the tooltip each must carry (null: any non-empty
        // tooltip).
        Dictionary<string, string?> expected = pageId switch
        {
            "messages" => new() { ["Copy"] = null, ["Delete"] = _DeleteTip, ["Details"] = _DetailsTip },
            "jobs" => new() { ["Copy"] = null, ["Cancel"] = _CancelTip, ["Remove"] = _StillRunning, ["Details"] = _DetailsTip },
            _ => new() { ["Copy"] = null, ["Details"] = _DetailsTip },
        };
        string[] labels = [.. items.Select(static item => item.Split('|')[0])];
        foreach (string repeated in labels.GroupBy(static label => label).Where(static group => group.Count() > 1)
            .Select(static group => group.Key))
        {
            yield return Invariant($"{where}: {repeated} shows {labels.Count(label => label == repeated)} times");
        }

        foreach ((string action, string? tip) in expected)
        {
            string? item = items.FirstOrDefault(item => item.Split('|')[0] == action);
            string shown = item?.Split('|', 2)[1] ?? string.Empty;
            if (item is null)
            {
                yield return Invariant($"{where}: no {action}");
            }
            else if (shown.Length == 0 || (tip is not null && shown != tip))
            {
                yield return Invariant($"{where}: {action} has the tooltip '{shown}'");
            }
        }
    }

    #endregion

    #region One button, one menu, each action once

    [Test, Property("Card", "TEST-UI-ENTRY-ACTIONS-ONCE")]
    public async Task EveryEntryShowsOnlyMoreAndEveryWayOpensTheSameMenuWithEachActionOnce()
    {
        await using UiSample sample = await _StartWithEntriesAsync();
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 390, Height = 844 } });
        IPage phone = await touch.NewPageAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        List<string> problems = [];
        foreach ((string pageId, string? title) in _Pages)
        {
            foreach ((string width, IPage page) in new[] { ("1920", Page), ("390", phone) })
            {
                // Every rendered entry shows exactly one button, More.
                await ListPageJourneys.OpenAsync(page, sample, pageId);
                ILocator row = await _EntryAsync(page, title);
                await Assertions.Expect(row).ToBeVisibleAsync();
                string[] buttons = await page.Locator(".ni-list-row[data-state='ready'] .ni-entry").EvaluateAllAsync<string[]>(_ButtonsScript);
                problems.AddRange(buttons.Where(static line => line != "list-more").Select(line => Invariant(
                    $"{pageId} {width}: an entry shows '{line}'")));

                // More opens the menu; a right click (mouse) or a long press (finger) opens the same one.
                bool finger = page == phone;
                await ListPageJourneys.OpenMenuAsync(row, finger);
                string[] byMore = await _ReadAndCloseMenuAsync(page);
                if (finger)
                {
                    await _LongPressAsync(touch, phone, row);
                }
                else
                {
                    await row.Locator(".ni-entry-title").ClickAsync(new() { Button = MouseButton.Right });
                }

                string[] byOther = await _ReadAndCloseMenuAsync(page);
                string other = finger
                    ? "long press"
                    : "right click";
                problems.AddRange(_MenuProblems(Invariant($"{pageId} {width} More"), pageId, byMore));
                if (!byOther.SequenceEqual(byMore))
                {
                    problems.Add(Invariant(
                        $"{pageId} {width}: {other} [{string.Join("; ", byOther)}], More [{string.Join("; ", byMore)}]"));
                }
            }
        }

        await Assert.That(problems).IsEmpty().Because(string.Join('\n', problems));
    }

    #endregion

    #region No row number

    [Test, Property("Card", "TEST-UI-ROW-MENU-UNNUMBERED")]
    public async Task EntryMenusNameNoRowNumberWhileTheSampleListKeepsRow7()
    {
        await using UiSample sample = await _StartWithEntriesAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        Regex number = new("^(header\\|)?Row \\d");
        List<string> problems = [];

        // A message, a job, a command, and a plugin: no line names a row number.
        foreach ((string pageId, string? title) in _Pages)
        {
            await ListPageJourneys.OpenAsync(Page, sample, pageId);
            ILocator row = await _EntryAsync(Page, title);
            await ListPageJourneys.OpenMenuAsync(row);
            string[] items = await _ReadAndCloseMenuAsync(Page);
            problems.AddRange(items.Where(item => number.IsMatch(item)).Select(item => Invariant($"{pageId}: {item}")));
        }

        // The sample's virtual list: row 7's menu still starts with its header line.
        await Lists.ListJourneys.OpenAsync(Page, sample);
        await Lists.ListJourneys.Row(Page, 6).ClickAsync(new() { Button = MouseButton.Right });
        string[] sampleItems = await _ReadAndCloseMenuAsync(Page);

        await Assert.That(problems).IsEmpty().Because(string.Join('\n', problems));
        await Assert.That(sampleItems[0]).IsEqualTo("header|Row 7");
    }

    #endregion
}
