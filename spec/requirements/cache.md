# Frame Cache and Disk Spill

Tiered random-access wrapper (`CachedFrameSource` in `NetworkInspector.Sources.Cached`) over any forward-only `IFrameSource` (`LiveSource`, `PcapngStreamSource`, `BlfStreamSource`, `AscStreamSource`, or opted-in `IRandomAccessFrameSource`), combining bounded in-memory block retention, a scan-resistant `TwoQueueCache` (`2Q`) working set with per-thread block memoization, compact bit-sliced offset indexing, and optional sequential disk spill.

## User stories

- As an application developer, I wrap any forward-only `IFrameSource` in `CachedFrameSource` with optional disk spill so that `FrameById` and `FramesById` remain fast and bounded in RAM even when live or streamed captures exceed physical memory. → REQ-CACHE-COMPAT, REQ-CACHE-RAM-FIRST, REQ-CACHE-DISK-SPILL, REQ-CACHE-COMPACT-INDEX, REQ-CACHE-2Q-SCAN, REQ-CACHE-BATCH-READ, REQ-CACHE-DOCS
- As a `Session` host or UI developer, I attach a `LiveSource` or stream source to `Session` with disk spill enabled so that multi-hour captures support packet inspection, filtered views, value-cache backfills, and protocol-stack restarts without running out of RAM. → REQ-CACHE-CONCURRENCY, REQ-CACHE-SESSION, REQ-CACHE-DOCS
- As a security-conscious operator, I control memory and disk ceilings through standard `cache.*` profile limits and rely on private, integrity-checked temporary spill files that vanish cleanly when the source or session closes. → REQ-CACHE-ISOLATION-CLEANUP, REQ-CACHE-LIMITS

### Compatibility and tiered storage

- **REQ-CACHE-COMPAT** — When constructed without disk spill (`new CachedFrameSource(inner)`, `new CachedFrameSource(inner, allowRandomAccessInner)`, or `EnableDiskSpill = false`), `CachedFrameSource` shall preserve its lock-free chunked in-memory behavior (`ChunkedOuterArray<Frame[]>`), zero payload copying, `frames.maxCachedPayload` ceiling, and zero disk I/O.
  - **Done when:** Existing and new callers run `CachedFrameSource` with `EnableDiskSpill == false`, observe zero per-frame heap allocations after the first 16,384-slot chunk, unchanged `EstimatedIndexBytes`, zero spill files on disk, and `InvalidOperationException` with the `frames.maxCachedPayload` hit message when the payload budget is exceeded while earlier frames remain readable.
  - **State:** proposed · **Met:** ⬜
  - **Proof:** test

- **REQ-CACHE-RAM-FIRST** — When `EnableDiskSpill` is `true` and retained block bytes stay at or below the active `cache.memoryBudget` (including empty sources with zero frames), `CachedFrameSource` shall serve `NextFrame`, `FrameById`, and `FramesById` purely from memory (`IsSpillingToDisk == false`, `SpilledBytes == 0`) without creating a spill file or directory entry on disk.
  - **Done when:** A caller runs `CachedFrameSource` (`EnableDiskSpill = true`) with an empty `SpillDirectory` over `0` frames and over frames totaling up to `cache.memoryBudget`, reads frames back via `FrameById` and `FramesById`, and observes bit-identical frames, `IsSpillingToDisk == false`, `SpilledBytes == 0`, and zero files created in `SpillDirectory`.
  - **State:** proposed · **Met:** ⬜
  - **Proof:** test

- **REQ-CACHE-DISK-SPILL** — When `EnableDiskSpill` is `true` and admitting the next block would exceed `cache.memoryBudget`, `CachedFrameSource` shall flush sealed fixed-size blocks (default 64 KiB, with dedicated single-frame blocks for jumbo payloads above the block size or above `cache.memoryBudget` itself) sequentially to a spill file (`IsSpillingToDisk == true`), keep `NextFrame` running without stopping capture, and reconstruct every spilled frame bit-for-bit (`Id`, `Timestamp`, `LinkType`, `InterfaceId`, `Data`) on `FrameById` and `FramesById` with zero new NuGet dependencies.
  - **Done when:** A caller configures `EnableDiskSpill = true` with a `1 MiB` `MemoryBudget` and streams `10 MiB` of mixed empty (`0 B`), small (`64 B`), MTU (`1,518 B`), jumbo (`128 KiB`), and budget-exceeding (`2 MiB`) frames, observes `NextFrame` read all frames without throwing, `ResidentPayloadBytes` bounded within `MemoryBudget` plus one active write block, `SpilledBytes > 0`, and `FrameById` / `FramesById` across all IDs return bit-identical `Frame` values.
  - **State:** proposed · **Met:** ⬜
  - **Proof:** test

