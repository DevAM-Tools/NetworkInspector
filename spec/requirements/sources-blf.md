<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Sources (Vector BLF)

**Purpose:** Read Vector Binary Logging Format (BLF) captures from files, byte spans, and forward-only `Stream`s —
decompressing uncompressed, raw LZ4, and RFC 1950 zlib containers, stitching multi-container spanning objects, naming
channels via `APP_TEXT`, and decoding CAN, CAN FD, CAN XL, LIN, FlexRay, and Ethernet objects into canonical `Frame`
values with bounded memory and parallel random access.
**Consumers:** Library developer (opens BLF files or streams, reads automotive bus and Ethernet frames sequentially or
by `FrameId`) · Operator (bounds preload, container inflation size, 2Q container cache, parallel decompression slots,
channel-name length, and skip reports).
**Not for:** Writing BLF files (covered by `NetworkInspector.Exporters`), protocol payload dissection beyond link-layer
framing (covered by `NetworkInspector.Protocols`), or live bus capture.

### File header, `LOBJ` framing, containers, and `APP_TEXT`

- **REQ-SOURCES-BLF-HEADER** — The BLF parser shall validate the `LOGG` file header (`>= 144` bytes little-endian,
    `HeaderSize >= 144`, `HeaderSize <= fileSize`, `HeaderSize - 144 <= maxObjectSize` where `maxObjectSize =
    min(int.MaxValue, maxContainerSize + 65_568)`), convert `BlfDate` (`SYSTEMTIME`) using UTC by default or a
    caller-supplied `TimeZoneInfo` saturating at `long.MaxValue` for distant future dates and returning `0` on invalid
    calendar fields or pre-1970 underflow (never producing negative start offsets on `1970-01-01` in east-of-UTC zones),
    validate outer `LOBJ` framing (`HeaderSize >= 16`, `ObjectLength > 0`, and raw top-level non-container object length
    bounded by `maxObjectSize` in both `BlfSource` and `BlfStreamSource` so corrupt 16-byte objects are reported rather
    than silently skipped), parse `LOBJ` V1 (`32` B), V2 (`40` B), and V3 (`32` B) log headers strictly enforcing
    `HeaderSize >= fullHeaderSize` (refusing header-byte payload leaks), scale timestamps for `Flags == 1` (`10 µs`,
    saturating) and `Flags == 2` (`1 ns`, saturating; other flags `0`), step silently over 0–3 alignment zero bytes, and
    report non-zero garbage skipped between `LOBJ` blocks as `FrameReadErrorKind.CorruptedBlock`.
  - **Done when:** Valid V1/V2/V3 BLF headers (including leap years, `1970-01-01` at `UTC+2`, and year `2300`
    saturation) parse accurately, truncated/bad-magic `LOGG` throws `BlfException`, an `LOBJ` with `HeaderSize = 16`
    (< `32`) or `ObjectLength = 0` fails header parsing without exposing header bytes as payload, and non-zero
    inter-block garbage reports `CorruptedBlock` while 0–3 zero padding bytes stay silent.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Blf/Format/BlfFileInfo.cs`](../../NetworkInspector.Sources/Blf/Format/BlfFileInfo.cs) `BlfFileInfo`, [`NetworkInspector.Sources/Blf/Format/BlfObjectHeaderParser.cs`](../../NetworkInspector.Sources/Blf/Format/BlfObjectHeaderParser.cs) `BlfObjectHeaderParser`, [`NetworkInspector.Sources/Blf/Format/BlfTimestamp.cs`](../../NetworkInspector.Sources/Blf/Format/BlfTimestamp.cs) `BlfTimestamp`

- **REQ-SOURCES-BLF-CONTAINERS** — The BLF container decoder shall decode `LOG_CONTAINER` (type `10`) for all three
    compression methods (`0` uncompressed with exact length match, `1` raw LZ4 block via Core's `Lz4Codec`, `2` RFC 1950
    zlib stream via `ZLibStream` verifying exact `UncompressedSize`, Adler-32 integrity, and zero trailing non-zero bytes
    while tolerating 0–3 trailing alignment zero bytes, refusing unknown methods as `UnsupportedCompression`), validate
    minimum compressed length, RFC 1950 header checksum/method, and worst-case expansion ratio *before* allocating the
    output buffer to prevent tiny-input LOH memory-amplification attacks, enforce `blf.maxContainerSize` before
    allocation and on carry stitching, and stitch objects spanning two or more containers (including across legitimately
    empty `0`-byte containers and updating carry inner offsets when leading alignment zeros are trimmed in an
    intermediate container), reporting corrupt non-zero tails as `CorruptedBlock`.
  - **Done when:** Uncompressed, LZ4, and zlib containers decode accurately (including rejecting a 1-byte forged
    container claiming `128 MiB` before large LOH allocation, rejecting over-limit containers with
    `blf.maxContainerSize`, stitching Container 1 → empty Container 2 → Container 3, and stitching a spanning object
    with leading alignment zeros across 3 containers) with bit-identical frames in both `BlfSource` and
    `BlfStreamSource`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Blf/Format/BlfContainer.cs`](../../NetworkInspector.Sources/Blf/Format/BlfContainer.cs) `BlfContainer`, [`NetworkInspector.Sources/Blf/Format/BlfContainerCarry.cs`](../../NetworkInspector.Sources/Blf/Format/BlfContainerCarry.cs) `BlfContainerCarry`

