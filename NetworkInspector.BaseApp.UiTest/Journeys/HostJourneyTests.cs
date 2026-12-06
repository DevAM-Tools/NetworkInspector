// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Journeys;

/// <summary>The start link enters once, without the token, and leaves a session cookie that is not the token.</summary>
[Category("Slow")] // Slow by design: a browser and two in-process samples.
public sealed class StartLinkJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-AGENT-START-LINK")]
    public async Task StartLinkEntersOnceAndTheCookieIsNotTheToken()
    {
        UiSample first = await UiSample.StartAsync("--set", "access.requireToken=true");
        string token = first.Token!;
        Uri link = first.Address;
        await first.AcceptLicensesAsync();

        // The printed address is a start link that does not carry the token; it enters without typing.
        await Page.GotoAsync(link.AbsoluteUri);
        await Page.Locator(".ni-shell").WaitForAsync();
        string landed = Page.Url;
        BrowserContextCookiesResult cookie = (await Context.CookiesAsync()).Single(static item => item.Name == "ni-session");

        // A fresh context with the same link: the link was used.
        IBrowserContext fresh = await Browser.NewContextAsync();
        IPage freshPage = await fresh.NewPageAsync();
        await freshPage.GotoAsync(link.AbsoluteUri);
        bool freshSeesAccess = await freshPage.Locator("[data-access-page]").IsVisibleAsync();
        await fresh.CloseAsync();

        // A restart on the same folder: the kept cookie opens nothing. A new page of the same context (the same
        // cookies): the old
        // page reloads on its own once its instance ended and would interrupt the navigation.
        await using UiSample second = await first.RestartAsync();
        IPage after = await Context.NewPageAsync();
        await after.GotoAsync(second.Root.AbsoluteUri);
        bool restartSeesAccess = await after.Locator("[data-access-page]").IsVisibleAsync();

        await Assert.That(link.AbsolutePath).IsEqualTo("/start");
        await Assert.That(link.Query).StartsWith("?key=");
        await Assert.That(link.AbsoluteUri).DoesNotContain(token);
        // The redirect lands on "/"; once the shell is interactive it may already have moved the address to the start
        // page.
        await Assert.That(new Uri(landed).AbsolutePath).IsIn("/", "/counter");
        await Assert.That(landed).DoesNotContain("key=");
        await Assert.That(cookie.HttpOnly).IsTrue();
        await Assert.That(cookie.SameSite).IsEqualTo(SameSiteAttribute.Strict);
        await Assert.That(cookie.Expires).IsEqualTo(-1);
        await Assert.That(cookie.Value).IsNotEqualTo(token);
        await Assert.That(freshSeesAccess).IsTrue();
        await Assert.That(restartSeesAccess).IsTrue();
    }
}

/// <summary>An agent ends the application with one open window and one running job, without a popup.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample with a plugin.
public sealed class AppExitJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-APP-AGENT-EXIT")]
    public async Task ExitListsWindowAndJobAndEndsWithZero()
    {
        string plugins = "plugins.paths=" + JsonSerializer.Serialize(new[] { Path.Combine(AppContext.BaseDirectory, "TestPlugins", "AgentTestPlugin") });
        await using UiSample sample = await UiSample.StartAsync("--set", plugins);
        await sample.AcceptLicensesAsync();

        // One window, interactive (its circuit is open), and one running job.
        await Page.GotoAsync(sample.Root.AbsoluteUri);
        await Page.Locator(".ni-shell[data-interactive='true']").WaitForAsync();
        using (JsonDocument job = await sample.PostCommandAsync("test.job.start", "{\"name\":\"Agent job\"}"))
        {
            UiSample.ThrowUnlessOk(job);
        }

        using JsonDocument exit = await sample.PostCommandAsync("app.exit", "{}", "confirm=true");
        string[] lines = [.. exit.RootElement.GetProperty("result").GetProperty("affected").EnumerateArray()
            .Select(static line => line.GetProperty("text").GetString()!)];
        int dialogs = await Page.Locator("[role='dialog']").CountAsync();
        int code = await sample.WaitForExitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(lines).Contains("1 window");
        await Assert.That(lines).Contains("1 running job will be stopped.");
        await Assert.That(dialogs).IsEqualTo(0);
        await Assert.That(code).IsEqualTo(0);
    }
}
