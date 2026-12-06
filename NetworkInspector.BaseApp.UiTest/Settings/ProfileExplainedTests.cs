// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>Profile explanations on the Profile tab, in the app menu, and on the status bar item, in English and
/// German, and without mentioning plugins when plugins are off.</summary>
/// <remarks>Host effect: Contained (in-process sample and owned minimal process, headless Edge).</remarks>
[Category("Slow")] // Slow by design: browser and application processes.
[ParallelLimiter<ProcessTestLimit>]
public sealed class ProfileExplainedTests : JourneyTest
{
    [Test, Property("Card", "TEST-PROFILE-EXPLAINED")]
    public async Task ProfileTabAppMenuAndStatusItemExplainProfilesAndMinimalOmitsPlugins()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "profiles.create", "{\"name\":\"work\"}");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);

        // English: Profile tab explanation names shared plugins, dashboard, and command journal.
        ILocator explanation = Page.Locator("[data-test=profiles-explanation]");
        string enExplanation = await explanation.InnerTextAsync();
        await Assert.That(enExplanation).Contains("plugins");
        await Assert.That(enExplanation).Contains("dashboard");
        await Assert.That(enExplanation).Contains("command journal");

        // Status bar profile item tooltip explains profiles.
        ILocator statusProfile = Page.Locator("[data-status='base.profile']");
        ILocator tip = Page.Locator("#ni-tip");
        await statusProfile.HoverAsync();
        await Assertions.Expect(tip).ToBeVisibleAsync();
        string enStatusTip = await tip.InnerTextAsync();
        await Assert.That(enStatusTip).Contains("personal settings");

        // App menu Profiles branch, active/inactive profile entries, and Manage profiles tooltips.
        await Page.Mouse.MoveAsync(1, 1);
        await Shells.AppMenuButton(Page).ClickAsync();
        ILocator profilesBranch = Page.Locator("[data-menu='profiles']");
        await Assertions.Expect(profilesBranch).ToBeVisibleAsync();
        string? branchTip = await profilesBranch.GetAttributeAsync("data-tip");
        await Assert.That(branchTip).IsNotNull();
        await Assert.That(branchTip).Contains("profile");

        await profilesBranch.ClickAsync();
        string? defaultTip = await Page.Locator("[data-menu='profiles/default']").GetAttributeAsync("data-tip");
        string? workTip = await Page.Locator("[data-menu='profiles/work']").GetAttributeAsync("data-tip");
        string? manageTip = await Page.Locator("[data-menu='profiles/:manage']").GetAttributeAsync("data-tip");
        await Assert.That(defaultTip).Contains("Active profile");
        await Assert.That(workTip).Contains("Switch to profile work");
        await Assert.That(manageTip).Contains("Create");
        await Page.Keyboard.PressAsync("Escape");

        // German localization.
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "de");
        string deExplanation = await explanation.InnerTextAsync();
        await Assert.That(deExplanation).IsNotEqualTo(enExplanation);
        await Assert.That(deExplanation).Contains("Plugins");
        await Assert.That(deExplanation).Contains("Dashboard");

        await Page.Mouse.MoveAsync(1, 1);
        await Assertions.Expect(tip).ToBeHiddenAsync();
        await statusProfile.HoverAsync();
        await Assertions.Expect(tip).ToBeVisibleAsync();
        string deStatusTip = await tip.InnerTextAsync();
        await Assert.That(deStatusTip).IsNotEqualTo(enStatusTip);

        // Minimal application (plugins off): Profile tab explanation omits plugins.
        await using RunningSample minimal = await RunningSample.StartAppAsync("MinimalApplicationPath", []);
        await OpenInteractiveAsync(Page, minimal.Root.AbsoluteUri);
        await Page.Locator("[data-test=license-accept]").ClickAsync();
        await Shells.OpenFromRailAsync(Page, "settings");
        string minimalExplanation = await Page.Locator("[data-test=profiles-explanation]").InnerTextAsync();
        await Assert.That(minimalExplanation).Contains("dashboard");
        await Assert.That(minimalExplanation.Contains("plugin", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }
}
