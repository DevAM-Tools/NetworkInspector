// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Nested submenus four and three levels below their branch: the sample's Deep entry by the arrow keys at 1920
/// px, each
/// submenu beside its parent and inside the window, and both deep entries by taps in the phone drawer, each level
/// indented under its
/// parent and no row wider than the drawer.</summary>
/// <remarks>Contained: a headless browser (a touch context of its own for the taps) and the in-process sample with the
/// sample plugin
/// and its own settings folder. Sync: the sample's deep entries (samples/Sample.Application/SampleApplication.cs,
/// samples/Sample.Application.Plugin/SamplePlugin.cs), the node keys of
/// NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs, and
/// the fly-out placement of wwwroot/shell.js (placeSubmenu) with Styles/shell.css (.ni-menu-flyout, the drawer's
/// indent).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample with a plugin, two bands.
public sealed class AppMenuDepthTests : JourneyTest
{
    #region Helpers

    /// <summary>The branches on the way to the sample's Deep entry, from the top level down.</summary>
    private static readonly string[] _SampleChain =
        ["app/sample", "app/sample/demo", "app/sample/demo/level 2", "app/sample/demo/level 2/level 3", "app/sample/demo/level 2/level 3/level 4"];

    /// <summary>The key of the sample's Deep entry.</summary>
    private const string _DeepEntry = "app/sample/demo/level 2/level 3/level 4/deep entry";

    /// <summary>The branches on the way to the plugin's deep entry, from the top level down.</summary>
    private static readonly string[] _PluginChain =
        ["plugin/sample.plugin", "plugin/sample.plugin/plugin demo", "plugin/sample.plugin/plugin demo/plugin level 2",
            "plugin/sample.plugin/plugin demo/plugin level 2/plugin level 3"];

    /// <summary>The key of the plugin's deep entry.</summary>
    private const string _PluginDeepEntry = "plugin/sample.plugin/plugin demo/plugin level 2/plugin level 3/plugin deep entry";

    /// <summary>For one branch of the rail's menu: where its submenu stands against the branch item and the window, as
    /// a text that
    /// is empty when the submenu starts at or right of the item's right edge and lies inside the window; else what the
    /// test saw.</summary>
    private const string _BesideScript = """
        (key) => {
          const item = document.querySelector(`.ni-rail [data-menu="${key}"]`);
          const list = item?.parentElement.querySelector(':scope > [role=menu]');
          if (!item || !list || !list.checkVisibility()) {
            return `${key}: submenu not shown`;
          }

          const a = item.getBoundingClientRect();
          const b = list.getBoundingClientRect();
          const beside = b.left >= a.right - 1;
          const inside = b.left >= 0 && b.top >= 0 && b.right <= innerWidth && b.bottom <= innerHeight;
          return beside && inside ? '' : `${key}: item ${a.left},${a.top},${a.right},${a.bottom} submenu ${b.left},${b.top},${b.right},${b.bottom}`;
        }
        """;

    /// <summary>For a chain of drawer nodes: each node's left edge against its parent's, and every shown row of the
    /// drawer against
    /// the drawer's right edge, as texts of what is wrong (empty when every level is indented and no row is
    /// wider).</summary>
    private const string _IndentScript = """
        (keys) => {
          const drawer = document.querySelector('[data-test=drawer]');
          const found = [];
          const left = (key) => drawer.querySelector(`[data-menu="${key}"]`)?.getBoundingClientRect().left ?? NaN;
          for (let i = 1; i < keys.length; i++) {
            if (!(left(keys[i]) > left(keys[i - 1]))) {
              found.push(`not indented: ${keys[i]} at ${left(keys[i])}, parent at ${left(keys[i - 1])}`);
            }
          }

          const edge = drawer.getBoundingClientRect().right;
          for (const row of drawer.querySelectorAll('.ni-app-menu [data-menu]')) {
            if (row.checkVisibility() && row.getBoundingClientRect().right > edge + 0.5) {
              found.push(`wider: ${row.dataset.menu} ends at ${row.getBoundingClientRect().right}, drawer at ${edge}`);
            }
          }

          if (drawer.scrollWidth > drawer.clientWidth) {
            found.push(`drawer scrolls sideways: ${drawer.scrollWidth} > ${drawer.clientWidth}`);
          }

          return found;
        }
        """;

