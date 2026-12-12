<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Exporters (shared core, targets, pipeline, content, columnar model, and limits)

**Purpose:** Provide high-throughput, hardened frame and packet exporters across capture formats (PCAPNG, Vector BLF,
Vector ASC), human/interchange formats (Text, CSV, JSON), and binary/columnar formats (PBF, Parquet, DuckDB) behind
Core's uniform `IFrameListener`, `IPacketListener`, `IErrorTolerantExporter`, `IParseDemandSource`, and `IExportTarget`
contracts.
**Consumers:** Library developer (exports frames or parsed packets to files, streams, stdout, memory targets, or
directories with deterministic valid empty outputs, uniform error handling, and tree-free selected-fields pipelines) ·
Contract author (implements custom `IExportTarget` sinks or new export formats reusing `ExportContent`,
`ExportFieldCollector`, `ColumnarPacketBatch`, and `BatchWriterPipeline<TBatch>`) · Data reader (opens exported files
in Wireshark, Vector tools, spreadsheets, JSON/PBF readers, DuckDB, or Parquet query engines with exact typed schemas) ·
Operator (configures every export trust-boundary limit through `ExporterLimits` / `ISettingsManager` and receives
actionable limit-hit messages).
**Not for:** Capture file or live interface reading (covered by [sources](sources.md) and [live](live.md)), protocol
dissection (covered by `NetworkInspector.Protocols`), display-filter evaluation (covered by [filter](filter.md)), or UI
orchestration.

## User stories

- As a library developer, I depend on `NetworkInspector.Exporters` for all eight managed formats (PCAPNG, BLF, ASC,
  Text, CSV, JSON, PBF, Parquet) without pulling native DuckDB binaries, opting into `NetworkInspector.Exporters.DuckDb`
  only when writing `.duckdb` databases. → REQ-EXPORTERS-STANDALONE
- As a pipeline operator, I rely on every exporter always creating a valid empty output on `OnFinish()` when zero items
  matched a filter, reporting consistent statistics and sanitized errors without crashing. →
  REQ-EXPORTERS-UNIFORM-API, REQ-EXPORTERS-ERRORS
- As an operator, every export trust-boundary bound (batch size, packet count, nesting depth, text length, BLF container
  size, PCAPNG snap length) is declared once with a safe default, hard range, distinct `off` state, and explicit-over-live
  precedence. → REQ-EXPORTERS-LIMIT-CATALOG
- As an analytics user, I export only selected fields without building a field tree, or export full hierarchies with
  opt-in frame bytes and derived buffers into deterministic columnar batches shared across PBF, Parquet, and DuckDB. →
  REQ-EXPORTERS-CONTENT-SHAPES, REQ-EXPORTERS-COLUMNAR-BATCH

### Packaging, uniform lifecycle, error contract, and limits catalog

- **REQ-EXPORTERS-STANDALONE** — The exporters family shall split into two .NET packages reflecting native-binary
    boundaries:
    (a) `NetworkInspector.Exporters` containing the eight pure-managed exporters (`PcapngExporter`, `BlfExporter`,
    `AscExporter`, `TextExporter`, `CsvExporter`, `JsonExporter`, `PbfExporter`, and `ParquetExporter` over pure-managed
    `Parquet.Net`) plus shared `Targets`, `Writing`, `Content`, `Columnar`, and `ExporterLimits`, depending exclusively
    on `NetworkInspector.Core` (and its transitive foundation packages), `Parquet.Net`, and the .NET runtime with zero
    platform-specific native binaries and zero references to `NetworkInspector.Protocols`,
    `NetworkInspector.Sources.Live`, `NetworkInspector.Exporters.DuckDb`, `NetworkInspector.Filter`,
    `NetworkInspector.Sessions`, or UI packages; and
    (b) `NetworkInspector.Exporters.DuckDb` containing `DuckDbExporter` and `DuckDbBulkWriter`, depending on
    `NetworkInspector.Exporters` and `DuckDB.NET.Data.Full` so native DuckDB runtimes remain opt-in. Neither assembly
    shall expose test-only hooks on production types.
  - **Done when:** Assembly inspection tests verify exact assembly references for `NetworkInspector.Exporters` and
    `NetworkInspector.Exporters.DuckDb`, confirm zero native runtime dependencies in `NetworkInspector.Exporters`, zero
    reverse dependency on `NetworkInspector.Exporters.DuckDb`, and zero test-only production mutators.
  - **State:** active · **Met:** ✅
  - **Built in:** [`NetworkInspector.Exporters.csproj`](../../NetworkInspector.Exporters/NetworkInspector.Exporters.csproj), [`NetworkInspector.Exporters.DuckDb.csproj`](../../NetworkInspector.Exporters.DuckDb/NetworkInspector.Exporters.DuckDb.csproj)
  - **Proof:** test

