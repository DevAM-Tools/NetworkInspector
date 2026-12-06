// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>Settings scope tab tooltips and group head descriptions.</summary>
/// <remarks>Host effect: Contained (in-process sample, headless Edge).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class SettingsExplainedTests : JourneyTest
{
    [Test, Property("Card", "TEST-SETTINGS-SCOPE-EXPLAINED")]
    public async Task ScopeTabsExplainWhereTheirValuesApplyInEnAndDe()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);

        ILocator profileTab = Page.Locator(".ni-tab[data-scope='profile']");
        ILocator appTab = Page.Locator(".ni-tab[data-scope='application']");
        ILocator counterTab = Page.Locator(".ni-tab[data-scope='counter:1']");
        ILocator tip = Page.Locator("#ni-tip");

        // Profile tab names default, then work after creating and switching, then default again.
        await profileTab.HoverAsync();
        await Assertions.Expect(tip).ToContainTextAsync("default");
        await Page.Mouse.MoveAsync(1, 1);
        await Assertions.Expect(tip).ToBeHiddenAsync();

        _ = await Shells.RunAsync(sample, "profiles.create", "{\"name\":\"work\"}");
        _ = await Shells.RunAsync(sample, "profiles.switch", "{\"name\":\"work\"}");
        await Assertions.Expect(profileTab).ToHaveAttributeAsync("data-tip", new Regex("work"));
        await profileTab.HoverAsync();
        await Assertions.Expect(tip).ToContainTextAsync("work");
        await Page.Mouse.MoveAsync(1, 1);
        await Assertions.Expect(tip).ToBeHiddenAsync();

        _ = await Shells.RunAsync(sample, "profiles.switch", "{\"name\":\"default\"}");
        await Assertions.Expect(profileTab).ToHaveAttributeAsync("data-tip", new Regex("default"));

        // Application tab explains every profile; counter:1 names counter 1 and its scope.
        await appTab.HoverAsync();
        await Assertions.Expect(tip).ToBeVisibleAsync();
        string enAppTip = await tip.InnerTextAsync();
        await Assert.That(enAppTip).Contains("every profile");
        await Page.Mouse.MoveAsync(1, 1);
        await Assertions.Expect(tip).ToBeHiddenAsync();

        await counterTab.HoverAsync();
        await Assertions.Expect(tip).ToBeVisibleAsync();
        string enCounterTip = await tip.InnerTextAsync();
        await Assert.That(enCounterTip).StartsWith("Counter 1 · Front door\n");
        await Assert.That(enCounterTip).Contains("instance");

        // German localization.
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "de");
        await Page.Mouse.MoveAsync(1, 1);
        await Assertions.Expect(tip).ToBeHiddenAsync();

        await profileTab.HoverAsync();
        await Assertions.Expect(tip).ToBeVisibleAsync();
        string deProfileTip = await tip.InnerTextAsync();
        await Assert.That(deProfileTip).Contains("default");
        await Assert.That(deProfileTip).Contains("Profil");
        await Page.Mouse.MoveAsync(1, 1);
        await Assertions.Expect(tip).ToBeHiddenAsync();

        await appTab.HoverAsync();
        await Assertions.Expect(tip).ToBeVisibleAsync();
        string deAppTip = await tip.InnerTextAsync();
        await Assert.That(deAppTip).IsNotEqualTo(enAppTip);
        await Assert.That(deAppTip).Contains("Profil");
    }

    [Test, Property("Card", "TEST-SETTINGS-GROUP-DESCRIPTION")]
    public async Task GroupDescriptionShowsOneLineWithFullTooltipInEnglishAndIsReadableByAgents()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings?tab=application").AbsoluteUri);

        // Agent surface: settings.read returns groupDescription.
        JsonElement longRow = await SettingsJourneys.ReadRowAsync(sample, "application", "sample.longdesc.flag");
        string? agentDesc = longRow.GetProperty("groupDescription").GetString();
        await Assert.That(agentDesc).IsNotNull();
        await Assert.That(agentDesc!.Length).IsEqualTo(300);

        JsonElement noDescRow = await SettingsJourneys.ReadRowAsync(sample, "application", "sample.nodesc.flag");
        bool hasNoDesc = !noDescRow.TryGetProperty("groupDescription", out JsonElement nd)
            || nd.ValueKind == JsonValueKind.Null;
        await Assert.That(hasNoDesc).IsTrue();

        // Group with 300-character description: one ellipsized line, no horizontal overflow, full text in tooltip.
        ILocator longGroup = Page.Locator("[data-group='sample.longdesc']");
        ILocator descElement = longGroup.Locator("[data-test=group-description]");
        await Assertions.Expect(descElement).ToBeVisibleAsync();
        bool[] geometry = await descElement.EvaluateAsync<bool[]>("""
            (el) => {
              const style = getComputedStyle(el);
              const scroll = document.getElementById('ni-settings-panel');
              const noOverflow = scroll.scrollWidth <= scroll.clientWidth + 1;
              const isCut = el.scrollWidth > el.clientWidth;
              return [noOverflow, isCut, style.textOverflow === 'ellipsis', style.whiteSpace === 'nowrap'];
            }
            """);
        await Assert.That(geometry).IsEquivalentTo([true, true, true, true], CollectionOrdering.Matching);

        ILocator tip = Page.Locator("#ni-tip");
        await descElement.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(agentDesc);

        // Group without description renders no description element.
        await Assertions.Expect(Page.Locator("[data-group='sample.nodesc'] [data-test=group-description]"))
            .ToHaveCountAsync(0);

        // Setting texts stay English in German.
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "de");
        await Page.Mouse.MoveAsync(1, 1);
        await Assertions.Expect(tip).ToBeHiddenAsync();
        await descElement.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(agentDesc);
    }
}
