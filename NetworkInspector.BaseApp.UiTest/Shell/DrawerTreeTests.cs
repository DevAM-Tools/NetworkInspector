// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using LocalText = NetworkInspector.BaseApp.Core.Texts.LocalText;

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The drawer's app menu tree beyond its card: a tap on an open branch closes it with every branch below it
/// and keeps the
/// focus there; the focus keeper leaves a focused item that survives a change and a focus the person moved out of the
/// tree; eight
/// submenu levels fit a 320 px drawer with every level indented and long labels cut instead of widening it.</summary>
/// <remarks>Code tests of the inline toggle and the focus keeper of wwwroot/shell.js (initMenu, keepMenuFocus) and the
/// drawer's
/// nested levels in Styles/shell.css. Contained: a headless browser with a touch context of its own and the in-process
/// sample (one
/// test adds an entry eight levels deep through the builder seam) with its own settings folder. Sync: the node keys of
/// NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs and the drawer of Shell.razor (data-test=drawer).</remarks>
[Category("Slow")] // Slow by design: a browser with a touch context and an in-process sample.
public sealed class DrawerTreeTests : JourneyTest
{
    #region Helpers

    /// <summary>The key of the live branch Sample ▸ Counters.</summary>
    private const string _Counters = "app/sample/counters";

    /// <summary>The path of the test application's entry eight submenu levels below its branch; its last level carries
    /// a label
    /// longer than the drawer is wide.</summary>
    private const string _EightDeep = "Sample/L1/L2/L3/L4/L5/L6/L7/L8 with a label far longer than any drawer on a phone is wide/Deep";

