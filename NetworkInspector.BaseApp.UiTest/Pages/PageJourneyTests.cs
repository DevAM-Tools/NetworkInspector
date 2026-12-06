// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The page contract: the application's start page, a hidden base page, and the page row of
/// <c>ui.pages</c>.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class PageContractTests : JourneyTest
{
    [Test, Property("Card", "TEST-PAGE-CONTRACT")]
    public async Task StartPageHiddenPageAndPageRow()
    {
        await using UiSample sample = await UiSample.StartAsync(static builder => builder.Pages.Hide("commands"));
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter", 15_000);
        int commandsEntry = await Shells.Entry(Page, "commands").CountAsync();
        using JsonDocument pages = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.pages"));
        JsonElement[] rows = [.. pages.RootElement.GetProperty("pages").EnumerateArray()];
        JsonElement counter = rows.Single(static row => row.GetProperty("id").GetString() == "counter");

        await Assert.That(commandsEntry).IsEqualTo(0);
        await Assert.That(rows.Any(static row => row.GetProperty("id").GetString() == "commands")).IsFalse();
        await Assert.That(pages.RootElement.GetProperty("startPage").GetString()).IsEqualTo("counter");
        await Assert.That(counter.GetProperty("title").GetString()).IsEqualTo("Counter");
        await Assert.That(counter.GetProperty("icon").GetString()).IsEqualTo("sample.flask");
        await Assert.That(counter.GetProperty("place").GetString()).IsEqualTo("application");
        await Assert.That(counter.GetProperty("parameters").EnumerateArray().Select(static name => name.GetString() ?? string
            .Empty)).IsEquivalentTo(["instance"]);
    }
}

/// <summary>A page removed while open: every window goes to the start page with a notice; menus and page lists
/// follow.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class PageDynamicTests : JourneyTest
{
    [Test, Property("Card", "TEST-PAGE-DYNAMIC")]
    public async Task RemovedOpenPageFallsBackWithNotice()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        _ = await Shells.RunAsync(sample, "sample.page.add", "{\"id\":\"counter-2\",\"title\":\"Counter 2\"}");
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"counter-2\"}");
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter-2");
        await Shells.ExpectShownAsync(other, "counter-2");

        _ = await Shells.RunAsync(sample, "sample.page.remove", "{\"id\":\"counter-2\"}");
        await Shells.ExpectShownAsync(Page, "counter");
        await Shells.ExpectShownAsync(other, "counter");
        await Assertions.Expect(Page.Locator(".ni-notice", new() { HasText = "Page Counter 2 was removed" })).ToBeVisibleAsync();
        await Assertions.Expect(other.Locator(".ni-notice", new() { HasText = "Page Counter 2 was removed" })).ToBeVisibleAsync();
        await Assertions.Expect(Shells.Entry(Page, "counter-2")).ToHaveCountAsync(0);
        await Assertions.Expect(Shells.Entry(other, "counter-2")).ToHaveCountAsync(0);
        string listed = await Shells.RunAsync(sample, "ui.pages");

        // Added again, its deep link opens it in a new context.
        _ = await Shells.RunAsync(sample, "sample.page.add", "{\"id\":\"counter-2\",\"title\":\"Counter 2\"}");
        IBrowserContext fresh = await Browser.NewContextAsync();
        IPage deep = await fresh.NewPageAsync();
        await OpenInteractiveAsync(deep, new Uri(sample.Root, "counter-2").AbsoluteUri);
        await Shells.ExpectShownAsync(deep, "counter-2");
        await fresh.CloseAsync();

        await Assert.That(listed).DoesNotContain("\"id\":\"counter-2\"");
    }
}

/// <summary>Navigation by an agent reaches every window; unknown pages list the ids; deep links and middle clicks
/// work.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class PageNavigateTests : JourneyTest
{
    [Test, Property("Card", "TEST-PAGE-NAVIGATE")]
    public async Task AgentNavigateDeepLinkAndMiddleClick()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);

        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"counter\",\"parameters\":{\"instance\":2}}");
        await Assertions.Expect(Page.Locator(".counter-title")).ToHaveTextAsync("Counter 2");
        await Assertions.Expect(other.Locator(".counter-title")).ToHaveTextAsync("Counter 2");
        await Page.WaitForURLAsync("**/counter?instance=2", AddressOnly);
        using JsonDocument nope = await sample.PostCommandAsync("ui.navigate", "{\"page\":\"nope\"}");

        IBrowserContext fresh = await Browser.NewContextAsync();
        IPage deep = await fresh.NewPageAsync();
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"welcome\"}");
        await OpenInteractiveAsync(deep, new Uri(sample.Root, "counter?instance=2").AbsoluteUri);
        await Assertions.Expect(deep.Locator(".counter-title")).ToHaveTextAsync("Counter 2");
        await fresh.CloseAsync();

        IPage tab = await Context.RunAndWaitForPageAsync(() => Shells.Entry(Page, "messages").ClickAsync(new() { Button =
            MouseButton.Middle }));
        await tab.WaitForURLAsync("**/messages");

        JsonElement error = nope.RootElement.GetProperty("error");
        await Assert.That(nope.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
        await Assert.That(error.GetProperty("code").GetString()).IsEqualTo("InvalidParameters");
        await Assert.That(error.GetProperty("parameter").GetString()).IsEqualTo("page");
        await Assert.That(error.GetProperty("message").GetString()).Contains("counter, ");
    }
}

