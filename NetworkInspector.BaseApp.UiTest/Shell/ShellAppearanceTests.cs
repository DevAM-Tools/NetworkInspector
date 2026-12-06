// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Themes: dark on a fresh folder, the theme setting on the Settings page, a stored first frame, an agent's
/// change, and
/// contrast on every base page.</summary>
[Category("Slow")] // Slow by design: a browser and two in-process samples.
public sealed class ThemesTests : JourneyTest
{
    /// <summary>The base pages.</summary>
    private static readonly string[] _BasePages = ["welcome", "messages", "jobs", "commands", "plugins", "settings", "about"];

    [Test, Property("Card", "TEST-UI-THEMES")]
    public async Task FirstFrameSettingsPageAgentAndContrast()
    {
        UiSample first = await Shells.StartAcceptedAsync();
        await OpenInteractiveAsync(Page, first.Root.AbsoluteUri);
        string? fresh = await Shells.Html(Page).GetAttributeAsync("data-theme");
        IReadOnlyList<string> darkContrast = await _ContrastOfBasePagesAsync(first);

        // The theme setting on the Settings page, applied; the stored theme paints the first frame after a restart.
        await NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.OpenAsync(Page, first, "profile", "theme");
        _ = await NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.Row(Page, "ui.theme").Locator("select").SelectOptionAsync(
            "light");
        await NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.ApplyAsync(Page);
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "light");
        IReadOnlyList<string> lightContrast = await _ContrastOfBasePagesAsync(first);
        await ShotAsync(Page, "shell-1280-about-light");
        await using UiSample second = await first.RestartAsync();
        string raw = await second.Http.GetStringAsync(new Uri("/", UriKind.Relative));
        await OpenInteractiveAsync(Page, second.Root.AbsoluteUri);
        _ = await Shells.RunAsync(second, "ui.theme.set", "{\"value\":\"dark\"}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "dark");

        await Assert.That(fresh).IsEqualTo("dark");
        await Assert.That(raw).Contains("data-theme=\"light\"");
        await Assert.That(darkContrast).IsEmpty();
        await Assert.That(lightContrast).IsEmpty();
    }

    /// <summary>The contrast findings of every base page.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The findings with the page id.</returns>
    private async Task<IReadOnlyList<string>> _ContrastOfBasePagesAsync(UiSample sample)
    {
        List<string> findings = [];
        foreach (string id in _BasePages)
        {
            _ = await Shells.RunAsync(sample, "ui.navigate", Invariant($"{{\"page\":\"{id}\"}}"));
            await Shells.ExpectShownAsync(Page, id);
            findings.AddRange((await A11yScan.ContrastAsync(Page)).Select(finding => id + ": " + finding));
        }

        return findings;
    }
}

/// <summary>The UI scale: a list of twelve steps on the Settings page scales rem lengths in every window, keeps borders
/// and the
/// focus ring, is stored, and follows an agent's <c>ui.scale.set</c>.</summary>
[Category("Slow")] // Slow by design: a browser and two in-process samples.
public sealed class ScaleTests : JourneyTest
{
    /// <summary>The choices the UI scale row offers, in order.</summary>
    private static readonly string[] _Choices =
        ["90 %", "100 %", "110 %", "120 %", "130 %", "140 %", "150 %", "160 %", "170 %", "180 %", "190 %", "200 %"];

    [Test, Property("Card", "TEST-UI-SCALE")]
    public async Task PickedScaleDoublesEveryWindowAndPersists()
    {
        UiSample first = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, first.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(first.Root.AbsoluteUri);
        await other.SetViewportSizeAsync(1920, 1080);
        _ = await Shells.RunAsync(first, "ui.navigate", "{\"page\":\"messages\"}");
        await Shells.ExpectShownAsync(Page, "messages");
        ILocator button = Page.Locator("[data-test=top-row] [data-tool=messages-clear]");
        float height = (await button.BoundingBoxAsync())!.Height;
        string focusWidth = await Page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).getPropertyValue('--focus-width').trim()");

