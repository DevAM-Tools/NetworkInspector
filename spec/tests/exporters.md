<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Exporters (shared core, targets, pipeline, content, columnar model, and limits)

### TEST-EXPORTERS-STANDALONE

- **Proves:** REQ-EXPORTERS-STANDALONE
- **Class:** boundary
- **Layer:** unit
- **Content:** Inspect `typeof(PcapngExporter).Assembly.GetReferencedAssemblies()` on `NetworkInspector.Exporters` and `typeof(DuckDbExporter).Assembly.GetReferencedAssemblies()` on `NetworkInspector.Exporters.DuckDb`. Assert `NetworkInspector.Exporters` references only `NetworkInspector.Core` (and foundation packages), `Parquet.Net`, and .NET runtime assemblies with zero native DuckDB dependency and zero references to `Protocols`, `Sources.Live`, `Filter`, `Sessions`, or UI packages; assert `NetworkInspector.Exporters.DuckDb` references `NetworkInspector.Exporters` and `DuckDB.NET.Data.Full`; and assert zero test-only production mutators.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-UNIFORM-API

- **Proves:** REQ-EXPORTERS-UNIFORM-API
- **Class:** happy
- **Layer:** integration
- **Content:** Run `ExporterContractTests` across all nine exporters (`Pcapng`, `Blf`, `Asc`, `Text`, `Csv`, `Json`, `Pbf`, `Parquet`, `DuckDb`): verify mandatory output refusal at `Build()`, `UiName`/`Description` defaults and whitespace refusal, cancellation mid-export, `TargetPacketCount`/`TargetFrameCount`, idempotent double `OnFinish()` and `Dispose()` delegation, post-finish `OnPacket`/`OnFrame` returning `false`, valid empty output file/dataset creation on 0 items, compound `IsFinished` transitions, and saturating `IExporterStatistics` / `IExportByteProgress` counters.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-ERRORS

- **Proves:** REQ-EXPORTERS-ERRORS
- **Class:** error
- **Layer:** unit
- **Content:** Trigger start, item, advisory, `StackMismatch` (including packet 0), and finish errors across all nine exporters in both `ErrorToleranceMode.Tolerant` and `Strict`. Verify `Strict` invokes `ItemSkipped` for the triggering error and stops immediately, advisories do not increment `SkippedCount` or `ErrorCount` and do not abort `Strict`, finish errors report 0-based `_InputIndex` uniformly across all nine exporters, packet-0 `StackMismatch` creates no output file, and hostile inputs with ANSI escapes, CR/LF, `U+2028`, `U+2029`, and bidi overrides `U+202E` are capped at 32 scalar values (`…`) with `U+FFFD` replacements and zero raw payloads.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-LIMIT-CATALOG

- **Proves:** REQ-EXPORTERS-LIMIT-CATALOG
- **Class:** boundary
- **Layer:** unit
- **Content:** Run `LimitCatalog.Check` on `ExporterLimits.All` (6 unique keys, 0 problems, concrete numeric examples in all seven `LimitTexts`, `export.maxBatchSize <= 1 GiB`, `export.pcapngSnapLength` finite default `128 MiB` inside `1 B..=2,147,483,612 B`). Register twice idempotently on `SettingsManager`. Set each `AllowOff = true` limit (`maxBatchPackets`, `maxBatchSize`, `maxNestingDepth`, `maxTextLength`, `pcapngSnapLength`) to `LimitValue.Off` and verify the bound is genuinely disabled (never falling back to defaults). Verify explicit builder values override bound live limits while unset options follow live holders, out-of-range values throw `ArgumentOutOfRangeException` naming key and range, and a 40-level nested tree exercises `export.maxNestingDepth` (both bounded with `HitMessage` and `LimitValue.Off`) identically and non-recursively across PBF Standard, JSON, Text, CSV (`Hierarchy`), and Columnar exporters.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-TARGETS

- **Proves:** REQ-EXPORTERS-TARGETS
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** Write all eight target-based exporters through a forward-only non-seekable `IExportTarget` double verifying single-open and clean close of every entry. Test `FileExportTarget` (target file + immediate parent) and `DirectoryExportTarget` (root + relative segments + target file) rejecting symbolic links (`EnsureUnlinked`) while succeeding under OS temp directories, rejecting path traversal (`..`, rooted segments), preserving resolved `Path.GetFullPath` across working-directory changes, allowing clean retry after a refused/failed open, and honoring explicit `FlushPerItem` without concrete type sniffing.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-BATCH-PIPELINE

- **Proves:** REQ-EXPORTERS-BATCH-PIPELINE
- **Class:** concurrency
- **Layer:** integration
- **Content:** Run `BatchWriterPipeline<TBatch>` in `Background` and `Synchronous` modes across `Blf`, `Pbf`, `Parquet`, and `DuckDb` verifying bit-identical outputs, zero-thread completion for single-batch exports, exact counter rollback and `ItemSkipped` reporting when a batch fails on the writer thread, `_HasLost` remaining `true` until all queued `LostBatch` records are drained (testing partial drain of 2 lost batches), and leak-free disposal of remaining batches with `AggregateException` when one batch throws during `Dispose()`.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-CONTENT-SHAPES

- **Proves:** REQ-EXPORTERS-CONTENT-SHAPES
- **Class:** happy
- **Layer:** integration
- **Content:** Verify `FieldSelection.TryCreate` rejects empty, unknown, container (`FieldType.None`), and duplicate names with sanitized 32-scalar errors. Feed identical captures through tree-free `ParseDemand` observer feeds and direct field-tree feeds across all three shapes (`Hierarchy`, `AllFields`, `SelectedFields` with `All`/`First`/`Last`), asserting identical values, occurrence numbers, absent vs `""` vs set custom text/representation presence, filter-rejected packets leaving zero rows, `RowFieldStage.EndPacket` settling deferred `FieldType.String` (and skipping packets cleanly on formatter failure), `AddValue` rejecting calls outside `StageState.Open`, hierarchy skip packets reporting `"Skip packets cannot be exported (HasFieldTree is false)."`, and opt-in `FrameBytes`/`Buffers` never altering field rows.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-COLUMNAR-BATCH

- **Proves:** REQ-EXPORTERS-COLUMNAR-BATCH
- **Class:** boundary
- **Layer:** unit
- **Content:** Verify atomic rollback of `ColumnarPacketBatch` and `ColumnarFeed` on mid-packet exceptions (leaving zero partial rows, arena bytes, or open stage state), fixed `FieldType` rejection on mismatched values, `EstimatedSizeBytes` accounting for topology rows and 64-bit info lengths without overflow, big-endian integer address ordering across boundary values for IPv4, MAC, EUI-64, IPv6, and UUID, `SelectedFields` catalog seeding, and deterministic ascending `FieldId` ordering across PBF Columnar, Parquet, and DuckDB sinks.
- **State:** active · **Status:** ✅
