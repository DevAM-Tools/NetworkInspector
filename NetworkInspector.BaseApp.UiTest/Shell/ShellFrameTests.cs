// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The shell regions, the collapsible page rail, the one scroll region, and the phone drawer.</summary>
/// <remarks>
/// Sync: the 744 px band, <c>.ni-rail</c>, and <c>[data-test=app-menu]</c> of
/// NetworkInspector.BaseApp/Styles/shell.css.
/// </remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ShellFrameTests : JourneyTest
{
    [Test, Property("Card", "TEST-UI-SHELL")]
    public async Task RegionsCollapseScrollAndDrawer()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        bool regions = await Page.Locator(".ni-rail").IsVisibleAsync() && await Page.Locator(".ni-page-area").IsVisibleAsync()
            && await Page.Locator(".ni-statusbar").IsVisibleAsync();
        ILocator title = Page.Locator("[data-test=top-row] .ni-page-title:visible");
        bool topRow = await title.CountAsync() == 1 && await title.InnerTextAsync() == "Counter";
        int shellToolbars = await Page.Locator(".ni-toolbar").CountAsync();
        int menuBars = await Page.EvaluateAsync<int>("() => [...document.querySelectorAll('[role=menubar]')].filter(e => !e.closest('.ni-app-menu')).length");
        await ShotAsync(Page, "shell-1280-counter");

        // Collapse: the page area grows (the rail starts collapsed, so the test expands it first).
        await Shells.ExpandRailAsync(sample, Page);
        float before = (await Page.Locator(".ni-page-area").BoundingBoxAsync())!.Width;
        await Page.Locator("[data-test=menu-collapse]").ClickAsync();
        await Assertions.Expect(Page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "true");
        float after = (await Page.Locator(".ni-page-area").BoundingBoxAsync())!.Width;
        await Page.Locator("[data-test=menu-collapse]").ClickAsync();
        await Assertions.Expect(Page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "false");

        // Only the page area scrolls: a long page (About with every license text open) moves under a still rail and
        // status bar.
        await Shells.OpenFromRailAsync(Page, "about");
        _ = await Page.Locator("details.ni-license-text").EvaluateAllAsync<int>("all => { all.forEach(d => d.open = true); return all.length; }");
        float railTop = (await Page.Locator(".ni-rail").BoundingBoxAsync())!.Y;
        float statusTop = (await Page.Locator(".ni-statusbar").BoundingBoxAsync())!.Y;
        int scrolled = await Page.Locator(".ni-page-area").EvaluateAsync<int>("e => { e.scrollTop = 600; return e.scrollTop; }");
        await Page.Mouse.WheelAsync(0, 400);
        int documentTop = await Page.EvaluateAsync<int>("() => document.scrollingElement.scrollTop");
        float railAfter = (await Page.Locator(".ni-rail").BoundingBoxAsync())!.Y;
        float statusAfter = (await Page.Locator(".ni-statusbar").BoundingBoxAsync())!.Y;

        // Phone: the app-menu button opens the drawer, Escape closes it, focus returns to the button.
        await Page.SetViewportSizeAsync(320, 568);
        ILocator button = Shells.AppMenuButton(Page);
        await button.ClickAsync();
        await Assertions.Expect(Page.Locator("[data-test=drawer]")).ToBeVisibleAsync();
        await ShotAsync(Page, "shell-320-drawer");
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(Page.Locator("[data-test=drawer]")).ToHaveCountAsync(0);
        await Assertions.Expect(button).ToBeFocusedAsync();
        await ShotAsync(Page, "shell-320-about");

        await Assert.That(regions).IsTrue();
        await Assert.That(after).IsGreaterThan(before);
        await Assert.That(scrolled).IsGreaterThan(0);
        await Assert.That(documentTop).IsEqualTo(0);
        await Assert.That(railAfter).IsEqualTo(railTop);
        await Assert.That(statusAfter).IsEqualTo(statusTop);
        await Assert.That(menuBars).IsEqualTo(0);
        await Assert.That(topRow).IsTrue();
        await Assert.That(shellToolbars).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-UI-SHELL-DRAWER-EDGE")]
    public async Task DrawerAt743RailAt744()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(743, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        bool railAt743 = await Page.Locator(".ni-rail").IsVisibleAsync();
        await Shells.AppMenuButton(Page).ClickAsync();
        await Assertions.Expect(Page.Locator("[data-test=drawer] .ni-menu-entry").First).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(Page.Locator("[data-test=drawer]")).ToHaveCountAsync(0);

        // From 744 px the rail shows beside the page with the app-menu button on top; the phone button is gone.
        await Page.SetViewportSizeAsync(744, 900);
        await Assertions.Expect(Page.Locator(".ni-rail")).ToBeVisibleAsync();
        int buttons = await Shells.AppMenuButton(Page).CountAsync();
        bool inRail = await Page.Locator(".ni-rail [data-test=app-menu]").IsVisibleAsync();
        float buttonTop = (await Page.Locator(".ni-rail [data-test=app-menu]").BoundingBoxAsync())!.Y;
        float firstEntryTop = (await Page.Locator(".ni-rail .ni-menu-entry").First.BoundingBoxAsync())!.Y;
        float railRight = (await Page.Locator(".ni-rail").BoundingBoxAsync()) is { } rail
            ? rail.X + rail.Width
            : 0;
        float pageLeft = (await Page.Locator(".ni-page-area").BoundingBoxAsync())!.X;

        await Assert.That(railAt743).IsFalse();
        await Assert.That(buttons).IsEqualTo(1);
        await Assert.That(inRail).IsTrue();
        await Assert.That(buttonTop).IsLessThan(firstEntryTop);
        await Assert.That(pageLeft).IsGreaterThanOrEqualTo(railRight - 1);
    }
}

