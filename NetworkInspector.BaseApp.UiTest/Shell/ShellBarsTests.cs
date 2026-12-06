// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>One popover at a time: opening a second one closes the first.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class OnePopoverTests : JourneyTest
{
    [Test, Property("Card", "TEST-UI-FEEDBACK-POPOVER")]
    public async Task OnlyOnePopoverOpen()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "dashboard").AbsoluteUri);
        await Page.Locator(".ni-dash[data-measured='true']").WaitForAsync();
        int atStart = await Page.Locator(".ni-popover").CountAsync();

        // The dashboard menu, then the dashboard's add-widget menu in its top row: only the second stays.
        await Page.Locator("[data-test=top-row] [data-tool=dash-menu]").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-popover='dash-menu']")).ToBeVisibleAsync();
        await Page.Locator("[data-test=top-row] [data-tool=dash-add]").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-popover='dash-add']")).ToBeVisibleAsync();
        int both = await Page.Locator(".ni-popover").CountAsync();
        await ShotAsync(Page, "shell-1280-popover");
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(Page.Locator(".ni-popover")).ToHaveCountAsync(0);

        await Assert.That(atStart).IsEqualTo(0);
        await Assert.That(both).IsEqualTo(1);
    }
}

/// <summary>A change by an agent reaches every window within one second.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
[NotInParallel] // Measures a one-second bound.
public sealed class MultiClientTests : JourneyTest
{
    [Test, Property("Card", "TEST-BASE-MULTI-CLIENT")]
    public async Task RestThemeChangeReachesBothWindowsWithinOneSecond()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "dark");
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("data-theme", "dark");

        _ = await Shells.RunAsync(sample, "ui.theme.set", "{\"value\":\"light\"}");

        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "light", new() { Timeout = 1000 });
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("data-theme", "light", new() { Timeout = 1000 });
    }
}

/// <summary>The settings commands of an agent reach every window.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class SettingsOperationsTests : JourneyTest
{
    [Test, Property("Card", "TEST-SETTINGS-OPERATIONS")]
    public async Task AgentSettingsCommandsReachBothWindows()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        string read = await Shells.RunAsync(sample, "settings.read", "{\"group\":\"appearance\"}");

        _ = await Shells.RunAsync(sample, "settings.set", "{\"scope\":\"profile\",\"key\":\"ui.theme\",\"value\":\"light\"}");
        _ = await Shells.RunAsync(sample, "settings.apply", "{\"scope\":\"profile\"}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "light");
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("data-theme", "light");

        _ = await Shells.RunAsync(sample, "settings.restoreDefault", "{\"scope\":\"profile\",\"key\":\"ui.theme\"}");
        _ = await Shells.RunAsync(sample, "settings.apply", "{\"scope\":\"profile\"}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "dark");
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("data-theme", "dark");

        _ = await Shells.RunAsync(sample, "settings.set", "{\"scope\":\"profile\",\"key\":\"ui.scale\",\"value\":\"120\"}");
        _ = await Shells.RunAsync(sample, "settings.discard", "{\"scope\":\"profile\"}");
        _ = await Shells.RunAsync(sample, "ui.theme.set", "{\"value\":\"light\"}");
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("data-theme", "light");
        string size = await other.EvaluateAsync<string>("() => document.documentElement.style.fontSize");

        await Assert.That(read).Contains("\"key\":\"ui.theme\"");
        await Assert.That(size).IsEqualTo("100%");
    }
}

/// <summary>The context menu of an element with <c>data-ctx</c>: right click and Shift+F10 open it, an entry runs its
/// command,
/// Escape closes it and focus returns.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ContextMenuTests : JourneyTest
{
    [Test]
    public async Task RightClickRunsEntryAndKeyboardOpensAndCloses()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "sample.counter.add", "{\"amount\":7}");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator panel = Page.Locator("[data-test=counter-panel]");
        ILocator menu = Page.Locator("[data-test=context-menu]");

        await panel.ClickAsync(new() { Button = MouseButton.Right });
        await Assertions.Expect(menu).ToBeVisibleAsync();
        string? label = await menu.GetAttributeAsync("aria-label");
        await menu.Locator("[role=menuitem]", new() { HasText = "Reset counter" }).ClickAsync();
        await Assertions.Expect(menu).ToHaveCountAsync(0);
        await Assertions.Expect(Page.Locator("[data-counter-value]")).ToHaveTextAsync("0");

        await panel.FocusAsync();
        await Page.Keyboard.PressAsync("Shift+F10");
        await Assertions.Expect(menu).ToBeVisibleAsync();
        await Assertions.Expect(menu.Locator("[role=menuitem]").First).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(menu).ToHaveCountAsync(0);
        await Assertions.Expect(panel).ToBeFocusedAsync();

        await Assert.That(label).IsEqualTo("Actions");
    }
}
