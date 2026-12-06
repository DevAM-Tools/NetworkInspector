// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The active profile across real restarts.</summary>
[Category("Slow")] // Slow by design: four sample processes in a row.
public sealed class ProfileStartTests
{
    /// <summary>The active profile and the names that <c>profiles.list</c> answers.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The active name and every name.</returns>
    private static async Task<(string Active, string[] Names)> _ListAsync(RunningSample sample)
    {
        using JsonDocument list = await sample.PostCommandAsync("profiles.list", "{}");
        RunningSample.ThrowUnlessOk(list);
        JsonElement result = list.RootElement.GetProperty("result");
        return (result.GetProperty("active").GetString()!, [.. result.GetProperty("names").EnumerateArray().Select(static name =>
            name.GetString()!)]);
    }

    [Test, Property("Card", "TEST-PROFILE-ACTIVE")]
    public async Task ActiveProfileSurvivesRestartsAndProfileOptionIsOneRun()
    {
        using TempFolder temp = new();
        string folder = temp.Combine("s");
        (string Active, string[] Names) fresh;
        string stored;
        await using (RunningSample first = await RunningSample.StartInAsync(folder))
        {
            await first.AcceptLicensesAsync();
            fresh = await _ListAsync(first);
            stored = await File.ReadAllTextAsync(Path.Combine(folder, "active-profile.txt"));
            using JsonDocument created = await first.PostCommandAsync("profiles.create", "{\"name\":\"work\"}");
            RunningSample.ThrowUnlessOk(created);
            using JsonDocument switched = await first.PostCommandAsync("profiles.switch", "{\"name\":\"work\"}");
            RunningSample.ThrowUnlessOk(switched);
        }

        (string Active, string[] Names) restarted;
        await using (RunningSample second = await RunningSample.StartInAsync(folder))
        {
            restarted = await _ListAsync(second);
        }

        (string Active, string[] Names) chosen;
        await using (RunningSample third = await RunningSample.StartInAsync(folder, "--profile", "default"))
        {
            chosen = await _ListAsync(third);
        }

        (string Active, string[] Names) again;
        await using (RunningSample fourth = await RunningSample.StartInAsync(folder))
        {
            again = await _ListAsync(fourth);
        }

        await Assert.That(fresh.Active).IsEqualTo("default");
        await Assert.That(fresh.Names).IsEquivalentTo(["default"]);
        await Assert.That(stored).IsEqualTo("default");
        await Assert.That(restarted.Active).IsEqualTo("work");
        await Assert.That(chosen.Active).IsEqualTo("default");
        await Assert.That(again.Active).IsEqualTo("work");
    }
}

