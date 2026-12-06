// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>The merged latest notice of a row source, handed from the thread that raised it to the circuit of one
/// list.</summary>
/// <remarks>
/// Thread safety: any thread may call <see cref="Post"/>; the circuit calls <see cref="TryTake"/>. One short
/// <see cref="Lock"/> guards the pair (primitive 4: no I/O, allocation, await, or callback while held): a
/// <see cref="RowSourceChange"/> is 17 bytes, so a plain write could tear <c>Count</c> against <c>Generation</c>, the
/// pairing a
/// list must never see, and <see cref="Volatile"/> has no form for a struct of that size.
/// Perf: only the notice that finds nothing pending returns <see langword="true"/>, so the owner posts one call to the
/// circuit
/// per render however many notices arrive (1,000,000 notices per second cost one queued call and no allocation).
/// </remarks>
/// <seealso cref="VirtualList{TItem}"/>
internal sealed class PendingChange
{
    /// <summary>Guards the fields below.</summary>
    private readonly Lock _Lock = new();

    /// <summary>The merged notice.</summary>
    private RowSourceChange _Change;

    /// <summary>Whether a notice waits.</summary>
    private bool _HasPending;

    /// <summary>Merges a notice into the pending one: the higher generation wins with its count, an equal generation
    /// keeps the
    /// larger count, and <see cref="RowSourceChange.Replaced"/> is OR-ed so a replace followed by growth is not
    /// lost.</summary>
    /// <param name="change">The notice.</param>
    /// <returns><see langword="true"/> only for the notice that found nothing pending: its caller posts the one
    /// apply.</returns>
    internal bool Post(RowSourceChange change)
    {
        lock (_Lock)
        {
            if (!_HasPending)
            {
                _Change = change;
                _HasPending = true;
                return true;
            }

            RowSourceChange pending = _Change;
            bool replaced = pending.Replaced || change.Replaced;
            _Change = change.Generation > pending.Generation
                ? change with { Replaced = replaced }
                : change.Generation == pending.Generation
                    ? new RowSourceChange(Math.Max(change.Count, pending.Count), pending.Generation, replaced)
                    : pending with { Replaced = replaced };
            return false;
        }
    }

    /// <summary>Takes the merged notice and clears it.</summary>
    /// <param name="change">The notice when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when nothing was pending.</returns>
    internal bool TryTake(out RowSourceChange change)
    {
        lock (_Lock)
        {
            change = _Change;
            bool had = _HasPending;
            _HasPending = false;
            return had;
        }
    }
}
