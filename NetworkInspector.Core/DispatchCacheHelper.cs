// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core;

/// <summary>
/// Extension methods on <see cref="Stack"/> for building pre-computed protocol dispatch
/// caches.
/// <para>
/// Call these methods once from <see cref="IProtocol.OnStart"/>; never call them
/// per packet. The cache eliminates per-packet protocol table lookups in the normal dispatch
/// path.
/// </para>
/// <para>
/// <b>Why OnStart:</b> the dispatch tables are frozen when the stack is built, and parse delegates exist only on the
/// built <see cref="Stack"/> (the builder's resolver always returns <see langword="null"/>). <c>OnStart</c> runs after
/// both are available, so a cache built there is a complete snapshot and stays valid for the lifetime of the stack.
/// A cache built any earlier would be empty or incomplete. Each build call enumerates the table and allocates the
/// result, which is why it is a startup cost and not a per-packet one.
/// </para>
/// <para>
/// <b>Single-protocol keys only:</b> a key that maps to zero or to several protocols is left out of every cache.
/// Several
/// protocols for one key need the full table dispatch (it decides among them), so the caller must keep that fallback
/// for keys the cache does not contain.
/// </para>
/// <para>
/// <b>Thread-safety:</b> stateless static methods. The returned arrays are not modified afterwards and may be read
/// concurrently by any number of threads.
/// </para>
/// <para>
/// <b>Omitted validation:</b> the <c>stack</c> argument is not checked for null. The caller is the <c>OnStart</c> hook,
/// which receives its own non-null stack.
/// </para>
/// <para>
/// <b>ID caches</b> (<see cref="BuildU64IdCache"/>, <see cref="BuildU64SparseIdCache"/>)
/// store <see cref="ProtocolId"/> values. Production dispatch uses these with
/// <see cref="MutField.CallCachedProtocolU64"/> so invalid ids return a <see cref="ParseError"/>.
/// </para>
/// <para>
/// <b>Delegate caches</b> (<see cref="BuildU64DelegateCache"/>,
/// <see cref="BuildU64SparseDelegateCache"/>) resolve <see cref="ProtocolId"/> to a
/// <see cref="ParseDelegate"/>. Prefer ID caches plus
/// <see cref="MutField.CallCachedProtocolU64"/> when the caller needs invalid-id errors.
/// </para>
/// </summary>
public static class DispatchCacheHelper
{
    #region Delegate caches

    /// <summary>
    /// Builds a dense <see cref="ParseDelegate"/>[] cache for a u64 dispatch table over the
    /// key domain <c>[0, <paramref name="domainSize"/>)</c>.
    /// For each key with exactly one registered protocol, the resolved
    /// <see cref="ParseDelegate"/> is stored at <c>cache[key]</c>; keys with zero or multiple
    /// protocols get <see langword="null"/> so the caller falls back to full table dispatch.
    /// <para>
    /// Intended for 8-bit key domains (e.g., IP protocol byte, IPv6 next-header byte)
    /// where the full 256-entry array costs only ~2 kB.
    /// At dispatch time: <c>cache[protocolByte]?.Invoke()</c> — one array load + direct call.
    /// </para>
    /// </summary>
    /// <returns>
    /// A dense array of length <paramref name="domainSize"/>; <see langword="null"/> entries mean "use table dispatch".
    /// Keys at or above <paramref name="domainSize"/> are not cached. The array is a snapshot, not updated afterwards.
    /// </returns>
    /// <remarks>
    /// An unknown table id yields an all-<see langword="null"/> array, not an exception, so a missing table degrades to
    /// the table dispatch fallback.
    /// </remarks>
    /// <param name="stack">The stack that owns the protocol table.</param>
    /// <param name="tableId">U64 protocol table to cache.</param>
    /// <param name="domainSize">Dense array length. Must be in <c>[1, 65536]</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="domainSize"/> is less than 1 or greater than 65536.
    /// </exception>
    public static ParseDelegate?[] BuildU64DelegateCache(
        this Stack stack, ProtocolTableId tableId, int domainSize)
    {
        _ValidateDenseDomainSize(domainSize);
        ParseDelegate?[] cache = new ParseDelegate?[domainSize];

        IEnumerable<KeyValuePair<ulong, ReadOnlyMemory<ProtocolId>>>? entries =
            stack.GetU64TableEntries(tableId);
        if (entries is null)
        {
            return cache;
        }

        foreach (KeyValuePair<ulong, ReadOnlyMemory<ProtocolId>> kvp in entries)
        {
            ulong key = kvp.Key;

            // Only cache single-protocol keys within the allocated domain; multi-protocol → fallback.
            // The comparison is done in ulong so a key above int range cannot wrap into a valid index.
            if (key < (ulong)domainSize && kvp.Value.Length == 1)
            {
                cache[key] = _CacheMatch(stack, tableId, kvp.Key, kvp.Value.Span[0]);
            }
        }

        return cache;
    }

