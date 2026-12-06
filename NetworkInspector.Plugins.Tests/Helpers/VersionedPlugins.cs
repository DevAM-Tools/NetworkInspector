// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// Generated plugins of the identity, version, host, and selection cards: one entry type
/// <c>Test.Generated.VersionedPlugin : Sample.Application.Contract.ISamplePlugin</c> per file, with the values a test
/// needs.
/// Healthy and passive; the cards only scan or load it. Stateless; thread-safe.
/// </summary>
internal static class VersionedPlugins
{
    /// <summary>Writes one generated plugin directly into <paramref name="folder"/>.</summary>
    /// <param name="folder">The folder; plugin folders are searched non-recursively.</param>
    /// <param name="pluginName">The <c>[PluginEntry]</c> name.</param>
    /// <param name="informationalVersion">The assembly's informational version.</param>
    /// <param name="uiName">The UI name; default <c>Versioned test plugin</c>.</param>
    /// <param name="description">The description; default empty.</param>
    /// <param name="requiresMinimum">The <c>[PluginRequiresHost]</c> minimum; <see langword="null"/> for no
    /// attribute.</param>
    /// <param name="requiresMaximum">The exclusive maximum, or <see langword="null"/>.</param>
    /// <param name="fileName">The file name without extension; default <c>plugin-{version}</c>.</param>
    /// <param name="resources">Embedded resources, or <see langword="null"/>.</param>
    /// <returns>The written path.</returns>
    internal static string Write(string folder, string pluginName, string informationalVersion, string? uiName = null,
        string? description = null,
        string? requiresMinimum = null, string? requiresMaximum = null, string? fileName = null,
        IReadOnlyList<(string Name, byte[] Content)>? resources = null)
    {
        // Every value is a C# literal, so control characters and 5,000-character values compile.
        string host = requiresMinimum is null
            ? string.Empty
            : "[NetworkInspector.Plugins.Abstractions.PluginRequiresHost(" + SymbolDisplay.FormatLiteral(requiresMinimum, quote: true)
                + (requiresMaximum is null
                    ? string.Empty
                    : ", MaximumExclusive = " + SymbolDisplay.FormatLiteral(requiresMaximum, quote: true))
                + ")]";
        string source = "namespace Test.Generated\n{\n"
            + "    [NetworkInspector.Plugins.Abstractions.PluginEntry(" + SymbolDisplay.FormatLiteral(pluginName, quote: true) + ", "
            + SymbolDisplay.FormatLiteral(uiName ?? "Versioned test plugin", quote: true) + ", "
            + SymbolDisplay.FormatLiteral(description ?? string.Empty, quote: true) + ")]\n"
            + "    " + host + "\n"
            + "    public sealed class VersionedPlugin : Sample.Application.Contract.ISamplePlugin\n"
            + "    {\n"
            + "        public void Configure(Sample.Application.Contract.SamplePluginBuilder builder) { builder.Add(\"item\"); }\n"
            + "    }\n}\n";
        string path = Path.Combine(folder, (fileName ?? "plugin-" + informationalVersion) + ".dll");
        string assemblyName = "Test.Generated." + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        return TestAssemblyCompiler.Compile(path, assemblyName, source, KindContracts.ReferencePaths,
            resources: resources,
            informationalVersion: informationalVersion);
    }
}
