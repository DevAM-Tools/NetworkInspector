// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.A11y;

/// <summary>A confirm popup, the dashboard's add-widget popover, and the drawer trap Tab while open and return focus to
/// their
/// opener.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class KeyboardTrapTests : JourneyTest
{
    [Test, Property("Card", "TEST-UI-KEYBOARD-TRAP")]
    public async Task ConfirmPopoverAndDrawerTrapAndReturnFocus()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "sample.counter.add", "{\"amount\":3}");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // Confirm popup opened from the keyboard-focused add button's place: focus returns to the element that had it.
        ILocator opener = Page.Locator("[data-counter-add]");
        await opener.FocusAsync();
        _ = await Shells.RunAsync(sample, "ui.popup.open",
            "{\"type\":\"base.confirm\",\"parameters\":{\"title\":\"Remove?\",\"statement\":\"It goes.\",\"confirmLabel\":\"Remove\",\"cancelLabel\":\"Keep\",\"destructive\":true}}");
        ILocator confirm = Page.Locator("[data-popup-type='base.confirm']");
        await Assertions.Expect(confirm.Locator("[data-test=confirm-cancel]")).ToBeFocusedAsync();
        bool confirmTrapped = await _TabStaysInsideAsync(confirm, 6);
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(confirm).ToHaveCountAsync(0);
        await Assertions.Expect(opener).ToBeFocusedAsync();

        // The dashboard's add-widget popover, opened with Enter on its tool.
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"dashboard\"}");
        await Shells.ExpectShownAsync(Page, "dashboard");
        ILocator tool = Page.Locator("[data-test=top-row] [data-tool=dash-add]");
        await tool.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        ILocator popover = Page.Locator("[data-popover='dash-add']");
        await Assertions.Expect(popover).ToBeVisibleAsync();
        bool popoverTrapped = await _TabStaysInsideAsync(popover, 4);
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(popover).ToHaveCountAsync(0);
        await Assertions.Expect(tool).ToBeFocusedAsync();

        // The drawer at 320 × 568, opened with Enter on its button.
        await Page.SetViewportSizeAsync(320, 568);
        ILocator button = Shells.AppMenuButton(Page);
        await button.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        ILocator drawer = Page.Locator("[data-test=drawer]");
        await Assertions.Expect(drawer).ToBeVisibleAsync();
        bool drawerTrapped = await _TabStaysInsideAsync(drawer, 14);
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(drawer).ToHaveCountAsync(0);
        await Assertions.Expect(button).ToBeFocusedAsync();

        await Assert.That(confirmTrapped).IsTrue();
        await Assert.That(popoverTrapped).IsTrue();
        await Assert.That(drawerTrapped).IsTrue();
    }

    /// <summary>Presses Tab and Shift+Tab several times and checks that focus never leaves the element.</summary>
    /// <param name="inside">The trapping element.</param>
    /// <param name="presses">Presses per direction.</param>
    /// <returns><see langword="true"/> when focus stayed inside.</returns>
    private async Task<bool> _TabStaysInsideAsync(ILocator inside, int presses)
    {
        foreach (string key in (string[])["Tab", "Shift+Tab"])
        {
            for (int i = 0; i < presses; i++)
            {
                await Page.Keyboard.PressAsync(key);
                if (!await inside.EvaluateAsync<bool>("e => e.contains(document.activeElement)"))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