    /// <summary>
    /// Builds a sparse <c>(<see cref="ulong"/>, <see cref="ParseDelegate"/>)[]</c> cache for
    /// a u64 dispatch table, containing one entry per key where exactly one protocol is
    /// registered.
    /// <para>
    /// Suitable for tables with few registered protocols (e.g., EtherType → 4–6 entries,
    /// link type → 1–3 entries). A linear scan over the returned array is faster than
    /// dictionary hashing for small entry counts — all entries fit in one or two L1 cache lines.
    /// At dispatch time: direct delegate call, no ID resolution or vtable lookup.
    /// </para>
    /// </summary>
    /// <param name="stack">The stack that owns the protocol table.</param>
    /// <param name="tableId">U64 protocol table to cache. An unknown id yields an empty array.</param>
    /// <returns>
    /// Pairs of key and delegate for every single-protocol key whose protocol has a parse delegate; empty when the
    /// table
    /// does not exist. Not sorted by key; look up by linear scan.
    /// </returns>
    public static (ulong Key, ParseDelegate Parse)[] BuildU64SparseDelegateCache(
        this Stack stack, ProtocolTableId tableId)
    {
        IEnumerable<KeyValuePair<ulong, ReadOnlyMemory<ProtocolId>>>? entries =
            stack.GetU64TableEntries(tableId);
        if (entries is null)
        {
            return [];
        }

        // The result size is unknown up front (only single-protocol keys qualify), so collect in a list and freeze
        // once.
        List<(ulong Key, ParseDelegate Parse)> result = [];
        foreach (KeyValuePair<ulong, ReadOnlyMemory<ProtocolId>> kvp in entries)
        {
            // Skip multi-protocol entries — those require the full table dispatch path.
            if (kvp.Value.Length == 1)
            {
                result.Add((kvp.Key, _CacheMatch(stack, tableId, kvp.Key, kvp.Value.Span[0])));
            }
        }

        return [.. result];
    }

    /// <summary>Binds the immutable match at startup. Each invocation supplies its actual caller and dispatch
    /// depth.</summary>
    /// <param name="stack">The stack whose table was inspected.</param>
    /// <param name="tableId">Table of the cached match.</param>
    /// <param name="key">Key of the cached match.</param>
    /// <param name="target">Unique protocol registered at the key.</param>
    /// <returns>The guarded dispatch for this table entry.</returns>
    private static ParseDelegate _CacheMatch(Stack stack, ProtocolTableId tableId, ulong key, ProtocolId target)
        => (in MutField parent, ReadOnlyMemory<byte> data, in ParseContext context) =>
        {
            DispatchContext dispatch = DispatchContext.ForU64(tableId, key, context.SelfProtocolId);
            return stack.CallDispatchedProtocol(target, in parent, data, in context, in dispatch);
        };

    #endregion

    #region Id caches

