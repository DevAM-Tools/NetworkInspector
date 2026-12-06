// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Desktop;

/// <summary>The page side of the desktop window in headless Edge: a document opened with <c>host=desktop</c> turns off
/// the browser keys
/// and the context menu and talks to the clipboard through the bridge. A stand-in for the WebView's message channel
/// (<c>invokeCSharpAction</c>) records the requests and answers them as the bridge does.</summary>
/// <remarks>No desktop window opens: the shell's own side is proven on the headless platform
/// (NetworkInspector.BaseApp.Desktop.Tests).
/// Sync: NetworkInspector.BaseApp/wwwroot/js/desktop-host.js (request shape, <c>window.niDesktop.answer</c>).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class DesktopPageTests : JourneyTest
{
    /// <summary>The stand-in channel: records each request and answers it like the bridge (a write ok, a read with
    /// <c>window.__niPasteText ?? ''</c>, optional refusal via <c>window.__niPasteRefuse</c>, or oversized byte length
    /// via
    /// <c>window.__niPasteOversized</c>).</summary>
    private const string _Channel = """
        window.__niSent = [];
        window.__niPasteText = null;
        window.__niPasteRefuse = false;
        window.__niPasteOversized = null;
        window.invokeCSharpAction = (message) => {
          const request = JSON.parse(message);
          window.__niSent.push(request);
          const oversized = request.op === 'clipboard.read' ? window.__niPasteOversized : null;
          const text = request.op === 'clipboard.read' && oversized === null ? (window.__niPasteText ?? '') : null;
          const ok = request.op === 'clipboard.write' || window.__niPasteRefuse !== true;
          setTimeout(() => window.niDesktop.answer(request.id, ok, text, oversized), 0);
        };
        """;

    /// <summary>Records whether the last keydown and contextmenu were prevented (a bubbling listener runs after the
    /// guards).</summary>
    private const string _Probe = "() => { window.__prevented = {}; for (const type of ['keydown', 'contextmenu']) {"
        + " window.addEventListener(type, (e) => { window.__prevented[type] = e.defaultPrevented; }); } }";

    /// <summary>Starts the sample, installs the channel, and opens the shell as the desktop window would.</summary>
    /// <returns>The sample.</returns>
    private async Task<UiSample> _OpenDesktopDocumentAsync()
    {
        UiSample sample = await Shells.StartAcceptedAsync();
        await Context.AddInitScriptAsync(_Channel);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "?host=desktop").AbsoluteUri);
        return sample;
    }

    [Test, Property("Card", "TEST-APP-DESKTOP")]
    public async Task BrowserKeysChangeNothing()
    {
        await using UiSample sample = await _OpenDesktopDocumentAsync();
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"about\"}");
        await Shells.ExpectShownAsync(Page, "about");
        await Page.WaitForURLAsync(static address => address.Contains("/about", StringComparison.Ordinal), AddressOnly);
        string url = Page.Url;
        string host = await Page.EvaluateAsync<string>("() => document.documentElement.dataset.host");
        _ = await Page.EvaluateAsync(_Probe);
        List<string> open = [];
        foreach (string key in (string[])["F5", "Control+r", "Control+f", "Alt+ArrowLeft", "Control+="])
        {
            await Page.Keyboard.PressAsync(key);
            if (!await Page.EvaluateAsync<bool>("() => window.__prevented.keydown === true"))
            {
                open.Add(key);
            }
        }

        int loads = await Page.EvaluateAsync<int>("() => performance.getEntriesByType('navigation').length");

        await Assert.That(host).IsEqualTo("desktop");
        await Assert.That(open).IsEmpty();
        await Assert.That(Page.Url).IsEqualTo(url);
        await Assert.That(loads).IsEqualTo(1);
    }

    [Test, Property("Card", "TEST-APP-DESKTOP")]
    public async Task ContextMenuIsOff()
    {
        await using UiSample sample = await _OpenDesktopDocumentAsync();
        _ = await Page.EvaluateAsync(_Probe);

        await Page.Locator(".ni-page-area").ClickAsync(new() { Button = MouseButton.Right });

        await Assert.That(await Page.EvaluateAsync<bool>("() => window.__prevented.contextmenu === true")).IsTrue();
    }

    [Test, Property("Card", "TEST-UI-CLIPBOARD")]
    public async Task CopySendsTheMessageTextThroughTheBridge()
    {
        await using UiSample sample = await _OpenDesktopDocumentAsync();
        string marker = Invariant($"desktop copy äö {Guid.NewGuid():N}");
        _ = await Shells.RunAsync(sample, "sample.messages.emit", Invariant($"{{\"text\":\"{marker}\",\"count\":1,\"distinct\":true}}"));
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"messages\"}");

        ILocator row = Page.Locator(".ni-list-row", new() { HasText = marker });
        await row.ClickAsync();
        await Pages.ListPageJourneys.CopyFromMenuAsync(row);
        await Assertions.Expect(Page.Locator("#ni-toast")).ToHaveTextAsync("Copied 1 row.");
        string written = await Page.EvaluateAsync<string>(
            "() => window.__niSent.filter(r => r.op === 'clipboard.write').map(r => r.text).join('\\n')");

        await Assert.That(written).Contains(marker);
    }

    [Test, Property("Card", "TEST-UI-CLIPBOARD")]
    public async Task PasteThroughTheBridgeArrivesWhole()
    {
        await using UiSample sample = await _OpenDesktopDocumentAsync();

        // The settled list means the page rendered and attached its paste listener; the desktop marker stays in the
        // cookie.
        await Lists.ListJourneys.OpenAsync(Page, sample);
        _ = await Page.EvaluateAsync("() => { window.__niPasteText = 'x'.repeat(10000); }");

        await Page.Locator("[data-test=paste][data-paste-ready=true]").ClickAsync();

        await Assertions.Expect(Page.Locator("[data-test=pasted-bytes]")).ToHaveAttributeAsync("data-pasted-bytes", "10000");
        int reads = await Page.EvaluateAsync<int>("() => window.__niSent.filter(r => r.op === 'clipboard.read').length");
        await Assert.That(reads).IsEqualTo(1);
    }
}
