<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Guide — Random access with bounded RAM and disk spill over stream and live sources

**For:** application developers and operators · **Prerequisites:** .NET 10, [`NetworkInspector.Sources`](../../NetworkInspector.Sources/README.md) (and [`NetworkInspector.Sessions`](../../NetworkInspector.Sessions/README.md) for multi-listener sessions).

Forward-only frame sources ([`LiveSource`](../../NetworkInspector.Sources.Live/LiveSource.cs), `PcapngStreamSource`, `BlfStreamSource`, and `AscStreamSource`) yield frames once through `NextFrame`. Wrapping one in [`CachedFrameSource`](../../NetworkInspector.Sources/Cached/CachedFrameSource.cs) adds thread-safe `FrameById` and `FramesById` random access. Enabling `EnableDiskSpill` keeps captures purely in RAM while they fit inside `cache.memoryBudget`, then spills sealed 64 KiB CRC32C-verified blocks sequentially to a private temporary file up to `cache.maxSpillSize` while keeping hot working sets in a scan-resistant 2Q cache.

## Choose RAM-Only vs. Disk Spill

| Mode | Governing limits | Disk files created | Best for |
| --- | --- | --- | --- |
| RAM-only `CachedFrameSource` (`EnableDiskSpill = false`, default) | `frames.maxCachedPayload` (4 GiB default) | Never | Small/medium streams where zero-copy payload retention fits RAM |
| Disk spill below budget (`EnableDiskSpill = true`, stream `<= MemoryBudget`) | `cache.memoryBudget` (256 MiB default) | Never (lazy open) | Mixed workloads that may stay small or grow unpredictably |
| Disk spill above budget (`EnableDiskSpill = true`, stream `> MemoryBudget`) | `cache.memoryBudget` + `cache.maxSpillSize` (64 GiB default) | One exclusive `0600` / `DeleteOnClose` temp file | Multi-hour streams, `Session` UI scrolling, and `TryRestart` |
| Durable capture archiving (`PcapngExporter`, `BlfExporter`, `AscExporter`) | Exporter split/size options | Permanent capture files | Saving captures that must survive `Dispose()` or process exit |

