// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Messages;

/// <summary>The hash of a message key that selects its slot in the hub's table. Stateless; thread-safe.</summary>
internal static class MessageKeyHash
{
    /// <summary>Seed of the slot hash.</summary>
    internal const ulong SlotSeed = 0;

    /// <summary>Seed of the second, independent hash: it identifies a text longer than messages.textSize, and with the
    /// slot hash
    /// it forms the 128-bit <see cref="Identity"/> the hub remembers for a deleted entry.</summary>
    internal const ulong SecondSeed = 0x9E3779B97F4A7C15;

    /// <summary>FNV-1a offset basis (64 bit).</summary>
    private const ulong _Offset = 0xCBF29CE484222325;

    /// <summary>FNV-1a prime (64 bit).</summary>
    private const ulong _Prime = 0x100000001B3;

    /// <summary>64-bit hash of a message key: type, source, instance, text, exception type, exception
    /// message.</summary>
    /// <param name="type">The message type.</param>
    /// <param name="source">The source.</param>
    /// <param name="instance">The instance <c>kind:instance</c>, or <see langword="null"/> for none.</param>
    /// <param name="text">The full text.</param>
    /// <param name="exceptionType">The exception's full type name, or <see langword="null"/>.</param>
    /// <param name="exceptionMessage">The exception's message, or <see langword="null"/>.</param>
    /// <param name="seed">The seed: <see cref="SlotSeed"/> or <see cref="SecondSeed"/>.</param>
    /// <returns>The hash.</returns>
    /// <remarks>Perf: word-wise FNV-1a variant, four UTF-16 chars per multiply (<see cref="MemoryMarshal.Read{T}"/>
    /// over
    /// <see cref="MemoryMarshal.AsBytes{T}(ReadOnlySpan{T})"/> of a 4-char slice),
    /// <see cref="BitOperations.RotateLeft(ulong, int)"/>
    /// by 23 after each multiply, the 0–3 tail chars packed into one word, and each string's length mixed in after it
    /// so
    /// ("ab","c") and ("a","bc") differ. A marker word (0 = no exception, 1 = exception) precedes the two exception
    /// strings, so
    /// "no exception" differs from an exception with empty texts. No allocation. The words are read in the machine's
    /// byte order:
    /// the hash lives only in this process. The hash only selects a slot: identity is the field compare of
    /// <see cref="MessageSlot.Matches"/>, so a collision costs one more probe and never merges two messages.</remarks>
    internal static ulong Compute(MessageType type, string source, string? instance, string text, string? exceptionType,
        string? exceptionMessage,
        ulong seed)
    {
        ulong hash = _Mix(_Offset ^ seed, (ulong)type);
        hash = _Add(hash, source);

        // A marker word (0 = no instance, 1 = instance) keeps "no instance" apart from an instance text.
        hash = instance is null
            ? _Mix(hash, 0)
            : _Add(_Mix(hash, 1), instance);
        hash = _Add(hash, text);
        if (exceptionType is null && exceptionMessage is null)
        {
            return _Mix(hash, 0);
        }

        hash = _Mix(hash, 1);
        hash = _Add(hash, exceptionType ?? string.Empty);
        return _Add(hash, exceptionMessage ?? string.Empty);
    }

    /// <summary>The 128-bit identity of a message key: the slot hash in the high half, the second hash in the low
    /// half.</summary>
    /// <param name="slotHash">The hash with <see cref="SlotSeed"/>.</param>
    /// <param name="secondHash">The hash of the same key with <see cref="SecondSeed"/>.</param>
    /// <returns>The identity.</returns>
    /// <remarks>The hub's memory of deleted entries stores only this value, not the key's strings, so a remembered
    /// deletion
    /// costs a fixed size whatever the text length. Two independent 64-bit hashes make a false "returned" mark for a
    /// different
    /// message about as likely as a 128-bit collision; the mark is a hint to a person, never a key that merges
    /// entries.</remarks>
    internal static UInt128 Identity(ulong slotHash, ulong secondHash) => ((UInt128)slotHash << 64) | secondHash;

