// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The entry attribute keeps its three values as written; the loader, not the attribute, judges
/// them.</summary>
internal sealed class PluginEntryAttributeTests
{
    [Test]
    public async Task PropertiesReturnTheConstructorArguments()
    {
        PluginEntryAttribute attribute = new("Vendor.Plugin", "Vendor plugin", "Decodes the vendor protocol.");

        await Assert.That(attribute.Name).IsEqualTo("Vendor.Plugin");
        await Assert.That(attribute.UiName).IsEqualTo("Vendor plugin");
        await Assert.That(attribute.Description).IsEqualTo("Decodes the vendor protocol.");
    }
}
