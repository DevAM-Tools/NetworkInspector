// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Style;

/// <summary>Proves that every enabled base interactive control shows immediate distinct hover and active press visuals
/// with zero transition duration in dark and light themes, while disabled controls show neither.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class PressFeedbackTests : JourneyTest
{
    [Test, Property("Card", "TEST-UI-PRESS-FEEDBACK")]
    public async Task EnabledControlsShowInstantHoverAndActiveStatesWhileDisabledStayStatic()
    {
        string browseDir = TestRunTemp.CreateFolder("ni-press-").FullName;
        await File.WriteAllTextAsync(Path.Combine(browseDir, "sample.txt"), "ok");

        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);

        foreach (string theme in (string[])["dark", "light"])
        {
            await _SetThemeAsync(sample, theme);
            await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);

            // Switch and tab + Apply bar buttons on Settings.
            await _AssertEnabledControlFeedbackAsync(Page.Locator(".ni-tab[aria-selected='false']").First,
                "Settings inactive tab");
            await _AssertEnabledControlFeedbackAsync(Page.Locator(".ni-settings-group-head").First,
                "Settings group header");
            await _AssertEnabledControlFeedbackAsync(Page.Locator(".ni-menu-entry:not([aria-current='page'])").First,
                "Rail page entry");
            await _AssertEnabledControlFeedbackAsync(Page.Locator(".ni-rail [data-test='app-menu']"),
                "App menu root button");

            // Disabled Apply and Discard keep rest colors under hover and active press.
            await _AssertDisabledControlStaticAsync(Page.Locator("[data-test='apply']"), "Disabled Apply");
            await _AssertDisabledControlStaticAsync(Page.Locator("[data-test='discard']"), "Disabled Discard");

            // Open app menu to verify menu entry hover/active.
            await Page.Locator(".ni-rail [data-test='app-menu']").ClickAsync();
            await _AssertEnabledControlFeedbackAsync(Page.Locator(".ni-menu-item:not([aria-disabled='true'])").First,
                "App menu entry");
            await Page.Keyboard.PressAsync("Escape");

            // Edit one setting so Apply (primary), Discard (standard), and Restore default link button are enabled.
            ILocator settingsSwitch = Page.Locator(".ni-switch").First;
            await Assert.That(await settingsSwitch.CountAsync()).IsGreaterThan(0).Because(theme + ":settings-switch");
            await _AssertEnabledControlFeedbackAsync(settingsSwitch, "Settings switch");

            await _SetAppliedScaleAsync(sample, "110");
            await _SetPendingThemeAsync(sample, theme == "dark" ? "light" : "dark");
            await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);
            await _AssertEnabledControlFeedbackAsync(Page.Locator("[data-test='discard']"), "Enabled text button");
            await _AssertEnabledControlFeedbackAsync(Page.Locator("[data-test='apply']"), "Enabled primary button");
            ILocator restoreButton = Page.Locator("[data-key='ui.scale'] .ni-settings-restore button").First;
            await Assert.That(await restoreButton.CountAsync()).IsGreaterThan(0).Because(theme + ":restore-button");
            await _AssertEnabledControlFeedbackAsync(restoreButton, "Settings restore icon button");
            await _DiscardPendingAsync(sample);
            await _SetAppliedScaleAsync(sample, "100");

            // Open a destructive confirm popup to verify destructive-fill hover/active states.
            using (JsonDocument openConfirm = await sample.PostCommandAsync("ui.popup.open", JsonSerializer.Serialize(new
            {
                type = BasePopups.Confirm.Id,
                page = "settings",
                parameters = new
                {
                    title = "Delete item?",
                    statement = "This removes the item.",
                    confirmLabel = "Delete",
                    cancelLabel = "Cancel",
                    destructive = true,
                },
            })))
            {
                UiSample.ThrowUnlessOk(openConfirm);
            }

            ILocator destructiveConfirm = Page.Locator(".ni-destructive-fill").First;
            await Assertions.Expect(destructiveConfirm).ToBeVisibleAsync();
            await _AssertEnabledControlFeedbackAsync(destructiveConfirm, "Destructive fill button");
            await Page.Keyboard.PressAsync("Escape");
            await Assertions.Expect(destructiveConfirm).ToHaveCountAsync(0);

            // Open FileBrowser on Settings via ui.popup.open to check Choose, Cancel, Up icon button, and file row.
            using (JsonDocument openBrowser = await sample.PostCommandAsync("ui.popup.open", JsonSerializer.Serialize(new
            {
                type = BasePopups.FileBrowser.Id,
                page = "settings",
                parameters = new { mode = "open", startFolder = browseDir },
            })))
            {
                UiSample.ThrowUnlessOk(openBrowser);
            }

            await Assertions.Expect(Page.Locator("[data-test='file-browser']")).ToBeVisibleAsync();
            await _AssertEnabledControlFeedbackAsync(Page.Locator("[data-test='file-cancel']"), "FileBrowser Cancel");
            ILocator fileUp = Page.Locator("[data-test='file-up']");
            await Assertions.Expect(fileUp).Not.ToHaveAttributeAsync("aria-disabled", "true");
            await _AssertEnabledControlFeedbackAsync(fileUp, "FileBrowser Up icon button");

            ILocator fileRows = Page.Locator("[data-test='file-list'] .ni-file-entry");
            await Assertions.Expect(fileRows.First).ToBeVisibleAsync();
            await Assert.That(await fileRows.CountAsync()).IsGreaterThan(0).Because(theme + ":file-row");
            await _AssertEnabledControlFeedbackAsync(fileRows.First, "FileBrowser row");

            await Page.Locator("[data-test='file-cancel']").ClickAsync();
            await Assertions.Expect(Page.Locator("[data-test='file-browser']")).ToBeHiddenAsync();

            // Check VirtualList row on Lists page.
            await OpenInteractiveAsync(Page, new Uri(sample.Root, "lists").AbsoluteUri);
            ILocator listRow = Page.Locator(".ni-list-row:not([aria-selected='true'])").First;
            await Assertions.Expect(listRow).ToBeVisibleAsync();
            await _AssertEnabledControlFeedbackAsync(listRow, "VirtualList row");

            // Check phone drawer menu entry hover/active at 390 x 844.
            await Page.SetViewportSizeAsync(390, 844);
            await Page.Locator(".ni-drawer-button [data-test='app-menu']").ClickAsync();
            await _AssertEnabledControlFeedbackAsync(Page.Locator(".ni-drawer .ni-menu-entry").First,
                "Phone drawer page entry");
            await Page.Keyboard.PressAsync("Escape");
            await Page.SetViewportSizeAsync(1280, 900);
        }
    }

    /// <summary>Asserts rest != hover, active != rest, active != hover, and transition-duration == 0s.</summary>
    private async Task _AssertEnabledControlFeedbackAsync(ILocator control, string name)
    {
        await Assertions.Expect(control).ToBeVisibleAsync();
        await Page.Mouse.MoveAsync(0, 0);
        string rest = await _VisualKeyAsync(control);
        string duration = await control.EvaluateAsync<string>("el => getComputedStyle(el).transitionDuration");
        await Assert.That(duration).IsEqualTo("0s").Because(Invariant($"{name} must have zero transition"));

        await control.HoverAsync();
        string hover = await _VisualKeyAsync(control);
        await Assert.That(hover).IsNotEqualTo(rest).Because(Invariant($"{name} hover must differ from rest"));

        LocatorBoundingBoxResult? box = await control.BoundingBoxAsync();
        await Assert.That(box).IsNotNull();
        await Page.Mouse.MoveAsync(box!.X + (box.Width / 2), box.Y + (box.Height / 2));
        await Page.Mouse.DownAsync();
        string active = await _VisualKeyAsync(control);
        // Move off the control before releasing so pressing never triggers navigation or toggles.
        await Page.Mouse.MoveAsync(0, 0);
        await Page.Mouse.UpAsync();

        await Assert.That(active).IsNotEqualTo(rest).Because(Invariant($"{name} active must differ from rest"));
        await Assert.That(active).IsNotEqualTo(hover).Because(Invariant($"{name} active must differ from hover"));
    }

    /// <summary>Asserts a disabled control keeps identical visuals on hover and press.</summary>
    private async Task _AssertDisabledControlStaticAsync(ILocator control, string name)
    {
        await Assertions.Expect(control).ToBeVisibleAsync();
        await Assertions.Expect(control).ToHaveAttributeAsync("aria-disabled", "true");
        await Page.Mouse.MoveAsync(0, 0);
        string rest = await _VisualKeyAsync(control);

        await control.HoverAsync(new() { Force = true });
        string hover = await _VisualKeyAsync(control);

        LocatorBoundingBoxResult? box = await control.BoundingBoxAsync();
        await Assert.That(box).IsNotNull();
        await Page.Mouse.MoveAsync(box!.X + (box.Width / 2), box.Y + (box.Height / 2));
        await Page.Mouse.DownAsync();
        string active = await _VisualKeyAsync(control);
        // Move off the control before releasing so pressing never triggers navigation or toggles.
        await Page.Mouse.MoveAsync(0, 0);
        await Page.Mouse.UpAsync();

        await Assert.That(hover).IsEqualTo(rest).Because(Invariant($"{name} disabled must not change on hover"));
        await Assert.That(active).IsEqualTo(rest).Because(Invariant($"{name} disabled must not change on active"));
    }

    /// <summary>Reads computed background, border-color, and foreground color.</summary>
    private static Task<string> _VisualKeyAsync(ILocator control) =>
        control.EvaluateAsync<string>(
            "el => { const s = getComputedStyle(el); return `${s.backgroundColor}|${s.borderColor}|${s.color}`; }");

    /// <summary>Applies the requested theme through the agent command.</summary>
    private static async Task _SetThemeAsync(UiSample sample, string theme)
    {
        using JsonDocument set = await sample.PostCommandAsync("ui.theme.set", Invariant($"{{\"value\":\"{theme}\"}}"));
        UiSample.ThrowUnlessOk(set);
    }

    /// <summary>Creates one pending setting edit in Profile scope.</summary>
    private static async Task _SetPendingThemeAsync(UiSample sample, string theme)
    {
        using JsonDocument set = await sample.PostCommandAsync("settings.set",
            Invariant($"{{\"scope\":\"profile\",\"key\":\"ui.theme\",\"value\":\"{theme}\"}}"));
        UiSample.ThrowUnlessOk(set);
    }

    /// <summary>Applies a Profile <c>ui.scale</c> value so the Restore default link button renders in any
    /// theme.</summary>
    private static async Task _SetAppliedScaleAsync(UiSample sample, string scale)
    {
        using JsonDocument set = await sample.PostCommandAsync("settings.set",
            Invariant($"{{\"scope\":\"profile\",\"key\":\"ui.scale\",\"value\":\"{scale}\"}}"));
        UiSample.ThrowUnlessOk(set);
        using JsonDocument apply = await sample.PostCommandAsync("settings.apply", "{\"scope\":\"profile\"}");
        UiSample.ThrowUnlessOk(apply);
    }

    /// <summary>Discards pending setting edits in Profile scope.</summary>
    private static async Task _DiscardPendingAsync(UiSample sample)
    {
        using JsonDocument discard = await sample.PostCommandAsync("settings.discard", "{\"scope\":\"profile\"}");
        UiSample.ThrowUnlessOk(discard);
    }
}
