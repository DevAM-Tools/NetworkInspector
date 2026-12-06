// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Files;

/// <summary>The agent file rule end to end: the sample's import and <c>files.list</c> over REST.</summary>
[Category("Slow")] // Slow by design: an in-process host per test.
public sealed class AgentFileAccessIntegrationTests
{
    [Test, Property("Card", "TEST-POPUP-AGENT-FILES")]
    public async Task ImportOpenByDefaultThenRestricted()
    {
        using TempFolder temp = new();
        string data = Directory.CreateDirectory(Path.Combine(temp.Path, "data")).FullName;
        string other = Directory.CreateDirectory(Path.Combine(temp.Path, "other")).FullName;
        string inside = Path.Combine(data, "in.json");
        string outside = Path.Combine(other, "x.json");
        await File.WriteAllTextAsync(inside, "{}");
        await File.WriteAllTextAsync(outside, "{}");
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        (int openStatus, JsonDocument open) = await sample.PostCommandAsync("sample.import", _Paths(outside));

        // The user turns the restriction on (the window's origin; agents cannot change access.* themselves).
        SettingsService settings = sample.Composition.Settings;
        await Assert.That(settings.TrySetPending(SettingScopeId.Application, "access.restrictAgentFiles", "true", out _)).IsTrue();
        await Assert.That(settings.TrySetPending(SettingScopeId.Application, "access.agentReadFolders", JsonSerializer.Serialize(
            new[] { data }), out _)).IsTrue();
        _ = await settings.ApplyAsync(SettingScopeId.Application);
        (int refusedStatus, JsonDocument refused) = await sample.PostCommandAsync("sample.import", _Paths(outside));
        (int allowedStatus, JsonDocument allowed) = await sample.PostCommandAsync("sample.import", _Paths(inside));
        JsonElement error = refused.RootElement.GetProperty("error");

        await Assert.That(openStatus).IsEqualTo(200);
        await Assert.That(open.RootElement.GetProperty("result").GetProperty("imported").GetInt32()).IsEqualTo(1);
        await Assert.That(refusedStatus).IsEqualTo(403);
        await Assert.That(error.GetProperty("code").GetString()).IsEqualTo("NotAllowed");
        await Assert.That(error.GetProperty("message").GetString()).IsEqualTo(Invariant($"{outside} is outside the folders of access.agentReadFolders."));
        await Assert.That(allowedStatus).IsEqualTo(200);
        await Assert.That(allowed.RootElement.GetProperty("result").GetProperty("imported").GetInt32()).IsEqualTo(1);
    }

    [Test, Property("Card", "TEST-POPUP-FILE-BROWSER-RESTRICT")]
    public async Task TraversalPrefixLinkAndWriteRightsRefused()
    {
        using TempFolder temp = new();
        string allowed = Directory.CreateDirectory(Path.Combine(temp.Path, "allowed")).FullName;
        _ = Directory.CreateDirectory(Path.Combine(allowed, "sub"));
        string secret = Directory.CreateDirectory(Path.Combine(temp.Path, "secret")).FullName;
        _ = Directory.CreateDirectory(Path.Combine(temp.Path, "allowedX"));
        string output = Directory.CreateDirectory(Path.Combine(temp.Path, "out")).FullName;
        string link = Path.Combine(allowed, "link");
        _CreateLink(link, secret);
        try
        {
            await _RunRestrictedAsync(temp.Path, allowed, output, link);
        }
        finally
        {
            // The link goes first: a recursive delete of the temporary folder does not remove a junction.
            Directory.Delete(link);
        }
    }