    /// <summary>
    /// Builds a pre-computed dense ID cache for a u64 dispatch table over the key domain
    /// <c>[0, <paramref name="domainSize"/>)</c>.
    /// For each key, if exactly one protocol is registered, its <see cref="ProtocolId"/> is
    /// stored at <c>cache[key]</c>; keys with zero or multiple protocols get
    /// <see langword="null"/> so the caller falls back to full table dispatch.
    /// <para>
    /// Intended for 8-bit key domains (e.g., IP protocol byte, IPv6 next-header byte)
    /// where the full 256-entry array costs only ~2 kB (<c>ProtocolId?</c> is 8 bytes) — smaller than a typical
    /// dictionary's bucket array.
    /// </para>
    /// </summary>
    /// <returns>
    /// A dense array of length <paramref name="domainSize"/>; <see langword="null"/> entries mean "use table dispatch".
    /// Keys at or above <paramref name="domainSize"/> are not cached. The array is a snapshot, not updated afterwards.
    /// </returns>
    /// <param name="stack">The stack that owns the protocol table.</param>
    /// <param name="tableId">U64 protocol table to cache.</param>
    /// <param name="domainSize">Dense array length. Must be in <c>[1, 65536]</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="domainSize"/> is less than 1 or greater than 65536.
    /// </exception>
    public static ProtocolId?[] BuildU64IdCache(
        this Stack stack, ProtocolTableId tableId, int domainSize)
    {
        _ValidateDenseDomainSize(domainSize);
        ProtocolId?[] cache = new ProtocolId?[domainSize];

        IEnumerable<KeyValuePair<ulong, ReadOnlyMemory<ProtocolId>>>? entries =
            stack.GetU64TableEntries(tableId);
        if (entries is null)
        {
            return cache;
        }

        foreach (KeyValuePair<ulong, ReadOnlyMemory<ProtocolId>> kvp in entries)
        {
            // Same rule as the delegate cache: single-protocol keys inside the domain only; the ulong comparison keeps
            // a huge key from wrapping into a valid index.
            ulong key = kvp.Key;
            if (key < (ulong)domainSize && kvp.Value.Length == 1)
            {
                cache[key] = kvp.Value.Span[0];
            }
        }

        return cache;
    }

    /// <summary>
    /// Builds a pre-computed sparse ID cache for a u64 dispatch table, containing one entry
    /// per key where exactly one protocol is registered.
    /// <para>
    /// Suitable for tables with few registered protocols (e.g., EtherType → 4–6 entries, link
    /// type → 1–3 entries). A linear scan over the returned array is faster than dictionary
    /// hashing for small entry counts.
    /// </para>
    /// </summary>
    /// <param name="stack">The stack that owns the protocol table.</param>
    /// <param name="tableId">U64 protocol table to cache.</param>
    /// <returns>Pairs of key and protocol id for every single-protocol key; empty when the table does not
    /// exist.</returns>
    public static (ulong Key, ProtocolId Id)[] BuildU64SparseIdCache(
        this Stack stack, ProtocolTableId tableId)
    {
        IEnumerable<KeyValuePair<ulong, ReadOnlyMemory<ProtocolId>>>? entries =
            stack.GetU64TableEntries(tableId);
        if (entries is null)
        {
            return [];
        }

        List<(ulong Key, ProtocolId Id)> result = [];
        foreach (KeyValuePair<ulong, ReadOnlyMemory<ProtocolId>> kvp in entries)
        {
            if (kvp.Value.Length == 1)
            {
                result.Add((kvp.Key, kvp.Value.Span[0]));
            }
        }

        return [.. result];
    }

    #endregion

    #region Dense domain limit

    /// <summary>
    /// Maximum dense-cache domain size (16-bit key). 8-bit callers pass 256 (~2 kB of delegates).
    /// Limit (value 65 536 · threat: a caller-supplied domain size turning one startup call into an arbitrarily
    /// large allocation or an array-constructor overflow · constant, because it is the key range of a 16-bit
    /// protocol field, not a host-dependent value · posture: secure by default, a larger domain is not offered; use the
    /// sparse caches for wider keys). At most 65 536 references (about 512 KB) are allocated per call.
    /// </summary>
    private const int _MaxDenseDomain = 65_536;

    /// <summary>
    /// Rejects non-positive and oversized dense domains so <c>OnStart</c> fails with a named
    /// <see cref="ArgumentOutOfRangeException"/> instead of an array-ctor overflow or OOM.
    /// </summary>
    /// <param name="domainSize">Requested dense array length.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="domainSize"/> is not in
    /// <c>[1, 65536]</c>.</exception>
    private static void _ValidateDenseDomainSize(int domainSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(domainSize, _MaxDenseDomain);
    }

    #endregion
}
