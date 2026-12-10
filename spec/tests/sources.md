<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Sources (shared infrastructure, limits, compact index, and synthetic traffic)

### TEST-SOURCES-STANDALONE

- **Proves:** REQ-SOURCES-STANDALONE
- **Class:** boundary
- **Layer:** unit
- **Content:** Inspect `typeof(PcapngSource).Assembly.GetReferencedAssemblies()` and `GetCustomAttributes<InternalsVisibleToAttribute>()` on `NetworkInspector.Sources`. Assert only `NetworkInspector.Core` (plus its transitive foundation packages) and .NET runtime assemblies are referenced, zero reverse dependency on `NetworkInspector.Sources.Live` exists, no `InternalsVisibleTo` attribute targets any assembly other than its companion test project (`NetworkInspector.Sources.Tests`), and no test-only mutator methods exist on production types.
- **State:** active · **Status:** ✅

### TEST-SOURCES-UNIFORM-API

- **Proves:** REQ-SOURCES-UNIFORM-API
- **Class:** happy
- **Layer:** integration
- **Content:** Run one shared contract test suite across every shipped source type (`PcapngSource`, `PcapngStreamSource`, `BlfSource`, `BlfStreamSource`, `AscSource`, `AscStreamSource`, `CachedFrameSource`, `RandomFrameSource`, and `LiveSource` over doubles): verify lifecycle transitions (not-started, duplicate `Start()`, cancellation, `ObjectDisposedException`, callback-safe `Dispose()` inside `FrameSkipped`), uniform option/limit precedence (`explicit > LiveLimits > default`), uniform `*.maxReportedSkips` `N + 1` summary cap across PCAPNG/BLF/ASC, honest `EstimatedFrameCount`, and dense `FrameId` sequences.
- **State:** active · **Status:** ✅

### TEST-SOURCES-ERRORS

- **Proves:** REQ-SOURCES-ERRORS
- **Class:** error
- **Layer:** unit
- **Content:** Trigger every expected failure path (option-range, invalid header, unsupported format/compression, limit-exceeded, disposed, cancelled, and disk-full spill cap) including hostile inputs with ANSI escapes, CR/LF, `U+2028`, `U+2029`, and bidi overrides `U+202E` longer than 32 scalar values. Assert exact exception types, preserved inner I/O causes without double-wrapping, single-line invariant English messages with `CoreLimitPolicy.HitMessage` for limit hits, and zero raw packet payloads.
- **State:** active · **Status:** ✅

### TEST-SOURCES-LIMIT-CATALOG

- **Proves:** REQ-SOURCES-LIMIT-CATALOG
- **Class:** boundary
- **Layer:** unit
- **Content:** Run `LimitCatalog.Check` on `SourcesLimits.Asc`, `Pcapng`, `Blf`, `Cache`, and `All` (18 unique keys, 0 problems, aligned ceilings across formats including `asc.maxReportedSkips`, `blf.containerCacheSize` up to `64 GiB`, and `pcapng.maxInterfaces <= 536,870,908`). Register all catalogs twice idempotently on `SettingsManager`. Verify `LimitOptionValue` explicit > `LiveLimits` > catalog-default precedence uniformly across ASC, PCAPNG, BLF, and Cache options, and verify out-of-range explicit values throw `ArgumentOutOfRangeException` naming key and range.
- **State:** active · **Status:** ✅

### TEST-SOURCES-BUS-FRAMES

- **Proves:** REQ-SOURCES-BUS-FRAMES
- **Class:** happy
- **Layer:** unit
- **Content:** Verify `LinProtectedId.Compute` against canonical vectors (`0x00 -> 0x80`, `0x01 -> 0xC1`, `0x05 -> 0x85`, `0x10 -> 0x50`, `0x3C -> 0x3C`, `0x3D -> 0x7D`) and upper-bit masking (`0xFF -> 0xBF`). Round-trip `FlexRayLinkTypeFrame` across 0-byte, odd-length (zero-padded to even), and 254-byte payloads with trailing bytes and all 11 header fields, verify `TryParseDataFrame` returns `false` on slices shorter than `7` B, `TypeIndex != 0x01`, or truncated payloads, round-trip `EncodeDispatchKey`/`DecodeDispatchKey`, verify ASC/BLF flag and channel mappers, and assert `ArgumentOutOfRangeException` on `frameId = 0x800`, `cycle = 64`, or `payload.Length = 255`.
- **State:** active · **Status:** ✅

