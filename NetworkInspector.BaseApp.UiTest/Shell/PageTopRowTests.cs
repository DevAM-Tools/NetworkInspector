// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Pages own their top row: the default row with title and page tools, a page's own row with a classic menu
/// bar, and the
/// height budget of the chrome.</summary>
/// <remarks>
/// Sync: the class names and data-* hooks of NetworkInspector.BaseApp/Components/Shared/PageTopRow.razor,
/// ToolRow.razor, MenuBar.razor,
/// Components/Shell/PageTopRowOutlet.razor, and Styles/shell.css (.ni-top, its 2.75rem height cap).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class PageTopRowTests : JourneyTest
{
    /// <summary>The base pages and the sample's Dashboard.</summary>
    private static readonly string[] _Pages = ["welcome", "messages", "jobs", "commands", "plugins", "settings", "about", "dashboard"];

    [Test, Property("Card", "TEST-UI-PAGE-TOP-ROW")]
    public async Task DashboardMessagesAndGalleryShapeTheirTopRow()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "dashboard").AbsoluteUri);
        ILocator top = Page.Locator("[data-test=top-row]");

        // The Dashboard: its title and the add-widget control in the one top row, above the columns; no second control
        // row.
        await Page.Locator(".ni-dash[data-measured='true']").WaitForAsync();
        await Assertions.Expect(top.Locator("[data-tool=dash-add]")).ToBeVisibleAsync();
        string dashTitle = await top.Locator(".ni-page-title:visible").InnerTextAsync();
        LocatorBoundingBoxResult row = (await top.BoundingBoxAsync())!;
        LocatorBoundingBoxResult add = (await top.Locator("[data-tool=dash-add]").BoundingBoxAsync())!;
        float bodyTop = (await Page.Locator(".ni-dash-body").BoundingBoxAsync())!.Y;
        int dashBars = await Page.Locator(".ni-dash-bar").CountAsync();
        await ShotAsync(Page, "shell-1280-dashboard-top-row");

        // Messages: its title and its tools in its top row.
        await Shells.Entry(Page, "messages").ClickAsync();
        await Shells.ExpectShownAsync(Page, "messages");
        await Assertions.Expect(top.Locator("[data-tool=messages-clear]")).ToBeVisibleAsync();
        string messagesTitle = await top.Locator(".ni-page-title:visible").InnerTextAsync();
        int messageTools = await top.Locator("[role=toolbar] [data-tool=messages-copy-all], [role=toolbar] [data-tool=messages-clear]").CountAsync();
        int pageHeads = await Page.Locator(".ni-page-head").CountAsync();

        // The Gallery replaces the row with its menu bar File and View, operable by the arrow keys; File ▸ New counter
        // opens the form.
        await Shells.Entry(Page, "gallery").ClickAsync();
        await Shells.ExpectShownAsync(Page, "gallery");
        ILocator bar = top.Locator("[role=menubar]");
        await Assertions.Expect(bar).ToBeVisibleAsync();
        IReadOnlyList<string> roots = [.. (await bar.Locator(":scope > li > [role=menuitem]").AllInnerTextsAsync()).Select(static text => text
            .Trim())];
        int shownTitles = await top.Locator(".ni-page-title:visible").CountAsync();
        await bar.Locator("[data-menu='file']").FocusAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        string? right = await _FocusedMenuAsync();
        await Page.Keyboard.PressAsync("ArrowLeft");
        string? left = await _FocusedMenuAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        string? opened = await _FocusedMenuAsync();
        await ShotAsync(Page, "shell-1280-gallery-menu");
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Page.Locator("[data-popup-type='sample.counter.new']")).ToBeVisibleAsync();

        await Assert.That(dashTitle).IsEqualTo("Dashboard");
        await Assert.That(add.Y).IsGreaterThanOrEqualTo(row.Y);
        await Assert.That(add.Y + add.Height).IsLessThanOrEqualTo(row.Y + row.Height);
        await Assert.That(bodyTop).IsGreaterThanOrEqualTo(row.Y + row.Height);
        await Assert.That(dashBars).IsEqualTo(0);
        await Assert.That(messagesTitle).IsEqualTo("Messages");
        await Assert.That(messageTools).IsEqualTo(2);
        await Assert.That(pageHeads).IsEqualTo(0);
        await Assert.That(roots).IsEquivalentTo(["File", "View"], CollectionOrdering.Matching);
        await Assert.That(shownTitles).IsEqualTo(0);
        await Assert.That(right).IsEqualTo("view");
        await Assert.That(left).IsEqualTo("file");
        await Assert.That(opened).IsEqualTo("file/new counter");
    }

    [Test, Property("Card", "TEST-UI-VERTICAL-BUDGET")]
    public async Task TopRowAtMost44PxAndPhoneChromeBelowAQuarter()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        List<string> tooHigh = [];
        foreach ((int width, int height) in ((int, int)[])[(744, 900), (1280, 900), (1920, 1080)])
        {
            await Page.SetViewportSizeAsync(width, height);
            await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
            foreach (string id in _Pages)
            {
                await _ShowAsync(sample, Page, id);
                float row = (await Page.Locator("[data-test=top-row]").BoundingBoxAsync())!.Height;
                if (row > 44.5f)
                {
                    tooHigh.Add(Invariant($"{width}×{height} {id}: {row}"));
                }
            }
        }

        // The phone with touch: top row plus status bar below a quarter of 568 px.
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 320, Height = 568 } });
        IPage phone = await touch.NewPageAsync();
        await OpenInteractiveAsync(phone, sample.Root.AbsoluteUri);
        List<string> phoneTooHigh = [];
        foreach (string id in _Pages)
        {
            await _ShowAsync(sample, phone, id);
            float row = (await phone.Locator("[data-test=top-row]").BoundingBoxAsync())!.Height;
            float chrome = row + (await phone.Locator(".ni-statusbar").BoundingBoxAsync())!.Height;
            if (chrome >= 142f)
            {
                phoneTooHigh.Add(Invariant($"{id}: {chrome}"));
            }
        }

        await Assert.That(tooHigh).IsEmpty();
        await Assert.That(phoneTooHigh).IsEmpty();
    }

    /// <summary>The top row's tools fold at a narrow width with touch: the row does not overflow, each tool is
    /// reachable exactly once,
    /// a folded tool runs from the More menu, and a wide window shows every tool inline.</summary>
    /// <remarks>Runs on the sample's Gallery, not on Messages: the UI scale cap keeps every window at 320 layout px at
    /// least
    /// (REQ-UI-SCALE-BANDS), and at 320 layout px the three tools of Messages fit beside its title in every language,
    /// so their row
    /// never folds any more. The Gallery's six tools still fold at 320 px
    /// (samples/Sample.Application/wwwroot/sample.css limits
    /// their room on a phone).</remarks>
    [Test]
    public async Task ToolRowFoldsAtNarrowWidth()
    {
        // The sample plugin's start raised the counter, so Reset counter is enabled.
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);

        // A phone: 320 px with touch, so every control has the coarse-pointer target.
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 320, Height = 568 } });
        IPage phone = await touch.NewPageAsync();
        await OpenInteractiveAsync(phone, new Uri(sample.Root, "gallery").AbsoluteUri);
        ILocator top = phone.Locator("[data-test=top-row]");
        ILocator more = top.Locator("[data-test=tools-more]");
        ILocator menu = phone.Locator("[data-test=tool-menu]");
        string[] tools = ["gallery-add", "gallery-info", "gallery-warning", "gallery-error", "gallery-count", "gallery-reset"];

        // The row folds its last tools into the More menu: the row does not overflow, and every tool is reachable once.
        await Assertions.Expect(more).ToBeVisibleAsync();
        bool rowFits = await top.EvaluateAsync<bool>("e => [e, ...e.querySelectorAll('[data-test=page-top], [role=toolbar]')].every(n => n.scrollWidth <= n.clientWidth)");
        int inline = await top.Locator(".ni-tool-row > [data-tool]:visible").CountAsync();
        await more.ClickAsync();
        await Assertions.Expect(menu.Locator("[data-tool=gallery-reset]")).ToBeVisibleAsync();
        List<string> unreachable = [];
        foreach (string tool in tools)
        {
            int shown = await phone.Locator(Invariant($"[data-test=top-row] .ni-tool-row > [data-tool={tool}]:visible, [data-test=tool-menu] [data-tool={tool}]:visible")).CountAsync();
            if (shown != 1)
            {
                unreachable.Add(Invariant($"{tool}: {shown}"));
            }
        }

        await ShotAsync(phone, "shell-320-gallery-tools-more");

        // A folded tool runs its action and the More menu closes: Reset counter sets the counter to 0, so it is
        // disabled next time.
        await menu.Locator("[data-tool=gallery-reset]").ClickAsync();
        await Assertions.Expect(menu).ToHaveCountAsync(0);
        await more.ClickAsync();
        await Assertions.Expect(menu.Locator("[data-tool=gallery-reset]")).ToHaveAttributeAsync("aria-disabled", "true");
        await phone.Keyboard.PressAsync("Escape");
        await Assertions.Expect(menu).ToHaveCountAsync(0);

        // In a wide window every tool shows in the row and the More button leaves.
        await phone.SetViewportSizeAsync(1920, 1080);
        await Assertions.Expect(more).ToBeHiddenAsync();
        int wide = await top.Locator(".ni-tool-row > [data-tool]:visible").CountAsync();

        await Assert.That(rowFits).IsTrue();
        await Assert.That(inline).IsLessThan(tools.Length);
        await Assert.That(unreachable).IsEmpty();
        await Assert.That(wide).IsEqualTo(tools.Length);
    }

    /// <summary>A folded tool that opens a popover opens it at the More button, closes the More menu, and gives the
    /// focus back to the
    /// More button on Escape.</summary>
    /// <remarks>The Dashboard is the only page whose top-row tools open popovers. The UI scale cap keeps every window
    /// of 320 px or
    /// more at 320 layout px at least (REQ-UI-SCALE-BANDS), where its two tools fit, so a 140 % scale on a 320 px phone
    /// no longer
    /// folds them; they fold only in a window narrower than the 320 px floor. The test therefore uses a 250 px window,
    /// which shows
    /// the smallest scale (90 %), and keeps every assertion of the popover at the More button.</remarks>
    [Test]
    public async Task FoldedToolOpensItsPopoverAtTheMoreButton()
    {
        // A 250 px window with touch: below the floor even at 90 % the title takes most of the row, so the Dashboard's
        // tools fold.
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 250, Height = 568 } });
        IPage phone = await touch.NewPageAsync();
        await OpenInteractiveAsync(phone, new Uri(sample.Root, "dashboard").AbsoluteUri);
        await phone.Locator(".ni-dash[data-measured='true']").WaitForAsync();
        ILocator more = phone.Locator("[data-test=top-row] [data-test=tools-more]");

        // The Dashboard's menu is its last tool, folded; opened from the More menu, its own popover replaces the More
        // menu and sits
        // at the More button, the shown stand-in of its hidden trigger.
        await Assertions.Expect(more).ToBeVisibleAsync();
        await more.ClickAsync();
        await phone.Locator("[data-test=tool-menu] [data-tool=dash-menu]").ClickAsync();
        ILocator menu = phone.Locator("[data-popover='dash-menu']");
        await Assertions.Expect(menu.Locator("[data-test=dash-reset]")).ToBeVisibleAsync();
        int moreOpen = await phone.Locator("[data-test=tool-menu]").CountAsync();
        LocatorBoundingBoxResult button = (await more.BoundingBoxAsync())!;
        LocatorBoundingBoxResult box = (await menu.BoundingBoxAsync())!;
        float gap = Math.Min(Math.Abs(box.Y - (button.Y + button.Height)), Math.Abs(button.Y - (box.Y + box.Height)));
        await phone.Keyboard.PressAsync("Escape");
        await Assertions.Expect(menu).ToHaveCountAsync(0);
        bool focusBack = await more.EvaluateAsync<bool>("e => document.activeElement === e");

        await Assert.That(moreOpen).IsEqualTo(0);
        await Assert.That(gap).IsLessThanOrEqualTo(8f);
        await Assert.That(focusBack).IsTrue();
    }

    /// <summary>Shows a page in every window through the shared state and waits in one.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="page">The window to wait in.</param>
    /// <param name="id">The page id.</param>
    /// <returns>A task.</returns>
    private static async Task _ShowAsync(UiSample sample, IPage page, string id)
    {
        _ = await Shells.RunAsync(sample, "ui.navigate", Invariant($"{{\"page\":\"{id}\"}}"));
        await Shells.ExpectShownAsync(page, id);
    }

    /// <summary>The menu key of the focused element.</summary>
    /// <returns>The key, or null.</returns>
    private Task<string?> _FocusedMenuAsync() => Page.EvaluateAsync<string?>("() => document.activeElement?.dataset?.menu ?? null");
}
