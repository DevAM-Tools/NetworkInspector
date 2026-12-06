// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>
/// <c>ni</c> and its plugins on the generic plugin system: the built-ins and the sample are listed with their licenses,
/// and the
/// sample's capture converts and exports byte for byte as the baseline recorded before the plugin system changed.
/// </summary>
[Category("Slow")] // Slow by design: runs ni in process four times.
internal sealed class CliPluginsSameSystemTests
{
    /// <summary>The plugins the list must show loaded with the license <c>MIT</c>, in no particular order.</summary>
    private static readonly string[] _Expected =
    [
        "NetworkInspector.StandardProtocols", "NetworkInspector.FileSources", "NetworkInspector.RandomSource",
        "NetworkInspector.LiveSource", "NetworkInspector.Exporters",
        "Sample.Protocol",
    ];

    [Test, Property("Card", "TEST-PLUGIN-NI-SAME-SYSTEM")]
    public async Task TheBuiltInsAndTheSampleAreListedWithLicensesAndTheSampleOutputIsUnchanged()
    {
        using CliSandbox sandbox = new();
        await sandbox.SetPluginPathsAsync(sandbox.CopyPlugin("Sample.Protocol", "sample"));
        string capture = sandbox.Combine("sample.pcapng");
        string text = sandbox.Combine("sample.txt");

        CliResult list = await sandbox.RunAsync("plugins", "list");
        CliResult convert = await sandbox.RunAsync("convert", "SampleGen:count=10", "-o", capture);
        CliResult export = await sandbox.RunAsync("export", capture, "-o", text, "-f", "SampleText");

        // Every plugin of ni runs on the one loader and shows the license of its embedded inventory.
        await Assert.That(list.Exit).IsEqualTo(0);
        foreach (string name in _Expected)
        {
            string row = list.OutLines.Single(line => line.StartsWith(name + "  ", StringComparison.Ordinal));
            await Assert.That(row).Contains("  networkinspector  Loaded  -  ");
            await Assert.That(row).Contains("  MIT  load ");
        }

        // The sample protocol parses as before: both outputs equal the baseline byte for byte.
        await Assert.That(convert.Exit).IsEqualTo(0);
        await Assert.That(export.Exit).IsEqualTo(0);
        string expected = Path.Combine(AppContext.BaseDirectory, "Expected", "sample-protocol");
        await Assert.That(await File.ReadAllBytesAsync(capture)).IsEquivalentTo(await File.ReadAllBytesAsync(Path
            .Combine(expected, "sample.pcapng")),
            CollectionOrdering.Matching);
        await Assert.That(await File.ReadAllBytesAsync(text)).IsEquivalentTo(await File.ReadAllBytesAsync(Path.Combine(
            expected, "sample.txt")),
            CollectionOrdering.Matching);
    }
}
