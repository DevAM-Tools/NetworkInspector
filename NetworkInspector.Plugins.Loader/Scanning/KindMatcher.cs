// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// The defined and unknown kinds of one entry and the skip reason when no kind is defined. Built once per scan from the
/// loader's kinds; <see cref="Match(ScannedEntry)"/> allocates only the result lists. Immutable after construction;
/// thread-safe.
/// </summary>
/// <remarks>
/// A kind is defined only by a reference into the assembly that defines the application's plugin interface (namespace,
/// name,
/// and assembly name of the reference). A plugin's own interface of the same name has an empty scope and never matches,
/// so a
/// plugin cannot fake a kind.
/// </remarks>
internal sealed class KindMatcher
{
    #region Configuration

    /// <summary>One kind with the metadata triples of its interface and builder.</summary>
    /// <param name="Name">The kind name.</param>
    /// <param name="Interface">The plugin interface as a reference.</param>
    /// <param name="Builder">The builder as a reference.</param>
    /// <param name="Kind">The kind.</param>
    private sealed record KindRef(string Name, InterfaceRef Interface, InterfaceRef Builder, PluginKind Kind);

    /// <summary>The kinds in the loader's order.</summary>
    private readonly KindRef[] _Kinds;

    /// <summary>The application's UI name for the skip reasons.</summary>
    private readonly string _ApplicationName;

    /// <summary>The non-generic module interface name, skipped when an unknown kind is named.</summary>
    private static readonly string _ModuleName = typeof(IPluginModule).Name;

    /// <summary>Creates the matcher.</summary>
    /// <param name="kinds">The loader's kinds.</param>
    /// <param name="applicationName">The application's UI name.</param>
    /// <exception cref="ArgumentNullException">An argument or a kind is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Two kinds share a name (ignoring case): a programming error of the
    /// application.</exception>
    internal KindMatcher(IReadOnlyList<PluginKind> kinds, string applicationName)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(applicationName);
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        _Kinds = new KindRef[kinds.Count];
        for (int index = 0; index < kinds.Count; index++)
        {
            PluginKind kind = kinds[index] ?? throw new ArgumentNullException(nameof(kinds));
            if (!names.Add(kind.Name))
            {
                throw new ArgumentException(Invariant($"Two plugin kinds are named '{kind.Name}'."), nameof(kinds));
            }

            _Kinds[index] = new KindRef(kind.Name, _Ref(kind.PluginInterface), _Ref(kind.BuilderType), kind);
        }

