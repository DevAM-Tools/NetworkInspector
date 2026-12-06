// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The rail group heading: a caption once per group above its first page, a divider while the rail is
/// collapsed.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class RailGroupTests : JourneyTest
{
    [Test]
    public async Task HeadingShowsOnceAndTheCollapsedRailShowsADivider()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1440, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.ExpandRailAsync(sample, Page);
        ILocator headings = Page.Locator(".ni-rail .ni-rail-group");
        await Assertions.Expect(headings).ToHaveCountAsync(1);
        string text = (await headings.TextContentAsync() ?? string.Empty).Trim();
        string? role = await headings.GetAttributeAsync("role");
        string next = await headings.EvaluateAsync<string>("e => e.nextElementSibling.dataset.page");

        await Page.Locator("[data-test=menu-collapse]").ClickAsync();
        await Assertions.Expect(Page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "true");
        ILocator divider = Page.Locator(".ni-rail .ni-rail-divider");
        await Assertions.Expect(divider).ToHaveCountAsync(1);
        string dividerText = await divider.TextContentAsync() ?? string.Empty;
        string? hidden = await divider.GetAttributeAsync("aria-hidden");

        await Assert.That(text).IsEqualTo("Demo");
        await Assert.That(role).IsEqualTo("presentation");
        await Assert.That(next).IsEqualTo("lists");
        await Assert.That(dividerText).IsEmpty();
        await Assert.That(hidden).IsEqualTo("true");
    }
}
