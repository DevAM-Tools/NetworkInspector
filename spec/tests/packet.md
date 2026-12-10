<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Test cards — Packet

Test content proving [packet](../requirements/packet.md). All cards are Contained and isolated for parallel execution.

### TEST-PACKET-FRAME-CREATE

- **Proves:** REQ-PACKET-FRAME
- **Class:** happy
- **Layer:** unit
- **Content:** A developer registers a source and interface `0` on a `FrameInterfaceRegistry`, creates a frame with ID `5`, timestamp `1000`, bytes `[0xAA, 0xBB]`, link type Ethernet, and interface `0`, and creates a second frame with `FrameInterfaceId.Invalid`. Both succeed, preserve zero-copy bytes and metadata, and two frames with ID `5` and different payloads compare equal and hash equal while ID `4` sorts before ID `5`. Catches broken validation, payload copying, or equality comparing payload bytes.
- **State:** active · **Status:** ✅

### TEST-PACKET-FRAME-BAD-IFACE

- **Proves:** REQ-PACKET-FRAME
- **Class:** error
- **Layer:** unit
- **Content:** A developer attempts to create a frame referencing unregistered interface ID `99` against a registry holding only interface `0`. Creation returns a failed `ParseResult<Frame>` with `ParseErrorKind.Custom` for protocol `"frame"` naming interface `99`. Catches accepting dangling interface IDs on frames.
- **State:** active · **Status:** ✅

### TEST-PACKET-REGISTRY-CONCURRENT

- **Proves:** REQ-PACKET-INTERFACE-REGISTRY
- **Class:** concurrency
- **Layer:** unit
- **Content:** Multiple writer threads register sources and interfaces concurrently while reader threads look up IDs and iterate point-in-time snapshots. Every issued ID is unique and dense (`0..Count`), every lookup matches its registered metadata permanently, snapshots never tear, and blank names, invalid descriptions, or unregistered source IDs are refused without altering counts. Catches torn reads, lost registrations, duplicate IDs, or orphan interfaces.
- **State:** active · **Status:** ✅

### TEST-PACKET-REGISTRY-BIND-LIMIT

- **Proves:** REQ-PACKET-INTERFACE-REGISTRY
- **Class:** happy
- **Layer:** integration
- **Content:** A standalone registry reports the default `frames.maxCachedPayload` (`4 GiB`). After stack A is built on it with `frames.maxCachedPayload = 64 MiB` and then stack B is built on the same shared registry with `frames.maxCachedPayload = 128 MiB`, the registry's live cached payload limit reports `128 MiB`. Catches ignoring stack limit binding or failing last-built-stack precedence on shared registries.
- **State:** active · **Status:** ✅

### TEST-PACKET-LIMIT-IFACE-AT

- **Proves:** REQ-PACKET-LIMIT-INTERFACES
- **Class:** boundary
- **Layer:** unit
- **Content:** With `frames.maxInterfaces` set to `3`, a developer registers three capture interfaces on a source. All three succeed and receive IDs `0`, `1`, and `2`. Catches an off-by-one `>` vs `>=` refusal at the exact limit.
- **State:** active · **Status:** ✅

### TEST-PACKET-LIMIT-IFACE-ABOVE

- **Proves:** REQ-PACKET-LIMIT-INTERFACES
- **Class:** error
- **Layer:** unit
- **Content:** With `frames.maxInterfaces` set to `3` and three interfaces already registered, a developer attempts a fourth registration. Registration throws with the core limit hit sentence naming `frames.maxInterfaces`, `3`, and `3`, and the registry count remains `3`. Catches silent overflow or missing limit key in the hit message.
- **State:** active · **Status:** ✅

### TEST-PACKET-LIMIT-IFACE-RANGE

- **Proves:** REQ-PACKET-LIMIT-INTERFACES
- **Class:** error
- **Layer:** unit
- **Content:** A developer attempts to configure `frames.maxInterfaces` to `0` (below minimum `1`) and `536,870,909` (above maximum `536,870,908`). Both values are refused naming the allowed range `1` to `536,870,908`. Catches accepting zero or values above the chunked registry's real indexable capacity.
- **State:** active · **Status:** ✅

### TEST-PACKET-LIMIT-IFACE-OFF

