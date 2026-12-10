<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Sources (PCAP and PCAPNG)

**Purpose:** Read PCAPNG (multi-section, mixed-endianness, multi-interface) and Legacy PCAP (microsecond and nanosecond)
captures from files, byte spans, and forward-only `Stream`s with compact indexing, concurrent random access, strict
trust-boundary limits, and full metadata preservation.
**Consumers:** Library developer (opens PCAP/PCAPNG files or streams, reads sequential and random-access frames, and
inspects interface metadata) · Data reader (relies on lossless DLT passthrough, exact UTC nanosecond timestamps, and
interface properties round-tripping to exporters) · Operator (controls preload, block/record size, interface count, and
skip-report limits).
**Not for:** Writing PCAP/PCAPNG files (covered by `NetworkInspector.Exporters`), live OS capture (covered by
[live](live.md)), or packet dissection (covered by `NetworkInspector.Protocols`).

### Format detection, PCAPNG framing, and Legacy PCAP

- **REQ-SOURCES-PCAPNG-DETECT** — The PCAP/PCAPNG reader shall detect PCAPNG (`0x0A0D0D0A` with LE `0x1A2B3C4D` or BE
    `0x4D3C2B1A` byte-order magic in bytes `8..12`) and all four Legacy PCAP magic numbers (`0xA1B2C3D4` LE µs,
    `0xD4C3B2A1` BE µs, `0xA1B23C4D` LE ns, `0x4D3CB2A1` BE ns), refusing unrecognized magic numbers, empty files, or
    truncated initial headers (`< 12` B PCAPNG SHB, `< 28` B first SHB, `< 24` B legacy global header, or trailing
    length mismatch on the first SHB) loudly with `PcapException` or `FrameSkipped` diagnostics (never silently
    returning an empty stream with zero errors on 1–11 B or 12–23 B truncated inputs).
  - **Done when:** All six valid magic variants are accepted with exact format, byte order, and timestamp precision,
    while empty input, unknown magic, 6-byte truncated input, 16-byte truncated legacy header, and corrupted first SHB
    fail explicitly in both `PcapngSource` and `PcapngStreamSource` with zero silent empty completions.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Pcapng/Format/PcapFormatDetection.cs`](../../NetworkInspector.Sources/Pcapng/Format/PcapFormatDetection.cs) `PcapFormatDetection`, [`NetworkInspector.Sources/Pcapng/Format/PcapngBlockLayout.cs`](../../NetworkInspector.Sources/Pcapng/Format/PcapngBlockLayout.cs) `PcapngBlockLayout`

- **REQ-SOURCES-PCAPNG-BLOCKS** — The PCAPNG parser shall decode multi-section, mixed-endianness files up to `65,535`
    sections (`SHB` `0x0A0D0D0A`, `IDB` `0x00000001`, `EPB` `0x00000006`, `SPB` `0x00000003`, `OPB` `0x00000002`,
    silently stepping over non-packet/unknown blocks after verifying 4-byte aligned block framing and matching trailing
    `BlockTotalLength`): stopping scan with `FrameReadErrorKind.Other` past `65,535` sections, preserving up to `65,536`
    interfaces per section (reporting a 65,537th IDB with `Other` and skipping packets referencing it as
    `UnresolvedInterface`), inserting malformed/oversize IDB placeholders so subsequent interface indices never shift,
    handling `FrameInterfaceRegistry` `frames.maxInterfaces` refusals cleanly as `UnresolvedInterface` without throwing
    unhandled exceptions, checking EPB/OPB `CapturedLength` bounds against block body (`CorruptedBlock`), passing
    unknown `LINKTYPE_*` numbers through losslessly, treating `SnapLength == 0` as unlimited (`uint.MaxValue` for SPB
    clamping), translating `if_tsresol` (decimal `0..=19`, binary `0..=63`, default `10^6` µs) and signed 64-bit
    `if_tsoffset` via exact 128-bit saturating UTC nanosecond arithmetic, falling back `if_name` to `"Interface {n}"`
    when blank or invalid, sanitizing `if_description` (stripping or dropping control, `U+2028`, `U+2029`, and
    bidirectional characters so untrusted descriptions never cause `FrameInterfaceRegistry.Register` to throw
    `ArgumentException`), decoding `if_filter` strictly when filter-kind byte `0` equals `0` (ignoring binary BPF
    bytecode `!= 0`), and recording `if.raw_link_type`, `if.snap_length`, `if.os`, `if.hardware`, `if.filter`,
    `if.speed`, `if.txspeed`, `if.rxspeed`, `if.fcs_length`, `capture.hardware`, `capture.os`, and
    `capture.application`.
  - **Done when:** Parsing a two-section LE+BE PCAPNG with IDB options (including `if_tsresol` decimal/binary, negative
    `if_tsoffset`, binary `if_filter` code `1`, hostile `\0`/`\x1B`/bidi `if_description`, malformed IDB gap, unmapped
    DLT `999`, EPB/SPB/OPB, and NRB/ISB/Custom blocks) produces exact UTC nanosecond timestamps, preserved interface
    indices and properties, ignored binary `if_filter`, zero crashes on hostile `if_description`, and lossless DLT `999`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Pcapng/Format/PcapngPacketBlocks.cs`](../../NetworkInspector.Sources/Pcapng/Format/PcapngPacketBlocks.cs) `PcapngPacketBlocks`, [`NetworkInspector.Sources/Pcapng/Format/PcapOptionIterator.cs`](../../NetworkInspector.Sources/Pcapng/Format/PcapOptionIterator.cs) `PcapOptionIterator`, [`NetworkInspector.Sources/Pcapng/Format/PcapInterfaceProperties.cs`](../../NetworkInspector.Sources/Pcapng/Format/PcapInterfaceProperties.cs) `PcapInterfaceProperties`, [`NetworkInspector.Sources/Pcapng/PcapInterfaceTable.cs`](../../NetworkInspector.Sources/Pcapng/PcapInterfaceTable.cs) `PcapInterfaceTable`

