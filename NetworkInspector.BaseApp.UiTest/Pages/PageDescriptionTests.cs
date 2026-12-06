// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>Page descriptions: every base rail entry (and the sample's counter page) shows its localized title and
/// description as tooltip in both collapsed and expanded states, in English and German, and <c>ui.pages</c> exposes
/// each page's English description.</summary>
/// <remarks>Host effect: Contained (in-process sample, headless Edge).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class PageDescriptionTests : JourneyTest
{
    /// <summary>The base pages (including Dashboard) plus the sample's counter page.</summary>
    private static readonly string[] _Pages =
        ["welcome", "dashboard", "counter", "messages", "jobs", "commands", "plugins", "settings", "about"];

    [Test, Property("Card", "TEST-PAGE-DESCRIPTION")]
    public async Task EveryBasePageAndCounterShowsTitleAndDescriptionCollapsedAndExpandedInEnAndDe()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // Agent surface: ui.pages returns an English description for every checked page.
        using JsonDocument pagesJson = await sample.PostCommandAsync("ui.pages", "{}");
        UiSample.ThrowUnlessOk(pagesJson);
        Dictionary<string, string?> agentDescriptions = pagesJson.RootElement.GetProperty("result")
            .GetProperty("pages").EnumerateArray()
            .ToDictionary(
                static page => page.GetProperty("id").GetString()!,
                static page => page.TryGetProperty("description", out JsonElement desc) && desc.ValueKind == JsonValueKind.String
                    ? desc.GetString()
                    : null,
                StringComparer.Ordinal);
        foreach (string id in _Pages)
        {
            await Assert.That(agentDescriptions.TryGetValue(id, out string? desc) && !string.IsNullOrWhiteSpace(desc))
                .IsTrue().Because(id);
        }

        // English: collapsed, then expanded.
        Dictionary<string, string> enCollapsed = await _ReadRailTipsAsync();
        await Shells.ExpandRailAsync(sample, Page);
        Dictionary<string, string> enExpanded = await _ReadRailTipsAsync();
        foreach (string id in _Pages)
        {
            _AssertTwoLines(id, enCollapsed[id]);
            await Assert.That(enExpanded[id]).IsEqualTo(enCollapsed[id]).Because(id);
            await Assert.That(enCollapsed[id]).EndsWith("\n" + agentDescriptions[id]!).Because(id);
        }

        // German: expanded, then collapsed.
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "de");
        Dictionary<string, string> deExpanded = await _ReadRailTipsAsync();
        _ = await Shells.RunAsync(sample, "ui.menuCollapsed.set", "{\"value\":true}");
        await Assertions.Expect(Page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "true");
        Dictionary<string, string> deCollapsed = await _ReadRailTipsAsync();
        foreach (string id in _Pages)
        {
            _AssertTwoLines(id, deExpanded[id]);
            await Assert.That(deCollapsed[id]).IsEqualTo(deExpanded[id]).Because(id);
            await Assert.That(deExpanded[id]).IsNotEqualTo(enExpanded[id]).Because(id);
        }
    }

    /// <summary>Reads the shown tooltip text for each checked rail entry by hovering it.</summary>
    /// <returns>The tooltip per page id.</returns>
    private async Task<Dictionary<string, string>> _ReadRailTipsAsync()
    {
        Dictionary<string, string> tips = new(StringComparer.Ordinal);
        ILocator tip = Page.Locator("#ni-tip");
        foreach (string id in _Pages)
        {
            await Page.Mouse.MoveAsync(900, 600);
            await Assertions.Expect(tip).ToBeHiddenAsync();
            ILocator entry = Shells.Entry(Page, id);
            await entry.HoverAsync();
            await Assertions.Expect(tip).ToBeVisibleAsync();
            tips[id] = await tip.InnerTextAsync();
        }

        return tips;
    }

    /// <summary>Asserts a tooltip carries a non-empty title line followed by a non-empty description line.</summary>
    /// <param name="id">The page id.</param>
    /// <param name="tip">The tooltip text.</param>
    private static void _AssertTwoLines(string id, string tip)
    {
        string[] lines = tip.Split('\n');
        if (lines.Length < 2 || string.IsNullOrWhiteSpace(lines[0]) || string.IsNullOrWhiteSpace(lines[1]))
        {
            throw new InvalidOperationException(Invariant($"Page {id} expected title\\ndescription, got: '{tip}'."));
        }
    }
}
