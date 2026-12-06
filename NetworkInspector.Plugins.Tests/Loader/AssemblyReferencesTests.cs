// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The generic plugin system names no application: the loader and the abstractions reference neither Core nor
/// Network Inspector's contract.</summary>
internal sealed class AssemblyReferencesTests
{
    /// <summary>The names of the assemblies an assembly references.</summary>
    private static string[] _References(System.Reflection.Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(static name => name.Name ?? string.Empty)];

    [Test]
    public async Task TheLoaderReferencesNoCoreAndNoNetworkInspectorContract()
    {
        string[] references = _References(typeof(PluginLoader).Assembly);

        await Assert.That(references).DoesNotContain("NetworkInspector.Core");
        await Assert.That(references).DoesNotContain("NetworkInspector.Plugins");
        await Assert.That(references).Contains("NetworkInspector.Plugins.Abstractions");
    }

    [Test]
    public async Task TheAbstractionsReferenceOnlyTheSettingsLibrary()
    {
        string[] references = [.. _References(typeof(IPluginModule).Assembly).Where(static name => name.StartsWith("NetworkInspector",
            StringComparison.Ordinal))];

        await Assert.That(references).IsEquivalentTo(["NetworkInspector.Settings"]);
    }
}
