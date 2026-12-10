// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest;

/// <summary>Every state-changing control of the base pages is exactly one command with origin <c>ui</c>; looking,
/// hovering, and
/// dragging in between add none.</summary>
/// <remarks>The view-only list names the controls that change only what this window shows (with the reason); the test
/// fails
/// on a control with zero entries that is not listed, on two or more entries, on a name the catalog does not list, and
/// on a
/// listed name no page shows any more (a stale list). The controls of a narrow bar (its chips, whose names carry the
/// list's values,
/// and its clear tool) count as view-only by their place: the narrowing lives in this window's session storage only.
/// The sweep
/// operates buttons, switches, tabs, and selects of the page area and the page's own top row; text inputs and the row
/// actions that
/// need a selection are proven by the page journeys (Settings, Messages, Jobs). Controls of one list that share their
/// accessible name
/// and their hook (each license entry's expander, <c>data-test=entry-expand</c> named Show details; each entry's More,
/// <c>data-test=list-more</c>) are one kind of control: the first of the
/// list is operated and checked like any other, the rest are counted as seen, so a list of dozens of entries does not
/// stretch the
/// walk past its bounded waits; so is the entry the walk opened that way when a list growing at its top moves it to a
/// later place
/// (its expander then reads Hide details). Every other control is operated. The claim stays: each kind of control runs
/// exactly one command or
/// is listed as view-only. Sync: the hook data-test=narrow-bar of Components/Shared/NarrowBar.razor.</remarks>
[Category("Slow")] // Slow by design: an in-process sample, every base page, and one operation per control.
[NotInParallel] // One operation per control with bounded waits: journeys beside it make those waits miss.
public sealed class UiParityTests : JourneyTest
{
    /// <summary>The base pages in menu order.</summary>
    private static readonly string[] _Pages = ["welcome", "about", "settings", "messages", "jobs", "commands", "plugins", "dashboard"];

    /// <summary>Accessible names of controls that change only this window's view, each with its reason.</summary>
    private static readonly Dictionary<string, string> _ViewOnly = new(StringComparer.Ordinal)
    {
        ["Copy program information"] = "writes the clipboard of this window",
        ["Application"] = "chooses which settings scope this window shows",
        ["Profile"] = "chooses which settings scope this window shows",
        ["1 Front door"] = "chooses which settings scope this window shows",
        ["2 Workshop"] = "chooses which settings scope this window shows",
        ["Expand all"] = "opens the setting groups of this window",
        ["Collapse all"] = "closes the setting groups of this window",
        ["Counter"] = "opens or closes one setting group of this window",
        ["Copy all"] = "writes every message to the clipboard of this window",
        ["More"] = "opens the row menu of one entry in this window; its entries are the row actions the page journeys prove",
        ["Clear all"] = "its first press arms the clear in this window; only the second press runs messages.clear",
        ["Clear ended"] = "its first press arms the clear in this window; only the second press runs jobs.clearEnded",
        ["Cancel"] = "disarms the armed clear of this window",
        ["Show details"] = "folds one license entry out in this window",
        ["Add widget"] = "opens a popover that lists the widget types",
        ["Dashboard menu"] = "opens a popover with the dashboard's actions",
        ["4 of 4 widgets shown"] = "the widget chooser: opens a popover that lists the widgets; choosing one changes only this window's view",
        ["Controls of Counter"] = "opens the header menu that holds a narrow widget's own controls",
        ["Widget color"] = "opens a popover with the palette",
    };

    /// <summary>The controls the test operates inside the page: its area and its own top row (PageTopRow).</summary>
    private const string _Controls =
        ":is(.ni-page-host, .ni-page-top) :is(button, [role=switch], [role=tab], select):visible:not([disabled]):not([aria-disabled=true])";

