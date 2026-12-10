<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Stack (protocols, tables, parse plans, and builder)

Cards for [`spec/requirements/stack-protocols.md`](../requirements/stack-protocols.md). Every card is Contained
and isolated for parallel execution.

### TEST-STACK-TABLES-DISPATCH

- **Proves:** REQ-STACK-PROTOCOL-TABLES
- **Class:** happy
- **Layer:** unit
- **Content:** Registers protocols across `U64`, ordinal `String`, `Bytes` (`BytesKey` defensive copy, content equality/hashing, uppercase hex text `"AB01"`), `Bool`, and `Any` `ProtocolTable`s, verifies deduplication and registration order, verifies `HeuristicProtocolTable` returns the first matching parser in order with zero allocation, and verifies dense and sparse `DispatchCacheHelper` `U64` caches cache only single-protocol keys. Catches broken deduplication, reversed heuristic priority, or caching ambiguous multi-protocol keys.
- **State:** active · **Status:** ✅

### TEST-STACK-TABLES-GUARDS

- **Proves:** REQ-STACK-PROTOCOL-TABLES
- **Class:** error
- **Layer:** unit
- **Content:** Attempts to register mismatched key types (`String` on `U64`, `Bool` on `String`, `Any` on `Bool`) and builds dense `U64` dispatch caches with domain sizes `0`, `-1`, and `65,537`. Every invalid call throws. Catches silent cross-type table corruption or oversized dense cache allocations.
- **State:** active · **Status:** ✅

### TEST-STACK-PROTO-CONTRACTS

- **Proves:** REQ-STACK-PROTOCOL-CONTRACT
- **Class:** happy
- **Layer:** integration
- **Content:** Registers a custom `IProtocol` with `OnStart` (one succeeding, one throwing), `Parse`, and `OnShutdown`, an `IHeuristicParser`, and a `LazyPopulator` receiving explicit input and shared state via `LazyContext`. The failing startup hook lands in `Stack.BuildDiagnostics` while the second protocol starts, `OnShutdown` runs for both protocols on teardown, and `LazyContext` provides identical input and shared state in Build and Skip modes. Catches startup failure aborting sibling protocols or losing lazy input in Skip mode.
- **State:** active · **Status:** ✅

### TEST-STACK-CONTEXT-DISPATCH

- **Proves:** REQ-STACK-PARSE-CONTEXT
- **Class:** happy
- **Layer:** integration
- **Content:** Inspects `ParseContext.Empty` and verifies `DispatchContext` inside dispatched protocols across `U64`, `String`, `Bytes`, `Bool`, `Any`, direct calls, heuristic calls, and cached unique `U64` dispatches across a three-protocol chain (`outer` → `middle` → `leaf`). Verifies `HasDispatch`, `KeyKind`, `TableId`, `CallerProtocolId`, and typed key extraction while wrong-kind accessors return `false` and direct/heuristic hops clear outer provenance. Catches stale dispatch provenance leaking into direct or heuristic hops.
- **State:** active · **Status:** ✅

### TEST-STACK-INGEST-WATERMARK

- **Proves:** REQ-STACK-INGEST-GATE
- **Class:** happy
- **Layer:** unit
- **Content:** Exercises `IngestGate` initial watermark (`-1`), nested `Enter` scopes for packet `5` (non-replay inside inner scope; watermark advances to `5` only when outermost scope disposes, including on exception), `ParseContext.IsReplay` override, and refusal when entering on a replay or double-closing. Catches premature watermark advance on tunneled inner scopes or skipped packets re-entering first-parse mutation.
- **State:** active · **Status:** ✅

### TEST-STACK-INGEST-CONCURRENT

- **Proves:** REQ-STACK-INGEST-GATE
- **Class:** concurrency
- **Layer:** unit
- **Content:** One ingest thread executes ascending packets under `IngestGate`, recording effects before scope exit, while concurrent replay threads poll `IsReplay` and read published effects for completed IDs. Every thread observing `IsReplay == true` reads the exact published effect with zero races. Catches missing release-acquire ordering on watermark publication.
- **State:** active · **Status:** ✅

### TEST-STACK-PACKET-PROTO

- **Proves:** REQ-STACK-PACKET-PROTOCOL
- **Class:** happy
- **Layer:** integration
- **Content:** Verifies `PacketProtocol` records `"packet"` index group presence, emits `packet`, `packet.id`, `packet.timestamp`, `packet.frame_source_id`, `packet.unparsed_data` (with `"packet.unparsed"` group only when main dispatch succeeded with trailing bytes), and deferred `packet.info`, skips emitting fields in Skip mode with no consumers while still indexing and running post-parsers, respects `FirstProtocolOverride`, isolates main-dispatch and post-parser errors, and contains field-limit overflow on trailing fields without rolling back the packet index. Catches missing unparsed tail capture, post-parsers skipped after error, or index rollback on full-tree `packet.info` append.
- **State:** active · **Status:** ✅

