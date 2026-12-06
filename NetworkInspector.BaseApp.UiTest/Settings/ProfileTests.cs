// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>Profiles: switch from the app menu, manage on the Settings page, and the profile status item.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ProfileTests : JourneyTest
{
    [Test, Property("Card", "TEST-PROFILE-SWITCH")]
    public async Task SwitchReachesBothWindowsAndDiscardsPending()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await _CreateLightAsync(sample, "work");
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "profile", "scale");
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        _ = await SettingsJourneys.Row(Page, "ui.scale").Locator("select").SelectOptionAsync("120 %");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("1 edited in this tab");

        await Shells.PickAppMenuAsync(Page, "profiles", "profiles/work");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "light");
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("data-theme", "light");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("0 edited in this tab");
        const string Notice = "1 pending value was discarded when profile work became active.";
        await Assertions.Expect(Page.Locator(".ni-notice-text", new() { HasText = Notice })).ToBeVisibleAsync();
        await Assertions.Expect(other.Locator(".ni-notice-text", new() { HasText = Notice })).ToBeVisibleAsync();
    }

    [Test, Property("Card", "TEST-PROFILE-MANAGE")]
    public async Task CopyRenameRefuseActiveDeleteConfirmed()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await SettingsJourneys.SetAndApplyAsync(sample, "profile", "ui.theme", "light");
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "profile");
        ILocator profiles = Page.Locator("[data-test=profiles]");

        // Copy default to work, rename work to office.
        await profiles.Locator("[data-test=profile-create-name]").FillAsync("work");
        _ = await profiles.Locator("[data-test=profile-copy-from]").SelectOptionAsync("default");
        await profiles.Locator("[data-test=profile-create]").ClickAsync();
        ILocator work = profiles.Locator("[data-profile='work']");
        await Assertions.Expect(work).ToBeVisibleAsync();
        await work.Locator("[data-test=profile-rename]").ClickAsync();
        await work.Locator("[data-test=profile-new-name]").FillAsync("office");
        await work.Locator("[data-test=profile-new-name]").PressAsync("Enter");
        ILocator office = profiles.Locator("[data-profile='office']");
        await Assertions.Expect(office).ToBeVisibleAsync();

        // Switch to office (the copy is light), try to delete it while active.
        await office.Locator("[data-test=profile-switch]").ClickAsync();
        await Assertions.Expect(office.Locator("[data-test=profile-current]")).ToBeVisibleAsync();
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "light");
        await office.Locator("[data-test=profile-delete]").ClickAsync();
        await Page.Locator("[data-test=confirm-ok]").ClickAsync();
        await Assertions.Expect(office.Locator("[data-test=profile-problem]")).ToBeVisibleAsync();
        string refusal = await office.Locator("[data-test=profile-problem]").InnerTextAsync();

        // Back to default, delete office with the confirmation.
        await profiles.Locator("[data-profile='default'] [data-test=profile-switch]").ClickAsync();
        await Assertions.Expect(profiles.Locator("[data-profile='default'] [data-test=profile-current]")).ToBeVisibleAsync();
        await office.Locator("[data-test=profile-delete]").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-test=confirm-popup]")).ToBeVisibleAsync();
        await Page.Locator("[data-test=confirm-ok]").ClickAsync();
        await Assertions.Expect(profiles.Locator("[data-profile]")).ToHaveCountAsync(1);
        string list = await Shells.RunAsync(sample, "profiles.list");

        await Assert.That(refusal).Contains("office");
        await Assert.That(refusal.Contains("active", StringComparison.OrdinalIgnoreCase)).IsTrue().Because(refusal);
        await Assert.That(list).Contains("\"names\":[\"default\"]");
    }

    [Test, Property("Card", "TEST-PROFILE-UI")]
    public async Task AppMenuProfilesSwitchesAndTheStatusItemFollows()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "profiles.create", "{\"name\":\"work\"}");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator status = Page.Locator("[data-status='base.profile']");
        await Assertions.Expect(status).ToHaveTextAsync("default");

        // The Profiles branch marks the active profile and lists work; picking work switches.
        await Shells.AppMenuButton(Page).ClickAsync();
        await Shells.AppMenuNode(Page, "profiles").ClickAsync();
        await Assertions.Expect(Shells.AppMenuNode(Page, "profiles/work")).ToBeVisibleAsync();
        string? defaultChecked = await Shells.AppMenuNode(Page, "profiles/default").GetAttributeAsync("aria-checked");
        await Shells.AppMenuNode(Page, "profiles/work").ClickAsync();
        await Assertions.Expect(status).ToHaveTextAsync("work");
        string list = await Shells.RunAsync(sample, "profiles.list");

        // The status item is information only: a click opens no menu (the Profiles branch is the one home of the
        // switch).
        await status.ClickAsync();
        int expanded = await Page.Locator("[data-menu='profiles'][aria-expanded='true']").CountAsync();

        await Assert.That(defaultChecked).IsEqualTo("true");
        await Assert.That(list).Contains("\"active\":\"work\"");
        await Assert.That(expanded).IsEqualTo(0);
    }

    [Test]
    public async Task ProfileStatusItemFollowsAgentSwitchOnAPhoneAndOpensNothing()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "profiles.create", "{\"name\":\"work\"}");
        await Page.SetViewportSizeAsync(390, 844);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator status = Page.Locator("[data-status='base.profile']");
        await Assertions.Expect(status).ToHaveTextAsync("default");

        // A switch by an agent reaches the item; on a phone a tap on it opens no drawer.
        _ = await Shells.RunAsync(sample, "profiles.switch", "{\"name\":\"work\"}");
        await Assertions.Expect(status).ToHaveTextAsync("work");
        await status.ClickAsync();
        int drawers = await Page.Locator("[data-test=drawer]").CountAsync();

        await Assert.That(drawers).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-PROFILE-FOLDER")]
    public async Task TopLevelHostFoldersAreNotProfilesAndApplicationNameIsAllowed()
    {
        DirectoryInfo folder = TestRunTemp.CreateFolder("ni-profile-folder-");
        try
        {
            Directory.CreateDirectory(Path.Combine(folder.FullName, "webview"));
            Directory.CreateDirectory(Path.Combine(folder.FullName, "developer"));
            await using UiSample sample = await UiSample.StartInAsync(folder.FullName);
            await sample.AcceptLicensesAsync();
            await Page.SetViewportSizeAsync(1280, 900);
            await SettingsJourneys.OpenAsync(Page, sample, "profile");
            ILocator profiles = Page.Locator("[data-test=profiles]");

            await Assertions.Expect(profiles.Locator("[data-profile]")).ToHaveCountAsync(1);
            await Assertions.Expect(profiles.Locator("[data-profile='default']")).ToBeVisibleAsync();
            string before = await Shells.RunAsync(sample, "profiles.list");
            await Assert.That(before).Contains("\"names\":[\"default\"]");

            await profiles.Locator("[data-test=profile-create-name]").FillAsync("application");
            await profiles.Locator("[data-test=profile-create]").ClickAsync();
            await Assertions.Expect(profiles.Locator("[data-profile='application']")).ToBeVisibleAsync();
            await Assert.That(Directory.Exists(
                Path.Combine(folder.FullName, "profiles", "application"))).IsTrue();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    /// <summary>Creates a profile whose theme is light and switches back to default.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The profile.</param>
    /// <returns>A task.</returns>
    private static async Task _CreateLightAsync(UiSample sample, string name)
    {
        _ = await Shells.RunAsync(sample, "profiles.create", JsonSerializer.Serialize(new { name }));
        _ = await Shells.RunAsync(sample, "profiles.switch", JsonSerializer.Serialize(new { name }));
        await SettingsJourneys.SetAndApplyAsync(sample, "profile", "ui.theme", "light");
        _ = await Shells.RunAsync(sample, "profiles.switch", "{\"name\":\"default\"}");
    }
}
