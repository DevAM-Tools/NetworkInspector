// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The parts of an app menu entry, read each time the menu opens: icon, tooltip, check mark, enabled state
/// with its reason,
/// and groups with a separator; the entries of a plugin that failed to start stay disabled with the reason, and an
/// entry whose check
/// throws is left out with one Error.</summary>
/// <remarks>
/// Contained: a headless browser and the in-process sample with its own settings folder. Sync: the node keys of
/// NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs, the hooks of AppMenu.razor (data-menu, data-icon,
/// role=separator),
/// the sample's entries (samples/Sample.Application/Shell/SampleMenu.cs), and the test plugins
/// (samples/Sample.Application.TestPlugins/MenuTestPlugins.cs).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample, some runs with the test plugins.
public sealed class AppMenuEntriesTests : JourneyTest
{
    /// <summary>The key of the sample's check mark entry.</summary>
    private const string _CountOnStart = "app/sample/count on start";

    /// <summary>The key of the sample's entry that resets the counter.</summary>
    private const string _ResetCounter = "app/sample/reset counter 1";

    /// <summary>The key of the entry of the test plugin that fails in its start.</summary>
    private const string _RunTestCommand = "plugin/testplugins.menufail/run test command";

    /// <summary>The key of the test plugin entry whose enabled check throws once armed.</summary>
    private const string _ThrowingCheck = "plugin/testplugins.menucheck/throwing check";

    /// <summary>The key of the other entry of the same test plugin, whose check never throws.</summary>
    private const string _StillHere = "plugin/testplugins.menucheck/still here";

    /// <summary>The node keys of one open menu level in order, a separator as <c>|</c>.</summary>
    private const string _LevelScript =
        "list => [...list.children].map(li => li.getAttribute('role') === 'separator' ? '|' : (li.querySelector(':scope > [data-menu]')?.dataset.menu ?? '?'))";

    [Test, Property("Card", "TEST-UI-APP-MENU-ENTRIES")]
    public async Task IconTooltipCheckMarkFollowsTheSettingAndGroupsAreSeparated()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator entry = Shells.AppMenuNode(Page, _CountOnStart);

        // The menu opens: the entry shows its icon and is unchecked; a separator stands between the two groups of
        // Sample.
        await _OpenSampleAsync();
        await Assertions.Expect(entry).ToHaveAttributeAsync("role", "menuitemcheckbox");
        await Assertions.Expect(entry).ToHaveAttributeAsync("aria-checked", "false");
        await Assertions.Expect(entry.Locator(".ni-menu-icon[data-icon='plus'] svg.ni-icon")).ToBeVisibleAsync();
        string[] level = await Page.Locator(".ni-rail [data-menu='app/sample'] + [role=menu]").EvaluateAsync<string[]>(_LevelScript);

        // Its tooltip shows on hover, and on keyboard focus: ArrowDown from the last entry of the first group skips the
        // separator.
        await entry.HoverAsync();
        string hovered = await TooltipTests.ShownAsync(Page, "Add one");
        await Shells.AppMenuNode(Page, "app/sample").HoverAsync();
        await Assertions.Expect(Page.Locator("#ni-tip")).ToBeHiddenAsync();
        await Shells.AppMenuNode(Page, _ResetCounter).FocusAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        string? focused = await Page.EvaluateAsync<string?>("() => document.activeElement?.dataset?.menu ?? null");
        string onFocus = await TooltipTests.ShownAsync(Page, "Add one");

        // The user picks it; the next opening shows it checked.
        await entry.ClickAsync();
        await _OpenSampleAsync();
        await Assertions.Expect(entry).ToHaveAttributeAsync("aria-checked", "true");
        JsonElement row = await NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.ReadRowAsync(sample, "application", "sample.countOnStart");
        string? checkedRead = row.GetProperty("valueText").GetString();

        // An agent switches the setting off; the next opening shows it unchecked.
        await Shells.AppMenuButton(Page).ClickAsync();
        await NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.SetAndApplyAsync(sample, "application", "sample.countOnStart", "false");
        await _OpenSampleAsync();
        await Assertions.Expect(entry).ToHaveAttributeAsync("aria-checked", "false");

