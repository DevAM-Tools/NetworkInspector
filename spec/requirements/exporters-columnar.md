<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Exporters (binary and columnar analytics formats: PBF, Parquet, DuckDB)

**Purpose:** Specify the three binary and columnar analytics exporters (`PbfExporter` and `ParquetExporter` in
`NetworkInspector.Exporters`, and `DuckDbExporter` in `NetworkInspector.Exporters.DuckDb`) sharing one unified
relational/columnar model, 64-bit packet identifiers on disk, integer address order, deterministic ascending `FieldId`
ordering, and valid empty outputs.
**Consumers:** Library developer (archives captures compactly in `.pbf` files or writes analytical datasets for DuckDB,
Polars, Spark, and SQL tools) · Data reader (queries `packets`, `packet_buffers`, `topology`, `catalog`, `protocols`,
`export_info`, and `field_{id}` tables with consistent column names, 64-bit `packet_id`, and exact null vs empty-string
text semantics).
**Not for:** Capture frame formats (covered by [exporters-capture](exporters-capture.md)) or human-readable text formats
(covered by [exporters-text](exporters-text.md)).

## User stories

- As a library developer, I archive parsed packets into deterministic, LZ4-compressed, block-indexed `.pbf` files in
  either `Standard` or `Columnar` layout with zero wall-clock header variance. → REQ-EXPORTERS-PBF-FORMAT,
  REQ-EXPORTERS-PBF-LAYOUTS
- As a data engineer, I export captures directly to an Apache Parquet dataset (over a directory or host `IExportTarget`)
  with explicit compression, 64-bit `packet_id`, and unified `value_timestamp_ns` naming. → REQ-EXPORTERS-PARQUET-FORMAT
- As a SQL analyst, I export captures directly to a single checkpointed `.duckdb` file with transactional batches,
  safe staged replacement, explicit storage compatibility version, and schema parity with Parquet. →
  REQ-EXPORTERS-DUCKDB-FORMAT
- As an agent or developer integrating exporters, I have a concise single-screen guide with verified end-to-end
  examples. → REQ-EXPORTERS-AGENT-GUIDE

### Binary and columnar analytics specifications

