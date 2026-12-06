// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The host requirement attribute keeps the minimum and the optional exclusive maximum as written.</summary>
internal sealed class PluginRequiresHostAttributeTests
{
    [Test]
    public async Task MinimumIsTheConstructorArgument() =>
        await Assert.That(new PluginRequiresHostAttribute("2.0.0").Minimum).IsEqualTo("2.0.0");

    [Test]
    public async Task MaximumDefaultsToNull() =>
        await Assert.That(new PluginRequiresHostAttribute("2.0.0").MaximumExclusive).IsNull();

    [Test]
    public async Task MaximumIsSettable() =>
        await Assert.That(new PluginRequiresHostAttribute("2.0.0") { MaximumExclusive = "3.0.0" }.MaximumExclusive).IsEqualTo("3.0.0");
}