/// <summary>The token exists only in memory and on standard output; a restart forgets it and every session.</summary>
[Category("Slow")] // Slow by design: two sample processes on one settings folder.
public sealed class TokenProcessTests
{
    [Test, Property("Card", "TEST-AGENT-TOKEN-ABSENT")]
    public async Task NoFileHoldsTheTokenAndARestartForgetsIt()
    {
        using TempFolder temp = new();
        string folder = temp.Combine("s");
        string[] arguments = ["--set", "access.requireToken=true", "--set", "commands.journalEnabled=true", "--set", "log.level=debug"];
        RunningSample first = await RunningSample.StartInAsync(folder, arguments);
        string firstToken = first.Token!;
        await first.AcceptLicensesAsync();
        using (JsonDocument created = await first.PostCommandAsync("profiles.create", "{\"name\":\"work\"}"))
        {
            RunningSample.ThrowUnlessOk(created);
        }

        // The start link of the first run gives this client its session cookie.
        using HttpClient browser = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        using HttpResponseMessage entered = await browser.GetAsync(first.Address);
        string cookie = entered.Headers.GetValues("Set-Cookie").First().Split(';')[0];

        // One attached command-line call with the token piped in, then a rotation from the attached command line.
        ProcessResult attached = await first.RunVerbAsync(firstToken + "\n", "run", "app.status", "--token-stdin", "--json");
        Task<string> nextToken = first.NextTokenAsync();
        ProcessResult rotation = await first.RunVerbAsync(firstToken + "\n", "run", "access.token.rotate", "--token-stdin");
        string rotatedToken = await nextToken;
        await Assert.That(attached.ExitCode).IsEqualTo(0).Because(attached.Error);
        await Assert.That(rotation.ExitCode).IsEqualTo(0).Because(rotation.Error);
        await Assert.That(rotatedToken).IsNotEqualTo(firstToken);

        // The restart ends the first run through app.exit (with the rotated token).
        await using RunningSample second = await first.RestartAsync();
        string secondToken = second.Token!;
        using HttpRequestMessage oldToken = new(HttpMethod.Get, new Uri(second.Root, "api/status"));
        oldToken.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", firstToken);
        using HttpResponseMessage oldTokenAnswer = await browser.SendAsync(oldToken);
        using HttpRequestMessage oldCookie = new(HttpMethod.Get, second.Root);
        oldCookie.Headers.Add("Cookie", cookie);
        using HttpResponseMessage oldCookieAnswer = await browser.SendAsync(oldCookie);
        string oldCookiePage = await oldCookieAnswer.Content.ReadAsStringAsync();

        await Assert.That((int)entered.StatusCode).IsEqualTo(302);
        await Assert.That(cookie).StartsWith("ni-session=");
        await Assert.That(secondToken).IsNotEqualTo(firstToken);
        await Assert.That((int)oldTokenAnswer.StatusCode).IsEqualTo(401);
        await Assert.That(oldCookiePage).Contains("data-access-page");
        string records = AttachRecords.Folder(SampleApplication.CreateIdentity());
        foreach (string token in (string[])[firstToken, rotatedToken, secondToken])
        {
            await Assert.That(NetworkInspector.BaseApp.Tests.Access.AccessGateTests.FileHolding(folder, token))
                .IsNull();
            await Assert.That(Directory.Exists(records)
                ? NetworkInspector.BaseApp.Tests.Access.AccessGateTests.FileHolding(records, token)
                : null).IsNull();
        }

        await Assert.That(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Any(static file => Path.GetFileName(file).Contains("token", StringComparison.OrdinalIgnoreCase))).IsFalse();
    }
}

/// <summary>A job that ignores its cancel does not hold the exit.</summary>
[Category("Slow")] // Slow by design: a sample process with a plugin and a one-second stop wait.
public sealed class StopProcessTests
{
    [Test, Property("Card", "TEST-JOBS-STOP-ALL")]
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task StubbornJobIsLeftAfterTheWaitAndNamed()
    {
        await using RunningSample sample = await RunningSample.StartAsync("--set", "jobs.stopWait=1 s",
            "--set", TestPluginFolders.PathsOverride(TestPluginFolders.Of("AgentTestPlugin")));
        await sample.AcceptLicensesAsync();
        using (JsonDocument started = await sample.PostCommandAsync("test.job.start", "{\"name\":\"Stubborn\",\"ignoreCancel\":true}"))
        {
            RunningSample.ThrowUnlessOk(started);
        }

        long start = Stopwatch.GetTimestamp();
        using (JsonDocument exit = await sample.PostCommandAsync("app.exit", "{}", "confirm=true"))
        {
            RunningSample.ThrowUnlessOk(exit);
        }

        int code = await sample.WaitForExitAsync(TimeSpan.FromSeconds(10));
        TimeSpan took = Stopwatch.GetElapsedTime(start);
        IReadOnlyList<string> lines = InProcessSample.LogLines(Path.Combine(sample.SettingsPath, "logs"));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(took).IsLessThan(TimeSpan.FromSeconds(5));
        await Assert.That(lines.Any(static line => line.Contains("(Stubborn) did not end", StringComparison.Ordinal)
            && line.Contains("jobs.stopWait", StringComparison.Ordinal))).IsTrue();
    }
}

/// <summary>Two processes write one log folder with whole lines and rotation, without blocking the emitters.</summary>
[Category("Slow")] // Slow by design: two sample processes emit 10,000 messages each.
[NotInParallel] // A timing card (the longest emit): it holds only without other tests loading the machine.
public sealed class LogFileProcessTests
{
    /// <summary>Measured emit rounds per process after the warm-up; the check uses the best round (a timing test under
    /// load).</summary>
    private const int _MeasuredRounds = 3;

