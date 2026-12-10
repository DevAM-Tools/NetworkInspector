<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Sources (shared infrastructure, limits, compact index, and synthetic traffic)

**Purpose:** Provide high-throughput, hardened capture-file and stream frame sources (PCAP, PCAPNG, Vector BLF, Vector
ASC), tiered RAM and disk-spilling random-access caching (covered in [cache](cache.md)), compact bit-sliced frame
indexing, file-integrity guarding, and deterministic synthetic traffic generation behind Core's uniform `IFrameSource`
and `IRandomAccessFrameSource` contracts.
**Consumers:** Library developer (opens capture files, streams, or memory buffers, queries frames concurrently by
`FrameId`, wraps forward-only sources in bounded random-access caches, and generates reproducible synthetic workloads) ·
Contract author (reuses `LinProtectedId`, `FlexRayLinkTypeFrame`, `PackedLongSequence`, `CaptureFileGuard`, and
`ReaderGate` without pulling protocol dissectors) · Operator (configures all capture trust-boundary limits via
`ISettingsManager` or explicit options and receives actionable limit-hit messages).
**Not for:** Live OS network-interface capture (covered by [live](live.md) in `NetworkInspector.Sources.Live` so file
readers stay free of capture-driver FFI), tiered random-access caching and disk spill (covered by [cache](cache.md)),
protocol packet dissection (covered by `NetworkInspector.Protocols`), capture file writing/export (covered by
`NetworkInspector.Exporters`), session orchestration (covered by `NetworkInspector.Sessions`), or UI presentation.

## User stories

- As a library developer, I read PCAP, PCAPNG, Vector BLF, and Vector ASC captures from files, streams, or byte buffers
  through one `IFrameSource` contract with exact `Frame` fidelity and deterministic error reporting. →
  REQ-SOURCES-STANDALONE, REQ-SOURCES-ERRORS, REQ-SOURCES-PCAPNG-FILE, REQ-SOURCES-BLF-FILE, REQ-SOURCES-ASC-FILE
- As a library developer handling billion-frame captures, I rely on a compact bit-sliced frame index (`< 2 B/frame`),
  lock-free concurrent `FrameById` / `FramesById`, and safe file-change detection without copying entire multi-gigabyte
  files into RAM. → REQ-SOURCES-PACKED-INDEX, REQ-SOURCES-FILE-GUARD
- As an operator, every untrusted capture bound (preload, block/record size, container inflation, cache/spill budgets,
  line/channel/skip caps) is declared once with a safe finite default, hard range, `off` option, and actionable hit text.
  → REQ-SOURCES-LIMIT-CATALOG
- As a test or benchmark author, I generate bit-identical synthetic Ethernet, IPv4/IPv6, UDP, TCP, CAN, CAN FD, and
  multi-stream TCP conversation frames from a single seed with O(1) sequential and stateless random access. →
  REQ-SOURCES-RANDOM-MODES, REQ-SOURCES-RANDOM-TCP

### Packaging, uniform source architecture, error model, and limits catalog

