// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs.Tests;

/// <summary>The assembly boundary of the jobs library: what it references and that it shows no internals.</summary>
internal sealed class AssemblyReferencesTests
{
    #region Referenced assemblies

    [Test, Property("Card", "TEST-JOBS-INDEPENDENT")]
    public async Task TheJobsAssemblyReferencesOnlyTheRuntimeAndTheLimitsLibrary()
    {
        string[] names = [.. typeof(JobManager).Assembly.GetReferencedAssemblies().Select(reference => reference.Name
            ?? string.Empty)];

        string[] foreign = [.. names.Where(name => !_IsRuntimeAssembly(name) && name != "NetworkInspector.Limits")];

        await Assert.That(names).Contains("NetworkInspector.Limits");
        await Assert.That(foreign).IsEmpty();
    }

    /// <summary>Whether an assembly name belongs to the .NET runtime libraries.</summary>
    /// <param name="name">The simple assembly name.</param>
    /// <returns><see langword="true"/> for <c>System</c>, <c>System.*</c>, <c>Microsoft.*</c>, <c>netstandard</c>, and
    /// <c>mscorlib</c>.</returns>
    private static bool _IsRuntimeAssembly(string name) =>
        name == "System"
        || name.StartsWith("System.", StringComparison.Ordinal)
        || name.StartsWith("Microsoft.", StringComparison.Ordinal)
        || name == "netstandard"
        || name == "mscorlib";

    #endregion

    #region Internals

    [Test]
    public async Task TheJobsAssemblyShowsNoInternals()
    {
        InternalsVisibleToAttribute[] friends = [.. typeof(JobManager).Assembly
            .GetCustomAttributes<InternalsVisibleToAttribute>()];

        await Assert.That(friends).IsEmpty();
    }

    #endregion
}