- **REQ-SOURCES-BLF-APPTEXT** — The BLF reader shall parse `APP_TEXT` (type `65`, `Source == 1` channel naming)
    extracting token `1` (`Path;ClusterName;...`) on raw UTF-8 bytes, stripping all trailing NUL bytes, checking length
    against `blf.maxChannelNameLength` (emitting a limit-hit skip and keeping fallback `"{Bus} {channel}"` when
    exceeded), validating against Core's name grammar (rejecting `Cc`, `U+2028`, `U+2029`, and bidirectional controls),
    ignoring corrupt `APP_TEXT` headers without aborting `Strict` mode, and populating interface properties
    `blf.channel`, `blf.object_type`, `blf.bus_type`, and (for Ethernet `102` and `120`–`123`) `blf.hw_channel`.
  - **Done when:** Reading a BLF containing valid NUL-padded `APP_TEXT` channel names, an over-length name (hitting
    `blf.maxChannelNameLength` and falling back to `"CAN 1"`), a bidi-containing name (falling back safely), and a
    corrupt `APP_TEXT` header in `Strict` mode (ignored without aborting) yields exact registered interface names and
    `blf.*` properties.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Blf/Format/BlfInterfaceNaming.cs`](../../NetworkInspector.Sources/Blf/Format/BlfInterfaceNaming.cs) `BlfInterfaceNaming`, [`NetworkInspector.Sources/Blf/Format/BlfInterfacePropertyKeys.cs`](../../NetworkInspector.Sources/Blf/Format/BlfInterfacePropertyKeys.cs) `BlfInterfacePropertyKeys`

### Bus object decoding

- **REQ-SOURCES-BLF-BUSES** — The BLF object dispatcher shall decode all six supported bus families into canonical
    `Frame` payloads, enforcing the exact same O(1) payload-length and range checks during scanner channel discovery as
    during full parsing so `BlfSource` and `BlfStreamSource` never diverge in `FrameId` assignment:
    Classic CAN (`1`, `86`, `2`, `3`, `73`) → `LinkType.CanSocketcan` (`8 + copyLen` B, preserving EFF/RTR, `len8_dlc`
    for DLC `9..=15`, and 16 B `0x20000000` error frames);
    CAN FD (`100`, `101`, `104`) → `LinkType.CanSocketcan` (`8 + len` B with `FDF|BRS|ESI`, falling back to classic
    format when `EDL == 0`);
    CAN XL (`139`) → `LinkType.CanSocketcan` (SocketCAN XL `12 + len` B when `XLF == 1`, or nested FD / nested classic
    preserving RTR requested DLC and `len8_dlc` when `XLF == 0`);
    LIN (`11`, `57`, `12`, `14`, `15`, `58`, `60`, `61`, `20`, `21`, `62`) → `LinkType.Lin` (DLT 212 data/error/event
    with `LinProtectedId.Compute`);
    FlexRay (`29`, `41`, `50`, `66`) → `LinkType.Flexray` (DLT 210 via `FlexRayLinkTypeFrame`, rejecting lengths
    `> 254` B);
    and Ethernet (`71` reassembled with optional VLAN TPID/TCI; `102` and `120`–`123` raw Ethernet requiring
    `frameLen >= 14 && available >= frameLen`, zero-copy container slice when slabs are off and slab-copied when slabs
    are enabled).
  - **Done when:** Decoding every listed BLF object type (including DLC 15 classic CAN, classic-in-FD, CAN XL `XLF` +
    nested RTR classic, LIN V1/V2/errors/sleep/wakeup, all 4 FlexRay types, and all 6 Ethernet types plus short/invalid
    payloads) through both `BlfSource` and `BlfStreamSource` yields exact wire bytes, link types, and identical
    contiguous `FrameId` sequences.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Blf/Format/BlfFrameDispatcher.cs`](../../NetworkInspector.Sources/Blf/Format/BlfFrameDispatcher.cs) `BlfFrameDispatcher`, [`NetworkInspector.Sources/Blf/Format/Objects/CanParser.cs`](../../NetworkInspector.Sources/Blf/Format/Objects/CanParser.cs) `CanParser`, [`NetworkInspector.Sources/Blf/Format/Objects/CanFdParser.cs`](../../NetworkInspector.Sources/Blf/Format/Objects/CanFdParser.cs) `CanFdParser`, [`NetworkInspector.Sources/Blf/Format/Objects/CanXlParser.cs`](../../NetworkInspector.Sources/Blf/Format/Objects/CanXlParser.cs) `CanXlParser`, [`NetworkInspector.Sources/Blf/Format/Objects/LinParser.cs`](../../NetworkInspector.Sources/Blf/Format/Objects/LinParser.cs) `LinParser`, [`NetworkInspector.Sources/Blf/Format/Objects/FlexRayParser.cs`](../../NetworkInspector.Sources/Blf/Format/Objects/FlexRayParser.cs) `FlexRayParser`, [`NetworkInspector.Sources/Blf/Format/Objects/EthernetParser.cs`](../../NetworkInspector.Sources/Blf/Format/Objects/EthernetParser.cs) `EthernetParser`

