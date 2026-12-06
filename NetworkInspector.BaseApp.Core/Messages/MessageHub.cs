// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Messages;

/// <summary>
/// The message list of the application: every message of the core, plugins, and agents arrives here, equal messages are
/// counted
/// on one entry, and the list is a ring of <c>messages.entries</c> entries in arrival order. There is no rate limit:
/// every
/// message is accepted at any input rate, memory is bounded by the ring, and no emitter waits for the UI, the log file,
/// or a
/// reader. Every distinct message is kept (in a type count), removed by the ring (in
/// <see cref="MessageCounts.Removed"/>), or
/// deleted by a person.
/// </summary>
/// <remarks>
/// Thread safety: both <c>Emit</c> overloads from any thread; repeats are lock-free; inserts, ring removals, deletes,
/// clears, the seen
/// mark, the counters, and the memory of deleted entries take one <see cref="Lock"/> with a short section (no I/O, no
/// callback, no
/// allocation besides the new slot, a table growth, a new ring array, or a growth of the deletion memory's dictionary).
/// Primitive, cheapest correct first: one compare-exchange on the repeat count (one
/// word, the hot path); one lock where several words change together (table, ring, counters); readers hold the lock
/// only to copy
/// a few fields (<see cref="View"/>, <see cref="Counts"/>), so a reader never stalls an emitter for longer than one
/// insert.
/// Rejected: a lock-free ring (the table, the ring, and six counters must change together on every insert; a second
/// lock-free
/// structure would not remove the lock of the table); a channel between emitters and one writer thread (an emitter
/// could not see
/// its own entry at once, and a full channel would have to drop or block).
/// <para>Architecture: docs/architecture.md § BaseApp.Core.</para>
/// </remarks>
/// <seealso cref="MessageView"/>
/// <seealso cref="LogFile"/>
public sealed class MessageHub : IMessageSink
{
    #region State and construction

    /// <summary>Initial length of the table and the ring; both are powers of two.</summary>
    private const int _InitialLength = 64;

    /// <summary>The level word of each message type in the log file, indexed by <see cref="MessageType"/>.</summary>
    private static readonly string[] _Levels = ["Error", "Warning", "Info"];

    /// <summary>Whether this thread is raising <see cref="Changed"/>; a nested raise is skipped.</summary>
    [ThreadStatic]
    private static bool _Raising;

    /// <summary>The clock of the arrival times.</summary>
    private readonly TimeProvider _Time;

    /// <summary>Live <c>messages.entries</c>: the size of the ring.</summary>
    private readonly Limit _Entries;

    /// <summary>Live <c>messages.textSize</c>: the longest shown text in UTF-8 bytes.</summary>
    private readonly Limit _TextSize;

    /// <summary>The log file, or <see langword="null"/> when the run has none.</summary>
    private readonly LogFile? _Log;

    /// <summary>Live <c>messages.stackTraces</c>: whether a new entry keeps the stack trace of its exception, or
    /// <see langword="null"/> to keep none.</summary>
    private readonly Func<bool>? _StackTraces;

    /// <summary>The one lock of inserts, removals, deletes, clears, the seen mark, and the counters.</summary>
    private readonly Lock _InsertLock = new();

    /// <summary>The live entries by id; written under the lock only.</summary>
    private readonly Dictionary<long, MessageSlot> _ById = [];

    /// <summary>Reports the first trim of the run once.</summary>
    private readonly LimitNotice _TrimNotice = new();

    /// <summary>Open-addressing table of live slots and tombstones; a power of two, published with Volatile
    /// writes.</summary>
    private MessageSlot?[] _Table = new MessageSlot?[_InitialLength];

    /// <summary>Live slots in <see cref="_Table"/>.</summary>
    private int _Live;

    /// <summary>Tombstones in <see cref="_Table"/>.</summary>
    private int _Tombstones;

    /// <summary>The ring of entries in arrival order, published with Volatile writes.</summary>
    private MessageSlot?[] _Ring = new MessageSlot?[_InitialLength];

    /// <summary>Index of the oldest entry in <see cref="_Ring"/>.</summary>
    private int _RingStart;

    /// <summary>Entries in <see cref="_Ring"/>.</summary>
    private int _RingCount;

    /// <summary>The id of the newest entry. Overflow: at a billion messages a second a long lasts 292 years.</summary>
    private long _LastId;

    /// <summary>Moves on every visible change; read and written with Interlocked.</summary>
    private long _Version;

    /// <summary>Error entries in the list.</summary>
    private long _Errors;

    /// <summary>Warning entries in the list.</summary>
    private long _Warnings;

    /// <summary>Info entries in the list.</summary>
    private long _Infos;

    /// <summary>Error entries unseen since the last seen mark.</summary>
    private long _UnseenErrors;

    /// <summary>Warning entries unseen since the last seen mark.</summary>
    private long _UnseenWarnings;

