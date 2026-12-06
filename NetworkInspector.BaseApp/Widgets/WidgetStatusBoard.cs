// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Widgets;

/// <summary>The latest status line of every widget, for every window: a widget's view, the application
/// (<see cref="WidgetStatuses"/>),
/// and agents (<c>widget.setStatus</c>) set it; every status line that shows the widget reads it.</summary>
/// <remarks>Thread safety: one latest-wins slot per widget (a <see cref="StrongBox{T}"/> in a concurrent dictionary,
/// created once per
/// widget) written with <see cref="Volatile.Write{T}(ref T, T)"/> of an immutable value; readers take it lock-free. A
/// set is one
/// volatile write and one <see cref="Changed"/> call, no lock and no allocation after the widget's first set, so eight
/// threads that
/// set one widget as fast as they can never wait on each other; the last write wins. Each window's line coalesces the
/// signals
/// (at most ten repaints per second). One per application (singleton).</remarks>
/// <seealso cref="WidgetStatus"/>
internal sealed class WidgetStatusBoard
{
    /// <summary>The slot by widget id.</summary>
    private readonly ConcurrentDictionary<long, StrongBox<WidgetStatus?>> _Slots = new();

    /// <summary>Raised on any thread after a widget's line changed or went away; handlers filter their id and must not
    /// block.</summary>
    internal event Action<WidgetId>? Changed;

    /// <summary>Stores a widget's status line (the latest wins) and signals the windows.</summary>
    /// <param name="widget">The widget.</param>
    /// <param name="status">The status.</param>
    /// <exception cref="ArgumentNullException"><paramref name="status"/> is null.</exception>
    /// <remarks>Perf: the slot is created on the widget's first set only (a static factory, no closure); later sets
    /// allocate
    /// nothing.</remarks>
    internal void Set(WidgetId widget, WidgetStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        StrongBox<WidgetStatus?> slot = _Slots.GetOrAdd(widget.Value, static _ => new StrongBox<WidgetStatus?>());
        Volatile.Write(ref slot.Value, status);
        Changed?.Invoke(widget);
    }

    /// <summary>The widget's status line.</summary>
    /// <param name="widget">The widget.</param>
    /// <returns>The status, or null when none was set.</returns>
    internal WidgetStatus? Read(WidgetId widget) => _Slots.TryGetValue(widget.Value, out StrongBox<WidgetStatus?>? slot)
        ? Volatile.Read(ref slot.Value)
        : null;

    /// <summary>Forgets a closed widget's line.</summary>
    /// <param name="widget">The widget.</param>
    internal void Remove(WidgetId widget)
    {
        if (_Slots.TryRemove(widget.Value, out _))
        {
            Changed?.Invoke(widget);
        }
    }
}
