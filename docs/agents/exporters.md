<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.Exporters — Agent Guide

Concise reference for calling `NetworkInspector.Exporters` and `NetworkInspector.Exporters.DuckDb` directly from .NET code.

## Package Split & Capabilities

- **`NetworkInspector.Exporters`** (standalone, pure managed .NET): 3 frame exporters (`PcapngExporter`, `BlfExporter`, `AscExporter` implementing `IFrameListener`) and 5 packet exporters (`TextExporter`, `CsvExporter`, `JsonExporter`, `PbfExporter`, `ParquetExporter` implementing `IPacketListener` + `IParseDemandSource`).
- **`NetworkInspector.Exporters.DuckDb`** (separate add-on carrying native `DuckDB.NET.Data.Full`): `DuckDbExporter` writing single-file `.duckdb` databases aligned with Parquet (`packet_id` `BIGINT`, `value_timestamp_ns` `BIGINT`, ascending `FieldId` catalog).

## Uniform Lifecycle, Errors & Limits

- **Lifecycle:** `CreateBuilder()` → `ToFile`/`ToStream`/`ToDirectory`/`ToTarget` → `With…()` → `Build()` → `OnFrame`/`OnPacket` → `OnFinish()` (idempotent; `Dispose()` delegates to `OnFinish()`). Calling `OnFinish()` with `0` items (and no fatal error or pre-open cancellation) **always** writes a valid empty file or dataset.
- **Error tolerance:** Runtime failures never throw out of `OnFrame`/`OnPacket`. `ErrorToleranceMode.Tolerant` (default) skips bad items and raises `ItemSkipped`; `Strict` raises `ItemSkipped` **once** for the triggering error and stops (`false`). Advisories never increment `SkippedCount`/`ErrorCount` and never abort `Strict`. Untrusted text echoed in errors is capped at 32 Unicode scalar values with `U+FFFD` control/bidi replacement.
- **Limits catalog:** `ExporterLimits.All` declares 6 limits (`export.maxBatchPackets`, `export.maxBatchSize` `<= 1 GiB`, `export.maxNestingDepth`, `export.maxTextLength`, `export.blfMaxContainerSize`, `export.pcapngSnapLength` default `128 MiB`) with `explicit > live Limit > default` precedence and distinct `LimitValue.Off`. Register idempotently via `ExporterLimits.Register(settings)`.

## Worked API Calls

<!-- Sync: NetworkInspector.Exporters.Tests/Shared/ExporterAgentGuideSampleTests.cs (ExporterAgentGuideSampleTests.AgentGuideExamplesExecuteAndMatchDocumentedOutputs) -->

### 1. Capture frame export (`PCAPNG` / `BLF` / `ASC`)

```csharp
using PcapngExporter pcapng = PcapngExporter.CreateBuilder()
    .ToFile(pcapngPath).WithSnapLength(LimitValue.Of(128)).Build();
foreach (Frame frame in frames) { if (!pcapng.OnFrame(frame)) break; }
pcapng.OnFinish();

using BlfExporter blf = BlfExporter.CreateBuilder()
    .ToFile(blfPath).WithTimestampTimeZone(TimeZoneInfo.Utc).Build();
using AscExporter asc = AscExporter.CreateBuilder()
    .ToFile(ascPath).WithTimestampDecimals(9).WithTimestampTimeZone(TimeZoneInfo.Utc).Build();
```

### 2. Human & interchange packet export (`Text` / `CSV` / `JSON`)

```csharp
using TextExporter text = TextExporter.CreateBuilder()
    .ToFile(txtPath).WithDetailLevel(TextDetailLevel.Standard).WithMaxTextLength(LimitValue.Of(128)).Build();
using CsvExporter csv = CsvExporter.CreateBuilder()
    .ToFile(csvPath).WithHeader(true).WithFormulaNeutralization(true).Build();
using JsonExporter json = JsonExporter.CreateBuilder()
    .ToFile(jsonPath).WithFormat(JsonExportFormat.Lines).Build();
```

### 3. Binary block export (`PBF` Standard & Columnar)

```csharp
using PbfExporter pbf = PbfExporter.CreateBuilder()
    .ToFile(pbfPath).WithFormat(PbfExportFormat.Columnar).WithCompressed(true).Build();
foreach (Packet packet in packets) { if (!pbf.OnPacket(packet)) break; }
pbf.OnFinish(); // Deterministic header (no wall-clock timestamp); valid empty PBF on 0 packets.
```

### 4. Columnar analytics export (`Parquet` & `DuckDB`)

```csharp
using ParquetExporter parquet = ParquetExporter.CreateBuilder()
    .ToDirectory(parquetDir).WithCompression(ParquetCompression.Zstd).Build();
using DuckDbExporter duckDb = DuckDbExporter.CreateBuilder()
    .ToFile(duckDbPath).WithStorageVersion(DuckDbStorageVersion.V1Dot5).Build();
foreach (Packet packet in packets) { parquet.OnPacket(packet); duckDb.OnPacket(packet); }
parquet.OnFinish(); duckDb.OnFinish(); // Shared schema: packet_id INT64/BIGINT, value_timestamp_ns.
```