### File source, stream source, and limits

- **REQ-SOURCES-BLF-FILE** — The sources library shall provide `BlfSource` (file and in-memory overloads, configured by
    `BlfSourceOptions`) implementing `IFrameSource`, `IRandomAccessFrameSource`, and `IErrorTolerantFrameSource`:
    preloaded or read-only mapped backend, `ScanMode.Full` / `ScanMode.Lazy`, compact 5-stream `BlfFrameIndex`
    (`PackedLongSequence` virtual positions, raw-object flag, container rows, spanning lengths published before spanning
    frame indices, `< 0.8` B/frame for regular CAN), Core `TwoQueueCache` container cache (100% `A1in` budget share)
    guarded by a cold lock never held across decompression, bounded parallel decompression gate
    (`blf.maxParallelDecompressions`) with per-container in-flight deduplication so concurrent readers inflate each
    container at most once, eviction-safe per-thread container memo (never pinning containers exceeding cache budget or
    surviving `Dispose()` across pooled threads), spanning-object reuse of the already-fetched first container,
    file-order diagnostic replay (`Full == Lazy == Stream`), 64-ID batched `FramesById`, opt-in `FrameSlabAllocator`,
    and `CaptureFileGuard` + `ReaderGate` disposal safety.
  - **Done when:** Multi-container BLF captures in `Full`/`Lazy` and preloaded/mapped modes verify `< 0.8` B/frame
    index footprint on regular CAN, concurrent `FrameById`/`FramesById` readers deduplicate bounded inflations,
    spanning objects do not double-inflate Container 1 with cache budget `0`, zero container arrays remain pinned after
    `Dispose()`, and `Full`, `Lazy`, and `Stream` agree on frames and strict-mode stop points.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Blf/BlfSource.cs`](../../NetworkInspector.Sources/Blf/BlfSource.cs) `BlfSource`, [`NetworkInspector.Sources/Blf/BlfSource.Reading.cs`](../../NetworkInspector.Sources/Blf/BlfSource.Reading.cs) `BlfSource`, [`NetworkInspector.Sources/Blf/BlfFrameIndex.cs`](../../NetworkInspector.Sources/Blf/BlfFrameIndex.cs) `BlfFrameIndex`, [`NetworkInspector.Sources/Blf/BlfIncrementalScanner.cs`](../../NetworkInspector.Sources/Blf/BlfIncrementalScanner.cs) `BlfIncrementalScanner`

- **REQ-SOURCES-BLF-STREAM** — The sources library shall provide forward-only `BlfStreamSource` over any readable
    `Stream` (wrapping unbuffered streams in a 64 KiB `BufferedStream`, `EstimatedFrameCount == null`) sharing the exact
    outer header validation (`HeaderSize >= 16 && ObjectLength > 0`, reporting 16-byte corrupt containers/frame objects
    rather than dropping silently), container decompression, spanning carry, `APP_TEXT`, and error-kind taxonomy of
    `BlfSource`, handling synchronous `Dispose()` from `FrameSkipped` callbacks cleanly without crashing, and marking
    the stream exhausted while releasing its read buffer on `Dispose()`.
  - **Done when:** Streaming compressed, spanning, and malformed BLF inputs (including 16-byte corrupt containers and a
    `FrameSkipped` callback that calls `Dispose()` in `Tolerant` mode) achieves exact parity with `BlfSource`, clean
    termination on callback disposal, and freed buffer memory on `Dispose()`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Blf/BlfStreamSource.cs`](../../NetworkInspector.Sources/Blf/BlfStreamSource.cs) `BlfStreamSource`