- **REQ-SOURCES-STANDALONE** — The capture-sources package (`NetworkInspector.Sources`) shall depend exclusively on
    `NetworkInspector.Core` (plus its transitive `NetworkInspector.Values`, `NetworkInspector.Limits`, and
    `NetworkInspector.Settings` packages) and the .NET runtime with zero third-party NuGet dependencies, zero project
    references to `NetworkInspector.Protocols`, `NetworkInspector.Sources.Live` (`NetworkInspector.Sources.Live` may
    depend on `NetworkInspector.Sources`, never vice versa), `NetworkInspector.Exporters`, `NetworkInspector.Sessions`,
    or UI packages, no `InternalsVisibleTo` attributes targeting any assembly other than its companion test project
    (`NetworkInspector.Sources.Tests`), and zero test-only hooks on production classes.
  - **Done when:** An assembly inspection test reads `GetReferencedAssemblies()` and `InternalsVisibleToAttribute` on
    `NetworkInspector.Sources` and observes only `NetworkInspector.Core` (and its foundation packages) plus .NET
    runtime assemblies, zero reverse dependency on `NetworkInspector.Sources.Live`, no `InternalsVisibleTo` target
    other than its companion test project (`NetworkInspector.Sources.Tests`), and zero test-only production mutators.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/NetworkInspector.Sources.csproj`](../../NetworkInspector.Sources/NetworkInspector.Sources.csproj)

- **REQ-SOURCES-UNIFORM-API** — Every frame source across `NetworkInspector.Sources` and `NetworkInspector.Sources.Live`
    (`PcapngSource`, `PcapngStreamSource`, `BlfSource`, `BlfStreamSource`, `AscSource`, `AscStreamSource`,
    `CachedFrameSource`, `RandomFrameSource`, and `LiveSource`) shall follow one consistent user-facing design and
    shared internal mechanism set: uniform construction and validated options classes with identical limit precedence
    (`explicit option > bound LiveLimits holder > catalog default` via `LimitOptionValue`); one uniform lifecycle state
    machine (`Created -> Started -> Running -> Exhausted/Stopped -> Disposed`: atomic once-only `Start()`, clear
    not-started/already-started/disposed/cancelled behavior, callback-safe `Dispose()` from inside `FrameSkipped`, and
    `FrameSourceInfo` stop-callback wiring on stoppable sources); one uniform error/skip contract (`ErrorTolerance`
    `Tolerant` default and `Strict`, consistent `FrameReadErrorKind`, uniform `*.maxReportedSkips` `N + 1` summary cap
    across all three capture file formats PCAPNG, BLF, and ASC, 32-scalar control/bidi sanitization with zero raw
    payloads, and `CoreLimitPolicy.HitMessage`); shared infrastructure primitives (`PreloadDecision`,
    `CaptureFileGuard`, `ReaderGate` reused directly by `NetworkInspector.Sources.Live`, `PackedLongSequence`, Core
    `TwoQueueCache`, opt-in `FrameSlabAllocator` defaulting to `64 KiB`, and 64-ID batched `FramesById`); and consistent
    interface registration, `EstimatedFrameCount` semantics, and dense `FrameId` sequences.
  - **Done when:** A shared contract test suite runs identically against every shipped source type verifying lifecycle
    transitions, option/limit precedence, skip-cap parity across PCAPNG/BLF/ASC, `EstimatedFrameCount` honesty, and
    dense `FrameId` sequences.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/SourcesLimits.cs`](../../NetworkInspector.Sources/SourcesLimits.cs) `SourcesLimits`, [`NetworkInspector.Sources/LimitOptionValue.cs`](../../NetworkInspector.Sources/LimitOptionValue.cs) `LimitOptionValue`, [`NetworkInspector.Sources/ReaderGate.cs`](../../NetworkInspector.Sources/ReaderGate.cs) `ReaderGate`

