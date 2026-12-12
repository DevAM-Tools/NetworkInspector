<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Exporters reference

Exact wire, schema, lifecycle, error, content-shape, and trust-boundary limit contracts for `NetworkInspector.Exporters`
and `NetworkInspector.Exporters.DuckDb`.

## Uniform exporter contract

All nine exporters follow one push-based lifecycle (`Created -> Started -> Finished`) driven sequentially from a single
caller thread:

| Concern | Rule |
|---|---|
| Construction | Nested sealed fluent `Builder` (`CreateBuilder()`); missing output throws `InvalidOperationException`, invalid options throw `ArgumentException`/`ArgumentOutOfRangeException` at `Build()`. |
| Common builder options | `WithUiName` (non-null/non-whitespace), `WithDescription(string?)`, `WithCancellationToken`, `WithTargetPacketCount` / `WithTargetFrameCount` (`0..ArrayIndexIdRange.MaxCount`, `0` = unlimited), `WithLimits(ExporterLimits)`. |
| Output opening | Lazy on the first accepted item or during `OnFinish()`. Packet-0 `StackMismatch` and target-count checks run **before** opening output. |
| Empty export (`0` items) | `OnFinish()` **always** creates a valid empty output when `WrittenCount == 0` and no fatal error (including packet-0 `StackMismatch`) or pre-open cancellation occurred. An all-skipped `Tolerant` run has no fatal error and does create a valid empty output. |
| Finish & Dispose | `OnFinish()` is idempotent; `Dispose()` delegates to `OnFinish()`. Cleanup runs every release step via `ExporterFinish.Run` (reporting logical finish failures via `ItemSkipped` + `ErrorCount` + fatal latch, and throwing `AggregateException` only on release failures). Post-finish `OnPacket`/`OnFrame` returns `false`. |
| Counters | Saturating `int` counts (`WrittenCount`, `SkippedCount`, `ErrorCount`) matching `NetworkInspector.Core`, and `long EstimatedOutputBytes`. |

## Error model

- Runtime errors never propagate out of `OnPacket`/`OnFrame` and use `ExportErrorKind`: `UnsupportedType`,
  `MalformedData`, `SerializationError`, `CompressionFallback`, `IoError`, `Other`, `StackMismatch`.
- `ErrorToleranceMode.Tolerant` (default): skippable item errors increment `ErrorCount` and `SkippedCount`, invoke
  `ItemSkipped`, and return `true`; non-fatal advisories invoke `ItemSkipped` once per scope without incrementing
  `ErrorCount` or `SkippedCount`; fatal errors (`Start`, `Finish`, `StackMismatch`) latch `_HasError`, increment
  `ErrorCount`, invoke `ItemSkipped`, and return `false`.
- `ErrorToleranceMode.Strict`: the first triggering item or fatal error latches `_HasError`, increments `ErrorCount`
  (and `SkippedCount` for an item error), invokes `ItemSkipped` **once** for that triggering error, and returns `false`.
  Non-fatal advisories do not abort `Strict`.
- `ItemIndex` is always the 0-based offered input index (`_InputIndex`) across all nine exporters, including finish
  errors.
- Untrusted text echoed in errors is capped at 32 Unicode scalar values (`…` when longer), replacing `Cc`, `U+2028`,
  `U+2029`, and bidirectional controls (`U+202A`–`U+202E`, `U+2066`–`U+2069`) with `U+FFFD`.

## Exporters limit catalog

`ExporterLimits.All` declares six trust-boundary limits with `explicit > bound live Limit > catalog default`
precedence and distinct `LimitValue.Off` handling (never `0 = off`):

