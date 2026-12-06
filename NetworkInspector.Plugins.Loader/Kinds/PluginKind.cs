// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// One plugin kind an application defines: a name and the plugin interface. The loader matches a plugin to a kind by
/// the
/// interface's namespace, name, and defining assembly name, read from metadata; a plugin cannot fake a kind by
/// declaring
/// its own interface of the same name. Immutable; thread-safe.
/// </summary>
/// <seealso cref="PluginIdentity"/>
public abstract class PluginKind
{
    /// <summary>Creates the kind; only <see cref="PluginKind{TPlugin, TBuilder}"/> derives.</summary>
    /// <param name="name">Kind name: 1–64 characters, a lower-case ASCII letter, then lower-case letters or
    /// digits.</param>
    /// <param name="pluginInterface">The plugin interface; an interface type.</param>
    /// <param name="builderType">The builder type of the kind.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name breaks the grammar, or <paramref name="pluginInterface"/> is no
    /// interface.</exception>
    private protected PluginKind(string name, Type pluginInterface, Type builderType)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(pluginInterface);
        ArgumentNullException.ThrowIfNull(builderType);
        if (!PluginIdentityRules.IsValidKindName(name))
        {
            throw new ArgumentException(
                Invariant($"The kind name '{name}' is not 1–64 lower-case letters and digits starting with a letter."), nameof(name));
        }

        if (!pluginInterface.IsInterface)
        {
            throw new ArgumentException(Invariant($"{pluginInterface.FullName} is not an interface."), nameof(pluginInterface));
        }

        Name = name;
        PluginInterface = pluginInterface;
        BuilderType = builderType;
    }

    /// <summary>Kind name, for example <c>sample</c> or <c>networkinspector</c>; shown in plugin rows and skip
    /// reasons.</summary>
    public string Name { get; }

    /// <summary>The plugin interface of the kind.</summary>
    public Type PluginInterface { get; }

    /// <summary>The builder type; the scan uses it to tell this kind's <c>IPluginModule&lt;TBuilder&gt;</c> from
    /// unknown kinds.</summary>
    internal Type BuilderType { get; }

    /// <summary>Creates the staging builder of one plugin for this kind (application code).</summary>
    /// <param name="identity">The plugin being configured.</param>
    /// <param name="recorder">The plugin's recorder; shared by all kinds of the plugin.</param>
    /// <returns>The builder.</returns>
    internal abstract IPluginBuilderStage CreateBuilder(PluginIdentity identity, ContributionRecorder recorder);

    /// <summary>Calls the plugin's <c>Configure</c> of this kind (plugin code); the caller bounds it.</summary>
    /// <param name="plugin">The plugin instance; implements <see cref="PluginInterface"/>.</param>
    /// <param name="builder">A builder this kind created.</param>
    internal abstract void Configure(IPluginModule plugin, IPluginBuilderStage builder);
}

/// <summary>A plugin kind with its typed plugin interface and builder. Immutable; thread-safe when the factory
/// is.</summary>
/// <typeparam name="TPlugin">The plugin interface.</typeparam>
/// <typeparam name="TBuilder">The kind's builder.</typeparam>
public sealed class PluginKind<TPlugin, TBuilder> : PluginKind
    where TPlugin : class, IPluginModule<TBuilder> where TBuilder : class, IPluginBuilderStage
{
    /// <summary>Creates one plugin's builder.</summary>
    private readonly Func<PluginIdentity, ContributionRecorder, TBuilder> _CreateBuilder;

    /// <summary>Defines a kind.</summary>
    /// <param name="name">Kind name; see <see cref="PluginKind.Name"/>.</param>
    /// <param name="createBuilder">Creates one plugin's builder; called once per plugin and kind, on the loading
    /// thread.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name breaks the grammar.</exception>
    public PluginKind(string name, Func<PluginIdentity, ContributionRecorder, TBuilder> createBuilder)
        : base(name, typeof(TPlugin), typeof(TBuilder))
    {
        ArgumentNullException.ThrowIfNull(createBuilder);
        _CreateBuilder = createBuilder;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The application's factory returned
    /// <see langword="null"/>.</exception>
    internal override IPluginBuilderStage CreateBuilder(PluginIdentity identity, ContributionRecorder recorder) =>
        _CreateBuilder(identity, recorder)
            ?? throw new InvalidOperationException(Invariant($"The builder factory of kind '{Name}' returned null."));

    /// <inheritdoc/>
    internal override void Configure(IPluginModule plugin, IPluginBuilderStage builder) =>
        ((TPlugin)plugin).Configure((TBuilder)builder);
}
