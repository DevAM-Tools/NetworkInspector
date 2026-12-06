// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest;

/// <summary>The sample, hosted in the test process, shows one item per extension point of the base.</summary>
/// <remarks>
/// Sync: docs/guides/base-app.md § Extension points and <c>SampleApplication.Configure</c> (one assert per extension
/// point in
/// <see cref="SampleExtensionPointsShowUp"/>).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample with a plugin.
public sealed class SampleExtensionPointsTests : JourneyTest
{
    [Test, Property("Card", "TEST-BASE-PACKAGES")]
    public async Task SampleExtensionPointsShowUp()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // Shell: page Counter with its own top row, the app-menu branch Sample with New counter, the status item.
        await Shells.WaitSettledAsync(sample);
        int counterEntry = await Shells.Entry(Page, "counter").CountAsync();
        await Shells.ExpectShownAsync(Page, "counter");
        int counterTopRow = await Page.Locator("[data-test=top-row] [data-test=page-top] [data-tool=counter-add-tool]").CountAsync();
        await Shells.AppMenuButton(Page).ClickAsync();
        await Shells.AppMenuNode(Page, "app/sample").ClickAsync();
        string sampleBranch = (await Shells.AppMenuNode(Page, "app/sample").Locator(".ni-menu-item-label").InnerTextAsync()).Trim();
        string newCounter = (await Shells.AppMenuNode(Page, "app/sample/new counter").InnerTextAsync()).Trim();
        await Page.Keyboard.PressAsync("Escape");
        int status = await Page.Locator(".ni-status-item[data-status='sample.counter']").CountAsync();

        // Commands, settings and the scope kind, page popup, widget popup, widget, plugin kind, close line.
        string commands = await sample.Http.GetStringAsync(new Uri("api/commands", UriKind.Relative));
        string scoped = await Shells.RunAsync(sample, "settings.read", "{\"scope\":\"counter:1\",\"key\":\"sample.counter.step\"}");
        string application = await Shells.RunAsync(sample, "settings.read", "{\"scope\":\"application\",\"key\":\"sample.greeting\"}");
        string opened = await Shells.RunAsync(sample, "ui.popup.open", "{\"type\":\"sample.counterStart\",\"parameters\":{\"value\":0}}");
        using (JsonDocument popup = JsonDocument.Parse(opened))
        {
            _ = await Shells.RunAsync(sample, "ui.popup.cancel", Invariant($"{{\"id\":{popup.RootElement.GetProperty("id").GetInt64()}}}"));
        }

        // A widget popup: the counter widget's rename popup covers counter A's frame on the dashboard.
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"dashboard\"}");
        await Shells.ExpectShownAsync(Page, "dashboard");
        string widgetOpened = await Shells.RunAsync(sample, "ui.popup.open", "{\"type\":\"sample.widgetRename\",\"parameters\":{\"name\":\"Counter\"},\"widget\":1}");
        ILocator widgetPopup = Page.Locator(".ni-widget[data-widget-id='1'] .ni-widget-popups [data-test=rename-popup]");
        await widgetPopup.WaitForAsync();
        int widgetPopups = await widgetPopup.CountAsync();
        using (JsonDocument popup = JsonDocument.Parse(widgetOpened))
        {
            _ = await Shells.RunAsync(sample, "ui.popup.cancel", Invariant($"{{\"id\":{popup.RootElement.GetProperty("id").GetInt64()}}}"));
        }

        string dashboard = await Shells.RunAsync(sample, "dashboard.read");
        string pluginRows = await Shells.RunAsync(sample, "plugins.list", "{\"pageSize\":100}");
        using JsonDocument impact = await sample.PostCommandAsync("app.exit", "{}", "dryRun=true");
        string impactText = impact.RootElement.GetRawText();

        // Welcome and About content; texts: German on the Counter page.
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"welcome\"}");
        await Shells.ExpectShownAsync(Page, "welcome");
        await Page.Locator("[data-test=sample-welcome]").WaitForAsync();
        int welcome = await Page.Locator("[data-test=sample-welcome]").CountAsync();
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"about\"}");
        await Shells.ExpectShownAsync(Page, "about");
        await Page.Locator("[data-test=sample-about]").WaitForAsync();
        int about = await Page.Locator("[data-test=sample-about]").CountAsync();
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"counter\"}");
        await Assertions.Expect(Shells.Entry(Page, "counter")).ToContainTextAsync("Zähler");

        // The target kind counter: its instance counter:2 exists, so ending it answers ok (an unknown one answers
        // NotFound).
        string ended = await Shells.RunAsync(sample, "sample.instance.end", "{\"instance\":\"2\"}");

        await Assert.That(counterEntry).IsEqualTo(1);
        await Assert.That(counterTopRow).IsEqualTo(1);
        await Assert.That(sampleBranch).IsEqualTo("Sample");
        await Assert.That(newCounter).IsEqualTo("New counter");
        await Assert.That(status).IsEqualTo(1);
        await Assert.That(commands).Contains("sample.counter.add");
        await Assert.That(ended).IsNotEqualTo("null");
        await Assert.That(scoped).Contains("sample.counter.step");
        await Assert.That(application).Contains("sample.greeting");
        await Assert.That(widgetPopups).IsEqualTo(1);
        await Assert.That(dashboard).Contains("sample.counter");
        await Assert.That(pluginRows).Contains("\"sample\"");
        await Assert.That(pluginRows).Contains("\"sample.plugin\"");
        await Assert.That(impactText).Matches(new Regex("The counter value [0-9]+ is not kept"));
        await Assert.That(welcome).IsEqualTo(1);
        await Assert.That(about).IsEqualTo(1);
    }
}
