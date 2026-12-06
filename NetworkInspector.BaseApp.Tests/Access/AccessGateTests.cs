// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Access;

/// <summary>The token gate against hostile presentations, and no sink but standard output ever holding a
/// token.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class AccessGateTests
{
    /// <summary>Whether any file below a folder holds a text in its UTF-8 or UTF-16 form.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="secret">The text.</param>
    /// <returns>The first file that holds it, or null.</returns>
    /// <exception cref="IOException">A file stayed locked for 5 s.</exception>
    internal static string? FileHolding(string folder, string secret)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(secret);
        byte[] utf16 = Encoding.Unicode.GetBytes(secret);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            byte[]? content = _ReadSettled(file);
            if (content is not null && (content.AsSpan().IndexOf(utf8) >= 0 || content.AsSpan().IndexOf(utf16) >= 0))
            {
                return file;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads a file that a running application may be writing: a temporary file of an atomic write is opened
    /// exclusively and
    /// then moved, so a locked file is tried again until it opens or is gone (at most 5 s); a file that is gone is
    /// skipped,
    /// because its content lives on in the file it was moved to, which the scan reads too.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The content, or null when the file is gone.</returns>
    /// <exception cref="IOException">The file stayed locked for 5 s.</exception>
    private static byte[]? _ReadSettled(string file)
    {
        Stopwatch waited = Stopwatch.StartNew();
        SpinWait spinner = default;
        while (true)
        {
            try
            {
                using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare
                    .Delete);
                byte[] content = new byte[stream.Length];
                stream.ReadExactly(content);
                return content;
            }
            catch (IOException) when (!File.Exists(file))
            {
                return null;
            }
            catch (IOException) when (waited.Elapsed < TimeSpan.FromSeconds(5))
            {
                spinner.SpinOnce();
            }
        }
    }

    /// <summary>Sends <c>GET /api/status</c> with an exact <c>Authorization</c> header value, or none.</summary>
    /// <param name="client">The client.</param>
    /// <param name="path">The path and query.</param>
    /// <param name="authorization">The header value, or null.</param>
    /// <returns>The status and the body.</returns>
    private static async Task<(int Status, string Body)> _GetAsync(HttpClient client, string path,
        string? authorization)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (authorization is not null)
        {
            _ = request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        using HttpResponseMessage response = await client.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [Test, Property("Card", "TEST-AGENT-TOKEN-HOSTILE")]
    public async Task WrongTokensAre401AndNoSinkHoldsTheToken()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments:
            ["--set", "access.requireToken=true", "--set", "commands.journalEnabled=true", "--set", "log.level=debug"]);
        string first = sample.PrintedToken()!;
        sample.Token = first;
        await sample.AcceptLicensesAsync();
        string sameLength = new([.. first.Select(static c => c == 'A' ? 'B' : 'A')]);

        // Each hostile form answers 401 with a body that does not echo the token.
        (int Status, string Body)[] refused =
        [
            await _GetAsync(sample.Http, "/api/status", "Bearer " + sameLength),
            await _GetAsync(sample.Http, "/api/status", "Bearer " + first[..1]),
            await _GetAsync(sample.Http, "/api/status", "Bearer " + first + "A"),
            await _GetAsync(sample.Http, "/api/status", "Bearer "),
            await _GetAsync(sample.Http, "/api/status?access_token=" + first, null),
        ];
        (int Status, string Body) accepted = await _GetAsync(sample.Http, "/api/status", "Bearer " + first);

        // Revealing the token is refused for REST and MCP; a command line rotates it.
        (int showStatus, JsonDocument show) = await sample.PostCommandAsync("access.token.show", "{\"reveal\":true}");
        string showBody = show.RootElement.GetRawText();
        show.Dispose();
        AgentCommandRunner runner = sample.App.Services.GetRequiredService<AgentCommandRunner>();
        JsonCommandAnswer mcp = await runner.RunAsync("access.token.show", "{\"reveal\":true}"u8.ToArray(), CommandOrigin.Mcp, new(), CancellationToken
            .None);
        JsonCommandAnswer rotate = await runner.RunAsync("access.token.rotate", "{}"u8.ToArray(), CommandOrigin.Cli, new(), CancellationToken
            .None);
        string output = sample.Output.ToString();
        string second = output.Split('\n', StringSplitOptions.TrimEntries).Last(static line => line.StartsWith("Access token rotated: ",
            StringComparison.Ordinal))
            ["Access token rotated: ".Length..];

        // The sinks: messages, command log, log files, standard error, and every file the run left.
        string messages = string.Join('\n', sample.Composition.Messages.Read().Select(static entry => entry.Text + entry
            .ExceptionText));
        string commandLog = string.Join('\n', sample.Composition.Commands.Log.Read().Select(static entry => entry.Name
            + entry.ParametersJson));
        string logLines = string.Join('\n', await sample.FlushedLogLinesAsync());
        _ = await sample.StopAsync();

        foreach ((int status, string body) in refused)
        {
            await Assert.That(status).IsEqualTo(401);
            await Assert.That(body).DoesNotContain(first);
        }

        await Assert.That(accepted.Status).IsEqualTo(200);
        await Assert.That(showStatus).IsEqualTo(403);
        await Assert.That(showBody).Contains("NotAllowed").And.DoesNotContain(first);
        await Assert.That(mcp.Ok).IsFalse();
        await Assert.That(mcp.Error!.Value.Code).IsEqualTo(CommandErrorCode.NotAllowed);
        await Assert.That(rotate.Ok).IsTrue();
        await Assert.That(second).IsNotEqualTo(first);
        foreach (string token in (string[])[first, second])
        {
            await Assert.That(messages).DoesNotContain(token);
            await Assert.That(commandLog).DoesNotContain(token);
            await Assert.That(logLines).DoesNotContain(token);
            await Assert.That(sample.Error.ToString()).DoesNotContain(token);
            await Assert.That(FileHolding(sample.SettingsPath, token)).IsNull();
            await Assert.That(output.Split('\n').Where(line => line.Contains(token, StringComparison.Ordinal))
                .All(static line => line.StartsWith("Access token", StringComparison.Ordinal))).IsTrue();
        }

        await Assert.That(Directory.Exists(Path.Combine(sample.SettingsPath, "journal"))).IsTrue();
    }
}