| Key | Default | Inclusive range | `AllowOff` | Unit | Purpose |
|---|---|---|---|---|---|
| `export.maxBatchPackets` | `50,000` | `1` – `2,147,483,647` | `true` | `Count` | Flush threshold by packet count per batch/block/row group |
| `export.maxBatchSize` | `16 MiB` | `1 B` – `1 GiB` | `true` | `Bytes` | Flush threshold by estimated/serialized batch size |
| `export.maxNestingDepth` | `16` | `1` – `1,024` | `true` | `Count` | Maximum iterative field-tree nesting depth across all 5 hierarchy exporters (`PBF Standard`, `JSON`, `Text`, `CSV`, `Columnar`) |
| `export.maxTextLength` | `256` | `1` – `16,777,216` | `true` | `Count` | Maximum value/custom-text character length in `TextExporter` |
| `export.blfMaxContainerSize` | `10 MiB` | `64 KiB` – `64 MiB` | `false` | `Bytes` | Uncompressed BLF `LOG_CONTAINER` flush ceiling |
| `export.pcapngSnapLength` | `128 MiB` (`134,217,728` B) | `1 B` – `2,147,483,612 B` | `true` | `Bytes` | PCAPNG IDB/EPB capture truncation cap (aligned with `pcapng.maxBlockSize`; `off` writes IDB `snaplen = 0`) |

All seven user-readable `LimitTexts` fields include concrete numeric examples (smaller and larger than the default) and
pass `LimitCatalog.Check` with zero problems. When `export.maxNestingDepth` is hit, every hierarchy exporter emits
`ExportErrorKind.MalformedData` with `HitMessage` (`export.maxNestingDepth`), truncating deeper subtrees in `Tolerant`
mode (once per block in PBF Standard, once per packet in JSON/Text/CSV/Columnar) and dropping the affected block/packet
and aborting in `Strict` mode.

## Content shapes and parse demand

`ExportContent` configures all six packet exporters (`Text`, `CSV`, `JSON`, `PBF`, `Parquet`, `DuckDB`):

- `Shape`: `ExportShape.Hierarchy` (default, demands `FieldTree`), `AllFields` (demands tree-free observer), or
  `SelectedFields` (demands tree-free observer with resolved `FieldSelection`).
- `Info` (default `true`), `FrameBytes` (default `false`), `Buffers` (default `false`), `CustomRepresentation`
  (default `true`), `CustomText` (default `true`).
- `Occurrences`: `All` (default, `0, 1, …`), `First` (occurrence `0` only), `Last` (last occurrence rewritten as `0`).
- Presence rule: `CustomRepresentation` and `CustomText` are written only when explicitly set by a dissector; absent is
  distinct from present empty string `""`, and default formatted text is never written into custom-text slots.
- Display-line rebuild rule: `CustomText` if present; else UI name for `FieldType.None`; else `UiName: repr_or_value`.
- `RowFieldStage.EndPacket` settles `CustomRepresentation`, `CustomText`, and deferred `FieldType.String` values
  eagerly; `AddValue` rejects calls outside `StageState.Open`.
- `ExportInfo` rows (`key`, `value`): `shape` (`hierarchy` | `all_fields` | `selected_fields`), `fields` (semicolon-joined
  selected names, `SelectedFields` only), `occurrences` (semicolon-joined per-field occurrence modes, `SelectedFields` only),
  `layout_version` (`"1"`).

## PCAPNG

- Empty export: valid SHB block only.
- SHB options: explicit builder options `> 65,535` UTF-8 B throw at `Build()`; oversized inherited `capture.*`
  properties are omitted with one advisory event.
- IDB: lazy per `(InterfaceId, LinkType)`, caches invalid link types (`> 65,535`), writes `snaplen = 0` when
  `export.pcapngSnapLength` is `Off` or the configured cap (default `128 MiB`), omits invalid/`> 65,535` B `if.*`
  options with one advisory per interface.
- Timestamp resolution: decimal exponent `0..=9` (default `9` = nanoseconds; valid through year 2262); pre-1970
  timestamps clamp to `0` with one advisory.