    /// <summary>A line of the log file: a UTC time with a fraction, then the level.</summary>
    private static readonly System.Text.RegularExpressions.Regex _Line =
        new(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d+\+00:00 \S+ ", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Emits 10,000 messages in one process and answers the longest single emit in microseconds.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="prefix">The text prefix.</param>
    /// <returns>The longest emit.</returns>
    private static async Task<long> _EmitAsync(RunningSample sample, string prefix)
    {
        using JsonDocument answer = await sample.PostCommandAsync("test.messages.emit", Invariant($"{{\"count\":10000,\"prefix\":\"{prefix}\"}}"));
        RunningSample.ThrowUnlessOk(answer);
        return answer.RootElement.GetProperty("result").GetProperty("longestMicroseconds").GetInt64();
    }

    [Test, Property("Card", "TEST-LOG-FILE")]
    public async Task TwoProcessesWriteWholeLinesAndRotate()
    {
        using TempFolder temp = new();
        string folder = temp.Combine("s");
        string[] arguments = ["--set", "log.fileSize=64 KiB", "--set", "log.files=1000",
            "--set", TestPluginFolders.PathsOverride(TestPluginFolders.Of("AgentTestPlugin"))];
        long[] longest;
        int[] ids;
        await using (RunningSample first = await RunningSample.StartInAsync(folder, arguments))
        {
            await first.AcceptLicensesAsync();
            await using RunningSample second = await RunningSample.StartInAsync(folder, arguments);
            ids = [first.ProcessId, second.ProcessId];

            // The emit command belongs to a test plugin: each process loads it after its port answers.
            await Task.WhenAll(first.WaitPluginsSettledAsync(), second.WaitPluginsSettledAsync());

            // A first round grows the message list to its size (a one-time copy under the hub's lock at 8,192 entries,
            // measured
            // at 1 to 5 ms); the measured rounds are the steady state, where only the disk could block an emitter.
            _ = await Task.WhenAll(_EmitAsync(first, "warm"), _EmitAsync(second, "warm"));

            // The longest single emit is a tail latency: [NotInParallel] keeps this module's tests away, but other test
            // modules of
            // the default run still load the machine, and one preemption of an emitting thread exceeds 1 ms. An emitter
            // that
            // blocks on the disk does so in every round, so the check takes the best of three rounds (tech-test.md §
            // Allocation
            // tests: measure in several rounds, assert on the smallest).
            longest = new long[_MeasuredRounds];
            for (int round = 0; round < _MeasuredRounds; round++)
            {
                long[] perProcess = await Task.WhenAll(_EmitAsync(first, "first"), _EmitAsync(second, "second"));
                longest[round] = perProcess.Max();
            }
        }

        string[] files = [.. Directory.EnumerateFiles(Path.Combine(folder, "logs"), "*.log")];
        IReadOnlyList<string> lines = InProcessSample.LogLines(Path.Combine(folder, "logs"));

        // A full queue drops lines by design (the emitter never waits for the disk); both processes must still be in
        // the files.
        await Assert.That(lines.Any(static line => line.Contains(" first ", StringComparison.Ordinal))).IsTrue();
        await Assert.That(lines.Any(static line => line.Contains(" second ", StringComparison.Ordinal))).IsTrue();
        await Assert.That(lines.All(static line => _Line.IsMatch(line))).IsTrue();
        foreach (int id in ids)
        {
            string stem = Invariant($"-{id}");
            await Assert.That(files.Any(file => Path.GetFileName(file).EndsWith(stem + ".1.log", StringComparison.Ordinal)))
                .IsTrue();
        }

        await Assert.That(longest.Min()).IsLessThanOrEqualTo(1_000L);
    }
}

/// <summary>A thread a plugin created that throws ends the process with one named line.</summary>
[Category("Slow")] // Slow by design: a sample process that is ended by an unhandled exception.
public sealed class PluginCrashProcessTests
{
    [Test]
    public async Task ThreadThatThrowsInPluginEndsProcessWithOneNamedErrorLine()
    {
        await using RunningSample sample = await RunningSample.StartAsync("--set", TestPluginFolders.PathsOverride(
            TestPluginFolders.Of("AgentTestPlugin")));
        await sample.AcceptLicensesAsync();
        try
        {
            using JsonDocument crash = await sample.PostCommandAsync("test.plugin.crash", "{}");
        }
        catch (HttpRequestException)
        {
            // The process may end before the answer is written: a reset connection is fine.
        }

        int code = await sample.WaitForExitAsync(TimeSpan.FromSeconds(10));
        const string Start = "Unhandled exception, the application ends now: System.InvalidOperationException: Crash on a thread the plugin created";
        string[] errorLines = [.. sample.StandardError.Split('\n', StringSplitOptions.TrimEntries)
            .Where(static line => line.StartsWith(Start, StringComparison.Ordinal))];
        IReadOnlyList<string> logLines = InProcessSample.LogLines(Path.Combine(sample.SettingsPath, "logs"));

        await Assert.That(code).IsNotEqualTo(0);
        await Assert.That(errorLines.Length).IsEqualTo(1);
        await Assert.That(errorLines[0]).Contains("Agent test plugin (testplugins.agent)");
        await Assert.That(logLines.Any(static line => line.Contains(" Error ", StringComparison.Ordinal) && line.Contains(
            Start, StringComparison.Ordinal)))
            .IsTrue();
    }
}

/// <summary>The license hash follows the licenses, not the paths, the language, or the start mode.</summary>
[Category("Slow")] // Slow by design: five sample processes.
public sealed class LicenseHashProcessTests
{
    /// <summary>Starts the sample on a fresh folder with plugin folders and reads the hash and the entries.</summary>
    /// <param name="temp">The test's temporary folder.</param>
    /// <param name="name">The settings folder name.</param>
    /// <param name="extra">More arguments.</param>
    /// <param name="plugins">Plugin folders.</param>
    /// <returns>The hash and the raw answer.</returns>
    private static async Task<(string Hash, string Answer)> _HashAsync(TempFolder temp, string name, string[] extra,
        params string[] plugins)
    {
        await using RunningSample sample = await RunningSample.StartInAsync(temp.Combine(name), [.. extra, "--set",
            TestPluginFolders.PathsOverride(plugins)]);
        using JsonDocument read = await sample.PostCommandAsync("license.read", "{}");
        RunningSample.ThrowUnlessOk(read);
        return (read.RootElement.GetProperty("result").GetProperty("hash").GetString()!, read.RootElement.GetRawText());
    }

