// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>Search, edit, counts, and Apply on the shown tab.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class SettingsPageTests : JourneyTest
{
    [Test, Property("Card", "TEST-SETTINGS-PAGE")]
    public async Task SearchEditCountApply()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "profile", "theme");
        ILocator row = SettingsJourneys.Row(Page, "ui.theme");
        ILocator group = Page.Locator(".ni-settings-group", new() { Has = row });
        string? expanded = await group.Locator(".ni-settings-group-head").GetAttributeAsync("aria-expanded");
        string name = await row.Locator(".ni-field-label").InnerTextAsync();
        string description = await row.Locator(".ni-field-description").InnerTextAsync();
        string key = await row.Locator(".ni-settings-key").InnerTextAsync();
        bool restore = await row.Locator("button[aria-label='Restore default']").IsVisibleAsync();

        _ = await row.Locator("select").SelectOptionAsync("light");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("1 edited in this tab");
        string? groupEdited = await group.Locator("[data-edited]").GetAttributeAsync("data-edited");
        await SettingsJourneys.ApplyAsync(Page);
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "light");
        int groupChips = await group.Locator("[data-edited]").CountAsync();

        await Assert.That(expanded).IsEqualTo("true");
        await Assert.That(name.Length).IsGreaterThan(0);
        await Assert.That(description.Length).IsGreaterThan(0);
        await Assert.That(key).Contains("ui.theme");
        await Assert.That(restore).IsTrue();
        await Assert.That(groupEdited).IsEqualTo("1");
        await Assert.That(groupChips).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-SETTINGS-PAGE-TAB-APPLY")]
    public async Task ApplyActsOnShownTabOnly()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "greeting");
        await SettingsJourneys.TypeAsync(Page, "sample.greeting", "Hi");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("1 edited in this tab");

        await SettingsJourneys.TabAsync(Page, "profile");
        await SettingsJourneys.SearchAsync(Page, "scale");
        _ = await SettingsJourneys.Row(Page, "ui.scale").Locator("select").SelectOptionAsync("120 %");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("1 edited in this tab");
        await SettingsJourneys.ApplyAsync(Page);
        JsonElement scale = await SettingsJourneys.ReadRowAsync(sample, "profile", "ui.scale");

        await SettingsJourneys.TabAsync(Page, "application");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("1 edited in this tab");
        await SettingsJourneys.SearchAsync(Page, "greeting");
        string? greetingState = await SettingsJourneys.Row(Page, "sample.greeting").Locator("[data-test=state-chip]").TextContentAsync();
        await Page.Locator("[data-test=discard]").ClickAsync();
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("0 edited in this tab");
        JsonElement greeting = await SettingsJourneys.ReadRowAsync(sample, "application", "sample.greeting");

        await Assert.That(scale.GetProperty("valueText").GetString()).IsEqualTo("120 %");
        await Assert.That(greetingState).IsEqualTo("edited");
        await Assert.That(greeting.GetProperty("valueText").GetString()).IsEqualTo("Hello");
        await Assert.That(greeting.GetProperty("pendingText").ValueKind).IsEqualTo(JsonValueKind.Null);
    }
}

