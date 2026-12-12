<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Sources (Vector ASC)

**Purpose:** Read Vector ASCII (ASC) text capture files, byte spans, strings, and forward-only `Stream`s — parsing
headers, English and German dates, absolute and relative timestamps, and CAN, CAN Error, CAN FD, CAN XL, LIN, FlexRay,
and multi-line Ethernet/AFDX lines into canonical `Frame` values with compact indexing and bounded memory.
**Consumers:** Library developer (opens ASC files, memory buffers, strings, or streams for sequential and concurrent
random-access reading) · Operator (controls preload, line-length, and multi-line Ethernet text limits).
**Not for:** Writing ASC files (covered by `NetworkInspector.Exporters`), protocol payload dissection beyond link-layer
framing (covered by `NetworkInspector.Protocols`), or live bus capture.

### Header, dates, timestamps, and line parsing

- **REQ-SOURCES-ASC-HEADER** — The ASC header parser shall split lines on LF (`\n`, stripping at most one preceding CR
    `\r`, accepting a final line without LF), strip an optional leading UTF-8 BOM (`0xEF 0xBB 0xBF`) at byte offset `0`,
    accept both space (`' '`) and tab (`'\t'`) separators in directives, parse `date`, `base hex|dec [timestamps
    absolute|relative]`, `[no] internal events logged`, `// version`, `// <time> previous log file:` (seeding initial
    running clock in `relative` mode only), comments (`;`, `//`), and `Begin Triggerblock [date]` (ending the header,
    or ending implicitly on the first line starting with `'0'..'9'` or `'-'`), decode English and German Vector date
    formats (`Die/Mit/Don/Fre/Sam/Son`, `Mär/Mrz/Mai/Okt/Dez` in both UTF-8 and Latin-1, 12h AM/PM, 24h, ISO, dotted
    German, and slash numeric formats) in UTC or the caller-supplied `TimeZoneInfo` (honoring explicit ISO timezone offsets —
    `Z`/`z` or `±HH:MM` strictly after the time-of-day `:` separator, never misclassifying `YYYY-MM-DD` date hyphens as an
    offset so offset-less ISO dates with or without fractional seconds always apply `TimeZoneInfo` — over
    `TimeZoneInfo` without leaking `TimeZoneInfo.Local`, and defaulting headerless captures to `StartUnixNanos = 0`,
    `Base = 16`, `Timestamps = Absolute`), and report header-only EOF (`FrameReadErrorKind.MalformedHeader`,
    incrementing `ErrorCount` without `SkippedFrameCount`).
  - **Done when:** Parsing ASC files starting with UTF-8 BOM, tab-delimited `base dec\ttimestamps relative`, UTF-8 and
    Latin-1 German `"Mär"`/`"Mrz"` dates, US 12h AM/PM dates, offset-less ISO dates with fractional seconds (applying the
    caller's `TimeZoneInfo`) and explicit-offset ISO dates (independent of host local
    timezone), `previous log file:` seeds, and a header-only file yields exact `StartUnixNanos`, numeric base,
    timestamp mode, and header-only diagnostic.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Asc/Format/AscHeader.cs`](../../NetworkInspector.Sources/Asc/Format/AscHeader.cs) `AscHeader`, [`NetworkInspector.Sources/Asc/Format/AscDateParser.cs`](../../NetworkInspector.Sources/Asc/Format/AscDateParser.cs) `AscDateParser`

- **REQ-SOURCES-ASC-TIME** — The ASC timestamp engine shall parse signed fractional-second timestamps (`WholeSeconds`,
    `Nanoseconds ∈ 0..=999_999_999`, exact half-up rounding at the 10th fractional digit, negative borrow for fractional
    negatives, rejecting non-digits and overflow), fold timestamps across lines (`Absolute` replaces running clock;
    `Relative` adds every timestamped line — including non-frame statistics/events — with checked overflow), convert
    `(StartUnixNanos, offset)` to UTC `Timestamp` via exact `Int128` range-checked arithmetic, report unparseable or
    overflowing timestamps explicitly as `UnusableClock` (`FrameSkipped`) in both `AscSource` and `AscStreamSource`
    (never silently emitting a bogus `StartUnixNanos + 0` frame on relative overflow), and never grow an unbounded
    clock-override list on hostile files full of unparseable timestamps.
  - **Done when:** Positive, negative fractional, 10th-digit half-up rounding, relative-accumulating across non-frame
    lines, relative-overflowing, and hostile `1.2.3` unparseable timestamp lines parse identically across `AscSource`
    and `AscStreamSource` with exact nanosecond timestamps, `UnusableClock` skips on overflow, and bounded index memory
    on 10,000 hostile `1.2.3` lines.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Asc/Format/AscTimestamp.cs`](../../NetworkInspector.Sources/Asc/Format/AscTimestamp.cs) `AscTimestamp`