- **REQ-EXPORTERS-UNIFORM-API** — Every exporter across all nine formats shall expose one consistent builder and
    push-based lifecycle contract ([exporters reference § Uniform exporter contract](../../docs/reference/exporters.md#uniform-exporter-contract)):
    a nested sealed fluent `Builder` (private exporter constructor, `CreateBuilder()` factory) throwing
    `InvalidOperationException` on missing output and `ArgumentException`/`ArgumentOutOfRangeException` on invalid
    configuration at `Build()`, supporting `WithUiName` (rejecting null/empty/whitespace), `WithDescription(string?)`,
    `WithCancellationToken`, `WithTargetPacketCount`/`WithTargetFrameCount` (`0..ArrayIndexIdRange.MaxCount`, `0` =
    unlimited), and `WithLimits(ExporterLimits)`; lazy output opening on the first accepted item or during `OnFinish()`;
    **always creating a valid empty output on `OnFinish()` when `WrittenCount == 0` and no fatal error (including
    packet-0 `StackMismatch`) or pre-open cancellation occurred** (an all-skipped `Tolerant` export has no fatal error
    and does create a valid empty output) so downstream pipelines never branch on missing files; single-use idempotent
    `OnFinish()` (`Dispose()` delegates to `OnFinish()`) running every release step through `ExporterFinish.Run`
    (reporting logical finalization failures via `ItemSkipped` and `ErrorCount` and throwing `AggregateException` only if
    one or more release steps failed); post-finish refusal (`OnPacket`/`OnFrame` returns `false` immediately); compound
    `IsFinished` (`_Finished || _HasError || _CancellationToken.IsCancellationRequested || targetReached`);
    single-threaded sequential caller contract; and saturating `IExporterStatistics` / `IExportByteProgress` counters
    (`int` counts matching `NetworkInspector.Core`, `long EstimatedOutputBytes`).
  - **Done when:** `ExporterContractTests` runs identically across all nine exporters verifying mandatory output refusal,
    `UiName`/`Description` defaults and overrides, cancellation, target count, idempotent double `OnFinish()`/`Dispose()`,
    post-finish refusal, valid empty output creation on zero items, `IsFinished` transitions, and statistics.
  - **State:** active · **Met:** ✅
  - **Built in:** [`NetworkInspector.Exporters`](../../NetworkInspector.Exporters/), [`NetworkInspector.Exporters.DuckDb`](../../NetworkInspector.Exporters.DuckDb/), [`ExporterFinish.cs`](../../NetworkInspector.Exporters/ExporterFinish.cs)
  - **Proof:** test

- **REQ-EXPORTERS-ERRORS** — Every exporter shall implement the uniform `IErrorTolerantExporter` diagnostics contract
    ([exporters reference § Error model](../../docs/reference/exporters.md#error-model)):
    (a) runtime item, start, finish, and stack-mismatch failures never propagate exceptions out of `OnPacket`/`OnFrame`
    and are classified by `ExportErrorKind` (`UnsupportedType`, `MalformedData`, `SerializationError`,
    `CompressionFallback`, `IoError`, `Other`, `StackMismatch`);
    (b) in `ErrorToleranceMode.Tolerant` (default), skippable item errors increment `ErrorCount` and `SkippedCount`
    (saturating), invoke `ItemSkipped`, and return `true`; non-fatal advisories (such as timestamp clamping, omitted
    oversized PCAPNG options, or truncated capture frames) invoke `ItemSkipped` once per advisory scope without
    incrementing `SkippedCount` or `ErrorCount`; fatal start, finish, and `StackMismatch` errors latch `_HasError`,
    increment `ErrorCount`, invoke `ItemSkipped`, and return `false`;
    (c) in `ErrorToleranceMode.Strict`, the first triggering item or fatal error latches `_HasError`, increments
    `ErrorCount` (and `SkippedCount` for an item error), **invokes `ItemSkipped` for that triggering error**, and
    immediately returns `false`; non-fatal advisories do not abort `Strict`;
    (d) **every exporter reports the 0-based offered input index (`_InputIndex`)** as `ExportErrorEventArgs.ItemIndex`
    on all item, start, stack-mismatch, and finish errors;
    (e) every catalog-bound or field-selection exporter validates `StackMismatch` **before** lazily opening output on
    packet 0; and
    (f) every diagnostic message formats a culture-independent single-line English string capping echoed untrusted text
    to at most 32 Unicode scalar values (`…` when longer), replacing `Cc`, `U+2028`, `U+2029`, and bidirectional controls
    (`U+202A`–`U+202E`, `U+2066`–`U+2069`) with `U+FFFD`, and exposing zero raw captured payloads.
  - **Done when:** Tests across all nine exporters trigger start, item, advisory, `StackMismatch` (including packet 0),
    and finish errors in both `Tolerant` and `Strict` modes, asserting exact `ItemSkipped` invocation, uniform
    `_InputIndex`, zero file creation on packet-0 `StackMismatch`, and sanitized single-line English messages.
  - **State:** active · **Met:** ✅
  - **Built in:** [`IErrorTolerantExporter.cs`](../../NetworkInspector.Core/Interfaces/IErrorTolerantExporter.cs), [`ExportErrorText.cs`](../../NetworkInspector.Exporters/ExportErrorText.cs)
  - **Proof:** test

- **REQ-EXPORTERS-LIMIT-CATALOG** — `NetworkInspector.Exporters` shall publish `ExporterLimits` declaring all six
    trust-boundary export limits with exact units, safe defaults, inclusive hard ranges, distinct `Off` support (never
    using `0` to mean off), and complete seven-part `LimitTexts` with concrete numeric examples per
    [exporters reference § Exporters limit catalog](../../docs/reference/exporters.md#exporters-limit-catalog):
    `export.maxBatchPackets` (default `50,000`, range `1..=2,147,483,647`, `AllowOff = true`, `Count`),
    `export.maxBatchSize` (default `16 MiB`, range `1 B..=1 GiB`, `AllowOff = true`, `Bytes`),
    `export.maxNestingDepth` (default `16`, range `1..=1,024`, `AllowOff = true`, `Count`),
    `export.maxTextLength` (default `256`, range `1..=16,777,216`, `AllowOff = true`, `Count`),
    `export.blfMaxContainerSize` (default `10 MiB`, range `64 KiB..=64 MiB`, `AllowOff = false`, `Bytes`), and
    `export.pcapngSnapLength` (default `128 MiB` = `134,217,728 B`, aligned with `pcapng.maxBlockSize` so ordinary
    captures are never silently truncated while staying within `REQ-LIMIT-RANGE` finite defaults, range
    `1 B..=2,147,483,612 B`, `AllowOff = true` where `LimitValue.Off` writes IDB `snaplen = 0`, `Bytes`);
    passing `LimitCatalog.Check` with zero duplicate keys, supporting idempotent registration on `ISettingsManager`,
    enforcing uniform precedence (`explicit builder value > bound live Limit > catalog default`), strictly honoring
    `LimitValue.Off` without falling back to defaults (when both `export.maxBatchPackets` and `export.maxBatchSize` are
    `Off`, accumulation continues until `OnFinish()` subject to wire block ceilings such as PBF's `int.MaxValue` block
    size, flushing before overflow or failing cleanly if a single packet exceeds the ceiling), and enforcing
    `export.maxNestingDepth` **iteratively** (never recursively) across **all five** hierarchy exporters (`PbfExporter`
    Standard, `JsonExporter`, `TextExporter`, `CsvExporter`, and `ColumnarPacketBatch`): on hitting the depth ceiling,
    each hierarchy exporter reports `ExportErrorKind.MalformedData` using `HitMessage` (`export.maxNestingDepth`),
    truncating deeper subtrees and continuing in `Tolerant` mode (once per block in PBF Standard, once per packet in
    JSON/Text/CSV/Columnar) and dropping the affected block/packet and aborting in `Strict` mode.
  - **Done when:** `LimitCatalog.Check` passes on `ExporterLimits.All`, double registration on `SettingsManager` is
    idempotent, setting each `AllowOff = true` limit to `LimitValue.Off` disables the bound (never falling back to
    defaults), explicit builder options override bound live limits, out-of-range explicit values throw
    `ArgumentOutOfRangeException` naming key and range, and a 40-level nested tree exercises `export.maxNestingDepth`
    (both bounded and `Off`) identically and non-recursively across PBF Standard, JSON, Text, CSV, and Columnar
    exporters.
  - **State:** active · **Met:** ✅
  - **Built in:** [`ExporterLimits.cs`](../../NetworkInspector.Exporters/ExporterLimits.cs), [`FieldTreeCursor.cs`](../../NetworkInspector.Exporters/FieldTreeCursor.cs)
  - **Proof:** test

### Output targets, batch writing, content shapes, and shared columnar batch

- **REQ-EXPORTERS-TARGETS** — Every exporter except `DuckDbExporter` (whose native engine owns a local database file)
    shall write through Core's `IExportTarget` contract opening named forward-only, write-only `Stream` entries
    (`ExportEntryName.Main` for single-file formats; table entries for `ParquetExporter`) without requiring seekability
    except where a format's optional header patch probes `CanSeek`:
    (a) `FileExportTarget` (4 MiB `BufferedStream` over `FileStream`, capturing `Path.GetFullPath` at construction),
    `DirectoryExportTarget` (rejecting path traversal, rooted segments, and duplicate opens while removing failed opens
    so clean retry semantics hold uniformly across `FileExportTarget` and `DirectoryExportTarget`),
    `StreamExportTarget` (non-closing for caller-owned streams, closing for owned stdout), and an explicit
    `FlushPerItem` capability on `ExportOutput` (set for stdout and configurable without concrete type sniffing);
    (b) `DirectoryExportTarget` shall reject symbolic links (`EnsureUnlinked`) on its root directory, every relative
    path segment below the root, and the target file; `FileExportTarget` shall reject symbolic links on the target file
    and its immediate parent directory without rejecting OS ancestor symlinks such as `/tmp` or `/var`, returning a clean
    `false` failure message instead of following a link.
  - **Done when:** Unit and integration tests verify forward-only non-seekable `IExportTarget` writes across all eight
    target-based formats, symlink refusal in both `FileExportTarget` and `DirectoryExportTarget` (while succeeding under
    OS temp directories), full-path pinning across working-directory changes, failed-open retry consistency, and
    explicit `FlushPerItem` flushing.
  - **State:** active · **Met:** ✅
  - **Built in:** [`ExportOutput.cs`](../../NetworkInspector.Exporters/ExportOutput.cs), [`FileExportTarget.cs`](../../NetworkInspector.Exporters/Targets/FileExportTarget.cs), [`DirectoryExportTarget.cs`](../../NetworkInspector.Exporters/Targets/DirectoryExportTarget.cs), [`StreamExportTarget.cs`](../../NetworkInspector.Exporters/Targets/StreamExportTarget.cs)
  - **Proof:** test

- **REQ-EXPORTERS-BATCH-PIPELINE** — Batching exporters (`BlfExporter`, `PbfExporter`, `ParquetExporter`,
    `DuckDbExporter`) shall share `BatchWriterPipeline<TBatch>`:
    (a) supporting `ExportWriteMode.Background` (dedicated named writer thread holding at most two batches with bounded
    `BatchHandOff<TBatch>` backpressure and zero per-packet locking) and `ExportWriteMode.Synchronous` (inline write on
    the caller thread holding one batch);
    (b) lazy allocation creating neither batches nor a writer thread until first use, and starting no thread for exports
    shorter than one batch;
    (c) never throwing or invoking `ItemSkipped` from the writer thread: a failed batch write resets the batch, enqueues
    one `LostBatch` record carrying its packet count, first input index, and error details, keeps `_HasLost` true until
    `_Lost` is completely drained (even if a caller stops after draining one entry), and lets the caller thread subtract
    lost items from `WrittenCount`, add them to `SkippedCount`, increment `ErrorCount`, and raise one `ItemSkipped`
    event;
    (d) `Complete()` flushes the final partial batch and joins the writer thread before the exporter writes its trailer,
    catalog, or header patch; and `Dispose()` releases every allocated batch and `_HandOff` with per-resource exception
    isolation (aggregating exceptions so one failing batch never leaks remaining batches) using `System.Threading.Lock`
    for internal progress synchronization.
  - **Done when:** Tests verify identical output between `Background` and `Synchronous` modes, zero-thread completion
    for single-batch exports, exact counter rollback and `ItemSkipped` reporting on writer failures, `_HasLost` staying
    true across partial multi-lost-batch drains, and leak-free disposal when one batch throws during `Dispose()`.
  - **State:** active · **Met:** ✅
  - **Built in:** [`BatchWriterPipeline.cs`](../../NetworkInspector.Exporters/Writing/BatchWriterPipeline.cs), [`BatchHandOff.cs`](../../NetworkInspector.Exporters/Writing/BatchHandOff.cs)
  - **Proof:** test

- **REQ-EXPORTERS-CONTENT-SHAPES** — All packet exporters (`Text`, `CSV`, `JSON`, `PBF`, `Parquet`, `DuckDB`) shall
    share one immutable `ExportContent` model controlling `Shape` (`ExportShape.Hierarchy`, `AllFields`,
    `SelectedFields`), optional `Fields: FieldSelection?`, and boolean flags `Info` (default `true`), `FrameBytes`
    (default `false`), `Buffers` (default `false`), `CustomRepresentation` (default `true`), and `CustomText` (default
    `true`) ([exporters reference § Content shapes and parse demand](../../docs/reference/exporters.md#content-shapes-and-parse-demand)):
    (a) `FieldSelection.TryCreate` resolves requested field names against one `Stack`, rejecting empty selections,
    unknown names, container (`FieldType.None`) fields, and duplicate names with a `FieldSelectionError` whose echoed
    name is sanitized and capped to 32 Unicode scalar values;
    (b) `Occurrences` (`All` default, `First`, `Last`) controls multi-occurrence capture per packet (`occurrence` 0, 1, …
    in parse order; `Last` rewrites as occurrence 0);
    (c) every packet exporter declares its exact `ParseDemand` (`FieldTree` for `Hierarchy`, tree-free observer for
    `SelectedFields` and `AllFields`, packet-level for CSV packet rows) and implements the commit rule: staged observer
    entries live in `RowFieldStage` or `ColumnarPacketBatch`, `EndPacket()` eagerly settles custom texts, custom
    representations, **and deferred `FieldType.String` values** (failing cleanly on formatter errors without writing
    `LazyString.FormatFailedText`), `AddValue()` guards `StageState.Open`, `OnPacket()` commits only a matching packet
    ID (discarding filter-rejected packets automatically), and tree packets passed directly walk through the same
    `ExportFieldCollector` producing bit-identical values and occurrences;
    (d) a hierarchy packet without a field tree (`!packet.HasFieldTree`) is skipped explicitly with
    `ExportErrorKind.SerializationError` and `"Skip packets cannot be exported (HasFieldTree is false)."`;
    (e) `CustomRepresentation` and `CustomText` are written only when a dissector explicitly set them (preserving
    absent vs present empty string `""` and never writing default text into custom-text slots); and
    (f) `FrameBytes` and additional `Buffers` (indices `1..=255`, read via `PacketBuffers.Get` reporting missing
    in-range buffers as a broken invariant) are strictly opt-in and never alter field rows, topology, catalog, or
    protocols.
  - **Done when:** Equivalence tests prove identical field values, occurrence numbers, text presence (absent vs `""` vs
    set), deferred-string fault handling, frame bytes, and derived buffers across tree-free observer and field-tree
    feeds for every packet exporter and all three shapes.
  - **State:** active · **Met:** ✅
  - **Built in:** [`ExportContent.cs`](../../NetworkInspector.Exporters/Content/ExportContent.cs), [`FieldSelection.cs`](../../NetworkInspector.Exporters/Content/FieldSelection.cs), [`RowFieldStage.cs`](../../NetworkInspector.Exporters/Content/RowFieldStage.cs), [`ExportFieldCollector.cs`](../../NetworkInspector.Exporters/Content/ExportFieldCollector.cs)
  - **Proof:** test

- **REQ-EXPORTERS-COLUMNAR-BATCH** — The three columnar analytics formats (`PbfExporter` Columnar, `ParquetExporter`,
    `DuckDbExporter`) shall share `ColumnarPacketBatch`, `FieldColumnBag`, `BatchByteArena`, `TopologyNode`,
    `FieldCatalogEntry`, `ProtocolCatalogEntry`, and `ExportInfo` (`layout_version = "1"`):
    (a) packet addition and staging commit are strictly all-or-nothing (on any error during tree walk, staging, or
    type mismatch, `ColumnarFeed` / `ColumnarPacketBatch` rolls back rows, topology, catalog additions, arena bytes, and
    open stage state so the batch remains valid for subsequent packets);
    (b) each field bag fixes its `FieldType` from the registered `FieldInfo` (rejecting mismatched values as a
    broken-invariant packet rollback);
    (c) `EstimatedSizeBytes` accounts for packet columns, frame bytes, derived buffers, field bags, **and topology
    rows** using overflow-safe 64-bit arithmetic;
    (d) the five address types are stored as unsigned big-endian integers whose numeric order equals address order
    (`IPv4Address` as `uint`, `MacAddress` 48-bit and `Eui64` 64-bit as `ulong`, `IPv6Address` and `Uuid` as `High`/`Low`
    `ulong` halves or native 128-bit in DuckDB);
    (e) `SelectedFields` seeds the catalog up front so absent selected fields remain visible in metadata; and
    (f) all sinks emit `catalog` rows and `FieldColumn` blocks in **deterministic ascending `FieldId` order** so exports
    are reproducible across runs and platforms.
  - **Done when:** Tests verify atomic rollback on mid-packet failures (including `ColumnarFeed` exceptions), topology
    and 64-bit info byte accounting in `EstimatedSizeBytes`, exact boundary address integer encodings across all five
    address types, and deterministic ascending `FieldId` ordering in PBF Columnar, Parquet, and DuckDB outputs.
  - **State:** active · **Met:** ✅
  - **Built in:** [`ColumnarPacketBatch.cs`](../../NetworkInspector.Exporters/Columnar/ColumnarPacketBatch.cs), [`ColumnarFeed.cs`](../../NetworkInspector.Exporters/Columnar/ColumnarFeed.cs), [`FieldColumnBag.cs`](../../NetworkInspector.Exporters/Columnar/FieldColumnBag.cs)
  - **Proof:** test
