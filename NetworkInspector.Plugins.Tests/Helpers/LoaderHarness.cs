// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// One loader run in a private folder: its own scan cache file, a new registry per load, and the folder for plugin
/// copies.
/// Each test owns one harness, so tests share nothing. Not thread-safe; a test uses it from one thread.
/// </summary>
internal sealed class LoaderHarness : IDisposable
{
    #region Lifecycle

    /// <summary>Creates the harness and its folder.</summary>
    /// <param name="topic">Short topic used in the folder name.</param>
    internal LoaderHarness(string topic)
    {
        Folder = new TempFolder(topic);
        Registry = new();
    }

    /// <summary>Disposes the registry and deletes the folder.</summary>
    public void Dispose()
    {
        Registry.Dispose();
        Folder.Dispose();
    }

    #endregion

    #region Public API

    /// <summary>The host version of the requirements' examples, used when a test names none.</summary>
    internal static SemanticVersion DefaultHostVersion { get; } = new(1, 4, 0);

    /// <summary>The hit sentences of the tests.</summary>
    internal static PluginLimitTexts Texts { get; } = PluginLimitTexts.WithChangeHint(static _ => "Change it in the test.");

    /// <summary>The private folder of this harness.</summary>
    internal TempFolder Folder { get; }

    /// <summary>The scan cache file of this harness.</summary>
    internal string CacheFile => Folder.FilePath("scan-cache.json");

    /// <summary>The registry of the last <see cref="LoadAsync"/>.</summary>
    internal PluginRegistry Registry { get; private set; }

    /// <summary>The scan of the last <see cref="LoadAsync"/>.</summary>
    internal PluginScan? LastScan { get; private set; }

    /// <summary>Scans and loads with a new registry (the old one is disposed) and the same cache file.</summary>
    /// <param name="paths">Configured paths.</param>
    /// <param name="builtIns">Built-in entry types; none by default.</param>
    /// <param name="extraKinds">Kinds after <c>networkinspector</c>.</param>
    /// <param name="applicationName">The application's UI name.</param>
    /// <param name="hostVersion">The host version; default <see cref="DefaultHostVersion"/>.</param>
    /// <param name="callTimeout">The live <c>plugins.callTimeout</c>; default its default.</param>
    /// <returns>The load report.</returns>
    internal async Task<PluginLoadReport> LoadAsync(IReadOnlyList<string> paths, IReadOnlyList<Type>? builtIns = null,
        IReadOnlyList<PluginKind>? extraKinds = null, string applicationName = "Test Application", SemanticVersion? hostVersion = null,
        Limit? callTimeout = null)
    {
        Registry.Dispose();
        Registry = new();
        PluginLoader loader = new(Options(Registry, CacheFile, builtIns, extraKinds, applicationName, hostVersion,
            callTimeout));
        LastScan = loader.Scan(paths, CancellationToken.None);
        return await loader.LoadAsync(LastScan, CancellationToken.None);
    }

    /// <summary>Scans and loads plugin instances as built-ins (through <see cref="InstanceBridge"/>), after them the
    /// paths.</summary>
    /// <param name="paths">Configured paths.</param>
    /// <param name="instances">Built-in plugin instances with distinct names, in load order.</param>
    /// <param name="extraKinds">Kinds after <c>networkinspector</c>.</param>
    /// <param name="callTimeout">The live <c>plugins.callTimeout</c>; default its default.</param>
    /// <returns>The load report.</returns>
    internal Task<PluginLoadReport> LoadAsync(IReadOnlyList<string> paths, IReadOnlyList<INamedTestPlugin> instances,
        IReadOnlyList<PluginKind>? extraKinds = null, Limit? callTimeout = null) =>
        LoadAsync(paths, InstanceBridge.Register(instances), extraKinds, callTimeout: callTimeout);

    /// <summary>The loader options of a test.</summary>
    /// <param name="registry">The registry of the kind <c>networkinspector</c>.</param>
    /// <param name="cacheFile">The scan cache file.</param>
    /// <param name="builtIns">Built-in entry types.</param>
    /// <param name="extraKinds">Kinds after <c>networkinspector</c>.</param>
    /// <param name="applicationName">The application's UI name.</param>
    /// <param name="hostVersion">The host version.</param>
    /// <param name="callTimeout">The live call limit.</param>
    /// <returns>The options.</returns>
    internal static PluginLoaderOptions Options(PluginRegistry registry, string cacheFile,
        IReadOnlyList<Type>? builtIns = null,
        IReadOnlyList<PluginKind>? extraKinds = null, string applicationName = "Test Application", SemanticVersion? hostVersion = null,
        Limit? callTimeout = null) =>
        new(cacheFile, applicationName, hostVersion ?? DefaultHostVersion, [NetworkInspectorPlugins.Kind(registry),
            .. extraKinds ?? []],
            builtIns ?? [], new PluginLoaderLimits(new LimitWriter(PluginLimits.MetadataSize).Limit,
                callTimeout ?? new LimitWriter(PluginLimits.CallTimeout).Limit), Texts);

    #endregion
}
