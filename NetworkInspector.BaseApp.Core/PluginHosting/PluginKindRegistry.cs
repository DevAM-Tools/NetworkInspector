// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.PluginHosting;

/// <summary>
/// The plugin kinds an application defines, the plugin types it ships, and the plugin folders it ships. Filled before
/// <see cref="CoreBuilder.BuildAsync"/>; not thread-safe (the application fills it from its start thread), frozen by
/// the build.
/// </summary>
/// <seealso cref="BasePluginBuilder"/>
/// <seealso cref="PluginHost"/>
public sealed class PluginKindRegistry
{
    /// <summary>Longest kind name.</summary>
    private const int _MaxNameLength = 64;

    /// <summary>The kinds in definition order, each a factory over the composed parts.</summary>
    private readonly List<(string Name, Func<Func<CoreParts>, PluginKind> Create)> _Kinds = [];

    /// <summary>The built-in plugin types in load order.</summary>
    private readonly List<Type> _BuiltIns = [];

    /// <summary>The application plugin folders as full paths without a trailing separator, in the order they were
    /// added.</summary>
    private readonly List<string> _ApplicationFolders = [];

    /// <summary>Set by the build; later additions throw.</summary>
    private bool _Frozen;

    /// <summary>Creates an empty registry; <see cref="CoreBuilder.PluginKinds"/> holds the one of an
    /// application.</summary>
    internal PluginKindRegistry()
    {
    }

    /// <summary>Defines a plugin kind: the plugins whose entry type implements <typeparamref name="TPlugin"/> are
    /// configured with a
    /// builder from <paramref name="create"/>.</summary>
    /// <typeparam name="TPlugin">The plugin interface of the kind.</typeparam>
    /// <typeparam name="TBuilder">The builder the plugin configures.</typeparam>
    /// <param name="name">Kind name, <c>[a-z][a-z0-9]*</c> up to 64 characters; unique.</param>
    /// <param name="create">Creates the builder of one plugin; <see cref="CoreBuilderAccess"/> carries the core to the
    /// builder.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The name breaks the rule or exists already.</exception>
    /// <exception cref="InvalidOperationException">The core was built already.</exception>
    public void Add<TPlugin, TBuilder>(string name, Func<PluginIdentity, CoreBuilderAccess, TBuilder> create)
        where TPlugin : class, IPluginModule<TBuilder>
        where TBuilder : class, IPluginBuilderStage
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(create);
        _ThrowIfFrozen();
        if (!IsValidName(name))
        {
            throw new ArgumentException(Invariant($"The plugin kind name '{StrictParameters.Clip(name)}' is not 1–64 characters of [a-z][a-z0-9]*."), nameof(name));
        }

        if (_Kinds.Exists(kind => string.Equals(kind.Name, name, StringComparison.Ordinal)))
        {
            throw new ArgumentException(Invariant($"The plugin kind {name} is defined already."), nameof(name));
        }

