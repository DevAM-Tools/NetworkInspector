<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.Sources — Agent Guide

Concise reference for calling `NetworkInspector.Sources` directly from .NET code.

## Capabilities & Error Conventions

- **Uniform source contracts:** File and stream readers for PCAP/PCAPNG (`PcapngSource`, `PcapngStreamSource`), Vector BLF (`BlfSource`, `BlfStreamSource`), Vector ASC (`AscSource`, `AscStreamSource`), tiered RAM/disk cache (`CachedFrameSource`), and synthetic traffic (`RandomFrameSource`) implement `IFrameSource`, `IErrorTolerantFrameSource`, and (for file/cached/random sources) `IRandomAccessFrameSource`.
- **Failure semantics:** Option-range violations throw `ArgumentOutOfRangeException` naming the limit key and range; corrupt headers throw `PcapException` / `BlfException`; cancelled or disposed calls throw `OperationCanceledException` / `ObjectDisposedException`. Recoverable per-record faults raise `FrameSkipped` (`ErrorToleranceMode.Tolerant` skips and continues; `Strict` aborts after the report).
- **Limits catalog:** `SourcesLimits.All` exposes 18 limits across `SourcesLimits.Asc`, `Pcapng`, `Blf`, and `Cache` with uniform precedence (`explicit option > LiveLimits > catalog default`). `*.maxReportedSkips` caps individual `FrameSkipped` reports at `N + 1` summary while keeping exact total counts.

## Worked API Calls

<!-- Sync: NetworkInspector.Sources.Tests/Shared/SourcesContractAndGuideTests.cs (SourcesContractAndGuideTests.AgentGuideWorkedExamplesExecuteCleanly) -->
1. **PCAPNG random-access read:** Open a capture with `PcapngSource.Open(path, new PcapngSourceOptions { ScanMode = ScanMode.Lazy })` (or `FromData`), register the source on `FrameInterfaceRegistry`, call `Start(sourceId, registry)`, drain frames via `NextFrame()`, and re-read frames thread-safely via `FrameById(id)` or `FramesById(first, buffer)`.
2. **BLF / ASC stream read:** Wrap any readable `Stream` in `BlfStreamSource.FromStream(stream, "capture.blf", options: new BlfSourceOptions { ErrorTolerance = ErrorToleranceMode.Tolerant })` or `AscStreamSource.FromStream(stream, "capture.asc", options: new AscSourceOptions { UiName = "capture.asc" })`, subscribe to `FrameSkipped`, call `Start(sourceId, registry)`, and iterate `NextFrame()`.
3. **Disk-spilling cache wrap:** Wrap a forward-only stream source in `new CachedFrameSource(inner, new CachedFrameSourceOptions { EnableDiskSpill = true, SpillDirectory = spillDir, MemoryBudget = LimitValue.Of(1L << 20) })`, read sequentially via `NextFrame()`, and perform random lookups via `TryFrameById(id, out Frame? frame, out bool corrupted)` (checking `CorruptedBlockCount`).
