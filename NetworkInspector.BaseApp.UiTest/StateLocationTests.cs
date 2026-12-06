// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest;

/// <summary>A run with <c>--settings-path</c> and every feature writes its state only below that folder and the attach
/// record; no file
/// holds the access token.</summary>
/// <remarks>Windows has no supported way to move the application data folder for one process, so the test compares
/// snapshots of
/// the real default location <c>%AppData%\SampleApplication</c> taken before and after the run instead of starting from
/// an empty
/// one. The desktop variant is the release gate's <see cref="StateLocationDesktopTests"/>.</remarks>
[Category("Slow")] // Slow by design: a sample process, a command line run, and file scans.
[NotInParallel("state-location")] // The snapshots of the default location must not see another run's files.
[RunOn(OS.Windows)]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
[ParallelLimiter<ProcessTestLimit>] // Process test: the subject is what the executable writes outside its folder.
public sealed class StateLocationTests : JourneyTest
{
    /// <summary>The default location of the sample's identity.</summary>
    private static readonly string _Default = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder
        .ApplicationData), "SampleApplication");

    /// <summary>Every file below a folder with its length and last write time, by relative path.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The snapshot; empty when the folder does not exist.</returns>
    private static Dictionary<string, (long Length, DateTime Written)> _Snapshot(string folder)
    {
        Dictionary<string, (long, DateTime)> files = new(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(folder))
        {
            return files;
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            FileInfo info = new(file);
            files[Path.GetRelativePath(folder, file)] = (info.Length, info.LastWriteTimeUtc);
        }

        return files;
    }

    /// <summary>Whether a file holds <paramref name="needle"/>; reads in bounded chunks and keeps the overlap between
    /// chunks.</summary>
    /// <param name="file">The file.</param>
    /// <param name="needle">The bytes.</param>
    /// <returns><see langword="true"/> when found; a file another process holds open is read through a shared
    /// handle.</returns>
    private static bool _Contains(string file, byte[] needle)
    {
        using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] buffer = new byte[(64 * 1024) + needle.Length];
        int kept = 0;
        int read;
        while ((read = stream.Read(buffer, kept, buffer.Length - kept)) > 0)
        {
            int filled = kept + read;
            if (buffer.AsSpan(0, filled).IndexOf(needle) >= 0)
            {
                return true;
            }

            // Keep the last needle-length bytes, so a match across two chunks is found.
            kept = Math.Min(needle.Length - 1, filled);
            buffer.AsSpan(filled - kept, kept).CopyTo(buffer);
        }

        return false;
    }

    /// <summary>The files below a folder that hold the token in UTF-8 or UTF-16.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="token">The token.</param>
    /// <returns>The relative paths.</returns>
    private static List<string> _FilesWithToken(string folder, string token)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(token);
        byte[] utf16 = Encoding.Unicode.GetBytes(token);
        List<string> found = [];
        if (!Directory.Exists(folder))
        {
            return found;
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            try
            {
                if (_Contains(file, utf8) || _Contains(file, utf16))
                {
                    found.Add(Path.GetRelativePath(folder, file));
                }
            }
            catch (IOException)
            {
                // A file the browser process holds exclusively (its lock file); it carries no data.
            }
        }

        return found;
    }

    [Test, Property("Card", "TEST-APP-STATE-LOCATION")]
    public async Task AllFilesStayBelowTheChosenFolders() => await RunAndCheckAsync(desktop: false);

    /// <summary>Whether a path below the default location lies in the WebView data folder.</summary>
    /// <param name="path">The path relative to the default location.</param>
    /// <returns><see langword="true"/> below <c>webview</c>.</returns>
    private static bool _IsWebView(string path) => path.StartsWith("webview" + Path.DirectorySeparatorChar, StringComparison
        .OrdinalIgnoreCase);

    /// <summary>Waits until the window's engine wrote below the WebView data folder (a new or changed file against
    /// <paramref name="before"/>); bounded, 60 s.</summary>
    /// <param name="before">The snapshot of the default location before the run.</param>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">The engine wrote nothing there within 60 s.</exception>
    /// <remarks>Polls: the engine is another process and raises no event this test can subscribe to. The data folder
    /// may exist from an
    /// earlier run, so only a write of this run counts.</remarks>
    private static async Task _WaitForWebViewWriteAsync(Dictionary<string, (long Length, DateTime Written)> before)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (!_Snapshot(_Default).Any(entry => _IsWebView(entry.Key)
            && (!before.TryGetValue(entry.Key, out (long Length, DateTime Written) old) || old != entry.Value)))
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(60))
            {
                throw new TimeoutException("The desktop window's engine wrote nothing below the WebView data folder within 60 s.");
            }

            await Task.Delay(250);
        }
    }

    /// <summary>Runs the sample process in a fresh working folder with every feature used, ends it, and checks where
    /// its files are.</summary>
    /// <param name="desktop">Whether the run uses <c>--desktop</c> (the release gate: the WebView data folder is then
    /// allowed below
    /// the identity's default location too).</param>
    /// <returns>A task.</returns>
    internal static async Task RunAndCheckAsync(bool desktop)
    {
        string working = TestRunTemp.CreateFolder("ni-state-working-").FullName;
        try
        {
            Dictionary<string, (long Length, DateTime Written)> before = _Snapshot(_Default);
            string settings;
            string token;
            List<string> tokenInSettings;
            string[] settingsFiles;
            int cli;
            string cliOutput;
            string[] arguments = ["--set", "commands.journalEnabled=true", "--set", "access.requireToken=true", .. desktop ? ["--desktop"] : Array.Empty<string>()];
            await using (RunningSample sample = await RunningSample.StartAppInAsync("SampleApplicationPath", [], working, arguments))
            {
                settings = sample.SettingsPath;
                token = sample.Token!;
                await sample.AcceptLicensesAsync();
                if (desktop)
                {
                    await _WaitForWebViewWriteAsync(before);
                }

                _ = await Shells.RunAsync(sample, "profiles.create", "{\"name\":\"second\"}");
                _ = await Shells.RunAsync(sample, "dashboard.move", "{\"widget\":1,\"index\":2}");

                // The command line, attached to the running instance, with the token on standard input.
                ProcessStartInfo start = new(RunningSample.SamplePath())
                {
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WorkingDirectory = working,
                };
                foreach (string argument in (string[])["run", "app.status", "--attach", "--token-stdin", "--settings-path", settings])
                {
                    start.ArgumentList.Add(argument);
                }

                using (Process verb = Process.Start(start) ?? throw new InvalidOperationException("The command line did not start."))
                {
                    await verb.StandardInput.WriteLineAsync(token);
                    verb.StandardInput.Close();
                    Task<string> output = verb.StandardOutput.ReadToEndAsync();
                    Task<string> error = verb.StandardError.ReadToEndAsync();
                    await verb.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
                    cli = verb.ExitCode;
                    cliOutput = string.Concat(await output, await error);
                }

                using (JsonDocument exit = await sample.PostCommandAsync("app.exit", "{}", "confirm=true"))
                {
                    RunningSample.ThrowUnlessOk(exit);
                }

                _ = await sample.WaitForExitAsync(TimeSpan.FromSeconds(30));

                // The settings folder before the harness deletes it.
                // Files and folders: a new profile is a folder that stays empty until one of its settings differs
                // (sparse saving).
                settingsFiles = [.. Directory.EnumerateFileSystemEntries(settings, "*", SearchOption.AllDirectories)
                    .Select(entry => Path.GetRelativePath(settings, entry))];
                tokenInSettings = _FilesWithToken(settings, token);
            }

            // The attach record is allowed below the default location; the WebView data folder only in desktop mode.
            Dictionary<string, (long Length, DateTime Written)> after = _Snapshot(_Default);
            string[] changed = [.. after
                .Where(entry => !before.TryGetValue(entry.Key, out (long Length, DateTime Written) old) || old != entry
                    .Value)
                .Select(static entry => entry.Key)];
            string[] outsideAllowed = [.. changed
                .Where(path => !path.StartsWith("run" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    && !(desktop && _IsWebView(path)))];
            int webViewWrites = changed.Count(_IsWebView);
            List<string> tokenInDefault = _FilesWithToken(_Default, token);
            string[] inWorking = Directory.EnumerateFileSystemEntries(working).ToArray();
            string list = string.Join(", ", settingsFiles);

            await Assert.That(cli).IsEqualTo(0).Because(cliOutput);
            await Assert.That(inWorking).IsEmpty();
            await Assert.That(outsideAllowed).IsEmpty();
            await Assert.That(desktop
                ? webViewWrites > 0
                : webViewWrites == 0).IsTrue().Because(string.Join(", ", changed));
            await Assert.That(settingsFiles.Any(static file => file.StartsWith("licenses" + Path.DirectorySeparatorChar + "accepted-",
                StringComparison.Ordinal)))
                .IsTrue().Because(list);
            await Assert.That(settingsFiles.Any(static file => file.StartsWith("logs" + Path.DirectorySeparatorChar,
                StringComparison.Ordinal)))
                .IsTrue().Because(list);
            await Assert.That(settingsFiles.Any(static file => file.EndsWith("ui-state.json", StringComparison.Ordinal))).IsTrue()
                .Because(list);
            await Assert.That(settingsFiles.Any(static file => file.Contains("second", StringComparison.Ordinal))).IsTrue()
                .Because(list);
            await Assert.That(settingsFiles.Any(static file => file.Contains("journal", StringComparison.OrdinalIgnoreCase)))
                .IsTrue().Because(list);
            await Assert.That(settingsFiles.Any(static file => file.Contains("token", StringComparison.OrdinalIgnoreCase)))
                .IsFalse().Because(list);
            await Assert.That(tokenInSettings).IsEmpty();
            await Assert.That(tokenInDefault).IsEmpty();
        }
        finally
        {
            try
            {
                Directory.Delete(working, recursive: true);
            }
            catch (IOException)
            {
                // A process of a run that failed (killed, not yet gone) may still hold the folder as its working
                // directory. The folder
                // stays below the run folder, which a later run removes (TestRunTemp), and the failure that ended the
                // run is reported
                // instead of this cleanup's. The empty working folder of a passing run is asserted above.
            }
        }
    }
}

/// <summary>The same check with <c>--desktop</c>: the real window's WebView keeps its data below the identity's default
/// location and
/// nothing else new lies outside the chosen folder.</summary>
/// <remarks>Release gate only: a real window takes the screen and the focus.</remarks>
[Explicit]
[Property("Gate", "release")]
[Category("Slow")] // Slow by design: a real desktop window, a command line run, and file scans.
[NotInParallel("desktop-webview")] // One WebView data folder per identity: one desktop run at a time.
[RunOn(OS.Windows)]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class StateLocationDesktopTests
{
    [Test, Property("Card", "TEST-APP-STATE-LOCATION")]
    public async Task DesktopRunKeepsItsWebViewDataBelowTheIdentity() => await StateLocationTests.RunAndCheckAsync(
        desktop: true);
}
