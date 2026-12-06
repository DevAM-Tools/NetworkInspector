// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The parts of a declared submenu: the sample's Counters shows its icon before its label and its tooltip on
/// hover and on
/// focus in the menu, and the icon and the tooltip on focus in the phone drawer; a submenu without parts (Sample ▸
/// Demo) shows no
/// icon and keeps no room for one.</summary>
/// <remarks>Contained: a headless browser (a touch context of its own for the drawer) and the in-process sample with
/// its own settings
/// folder.
/// Sync: the sample's declaration of Sample/Counters (samples/Sample.Application/SampleApplication.cs: its icon
/// sample.flask and
/// the tooltip One entry per counter), the node keys of NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs, and
/// the branch markup of
/// AppMenu.razor (.ni-menu-icon with data-icon, data-tip).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample, two bands.
public sealed class MenuBranchPartsTests : JourneyTest
{
    #region Helpers

    /// <summary>The key of the live branch Sample ▸ Counters.</summary>
    private const string _Counters = "app/sample/counters";

    /// <summary>The key of the branch Sample ▸ Demo, declared without parts.</summary>
    private const string _Demo = "app/sample/demo";

    /// <summary>The tooltip the sample declares for Counters.</summary>
    private const string _Tip = "One entry per counter";

    /// <summary>For a shown branch: <c>[icon names, icon right edge, label left edge, button left edge]</c>; the icon
    /// names are
    /// joined with commas (empty when the branch shows no icon) and the icon edge is NaN without one.</summary>
    private const string _PartsScript = """
        (button) => {
          const icons = [...button.querySelectorAll(':scope > .ni-menu-icon')];
          const label = button.querySelector(':scope > .ni-menu-item-label');
          const svg = icons[0]?.querySelector('svg');
          return [icons.map((icon) => icon.dataset.icon + (icon.querySelector('svg')?.checkVisibility() ? '' : ' (not drawn)')).join(','),
            String(svg ? svg.getBoundingClientRect().right : NaN), String(label.getBoundingClientRect().left),
            String(button.getBoundingClientRect().left)];
        }
        """;

    /// <summary>Where the label of a branch starts inside its button, in CSS pixels.</summary>
    /// <param name="parts">The parts of <see cref="_PartsScript"/>.</param>
    /// <returns>The label's left edge minus the button's.</returns>
    private static double _LabelOffset(string[] parts) =>
        double.Parse(parts[2], CultureInfo.InvariantCulture) - double.Parse(parts[3], CultureInfo.InvariantCulture);

    /// <summary>Whether the icon ends before the label starts.</summary>
    /// <param name="parts">The parts of <see cref="_PartsScript"/>.</param>
    /// <returns><see langword="true"/> when the icon stands before the label.</returns>
    private static bool _IconBeforeLabel(string[] parts) =>
        double.Parse(parts[1], CultureInfo.InvariantCulture) <= double.Parse(parts[2], CultureInfo.InvariantCulture);

    #endregion

    [Test, Property("Card", "TEST-UI-MENU-BRANCH-PARTS")]
    public async Task CountersShowsItsIconAndTooltipInTheMenuAndTheDrawerAndDemoShowsNoIconSlot()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "sample.counter.create", "{\"name\":\"Counter 1\",\"startValue\":0}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // The menu at 1920: Counters with its icon before the label; Demo without an icon and without its room.
        await Shells.AppMenuButton(Page).ClickAsync();
        await Shells.AppMenuNode(Page, "app/sample").ClickAsync();
        ILocator counters = Shells.AppMenuNode(Page, _Counters);
        await Assertions.Expect(counters).ToBeVisibleAsync();
        string[] wideCounters = await counters.EvaluateAsync<string[]>(_PartsScript);
        string[] wideDemo = await Shells.AppMenuNode(Page, _Demo).EvaluateAsync<string[]>(_PartsScript);

        // The tooltip on hover, then (after it hid on a branch without one) on keyboard focus: a key press comes first,
        // because
        // focus that follows a pointer action without a key shows no tooltip (initTooltips of shell.js, focusin).
        await counters.HoverAsync();
        string hovered = await TooltipTests.ShownAsync(Page, _Tip);
        await Shells.AppMenuNode(Page, _Demo).HoverAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Shells.AppMenuNode(Page, _Demo).FocusAsync();
        await Assertions.Expect(Page.Locator("#ni-tip")).ToBeHiddenAsync();
        await counters.FocusAsync();
        string focused = await TooltipTests.ShownAsync(Page, _Tip);

        // The drawer at 390 with touch: the same icon, and the tooltip on focus.
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 390, Height = 844 } });
        IPage phone = await touch.NewPageAsync();
        await OpenInteractiveAsync(phone, sample.Root.AbsoluteUri);
        _ = await Shells.OpenDrawerMenuAsync(phone, tap: true);
        await Shells.AppMenuNode(phone, "app/sample").TapAsync();
        ILocator drawerCounters = phone.Locator(Invariant($"[data-test=drawer] [data-menu='{_Counters}']"));
        await Assertions.Expect(drawerCounters).ToBeVisibleAsync();
        string[] phoneCounters = await drawerCounters.EvaluateAsync<string[]>(_PartsScript);
        string[] phoneDemo = await phone.Locator(Invariant($"[data-test=drawer] [data-menu='{_Demo}']")).EvaluateAsync<string[]>(_PartsScript);
        await phone.Keyboard.PressAsync("ArrowDown");
        await drawerCounters.FocusAsync();
        string phoneFocused = await TooltipTests.ShownAsync(phone, _Tip);
        await ShotAsync(phone, "app-menu-390-branch-parts");

        await Assert.That(wideCounters[0]).IsEqualTo("sample.flask");
        await Assert.That(_IconBeforeLabel(wideCounters)).IsTrue();
        await Assert.That(wideDemo[0]).IsEmpty();
        await Assert.That(_LabelOffset(wideDemo)).IsLessThan(_LabelOffset(wideCounters));
        await Assert.That(hovered).IsEqualTo(_Tip);
        await Assert.That(focused).IsEqualTo(_Tip);
        await Assert.That(phoneCounters[0]).IsEqualTo("sample.flask");
        await Assert.That(_IconBeforeLabel(phoneCounters)).IsTrue();
        await Assert.That(phoneDemo[0]).IsEmpty();
        await Assert.That(_LabelOffset(phoneDemo)).IsLessThan(_LabelOffset(phoneCounters));
        await Assert.That(phoneFocused).IsEqualTo(_Tip);
    }
}