- **REQ-SOURCES-PCAPNG-LEGACY** — The Legacy PCAP parser shall read the 24-byte global header (registering one
    `"Default Interface"` with `if.raw_link_type` = low 16 bits of `Network`, open `LinkType` passthrough, and
    `if.snap_length` = `DeclaredSnapLength` or `262,144` when `0`) and unpadded 16-byte packet headers (`ts_sec`,
    `ts_frac`, `incl_len`, `orig_len`) + `incl_len` payload bytes, computing exact UTC nanosecond timestamps for
    microsecond and nanosecond magics, rejecting records exceeding `min(pcap.maxRecordSize,
    pcap.maxRecordSizeWithoutSnapLength)` (when `DeclaredSnapLength == 0`) with `FrameReadErrorKind.Other` and
    `CoreLimitPolicy.HitMessage` or exceeding `DeclaredSnapLength` with `FrameReadErrorKind.MalformedHeader`, stepping
    cleanly over rejected records whose bytes exist in the capture, and reporting truncated record headers or payloads
    as `FrameReadErrorKind.TruncatedStream`.
  - **Done when:** Reading LE/BE microsecond and nanosecond Legacy PCAP captures (including `SnapLength == 0`, oversize
    record stepped over in `Tolerant` mode, record exceeding `DeclaredSnapLength`, and trailing truncated record)
    produces exact timestamps, payloads, `"Default Interface"` properties, and error kinds.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Pcapng/Format/LegacyPcapInfo.cs`](../../NetworkInspector.Sources/Pcapng/Format/LegacyPcapInfo.cs) `LegacyPcapInfo`, [`NetworkInspector.Sources/Pcapng/IncrementalScanner.cs`](../../NetworkInspector.Sources/Pcapng/IncrementalScanner.cs) `IncrementalScanner`

### File source, stream source, and limits

- **REQ-SOURCES-PCAPNG-FILE** — The sources library shall provide `PcapngSource` (file and in-memory overloads,
    configured by `PcapngSourceOptions`) implementing `IFrameSource`, `IRandomAccessFrameSource`, and
    `IErrorTolerantFrameSource`: rejecting 0-byte files with `PcapException` before any OS mapping attempt, selecting
    zero-copy preloaded bytes or read-only memory-mapped file access via `PreloadDecision` and `MmapPool`, supporting
    `ScanMode.Full` (upfront index + `EstimatedFrameCount`, checking file unchanged before returning) and
    `ScanMode.Lazy` (header-only open, incremental indexing, checking file unchanged on preloaded lazy open as well),
    indexing accepted block offsets in `PackedLongSequence` (`< 1.75` B/frame IMIX), serving lock-free concurrent
    `FrameById` and 64-ID batched `FramesById` (checking disposal and cancellation before the loop even on empty spans,
    rejecting invalid `FrameId`, prefetching blocks up to 4 KiB via `CachePrefetch`, failing closed on modified bytes or
    `CaptureFileGuard`), replaying scan skips in exact file order so `Full`, `Lazy`, and `Stream` stop at the exact same
    frame in `Strict` mode (including oversize first SHB and oversize non-packet blocks), supporting opt-in
    `FrameSlabAllocator` on sequential mapped reads, registering known interfaces before publishing the registry in
    `Start()`, and supporting safe disposal from `FrameSkipped` callbacks without deadlock or spurious
    `SourceFileChanged` errors.
  - **Done when:** Opening PCAP and PCAPNG files in preloaded/mapped and `Full`/`Lazy` modes yields bit-identical
    `NextFrame` == `FrameById` == `FramesById` across concurrent threads, `Strict` mode stops identically on an oversize
    first SHB and oversize non-packet block across `Full`/`Lazy`/`Stream`, empty-span `FramesById` honors disposal and
    cancellation, and disposal inside `FrameSkipped` exits cleanly.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Pcapng/PcapngSource.cs`](../../NetworkInspector.Sources/Pcapng/PcapngSource.cs) `PcapngSource`, [`NetworkInspector.Sources/Pcapng/FrameIndex.cs`](../../NetworkInspector.Sources/Pcapng/FrameIndex.cs) `FrameIndex`, [`NetworkInspector.Sources/Pcapng/DataBackend.cs`](../../NetworkInspector.Sources/Pcapng/DataBackend.cs) `DataBackend`, [`NetworkInspector.Sources/Pcapng/MmapPool.cs`](../../NetworkInspector.Sources/Pcapng/MmapPool.cs) `MmapPool`

