// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>UI tests for declared placeholders on Settings rows, plugin settings, option forms, and narrow
/// viewports.</summary>
/// <remarks>Host effect: Contained (headless Edge, temporary settings folder).</remarks>
[Category("Slow")]
public sealed class PlaceholderUiTests : JourneyTest
{
    [Test, Property("Card", "TEST-SETTINGS-PLACEHOLDER-SHOWN")]
    public async Task PlaceholdersShowWhenEmptyHideWhenTypedNeverPersistAndFitAt320Px()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);

        // 1. sample.greeting: clearing reveals placeholder while label and description remain intact; typing hides it;
        // applying empty value saves empty string (never the placeholder).
        await SettingsJourneys.OpenAsync(Page, sample, "application", "sample.greeting");
        ILocator greetingRow = SettingsJourneys.Row(Page, "sample.greeting");
        ILocator greetingInput = greetingRow.Locator("input.ni-input");
        await Assertions.Expect(greetingRow.Locator("label.ni-field-label")).ToHaveTextAsync("Greeting");
        await Assertions.Expect(greetingInput).ToHaveAttributeAsync("placeholder", "e.g. Hello, world");
        string? describedBy = await greetingInput.GetAttributeAsync("aria-describedby");
        await Assert.That(describedBy).IsNotNull();

        await greetingInput.FillAsync(string.Empty);
        await greetingInput.PressAsync("Tab");
        await Assertions.Expect(greetingInput).ToHaveValueAsync(string.Empty);
        await Assertions.Expect(greetingInput).ToHaveAttributeAsync("placeholder", "e.g. Hello, world");

        ILocator applyButton = Page.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true });
        await applyButton.ClickAsync();
        await Assertions.Expect(applyButton).ToHaveAttributeAsync("aria-disabled", "true");
        string savedJson = File.ReadAllText(Path.Combine(sample.SettingsPath, "application", "sample.json"));
        await Assert.That(savedJson).DoesNotContain("e.g. Hello, world");

        await greetingInput.FillAsync("Hi");
        await greetingInput.PressAsync("Tab");
        await Assertions.Expect(greetingInput).ToHaveValueAsync("Hi");

        // 2. Plugin setting (sampleplugin.greeting) and list setting (plugins.paths) show their declared placeholders.
        await SettingsJourneys.OpenAsync(Page, sample, "application", "sampleplugin.greeting");
        await Assertions.Expect(SettingsJourneys.Row(Page, "sampleplugin.greeting").Locator("input.ni-input"))
            .ToHaveAttributeAsync("placeholder", "e.g. Hello from the plugin");

        await SettingsJourneys.OpenAsync(Page, sample, "application", "plugins.paths");
        string? pluginsPlaceholder = await SettingsJourneys.Row(Page, "plugins.paths")
            .Locator("input.ni-input").GetAttributeAsync("placeholder");
        await Assert.That(pluginsPlaceholder).IsNotNull();
        await Assert.That(pluginsPlaceholder!).Contains("e.g.");

        // 3. New counter option form shows placeholders on its text inputs.
        await Shells.PickAppMenuAsync(Page, "app/sample", "app/sample/new counter");
        ILocator form = Page.Locator(".ni-option-form");
        await Assertions.Expect(form).ToBeVisibleAsync();
        await Assertions.Expect(form.Locator("[data-setting='sample.counter.name'] input.ni-input"))
            .ToHaveAttributeAsync("placeholder", "e.g. Front door");
        await Assertions.Expect(form.Locator("[data-setting='sample.counter.startValue'] input.ni-input"))
            .ToHaveAttributeAsync("placeholder", "e.g. 0");
        await Page.Locator(".ni-popup", new() { Has = form })
            .GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();

        // 4. 320 px width has no horizontal overflow on Settings with placeholders.
        await Page.SetViewportSizeAsync(320, 700);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "sample.greeting");
        bool overflows = await Page.EvaluateAsync<bool>(
            "() => document.documentElement.scrollWidth > document.documentElement.clientWidth");
        await Assert.That(overflows).IsFalse();
    }

    [Test, Property("Card", "TEST-SETTINGS-PLACEHOLDER-BASE")]
    public async Task EveryBaseAndSampleNonLimitTextInputSettingHasAPlaceholder()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample);

        // Walk every Settings scope tab (Profile, Application, counter instances).
        ILocator tabs = Page.Locator(".ni-tabs .ni-tab");
        int tabCount = await tabs.CountAsync();
        await Assert.That(tabCount).IsGreaterThanOrEqualTo(3);

        List<string> missing = [];
        for (int t = 0; t < tabCount; t++)
        {
            await tabs.Nth(t).ClickAsync();
            await Assertions.Expect(tabs.Nth(t)).ToHaveAttributeAsync("aria-selected", "true");

            // Expand every group in this tab.
            ILocator heads = Page.Locator(".ni-settings-group-head");
            int groupCount = await heads.CountAsync();
            for (int g = 0; g < groupCount; g++)
            {
                string? expanded = await heads.Nth(g).GetAttributeAsync("aria-expanded");
                if (!string.Equals(expanded, "true", StringComparison.Ordinal))
                {
                    await heads.Nth(g).ClickAsync();
                    await Assertions.Expect(heads.Nth(g)).ToHaveAttributeAsync("aria-expanded", "true");
                }
            }

            ILocator rows = Page.Locator(".ni-settings-row[data-key]");
            int rowCount = await rows.CountAsync();
            for (int r = 0; r < rowCount; r++)
            {
                ILocator row = rows.Nth(r);
                // Limits are exempt from placeholders.
                if (await row.Locator(".ni-limit-facts").CountAsync() > 0)
                {
                    continue;
                }

                ILocator textInputs = row.Locator("input.ni-input[type='text']");
                if (await textInputs.CountAsync() == 0)
                {
                    continue;
                }

                string key = await row.GetAttributeAsync("data-key") ?? "(unknown)";
                string? placeholder = await textInputs.First.GetAttributeAsync("placeholder");
                if (string.IsNullOrWhiteSpace(placeholder))
                {
                    missing.Add(key);
                }
            }
        }

        // Also check the New counter option form.
        await Shells.PickAppMenuAsync(Page, "app/sample", "app/sample/new counter");
        ILocator form = Page.Locator(".ni-option-form");
        await Assertions.Expect(form).ToBeVisibleAsync();
        ILocator formFields = form.Locator("[data-setting]");
        int formCount = await formFields.CountAsync();
        for (int f = 0; f < formCount; f++)
        {
            ILocator field = formFields.Nth(f);
            ILocator textInputs = field.Locator("input.ni-input[type='text']");
            if (await textInputs.CountAsync() == 0)
            {
                continue;
            }

            string key = await field.GetAttributeAsync("data-setting") ?? "(unknown)";
            string? placeholder = await textInputs.First.GetAttributeAsync("placeholder");
            if (string.IsNullOrWhiteSpace(placeholder))
            {
                missing.Add(key);
            }
        }

        await Assert.That(missing).IsEmpty();
    }
}
