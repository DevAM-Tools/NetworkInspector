// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using LocalText = NetworkInspector.BaseApp.Core.Texts.LocalText;
using SampleApplication = Sample.Application.SampleApplication;

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The one app menu: one button per band, keyboard-operable, the branch order (the application's, the
/// plugin's, Profiles,
/// Help) without page entries and without Exit, the reserved base branches, and the phone drawer that holds the menu
/// and the pages.</summary>
/// <remarks>
/// Sync: the node keys of NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs, the class names and data-* hooks
/// of
/// AppMenu.razor and AppMenuPhoneButton.razor, and the 744 px band of Styles/shell.css.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample with a plugin.
public sealed class AppMenuTests : JourneyTest
{
    /// <summary>Counts the shown app-menu buttons and lists every other shown app-wide menu outside the page content: a
    /// menu bar,
    /// a menu button, or a drawer button. A popover trigger opens the popover of its own item (profile, status), not an
    /// app-wide
    /// menu, so it is not counted.</summary>
    private const string _GlobalMenus = """
        () => {
          const page = document.getElementById('ni-page');
          const shown = (e) => e.checkVisibility();
          const buttons = [...document.querySelectorAll('[data-test=app-menu]')].filter(shown).length;
          const others = [...document.querySelectorAll('[role=menubar], [aria-haspopup=menu]:not([data-popover-trigger]), [data-test=drawer-button]')]
            .filter((e) => shown(e) && !(page && page.contains(e)) && !e.closest('.ni-app-menu') && e.dataset.test !== 'app-menu')
            .map((e) => e.outerHTML.slice(0, 120));
          return [String(buttons), ...others];
        }
        """;

    [Test, Property("Card", "TEST-UI-MAIN-MENU")]
    public async Task OneAppMenuKeyboardToNewCounterAndPhoneDrawer()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();

        // One app-menu button and no other app-wide menu in the desktop and the phone band.
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        string[] wide = await Page.EvaluateAsync<string[]>(_GlobalMenus);
        await Page.SetViewportSizeAsync(390, 844);
        await Assertions.Expect(Shells.AppMenuButton(Page)).ToHaveCountAsync(1);
        string[] phone = await Page.EvaluateAsync<string[]>(_GlobalMenus);

        // Keyboard only at 1280: Tab to the button, Enter opens it, the arrows move to Sample (Up wraps to Help, Down
        // comes back),
        // ArrowRight opens Sample, ArrowDown moves to New counter, Enter runs it: the option form opens.
        await Page.SetViewportSizeAsync(1280, 900);
        await Assertions.Expect(Shells.Entry(Page, "counter")).ToBeVisibleAsync();
        await Page.Locator("body").FocusAsync();
        for (int i = 0; i < 40 && await _FocusedTestAsync() != "app-menu"; i++)
        {
            await Page.Keyboard.PressAsync("Tab");
        }

        string? reached = await _FocusedTestAsync();
        await Page.Keyboard.PressAsync("Enter");

        // The menu opens once the tree rebuilt for this opening rendered (a round trip to the application), then focus
        // is inside.
        _ = await Page.WaitForFunctionAsync("() => !!document.activeElement?.dataset?.menu");
        string? opened = await _FocusedMenuAsync();
        await Page.Keyboard.PressAsync("ArrowUp");
        string? wrapped = await _FocusedMenuAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        string? back = await _FocusedMenuAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        string? firstEntry = await _FocusedMenuAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        string? newCounter = await _FocusedMenuAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Page.Locator("[data-popup-type='sample.counter.new']")).ToBeVisibleAsync();

        // Phone: the same button opens the drawer with the menu and the pages; the menu's node and its branches start
        // closed, so Menu
        // and then Sample open first.
        await Page.SetViewportSizeAsync(390, 844);
        ILocator drawer = await Shells.OpenDrawerMenuAsync(Page);
        await drawer.Locator("[data-menu='app/sample']").ClickAsync();
        await Assertions.Expect(drawer.Locator("[data-menu='app/sample/new counter']")).ToBeVisibleAsync();
        await Assertions.Expect(drawer.Locator(".ni-menu-entry[data-page='counter']")).ToBeVisibleAsync();
        await Assertions.Expect(drawer.Locator(".ni-menu-entry[data-page='settings']")).ToBeVisibleAsync();
        await ShotAsync(Page, "shell-390-app-menu-drawer");

        await Assert.That(wide).IsEquivalentTo(["1"], CollectionOrdering.Matching);
        await Assert.That(phone).IsEquivalentTo(["1"], CollectionOrdering.Matching);
        await Assert.That(reached).IsEqualTo("app-menu");
        await Assert.That(opened).IsEqualTo("app/sample");
        await Assert.That(wrapped).IsEqualTo("help");
        await Assert.That(back).IsEqualTo("app/sample");
        await Assert.That(firstEntry).IsEqualTo("app/sample/sample counter");
        await Assert.That(newCounter).IsEqualTo("app/sample/new counter");
    }

    [Test, Property("Card", "TEST-UI-APP-MENU-ORDER")]
    public async Task AppMenuOrderNoExitNoPageEntriesPluginBadgeAndReservedBranches()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Assertions.Expect(Shells.AppMenuNode(Page, "plugin/sample.plugin")).ToHaveCountAsync(0);
        await Shells.AppMenuButton(Page).ClickAsync();
        await Assertions.Expect(Shells.AppMenuNode(Page, "plugin/sample.plugin")).ToBeVisibleAsync();
        IReadOnlyList<string> top = await _LabelsAsync(".ni-rail [data-test=app-menu] + [role=menu]");
        IReadOnlyList<string> profiles = await _LabelsAsync(".ni-rail [data-menu='profiles'] + [role=menu]");
        IReadOnlyList<string> help = await _LabelsAsync(".ni-rail [data-menu='help'] + [role=menu]");
        string[] tree = await Page.Locator(".ni-rail .ni-app-menu .ni-menu-item-label").EvaluateAllAsync<string[]>("all => all.map(e => e.textContent.trim())");
        int exitNodes = await Page.Locator(".ni-rail .ni-app-menu [data-menu='exit']").CountAsync();
        string badge = await Shells.AppMenuNode(Page, "plugin/sample.plugin").Locator(".ni-badge-plugin").InnerTextAsync();
        using JsonDocument listed = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.pages"));
        string[] pageTitles = [.. listed.RootElement.GetProperty("pages").EnumerateArray().Select(static page => page
            .GetProperty("title").GetString()!)];
        await ShotAsync(Page, "shell-1280-app-menu");

        // Sample ▸ New counter runs its command from the UI: the option form opens.
        await Shells.AppMenuNode(Page, "app/sample").ClickAsync();
        await Shells.AppMenuNode(Page, "app/sample/new counter").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-popup-type='sample.counter.new']")).ToBeVisibleAsync();
        string log = await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}");

        // A test application that writes into a base branch is refused while it is built, naming its own branch.
        string helpRefusal = _ReservedBranchApplication.Refusal("Help/Extra");
        string profilesRefusal = _ReservedBranchApplication.Refusal("Profiles/Extra");

        await Assert.That(top).IsEquivalentTo(["Sample", "Sample plugin", "Profiles", "Help"], CollectionOrdering.Matching);
        await Assert.That(tree).DoesNotContain("Exit");
        await Assert.That(exitNodes).IsEqualTo(0);
        await Assert.That(profiles).IsEquivalentTo(["default", "Manage profiles"], CollectionOrdering.Matching);
        await Assert.That(help).IsEquivalentTo(["Gallery tour", "Debugging guide"], CollectionOrdering.Matching);
        await Assert.That(tree.Intersect(["Settings", "Plugins", "Welcome", "Licenses", "About"], StringComparer.Ordinal)).IsEmpty();
        await Assert.That(tree.Intersect(pageTitles, StringComparer.Ordinal)).IsEmpty();
        await Assert.That(badge).IsEqualTo("Sample plugin");
        using JsonDocument entries = JsonDocument.Parse(log);
        bool fromUi = entries.RootElement.GetProperty("entries").EnumerateArray().Any(static entry =>
            entry.GetProperty("name").GetString() == "ui.popup.open" && entry.GetProperty("origin").GetString() == "ui");
        await Assert.That(fromUi).IsTrue().Because(log);
        await Assert.That(helpRefusal).IsEqualTo("The app menu path 'Help/Extra' starts with the reserved branch Help; an application adds entries under its own "
            + "branch, for example Sample/Extra. (Parameter 'entry')");
        await Assert.That(profilesRefusal).IsEqualTo("The app menu path 'Profiles/Extra' starts with the reserved branch Profiles; an application adds entries "
            + "under its own branch, for example Sample/Extra. (Parameter 'entry')");
    }

    /// <summary>The <c>data-test</c> of the focused element.</summary>
    /// <returns>The value, or null.</returns>
    private Task<string?> _FocusedTestAsync() => Page.EvaluateAsync<string?>("() => document.activeElement?.dataset?.test ?? null");

    /// <summary>The app-menu node key of the focused element.</summary>
    /// <returns>The key, or null.</returns>
    private Task<string?> _FocusedMenuAsync() => Page.EvaluateAsync<string?>("() => document.activeElement?.dataset?.menu ?? null");

    /// <summary>The labels of one menu level (its own entries, not those of nested menus), shown or not.</summary>
    /// <param name="menu">The selector of the level's <c>role=menu</c> list.</param>
    /// <returns>The labels in order.</returns>
    private async Task<IReadOnlyList<string>> _LabelsAsync(string menu) =>
        await Page.Locator(menu).EvaluateAsync<string[]>(
            "list => [...list.children].map(li => li.querySelector(':scope > [role^=menuitem] .ni-menu-item-label')?.textContent.trim() ?? '')");

    /// <summary>A test application built like the sample (its identity, a settings folder of its own) that adds one app
    /// menu entry
    /// under a path of its choice, as an application's <c>Configure</c> does before the build.</summary>
    /// <remarks>Stateless; thread-safe. Contained: no host runs, the builder only reads its arguments and the test's
    /// own folder.</remarks>
    private static class _ReservedBranchApplication
    {
        /// <summary>Builds the application with an entry under <paramref name="path"/> and returns the refusal's
        /// message.</summary>
        /// <param name="path">The entry's path, for example <c>Help/Extra</c>.</param>
        /// <returns>The message of the refusal.</returns>
        /// <exception cref="InvalidOperationException">The entry was accepted.</exception>
        internal static string Refusal(string path)
        {
            string folder = TestRunTemp.CreateFolder("ni-reserved-branch-").FullName;
            BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--no-browser", "--settings-path", folder], SampleApplication
                .CreateIdentity());
            try
            {
                builder.Shell.AddMenuEntry(new AppMenuEntry(path, LocalText.Fixed("Extra"), "app.status", null, "Sample"));
            }
            catch (ArgumentException refusal)
            {
                return refusal.Message;
            }

            throw new InvalidOperationException(Invariant($"The application path {path} was accepted."));
        }
    }
}
