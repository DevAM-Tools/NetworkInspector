// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using Icons = NetworkInspector.BaseApp.Components.Shared.Icons;

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Every control that opens and closes something in place stands first in its line and draws one icon pair
/// across the base:
/// the groups of Settings, the license entries of About, the contribution groups of the sample plugin's details, the
/// entries of the
/// sample's Gallery entry list, and the branches of the app menu's drawer, at 1280 and at 390 px.</summary>
/// <remarks>Contained: a headless browser and the in-process sample with its own settings folder. At 1280 px the app
/// menu has no drawer:
/// its branches fly out beside their parent, so they open to the side and not in place; the test checks that instead.
/// Sync: the hooks of
/// Components/Pages/Settings/SettingsPage.razor (data-test=settings, ni-settings-group-head),
/// Components/Shared/LicenseEntries.razor (license-entry,
/// ni-license-line, entry-expand), Components/Pages/PluginDetails.razor (contribution-kind-toggle),
/// Lists/EntryList.razor (ni-entry,
/// ni-entry-stripe, entry-expand), Components/Shell/AppMenu.razor (data-menu, aria-haspopup, ni-menu-flyout), the
/// drawer of
/// Shell.razor (data-test=drawer), and the drawings of <see cref="Icons.Expand"/> and
/// <see cref="Icons.Collapse"/>.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample per width, five pages.
public sealed class ExpandStartTests : JourneyTest
{
    #region Measuring

    /// <summary>Checks the shown open and close controls of one place. Each must hold exactly one chevron of the base
    /// pair, drawn as
    /// closed (<see cref="Icons.Expand"/>) while <c>aria-expanded</c> is false and as open
    /// (<see cref="Icons.Collapse"/>) while it is
    /// true, and no shown part of its line (the entry or license line, else the control itself; the entry's stripe
    /// aside) may start left
    /// of that chevron on the chevron's height. Answers <c>{ shown, closed, open, findings }</c> as JSON.</summary>
    /// <remarks>A drawing is compared as its parts with their sorted attributes, after the browser parsed the reference
    /// into an SVG
    /// element, so neither the serialization nor the attribute order of the page matters.</remarks>
    private const string _CheckScript = """
        (controls, [expand, collapse, place]) => {
          const drawingOf = (svg) => [...svg.children].map((part) => part.tagName.toLowerCase() + '('
            + [...part.attributes].map((a) => a.name + '=' + a.value).sort().join(',') + ')').join('');
          const parse = (inner) => {
            const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
            svg.innerHTML = inner;
            return drawingOf(svg);
          };
          const closedDrawing = parse(expand);
          const openDrawing = parse(collapse);
          const shows = (e) => { const box = e.getBoundingClientRect(); return box.width > 0 && box.height > 0 && e.checkVisibility(); };
          const nameOf = (e) => (e.getAttribute('aria-label') || e.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 40);
          const result = { shown: 0, closed: 0, open: 0, findings: [] };
          for (const control of controls.filter(shows)) {
            result.shown++;
            const what = place + ' "' + nameOf(control) + '"';
            const drawn = [...control.querySelectorAll('svg')].filter(shows);
            const glyphs = drawn.filter((svg) => drawingOf(svg) === closedDrawing || drawingOf(svg) === openDrawing);
            if (glyphs.length !== 1) {
              result.findings.push(what + ': ' + glyphs.length + ' chevrons of the pair among ' + drawn.map(drawingOf).join(' '));
              continue;
            }

            const glyph = glyphs[0];
            const open = control.getAttribute('aria-expanded') === 'true';
            const drawsOpen = drawingOf(glyph) === openDrawing;
            if (open) { result.open++; } else { result.closed++; }
            if (open !== drawsOpen) {
              result.findings.push(what + ': aria-expanded ' + open + ' but the chevron draws ' + (drawsOpen ? 'open' : 'closed'));
            }

            const line = control.closest('.ni-entry, .ni-license-line') ?? control;
            const box = glyph.getBoundingClientRect();
            const middle = box.top + box.height / 2;
            const before = [...line.querySelectorAll('*')]
              .filter((e) => !e.contains(glyph) && !glyph.contains(e) && !e.closest('.ni-entry-stripe') && !e.ownerSVGElement && shows(e))
              .filter((e) => { const b = e.getBoundingClientRect(); return b.top <= middle && b.bottom >= middle && b.left < box.left - 0.5; });
            if (before.length > 0) {
              result.findings.push(what + ': the chevron stands after ' + before.slice(0, 3).map((e) => e.getAttribute('class') ?? e.tagName).join(', '));
            }
          }

          return JSON.stringify(result);
        }
        """;

    /// <summary>The drawing of <see cref="Icons.Expand"/> (closed).</summary>
    private static readonly string _ClosedDrawing = Icons.TryGetDrawing(Icons.Expand, out string? drawing)
        ? drawing
        : throw new InvalidOperationException("Icons.Expand has no drawing.");

    /// <summary>The drawing of <see cref="Icons.Collapse"/> (open).</summary>
    private static readonly string _OpenDrawing = Icons.TryGetDrawing(Icons.Collapse, out string? drawing)
        ? drawing
        : throw new InvalidOperationException("Icons.Collapse has no drawing.");

