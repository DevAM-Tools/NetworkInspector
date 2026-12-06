// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>The quickstart of the package README, run as a test so that the documented code cannot go stale.</summary>
/// <remarks>
/// Sync: NetworkInspector.Licensing/README.md § Quickstart shows the body of <see cref="ReadAndHashTheInventory"/>
/// line by
/// line; the README writes to <see cref="Console.Out"/>, the test to a <see cref="StringWriter"/>. A change is made in
/// both.</remarks>
internal sealed class ReadmeQuickstartTests
{
    [Test, Property("Card", "TEST-DOC-README")]
    public async Task ReadAndHashTheInventory()
    {
        StringWriter output = new();

        // README quickstart begins
        LicenseInventory inventory = new([
            new LicenseEntry(LicenseEntryKind.Component, "Lib", "1.0", "MIT", "Copyright (c) Someone", "MIT license text", null, null),
        ]);

        using MemoryStream stream = new();
        inventory.Write(stream);
        stream.Position = 0;

        if (LicenseInventory.TryRead(stream, maxBytes: 16 * 1024 * 1024, out LicenseInventory? read,
            out string? problem))
        {
            output.WriteLine(LicenseHash.Short(LicenseHash.Compute(read.Entries)));
        }
        else
        {
            output.WriteLine(problem);
        }

        // README quickstart ends
        string printed = output.ToString().Trim();

        await Assert.That(printed).IsEqualTo(LicenseHash.Short(LicenseHash.Compute(inventory.Entries)));
        await Assert.That(printed.Length).IsGreaterThan(0);
    }
}