        await Assert.That(level).IsEquivalentTo(["app/sample/sample counter", "app/sample/new counter", _ResetCounter, "|", _CountOnStart,
            "app/sample/demo"], CollectionOrdering.Matching);
        await Assert.That(hovered).IsEqualTo("Add one to the counter each time the sample starts");
        await Assert.That(focused).IsEqualTo(_CountOnStart);
        await Assert.That(onFocus).IsEqualTo(hovered);
        await Assert.That(checkedRead).IsEqualTo("true");
    }

    [Test, Property("Card", "TEST-UI-MENU-ENTRY-DISABLED")]
    public async Task DisabledEntryShowsItsReasonAndRunsNothingFailedPluginAndThrowingCheck()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set, "--set", "testplugins.menufail.failStart=true");
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.counter.reset");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter");
        await Assertions.Expect(Page.Locator("[data-counter-value]")).ToHaveTextAsync("0");
        ILocator reset = Shells.AppMenuNode(Page, _ResetCounter);

        // Counter 1 at 0: Reset counter 1 is disabled with the reason as its tooltip; a click and Enter run no command.
        await _OpenSampleAsync();
        await Assertions.Expect(reset).ToHaveAttributeAsync("aria-disabled", "true");
        await reset.HoverAsync();
        string reason = await TooltipTests.ShownAsync(Page, "Already");
        // Force: Playwright waits for an enabled element before it clicks, and the person clicks the disabled entry on
        // purpose here.
        await reset.ClickAsync(new() { Force = true });
        if (!await reset.IsVisibleAsync())
        {
            await _OpenSampleAsync();
        }

        await reset.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");

        // After Add one the next opening shows it enabled. The command log is read after the add showed: the window's
        // events run in
        // order, so a run of the click or of Enter would be logged by then.
        if (await reset.IsVisibleAsync())
        {
            await Shells.AppMenuButton(Page).ClickAsync();
        }

        await Page.Locator("[data-counter-add]").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-counter-value]")).ToHaveTextAsync("1");
        int resetsFromUi = await _UiRunsAsync(sample, "sample.counter.reset");
        await _OpenSampleAsync();
        await Assertions.Expect(reset).Not.ToHaveAttributeAsync("aria-disabled", "true");

        // The plugin that failed in its start keeps its entry, disabled, with a tooltip naming the plugin and the
        // failed start.
        await Shells.AppMenuNode(Page, "plugin/testplugins.menufail").ClickAsync();
        ILocator failed = Shells.AppMenuNode(Page, _RunTestCommand);
        await Assertions.Expect(failed).ToHaveAttributeAsync("aria-disabled", "true");
        await failed.HoverAsync();
        string failedTip = await TooltipTests.ShownAsync(Page, "plugin Menu Fail Plugin");

        // An entry whose enabled check throws is left out with one Error naming it, also on the next opening; the rest
        // works.
        await Shells.AppMenuButton(Page).ClickAsync();
        _ = await Shells.RunAsync(sample, "testplugins.menucheck.arm");
        await Shells.AppMenuButton(Page).ClickAsync();
        await Shells.AppMenuNode(Page, "plugin/testplugins.menucheck").ClickAsync();
        await Assertions.Expect(Shells.AppMenuNode(Page, _StillHere)).ToBeVisibleAsync();
        int throwingShown = await Page.Locator(Invariant($"[data-menu='{_ThrowingCheck}']")).CountAsync();
        await Shells.AppMenuButton(Page).ClickAsync();
        await _OpenSampleAsync();
        await Shells.AppMenuNode(Page, "app/sample/sample counter").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-counter-value]")).ToHaveTextAsync("2");
        IReadOnlyList<ListedMessage> errors = await TooltipTests.ErrorsAsync(sample, "App menu entry Throwing check");

        await Assert.That(reason).IsEqualTo("Already 0");
        await Assert.That(resetsFromUi).IsEqualTo(0);
        await Assert.That(failedTip).IsEqualTo("plugin Menu Fail Plugin is disabled: plugin testplugins.menufail failed to start");
        await Assert.That(throwingShown).IsEqualTo(0);
        await Assert.That(errors.Count).IsEqualTo(1).Because(string.Join(Environment.NewLine, errors.Select(static m =>
            m.Source + ": " + m.Text)));
        await Assert.That(errors[0].Source).IsEqualTo("Menu Check Plugin");
        await Assert.That(errors[0].Text).IsEqualTo("App menu entry Throwing check failed: The menu check failed on purpose.");
    }

    /// <summary>Opens the app menu with its button and then the branch Sample, and waits until Sample's entries
    /// show.</summary>
    /// <returns>A task.</returns>
    private async Task _OpenSampleAsync()
    {
        await Shells.AppMenuButton(Page).ClickAsync();
        await Shells.AppMenuNode(Page, "app/sample").ClickAsync();
        await Assertions.Expect(Shells.AppMenuNode(Page, "app/sample/sample counter")).ToBeVisibleAsync();
    }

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
}
