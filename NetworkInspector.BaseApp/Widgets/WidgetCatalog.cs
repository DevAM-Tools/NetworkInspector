// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Widgets;

/// <summary>The web half of the widget types: type id → the registration that renders its view and runs its creation
/// route.</summary>
/// <remarks>Thread safety: readers take the published <see cref="FrozenDictionary{TKey, TValue}"/> with one volatile
/// read (primitive
/// 2); the rare writers (the application's builder, a plugin's commit) copy, add, and publish under one
/// <see cref="Lock"/>
/// (primitive 4: no I/O, no callback inside) and raise <see cref="Changed"/> after it. Perf: a lookup is one read plus
/// a hash
/// probe; a write copies the catalog (at most a few dozen types). One per application (singleton).</remarks>
internal sealed class WidgetCatalog
{
    /// <summary>Serializes the writers.</summary>
    private readonly Lock _Lock = new();

    /// <summary>The published catalog.</summary>
    private FrozenDictionary<string, WidgetRegistration> _Types = FrozenDictionary<string, WidgetRegistration>.Empty;

    /// <summary>Raised on the writer's thread after types were added (plugin widgets appear after load).</summary>
    internal event Action? Changed;

    /// <summary>Every registration, in no particular order.</summary>
    internal IReadOnlyCollection<WidgetRegistration> All => Volatile.Read(ref _Types).Values;

    /// <summary>Adds registrations.</summary>
    /// <param name="registrations">The registrations.</param>
    /// <exception cref="InvalidOperationException">A type id is registered already (a programming error at build or
    /// commit).</exception>
    internal void Add(IReadOnlyList<WidgetRegistration> registrations)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        if (registrations.Count == 0)
        {
            return;
        }

        lock (_Lock)
        {
            FrozenDictionary<string, WidgetRegistration> current = _Types;
            Dictionary<string, WidgetRegistration> next = new(current, StringComparer.Ordinal);
            foreach (WidgetRegistration registration in registrations)
            {
                if (!next.TryAdd(registration.Type.Id, registration))
                {
                    throw new InvalidOperationException(Invariant($"The widget type '{registration.Type.Id}' has a view already."));
                }
            }

            Volatile.Write(ref _Types, next.ToFrozenDictionary(StringComparer.Ordinal));
        }

        Changed?.Invoke();
    }

    /// <summary>Finds the registration of a type.</summary>
    /// <param name="typeId">The type id.</param>
    /// <param name="registration">The registration when found.</param>
    /// <returns><see langword="true"/> when the type has a view.</returns>
    internal bool TryGet(string typeId, [NotNullWhen(true)] out WidgetRegistration? registration)
    {
        ArgumentNullException.ThrowIfNull(typeId);
        return Volatile.Read(ref _Types).TryGetValue(typeId, out registration);
    }
}