    /// <summary>Opens a touch context of 390 × 844 (or the given size) on the sample.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="width">The viewport width.</param>
    /// <param name="height">The viewport height.</param>
    /// <returns>The context (the caller disposes it) and its page.</returns>
    private async Task<(IBrowserContext Context, IPage Page)> _PhoneAsync(UiSample sample, int width = 390, int height =
        844)
    {
        IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize = new() { Width =
            width, Height = height } });
        IPage phone = await touch.NewPageAsync();
        await OpenInteractiveAsync(phone, sample.Root.AbsoluteUri);
        return (touch, phone);
    }

    /// <summary>The app-menu node key of the focused element, else its <c>data-page</c>, else null.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The key or the page id.</returns>
    private static Task<string?> _FocusedAsync(IPage page) =>
        page.EvaluateAsync<string?>("() => document.activeElement?.dataset?.menu ?? document.activeElement?.dataset?.page ?? null");

    #endregion

    [Test]
    public async Task TapOnAnOpenBranchClosesItWithEveryBranchBelowAndKeepsTheFocusThere()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        (IBrowserContext touch, IPage phone) = await _PhoneAsync(sample);
        await using IBrowserContext owned = touch;
        _ = await Shells.OpenDrawerMenuAsync(phone, tap: true);
        await Shells.AppMenuNode(phone, "app/sample").TapAsync();
        await Shells.AppMenuNode(phone, "app/sample/demo").TapAsync();
        await Assertions.Expect(Shells.AppMenuNode(phone, "app/sample/demo/level 2")).ToBeVisibleAsync();

        await Shells.AppMenuNode(phone, "app/sample").TapAsync();

        ILocator drawer = phone.Locator("[data-test=drawer]");
        await Assertions.Expect(drawer.Locator("[data-menu='app/sample']")).ToHaveAttributeAsync("aria-expanded", "false");
        await Assertions.Expect(drawer.Locator("[data-menu='app/sample/demo']")).ToHaveAttributeAsync("aria-expanded", "false");
        await Assertions.Expect(drawer.Locator("[data-menu^='app/sample/']:visible")).ToHaveCountAsync(0);
        await Assert.That(await _FocusedAsync(phone)).IsEqualTo("app/sample");
    }

    [Test]
    public async Task FocusKeeperLeavesASurvivingItemAndAFocusMovedOutOfTheTree()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "sample.counter.create", "{\"name\":\"Counter 1\",\"startValue\":0}");
        _ = await Shells.RunAsync(sample, "sample.counter.create", "{\"name\":\"Counter 2\",\"startValue\":0}");
        (IBrowserContext touch, IPage phone) = await _PhoneAsync(sample);
        await using IBrowserContext owned = touch;
        ILocator drawer = phone.Locator("[data-test=drawer]");
        _ = await Shells.OpenDrawerMenuAsync(phone, tap: true);
        await Shells.AppMenuNode(phone, "app/sample").TapAsync();
        await Shells.AppMenuNode(phone, _Counters).TapAsync();
        await Assertions.Expect(drawer.Locator(Invariant($"[data-menu^='{_Counters}/']:visible"))).ToHaveCountAsync(2);

        // One counter goes: Counters stays, and so does the focus on it.
        _ = await Shells.RunAsync(sample, "sample.counter.remove", "{\"name\":\"Counter 1\"}");
        await Assertions.Expect(drawer.Locator(Invariant($"[data-menu^='{_Counters}/']"))).ToHaveCountAsync(1);
        string? afterOne = await _FocusedAsync(phone);

        // The person moves the focus to a page entry of the drawer; the last counter goes with Counters: the focus
        // stays there.
        ILocator pageEntry = drawer.Locator(".ni-menu-entry[data-page='counter']");
        await pageEntry.FocusAsync();
        _ = await Shells.RunAsync(sample, "sample.counter.remove", "{\"name\":\"Counter 2\"}");
        await Assertions.Expect(drawer.Locator(Invariant($"[data-menu='{_Counters}']"))).ToHaveCountAsync(0);
        await Assertions.Expect(pageEntry).ToBeFocusedAsync();

        await Assert.That(afterOne).IsEqualTo(_Counters);
    }

    [Test]
    public async Task EightLevelsFitThe320PxDrawerIndentedWithLongLabelsCut()
    {
        UiSample sample = await UiSample.StartAsync(static builder =>
            builder.Shell.AddMenuEntry(new AppMenuEntry(_EightDeep, LocalText.Fixed("Deep"), "app.status", null, "Sample")));
        await using UiSample owner = sample;
        await sample.AcceptLicensesAsync();
        (IBrowserContext touch, IPage phone) = await _PhoneAsync(sample, 320, 568);
        await using IBrowserContext owned = touch;
        string[] segments = _EightDeep.ToLowerInvariant().Split('/');
        List<string> keys = [];
        for (int i = 1; i <= segments.Length; i++)
        {
            keys.Add("app/" + string.Join('/', segments[..i]));
        }

        _ = await Shells.OpenDrawerMenuAsync(phone, tap: true);
        foreach (string key in keys[..^1])
        {
            await Shells.AppMenuNode(phone, key).TapAsync();
        }

        await Assertions.Expect(Shells.AppMenuNode(phone, keys[^1])).ToBeVisibleAsync();
        string[] found = await phone.EvaluateAsync<string[]>("""
            (keys) => {
              const drawer = document.querySelector('[data-test=drawer]');
              const node = (key) => drawer.querySelector(`[data-menu="${key}"]`);
              const found = [];
              for (let i = 1; i < keys.length; i++) {
                if (!(node(keys[i]).getBoundingClientRect().left > node(keys[i - 1]).getBoundingClientRect().left)) {
                  found.push(`not indented: ${keys[i]}`);
                }
              }

              const edge = drawer.getBoundingClientRect().right;
              for (const row of drawer.querySelectorAll('.ni-app-menu [data-menu]')) {
                if (row.checkVisibility() && row.getBoundingClientRect().right > edge + 0.5) {
                  found.push(`wider: ${row.dataset.menu}`);
                }
              }

              const label = node(keys[keys.length - 2]).querySelector('.ni-menu-item-label');
              if (!(label.scrollWidth > label.clientWidth)) {
                found.push('the long label is not cut');
              }

              if (document.documentElement.scrollWidth > innerWidth || drawer.scrollWidth > drawer.clientWidth) {
                found.push('sideways scroll');
              }

              return found;
            }
            """, keys);
        await ShotAsync(phone, "app-menu-320-drawer-eight-levels");

        await Assert.That(found).IsEmpty();
    }
}
