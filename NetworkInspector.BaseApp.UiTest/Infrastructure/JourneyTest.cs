// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>The base of every journey: the installed browser, a page per test, and a trace on failure.</summary>
[CaptureOnFailure("playwright-failures")]
public abstract class JourneyTest : PageTest
{
    /// <summary>The selector of an interactive shell root.</summary>
    internal const string InteractiveShell = "[data-interactive='true']";

    /// <summary>Creates the journey with the launch options of the settings.</summary>
    protected JourneyTest()
        : base(PlaywrightBrowserSettings.CreateLaunchOptions())
    {
    }

    /// <inheritdoc/>
    public override string BrowserName => "chromium";

    /// <summary>Waits that hold on a loaded machine: actions and navigations up to 60 s, assertions up to 15 s. A wait
    /// ends as soon as
    /// its state holds, so a passing run is no slower; only a broken state takes longer to report.</summary>
    /// <remarks>Why: the journeys run beside other journeys, application processes, and builds, and the Playwright
    /// defaults (30 s
    /// actions, 5 s assertions) made them fail only under load. Tests that measure time state their own
    /// bound.</remarks>
    [Before(Test)]
    public void UseLoadTolerantWaits()
    {
        Page.SetDefaultTimeout(60_000);
        Page.SetDefaultNavigationTimeout(60_000);
        Context.SetDefaultTimeout(60_000);
        Assertions.SetDefaultExpectTimeout(15_000);
    }

    /// <summary>Waits for an address only: the shell moves the address within the document (history), so the load event
    /// the
    /// default wait also expects may never come for it.</summary>
    internal static readonly PageWaitForURLOptions AddressOnly = new() { WaitUntil = WaitUntilState.Commit };

    /// <summary>Opens a URL on a page and waits until the shell is interactive (its circuit is up).</summary>
    /// <param name="page">The page.</param>
    /// <param name="url">The URL.</param>
    /// <returns>A task.</returns>
    internal static async Task OpenInteractiveAsync(IPage page, string url)
    {
        ArgumentNullException.ThrowIfNull(page);
        await LeaveAsync(page);

        // A reconnect reload the ended instance's document had already started can still arrive after the blank page
        // and
        // interrupt this navigation (seen under the load of the default run): go to the address again, a bounded number
        // of times.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                _ = await page.GotoAsync(url);
                break;
            }
            catch (PlaywrightException exception) when (attempt < 5 && (exception.Message.Contains("ERR_ABORTED", StringComparison
                .Ordinal)
                || exception.Message.Contains("interrupted", StringComparison.Ordinal)))
            {
                // The interrupting reload left the page on another document: leave it as well, then go to the address
                // again.
                await LeaveAsync(page);
            }
        }

        await page.Locator(InteractiveShell).First.WaitForAsync();
    }

    /// <summary>Leaves the shown document for a blank one: a page whose instance has ended reloads itself (the shell's
    /// reconnect),
    /// and that reload would abort a navigation to the next instance (<c>net::ERR_ABORTED</c>); a blank document ends
    /// it.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    internal static async Task LeaveAsync(IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.Url == "about:blank")
        {
            return;
        }

        // The old document may start its reload in the same moment and interrupt the blank one: try again, a bounded
        // number of times;
        // a page that ends up blank anyway is done.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                _ = await page.GotoAsync("about:blank");
                return;
            }
            catch (PlaywrightException exception) when (attempt < 5 && (exception.Message.Contains("ERR_ABORTED", StringComparison
                .Ordinal)
                || exception.Message.Contains("interrupted", StringComparison.Ordinal)))
            {
                if (page.Url == "about:blank")
                {
                    return;
                }
            }
        }
    }

    /// <summary>Saves a screenshot of the page under <c>artifacts/ui-shots/</c> (git-ignored) for a person's visual
    /// check; the
    /// assertions never read it.</summary>
    /// <param name="page">The page.</param>
    /// <param name="name">The file name without extension.</param>
    /// <returns>A task.</returns>
    internal static async Task ShotAsync(IPage page, string name)
    {
        string folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "artifacts", "ui-shots"));
        _ = Directory.CreateDirectory(folder);
        _ = await page.ScreenshotAsync(new() { Path = Path.Combine(folder, name + ".png") });
    }

    /// <summary>Opens a second page of the same context, interactive.</summary>
    /// <param name="url">The URL.</param>
    /// <returns>The page.</returns>
    internal async Task<IPage> OpenWindowAsync(string url)
    {
        IPage page = await Context.NewPageAsync();
        await OpenInteractiveAsync(page, url);
        return page;
    }
}
