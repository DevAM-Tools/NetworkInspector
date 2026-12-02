<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Sources frame cache limits register

This register covers the tiered and disk-spilling frame cache in `NetworkInspector.Sources.Cached`.
The catalog defines the defaults, ranges, and seven help texts. The code is authoritative for the installed version.
[Catalog](../../NetworkInspector.Sources/SourcesLimits.cs) · [CachedFrameSource](../../NetworkInspector.Sources/Cached/CachedFrameSource.cs) · [Project policy](../decisions/limits-policy.md)

## User settings

`FileSourcesPlugin` registers `SourcesLimits.Cache` in `SettingScope.Profile`. Both settings default to an active,
finite value for the reference machine (8 logical processors, 16 GB RAM) and accept `off`. Users change them through
the settings file, `ni settings set`, or `--set`; library callers may also pass explicit values on
`CachedFrameSourceOptions` (which take precedence over profile defaults while unset limits follow the live holder).

| Key and class | Default and sizing basis in the catalog | Inclusive range | Effective scope and hit |
|---|---|---|---|
| `cache.memoryBudget` · RESOURCE | 256 MiB (~1.5 % of the 16 GB reference machine, matching `pcapng.maxPreloadSize`) | 1 MiB–64 GiB or `off` | Per disk-spilling `CachedFrameSource` (`EnableDiskSpill = true`). Captured at open to size RAM-first retention and the KiB-weighed 2Q working set. Exceeding the budget flushes cold sealed blocks sequentially to disk rather than stopping capture. `off` disables spilling and keeps every block in RAM. |
| `cache.maxSpillSize` · RESOURCE | 64 GiB (16× the 4 GiB RAM-only payload cap, stopping unattended captures from filling the host disk) | 16 MiB–16 TiB or `off` | Per disk-spilling `CachedFrameSource` (`EnableDiskSpill = true`). Checked through its live holder before writing each sealed block. Exceeding the ceiling sets `IsCacheCapped = true` and throws `InvalidOperationException` carrying `CoreLimitPolicy.HitMessage` on `NextFrame` while all previously published frames remain readable. `off` relies on free disk space (`IOException` caps cleanly). |

`frames.maxCachedPayload` (`4 GiB` default, declared in [`docs/limits/core.md`](core.md)) continues to cap pure in-memory
`CachedFrameSource` instances where `EnableDiskSpill` is `false`.

[Plugin registration](../../NetworkInspector.BuiltInPlugins/FileSourcesPlugin.cs) · [Options](../../NetworkInspector.Sources/Cached/CachedFrameSourceOptions.cs) · [Session binding](../../NetworkInspector.Sessions/src/Session/Session.cs)

## Representation and tuning bounds

| Location | Class and value | Reason |
|---|---|---|
| [`CachedFrameSourceOptions`](../../NetworkInspector.Sources/Cached/CachedFrameSourceOptions.cs) | TUNE. `SpillBlockSize` default `65,536` bytes (`64 KiB`), configurable `16 KiB`–`4 MiB`. | Keeps ordinary spill blocks below the .NET 85,000-byte Large Object Heap threshold while amortizing positional syscalls across hundreds of frames. Frames larger than one block still succeed in dedicated single-frame blocks. |
| [`SpillBlockFormat`](../../NetworkInspector.Sources/Cached/SpillBlockFormat.cs) | FACT. 16-byte block header (`Magic`, `UsedBytes`, `FrameCount`, `PayloadCrc32C`), 20-byte record header (`TimestampNanos`, `InterfaceId`, `LinkType`, `DataLength`). | Binary layout invariants for sequential spill blocks and CRC32C verification. |
| [`SpillThreadMemo`](../../NetworkInspector.Sources/Cached/SpillThreadMemo.cs) | TUNE. `Ways = 4` per reading thread. | Power-of-two per-thread last-block memo (matching `DecodedGroupCache` and `AscReadAhead`); eliminates shared-cache locking on sequential walks without retaining disposed sources. |
| [`TieredSpillBackend`](../../NetworkInspector.Sources/Cached/TieredSpillBackend.cs) | FACT / TUNE. KiB block weighting (`<= 2,047 GiB` representable in `TwoQueueCache`'s `int` weight budget); 25 % `A1in` / 50 % `Ghost` / 75 % `Am` shares; jumbo bypass for blocks heavier than `A1in`. | Prevents `int` weight overflow above `2 GiB` and stops one jumbo frame from flushing `A1in`. |
| [`InMemoryCacheBackend`](../../NetworkInspector.Sources/Cached/InMemoryCacheBackend.cs) | TUNE. 16,384-slot chunks (`_ChunkShift = 14`); cancellation check interval 64 in `ReadRange`. | Allocation granularity and responsiveness; does not reject valid frames. |

## Verification

[`CacheLimitsTests`](../../NetworkInspector.Sources.Tests/Cached/CacheLimitsTests.cs) checks `LimitCatalog.Check(SourcesLimits.Cache)`,
defaults, boundary values, out-of-range throws, `off`, and `BindForSession` precedence.
[`CachedFrameSourceSpillTests`](../../NetworkInspector.Sources.Tests/Cached/CachedFrameSourceSpillTests.cs) exercises
`cache.maxSpillSize + 1`, `LimitValue.Off`, and disk-full `IOException` capping.
[`SettingsDescribeTests`](../../NetworkInspector.CLI.Tests/SettingsDescribeTests.cs) verifies `ni settings describe --limits`
includes both `cache.memoryBudget` and `cache.maxSpillSize`.