- EPB: `orig_len`, `captured_len`, 32-bit zero padding (per-packet EPB options such as `epb_flags` are not emitted;
  if options are written, total block length stays `<= 2,147,483,644` B, `payload <= 2,147,483,612` B), one advisory on
  first snap truncation.

## BLF

- Empty export: valid 144-byte `LOGG` header with `object_count = 0`, no containers, and `start_date`/`measurement_end`
  set to Unix epoch `1970-01-01T00:00:00.000Z` in `WithTimestampTimeZone` (default `TimeZoneInfo.Utc`).
- Header: `start_date` floored to whole ms from the first valid written frame; `object_count` tracked in `ulong`
  checked against `uint.MaxValue` (`SerializationError` on overflow); seekable streams patch counts/sizes/`measurement_end`
  at finish; forward-only streams stay valid.
- Containers: `LOG_CONTAINER` bounded by `export.blfMaxContainerSize`, compressed with zlib (`Uncompressed`, `Fastest`,
  `Default`, `Smallest`), leak-free `ArrayPool` buffer return on errors.
- `AppText` channel names: channels `1..=255`, marked named only after write succeeds, advisory on unencodable name or
  channel.

## ASC

- Empty export: valid ASC header (`date` at Unix epoch `1970-01-01T00:00:00.000Z` in `WithTimestampTimeZone` defaulting
  to `TimeZoneInfo.Utc`, `base hex timestamps absolute`, `no internal events logged`) plus `Begin Triggerblock` /
  `End TriggerBlock`.
- Timestamps: `WithTimestampDecimals(6..=9)` (default `6`) using exact integer rounding with carry into seconds.
- Flush failure latches error immediately without counting lost buffered frames as written.

## Vector bus parity

Shared strictly by `BlfExporter` and `AscExporter`:

- Bounds: Classic CAN `<= 8` (`len8_dlc` `9..=15`, RTR), CAN FD `<= 64` (BRS/ESI), CAN XL `1..=2,048` (SDT/AF/VCID),
  LIN `<= 8` (`LinProtectedId`, unified **`enhanced`** default for unspecified checksum `0`), Ethernet `14..=65,535` B
  (BLF) / `0..=9,018` B (ASC), FlexRay (`FlexRayLinkTypeFrame` with distinct header `< 7` B / `type_index != 0x01` /
  truncated payload errors).
- Error & event frames:

| Frame kind | BLF object | ASC line |
|---|---|---|
| CAN error (`SocketCanErr` `0x20000000`) | `CAN_ERROR` (Type 2) | `<ts> <ch> ErrorFrame` |
| LIN checksum/sync/receive/send error (`linErrors != 0`) | `LIN_CRC_ERROR2` / `LIN_RCV_ERROR2` / `LIN_SND_ERROR2` / `LIN_SYNCH_ERROR` | `<ts> <ch> <id> <dir> <type> ...` (matching Vector LIN error syntax) or explicit `UnsupportedType` skip |
| LIN sleep / wakeup event (`linMsgType != 0`) | `LIN_SLEEP_MODE_EVENT` / `LIN_WAKEUP_EVENT2` | Vector LIN sleep/wakeup line or explicit `UnsupportedType` skip |

- Channels: `blf.channel` -> `asc.channel` -> trailing number `>= 1` -> default `1`; invalid property skips with
  `SerializationError` in both formats; BLF 8-bit channel types (101, 139) reject channels `> 255`.
- Anchor: set strictly from the first valid written frame in both formats; earlier timestamps clamp to `0` with one
  advisory per export in both formats.

## Text

- Empty export: valid empty output file created on `OnFinish()`.
- `TextDetailLevel` rules:

| Level | Hierarchy output | Flat shapes (`SelectedFields` / `AllFields`) |
|---|---|---|
| `Line` | One line per packet: `<packetNumber>  [<timestamp>]  <frameLength> B[  <info>]` (`<info>` written only when `Content.Info == true`) | Same single-line packet header |
| `Summary` | Packet header + container (`FieldType.None`) nodes only (2 spaces/level), omitting leaf value fields | Packet header + flat field lines |
| `Standard` (default) | Packet header + full indented tree omitting `FieldType.Bytes` values | Packet header + flat field lines omitting `Bytes` |
| `Full` | Packet header + full indented tree including `FieldType.Bytes` hex values | Packet header + all flat field lines (`name=<line>` or `name[occ]=<line>`) |

- `export.maxTextLength`: distinct `LimitValue.Off`; 64-bit bytes count `Math.Min(span.Length, ((long)maxLen + 1L) / 3L)`.
- Escapes `\\`, C0, DEL, C1, `U+2028`, `U+2029`, and Unicode bidi controls (`U+061C`, `U+200E`, `U+200F`,
  `U+202A`–`U+202E`, `U+2066`–`U+2069`) on capture text.
- Selected-fields mode uses `RowFieldStage` `FirstIndex`/`Next` slot chains (`O(selected + entries)`).

## CSV

- Empty export: output file created with configured UTF-8 BOM + header row and zero data rows.
- Delimiter: single-byte ASCII excluding NUL, CR, LF, `"`.
- Formula neutralization: default `true`, prefixes leading `=`, `+`, `-`, `@`, `\t`, `\r` in `Info`,
  `FieldType.String` cells, `custom_text`, and `custom_representation` with `'`, leaving signed numeric `I64`/`F64`
  values unprefixed.
- Layout headers:

| Layout | Columns |
|---|---|
| Packet rows | Configured `CsvColumnKind` sequence (default `No.`, `Time`, `Info`, `Length`; optional `FrameBytes`, `Buffers`) |
| `SelectedFields` (wide) | `No.`, `Time`, optional `Info`/`FrameBytes`/`Buffers`, then per selected field `<name>` (plus optional `<name>.repr`, `<name>.text`) |
| `AllFields` (long) | `No.`, `Time`, `field`, `occurrence`, `value`, optional `custom_repr`, `custom_text` (`FrameBytes`/`Buffers` refused) |
| `Hierarchy` (tree) | `No.`, `Time`, `node_id`, `parent_node_id`, `path`, `field`, `value`, optional `custom_repr`, `custom_text` (`FrameBytes`/`Buffers` refused) |

## JSON

- Empty export: `[]\n` (`Compact`, `Pretty`, `Array`); valid 0-byte file (`Lines`).
- Escapes all RFC 8259 controls; `NaN`/`±Infinity` -> `null`; opt-in Base64 `frame_bytes` and `buffers` (indented in
  `Pretty`, including `FlatWriter` `: ` spacing).
- `Compact` keys & `SameFlags` bitmask:
  - Packet keys: `ID`, `TS`, `IN` (info), `SF` (packet same-flags: `0x01` = same info), `frame_bytes` (opt-in),
    `buffers` (opt-in), `CH` (root fields array).
  - Field keys: `FI` (`field_id`), `NA` (name, first sight), `UI` (`ui_name`, first sight), `TY` (`field_type`, first
    sight), `VA` (value), `CR` (`custom_representation`), `CT` (`custom_text`), `SF` (field same-flags: `0x01` = same
    value, `0x02` = same custom representation, `0x04` = same custom text — never set for absent texts or
    `FieldType.None`), `CH` (children array).
- `Pretty` / `Array` / `Lines` keys: `id`, `timestamp`, optional `info`, `frame_bytes`, `buffers`, `fields`
  (each with `id`, `name`, `ui_name`, `type`, optional `occurrence`, `value`, `custom_representation`, `custom_text`,
  `children`).
- Broken `TryGetAs*` accessors fail the packet cleanly instead of emitting invalid JSON.

## PBF

- Layout: `Magic(44B) + HeaderLen(4B LE) + Header + [Blocks...] + Trailer + TrailerLen(4B LE) + Magic(44B)`.
- Header protobuf fields: `1` = `HeaderVersion` (varint `1`), `3` = `HeaderShape` (varint `0` Hierarchy, `1`
  SelectedFields, `2` AllFields); field `2` unused (zero wall-clock bytes).