- **REQ-EXPORTERS-PBF-FORMAT** — `PbfExporter` shall write deterministic PBF v1 files (`NETWORK-INSPECTOR-PBF-FORMAT-v1`
    padded to 44 bytes) over `IExportTarget` ([exporters reference § PBF](../../docs/reference/exporters.md#pbf)):
    (a) **File framing & deterministic header:** writes `Magic(44B) + HeaderLen(4B LE) + Header + [Blocks...] + Trailer +
    TrailerLen(4B LE) + Magic(44B)`; the protobuf header carries `HeaderVersion = 1` (field 1) and `HeaderShape`
    (field 3: `0` = Hierarchy, `1` = SelectedFields, `2` = AllFields) and **omits any wall-clock creation timestamp**
    (field 2 reserved/unused) so identical inputs always produce byte-for-byte identical files;
    (b) **Valid empty export:** calling `OnFinish()` with zero packets always writes a valid empty PBF file (`Magic +
    Header + Trailer(packet_count = 0, block_count = 0) + TrailerLen + Magic`);
    (c) **Block compression & buffer safety:** each block frame stores `[flags(1B), uncompressed_len(4B LE),
    stored_len(4B LE), payload]`; when compression is enabled (default) and `uncompressed_len > 64` and within raw LZ4
    block bounds, compresses via Core `Lz4Codec` and stores compressed bytes only if strictly smaller (else stores raw
    with `flags = 0`, silently without error); trailer and index `PooledBuffer`s are always returned in `try/finally`
    blocks even on write errors; and
    (d) **Trailer & field-presence bitmap:** writes 64-bit `packet_count`, `block_count`, trimmed 4 KiB global
    field-presence bitmap covering field IDs `0..=32,767`, and optional per-block timestamp-range index
    (`min_timestamp`, `max_timestamp`); **both** `Standard` and `Columnar` layouts accept field IDs `>= 32,768` and write
    their data normally while omitting IDs `>= 32,768` from the 4 KiB bitmap (consistent across both layouts).
  - **Done when:** Tests verify byte-for-byte determinism across repeated runs (zero wall-clock bytes), valid empty PBF
    file on 0 packets, LZ4 threshold (`<= 64` B raw, incompressible raw, compressible compressed), field IDs `>= 32,768`
    round-tripping cleanly in both `Standard` and `Columnar` layouts, and leak-free trailer buffer cleanup on I/O error.
  - **State:** active · **Met:** ✅
  - **Built in:** [`PbfExporter.cs`](../../NetworkInspector.Exporters/Pbf/PbfExporter.cs), [`PbfFieldNumbers.cs`](../../NetworkInspector.Exporters/Pbf/PbfFieldNumbers.cs)
  - **Proof:** test

- **REQ-EXPORTERS-PBF-LAYOUTS** — `PbfExporter` shall implement both PBF v1 block layouts across all three
    `ExportShape`s via `BatchWriterPipeline<PbfBlock>`:
    (a) **`PbfExportFormat.Standard`:** row-oriented protobuf packet records (64-bit varint `packet_id`, zigzag
    `sint64` timestamp, optional info with same-as-previous flag, opt-in `frame_bytes` field 6 and repeated `buffers`
    field 7, nested or flat field records with `FieldOccurrence` field 10); per-block field metadata deduplication with
    all-or-nothing rollback journal on failed packets; typed `PreviousFieldValueStore` same-as-previous compression
    (never flagging absent texts or `FieldType.None` containers); integer address wire forms (`fixed32` IPv4, `varint`
    MAC, `fixed64` EUI-64, high `fixed64` + field 11 low `fixed64` IPv6/UUID); single-copy envelope assembly eliminating
    redundant full-block copies; and iterative `export.maxNestingDepth` truncation (raising one `MalformedData` event per
    truncated block: writing truncated block in `Tolerant`, dropping block and correcting `WrittenCount`/`SkippedCount`
    in `Strict`);
    (b) **`PbfExportFormat.Columnar`:** backed by shared `ColumnarPacketBatch`, encoding 64-bit delta `sint64`
    `packet_id` and timestamp columns, optional info, opt-in `ColumnarFrameBytes` (field 13) and `ColumnarBuffers`
    (field 16), `ColumnarTopology` (field 14, Hierarchy only, with presence-encoded `TopologyCustomTexts` field 5), and
    per-field `FieldColumn` sub-messages (field 15) emitted in **deterministic ascending `FieldId` order** with packed
    fixed-width integer address columns (`19`, `20`, `21`) and presence-encoded `custom_repr`/`custom_text` run columns
    (`15`, `18`, distinguishing absent runs from present `""`).
  - **Done when:** `PbfFileScanner` verifies every field number, wire type, delta sequence, presence run, address
    integer encoding, opt-in frame/buffer record, rollback recovery, `export.maxNestingDepth` Tolerant/Strict
    accounting, and ascending `FieldId` ordering across both `Standard` and `Columnar` layouts and all three shapes.
  - **State:** active · **Met:** ✅
  - **Built in:** [`StandardBlockBuilder.cs`](../../NetworkInspector.Exporters/Pbf/StandardBlockBuilder.cs), [`ColumnarBlockBuilder.cs`](../../NetworkInspector.Exporters/Pbf/Columnar/ColumnarBlockBuilder.cs), [`PbfExportCore.cs`](../../NetworkInspector.Exporters/Pbf/PbfExportCore.cs)
  - **Proof:** test

- **REQ-EXPORTERS-PARQUET-FORMAT** — `ParquetExporter` (in `NetworkInspector.Exporters`, via pure-managed
    `Parquet.Net`) shall write relational multi-file Parquet datasets over `IExportTarget` or `ToDirectory(path)`
    ([exporters reference § Parquet](../../docs/reference/exporters.md#parquet)):
    (a) **Dataset files & unified 64-bit schema:** writes `export_info.parquet` (`key`, `value`), `protocols.parquet`
    (`protocol_id`, `name`, `ui_name`, when non-empty), `packets.parquet` (**`packet_id` `INT64`**, `timestamp_ns`
    `INT64`, optional `info`, optional `frame_bytes`), `packet_buffers.parquet` (`packet_id` `INT64`, `buffer_index`
    `UINT_8`, `bytes` `BYTE_ARRAY`, when `Buffers = true` and rows exist), `topology.parquet` (`packet_id` `INT64`,
    `node_id`, `field_id`, `parent_node_id`, optional nullable `custom_text`, Hierarchy only when rows exist),
    `fields/field_{id}.parquet` (`packet_id` `INT64`, `node_id` or `occurrence`, typed value column — with
    `FieldType.Timestamp` named **`value_timestamp_ns`** `INT64`, `IPv4` `UINT_32`, `MAC`/`EUI-64` `UINT_64`,
    `IPv6`/`UUID` two `UINT_64` columns `value_hi`/`value_lo` — plus optional nullable `custom_repr`/`custom_text`
    preserving `NULL` vs `""`), and `catalog.parquet` (rows ordered by **ascending `FieldId`**, listing absent selected
    fields with **`table_name = NULL`** so no catalog row points to a non-existent file);
    (b) **Valid empty export:** calling `OnFinish()` with zero packets (and no fatal error or pre-open cancellation)
    always initializes the dataset and writes `export_info.parquet` plus a valid 0-row `packets.parquet` with the
    configured schema (plus `catalog.parquet` with seeded rows and `table_name = NULL` when `SelectedFields` is used,
    and `protocols.parquet` when protocols are known from `FieldSelection` or builder), so Parquet queries succeed with
    0 rows;
    (c) **Clean re-export & security:** `ToDirectory(path)` resolves `Path.GetFullPath` at build time, enforces
    `EnsureUnlinked` symlink rejection on root, fixed files, `fields/`, and `fields/*.parquet`, and deletes prior
    dataset files before writing the first entry;
    (d) **Explicit compression & batching:** always configures codec and level explicitly on every `ParquetWriter`
    (`ParquetCompression`: `None`, `Snappy`, `Gzip`, `Brotli`, `Lz4` -> `LZ4_RAW`, `Zstd` default;
    `ParquetCompressionLevel`: `Fastest`, `Optimal` default, `Smallest`), writes one row group per flushed
    `ColumnarPacketBatch` via `BatchWriterPipeline`, caches table schemas once on file creation (no per-flush schema
    list allocation), and closes every open writer with `AggregateException` isolation.
  - **Done when:** DuckDB `read_parquet` tests verify all table schemas (`packet_id` `INT64`, `value_timestamp_ns`,
    integer addresses, `NULL` vs `""` texts, `catalog.table_name = NULL` for absent selected fields, ascending `FieldId`
    catalog order), valid empty 0-row dataset on 0 packets, all 6 codecs × 3 levels, clean directory re-export with
    symlink rejection, and `Background`/`Synchronous` parity.
  - **State:** active · **Met:** ✅
  - **Built in:** [`ParquetExporter.cs`](../../NetworkInspector.Exporters/Parquet/ParquetExporter.cs), [`ParquetBatchSink.cs`](../../NetworkInspector.Exporters/Parquet/ParquetBatchSink.cs), [`ParquetDirectoryTarget.cs`](../../NetworkInspector.Exporters/Parquet/ParquetDirectoryTarget.cs)
  - **Proof:** test

- **REQ-EXPORTERS-DUCKDB-FORMAT** — `DuckDbExporter` (in `NetworkInspector.Exporters.DuckDb`, via
    `DuckDB.NET.Data.Full`) shall write single self-contained `.duckdb` database files via `DuckDBAppender`
    ([exporters reference § DuckDB](../../docs/reference/exporters.md#duckdb)):
    (a) **Unified 64-bit schema (aligned with Parquet):** creates `packets(packet_id BIGINT, timestamp_ns BIGINT [, info
    VARCHAR] [, frame_bytes BLOB])`, `packet_buffers(packet_id BIGINT, buffer_index UTINYINT, bytes BLOB)` (when
    `Buffers = true`), `topology(packet_id BIGINT, node_id INTEGER, field_id INTEGER, parent_node_id INTEGER [,
    custom_text VARCHAR])` (Hierarchy only), `catalog(...)` (rows written in **ascending `FieldId` order**),
    `protocols(...)`, `export_info(key VARCHAR, value VARCHAR)`, and `field_{id}(packet_id BIGINT, node_id|occurrence
    INTEGER, <value_col> <type> [, custom_repr VARCHAR] [, custom_text VARCHAR])` where `FieldType.Timestamp` uses
    column name **`value_timestamp_ns BIGINT`** (matching Parquet), `U64`/MAC/EUI-64 use `UBIGINT`, IPv4 uses `UINTEGER`,
    IPv6 uses `UHUGEINT`, UUID uses native `UUID`, empty frames/buffers/bytes are stored as empty `BLOB` (never `NULL`),
    and absent custom texts are `NULL` while set empty texts are `''`; selected-fields tables are created up front;
    (b) **Valid empty export:** calling `OnFinish()` with zero packets (and no fatal error or pre-open cancellation)
    always creates and checkpoints a valid `.duckdb` file containing all base tables, populated `export_info`, seeded
    `catalog` and empty `field_{id}` tables (when `SelectedFields`), `protocols` when known, and 0 rows in `packets`;
    (c) **Atomic batches, staged replacement, & symlink safety:** writes each `ColumnarPacketBatch` inside one explicit
    transaction (`BEGIN`/`COMMIT`, rolling back tables and catalog tracking on failure), ends with `CHECKPOINT` so no
    `.wal` sidecar remains, refuses destinations with an active `.wal` sidecar or symbolic links (`EnsureUnlinked` on
    the target file, sibling `.wal`/staging paths, and immediate parent directory without rejecting OS ancestor symlinks
    such as `/tmp`), writes replacements to a sibling `.export-<uuid>.duckdb` staging file published only after
    successful checkpoint and close (preserving the prior database intact on fatal error or cancellation, deleting any
    unmoved staging file and staging `.wal` on abort or `Dispose()`, and never deleting a moved staging path after
    publish);
    (d) **Explicit storage version & resource settings:** sets `storage_compatibility_version` explicitly via
    `DuckDBConnectionStringBuilder` before opening (`DuckDbStorageVersion.V1Dot0`..`V1Dot5`, default `V1Dot5`) and
    supports optional positive `WithMemoryLimit(long)` and `WithThreads(int)` settings (throwing
    `ArgumentOutOfRangeException` on `<= 0` at `Build()`, defaulting to DuckDB's engine defaults when unset).
  - **Done when:** DuckDB SQL queries re-open exported files verifying every table/column type (`packet_id` `BIGINT`,
    `value_timestamp_ns`, `UHUGEINT` IPv6, native `UUID`, empty `BLOB` vs `NULL`, ascending `FieldId` catalog), valid
    empty checkpointed DB on 0 packets, transactional rollback on batch failure, staged replacement preserving existing
    files on cancellation/error, symlink/WAL refusal, all storage versions, and `Background`/`Synchronous` parity.
  - **State:** active · **Met:** ✅
  - **Built in:** [`DuckDbExporter.cs`](../../NetworkInspector.Exporters.DuckDb/DuckDbExporter.cs), [`DuckDbBulkWriter.cs`](../../NetworkInspector.Exporters.DuckDb/DuckDbBulkWriter.cs)
  - **Proof:** test

- **REQ-EXPORTERS-AGENT-GUIDE** — The repository shall ship a concise agent guide (`<= 80` lines) at
    [`docs/agents/exporters.md`](../../docs/agents/exporters.md) linked from [`docs/agents.md`](../../docs/agents.md)
    documenting the package split, uniform builder/error/empty-export contract, limit catalog, and worked C# API
    examples for frame export (PCAPNG/BLF/ASC), text/CSV/JSON export, PBF export, and Parquet/DuckDB analytics export.
  - **Done when:** `docs/agents/exporters.md` exists, is linked from `docs/agents.md`, is `<= 80` lines long, and all
    worked API examples compile and pass against `NetworkInspector.Exporters` and `NetworkInspector.Exporters.DuckDb`.
  - **State:** active · **Met:** ✅
  - **Built in:** [`docs/agents/exporters.md`](../../docs/agents/exporters.md), [`docs/agents.md`](../../docs/agents.md)
  - **Proof:** test
