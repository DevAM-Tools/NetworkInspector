// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using DashboardJourneys = NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys;
using ListJourneys = NetworkInspector.BaseApp.UiTest.Lists.ListJourneys;

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The layer order: for each pair of layers opened over one point, the element of the higher layer is topmost
/// there.</summary>
/// <remarks>
/// <para>The probe reads the paint order, not the operability: a lower layer is often inert under a higher one, and an
/// inert element
/// takes no hit, so the probe lifts <c>inert</c> (and the tooltip's <c>pointer-events: none</c>) for the one
/// synchronous read and
/// restores them before the browser renders again.</para>
/// <para>A widget header popover is a popover (its layer lies above widget popups), so the frame closes it when a
/// widget popup of the
/// same widget opens; the pair reads the point where the popover was, after the widget popup opened.</para>
/// </remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and a test plugin.
public sealed class LayerOrderTests : JourneyTest
{
    #region Probe

    /// <summary>Which of two layers is topmost at the center of the element, by paint order: <c>higher</c>,
    /// <c>lower</c>, or the element
    /// hit.</summary>
    private const string _TopmostScript = """
        (at, [higher, lower]) => {
          const box = at.getBoundingClientRect();
          const x = box.left + box.width / 2;
          const y = box.top + box.height / 2;
          const inert = [...document.querySelectorAll('[inert]')];
          const tip = document.getElementById('ni-tip');
          const events = tip ? tip.style.pointerEvents : '';
          inert.forEach((element) => { element.inert = false; });
          if (tip) { tip.style.pointerEvents = 'auto'; }
          const hit = document.elementFromPoint(x, y);
          if (tip) { tip.style.pointerEvents = events; }
          inert.forEach((element) => { element.inert = true; });
          if (!hit) { return 'nothing'; }
          if (hit.closest(higher)) { return 'higher'; }
          if (hit.closest(lower)) { return 'lower'; }
          return hit.tagName.toLowerCase() + '.' + [...hit.classList].join('.');
        }
        """;

    /// <summary>Which layer is topmost at the center of an element.</summary>
    /// <param name="at">The element whose center is the point (shown: the caller waited for it).</param>
    /// <param name="higher">The selector of the higher layer.</param>
    /// <param name="lower">The selector of the lower layer.</param>
    /// <returns><c>higher</c>, <c>lower</c>, or the element hit.</returns>
    private static Task<string> _TopmostAsync(ILocator at, string higher, string lower) =>
        at.EvaluateAsync<string>(_TopmostScript, new[] { higher, lower });

    /// <summary>Which of two layers is topmost at a point, by paint order, as <see cref="_TopmostScript"/> reads it at
    /// an element.</summary>
    private const string _TopmostAtScript = """
        ([x, y, higher, lower]) => {
          const inert = [...document.querySelectorAll('[inert]')];
          inert.forEach((element) => { element.inert = false; });
          const hit = document.elementFromPoint(x, y);
          inert.forEach((element) => { element.inert = true; });
          if (!hit) { return 'nothing'; }
          if (hit.closest(higher)) { return 'higher'; }
          if (hit.closest(lower)) { return 'lower'; }
          return hit.tagName.toLowerCase() + '.' + [...hit.classList].join('.');
        }
        """;

    /// <summary>Which layer is topmost at a point of the window.</summary>
    /// <param name="page">The window.</param>
    /// <param name="point">The point in CSS pixels.</param>
    /// <param name="higher">The selector of the higher layer.</param>
    /// <param name="lower">The selector of the lower layer.</param>
    /// <returns><c>higher</c>, <c>lower</c>, or the element hit.</returns>
    private static Task<string> _TopmostAtAsync(IPage page, (double X, double Y) point, string higher, string lower) =>
        page.EvaluateAsync<string>(_TopmostAtScript, new object[] { point.X, point.Y, higher, lower });

