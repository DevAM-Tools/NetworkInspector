// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BuiltInPlugins;

/// <summary>
/// The plugins of the kind <c>networkinspector</c> that ship with the application, in their fixed load order. The
/// application
/// passes their entry types to the plugin loader (<c>PluginLoaderOptions.BuiltInPlugins</c>); a copy of this assembly
/// in a
/// plugin folder is listed as skipped ("a built-in plugin has this name") instead of being loaded twice. Stateless;
/// thread-safe. Each plugin's identity is its <c>[PluginEntry]</c> attribute and its license is the inventory that
/// NetworkInspector.Licensing.Build embeds in this assembly; the loader reads both from metadata.
/// </summary>
public static class NetworkInspectorBuiltIns
{
    /// <summary>
    /// The entry types of the five built-in plugins in load order (StandardProtocols, FileSources, RandomSource,
    /// LiveSource, Exporters),
    /// for <c>PluginLoaderOptions.BuiltInPlugins</c>; the loader creates one instance of each per load, so two loaders
    /// never
    /// share plugin state. The order is the load order: stack contributions run and plugins start in this order and
    /// stop in
    /// reverse; the standard protocols come before the stack contribution of any other plugin.
    /// </summary>
    public static IReadOnlyList<Type> Types { get; } =
        [typeof(StandardProtocolsPlugin), typeof(FileSourcesPlugin), typeof(RandomSourcePlugin),
            typeof(LiveSourcePlugin), typeof(ExportersPlugin)];
}