    /// <summary>The list a control belongs to as one of several controls with its accessible name and its hook:
    /// <c>L|{hook}|{list id}</c>,
    /// where the hook is the control's <c>data-test</c> (such as the More every entry of a base list page carries), or
    /// <c>tool:</c> and its
    /// <c>data-tool</c> (an entry's tool
    /// of an application's list), and the list is the nearest element that holds every control of the page area
    /// with that name and hook (marked once with <c>data-parity-list</c>); <c>O|{hook}</c> for a lone opened expander
    /// (<c>aria-expanded=true</c>): the entry the walk opened through its list's first control, which a list that grows
    /// at its top
    /// moves to a later place; null for a control without a hook or a name, and for any other control without such a
    /// sibling.</summary>
    private const string _ListOf = "e => { const hookOf = (o) => o.getAttribute('data-test')"
        + " ?? (o.hasAttribute('data-tool') ? 'tool:' + o.getAttribute('data-tool') : null);"
        + " const hook = hookOf(e), name = e.getAttribute('aria-label');"
        + " if (!hook || !name) return null;"
        + " const area = e.closest('.ni-page-host, .ni-page-top') ?? document.body;"
        + " const same = [...area.querySelectorAll('[data-test], [data-tool]')]"
        + ".filter(o => hookOf(o) === hook && o.getAttribute('aria-label') === name);"
        + " if (same.length < 2) return e.getAttribute('aria-expanded') === 'true' ? 'O|' + hook : null;"
        + " let list = e.parentElement;"
        + " while (list && !same.every(o => list.contains(o))) list = list.parentElement;"
        + " if (!list) return null;"
        + " list.dataset.parityList ??= String(document.querySelectorAll('[data-parity-list]').length + 1);"
        + " return 'L|' + hook + '|' + list.dataset.parityList; }";

    /// <summary>The <c>ui</c> entries of the command log after <paramref name="after"/>, without the Messages page's
    /// own seen mark.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="after">The last sequence already seen.</param>
    /// <returns>The entries, oldest first.</returns>
    private static async Task<List<(long Sequence, string Name)>> _UiEntriesAsync(UiSample sample, long after)
    {
        // messages.markSeen is the Messages page's own mark while it shows unseen Warnings or Errors (at most once per
        // second), not
        // the answer to a control: a loaded machine emits Warnings during the walk, and the mark would land in
        // whichever control's
        // window is open. Sync: MessagesPage._MarkSeenAsync.
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        return [.. log.RootElement.GetProperty("entries").EnumerateArray()
            .Where(static entry => entry.GetProperty("origin").GetString() == "ui" && entry.GetProperty("name").GetString() != "messages.markSeen")
            .Select(static entry => (entry.GetProperty("sequence").GetInt64(), entry.GetProperty("name").GetString()!))
            .Where(entry => entry.Item1 > after)
            .OrderBy(static entry => entry.Item1)];
    }

