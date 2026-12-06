// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>One submission in the command log.</summary>
/// <param name="Sequence">The sequence number taken at submit.</param>
/// <param name="Time">When the command was submitted.</param>
/// <param name="Origin">Where it came from.</param>
/// <param name="Target">The target text as given, or <see langword="null"/>.</param>
/// <param name="Name">The command name, clipped to 128 characters.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="Error">The error code when it did not end ok.</param>
/// <param name="Duration">From submit to answer.</param>
/// <param name="ParametersJson">The parameters, compact, secrets masked, cut at <c>commands.logEntrySize</c>: the kept
/// part, <c>…</c>,
/// and the hit sentence when cut.</param>
/// <param name="ParametersShortened">Whether <paramref name="ParametersJson"/> was cut at <c>commands.logEntrySize</c>;
/// the command
/// ran with its full parameters either way.</param>
/// <param name="ParametersBytes">The UTF-8 size of the compact parameters before any cut; without a cut, the size of
/// <paramref name="ParametersJson"/> (also for a text that stands for parameters that were not read or are not
/// JSON).</param>
public sealed record CommandLogEntry(long Sequence, DateTimeOffset Time, CommandOrigin Origin, string? Target,
    string Name,
    CommandOutcome Outcome, CommandErrorCode? Error, TimeSpan Duration, string ParametersJson,
        bool ParametersShortened = false,
    long ParametersBytes = 0);

/// <summary>
/// The newest submissions of every command, a ring of <c>commands.logEntries</c> entries. Thread-safe: append and read
/// take one
/// short lock that only moves references; strings and arrays are allocated outside it (a moved count retries); events
/// are raised
/// after it.
/// </summary>
/// <seealso cref="CommandPipeline"/>
public sealed class CommandLog
{
    #region State

    /// <summary>The first capacity; the ring doubles up to the ceiling, so a large stored value allocates nothing at
    /// start.</summary>
    private const int _InitialCapacity = 64;

    /// <summary>Guards the ring.</summary>
    private readonly Lock _Lock = new();

    /// <summary>Live <c>commands.logEntries</c>.</summary>
    private readonly Limit _Entries;

    /// <summary>Where the first trim of the run is reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>Reports the first trim once per run.</summary>
    private readonly LimitNotice _TrimNotice = new();

    /// <summary>The entries in arrival order: the oldest at <see cref="_Start"/>.</summary>
    private CommandLogEntry?[] _Ring = new CommandLogEntry?[_InitialCapacity];

    /// <summary>Index of the oldest entry.</summary>
    private int _Start;

    /// <summary>Entries in the ring.</summary>
    private int _Count;

    /// <summary>Moves on every append.</summary>
    private long _Version;

    /// <summary>Creates an empty log.</summary>
    /// <param name="entries">Live <c>commands.logEntries</c>.</param>
    /// <param name="messages">Where the first trim of the run is reported.</param>
    internal CommandLog(Limit entries, IMessageSink messages)
    {
        _Entries = entries;
        _Messages = messages;
    }

    /// <summary>Moves on every append.</summary>
    public long Version => Interlocked.Read(ref _Version);

    /// <summary>Raised after every append. Handlers only signal.</summary>
    public event EventHandler? Changed;

    /// <summary>The capacity of the ring array, for tests.</summary>
    internal int Capacity
    {
        get
        {
            lock (_Lock)
            {
                return _Ring.Length;
            }
        }
    }

    #endregion

    #region Append and read

