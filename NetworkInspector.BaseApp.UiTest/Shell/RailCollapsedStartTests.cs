// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The page rail starts collapsed to icons on a fresh settings folder: every icon names its page as tooltip, a
/// count badge
/// stays as a mark on the icon, and the person's choice (expanded or collapsed) survives a restart.</summary>
/// <remarks>Sync: <c>[data-menu-collapsed]</c>, <c>[data-test=menu-collapse]</c>, and <c>.ni-badge-count</c> of
/// NetworkInspector.BaseApp/Components/Shell/Shell.razor, PageRail.razor, and Styles/shell.css; the tooltip element
/// <c>#ni-tip</c> of
/// shell.js.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample started three times on one folder.
public sealed class RailCollapsedStartTests : JourneyTest
{
    [Test, Property("Card", "TEST-UI-RAIL-COLLAPSED-START")]
    public async Task StartsAsIconsWithTooltipsKeepsTheCountAndKeepsTheChoiceAcrossRestarts()
    {
        // A first start on an empty settings folder: the rail shows icons only.
        await using UiSample first = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, first.Root.AbsoluteUri);
        string? atStart = await Page.Locator(".ni-shell").GetAttributeAsync("data-menu-collapsed");
        int shownLabels = await Page.Locator(".ni-rail .ni-menu-entry .ni-menu-label:visible").CountAsync();
        int entries = await Page.Locator(".ni-rail .ni-menu-entry").CountAsync();

        // Hovering and focusing the Settings icon names its page on line 1 (with its description below).
        ILocator tip = Page.Locator("#ni-tip");
        ILocator settings = Shells.Entry(Page, "settings");
        await settings.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(new Regex("^Settings\n"));
        await Page.Mouse.MoveAsync(900, 600);
        await Assertions.Expect(tip).ToBeHiddenAsync();
        await settings.FocusAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(new Regex("^Settings\n"));

        // A running job: the Jobs icon keeps its count while collapsed.
        await Page.Locator("[data-test=start-counting]").ClickAsync();
        ILocator count = Shells.Entry(Page, "jobs").Locator(".ni-badge-count");
        await Assertions.Expect(count).ToBeVisibleAsync();
        string countText = (await count.InnerTextAsync()).Trim();
        await ShotAsync(Page, "shell-1280-rail-collapsed");

        // The person expands the rail; after a restart it is still expanded.
        await Page.Locator("[data-test=menu-collapse]").ClickAsync();
        await Assertions.Expect(Page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "false");
        await using UiSample second = await first.RestartAsync();
        await OpenInteractiveAsync(Page, second.Root.AbsoluteUri);
        string? afterExpand = await Page.Locator(".ni-shell").GetAttributeAsync("data-menu-collapsed");
        bool labelAfterExpand = await settings.Locator(".ni-menu-label").IsVisibleAsync();

        // The person collapses it again; after a restart it is still collapsed.
        await Page.Locator("[data-test=menu-collapse]").ClickAsync();
        await Assertions.Expect(Page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "true");
        await using UiSample third = await second.RestartAsync();
        await OpenInteractiveAsync(Page, third.Root.AbsoluteUri);
        string? afterCollapse = await Page.Locator(".ni-shell").GetAttributeAsync("data-menu-collapsed");
        bool labelAfterCollapse = await settings.Locator(".ni-menu-label").IsVisibleAsync();

        await Assert.That(atStart).IsEqualTo("true");
        await Assert.That(entries).IsGreaterThan(0);
        await Assert.That(shownLabels).IsEqualTo(0);
        await Assert.That(countText).IsEqualTo("1");
        await Assert.That(afterExpand).IsEqualTo("false");
        await Assert.That(labelAfterExpand).IsTrue();
        await Assert.That(afterCollapse).IsEqualTo("true");
        await Assert.That(labelAfterCollapse).IsFalse();
    }
}

/// <summary>A collapsed rail entry is named by its page title, and by the count its mark shows; an expanded entry is
/// named by its
/// visible label alone.</summary>
/// <remarks>
/// Sync: the <c>aria-label</c> of the entries of NetworkInspector.BaseApp/Components/Shell/PageRail.razor.
/// </remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class RailEntryNameTests : JourneyTest
{
    [Test]
    public async Task CollapsedEntriesAreNamedByTitleAndCountExpandedOnesByTheirLabel()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Page.Locator("[data-test=start-counting]").ClickAsync();
        await Assertions.Expect(Shells.Entry(Page, "jobs")).ToHaveAttributeAsync("aria-label", "Jobs 1");
        string? settings = await Shells.Entry(Page, "settings").GetAttributeAsync("aria-label");

        await Shells.ExpandRailAsync(sample, Page);
        string? expandedJobs = await Shells.Entry(Page, "jobs").GetAttributeAsync("aria-label");

        // The drawer's copy is never collapsed, whatever the setting says.
        _ = await Shells.RunAsync(sample, "ui.menuCollapsed.set", "{\"value\":true}");
        await Assertions.Expect(Page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "true");
        await Page.SetViewportSizeAsync(390, 844);
        await Shells.AppMenuButton(Page).ClickAsync();
        string? drawer = await Page.Locator("[data-test=drawer] .ni-menu-entry[data-page='settings']").GetAttributeAsync("aria-label");

        await Assert.That(settings).IsEqualTo("Settings");
        await Assert.That(expandedJobs).IsNull();
        await Assert.That(drawer).IsNull();
    }
}
