// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest;

/// <summary>The sample process starts in web mode on this machine and opens Settings from the page rail.</summary>
/// <remarks>The other operating systems and architectures are the person's platform demo. The desktop half is the
/// release gate's
/// <see cref="Desktop.RealWebViewTests.WindowFollowsAnAgentToSettings"/>.</remarks>
[Category("Slow")] // Slow by design: a sample process with a browser.
[ParallelLimiter<ProcessTestLimit>] // Process test: the subject is the start of the built executable on this platform.
public sealed class PlatformTests : JourneyTest
{
    /// <summary>Opens Settings with one click on its page rail entry and returns whether its heading shows.</summary>
    /// <param name="page">The window's page.</param>
    /// <returns>Whether the page title reads Settings.</returns>
    private static async Task<bool> _OpenSettingsAsync(IPage page)
    {
        await Shells.OpenFromRailAsync(page, "settings");
        ILocator heading = page.GetByRole(AriaRole.Heading, new() { Name = "Settings", Exact = true });
        await heading.WaitForAsync(new() { Timeout = 15_000 });
        return await heading.IsVisibleAsync();
    }

    [Test, Property("Card", "TEST-BASE-PLATFORMS")]
    public async Task SettingsOpensInWebMode()
    {
        // Web mode: the printed address in the browser.
        await using RunningSample sample = await RunningSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Address.AbsoluteUri);

        await Assert.That(await _OpenSettingsAsync(Page)).IsTrue();
    }
}