- **Proves:** REQ-PACKET-LIMIT-INTERFACES
- **Class:** boundary
- **Layer:** unit
- **Content:** With `frames.maxInterfaces` set to `off`, a developer registers interfaces past a previously active low ceiling. Every registration succeeds. Catches treating `off` as `0` or retaining an old cached ceiling.
- **State:** active · **Status:** ✅

### TEST-PACKET-LIMIT-IFACE-DEFAULT

- **Proves:** REQ-PACKET-LIMIT-INTERFACES
- **Class:** happy
- **Layer:** unit
- **Content:** A newly created standalone registry with no custom setting enforces the default `frames.maxInterfaces` ceiling of `1,048,576`. Catches missing default limit initialization on standalone registries.
- **State:** active · **Status:** ✅

### TEST-PACKET-SLAB-ALLOC-BYPASS

- **Proves:** REQ-PACKET-FRAME-SLAB
- **Class:** happy
- **Layer:** unit
- **Content:** A developer creates a `FrameSlabAllocator` with slab size `4,096` bytes, allocates ten 512-byte slices (rolling over cleanly to a second slab while preserving earlier bytes), allocates a 1,025-byte slice (above `4,096 / 4 = 1,024`, bypassing the active slab), allocates a 0-byte slice (empty), and allocates a 64-byte zeroed region verifying every byte is `0`. Catches slab corruption on rollover, oversized frames evicting active slabs, or unzeroed memory on the zero-filled path.
- **State:** active · **Status:** ✅

### TEST-PACKET-SLAB-OPTION-RANGE

- **Proves:** REQ-PACKET-FRAME-SLAB
- **Class:** error
- **Layer:** unit
- **Content:** A developer validates frame slab sizes `0` (disabled), `1,024` (min, accepted), and `16,777,216` (max, accepted), and attempts invalid sizes `-1`, `1`, `1,023`, and `16,777,217`. All invalid sizes are refused as out of range. Catches accepting slabs below 1 KiB or above 16 MiB.
- **State:** active · **Status:** ✅

### TEST-PACKET-EFFECT-ORDER

- **Proves:** REQ-PACKET-EFFECT-STORE
- **Class:** happy
- **Layer:** unit
- **Content:** A protocol records `(packet 5, layer 10) -> A`, nested `(packet 5, layer 20) -> B`, and `(packet 12, layer 10) -> C` into an `EffectStore<T>`. Row count is `2`, tail packet ID is `12`, all three replay queries return exact payloads `A`, `B`, and `C`, unknown packet `7` and unknown layer `(5, 99)` return `false`, and after `Clear` row count is `0` and tail packet ID is `PacketId.Invalid`. Catches losing nested layers, miscounting packed rows, or returning stale effects after clear.
- **State:** active · **Status:** ✅

### TEST-PACKET-EFFECT-REFUSED

- **Proves:** REQ-PACKET-EFFECT-STORE
- **Class:** error
- **Layer:** unit
- **Content:** After recording `(packet 10, layer 1)` and `(packet 10, layer 2)`, a protocol attempts to record with `PacketId.Invalid`, `(packet 9, layer 1)` (decreasing packet ID), `(packet 10, layer 1)` (duplicate inline layer key), `(packet 10, layer 2)` (duplicate nested layer key), and constructs stores with invalid chunk shifts (`3` or `21`). Every invalid call throws while previously recorded effects remain intact and the store stays usable afterwards. Catches out-of-order rows breaking binary search or silent duplicate layer overwrites.
- **State:** active · **Status:** ✅

### TEST-PACKET-EFFECT-REPLAY

- **Proves:** REQ-PACKET-EFFECT-CONCURRENCY
- **Class:** concurrency
- **Layer:** unit
- **Content:** One ingest thread records thousands of packets in ascending order (adding nested layers periodically) while multiple replay threads concurrently query previously recorded inline and nested effects; after idle `Clear` and refill, readers never observe another generation's nested effect; a separate allocation check verifies zero heap allocations on replay lookups. Catches missing release-acquire publication of nested layers, cross-generation leaks after reset, or per-lookup heap allocation.
- **State:** active · **Status:** ✅

### TEST-PACKET-PARSE-RECYCLE