/// <summary>A page that throws shows the fault card; Try again renders it; the shell keeps working.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample with test plugins.
public sealed class PageFaultTests : JourneyTest
{
    [Test, Property("Card", "TEST-PAGE-FAULT")]
    public async Task FaultCardThenTryAgainRenders()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        await Shells.Entry(Page, "fault-once").ClickAsync();
        ILocator card = Page.Locator("[data-test=page-fault]");
        await Assertions.Expect(card).ToBeVisibleAsync();
        string reason = await card.InnerTextAsync();
        await ShotAsync(Page, "shell-1280-page-fault");
        await Shells.OpenFromRailAsync(Page, "about");
        await Shells.ExpectShownAsync(Page, "about");
        await Shells.Entry(Page, "fault-once").ClickAsync();
        await Shells.ExpectShownAsync(Page, "fault-once");
        await Assertions.Expect(Page.Locator("[data-test=fault-once-content]")).ToBeVisibleAsync();

        await Assert.That(reason).Contains("The page Fault once failed to show.");
        await Assert.That(reason).Contains("fault once test failure");
        await Assert.That(reason).Contains("Try again");
    }

    [Test]
    public async Task TryAgainRendersThePageAgain()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        await Shells.Entry(Page, "fault-once").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-test=page-fault]")).ToBeVisibleAsync();
        await Page.Locator("[data-test=try-again]").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-test=fault-once-content]")).ToBeVisibleAsync();
    }
}

/// <summary>Identity facts and the Welcome and About pages.</summary>
/// <remarks>Host effect: Contained (the sample in the test process, headless Edge); Copy info writes the in-page
/// clipboard stand-in
/// (<see cref="PageClipboard"/>), never the person's clipboard. Hooks of About: Components/Pages/AboutPage.razor
/// (about-rows,
/// copy-preview, copy-program-info, about-license, the part id licenses).</remarks>
[Category("Slow")] // Slow by design: a browser and in-process samples.
public sealed class WelcomeAboutTests : JourneyTest
{
    [Test, Property("Card", "TEST-BASE-IDENTITY")]
    public async Task IdentityInTitleSettingsFolderAboutAndStatus()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("Marker");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // The title is the identity's display name; under load the interactive head can paint it a moment after the
        // shell.
        await Assertions.Expect(Page).ToHaveTitleAsync("Sample Application");
        string title = await Page.TitleAsync();
        using JsonDocument status = JsonDocument.Parse(await sample.Http.GetStringAsync(new Uri("/api/status", UriKind.Relative)));
        JsonElement app = status.RootElement.TryGetProperty("result", out JsonElement result)
            ? result
            : status.RootElement;
        string version = app.GetProperty("version").GetString()!;
        string? informational = FileVersionInfo.GetVersionInfo(Path.ChangeExtension(RunningSample.AppPath("SampleApplicationPath"), ".dll"))
            .ProductVersion;
        await Shells.OpenFromRailAsync(Page, "about");
        string rows = await Page.Locator("[data-test=about-rows]").InnerTextAsync();
        string pluginRows = await Shells.RunAsync(sample, "plugins.list", "{\"pageSize\":100}");