- **REQ-SOURCES-ERRORS** — Every fallible capture-source construction, option validation, lifecycle, and read boundary
    shall report expected failures through standard typed exceptions (`ArgumentException`, `ArgumentOutOfRangeException`,
    `InvalidOperationException`, `ObjectDisposedException`, `OperationCanceledException`, `IOException`,
    `PcapException`, `BlfException`, `BlfDecompressionLimitExceededException`) and `FrameReadError` / `FrameSkipped`
    diagnostics carrying culture-independent English messages (using `CoreLimitPolicy.HitMessage` for trust-boundary
    hits), sanitizing untrusted inputs against Unicode control characters (`Cc`), `U+2028`, `U+2029`, and bidirectional
    controls (`U+202A`–`U+202E`, `U+2066`–`U+2069`) capped to at most 32 scalar values (`…` when longer), preserving
    underlying I/O causes on latched errors without double-wrapping, and never exposing raw captured traffic payloads.
  - **Done when:** A developer triggers option-range, invalid-header, unsupported-format, unsupported-compression,
    limit-exceeded, disposed, cancelled, and disk-full failures (including hostile control/bidi strings) across PCAPNG,
    BLF, ASC, Random, and Cached sources and observes exact exception types, preserved inner causes, and sanitized
    single-line invariant English messages.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Pcapng/Format/PcapException.cs`](../../NetworkInspector.Sources/Pcapng/Format/PcapException.cs) `PcapException`, [`NetworkInspector.Sources/Blf/Format/BlfException.cs`](../../NetworkInspector.Sources/Blf/Format/BlfException.cs) `BlfException`, [`NetworkInspector.Sources/Blf/Format/BlfDecompressionLimitExceededException.cs`](../../NetworkInspector.Sources/Blf/Format/BlfDecompressionLimitExceededException.cs) `BlfDecompressionLimitExceededException`

- **REQ-SOURCES-LIMIT-CATALOG** — The sources library shall publish `SourcesLimits` exposing four format catalogs
    (`Asc`, `Pcapng`, `Blf`, `Cache`) and their combined `All` catalog of all 18 trust-boundary limits
    (`asc.maxPreloadSize`, `asc.maxLineLength`, `asc.maxEthernetRecordSize`, `asc.maxReportedSkips`,
    `pcapng.maxPreloadSize`, `pcapng.maxBlockSize`, `pcap.maxRecordSize`, `pcap.maxRecordSizeWithoutSnapLength`,
    `pcapng.maxInterfaces`, `pcapng.maxReportedSkips`, `blf.maxPreloadSize`, `blf.maxContainerSize`,
    `blf.containerCacheSize`, `blf.maxParallelDecompressions`, `blf.maxChannelNameLength`, `blf.maxReportedSkips`,
    `cache.memoryBudget`, `cache.maxSpillSize`), aligned uniformly across formats (`blf.containerCacheSize` up to
    `64 GiB` matching `cache.memoryBudget`, `pcapng.maxInterfaces` up to `536,870,908` matching Core
    `frames.maxInterfaces`, single-array preload/record/container caps up to `Array.MaxLength`, and uniform `100,000`
    default skip cap across ASC/PCAPNG/BLF), each with exact unit, finite secure-by-default value, inclusive hard range,
    `AllowOff = true`, and all seven `LimitTexts`, passing `LimitCatalog.Check` with zero duplicate keys across both
    individual and combined catalogs, supporting idempotent registration on `ISettingsManager`, and enforcing uniform
    option precedence across all source options classes via `LimitOptionValue` (explicitly set option > bound
    `LiveLimits` holder > catalog default, validating every explicit limit against its `LimitDefinition` and refusing
    out-of-range values with `ArgumentOutOfRangeException` naming the key and range).
  - **Done when:** `LimitCatalog.Check` returns empty for `SourcesLimits.Asc`, `Pcapng`, `Blf`, `Cache`, and `All`,
    registering all catalogs twice on a `SettingsManager` succeeds idempotently, explicit options override live holders
    uniformly across ASC/PCAPNG/BLF/Cache options while unset options follow live holders, and out-of-range explicit
    values throw `ArgumentOutOfRangeException` naming the limit key and range.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/SourcesLimits.cs`](../../NetworkInspector.Sources/SourcesLimits.cs) `SourcesLimits`, [`NetworkInspector.Sources/LimitOptionValue.cs`](../../NetworkInspector.Sources/LimitOptionValue.cs) `LimitOptionValue`

### Shared bus wire helpers, compact index, and file/concurrency primitives

