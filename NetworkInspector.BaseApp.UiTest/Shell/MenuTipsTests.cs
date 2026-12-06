// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Base menu and drawer entry tooltips, menu tooltip placement beside menus and submenus, and menu bar
/// tooltips and disabled reasons.</summary>
/// <remarks>Host effect: Contained (in-process sample, headless Edge).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class MenuTipsTests : JourneyTest
{
    /// <summary>Returns true when two boxes overlap with positive intersection area.</summary>
    /// <param name="a">First box.</param>
    /// <param name="b">Second box.</param>
    /// <returns>True on overlap.</returns>
    private static bool _Overlaps(LocatorBoundingBoxResult a, LocatorBoundingBoxResult b) =>
        !(a.X + a.Width <= b.X || a.X >= b.X + b.Width || a.Y + a.Height <= b.Y || a.Y >= b.Y + b.Height);

    [Test, Property("Card", "TEST-UI-BASE-ENTRY-TIPS")]
    public async Task EveryBaseMenuAndDrawerEntryHasTipAndLongPressOnExitDoesNotRunIt()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "profiles.create", "{\"name\":\"work\"}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // Desktop 1920: base app-menu entries carry aria-description and data-tip beyond their label, in EN and DE.
        await _CheckDesktopBaseMenuTipsAsync(expectGerman: false);
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "de");
        await _CheckDesktopBaseMenuTipsAsync(expectGerman: true);

        // Phone 390: drawer Menu node, base branches, and Exit carry tips; long press on Exit shows tip and does NOT
        // open the close question or end the application.
        await Page.SetViewportSizeAsync(390, 844);
        await Shells.AppMenuButton(Page).ClickAsync();
        ILocator drawer = Page.Locator("[data-test=drawer]");
        await Assertions.Expect(drawer).ToBeVisibleAsync();

        ILocator menuNode = drawer.Locator("[data-menu='menu']");
        string? menuDesc = await menuNode.GetAttributeAsync("aria-description");
        string? menuTip = await menuNode.GetAttributeAsync("data-tip");
        await Assert.That(menuDesc).IsNotNull();
        await Assert.That(menuTip).IsEqualTo(menuDesc);

        ILocator drawerExit = drawer.Locator("[data-test=rail-exit]");
        string? exitDesc = await drawerExit.GetAttributeAsync("aria-description");
        await Assert.That(exitDesc).IsNotNull();

        // Simulate touch long press (>= 550 ms) followed by trailing click: tooltip shows, close popup never opens.
        await drawerExit.EvaluateAsync("""
            (el) => {
              el.dispatchEvent(new Event('touchstart', { bubbles: true, cancelable: true }));
            }
            """);
        await Assertions.Expect(Page.Locator("#ni-tip")).ToBeVisibleAsync(new() { Timeout = 2_000 });
        await drawerExit.EvaluateAsync("""
            (el) => {
              el.dispatchEvent(new Event('touchend', { bubbles: true, cancelable: true }));
              el.click();
            }
            """);
        await Assertions.Expect(Page.Locator("[data-popup-type='base.closeQuestion']")).ToHaveCountAsync(0);
        await Assert.That(sample.Run.IsCompleted).IsFalse();
    }

    [Test, Property("Card", "TEST-UI-MENU-TIP-PLACE")]
    public async Task MenuTooltipNeverCoversItsEntryOrOpenSubmenu()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "sample.counter.create", "{\"name\":\"Alpha\",\"startValue\":1}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // Open App menu -> Sample -> Counters (which opens a submenu beside it).
        await Shells.AppMenuButton(Page).ClickAsync();
        ILocator sampleBranch = Page.Locator("[data-menu='app/sample']");
        await Assertions.Expect(sampleBranch).ToBeVisibleAsync();
        await sampleBranch.ClickAsync();

        ILocator countersBranch = Page.Locator("[data-menu='app/sample/counters']");
        await Assertions.Expect(countersBranch).ToBeVisibleAsync();
        await countersBranch.ClickAsync();
        ILocator submenu = Page.Locator("[data-menu='app/sample/counters'] + [role='menu']");
        await Assertions.Expect(submenu).ToBeVisibleAsync();

        // Hover Counters while its submenu is open: tooltip must not overlap Counters or its open submenu.
        await Page.Mouse.MoveAsync(1, 1);
        await countersBranch.HoverAsync();
        ILocator tip = Page.Locator("#ni-tip");
        await Assertions.Expect(tip).ToBeVisibleAsync();
        LocatorBoundingBoxResult tipBox = (await tip.BoundingBoxAsync())!;
        LocatorBoundingBoxResult entryBox = (await countersBranch.BoundingBoxAsync())!;
        LocatorBoundingBoxResult subBox = (await submenu.BoundingBoxAsync())!;

        await Assert.That(_Overlaps(tipBox, entryBox)).IsFalse();
        await Assert.That(_Overlaps(tipBox, subBox)).IsFalse();
        await Assert.That(tipBox.X).IsGreaterThanOrEqualTo(0);
        await Assert.That(tipBox.Y).IsGreaterThanOrEqualTo(0);

        // Phone drawer at 390 x 844: focusing Menu node places tip inside viewport without overlapping the entry.
        await Page.SetViewportSizeAsync(390, 844);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.AppMenuButton(Page).ClickAsync();
        ILocator menuNode = Page.Locator("[data-test=drawer] [data-menu='menu']");
        await Assertions.Expect(menuNode).ToBeVisibleAsync();
        await menuNode.HoverAsync();
        await Assertions.Expect(tip).ToBeVisibleAsync();
        LocatorBoundingBoxResult drawerTipBox = (await tip.BoundingBoxAsync())!;
        LocatorBoundingBoxResult drawerEntryBox = (await menuNode.BoundingBoxAsync())!;

        await Assert.That(_Overlaps(drawerTipBox, drawerEntryBox)).IsFalse();
        await Assert.That(drawerTipBox.X).IsGreaterThanOrEqualTo(0);
        await Assert.That(drawerTipBox.X + drawerTipBox.Width).IsLessThanOrEqualTo(390);
    }

    [Test, Property("Card", "TEST-UI-MENU-BAR-TIPS")]
    public async Task MenuBarEntriesShowTooltipsAndDisabledReason()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "gallery").AbsoluteUri);

        // Open Gallery's File menu.
        ILocator fileRoot = Page.Locator(".ni-menubar [data-menu='file']");
        await fileRoot.ClickAsync();
        ILocator newCounter = Page.Locator(".ni-menubar [data-menu='file/new counter']");
        ILocator exportCounters = Page.Locator(".ni-menubar [data-menu='file/export']");
        ILocator tip = Page.Locator("#ni-tip");
        await Assertions.Expect(newCounter).ToBeVisibleAsync();

        // Accessible description + hover + keyboard focus + touch long press (without opening popup).
        string? newCounterDesc = await newCounter.GetAttributeAsync("aria-description");
        await Assert.That(newCounterDesc).Contains("new named counter");

        await newCounter.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(newCounterDesc!);
        await Page.Mouse.MoveAsync(1, 1);
        await Assertions.Expect(tip).ToBeHiddenAsync();

        await Page.Keyboard.PressAsync("ArrowDown");
        await Page.Keyboard.PressAsync("ArrowUp");
        await Assertions.Expect(tip).ToHaveTextAsync(newCounterDesc!);

        // Hide the keyboard tooltip (without closing the File menu) so touchstart's 500 ms long press must show it.
        await Page.EvaluateAsync("() => { const t = document.getElementById('ni-tip'); if (t) { t.hidden = true; t.textContent = ''; } }");
        await Assertions.Expect(tip).ToBeHiddenAsync();
        await newCounter.EvaluateAsync("el => el.dispatchEvent(new Event('touchstart', { bubbles: true }))");
        await Assertions.Expect(tip).ToBeVisibleAsync(new() { Timeout = 2_000 });
        await Assertions.Expect(tip).ToHaveTextAsync(newCounterDesc!);
        await newCounter.EvaluateAsync("""
            (el) => {
              el.dispatchEvent(new Event('touchend', { bubbles: true }));
              el.click();
            }
            """);
        await Assertions.Expect(Page.Locator("[data-popup-type]")).ToHaveCountAsync(0);

        // Disabled entry: aria-disabled="true", disabled reason as aria-description and tooltip, click does nothing.
        await Assertions.Expect(exportCounters).ToHaveAttributeAsync("aria-disabled", "true");
        string? disabledReason = await exportCounters.GetAttributeAsync("aria-description");
        await Assert.That(disabledReason).Contains("Nothing to export");
        await exportCounters.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(disabledReason!);
        await exportCounters.ClickAsync(new() { Force = true });
        await Assertions.Expect(Page.Locator("[data-popup-type]")).ToHaveCountAsync(0);
    }

    /// <summary>Verifies every base app-menu entry and Exit on desktop carry non-empty tooltips beyond their
    /// label.</summary>
    /// <param name="expectGerman">True when the window language is German.</param>
    /// <returns>A task.</returns>
    private async Task _CheckDesktopBaseMenuTipsAsync(bool expectGerman)
    {
        await Shells.AppMenuButton(Page).ClickAsync();
        ILocator profiles = Page.Locator("[data-menu='profiles']");
        ILocator help = Page.Locator("[data-menu='help']");
        await Assertions.Expect(profiles).ToBeVisibleAsync();

        foreach (ILocator branch in new[] { profiles, help })
        {
            string label = (await branch.InnerTextAsync()).Trim();
            string? tip = await branch.GetAttributeAsync("data-tip");
            string? desc = await branch.GetAttributeAsync("aria-description");
            await Assert.That(tip).IsNotNull();
            await Assert.That(tip).IsNotEqualTo(label);
            await Assert.That(desc).IsEqualTo(tip);
        }

        await profiles.ClickAsync();
        foreach (string key in new[] { "profiles/default", "profiles/work", "profiles/:manage" })
        {
            ILocator item = Page.Locator(Invariant($"[data-menu='{key}']"));
            string label = (await item.InnerTextAsync()).Trim();
            string? tip = await item.GetAttributeAsync("data-tip");
            string? desc = await item.GetAttributeAsync("aria-description");
            await Assert.That(tip).IsNotNull();
            await Assert.That(tip).IsNotEqualTo(label);
            await Assert.That(desc).IsEqualTo(tip);
            if (expectGerman)
            {
                await Assert.That(tip!).Contains("Profil");
            }
        }

        await Page.Keyboard.PressAsync("Escape");
        await Page.Keyboard.PressAsync("Escape");

        ILocator exit = Shells.RailExit(Page);
        string? exitTip = await exit.GetAttributeAsync("data-tip");
        string? exitDesc = await exit.GetAttributeAsync("aria-description");
        await Assert.That(exitTip).IsNotNull();
        await Assert.That(exitDesc).IsNotNull();
        await Assert.That(exitTip!).Contains("\n" + exitDesc);
    }
}