        // The default settings folder carries the identity's folder name: the attach record of this instance lives
        // below it.
        string record = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SampleApplication", "run",
            Invariant($"{sample.ProcessId}-{sample.Root.Port}.json"));

        await Assert.That(title).IsEqualTo("Sample Application");
        await Assert.That(app.GetProperty("name").GetString()).IsEqualTo("Sample.Application");
        await Assert.That(app.GetProperty("displayName").GetString()).IsEqualTo("Sample Application");
        await Assert.That(Regex.IsMatch(version, @"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$")).IsTrue().Because(version);
        await Assert.That(version).IsEqualTo(informational!.Split('+')[0]);
        await Assert.That(rows).Contains("Sample Application");
        await Assert.That(rows).Contains(version);
        await Assert.That(pluginRows).Contains(Invariant($"needs Sample Application 99.0.0 or newer, this is {version}"));
        await Assert.That(File.Exists(record)).IsTrue().Because(record);
    }

    [Test, Property("Card", "TEST-PAGE-WELCOME")]
    public async Task WelcomeShowsDisplayNameContentsAndAgentCard()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", "access.requireToken=true");
        await Shells.WaitSettledAsync(sample);
        string token = sample.Token!; // the token is on: the run printed it
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Address.AbsoluteUri);
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"welcome\"}");
        await Shells.ExpectShownAsync(Page, "welcome");

        // The display name as heading, the sample's and the sample plugin's content, and the agent card with the
        // printed address.
        ILocator welcome = Page.Locator("[data-test=welcome-page]");
        await Assertions.Expect(welcome.Locator(".ni-welcome-title")).ToHaveTextAsync("Sample Application");
        await Assertions.Expect(welcome.Locator("[data-test=sample-welcome]")).ToBeVisibleAsync();
        await Assertions.Expect(welcome.Locator("[data-test=plugin-welcome]")).ToBeVisibleAsync();
        await Assertions.Expect(welcome.Locator("[data-test=agent-card]")).ToBeVisibleAsync();
        string address = (await welcome.Locator("[data-test=agent-card] [data-test=agent-address]").InnerTextAsync()).Trim();

        // With the token on, the card says a token is needed and never shows the token itself.
        bool tokenLine = await welcome.Locator("[data-test=agent-card] [data-test=token-required]").IsVisibleAsync();
        string agentCard = await welcome.Locator("[data-test=agent-card]").InnerTextAsync();
        await ShotAsync(Page, "shell-1280-welcome");

        await Assert.That(address).IsEqualTo(sample.Root.AbsoluteUri);
        await Assert.That(address).StartsWith("http://127.0.0.1:");
        await Assert.That(tokenLine).IsTrue();
        await Assert.That(agentCard).DoesNotContain(token);
    }

    [Test, Property("Card", "TEST-PAGE-WELCOME-ABOUT")]
    public async Task AboutProgramCardCopyEqualsPreviewLicenseCardAndComponents()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSettledAsync(sample);
        string version = (await _StatusAsync(sample)).GetProperty("version")
            .GetString()!; // app.status always names the version
        NetworkInspector.Licensing.LicenseEntry application = Licenses.LicenseHooks.SampleApplicationEntry();
        await PageClipboard.InstallAsync(Context);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.OpenFromRailAsync(Page, "about");
        ILocator about = Page.Locator("[data-test=about-page]");

        // The program card: name, version, runtime and system, start mode, the license state with sha256 once before
        // the short hash,
        // the application's rows, and the plugin counts with each plugin's state.
        await Assertions.Expect(about.Locator("[data-test=sample-about]")).ToBeVisibleAsync();
        string card = await about.Locator("[data-test=about-rows]").InnerTextAsync();

        // The preview of Copy info and the sentence of what is never copied; the copy equals the preview, with a toast.
        ILocator preview = about.Locator("[data-test=copy-preview]");
        await Assertions.Expect(preview).ToBeAttachedAsync();
        string shown = await preview.TextContentAsync() ?? string.Empty;
        await Assertions.Expect(about.GetByText("Never copied: paths, user and machine names, tokens.")).ToBeVisibleAsync();
        await PageClipboard.WriteAsync(Page, string.Empty);
        await about.Locator("[data-test=copy-program-info]").ClickAsync();
        string copied = await PageClipboard.WaitForTextAsync(Page);
        await Assertions.Expect(Page.Locator("#ni-toast")).ToHaveTextAsync("Copied");

        // The application's license card with the sample's license text; the components follow it.
        ILocator license = about.Locator("[data-test=about-license]");
        await Assertions.Expect(license).ToBeVisibleAsync();
        string licenseText = _Words(await license.InnerTextAsync());
        bool componentsFollow = await Page.EvaluateAsync<bool>("() => { const l = document.querySelector('[data-test=about-license]');"
            + " const p = document.querySelector('[data-test=about-page] #licenses');"
            + " return !!l && !!p && (l.compareDocumentPosition(p) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0"
            + " && p.querySelectorAll('[data-test=license-entry]').length > 0; }");

        await Assert.That(card).Contains("Sample Application");
        await Assert.That(card).Contains("Version");
        await Assert.That(card).Contains(version);
        await Assert.That(card).Contains("Runtime");
        await Assert.That(card).Contains("Operating system");
        await Assert.That(card).Contains("Start mode");
        await Assert.That(Regex.Count(card, "sha256")).IsEqualTo(1).Because(card);
        await Assert.That(card).Matches(new Regex("Accepted · sha256 [0-9a-f]{4}…[0-9a-f]{4}"));
        await Assert.That(card).Contains("1 loaded");
        await Assert.That(card).Contains("Sample plugin");
        await Assert.That(shown).IsNotEmpty();
        await Assert.That(copied).IsEqualTo(shown);
        await Assert.That(copied).Contains("Version: " + version);
        await Assert.That(copied).Contains("Runtime: .NET");
        await Assert.That(licenseText).Contains(_Words(application.Text)[..Math.Min(80, _Words(application.Text)
            .Length)]);
        await Assert.That(componentsFollow).IsTrue();
    }

    /// <summary>The result of <c>app.status</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The result element, detached from its document.</returns>
    private static async Task<JsonElement> _StatusAsync(UiSample sample)
    {
        using JsonDocument status = JsonDocument.Parse(await sample.Http.GetStringAsync(new Uri("/api/status", UriKind.Relative)));
        JsonElement app = status.RootElement.TryGetProperty("result", out JsonElement result)
            ? result
            : status.RootElement;
        return app.Clone();
    }

    /// <summary>The text with every run of white space as one space, trimmed: a license text compares the same whether
    /// its hard line
    /// breaks became paragraphs or spaces.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The words.</returns>
    private static string _Words(string text) => Regex.Replace(text, @"\s+", " ").Trim();
}
