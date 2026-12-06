// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>A count badge of the page rail shows at most three digits: above 999 it reads <c>999+</c> and its tooltip
/// holds the exact
/// count with digit groups, in the collapsed rail, the expanded rail, and the drawer, and the entry keeps its
/// size.</summary>
/// <remarks>Contained: a headless browser and the in-process sample with its own settings folder; the warnings come
/// from the sample's
/// message command. Sync: the hooks of NetworkInspector.BaseApp/Components/Shell/PageRail.razor (<c>.ni-menu-entry</c>,
/// <c>data-page</c>), Components/Shared/Badge.razor (<c>.ni-badge-count</c>, <c>data-tip</c>), and the tooltip element
/// <c>#ni-tip</c>
/// of shell.js.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and 1,500 warnings.
public sealed class BadgeCapTests : JourneyTest
{
    /// <summary>What one form of the rail shows for the Messages entry.</summary>
    /// <param name="Text">The badge text.</param>
    /// <param name="Tip">The tooltip shown on hover of the badge.</param>
    /// <param name="Width">The entry's width in CSS px.</param>
    /// <param name="Height">The entry's height in CSS px.</param>
    /// <param name="Inside">Whether the badge lies inside the entry.</param>
    private sealed record Shown(string Text, string Tip, float Width, float Height, bool Inside);

    /// <summary>Whether the badge's box lies inside its entry's box (half a pixel of rounding allowed).</summary>
    private const string _InsideScript = """
        (badge) => {
          const entry = badge.closest('.ni-menu-entry').getBoundingClientRect();
          const box = badge.getBoundingClientRect();
          return box.left >= entry.left - 0.5 && box.right <= entry.right + 0.5 && box.top >= entry.top - 0.5 && box.bottom <= entry.bottom + 0.5;
        }
        """;

    /// <summary>Reads the Messages entry of one form after its badge reads <paramref name="text"/>.</summary>
    /// <param name="entry">The Messages entry of the form.</param>
    /// <param name="text">The expected badge text.</param>
    /// <returns>What the form shows.</returns>
    private async Task<Shown> _ReadAsync(ILocator entry, string text)
    {
        ILocator badge = entry.Locator(".ni-badge-count");
        await Assertions.Expect(badge).ToHaveTextAsync(text);
        await badge.HoverAsync();
        ILocator tip = Page.Locator("#ni-tip");
        await Assertions.Expect(tip).ToBeVisibleAsync();
        string shownTip = (await tip.InnerTextAsync()).Trim();
        await Page.Mouse.MoveAsync(1, 1);
        LocatorBoundingBoxResult box = (await entry.BoundingBoxAsync())!;
        return new Shown((await badge.InnerTextAsync()).Trim(), shownTip, box.Width, box.Height, await badge
            .EvaluateAsync<bool>(_InsideScript));
    }

    /// <summary>Reads the Messages entry in the three forms: the collapsed rail and the expanded rail at 1920 × 1080,
    /// and the drawer at
    /// 390 × 844; leaves the window collapsed at 1920 × 1080.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="text">The expected badge text.</param>
    /// <returns>The collapsed, expanded, and drawer forms.</returns>
    private async Task<Shown[]> _ReadFormsAsync(UiSample sample, string text)
    {
        Shown collapsed = await _ReadAsync(Shells.Entry(Page, "messages"), text);
        await Shells.ExpandRailAsync(sample, Page);
        Shown expanded = await _ReadAsync(Shells.Entry(Page, "messages"), text);
        _ = await Shells.RunAsync(sample, "ui.menuCollapsed.set", "{\"value\":true}");
        await Assertions.Expect(Page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "true");
        await Page.SetViewportSizeAsync(390, 844);
        await Shells.AppMenuButton(Page).ClickAsync();
        Shown drawer = await _ReadAsync(Page.Locator("[data-test=drawer] .ni-menu-entry[data-page='messages']"), text);
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(Page.Locator("[data-test=drawer]")).ToHaveCountAsync(0);
        await Page.SetViewportSizeAsync(1920, 1080);
        return [collapsed, expanded, drawer];
    }

    /// <summary>Emits distinct unseen warnings through the sample.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="text">The text prefix; each warning gets its number.</param>
    /// <param name="count">How many.</param>
    /// <returns>A task.</returns>
    private static async Task _WarnAsync(UiSample sample, string text, int count) =>
        _ = await Shells.RunAsync(sample, "sample.messages.emit", Invariant($"{{\"text\":\"{text}\",\"count\":{count},\"distinct\":true,\"type\":\"warning\"}}"));

    [Test]
    public async Task CollapsedEntryIsNamedWithTheExactCountBehindTheCap()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "messages.markSeen");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await _WarnAsync(sample, "n", 1_000);
        ILocator entry = Shells.Entry(Page, "messages");
        await Assertions.Expect(entry.Locator(".ni-badge-count")).ToHaveTextAsync("999+");

        string? collapsedName = await entry.GetAttributeAsync("aria-label");
        await Shells.ExpandRailAsync(sample, Page);
        string? expandedName = await entry.GetAttributeAsync("aria-label");

        await Assert.That(collapsedName).IsEqualTo("Messages 1 000");
        await Assert.That(expandedName).IsNull();
    }

    [Test, Property("Card", "TEST-UI-BADGE-CAP")]
    public async Task BadgeCapsAt999PlusWithTheExactCountAsTooltipAndKeepsTheEntrySize()
    {
        // No unseen message at the start: the badge counts only the warnings of this test.
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "messages.markSeen");
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // 999, 1,000, and 1,500 unseen warnings, each read in the three forms.
        await _WarnAsync(sample, "a", 999);
        Shown[] at999 = await _ReadFormsAsync(sample, "999");
        await _WarnAsync(sample, "b", 1);
        Shown[] at1000 = await _ReadFormsAsync(sample, "999+");
        await _WarnAsync(sample, "c", 500);
        Shown[] at1500 = await _ReadFormsAsync(sample, "999+");
        await ShotAsync(Page, "shell-1920-badge-cap");

        await Assert.That(at999.Select(static shown => shown.Text)).IsEquivalentTo(["999", "999", "999"], CollectionOrdering
            .Matching);
        await Assert.That(at1000.Select(static shown => shown.Text)).IsEquivalentTo(["999+", "999+", "999+"], CollectionOrdering
            .Matching);
        await Assert.That(at1000.Select(static shown => shown.Tip)).IsEquivalentTo(["1 000", "1 000", "1 000"], CollectionOrdering
            .Matching);
        await Assert.That(at1500.Select(static shown => shown.Text)).IsEquivalentTo(["999+", "999+", "999+"], CollectionOrdering
            .Matching);
        await Assert.That(at1500.Select(static shown => shown.Tip)).IsEquivalentTo(["1 500", "1 500", "1 500"], CollectionOrdering
            .Matching);
        for (int form = 0; form < 3; form++)
        {
            await Assert.That(at1000[form].Width).IsEqualTo(at999[form].Width);
            await Assert.That(at1000[form].Height).IsEqualTo(at999[form].Height);
            await Assert.That(at1500[form].Width).IsEqualTo(at999[form].Width);
            await Assert.That(at1500[form].Height).IsEqualTo(at999[form].Height);
            await Assert.That(at1500[form].Inside).IsTrue();
        }
    }
}
