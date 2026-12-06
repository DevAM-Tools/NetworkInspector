// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp;

/// <summary>
/// The plugin setup returned by <see cref="BaseApplicationBuilder.EnablePlugins"/>: wraps the core setup and adds web
/// plugin kinds whose builders derive from <see cref="WebPluginBuilder"/>. Filled before
/// <see cref="BaseApplicationBuilder.Build"/>; not thread-safe.
/// </summary>
/// <seealso cref="CorePluginSetup"/>
/// <seealso cref="BaseApplicationBuilder.EnablePlugins"/>
public sealed class PluginSetup
{
    /// <summary>The underlying core plugin setup.</summary>
    private readonly CorePluginSetup _Core;

    /// <summary>The web builder access handle handed to web plugin builders.</summary>
    private readonly WebBuilderAccess _Web;

    /// <summary>Throws when the parent <see cref="BaseApplicationBuilder"/> is already frozen.</summary>
    private readonly Action _ThrowIfBuilt;

    /// <summary>Creates the setup around <paramref name="core"/> and <paramref name="web"/>.</summary>
    /// <param name="core">The core plugin setup.</param>
    /// <param name="web">The web builder access handle.</param>
    /// <param name="throwIfBuilt">Guard checking that <see cref="BaseApplicationBuilder.Build"/> has not run.</param>
    internal PluginSetup(CorePluginSetup core, WebBuilderAccess web, Action throwIfBuilt)
    {
        _Core = core;
        _Web = web;
        _ThrowIfBuilt = throwIfBuilt;
    }

    /// <summary>The underlying core setup.</summary>
    internal CorePluginSetup Core => _Core;

    /// <summary>Whether at least one plugin kind has been declared.</summary>
    public bool HasKinds => _Core.HasKinds;

    /// <summary>Defines a plugin kind whose builder derives from <see cref="WebPluginBuilder"/>.</summary>
    /// <typeparam name="TPlugin">The application's plugin interface.</typeparam>
    /// <typeparam name="TBuilder">The application's builder; created once per plugin and kind.</typeparam>
    /// <param name="name">The kind name, lowercase identifier, unique in the application (for example
    /// <c>sample</c>).</param>
    /// <param name="createBuilder">Creates the builder from the plugin identity and the two access handles.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The name breaks the rule or exists already.</exception>
    /// <exception cref="InvalidOperationException">The builder is frozen.</exception>
    public void AddKind<TPlugin, TBuilder>(
        string name,
        Func<PluginIdentity, CoreBuilderAccess, WebBuilderAccess, TBuilder> createBuilder)
        where TPlugin : class, IPluginModule<TBuilder>
        where TBuilder : WebPluginBuilder
    {
        _ThrowIfBuilt();
        ArgumentNullException.ThrowIfNull(createBuilder);
        WebBuilderAccess web = _Web;
        _Core.AddKind<TPlugin, TBuilder>(name, (plugin, core) => createBuilder(plugin, core, web));
    }

    /// <summary>Adds a plugin folder the application ships, relative to its base directory.</summary>
    /// <param name="relativeFolder">The folder relative to <see cref="AppContext.BaseDirectory"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="relativeFolder"/> is null.</exception>
    /// <exception cref="ArgumentException">Empty, rooted, with a <c>..</c> segment, not inside the base directory, or
    /// added twice.</exception>
    /// <exception cref="InvalidOperationException">The builder is frozen.</exception>
    public void AddApplicationFolder(string relativeFolder)
    {
        _ThrowIfBuilt();
        _Core.AddApplicationFolder(relativeFolder);
    }

    /// <summary>Adds a plugin type the application ships; it is listed and licensed like a scanned plugin.</summary>
    /// <typeparam name="TPlugin">The entry type.</typeparam>
    /// <exception cref="ArgumentException">The type was added already.</exception>
    /// <exception cref="InvalidOperationException">The builder is frozen.</exception>
    public void AddBuiltIn<TPlugin>()
        where TPlugin : class, IPluginModule
    {
        _ThrowIfBuilt();
        _Core.AddBuiltIn<TPlugin>();
    }
}
