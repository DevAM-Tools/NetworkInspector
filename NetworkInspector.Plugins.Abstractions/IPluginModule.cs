// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Abstractions;

/// <summary>
/// The lifecycle every plugin has, whatever its kinds. The entry type is a public, non-abstract, non-generic class with
/// a
/// public parameterless constructor and <see cref="PluginEntryAttribute"/>, and lists its kind interfaces in its own
/// declaration (the compiler then lists this interface too; a class that only inherits the interfaces from a base class
/// is not found). Order: the constructor and every <c>Configure</c> after the licenses are accepted, then
/// <see cref="StartAsync"/> in load order; at exit <see cref="StopAsync"/> in reverse load order. A throw or a timeout
/// of
/// any member fails only this plugin. Thread safety: the application calls the members one after the other.
/// </summary>
/// <remarks>Architecture: docs/architecture.md § Plugins.Abstractions.</remarks>
public interface IPluginModule
{
    /// <summary>Starts the plugin; bounded by the application's start limit. Default: nothing to do.</summary>
    /// <param name="context">What the application offers a started plugin; valid until <see cref="StopAsync"/>
    /// returns.</param>
    /// <param name="cancellationToken">Cancelled at the start limit or when the application shuts down.</param>
    /// <returns>A task that completes when the plugin runs.</returns>
    ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <summary>Stops the plugin; bounded by the application's stop limit. Default: nothing to do.</summary>
    /// <param name="cancellationToken">Cancelled at the stop limit.</param>
    /// <returns>A task that completes when the plugin stopped.</returns>
    ValueTask StopAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
}

/// <summary>
/// One plugin kind: an application derives its plugin interface from this
/// (<c>ISamplePlugin : IPluginModule&lt;SamplePluginBuilder&gt;</c>)
/// and registers it as a kind; a plugin implements the interfaces of the kinds it contributes to and is configured once
/// per kind the application defines.
/// </summary>
/// <typeparam name="TBuilder">The kind's builder: collects and stages what the plugin contributes.</typeparam>
public interface IPluginModule<in TBuilder> : IPluginModule where TBuilder : class, IPluginBuilderStage
{
    /// <summary>
    /// Declares every contribution of this kind. Bounded by the application's call limit. The builder only stages;
    /// nothing
    /// is visible before every configure call of the plugin succeeded and the application committed it.
    /// </summary>
    /// <param name="builder">Collects the contributions; valid only during this call.</param>
    void Configure(TBuilder builder);
}
