// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Where the app menu's fly-out submenus stand when the window lacks room: on the left of their item where the
/// right side
/// is too narrow, moved up where they would leave the bottom, and capped with their own scrolling where they are taller
/// than the
/// window; always inside the window.</summary>
/// <remarks>Code tests of the fly-out placement (wwwroot/shell.js placeSubmenu with Styles/shell.css .ni-menu-flyout).
/// Contained: a
/// headless browser and the in-process sample with its own settings folder. Sync: the node keys of
/// NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs, the sample's Demo chain and its Counters branch.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class AppMenuFlyoutTests : JourneyTest
{
    #region Helpers

    /// <summary>The key of the live branch Sample ▸ Counters.</summary>
    private const string _Counters = "app/sample/counters";

    /// <summary>For one branch of the rail's menu:
    /// <c>[side, inside, item top, list top, list height, list scroll height]</c>, where
    /// side is <c>right</c> (the list starts at the item's right edge or later), <c>left</c> (it ends at the item's
    /// left edge or
    /// earlier), or <c>over</c>, and inside is <c>yes</c> when the list lies in the window, 6 px margins
    /// kept.</summary>
    private const string _PlaceScript = """
        (key) => {
          const item = document.querySelector(`.ni-rail [data-menu="${key}"]`);
          const list = item.parentElement.querySelector(':scope > [role=menu]');
          const a = item.getBoundingClientRect();
          const b = list.getBoundingClientRect();
          const side = b.left >= a.right - 1 ? 'right' : b.right <= a.left + 1 ? 'left' : 'over';
          const inside = b.left >= 5.5 && b.top >= 5.5 && b.right <= innerWidth - 5.5 && b.bottom <= innerHeight - 5.5;
          return [side, inside ? 'yes' : 'no', String(a.top), String(b.top), String(b.height), String(list.scrollHeight)];
        }
        """;

    /// <summary>Starts the sample with a number of named counters (Sample ▸ Counters holds one entry each).</summary>
    /// <param name="count">How many counters.</param>
    /// <returns>The running sample.</returns>
    private static async Task<UiSample> _StartWithCountersAsync(int count)
    {
        UiSample sample = await Shells.StartAcceptedAsync();
        for (int i = 1; i <= count; i++)
        {
            _ = await Shells.RunAsync(sample, "sample.counter.create", Invariant($"{{\"name\":\"Counter {i}\",\"startValue\":0}}"));
        }

        return sample;
    }

    /// <summary>Opens the menu with its button and then Sample ▸ Counters with clicks, and waits for the last counter
    /// entry.</summary>
    /// <param name="count">How many counters the branch holds.</param>
    /// <returns>A task.</returns>
    private async Task _OpenCountersAsync(int count)
    {
        await Shells.AppMenuButton(Page).ClickAsync();
        await Shells.AppMenuNode(Page, "app/sample").ClickAsync();
        await Shells.AppMenuNode(Page, _Counters).ClickAsync();
        await Assertions.Expect(Page.Locator(Invariant($".ni-rail [data-menu^='{_Counters}/']"))).ToHaveCountAsync(count);
        await Assertions.Expect(Page.Locator(Invariant($".ni-rail [data-menu='{_Counters}'] + [role=menu]"))).ToBeVisibleAsync();
    }

    #endregion

    [Test]
    public async Task FlyOutTurnsLeftWhereTheRightSideLacksRoom()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(800, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        string[] chain = ["app/sample", "app/sample/demo", "app/sample/demo/level 2", "app/sample/demo/level 2/level 3",
            "app/sample/demo/level 2/level 3/level 4"];

        await Shells.AppMenuButton(Page).ClickAsync();
        foreach (string key in chain)
        {
            await Shells.AppMenuNode(Page, key).ClickAsync();
        }

        await Assertions.Expect(Shells.AppMenuNode(Page, "app/sample/demo/level 2/level 3/level 4/deep entry")).ToBeVisibleAsync();
        List<string> sides = [];
        List<string> inside = [];
        foreach (string key in chain)
        {
            string[] place = await Page.EvaluateAsync<string[]>(_PlaceScript, key);
            sides.Add(place[0]);
            inside.Add(place[1]);
        }

        await ShotAsync(Page, "app-menu-800-flyout-left");

        await Assert.That(sides[0]).IsEqualTo("right");
        await Assert.That(sides).Contains("left");
        await Assert.That(sides).DoesNotContain("over");
        await Assert.That(inside.Distinct()).IsEquivalentTo(["yes"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task FlyOutMovesUpWhereItWouldLeaveTheBottom()
    {
        await using UiSample sample = await _StartWithCountersAsync(6);
        await Page.SetViewportSizeAsync(1280, 330);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        await _OpenCountersAsync(6);
        string[] place = await Page.EvaluateAsync<string[]>(_PlaceScript, _Counters);
        double itemTop = double.Parse(place[2], CultureInfo.InvariantCulture);
        double listTop = double.Parse(place[3], CultureInfo.InvariantCulture);
        double height = double.Parse(place[4], CultureInfo.InvariantCulture);
        double scroll = double.Parse(place[5], CultureInfo.InvariantCulture);

        await Assert.That(itemTop + height).IsGreaterThan(330 - 6).Because("the list must not fit below its item, or the move is not tested");
        await Assert.That(place[0]).IsEqualTo("right");
        await Assert.That(place[1]).IsEqualTo("yes");
        await Assert.That(listTop).IsLessThan(itemTop);
        await Assert.That(scroll).IsLessThanOrEqualTo(Math.Ceiling(height));
    }

    [Test]
    public async Task FlyOutTallerThanTheWindowScrollsItsEntries()
    {
        await using UiSample sample = await _StartWithCountersAsync(16);
        await Page.SetViewportSizeAsync(1280, 330);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        await _OpenCountersAsync(16);
        string[] place = await Page.EvaluateAsync<string[]>(_PlaceScript, _Counters);
        double height = double.Parse(place[4], CultureInfo.InvariantCulture);
        double scroll = double.Parse(place[5], CultureInfo.InvariantCulture);
        ILocator last = Page.Locator(Invariant($".ni-rail [data-menu^='{_Counters}/']")).Last;
        await last.ScrollIntoViewIfNeededAsync();
        await Assertions.Expect(last).ToBeInViewportAsync();

        await Assert.That(place[0]).IsEqualTo("right");
        await Assert.That(place[1]).IsEqualTo("yes");
        await Assert.That(height).IsLessThanOrEqualTo(330 - 12 + 0.5);
        await Assert.That(scroll).IsGreaterThan(height);
    }
}
