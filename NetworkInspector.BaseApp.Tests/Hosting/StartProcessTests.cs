// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The start of the sample as a real process: unusable settings folders, run overrides, and a taken
/// port.</summary>
[Category("Slow")] // Slow by design: every test starts the sample as a process.
public sealed class StartProcessTests
{
    /// <summary>No extra environment variables.</summary>
    private static readonly KeyValuePair<string, string>[] _NoEnvironment = [];

    /// <summary>The non-empty lines of a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The lines.</returns>
    private static string[] _Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries
        | StringSplitOptions.TrimEntries);

    [Test, Property("Card", "TEST-APP-START-FAILURE")]
    public async Task SettingsPathThatIsAFileExitsOne()
    {
        using TempFolder temp = new();
        string file = temp.Combine("not-a-folder.txt");
        await File.WriteAllTextAsync(file, "x");

        ProcessResult result = await RunningSample.RunToEndAsync(file, null, _NoEnvironment);

        string[] lines = _Lines(result.Error);
        await Assert.That(result.ExitCode).IsEqualTo(1);
        await Assert.That(lines.Length).IsEqualTo(1);
        await Assert.That(lines[0]).StartsWith(Invariant($"Settings folder {file} cannot be used: "));
    }

    [Test, Property("Card", "TEST-APP-START-OPTIONS")]
    public async Task SetOverrideIsCheckedAndNeverStored()
    {
        using TempFolder temp = new();
        string folder = temp.Combine("s");
        string profileFolder = Path.Combine(folder, "default");

        // The stored profile holds dark: a first run stores light, then dark.
        await using (RunningSample first = await RunningSample.StartInAsync(folder))
        {
            await first.AcceptLicensesAsync();
            await first.SetSettingAsync("ui.theme", "light");
            await first.SetSettingAsync("ui.theme", "dark");
        }

        SortedDictionary<string, string> stored = TempFolder.Snapshot(profileFolder);

        ProcessResult blue = await RunningSample.RunToEndAsync(folder, null, _NoEnvironment, "--set", "ui.theme=blue");
        string html;
        await using (RunningSample light = await RunningSample.StartInAsync(folder, "--set", "ui.theme=light"))
        {
            html = await light.Http.GetStringAsync(new Uri("/", UriKind.Relative));
        }

        await Assert.That(blue.ExitCode).IsEqualTo(2);
        await Assert.That(blue.Error).Contains("--set ui.theme: blue is not one of dark, light");
        await Assert.That(html).Contains("data-theme=\"light\"");
        await Assert.That(TempFolder.Snapshot(profileFolder)).IsEquivalentTo(stored);
        bool storedLight = stored.Values.Select(static value => Encoding.UTF8.GetString(Convert.FromBase64String(
            value)))
            .Any(static text => text.Contains("light", StringComparison.Ordinal));
        await Assert.That(storedLight).IsFalse();
    }

    [Test, Property("Card", "TEST-SETTINGS-RUN-OVERRIDE-UNKNOWN")]
    public async Task UnknownOrInvalidOverrideExitsTwoBeforeListening()
    {
        using TempFolder temp = new();
        string folder = temp.Combine("s");

        ProcessResult unknown = await RunningSample.RunToEndAsync(folder, null, _NoEnvironment, "--set", "ui.scal=120");
        SortedDictionary<string, string> before = TempFolder.Snapshot(Path.Combine(folder, "default"));
        ProcessResult range = await RunningSample.RunToEndAsync(folder, null, _NoEnvironment, "--set", "ui.scale=125");

        await Assert.That(unknown.ExitCode).IsEqualTo(2);
        await Assert.That(unknown.Error).Contains("Unknown setting ui.scal. Did you mean ui.scale?");
        await Assert.That(unknown.Output).DoesNotContain("http://");
        await Assert.That(range.ExitCode).IsEqualTo(2);
        await Assert.That(range.Error).Contains("--set ui.scale: 125 is not one of 90 %, 100 %, 110 %, 120 %, 130 %, 140 %, 150 %, 160 %, 170 %, 180 %, 190 %, 200 %");
        await Assert.That(range.Output).DoesNotContain("http://");
        await Assert.That(TempFolder.Snapshot(Path.Combine(folder, "default"))).IsEquivalentTo(before);
        await Assert.That(before.Keys.Any(static name => name.EndsWith(".json", StringComparison.Ordinal))).IsFalse();
    }

    [Test, Property("Card", "TEST-APP-PORT")]
    public async Task TakenPortFallsBackAndTwoProcessesShareSettings()
    {
        // A port the system just gave out stands for the preferred port: a fixed number may be taken by another
        // program.
        TcpListener held = new(IPAddress.Loopback, 0);
        held.Start();
        try
        {
            int preferred = ((IPEndPoint)held.LocalEndpoint).Port;
            string port = preferred.ToString(CultureInfo.InvariantCulture);
            using TempFolder temp = new();
            string folder = temp.Combine("s");
            await using RunningSample first = await RunningSample.StartInAsync(folder, "--port", port);
            await first.AcceptLicensesAsync();
            await using RunningSample second = await RunningSample.StartInAsync(folder, "--port", port);

            IReadOnlyList<string> messages = await first.MessageTextsAsync();
            await Assert.That(first.Root.Port).IsNotEqualTo(preferred);
            await Assert.That(second.Root.Port).IsNotEqualTo(preferred).And.IsNotEqualTo(first.Root.Port);
            await Assert.That(first.StandardOutput).Contains(first.Root.AbsoluteUri);
            await Assert.That(messages).Contains(Invariant($"Port {preferred} is taken; Sample Application uses {first.Root.Port}"));

            // Both processes write the shared profile; the file stays parseable and holds the last value.
            await Task.WhenAll(first.SetSettingAsync("ui.theme", "dark"), second.SetSettingAsync("ui.scale", "120"));
            await first.SetSettingAsync("ui.theme", "dark");
            await second.SetSettingAsync("ui.theme", "light");

            using JsonDocument appearance = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
                folder,
                SettingsStorageLayout.ProfilesFolderName,
                "default",
                "appearance.json")));
            await Assert.That(appearance.RootElement.GetProperty("ui.theme").GetProperty("name").GetString()).IsEqualTo("light");
        }
        finally
        {
            held.Stop();
            held.Dispose();
        }
    }
}