    /// <summary>Makes sure one place shows a closed and an open control: with none open the first closed one is opened,
    /// with none
    /// closed the first open one is closed.</summary>
    /// <param name="scope">The place.</param>
    /// <param name="selector">The selector of its open and close controls, without the state.</param>
    /// <returns>A task.</returns>
    private static async Task _ShowBothStatesAsync(ILocator scope, string selector)
    {
        ILocator open = scope.Locator(selector + "[aria-expanded='true']:visible");
        ILocator closed = scope.Locator(selector + "[aria-expanded='false']:visible");
        await Assertions.Expect(scope.Locator(selector + ":visible").First).ToBeVisibleAsync();
        if (await open.CountAsync() == 0)
        {
            await closed.First.ClickAsync();
            await Assertions.Expect(open.First).ToBeVisibleAsync();
        }
        else if (await closed.CountAsync() == 0)
        {
            await open.First.ClickAsync();
            await Assertions.Expect(closed.First).ToBeVisibleAsync();
        }
    }

    /// <summary>Checks the controls of one place (<see cref="_CheckScript"/>) and adds what it found to
    /// <paramref name="findings"/>,
    /// also a place that shows no closed or no open control (the icon pair would then be unproven).</summary>
    /// <param name="scope">The place.</param>
    /// <param name="selector">The selector of its open and close controls.</param>
    /// <param name="place">The place's name in a finding.</param>
    /// <param name="findings">The findings so far.</param>
    /// <returns>A task.</returns>
    private static async Task _CheckAsync(ILocator scope, string selector, string place, List<string> findings)
    {
        await _ShowBothStatesAsync(scope, selector);
        string json = await scope.Locator(selector).EvaluateAllAsync<string>(_CheckScript,
            new object[] { _ClosedDrawing, _OpenDrawing, place });
        using JsonDocument result = JsonDocument.Parse(json);
        JsonElement root = result.RootElement;
        findings.AddRange(root.GetProperty("findings").EnumerateArray().Select(static finding => finding.GetString() ?? string
            .Empty));
        int shown = root.GetProperty("shown").GetInt32();
        int closed = root.GetProperty("closed").GetInt32();
        int open = root.GetProperty("open").GetInt32();
        if (closed == 0 || open == 0)
        {
            findings.Add(Invariant($"{place}: {shown} shown, {closed} closed, {open} open"));
        }
    }

    #endregion

    [Test, Property("Card", "TEST-UI-EXPAND-START")]
    [Arguments(1280, 900)]
    [Arguments(390, 844)]
    public async Task EveryOpenAndCloseControlStandsFirstInItsLineWithOneIconPair(int width, int height)
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(width, height);
        List<string> findings = [];

        // Settings: the head of each group.
        await Settings.SettingsJourneys.OpenAsync(Page, sample);
        await _CheckAsync(Page.Locator("[data-test=settings]"), ".ni-settings-group-head", "settings group", findings);

        // About: the license entries, each opening in place.
        await Pages.ListPageJourneys.OpenAsync(Page, sample, "about");
        await _CheckAsync(Licenses.LicenseHooks.Part(Page), "[data-test=license-entry] [data-test=entry-expand]", "license entry", findings);

        // Plugins: the contribution groups in the details of the sample plugin, opened with Details in its entry's
        // menu.
        await Pages.ListPageJourneys.OpenAsync(Page, sample, "plugins");
        ILocator plugin = Page.Locator(".ni-list-row[data-state='ready']").Filter(new()
        {
            Has = Page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^\\s*Sample plugin(\\s|$)") }),
        });
        await Pages.ListPageJourneys.OpenDetailsAsync(plugin);
        ILocator panel = Page.Locator("[data-test=details-panel]");
        await Assertions.Expect(panel.Locator("[data-test=plugin-details]")).ToBeVisibleAsync();
        await _CheckAsync(panel, "[data-test=contribution-kind-toggle]", "contribution group", findings);

        // Gallery: the entries of the entry lists, which open in place.
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "gallery").AbsoluteUri);
        ILocator gallery = Page.Locator("[data-test=entry-list-card]");
        await _CheckAsync(gallery, ".ni-list-row[data-state='ready'] [data-test=entry-expand]", "gallery entry", findings);

        // The Tab order matches the look: in every Gallery entry with tools the open and close control comes before the
        // first tool.
        string[] tabOrder = await gallery.Locator(".ni-list-row[data-state='ready'] .ni-entry").EvaluateAllAsync<string[]>("""
            (entries) => entries
              .filter((e) => e.querySelector('[data-test=entry-expand]') && e.querySelector('[data-tool]'))
              .filter((e) => e.querySelector('[data-test=entry-expand]').compareDocumentPosition(e.querySelector('[data-tool]'))
                & Node.DOCUMENT_POSITION_PRECEDING)
              .map((e) => e.querySelector('.ni-entry-title')?.textContent ?? '?')
            """);
        findings.AddRange(tabOrder.Select(static title => "gallery entry \"" + title + "\": a tool comes before the open control in the Tab order"));

        // The app menu: in the drawer (below 744 px) its branches open in place; from 744 px they fly out beside their
        // parent. The band
        // decides, not the drawer's visibility, which shows only once its opening ran.
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.AppMenuButton(Page).ClickAsync();
        string flyout = string.Empty;
        if (width < 744)
        {
            ILocator drawer = Page.Locator("[data-test=drawer]");
            await Assertions.Expect(drawer).ToBeVisibleAsync();
            await _CheckAsync(drawer, ".ni-menu-item[aria-haspopup='menu']", "drawer branch", findings);
        }
        else
        {
            await Shells.AppMenuNode(Page, "app/sample").ClickAsync();
            await Assertions.Expect(Shells.AppMenuNode(Page, "app/sample")).ToHaveAttributeAsync("aria-expanded", "true");
            flyout = await Shells.AppMenuNode(Page, "app/sample").EvaluateAsync<string>("(b) => getComputedStyle(b.nextElementSibling).position");
        }

        await Assert.That(string.Join(Environment.NewLine, findings)).IsEmpty();
        await Assert.That(flyout).IsEqualTo(width < 744
            ? string.Empty
            : "fixed");
    }
}