/// <summary>Pending values are shared by every window and agent; a refused text stays in one editor.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class PendingTests : JourneyTest
{
    [Test, Property("Card", "TEST-SETTINGS-PENDING")]
    public async Task PendingSharedAndAgentApplyReachesBoth()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "greeting");
        IPage other = await Context.NewPageAsync();
        await SettingsJourneys.OpenAsync(other, sample, "application", "greeting");

        await SettingsJourneys.TypeAsync(Page, "sample.greeting", "Hi");
        await Assertions.Expect(SettingsJourneys.Row(other, "sample.greeting").Locator("[data-test=state-chip]")).ToHaveTextAsync("edited");
        await Assertions.Expect(SettingsJourneys.Input(other, "sample.greeting")).ToHaveValueAsync("Hi");
        string applied = await Shells.RunAsync(sample, "settings.apply", "{\"scope\":\"application\"}");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("0 edited in this tab");
        await Assertions.Expect(SettingsJourneys.EditedInTab(other)).ToHaveTextAsync("0 edited in this tab");
        await Assertions.Expect(SettingsJourneys.Input(Page, "sample.greeting")).ToHaveValueAsync("Hi");
        await Assertions.Expect(SettingsJourneys.Input(other, "sample.greeting")).ToHaveValueAsync("Hi");

        await Assert.That(applied).Contains("\"applied\":[\"sample.greeting\"]");
    }

    [Test, Property("Card", "TEST-SETTINGS-PENDING-INVALID")]
    public async Task InvalidTextStaysInOneEditor()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "startValue");
        IPage other = await Context.NewPageAsync();
        await SettingsJourneys.OpenAsync(other, sample, "application", "startValue");

        await SettingsJourneys.TypeAsync(Page, "sample.counter.startValue", "abc");
        await Assertions.Expect(SettingsJourneys.Row(Page, "sample.counter.startValue").Locator(".ni-problem")).ToBeVisibleAsync();
        string edited = await SettingsJourneys.EditedInTab(Page).InnerTextAsync();
        int otherChips = await SettingsJourneys.Row(other, "sample.counter.startValue").Locator("[data-test=state-chip]").CountAsync();
        string otherValue = await SettingsJourneys.Input(other, "sample.counter.startValue").InputValueAsync();
        JsonElement row = await SettingsJourneys.ReadRowAsync(sample, "application", "sample.counter.startValue");

        await SettingsJourneys.TypeAsync(Page, "sample.counter.startValue", "120");
        await Assertions.Expect(SettingsJourneys.Row(Page, "sample.counter.startValue").Locator("[data-test=state-chip]")).ToHaveTextAsync("edited");
        await Assertions.Expect(SettingsJourneys.Row(other, "sample.counter.startValue").Locator("[data-test=state-chip]")).ToHaveTextAsync("edited");

        await Assert.That(edited).IsEqualTo("0 edited in this tab");
        await Assert.That(otherChips).IsEqualTo(0);
        await Assert.That(otherValue).IsEqualTo("0");
        await Assert.That(row.GetProperty("pendingText").ValueKind).IsEqualTo(JsonValueKind.Null);
    }
}