- **REQ-SOURCES-BUS-FRAMES** — The sources library shall provide shared bus-frame wire helpers without referencing
    `NetworkInspector.Protocols`: `LinProtectedId.Compute(byte frameId)` computing LIN 2.x / ISO 17987-3 protected
    identifiers over the low 6 bits (`P0 = id0 ^ id1 ^ id2 ^ id4` in bit 6, `P1 = !(id1 ^ id3 ^ id4 ^ id5)` in bit 7);
    and `FlexRayLinkTypeFrame` (link-compiled into `NetworkInspector.Sources`) encoding and decoding `LINKTYPE_FLEXRAY`
    (DLT 210) frames (7-byte measurement + ISO 17458-2 40-bit big-endian header + even zero-padded payload up to `254`
    bytes / 127 words), validating `frameId <= 0x7FF`, `cycle <= 63`, `headerCrc <= 0x7FF`, `typeIndex <= 0x7F`, and
    `payload.Length <= 254`, encoding/decoding the 18-bit dispatch key (`frameId | (channelB << 11) | (cycle << 12)`),
    mapping ASC channel and legacy/BLF indicator flags (`PPI`, `NFI`, `SFI`, `STFI`), and parsing data frames zero-copy
    (returning `false` on slices shorter than `7` bytes, `typeIndex != 0x01`, or payloads shorter than
    `7 + payloadWords * 2`, while ignoring trailing bytes past the declared payload word count).
  - **Done when:** `LinProtectedId.Compute` matches canonical vectors (`0x00 -> 0x80`, `0x01 -> 0xC1`, `0x3C -> 0x3C`,
    `0x3D -> 0x7D`), `FlexRayLinkTypeFrame` round-trips 0-byte, odd-length (zero-padded), and 254-byte payloads with
    trailing bytes and all 11 fields, round-trips `EncodeDispatchKey` / `DecodeDispatchKey`, and rejects `frameId =
    0x800`, `cycle = 64`, or `payload.Length = 255`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/LinProtectedId.cs`](../../NetworkInspector.Sources/LinProtectedId.cs) `LinProtectedId`, [`NetworkInspector.Protocols/FlexRayLinkTypeFrame.cs`](../../NetworkInspector.Protocols/FlexRayLinkTypeFrame.cs) `FlexRayLinkTypeFrame`

- **REQ-SOURCES-PACKED-INDEX** — The sources library shall provide a single-writer, lock-free multi-reader
    `PackedLongSequence` storing 64-bit values in 64-entry bit-sliced frame-of-reference delta groups over 64 KiB
    `PackedWordStore` word chunks (`BitPlanes` hardware `BitOperations.PopCount` with explicit `unchecked` modulo-`2^64`
    prefix-sum arithmetic safe under `<CheckForOverflowUnderflow>true</CheckForOverflowUnderflow>`), sealing each full
    64-entry group *before* publishing the incremented `Count` so a chunk-capacity or allocation failure never leaves
    `Count` ahead of sealed groups or corrupts prior entries, supporting idempotent `Complete()` for the final partial
    group (refusing subsequent appends), exposing single-pass dual lookup (`GetWithNext`) and a thread-local 4-way
    two-touch `DecodedGroupCache` keyed by process-unique `long` sequence ID (never holding references to sequences),
    and maintaining memory overhead at `<= 0.45` B/entry on constant-step sequences and `<= 1.75` B/entry on mixed-step
    IMIX sequences.
  - **Done when:** Appending constant-step, mixed IMIX, negative/wrap-around (`long.MinValue` alternating with
    `long.MaxValue` under checked arithmetic), and random 64-bit sequences while four reader threads concurrently call
    `Get`, `GetCached`, and `GetWithNext` yields exact modulo-`2^64` values, zero torn reads, measured footprint
    `<= 0.45` B (constant) and `<= 1.75` B (IMIX), and refusal of append after `Complete()`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Collections/PackedLongSequence.cs`](../../NetworkInspector.Sources/Collections/PackedLongSequence.cs) `PackedLongSequence`, [`NetworkInspector.Sources/Collections/BitPlanes.cs`](../../NetworkInspector.Sources/Collections/BitPlanes.cs) `BitPlanes`, [`NetworkInspector.Sources/Collections/DecodedGroupCache.cs`](../../NetworkInspector.Sources/Collections/DecodedGroupCache.cs) `DecodedGroupCache`, [`NetworkInspector.Sources/Collections/PackedWordStore.cs`](../../NetworkInspector.Sources/Collections/PackedWordStore.cs) `PackedWordStore`

