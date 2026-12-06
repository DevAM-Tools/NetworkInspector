// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Docs;

/// <summary>The plugin of the plugin guide § 14 builds, loads from a flat folder, and shows its licenses.</summary>
/// <remarks>
/// Release gate: builds the guide's plugin; never in the default run. Sync: docs/plugins/guide.md § 14.3 and § 14.4
/// (the
/// build command, the three files, the folder rule, the Plugins and Licenses rows).</remarks>
[Explicit]
[Property("Gate", "release")]
[Category("Slow")] // Slow by design: a dotnet build and a whole application in process.
[NotInParallel("sample-plugin-build")]
public sealed class PluginGuideTests
{
    /// <summary>Runs <c>dotnet build</c> of the guide's plugin; one argument per entry, no shell.</summary>
    /// <param name="project">The project file.</param>
    /// <returns>The exit code and the output.</returns>
    private static async Task<(int Code, string Output)> _BuildAsync(string project)
    {
        ProcessStartInfo start = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in (string[])["build", project, "-c", "Release", "-nologo", "--disable-build-servers"])
        {
            start.ArgumentList.Add(argument);
        }

        // The child loses the MSBuild variables of the test host, so it runs a clean SDK build.
        _ = start.Environment.Remove("MSBuildSDKsPath");
        _ = start.Environment.Remove("MSBUILD_EXE_PATH");
        _ = start.Environment.Remove("MSBuildExtensionsPath");
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("dotnet build did not start.");
        using CancellationTokenSource timeout = new(TimeSpan.FromMinutes(5));
        Task<string> output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, string.Concat(await output, await error));
    }

    [Test, Property("Card", "TEST-DOC-PLUGINS")]
    public async Task GuidePluginBuildsLoadsAndShowsLicenses()
    {
        // 14.3: build the plugin.
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "NetworkInspector.slnx")))
        {
            root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("The repository root was not found.");
        }

        string project = Path.Combine(root, "samples", "Sample.Application.Plugin", "Sample.Application.Plugin.csproj");
        (int built, string buildOutput) = await _BuildAsync(project);

        // 14.4: the three files directly inside one folder, no subfolder.
        // Not a TempFolder: the loaded plugin assembly stays mapped until the test process ends, so the folder cannot
        // be deleted
        // after the run; it lies in the system temp area, which the operating system cleans.
        string plugins = TestRunTemp.CreateFolder("ni-guide-plugin-").FullName;
        string output = Path.Combine(root, "samples", "Sample.Application.Plugin", "bin", "Release", "net10.0");
        foreach (string file in (string[])["Sample.Application.Plugin.dll", "Sample.Application.Plugin.Greeting.dll", "Sample.Application.Plugin.deps.json"])
        {
            File.Copy(Path.Combine(output, file), Path.Combine(plugins, file));
        }

        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", TestPluginFolders
            .PathsOverride(plugins)]);
        await sample.AcceptLicensesAsync();
        Stopwatch watch = Stopwatch.StartNew();
        while (!sample.Composition.Plugins.AllSettled && watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            // A bounded wait: the plugins start on the pool after the acceptance.
            await Task.Delay(20);
        }

        (int listed, JsonDocument listDocument) = await sample.PostCommandAsync("plugins.list", "{\"pageSize\":100}");
        (int read, JsonDocument licenseDocument) = await sample.PostCommandAsync("license.read", "{}");
        using JsonDocument list = listDocument;
        using JsonDocument licenses = licenseDocument;
        string listText = list.RootElement.GetRawText();
        string licenseText = licenses.RootElement.GetRawText();
        // The sample ships the same plugin in its application folder (§ 15): the scan keeps one copy, the first in path
        // order, and
        // lists the other skipped as the same version. The guide's folder was scanned either way; the loaded copy is
        // the row 14.4 shows.
        JsonElement[] samplePlugins = [.. list.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
            .Where(static item => item.GetProperty("name").GetString() == "sample.plugin")];
        JsonElement row = samplePlugins.Single(static item => item.GetProperty("state").GetString() == "loaded");
        JsonElement guideRow = samplePlugins.Single(item => item.GetProperty("path").GetString()!.StartsWith(plugins,
            StringComparison.OrdinalIgnoreCase));
        string guideState = guideRow.GetProperty("state").GetString()!;
        string? guideReason = guideRow.GetProperty("reason").GetString();
        JsonElement[] entries = [.. licenses.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()];
        bool pluginEntry = entries.Any(static entry => entry.GetProperty("name").GetString() == "Sample.Application.Plugin");
        JsonElement? greeting = entries.Cast<JsonElement?>().FirstOrDefault(static entry =>
            entry!.Value.GetProperty("name").GetString() == "Sample.Application.Plugin.Greeting");
        string version = row.GetProperty("version").GetString()!;
        string state = row.GetProperty("state").GetString()!;
        string kinds = row.GetProperty("kinds").GetRawText();
        string license = row.GetProperty("license").GetString()!;

        await Assert.That(built).IsEqualTo(0).Because(buildOutput);
        await Assert.That(listed).IsEqualTo(200);
        await Assert.That(read).IsEqualTo(200);
        await Assert.That(version).IsEqualTo("1.0.0");
        await Assert.That(state).IsEqualTo("loaded").Because(listText);
        await Assert.That(guideState == "loaded" || (guideState == "skipped" && guideReason!.StartsWith("the same version was found first at ",
            StringComparison.Ordinal))).IsTrue().Because(listText);
        await Assert.That(kinds).Contains("\"sample\"");
        await Assert.That(license).IsNotEmpty();
        await Assert.That(pluginEntry).IsTrue().Because(licenseText);
        await Assert.That(greeting).IsNotNull().Because(licenseText);
    }
}
