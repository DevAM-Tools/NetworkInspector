<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — Unify tiered 2Q disk spill inside CachedFrameSource with 64 KiB CRC32C blocks

**Status:** accepted

**Context:** Forward-only frame sources ([`LiveSource`](../../NetworkInspector.Sources.Live/LiveSource.cs),
`PcapngStreamSource`, `BlfStreamSource`, and `AscStreamSource`) are wrapped in [`CachedFrameSource`](../../NetworkInspector.Sources/Cached/CachedFrameSource.cs) by
[`Session`](../../NetworkInspector.Sessions/src/Session/Session.cs) (`_BindSource`) so listeners, value caches, packet
re-parsing, and `TryRestart` have random access. In RAM-only mode, `CachedFrameSource` retains every `Frame` struct
(`40 B/frame` plus 1-byte valid flag) and every payload byte in RAM until `frames.maxCachedPayload` (4 GiB) stops
capture. Long-running live and stream captures need bounded RAM with automatic spill to disk, compact indexing for tens
of millions of frames, scan-resistant caching for UI/filter passes, and zero regression for existing RAM-only callers.

**Decision:** Extend `CachedFrameSource` directly via [`CachedFrameSourceOptions`](../../NetworkInspector.Sources/Cached/CachedFrameSourceOptions.cs)
(`EnableDiskSpill`, `SpillDirectory`, `SpillBlockSize`, `MemoryBudget`, `MaxSpillSize`, `LiveLimits`) and an internal
`ICachedFrameStore` strategy with two backends:
1. `InMemoryCacheBackend` (`EnableDiskSpill = false`, default): preserves the existing zero-copy `ChunkedOuterArray<Frame[]>`
   backend, zero per-frame allocation inside 16,384-slot chunks, and `frames.maxCachedPayload` cap verbatim.
2. `TieredSpillBackend` (`EnableDiskSpill = true`): packs frames into 64 KiB SOH blocks (dedicated single-frame blocks
   for jumbo frames), indexes virtual record offsets in `PackedLongSequence` (`< 2 B/frame`) plus an O(1) region map,
   stays 100 % in RAM with zero disk files below `cache.memoryBudget`, lazily spills cold sealed blocks sequentially to
   an exclusive `FileShare.None` / Unix `0600` / `DeleteOnClose` temporary file via `RandomAccess.Write` / `RandomAccess.Read`
   guarded by `ReaderGate`, verifies every disk read with zero-NuGet hardware-intrinsic Castagnoli `Crc32C`, and keeps
   hot blocks resident via a KiB-weighed `TwoQueueCache` (with jumbo bypass) plus a lock-free 4-way `[ThreadStatic]`
   `SpillThreadMemo`.

**Rejected:**
- **Separate `SpillingFrameSource` class:** duplicates `Session._BindSource`, `IErrorTolerantFrameSource` forwarding,
  statistics, and `IRandomAccessFrameSource` wrapper contracts for callers that already use `CachedFrameSource`.
- **Per-frame `TwoQueueCache<FrameId, byte[]>` + `Frame[]` array:** keeps `41 B/frame` in index memory (~4.1 GB at 100M
  frames), adds ~100 B/frame of cache node overhead, and pays a lock and syscall per frame instead of per 64 KiB block.
- **Growing `MemoryMappedFile` over the temporary spill file:** requires complex multi-view remapping as the capture
  grows and risks `SIGBUS` crashes on Linux/macOS if sparse backing space runs out, whereas `RandomAccess.Write`/`Read`
  is thread-safe, cross-platform, and surfaces clean `IOException`s.
- **Adding `System.IO.Hashing` or compression (`LZ4`/`Zstd`) packages:** violates the zero-new-dependency posture of
  `NetworkInspector.Sources` and adds CPU decompression overhead on hot reads; BCL hardware intrinsics (`Sse42.Crc32`,
  `Arm.Crc32`) plus a 256-entry scalar fallback verify 64 KiB blocks in under a microsecond with zero dependencies.
- **Durable capture storage surviving `Dispose()`:** out of scope for an ephemeral random-access cache; permanent capture
  files belong to `PcapngExporter`, `BlfExporter`, and `AscExporter`.

**Consequences:** Every forward-only source gains optional disk spill and accelerated `FramesById` range reads through one
API (`CachedFrameSource` and `FrameSourceAddOptions`). Callers must distinguish `frames.maxCachedPayload` (RAM-only hard
cap) from `cache.memoryBudget` / `cache.maxSpillSize` (disk-spill working set and disk ceiling); both options and guides
document this explicitly. Eviction operates at block granularity (64 KiB default) rather than single packets.

**Enforced in:** [`CachedFrameSource`](../../NetworkInspector.Sources/Cached/CachedFrameSource.cs),
[`TieredSpillBackend`](../../NetworkInspector.Sources/Cached/TieredSpillBackend.cs),
[`CompactSpillIndex`](../../NetworkInspector.Sources/Cached/CompactSpillIndex.cs),
[`FileSpillStorage`](../../NetworkInspector.Sources/Cached/FileSpillStorage.cs), and
[`Session`](../../NetworkInspector.Sessions/src/Session/Session.cs) (`_BindSource`).
