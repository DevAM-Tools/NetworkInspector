<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Core index reference

Exact constants, container thresholds, sizing formulas, and indexing rules for the roaring-bitmap packet index in
`NetworkInspector.Core`.

## Roaring container rules

| Parameter | Value / Formula | Class | Notes |
|-----------|-----------------|-------|-------|
| Chunk width (low bits) | `16` bits (`65,536` values per chunk, `0..65,535`) | `FACT` | Standard Roaring bitmap chunk partition |
| High chunk key width | `16` bits (`uint` identifier `value >> 16`) | `FACT` | Covers all `uint` / non-negative `PacketId` values with identical 16-bit low containers |
| Array container max capacity | `4,096` distinct `ushort` values | `FACT` | Crossover where sorted `ushort` array (`2 * 4,096 = 8,192` B) equals fixed bitmap size (`8,192` B); 4,097th distinct value promotes to bitmap, set results `<= 4,096` demote to array |
| Bitmap container size | `1,024` × `ulong` words (`8,192` bytes = `65,536` bits) | `FACT` | Fixed 16-bit dense bitset |
| `RunContainer` entry layout | Sorted, non-overlapping, non-touching `(Start: ushort, LengthMinusOne: ushort)` covering `[Start, Start + LengthMinusOne]` | `FACT` | Storing `length - 1` fits a full `65,536`-value run (`(0, 65535)`) in `ushort` |
| `RunOptimize` sizing formulas | Array: `2 + 2 * cardinality` B · Bitmap: `8,192` B · Run: `2 + 4 * runCount` B | `FACT` | Converts only when `runBytes < currentBytes` (strictly smaller); never converts a `RunContainer` back |
| Array SIMD linear-scan threshold | `32` elements | `TUNE` | Below `<= 32` elements, linear SIMD scan beats binary search; above `32`, binary search is used |
| Initial container/chunk capacities | `4` entries (`ArrayContainer`, `RunContainer`, `RoaringBitmap`) | `TUNE` | Small initial backing array; doubles on growth (capped at `4,097` for `ArrayContainer`) |
| Empty `Minimum` / `Maximum` | `uint.MaxValue` / `0` via `TryGetMin`/`TryGetMax` returning `false` | `FACT` | Empty bitmap has no defined minimum or maximum |
| `TrySelect(position)` out of range | Returns `false` for `position >= Cardinality` | `FACT` | 0-based ascending unsigned position |

## Packet index rules

| Rule | Exact behavior |
|------|----------------|
| Per-packet dedup vector | `ceil(count / 64)` × `ulong` words for groups and protocols; fast inline clear for `<= 2` words (`<= 128` IDs) |
| Chunk run-optimization cadence | When `EndPacket` commits a packet in chunk `C = packetId >> 16 > nextChunkToOptimize`, all chunks in `[nextChunkToOptimize, C)` are run-optimized across every group, protocol, and indexed-packet bitmap |
| Replay fast path | If `packetId <= maxIndexedPacketId && indexedPackets.Contains(packetId)` → `TryBeginPacket` returns `false` on any thread without touching writer state |
| Rollback semantics | `RollbackCurrentPacket()` marks `packetId` in the rolled-back bitmap and clears dedup vectors; `EndPacket()` still adds `packetId` to the indexed-packets bitmap so replays stay no-op while `HasCompleteEntry(packetId)` returns `false` |
| Valid field lookup | Every registered field belongs to a valid `IndexGroupId` (explicitly shared group or auto-assigned field-named group), so `GetFieldBitmap(fieldId)` always resolves to that group's live bitmap; out-of-range IDs throw on checked lookups and return `false` on `TryGet*` |
| Retention | Capture/session lifetime (`RETENTION`); evicting presence bits would silently drop packets from filters |

## Presence query phases and initial-state rules

| Operation | Phase 0 (unstarted) | Phase 1 (1 op, live index view) | Phase 2 (2+ ops, private mutable clone) |
|-----------|---------------------|---------------------------------|-----------------------------------------|
| `Select*(x)` | → Phase 1 (`view(x)`) | Replaces Phase 1 (`view(x)`) | Discards clone → Phase 1 (`view(x)`) |
| `And*(x)` | → Phase 1 (`view(x)`) | Clones Phase 1 → Phase 2, `AndWith(x)` | Mutates clone in place, `AndWith(x)` |
| `Or*(x)` | → Phase 1 (`view(x)`) | Clones Phase 1 → Phase 2, `OrWith(x)` | Mutates clone in place, `OrWith(x)` |
| `AndNot*(x)` | → Phase 1 (`Empty`) | Clones Phase 1 → Phase 2, `AndNotWith(x)` | Mutates clone in place, `AndNotWith(x)` |
| `Xor*(x)` | → Phase 1 (`view(x)`) | Clones Phase 1 → Phase 2, `XorWith(x)` | Mutates clone in place, `XorWith(x)` |
| `Count` / `Contains(p)` | `0` / `false` | Reads live view (0 alloc) | Reads private snapshot (0 alloc) |
| `ToBitmap()` | New empty bitmap | Detached copy of live view | Detached copy of private clone |
| `ToReadOnlyBitmap()` | `ReadOnlyRoaringBitmap.Empty` | Zero-alloc live view | Detached copy (view over clone) |
