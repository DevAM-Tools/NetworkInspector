// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.PluginHosting;

/// <summary>The plugin scan through the composition: each configured file is inspected once.</summary>
[Category(
    "Slow")] // Slow by design: every test composes the whole core with a settings folder, a log file, and a plugin scan.
internal sealed class PluginScanCompositionTests
{
    [Test, Property("Card", "TEST-PLUGIN-PATHS-ONCE")]
    public async Task FolderFileAndRepeatedFolderInspectEachFileOnce()
    {
        using TempFolder temp = new();
        string folder = Path.Combine(temp.Path, "a");
        _ = Directory.CreateDirectory(folder);
        string source = typeof(PathsPlugin).Assembly.Location;
        string p = Path.Combine(folder, "P.dll");
        string q = Path.Combine(folder, "Q.dll");
        File.Copy(source, p);
        File.Copy(source, q);
        string[] paths = [folder, p, folder + Path.DirectorySeparatorChar];
        using TempFolder settings = new();

        await using CoreComposition core = await TestComposition.BuildAsync(settings.Path, TestComposition
            .WithTestKindOnly,
            overrides: [new RunOverride("plugins.paths", JsonSerializer.Serialize(paths))]);

        // One row per entry type of each file; the rows of Q.dll are skipped as same-name duplicates of P.dll.
        int entryTypes = typeof(PathsPlugin).Assembly.GetTypes().Count(static type => type.IsDefined(
            typeof(PluginEntryAttribute), inherit: false));
        string[] files = [.. core.Plugins.Scan.Plugins.Select(static plugin => Path.GetFileName(plugin.Path)).Distinct(
            StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)];
        await Assert.That(files).IsEquivalentTo(["P.dll", "Q.dll"], CollectionOrdering.Matching);
        await Assert.That(core.Plugins.Scan.Plugins.Count).IsEqualTo(2 * entryTypes);
        await Assert.That(core.Plugins.Scan.Summary.CandidateFiles).IsEqualTo(2);
        await Assert.That(core.Plugins.Scan.Summary.InspectedFiles).IsEqualTo(2);
    }
}