/// <summary>One editor per type, and the ordered path list with the file browser.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class EditorsTests : JourneyTest
{
    [Test, Property("Card", "TEST-SETTINGS-EDITORS")]
    public async Task EditorPerTypeAndPathListOrder()
    {
        string folderA = TestRunTemp.CreateFolder("ni-paths-a-").FullName;
        string folderB = TestRunTemp.CreateFolder("ni-paths-b-").FullName;
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "profile", "ui.");
        string? menu = await SettingsJourneys.Row(Page, "ui.menuCollapsed").Locator("[role=switch]").GetAttributeAsync("aria-checked");
        string[] choices = [.. await SettingsJourneys.Row(Page, "ui.theme").Locator("select option").AllInnerTextsAsync()];
        string[] scales = [.. await SettingsJourneys.Row(Page, "ui.scale").Locator("select option").AllInnerTextsAsync()];

        // sample.greeting on the Application tab is a text input.
        await SettingsJourneys.TabAsync(Page, "application");
        await SettingsJourneys.SearchAsync(Page, "greeting");
        string? textType = await SettingsJourneys.Input(Page, "sample.greeting").GetAttributeAsync("type");

        // plugins.paths: folder A through the file browser, folder B typed, A again refused.
        await SettingsJourneys.SearchAsync(Page, "plugins.paths");
        ILocator paths = SettingsJourneys.Row(Page, "plugins.paths");
        await paths.Locator("button", new() { HasText = "Folder…" }).ClickAsync();
        ILocator browser = Page.Locator("[data-test=file-browser]");
        await browser.Locator("[data-test=file-path]").FillAsync(folderA);
        await browser.Locator("[data-test=file-path]").PressAsync("Tab");
        await browser.Locator("[data-test=file-choose]").ClickAsync();
        await Assertions.Expect(paths.Locator(".ni-list-editor-row")).ToHaveCountAsync(1);
        // The shell lifts inert from the page area with its next coalesced refresh (at most 100 ms) after the page
        // popup closed.
        _ = await Page.WaitForFunctionAsync("() => !document.querySelector('.ni-page-area').inert");
        await paths.Locator(".ni-list-editor-add input").FillAsync(folderB);
        await paths.Locator(".ni-list-editor-add input").PressAsync("Enter");
        await Assertions.Expect(paths.Locator(".ni-list-editor-row")).ToHaveCountAsync(2);
        await paths.Locator(".ni-list-editor-add input").FillAsync(folderA);
        await paths.Locator(".ni-list-editor-add button", new() { HasText = "Add" }).ClickAsync();
        await Assertions.Expect(paths.Locator(".ni-problem")).ToBeVisibleAsync();
        int entries = await paths.Locator(".ni-list-editor-row").CountAsync();
        await SettingsJourneys.ApplyAsync(Page);
        JsonElement row = await SettingsJourneys.ReadRowAsync(sample, "application", "plugins.paths");

        await Assert.That(menu).IsEqualTo("true"); // The rail starts collapsed: the switch shows the default on.
        await Assert.That(choices).IsEquivalentTo(["Dark", "Light"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(scales).IsEquivalentTo(
            ["90 %", "100 %", "110 %", "120 %", "130 %", "140 %", "150 %", "160 %", "170 %", "180 %", "190 %", "200 %"],
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(textType).IsEqualTo("text");
        await Assert.That(entries).IsEqualTo(2);
        await Assert.That(row.GetProperty("valueText").GetString()).IsEqualTo(JsonSerializer.Serialize(new[] { folderA,
            folderB }));
    }
}

/// <summary>A limit row shows its facts, its off switch, and the off effect.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class LimitRowTests : JourneyTest
{
    [Test, Property("Card", "TEST-SETTINGS-LIMIT-ROW")]
    public async Task MessagesEntriesFactsAndOffWarning()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "messages.entries");
        ILocator row = SettingsJourneys.Row(Page, "messages.entries");
        string value = await row.Locator("[data-test=limit-value]").InnerTextAsync();
        string range = await row.Locator("[data-test=limit-range]").InnerTextAsync();
        string defaultText = await row.Locator("[data-test=limit-default]").InnerTextAsync();
        string scope = await row.Locator("[data-test=limit-scope]").InnerTextAsync();
        string effect = await row.Locator("[data-test=limit-off-effect]").InnerTextAsync();
        int help = await row.Locator("[data-test=limit-help] li").CountAsync();

        await row.Locator(".ni-field [role=switch]").ClickAsync();
        await Assertions.Expect(row.Locator("[data-test=limit-off-effect]")).ToHaveClassAsync("ni-warning");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("1 edited in this tab");

        await Assert.That(value).IsEqualTo("10 000 entries");
        await Assert.That(range).Contains("10 000 000");
        await Assert.That(defaultText).Contains("10 000");
        await Assert.That(scope).IsEqualTo("application");
        await Assert.That(effect.Length).IsGreaterThan(0);
        await Assert.That(help).IsGreaterThanOrEqualTo(3);
    }
}