### TEST-STACK-PLAN-COMBINE

- **Proves:** REQ-STACK-PARSE-PLAN
- **Class:** happy
- **Layer:** integration
- **Content:** Builds `ParsePlan` from empty demands (`Depth == None`, `"none"`), frames-only demand, packet-only demand (`"packet only, no tree"`), observer watching 3 fields + per-field `DisplayText` watch (`"fields only, no tree (3 fields, 1 observer)"`), observer watching `All` (`"fields only, no tree (all fields, 1 observer)"`), and index + cache + observer + `FieldTree` demands with repeated identical cache/index deduplication (`"field tree (1 observer), value cache, index"`). Catches miscomputed parse depth, dropped watches, or wrong summary strings.
- **State:** active · **Status:** ✅

### TEST-STACK-PLAN-ERRORS

- **Proves:** REQ-STACK-PARSE-PLAN
- **Class:** error
- **Layer:** integration
- **Content:** Verifies `ParseDemand.ForFields` refuses a `null` observer and triggers all seven `ParsePlanErrorCode` values (`MultipleValueCaches`, `MultipleIndexes`, `CacheStackMismatch`, `MissingObserver`, `InvalidDepth`, `DuplicateObserver`, `IndexStackMismatch`), confirming structured refusal with no plan produced. Catches silently overwriting a second cache/index or binding cross-stack consumers.
- **State:** active · **Status:** ✅

### TEST-STACK-RESULT-STATES

- **Proves:** REQ-STACK-PARSE-RESULT
- **Class:** happy
- **Layer:** unit
- **Content:** Constructs `ParseResult` for consumed `0`, consumed `42`, `NotDispatched`, and `ParseError`, verifies `0` is distinct from `NotDispatched`, verifies error propagation across nested calls and threads with zero heap allocation on success/not-dispatched paths, and exercises `ParseResult<T>` extraction and invalid-side throws. Catches collapsing `0` consumed bytes into `NotDispatched` or losing error details across thread hops.
- **State:** active · **Status:** ✅

### TEST-STACK-RUNTIME-EXEC

- **Proves:** REQ-STACK-REGISTRY-EXEC
- **Class:** happy
- **Layer:** integration
- **Content:** On a built `Stack` with protocols, fields, alias groups, index groups, all five protocol-table key types, heuristic tables, post-parsers, and stream reassembly configs, concurrent threads look up valid and unknown IDs/names, iterate table entries, match heuristics, and resolve parse delegates (unknown IDs returning `null`; dispatching an unknown protocol ID returning a `"stack"` parse error `"Invalid protocol ID: <id>"` and restoring depth on error); first-parse packets `0`, `1`, `2` advance the watermark while a gap (`4`) is refused and packets `<= 2` run as concurrent replays. Catches stale depth after error, unknown-ID faults, or broken replay watermark enforcement.
- **State:** active · **Status:** ✅

### TEST-STACK-SHUTDOWN-RACE

- **Proves:** REQ-STACK-REGISTRY-EXEC
- **Class:** concurrency
- **Layer:** integration
- **Content:** Exercises `Stack` shutdown with three protocols (first throwing, second calling re-entrant `Dispose()` on the same thread while still reading settings, third verifying registration-order execution) under both explicit `Shutdown()` (`AggregateException` thrown once to first caller; second call no-op) and concurrent `Shutdown()` + `Dispose()` from two threads (`Dispose()` waits until shutdown finishes, never throws, and exposes captured failures via `ShutdownDiagnostics`). Catches double shutdown execution, settings disposed mid-shutdown, or deadlock on same-thread re-entrant dispose.
- **State:** active · **Status:** ✅

### TEST-STACK-BUILDER-REG

- **Proves:** REQ-STACK-BUILDER-REG
- **Class:** happy
- **Layer:** integration
- **Content:** Verifies `StackBuilder` registers built-in `root` and `packet` protocols, built-in `root` and `packet.*` fields each with a valid `IndexGroupId`, and all ten core limits, and registers protocols, fields (container sharing protocol name, shared-group fields, auto-grouped standalone fields, `DeclareLazyProducedGroups`, `DeclareProtocolLocalLazyOutput`), heterogeneous field alias groups coexisting with same-named protocol tables, all five protocol-table key types, heuristic tables, mixed-priority post-parsers, stream reassembly configs, and settings via `SettingsRegistrar`. Catches broken namespace exceptions, ungrouped fields lacking a valid index group, wrong post-parser sort order, or missing built-in registrations.
- **State:** active · **Status:** ✅

