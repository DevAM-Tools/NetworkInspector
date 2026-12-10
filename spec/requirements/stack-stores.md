<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Stack (chunked stores, 2Q cache, and slab allocator)

**Purpose:** Provide lock-free grow-only and append-only chunked storage building blocks, a weight-bounded scan-resistant two-queue cache, and a reusable bump-allocating slab allocator for capture caches, columnar value series, frame slabs, and protocol state.
**Consumers:** Library developers storing dense or append-only sequences read concurrently across threads, caching weighted entries without scan pollution, and carving contiguous regions from shared slabs without per-item heap allocation, and contract authors implementing capture sources and stateful components.
**Not for:** Protocol-specific effect replay (covered by Packet), roaring presence bitmaps (covered by Index), per-packet field storage (covered by Field), or columnar value-cache queries (covered by ValueCache).

### Chunked outer table and lock-free chunked stores

- **REQ-STACK-CHUNKED-OUTER** — The system shall provide a chunked outer table (`ChunkedOuterArray<TChunk>`) configured by a
    chunk exponent in `4..20` (`16` to `1,048,576` slots per inner chunk, refusing exponents outside `4..20`), exposing
    `ChunkShift`, `ChunkSize` (`2^shift`), `ChunkMask` (`ChunkSize - 1`), and `DecomposeIndex` into `(chunkIndex, slotIndex)`;
    lock-free chunk reads shall return `null` for unallocated or out-of-range chunk indices, on-demand chunk allocation shall
    invoke the caller's chunk factory at most once per absent chunk while refusing chunk indices exceeding `MaxOuterChunks`
    ([core-collections § Chunked outer table and stores](../../docs/reference/core-collections.md#chunked-outer-table-and-stores))
    and overlapping allocation calls, and `Clear` (when idle) shall drop all installed chunks.
  - **Done when:** A developer creates an outer table with shift `4` (chunk size `16`, mask `15`), decomposes index `35` into
    `(2, 3)`, reads chunk `2` as `null`, allocates chunk `2` once (second call returns the same chunk without calling the
    factory), observes refusal for shift `3`, shift `21`, or a chunk index past `MaxOuterChunks`, and observes chunk `2`
    absent after `Clear`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ChunkedOuterArray.cs`](../../NetworkInspector.Core/Collections/ChunkedOuterArray.cs) `ChunkedOuterArray<TChunk>`

- **REQ-STACK-CHUNKED-STORE** — The system shall provide single-writer, multi-reader dense grow-only
    (`ChunkedGrowOnlyStore<T>`) and packed append-only (`ChunkedAppendOnlyStore<T>`) chunked stores parameterized by chunk
    exponent (`4..20`) and an optional unset sentinel (defaulting to `default(T)`); both stores shall append single entries
    and atomic multi-entry ranges (empty span is a no-op; readers see all or none of an appended range) without moving
    previously stored chunks and shall support clearing when idle into a fresh generation; the dense store shall support
    indexed reads (returning `false` or the unset sentinel for invalid, unpublished, or unallocated indices), contiguous range
    reads into a caller span (padding leading negative indices with absence and stopping cleanly without overflow), and
    published-chunk span reads clipped to the lesser of a caller committed count and the store count; the packed store shall
    support in-place `ref readonly` borrowing of published entries without copying, consistent copy reads, and
    allocation-free binary search over entries appended in strictly ascending sort-key order (returning `-1` / `false` if not
    found).
  - **Done when:** A developer appends single items and a multi-chunk range to both stores, reads published chunks clipped to
    a lower committed count, performs a range read starting at `-2` observing two leading absent slots followed by elements
    `0..`, binary-searches ascending sort keys observing exact indices and absence for missing keys, and clears both stores
    observing count `0` and previously valid indices returning absent.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ChunkedGrowOnlyStore.cs`](../../NetworkInspector.Core/Collections/ChunkedGrowOnlyStore.cs) `ChunkedGrowOnlyStore<T>`, [`ChunkedAppendOnlyStore.cs`](../../NetworkInspector.Core/Collections/ChunkedAppendOnlyStore.cs) `ChunkedAppendOnlyStore<T>`

- **REQ-STACK-CHUNKED-CONCURRENCY** — The system shall exhibit lock-free concurrent reads of published slots on chunked
    stores while a single writer appends entries, with release-acquire publication through the published count ensuring no
    reader observes a partially written slot and with clearing between idle sessions resetting into a fresh generation so no
    post-clear read observes pre-clear slots; overlapping writes on the same store shall throw `InvalidOperationException`.
  - **Done when:** Four reader threads continuously read indexed slots, published chunks, and binary-search results while one
    writer thread appends 20,000 ordered entries (and between idle phases clears and refills the store into a fresh
    generation); every observed slot equals its written value, no reader observes a partial range or stale pre-clear entry,
    and overlapping concurrent appends fail loudly.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ChunkedGrowOnlyStore.cs`](../../NetworkInspector.Core/Collections/ChunkedGrowOnlyStore.cs) `ChunkedGrowOnlyStore<T>.AppendRange`, [`ChunkedAppendOnlyStore.cs`](../../NetworkInspector.Core/Collections/ChunkedAppendOnlyStore.cs) `ChunkedAppendOnlyStore<T>.AppendRange`

### Scan-resistant two-queue cache

- **REQ-STACK-TWO-QUEUE-CACHE** — The system shall provide a weight-bounded scan-resistant two-queue (2Q) cache
    (`TwoQueueCache<TKey, TValue>`) with four modes
    ([core-collections § Two-queue cache modes](../../docs/reference/core-collections.md#two-queue-cache-modes)): unbounded
    (no eviction; weigher still tracks total weight), simple bounded (FIFO-first eviction from the first-access queue with
    optional ghost budget defaulting to the total budget), standard 2Q (`25 %` first-access queue and `50 %` ghost budget by
    integer division), and custom 2Q (explicit non-negative 64-bit total, first-access, and ghost budgets, refusing negative
    budgets or a first-access budget exceeding the total budget); the cache shall clamp every weigher result below `1` to `1`
    (defaulting to weight `1` per entry), record each entry's weight at insert or update without re-weighing later, track
    64-bit total weight and 64-bit ghost-dropped count without wrap, preserve FIFO order on first-access hits and in-place
    updates while promoting frequent-queue hits and in-place updates to most-recent, record only first-access evictions
    (never frequent-queue evictions or explicit removals) in the ghost set, promote returning keys found in the ghost set
    into the frequent queue on re-insertion, enforce budgets after every insertion or update (storing nothing and skipping
    the weigher when total budget is `0` while `GetOrAdd` still invokes the factory), reset all queues and counters on
    `Clear`, and require caller mutual exclusion for shared access.
  - **Done when:** A developer populates a 2Q cache with hot keys (re-inserted after first-access eviction so they promote to
    the frequent queue), floods it with a one-time scan exceeding the cache budget, and observes the hot keys retained while
    scan keys pass through the first-access queue, total weight staying at or below the budget, an entry heavier than the
    ghost budget incrementing `GhostDroppedCount`, in-place updates preserving FIFO order in the first-access queue while
    promoting to most-recent in the frequent queue, neither frequent-queue eviction nor explicit removal triggering ghost
    promotion, and negative or inconsistent budgets refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`TwoQueueCache.cs`](../../NetworkInspector.Core/Cache/TwoQueueCache.cs) `TwoQueueCache<TKey, TValue>`, [`GhostSet.cs`](../../NetworkInspector.Core/Cache/GhostSet.cs) `GhostSet<TKey>`

### Reusable bump slab allocator

- **REQ-STACK-SLAB-ALLOCATOR** — The system shall provide a reusable single-threaded bump-allocating slab allocator
    (`SlabAllocator<T>`) that pre-allocates a fixed-capacity contiguous backing array (refusing non-positive capacities) and
    carves non-overlapping contiguous `SlabAllocation<T>` regions without per-allocation heap calls; each handed-out region
    shall keep its backing array alive independently after the allocator moves on or is dropped, requesting zero slots shall
    succeed without consuming space, and requesting more slots than remain (including overflow-sized counts) shall return
    `false` cleanly without throwing or mutating the bump offset.
  - **Done when:** A developer allocates a 100-slot slab, carves non-overlapping regions of sizes `10`, `20`, and `30` (plus
    a `0`-slot region), observes a `64`-slot request and a huge overflow-sized request return `false` without changing the
    offset, drops the allocator while keeping one region alive, and reads the region's stored values intact.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`SlabAllocator.cs`](../../NetworkInspector.Core/Fields/SlabAllocator.cs) `SlabAllocator<T>`, [`SlabAllocation.cs`](../../NetworkInspector.Core/Fields/SlabAllocation.cs) `SlabAllocation<T>`
