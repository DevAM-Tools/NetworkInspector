// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>Shared steps of the Settings journeys: open a tab, search, read and edit a row, apply, and read over
/// REST.</summary>
/// <remarks>Stateless; thread-safe. Sync: the class names and data-* hooks of <c>Components/Pages/Settings</c> and of
/// <c>SettingEditor</c>.</remarks>
internal static class SettingsJourneys
{
    /// <summary>Opens the Settings page on a tab with a search.</summary>
    /// <param name="page">The page.</param>
    /// <param name="sample">The sample.</param>
    /// <param name="tab">The scope text, for example <c>profile</c>.</param>
    /// <param name="search">The search, or null.</param>
    /// <returns>A task.</returns>
    internal static async Task OpenAsync(IPage page, ISampleRun sample, string tab = "application", string? search = null)
    {
        // The search travels in the address: a deep link may build the page view again after the first interactive
        // render.
        string query = search is null
            ? Invariant($"settings?tab={tab}")
            : Invariant($"settings?tab={tab}&search={Uri.EscapeDataString(search)}");
        await JourneyTest.OpenInteractiveAsync(page, new Uri(sample.Root, query).AbsoluteUri);
        await Assertions.Expect(page.Locator(Invariant($".ni-tab[data-scope='{tab}']"))).ToHaveAttributeAsync("aria-selected", "true");
        if (search is not null)
        {
            await Assertions.Expect(page.Locator("[data-test=settings-search]")).ToHaveValueAsync(search);
            await page.Locator(".ni-settings-row").First.WaitForAsync();
        }
    }

    /// <summary>Types a search; the matching groups open.</summary>
    /// <param name="page">The page.</param>
    /// <param name="text">The text.</param>
    /// <returns>A task.</returns>
    internal static async Task SearchAsync(IPage page, string text)
    {
        await page.Locator("[data-test=settings-search]").FillAsync(text);
        await page.Locator(".ni-settings-row").First.WaitForAsync();
    }

    /// <summary>The row of a key.</summary>
    /// <param name="page">The page.</param>
    /// <param name="key">The key.</param>
    /// <returns>The locator.</returns>
    internal static ILocator Row(IPage page, string key) => page.Locator(Invariant($".ni-settings-row[data-key='{key}']"));

    /// <summary>The text input of a row's editor.</summary>
    /// <param name="page">The page.</param>
    /// <param name="key">The key.</param>
    /// <returns>The locator.</returns>
    internal static ILocator Input(IPage page, string key) => Row(page, key).Locator(".ni-field input.ni-input").First;

    /// <summary>Types a text into a row's text editor and commits it (change on Tab).</summary>
    /// <param name="page">The page.</param>
    /// <param name="key">The key.</param>
    /// <param name="text">The text.</param>
    /// <returns>A task.</returns>
    internal static async Task TypeAsync(IPage page, string key, string text)
    {
        ILocator input = Input(page, key);
        await input.FillAsync(text);
        await input.PressAsync("Tab");
    }

    /// <summary>The Apply bar's count text.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The locator.</returns>
    internal static ILocator EditedInTab(IPage page) => page.Locator("[data-test=edited-in-tab]");

    /// <summary>Clicks Apply and waits until nothing is edited in the tab.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    internal static async Task ApplyAsync(IPage page)
    {
        await page.Locator("[data-test=apply]").ClickAsync();
        await Assertions.Expect(EditedInTab(page)).ToHaveTextAsync("0 edited in this tab");
    }

    /// <summary>Opens a tab.</summary>
    /// <param name="page">The page.</param>
    /// <param name="tab">The scope text.</param>
    /// <returns>A task.</returns>
    internal static async Task TabAsync(IPage page, string tab)
    {
        ILocator button = page.Locator(Invariant($".ni-tab[data-scope='{tab}']"));
        await button.ClickAsync();
        await Assertions.Expect(button).ToHaveAttributeAsync("aria-selected", "true");
    }

    /// <summary>Reads one row over REST (<c>settings.read</c>).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <returns>The row as JSON.</returns>
    internal static async Task<JsonElement> ReadRowAsync(ISampleRun sample, string scope, string key)
    {
        string result = await Shells.RunAsync(sample, "settings.read", Invariant($"{{\"scope\":\"{scope}\",\"key\":\"{key}\"}}"));
        using JsonDocument document = JsonDocument.Parse(result);
        return document.RootElement.GetProperty("rows")[0].Clone();
    }

    /// <summary>Sets and applies one value over REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value text.</param>
    /// <returns>A task.</returns>
    internal static async Task SetAndApplyAsync(ISampleRun sample, string scope, string key, string value)
    {
        _ = await Shells.RunAsync(sample, "settings.set", JsonSerializer.Serialize(new { scope, key, value }));
        _ = await Shells.RunAsync(sample, "settings.apply", JsonSerializer.Serialize(new { scope }));
    }
}
