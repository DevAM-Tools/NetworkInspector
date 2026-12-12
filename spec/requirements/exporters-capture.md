<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Exporters (capture frame formats: PCAPNG, BLF, ASC)

**Purpose:** Specify the three raw frame capture exporters (`PcapngExporter`, `BlfExporter`, `AscExporter`) that write
captured `Frame` sequences into standard network and automotive capture files with full bus-field round-trip fidelity,
strict frame validation, and deterministic valid empty outputs.
**Consumers:** Library developer (converts or records captures into Wireshark-compatible PCAPNG or Vector-compatible BLF
and ASC files over `IExportTarget`, `Stream`, or file paths) · Data reader (reopens exported captures in
`NetworkInspector.Sources`, Wireshark, or Vector CANoe with lossless bus metadata, channels, options, and timestamps).
**Not for:** Reading capture files (covered by [sources-pcapng](sources-pcapng.md), [sources-blf](sources-blf.md), and
[sources-asc](sources-asc.md)) or exporting parsed packet field trees (covered by [exporters-text](exporters-text.md) and
[exporters-columnar](exporters-columnar.md)).

## User stories

- As a library developer, I export Ethernet, CAN, CAN FD, CAN XL, LIN, FlexRay, and custom link-type frames into
  standard PCAPNG files preserving interface properties, comments, and high-resolution timestamps without silently
  truncating frames by default. → REQ-EXPORTERS-PCAPNG-BLOCKS
- As an automotive engineer, I export CAN, CAN FD, CAN XL, CAN error, LIN (data, error, sleep, wakeup), FlexRay, and
  Ethernet frames into both Vector BLF and Vector ASC with identical validation, channel rules, timezone control, and
  monotonic-timestamp advisories. → REQ-EXPORTERS-BLF-FORMAT, REQ-EXPORTERS-ASC-FORMAT, REQ-EXPORTERS-VECTOR-BUS

### Capture format specifications

