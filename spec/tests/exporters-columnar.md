<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Exporters (binary and columnar analytics formats: PBF, Parquet, DuckDB)

### TEST-EXPORTERS-PBF-FORMAT

- **Proves:** REQ-EXPORTERS-PBF-FORMAT
- **Class:** boundary
- **Layer:** integration
- **Content:** Verify PBF file magic, deterministic header containing only `HeaderVersion = 1` and `HeaderShape` (no wall-clock field 2) producing byte-for-byte identical files across repeated runs, valid empty PBF file on 0 packets, LZ4 threshold (`<= 64` B raw, incompressible raw, compressible compressed), field IDs `>= 32,768` accepted and round-tripped cleanly in both `Standard` and `Columnar` layouts (omitted only from the 4 KiB trailer bitmap), optional block index, and leak-free trailer `PooledBuffer` cleanup on write errors.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-PBF-LAYOUTS

- **Proves:** REQ-EXPORTERS-PBF-LAYOUTS
- **Class:** happy
- **Layer:** integration
- **Content:** Decode both `Standard` and `Columnar` PBF blocks across all three shapes (`Hierarchy`, `SelectedFields`, `AllFields`) with `PbfFileScanner`: assert every protobuf field number, wire type, 64-bit delta `sint64` packet ID/timestamp column, presence-encoded text run (`TextColumnPresent` vs `TextColumnAbsentRun`), packed fixed-width integer addresses, opt-in frame bytes and derived buffers, Standard rollback journal and `PreviousFieldValueStore` (zero bogus same-flags on absent texts/containers), iterative `export.maxNestingDepth` Tolerant truncation vs Strict block drop and counter rollback, and deterministic ascending `FieldId` column order.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-PARQUET-FORMAT

- **Proves:** REQ-EXPORTERS-PARQUET-FORMAT
- **Class:** happy
- **Layer:** integration
- **Content:** Re-read `ParquetExporter` datasets via DuckDB `read_parquet` across all three shapes (`Hierarchy`, `SelectedFields`, `AllFields`) and verify: `packet_id` is `INT64` in every table, `FieldType.Timestamp` column is named `value_timestamp_ns` (`INT64`), all five address types use unsigned big-endian integer columns (`UINT_32` / `UINT_64` / `value_hi`+`value_lo`), `custom_repr`/`custom_text` preserve `NULL` vs `""`, `catalog.parquet` rows are ordered by ascending `FieldId` with `table_name = NULL` for absent selected fields, valid empty 0-row dataset (`export_info.parquet` + 0-row `packets.parquet`, plus seeded `catalog.parquet` for `SelectedFields`) is created on 0 packets, all 6 codecs × 3 levels write the requested Parquet codec explicitly, `ToDirectory` clears prior dataset files and rejects symlinks (`EnsureUnlinked`), and `Background`/`Synchronous` modes produce equivalent datasets.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-DUCKDB-FORMAT

- **Proves:** REQ-EXPORTERS-DUCKDB-FORMAT
- **Class:** happy
- **Layer:** integration
- **Content:** Re-open `DuckDbExporter` files with DuckDB SQL across all three shapes (`Hierarchy`, `SelectedFields`, `AllFields`) and verify: `packet_id` is `BIGINT` in every table, `FieldType.Timestamp` column is named `value_timestamp_ns` (`BIGINT`), `U64`/MAC/EUI-64 are `UBIGINT`, IPv4 is `UINTEGER`, IPv6 is `UHUGEINT`, UUID is native `UUID`, empty frames/buffers/bytes are empty `BLOB` (never `NULL`), absent custom texts are `NULL` vs `''`, `catalog` rows are ordered by ascending `FieldId`, valid empty checkpointed DB with all base tables and 0 packet rows is created on 0 packets, failed batches roll back atomically without stray tables/catalog rows, staged replacement preserves the prior DB on error/cancellation, deletes unmoved staging/`.wal` files on abort, and never deletes the published path on `Dispose()`, destinations with `.wal` sidecars or symlinks (`EnsureUnlinked`) are refused, all `DuckDbStorageVersion` values (`V1Dot0`..`V1Dot5`) and `WithMemoryLimit`/`WithThreads` (throwing on `<= 0`) work, and `Background`/`Synchronous` modes match.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-AGENT-GUIDE

- **Proves:** REQ-EXPORTERS-AGENT-GUIDE
- **Class:** happy
- **Layer:** integration
- **Content:** Verify `docs/agents/exporters.md` exists, is linked from `docs/agents.md`, is `<= 80` lines long, and execute all worked C# API examples (capture export, text/CSV/JSON export, PBF export, and Parquet/DuckDB export) asserting their documented outputs.
- **State:** active · **Status:** ✅