- Trailer protobuf fields: `1` = `packet_count` (varint), `2` = `block_count` (varint), `3` = `field_bitmap` (bytes,
  trimmed `<= 4,096` B covering IDs `0..=32,767`), `4` = repeated `block_index` (`1`: `min_ts` sint64, `2`: `max_ts`
  sint64).
- Block envelope: `1` = `BlockType` (`1` Standard, `2` Columnar), `2` = `BlockPayload` (bytes). Payload header fields
  `1..5`: `packet_count`, `min_packet_id`, `max_packet_id`, `min_timestamp` (sint64), `max_timestamp` (sint64).
- Standard packet record (`BlockPayload` field `5` length-delimited): `1` `packet_id` (varint), `2` `timestamp`
  (sint64), `3` `info`, `4` `same_flags`, `5` repeated `field` (`1` id, `2` name, `3` ui_name, `4` type, `5` value,
  `6` custom_repr, `7` custom_text, `8` same_flags, `9` children, `10` occurrence, `11` value_low), `6` `frame_bytes`,
  `7` repeated `buffer` (`1` index, `2` bytes).
- Columnar block payload: `10` `packet_ids` (delta sint64), `11` `timestamps` (delta sint64), `12` `infos`, `13`
  `frame_bytes`, `14` `topology` (`1` packet_ids, `2` node_ids, `3` field_ids, `4` parent_node_ids, `5`
  presence-encoded `custom_texts`), `15` repeated `FieldColumn` (ascending `FieldId`: `1` field_id, `2` field_type, `3`
  packet_ids, `4` node_ids/occurrences, `5` Bool, `6` I64, `7` U64, `8` F64, `9` Timestamp, `10` Bytes, `12` String,
  `15` custom_repr runs, `18` custom_text runs, `19` packed fixed32 IPv4, `20` packed fixed64 MAC/EUI-64/hi, `21`
  packed fixed64 lo), `16` `buffers` (`1` packet_ids, `2` indexes, `3` bytes). Presence text column sub-fields: `1`
  present UTF-8 string, `2` absent run length (`>= 1`).
- Empty export: valid `Magic + Header + Trailer(0, 0) + TrailerLen + Magic`.
- Compression: raw LZ4 (`Lz4Codec`) for blocks `> 64` B when strictly smaller (else raw `flags = 0`, silently);
  trailer/index `PooledBuffer`s returned in `try/finally`.
- Field IDs `>= 32,768`: written normally in **both** `Standard` and `Columnar`, omitted only from the 4 KiB trailer
  bitmap (`0..=32,767`).

## Parquet

- Package: `NetworkInspector.Exporters` (pure-managed `Parquet.Net`).
- Empty export: `export_info.parquet` + 0-row `packets.parquet` with configured schema (plus seeded `catalog.parquet`
  with `table_name = NULL` for `SelectedFields`, and `protocols.parquet` when known).
- Compression: explicit codec (`None`, `Snappy`, `Gzip`, `Brotli`, `Lz4` -> `LZ4_RAW`, `Zstd` default) and level
  (`Fastest`, `Optimal` default, `Smallest`).
- `ToDirectory`: resolves `Path.GetFullPath`, enforces `EnsureUnlinked` symlink rejection on root, fixed files,
  `fields/`, and `fields/*.parquet`, cleans prior dataset files on first open.

## DuckDB

- Package: `NetworkInspector.Exporters.DuckDb` (`DuckDB.NET.Data.Full`).
- Empty export: checkpointed `.duckdb` file with all base tables, populated `export_info`, seeded `catalog` + empty
  `field_{id}` tables (for `SelectedFields`), `protocols` when known, and 0 packet rows.