    [Test, Property("Card", "TEST-LICENSE-HASH")]
    public async Task HashIgnoresFolderLanguageAndModeButSeesPluginsAndTexts()
    {
        using TempFolder temp = new();
        string p1 = TestPluginFolders.CopyTo("SamplePlugin", temp.Combine("p1"));
        string p2 = temp.Combine("p2");
        Directory.Move(p1, p2);
        string moved = TestPluginFolders.CopyTo("SamplePlugin", temp.Combine("p1"));

        (string Hash, string Answer) first = await _HashAsync(temp, "a", ["--set", "ui.language=en"], moved);
        (string Hash, string Answer) relocated = await _HashAsync(temp, "b", ["--set", "ui.language=de", "--no-ui"], p2);
        (string Hash, string Answer) more = await _HashAsync(temp, "c", [], moved, TestPluginFolders.Of("LicenseVariantA"));
        (string Hash, string Answer) unstated = await _HashAsync(temp, "d", [], moved, TestPluginFolders.Of("LicenseVariantNoInventory"));
        (string Hash, string Answer) otherText = await _HashAsync(temp, "e", [], moved, TestPluginFolders.Of("LicenseVariantB"));

        await Assert.That(relocated.Hash).IsEqualTo(first.Hash);
        await Assert.That(more.Hash).IsNotEqualTo(first.Hash);
        await Assert.That(unstated.Hash).IsNotEqualTo(first.Hash);
        await Assert.That(unstated.Answer).Contains("not stated");
        await Assert.That(otherText.Hash).IsNotEqualTo(first.Hash).And.IsNotEqualTo(more.Hash);
    }
}