/// <summary>The page rail: every visible page and nothing else, in order with the base pages as the lower block and the
/// Exit control
/// below them, the current mark, the plugin badge, Settings in one click, and a page added while running.</summary>
/// <remarks>
/// Sync: the class names and data-* hooks of NetworkInspector.BaseApp/Components/Shell/PageRail.razor (.ni-menu-entry,
/// data-page, data-test=rail-base) and RailExit.razor (data-test=rail-exit).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample with a plugin.
public sealed class PageRailTests : JourneyTest
{
    /// <summary>The working pages of the sample with its plugin in rail order: Welcome and the sample's pages (its
    /// ungrouped pages, then
    /// its Demo group), then the plugin's page.</summary>
    private static readonly string[] _Working = ["welcome", "dashboard", "counter", "demo", "lists", "ten-lists", "gallery", "developer",
        "sample-plugin"];

    /// <summary>The base pages of the lower block in rail order: they end with Plugins, Settings, and About.</summary>
    private static readonly string[] _Base = ["messages", "jobs", "commands", "plugins", "settings", "about"];

    [Test, Property("Card", "TEST-UI-MENU-PANEL")]
    public async Task EveryPageInOrderBaseBlockLastCurrentMarkPluginBadgeSettingsInOneClickAndLiveAdd()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        await Shells.ExpandRailAsync(sample, Page);
        await Assertions.Expect(other.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "false");

        // Every visible page and nothing else: the rail's entries against ui.pages; the base pages form the lower
        // block.
        IReadOnlyList<string> order = await Shells.MenuIdsAsync(Page);
        string[] baseBlock = await Page.Locator(".ni-rail [data-test=rail-base] .ni-menu-entry").EvaluateAllAsync<string[]>("all => all.map(e => e.dataset.page)");
        int notPages = await Page.Locator(".ni-rail .ni-menu-entries > :not(.ni-menu-entry):not(.ni-rail-group)").CountAsync();
        IReadOnlyList<string> controls = await Shells.RailControlsAsync(Page);
        using JsonDocument listed = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.pages"));
        string[] pages = [.. listed.RootElement.GetProperty("pages").EnumerateArray().Select(static page => page.GetProperty(
            "id").GetString()!)];
        string? current = await Shells.Entry(Page, "counter").GetAttributeAsync("aria-current");
        string badge = await Shells.Entry(Page, "sample-plugin").Locator(".ni-badge-plugin").InnerTextAsync();

        // One click on the rail opens Settings, in both windows.
        await Shells.Entry(Page, "settings").ClickAsync();
        await Shells.ExpectShownAsync(Page, "settings");
        await Shells.ExpectShownAsync(other, "settings");
        string? settingsCurrent = await Shells.Entry(Page, "settings").GetAttributeAsync("aria-current");