        // The person picks 200 % from the list in window A and applies; both windows follow at once.
        await NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.OpenAsync(Page, first, "profile", "scale");
        ILocator select = NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.Row(Page, "ui.scale").Locator("select");
        IReadOnlyList<string> offered = await select.Locator("option").AllTextContentsAsync();
        _ = await select.SelectOptionAsync("200 %");
        await NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.ApplyAsync(Page);
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("style", new Regex(@"font-size:\s*200%"));
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("style", new Regex(@"font-size:\s*200%"));
        _ = await Shells.RunAsync(first, "ui.navigate", "{\"page\":\"messages\"}");
        await Shells.ExpectShownAsync(Page, "messages");
        float scaled = (await button.BoundingBoxAsync())!.Height;
        string border = await Page.Locator("[data-test=top-row]").EvaluateAsync<string>("e => getComputedStyle(e).borderBottomWidth");
        string focusScaled = await Page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).getPropertyValue('--focus-width').trim()");
        await ShotAsync(Page, "scale-200");

        // The scale is stored: the first frame after a restart carries it.
        await using UiSample second = await first.RestartAsync();
        string raw = await second.Http.GetStringAsync(new Uri("/", UriKind.Relative));

        // An agent sets 120 % over REST; both windows follow.
        await OpenInteractiveAsync(Page, second.Root.AbsoluteUri);
        await OpenInteractiveAsync(other, second.Root.AbsoluteUri);
        _ = await Shells.RunAsync(second, "ui.scale.set", "{\"value\":120}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("style", new Regex(@"font-size:\s*120%"));
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("style", new Regex(@"font-size:\s*120%"));

        await Assert.That(offered).IsEquivalentTo(_Choices, CollectionOrdering.Matching);
        await Assert.That(Math.Abs(scaled - (height * 2f))).IsLessThanOrEqualTo(1f).Because(Invariant(
            $"{height} → {scaled}"));
        await Assert.That(border).IsEqualTo("1px");
        await Assert.That(focusScaled).IsEqualTo(focusWidth);
        await Assert.That(raw).Contains("font-size:200%");
    }
}

/// <summary>A long page title ellipsizes in the drawer and shows in full as tooltip on hover and on focus.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class EllipsisTests : JourneyTest
{
    [Test, Property("Card", "TEST-UI-RESPONSIVE-ELLIPSIS")]
    public async Task LongTitleEllipsizedWithTooltip()
    {
        string title = string.Concat(Enumerable.Repeat("Long title ", 11)) + "end";
        title = title[..120];
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "sample.page.add", JsonSerializer.Serialize(new Dictionary<string, string> { ["id"] = "long-title", [
            "title"] = title }));
        await Page.SetViewportSizeAsync(320, 568);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.AppMenuButton(Page).ClickAsync();
        ILocator label = Page.Locator("[data-test=drawer] .ni-menu-entry[data-page='long-title'] .ni-menu-label");
        await Assertions.Expect(label).ToBeVisibleAsync();
        bool cut = await label.EvaluateAsync<bool>("e => e.scrollWidth > e.clientWidth");
        string overflow = await label.EvaluateAsync<string>("e => getComputedStyle(e).textOverflow");
        float labelHeight = (await label.BoundingBoxAsync())!.Height;
        float lineHeight = await label.EvaluateAsync<float>("e => parseFloat(getComputedStyle(e).lineHeight)");

        await label.HoverAsync();
        await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync(title);
        await Page.Mouse.MoveAsync(300, 560);
        await Assertions.Expect(Page.Locator("#ni-tip")).ToBeHiddenAsync();
        await label.FocusAsync();
        await Page.Locator("[data-test=drawer] .ni-menu-entry[data-page='long-title']").FocusAsync();
        await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync(title);

        await Assert.That(cut).IsTrue();
        await Assert.That(overflow).IsEqualTo("ellipsis");
        await Assert.That(labelHeight).IsLessThanOrEqualTo(lineHeight + 1);
    }
}

/// <summary>The shell shows at once while a slow plugin starts: the loading screen names it and blocks the shell until
/// it started.</summary>
[Category("Slow")] // Slow by design: a browser, two in-process samples, and a plugin that starts for 3 s.
[NotInParallel] // Measures a one-second bound.
public sealed class StartEarlyTests : JourneyTest
{
    [Test, Property("Card", "TEST-APP-START-EARLY")]
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task LoadingScreenNamesSlowPluginThenShellOperates()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SlowStart");
        string hash;
        await using (UiSample reader = await UiSample.StartAsync("--set", plugins.Set))
        {
            using JsonDocument read = JsonDocument.Parse(await Shells.RunAsync(reader, "license.read"));
            hash = read.RootElement.GetProperty("hash").GetString()!;
        }

