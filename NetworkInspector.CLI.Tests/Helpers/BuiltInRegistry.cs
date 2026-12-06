// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>
/// A plugin registry that holds the built-in plugins only, for the tests of the spec parsers. Disposing releases the
/// registry
/// and the scan cache folder. Not thread-safe; one test uses it.
/// </summary>
internal sealed class BuiltInRegistry : IDisposable
{
    /// <summary>The folder of the scan cache.</summary>
    private readonly string _Folder;

    /// <summary>Creates the registry and the folder; <see cref="CreateAsync"/> loads the built-ins into it.</summary>
    /// <param name="folder">The scan cache folder.</param>
    private BuiltInRegistry(string folder)
    {
        _Folder = folder;
        Registry = new();
    }

    /// <summary>The registry with the built-in sources and exporters.</summary>
    internal PluginRegistry Registry { get; }

    /// <summary>Loads the given built-in entry types (default: the four of <c>ni</c>) into a new registry.</summary>
    /// <param name="builtIns">The built-in entry types.</param>
    /// <returns>The registry holder and the load report.</returns>
    internal static async Task<(BuiltInRegistry Holder, PluginLoadReport Report)> LoadAsync(
        IReadOnlyList<Type> builtIns)
    {
        BuiltInRegistry holder = new(TestRunTemp.CreateFolder("ni-registry-").FullName);
        PluginLoader loader = new(new PluginLoaderOptions(Path.Combine(holder._Folder, "cache.json"), "Network Inspector",
            new SemanticVersion(1, 0, 0), [NetworkInspectorPlugins.Kind(holder.Registry)], builtIns,
            new PluginLoaderLimits(new LimitWriter(PluginLimits.MetadataSize).Limit, new LimitWriter(PluginLimits
                .CallTimeout).Limit),
            PluginLimitTexts.WithChangeHint(static _ => "Change it in the test.")));
        PluginLoadReport report = await loader.LoadAsync(loader.Scan([], CancellationToken.None), CancellationToken
            .None);
        return (holder, report);
    }

    /// <summary>Loads the four built-in plugins into a new registry.</summary>
    /// <returns>The registry holder.</returns>
    internal static async Task<BuiltInRegistry> CreateAsync() => (await LoadAsync(NetworkInspectorBuiltIns.Types))
        .Holder;

    /// <summary>Disposes the registry and deletes the cache folder.</summary>
    public void Dispose()
    {
        Registry.Dispose();
        try
        {
            Directory.Delete(_Folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The folder lies below the run folder of TestRunTemp: the next run's sweep removes what stays.
        }
    }
}