    /// <summary>Appends one entry; the oldest leave when the ring is at <c>commands.logEntries</c>.</summary>
    /// <param name="entry">The entry.</param>
    internal void Append(CommandLogEntry entry)
    {
        long ceiling = Math.Min(_Entries.Ceiling, Array.MaxLength);
        int removed = 0;

        // The lock holds no allocation: a needed larger array is allocated outside it and the append retries; a racing
        // append that grew first makes the spare array unneeded, and the next round checks again.
        CommandLogEntry?[]? grown = null;
        while (true)
        {
            int needed = 0;
            lock (_Lock)
            {
                // A lowered limit: the oldest leave until one place is free.
                while (_Count > 0 && _Count >= ceiling)
                {
                    _Ring[_Start] = null;
                    _Start = (_Start + 1) % _Ring.Length;
                    _Count--;
                    removed++;
                }

                // Grow by doubling up to the ceiling, into the array allocated before this round.
                if (_Count == _Ring.Length)
                {
                    int length = (int)Math.Min(2L * _Ring.Length, ceiling);
                    if (grown is null || grown.Length != length)
                    {
                        needed = length;
                    }
                    else
                    {
                        for (int index = 0; index < _Count; index++)
                        {
                            grown[index] = _Ring[(_Start + index) % _Ring.Length];
                        }

                        _Ring = grown;
                        _Start = 0;
                    }
                }

                if (needed == 0)
                {
                    _InsertLocked(entry);
                    _ = Interlocked.Increment(ref _Version);
                }
            }

            if (needed == 0)
            {
                break;
            }

            grown = new CommandLogEntry?[needed];
        }

        if (removed > 0 && _TrimNotice.TryFire())
        {
            _Messages.Emit(MessageType.Warning, "commands", BaseAppLimits.HitMessage(_Entries,
                Invariant($"The command log reached {_Entries.Definition.Format(_Entries.Value)} entries and removed the oldest")));
        }

        SafeEvents.Raise(Changed, this, _Messages, "commands", "CommandLog.Changed");
    }

    /// <summary>Places an entry in sequence order; the caller holds the lock and made room for one more.</summary>
    /// <param name="entry">The entry.</param>
    /// <remarks>Invariant: the ring is ordered by <see cref="CommandLogEntry.Sequence"/> from <see cref="_Start"/>,
    /// oldest first, so
    /// the trim removes the oldest submission and a page is one binary search away. Perf: commands mostly finish in
    /// submission
    /// order, so the entry usually stays at the end; a late finisher moves past the few entries that finished before
    /// it. No
    /// allocation.</remarks>
    private void _InsertLocked(CommandLogEntry entry)
    {
        int length = _Ring.Length;
        int position = _Count;
        while (position > 0 && _Ring[(_Start + position - 1) % length]!.Sequence > entry
            .Sequence) // Non-null: inside the count.
        {
            _Ring[(_Start + position) % length] = _Ring[(_Start + position - 1) % length];
            position--;
        }

        _Ring[(_Start + position) % length] = entry;
        _Count++;
    }

    /// <summary>Copies the entries whose sequence is below <paramref name="below"/>, newest first, at most as many as
    /// <paramref name="destination"/> holds.</summary>
    /// <param name="below">Only sequence numbers below this one; every entry when null.</param>
    /// <param name="destination">Receives the entries.</param>
    /// <returns>The number copied; fewer than the destination holds only at the oldest entry.</returns>
    /// <remarks>Cost: one binary search and the copied entries under the lock; no allocation.</remarks>
    internal int ReadBelow(long? below, Span<CommandLogEntry> destination)
    {
        lock (_Lock)
        {
            // The first logical index whose sequence is at or above the bound: everything before it is below.
            int low = 0;
            int high = _Count;
            if (below is { } bound)
            {
                while (low < high)
                {
                    int middle = low + ((high - low) / 2);
                    if (_Ring[(_Start + middle) % _Ring.Length]!.Sequence < bound) // Non-null: inside the count.
                    {
                        low = middle + 1;
                    }
                    else
                    {
                        high = middle;
                    }
                }

                high = low;
            }

            int copied = Math.Min(high, destination.Length);
            for (int index = 0; index < copied; index++)
            {
                destination[index] = _Ring[(_Start + high - 1 - index) % _Ring.Length]!; // Non-null: inside the count.
            }

            return copied;
        }
    }

    /// <summary>The entries, newest first by sequence.</summary>
    /// <returns>A copy.</returns>
    public IReadOnlyList<CommandLogEntry> Read()
    {
        // The copy is allocated outside the lock for the count seen; a count that moved in between retries with the new
        // count.
        CommandLogEntry[] copy = [];
        bool copied = false;
        while (!copied)
        {
            int count;
            lock (_Lock)
            {
                count = _Count;
            }

            copy = count == 0 ? [] : new CommandLogEntry[count];
            lock (_Lock)
            {
                if (_Count == count)
                {
                    // The ring is in sequence order (_InsertLocked), so newest first is the ring read backwards; no
                    // sort.
                    for (int index = 0; index < count; index++)
                    {
                        copy[index] = _Ring[(_Start + count - 1 - index) % _Ring
                            .Length]!; // Non-null: inside the count.
                    }

                    copied = true;
                }
            }
        }

        return copy;
    }

    #endregion
}
