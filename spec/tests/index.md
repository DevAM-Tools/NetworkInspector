<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Test cards — Index

Test content proving [index](../requirements/index.md). All cards are Contained and isolated for parallel execution.

### TEST-INDEX-ROARING-OPS

- **Proves:** REQ-INDEX-ROARING-BITMAP
- **Class:** happy
- **Layer:** unit
- **Content:** A developer constructs `RoaringBitmap` instances covering sparse array chunks (`<= 4,096`), dense bitmap chunks (`> 4,096`), and run-optimized contiguous ranges, exercises insertion (including post-optimization inserts adjacent to, between, and inside existing runs), membership, cardinality, minimum, maximum, rank, nth-element selection, deep cloning, `RunOptimize`, and both immutable (`And`, `Or`, `AndNot`, `Xor`) and in-place (`AndWith`, `OrWith`, `AndNotWith`, `XorWith`) set operations across all nine container-kind pairs (array, bitmap, run). Every operation produces exact set results and leaves read-only operands unchanged. Catches broken array/bitmap/run transitions, post-run-optimization insert corruption, or operand aliasing.
- **State:** active · **Status:** ✅

### TEST-INDEX-ROARING-BOUNDARY

- **Proves:** REQ-INDEX-ROARING-BITMAP
- **Class:** boundary
- **Layer:** unit
- **Content:** A developer tests an empty `RoaringBitmap`, single-element boundaries (`0`, `65,535`, `65,536`, `uint.MaxValue`), the exact array-to-bitmap promotion boundary at `4,096` vs `4,097` distinct elements (and bitmap-to-array demotion after set operations), full 65,536-value chunk runs `[0..65,535]`, and `RunOptimize` returning `false` on alternating sparse chunks and on a second consecutive call. Catches off-by-one promotion at 4,096, 16-bit loop overflow, or empty-bitmap faults.
- **State:** active · **Status:** ✅

### TEST-INDEX-ROARING-VIEW

- **Proves:** REQ-INDEX-ROARING-VIEW
- **Class:** happy
- **Layer:** unit
- **Content:** A developer obtains a `ReadOnlyRoaringBitmap` live view of a bitmap holding `{1, 5}`, appends `10` to the original observing the view immediately reports cardinality `3`, membership for `10`, minimum `1`, maximum `10`, rank `2` at `5`, and `10` at selection position `2`, creates a detached copy verifying further appends do not appear in the copy, queries `ReadOnlyRoaringBitmap.Empty`, and runs `And`, `Or`, `AndNot`, and `Xor` with non-empty and empty views. Catches stale views, accidental sharing in detached copies, or wrong empty-identity handling.
- **State:** active · **Status:** ✅

### TEST-INDEX-ROARING-CONCURRENT

- **Proves:** REQ-INDEX-ROARING-CONCURRENCY
- **Class:** concurrency
- **Layer:** unit
- **Content:** One writer thread appends packet IDs spanning multiple 65,536-element chunks (triggering array growth, bitmap promotion, and `RunOptimize`) while multiple reader threads continuously execute membership, cardinality, min/max, rank, selection, and cloning through live views. Every reader observes non-decreasing cardinality and consistent results with zero faults. Catches torn container reads or missing memory barriers during chunk growth or run optimization.
- **State:** active · **Status:** ✅

### TEST-INDEX-PACKET-LIFECYCLE

- **Proves:** REQ-INDEX-PACKET-INDEX
- **Class:** happy
- **Layer:** unit
- **Content:** A developer creates a `PacketIndex` for a stack, opens packet `0`, records protocols and groups (including duplicates), commits, opens packet `1`, records presence, calls `RollbackCurrentPacket`, commits, commits packet `100`, and opens previously unindexed non-monotonic packet `50` below `100` and commits. Packet `0` and `50` have complete entries and appear once in their bitmaps; packet `1` appears in no bitmap, `HasCompleteEntry(1)` is `false`, and re-opening `1` returns `false`; unindexed packet `5` has `HasCompleteEntry(5) == false`. Catches duplicate commits, rollback leaking bits, highest-ID fast path blocking unindexed lower IDs, or replay re-indexing rolled-back packets.
- **State:** active · **Status:** ✅

### TEST-INDEX-PACKET-GUARDS

- **Proves:** REQ-INDEX-PACKET-INDEX
- **Class:** error
- **Layer:** unit
- **Content:** A developer attempts to record presence before `TryBeginPacket` and after `EndPacket`, ends without an active session, opens a nested session while one is open, passes negative/out-of-range IDs, and rolls back when idle (no-op). Every lifecycle misuse and out-of-range ID throws cleanly without corrupting index state. Catches writing invalid IDs or silently ignoring nested sessions.
- **State:** active · **Status:** ✅

### TEST-INDEX-PACKET-REPLAY

- **Proves:** REQ-INDEX-PACKET-INDEX
- **Class:** concurrency
- **Layer:** unit
- **Content:** One writer thread indexes 70,000 packets in ascending order (crossing a 65,536-packet chunk boundary to trigger automatic chunk `RunOptimize`) while concurrent reader threads call `TryBeginPacket` on already-committed IDs (returning `false` without touching writer state) and query live protocol/group bitmaps. Catches concurrent replay clobbering active writer dedup state or tearing across chunk run-optimization.
- **State:** active · **Status:** ✅

### TEST-INDEX-READER-LOOKUPS

- **Proves:** REQ-INDEX-PACKET-READER
- **Class:** happy
- **Layer:** unit
- **Content:** On a populated `PacketIndex` queried through `IPacketIndexReader`, a developer invokes checked and `TryGet*` lookups for protocol bitmaps, group bitmaps, field bitmaps, protocol cardinalities, and group cardinalities for a valid protocol, a valid group, a shared-group field, and a standalone auto-grouped field. Catches broken field-to-group resolution on auto-assigned groups or returning stale non-live views.
- **State:** active · **Status:** ✅

### TEST-INDEX-READER-RANGE

- **Proves:** REQ-INDEX-PACKET-READER
- **Class:** error
- **Layer:** unit
- **Content:** A developer queries `IPacketIndexReader` with invalid or out-of-range protocol, group, and field IDs. Checked lookups throw `ArgumentOutOfRangeException`, while `TryGet*` lookups return `false` with empty bitmap or cardinality `0`. Catches unchecked indexing or throwing on `TryGet*` lookups.
- **State:** active · **Status:** ✅

### TEST-INDEX-QUERY-SEMANTICS

- **Proves:** REQ-INDEX-PRESENCE-QUERY
- **Class:** happy
- **Layer:** unit
- **Content:** On an index with known protocol and group presence sets (including sibling fields sharing a group and a standalone auto-grouped field), a developer verifies an unstarted `PresenceQuery`, single-op live view seeing a newly committed packet, positive and negative field operations resolving through shared and auto-assigned groups, unstarted `And`/`Or`/`Xor` acting as initial select, unstarted `AndNot` yielding empty, a second `Select` resetting prior state, multi-op chains, detached output bitmaps, and out-of-range ID refusal. Catches wrong initial-to-chained phase transitions, asymmetric positive/negative group resolution, or aliasing mutable query state into returned bitmaps.
- **State:** active · **Status:** ✅
