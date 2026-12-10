<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Packet

**Purpose:** Represent captured frames, their interface registries and optional slab buffers, effect stores for stateful replay, and parsed packets with their parse modes, plans, additional buffers, lazy field containers, observers, sealing, and recycling.
**Consumers:** Library developers capturing, parsing, and querying packets, contract authors writing protocol dissectors and capture sources, data readers inspecting packet summaries and buffers, and operators configuring interface, payload-cache, and protocol-depth limits.
**Not for:** Protocol-specific dissection logic, concrete capture-file codecs, field-value encoding details (covered by Field), or columnar value caches (covered by ValueCache).

### Frames, interface registry, and frame slabs

- **REQ-PACKET-FRAME** — The system shall create immutable, thread-safe captured frames (`Frame`) carrying a frame identifier
    (`FrameId`), timestamp, zero-copy payload bytes (`ReadOnlyMemory<byte>` supporting owned arrays and sub-slices of shared
    buffers without copying on creation), link type, optional capture interface identifier (`FrameInterfaceId`), and owning
    interface-registry identity; `Frame.Create` shall refuse an interface identifier that is valid but not registered in the
    given registry with an expected `ParseError` (`Custom`, protocol `"frame"`) while accepting `FrameInterfaceId.Invalid`
    without lookup, and frame equality, hashing, and ordering shall compare validity then frame identifier only.
  - **Done when:** A capture-source developer registers interface `0`, creates a frame with interface `0` and payload bytes
    observing identical zero-copy bytes and link type, attempts creation with unregistered interface `99` observing a custom
    parse error naming interface `99`, creates a frame with `FrameInterfaceId.Invalid` observing success, and compares two
    frames with the same frame identifier and different payloads observing equality.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Frame.cs`](../../NetworkInspector.Core/Frame.cs) `Frame.Create`

- **REQ-PACKET-INTERFACE-REGISTRY** — The system shall provide a thread-safe, append-only frame interface registry
    (`FrameInterfaceRegistry`) shared across stacks that registers capture sources and capture interfaces with dense 32-bit
    identifiers starting at `0`, refuses invalid interface display names and invalid descriptions (per
    `REQ-STACK-NAME-GRAMMAR`) and unregistered source identifiers before mutating state, serves wait-free O(1) lookups and
    consistent point-in-time snapshots of all registered sources and interfaces concurrently with ongoing registrations,
    never mutates or removes published entries, and exposes the live `frames.maxCachedPayload` budget (defaulting to the core
    default until bound by the last stack built on the registry).
  - **Done when:** Four reader threads perform lookups and snapshot iterations while two writer threads register sources and
    interfaces; every issued ID resolves forever to the exact metadata registered, blank names, invalid descriptions, and
    unknown source IDs are refused, and building a stack on the registry binds its live `frames.maxCachedPayload` and
    `frames.maxInterfaces` holders.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FrameInterfaceRegistry.cs`](../../NetworkInspector.Core/FrameInterfaceRegistry.cs) `FrameInterfaceRegistry`

