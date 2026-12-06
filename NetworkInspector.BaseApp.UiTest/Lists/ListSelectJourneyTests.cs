// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>Selection of a 10^10-row list by click, Shift, Ctrl, go-to, Space, Ctrl+A, and a tap at 320 px.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ListSelectJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-LIST-SELECT")]
    public async Task ClickShiftCtrlGoToSpaceSelectAllAndTap()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 1080);
        await ListJourneys.OpenAsync(Page, sample);
        await ListJourneys.SetCountAsync(Page, 10_000_000_000);

        // Click row 5, Shift-click row 9, Ctrl-click row 20 (Cmd on macOS).
        string toggle = OperatingSystem.IsMacOS() ? "Meta" : "Control";
        await ListJourneys.Row(Page, 5).ClickAsync();
        await ListJourneys.Row(Page, 9).ClickAsync(new() { Modifiers = [KeyboardModifier.Shift] });
        await ListJourneys.Row(Page, 20).ClickAsync(new() { Modifiers = [toggle == "Meta"
            ? KeyboardModifier.Meta
            : KeyboardModifier.Control] });
        await ListJourneys.SettledAsync(Page);
        List<string> selected = [];
        foreach (ILocator row in await Page.Locator(".ni-list-row[aria-selected=true]").AllAsync())
        {
            selected.Add((await row.GetAttributeAsync("data-index"))!);
        }

        // Go to 9,999,999,999, then Enter, then Space: the row is in view, focused, and selected.
        await ListJourneys.GoToAsync(Page, "9,999,999,999");
        await Assertions.Expect(ListJourneys.List(Page)).ToBeFocusedAsync();
        await ListJourneys.PressAsync(Page, "Space");
        ILocator target = ListJourneys.Row(Page, 9_999_999_998);
        await Assertions.Expect(target).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(target).ToHaveAttributeAsync("data-active", "true");
        bool inView = await target.EvaluateAsync<bool>("""
            (row) => {
              const view = row.closest('.ni-list-viewport').getBoundingClientRect();
              const box = row.getBoundingClientRect();
              return box.top >= view.top - 0.5 && box.bottom <= view.bottom + 0.5;
            }
            """);

        // Ctrl+A selects all 10^10 rows.
        await ListJourneys.PressAsync(Page, toggle + "+A");
        string? count = await Page.Locator("[data-test=list-selected]").TextContentAsync();

        // A tap at 320 × 568 selects only row 3.
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 320, Height = 568 } });
        IPage phone = await touch.NewPageAsync();
        await ListJourneys.OpenAsync(phone, sample);
        await ListJourneys.Row(phone, 3).TapAsync();
        await ListJourneys.SettledAsync(phone);
        int phoneSelected = await phone.Locator(".ni-list-row[aria-selected=true]").CountAsync();
        string? phoneRow = await phone.Locator(".ni-list-row[aria-selected=true]").GetAttributeAsync("data-index");
        await ShotAsync(phone, "list-320-tap");

        await Assert.That(selected).IsEquivalentTo(["5", "6", "7", "8", "9", "20"]);
        await Assert.That(inView).IsTrue();
        await Assert.That(count).IsEqualTo("10,000,000,000 selected");
        await Assert.That(phoneSelected).IsEqualTo(1);
        await Assert.That(phoneRow).IsEqualTo("3");
    }
}