- **REQ-SOURCES-PCAPNG-STREAM** — The sources library shall provide forward-only `PcapngStreamSource` over any readable
    `Stream` (wrapping unbuffered streams in a 64 KiB `BufferedStream`, reporting `EstimatedFrameCount == null`),
    growing its block buffer incrementally on demand only as bytes actually arrive (never pre-allocating declared block
    lengths from untrusted headers), stepping over oversize PCAPNG blocks and legacy records in bounded chunks while
    polling `CancellationToken`, continuing past unresolved interfaces in `Tolerant` mode on both PCAPNG and Legacy PCAP
    streams, supporting opt-in `FrameSlabAllocator`, and producing `Frame` values and `FrameReadErrorKind` diagnostics
    consistent with `PcapngSource`.
  - **Done when:** Streaming PCAPNG (multi-section LE/BE, oversize SHB/IDB/EPB, corrupt blocks, truncated tail) and
    Legacy PCAP (including unresolved interface in `Tolerant` mode and truncated oversize record reporting
    `TruncatedStream`) from non-seekable streams produces identical accepted frames to `PcapngSource`, zero
    pre-allocation on a truncated 4 GiB header, and responsive cancellation during oversize stepping.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Pcapng/PcapngStreamSource.cs`](../../NetworkInspector.Sources/Pcapng/PcapngStreamSource.cs) `PcapngStreamSource`

- **REQ-SOURCES-PCAPNG-LIMITS** — `PcapngSource` and `PcapngStreamSource` shall enforce all six limits of
    `SourcesLimits.Pcapng` (`pcapng.maxPreloadSize` default `256 MiB`, `pcapng.maxBlockSize` default `134,348,832` B,
    `pcap.maxRecordSize` default `134,348,832` B, `pcap.maxRecordSizeWithoutSnapLength` default `262,144` B,
    `pcapng.maxInterfaces` default `1,048,576`, `pcapng.maxReportedSkips` default `100,000`): reporting standard
    `CoreLimitPolicy.HitMessage` sentences naming key, measured value, limit, and change hint, ending scan/stream on
    `pcapng.maxInterfaces + 1`, emitting one summary event at `pcapng.maxReportedSkips + 1` while still counting later
    skips and always delivering scan-ending errors, honoring `off` up to format ceilings, and never failing already-indexed
    `FrameById` or `Full`-scan sequential re-reads if a bound live limit is lowered later.
  - **Done when:** Every one of the six limits passes ceiling, ceiling + 1, `off`, default, and out-of-range tests, and
    lowering a bound live `pcapng.maxBlockSize` after indexing a larger frame still allows `FrameById` to return the
    already-indexed frame while newly scanned blocks honor the lowered ceiling.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Pcapng/PcapngReadLimits.cs`](../../NetworkInspector.Sources/Pcapng/PcapngReadLimits.cs) `PcapngReadLimits`, [`NetworkInspector.Sources/Pcapng/PcapngSourceOptions.cs`](../../NetworkInspector.Sources/Pcapng/PcapngSourceOptions.cs) `PcapngSourceOptions`