    /// <summary>Mixes one string into the hash: whole 4-char words, then the packed tail, then the length.</summary>
    /// <param name="hash">The hash so far.</param>
    /// <param name="text">The string.</param>
    /// <returns>The new hash.</returns>
    private static ulong _Add(ulong hash, string text)
    {
        ReadOnlySpan<char> span = text;
        int index = 0;
        for (; index + 4 <= span.Length; index += 4)
        {
            hash = _Mix(hash, MemoryMarshal.Read<ulong>(MemoryMarshal.AsBytes(span.Slice(index, 4))));
        }

        // The 0–3 remaining chars, 16 bits each, in one word.
        ulong tail = 0;
        for (int shift = 0; index < span.Length; index++, shift += 16)
        {
            tail |= (ulong)span[index] << shift;
        }

        hash = _Mix(hash, tail);
        return _Mix(hash, (ulong)span.Length);
    }

    /// <summary>One FNV-1a step on a word, followed by a rotation that spreads the high bits.</summary>
    /// <param name="hash">The hash so far.</param>
    /// <param name="word">The word.</param>
    /// <returns>The new hash.</returns>
    private static ulong _Mix(ulong hash, ulong word) => BitOperations.RotateLeft((hash ^ word) * _Prime, 23);
}

/// <summary>
/// One entry of the message hub: its key, its shown text, and its counters. The key fields are immutable; the count and
/// the
/// last time change lock-free on every repeat.
/// </summary>
/// <remarks>Thread safety: <see cref="TryHit"/> and the readers are lock-free; <see cref="Retire"/> and
/// <see cref="UnseenEpoch"/> writes run under the hub's insert lock.</remarks>
internal sealed class MessageSlot
{
    #region Key and text

    /// <summary>Marks a freed table slot so a probe chain is not cut (open addressing); retired from the start, so it
    /// never matches.</summary>
    internal static MessageSlot Tombstone { get; } = _CreateTombstone();

    /// <summary>Creates the one tombstone: id 0, empty key, retired.</summary>
    /// <returns>The tombstone.</returns>
    private static MessageSlot _CreateTombstone()
    {
        MessageSlot tombstone = new(0, 0, MessageType.Info, string.Empty, null, string.Empty, false, 0, 0, 0, null,
            null, null, null, false,
            0);
        _ = tombstone.Retire();
        return tombstone;
    }

    /// <summary>Creates a live slot with count 1.</summary>
    /// <param name="hash">The slot hash of the key.</param>
    /// <param name="id">The entry id.</param>
    /// <param name="type">The message type.</param>
    /// <param name="source">The source.</param>
    /// <param name="instance">The instance <c>kind:instance</c>, or <see langword="null"/> for none.</param>
    /// <param name="text">The shown text (the full text, or the kept prefix plus the shortened mark).</param>
    /// <param name="shortened">Whether <paramref name="text"/> was shortened.</param>
    /// <param name="fullLength">Length in chars of the full text.</param>
    /// <param name="keptLength">Length in chars of the kept prefix of a shortened text; the full length
    /// otherwise.</param>
    /// <param name="secondHash">The second hash of the key (<see cref="MessageKeyHash.SecondSeed"/>), computed at every
    /// insert.</param>
    /// <param name="exceptionType">The exception's full type name, or <see langword="null"/>.</param>
    /// <param name="exceptionMessage">The exception's message, or <see langword="null"/>.</param>
    /// <param name="exceptionText">The exception chain for the list, or <see langword="null"/>.</param>
    /// <param name="stackTrace">The shortened stack frames of the exception chain, or <see langword="null"/> (also
    /// while
    /// <c>messages.stackTraces</c> was off at the arrival).</param>
    /// <param name="returned">Whether the message arrived again after its previous entry was deleted.</param>
    /// <param name="ticks">UTC ticks of the first arrival.</param>
    internal MessageSlot(ulong hash, long id, MessageType type, string source, string? instance, string text,
        bool shortened, int fullLength,
        int keptLength, ulong secondHash, string? exceptionType, string? exceptionMessage, string? exceptionText,
            string? stackTrace,
        bool returned, long ticks)
    {
        Hash = hash;
        Id = id;
        Type = type;
        Source = source;
        Instance = instance;
        Text = text;
        Shortened = shortened;
        FullLength = fullLength;
        KeptLength = keptLength;
        SecondHash = secondHash;
        ExceptionType = exceptionType;
        ExceptionMessage = exceptionMessage;
        ExceptionText = exceptionText;
        StackTrace = stackTrace;
        Returned = returned;
        _FirstTicks = ticks;
        _LastTicks = ticks;
    }

