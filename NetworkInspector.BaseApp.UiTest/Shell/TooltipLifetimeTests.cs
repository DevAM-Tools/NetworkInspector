// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>A tooltip lives only while its element is pointed at or focused: it hides at once when the pointer leaves,
/// when the
/// focus moves on, and on Escape, and it never takes a click, so the control under it stays usable. Focus opens it only
/// as
/// keyboard focus or by a press: focus that a closed drawer, popup, or menu hands back after a pointer action opens
/// none.</summary>
/// <remarks>
/// Sync: <c>initTooltips</c> (pointerout, focusout, and Escape hide; focusin opens) of
/// NetworkInspector.BaseApp/wwwroot/shell.js and
/// <c>.ni-tip</c> (<c>pointer-events: none</c>) of NetworkInspector.BaseApp/Styles/foundation.css; the reasons are in
/// docs/decisions/tooltip-follows-target.md.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and one tooltip delay.
public sealed class TooltipLifetimeTests : JourneyTest
{
    /// <summary>Answers what is under a point of the window: <c>tip</c> for the tooltip, the page id of a rail entry,
    /// else the tag
    /// name (<c>none</c> outside the document).</summary>
    private const string _HitScript = """
        ({ x, y }) => {
          const hit = document.elementFromPoint(x, y);
          if (!hit) {
            return 'none';
          }

          return hit.closest('#ni-tip') ? 'tip' : (hit.closest('.ni-rail .ni-menu-entry')?.dataset.page ?? hit.tagName);
        }
        """;

    /// <summary>Records the first pointer arrival outside the rail entry of <c>from</c>: what the pointer arrived on
    /// (as
    /// <see cref="_HitScript"/> names it) and, one animation frame later, the shown tooltip text (empty while hidden),
    /// in
    /// <c>window.__tipMove</c>.</summary>
    private const string _RecordMoveScript = """
        (from) => {
          const tip = document.getElementById('ni-tip');
          const left = document.querySelector(`.ni-rail .ni-menu-entry[data-page='${from}']`);
          window.__tipMove = null;
          const record = (event) => {
            if (!(event.target instanceof Element) || left.contains(event.target)) {
              return;
            }

            document.removeEventListener('pointerover', record, true);
            const over = event.target.closest('#ni-tip') ? 'tip' : (event.target.closest('.ni-rail .ni-menu-entry')?.dataset.page ?? event.target.tagName);
            requestAnimationFrame(() => { window.__tipMove = [over, tip.hidden ? '' : tip.textContent]; });
          };
          document.addEventListener('pointerover', record, true);
        }
        """;

    /// <summary>Answers the tooltip text when it shows, else an empty text.</summary>
    private const string _TipScript = "() => { const tip = document.getElementById('ni-tip'); return tip.hidden ? '' : tip.textContent; }";

    [Test, Property("Card", "TEST-UI-TOOLTIP-LIFETIME")]
    public async Task PointerLeaveFocusMoveAndEscapeHideItAndItNeverTakesAClick()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // The rail shows icons only: an expanded entry shows its title as label and carries no tooltip
        // (PageRail._TipFor), so only
        // the collapsed rail has a rail tooltip that lies over the next entry.
        _ = await Shells.RunAsync(sample, "ui.menuCollapsed.set", "{\"value\":true}");
        await Assertions.Expect(Page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "true");
        IReadOnlyList<string> ids = await Shells.MenuIdsAsync(Page);
        int at = ids.ToList().IndexOf("dashboard");
        await Assert.That(at).IsGreaterThanOrEqualTo(0).Because(string.Join(", ", ids));
        string next = ids[at + 1];

        // The pointer rests on the Dashboard entry until its tooltip shows.
        await Shells.Entry(Page, "dashboard").HoverAsync();
        string rested = await TooltipTests.ShownAsync(Page, "Dashboard");
        LocatorBoundingBoxResult from = (await Shells.Entry(Page, "dashboard")
            .BoundingBoxAsync())!; // Non-null: the entry is visible.
        LocatorBoundingBoxResult to = (await Shells.Entry(Page, next)
            .BoundingBoxAsync())!; // Non-null: the entry is visible.
        LocatorBoundingBoxResult tip = (await Page.Locator("#ni-tip").BoundingBoxAsync())!; // Non-null: the tooltip shows.

        // The click point lies straight below the pointer, inside the next entry and inside the place the tooltip
        // covers now.
        float x = from.X + (from.Width / 2);
        float top = Math.Max(to.Y, tip.Y);
        float bottom = Math.Min(to.Y + to.Height, tip.Y + tip.Height);
        float y = (top + bottom) / 2;
        string underShownTip = await Page.EvaluateAsync<string>(_HitScript, new { x = (double)x, y = (double)y });

        // One move straight down; one animation frame after the pointer arrived, the Dashboard tooltip must be gone.
        await Page.EvaluateAsync(_RecordMoveScript, "dashboard");
        await Page.Mouse.MoveAsync(x, y);
        string[] move = await (await Page.WaitForFunctionAsync("() => window.__tipMove")).JsonValueAsync<string[]>();
        string underPointer = await Page.EvaluateAsync<string>(_HitScript, new { x = (double)x, y = (double)y });
        await Page.Mouse.ClickAsync(x, y);
        await Shells.ExpectShownAsync(Page, next);