- **REQ-PACKET-LIMIT-INTERFACES** — The system shall enforce the capture-interface limit (`frames.maxInterfaces`, default
    `1,048,576`, range `1` to `536,870,908` — the chunked registry's real indexable capacity — or `off`, secure by default
    against memory exhaustion by hostile capture files full of interface blocks; developers, operators, and end users may
    change it; [core-primitives § Core limit catalog](../../docs/reference/core-primitives.md#core-limit-catalog)) on every
    interface registration using one immutable snapshot of the live limit, refusing the registration at or above the ceiling
    with the core limit hit sentence naming `frames.maxInterfaces`, the current count, and the effective ceiling while
    leaving earlier registrations intact.
  - **Done when:** An operator configures `frames.maxInterfaces` to `3`, registers three interfaces (succeeding), attempts a
    fourth registration and observes refusal naming `frames.maxInterfaces`, `3`, and `3`, then sets the limit to `off` (or
    raises it to `4`) and registers the fourth interface successfully.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FrameInterfaceRegistry.cs`](../../NetworkInspector.Core/FrameInterfaceRegistry.cs) `FrameInterfaceRegistry.Register`, [`CoreLimits.cs`](../../NetworkInspector.Core/Limits/CoreLimits.cs) `CoreLimits.MaxInterfaces`

- **REQ-PACKET-FRAME-SLAB** — The system shall provide an opt-in single-threaded sequential frame slab allocator
    (`FrameSlabAllocator`) accepting slab size `0` (disabled) or `1 KiB` through `16 MiB` (`1,024`–`16,777,216` bytes,
    refusing out-of-range sizes), handing out slices of fixed-size slabs for payloads up to `slabSize / 4`, rolling over to a
    fresh slab when remaining space is insufficient while keeping previously handed-out slices valid, bypassing the slab with
    a standalone allocation for frames larger than `slabSize / 4`, returning an empty memory slice for length `0`, and
    offering a zero-filled allocation path so callers that leave padding bytes unwritten observe deterministic zeros.
  - **Done when:** A sequential reader creates an allocator with slab size `4,096` bytes, allocates five 512-byte frames
    (served from one slab), allocates a 1,025-byte frame (bypassing to a standalone buffer without rolling over the active
    slab), allocates a 0-byte frame (empty), and verifies the zero-filled path returns all-zero bytes while out-of-range sizes
    (`512`, `16 MiB + 1`) are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FrameSlabAllocator.cs`](../../NetworkInspector.Core/FrameSlabAllocator.cs) `FrameSlabAllocator`

### Effect store

- **REQ-PACKET-EFFECT-STORE** — The system shall provide an append-only sparse effect store (`EffectStore<TEffect>`) keyed by
    `(PacketId, ulong layerKey)` (64-bit layer key, default chunk exponent `14` = `16,384` rows per chunk, configurable in
    `4..20`) so a stateful protocol records its first-parse decision once during single-threaded ingest and replays it on any
    later parse without inspecting other packets or mutating protocol state; recordings shall be accepted in non-decreasing
    packet-identifier order (a higher packet identifier appends one packed row storing the first layer inline; the same
    packet identifier as the tail appends nested layers onto that row without increasing row count), shall refuse decreasing
    packet identifiers, duplicate `(packetId, layerKey)` pairs on the same packet, invalid packet identifiers, and
    overlapping record/clear calls, shall report packed row count and the tail packet identifier (`PacketId.Invalid` when
    empty), and shall clear all recorded effects when ingest is idle.
  - **Done when:** A stateful protocol records packet `5` layer `10` (row count `1`, tail `5`), records nested layer `20` on
    packet `5` (row count still `1`), records packet `12` layer `10` (row count `2`, tail `12`), replays all three effects
    observing exact payloads and `false` for missing packet or layer keys, attempts recording packet `11` or duplicate
    `(12, 10)` observing refusal, and clears the store observing count `0` and `PacketId.Invalid` tail.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`EffectStore.cs`](../../NetworkInspector.Core/Collections/EffectStore.cs) `EffectStore<TEffect>`

- **REQ-PACKET-EFFECT-CONCURRENCY** — The system shall exhibit lock-free, zero-heap-allocation concurrent replay lookups on
    the effect store from any number of reader threads while single-threaded first-parse recording appends newer packets or
    nested layers to the tail packet; readers shall never observe partially constructed rows or nested layers, and clearing
    while idle shall never mix pre-clear and post-clear rows.
  - **Done when:** Four replay threads continuously query inline and nested effects for already-recorded packets while one
    ingest thread records 10,000 packets with occasional nested layers (and an allocation check over repeated replay lookups
    measures zero allocations); every replay of a recorded `(packetId, layerKey)` returns the exact recorded payload.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`EffectStore.cs`](../../NetworkInspector.Core/Collections/EffectStore.cs) `EffectStore<TEffect>.TryGet`

### Packet parsing, recycling, lookup, buffers, and lazy concurrency