    /// <summary>The center of an element's box.</summary>
    /// <param name="element">The element (shown: the caller waited for it).</param>
    /// <returns>The point in CSS pixels.</returns>
    private static async Task<(double X, double Y)> _CenterAsync(ILocator element)
    {
        LocatorBoundingBoxResult box = (await element.BoundingBoxAsync())!; // Shown: the caller waited for it.
        return (box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }

    #endregion

    #region Pairs

    [Test, Property("Card", "TEST-UI-LAYERS")]
    public async Task HigherLayerIsTopmost()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        LayerProbe probe = new();
        await using UiSample sample = await UiSample.StartAsync(builder =>
        {
            probe.Register(builder);
            AnchorProbeWidget.Register(builder);
        }, "--set", plugins.Set);
        await sample.AcceptLicensesAsync();
        await Shells.WaitSettledAsync(sample);
        await DashboardJourneys.CloseAllAsync(sample);
        UiSample.ThrowUnlessOk(await sample.PostCommandAsync("widget.create", "{\"type\":\"faulty.blocked\"}"));
        long anchor;
        using (JsonDocument created = await sample.PostCommandAsync("widget.create", Invariant($"{{\"type\":\"{AnchorProbeWidget.TypeId}\",\"state\":{{}}}}")))
        {
            UiSample.ThrowUnlessOk(created);
            anchor = created.RootElement.GetProperty("result").GetProperty("widget").GetInt64();
        }

        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        Dictionary<string, string> topmost = [];

        // Widget content and its block panel.
        ILocator block = DashboardJourneys.FrameOfType(Page, "faulty.blocked").Locator(".ni-widget-block");
        await Assertions.Expect(block).ToBeVisibleAsync();
        topmost["block panel over widget content"] = await _TopmostAsync(block, ".ni-widget-block", ".ni-widget-content");

        // A widget header popover, then a widget popup of the same widget: the popup is topmost where the popover was.
        ILocator anchorFrame = DashboardJourneys.Frame(Page, anchor);
        await anchorFrame.Locator(Invariant($"[data-tool={AnchorProbeWidget.Head}]:visible")).ClickAsync();
        ILocator headPopover = Page.Locator(Invariant($"[data-popover='{AnchorProbeWidget.Head}'][data-placed]"));
        await Assertions.Expect(headPopover).ToBeVisibleAsync();
        (double X, double Y) wasPopover = await _CenterAsync(headPopover);
        long widgetPopup = await _OpenAsync(sample, Invariant($"{{\"type\":\"sample.rename\",\"parameters\":{{\"name\":\"Alpha\"}},\"widget\":{anchor}}}"));
        await Assertions.Expect(anchorFrame.Locator(".ni-widget-popups [data-popup-type='sample.rename']")).ToBeVisibleAsync();
        topmost["widget popup over a header popover of its widget"] = await _TopmostAtAsync(Page, wasPopover, ".ni-widget-popups",
            Invariant($"[data-popover='{AnchorProbeWidget.Head}']"));

        // A page popup over the widget popup.
        long overWidget = await _OpenAsync(sample, "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"},\"page\":\"dashboard\"}");
        await Assertions.Expect(Page.Locator(".ni-page-popups [data-popup-type='sample.rename']")).ToBeVisibleAsync();
        topmost["page popup over widget popup"] = await _TopmostAsync(anchorFrame.Locator(".ni-widget-popups"), ".ni-page-popups", ".ni-widget-popups");
        await ShotAsync(Page, "layers-1920-page-popup-over-widget-popup");
        _ = await Shells.RunAsync(sample, "ui.popup.cancel", Invariant($"{{\"id\":{overWidget}}}"));
        _ = await Shells.RunAsync(sample, "ui.popup.cancel", Invariant($"{{\"id\":{widgetPopup}}}"));
        await Assertions.Expect(Page.Locator(".ni-widget-popups")).ToHaveCountAsync(0);