### TEST-STACK-BUILDER-GUARDS

- **Proves:** REQ-STACK-BUILDER-REG
- **Class:** error
- **Layer:** unit
- **Content:** Attempts every invalid `StackBuilder` registration: invalid identifier, display name, or description, protocol/field/alias cross-kind collision reporting `RegistrationHolderKind`, foreign protocol using another protocol's name, unknown owning protocol ID, empty/duplicate/unknown/cross-protocol alias members, unknown table ID/name, duplicate stream reassembly config, static buffer ceiling smaller than PDU ceiling, unknown lazy-container field ID or empty/invalid produced group list, and post-`Build()` registration. Every invalid call throws before state mutation. Catches partial registrations left behind on failure or post-build table mutation.
- **State:** active · **Status:** ✅

### TEST-STACK-BUILDER-DEFERRED

- **Proves:** REQ-STACK-BUILDER-BUILD
- **Class:** happy
- **Layer:** integration
- **Content:** Subscribes deferred registration callbacks for protocols, fields, and protocol tables: already-registered name fires immediately, later-registered grouped field fires after index-group commit, two subscribers where first throws and second re-subscribes both run without rolling back registration, invalid identifier name throws immediately, and unresolved names produce `BuildCallbackWarning` with exact waiting count at `Build()`. Catches invoking field callbacks before committing index groups, dropped subscribers after failure, or silent unresolved callbacks.
- **State:** active · **Status:** ✅

### TEST-STACK-BUILDER-BUILD

- **Proves:** REQ-STACK-BUILDER-BUILD
- **Class:** happy
- **Layer:** integration
- **Content:** Prepares a second `StackBuilder` with a different `frames.maxInterfaces` setting on a shared `FrameInterfaceRegistry` (live limit stays bound to stack 1 until stack 2 builds), builds a stack lacking `"frame"` with a refused preloaded core-limit value and two protocols where the first throws in `OnStart` and the second succeeds, verifying `BuildDiagnostics` contains `BuildSettingWarning`, `MissingFrameProtocol`, and `BuildStartupError` while the second protocol started, live limits switch on `Build()`, and a second `Build()` throws `InvalidOperationException`. Catches preparing a builder clobbering an active stack's limits, startup failure aborting sibling protocols, or double-building.
- **State:** active · **Status:** ✅

### TEST-STACK-PROTO-DECL-EMIT

- **Proves:** REQ-STACK-PROTO-DECL
- **Class:** happy
- **Layer:** integration
- **Content:** Runs `ProtocolGenerator` on declarative protocol classes declaring machine name, display name, description, fields across explicit index groups (verifying deterministic ordinal resolution) and standalone fields, owned dispatch tables, external table references, parent table registrations (`U64`/`String`/`Bool`/`Bytes`/`Any`), settings across scalar, enum, bytes-hex, array, `[PathSetting]`, and `[PathArraySetting]` (with `Kind`, `Filters`, `AllowRelative`, and `Placeholder`), and custom registration/start/shutdown hooks, confirming emitted code compiles cleanly, registers via `SettingsRegistrar` (`RegisterPathSetting`/`RegisterPathArraySetting`), loads settings before `OnRegisterCustom`, and runs cleanly alongside manual registration. Catches missing setting pre-load, non-deterministic index-group order, missing path-setting metadata wiring, or broken code generation.
- **State:** active · **Status:** ✅

### TEST-STACK-PROTO-DECL-ERRORS

- **Proves:** REQ-STACK-PROTO-DECL
- **Class:** error
- **Layer:** unit
- **Content:** Runs `ProtocolGenerator` on invalid declarative protocol classes triggering `NIGEN001`–`NIGEN019` (duplicate field/setting/table names, invalid identifier characters, non-numeric enum pairs, generic protocol class, non-boolean bool-table key, unknown field type, odd/non-hex bytes default, incomplete attribute payload, null array element, invalid `SettingPathKind`, control-character `Placeholder`, and invalid `Filters` or filters on `Folder`). Every invalid declaration produces its exact compile-time diagnostic and emits no broken registration code. Catches silent duplicate registrations, invalid generated identifiers, or runtime-only failures for static declaration mistakes.
- **State:** active · **Status:** ✅