- **Proves:** REQ-PACKET-TRY-PARSE
- **Class:** happy
- **Layer:** integration
- **Content:** A developer parses frames into a new packet and recycles that packet across subsequent frames: switching Build → Skip → Build, changing an observer's watched field selection across recycles, rebinding to a second stack sharing the same `FrameInterfaceRegistry`, verifying `Id`, `Timestamp`, `FrameSourceId`, `IsFinalized`, `ErrorCount` reset to `0`, unchecked `Info` vs checked `TryGetInfo` fault containment, and verifying dissector/observer faults record `packet.error` and increment `ErrorCount` while still finalizing and closing observers, index, and value cache. Catches leaked state or stale watch filters across recycles, broken stack rebind, or leaked writer locks on failure.
- **State:** active · **Status:** ✅

### TEST-PACKET-ERROR-STACKTRACE

- **Proves:** REQ-PACKET-TRY-PARSE, REQ-STACK-REGISTRY-EXEC
- **Class:** happy
- **Layer:** integration
- **Content:** A developer builds a stack with `IncludeExceptionStackTrace = true` and parses a frame whose dissector throws `"frame dispatch failed"`, and repeats with `IncludeExceptionStackTrace = false` (default). When enabled, the recorded `packet.error` field starts with `"frame dispatch failed\n"` followed by stack trace detail; when disabled, it records `"frame dispatch failed"` with no trailing trace. Catches ignoring `IncludeExceptionStackTrace` or prefixing exception type names before the message.
- **State:** active · **Status:** ✅

### TEST-PACKET-PARSE-FAILURES

- **Proves:** REQ-PACKET-TRY-PARSE
- **Class:** error
- **Layer:** integration
- **Content:** A developer triggers every expected `ParseFailure` variant (`InvalidPacketId`, `InvalidFrame`, `RegistryMismatch`, `InvalidFieldTree`, `CacheStackMismatch`, `IndexStackMismatch`, `ParseIdGap`, `StackMismatch`, `NotFinalized`, `MaterializerActive`), confirms a failed recycle parse leaves the target packet completely untouched, and confirms filling a packet to `65,533` regular fields still reserves slot `65,534` to record the resulting overflow `packet.error` and increment `ErrorCount`. Catches partial recycle corruption on precondition failure or aborting when field storage fills.
- **State:** active · **Status:** ✅

### TEST-PACKET-LOOKUP-TARGETED

- **Proves:** REQ-PACKET-FIELD-LOOKUP
- **Class:** happy
- **Layer:** integration
- **Content:** On a packet with repeated fields plus two pending lazy containers (one capable of producing the target field and one unrelated protocol-local container), a developer calls non-materializing vs materializing field count, calls `TryGetFieldValue` and loops `TryGetNextField` with `FieldLookupCookie`, verifies materializing lookup expands only the matching or undeclared container while leaving the unrelated lazy container unpopulated, and verifies `FieldTreeMode.Skip` reports field count `1`, `HasFieldTree == false`, invokes undeclared lazy populators `0` times when no consumers are attached, and still delivers watched fields to index, cache, and observers. Catches over-materializing unrelated lazy containers, running lazy populators with no Skip-mode consumers, or losing repeated occurrences.
- **State:** active · **Status:** ✅

### TEST-PACKET-BUFFERS-KEYS

- **Proves:** REQ-PACKET-BUFFERS
- **Class:** happy
- **Layer:** integration
- **Content:** During a parse, a protocol inspects buffer `0` (equal to the frame payload, `BufferCount == 1`, `AdditionalBufferBytes == 0`), binds a zero-length derived buffer and additional buffers up to `255` verifying exact slices via `TryGetBuffer`, verifies out-of-range buffer indices return `false`, verifies `TryGetEffectLayerKey` packs 64-bit `((ulong)(uint)bufferIndex << 56) | (uint)offset` (including offsets `>= 16 MiB` without corrupting `bufferIndex`) and locates frame slices, bound buffer slices, and zero-length packet slices (preferring buffer `0` when duplicated and rejecting unrelated slices), observes `BufferBindFailure.TableFull` at the 256th bind and `BufferBindFailure.Sealed` after finalization, and verifies recycle resets `BufferCount` to `1` and `AdditionalBufferBytes` to `0`. Catches off-by-one buffer cap, 24-bit offset collision corrupting `bufferIndex`, stale bound buffers across recycles, or wrong slice offset calculation.
- **State:** active · **Status:** ✅

### TEST-PACKET-LAZY-CONCURRENT