    /// <summary>The app-menu node key of the focused element.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The key, or null.</returns>
    private static Task<string?> _FocusedAsync(IPage page) => page.EvaluateAsync<string?>("() => document.activeElement?.dataset?.menu ?? null");

    /// <summary>How many runs of a command with origin <c>ui</c> the command log holds.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The command name.</param>
    /// <returns>The count.</returns>
    private static async Task<int> _UiRunsAsync(UiSample sample, string name)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        return log.RootElement.GetProperty("entries").EnumerateArray().Count(entry =>
            entry.GetProperty("name").GetString() == name && entry.GetProperty("origin").GetString() == "ui");
    }

    #endregion

    [Test, Property("Card", "TEST-UI-APP-MENU-DEPTH")]
    public async Task DeepEntriesByArrowKeysBesideTheirParentsAndByTapsIndentedInTheDrawer()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter");
        ILocator value = Page.Locator("[data-counter-value]");
        int start = int.Parse(await value.InnerTextAsync(), NumberStyles.Integer, CultureInfo.InvariantCulture);

        // Keys only at 1920: Enter opens the menu on Sample; ArrowRight opens each level, ArrowDown moves to Demo
        // inside Sample.
        await Shells.AppMenuButton(Page).FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        _ = await Page.WaitForFunctionAsync("() => document.activeElement?.dataset?.menu === 'app/sample'");
        await Page.Keyboard.PressAsync("ArrowRight");
        for (int i = 0; i < 12 && await _FocusedAsync(Page) != _SampleChain[1]; i++)
        {
            await Page.Keyboard.PressAsync("ArrowDown");
        }

        for (int level = 1; level < _SampleChain.Length; level++)
        {
            await Page.Keyboard.PressAsync("ArrowRight");
        }

        string? reached = await _FocusedAsync(Page);
        List<string> placement = [];
        foreach (string key in _SampleChain)
        {
            placement.Add(await Page.EvaluateAsync<string>(_BesideScript, key));
        }

        await ShotAsync(Page, "app-menu-1920-deep-entry");
        // Enter runs the entry's command; once the counter shows the added one, the command log holds the run.
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(value).ToHaveTextAsync((start + 1).ToString(CultureInfo.InvariantCulture));
        int fromUi = await _UiRunsAsync(sample, "sample.counter.add");

        // Taps at 390 with touch: both deep entries in the drawer, each level indented under its parent, no row wider
        // than the drawer.
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 390, Height = 844 } });
        IPage phone = await touch.NewPageAsync();
        await OpenInteractiveAsync(phone, sample.Root.AbsoluteUri);
        _ = await Shells.OpenDrawerMenuAsync(phone, tap: true);
        foreach (string key in _SampleChain)
        {
            await Shells.AppMenuNode(phone, key).TapAsync();
        }

        await Assertions.Expect(Shells.AppMenuNode(phone, _DeepEntry)).ToBeVisibleAsync();
        string[] sampleIndent = await phone.EvaluateAsync<string[]>(_IndentScript, (string[])[.. _SampleChain,
            _DeepEntry]);
        await ShotAsync(phone, "app-menu-390-drawer-deep-entry");
        foreach (string key in _PluginChain)
        {
            await Shells.AppMenuNode(phone, key).TapAsync();
        }

        await Assertions.Expect(Shells.AppMenuNode(phone, _PluginDeepEntry)).ToBeVisibleAsync();
        string[] pluginIndent = await phone.EvaluateAsync<string[]>(_IndentScript, (string[])[.. _PluginChain,
            _PluginDeepEntry]);

        await Assert.That(reached).IsEqualTo(_DeepEntry);
        await Assert.That(placement.Where(static found => found.Length > 0)).IsEmpty();
        await Assert.That(fromUi).IsEqualTo(1);
        await Assert.That(sampleIndent).IsEmpty();
        await Assert.That(pluginIndent).IsEmpty();
    }
}
