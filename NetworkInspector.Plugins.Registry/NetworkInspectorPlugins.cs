// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Registry;

/// <summary>
/// Network Inspector's plugin kind: plugins implementing <see cref="IPlugin"/>, configured into a
/// <see cref="PluginRegistry"/>.
/// Stateless; thread-safe.
/// </summary>
public static class NetworkInspectorPlugins
{
    /// <summary>The kind name shown in plugin rows and skip reasons.</summary>
    public const string KindName = "networkinspector";

    /// <summary>Defines the kind for one registry: each plugin gets a staging builder of that registry.</summary>
    /// <param name="registry">The registry that publishes the plugins' contributions.</param>
    /// <returns>The kind for <see cref="PluginLoaderOptions.Kinds"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is null.</exception>
    public static PluginKind Kind(PluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return new PluginKind<IPlugin, IPluginBuilder>(KindName, registry.CreateBuilder);
    }
}
