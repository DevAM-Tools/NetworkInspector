<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Core collections, effect store, and 2Q cache reference

Exact parameters, ranges, defaults, and eviction modes for the core collections, effect store, and 2Q cache in
`NetworkInspector.Core`.

## Chunked outer table and stores

| Parameter | Value / Rule | Class | Notes |
|-----------|--------------|-------|-------|
| `chunkShift` range | `4..20` (`16` to `1,048,576` slots per chunk) | `TUNE` | Outside `4..20` throws `ArgumentOutOfRangeException` |
| `ChunkSize` | `1 << chunkShift` | `FACT` | Power of two so index decomposition is shift and bitmask |
| `ChunkMask` | `ChunkSize - 1` | `FACT` | Slot offset within chunk (`index & ChunkMask`) |
| `DecomposeIndex(index)` | `(index >> chunkShift, index & ChunkMask)` | `FACT` | Non-negative 32-bit indices |
| `MaxOuterChunks` | `Math.Min((int.MaxValue >> chunkShift) + 1, Array.MaxLength)` | `FACT` | Refuses chunk indices whose `chunkIndex << chunkShift` overflows `int` or exceeds `Array.MaxLength` |
| `unsetValue` default | `default(T)` | `FACT` | Custom sentinel fills newly allocated chunks and is returned on misses |
| `AppendRange` empty span | No-op | `FACT` | Does not touch write gate or allocate chunks |

## Effect store parameters

| Parameter | Value / Rule | Class | Notes |
|-----------|--------------|-------|-------|
| Default `chunkShift` | `14` (`16,384` packed packet rows per chunk) | `TUNE` | Configurable via `chunkShift` in `4..20` |
| Layer key width | 64-bit `ulong` | `FACT` | Matches `Packet.TryGetEffectLayerKey` (`((ulong)(uint)bufferIndex << 56) | (uint)offset`) |
| Ordering rule | Strictly non-decreasing `packetId` | `FACT` | Higher `packetId` appends a row; equal to tail prepends a nested layer; lower throws `InvalidOperationException` |
| Duplicate rule | Duplicate `(packetId, layerKey)` on the same packet throws `InvalidOperationException` | `FACT` | Checked against inline layer and nested-layer chain |
| Empty tail sentinel | `PacketId.Invalid` (`-1`) | `FACT` | Distinguishes empty store from packet ID `0` |
| Retention | Capture/session lifetime; cleared only when ingest is idle | `RETENTION` | Evicting an older packet's effect silently changes replay results |

## Two-queue cache modes

| Factory / Mode | Total budget (`maxWeight`) | First-access budget (`a1InMaxWeight`) | Ghost budget (`ghostMaxWeight`) | Eviction order |
|----------------|----------------------------|---------------------------------------|---------------------------------|----------------|
| Unbounded (`CreateUnbounded`) | `null` (unbounded) | `null` | `null` (ghost disabled) | No eviction; weigher still called to track `TotalWeight` |
| Simple bounded (`CreateBounded`) | `long >= 0` (`0` = disabled) | `null` | default `maxWeight` (or `null` when `maxWeight == 0`); explicit `long?` allowed | Simple mode: prefer `A1in` FIFO tail before `Am` LRU tail |
| Standard 2Q (`TwoQueueCache.Create2Q`) | `long >= 0` (`0` = disabled) | `maxWeight / 4` (25 %, integer division; `0` when `maxWeight == 0`) | `maxWeight / 2` (50 %, integer division; `null` when `maxWeight == 0`) | Two-phase: trim `A1in` to `a1InMaxWeight` (evicted keys → ghost), then trim total preferring `Am` tail before `A1in` |
| Custom 2Q (`TwoQueueCache.Create2QCustom`) | `long >= 0` (`0` = disabled) | `0..maxWeight` (`> maxWeight` throws `ArgumentOutOfRangeException`) | `long >= 0` | Two-phase (same as Standard 2Q) |

Additional cache rules:

| Rule | Exact behavior |
|------|----------------|
| Default weigher | `UnitWeigher<TKey, TValue>` returning `1` for every `(key, value)` |
| Minimum weight | Weigher outputs `< 1` are clamped to `1`; weight is stored alongside the entry and never recomputed until updated |
| Budget `0` (`maxWeight == 0`) | `Set` returns immediately without calling the weigher; `TryGet` always misses; `GetOrAdd` still invokes the value factory and returns its result without storing |
| Entry heavier than budget | Inserted first, then eviction trims older entries and finally evicts the newly inserted entry itself (and if heavier than `ghostMaxWeight`, dropped from ghost and `GhostDroppedCount` increments) |
| Ghost set ordering | Strict FIFO by eviction time; duplicate key add keeps original position and weight; only `A1in` evictions enter ghost (`Am` evictions and explicit `Remove` do not) |
| Initial queue map capacity | `16` entries (`TUNE`) |
| Width of weights & counters | 64-bit `long` (`TotalWeight`, `GhostDroppedCount`, budgets, weights) |
