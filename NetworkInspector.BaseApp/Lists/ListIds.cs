// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>The element ids of the lists: one counter for the whole process, so every list on a page has its own id
/// whatever its
/// item type, and so do its rows (<c>{list id}-r{row}</c>).</summary>
/// <remarks>Why not a static field of <see cref="VirtualList{TItem}"/>: a static field of a generic type exists once
/// per item type,
/// so a <c>VirtualList&lt;string&gt;</c> and a <c>VirtualList&lt;long&gt;</c> on one page could both be
/// <c>ni-list-4</c>; then
/// <c>aria-activedescendant</c>, the tooltip of the active row, and the focus return of the row menu found the other
/// list's row.
/// Thread-safe: one <see cref="Interlocked"/> increment per list.</remarks>
internal static class ListIds
{
    /// <summary>The number of the last id handed out; a long never wraps in a process's life.</summary>
    private static long _Last;

    /// <summary>A new list id, unique in the process: <c>ni-list-</c> and a number.</summary>
    /// <returns>The id.</returns>
    internal static string Next() => Invariant($"ni-list-{Interlocked.Increment(ref _Last)}");
}