- **REQ-SOURCES-FILE-GUARD** — The sources library shall provide:
    (a) `PreloadDecision.ShouldPreload(long fileSize, long? maxPreloadBytes, LimitValue effectiveLimit)` treating
    `maxPreloadBytes == 0` as never preload (even for 0-byte files), explicit non-null values as overrides, and `null`
    as following `effectiveLimit`;
    (b) `CaptureFileGuard` keeping an open read handle with OS write-denial (`FileShare.Read`) on Windows and
    best-effort `(dev, ino, len, mtime)` monitoring on Unix (polling every 4,096 sequential frames, frame 0, EOF, and
    via a weak-referenced or shared 1-second monitor that never roots an undisposed guard past GC and unregisters
    cleanly on `StopMonitoring()` / `Dispose()`), guaranteeing `ChangeDetected` reads one atomic latch without syscalls
    and never latches `true` from a timer tick racing `StopMonitoring()` or `Dispose()`, and exposing `ReadAll()`
    refusing closed/oversized/shrunk files;
    and (c) a cache-line-contention-free Dekker `ReaderGate` whose `Exit` only releases a guard belonging to that
    instance (never clearing a foreign gate's slot or underflowing overflow counts), auto-unregistering thread-local
    slots on thread exit, refusing self-close from inside an active guard, and waiting in `Close()` until all in-flight
    readers exit.
  - **Done when:** `PreloadDecision.ShouldPreload(0, 0, ...)` returns `false`; Windows denies concurrent writers while
    Unix detects appended, touched, and atomically replaced files within one monitor interval and unregisters cleanly
    with zero leaked timers or spurious `ChangeDetected` after `StopMonitoring()` / `Dispose()`; and 8 concurrent reader
    threads entering/exiting `ReaderGate` (including nested overflow guards) while another thread calls `Close()` show
    zero premature closes, zero cross-gate slot corruption, and clean refusal of self-close.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/PreloadDecision.cs`](../../NetworkInspector.Sources/PreloadDecision.cs) `PreloadDecision`, [`NetworkInspector.Sources/CaptureFileGuard.cs`](../../NetworkInspector.Sources/CaptureFileGuard.cs) `CaptureFileGuard`, [`NetworkInspector.Sources/ReaderGate.cs`](../../NetworkInspector.Sources/ReaderGate.cs) `ReaderGate`, [`NetworkInspector.Sources/ReaderSlot.cs`](../../NetworkInspector.Sources/ReaderSlot.cs) `ReaderSlot`

### Synthetic deterministic traffic (`RandomFrameSource`)

- **REQ-SOURCES-RANDOM-MODES** — The sources library shall provide `RandomFrameSource` implementing `IFrameSource` and
    `IRandomAccessFrameSource` configured by validated `RandomSourceOptions` (refusing `MinFrameSize < 1`,
    `MinFrameSize > MaxFrameSize`, `MaxFrameSize` exceeding mode header limits `65,549` B for IPv4 / `65,589` B for
    IPv6, invalid `UiName`, or overflowing `TimestampInterval` relative to the effective frame count with
    `ArgumentOutOfRangeException` / `ArgumentException`), supporting all 12 closed `RandomFrameMode` values
    (`FullRandom`, `Ethernet`, `Ipv4`, `Ipv6`, `UdpIpv4`, `UdpIpv6`, `Can`, `CanFd`, `TcpIpv4`, `TcpIpv6`,
    `TcpStreamIpv4`, `TcpStreamIpv6`) driven by Core's `Xoroshiro128PlusPlus`: computing valid RFC 791 IPv4 header
    checksums, full RFC 8200 IPv6 UDP pseudo-header checksums (`0 -> 0xFFFF`), exact SocketCAN classic (16 B) and CAN FD
    (`8 + [0..64]` B) frames on `LinkType.CanSocketcan` (`"can0"`) and Ethernet frames on `LinkType.Ethernet`
    (`"eth0"`), 64-bit saturating timestamps, atomic once-only `Start()`, precomputed immutable `EstimatedFrameCount`,
    exact `NextFrame` == `FrameById` bit-parity for any fixed seed, and clean `ObjectDisposedException` on racing
    disposal.
  - **Done when:** Running all 12 modes with seed `42` yields valid header fields and IPv4 / UDP-IPv6 checksums,
    bit-identical `NextFrame` and `FrameById` frames and timestamps, identical `EstimatedFrameCount` before and after
    `Start()`, and `ArgumentOutOfRangeException` / `ArgumentException` on every invalid option combination.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Random/RandomFrameSource.cs`](../../NetworkInspector.Sources/Random/RandomFrameSource.cs) `RandomFrameSource`, [`NetworkInspector.Sources/Random/RandomSourceOptions.cs`](../../NetworkInspector.Sources/Random/RandomSourceOptions.cs) `RandomSourceOptions`, [`NetworkInspector.Sources/Random/RandomFrameMode.cs`](../../NetworkInspector.Sources/Random/RandomFrameMode.cs) `RandomFrameMode`

