// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Architecture;

/// <summary>The base assemblies reference no domain package of this repository.</summary>
/// <remarks>Sync: docs/architecture.md Overview (May depend on of the base rows).</remarks>
public sealed class BaseAssemblyReferencesTests
{
    /// <summary>The base assemblies, loaded through a type of each.</summary>
    internal static readonly Assembly[] BaseAssemblies =
    [
        typeof(CoreComposition).Assembly, typeof(BaseApplication).Assembly, typeof(DesktopExtensions).Assembly,
        typeof(JobManager).Assembly, typeof(LicenseInventory).Assembly, typeof(IPluginModule).Assembly,
        typeof(PluginLoader).Assembly,
    ];

    /// <summary>The repository packages a base assembly may reference: settings, limits, plugin, jobs, license, and
    /// base.</summary>
    private static readonly FrozenSet<string> _Allowed = new[]
    {
        "NetworkInspector.Settings", "NetworkInspector.Limits", "NetworkInspector.Plugins.Abstractions",
        "NetworkInspector.Plugins.Loader", "NetworkInspector.Jobs", "NetworkInspector.Licensing",
        "NetworkInspector.BaseApp.Core", "NetworkInspector.BaseApp", "NetworkInspector.BaseApp.Desktop",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The domain packages of Network Inspector; none may be in <see cref="_Allowed"/>.</summary>
    private static readonly string[] _Domain =
    [
        "NetworkInspector.Core", "NetworkInspector.Protocols", "NetworkInspector.Sources", "NetworkInspector.Sources.Live",
        "NetworkInspector.Sessions", "NetworkInspector.Exporters", "NetworkInspector.Exporters.DuckDb", "NetworkInspector.Filter",
    ];

    [Test, Property("Card", "TEST-BASE-NO-DOMAIN")]
    public async Task BaseAssembliesReferenceNoDomain()
    {
        List<string> offenders = [];
        foreach (Assembly assembly in BaseAssemblies)
        {
            foreach (AssemblyName reference in assembly.GetReferencedAssemblies())
            {
                string name = reference.Name ?? string.Empty;
                if (name.StartsWith("NetworkInspector.", StringComparison.Ordinal) && !_Allowed.Contains(name))
                {
                    offenders.Add(Invariant($"{assembly.GetName().Name} -> {name}"));
                }
            }
        }

        await Assert.That(offenders).IsEmpty();
    }

    [Test]
    public async Task AllowedListHoldsNoDomainName() => await Assert.That(_Domain.Where(_Allowed.Contains)).IsEmpty();
}