- **REQ-CACHE-COMPACT-INDEX** — In disk-spill mode, `CachedFrameSource` shall index per-frame spill offsets in bit-sliced frame-of-reference groups (`PackedLongSequence`) rather than storing a `Frame` struct per frame, keeping `EstimatedIndexBytes` below `4 bytes` per frame on ordinary captures.
  - **Done when:** Streaming `200,000` frames in disk-spill mode yields `EstimatedIndexBytes < 800,000` (`< 4 B` per frame) while random and sequential `FrameById` calls across `0 .. 199,999` return exact frames.
  - **State:** proposed · **Met:** ⬜
  - **Proof:** test

### Intelligent caching, batch reads, and concurrency

- **REQ-CACHE-2Q-SCAN** — In disk-spill mode, `CachedFrameSource` shall retain hot spilled blocks inside `cache.memoryBudget` (including budgets above `2 GiB`) using a size-weighted scan-resistant `TwoQueueCache` (`A1in` FIFO, `Am` LRU, `Ghost` history, bypassing `2Q` admission for oversized single-frame blocks that exceed the `A1in` share so one jumbo packet never flushes the working set) paired with a lock-free per-thread block memo so frequently re-read blocks survive a full linear scan of cold spilled frames and sequential `FrameById` walks touch the shared cache at most once per block.
  - **Done when:** A caller promotes a working set of spilled blocks into `Am`, reads an oversized jumbo frame and scans sequentially across `10×` `MemoryBudget` of cold spilled frames, and re-reads the promoted working set, observing `CacheHitCount` increment for every working-set read with zero additional disk reads while `ResidentPayloadBytes` stays at or below `MemoryBudget`.
  - **State:** proposed · **Met:** ⬜
  - **Proof:** test

- **REQ-CACHE-BATCH-READ** — `CachedFrameSource` shall override `IRandomAccessFrameSource.FramesById(FrameId, Span<Frame?>, CancellationToken)` in both RAM-only and disk-spill modes to reuse chunk/group lookups and block buffers across contiguous IDs, coalesce contiguous uncached spill blocks into sequential positional reads, check cancellation at least once per 64 IDs, and match single-ID `FrameById` results across valid, unindexed, and out-of-range IDs.
  - **Done when:** Calling `FramesById` in both RAM-only and disk-spill modes over ranges spanning chunk/block boundaries, the active RAM tail block, not-yet-read IDs, and out-of-range IDs returns results identical to `FrameById` and performs at most one block lookup per spanned block.
  - **State:** proposed · **Met:** ⬜
  - **Proof:** test

- **REQ-CACHE-CONCURRENCY** — `CachedFrameSource` in disk-spill mode shall support one `NextFrame` writer thread concurrently with any number of `FrameById` and `FramesById` reader threads without holding the `2Q` cache lock during disk I/O or allocations, forward `IErrorTolerantFrameSource` (`ErrorTolerance`, `FrameSkipped`, statistics) without holding `ReaderGate` across `FrameSkipped` callbacks, and synchronize `Dispose()` via `ReaderGate` so the spill file handle is closed only after all in-flight positional reads exit.
  - **Done when:** Concurrent threads run `NextFrame` (including skipped frames raising `FrameSkipped`), random and sequential `FrameById` / `FramesById` across spilling and evicting blocks, and a racing `Dispose()` (including `Dispose()` inside a `FrameSkipped` subscriber) with zero torn frames, zero deadlocks, and zero invalid-handle errors.
  - **State:** proposed · **Met:** ⬜
  - **Proof:** test

### Security, limits, Session integration, and documentation

