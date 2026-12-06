// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Style;

/// <summary>The compact size scale: the pointer, not the window width, chooses the sizes of rows, headers, controls,
/// and menu
/// entries, and no text drops below the text floor.</summary>
/// <remarks>Contained: an in-process sample and headless Edge; the touch pointer is the emulation of a second browser
/// context
/// (<c>HasTouch</c>).
/// Sync: the size tokens of NetworkInspector.BaseApp/Styling/StyleValues.cs (list-row, control, menu-entry,
/// target-coarse, font-micro) and the pointer rule of Styles/foundation.css.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and four pointer and window combinations.
public sealed class DensityTests : JourneyTest
{
    #region Size scale

    /// <summary>The tolerance of a measured size in CSS px (sub-pixel layout).</summary>
    private const double _Tolerance = 0.5;

    /// <summary>The visible targets of the page (buttons, links, inputs, menu entries, tools) as label, width, and
    /// height of the hit
    /// area: the element's box, or the box of the label that wraps an input (a click on the label operates the
    /// input).</summary>
    private const string _Targets = "() => [...document.querySelectorAll('button, a[href], input:not([type=hidden]), select, textarea, [role=button],"
        + " [role=menuitem], [role=menuitemradio], [role=menuitemcheckbox], .ni-menu-entry, .ni-menu-item')]"
        + ".filter(e => e.checkVisibility({ checkVisibilityCSS: true, checkOpacity: true }) && !e.closest('[inert]'))"
        + ".map(e => { const hit = e.matches('input') && e.closest('label') ? e.closest('label') : e; const r = hit.getBoundingClientRect();"
        + " return [(e.getAttribute('aria-label') || e.textContent.trim().slice(0, 30) || e.tagName), r.width, r.height]; })"
        + ".filter(([, w]) => w > 0).map(([n, w, h]) => n + '|' + w + '|' + h)";

    /// <summary>The rows lying fully inside the view of the first list.</summary>
    private const string _ShownRows = "() => { const list = document.querySelector('.ni-list'); const view = list.querySelector('.ni-list-viewport')"
        + ".getBoundingClientRect(); return [...list.querySelectorAll('.ni-list-row[data-state=ready]')].filter(r => { const b = r.getBoundingClientRect();"
        + " return b.top >= view.top - 0.5 && b.bottom <= view.bottom + 0.5; }).length; }";

    /// <summary>The visible icon buttons with an icon, each as label, button width and height, icon width and height,
    /// and the size
    /// of the icon token (<c>--icon</c>, measured on a probe), separated by <c>|</c>.</summary>
    private const string _IconButtons = "() => { const probe = document.createElement('div'); probe.style.width = 'var(--icon)'; document.body.append(probe);"
        + " const token = probe.getBoundingClientRect().width; probe.remove();"
        + " return [...document.querySelectorAll('.ni-icon-button')].filter(e => e.checkVisibility({ checkVisibilityCSS: true, checkOpacity: true })"
        + " && !e.closest('[inert]') && e.querySelector('.ni-icon')).map(e => { const b = e.getBoundingClientRect();"
        + " const i = e.querySelector('.ni-icon').getBoundingClientRect();"
        + " return [(e.getAttribute('aria-label') || 'icon button'), b.width, b.height, i.width, i.height, token].join('|'); }); }";

    /// <summary>The window sizes: a desktop window and a phone window, each measured with both pointers.</summary>
    private static readonly (int Width, int Height)[] _Sizes = [(1920, 1080), (390, 844)];

