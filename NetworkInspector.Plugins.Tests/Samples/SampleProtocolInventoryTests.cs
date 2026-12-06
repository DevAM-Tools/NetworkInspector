// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The license inventory the build embeds in <c>Sample.Protocol.dll</c>: its own entry, without host-provided
/// files.</summary>
internal sealed class SampleProtocolInventoryTests
{
    /// <summary>The assemblies the application provides at run time; the plugin references them with
    /// <c>Private="false"</c>.</summary>
    private static readonly string[] _HostProvided =
    [
        "NetworkInspector.Plugins", "NetworkInspector.Plugins.Abstractions", "NetworkInspector.Core", "NetworkInspector.Settings",
        "NetworkInspector.Limits", "NetworkInspector.Values",
    ];

    [Test]
    public async Task TheSampleInventoryHoldsItsOwnEntryAndLeavesTheHostProvidedFilesOut()
    {
        bool read = LicenseInventory.TryReadEmbedded(typeof(SampleProtocolPlugin).Assembly, 4 * 1024 * 1024,
            out LicenseInventory? inventory,
            out string? problem);

        await Assert.That(read).IsTrue();
        await Assert.That(problem).IsNull();
        LicenseInventory embedded = Expect.NotNull(inventory);
        LicenseEntry own = embedded.Entries.Single(static entry => entry.Kind == LicenseEntryKind.Plugin);
        await Assert.That(own.Name + ":" + own.Version + ":" + own.License).IsEqualTo("Sample.Protocol:0.1.0:MIT");

        // The host-provided closure is accepted with the application's inventory, never with the plugin's.
        foreach (string name in _HostProvided)
        {
            await Assert.That(embedded.Entries.Any(entry => string.Equals(entry.Name, name, StringComparison.Ordinal)))
                .IsFalse();
        }
    }
}