    /// <summary>The newest sequence of the command log.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The sequence, or 0.</returns>
    private static async Task<long> _MarkAsync(UiSample sample)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1}"));
        return log.RootElement.GetProperty("entries").EnumerateArray().Select(static entry => entry.GetProperty("sequence").GetInt64())
            .DefaultIfEmpty(0).Max();
    }

    /// <summary>Reads one fact of a control; a read that times out while the control is still there is tried once more
    /// with a longer
    /// wait (a loaded machine), a control that is gone (the page rendered again) is skipped at once. Every skip is
    /// written to the test
    /// output, so a name reported as stale shows whether its control was skipped.</summary>
    /// <typeparam name="T">The fact's type.</typeparam>
    /// <param name="control">The control.</param>
    /// <param name="what">The fact and place, for the output.</param>
    /// <param name="read">The read, given its timeout in milliseconds.</param>
    /// <returns>Whether the read succeeded, and its value.</returns>
    private static async Task<(bool Ok, T? Value)> _TryReadAsync<T>(ILocator control, string what, Func<float,
        Task<T>> read)
    {
        foreach (float timeout in (float[])[5_000, 15_000])
        {
            try
            {
                return (true, await read(timeout));
            }
            catch (TimeoutException)
            {
                if (await control.CountAsync() == 0)
                {
                    break;
                }
            }
        }

        Console.WriteLine("PARITY skipped " + what);
        return (false, default);
    }

    /// <summary>Shows a page in the window and waits for it.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="pageId">The page.</param>
    /// <returns>A task.</returns>
    private async Task _ShowAsync(UiSample sample, string pageId)
    {
        _ = await Shells.RunAsync(sample, "ui.navigate", Invariant($"{{\"page\":\"{pageId}\"}}"));
        await Shells.ExpectShownAsync(Page, pageId, 10_000);
    }

    [Test, Property("Card", "TEST-CMD-UI-PARITY")]
    public async Task EveryControlIsOneCommand()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"parity\",\"count\":1,\"distinct\":true}");
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":0,\"stepMilliseconds\":100}");
        _ = await Shells.RunAsync(sample, "profiles.create", "{\"name\":\"second\"}");

        // A widget's Close closes at once, as one widget.close: with the question on, it would open a widget popup
        // (ui.popup.open,
        // also one command) and keep the detached widget, whose dashboard controls then shift into the walk.
        await sample.SetSettingAsync("widgets.confirmClose", "false");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        string catalog = await sample.Http.GetStringAsync(new Uri("api/commands", UriKind.Relative));
        List<string> problems = [];
        HashSet<string> seenViewOnly = new(StringComparer.Ordinal);
        HashSet<string> operatedLists = new(StringComparer.Ordinal);
        HashSet<string> listHooks = new(StringComparer.Ordinal);
        int operated = 0;
        int repeated = 0;

        foreach (string pageId in _Pages)
        {
            // Over REST (origin rest): some base pages sit in a collapsed menu group, and the count below is of ui
            // entries only.
            await _ShowAsync(sample, pageId);
            if (pageId == "messages")
            {
                // The list loads its rows a moment after the page shows; until then Copy all is disabled and the row
                // has no Copy, so a
                // loaded machine would count the controls before them and report the view-only names as stale.
                await Page.Locator("[data-tool=messages-copy-all]:not([aria-disabled=true])").WaitForAsync(new() { Timeout = 15_000 });
                await Page.Locator(".ni-list-row").First.WaitForAsync(new() { Timeout = 15_000 });
            }

            int count = await Page.Locator(_Controls).CountAsync();
            int pinNumber = 0;
            int maxSteps = Math.Max(count * 2, 32);
            for (int index = 0; index < count && pinNumber < maxSteps; index++)
            {
                ILocator control = Page.Locator(_Controls).Nth(index);
                if (await control.CountAsync() == 0)
                {
                    break;
                }

                // Skip controls pinned earlier on this page (for example Expand all re-enabled by Collapse all).
                if (await control.GetAttributeAsync("data-parity") is not null)
                {
                    continue;
                }

                // The page may re-render after the last operation: a control that is gone is skipped.
                ILocator indexed = control;
                (bool named, string? label) = await _TryReadAsync(indexed, Invariant($"{pageId} #{index}: name"),
                    async timeout =>
                    await indexed.GetAttributeAsync("aria-label", new() { Timeout = timeout }) ?? await indexed.InnerTextAsync(
                        new() { Timeout = timeout }));
                if (!named)
                {
                    continue;
                }

                string name = label!.Trim().Split('\n')[0].Trim(); // Non-null: the read succeeded.

                // Pin the element whose name was read: a re-render between the read and the click (a widget popup
                // leaving, a widget
                // returning from its window) shifts the index, and the click would then reach another control than the
                // one named.
                string pin = Invariant($"{pageId}-{pinNumber++}");
                (bool pinned, _) = await _TryReadAsync(indexed, Invariant($"{pageId} '{name}': pin"), async timeout =>
                {
                    await indexed.EvaluateAsync("(e, pin) => e.setAttribute('data-parity', pin)", pin, new() { Timeout = timeout });
                    return true;
                });
                if (!pinned)
                {
                    continue;
                }

                control = Page.Locator(Invariant($"[data-parity='{pin}']"));
                ILocator target = control;
                (bool placed, bool narrowing) = await _TryReadAsync(target, Invariant($"{pageId} '{name}': narrow bar"), timeout =>
                    target.EvaluateAsync<bool>("e => e.closest('[data-test=narrow-bar]') !== null", null, new() { Timeout = timeout }));
                if (!placed)
                {
                    continue;
                }

                // A further control of a list whose kind (name and hook) was operated on this page already, or the
                // entry the walk opened
                // through that list (now named Hide details, moved down by a list that grew at its top): counted as
                // seen.
                (bool listed, string? list) = await _TryReadAsync(target, Invariant($"{pageId} '{name}': list"), timeout =>
                    target.EvaluateAsync<string?>(_ListOf, null, new() { Timeout = timeout }));
                if (!listed)
                {
                    continue;
                }

                string[] parts = list?.Split('|') ?? [];
                if (parts is ["O", string openedHook] && listHooks.Contains(Invariant($"{pageId}|{openedHook}")))
                {
                    repeated++;
                    continue;
                }

                if (parts is ["L", string hook, _])
                {
                    if (!operatedLists.Add(Invariant($"{pageId}|{list}|{name}")))
                    {
                        repeated++;
                        continue;
                    }

                    _ = listHooks.Add(Invariant($"{pageId}|{hook}"));
                }

                long mark = await _MarkAsync(sample);

                // Hovering adds nothing. A control the pointer cannot reach in time (a popover or an animation still
                // covers it on a
                // loaded machine) is operated by keyboard instead: the count of commands is the same proof.
                bool byKeyboard = false;
                try
                {
                    await control.HoverAsync(new() { Timeout = 10_000 });
                }
                catch (TimeoutException)
                {
                    await Page.Keyboard.PressAsync("Escape");
                    byKeyboard = true;
                }

                if ((await _UiEntriesAsync(sample, mark)).Count != 0)
                {
                    problems.Add(Invariant($"{pageId} '{name}': hover ran a command"));
                }

                try
                {
                    if (await control.EvaluateAsync<string>("e => e.tagName", null, new() { Timeout = 10_000 }) == "SELECT")
                    {
                        _ = await control.SelectOptionAsync(new SelectOptionValue { Index = 1 }, new() { Timeout =
                            10_000 });
                    }
                    else if (byKeyboard)
                    {
                        await control.FocusAsync(new() { Timeout = 10_000 });
                        await Page.Keyboard.PressAsync("Enter");
                    }
                    else
                    {
                        await control.ClickAsync(new() { Timeout = 10_000 });
                    }
                }
                catch (TimeoutException)
                {
                    // The page rendered again and this control is gone; the next ones are counted. The floor below
                    // keeps a page
                    // that loses all its controls from passing. A control that is still there and does not answer is a
                    // problem.
                    if (await control.CountAsync() != 0)
                    {
                        problems.Add(Invariant($"{pageId} '{name}': does not react"));
                    }

                    continue;
                }

                operated++;

                // Wait for the command to reach the log; a view-only control adds nothing within the wait.
                List<(long Sequence, string Name)> entries = [];
                Stopwatch watch = Stopwatch.StartNew();
                while (entries.Count == 0 && watch.Elapsed < TimeSpan.FromSeconds(1))
                {
                    // A bounded wait for another process's log: the command runs on the sample's queue.
                    await Task.Delay(50);
                    entries = await _UiEntriesAsync(sample, mark);
                }

                // A chip, the clear tool of a narrow bar, or the dynamic toolbar overflow button ("More tools") changes
                // only this window's view and appears dynamically, so it is treated as view-only without being required
                // on every run.
                bool dynamicViewOnly = narrowing || name == "More tools";
                bool viewOnly = entries.Count == 0 && (dynamicViewOnly || _ViewOnly.ContainsKey(name));
                if (entries.Count != 0 && _ViewOnly.ContainsKey(name))
                {
                    // A listed view-only control with an entry in its window: the output names the entry, so a stale
                    // report of this
                    // name shows whether the control ran it or a late command of the window landed in its window.
                    Console.WriteLine(Invariant(
                        $"PARITY {pageId} '{name}' is listed view-only and saw {string.Join(", ", entries.Select(static e => e.Name))}"));
                }

                if (viewOnly && !dynamicViewOnly)
                {
                    _ = seenViewOnly.Add(name);
                }
                else if (!viewOnly && entries.Count != 1)
                {
                    problems.Add(Invariant(
                        $"{pageId} '{name}': {entries.Count} ui entries ({string.Join(", ", entries.Select(static e => e.Name))})"));
                }
                else if (!viewOnly && !catalog.Contains(Invariant($"\"{entries[0].Name}\""), StringComparison.Ordinal))
                {
                    problems.Add(Invariant($"{pageId} '{name}': {entries[0].Name} is not in the catalog"));
                }

                // A popup the command opened renders a moment later: wait for it before it is closed.
                if (entries.Any(static entry => entry.Name == "ui.popup.open"))
                {
                    await Page.Locator(".ni-popup").First.WaitForAsync(new() { Timeout = 5_000 });
                }

                // An opened popup is closed over REST (origin rest, not counted); a popover closes with Escape; the
                // page is shown again.
                await Page.Keyboard.PressAsync("Escape");
                ILocator popover = Page.Locator(".ni-popover:visible");
                if (await popover.CountAsync() > 0)
                {
                    // A click on the page background closes a popover and runs nothing.
                    await Shells.Host(Page).ClickAsync(new() { Position = new() { X = 2, Y = 2 } });
                    await Assertions.Expect(popover).ToHaveCountAsync(0, new() { Timeout = 5_000 });
                }

                foreach (string id in await Page.Locator(".ni-popup[data-popup-id]").EvaluateAllAsync<string[]>("els => els.map(e => e.dataset.popupId)"))
                {
                    using JsonDocument closed = await sample.PostCommandAsync("ui.popup.cancel", Invariant($"{{\"id\":{id}}}"));
                }

                await Assertions.Expect(Page.Locator(".ni-popup")).ToHaveCountAsync(0, new() { Timeout = 5_000 });
                await Page.Locator(".ni-page-area:not([inert])").WaitForAsync();
                if (await Shells.Host(Page).GetAttributeAsync("data-page") != pageId)
                {
                    await _ShowAsync(sample, pageId);
                }
                else if (await Page.EvaluateAsync<bool>(
                    "pin => { const el = document.querySelector(`[data-parity='${pin}']`); return el !== null && (el.getAttribute('aria-disabled') === 'true' || el.hasAttribute('disabled')); }",
                    pin))
                {
                    // Operating this control disabled it in place (such as Expand all enabling Collapse all in its
                    // slot); re-read the same slot so the newly enabled sibling is not skipped.
                    count = Math.Max(count, await Page.Locator(_Controls).CountAsync());
                    index--;
                }
            }
        }

        string[] stale = [.. _ViewOnly.Keys.Where(name => !seenViewOnly.Contains(name))];

        // Every problem goes to the test output too: an assertion message shortens long texts.
        foreach (string problem in problems.Concat(stale))
        {
            Console.WriteLine("PARITY " + problem);
        }

        Console.WriteLine(Invariant($"PARITY operated {operated} controls, {repeated} more of a list seen"));

        // A floor, so a page that renders no controls (a broken page) cannot pass by skipping.
        await Assert.That(operated).IsGreaterThanOrEqualTo(15);
        await Assert.That(string.Join(" | ", problems)).IsEqualTo(string.Empty);
        await Assert.That(string.Join(" | ", stale)).IsEqualTo(string.Empty);
    }

    [Test, Property("Card", "TEST-CMD-UI-PARITY")]
    public async Task DragIsOneMove()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1600, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "dashboard").AbsoluteUri);
        await Page.Locator(".ni-dash[data-measured='true']").WaitForAsync();
        ILocator first = Page.Locator(".ni-widget").Nth(0).Locator(".ni-widget-title");
        ILocator third = Page.Locator(".ni-widget").Nth(2);
        LocatorBoundingBoxResult from = (await first.BoundingBoxAsync())!;
        LocatorBoundingBoxResult to = (await third.BoundingBoxAsync())!;
        long mark = await _MarkAsync(sample);

        await Page.Mouse.MoveAsync(from.X + 4, from.Y + (from.Height / 2));
        await Page.Mouse.DownAsync();
        List<int> during = [];
        for (int step = 1; step <= 10; step++)
        {
            float x = from.X + ((to.X + (to.Width / 2) - from.X) * step / 10);
            await Page.Mouse.MoveAsync(x, from.Y + (from.Height / 2));
            during.Add((await _UiEntriesAsync(sample, mark)).Count);
        }

        await Page.Mouse.UpAsync();
        List<(long Sequence, string Name)> entries = [];
        Stopwatch watch = Stopwatch.StartNew();
        while (entries.Count == 0 && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            // A bounded wait for another process's log.
            await Task.Delay(50);
            entries = await _UiEntriesAsync(sample, mark);
        }

        await Assert.That(during.All(static value => value == 0)).IsTrue();
        await Assert.That(string.Join(",", entries.Select(static entry => entry.Name))).IsEqualTo("dashboard.move");
    }
}