    /// <summary>The slot hash of the key.</summary>
    internal ulong Hash { get; }

    /// <summary>The entry id.</summary>
    internal long Id { get; }

    /// <summary>The message type.</summary>
    internal MessageType Type { get; }

    /// <summary>The source.</summary>
    internal string Source { get; }

    /// <summary>The instance <c>kind:instance</c>, or <see langword="null"/> for none; part of the key.</summary>
    internal string? Instance { get; }

    /// <summary>The shown text.</summary>
    internal string Text { get; }

    /// <summary>Whether <see cref="Text"/> was shortened.</summary>
    internal bool Shortened { get; }

    /// <summary>Length in chars of the full text.</summary>
    internal int FullLength { get; }

    /// <summary>Length in chars of the kept prefix (the full length when not shortened).</summary>
    internal int KeptLength { get; }

    /// <summary>The second hash of the key; <see cref="Matches"/> reads it only for a shortened text.</summary>
    internal ulong SecondHash { get; }

    /// <summary>The 128-bit identity of the key that the hub remembers when the entry is deleted.</summary>
    /// <seealso cref="MessageKeyHash.Identity"/>
    internal UInt128 Identity => MessageKeyHash.Identity(Hash, SecondHash);

    /// <summary>The exception's full type name, or <see langword="null"/>.</summary>
    internal string? ExceptionType { get; }

    /// <summary>The exception's message, or <see langword="null"/>.</summary>
    internal string? ExceptionMessage { get; }

    /// <summary>The exception chain for the list, or <see langword="null"/>.</summary>
    internal string? ExceptionText { get; }

    /// <summary>The stack frames that <see cref="ExceptionText"/> does not repeat, shortened at
    /// <c>messages.textSize</c>; or
    /// <see langword="null"/> without an exception, without frames, or when <c>messages.stackTraces</c> was off at the
    /// arrival.</summary>
    internal string? StackTrace { get; }

    /// <summary>Whether the message arrived again after its previous entry was deleted (the hub remembered the
    /// deletion).</summary>
    internal bool Returned { get; }

    /// <summary>UTC ticks of the earliest arrival; only moves backward (compare-exchange keeps the minimum), because
    /// two racing
    /// first emits may insert with the later of their two times and count the earlier one as a repeat.</summary>
    private long _FirstTicks;

    /// <summary>UTC ticks of the earliest arrival.</summary>
    internal long FirstTicks => Volatile.Read(ref _FirstTicks);

    /// <summary>Whether the slot holds exactly this key: ordinal compare of every field; a shortened text compares its
    /// length,
    /// its kept prefix, and its <see cref="MessageKeyHash.SecondSeed"/> hash.</summary>
    /// <param name="hash">The slot hash of the key.</param>
    /// <param name="type">The message type.</param>
    /// <param name="source">The source.</param>
    /// <param name="instance">The instance, or <see langword="null"/> for none.</param>
    /// <param name="text">The full text.</param>
    /// <param name="exceptionType">The exception's full type name, or <see langword="null"/>.</param>
    /// <param name="exceptionMessage">The exception's message, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for the same key.</returns>
    internal bool Matches(ulong hash, MessageType type, string source, string? instance, string text,
        string? exceptionType,
        string? exceptionMessage)
    {
        if (hash != Hash || type != Type || !string.Equals(source, Source, StringComparison.Ordinal)
            || !string.Equals(instance, Instance, StringComparison.Ordinal)
            || !string.Equals(exceptionType, ExceptionType, StringComparison.Ordinal)
            || !string.Equals(exceptionMessage, ExceptionMessage, StringComparison.Ordinal))
        {
            return false;
        }

        if (!Shortened)
        {
            return string.Equals(text, Text, StringComparison.Ordinal);
        }

        // A shortened entry keeps only a prefix: the length, the prefix, and an independent second hash identify the
        // rest.
        // Perf: hashing the full text again costs O(length) and no allocation, only for texts above messages.textSize.
        return text.Length == FullLength
            && text.AsSpan(0, KeptLength).SequenceEqual(Text.AsSpan(0, KeptLength))
            && MessageKeyHash.Compute(type, source, instance, text, exceptionType, exceptionMessage, MessageKeyHash
                .SecondSeed) == SecondHash;
    }

