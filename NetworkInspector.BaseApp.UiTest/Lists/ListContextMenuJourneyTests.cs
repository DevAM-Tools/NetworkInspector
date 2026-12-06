// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>Long press, right click, Shift+F10, and the context menu key open the same row menu with Copy and the
/// sample's
/// entries; the disabled entry shows its reason, ArrowRight opens the submenu, Escape closes the menu.</summary>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and a held touch.
public sealed class ListContextMenuJourneyTests : JourneyTest
{
    /// <summary>The entries of the sample's row menu after the base Copy.</summary>
    private static readonly string[] _Entries = ["Copy", "Show row number", "Mark", "More"];

    [Test, Property("Card", "TEST-UI-CONTEXT-MENU")]
    public async Task EveryInputOpensTheSameMenu()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await ListJourneys.OpenAsync(Page, sample);
        ILocator menu = Page.Locator("[data-test=context-menu]");

        // Right click on row 3.
        await ListJourneys.Row(Page, 3).ClickAsync(new() { Button = MouseButton.Right });
        IReadOnlyList<string> byRightClick = await _EntriesAsync(menu);

        // The disabled entry shows its reason on hover and on focus; ArrowRight opens the submenu; Escape closes the
        // menu.
        ILocator mark = menu.Locator("[role=menuitem]", new() { HasText = "Mark" });
        await mark.HoverAsync();
        await Assertions.Expect(Page.Locator(".ni-tip")).ToHaveTextAsync("Marking needs a writable source.");
        await Page.Mouse.MoveAsync(1, 1);
        await mark.FocusAsync();
        await Assertions.Expect(Page.Locator(".ni-tip")).ToHaveTextAsync("Marking needs a writable source.");
        ILocator more = menu.Locator("[role=menuitem]", new() { HasText = "More" });
        await more.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(menu.Locator("[role=menuitem]", new() { HasText = "Copy row number" })).ToBeVisibleAsync();

        // Escape in the submenu closes the submenu (focus back on More), the next Escape closes the menu.
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(more).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(menu).ToHaveCountAsync(0);

        // Shift+F10 and the context menu key on the focused list.
        await ListJourneys.Row(Page, 3).ClickAsync();
        await ListJourneys.SettledAsync(Page);
        await ListJourneys.FocusAsync(Page);
        await Page.Keyboard.PressAsync("Shift+F10");
        IReadOnlyList<string> byShiftF10 = await _EntriesAsync(menu);
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(menu).ToHaveCountAsync(0);
        await ListJourneys.FocusAsync(Page);
        await Page.Keyboard.PressAsync("ContextMenu");
        IReadOnlyList<string> byMenuKey = await _EntriesAsync(menu);
        await Page.Keyboard.PressAsync("Escape");

        // A long press at 320 × 568 with touch.
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 320, Height = 568 } });
        IPage phone = await touch.NewPageAsync();
        await ListJourneys.OpenAsync(phone, sample);
        await ListJourneys.Row(phone, 3).ScrollIntoViewIfNeededAsync();
        await ListJourneys.SettledAsync(phone);
        LocatorBoundingBoxResult row = (await ListJourneys.Row(phone, 3).BoundingBoxAsync())!;
        ICDPSession cdp = await touch.NewCDPSessionAsync(phone);
        Dictionary<string, object> point = new() { ["x"] = row.X + 40, ["y"] = row.Y + (row.Height / 2) };
        _ = await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchStart", ["touchPoints"] = new[] { point } });

        // Real-time wait the card demands: a long press is a touch held past --long-press (500 ms).
        await Task.Delay(700);
        _ = await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchEnd", ["touchPoints"] = Array.Empty<object>() });
        ILocator phoneMenu = phone.Locator("[data-test=context-menu]");
        IReadOnlyList<string> byLongPress = await _EntriesAsync(phoneMenu);
        await ShotAsync(phone, "list-320-long-press-menu");

        await Assert.That(byRightClick).IsEquivalentTo(_Entries);
        await Assert.That(byShiftF10).IsEquivalentTo(_Entries);
        await Assert.That(byMenuKey).IsEquivalentTo(_Entries);
        await Assert.That(byLongPress).IsEquivalentTo(_Entries);
    }

    /// <summary>Waits for the menu and reads its top-level entry labels.</summary>
    /// <param name="menu">The menu.</param>
    /// <returns>The labels.</returns>
    private static async Task<IReadOnlyList<string>> _EntriesAsync(ILocator menu)
    {
        await Assertions.Expect(menu).ToBeVisibleAsync();
        return await menu.EvaluateAsync<string[]>(
            "(menu) => [...menu.querySelectorAll(':scope > .ni-context-entry, :scope > .ni-context-group > .ni-context-entry')]"
            + ".map((entry) => entry.textContent.trim())");
    }
}