        await using UiSample sample = await UiSample.StartAsync("--set", plugins.Set, "--accept-licenses", hash);
        Stopwatch sinceAddress = Stopwatch.StartNew();
        await Page.SetViewportSizeAsync(1280, 900);
        _ = await Page.GotoAsync(sample.Root.AbsoluteUri);
        ILocator loading = Page.Locator("[data-test=loading-screen]");
        await Assertions.Expect(loading).ToContainTextAsync("Slow Start Plugin", new() { Timeout = 1000 });
        TimeSpan shown = sinceAddress.Elapsed;
        await Page.Locator(InteractiveShell).WaitForAsync();
        await Shells.ExpectShownAsync(Page, "counter", 30_000);
        string urlBefore = Page.Url;
        await Shells.Entry(Page, "messages").ClickAsync(new() { Force = true });
        string urlAfterBlocked = Page.Url;
        string shownAfterBlocked = (await Shells.Host(Page).GetAttributeAsync("data-page"))!;

        await Assertions.Expect(loading).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        await Shells.Entry(Page, "messages").ClickAsync();
        await Shells.ExpectShownAsync(Page, "messages");

        await Assert.That(shown).IsLessThan(TimeSpan.FromSeconds(1));
        await Assert.That(urlAfterBlocked).IsEqualTo(urlBefore);
        await Assert.That(shownAfterBlocked).IsEqualTo("counter");
        await Assert.That(new Uri(Page.Url).AbsolutePath).IsEqualTo("/messages");
    }
}

/// <summary>The window reconnects on its own and shows the current state; after the process ended it says so.</summary>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and real reconnect intervals.
public sealed class ReconnectTests : JourneyTest
{
    [Test, Property("Card", "TEST-APP-RECONNECT")]
    [NotInParallel] // Measures a short bound: tests beside it would stretch the measured time.
    public async Task OfflineShowsReconnectingThenCurrentStateThenEnded()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();

        // Chromium's offline emulation blocks new requests but leaves an open WebSocket alone; the route closes the
        // circuit's socket
        // when the context goes offline, as a real network loss would.
        List<IWebSocketRoute> sockets = [];
        await Page.RouteWebSocketAsync("**/_blazor**", socket =>
        {
            _ = socket.ConnectToServer();
            lock (sockets)
            {
                sockets.Add(socket);
            }
        });
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Page.EvaluateAsync("() => window.__niMarker = 1");
        ILocator notice = Page.Locator("#components-reconnect-modal");
        ILocator value = Page.Locator("[data-counter-value]");
        string before = await value.InnerTextAsync();

        await Context.SetOfflineAsync(true);
        IWebSocketRoute[] open;
        lock (sockets)
        {
            open = [.. sockets];
        }

        foreach (IWebSocketRoute socket in open)
        {
            await socket.CloseAsync(new() { Code = 1006 - 6, Reason = "offline" });
        }

        await Assertions.Expect(notice).ToHaveTextAsync("Reconnecting…", new() { Timeout = 15_000 });
        _ = await Shells.RunAsync(sample, "sample.counter.add", "{\"amount\":5}");
        await Context.SetOfflineAsync(false);
        await Assertions.Expect(notice).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await Assertions.Expect(value).ToHaveTextAsync((long.Parse(before, CultureInfo.InvariantCulture) + 5).ToString(
            CultureInfo.InvariantCulture),
            new() { Timeout = 5000 });
        int marker = await Page.EvaluateAsync<int>("() => window.__niMarker || 0");

        _ = await sample.PostCommandAsync("app.exit", "{}", "confirm=true");
        _ = await sample.WaitForExitAsync(TimeSpan.FromSeconds(30));
        await Assertions.Expect(notice).ToHaveTextAsync("Sample Application has ended.", new() { Timeout = 20_000 });

        await Assert.That(marker).IsEqualTo(1);
    }
}