- **REQ-PACKET-TRY-PARSE** — The system shall parse a captured frame into either a newly allocated packet or a recycled
    packet (`Packet.TryParse`), validating all preconditions before mutating state (throwing `ArgumentNullException`/
    `ArgumentException` on null stack or null observer, and returning structured expected `ParseFailure` codes for invalid
    packet ID, invalid frame, registry mismatch, invalid field-tree mode, cache or index stack mismatch, packet-ID gap,
    unfinalized/active-materializer recycle, and foreign-registry recycle stack mismatch while leaving any recycle target
    untouched); allow rebinding a recycled packet to another stack sharing the same frame interface registry; guarantee on
    every exit path that the packet is finalized, observers, index, and value caches are detached, begun observers receive
    `EndPacket` notifications, begun index entries are ended (or rolled back on fatal exception), and first-parse tracking
    completes; contain dissector, post-parser, observer, cache, and populator failures in a saturating thread-safe
    `ErrorCount` and `packet.error` (attaching optional stack trace when `Stack.IncludeExceptionStackTrace` is enabled and
    reserving the last field slot so even a full tree records the overflow error); and expose packet summary text via
    unchecked display access (`Info`, containing formatter faults) and checked summary access (`TryGetInfo`, reporting
    formatter-faulted errors).
  - **Done when:** A developer parses frames into new and recycled packets (including rebinding to a second stack on the same
    interface registry and switching Build/Skip modes), verifies every `ParseFailure` code leaves the recycle packet
    unchanged, verifies dissector/observer faults increment `ErrorCount` and emit `packet.error` while still finalizing and
    closing observers, index, and cache, and verifies unchecked vs checked packet summary fault containment.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Packet.cs`](../../NetworkInspector.Core/Packet.cs) `Packet.TryParse`

- **REQ-PACKET-FIELD-LOOKUP** — The system shall expose field inspection on a packet through root field access, field count
    (with opt-in materialization), depth-first pre-order iteration, flat storage-order iteration, first-occurrence lookup
    (`TryGetField` / `TryGetFieldValue`), and multi-occurrence continuation lookup (`TryGetNextField`) with a
    `FieldLookupCookie`; when materialization is requested on a lookup miss, it shall expand only pending lazy containers
    capable of producing the requested field (including undeclared producers; nested lazy containers are forbidden) without
    materializing unrelated containers; and in tree-free (`Skip`) mode it shall retain only the synthetic root (field count
    `1`, `HasFieldTree == false`) while still executing index, value-cache, and observer hooks and running lazy callbacks
    inline only when demanded by a consumer.
  - **Done when:** A developer queries repeated fields across tunneled headers using `TryGetNextField`, verifies targeted
    materializing lookup populates only matching or undeclared pending containers while leaving unrelated lazy containers
    unpopulated, and verifies tree-free mode retains only the synthetic root (count `1`) while still notifying index, cache,
    and observers.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Packet.Fields.cs`](../../NetworkInspector.Core/Packet.Fields.cs) `Packet.TryGetNextField`, [`Packet.Lazy.cs`](../../NetworkInspector.Core/Packet.Lazy.cs) `Packet.MaterializeForField`

