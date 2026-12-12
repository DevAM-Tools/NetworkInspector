<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Frames, interface registry, and contracts — reference

Exact rules, grammar, constants, and contract semantics for frames, the interface registry, and public source/exporter
contracts in `NetworkInspector.Core`. Requirements: [packet](../../spec/requirements/packet.md), [stack](../../spec/requirements/stack.md).

## Export entry name grammar

| Rule | Specification |
|------|---------------|
| `ExportEntryName.Main` | Represents the single output of a single-file format (`IsMain = true`, `Text = ""`, `ToString() = "(main)"`); cannot be created from `""` |
| Named entry separator | Forward slash `/`; empty segments (leading `/`, trailing `/`, `//`) refused (`"Entry name '{text}' has an empty segment."`) |
| Empty string | Refused (`"An entry name must not be empty."`) |
| Segment length | `1` to `255` characters (`MaxSegmentLength = 255`, NTFS/ext4/APFS component limit) |
| Allowed characters | Strictly lower-case ASCII `a`–`z`, `0`–`9`, `_`, `-`, `.` (no uppercase, spaces, `\`, `:`, or control characters) |
| Leading / trailing dot | Refused (`"."`, `".."`, `".hidden"`, `"a."`) |
| Reserved device stems | Part of any segment before its first `.` must not be `con`, `prn`, `aux`, `nul`, `com0`–`com9`, or `lpt0`–`lpt9` (enforced on all OSes) |
| Equality | Ordinal comparison on `Text`; `Main` equals only `Main` |

## Frame slab allocator parameters

| Constant | Value | Meaning |
|----------|-------|---------|
| Off sentinel | `0` | Disables slab allocation (standalone per-frame allocations) |
| `MinSlabSize` | `1,024` bytes (`1 KiB`) | Smallest accepted non-zero slab size |
| `MaxSlabSize` | `16,777,216` bytes (`16 MiB`) | Largest accepted slab size (bounds worst-case slab pinning by one held frame) |
| `BypassDivisor` | `4` | Frames with `length > slabSize / 4` bypass the slab and get a standalone allocation |

## Frame interface registry admission and limit hit

| Event | Behavior |
|-------|----------|
| Blank or control-character `uiName` | Refused (`InvalidUiNameRegistrationException`) before touching registry state |
| Invalid `description` (control char other than `\n`, `\r`) | Refused (`ArgumentException`) before touching registry state |
| Invalid or unregistered `sourceId` | Refused (`NotFoundRegistrationException`: `"Frame source ID {id} is not registered."`) — no orphan interfaces |
| `frames.maxInterfaces` hit (`count >= effective.Ceiling`) | Refused with `InvalidOperationException` carrying the `frames.maxInterfaces` hit sentence (`"Maximum frame interface count exceeded: the registry already holds {count} interfaces"`) using one immutable snapshot of the live limit |
| Unregistered interface on `Frame.Create` | Returns `ParseResult<Frame>` failure with `ParseError.Custom("frame", "Interface ID {interfaceId} is not registered in the FrameInterfaceRegistry")`; `FrameInterfaceId.Invalid` succeeds without registry lookup |
| Shared registry limit ownership | Standalone registry uses default core limits; the last successfully built `Stack` on a shared registry binds its live `frames.maxInterfaces` and `frames.maxCachedPayload` holders |

## Source, listener, and exporter contract summary

| Contract | Threading | Key lifecycle / behavior rules |
|----------|-----------|--------------------------------|
| `IExportTarget` | Sequential calls, no thread affinity | Opens write-only non-seekable streams via `TryOpenEntry`; expected failures return `false` + 1-sentence reason; never blocks waiting for another entry to close |
| `IFrameSource` | `Start`/`NextFrame` single-threaded; `IsRunning` thread-safe | `Start` once (throws on restart/disposed); `NextFrame` returns `null` at EOF/stop and releases reading resources; `EstimatedFrameCount` optional `int?` |
| `IRandomAccessFrameSource` | Thread-safe (`TryGetFrame`, `GetFramesById`) | `GetFramesById` writes every slot in caller span (no stale entries), checks `CancellationToken` before first ID and at least every 64 IDs, returns found count |
| `IFrameSourceStatistics` | Thread-safe reads, monotonic | 64-bit `ReadFrameCount`, saturating `SkippedFrameCount`, saturating `ErrorCount`, `HasErrors = ErrorCount > 0` |
| `IErrorTolerantFrameSource` | `ErrorTolerance` mutable anytime; `FrameSkipped` synchronous | Default `Tolerant`; in `Strict`, returns all frames before first recoverable error in file order, notifies `FrameSkipped` once, stops sequential reading while preserving random access |
| `FileSourceOptions` | Immutable options | `ScanMode`, `PreloadBudget` (`long?`, `null` = never preload), `ErrorTolerance` (default `Tolerant`) |
| `IFrameListener` / `IPacketListener` | Single-threaded sequential | `OnFrame`/`OnPacket` returns `false` to unsubscribe; `OnFinish` called once after last item, idempotent if called again |
| `IParseDemandSource` | Stable for consumer lifetime | Default demand when unimplemented: `FieldTree` for packet listener, `FramesOnly` for frame listener |
| `IExporterStatistics` / `IExportByteProgress` | Single-threaded | Saturating 32-bit `int` `WrittenCount`, `SkippedCount`, `ErrorCount`, `HasErrors`, `IsFinished`; 64-bit `long EstimatedOutputBytes` monotonic in-memory counter (no filesystem probe) |
| `IErrorTolerantExporter` | Single-threaded | Default `Tolerant` (skips recoverable item, counts, notifies `ItemSkipped`); `Strict` notifies `ItemSkipped` once for the triggering error and aborts immediately; non-fatal advisories do not abort `Strict`; fatal I/O aborts in both modes |