        // A popover of the page and a page popup over it.
        await Page.Locator("[data-tool=dash-add]").ClickAsync();
        ILocator addMenu = Page.Locator("[data-popover='dash-add'][data-placed]");
        await Assertions.Expect(addMenu).ToBeVisibleAsync();
        long rename = await _OpenAsync(sample, "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"},\"page\":\"dashboard\"}");
        await Assertions.Expect(Page.Locator("[data-popup-type='sample.rename']")).ToBeVisibleAsync();
        topmost["page popup over popover"] = await _TopmostAsync(addMenu, ".ni-page-popups", "[data-popover='dash-add']");
        _ = await Shells.RunAsync(sample, "ui.popup.cancel", Invariant($"{{\"id\":{rename}}}"));

        // A popover opened inside a page popup lies above that popup and closes with it.
        long inside = await _OpenAsync(sample, "{\"type\":\"test.layerProbe\",\"parameters\":{\"name\":\"Probe\"},\"page\":\"dashboard\"}");
        ILocator probeFrame = Page.Locator("[data-popup-type='test.layerProbe']");
        await probeFrame.Locator("[data-test=layer-probe]").ClickAsync();
        ILocator probePopover = probeFrame.Locator("[data-popover='layer-probe'][data-placed]");
        await Assertions.Expect(probePopover).ToBeVisibleAsync();
        topmost["popover inside its page popup"] = await _TopmostAsync(probePopover, "[data-popover='layer-probe']",
            "[data-popup-type='test.layerProbe']");
        _ = await Shells.RunAsync(sample, "ui.popup.cancel", Invariant($"{{\"id\":{inside}}}"));
        await Assertions.Expect(Page.Locator("[data-popover='layer-probe']")).ToHaveCountAsync(0);

        // On Counter: the context menu, then a page popup, then the close question over both.
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "counter").AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter");
        ILocator panel = Page.Locator("[data-test=counter-panel]");
        await panel.ClickAsync(new() { Button = MouseButton.Right, Position = new() { X = 24, Y = 24 } });
        ILocator menu = Page.Locator("[data-test=context-menu]");
        await Assertions.Expect(menu).ToBeVisibleAsync();
        long counterRename = await _OpenAsync(sample, "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"},\"page\":\"counter\"}");
        ILocator pagePopup = Page.Locator("[data-popup-type='sample.rename']");
        await Assertions.Expect(pagePopup).ToBeVisibleAsync();
        long gateId = probe.AskToClose();
        await Assertions.Expect(Page.Locator(Invariant($".ni-window-popups [data-popup-id='{gateId}']"))).ToBeVisibleAsync();
        topmost["close question over page popup"] = await _TopmostAsync(Page.Locator(".ni-page-area"), ".ni-window-popups", ".ni-page-popups");
        topmost["context menu over close question"] = await _TopmostAsync(menu, ".ni-context-menu", ".ni-window-popups");
        _ = await Shells.RunAsync(sample, "ui.popup.cancel", Invariant($"{{\"id\":{gateId}}}"));
        _ = await Shells.RunAsync(sample, "ui.popup.cancel", Invariant($"{{\"id\":{counterRename}}}"));

        // On Lists: a tooltip over the context menu (the disabled entry's reason shows below it, over the next entry).
        await ListJourneys.OpenAsync(Page, sample);
        await ListJourneys.Row(Page, 3).ClickAsync(new() { Button = MouseButton.Right });
        ILocator mark = menu.Locator("[role=menuitem]", new() { HasText = "Mark" });
        await mark.HoverAsync();
        ILocator tip = Page.Locator("#ni-tip");
        await Assertions.Expect(tip).ToHaveTextAsync("Marking needs a writable source.");
        topmost["tooltip over context menu"] = await _TopmostAsync(tip, "#ni-tip", ".ni-context-menu");
        await ShotAsync(Page, "layers-1920-tooltip-over-context-menu");
        await Page.Keyboard.PressAsync("Escape");

        // At 390 px: the drawer (the phone form of the rail and the app menu) opens over a page popup.
        await Page.SetViewportSizeAsync(390, 844);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "counter").AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter");
        _ = await _OpenAsync(sample, "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"},\"page\":\"counter\"}");
        await Assertions.Expect(Page.Locator("[data-popup-type='sample.rename']")).ToBeVisibleAsync();
        await Shells.AppMenuButton(Page).ClickAsync();
        ILocator drawer = Page.Locator("[data-test=drawer]");
        await Assertions.Expect(drawer).ToBeVisibleAsync();
        topmost["drawer over page popup"] = await _TopmostAsync(drawer, "[data-test=drawer]", ".ni-page-popups");
        await ShotAsync(Page, "layers-390-drawer-over-page-popup");

        foreach (KeyValuePair<string, string> pair in topmost)
        {
            await Assert.That(pair.Value).IsEqualTo("higher").Because(pair.Key);
        }
    }

    /// <summary>Opens a popup through <c>ui.popup.open</c> as an agent.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="json">The parameters.</param>
    /// <returns>The popup id.</returns>
    private static async Task<long> _OpenAsync(UiSample sample, string json)
    {
        using JsonDocument opened = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.popup.open", json));
        return opened.RootElement.GetProperty("id").GetInt64();
    }

    #endregion
}
