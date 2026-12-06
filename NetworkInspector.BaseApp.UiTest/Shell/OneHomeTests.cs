// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>One home per function: every entry of the app menu, the page rail, the Exit control (once per band), and
/// the base pages'
/// top rows has a label of its own; theme, UI scale, and language have no control outside the Settings page.</summary>
/// <remarks>
/// Sync: the node keys of NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs and the class names and data-*
/// hooks of
/// AppMenu.razor, PageRail.razor, and PageTopRow.razor.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample with a plugin, two bands, every base page.
public sealed class OneHomeTests : JourneyTest
{
    /// <summary>The base pages whose top row the test reads, the sample's Dashboard included.</summary>
    private static readonly string[] _BasePages = ["welcome", "messages", "jobs", "commands", "plugins", "settings", "about", "dashboard"];

    /// <summary>The shown app-menu nodes as <c>[key, label]</c> pairs (the label without a plugin badge).</summary>
    private const string _MenuNodes = """
        () => [...document.querySelectorAll('[data-menu]')].filter((e) => e.checkVisibility() && e.closest('.ni-app-menu'))
          .map((e) => [e.dataset.menu, e.querySelector('.ni-menu-item-label')?.textContent.trim() ?? ''])
        """;

    /// <summary>The first shown, closed submenu of the app menu that is not in the list of opened keys, or
    /// null.</summary>
    private const string _NextClosed = """
        (opened) => [...document.querySelectorAll('.ni-app-menu [data-menu][aria-haspopup=menu][aria-expanded=false]')]
          .filter((e) => e.checkVisibility() && !opened.includes(e.dataset.menu)).map((e) => e.dataset.menu)[0] ?? null
        """;

    /// <summary>The labels of the shown controls inside a selector: the accessible name, else the text.</summary>
    private const string _Labels = """
        (selector) => [...document.querySelectorAll(selector)].filter((e) => e.checkVisibility())
          .map((e) => (e.getAttribute('aria-label') || e.textContent || '').trim()).filter((label) => label.length > 0)
        """;

    /// <summary>The shown controls of theme, UI scale, or language: a setting field of those keys, a theme switch, or a
    /// control
    /// whose name says so. A setting field without a box of its own (a compact row is <c>display: contents</c>) shows
    /// through its
    /// children.</summary>
    private const string _AppearanceControls = """
        () => {
          const keys = ['ui.theme', 'ui.scale', 'ui.language'];
          const words = /\b(theme|ui scale|language)\b/i;
          const shown = (e) => e.checkVisibility()
            || (getComputedStyle(e).display === 'contents' && [...e.children].some((c) => c.checkVisibility()));
          const found = [];
          for (const e of document.querySelectorAll('[data-setting], [data-test=theme-switch], button, select, input, a, [role^=menuitem]')) {
            if (!shown(e)) {
              continue;
            }

            const name = (e.getAttribute('aria-label') || e.textContent || '').trim();
            if (keys.includes(e.dataset.setting) || e.dataset.test === 'theme-switch' || (!e.dataset.setting && words.test(name))) {
              found.push(e.dataset.setting || name);
            }
          }

          return [...new Set(found)];
        }
        """;

    [Test, Property("Card", "TEST-UI-ONE-HOME")]
    public async Task NoLabelTwiceNoAppearanceControlOutsideSettings()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        List<string> twice = [];
        List<string> pageNamed = [];
        List<string> appearance = [];
        int settingsAppearance = 0;
        int railLabels = 0;
        int exitLabels = 0;
        using JsonDocument listed = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.pages"));
        int pageCount = listed.RootElement.GetProperty("pages").GetArrayLength();
        foreach ((int width, int height) in ((int, int)[])[(1920, 1080), (390, 844)])
        {
            string band = Invariant($"{width}×{height}");
            await Page.SetViewportSizeAsync(width, height);
            await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
            _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"counter\"}");
            await Shells.ExpectShownAsync(Page, "counter");

            // The rail starts collapsed to icons: expanded, its labels show (the drawer's copy is never collapsed).
            await Shells.ExpandRailAsync(sample, Page);

            // The shell's entries: every branch of the app menu with the page rail (in the drawer on a phone). No app
            // menu entry is
            // named like a rail page.
            (IReadOnlyList<string> menu, IReadOnlyList<string> rail) = await _AppMenuAndRailAsync(width < 744);
            railLabels += rail.Count;
            pageNamed.AddRange(menu.Intersect(rail, StringComparer.Ordinal).Select(label => Invariant(
                $"{band}: {label}")));

            // The one Exit control at the foot of the rail or the drawer counts once among the shell's labels.
            string[] exit = await Page.EvaluateAsync<string[]>(_Labels, "[data-test=rail-exit]");
            exitLabels += exit.Length;
            List<string> shell = [.. menu, .. rail, .. exit];
            appearance.AddRange((await Page.EvaluateAsync<string[]>(_AppearanceControls)).Select(control => Invariant(
                $"{band} menu: {control}")));
            await _CloseMenusAsync(width < 744);

