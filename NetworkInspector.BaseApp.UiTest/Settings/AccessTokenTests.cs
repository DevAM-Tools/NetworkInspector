// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>The access token from the Settings page: on, shown, entered in a second window, rotated twice, off, and
/// never stored.</summary>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and command-line runs.
public sealed class AccessTokenTests : JourneyTest
{
    /// <summary>A minimal MCP initialize request.</summary>
    private const string _Initialize =
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},"
        + "\"clientInfo\":{\"name\":\"test\",\"version\":\"1.0.0\"}}}";

    [Test, Property("Card", "TEST-AGENT-TOKEN")]
    public async Task RequireTokenShowRotateAndNoTokenFiles()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        using HttpClient http = new() { BaseAddress = sample.Root };
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "requireToken");
        int rowsWhileOff = await Page.Locator("[data-test=token-row]").CountAsync();

        // On and applied: one token line; the window stays in (it gets a session) and keeps navigating.
        Task<string> first = sample.NextTokenAsync();
        await SettingsJourneys.Row(Page, "access.requireToken").Locator("[role=switch]").ClickAsync();
        await Page.Locator("[data-test=apply]").ClickAsync();
        string t = await first;
        await Page.Locator(JourneyTest.InteractiveShell).First.WaitForAsync();
        await Assertions.Expect(Page.Locator("[data-test=token-masked]")).ToBeVisibleAsync();
        await Shells.Entry(Page, "counter").ClickAsync();
        await Shells.ExpectShownAsync(Page, "counter");
        await SettingsJourneys.OpenAsync(Page, sample, "application", "requireToken");
        await Assertions.Expect(Page.Locator("[data-test=token-masked]")).ToBeVisibleAsync();
        await Page.Locator("[data-test=token-show]").ClickAsync();
        string shown = await Page.Locator("[data-test=token-value]").InnerTextAsync();
        HttpStatusCode statusWithout = await _StatusAsync(http, null);
        HttpStatusCode statusWith = await _StatusAsync(http, t);
        HttpStatusCode mcpWithout = await _McpAsync(http, null);
        HttpStatusCode mcpWith = await _McpAsync(http, t);

        // A second context enters by typing t on the access page.
        await using IBrowserContext second = await Browser.NewContextAsync();
        IPage other = await second.NewPageAsync();
        _ = await other.GotoAsync(sample.Root.AbsoluteUri);
        await other.Locator("input[name=token]").FillAsync(t);
        await other.Locator("button[type=submit]").ClickAsync();
        await other.Locator(JourneyTest.InteractiveShell).First.WaitForAsync();

        // Rotate from this window: t2, the old token refused, the other context out, this window still in after a
        // reload.
        Task<string> rotated = sample.NextTokenAsync();
        await Page.Locator("[data-test=token-rotate]").ClickAsync();
        await Page.Locator("[data-test=confirm-ok]").ClickAsync();
        string t2 = await rotated;
        HttpStatusCode oldAfterRotate = await _StatusAsync(http, t);
        HttpStatusCode newAfterRotate = await _StatusAsync(http, t2);
        _ = await other.ReloadAsync();
        bool otherOut = await other.Locator("input[name=token]").IsVisibleAsync();
        _ = await Page.ReloadAsync();
        await Page.Locator(JourneyTest.InteractiveShell).First.WaitForAsync();

        // A rotation from the command line spares no window.
        Task<string> third = sample.NextTokenAsync();
        ProcessResult cli = await sample.RunVerbAsync(t2 + "\n", "run", "access.token.rotate", "--token-stdin");
        string t3 = await third;
        _ = await Page.ReloadAsync();
        bool firstOut = await Page.Locator("input[name=token]").IsVisibleAsync();

        // Enter with t3, turn the check off: the token row goes, requests need no token.
        await Page.Locator("input[name=token]").FillAsync(t3);
        await Page.Locator("button[type=submit]").ClickAsync();
        await SettingsJourneys.OpenAsync(Page, sample, "application", "requireToken");
        await SettingsJourneys.Row(Page, "access.requireToken").Locator("[role=switch]").ClickAsync();
        await SettingsJourneys.ApplyAsync(Page);
        await Assertions.Expect(Page.Locator("[data-test=token-row]")).ToHaveCountAsync(0);
        HttpStatusCode afterOff = await _StatusAsync(http, null);
        List<string> leaks = _FilesHolding(sample.SettingsPath, t, t2);
        string output = sample.StandardOutput;

        await Assert.That(rowsWhileOff).IsEqualTo(0);
        await Assert.That(Regex.Count(output, "^Access token: ", RegexOptions.Multiline)).IsEqualTo(1);
        await Assert.That(shown).IsEqualTo(t);
        await Assert.That(statusWithout).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(statusWith).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(mcpWithout).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(mcpWith).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(t2).IsNotEqualTo(t);
        await Assert.That(oldAfterRotate).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(newAfterRotate).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(otherOut).IsTrue();
        await Assert.That(cli.ExitCode).IsEqualTo(0).Because(cli.Error);
        await Assert.That(t3).IsNotEqualTo(t2);
        await Assert.That(firstOut).IsTrue();
        await Assert.That(afterOff).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(leaks).IsEmpty();
    }

    /// <summary>The status of <c>GET /api/status</c> with or without a bearer token.</summary>
    /// <param name="http">The client.</param>
    /// <param name="token">The token, or null.</param>
    /// <returns>The status.</returns>
    private static async Task<HttpStatusCode> _StatusAsync(HttpClient http, string? token)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, "api/status");
        if (token is not null)
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        using HttpResponseMessage response = await http.SendAsync(request);
        return response.StatusCode;
    }

    /// <summary>The status of an MCP initialize with or without a bearer token.</summary>
    /// <param name="http">The client.</param>
    /// <param name="token">The token, or null.</param>
    /// <returns>The status.</returns>
    private static async Task<HttpStatusCode> _McpAsync(HttpClient http, string? token)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "mcp") { Content = new StringContent(_Initialize, Encoding
            .UTF8, "application/json") };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (token is not null)
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        using HttpResponseMessage response = await http.SendAsync(request);
        return response.StatusCode;
    }

    /// <summary>The files below the settings folder and the attach folder that hold one of the tokens.</summary>
    /// <param name="settings">The settings folder (its logs folder included).</param>
    /// <param name="tokens">The tokens.</param>
    /// <returns>The files.</returns>
    private static List<string> _FilesHolding(string settings, params string[] tokens)
    {
        string attach = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SampleApplication", "run");
        List<string> found = [];
        foreach (string folder in new[] { settings, attach }.Where(Directory.Exists))
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                string text;
                try
                {
                    text = File.ReadAllText(file);
                }
                catch (IOException)
                {
                    // A log file still written by the process: read it shared. The attach folder is shared by every
                    // running sample:
                    // a temporary file of another instance's atomic write is open exclusively for a moment or already
                    // renamed, and
                    // the record it becomes is read by the next scan of that instance's test.
                    if (file.EndsWith(".tmp", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare
                        .Delete);
                    using StreamReader reader = new(stream);
                    text = reader.ReadToEnd();
                }

                if (tokens.Any(token => text.Contains(token, StringComparison.Ordinal)))
                {
                    found.Add(file);
                }
            }
        }

        return found;
    }
}
