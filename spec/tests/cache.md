# Frame Cache and Disk Spill tests

### TEST-CACHE-COMPAT

- **Proves:** REQ-CACHE-COMPAT
- **Class:** happy
- **Layer:** unit
- **Content:** Construct `CachedFrameSource` with `new CachedFrameSource(inner)`, `new CachedFrameSource(inner, allowRandomAccessInner: true)`, and `new CachedFrameSource(inner, new CachedFrameSourceOptions { EnableDiskSpill = false, SpillDirectory = tempDir })`. Verify all existing `CachedFrameSourceTests` and `CachedFrameSourceAllocationTests` invariants hold: `0` bytes allocated across sequential `NextFrame` calls inside an allocated 16,384-slot chunk, `EstimatedIndexBytes == (16384L * Unsafe.SizeOf<Frame>()) + 16384L`, `IsSpillingToDisk == false`, zero files in `tempDir`, and exceeding `frames.maxCachedPayload` throws `InvalidOperationException` with `CoreLimits.MaxCachedPayload.HitMessage` while earlier frames stay readable. Catches regressions in RAM-only performance, index accounting, or limit behavior.
- **State:** proposed · **Status:** ⬜

### TEST-CACHE-RAM-FIRST

- **Proves:** REQ-CACHE-RAM-FIRST
- **Class:** collection
- **Layer:** unit
- **Content:** Using `TestRunTemp.CreateFolder("spill")`, run `CachedFrameSource` (`EnableDiskSpill = true`, `MemoryBudget = LimitValue.Of(1L << 20)`) over (1) an empty source (`0` frames), (2) a `1`-frame source, and (3) `500` frames totaling `512 KiB` (`< 1 MiB`). Verify `IsSpillingToDisk == false`, `SpilledBytes == 0`, `Directory.GetFileSystemEntries(tempDir)` is empty throughout and after `Dispose()`, and `FrameById` / `FramesById` return exact payloads, timestamps, link types, and interface IDs. Catches eager temporary-file creation when captures fit in RAM.
- **State:** proposed · **Status:** ⬜

### TEST-CACHE-DISK-SPILL

- **Proves:** REQ-CACHE-DISK-SPILL
- **Class:** boundary
- **Layer:** integration
- **Content:** Configure `CachedFrameSource` with `EnableDiskSpill = true`, `SpillDirectory = TestRunTemp.CreateFolder("spill")`, `SpillBlockSize = 65_536`, and `MemoryBudget = LimitValue.Of(1L << 20)` (`1 MiB`). Stream `10 MiB` of deterministic frames mixing `0`-byte payloads, `64`-byte frames, `1,518`-byte Ethernet frames, `128 KiB` jumbo frames (`> SpillBlockSize`), and one `2 MiB` super-jumbo frame (`> MemoryBudget`). Verify `NextFrame` yields every frame without throwing, `IsSpillingToDisk == true`, `SpilledBytes > 0`, `ResidentPayloadBytes <= (1L << 20) + 65_536`, and reading every `FrameId` in forward, reverse, and pseudo-random order via `FrameById` returns bit-for-bit identical `Id`, `Timestamp`, `LinkType`, `InterfaceId`, and `Data`. Catches block-boundary off-by-one bugs, zero-byte or jumbo payload corruption, or unbounded RAM retention.
- **State:** proposed · **Status:** ⬜

### TEST-CACHE-COMPACT-INDEX

- **Proves:** REQ-CACHE-COMPACT-INDEX
- **Class:** boundary
- **Layer:** unit
- **Content:** Stream `200,000` 64-byte frames (~`16.8 MiB` with record headers) through `CachedFrameSource` with `EnableDiskSpill = true`, `MemoryBudget = LimitValue.Of(1L << 20)`, and `SpillDirectory = TestRunTemp.CreateFolder("spill")`. Assert `EstimatedIndexBytes < 800_000` (`< 4` bytes per frame, vs. `8,200,000+` bytes for `Frame[]` chunks) and verify random, first, last, and group-boundary (`63`, `64`, `65`, `199_999`) `FrameById` lookups match expected bytes and timestamps. Catches per-frame object/struct retention that would exhaust RAM at 100M+ frames.
- **State:** proposed · **Status:** ⬜

