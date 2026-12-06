// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// Runs the metadata scan for a card: a temporary folder with its own scan cache, the given kinds, and the limit. Not
/// thread-safe;
/// one per test.
/// </summary>
/// <param name="topic">Name part of the temporary folder.</param>
internal sealed class ScanHarness(string topic) : IDisposable
{
    /// <summary>The test's temporary folder.</summary>
    internal TempFolder Folder { get; } = new(topic);

    /// <summary>The change hint of the test texts.</summary>
    internal static PluginLimitTexts Texts { get; } = PluginLimitTexts.WithChangeHint(static definition => "Change "
        + definition.Key + ".");

    /// <summary>Scans the paths through <see cref="PluginLoader.Scan"/> (metadata, host fit, one plugin per
    /// name).</summary>
    /// <param name="paths">The plugin paths.</param>
    /// <param name="kinds">The kinds of the application.</param>
    /// <param name="applicationName">The application's UI name.</param>
    /// <param name="hostVersion">The host version; default <see cref="LoaderHarness.DefaultHostVersion"/>
    /// (1.4.0).</param>
    /// <param name="metadataSize">The live <c>plugins.metadataSize</c>; default its default.</param>
    /// <param name="builtIns">The built-in entry types.</param>
    /// <returns>The scan.</returns>
    internal PluginScan Scan(IReadOnlyList<string> paths, IReadOnlyList<PluginKind> kinds, string applicationName = "Test Application",
        SemanticVersion? hostVersion = null, Limit? metadataSize = null, IReadOnlyList<Type>? builtIns = null)
    {
        PluginLoader loader = new(new PluginLoaderOptions(Folder.FilePath("scan-cache.json"), applicationName,
            hostVersion ?? LoaderHarness.DefaultHostVersion, kinds, builtIns ?? [],
            new PluginLoaderLimits(metadataSize ?? new LimitWriter(PluginLimits.MetadataSize).Limit, new LimitWriter(
                PluginLimits.CallTimeout).Limit),
            Texts));
        return loader.Scan(paths, CancellationToken.None);
    }

    /// <summary>A live <c>plugins.metadataSize</c> at a value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The live holder.</returns>
    internal static Limit MetadataSize(LimitValue value)
    {
        LimitWriter writer = new(PluginLimits.MetadataSize);
        if (!writer.TrySet(value, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return writer.Limit;
    }

    /// <summary>The kind <c>networkinspector</c> over <see cref="IPlugin"/>.</summary>
    /// <returns>The kind.</returns>
    internal static PluginKind NetworkInspectorKind() =>
        new PluginKind<IPlugin, IPluginBuilder>("networkinspector", static (identity, _) => new RecordingPluginBuilder { Name = identity
            .Name });

    /// <summary>Deletes the folder.</summary>
    public void Dispose() => Folder.Dispose();
}