- **REQ-CACHE-ISOLATION-CLEANUP** — Spill files shall be opened exclusively (`FileMode.CreateNew`, `FileShare.None`) with owner-only permissions (`0600` on Linux and macOS) and `FileOptions.DeleteOnClose | FileOptions.RandomAccess` inside a validated directory path (refusing paths that name an existing regular file or contain invalid path characters), verify 32-bit CRC32C block integrity on disk read so corrupted storage fails closed instead of returning forged bytes, and remove the spill file on `Dispose()` (including pre-`Start()` and repeated `Dispose()`).
  - **Done when:** An active spill file has mode `0600` on Unix and denies concurrent openers on Windows, bit-flipping a spilled block via an internal fault-injection hook causes `FrameById` to fail closed (`null`) rather than returning corrupted payload bytes, an invalid `SpillDirectory` pointing to an existing file fails cleanly, and `Dispose()` leaves zero spill files in `SpillDirectory`.
  - **State:** proposed · **Met:** ⬜
  - **Proof:** test

- **REQ-CACHE-LIMITS** — While `frames.maxCachedPayload` continues to cap RAM-only `CachedFrameSource` (`EnableDiskSpill = false`), the system shall declare two trust-boundary limits in `SourcesLimits.Cache` (registered in `SettingScope.Profile` by `FileSourcesPlugin`) for disk-spill mode (`EnableDiskSpill = true`)—`cache.memoryBudget` (default 256 MiB, range 1 MiB–64 GiB) and `cache.maxSpillSize` (default 64 GiB, range 16 MiB–16 TiB)—each allowing `off` and carrying all seven `LimitTexts`; when `cache.maxSpillSize` is exceeded or disk write fails (`IOException`), `CachedFrameSource` shall set `IsCacheCapped = true` and throw `InvalidOperationException` on `NextFrame` (carrying `CoreLimitPolicy.HitMessage` or wrapping the `IOException` as `InnerException`) while keeping all previously published RAM and spilled frames readable via `FrameById` and `FramesById` (falling back to an opted-in inner `IRandomAccessFrameSource` for uncached IDs).
  - **Done when:** `LimitCatalog.Check(SourcesLimits.Cache)` returns empty, `ni settings describe --limits` lists `cache.memoryBudget` and `cache.maxSpillSize`, exceeding `cache.maxSpillSize` by 1 byte or hitting a simulated disk-full `IOException` sets `IsCacheCapped == true` and throws `InvalidOperationException` on `NextFrame` (and repeat `NextFrame` calls) naming the limit or I/O cause, and every frame published before the cap (plus inner random-access fallback frames when `AllowRandomAccessInner == true`) remains readable via `FrameById` and `FramesById`.
  - **State:** proposed · **Met:** ⬜
  - **Proof:** test

- **REQ-CACHE-SESSION** — `FrameSourceAddOptions` and `Session.TryAddFrameSource` shall allow enabling disk spill (`EnableDiskSpill`, `SpillDirectory`, `CacheOptions`) when `Session` wraps forward-only sources (`LiveSource`, `*StreamSource`) or opted-in random-access sources, binding `LiveLimits` to the session stack's settings manager and supporting `TryGetPacket`, `ReadPackets`, `ValueCache` backfill, and `TryRestart` across spilled frames.
  - **Done when:** A caller adds a forward-only source to `Session` with `EnableDiskSpill = true` and a `1 MiB` `MemoryBudget`, ingests `5 MiB` of packets, reads packets via `TryGetPacket` and `ReadPackets`, runs `TryRestart` to re-parse all spilled frames under a new `Stack` generation, and calls `Shutdown()`, observing exact packet counts across both generations and zero leftover spill files.
  - **State:** proposed · **Met:** ⬜
  - **Proof:** test

- **REQ-CACHE-DOCS** — The system shall ship a step-by-step operator and developer guide in `docs/guides/spilling-frame-cache.md`, add the tiered cache concept to `docs/concepts.md`, publish `docs/limits/sources-cache.md` and `docs/decisions/spilling-frame-cache.md`, update `NetworkInspector.Sources/README.md`, `NetworkInspector.Sources/SOURCE_GUIDE.md`, and `NetworkInspector.Sessions/README.md`, and execute every worked C# sample of the READMEs and guide as `Sync:`-paired automated tests without reading Markdown files.
  - **Done when:** A developer follows the standalone `CachedFrameSource` disk-spill example and the `Session` + forward-only source disk-spill example in `NetworkInspector.Sources/README.md` and `docs/guides/spilling-frame-cache.md`, every worked sample runs as a passing `Sync:`-paired test, and all linked architecture/concept/limit/decision documents match the shipped implementation.
  - **State:** proposed · **Met:** ⬜
  - **Proof:** test
