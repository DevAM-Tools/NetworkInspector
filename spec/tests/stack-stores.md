<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Test cards — Stack (chunked stores and 2Q cache)

Test content proving [stack-stores](../requirements/stack-stores.md). All cards are Contained and isolated for parallel execution.

### TEST-STACK-OUTER-ALLOC

- **Proves:** REQ-STACK-CHUNKED-OUTER
- **Class:** happy
- **Layer:** unit
- **Content:** Creates a `ChunkedOuterArray<T>` with shift `4` (chunk size `16`, mask `15`), decomposes index `35` into `(2, 3)`, reads chunk `2` as `null`, calls allocate on chunk `2` twice observing the factory runs once and returns the identical chunk both times, and clears the table observing chunk `2` absent again. Catches wrong shift/mask math, duplicate factory invocation, or stale chunks surviving clear.
- **State:** active · **Status:** ✅

### TEST-STACK-OUTER-GUARDS

- **Proves:** REQ-STACK-CHUNKED-OUTER
- **Class:** error
- **Layer:** unit
- **Content:** Attempts to construct `ChunkedOuterArray<T>` with shifts `3` and `21`, requests chunk allocation past `MaxOuterChunks` or with negative index, invokes a chunk factory that throws (installing no chunk and releasing the allocation gate so a subsequent allocation succeeds), and invokes re-entrant allocation from inside the factory. Every invalid call throws cleanly. Catches accepting invalid chunk shifts, stuck allocation gates after factory failure, or silent chunk loss.
- **State:** active · **Status:** ✅

### TEST-STACK-OUTER-CONCURRENT

- **Proves:** REQ-STACK-CHUNKED-OUTER
- **Class:** concurrency
- **Layer:** unit
- **Content:** On a `ChunkedOuterArray<T>` with shift `4`, one allocator thread installs chunks `0..255` across multiple outer-table doublings while concurrent reader threads look up every published chunk index. Every reader observes the exact installed chunk with zero misses across outer-table resizes. Catches torn outer-table growth or lost chunks across threads.
- **State:** active · **Status:** ✅

### TEST-STACK-STORE-DENSE-PACKED

- **Proves:** REQ-STACK-CHUNKED-STORE
- **Class:** happy
- **Layer:** unit
- **Content:** Exercises `ChunkedGrowOnlyStore<T>` and `ChunkedAppendOnlyStore<T>` with shift `4` and custom unset sentinel `-1`: single and multi-chunk range appends (plus empty range no-op), clipped published-chunk spans, negative-start contiguous range reads, in-place `ref readonly` borrows, ascending sort-key binary search, and `Clear()`. Catches broken chunk-boundary range copies, unclipped spans, negative-start offset bugs, or stale entries after clear.
- **State:** active · **Status:** ✅

### TEST-STACK-STORE-BOUNDARY

- **Proves:** REQ-STACK-CHUNKED-STORE
- **Class:** boundary
- **Layer:** unit
- **Content:** Tests empty and 1-element chunked stores with negative, at-count, and `int.MaxValue` indices, `int.MinValue`/`int.MaxValue` range reads without overflow, and binary search on 0, 1, and 2 ascending entries including keys below min, between entries, and above max. Catches off-by-one bounds checks in indexed reads, range-read overflow, chunk clipping, or binary search.
- **State:** active · **Status:** ✅

### TEST-STACK-STORE-CONCURRENT

- **Proves:** REQ-STACK-CHUNKED-CONCURRENCY
- **Class:** concurrency
- **Layer:** unit
- **Content:** One writer thread appends ordered multi-field entries (singly and via `AppendRange`) into `ChunkedGrowOnlyStore<T>` and `ChunkedAppendOnlyStore<T>` while concurrent reader threads read slots below the published count, scan published chunks, and binary-search keys, plus idle clear/refill generation isolation and overlapping-writer refusal. Catches missing release-acquire ordering, overlapping-writer races, or stale slots surviving reset.
- **State:** active · **Status:** ✅

### TEST-STACK-CACHE-2Q-SCAN

- **Proves:** REQ-STACK-TWO-QUEUE-CACHE
- **Class:** happy
- **Layer:** unit
- **Content:** Creates a standard 2Q `TwoQueueCache` with max weight `100`, promotes hot keys `1..10` from `A1in` via ghost into `Am`, and floods 200 one-time scan keys confirming hot keys remain cached, total weight stays `<= 100`, `Am` hits/updates promote to MRU while `A1in` preserves FIFO, and `Am` evictions do not enter ghost. Catches broken ghost promotion, scan pollution evicting frequent keys, or `Am` evictions polluting the ghost set.
- **State:** active · **Status:** ✅

### TEST-STACK-CACHE-FACTORY

- **Proves:** REQ-STACK-TWO-QUEUE-CACHE
- **Class:** happy
- **Layer:** unit
- **Content:** Exercises `TwoQueueCache.GetOrAdd` on miss (factory runs once), hit (factory skipped), and throwing factory (exception propagated, key stays absent, count unchanged). Catches `GetOrAdd` running factories on hits or caching entries after a factory failure.
- **State:** active · **Status:** ✅

### TEST-STACK-CACHE-MODES-EDGE

- **Proves:** REQ-STACK-TWO-QUEUE-CACHE
- **Class:** boundary
- **Layer:** unit
- **Content:** Exercises unbounded mode, custom 2Q mode, simple bounded mode (including 64-bit weights above `int.MaxValue` without wrap), zero-budget mode (`Set` skips weigher, `GetOrAdd` calls factory without storing), weigher clamping `< 1` to `1`, entry heavier than ghost/total budget incrementing `GhostDroppedCount`, explicit `Remove` not entering ghost, and `Clear()` resetting queues and counters. Catches missing weight clamping, oversized pre-allocation, ghost-tracking explicit removes, or 32-bit total-weight overflow.
- **State:** active · **Status:** ✅

### TEST-STACK-CACHE-BAD-BUDGET

- **Proves:** REQ-STACK-TWO-QUEUE-CACHE
- **Class:** error
- **Layer:** unit
- **Content:** Attempts to construct `TwoQueueCache` with negative budgets or `a1InMaxWeight > maxWeight`. Every invalid budget throws `ArgumentOutOfRangeException`. Catches inverted or negative cache budgets.
- **State:** active · **Status:** ✅

### TEST-STACK-SLAB-ALLOC

- **Proves:** REQ-STACK-SLAB-ALLOCATOR
- **Class:** happy
- **Layer:** unit
- **Content:** Creates a 100-slot `SlabAllocator<T>` (refusing non-positive capacity), carves contiguous non-overlapping regions of sizes `0`, `10`, `20`, and `30`, verifies oversized and overflow-sized requests return `false` without advancing the bump offset, and reads a retained `SlabAllocation<T>` intact after the allocator is dropped. Catches bump-offset overflow, overlapping slices, or premature backing-array loss.
- **State:** active · **Status:** ✅
