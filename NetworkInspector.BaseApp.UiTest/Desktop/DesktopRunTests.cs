// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Desktop;

/// <summary>Each start mode opens its surface, in the test process: the browser address, the desktop shell's start
/// address, or no
/// UI.</summary>
[Category("Slow")] // Slow by design: a browser and three in-process samples.
public sealed class StartModesTests : JourneyTest
{
    [Test, Property("Card", "TEST-APP-START-MODES")]
    public async Task EachModeOpensItsSurface()
    {
        // Web: the run asks the default browser (here a recorder) for the printed address, which serves the shell.
        Uri? asked;
        Uri printed;
        bool webShell;
        await using (UiSample web = await Shells.StartAcceptedAsync())
        {
            asked = web.BrowserAddress;
            printed = web.Address;
            await OpenInteractiveAsync(Page, web.Address.AbsoluteUri);
            webShell = await Page.Locator(".ni-shell").IsVisibleAsync();
        }

        // Desktop: the shell gets one start address with host=desktop, and that address shows the shell.
        RecordingDesktopShell shell = new();
        Uri start;
        bool desktopShell;
        Uri? desktopAsked;
        await using (UiSample desktop = await UiSample.StartDesktopAsync(shell))
        {
            await desktop.AcceptLicensesAsync();
            start = await shell.Started;
            desktopAsked = desktop.BrowserAddress;
            await OpenInteractiveAsync(Page, start.AbsoluteUri);
            desktopShell = await Page.Locator(".ni-shell").IsVisibleAsync();
        }

        // No UI: the address answers agents, no browser is asked.
        HttpStatusCode status;
        Uri? noUiAsked;
        await using (UiSample noUi = await UiSample.StartAsync("--no-ui"))
        {
            using HttpResponseMessage answer = await noUi.Http.GetAsync(new Uri("api/status", UriKind.Relative));
            status = answer.StatusCode;
            noUiAsked = noUi.BrowserAddress;
        }

        await Assert.That(asked).IsEqualTo(printed);
        await Assert.That(webShell).IsTrue();
        await Assert.That(start.Query).Contains("host=desktop");
        await Assert.That(desktopAsked).IsNull();
        await Assert.That(desktopShell).IsTrue();
        await Assert.That(status).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(noUiAsked).IsNull();
    }
}

/// <summary>Closing in desktop mode, in the test process: the close question lists what closing affects, a confirmation
/// ends the run
/// with 0, a cancel keeps it; a detached window's close returns its widget; closing browser tabs keeps the
/// application.</summary>
[Category("Slow")] // Slow by design: a browser and in-process samples.
public sealed class AppCloseTests : JourneyTest
{
    /// <summary>Starts the sample in desktop mode with a recording shell and opens the shell's start address.</summary>
    /// <param name="shell">The shell.</param>
    /// <returns>The sample.</returns>
    private async Task<UiSample> _StartDesktopAsync(RecordingDesktopShell shell)
    {
        UiSample sample = await UiSample.StartDesktopAsync(shell);
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, (await shell.Started).AbsoluteUri);
        return sample;
    }

    [Test, Property("Card", "TEST-APP-CLOSE")]
    public async Task DesktopCloseAsksAndExitsZero()
    {
        RecordingDesktopShell shell = new();
        await using UiSample sample = await _StartDesktopAsync(shell);
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":0,\"stepMilliseconds\":100}");

        Task<bool> asked = shell.AskToCloseAsync().AsTask();
        ILocator popup = Page.Locator("[data-popup-type='base.closeQuestion']");
        await Assertions.Expect(popup).ToContainTextAsync("1 running job", new() { Timeout = 15_000 });
        await popup.Locator("[data-test=confirm-ok]").ClickAsync();
        int code = await sample.WaitForExitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(await asked.WaitAsync(TimeSpan.FromSeconds(10))).IsTrue();
        await Assert.That(code).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-APP-CLOSE-KEEPS")]
    public async Task CancelledCloseKeepsTheRunAndTheJob()
    {
        RecordingDesktopShell shell = new();
        await using UiSample sample = await _StartDesktopAsync(shell);
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":0,\"stepMilliseconds\":100}");

        Task<bool> asked = shell.AskToCloseAsync().AsTask();
        ILocator popup = Page.Locator("[data-popup-type='base.closeQuestion']");
        await popup.Locator("[data-test=confirm-cancel]").ClickAsync(new() { Timeout = 15_000 });
        await Assertions.Expect(popup).ToHaveCountAsync(0);
        string jobs = await Shells.RunAsync(sample, "jobs.list");

        await Assert.That(await asked.WaitAsync(TimeSpan.FromSeconds(10))).IsFalse();
        await Assert.That(sample.Run.IsCompleted).IsFalse();
        await Assert.That(jobs).Contains("\"running\"");
    }

    [Test, Property("Card", "TEST-APP-CLOSE-KEEPS")]
    public async Task DetachedWindowCloseReturnsWidget()
    {
        RecordingDesktopShell shell = new();
        await using UiSample sample = await _StartDesktopAsync(shell);
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"dashboard\"}");
        await Page.Locator(".ni-dash[data-measured='true']").WaitForAsync();

        await Page.Locator(".ni-widget[data-widget-id='1'] [data-test=widget-detach]").ClickAsync();
        RecordedWindow window = await shell.NextWindowAsync(CancellationToken.None).AsTask().WaitAsync(TimeSpan
            .FromSeconds(15));
        await Assertions.Expect(Page.Locator(".ni-widget[data-widget-id='1']")).Not.ToHaveAttributeAsync("data-state", "shown");
        window.Closed();
        await Assertions.Expect(Page.Locator(".ni-widget[data-widget-id='1']")).ToHaveAttributeAsync("data-state", "shown",
            new() { Timeout = 15_000 });
        using HttpResponseMessage status = await sample.Http.GetAsync(new Uri("api/status", UriKind.Relative));

        await Assert.That(window.Title).IsEqualTo("Sample Application - widget 1");
        await Assert.That(window.Address.AbsolutePath).IsEqualTo("/detached/1");
        await Assert.That(window.Address.Query).Contains("host=desktop");
        await Assert.That(status.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test, Property("Card", "TEST-APP-CLOSE-KEEPS")]
    public async Task ClosingTabsKeepsRunning()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        await other.CloseAsync();
        await Page.CloseAsync();
        using HttpResponseMessage status = await sample.Http.GetAsync(new Uri("api/status", UriKind.Relative));

        await Assert.That(status.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test, Property("Card", "TEST-UI-CLIPBOARD")]
    public async Task BrowserCopyReachesAnotherPage()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"browser copy\",\"count\":1,\"distinct\":true}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "messages").AbsoluteUri);
        ILocator row = Page.Locator(".ni-list-row", new() { HasText = "browser copy" });
        await row.ClickAsync();
        await Pages.ListPageJourneys.CopyFromMenuAsync(row);
        await Assertions.Expect(Page.Locator("#ni-toast")).ToHaveTextAsync("Copied 1 row.");
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        string text = await other.EvaluateAsync<string>("() => navigator.clipboard.readText()");

        await Assert.That(text).Contains("browser copy");
    }
}