- Storage & safety: explicit `storage_compatibility_version` (`V1Dot0`..`V1Dot5`, default `V1Dot5`), optional positive
  `WithMemoryLimit` and `WithThreads` (`<= 0` throws at `Build()`), transactional batch appends, `CHECKPOINT`, WAL &
  symlink (`EnsureUnlinked` on target, sibling `.wal`/staging, immediate parent) refusal, sibling staging replacement
  preserving prior DB on error/cancellation, deleting unmoved staging/`.wal` on abort/`Dispose()`, and never deleting a
  published target.

## Parquet and DuckDB unified schema tables

Metadata and packet tables:

| Table / File | Parquet columns | DuckDB columns |
|---|---|---|
| `packets` / `packets.parquet` | `packet_id` `INT64`, `timestamp_ns` `INT64`, optional `info` `UTF8`, `frame_bytes` `BYTE_ARRAY` | `packet_id BIGINT`, `timestamp_ns BIGINT`, optional `info VARCHAR`, `frame_bytes BLOB` |
| `packet_buffers` / `packet_buffers.parquet` | `packet_id` `INT64`, `buffer_index` `UINT_8`, `bytes` `BYTE_ARRAY` | `packet_id BIGINT`, `buffer_index UTINYINT`, `bytes BLOB` |
| `topology` / `topology.parquet` | `packet_id` `INT64`, `node_id` `INT32`, `field_id` `INT32`, `parent_node_id` `INT32`, optional nullable `custom_text` `UTF8` | `packet_id BIGINT`, `node_id INTEGER`, `field_id INTEGER`, `parent_node_id INTEGER`, optional `custom_text VARCHAR` |
| `catalog` / `catalog.parquet` (ascending `field_id`) | `field_id` `INT32`, `name` `UTF8`, `ui_name` `UTF8`, `field_type` `INT32`, `protocol_id` `INT32`, nullable `table_name` `UTF8` (`NULL` for absent selected fields / containers), nullable `description` `UTF8` | `field_id INTEGER`, `name VARCHAR`, `ui_name VARCHAR`, `field_type INTEGER`, `protocol_id INTEGER`, `table_name VARCHAR`, `description VARCHAR` |
| `protocols` / `protocols.parquet` | `protocol_id` `INT32`, `name` `UTF8`, `ui_name` `UTF8` | `protocol_id INTEGER`, `name VARCHAR`, `ui_name VARCHAR` |
| `export_info` / `export_info.parquet` | `key` `UTF8`, `value` `UTF8` | `key VARCHAR`, `value VARCHAR` |

Per-field table `field_{id}` / `fields/field_{id}.parquet` (`packet_id` `INT64`/`BIGINT`, `node_id` or `occurrence`
`INT32`/`INTEGER`, typed value column(s), optional nullable `custom_repr`, `custom_text`):

| `FieldType` | Parquet value column(s) | DuckDB value column |
|---|---|---|
| `Bool` | `value` `BOOLEAN` | `value BOOLEAN` |
| `I64` | `value` `INT64` | `value BIGINT` |
| `U64` | `value` `UINT_64` | `value UBIGINT` |
| `F64` | `value` `DOUBLE` | `value DOUBLE` |
| `Timestamp` | `value_timestamp_ns` `INT64` | `value_timestamp_ns BIGINT` |
| `String` | `value` nullable `UTF8` | `value VARCHAR` |
| `Bytes` | `value` `BYTE_ARRAY` | `value BLOB` (empty `BLOB`, never `NULL`) |
| `IPv4Address` | `value` `UINT_32` | `value UINTEGER` |
| `MacAddress` | `value` `UINT_64` (low 48 bits) | `value UBIGINT` |
| `Eui64` | `value` `UINT_64` | `value UBIGINT` |
| `IPv6Address` | `value_hi` `UINT_64`, `value_lo` `UINT_64` | `value UHUGEINT` |
| `Uuid` | `value_hi` `UINT_64`, `value_lo` `UINT_64` | `value UUID` |