        _ApplicationName = applicationName;
    }

    /// <summary>The metadata triple of a runtime type.</summary>
    /// <param name="type">The type.</param>
    /// <returns>Namespace, metadata name, and assembly name.</returns>
    private static InterfaceRef _Ref(Type type) =>
        new(type.Namespace ?? string.Empty, type.Name, type.Assembly.GetName().Name ?? string.Empty);

    #endregion

    #region Matching

    /// <summary>The defined kind names (loader order) and the unknown derived names (builder order) of a scanned
    /// entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The names.</returns>
    internal (IReadOnlyList<string> Defined, IReadOnlyList<string> Unknown) Match(ScannedEntry entry)
    {
        // Rule 1: defined by a reference into the defining assembly.
        List<string> defined = [];
        List<InterfaceRef> matched = [];
        foreach (KindRef kind in _Kinds)
        {
            if (entry.Interfaces.Contains(kind.Interface))
            {
                defined.Add(kind.Name);
                matched.Add(kind.Interface);
            }
        }

        // Rule 2: a module builder of no known kind is an unknown kind, named from the interface of its contract.
        List<string> unknown = [];
        foreach (InterfaceRef builder in entry.KindBuilders)
        {
            if (_IsKnownBuilder(builder))
            {
                continue;
            }

            string source = builder.Name;
            foreach (InterfaceRef candidate in entry.Interfaces)
            {
                if (candidate.Scope == builder.Scope && candidate.Name != _ModuleName && !matched.Contains(candidate))
                {
                    source = candidate.Name;
                    break;
                }
            }

            string derived = _DeriveName(source);
            if (!unknown.Contains(derived))
            {
                unknown.Add(derived);
            }
        }

        return (defined, unknown);
    }

    /// <summary>The same for a built-in type, by reflection: a kind is defined when its interface is assignable from
    /// the type.</summary>
    /// <param name="type">The built-in entry type.</param>
    /// <returns>The names.</returns>
    internal (IReadOnlyList<string> Defined, IReadOnlyList<string> Unknown) Match(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        List<string> defined = [];
        foreach (KindRef kind in _Kinds)
        {
            if (kind.Kind.PluginInterface.IsAssignableFrom(type))
            {
                defined.Add(kind.Name);
            }
        }

        // Unknown: a module instance whose builder belongs to no kind, named from the interface that derives from it.
        List<string> unknown = [];
        foreach (Type implemented in type.GetInterfaces())
        {
            if (!implemented.IsGenericType || implemented.GetGenericTypeDefinition() != typeof(IPluginModule<>))
            {
                continue;
            }

            Type builder = implemented.GetGenericArguments()[0];
            if (_IsKnownBuilder(_Ref(builder)))
            {
                continue;
            }

            string source = builder.Name;
            foreach (Type contract in type.GetInterfaces())
            {
                if (contract != implemented && implemented.IsAssignableFrom(contract))
                {
                    source = contract.Name;
                    break;
                }
            }

            string derived = _DeriveName(source);
            if (!unknown.Contains(derived))
            {
                unknown.Add(derived);
            }
        }

        return (defined, unknown);
    }

    /// <summary>
    /// The skip reason when no kind is defined: <c>needs plugin kind other, which {app} does not define</c> (one),
    /// <c>needs plugin kinds a and b, which …</c> (two), <c>needs plugin kinds a, b, and c, which …</c> (more), or
    /// <c>declares no plugin kind; implement a plugin interface of {app}</c> (none).
    /// </summary>
    /// <param name="unknown">The unknown kind names.</param>
    /// <returns>The reason.</returns>
    internal string SkipReason(IReadOnlyList<string> unknown)
    {
        ArgumentNullException.ThrowIfNull(unknown);
        return unknown.Count switch
        {
            0 => Invariant($"declares no plugin kind; implement a plugin interface of {_ApplicationName}"),
            1 => Invariant($"needs plugin kind {unknown[0]}, which {_ApplicationName} does not define"),
            2 => Invariant($"needs plugin kinds {unknown[0]} and {unknown[1]}, which {_ApplicationName} does not define"),
            _ => Invariant($"needs plugin kinds {string.Join(", ", unknown.Take(unknown.Count - 1))}, and {unknown[^1]}, which {_ApplicationName} does not define"),
        };
    }

    /// <summary>Whether a builder triple belongs to one of the loader's kinds.</summary>
    /// <param name="builder">The builder.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private bool _IsKnownBuilder(InterfaceRef builder)
    {
        foreach (KindRef kind in _Kinds)
        {
            if (kind.Builder == builder)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The kind name derived from a type name: drop a trailing <c>Builder</c> and a leading <c>I</c> before an
    /// upper-case
    /// letter and a trailing <c>Plugin</c> (each only when something remains), then lower-case invariant.
    /// <c>IOtherPlugin</c> → <c>other</c>, <c>IPlugin</c> → <c>plugin</c>, <c>SamplePluginBuilder</c> → <c>sample</c>.
    /// </summary>
    /// <param name="typeName">The type name.</param>
    /// <returns>The derived name.</returns>
    private static string _DeriveName(string typeName)
    {
        string name = typeName;
        if (name.EndsWith("Builder", StringComparison.Ordinal) && name.Length > "Builder".Length)
        {
            name = name[..^"Builder".Length];
        }

        if (name.Length > 1 && name[0] == 'I' && char.IsAsciiLetterUpper(name[1]))
        {
            name = name[1..];
        }

        if (name.EndsWith("Plugin", StringComparison.Ordinal) && name.Length > "Plugin".Length)
        {
            name = name[..^"Plugin".Length];
        }

        return name.ToLowerInvariant();
    }

    #endregion
}
