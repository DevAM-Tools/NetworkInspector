// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>Every limit of the application scope is a setting on the Settings page with its value, range, default, and
/// an off
/// switch, and switching one off and applying shows <c>off</c>.</summary>
[Category("Slow")] // Slow by design: an in-process sample with a browser.
public sealed class SettingsLimitsTests : JourneyTest
{
    /// <summary>The base limits: 34 keys (the limit register); the settings library adds its own on top.</summary>
    private const int _BaseLimits = 34;

    /// <summary>A value text without white space and commas: the page groups digits with narrow spaces and writes "or
    /// off" without the
    /// comma of the agent form.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The plain text.</returns>
    private static string _Plain(string text) => string.Concat(text.Where(static c => !char.IsWhiteSpace(c) && c
        != ','));

    [Test, Property("Card", "TEST-BASE-LIMITS")]
    public async Task EveryLimitIsListedOnceAndCanBeSwitchedOff()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        using JsonDocument read = JsonDocument.Parse(await Shells.RunAsync(sample, "settings.read", "{\"scope\":\"application\"}"));
        (string Key, string Range, string Default)[] limits = [.. read.RootElement.GetProperty("rows").EnumerateArray()
            .Where(static row => row.GetProperty("limit").ValueKind == JsonValueKind.Object)
            .Select(static row => (row.GetProperty("key").GetString()!, row.GetProperty("limit").GetProperty("range").GetString()!,
                row.GetProperty("limit").GetProperty("default").GetString()!))];
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Expand all" }).ClickAsync();

        // Each limit: one row with its value, range, default, and the off switch.
        List<string> problems = [];
        foreach ((string key, string range, string fallback) in limits)
        {
            ILocator row = SettingsJourneys.Row(Page, key);
            try
            {
                // The groups render again after Expand all: wait for the one row.
                await Assertions.Expect(row).ToHaveCountAsync(1, new() { Timeout = 5_000 });
            }
            catch (PlaywrightException)
            {
                int rows = await row.CountAsync();
                problems.Add(Invariant($"{key}: {rows} rows"));
                continue;
            }

            string shownRange = _Plain(await row.Locator("[data-test=limit-range]").InnerTextAsync());
            string shownDefault = _Plain(await row.Locator("[data-test=limit-default]").InnerTextAsync());
            bool hasValue = await row.Locator("[data-test=limit-value]").CountAsync() == 1;
            bool hasOff = await row.Locator("[role=switch]").CountAsync() == 1;
            if (!hasValue || !hasOff || shownRange != _Plain(range) || shownDefault != _Plain(fallback))
            {
                problems.Add(Invariant($"{key}: value {hasValue}, off {hasOff}, range '{shownRange}' vs '{range}', default '{shownDefault}' vs '{fallback}'"));
            }
        }

        // One limit switched off and applied shows off, on the page and for agents.
        ILocator target = SettingsJourneys.Row(Page, "agent.clientsListed");
        await target.Locator("[role=switch]").ClickAsync();
        await SettingsJourneys.ApplyAsync(Page);
        await Assertions.Expect(target.Locator("[data-test=limit-value]")).ToContainTextAsync("off");
        JsonElement stored = await SettingsJourneys.ReadRowAsync(sample, "application", "agent.clientsListed");

        // Every problem goes to the test output too: an assertion message shortens long texts.
        foreach (string problem in problems)
        {
            Console.WriteLine("LIMITS " + problem);
        }

        await Assert.That(limits.Length).IsGreaterThanOrEqualTo(_BaseLimits);
        await Assert.That(string.Join(" | ", problems)).IsEqualTo(string.Empty);
        await Assert.That(stored.GetProperty("valueText").GetString()).IsEqualTo("off");
    }
}