### TEST-SOURCES-PACKED-INDEX

- **Proves:** REQ-SOURCES-PACKED-INDEX
- **Class:** boundary
- **Layer:** unit
- **Content:** Append constant-step (100,000 entries), mixed IMIX, negative/wrap-around (`long.MinValue` alternating with `long.MaxValue` under checked arithmetic), and random 64-bit sequences into `PackedLongSequence`. Assert every `Get`, `GetCached`, and `GetWithNext` returns exact modulo-`2^64` values, footprint stays `<= 0.45` B/entry (constant) and `<= 1.75` B/entry (IMIX), `Complete()` is idempotent and refuses subsequent appends, and simulated seal failure does not advance `Count` ahead of sealed groups.
- **State:** active · **Status:** ✅

### TEST-SOURCES-INDEX-CONCURRENT

- **Proves:** REQ-SOURCES-PACKED-INDEX
- **Class:** concurrency
- **Layer:** unit
- **Content:** Run one writer appending 50,000 mixed-delta values (sealing groups and calling `Complete()`) concurrently with four reader threads calling `Get`, `GetCached`, and `GetWithNext` over all published indices. Assert zero torn reads, exact values across all readers, and zero stale `DecodedGroupCache` hits across distinct sequence IDs.
- **State:** active · **Status:** ✅

### TEST-SOURCES-FILE-GUARD

- **Proves:** REQ-SOURCES-FILE-GUARD
- **Class:** concurrency
- **Layer:** integration
- **Content:** Verify `PreloadDecision.ShouldPreload(0, 0, ...) == false` and explicit/live/default boundaries. Verify `CaptureFileGuard` denies concurrent writers on Windows and detects length/mtime/atomic-rename changes on Unix within one monitor interval; verify `StopMonitoring()` and `Dispose()` unregister cleanly with zero leaked timers or spurious `ChangeDetected == true` after disposal; verify `ReadAll()` rejects disposed and shrunk files. Run 8 concurrent reader threads entering/exiting `ReaderGate` (including nested overflow guards and cross-gate wrong-exit checks) while another thread calls `Close()`, verifying `Close()` waits for all active readers and self-close is refused.
- **State:** active · **Status:** ✅

### TEST-SOURCES-RANDOM-MODES

- **Proves:** REQ-SOURCES-RANDOM-MODES
- **Class:** happy
- **Layer:** unit
- **Content:** Exercise all 12 `RandomFrameMode` values with fixed seed `42`: verify `LinkType` (`CanSocketcan` vs `Ethernet`), IPv4 header checksums, full RFC 8200 IPv6 UDP pseudo-header checksums (`0 -> 0xFFFF`), SocketCAN classic/FD framing, monotonic saturating timestamps, identical pre/post-`Start()` `EstimatedFrameCount`, exact `NextFrame` == `FrameById` bit parity, atomic once-only `Start()`, `ObjectDisposedException` on racing disposal, and `ArgumentOutOfRangeException`/`ArgumentException` for every invalid option combination.
- **State:** active · **Status:** ✅

### TEST-SOURCES-RANDOM-TCP

- **Proves:** REQ-SOURCES-RANDOM-TCP
- **Class:** happy
- **Layer:** unit
- **Content:** Generate 4 interleaved and sequential IPv4 and IPv6 TCP streams with handshake (3 frames), 10 data segments, and teardown (4 frames). Verify every SYN/SYN-ACK/ACK/PSH-ACK/FIN-ACK wrapping 32-bit sequence/acknowledgment transition, locally administered unicast MACs, valid IPv4 checksums, exact concurrent `FrameById` == `NextFrame` parity with zero torn layout reads, 0-frame empty layout (`0` segments, no handshake/teardown), and `ArgumentOutOfRangeException` on `MaxPayloadSize = 65,496` (IPv4) / `65,516` (IPv6) or `StreamCount = 0`.
- **State:** active · **Status:** ✅

### TEST-SOURCES-AGENT-GUIDE

- **Proves:** REQ-SOURCES-AGENT-GUIDE
- **Class:** happy
- **Layer:** integration
- **Content:** Verify `docs/agents/sources.md` exists, is linked from `docs/agents.md`, fits within one screen, and execute as `Sync:`-paired automated tests all three worked C# API calls (PCAPNG random-access read, BLF/ASC stream read, and disk-spilling `CachedFrameSource` wrap) asserting their documented outputs.
- **State:** active · **Status:** ✅