`frames.maxCachedPayload` applies **only** to RAM-only `CachedFrameSource` (`EnableDiskSpill = false`). When `EnableDiskSpill = true`, `cache.memoryBudget` bounds resident RAM and `cache.maxSpillSize` bounds the temporary spill file. Full limit details live in [`docs/limits/sources-cache.md`](../limits/sources-cache.md); the internal algorithm is explained in [`docs/concepts.md`](../concepts.md#tiered-frame-cache-and-disk-spill).

## Steps

### 1. Wrap a forward-only stream source with disk spill

Pass [`CachedFrameSourceOptions`](../../NetworkInspector.Sources/Cached/CachedFrameSourceOptions.cs) with `EnableDiskSpill = true` to `CachedFrameSource`. Below `MemoryBudget`, no spill file is opened; above it, cold blocks flush sequentially while `FrameById` and `FramesById` stay available from any thread.

<!-- Sync: NetworkInspector.Sources.Tests/Cached/CacheGuideSamplesTests.cs (WrapStreamSourceWithDiskSpillAndReadRanges) -->
```csharp
using NetworkInspector.Core;
using NetworkInspector.Limits;
using NetworkInspector.Sources.Cached;
using NetworkInspector.Sources.Pcapng;

CachedFrameSourceOptions options = new()
{
    EnableDiskSpill = true,
    MemoryBudget = LimitValue.Of(256L << 20), // 256 MiB hot working set in RAM
    MaxSpillSize = LimitValue.Of(64L << 30),  // up to 64 GiB spilled on disk
};

using CachedFrameSource source = new(PcapngStreamSource.FromStream(captureStream), options);
FrameInterfaceRegistry registry = new();
source.Start(registry.RegisterSource(source), registry);

while (source.NextFrame() is { } frame)
{
    // Stays purely in RAM up to 256 MiB; spills 64 KiB CRC32C blocks sequentially above it.
}

Frame?[] batch = new Frame?[64];
int read = source.FramesById(0, batch);
Console.WriteLine($"Read={read} Spilling={source.IsSpillingToDisk} Spilled={source.SpilledBytes} B");
```

### 2. Attach a forward-only source to `Session` with `FrameSourceAddOptions`

`Session.TryAddFrameSource` automatically wraps forward-only sources in `CachedFrameSource`. Set `EnableDiskSpill = true` on [`FrameSourceAddOptions`](../../NetworkInspector.Sessions/src/Session/FrameSourceAddOptions.cs) so `Session` binds unset `cache.*` limits to the session stack's live profile settings and supports `TryGetPacket`, `ReadPackets`, `ValueCache`, and `TryRestart` across spilled frames.

<!-- Sync: NetworkInspector.Sessions.Tests/SessionFrameCacheTests.cs (GuideSampleSessionWithSpillingSource) -->
```csharp
using NetworkInspector.Core;
using NetworkInspector.Limits;
using NetworkInspector.Sessions;
using NetworkInspector.Sources.Cached;

FrameSourceAddOptions addOptions = new()
{
    EnableDiskSpill = true,
    SpillDirectory = spillDirectory,
    CacheOptions = new CachedFrameSourceOptions
    {
        EnableDiskSpill = true,
        MemoryBudget = LimitValue.Of(256L << 20),
    },
};

session.TryAddFrameSource(forwardOnlySource, addOptions, out FrameSourceInfo? info, out SessionFailure? failure);
session.TryStart(out _);
session.WaitForCompletion();
// Session.Shutdown() disposes the wrapper and deletes the temporary spill file automatically.
```

### 3. Size `cache.memoryBudget`, `cache.maxSpillSize`, and `SpillBlockSize`

| Workload | `cache.memoryBudget` | `cache.maxSpillSize` | `SpillBlockSize` |
| --- | --- | --- | --- |
| CAN / control bus stream | `64 MiB`–`256 MiB` (default) | `4 GiB`–`16 GiB` | `64 KiB` (default) |
| 1 Gbps live or stream inspection | `256 MiB`–`1 GiB` | `64 GiB` (default)–`256 GiB` | `64 KiB` (default) |
| 10 Gbps burst or jumbo-frame capture | `1 GiB`–`4 GiB` | `256 GiB`–`1 TiB` | `256 KiB`–`1 MiB` |

Override the profile defaults persistently with `ni settings set` or for one run with `--set`:

```sh
ni settings set cache.memoryBudget 1GiB
ni settings set cache.maxSpillSize 256GiB
ni settings describe --limits
```

### 4. Monitor cache efficiency at runtime

Inspect the lock-free diagnostic properties on `CachedFrameSource` without attaching a debugger:

- `IsSpillingToDisk` — `false` while the capture fits inside `cache.memoryBudget`, `true` once the first block flushes to disk.
- `ResidentPayloadBytes` — approximate bytes currently held in RAM (active block + unspilled blocks or 2Q working set).
- `SpilledBytes` — total serialized block bytes written to the temporary spill file.
- `EstimatedIndexBytes` — compact `PackedLongSequence` + block directory footprint (typically `< 2 B/frame`).
- `CacheHitCount` / `CacheMissCount` — shared 2Q cache hits vs. positional disk fills (sequential same-block reads are served directly from the lock-free per-thread memo).

## Verify

Run the compiled guide sample tests and cache suite in Release:

```sh
dotnet test --project NetworkInspector.Sources.Tests/NetworkInspector.Sources.Tests.csproj -c Release --treenode-filter "/*/*/CacheGuideSamplesTests/*"
dotnet test --project NetworkInspector.Sessions.Tests/NetworkInspector.Sessions.Tests.csproj -c Release --treenode-filter "/*/*/SessionFrameCacheTests/GuideSampleSessionWithSpillingSource"
```

Expected: all tests pass with `0` warnings and leave zero temporary spill files behind.

## Troubleshoot

| Symptom | Cause | Fix |
| --- | --- | --- |
| `InvalidOperationException` naming `frames.maxCachedPayload` | `EnableDiskSpill` is `false` (RAM-only default) | Set `EnableDiskSpill = true` on `CachedFrameSourceOptions` or `FrameSourceAddOptions` so excess blocks spill under `cache.memoryBudget` / `cache.maxSpillSize`. |
| `InvalidOperationException` naming `cache.maxSpillSize` | Temporary spill file reached the configured disk ceiling (default `64 GiB`) | Raise `cache.maxSpillSize` via `ni settings set` / `--set` / `CachedFrameSourceOptions.MaxSpillSize`, or export directly with `PcapngExporter` when random access is unnecessary. |
| `InvalidOperationException` wrapping `IOException` (disk full) | Target volume ran out of free space | Point `SpillDirectory` to a volume with sufficient SSD/NVMe space; all frames published before the error remain readable via `FrameById`. |
| High `CacheMissCount` during repeated UI or filter passes | Active working set exceeds `cache.memoryBudget` | Increase `cache.memoryBudget`; one-time linear scans already pass through `A1in` without evicting hot `Am` blocks. |
| `ArgumentException` on `SpillDirectory` | Path is blank, contains control/invalid characters, or points to an existing regular file | Supply a valid directory path (or leave `null` for the default temp spill folder). |
| `FrameById` returns `null` for a previously captured spilled frame | `SpillBlockFormat` CRC32C check failed closed due to storage corruption or truncation | Place `SpillDirectory` on reliable local storage instead of removable or unstable network shares. |