    [Test, Property("Card", "TEST-UI-DENSITY")]
    public async Task CompactSizesFollowThePointer()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, IsMobile = false });
        IPage touchPage = await touch.NewPageAsync();
        await OpenInteractiveAsync(touchPage, sample.Root.AbsoluteUri);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        bool touchCoarse = await touchPage.EvaluateAsync<bool>("() => matchMedia('(pointer: coarse)').matches");
        bool mouseCoarse = await Page.EvaluateAsync<bool>("() => matchMedia('(pointer: coarse)').matches");

        // Without a coarse pointer under touch emulation the touch sizes cannot be measured at all: say so instead of a
        // size finding.
        await Assert.That(touchCoarse).IsTrue().Because("touch emulation (HasTouch) did not make (pointer: coarse) match in this browser");
        await Assert.That(mouseCoarse).IsFalse().Because("the mouse context reports a coarse pointer");

        List<string> findings = [];
        int shownRows = 0;
        int topRowButtons = 0;
        string[] iconButtons = [];
        foreach ((IPage page, bool coarse) in new[] { (Page, false), (touchPage, true) })
        {
            foreach ((int width, int height) in _Sizes)
            {
                await page.SetViewportSizeAsync(width, height);
                string where = Invariant($"{(coarse ? "touch" : "mouse")} {width}×{height}");
                Measured measured = await _MeasureAsync(sample, page, coarse, width >= _TableWidth);
                findings.AddRange(measured.Findings.Select(finding => where + ": " + finding));
                topRowButtons += measured.TopRowButtons;
                if (!coarse && width == 1920)
                {
                    shownRows = measured.ShownRows;
                }

                if (coarse && width == 390)
                {
                    iconButtons = measured.IconButtons;
                }
            }
        }

        await Assert.That(findings).IsEmpty().Because(string.Join('\n', findings));
        await Assert.That(shownRows).IsGreaterThanOrEqualTo(36).Because("rows fully shown on Lists at 1920 × 1080 with a mouse");
        await Assert.That(topRowButtons).IsGreaterThan(0).Because("no top-row button was found to measure");
        await Assert.That(iconButtons).IsNotEmpty().Because("no icon button on Lists or the Dashboard at 390 × 844 with touch");
        string[] drawn = [.. iconButtons.Where(static button => !_KeepsDrawnSize(button))];
        await Assert.That(drawn).IsEmpty().Because("icon buttons whose icon is not the icon token or not smaller than the button: "
            + string.Join(", ", drawn));
    }

    /// <summary>Whether an icon button keeps its icon at the icon token's size, smaller than the button in both
    /// directions, and
    /// whether the button itself reaches the touch floor.</summary>
    /// <param name="button">One entry of <see cref="_IconButtons"/>.</param>
    /// <returns>True when all of it holds.</returns>
    private static bool _KeepsDrawnSize(string button)
    {
        string[] parts = button.Split('|');
        double[] sizes = [.. parts[^5..].Select(static part => double.Parse(part, CultureInfo.InvariantCulture))];
        (double buttonWidth, double buttonHeight, double iconWidth, double iconHeight, double token) = (sizes[0], sizes[
            1], sizes[2], sizes[3], sizes[4]);
        return buttonWidth >= 40 - _Tolerance && buttonHeight >= 40 - _Tolerance
            && Math.Abs(iconWidth - token) <= _Tolerance && Math.Abs(iconHeight - token) <= _Tolerance
            && iconWidth < buttonWidth && iconHeight < buttonHeight;
    }

    /// <summary>The computed height of a probe element as high as <c>--list-entry</c>, in CSS px.</summary>
    private const string _EntryHeight = "() => { const probe = document.createElement('div'); probe.style.height = 'var(--list-entry)';"
        + " document.body.append(probe); const height = probe.getBoundingClientRect().height; probe.remove(); return height; }";

    [Test]
    public async Task ListEntrySwitchesWithThePointerNotTheWidth()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, IsMobile = false });
        IPage touchPage = await touch.NewPageAsync();
        List<string> heights = [];
        foreach ((IPage page, string kind) in new[] { (Page, "mouse"), (touchPage, "touch") })
        {
            await OpenInteractiveAsync(page, sample.Root.AbsoluteUri);
            foreach ((int width, int height) in _Sizes)
            {
                await page.SetViewportSizeAsync(width, height);
                double entry = await page.EvaluateAsync<double>(_EntryHeight);
                heights.Add(Invariant($"{kind} {width}: {entry:F1}"));
            }
        }

        await Assert.That(heights).IsEquivalentTo(["mouse 1920: 40.0", "mouse 390: 40.0", "touch 1920: 48.0", "touch 390: 48.0"]);
    }

    [Test]
    public async Task SortButtonFillsItsHeaderWithAMouse()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await Lists.ListJourneys.OpenAsync(Page, sample);
        ILocator sort = Page.Locator(".ni-list-sort").First;
        await sort.WaitForAsync();
        double[] box = await sort.EvaluateAsync<double[]>("e => { const r = e.getBoundingClientRect(); return [r.width, r.height,"
            + " e.closest('.ni-list-colhead').getBoundingClientRect().height]; }");

        await Assert.That(box[1]).IsEqualTo(box[2]).Because("the sort button is as high as its header");
        await Assert.That(box[2]).IsEqualTo(24).Within(_Tolerance);
        await Assert.That(box[0]).IsGreaterThanOrEqualTo(24 - _Tolerance);
    }

    /// <summary>The least window width at which the sample's synthetic list is a table (its columns fit); below it the
    /// list shows
    /// cards, whose rows have their natural height.</summary>
    private const int _TableWidth = 1280;

    /// <summary>What one pointer and window combination measured.</summary>
    /// <param name="Findings">Each size that missed its value, readable.</param>
    /// <param name="ShownRows">The rows fully shown on Lists.</param>
    /// <param name="TopRowButtons">How many top-row buttons were measured.</param>
    /// <param name="IconButtons">The visible icon buttons with their icon and the icon token
    /// (<see cref="_IconButtons"/>).</param>
    private sealed record Measured(IReadOnlyList<string> Findings, int ShownRows, int TopRowButtons,
        string[] IconButtons);

    /// <summary>Measures the Lists page and the Dashboard with one pointer in the current window size.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="page">The page of the pointer's context.</param>
    /// <param name="coarse">True for the touch context.</param>
    /// <param name="wide">True when the window is wide enough for the synthetic list's table form.</param>
    /// <returns>What was measured.</returns>
    private static async Task<Measured> _MeasureAsync(UiSample sample, IPage page, bool coarse, bool wide)
    {
        List<string> findings = [];
        double row = coarse
            ? 36
            : 24;
        int topRow = 0;

        // Lists: a one-line row, the header (table form), the top-row buttons and an input, and the rows the view
        // shows.
        await Lists.ListJourneys.OpenAsync(page, sample);
        int shown = 0;
        if (wide)
        {
            ILocator ready = page.Locator(".ni-list-row[data-state=ready]").First;
            await ready.WaitForAsync();
            _Expect(findings, "list row height", await _HeightAsync(ready), row);
            if (!coarse)
            {
                _Expect(findings, "list header height", await _HeightAsync(page.Locator(".ni-list-headrow").First), 24);
                shown = await page.EvaluateAsync<int>(_ShownRows);
            }
        }

        if (!coarse)
        {
            topRow += await _TopRowButtonsAsync(page, findings, "Lists");
            _Expect(findings, "input height", await _HeightAsync(page.Locator("[data-test=list-kind]")), 28);
        }

        findings.AddRange(await _TargetsAsync(page, coarse, "Lists"));
        string[] icons = await page.EvaluateAsync<string[]>(_IconButtons);

        // A one-line row where the synthetic list shows cards: the growing list, prefilled.
        if (!wide)
        {
            _ = await page.Locator("[data-test=list-kind]").SelectOptionAsync("growing");
            _ = await page.Locator("[data-test=list-prefill]").SelectOptionAsync("1000000");
            ILocator ready = page.Locator(".ni-list-row[data-state=ready]").First;
            await ready.WaitForAsync();
            await Lists.ListJourneys.SettledAsync(page);
            _Expect(findings, "one-line row height (growing list)", await _HeightAsync(ready), row);
        }

        // The app menu's entries.
        await Shells.AppMenuButton(page).ClickAsync();
        ILocator item = page.Locator(".ni-menu-item:visible").First;
        await item.WaitForAsync();
        if (!coarse)
        {
            _Expect(findings, "app menu entry height", await _HeightAsync(item), 28);
        }

        findings.AddRange(await _TargetsAsync(page, coarse, "app menu"));
        await page.Keyboard.PressAsync("Escape");

        // Dashboard: its top-row buttons and the widget tools.
        await Dashboard.DashboardJourneys.OpenAsync(page, sample);
        if (!coarse)
        {
            topRow += await _TopRowButtonsAsync(page, findings, "Dashboard");
        }

        findings.AddRange(await _TargetsAsync(page, coarse, "Dashboard"));
        icons = [.. icons, .. await page.EvaluateAsync<string[]>(_IconButtons)];
        return new Measured(findings, shown, topRow, icons);
    }

    /// <summary>Checks every visible top-row button at the mouse control height (28 px).</summary>
    /// <param name="page">The page.</param>
    /// <param name="findings">Receives each miss.</param>
    /// <param name="where">The page name for the finding.</param>
    /// <returns>How many buttons were measured.</returns>
    private static async Task<int> _TopRowButtonsAsync(IPage page, List<string> findings, string where)
    {
        double[] heights = await page.Locator("[data-test=top-row] button:visible").EvaluateAllAsync<double[]>(
            "all => all.map(e => e.getBoundingClientRect().height)");
        foreach (double height in heights)
        {
            _Expect(findings, where + " top-row button height", height, 28);
        }

        return heights.Length;
    }

    /// <summary>With touch: every visible target whose hit area is below 40 × 40 px. With a mouse: none (the mouse
    /// floor is
    /// TEST-UI-RESPONSIVE's).</summary>
    /// <param name="page">The page.</param>
    /// <param name="coarse">True for the touch context.</param>
    /// <param name="where">The page name for the finding.</param>
    /// <returns>The findings.</returns>
    private static async Task<IReadOnlyList<string>> _TargetsAsync(IPage page, bool coarse, string where)
    {
        if (!coarse)
        {
            return [];
        }

        List<string> findings = [];
        foreach (string target in await page.EvaluateAsync<string[]>(_Targets))
        {
            string[] parts = target.Split('|');
            double width = double.Parse(parts[^2], CultureInfo.InvariantCulture);
            double height = double.Parse(parts[^1], CultureInfo.InvariantCulture);
            if (width < 40 - _Tolerance || height < 40 - _Tolerance)
            {
                findings.Add(Invariant($"{where} target '{string.Join('|', parts[..^2])}' {width:F1}×{height:F1}, expected at least 40×40"));
            }
        }

        return findings;
    }

    /// <summary>The bounding height of the first element of a locator.</summary>
    /// <param name="locator">The locator.</param>
    /// <returns>The height in CSS px.</returns>
    private static Task<double> _HeightAsync(ILocator locator) =>
        locator.First.EvaluateAsync<double>("e => e.getBoundingClientRect().height");

    /// <summary>Adds a finding when <paramref name="actual"/> misses <paramref name="expected"/> by more than the
    /// tolerance.</summary>
    /// <param name="findings">Receives the miss.</param>
    /// <param name="what">What was measured.</param>
    /// <param name="actual">The measured size in CSS px.</param>
    /// <param name="expected">The size of the scale in CSS px.</param>
    private static void _Expect(List<string> findings, string what, double actual, double expected)
    {
        if (Math.Abs(actual - expected) > _Tolerance)
        {
            findings.Add(Invariant($"{what} {actual:F1} px, expected {expected:F1} px"));
        }
    }

    #endregion

    #region Text floor

    /// <summary>The visible texts whose computed font size is below the floor (first argument), or below the badge
    /// floor (second
    /// argument, 0 for none) outside a count badge; each as size and text.</summary>
    private const string _SmallTexts = "([floor, badgeFloor]) => { const out = []; const walk = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);"
        + " while (walk.nextNode()) { const t = walk.currentNode.nodeValue.trim(); const p = walk.currentNode.parentElement;"
        + " if (!t || !p || !p.checkVisibility({ checkVisibilityCSS: true })) { continue; } const size = parseFloat(getComputedStyle(p).fontSize);"
        + " if (size < floor - 0.01 || (badgeFloor > 0 && size < badgeFloor - 0.01 && !p.closest('.ni-badge-count'))) {"
        + " out.push(size + ' px ' + p.tagName.toLowerCase() + '.' + p.className + ' \"' + t.slice(0, 30) + '\"'); } } return [...new Set(out)]; }";

    /// <summary>The floors at UI scale 100 %: no text below 10 px, below 11 px only count badges.</summary>
    private static readonly double[] _FloorsAt100 = [10.0, 11.0];

    /// <summary>The floor at UI scale 90 %: no text below 9 px (no badge floor).</summary>
    private static readonly double[] _FloorsAt90 = [9.0, 0.0];

    [Test, Property("Card", "TEST-UI-DENSITY-TEXT-FLOOR")]
    public async Task NoTextBelowTheFloor()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        string[] pages = [.. Pages.BasePages.Ids, "dashboard", "gallery"];
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        List<string> findings = [];
        List<string> bodies = [];

        // UI scale 100 %: body 12.5 px, nothing below 10 px, below 11 px only count badges.
        foreach ((int width, int height) in _Sizes)
        {
            await Page.SetViewportSizeAsync(width, height);
            foreach (string id in pages)
            {
                await Pages.BasePages.ShowAsync(sample, Page, id);
                string where = Invariant($"100 % {width}×{height} {id}: ");
                bodies.Add(where + await Page.EvaluateAsync<string>("() => getComputedStyle(document.body).fontSize"));
                findings.AddRange((await Page.EvaluateAsync<string[]>(_SmallTexts, _FloorsAt100)).Select(text => where
                    + text));
            }
        }

        // UI scale 90 %: nothing below 9 px.
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":90}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("style", new Regex("font-size:\\s*90%"));
        foreach ((int width, int height) in _Sizes)
        {
            await Page.SetViewportSizeAsync(width, height);
            foreach (string id in pages)
            {
                await Pages.BasePages.ShowAsync(sample, Page, id);
                string where = Invariant($"90 % {width}×{height} {id}: ");
                findings.AddRange((await Page.EvaluateAsync<string[]>(_SmallTexts, _FloorsAt90)).Select(text => where
                    + text));
            }
        }

        string[] wrongBodies = [.. bodies.Where(static body => !body.EndsWith(": 12.5px", StringComparison.Ordinal))];
        await Assert.That(wrongBodies).IsEmpty().Because(string.Join('\n', wrongBodies));
        await Assert.That(findings).IsEmpty().Because(string.Join('\n', findings));
    }

    #endregion
}