/// <summary>Instance tabs follow the instance lifetime.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ScopeTabsTests : JourneyTest
{
    [Test, Property("Card", "TEST-SETTINGS-SCOPES")]
    public async Task InstanceTabFollowsInstanceLifetime()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample);
        IReadOnlyList<string> before = await _TabsAsync(Page);

        _ = await Shells.RunAsync(sample, "sample.instance.end", "{\"instance\":\"2\"}");
        await Assertions.Expect(Page.Locator(".ni-tab[data-scope='counter:2']")).ToHaveCountAsync(0);
        IReadOnlyList<string> after = await _TabsAsync(Page);

        await Assert.That(before).IsEquivalentTo(["profile", "application", "counter:1", "counter:2"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(after).IsEquivalentTo(["profile", "application", "counter:1"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>The scope texts of the tabs.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The scopes.</returns>
    private static Task<string[]> _TabsAsync(IPage page) =>
        page.EvaluateAsync<string[]>("() => [...document.querySelectorAll('.ni-tab')].map((tab) => tab.dataset.scope)");
}

/// <summary>A second declaration of a key fails its plugin naming both owners; plugin settings sit in the plugin's
/// group.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample with test plugins.
public sealed class DeclaredSettingsTests : JourneyTest
{
    [Test, Property("Card", "TEST-SETTINGS-DECLARED")]
    public async Task DuplicateKeyFailsPluginWithBothOwners()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("DuplicateGreeting", "SamplePlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "greeting");
        ILocator row = SettingsJourneys.Row(Page, "sample.greeting");
        string name = await row.Locator(".ni-field-label").InnerTextAsync();
        string description = await row.Locator(".ni-field-description").InnerTextAsync();
        string key = await row.Locator(".ni-settings-key").InnerTextAsync();
        string pluginGroup = await Page.Locator(".ni-settings-group[data-group^='plugin:'] .ni-settings-group-title").InnerTextAsync();
        string list = await Shells.RunAsync(sample, "plugins.list", "{\"pageSize\":100}");
        using JsonDocument rows = JsonDocument.Parse(list);
        JsonElement duplicate = rows.RootElement.GetProperty("entries").EnumerateArray()
            .Single(static entry => entry.GetProperty("name").GetString() == "testplugins.duplicategreeting");

        // The Plugins page shows the test plugin failed with the reason naming both owners.
        await Page.SetViewportSizeAsync(2560, 1440);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "plugins").AbsoluteUri);
        ILocator failedRow = Page.Locator(".ni-list-row", new() { HasText = "Duplicate Greeting Plugin" });
        await Assertions.Expect(failedRow.Locator(".ni-entry-state")).ToHaveTextAsync("failed");
        string shown = await failedRow.InnerTextAsync();
        await Page.SetViewportSizeAsync(1280, 900);

        await Assert.That(name).IsEqualTo("Greeting");
        await Assert.That(description).IsEqualTo("The greeting the sample shows.");
        await Assert.That(key).Contains("sample.greeting");
        await Assert.That(pluginGroup).IsEqualTo("Sample plugin");
        await Assert.That(duplicate.GetProperty("state").GetString()).IsEqualTo("failed").Because(duplicate.GetRawText());
        await Assert.That(duplicate.GetProperty("reason").GetString()).Contains("Sample Application");
        await Assert.That(duplicate.GetProperty("reason").GetString()).Contains("Duplicate Greeting Plugin");
        await Assert.That(shown).Contains("Sample Application");
    }
}

/// <summary>A run override is marked and never stored.</summary>
[Category("Slow")] // Slow by design: a browser and two in-process samples on one settings folder.
public sealed class RunOverrideTests : JourneyTest
{
    [Test, Property("Card", "TEST-SETTINGS-RUN-OVERRIDE")]
    public async Task SetForThisRunNotStored()
    {
        // One settings folder for both runs (the test owns it): the first run must not delete it.
        string folder = TestRunTemp.CreateFolder("ni-override-").FullName;
        string? chip;
        string runValue;
        string fontSize;
        await using (UiSample sample = await UiSample.StartInAsync(folder, "--set", "ui.scale=120"))
        {
            await sample.AcceptLicensesAsync();
            await Page.SetViewportSizeAsync(1280, 900);
            await SettingsJourneys.OpenAsync(Page, sample, "profile", "scale");
            chip = await SettingsJourneys.Row(Page, "ui.scale").Locator("[data-test=state-chip]").TextContentAsync();
            runValue = await SettingsJourneys.Row(Page, "ui.scale").Locator("select").InputValueAsync();
            fontSize = await Page.EvaluateAsync<string>("() => document.documentElement.style.fontSize");
        }

        bool stored120 = Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories)
            .Any(static file => File.ReadAllText(file).Contains("\"ui.scale\"", StringComparison.Ordinal)
                && File.ReadAllText(file).Contains("120", StringComparison.Ordinal));
        string afterValue;
        int afterChips;
        await using (UiSample again = await UiSample.StartInAsync(folder))
        {
            await again.AcceptLicensesAsync();
            await SettingsJourneys.OpenAsync(Page, again, "profile", "scale");
            afterValue = await SettingsJourneys.Row(Page, "ui.scale").Locator("select").InputValueAsync();
            afterChips = await SettingsJourneys.Row(Page, "ui.scale").Locator("[data-test=state-chip]").CountAsync();
        }

        await Assert.That(chip).IsEqualTo("set for this run");
        await Assert.That(runValue).IsEqualTo("120 %");
        await Assert.That(fontSize).IsEqualTo("120%");
        await Assert.That(stored120).IsFalse();
        await Assert.That(afterValue).IsEqualTo("100 %");
        await Assert.That(afterChips).IsEqualTo(0);
        Directory.Delete(folder, recursive: true);
    }
}
