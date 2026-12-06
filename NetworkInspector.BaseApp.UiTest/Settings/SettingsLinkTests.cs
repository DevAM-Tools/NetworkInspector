// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>Links to Settings: the Plugin paths tool of the Plugins page, the address with tab, group, and search, and
/// <c>ui.navigate</c> open their target; an unknown tab opens the first tab (Profile) and an unknown group closes every
/// group, each
/// named in a sentence, a hostile text shows cut and literal, and <c>ui.navigate</c> refuses an unknown tab.</summary>
/// <remarks>
/// Host effect: Contained. Each test runs the sample in the test process and drives headless Edge. Sync: the hooks of
/// Components/Pages/Settings/SettingsPage.razor (data-scope, data-group, ni-settings-group-head with aria-expanded,
/// settings-link-unknown), the Plugins page tool (data-tool=plugin-paths), the address parameters of the Settings page
/// (tab, group,
/// search), the display cut of address text (64 characters and an ellipsis), and the sentences of BaseTexts named at
/// each test.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class SettingsLinkTests : JourneyTest
{
    #region Hooks

    /// <summary>The number of characters of an address text the page shows before the ellipsis.</summary>
    private const int _DisplayCut = 64;

    /// <summary>The tab of a scope.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="scope">The scope text, for example <c>counter:1</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Tab(IPage page, string scope) => page.Locator(Invariant($".ni-tab[data-scope='{scope}']"));

    /// <summary>The head of a group of the shown tab.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="group">The group key, for example <c>counter</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _GroupHead(IPage page, string group) =>
        page.Locator(Invariant($".ni-settings-group[data-group='{group}'] .ni-settings-group-head"));

    /// <summary>The sentence that names an unknown tab or group.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Unknown(IPage page) => page.Locator("[data-test=settings-link-unknown]");

    #endregion

    #region Link, address, ui.navigate

    /// <summary>The Plugin paths tool opens the Application tab with the plugin group open and <c>plugins.paths</c> in
    /// view; the address
    /// opens the tab of counter 1 with the counter group open and the search; <c>ui.navigate</c> with tab and group
    /// moves the window
    /// there.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-OPEN-TARGET")]
    public async Task PluginPathsToolAddressAndNavigateOpenTheirTarget()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);

        // Plugin paths on the Plugins page.
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "plugins").AbsoluteUri);
        await Page.Locator("[data-test=plugins-page]").WaitForAsync();
        await Page.Locator("[data-tool=plugin-paths]").ClickAsync();
        await Shells.ExpectShownAsync(Page, "settings");
        await Assertions.Expect(_Tab(Page, "application")).ToHaveAttributeAsync("aria-selected", "true");
        ILocator paths = SettingsJourneys.Row(Page, "plugins.paths");
        await Assertions.Expect(paths).ToBeInViewportAsync();
        string? pathsGroup = await Page.Locator(".ni-settings-group", new() { Has = paths }).Locator(".ni-settings-group-head")
            .GetAttributeAsync("aria-expanded");

        // The address with tab, group, and search.
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings?tab=counter:1&group=counter&search=step").AbsoluteUri);
        await Assertions.Expect(_Tab(Page, "counter:1")).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(_GroupHead(Page, "counter")).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(SettingsJourneys.Row(Page, "sample.counter.step")).ToBeVisibleAsync();
        string search = await Page.Locator("[data-test=settings-search]").InputValueAsync();

        // An agent moves the window there with ui.navigate over REST.
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"messages\"}");
        await Shells.ExpectShownAsync(Page, "messages");
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"settings\",\"parameters\":{\"tab\":\"counter:1\",\"group\":\"counter\"}}");
        await Shells.ExpectShownAsync(Page, "settings");
        await Assertions.Expect(_Tab(Page, "counter:1")).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(_GroupHead(Page, "counter")).ToHaveAttributeAsync("aria-expanded", "true");

        await Assert.That(pathsGroup).IsEqualTo("true");
        await Assert.That(search).IsEqualTo("step");
    }

    #endregion

    #region Unknown targets

    /// <summary>An unknown tab opens the Profile tab, the first tab, with a sentence naming it; an unknown group closes
    /// every group of
    /// the tab (the Appearance group that opens by default too) with a sentence naming it; a hostile tab text of 2,000
    /// characters shows
    /// cut and literal; <c>ui.navigate</c> refuses an unknown tab.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-OPEN-TARGET-UNKNOWN")]
    public async Task UnknownTabOrGroupIsNamedLiterallyAndRefusedByNavigate()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);

        // The tab nope: the Profile tab, the first tab, and a sentence.
        // Sync: BaseTexts (There is no settings tab "{tab}".).
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings?tab=nope").AbsoluteUri);
        await Assertions.Expect(_Tab(Page, "profile")).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(Page.Locator(".ni-tab").First).ToHaveAttributeAsync("data-scope", "profile");
        await Assertions.Expect(_Unknown(Page)).ToHaveTextAsync("There is no settings tab \"nope\".");

        // The group nothing on the Profile tab: every group closed, Appearance too, and a sentence.
        // Sync: BaseTexts (There is no
        // settings group "{group}".).
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings?tab=profile&group=nothing").AbsoluteUri);
        await Assertions.Expect(_Unknown(Page)).ToHaveTextAsync("There is no settings group \"nothing\".");
        int groups = await Page.Locator(".ni-settings-group").CountAsync();
        int open = await Page.Locator(".ni-settings-group-head[aria-expanded='true']").CountAsync();

        // A tab text of 2,000 characters with a script: refused with the same sentence, cut and shown as text.
        string script = "<script>window.niHostile=1</script>";
        string hostile = script + new string('x', 2_000 - script.Length);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings?tab=" + Uri.EscapeDataString(hostile)).AbsoluteUri);
        await Assertions.Expect(_Tab(Page, "profile")).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(_Unknown(Page)).ToHaveTextAsync(Invariant($"There is no settings tab \"{hostile[.._DisplayCut]}…\"."));
        int scripts = await Page.Locator("[data-test=settings] script").CountAsync();
        bool ran = await Page.EvaluateAsync<bool>("() => window.niHostile === 1");

        // ui.navigate refuses the unknown tab.
        using JsonDocument refused = await sample.PostCommandAsync("ui.navigate", "{\"page\":\"settings\",\"parameters\":{\"tab\":\"nope\"}}");
        JsonElement answer = refused.RootElement;

        await Assert.That(groups).IsGreaterThan(0);
        await Assert.That(open).IsEqualTo(0).Because("an unknown group leaves every group closed");
        await Assert.That(hostile.Length).IsEqualTo(2_000);
        await Assert.That(scripts).IsEqualTo(0);
        await Assert.That(ran).IsFalse();
        await Assert.That(answer.GetProperty("ok").GetBoolean()).IsFalse().Because(answer.GetRawText());
        await Assert.That(answer.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("InvalidParameters");
        await Assert.That(answer.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("tab");
        await Assert.That(answer.GetProperty("error").GetProperty("message").GetString()).IsEqualTo("There is no settings tab \"nope\".");
    }

    #endregion
}