- **REQ-PACKET-BUFFERS** — The system shall maintain an ordered per-packet buffer table where index `0` is always the captured
    frame payload and indices `1..255` hold derived or reassembled buffers bound during parsing (`BufferBindFailure.TableFull`
    past `255` buffers and `BufferBindFailure.Sealed` after finalization without mutating state), tracking total bound
    additional bytes (`AdditionalBufferBytes`) and resetting additional buffers and byte count to `0` on recycle, exposing
    `BufferCount` and indexed buffer access (`TryGetBuffer`, returning `false` for out-of-range indices), and deriving
    deterministic 64-bit effect-store layer keys (`((ulong)(uint)bufferIndex << 56) | (uint)offset`) by locating a slice
    within packet buffers from index `0` upward (accepting zero-length slices of packet buffers, supporting offsets
    `>= 16 MiB` without corrupting buffer index, and rejecting unrelated slices).
  - **Done when:** A protocol binds derived buffers during parsing, observes buffer `0` equals the frame payload, buffers
    `1..n` return exact bound slices, out-of-range buffer lookup returns `false`, `TryGetEffectLayerKey` locates frame and
    bound slices (including offsets `>= 16 MiB`, preferring buffer `0` if duplicated and rejecting unrelated empty slices),
    `TableFull` triggers at buffer `256`, `Sealed` triggers after finalization, and recycle resets `BufferCount` to `1` and
    `AdditionalBufferBytes` to `0`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Packet.Buffers.cs`](../../NetworkInspector.Core/Packet.Buffers.cs) `Packet.TryBindBuffer`, [`Packet.Buffers.cs`](../../NetworkInspector.Core/Packet.Buffers.cs) `Packet.TryGetEffectLayerKey`

- **REQ-PACKET-LAZY-CONCURRENCY** — The system shall allow lock-free concurrent read walks of a finalized packet from any
    number of threads (non-materializing reads never block) while serializing post-seal lazy materialization (`MaterializeAll`,
    targeted lookups, and materializing reads) through one single writer claim per packet: detaching each pending populator
    slot before running user code so callbacks execute at most once, allowing populators only eager child appends strictly
    under their claimed container and newly created eager descendants (refusing nested lazy containers, prepend, insert-after,
    and appends outside the claim cleanly as `packet.error`), publishing lazy metadata before slot counts and links become
    visible, declining cross-packet writer waits from inside an active populator to prevent inter-packet deadlocks, and
    draining queued deferred value-cache display texts in occurrence order before and after observer `EndPacket` callbacks
    (containing faulting deferred texts as `packet.error` and skipping them rather than caching the fallback marker).
  - **Done when:** Eight threads concurrently walk a finalized packet with multiple pending lazy containers (both
    non-materializing and materializing/`MaterializeAll` walks), verifying every populator runs at most once, no reader
    observes unindexed lazy containers, nested lazy containers, prepend, insert-after, and outside-claim appends inside
    populators are refused cleanly and recorded as `packet.error`, cross-packet reentrant reads do not deadlock, and deferred
    cache texts drain in occurrence order while skipping faulting formatters.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Packet.Lazy.cs`](../../NetworkInspector.Core/Packet.Lazy.cs) `Packet.MaterializeLazyField`, [`Packet.Lazy.cs`](../../NetworkInspector.Core/Packet.Lazy.cs) `Packet.MaterializeAll`

- **REQ-PACKET-LIMIT-PROTO-DEPTH** — The system shall enforce the protocol encapsulation nesting depth limit
    (`packet.maxProtocolDepth`, default `64`, range `4` to `256` or `off`, unit `Count`, secure by default against native
    call-stack exhaustion from deeply nested or recursive protocol encapsulation in hostile captures; developers, operators,
    and end users may change it; [core-primitives § Core limit catalog](../../docs/reference/core-primitives.md#core-limit-catalog))
    on every protocol dispatch through the stack, reading the live limit once depth reaches the catalog minimum (`4`) and
    refusing any dispatch at or above the ceiling with an expected `"stack"` parse error carrying the core limit hit sentence
    naming `packet.maxProtocolDepth`, the requested level (`depth + 1`), and the effective ceiling, while restoring caller
    depth cleanly on return or failure.
  - **Done when:** An operator configures `packet.maxProtocolDepth` to `4`, parses a frame with `4` nested protocol layers
    (succeeding with `ErrorCount == 0`) and a frame with `5` nested protocol layers (observing the 5th dispatch refused with
    a `"stack"` parse error naming `packet.maxProtocolDepth`, level `5`, and ceiling `4`), then sets the limit to `off` and
    parses a `70`-layer encapsulated frame without hitting the limit.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Stack.cs`](../../NetworkInspector.Core/Stack.cs) `Stack.CallProtocol`, [`CoreLimits.cs`](../../NetworkInspector.Core/Limits/CoreLimits.cs) `CoreLimits.MaxProtocolDepth`

- **REQ-PACKET-PERF-TARGET** — The system shall keep steady-state recycled-packet parsing zero-allocation on the field-storage
    path and bound retained per-packet field storage across recycles (releasing surplus chunks after unusually large frames),
    with a fast Contained steady-state allocation verification running in the default test suite.
  - **Done when:** A developer recycles a packet across repeated parses in a Contained test observing zero steady-state
    allocations on the parse hot path and bounded retained field storage after an oversized frame.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Packet.cs`](../../NetworkInspector.Core/Packet.cs) `Packet.PrepareForReuse`, [`FieldStorage.cs`](../../NetworkInspector.Core/Fields/FieldStorage.cs) `FieldStorage.ResetForReuse`
