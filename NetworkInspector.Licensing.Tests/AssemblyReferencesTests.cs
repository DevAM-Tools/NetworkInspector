// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>The assembly boundary of the licensing assemblies: what they reference and that no internals are
/// exposed.</summary>
internal sealed class AssemblyReferencesTests
{
    #region Referenced assemblies

    [Test]
    public async Task TheLicensingAssemblyReferencesOnlyTheRuntime()
    {
        string[] names = [.. typeof(LicenseInventory).Assembly.GetReferencedAssemblies().Select(reference => reference
            .Name ?? string.Empty)];

        string[] foreign = [.. names.Where(name => !(name == "System" || name.StartsWith("System.", StringComparison.Ordinal)
            || name == "netstandard" || name == "mscorlib"))];

        await Assert.That(foreign).IsEmpty();
    }

    #endregion

    #region Internals

    [Test]
    public async Task TheLicensingAssembliesExposeNoInternalsVisibleTo()
    {
        string[] runtimeFriends = [.. typeof(LicenseInventory).Assembly
            .GetCustomAttributes<InternalsVisibleToAttribute>()
            .Select(static attribute => attribute.AssemblyName)];
        string[] buildFriends = [.. typeof(LicenseBuildCli).Assembly
            .GetCustomAttributes<InternalsVisibleToAttribute>()
            .Select(static attribute => attribute.AssemblyName)];

        await Assert.That(runtimeFriends).IsEmpty();
        await Assert.That(buildFriends).IsEmpty();
    }

    #endregion
}
