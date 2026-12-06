// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>The columns of <c>ni plugins list</c>: required host, kinds, license, contribution order, a superseded row,
/// and dependencies.</summary>
[Category("Slow")] // Slow by design: runs ni in process twice.
internal sealed class PluginsCommandTests
{
    /// <summary>File name of the test plugin assembly.</summary>
    private const string _TestPluginsName = "NetworkInspector.Plugins.Tests.TestPlugins";

    [Test]
    public async Task TheRowsShowRequiredHostKindsLicenseAndASupersededReason()
    {
        using CliSandbox sandbox = new();
        string sample = sandbox.CopyPlugin("Sample.Protocol", "sample");
        string testPlugins = sandbox.CopyPlugin(_TestPluginsName, "test-plugins");
        await sandbox.SetPluginPathsAsync(sample, testPlugins);

        CliResult text = await sandbox.RunAsync("plugins", "list");
        CliResult json = await sandbox.RunAsync("plugins", "list", "--json");

        // Text: no requirement is a dash, the kind column names networkinspector, the license is the inventory's own
        // entry.
        string sampleRow = text.OutLines.Single(static line => line.StartsWith("Sample.Protocol  ", StringComparison.Ordinal));
        await Assert.That(sampleRow).StartsWith("Sample.Protocol  0.1.0  -  networkinspector  Loaded  -  ");
        await Assert.That(sampleRow).Contains("  MIT  load ");
        await Assert.That(sampleRow).EndsWith("Protocol 2, Heuristic 1, PostParser 1, Setting 1, Source 1, Exporter 1");
        string superseded = text.OutLines.Single(static line => line.StartsWith("Test.Healthy  ", StringComparison.Ordinal)
            && line.Contains("  Skipped  ", StringComparison.Ordinal));
        await Assert.That(superseded).Contains("  Skipped  the same version was found first at ");

        // JSON: the same facts as properties.
        using JsonDocument document = JsonDocument.Parse(json.Out);
        JsonElement plugin = document.RootElement.GetProperty("plugins").EnumerateArray()
            .Single(static element => element.GetProperty("name").GetString() == "Sample.Protocol");
        await Assert.That(plugin.GetProperty("requiresHost").GetString()).IsEqualTo(string.Empty);
        await Assert.That(plugin.GetProperty("kinds").EnumerateArray().Single().GetString()).IsEqualTo("networkinspector");
        await Assert.That(plugin.GetProperty("license").GetString()).IsEqualTo("MIT");
        await Assert.That(plugin.GetProperty("contributions").EnumerateObject().Select(static kind => kind.Name).ToArray())
            .IsEquivalentTo(["Protocol", "Heuristic", "PostParser", "Setting", "Source", "Exporter"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ARowWithoutLicenseInventoryStatesNoLicense()
    {
        using CliSandbox sandbox = new();
        string missing = sandbox.Combine("missing");
        await sandbox.SetPluginPathsAsync(missing);

        CliResult text = await sandbox.RunAsync("plugins", "list");

        // The failed row of a missing path carries no inventory, so its license column says so.
        string row = text.OutLines.Single(line => line.Contains("  " + missing + "  ", StringComparison.Ordinal));
        await Assert.That(row).StartsWith("missing  -  -  -  Failed  Configured plugin path not found.  ");
        await Assert.That(row).Contains("  not stated  load ");
    }

    [Test]
    public async Task TheJsonDependenciesAreThePluginDependencyEntriesWithTheirHolder()
    {
        using CliSandbox sandbox = new();

        CliResult json = await sandbox.RunAsync("plugins", "list", "--json");

        using JsonDocument document = JsonDocument.Parse(json.Out);
        JsonElement exporters = document.RootElement.GetProperty("plugins").EnumerateArray()
            .Single(static element => element.GetProperty("name").GetString() == "NetworkInspector.Exporters");
        JsonElement[] dependencies = [.. exporters.GetProperty("dependencies").EnumerateArray()];
        JsonElement lz4 = dependencies.Single(static element => element.GetProperty("name").GetString() == "K4os.Compression.LZ4");
        await Assert.That(lz4.GetProperty("version").GetString()).IsEqualTo("1.3.8");
        await Assert.That(lz4.GetProperty("license").GetString()).IsEqualTo("MIT");
        await Assert.That(lz4.GetProperty("holder").GetString()).IsEqualTo("Copyright (c) 2017 Milosz Krajewski");
        await Assert.That(lz4.GetProperty("link").GetString()).IsEqualTo("https://github.com/MiloszKrajewski/K4os.Compression.LZ4");

        // The plugin's own entry is the license column, never a dependency.
        await Assert.That(dependencies.Any(static element => element.GetProperty("name").GetString() == "NetworkInspector.BuiltInPlugins")).IsFalse();
    }
}