        // Keyboard: Tab onto the first tool of the Messages top row (from the control before it), with the pointer
        // parked on the
        // page title, which has no tooltip.
        await Shells.OpenFromRailAsync(Page, "messages");
        await Page.Locator("[data-test=top-row] .ni-page-title:visible").HoverAsync();
        ILocator tool = Page.Locator("[data-test=top-row] [role=toolbar] [data-tool]:visible").First;
        string text = (await tool.GetAttributeAsync(
            "data-tip"))!; // Non-null: a tool declares its tooltip (its label, or why it is disabled).
        await tool.FocusAsync();
        await Page.Keyboard.PressAsync("Shift+Tab");
        await Page.Keyboard.PressAsync("Tab");
        string byTab = await TooltipTests.ShownAsync(Page, text);

        // Escape hides it and keeps the focus on the tool.
        await Page.Keyboard.PressAsync("Escape");
        string afterEscape = await Page.EvaluateAsync<string>(_TipScript);
        bool focusKept = await tool.EvaluateAsync<bool>("e => document.activeElement === e");

        // Shown again by Tab; Tab to the next control hides it.
        await Page.Keyboard.PressAsync("Shift+Tab");
        await Page.Keyboard.PressAsync("Tab");
        string again = await TooltipTests.ShownAsync(Page, text);
        await Page.Keyboard.PressAsync("Tab");
        string afterTab = await Page.EvaluateAsync<string>(_TipScript);
        bool focusMoved = await tool.EvaluateAsync<bool>("e => document.activeElement !== e");
        string? describedAfterTab = await tool.GetAttributeAsync("aria-describedby");

        await Assert.That(rested).IsEqualTo("Dashboard");
        await Assert.That(bottom - top).IsGreaterThan(0).Because("the tooltip must cover part of the next entry below the pointer");
        await Assert.That(x).IsGreaterThanOrEqualTo(tip.X).And.IsLessThanOrEqualTo(tip.X + tip.Width);
        await Assert.That(x).IsGreaterThanOrEqualTo(to.X).And.IsLessThanOrEqualTo(to.X + to.Width);
        await Assert.That(underShownTip).IsEqualTo(next);
        await Assert.That(move[0]).IsEqualTo(next);
        await Assert.That(move[1]).IsNotEqualTo("Dashboard");
        await Assert.That(underPointer).IsEqualTo(next);
        await Assert.That(byTab).IsEqualTo(text);
        await Assert.That(afterEscape).IsEqualTo(string.Empty);
        await Assert.That(focusKept).IsTrue();
        await Assert.That(again).IsEqualTo(text);
        await Assert.That(focusMoved).IsTrue();
        await Assert.That(afterTab).IsNotEqualTo(text);
        await Assert.That(describedAfterTab).IsNull();
    }

    [Test, Property("Card", "TEST-UI-TOOLTIP-LIFETIME-RETURN")]
    public async Task FocusReturnedAfterAPointerActionShowsNoTooltipAndKeyboardFocusStillDoes()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(390, 844);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // A click opens the drawer; a click beside it (the scrim's free part at the window's end) closes it again. The
        // pointer
        // then rests there, far from the app-menu button at the window's start.
        ILocator button = Page.Locator("[data-test=app-menu]:visible");
        await button.ClickAsync();
        ILocator drawer = Page.Locator("[data-test=drawer]");
        await Assertions.Expect(drawer).ToBeVisibleAsync();
        LocatorBoundingBoxResult box = (await drawer.BoundingBoxAsync())!; // Non-null: the drawer is visible.
        float beside = (box.X + box.Width + 390) / 2;
        await Page.Mouse.ClickAsync(beside, 600);
        await Assertions.Expect(drawer).ToHaveCountAsync(0);

        // The released trap gives the focus back to the button; one tooltip delay later nothing may show.
        await Assertions.Expect(button).ToBeFocusedAsync();
        _ = await Page.WaitForFunctionAsync("() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(() => done(true))))");
        string afterReturn = await Page.EvaluateAsync<string>(_TipScript);

        // Keyboard focus still names the button.
        string label = (await button.GetAttributeAsync("aria-label"))!; // Non-null: an icon button carries its accessible name.
        await Page.Keyboard.PressAsync("Tab");
        await Page.Keyboard.PressAsync("Shift+Tab");
        await Assertions.Expect(button).ToBeFocusedAsync();
        string byKeys = await TooltipTests.ShownAsync(Page, label);

        await Assert.That(beside).IsGreaterThan(box.X + box.Width).Because("the click must land beside the drawer");
        await Assert.That(afterReturn).IsEqualTo(string.Empty);
        await Assert.That(label).IsEqualTo("App menu");
        await Assert.That(byKeys).IsEqualTo("App menu");
    }
}
