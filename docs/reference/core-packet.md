<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Core packet reference

Exact parse validation precedence, recycle rules, buffer table rules, error recording, lazy materialization rules, and
deferred value-cache hook ordering for core packets in `NetworkInspector.Core`.

## Parse validation precedence

1. **Null/guard checks (throw `ArgumentNullException`/`ArgumentException` before mutating state):**
   - `stack` is `null`, or any `ParseObserver` entry in `options.Observers` has a `null` `Observer`.
2. **Expected `ParseFailure` checks (in exact order; recycle target untouched on any failure):**
   - Invalid `PacketId` → `ParseFailure.InvalidPacketId`.
   - *(Recycle API only)* `recycle.Stack` differs from `stack` and does not share the same `FrameInterfaceRegistry` identity → `ParseFailure.StackMismatch`.
   - Invalid `Frame` or mismatched `FrameInterfaceRegistry` identity → `ParseFailure.InvalidFrame` / `ParseFailure.RegistryMismatch`.
   - Invalid `FieldTreeMode` → `ParseFailure.InvalidFieldTree`.
   - `options.Cache` belongs to a different stack → `ParseFailure.CacheStackMismatch`.
   - `options.Index` belongs to a different stack → `ParseFailure.IndexStackMismatch`.
   - `stack.WouldJump(id)` → `ParseFailure.ParseIdGap`.
   - *(Recycle API only)* unfinalized packet or writer held by the same thread → `ParseFailure.NotFinalized`; writer held by another thread on a finalized packet → `ParseFailure.MaterializerActive`.

## Parse lifecycle and hook ordering

1. `Stack.ObserveParse(id)` classifies first parse (`replay = false`) vs replay (`replay = true`).
2. `PacketIndex.TryBeginPacket(id)` runs only when `!replay` and an index is supplied; when indexing starts, the synthetic `root` field's index group is recorded eagerly.
3. `ValueCache` attaches only when supplied and `(!replay || recordOnReplay)`; if attached, notes the packet and (when configured to record root presence) records root field presence before any children.
4. `BeginPacket(id, timestamp)` runs in observer order for every observer whose watch is not `FieldWatch.None`, stopping on first exception.
5. If no observer failed in `BeginPacket`, the `packet` protocol executes over the frame payload.
6. Field-commit notification order for every appended/inserted field:
   - Link slot (and lazy registration, if lazy) into tree.
   - Notify attached `ValueCache` (if cache is abandoned on regular insert, fail before slot mutation; if cache throws after commit, retain field, detach cache, record `packet.error`; deferred custom texts/representations are queued in occurrence order).
   - Notify observers whose `Watch.Accepts(fieldId)` is `true` (an exception mutes further `BeginPacket`/`OnField` for this packet).
   - For lazy containers: expand immediately if any observer watch `Expands(fieldId)` or active cache demands it.
7. If cache is still attached after dissectors finish: materialize watched lazy containers for the cache, then drain queued deferred cache texts (faults record `packet.error` and skip recording the fallback marker).
8. Guaranteed cleanup (`finally`):
   - Detach observers, then call `EndPacket(id, complete)` on every observer whose `BeginPacket` was attempted (`complete = false` if an observer threw or an exception aborted dissection).
   - If dissectors completed and cache is still attached, drain any additional deferred cache texts produced during `EndPacket`.
   - Detach cache and index, call `index.EndPacket()` (after `RollbackCurrentPacket()` on fatal abort), and mark first parse complete on `Stack` if `!replay`.
   - Clear parse-only state and seal the packet (publishes sealed field count, release-stores finalized flag, releases writer claim).

## Field limits, buffers, and lazy materialization

| Rule | Exact value / behavior |
|------|------------------------|
| Field capacity | `65,534` (`0xFFFE`) max slots; `65,533` regular fields — slot `65,533` reserved for diagnostic `packet.error` |
| `ErrorCount` | Thread-safe saturating counter incremented once per dissector/observer/cache/populator error even in Skip mode or when diagnostic slot is full |
| Caught error text | Exception message, optionally with stack trace when `Stack.IncludeExceptionStackTrace` is enabled (lazy populators omit stack traces) |
| Buffer table | Index `0` = frame payload; indices `1..255` = `TryBindBuffer` derived buffers (`BufferBindFailure.TableFull` past `255`, `BufferBindFailure.Sealed` after seal); `BufferCount = 1 + additional`; `AdditionalBufferBytes` = sum of additional buffer lengths; reset to `1` / `0` on recycle |
| Effect layer key | Scans buffers `0..BufferCount` from `0` upward; first matching backing store wins; packs 64-bit `((ulong)(uint)bufferIndex << 56) | (uint)offset` (8-bit buffer index in bits 63..56, 56-bit byte offset in bits 55..0); zero-length packet slice valid, detached empty slice misses |
| Nested lazy containers | Forbidden: calling `AppendLazy`/`PrependLazy`/`InsertAfterLazy` inside an active `LazyPopulator` (`_PopulatorDepth > 0`) throws `FieldAppendException`, which is contained and recorded as `packet.error` without aborting the packet |
| Post-seal lazy claim | Only eager `Append` under the claimed container or its newly created eager descendants is allowed; `Prepend`, `InsertAfter`, nested lazy insertion, and appends outside the claim are refused |
| Cross-packet wait policy | When already inside a lazy populator on the current thread and another packet's writer claim is busy on another thread, acquiring the other packet's writer fails immediately instead of spinning (prevents inter-packet deadlock) |
| Spin threshold | `256` iterations before yielding (`TUNE`) |