    /// <summary>The restricted calls of <see cref="TraversalPrefixLinkAndWriteRightsRefused"/>.</summary>
    /// <param name="temp">The temporary folder.</param>
    /// <param name="allowed">The read folder.</param>
    /// <param name="output">The write folder.</param>
    /// <param name="link">The link that leaves the read folder.</param>
    /// <returns>A task.</returns>
    private static async Task _RunRestrictedAsync(string temp, string allowed, string output, string link)
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments:
        [
            "--set", "access.restrictAgentFiles=true",
            "--set", "access.agentReadFolders=" + JsonSerializer.Serialize(new[] { allowed }),
            "--set", "access.agentWriteFolders=" + JsonSerializer.Serialize(new[] { output }),
        ]);
        await sample.AcceptLicensesAsync();

        (int subStatus, _) = await sample.PostCommandAsync("files.list", _List(Path.Combine(allowed, "sub")));
        string[] refusedPaths = [Path.Combine(allowed, "..", "secret"), Path.Combine(temp, "allowedX"), link];
        List<(int Status, string Code, string Message)> refusals = [];
        foreach (string path in refusedPaths)
        {
            (int status, JsonDocument body) = await sample.PostCommandAsync("files.list", _List(path));
            JsonElement error = body.RootElement.GetProperty("error");
            refusals.Add((status, error.GetProperty("code").GetString()!, error.GetProperty("message").GetString()!));
        }

        // A save-mode file browser answered with a path that may only be read.
        (int _, JsonDocument opened) = await sample.PostCommandAsync("ui.popup.open", "{\"type\":\"base.fileBrowser\",\"parameters\":{\"mode\":\"save\"}}");
        long id = opened.RootElement.GetProperty("result").GetProperty("id").GetInt64();
        (int saveStatus, JsonDocument save) = await sample.PostCommandAsync("ui.popup.answer",
            JsonSerializer.Serialize(new { id, button = "Choose", values = new { paths = new[] { Path.Combine(allowed,
                "new.json") } } }));

        // journal.replay through a link leaving the allowed folder must be refused before reading or counting lines.
        (int replayStatus, JsonDocument replay) = await sample.PostCommandAsync("journal.replay",
            JsonSerializer.Serialize(new { path = Path.Combine(link, "secret.jsonl") }));

        await Assert.That(subStatus).IsEqualTo(200);
        foreach ((int status, string code, string message) in refusals)
        {
            await Assert.That(status).IsEqualTo(403).Because(message);
            await Assert.That(code).IsEqualTo("NotAllowed");
            await Assert.That(message).EndsWith("is outside the folders of access.agentReadFolders.");
        }

        await Assert.That(saveStatus).IsEqualTo(403);
        await Assert.That(save.RootElement.GetProperty("error").GetProperty("message").GetString()).EndsWith("is outside the folders of access.agentWriteFolders.");
        await Assert.That(replayStatus).IsEqualTo(403);
        await Assert.That(replay.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("NotAllowed");
        await Assert.That(replay.RootElement.GetProperty("error").GetProperty("message").GetString()).EndsWith("is outside the folders of access.agentReadFolders.");
    }

    /// <summary>The parameters of <c>sample.import</c>.</summary>
    /// <param name="paths">The paths.</param>
    /// <returns>The JSON.</returns>
    private static string _Paths(params string[] paths) => JsonSerializer.Serialize(new { paths });

    /// <summary>The parameters of <c>files.list</c>.</summary>
    /// <param name="path">The folder.</param>
    /// <returns>The JSON.</returns>
    private static string _List(string path) => JsonSerializer.Serialize(new { path });

    /// <summary>Creates a directory link: a symbolic link, or a junction where Windows refuses symbolic links without
    /// the privilege.</summary>
    /// <param name="link">The link path.</param>
    /// <param name="target">The target folder.</param>
    /// <exception cref="InvalidOperationException">Neither could be created (reported, never skipped).</exception>
    private static void _CreateLink(string link, string target)
    {
        try
        {
            _ = Directory.CreateSymbolicLink(link, target);
            return;
        }
        catch (Exception exception) when (OperatingSystem.IsWindows()
            && exception is IOException or UnauthorizedAccessException)
        {
            // Windows without the symbolic-link privilege: a junction needs none.
        }

        ProcessStartInfo start = new("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput =
            true, RedirectStandardError = true };
        foreach (string argument in (string[])["/c", "mklink", "/J", link, target])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0 || !Directory.Exists(link))
        {
            throw new InvalidOperationException(Invariant($"The junction {link} could not be created: {error}"));
        }
    }
}

/// <summary>The listing limit: at the limit listed, above it refused with the hit sentence, off pages
/// everything.</summary>
[Category("Slow")] // Slow by design: two in-process hosts and 10,251 files.
public sealed class FileListingLimitTests
{
    [Test, Property("Card", "TEST-POPUP-LIMIT-FILES")]
    public async Task AtLimitListedAboveRefusedOffPagesAll()
    {
        using TempFolder temp = new();
        string hundred = _Fill(Path.Combine(temp.Path, "hundred"), 100);
        string over = _Fill(Path.Combine(temp.Path, "over"), 101);
        string many = _Fill(Path.Combine(temp.Path, "many"), 10_050);

        await using (InProcessSample limited = await InProcessSample.StartAsync(arguments: ["--set", "ui.fileListEntries=100"]))
        {
            await limited.AcceptLicensesAsync();
            int listed = 0;
            string? cursor = null;
            do
            {
                (int status, JsonDocument page) = await limited.PostCommandAsync("files.list", JsonSerializer.Serialize(
                    new { path = hundred, cursor }));
                await Assert.That(status).IsEqualTo(200);
                JsonElement result = page.RootElement.GetProperty("result");
                listed += result.GetProperty("entries").GetArrayLength();
                cursor = result.TryGetProperty("cursor", out JsonElement next) && next.ValueKind == JsonValueKind.String
                    ? next.GetString()
                    : null;
            }
            while (cursor is not null);

            (int overStatus, JsonDocument refused) = await limited.PostCommandAsync("files.list", JsonSerializer.Serialize(
                new { path = over }));
            JsonElement error = refused.RootElement.GetProperty("error");

            await Assert.That(listed).IsEqualTo(100);
            await Assert.That(overStatus).IsNotEqualTo(200);
            await Assert.That(error.GetProperty("code").GetString()).IsEqualTo("LimitExceeded");
            await Assert.That(error.GetProperty("message").GetString()).Contains("ui.fileListEntries");
            await Assert.That(error.GetProperty("message").GetString()).Contains("100");
        }

        await using InProcessSample open = await InProcessSample.StartAsync(arguments: ["--set", "ui.fileListEntries=off"]);
        await open.AcceptLicensesAsync();
        int total = 0;
        string? more = null;
        do
        {
            (int status, JsonDocument page) = await open.PostCommandAsync("files.list", JsonSerializer.Serialize(new { path =
                many, cursor = more }));
            await Assert.That(status).IsEqualTo(200);
            JsonElement result = page.RootElement.GetProperty("result");
            total += result.GetProperty("entries").GetArrayLength();
            more = result.TryGetProperty("cursor", out JsonElement next) && next.ValueKind == JsonValueKind.String
                ? next.GetString()
                : null;
        }
        while (more is not null);

        await Assert.That(total).IsEqualTo(10_050);
    }

    /// <summary>A folder with <paramref name="count"/> empty files.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="count">The files.</param>
    /// <returns>The folder.</returns>
    private static string _Fill(string folder, int count)
    {
        _ = Directory.CreateDirectory(folder);
        for (int i = 0; i < count; i++)
        {
            File.WriteAllBytes(Path.Combine(folder, Invariant($"f{i:D5}.json")), []);
        }

        return folder;
    }
}