- **REQ-EXPORTERS-PCAPNG-BLOCKS** — `PcapngExporter` shall write little-endian PCAPNG 1.0 streams over `IExportTarget`
    ([exporters reference § PCAPNG](../../docs/reference/exporters.md#pcapng)):
    (a) **SHB (Section Header Block):** written once at export start (and on `OnFinish()` for an empty 0-frame export,
    producing a valid empty PCAPNG file) with optional `shb_hardware`, `shb_os`, `shb_userappl` options inherited from
    frame interface properties when not set on the builder; explicit builder SHB options exceeding `65,535` UTF-8 bytes
    are rejected at build time, while oversized inherited `capture.*` interface properties (`> 65,535` UTF-8 bytes) are
    omitted with one advisory `ItemSkipped` event instead of crashing export start;
    (b) **IDB (Interface Description Block):** emitted lazily once per distinct `(InterfaceId, LinkType)` pair, writing
    any `ushort` link type (including values outside `LinkType` enum members), validating link types `> 65,535` and
    caching invalid `(InterfaceId, LinkType)` pairs so subsequent frames skip immediately without retrying IDB creation,
    writing `if_name`, `if_description`, `if_tsresol`, and `if.*` interface properties (omitting invalid/negative or
    `> 65,535`-byte options with one advisory `ItemSkipped` per interface), and writing IDB `snaplen = 0` when
    `export.pcapngSnapLength` is `Off` or the configured byte cap when bounded (default `128 MiB` = `134,217,728` B);
    (c) **Timestamp resolution:** `WithTimestampResolution(byte exponent)` accepts decimal exponents `0..=9` (default
    `9` = nanoseconds; rejecting `> 9` or bit-7 values with `ArgumentOutOfRangeException` so 64-bit ticks stay
    overflow-free across the full `Timestamp` range through year 2262), clamping pre-1970 negative timestamps to `0`
    with one advisory per export;
    (d) **EPB (Enhanced Packet Block):** writes exact `orig_len`, `captured_len` (bounded by effective snap length if
    set, raising one advisory per export on first truncation), and 32-bit zero-padded packet payload, rejecting frames
    whose total EPB block length (`32 + paddedPayload`) would exceed `2,147,483,644` bytes (`int.MaxValue - 3`, max
    payload `2,147,483,612` B).
  - **Done when:** Exported PCAPNG files round-trip cleanly through `PcapngSource` across empty exports, multi-interface
    captures, all `if.*` options, custom `ushort` link types, `snaplen = Off` vs `128 MiB` default vs bounded snap
    length, oversized inherited SHB/IDB/EPB option advisories, cached invalid link types, and resolution exponents
    `0..=9` (with `10` and bit-7 values rejected).
  - **State:** active · **Met:** ✅
  - **Built in:** [`PcapngExporter.cs`](../../NetworkInspector.Exporters/Pcapng/PcapngExporter.cs), [`PcapngWriter.cs`](../../NetworkInspector.Exporters/Pcapng/PcapngWriter.cs)
  - **Proof:** test

- **REQ-EXPORTERS-BLF-FORMAT** — `BlfExporter` shall write Vector BLF (`LOGG`) binary logs over `IExportTarget`
    ([exporters reference § BLF](../../docs/reference/exporters.md#blf)):
    (a) **File header (144 bytes):** writes `LOGG` magic, header size `144`, API version, measurement `start_date` and
    `measurement_end` (`SYSTEMTIME` millisecond civil time in configurable `WithTimestampTimeZone` defaulting to
    `TimeZoneInfo.Utc`, with anchor floored to whole milliseconds from the first valid written frame, or Unix epoch
    `1970-01-01T00:00:00.000Z` in the configured timezone for an empty 0-frame export — deterministic without wall
    clock), `object_count` tracked in a `ulong` counter checked against `uint.MaxValue` (reporting `SerializationError`
    if exceeded, never wrapping signed `int`), uncompressed/compressed sizes, and valid empty output (`object_count = 0`,
    no containers) on `OnFinish()` with zero frames; on a seekable stream patches header counts/sizes/`measurement_end`
    at finish, while remaining functional on forward-only non-seekable streams;
    (b) **Containers and compression:** accumulates `LOBJ` records (64-bit nanosecond relative timestamps,
    `objectFlags = 2`) into `LOG_CONTAINER` batches bounded by `export.blfMaxContainerSize` (`64 KiB..=64 MiB`, default
    `10 MiB`), compressing via zlib (`BlfCompressionLevel`: `Uncompressed`, `Fastest`, `Default`, `Smallest`) through
    `BatchWriterPipeline<BlfContainer>` (`Background` / `Synchronous`), returning every rented `ArrayPool<byte>`
    compression buffer on constructor, flush, or I/O failures without leaking memory;
    (c) **Channel naming (`AppText`):** emits one `AppText` channel-name object per non-default interface `UiName` for
    channels `1..=255`, marking the channel as named only **after** the write succeeds and raising one advisory
    `UnsupportedType` event per interface when a channel or name (empty, contains `;` or NUL, or channel outside
    `1..=255`) cannot be encoded.
  - **Done when:** Exported BLF files round-trip cleanly through `BlfSource` across empty exports, seekable and
    forward-only streams, all compression levels, `Background` and `Synchronous` modes, custom UTC/offset timezones,
    `AppText` channel names and advisories, and failing-stream buffer release tests.
  - **State:** active · **Met:** ✅
  - **Built in:** [`BlfExporter.cs`](../../NetworkInspector.Exporters/Blf/BlfExporter.cs), [`BlfWriter.cs`](../../NetworkInspector.Exporters/Blf/BlfWriter.cs), [`BlfObjectPayloads.cs`](../../NetworkInspector.Exporters/Blf/BlfObjectPayloads.cs)
  - **Proof:** test

- **REQ-EXPORTERS-ASC-FORMAT** — `AscExporter` shall write Vector ASC ASCII bus logs over `IExportTarget`
    ([exporters reference § ASC](../../docs/reference/exporters.md#asc)):
    (a) **Header and trigger block:** writes `date <ddd MMM dd hh:mm:ss.fff tt yyyy>` formatted in configurable
    `WithTimestampTimeZone` (defaulting to `TimeZoneInfo.Utc`, matching `BlfExporter`; using Unix epoch
    `1970-01-01T00:00:00.000Z` in the configured timezone for an empty 0-frame export — deterministic without wall
    clock), `base hex timestamps absolute`, `no internal events logged`, `Begin Triggerblock <date>`, and
    `End TriggerBlock` at finish — producing a valid empty ASC file on `OnFinish()` with zero frames;
    (b) **Exact integer timestamps:** `WithTimestampDecimals(6..=9)` (default `6`) formats relative timestamps using
    exact integer rounding with carry into seconds (zero floating-point drift);
    (c) **Buffered write integrity:** buffers formatted lines before writing to the target stream; if a buffer flush
    fails with an `IOException`, latches the failure immediately and reports it accurately without silently counting
    lost buffered frames as written.
  - **Done when:** Exported ASC files round-trip cleanly through `AscSource` across empty exports, decimal precisions
    `6..=9` (including carry across `.9999995` -> next second), custom timezones, and failing-stream flush-error
    accounting.
  - **State:** active · **Met:** ✅
  - **Built in:** [`AscExporter.cs`](../../NetworkInspector.Exporters/Asc/AscExporter.cs), [`AscWriter.cs`](../../NetworkInspector.Exporters/Asc/AscWriter.cs)
  - **Proof:** test

- **REQ-EXPORTERS-VECTOR-BUS** — `BlfExporter` and `AscExporter` shall enforce identical bus-frame encoding, channel
    resolution, timestamp-anchor, and validation semantics across every supported automotive/network bus
    ([exporters reference § Vector bus parity](../../docs/reference/exporters.md#vector-bus-parity)):
    (a) **Supported buses & strict bounds:** Classic CAN (`dataLen <= 8`, preserving `len8_dlc` `9..=15`, RTR flag,
    extended 29-bit ID), CAN FD (`dataLen <= 64`, BRS/ESI flags), CAN XL (`1 <= dataLen <= 2048`, SDT/AF/VCID),
    Ethernet (`14..=65,535` B in BLF; `0..=9,018` B in ASC matching `AscSource`), LIN (`dlc <= 8`, `LinProtectedId`
    6-bit ID recovery, unified **`enhanced`** default when DLT_LIN checksum bits are `0`/unspecified), and FlexRay
    (`FlexRayLinkTypeFrame`, reporting distinct reasons for header `< 7` B, `type_index != 0x01`, and truncated
    payload); frames violating bus length bounds (`CAN > 8`, `CAN FD > 64`, `LIN > 8`, `CAN XL == 0 || > 2048`) are
    skipped with `ExportErrorKind.MalformedData` naming the limit (never silently clamped or written with invalid DLC);
    (b) **CAN error & LIN event/error frames:** CAN error frames (`SocketCanErr` `0x20000000`) are written as
    `CAN_ERROR` (Type 2) in BLF and `ErrorFrame` in ASC; LIN sleep/wakeup/error frames (`linMsgType` bits 3..2 or non-zero
    `linErrors` byte 7) are written using their respective BLF/ASC error/event representations (or explicitly skipped
    with `UnsupportedType` if an event subtype has no format syntax) and are **never** silently written as normal data
    frames;
    (c) **Channel resolution:** resolves channel once per interface from `blf.channel` -> `asc.channel` -> trailing
    numeric suffix `>= 1` in interface name -> default channel `1`; an interface carrying an invalid or out-of-range
    channel property skips its frames with `ExportErrorKind.SerializationError` in **both** BLF and ASC (no silent
    fallback to channel 1 in ASC); BLF 8-bit channel object types (`CAN_FD_MESSAGE_64` Type 101, `CAN_XL` Type 139)
    reject channels `> 255` with `SerializationError` instead of truncating modulo 256; and
    (d) **Timestamp anchor & early-frame clamp:** the time-zero anchor is fixed strictly from the **first valid frame
    actually written** (never from a skipped first frame) in both BLF and ASC; any subsequent frame earlier than the
    anchor clamps its relative timestamp to `0` and raises exactly **one** advisory `ItemSkipped` event per export in
    **both** BLF and ASC.
  - **Done when:** Parity tests feed identical valid, malformed, error/event, out-of-order, and invalid-channel bus
    frames to both `BlfExporter` and `AscExporter`, asserting identical verdicts on shared bus bounds and documented
    format-specific Ethernet/LIN rules per [exporters reference § Vector bus parity](../../docs/reference/exporters.md#vector-bus-parity),
    lossless round-trip through `BlfSource` and `AscSource`, zero silent DLC/channel/error-frame corruption, and
    identical anchor/advisory behavior.
  - **State:** active · **Met:** ✅
  - **Built in:** [`BlfExporter.cs`](../../NetworkInspector.Exporters/Blf/BlfExporter.cs), [`BlfObjectPayloads.cs`](../../NetworkInspector.Exporters/Blf/BlfObjectPayloads.cs), [`AscExporter.cs`](../../NetworkInspector.Exporters/Asc/AscExporter.cs), [`AscWriter.cs`](../../NetworkInspector.Exporters/Asc/AscWriter.cs)
  - **Proof:** test
