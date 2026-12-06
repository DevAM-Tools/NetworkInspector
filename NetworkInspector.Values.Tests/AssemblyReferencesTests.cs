// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values.Tests;

/// <summary>The assembly boundary of the value types package: it references the runtime and the invariant text helper
/// only.</summary>
internal sealed class AssemblyReferencesTests
{
    #region Referenced assemblies

    [Test, Property("Card", "TEST-VALUES-INDEPENDENT")]
    public async Task TheValuesAssemblyReferencesOnlyTheRuntimeAndTheInvariantTextHelper()
    {
        System.Reflection.AssemblyName[] references = typeof(MacAddress).Assembly.GetReferencedAssemblies();
        System.Collections.Generic.List<string> foreign = [];

        foreach (System.Reflection.AssemblyName reference in references)
        {
            string name = reference.Name ?? string.Empty;
            if (!_IsRuntimeAssembly(name) && name != "InvariantStringHelper")
            {
                foreign.Add(name);
            }
        }

        await Assert.That(foreign).IsEmpty();
    }

    /// <summary>Whether an assembly name belongs to the .NET runtime libraries.</summary>
    /// <param name="name">The simple assembly name.</param>
    /// <returns><see langword="true"/> for <c>System</c>, <c>System.*</c>, <c>netstandard</c>, and
    /// <c>mscorlib</c>.</returns>
    private static bool _IsRuntimeAssembly(string name) =>
        name == "System"
        || name.StartsWith("System.", StringComparison.Ordinal)
        || name == "netstandard"
        || name == "mscorlib";

    #endregion
}