            twice.AddRange(shell.GroupBy(static label => label, StringComparer.Ordinal).Where(static group => group
                .Count() > 1)
                .Select(group => Invariant($"{band} shell: {group.Key}")));

            // The top row of every base page: its tools repeat no shell label and none of their own; appearance only on
            // Settings.
            foreach (string id in _BasePages)
            {
                // Settings on its profile tab, searched for the ui keys, so the appearance rows show (the probe that
                // the check sees them).
                string parameters = id == "settings"
                    ? "{\"page\":\"settings\",\"parameters\":{\"tab\":\"profile\",\"search\":\"ui.\"}}"
                    : Invariant($"{{\"page\":\"{id}\"}}");
                _ = await Shells.RunAsync(sample, "ui.navigate", parameters);
                await Shells.ExpectShownAsync(Page, id);
                if (id == "settings")
                {
                    await Page.Locator("[data-setting='ui.theme']").WaitForAsync();
                }

                string[] tools = await Page.EvaluateAsync<string[]>(_Labels, "[data-test=top-row] [data-test=page-top] button, [data-test=top-row] [data-test=page-top] a");
                twice.AddRange(tools.Concat(shell.Distinct(StringComparer.Ordinal)).GroupBy(static label => label,
                    StringComparer.Ordinal)
                    .Where(static group => group.Count() > 1).Select(group => Invariant($"{band} {id}: {group.Key}")));
                string[] controls = await Page.EvaluateAsync<string[]>(_AppearanceControls);
                if (id == "settings")
                {
                    settingsAppearance += controls.Length;
                }
                else
                {
                    appearance.AddRange(controls.Select(control => Invariant($"{band} {id}: {control}")));
                }
            }
        }

        await Assert.That(twice).IsEmpty();
        await Assert.That(pageNamed).IsEmpty();
        await Assert.That(railLabels).IsEqualTo(2 * pageCount);
        await Assert.That(exitLabels).IsEqualTo(2);
        await Assert.That(appearance).IsEmpty();
        await Assert.That(settingsAppearance).IsGreaterThanOrEqualTo(6);
    }

    /// <summary>Opens the app menu (the drawer on a phone), opens every branch in turn, and collects the label of every
    /// node once,
    /// and the page rail's labels.</summary>
    /// <param name="phone">Whether the window is in the phone band: the drawer holds the menu, inline, and the
    /// pages.</param>
    /// <returns>The labels: one per node key of the app menu, and one per rail entry.</returns>
    private async Task<(IReadOnlyList<string> Menu, IReadOnlyList<string> Rail)> _AppMenuAndRailAsync(bool phone)
    {
        Dictionary<string, string> nodes = new(StringComparer.Ordinal);
        List<string> opened = [];
        if (phone)
        {
            _ = await Shells.OpenDrawerMenuAsync(Page);
        }
        else
        {
            await Shells.AppMenuButton(Page).ClickAsync();
        }

        await Assertions.Expect(Shells.AppMenuNode(Page, "profiles")).ToBeVisibleAsync();
        for (int round = 0; round < 50; round++)
        {
            foreach (string[] node in await Page.EvaluateAsync<string[][]>(_MenuNodes))
            {
                nodes[node[0]] = node[1];
            }

            string? next = await Page.EvaluateAsync<string?>(_NextClosed, opened);
            if (next is null)
            {
                break;
            }

            opened.Add(next);
            await Shells.AppMenuNode(Page, next).ClickAsync();
        }

        string rail = phone
            ? "[data-test=drawer] .ni-menu-entry .ni-menu-label"
            : ".ni-rail .ni-menu-entry .ni-menu-label";
        return ([.. nodes.Values], await Page.EvaluateAsync<string[]>(_Labels, rail));
    }

    /// <summary>Closes the app menu or the drawer.</summary>
    /// <param name="phone">Whether the drawer is open.</param>
    /// <returns>A task.</returns>
    private async Task _CloseMenusAsync(bool phone)
    {
        if (phone)
        {
            // Escape closes the open branch around the focus one level at a time, then the drawer.
            ILocator drawer = Page.Locator("[data-test=drawer]");
            for (int i = 0; i < 12 && await drawer.CountAsync() > 0; i++)
            {
                await Page.Keyboard.PressAsync("Escape");
            }

            await Assertions.Expect(drawer).ToHaveCountAsync(0);
            return;
        }

        await Page.Locator(".ni-page-area").FocusAsync();
        await Assertions.Expect(Shells.AppMenuNode(Page, "profiles")).ToHaveCountAsync(0);
    }
}