- **REQ-SOURCES-ASC-BUSES** — The ASC classifier and bus parsers shall accept both `' '` and `'\t'` separators after the
    timestamp and decode all seven bus families into canonical `Frame` payloads, registering interfaces as
    `"{Bus} {channel}"` with properties `asc.channel` and `asc.bus_type`:
    Classic CAN (`1..=65535`) → `16` B `LinkType.CanSocketcan` (strict 11/29-bit ID bounds without silent masking, EFF
    `x`/`X`, RTR `r`, symbolic `ID = ...`, `len8_dlc` for DLC `9..=15`, rejecting short/corrupt data tokens);
    CAN Error / Overload (`ErrorFrame`, `OverloadFrame`) → `16` B SocketCAN error frame (`0x20000000` BE);
    CAN FD (`1..=65535`, new + v8.0 layouts + `CANFD <ch> <dir> ErrorFrame`) → `8 + len` B `LinkType.CanSocketcan`
    (strict ID bounds, rejecting corrupt/short data tokens);
    CAN XL (`XLFF`/`CBFF`/`CEFF`/`FBFF`/`FEFF`, ignoring file base, `Rx`/`Tx` only) → `LinkType.CanSocketcan` (`12 +
    len` B XL, `8 + len` B FD, `16` B classic);
    LIN (`Li` = 1, `L2..=L255`, rejecting `L1`, full-token ID/checksum parsing, token-boundary `checksum`/`CSM`) →
    `8 + 4|8` B `LinkType.Lin` (DLT 212 + `LinProtectedId.Compute`);
    FlexRay (old V9 + new `RMSG` and 3-char `PDU` including pre-registration discovery, strict payload parsing rejecting
    invalid/short tokens rather than silently emitting 0-byte frames) → `7 + evenLen` B `LinkType.Flexray`
    (`FlexRayLinkTypeFrame`);
    and Ethernet & AFDX data (`ETH`/`AFDX` `1..=255`, `0..=9,018` B supporting standard `1,518` B, IEEE 802.1Q VLAN
    `1,522` B, QinQ, and jumbo frames bounded by `asc.maxEthernetRecordSize`, multi-line hex continuation terminated by
    blank-safe non-hex or next timestamped event, skipping `ETH STAT`/`ETH RxEr`/`AFDX STAT`/`AFDX BUS`) →
    `LinkType.Ethernet`.
  - **Done when:** Valid and malformed lines for all seven bus families (including tab-delimited CAN, out-of-range CAN
    IDs, FlexRay `PDU` and V9 payload byte verification, LIN trailing-garbage rejection, and multi-line Ethernet/AFDX
    continuations including `1,522` B 802.1Q VLAN and `9,018` B jumbo frames) yield exact binary frame payloads, channel
    registrations, and clean skips on malformed lines.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Asc/Format/AscLineClassifier.cs`](../../NetworkInspector.Sources/Asc/Format/AscLineClassifier.cs) `AscLineClassifier`, [`NetworkInspector.Sources/Asc/Format/AscCanParser.cs`](../../NetworkInspector.Sources/Asc/Format/AscCanParser.cs) `AscCanParser`, [`NetworkInspector.Sources/Asc/Format/AscCanErrorParser.cs`](../../NetworkInspector.Sources/Asc/Format/AscCanErrorParser.cs) `AscCanErrorParser`, [`NetworkInspector.Sources/Asc/Format/AscCanFdParser.cs`](../../NetworkInspector.Sources/Asc/Format/AscCanFdParser.cs) `AscCanFdParser`, [`NetworkInspector.Sources/Asc/Format/AscCanXlParser.cs`](../../NetworkInspector.Sources/Asc/Format/AscCanXlParser.cs) `AscCanXlParser`, [`NetworkInspector.Sources/Asc/Format/AscLinParser.cs`](../../NetworkInspector.Sources/Asc/Format/AscLinParser.cs) `AscLinParser`, [`NetworkInspector.Sources/Asc/Format/AscFlexRayParser.cs`](../../NetworkInspector.Sources/Asc/Format/AscFlexRayParser.cs) `AscFlexRayParser`, [`NetworkInspector.Sources/Asc/Format/AscEthernetParser.cs`](../../NetworkInspector.Sources/Asc/Format/AscEthernetParser.cs) `AscEthernetParser`

### File source, stream source, and limits

- **REQ-SOURCES-ASC-FILE** — The sources library shall provide `AscSource` (file, byte-buffer, and string overloads,
    configured by `AscSourceOptions`) implementing `IFrameSource`, `IRandomAccessFrameSource`, and
    `IErrorTolerantFrameSource`: using full upfront scanning (required by variable-length text framing and cumulative
    relative clocks), selecting preloaded zero-copy bytes or disk-backed positional reads via `PreloadDecision`,
    indexing line offsets, relative clocks, and per-64-frame power-of-two disk read-window shifts in `AscFrameIndex`
    (`PackedLongSequence`, `< 1.8` B/frame), detecting EOF accurately via `lineOffset + readLen >= fileLen` (never
    falsely rejecting a final line or Ethernet packet without trailing `\n` whose byte length is an exact power of two
    `>= 64`), accelerating sequential forward/backward disk walks via a 4-way per-thread 64 KiB `AscReadAhead` window,
    replaying scan problems in exact file order at the affected frame index, supporting opt-in `FrameSlabAllocator` on
    sequential reads, and guarding files with `CaptureFileGuard`.
  - **Done when:** Preloaded and disk-backed ASC captures (including a file whose last line has exact length `64` B and
    `128` B with no trailing `\n`, plus multi-line Ethernet at EOF) produce bit-identical `NextFrame` == `FrameById` ==
    `FramesById` across concurrent threads, report `RecordBeyondWindow` at the exact offending frame index, and detect
    file modification via `CaptureFileGuard` on Unix.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Asc/AscSource.cs`](../../NetworkInspector.Sources/Asc/AscSource.cs) `AscSource`, [`NetworkInspector.Sources/Asc/AscFrameIndex.cs`](../../NetworkInspector.Sources/Asc/AscFrameIndex.cs) `AscFrameIndex`, [`NetworkInspector.Sources/Asc/AscReadAhead.cs`](../../NetworkInspector.Sources/Asc/AscReadAhead.cs) `AscReadAhead`