        // A page added while running shows in both windows at its declared place, without a reload.
        await Page.EvaluateAsync("() => window.__niMarker = 1");
        _ = await Shells.RunAsync(sample, "sample.page.add", "{\"id\":\"counter-2\",\"title\":\"Counter 2\"}");
        await Assertions.Expect(Shells.Entry(Page, "counter-2")).ToBeVisibleAsync();
        await Assertions.Expect(Shells.Entry(other, "counter-2")).ToBeVisibleAsync();
        IReadOnlyList<string> afterAdd = await Shells.MenuIdsAsync(other);
        int marker = await Page.EvaluateAsync<int>("() => window.__niMarker || 0");
        await ShotAsync(Page, "shell-1280-rail-expanded");

        await Assert.That(order).IsEquivalentTo([.. _Working, .. _Base], CollectionOrdering.Matching);
        await Assert.That(baseBlock).IsEquivalentTo(_Base, CollectionOrdering.Matching);
        await Assert.That(order).IsEquivalentTo(pages);
        await Assert.That(notPages).IsEqualTo(0);
        await Assert.That(controls).IsEquivalentTo([.. _Working, .. _Base, "menu-collapse", "rail-exit"], CollectionOrdering.Matching);
        await Assert.That(current).IsEqualTo("page");
        await Assert.That(badge).IsEqualTo("Sample plugin");
        await Assert.That(settingsCurrent).IsEqualTo("page");
        await Assert.That(afterAdd).IsEquivalentTo(["welcome", "dashboard", "counter", "counter-2", .. _Working[3..], .. _Base], CollectionOrdering
            .Matching);
        await Assert.That(marker).IsEqualTo(1);
    }
}

/// <summary>An unknown page icon shows the neutral icon and becomes one Warning, whatever the number of windows and
/// renders.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class MenuIconFallbackTests : JourneyTest
{
    [Test]
    public async Task UnknownIconShowsNeutralIconAndOneWarning()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        _ = await Shells.RunAsync(sample, "sample.page.add", "{\"id\":\"counter-2\",\"title\":\"Counter 2\",\"icon\":\"no-such-icon\"}");
        await Assertions.Expect(Shells.Entry(Page, "counter-2").Locator("svg")).ToHaveCountAsync(1);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        await Assertions.Expect(Shells.Entry(other, "counter-2").Locator("svg")).ToHaveCountAsync(1);
        _ = await Shells.RunAsync(sample, "ui.theme.set", "{\"value\":\"light\"}");
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("data-theme", "light");

        IReadOnlyList<ListedMessage> warnings = [.. (await Shells.MessagesAsync(sample))
            .Where(static message => message.Type == "warning" && message.Text.Contains("no-such-icon", StringComparison.Ordinal))];

        await Assert.That(warnings.Count).IsEqualTo(1);
        await Assert.That(warnings[0].Text).IsEqualTo("Page counter-2: unknown icon 'no-such-icon'; the neutral icon is shown.");
    }
}

/// <summary>Rail entries are links: modified clicks open a new page natively at the page address (its deep link then
/// makes the page
/// shared), a plain click navigates every window by command without a page load.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class MenuLinkTests : JourneyTest
{
    [Test]
    public async Task ModifiedClicksOpenNewPagesPlainClickNavigatesWithoutLoad()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Page.EvaluateAsync("() => window.__niMarker = 1");

        // A plain click: every window navigates by command, this one without a page load.
        await Shells.Entry(Page, "messages").ClickAsync();
        await Shells.ExpectShownAsync(Page, "messages");
        int marker = await Page.EvaluateAsync<int>("() => window.__niMarker || 0");
        string path = new Uri(Page.Url).AbsolutePath;

        // Modified clicks: the browser opens the page address in a new page.
        IPage ctrl = await Context.RunAndWaitForPageAsync(() => Shells.Entry(Page, "jobs").ClickAsync(new() { Modifiers = [
            KeyboardModifier.Control] }));
        await ctrl.WaitForURLAsync("**/jobs");
        IPage shift = await Context.RunAndWaitForPageAsync(() => Shells.Entry(Page, "commands").ClickAsync(new() { Modifiers = [
            KeyboardModifier.Shift] }));
        await shift.WaitForURLAsync("**/commands");

        await Assert.That(path).IsEqualTo("/messages");
        await Assert.That(marker).IsEqualTo(1);
    }
}