    /// <summary>Entries the ring removed, cumulative.</summary>
    private long _Removed;

    /// <summary>The current seen mark; starts at 1 (0 is "never"); written under the lock with Volatile
    /// writes.</summary>
    private int _SeenEpoch = 1;

    /// <summary>Entries into the insert lock; a test reads it to prove a storm of repeats stays out of the
    /// lock.</summary>
    private long _LockEntries;

    /// <summary>Identities of deleted entries (<see cref="MessageKeyHash.Identity"/>), oldest deletion first; at most
    /// the live
    /// <c>messages.entries</c> ceiling. Guarded by <see cref="_InsertLock"/>.</summary>
    /// <remarks>A linked list, not a queue: a message that returns leaves the memory at once (O(1) through its node),
    /// so no
    /// stale copy stays behind to take a place or to forget a later deletion of the same message too early.</remarks>
    private readonly LinkedList<UInt128> _DeletedOrder = new();

    /// <summary>The nodes of <see cref="_DeletedOrder"/> by identity, for the lookup at an insert. Guarded by
    /// <see cref="_InsertLock"/>.</summary>
    private readonly Dictionary<UInt128, LinkedListNode<UInt128>> _Deleted = [];

    /// <summary>Creates an empty hub.</summary>
    /// <param name="time">The clock of the arrival times.</param>
    /// <param name="entries">Live <c>messages.entries</c>.</param>
    /// <param name="textSize">Live <c>messages.textSize</c>.</param>
    /// <param name="log">The log file that receives every new message and every power-of-two repeat, or
    /// <see langword="null"/>.</param>
    /// <param name="stackTraces">The live switch <c>messages.stackTraces</c>, read once per new entry with an
    /// exception: whether the
    /// entry keeps the exception's stack trace (<see cref="MessageEntry.StackTrace"/>). <see langword="null"/>, the
    /// default, keeps
    /// none. The log file keeps the stack trace either way. Called from any emitting thread, so it must be thread-safe
    /// and cheap.</param>
    /// <exception cref="ArgumentNullException"><paramref name="time"/>, <paramref name="entries"/>, or
    /// <paramref name="textSize"/> is null.</exception>
    public MessageHub(TimeProvider time, Limit entries, Limit textSize, LogFile? log, Func<bool>? stackTraces = null)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(textSize);
        _Time = time;
        _Entries = entries;
        _TextSize = textSize;
        _Log = log;
        _StackTraces = stackTraces;
    }

    /// <summary>Raised at an insert, a power-of-two count, an unseen flip, a delete, a clear, and a seen mark. A
    /// handler only
    /// signals (sets a flag for a coalesced refresh); it must not read the list or emit in the handler's thread for
    /// long.</summary>
    /// <remarks>Perf: under a flood this runs once per insert, so its cost per insert is one call per subscriber; a
    /// throwing
    /// handler becomes one Error, and a raise from inside a handler on the same thread is skipped.</remarks>
    public event EventHandler? Changed;

    /// <summary>Moves on every change a reader may want to see; compare two reads to find out whether to
    /// refresh.</summary>
    public long Version => Interlocked.Read(ref _Version);

    /// <summary>Entries into the insert lock since the hub was created.</summary>
    internal long LockEntries => Interlocked.Read(ref _LockEntries);

    /// <summary>Length of the published ring array; a test reads it to prove growth by doubling.</summary>
    internal int RingLength => Volatile.Read(ref _Ring).Length;

    /// <summary>How many deleted messages the hub remembers now; a test reads it to prove the bound and that a second
    /// delete of
    /// the same message adds no second key.</summary>
    internal int DeletedRemembered
    {
        get
        {
            lock (_InsertLock)
            {
                return _Deleted.Count;
            }
        }
    }

    #endregion

    #region Emit

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="text"/> is
    /// null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined value.</exception>
    public void Emit(MessageType type, string source, string text, Exception? exception = null) => _Emit(type, source,
        null, text, exception);

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="text"/> is
    /// null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException"><paramref name="instance"/> is not of the form <c>kind:instance</c> (a bug
    /// of the
    /// emitter: the instance comes from the application's own target ids, not from foreign text).</exception>
    public void Emit(MessageType type, string source, string text, string? instance, Exception? exception = null)
    {
        // Security: the instance reaches every list row and every filter; only the checked form is stored, so no
        // markup, space,
        // or control enters with it. Rejected: storing any text and escaping it at display (a filter could then never
        // match it).
        if (instance is not null && !TargetInstanceId.TryParse(instance, out _, out string? problem))
        {
            throw new ArgumentException(problem, nameof(instance));
        }

        _Emit(type, source, instance, text, exception);
    }

    /// <summary>Emits one message with its key: type, source, instance, text, exception.</summary>
    /// <param name="type">The kind.</param>
    /// <param name="source">The source.</param>
    /// <param name="instance">The checked instance, or null.</param>
    /// <param name="text">The text.</param>
    /// <param name="exception">The exception, or null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="text"/> is
    /// null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined value.</exception>
    private void _Emit(MessageType type, string source, string? instance, string text, Exception? exception)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)type, (int)MessageType.Info);

        // The key: exception members are read guarded, because a hostile Message getter must not break the emitter.
        string? exceptionType = exception?.GetType().FullName;
        string? exceptionMessage = exception is null
            ? null
            : SafeExceptionText.Message(exception);
        long ticks = _Time.GetUtcNow().UtcTicks;
        ulong hash = MessageKeyHash.Compute(type, source, instance, text, exceptionType, exceptionMessage,
            MessageKeyHash.SlotSeed);

        // Repeat path. Perf: lock-free probe of the published table, one field compare, one compare-exchange on the
        // count; no
        // allocation and no notice unless the new count is a power of two (1, 2, 4, …), so a burst of equal messages
        // costs the UI
        // and the log file log2(n) updates. A retired slot (deleted meanwhile) falls through to the insert path.
        MessageSlot? slot = _FindLive(Volatile.Read(ref _Table), hash, type, source, instance, text, exceptionType,
            exceptionMessage);
        if (slot is not null)
        {
            long count = slot.TryHit(ticks);
            if (count > 0)
            {
                _AfterRepeat(slot, text, count, ticks);
                return;
            }
        }

        _Insert(hash, type, source, instance, text, exception, exceptionType, exceptionMessage, ticks);
    }

    /// <summary>Finds the live slot of a key in <paramref name="table"/>.</summary>
    /// <param name="table">The published table.</param>
    /// <param name="hash">The slot hash of the key.</param>
    /// <param name="type">The message type.</param>
    /// <param name="source">The source.</param>
    /// <param name="instance">The instance, or <see langword="null"/>.</param>
    /// <param name="text">The full text.</param>
    /// <param name="exceptionType">The exception type, or <see langword="null"/>.</param>
    /// <param name="exceptionMessage">The exception message, or <see langword="null"/>.</param>
    /// <returns>The live slot, or <see langword="null"/>.</returns>
    private static MessageSlot? _FindLive(MessageSlot?[] table, ulong hash, MessageType type, string source,
        string? instance, string text,
        string? exceptionType, string? exceptionMessage)
    {
        // Linear probe: null ends the chain, a tombstone or a retired slot continues it. The table is at most half
        // full, so a
        // null exists and the loop ends; the bound guards anyway.
        int mask = table.Length - 1;
        int index = (int)(hash & (ulong)mask);
        for (int probe = 0; probe < table.Length; probe++)
        {
            MessageSlot? slot = Volatile.Read(ref table[index]);
            if (slot is null)
            {
                return null;
            }

            if (!slot.IsRetired && slot.Matches(hash, type, source, instance, text, exceptionType, exceptionMessage))
            {
                return slot;
            }

            index = (index + 1) & mask;
        }

        return null;
    }

    /// <summary>The work after a counted repeat: the unseen flip and, at a power-of-two count, the log line and the
    /// notice.</summary>
    /// <param name="slot">The repeated entry.</param>
    /// <param name="text">The full text of the repeat.</param>
    /// <param name="count">The new count.</param>
    /// <param name="ticks">UTC ticks of the repeat.</param>
    private void _AfterRepeat(MessageSlot slot, string text, long count, long ticks)
    {
        // Unseen flip. Perf: the lock is taken at most once per entry between two seen marks, so a storm of repeats
        // stays
        // lock-free and allocation-free. Invariant: an entry counts at most once per seen mark, because the flip and
        // the counter
        // change under the same lock that MarkSeen and every removal take.
        bool raised = false;
        if (slot.Type != MessageType.Info && Volatile.Read(ref slot.UnseenEpoch) != Volatile.Read(ref _SeenEpoch))
        {
            bool flipped = false;
            lock (_InsertLock)
            {
                _ = Interlocked.Increment(ref _LockEntries);
                if (!slot.IsRetired && slot.UnseenEpoch != _SeenEpoch)
                {
                    Volatile.Write(ref slot.UnseenEpoch, _SeenEpoch);
                    _AddUnseenLocked(slot.Type, 1);
                    _ = Interlocked.Increment(ref _Version);
                    flipped = true;
                }
            }

            if (flipped)
            {
                _RaiseChanged();
                raised = true;
            }
        }

        // Power-of-two repeats are the only ones that reach the log file and the UI.
        if (BitOperations.IsPow2(count))
        {
            _ = Interlocked.Increment(ref _Version);
            _Log?.Write(new DateTimeOffset(ticks, TimeSpan.Zero), _Levels[(int)slot.Type], slot.Source, text
                + Invariant($" (count {count})"));
            if (!raised)
            {
                _RaiseChanged();
            }
        }
    }

    /// <summary>Inserts a new entry, or counts a repeat that another thread inserted first.</summary>
    /// <param name="hash">The slot hash of the key.</param>
    /// <param name="type">The message type.</param>
    /// <param name="source">The source.</param>
    /// <param name="instance">The checked instance, or <see langword="null"/>.</param>
    /// <param name="text">The full text.</param>
    /// <param name="exception">The exception, or <see langword="null"/>.</param>
    /// <param name="exceptionType">The exception type, or <see langword="null"/>.</param>
    /// <param name="exceptionMessage">The exception message, or <see langword="null"/>.</param>
    /// <param name="ticks">UTC ticks of the arrival.</param>
    private void _Insert(ulong hash, MessageType type, string source, string? instance, string text,
        Exception? exception, string? exceptionType,
        string? exceptionMessage, long ticks)
    {
        // The shown text and the exception chain are built before the lock, so the lock section allocates the slot and,
        // when the
        // table or the ring must grow (doubling, so rarely and amortized), the larger array; a delete allocates outside
        // it.
        long ceiling = _TextSize.Ceiling;
        bool shortened = Encoding.UTF8.GetByteCount(text) > ceiling;
        int kept = shortened
            ? _PrefixLength(text, ceiling)
            : text.Length;
        string shown = shortened
            ? string.Concat(text.AsSpan(0, kept), "… (shortened)")
            : text;

        // The second hash identifies a shortened text in Matches and, with the slot hash, the entry in the deletion
        // memory.
        // Perf: one more O(length) pass per new entry, never per repeat (the repeat path above ends before this
        // method).
        ulong secondHash = MessageKeyHash.Compute(type, source, instance, text, exceptionType, exceptionMessage,
            MessageKeyHash.SecondSeed);
        UInt128 identity = MessageKeyHash.Identity(hash, secondHash);

        // The chain with its stack traces is built at most once: the log file writes it whole, the entry keeps the
        // frames shortened
        // while messages.stackTraces is on.
        string? exceptionText = null;
        string? described = null;
        string? stack = null;
        if (exception is not null)
        {
            exceptionText = SafeExceptionText.Describe(exception);

            // Security: stack frames name files, folders, and user names, and the entry reaches the Messages page,
            // Copy, and agents
            // (messages.list). So the entry keeps them only while messages.stackTraces is on, read once per new entry:
            // an entry keeps
            // what it got at its arrival, and a repeat never asks again (the key holds no stack, so equal messages
            // still collapse).
            // Rejected: stripping paths from the frames (incomplete for names inside frames and misleading as
            // diagnosis). Residual:
            // the local log file keeps every stack trace, which the person needs for diagnosis.
            // Perf: the chain with frames is built only when the entry or the log file takes it.
            if (_StackTraces?.Invoke() == true)
            {
                described = SafeExceptionText.Describe(exception, withStackTrace: true);
                stack = _StackOf(described, exceptionText, ceiling);
            }
            else if (_Log is not null)
            {
                described = SafeExceptionText.Describe(exception, withStackTrace: true);
            }
        }

        MessageSlot? repeat = null;
        long repeatCount = 0;
        bool removed = false;
        lock (_InsertLock)
        {
            _ = Interlocked.Increment(ref _LockEntries);

            // Another thread may have inserted the same key since the lock-free probe: count on its entry.
            MessageSlot? existing = _FindLive(_Table, hash, type, source, instance, text, exceptionType,
                exceptionMessage);
            long count = existing?.TryHit(ticks) ?? 0;
            if (count > 0)
            {
                repeat = existing;
                repeatCount = count;
            }
            else
            {
                // A remembered deletion of this message marks the new entry and leaves the memory: the next delete
                // remembers it anew.
                bool returned = _ForgetDeletedLocked(identity);
                MessageSlot slot = new(hash, ++_LastId, type, source, instance, shown, shortened, text.Length, kept,
                    secondHash, exceptionType,
                    exceptionMessage, exceptionText, stack, returned, ticks);
                if (type != MessageType.Info)
                {
                    slot.UnseenEpoch = _SeenEpoch;
                    _AddUnseenLocked(type, 1);
                }

                _AddTypeLocked(type, 1);
                _TableInsertLocked(slot);
                _ById.Add(slot.Id, slot);
                removed = _PushLocked(slot);
                _ = Interlocked.Increment(ref _Version);
            }
        }

        if (repeat is not null)
        {
            _AfterRepeat(repeat, text, repeatCount, ticks);
            return;
        }

        // After the lock: the full text (with the stack traces) reaches the log file; the trim is reported once per
        // run.
        if (_Log is not null)
        {
            string logText = described is null
                ? text
                : text + " | " + described;
            _Log.Write(new DateTimeOffset(ticks, TimeSpan.Zero), _Levels[(int)type], source, logText);
        }

        if (removed && _TrimNotice.TryFire())
        {
            Emit(MessageType.Warning, "messages", BaseAppLimits.HitMessage(_Entries,
                Invariant($"The message list reached {_Entries.Definition.Format(_Entries.Value)} entries and removed the oldest")));
        }

        _RaiseChanged();
    }

    /// <summary>The stack frames of an exception chain that its list text does not repeat, shortened like a message
    /// text.</summary>
    /// <param name="described">The chain with stack traces (<see cref="SafeExceptionText.Describe"/> with stack
    /// traces).</param>
    /// <param name="exceptionText">The chain without stack traces, as the entry shows it.</param>
    /// <param name="ceiling">The live <c>messages.textSize</c> ceiling in UTF-8 bytes (<see cref="long.MaxValue"/> when
    /// off).</param>
    /// <returns>The frames, or <see langword="null"/> when no level of the chain has frames (never thrown).</returns>
    /// <remarks>Both texts are built level by level in the same way; the one with stack traces inserts a line break and
    /// the
    /// frames after each level that has any. So the texts agree up to the first frames: the common prefix is exactly
    /// what the
    /// entry already shows, and the rest is the frames of that level onward, each inner level's <c>Type: message</c>
    /// between
    /// them. Equal texts mean no frames. Only line breaks are trimmed at the start, so the first frame keeps its
    /// indentation like
    /// the others. Security: the frames are plugin input (a hostile exception may override <c>StackTrace</c>); the
    /// length rule of
    /// the text bounds them, and every reader renders them as text.</remarks>
    private static string? _StackOf(string described, string exceptionText, long ceiling)
    {
        ReadOnlySpan<char> frames = described.AsSpan(described.AsSpan().CommonPrefixLength(exceptionText)).TrimStart("\r\n")
            .TrimEnd();
        if (frames.IsEmpty)
        {
            return null;
        }

        // Shortened with the rule and the mark of the text: a whole-character prefix within the byte budget.
        if (Encoding.UTF8.GetByteCount(frames) <= ceiling)
        {
            return frames.ToString();
        }

        return string.Concat(frames[.._PrefixLength(frames, ceiling)], "… (shortened)");
    }

    /// <summary>The longest prefix of <paramref name="text"/> whose UTF-8 bytes fit <paramref name="maxBytes"/>, ending
    /// on a
    /// character boundary (a surrogate pair is kept or dropped whole).</summary>
    /// <param name="text">The text.</param>
    /// <param name="maxBytes">The byte budget.</param>
    /// <returns>The prefix length in chars.</returns>
    private static int _PrefixLength(ReadOnlySpan<char> text, long maxBytes)
    {
        long bytes = 0;
        int index = 0;
        while (index < text.Length)
        {
            char c = text[index];
            int chars = 1;
            int size;
            if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                chars = 2;
                size = 4;
            }
            else
            {
                // A lone surrogate is written as the 3-byte replacement character, as Encoding.UTF8 counts it.
                size = c < 0x80
                    ? 1
                    : c < 0x800
                        ? 2
                        : 3;
            }

            if (bytes + size > maxBytes)
            {
                break;
            }

            bytes += size;
            index += chars;
        }

        return index;
    }

    #endregion

    #region Table and ring

    /// <summary>Inserts a slot into the table, growing it first when the load would pass one half.</summary>
    /// <param name="slot">The new slot.</param>
    private void _TableInsertLocked(MessageSlot slot)
    {
        MessageSlot?[] table = _Table;
        if ((_Live + _Tombstones + 1) * 2L > table.Length)
        {
            // Grow (or clean): the next power of two of at least four times the live slots, tombstones dropped.
            int length = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(_InitialLength, (_Live + 1) * 4));
            MessageSlot?[] grown = new MessageSlot?[length];
            foreach (MessageSlot? old in table)
            {
                if (old is not null && !ReferenceEquals(old, MessageSlot.Tombstone) && !old.IsRetired)
                {
                    _Place(grown, old);
                }
            }

            _Tombstones = 0;
            Volatile.Write(ref _Table, grown);
            table = grown;
        }

        if (ReferenceEquals(_Place(table, slot), MessageSlot.Tombstone))
        {
            _Tombstones--;
        }

        _Live++;
    }

    /// <summary>Writes a slot at the first free or tombstoned position of its probe chain.</summary>
    /// <param name="table">The table.</param>
    /// <param name="slot">The slot.</param>
    /// <returns>What the position held: <see langword="null"/> or the tombstone.</returns>
    private static MessageSlot? _Place(MessageSlot?[] table, MessageSlot slot)
    {
        int mask = table.Length - 1;
        int index = (int)(slot.Hash & (ulong)mask);
        while (true)
        {
            MessageSlot? current = table[index];
            if (current is null || ReferenceEquals(current, MessageSlot.Tombstone))
            {
                Volatile.Write(ref table[index], slot);
                return current;
            }

            index = (index + 1) & mask;
        }
    }

    /// <summary>Replaces a slot of the table by the tombstone (found by reference along its probe chain).</summary>
    /// <param name="slot">The slot to remove.</param>
    private void _TombstoneLocked(MessageSlot slot)
    {
        MessageSlot?[] table = _Table;
        int mask = table.Length - 1;
        int index = (int)(slot.Hash & (ulong)mask);
        for (int probe = 0; probe < table.Length; probe++)
        {
            MessageSlot? current = table[index];
            if (current is null)
            {
                return;
            }

            if (ReferenceEquals(current, slot))
            {
                Volatile.Write(ref table[index], MessageSlot.Tombstone);
                _Live--;
                _Tombstones++;
                return;
            }

            index = (index + 1) & mask;
        }
    }

    /// <summary>Appends a slot to the ring: trims after a lowered limit, grows, and overwrites the oldest when
    /// full.</summary>
    /// <param name="slot">The new slot.</param>
    /// <returns><see langword="true"/> when entries were removed.</returns>
    /// <remarks>Invariant: an array that a <see cref="MessageView"/> may hold is either the current ring or one the hub
    /// never
    /// writes again (growth, shrink, delete, and clear build a new array); the only in-place write into a published
    /// array is the
    /// overwrite of its oldest position, which a view detects by the id.</remarks>
    private bool _PushLocked(MessageSlot slot)
    {
        long ceiling = _Entries.Ceiling;
        bool removed = false;

        // 1. Shrink after a lowered value: keep the newest ceiling − 1, then a smaller array.
        if (_RingCount >= ceiling)
        {
            while (_RingCount > ceiling - 1)
            {
                _RemoveOldestLocked(overwrite: false);
                removed = true;
            }

            int target = (int)Math.Max(_InitialLength, ceiling);
            if (_Ring.Length > target)
            {
                _RebuildLocked(target, skip: null);
            }
        }

        // 2. Grow by doubling up to the ceiling (Array.MaxLength caps it when off; a ring that cannot grow behaves as
        // full).
        if (_RingCount == _Ring.Length && _Ring.Length < ceiling)
        {
            long length = Math.Min(Math.Min(2L * _Ring.Length, ceiling), Array.MaxLength);
            if (length > _Ring.Length)
            {
                _RebuildLocked((int)length, skip: null);
            }
        }

        // 3. Write: overwrite the oldest in place when full, else append.
        MessageSlot?[] ring = _Ring;
        if (_RingCount == ring.Length)
        {
            _RemoveOldestLocked(overwrite: true);
            removed = true;
            Volatile.Write(ref ring[_RingStart], slot);
            _RingStart = (_RingStart + 1) % ring.Length;
        }
        else
        {
            Volatile.Write(ref ring[(_RingStart + _RingCount) % ring.Length], slot);
            _RingCount++;
        }

        return removed;
    }

    /// <summary>Removes the oldest entry of the ring and counts it in <see cref="MessageCounts.Removed"/>.</summary>
    /// <param name="overwrite">Whether the caller overwrites its position next (start and count then stay for the
    /// caller).</param>
    /// <remarks>Without <paramref name="overwrite"/> the retired slot stays in the array: a view taken before still
    /// shows it,
    /// and a later write overwrites it.</remarks>
    private void _RemoveOldestLocked(bool overwrite)
    {
        MessageSlot slot = _Ring[_RingStart]!; // Non-null: called only with at least one entry in the ring.
        _RetireLocked(slot);
        _Removed++;
        if (!overwrite)
        {
            _RingStart = (_RingStart + 1) % _Ring.Length;
            _RingCount--;
        }
    }

    /// <summary>Retires a slot and removes it from the table, the id index, and the counters.</summary>
    /// <param name="slot">The slot.</param>
    private void _RetireLocked(MessageSlot slot)
    {
        // Retire first: a racing lock-free repeat then misses and inserts a new entry instead of counting on a removed
        // one.
        _ = slot.Retire();
        _TombstoneLocked(slot);
        _ = _ById.Remove(slot.Id);
        _AddTypeLocked(slot.Type, -1);
        if (slot.Type != MessageType.Info && slot.UnseenEpoch == _SeenEpoch)
        {
            _AddUnseenLocked(slot.Type, -1);
        }
    }

    /// <summary>Copies the ring into a new array of <paramref name="length"/> in arrival order from index 0 and
    /// publishes it.</summary>
    /// <param name="length">The new length; at least the entries kept.</param>
    /// <param name="skip">An entry to leave out, or <see langword="null"/>.</param>
    private void _RebuildLocked(int length, MessageSlot? skip) => _CopyLocked(new MessageSlot?[length], skip);

    /// <summary>Copies the ring into <paramref name="target"/> in arrival order from index 0 and publishes
    /// it.</summary>
    /// <param name="target">A fresh array no view holds, at least as long as the entries kept.</param>
    /// <param name="skip">An entry to leave out (a delete), or <see langword="null"/>.</param>
    private void _CopyLocked(MessageSlot?[] target, MessageSlot? skip)
    {
        MessageSlot?[] old = _Ring;
        int count = 0;
        for (int index = 0; index < _RingCount; index++)
        {
            MessageSlot? slot = old[(_RingStart + index) % old.Length];
            if (!ReferenceEquals(slot, skip))
            {
                target[count++] = slot;
            }
        }

        _RingStart = 0;
        _RingCount = count;
        Volatile.Write(ref _Ring, target);
    }

    #endregion

    #region Counters

    /// <summary>Adds <paramref name="delta"/> to the type counter of <paramref name="type"/>.</summary>
    /// <param name="type">The message type.</param>
    /// <param name="delta">+1 or −1.</param>
    private void _AddTypeLocked(MessageType type, long delta)
    {
        switch (type)
        {
            case MessageType.Error:
                _Errors += delta;
                break;
            case MessageType.Warning:
                _Warnings += delta;
                break;
            default:
                _Infos += delta;
                break;
        }
    }

    /// <summary>Adds <paramref name="delta"/> to the unseen counter of an Error or a Warning.</summary>
    /// <param name="type">Error or Warning.</param>
    /// <param name="delta">+1 or −1.</param>
    private void _AddUnseenLocked(MessageType type, long delta)
    {
        if (type == MessageType.Error)
        {
            _UnseenErrors += delta;
        }
        else
        {
            _UnseenWarnings += delta;
        }
    }

    /// <summary>The counters of the list; O(1), so a badge read costs the same at 10,000 and at 10,000,000
    /// entries.</summary>
    public MessageCounts Counts
    {
        get
        {
            lock (_InsertLock)
            {
                return new MessageCounts(_Errors, _Warnings, _Infos, _UnseenErrors, _UnseenWarnings, _Removed);
            }
        }
    }

    #endregion

    #region Reads

    /// <summary>The list as it is now, for lists and paging; O(1), never copies the list.</summary>
    /// <returns>The view; the default (empty) view when the list is empty.</returns>
    public MessageView View()
    {
        lock (_InsertLock)
        {
            if (_RingCount == 0)
            {
                return default;
            }

            MessageSlot?[] ring = _Ring;
            int newestIndex = (_RingStart + _RingCount - 1) % ring.Length;
            return new MessageView(ring, newestIndex, _RingCount, new MessageId(ring[newestIndex]!
                .Id)); // Non-null: inside the count.
        }
    }

    /// <summary>All entries, newest first by arrival (id descending). O(entries): a cold path for tests only, so it
    /// stays internal;
    /// lists, pages, and applications use <see cref="View"/>.</summary>
    /// <returns>The entries.</returns>
    internal IReadOnlyList<MessageEntry> Read()
    {
        MessageView view = View();
        MessageEntry[] entries = new MessageEntry[view.Count];
        int read = view.Read(0, entries);
        return read == entries.Length
            ? entries
            : entries[..read];
    }

    #endregion

    #region Changes by a person

    /// <summary>Deletes one entry and remembers its message, so the next equal message starts an entry marked
    /// <see cref="MessageEntry.Returned"/>; the log file keeps its line.</summary>
    /// <param name="id">The entry id.</param>
    /// <returns><see langword="false"/> for an unknown id.</returns>
    /// <remarks>Perf: copy-on-delete, O(entries) for a user or agent action, never on a hot path; a view taken before
    /// keeps the
    /// old array and still shows the entry until its next refresh. The new array and the memory's node are allocated
    /// outside the
    /// insert lock, so emitting threads wait only for the copy; a ring that changed its length meanwhile makes the next
    /// round
    /// allocate again. The node is allocated once: an id names one slot for its whole life (ids are never reused), so
    /// its
    /// identity cannot change between rounds.</remarks>
    public bool TryDelete(MessageId id)
    {
        MessageSlot?[]? spare = null;
        LinkedListNode<UInt128>? node = null;
        while (true)
        {
            int length;
            UInt128 identity;
            lock (_InsertLock)
            {
                _ = Interlocked.Increment(ref _LockEntries);
                if (!_ById.TryGetValue(id.Value, out MessageSlot? slot))
                {
                    return false;
                }

                length = _Ring.Length;
                if (spare is not null && spare.Length == length && node is not null)
                {
                    _RetireLocked(slot);
                    _CopyLocked(spare, skip: slot);
                    _RememberDeletedLocked(node);
                    _ = Interlocked.Increment(ref _Version);
                    break;
                }

                identity = slot.Identity;
            }

            spare = new MessageSlot?[length];
            node ??= new LinkedListNode<UInt128>(identity);
        }

        _RaiseChanged();
        return true;
    }

    /// <summary>Removes every entry; <see cref="MessageCounts.Removed"/> stays.</summary>
    /// <returns>The number of removed entries.</returns>
    /// <remarks>The memory of deleted entries stays as it is and gains nothing: a person who clears on purpose does not
    /// want each
    /// next message marked as returned, and a message deleted before the clear is still marked when it
    /// returns.</remarks>
    public int Clear()
    {
        int cleared;
        lock (_InsertLock)
        {
            _ = Interlocked.Increment(ref _LockEntries);
            cleared = _ById.Count;
            foreach (MessageSlot slot in _ById.Values)
            {
                _ = slot.Retire();
            }

            _ById.Clear();
            Volatile.Write(ref _Table, new MessageSlot?[_InitialLength]);
            Volatile.Write(ref _Ring, new MessageSlot?[_InitialLength]);
            _Live = 0;
            _Tombstones = 0;
            _RingStart = 0;
            _RingCount = 0;
            _Errors = 0;
            _Warnings = 0;
            _Infos = 0;
            _UnseenErrors = 0;
            _UnseenWarnings = 0;
            _ = Interlocked.Increment(ref _Version);
        }

        _RaiseChanged();
        return cleared;
    }

    /// <summary>Marks every entry as seen: the unseen counters drop to 0 until an Error or a Warning arrives or
    /// repeats.</summary>
    public void MarkSeen()
    {
        lock (_InsertLock)
        {
            _ = Interlocked.Increment(ref _LockEntries);

            // 0 stays "never"; a wrap after 2^31 marks could only re-count an entry that was last unseen 2^31 marks
            // ago.
            Volatile.Write(ref _SeenEpoch, _SeenEpoch == int.MaxValue
                ? 1
                : _SeenEpoch + 1);
            _UnseenErrors = 0;
            _UnseenWarnings = 0;
            _ = Interlocked.Increment(ref _Version);
        }

        _RaiseChanged();
    }

    #endregion

    #region Deletion memory

    /// <summary>Remembers the identity of a deleted entry, newest last, and forgets the oldest deletions above the live
    /// <c>messages.entries</c> ceiling.</summary>
    /// <param name="node">A detached node that holds the identity.</param>
    /// <remarks>Called under <see cref="_InsertLock"/>. Security: a person or an agent can delete without end, so the
    /// memory is a
    /// trust-boundary resource; it follows the ring's limit (the user sets one number for "how much the list
    /// remembers",
    /// <c>off</c> remembers every deletion, as the ring keeps every entry). Rejected: a fixed bound of its own (a
    /// second number a
    /// person would have to tune) and no bound (an agent loop of delete and emit would grow it forever). Residual risk:
    /// up to the
    /// ceiling times about 100 bytes (node and dictionary entry), about 1 MB at the default 10,000, far below the ring
    /// it follows.
    /// A lowered limit takes effect at the next delete. An identity already remembered is not added twice.</remarks>
    private void _RememberDeletedLocked(LinkedListNode<UInt128> node)
    {
        if (!_Deleted.TryAdd(node.Value, node))
        {
            return;
        }

        _DeletedOrder.AddLast(node);
        long ceiling = _Entries.Ceiling;
        while (_DeletedOrder.Count > ceiling)
        {
            LinkedListNode<UInt128> oldest = _DeletedOrder
                .First!; // Non-null: the count is above the ceiling, which is at least 0.
            _DeletedOrder.RemoveFirst();
            _ = _Deleted.Remove(oldest.Value);
        }
    }

    /// <summary>Forgets a remembered deletion of <paramref name="identity"/>.</summary>
    /// <param name="identity">The identity of the message that arrives (<see cref="MessageKeyHash.Identity"/>).</param>
    /// <returns><see langword="true"/> when the message was remembered as deleted: its new entry is marked
    /// returned.</returns>
    /// <remarks>Called under <see cref="_InsertLock"/> at a new entry only, never on the repeat path. Perf: one
    /// dictionary lookup;
    /// no allocation.</remarks>
    private bool _ForgetDeletedLocked(UInt128 identity)
    {
        if (!_Deleted.Remove(identity, out LinkedListNode<UInt128>? node))
        {
            return false;
        }

        _DeletedOrder.Remove(node);
        return true;
    }

    #endregion

    #region Notice

    /// <summary>Raises <see cref="Changed"/> unless this thread is raising a hub notice already (the guard is per
    /// thread, for every
    /// hub: a handler that emits into a second hub skips that hub's notice, which the second hub's
    /// <see cref="Version"/> still shows).</summary>
    /// <remarks>The guard stops the loop "a failing handler emits an Error, which raises Changed"; the entry is
    /// recorded and the
    /// version moved, so a reader still sees it.</remarks>
    private void _RaiseChanged()
    {
        if (_Raising)
        {
            return;
        }

        _Raising = true;
        try
        {
            SafeEvents.Raise(Changed, this, this, "messages", "MessageHub.Changed");
        }
        finally
        {
            _Raising = false;
        }
    }

    #endregion
}