        _Kinds.Add((name, parts => new PluginKind<TPlugin, TBuilder>(name,
            (identity, recorder) => create(identity, new CoreBuilderAccess(parts(), recorder)))));
    }

    /// <summary>Adds a plugin type the application ships; it is listed and licensed like a scanned plugin.</summary>
    /// <typeparam name="TPlugin">The entry type.</typeparam>
    /// <exception cref="ArgumentException">The type was added already.</exception>
    /// <exception cref="InvalidOperationException">The core was built already.</exception>
    public void AddBuiltIn<TPlugin>()
        where TPlugin : class, IPluginModule
    {
        _ThrowIfFrozen();
        if (_BuiltIns.Contains(typeof(TPlugin)))
        {
            throw new ArgumentException(Invariant($"The built-in plugin {typeof(TPlugin).FullName} is added already."));
        }

        _BuiltIns.Add(typeof(TPlugin));
    }

    /// <summary>The built-in plugin types in load order.</summary>
    internal IReadOnlyList<Type> BuiltIns => _BuiltIns;

    /// <summary>Adds a plugin folder the application ships, relative to its base directory; loaded by default before
    /// <c>plugins.paths</c>, under the same rules (searched non-recursively, each file inspected once, a missing folder
    /// gives a
    /// <c>failed</c> row, licenses, host versions, and containment as for any plugin).</summary>
    /// <param name="relativeFolder">The folder relative to <see cref="AppContext.BaseDirectory"/>, for example
    /// <c>plugins/sample</c>;
    /// <c>/</c> and <c>\</c> both separate.</param>
    /// <exception cref="ArgumentNullException"><paramref name="relativeFolder"/> is null.</exception>
    /// <exception cref="ArgumentException">Empty, rooted, with a <c>..</c> segment, not inside the base directory, or
    /// added twice.</exception>
    /// <exception cref="InvalidOperationException">The core was built already.</exception>
    /// <example><code>builder.Core.PluginKinds.AddApplicationFolder("plugins/sample");</code></example>
    /// <remarks>The rows of these folders carry the origin <see cref="PluginOrigin.Application"/>
    /// (<see cref="PluginRow.Origin"/>).</remarks>
    public void AddApplicationFolder(string relativeFolder)
    {
        ArgumentNullException.ThrowIfNull(relativeFolder);
        _ThrowIfFrozen();
        if (!TryResolveApplicationFolder(AppContext.BaseDirectory, relativeFolder, out string? full,
            out string? problem))
        {
            throw new ArgumentException(problem, nameof(relativeFolder));
        }

        if (_ApplicationFolders.Contains(full, PluginHost.PathComparer))
        {
            throw new ArgumentException(Invariant($"The application plugin folder '{StrictParameters.Clip(relativeFolder)}' is added already."),
                nameof(relativeFolder));
        }

        _ApplicationFolders.Add(full);
    }

    /// <summary>The application plugin folders as full paths without a trailing separator, in the order they were
    /// added.</summary>
    internal IReadOnlyList<string> ApplicationFolders => _ApplicationFolders;

    /// <summary>Resolves an application plugin folder against a base directory and checks that it stays inside
    /// it.</summary>
    /// <param name="baseDirectory">The application's base directory.</param>
    /// <param name="relativeFolder">The folder relative to it.</param>
    /// <param name="full">The full path without a trailing separator when the method returns
    /// <see langword="true"/>.</param>
    /// <param name="problem">The sentence naming the folder and the rule it breaks when the method returns
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> for a folder strictly inside <paramref name="baseDirectory"/>.</returns>
    internal static bool TryResolveApplicationFolder(string baseDirectory, string relativeFolder, [NotNullWhen(
        true)] out string? full,
        [NotNullWhen(false)] out string? problem)
    {
        full = null;
        string shown = StrictParameters.Clip(relativeFolder);
        if (string.IsNullOrWhiteSpace(relativeFolder))
        {
            problem = "The application plugin folder is empty; name a folder relative to the application's folder, for example plugins/sample.";
            return false;
        }

        // Security: an application folder loads code by default, without the user naming it, so it must belong to the
        // installation.
        // Threat: a rooted path, a '..' segment, or a folder that resolves elsewhere would load assemblies from
        // anywhere on the
        // machine (a writable download or temp folder) as application plugins. Mitigation: relative paths only, no '..'
        // segment at
        // all, and the resolved full path must lie strictly inside the base directory (compared like the scan compares
        // paths).
        // Rejected: normalizing '..' and accepting what stays inside, because a check on a path text that still holds
        // '..' is easy
        // to get wrong and nothing legitimate needs it. Residual risk: a link inside the installation that points
        // outside is
        // followed; whoever can write the installation folder can replace the application itself anyway.
        if (Path.IsPathRooted(relativeFolder))
        {
            problem = Invariant($"The application plugin folder '{shown}' is rooted; name a folder relative to the application's folder.");
            return false;
        }

        foreach (string segment in relativeFolder.Split(['/', '\\']))
        {
            if (segment == "..")
            {
                problem = Invariant($"The application plugin folder '{shown}' has a '..' segment; it must stay inside the application's folder.");
                return false;
            }
        }

        // The prefix ends with one separator (a drive or file system root keeps its own), so a sibling such as "bin2"
        // next to "bin"
        // never passes, and the base directory itself (".", "./") is not "inside": it holds the application's own
        // assemblies.
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDirectory));
        string prefix = Path.EndsInDirectorySeparator(root)
            ? root
            : root + Path.DirectorySeparatorChar;
        string candidate = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(root, relativeFolder)));
        if (candidate.Length <= prefix.Length || !candidate.StartsWith(prefix, PluginHost.PathComparison))
        {
            problem = Invariant($"The application plugin folder '{shown}' is not inside the application's folder {root}.");
            return false;
        }

        full = candidate;
        problem = null;
        return true;
    }

    /// <summary>Freezes the registry and builds the loader kinds; each builder receives the composed parts when the
    /// loader creates
    /// it (after the build).</summary>
    /// <param name="parts">The parts, read when a builder is created.</param>
    /// <returns>The loader kinds in definition order.</returns>
    internal IReadOnlyList<PluginKind> Build(Func<CoreParts> parts)
    {
        _Frozen = true;
        return [.. _Kinds.Select(kind => kind.Create(parts))];
    }

    /// <summary>Whether a kind name is <c>[a-z][a-z0-9]*</c> with at most 64 characters.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    internal static bool IsValidName(string name)
    {
        if (name.Length is 0 or > _MaxNameLength || name[0] is < 'a' or > 'z')
        {
            return false;
        }

        foreach (char c in name)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9')))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Refuses a change after the build.</summary>
    private void _ThrowIfFrozen()
    {
        if (_Frozen)
        {
            throw new InvalidOperationException("Plugin kinds are defined before the core is built.");
        }
    }
}