### TEST-CACHE-2Q-SCAN

- **Proves:** REQ-CACHE-2Q-SCAN
- **Class:** boundary
- **Layer:** unit
- **Content:** Open `CachedFrameSource` (`EnableDiskSpill = true`, `SpillBlockSize = 16_384`, `MemoryBudget = LimitValue.Of(1L << 20)`) and stream `12 MiB` of frames so early blocks are evicted to disk. Read frames in blocks `0..3` once (entering `A1in`), read cold blocks to evict `0..3` into `Ghost`, and read `0..3` a second time so they promote into `Am`. Then read a `2 MiB` jumbo frame (`> MemoryBudget`) and perform a full sequential scan across all `12 MiB` of cold frames. Record `CacheHitCount` and `CacheMissCount` before and after re-reading blocks `0..3`: assert `0` new misses and `4+` hits on blocks `0..3`, verify sequential walks of 100 frames within one `16 KiB` block hit the per-thread memo (`<= 1` shared-cache lookup per block), and verify configuring `MemoryBudget = LimitValue.Of(8L << 30)` (`8 GiB > int.MaxValue`) constructs the KiB-weighed `TwoQueueCache` without `int` overflow. Catches LRU scan pollution, jumbo-frame cache flushes, and `> 2 GiB` integer overflow.
- **State:** proposed · **Status:** ⬜

### TEST-CACHE-BATCH-READ

- **Proves:** REQ-CACHE-BATCH-READ
- **Class:** happy
- **Layer:** unit
- **Content:** Run `RandomAccessEquivalence` batch-range comparisons (`FramesById` vs per-ID `FrameById`) on `CachedFrameSource` in both RAM-only mode (`EnableDiskSpill = false`, `20,000` frames crossing the `16,384` chunk boundary) and disk-spill mode (`EnableDiskSpill = true`, `MemoryBudget = LimitValue.Of(1L << 20)`, `3,000` frames crossing sealed disk blocks and the active RAM tail block), including empty spans, unindexed future IDs, negative/overflowing IDs, and a `CancellationToken` cancelled mid-batch. Verify exact frame parity and that reading 500 contiguous spilled frames spanning 4 uncached `64 KiB` blocks performs `<= 4` block reads rather than `500`. Catches batch-boundary mismatches or per-frame I/O amplification.
- **State:** proposed · **Status:** ⬜

### TEST-CACHE-CONCURRENCY

- **Proves:** REQ-CACHE-CONCURRENCY
- **Class:** concurrency
- **Layer:** integration
- **Content:** Run 1 writer thread streaming `5,000` frames (including recoverable errors on an `IErrorTolerantFrameSource` inner source that fire `FrameSkipped`) through `CachedFrameSource` (`EnableDiskSpill = true`, `SpillBlockSize = 16_384`, `MemoryBudget = LimitValue.Of(1L << 20)`) concurrently with 6 reader threads performing overlapping tail reads, random `FrameById` reads, and `FramesById` range scans while blocks actively flush to disk and evict from `2Q`. Also test a concurrent `Dispose()` race against active disk readers and calling `source.Dispose()` directly from a `FrameSkipped` event subscriber. Assert zero torn payloads/headers, zero deadlocks, and zero invalid native handle exceptions. Catches lock-order inversions, `ReaderGate` self-deadlocks, and torn block publications.
- **State:** proposed · **Status:** ⬜

### TEST-CACHE-ISOLATION-CLEANUP

- **Proves:** REQ-CACHE-ISOLATION-CLEANUP
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Create a spilling `CachedFrameSource` in `TestRunTemp.CreateFolder("spill")` and force a spill to disk: (1) on Linux/macOS, assert `(File.GetUnixFileMode(spillPath) & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite)) == 0`; on Windows, assert opening `spillPath` with `FileShare.ReadWrite` throws `IOException`; (2) flip one payload byte in the spilled block through the internal `ISpillStorage` test seam and assert `FrameById` detects the CRC32C mismatch and fails closed (`null`) rather than returning corrupted packet bytes; (3) verify passing an existing regular file path or null/control path as `SpillDirectory` fails cleanly with `ArgumentException` / `IOException`; (4) verify `Dispose()` before `Start()`, after normal spill, and called twice leaves `SpillDirectory` completely empty. Catches world-readable packet dumps, silent storage corruption, or leaked multi-gigabyte temp files.
- **State:** proposed · **Status:** ⬜