- **REQ-SOURCES-BLF-LIMITS** — `BlfSource` and `BlfStreamSource` shall enforce all six limits of `SourcesLimits.Blf`
    (`blf.maxPreloadSize` default `256 MiB`, `blf.maxContainerSize` default `128 MiB`, `blf.containerCacheSize` default
    `32 MiB`, `blf.maxParallelDecompressions` default `8`, `blf.maxChannelNameLength` default `256`,
    `blf.maxReportedSkips` default `100,000`), reporting standard `CoreLimitPolicy.HitMessage` sentences, honoring `off`,
    validating every option through `LimitDefinition` with uniform explicit-over-live precedence, snapshotting
    `blf.maxPreloadSize` at open while sampling `blf.maxContainerSize`, `blf.containerCacheSize`,
    `blf.maxParallelDecompressions`, `blf.maxChannelNameLength`, and `blf.maxReportedSkips` live on subsequent
    decisions without invalidating already-indexed frames.
  - **Done when:** All six BLF limits pass ceiling, ceiling + 1, `off`, default, and out-of-range tests (including
    concurrent decompression bounded to `2` slots) across both `BlfSource` and `BlfStreamSource`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Blf/BlfSourceOptions.cs`](../../NetworkInspector.Sources/Blf/BlfSourceOptions.cs) `BlfSourceOptions`, [`NetworkInspector.Sources/SourcesLimits.cs`](../../NetworkInspector.Sources/SourcesLimits.cs) `SourcesLimits.Blf`
