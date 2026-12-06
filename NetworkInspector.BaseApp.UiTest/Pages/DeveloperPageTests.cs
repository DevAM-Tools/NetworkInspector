// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The sample's developer page without an Error or a plugin fault: each of those sections shows its empty
/// state.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class DeveloperPageEmptyTests : JourneyTest
{
    [Test]
    public async Task ErrorsAndFaultsShowTheirEmptyState()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Page.SetViewportSizeAsync(1440, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "developer").AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "developer");

        await Assertions.Expect(Page.Locator("[data-test=dev-no-errors]")).ToHaveTextAsync("No errors");
        await Assertions.Expect(Page.Locator("[data-test=dev-no-faults]")).ToHaveTextAsync("No faults");
        int errors = await Page.Locator("[data-test=dev-error]").CountAsync();
        int faults = await Page.Locator("[data-test=dev-fault]").CountAsync();
        bool scrolls = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth");
        await Page.SetViewportSizeAsync(320, 568);
        bool scrollsOnPhone = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth");

        await Assert.That(errors).IsEqualTo(0);
        await Assert.That(faults).IsEqualTo(0);
        await Assert.That(scrolls).IsFalse();
        await Assert.That(scrollsOnPhone).IsFalse();
    }
}