### TEST-CACHE-LIMITS

- **Proves:** REQ-CACHE-LIMITS
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Verify `LimitCatalog.Check(SourcesLimits.Cache)` returns empty, both `cache.memoryBudget` and `cache.maxSpillSize` have `AllowOff == true` and non-empty seven `LimitTexts`, and `SettingsDescribeTests` / `ni settings describe --limits` includes both keys. Test `cache.memoryBudget` and `cache.maxSpillSize` at default, at limit, out-of-range (`ArgumentOutOfRangeException` on `CachedFrameSourceOptions`), `off`, and `cache.maxSpillSize + 1` (e.g., `MaxSpillSize = LimitValue.Of(16L << 20)` with `16 MiB + 1` spilled bytes) plus simulated disk-full `IOException` via `ISpillStorage`: assert `NextFrame` throws `InvalidOperationException` (carrying `CoreLimitPolicy.HitMessage` or `InnerException is IOException`), `IsCacheCapped == true`, subsequent `NextFrame` calls throw the same latched failure, and all frames published before the cap (plus inner `IRandomAccessFrameSource` fallback frames when `AllowRandomAccessInner = true`) remain readable via `FrameById` and `FramesById`. Catches missing limit texts, silent data loss on disk full, or unreadable prior frames after hitting the spill cap.
- **State:** proposed · **Status:** ⬜

### TEST-CACHE-SESSION

- **Proves:** REQ-CACHE-SESSION
- **Class:** happy
- **Layer:** integration
- **Content:** Add a forward-only `IFrameSource` (`PcapngStreamSource` or sequential UDP source) to `Session` with `new FrameSourceAddOptions { EnableDiskSpill = true, SpillDirectory = TestRunTemp.CreateFolder("session-spill"), CacheOptions = new CachedFrameSourceOptions { EnableDiskSpill = true, MemoryBudget = LimitValue.Of(1L << 20) } }`, ingest `4 MiB` of UDP packets with an active `ISessionListener` and `ValueCache`, verify `TryGetPacket` and `ReadPackets` across evicted and tail packets, invoke `session.TryRestart` to swap in a fresh `Stack` (re-parsing all spilled frames from disk), assert `Generation == 1` and identical packet/value-cache counts, and verify `session.Shutdown()` deletes the spill file. Catches broken `Session` source wrapping, `LiveLimits` binding, or `Restart` failures over spilled frames.
- **State:** proposed · **Status:** ⬜

### TEST-CACHE-DOCS

- **Proves:** REQ-CACHE-DOCS
- **Class:** happy
- **Layer:** integration
- **Content:** Execute as compiled test bodies paired via `Sync:` comments (never reading Markdown files at test time, matching `spec/tests/doc.md`) every worked C# sample of `NetworkInspector.Sources/README.md` (§ Tiered Frame Cache and Disk Spill) and `docs/guides/spilling-frame-cache.md`: (1) wrapping a stream source in `CachedFrameSource` with `EnableDiskSpill = true`, `MemoryBudget`, and `MaxSpillSize`, reading frames via `NextFrame`, `FrameById`, and `FramesById`, and inspecting `IsSpillingToDisk`, `ResidentPayloadBytes`, and `SpilledBytes`, and (2) attaching a forward-only source to `Session` with `FrameSourceAddOptions { EnableDiskSpill = true }` and reading packets from a listener. Catches README or guide samples that stop compiling or drift from option names and API contracts.
- **Out:** Prose sections, `docs/concepts.md`, `docs/limits/sources-cache.md`, and `docs/decisions/spilling-frame-cache.md` — verified by the Step 5 Sync check and Step 5R review (`tech-docs.md` § Sync check; owner rule forbids tests that read Markdown prose).
- **State:** proposed · **Status:** ⬜