- **REQ-SOURCES-RANDOM-TCP** — For `RandomFrameMode.TcpStreamIpv4` and `RandomFrameMode.TcpStreamIpv6`,
    `RandomFrameSource` shall accept validated `TcpStreamOptions` (`StreamCount >= 1`, `SegmentsPerStream >= 0`,
    `MinPayloadSize <= MaxPayloadSize`, `MaxPayloadSize <= 65,495` for IPv4 or `<= 65,515` for IPv6,
    `IncludeHandshake` [3 frames: SYN, SYN-ACK, ACK], `IncludeTeardown` [4 frames: FIN-ACK, ACK, FIN-ACK, ACK],
    `InterleaveStreams` [round-robin vs sequential], and total frame count within `long` `FrameId` capacity),
    publishing the immutable stream layout atomically before concurrent readers observe it (preventing torn-struct
    reads), deriving deterministic collision-free per-stream endpoints (locally administered unicast MACs, IPv4/IPv6
    addresses, ports `1,024..=65,534`, client/server ISNs) and per-segment payloads in separate seed namespaces,
    maintaining exact wrapping 32-bit TCP sequence/acknowledgment continuity across handshake, alternating
    client/server data, and teardown, running O(1) per frame via per-stream cursors on `NextFrame` while producing
    bit-identical frames statelessly on concurrent `FrameById`, and reporting disposal cleanly without returning false
    EOF.
  - **Done when:** Generating 4 interleaved IPv4 and IPv6 TCP streams with handshake, 10 data segments, and teardown
    verifies every SYN/SYN-ACK/ACK/PSH-ACK/FIN-ACK sequence and acknowledgment transition and IPv4 checksum, confirms
    concurrent `FrameById` matches `NextFrame` bit-for-bit with zero torn layout reads, confirms an empty 0-frame
    layout returns `null` cleanly, and rejects `MaxPayloadSize = 65,496` (IPv4) or `65,516` (IPv6).
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Random/TcpStreamOptions.cs`](../../NetworkInspector.Sources/Random/TcpStreamOptions.cs) `TcpStreamOptions`, [`NetworkInspector.Sources/Random/TcpStreamLayout.cs`](../../NetworkInspector.Sources/Random/TcpStreamLayout.cs) `TcpStreamLayout`, [`NetworkInspector.Sources/Random/TcpStreamEndpoints.cs`](../../NetworkInspector.Sources/Random/TcpStreamEndpoints.cs) `TcpStreamEndpoints`, [`NetworkInspector.Sources/Random/TcpStreamFrameBuilder.cs`](../../NetworkInspector.Sources/Random/TcpStreamFrameBuilder.cs) `TcpStreamFrameBuilder`

### Agent surface

- **REQ-SOURCES-AGENT-GUIDE** — The sources library shall ship a concise agent guide (`docs/agents/sources.md`, at most
    one screen, linked from `docs/agents.md`) covering `NetworkInspector.Sources` capabilities, error/limit
    conventions, and three worked C# API calls (random-access PCAPNG reading, streaming BLF/ASC reading, and wrapping
    a forward-only stream in disk-spilling `CachedFrameSource`) verified by `Sync:`-paired automated tests.
  - **Done when:** A developer opens `docs/agents/sources.md` via `docs/agents.md` (fitting within one screen) and runs
    the automated `Sync:`-paired tests executing all three worked C# calls with their documented outputs.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`docs/agents/sources.md`](../../docs/agents/sources.md), [`NetworkInspector.Sources/README.md`](../../NetworkInspector.Sources/README.md), [`NetworkInspector.Sources/SOURCE_GUIDE.md`](../../NetworkInspector.Sources/SOURCE_GUIDE.md)