/// <summary>The lifetime limit of start links against a manual clock.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class StartLinkTests
{
    [Test, Property("Card", "TEST-AGENT-LIMIT-START-LINK")]
    public async Task LifetimeAtOverAndOff()
    {
        ManualTime time = new();
        await using InProcessSample sample = await InProcessSample.StartAsync(time: time, arguments: ["--set", "access.requireToken=true"]);
        sample.Token = sample.PrintedToken();
        await sample.AcceptLicensesAsync();
        StartLinks links = sample.App.Services.GetRequiredService<WebRegistrations>().StartLinks!;
        using HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies =
            false }) { BaseAddress = sample.App.Address };
        string printed = sample.Output.ToString().Split('\n', StringSplitOptions.TrimEntries).First(static line => line
            .StartsWith("http://", StringComparison.Ordinal));

        // 59 s after the issue: the link enters.
        time.Advance(TimeSpan.FromSeconds(59));
        using HttpResponseMessage inTime = await client.GetAsync(new Uri(printed));

        // A fresh link used 61 s after its issue: the access page with the limit's sentence.
        string late = links.Issue();
        time.Advance(TimeSpan.FromSeconds(61));
        using HttpResponseMessage expired = await client.GetAsync(new Uri("/start?key=" + late, UriKind.Relative));
        string expiredPage = await expired.Content.ReadAsStringAsync();

        // Off: a link used after two hours still enters, once.
        await sample.SetSettingAsPersonAsync("access.startLinkLifetime", "off");
        string unlimited = links.Issue();
        time.Advance(TimeSpan.FromHours(2));
        using HttpResponseMessage offFirst = await client.GetAsync(new Uri("/start?key=" + unlimited, UriKind.Relative));
        using HttpResponseMessage offSecond = await client.GetAsync(new Uri("/start?key=" + unlimited, UriKind.Relative));

        await Assert.That((int)inTime.StatusCode).IsEqualTo(302);
        await Assert.That(inTime.Headers.Location!.OriginalString).IsEqualTo("/");
        await Assert.That(string.Join(';', inTime.Headers.GetValues("Set-Cookie"))).Contains("ni-session=");
        await Assert.That((int)expired.StatusCode).IsNotEqualTo(302);
        await Assert.That(expiredPage).Contains("access.startLinkLifetime");
        await Assert.That((int)offFirst.StatusCode).IsEqualTo(302);
        await Assert.That((int)offSecond.StatusCode).IsNotEqualTo(302);
    }

    [Test]
    public async Task LiveSessionReloadingUsedDesktopStartLinkRedirectsHomeWhileFreshClientGets401()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", "access.requireToken=true"]);
        StartLinks links = sample.App.Services.GetRequiredService<WebRegistrations>().StartLinks!;
        string key = links.Issue();
        Uri desktopStart = new(Invariant($"/start?key={key}&host=desktop"), UriKind.Relative);

        // First load consumes the one-time key and issues the ni-session cookie.
        CookieContainer cookies = new();
        using HttpClient desktopWindow = new(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer =
            cookies })
        {
            BaseAddress = sample.App.Address,
        };
        using HttpResponseMessage first = await desktopWindow.GetAsync(desktopStart);

        // Simulates ShellWindow.OnProcessEnded reloading its initial /start?key=…&host=desktop URL with the live
        // session cookie.
        using HttpResponseMessage reload = await desktopWindow.GetAsync(desktopStart);

        // A separate client without ni-session must still be rejected with HTTP 401.
        using HttpClient anonymous = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = sample.App.Address,
        };
        using HttpResponseMessage replay = await anonymous.GetAsync(desktopStart);

        await Assert.That((int)first.StatusCode).IsEqualTo(302);
        await Assert.That((int)reload.StatusCode).IsEqualTo(302);
        await Assert.That(reload.Headers.Location!.OriginalString).IsEqualTo("/");
        await Assert.That((int)replay.StatusCode).IsEqualTo(401);
    }
}