- **REQ-SOURCES-ASC-STREAM** — The sources library shall provide forward-only `AscStreamSource` over any readable
    `Stream` (using 4 MiB `AscChunkLineReader` chunks with bounded carry buffer, `EstimatedFrameCount == null`, honoring
    `options.UiName`, deferring header parsing to the first `NextFrame`, supporting single-line Ethernet pushback and
    cancellation-resumable multi-line continuations, and advancing `FrameId` only after frame creation succeeds so
    emitted `FrameId`s stay dense and compatible with disk-spilling `CachedFrameSource`).
  - **Done when:** Streaming ASC captures (including multi-line Ethernet resumed after `OperationCanceledException`,
    headerless first data lines, custom `options.UiName`, and malformed lines) from non-seekable streams achieves exact
    frame parity with `AscSource` and strictly dense `0, 1, 2, ...` `FrameId`s.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Asc/AscStreamSource.cs`](../../NetworkInspector.Sources/Asc/AscStreamSource.cs) `AscStreamSource`, [`NetworkInspector.Sources/Asc/AscChunkLineReader.cs`](../../NetworkInspector.Sources/Asc/AscChunkLineReader.cs) `AscChunkLineReader`

- **REQ-SOURCES-ASC-LIMITS** — `AscSource` and `AscStreamSource` shall enforce all four limits of `SourcesLimits.Asc`
    (`asc.maxPreloadSize` default `256 MiB`, `asc.maxLineLength` default `64 KiB` range `8 KiB`–`64 MiB` or `off`,
    `asc.maxEthernetRecordSize` default `32 KiB` range `8 KiB`–`16 MiB` or `off`, and `asc.maxReportedSkips` default
    `100,000` range `1`–`2,147,483,647` or `off`), reporting standard `CoreLimitPolicy.HitMessage` sentences, skipping
    over-long lines and over-long Ethernet continuation records cleanly without unbounded heap growth, emitting one
    summary event at `asc.maxReportedSkips + 1` while still counting later skips and always delivering scan-ending
    errors (matching PCAPNG and BLF), snapshotting `asc.maxPreloadSize` at open and
    `asc.maxLineLength`/`asc.maxEthernetRecordSize`/`asc.maxReportedSkips` for `AscSource` open-time scanning (while
    `AscStreamSource` reads them live per record), and honoring uniform explicit-over-live option precedence.
  - **Done when:** `asc.maxPreloadSize`, `asc.maxLineLength`, `asc.maxEthernetRecordSize`, and `asc.maxReportedSkips`
    pass ceiling, ceiling + 1 (clean skip with hit sentence, summary-at-N+1 cap on malformed-line floods, and no OOM on
    a multi-megabyte newline-free stream), `off`, default, and out-of-range tests across both `AscSource` and
    `AscStreamSource`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources/Asc/AscSourceOptions.cs`](../../NetworkInspector.Sources/Asc/AscSourceOptions.cs) `AscSourceOptions`, [`NetworkInspector.Sources/SourcesLimits.cs`](../../NetworkInspector.Sources/SourcesLimits.cs) `SourcesLimits.Asc`