    #endregion

    #region Counters

    /// <summary>Count of arrivals while live (≥ 1); the bitwise complement of the final count once retired (&lt;
    /// 0).</summary>
    /// <remarks>Invariant: one word says "retired" and "how many arrivals". Written only by <see cref="TryHit"/> and
    /// <see cref="Retire"/> with compare-exchange loops; <see cref="Interlocked.Increment(ref long)"/> would corrupt a
    /// complement
    /// and lose the count of a deleted entry.</remarks>
    private long _Count = 1;

    /// <summary>UTC ticks of the latest arrival; only moves forward (compare-exchange keeps the maximum).</summary>
    private long _LastTicks;

    /// <summary>The seen mark in which the entry last counted as unseen; 0 = never. Written under the hub's insert lock
    /// only,
    /// read lock-free with <c>Volatile.Read</c>.</summary>
    internal int UnseenEpoch;

    /// <summary>How often the message arrived; the final count once retired.</summary>
    internal long Count
    {
        get
        {
            long count = Volatile.Read(ref _Count);
            return count < 0
                ? ~count
                : count;
        }
    }

    /// <summary>UTC ticks of the latest arrival.</summary>
    internal long LastTicks => Volatile.Read(ref _LastTicks);

    /// <summary>Whether the slot was retired (removed, deleted, or cleared).</summary>
    internal bool IsRetired => Volatile.Read(ref _Count) < 0;

    /// <summary>Counts one more arrival at <paramref name="ticks"/>.</summary>
    /// <param name="ticks">UTC ticks of the arrival.</param>
    /// <returns>The new count, or 0 when the slot is retired (the caller then inserts a new entry).</returns>
    internal long TryHit(long ticks)
    {
        // Perf: lock-free; one compare-exchange in the uncontended case, no allocation. The loop continues with the
        // value the
        // compare-exchange saw, never with a second read.
        long count = Volatile.Read(ref _Count);
        while (true)
        {
            if (count < 0)
            {
                return 0;
            }

            long seen = Interlocked.CompareExchange(ref _Count, count + 1, count);
            if (seen == count)
            {
                break;
            }

            count = seen;
        }

        // The last time keeps the maximum: two racing hits may arrive in either order.
        long last = Volatile.Read(ref _LastTicks);
        while (ticks > last)
        {
            long seen = Interlocked.CompareExchange(ref _LastTicks, ticks, last);
            if (seen == last)
            {
                break;
            }

            last = seen;
        }

        // The first time keeps the minimum. Perf: one Volatile read per repeat; the compare-exchange runs only for a
        // hit that is
        // earlier than the stored first time, which happens only while racing first emits settle.
        long first = Volatile.Read(ref _FirstTicks);
        while (ticks < first)
        {
            long seen = Interlocked.CompareExchange(ref _FirstTicks, ticks, first);
            if (seen == first)
            {
                break;
            }

            first = seen;
        }

        return count + 1;
    }

    /// <summary>Retires the slot: later hits return 0. Called under the hub's insert lock.</summary>
    /// <returns>The final count.</returns>
    internal long Retire()
    {
        long count = Volatile.Read(ref _Count);
        while (count >= 0)
        {
            long seen = Interlocked.CompareExchange(ref _Count, ~count, count);
            if (seen == count)
            {
                return count;
            }

            count = seen;
        }

        return ~count;
    }

    /// <summary>The entry as read now.</summary>
    /// <returns>A new entry record.</returns>
    internal MessageEntry ToEntry() => new(new MessageId(Id), Type, Source, Text, Shortened, ExceptionText, Count,
        new DateTimeOffset(FirstTicks, TimeSpan.Zero), new DateTimeOffset(LastTicks, TimeSpan.Zero), Instance, Returned,
            StackTrace);

    #endregion
}