- **Proves:** REQ-PACKET-LAZY-CONCURRENCY
- **Class:** concurrency
- **Layer:** integration
- **Content:** Multiple threads concurrently read a finalized packet containing multiple pending lazy containers (non-materializing walkers and materializing/`MaterializeAll` readers): every lazy populator executes at most once, no reader observes an unindexed or partially linked slot, nested lazy containers inside a populator are refused cleanly and recorded as `packet.error`, a populator attempting to materialize another busy packet declines to wait rather than deadlocking, and deferred value-cache display texts drain in occurrence order before and after observer `EndPacket` callbacks while skipping faulting deferred texts. Catches double populator execution, partial-child visibility races, inter-packet deadlock, or fallback markers polluting the value cache.
- **State:** active · **Status:** ✅

### TEST-PACKET-LAZY-FAULT

- **Proves:** REQ-PACKET-TRY-PARSE, REQ-PACKET-LAZY-CONCURRENCY
- **Class:** error
- **Layer:** integration
- **Content:** On finalized packets with lazy containers whose populators return a parse error, throw immediately, or append one leaf child and then throw, a developer triggers targeted and full materialization. Each failure is contained without throwing or deadlocking, attaches a `packet.error` child under the container, preserves any child appended before the fault, clears `HasUnpopulatedLazyFields`, and releases the writer claim so subsequent reads complete. Catches unhandled populator faults, leaked writer claims causing hangs, or lost pre-fault children.
- **State:** active · **Status:** ✅

### TEST-PACKET-PROTODEPTH-AT

- **Proves:** REQ-PACKET-LIMIT-PROTO-DEPTH
- **Class:** boundary
- **Layer:** integration
- **Content:** With `packet.maxProtocolDepth` configured to `4`, a developer parses a frame traversing `4` nested protocol dispatches. Every level succeeds with `ErrorCount == 0` and caller depth resets to `0` afterwards. Catches an off-by-one `>` vs `>=` refusal at the exact protocol depth ceiling.
- **State:** active · **Status:** ✅

### TEST-PACKET-PROTODEPTH-ABOVE

- **Proves:** REQ-PACKET-LIMIT-PROTO-DEPTH
- **Class:** error
- **Layer:** integration
- **Content:** With `packet.maxProtocolDepth` configured to `4`, a developer parses a frame attempting a `5`th nested protocol dispatch. The 5th dispatch is refused with a `"stack"` parse error carrying the core limit hit sentence naming `packet.maxProtocolDepth`, requested level `5`, and ceiling `4`, and subsequent packets still parse at depth `0`. Catches unbounded protocol recursion, missing limit key in the error, or leaked depth counter on refusal.
- **State:** active · **Status:** ✅

### TEST-PACKET-PROTODEPTH-RANGE

- **Proves:** REQ-PACKET-LIMIT-PROTO-DEPTH
- **Class:** error
- **Layer:** unit
- **Content:** A developer attempts to configure `packet.maxProtocolDepth` to `3` (below minimum `4`) and `257` (above maximum `256`). Both values are refused naming the allowed range `4` to `256`. Catches accepting protocol-depth limits outside the declared hard range.
- **State:** active · **Status:** ✅

### TEST-PACKET-PROTODEPTH-OFF

- **Proves:** REQ-PACKET-LIMIT-PROTO-DEPTH
- **Class:** boundary
- **Layer:** integration
- **Content:** With `packet.maxProtocolDepth` set to `off`, a developer parses a frame encapsulating `70` nested protocol layers (above the `64` default). All `70` levels dispatch cleanly with `ErrorCount == 0`. Catches treating `off` as zero or retaining the 64 default.
- **State:** active · **Status:** ✅

### TEST-PACKET-PROTODEPTH-DEFAULT

- **Proves:** REQ-PACKET-LIMIT-PROTO-DEPTH
- **Class:** happy
- **Layer:** unit
- **Content:** A stack built with default settings resolves `packet.maxProtocolDepth` to `64`. Catches mismatched default protocol-depth ceiling.
- **State:** active · **Status:** ✅

### TEST-PACKET-PERF-TARGET

- **Proves:** REQ-PACKET-PERF-TARGET
- **Class:** happy
- **Layer:** integration
- **Content:** A Contained steady-state recycle allocation test parses and recycles a packet repeatedly measuring zero heap allocations per steady-state recycle after warmup and verifying retained field storage drops back to the retention cap after an oversized frame. Catches hot-path allocation regressions or unbounded retained storage after large frames.
- **State:** active · **Status:** ✅
