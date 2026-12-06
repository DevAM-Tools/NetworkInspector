// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>App menu entries the application adds and removes while it runs: the sample's branch Sample ▸ Counters
/// follows its
/// counters in every window without a reload, and a plugin that tries to add an entry while running is
/// refused.</summary>
/// <remarks>Contained: a headless browser with two pages of one context (windows A and B) and the in-process sample
/// with its own
/// settings folder.
/// Sync: the node keys of NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs, the sample's Counters branch
/// (samples/Sample.Application/Shell/SampleCountersMenu.cs), and the test plugin's page
/// (samples/Sample.Application.TestPlugins/MenuTestPlugins.cs, data-test=menu-live-refusal).</remarks>
[Category("Slow")] // Slow by design: a browser with two pages and an in-process sample with the test plugins.
public sealed class AppMenuLiveTests : JourneyTest
{
    /// <summary>The key of the branch Sample ▸ Counters.</summary>
    private const string _Counters = "app/sample/counters";

    [Test, Property("Card", "TEST-UI-APP-MENU-LIVE")]
    public async Task CountersFollowInBothWindowsInOrderAndAPluginAddIsRefused()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await Context.NewPageAsync();
        await other.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(other, sample.Root.AbsoluteUri);
        IPage[] windows = [Page, other];

        // No counter: Sample ▸ Counters is absent in both windows.
        foreach (IPage window in windows)
        {
            await Assertions.Expect(_Branch(window)).ToHaveCountAsync(0);
        }

        // Counter 1, then Counter 2: both windows show them in creation order, without opening the menu again (the
        // menu's markup
        // holds the closed submenus, so the count proves the live update and not a rebuild on opening).
        _ = await Shells.RunAsync(sample, "sample.counter.create", "{\"name\":\"Counter 1\",\"startValue\":0}");
        foreach (IPage window in windows)
        {
            await Assertions.Expect(_Entries(window)).ToHaveCountAsync(1);
        }

        _ = await Shells.RunAsync(sample, "sample.counter.create", "{\"name\":\"Counter 2\",\"startValue\":0}");
        List<string[]> two = [];
        foreach (IPage window in windows)
        {
            await Assertions.Expect(_Entries(window)).ToHaveCountAsync(2);
            two.Add(await _LabelsAsync(window));
        }

        // Window A opens it: the entries show under Sample ▸ Counters.
        await Shells.AppMenuButton(Page).ClickAsync();
        await Shells.AppMenuNode(Page, "app/sample").ClickAsync();
        await Shells.AppMenuNode(Page, _Counters).ClickAsync();
        await Assertions.Expect(Shells.AppMenuNode(Page, _Counters + "/counter 1")).ToBeVisibleAsync();
        await Shells.AppMenuButton(Page).ClickAsync();

        // Removing Counter 1 leaves one entry; removing the last removes the branch.
        _ = await Shells.RunAsync(sample, "sample.counter.remove", "{\"name\":\"Counter 1\"}");
        List<string[]> one = [];
        foreach (IPage window in windows)
        {
            await Assertions.Expect(_Entries(window)).ToHaveCountAsync(1);
            one.Add(await _LabelsAsync(window));
        }

        _ = await Shells.RunAsync(sample, "sample.counter.remove", "{\"name\":\"Counter 2\"}");
        foreach (IPage window in windows)
        {
            await Assertions.Expect(_Branch(window)).ToHaveCountAsync(0);
        }

        // A plugin that resolves the runtime entries from the services and adds one under its own name is refused with
        // a sentence.
        await Shells.OpenFromRailAsync(Page, "menu-live");
        string refusal = (await Page.Locator("[data-test=menu-live-refusal]").InnerTextAsync()).Trim();

        foreach (string[] labels in two)
        {
            await Assert.That(labels).IsEquivalentTo(["Counter 1", "Counter 2"], CollectionOrdering.Matching);
        }

        foreach (string[] labels in one)
        {
            await Assert.That(labels).IsEquivalentTo(["Counter 2"], CollectionOrdering.Matching);
        }

        await Assert.That(refusal).IsEqualTo("Only the application adds app menu entries while running; plugins add theirs at commit. (Parameter 'entry')");
    }

    /// <summary>The branch Sample ▸ Counters in the rail's menu of a window, shown or not.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Branch(IPage window) => window.Locator(Invariant($".ni-rail [data-menu='{_Counters}']"));

    /// <summary>The entries of Sample ▸ Counters in the rail's menu of a window, shown or not.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Entries(IPage window) => window.Locator(Invariant($".ni-rail [data-menu^='{_Counters}/']"));

    /// <summary>The labels of the entries of Sample ▸ Counters in menu order.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The labels.</returns>
    private static async Task<string[]> _LabelsAsync(IPage window) =>
        await _Entries(window).EvaluateAllAsync<string[]>("all => all.map(e => e.querySelector('.ni-menu-item-label').textContent.trim())");
}
