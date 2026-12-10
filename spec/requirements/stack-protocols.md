<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Stack (protocols, tables, parse plans, and builder)

Continuation of [`stack.md`](stack.md) for protocol dispatch tables, protocol contracts, parse context, ingest gating,
parse options/plans, stack execution, stack building, and Roslyn source-generator protocol authoring.

### Protocol tables, contracts, context, and ingest gating

- **REQ-STACK-PROTOCOL-TABLES** — The system shall provide protocol dispatch tables (`ProtocolTable`) supporting five key
    types (`U64`, ordinal `String`, value-equal `Bytes` via immutable uppercase-hex `BytesKey`, `Bool`, and keyless `Any`),
    heuristic dispatch tables (`HeuristicProtocolTable`), and startup-computed `U64` dispatch caches (`DispatchCacheHelper`;
    [core-stack § Protocol tables and dispatch caches](../../docs/reference/core-stack.md#protocol-tables-and-dispatch-caches)):
    tables shall be populated single-threaded during stack build and read concurrently without locks after build, deduplicate
    repeated registrations of the same protocol under one key while preserving registration order for distinct protocols,
    refuse registration with a mismatched key type, evaluate heuristic parsers in registration order stopping at the first
    match without allocation, and build dense (domain size in `1..65,536`, refusing values outside that range) and sparse
    `U64` dispatch caches containing only single-protocol keys (leaving multi-protocol keys uncached for full table dispatch
    and returning empty/absent caches for unknown table IDs).
  - **Done when:** A protocol author registers protocols across all five table key types (observing deduplication, registration
    order, `BytesKey` content equality and uppercase hex formatting, and wrong-key-type refusal), registers two overlapping
    heuristic parsers observing the first registered wins, and builds dense and sparse `U64` caches during startup observing
    unique keys cached, multi-protocol keys omitted, and out-of-range dense domain sizes (`0`, `65,537`) refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ProtocolTable.cs`](../../NetworkInspector.Core/Tables/ProtocolTable.cs) `ProtocolTable`, [`HeuristicProtocolTable.cs`](../../NetworkInspector.Core/Tables/HeuristicProtocolTable.cs) `HeuristicProtocolTable`, [`DispatchCacheHelper.cs`](../../NetworkInspector.Core/DispatchCacheHelper.cs) `DispatchCacheHelper`

- **REQ-STACK-PROTOCOL-CONTRACT** — The system shall define public contracts for protocol dissectors (`IProtocol`: machine
    name, required display name, optional description, `OnStart`, `OnShutdown`, and `Parse`), heuristic payload matchers
    (`IHeuristicParser`: target protocol ID, name, display name, optional description, and side-effect-free `Test`), and
    lazy container populators (`LazyPopulator` receiving a stack-scoped `LazyContext` with container write cursor, borrowed
    input value available in both Build and Skip modes, and optional shared state), isolating startup failures into stack
    `BuildDiagnostics` so subsequent protocols still start and invoking `OnShutdown` even for protocols whose startup failed.
  - **Done when:** A protocol author implements `IProtocol` with startup, parse, and shutdown hooks, an `IHeuristicParser`,
    and a `LazyPopulator` reading its input value and shared state in both Build and Skip modes, and verifies a failing
    `OnStart` is recorded as a `BuildStartupError` while later protocols still start and `OnShutdown` still runs on teardown.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`IProtocol.cs`](../../NetworkInspector.Core/Protocols/IProtocol.cs) `IProtocol`, [`IHeuristicParser.cs`](../../NetworkInspector.Core/Protocols/IHeuristicParser.cs) `IHeuristicParser`, [`LazyPopulator.cs`](../../NetworkInspector.Core/Protocols/LazyPopulator.cs) `LazyContext`

- **REQ-STACK-PARSE-CONTEXT** — The system shall pass a stack-scoped `ParseContext` through synchronous protocol dissection
    carrying stack reference, executing protocol ID, tree-building flag (`HasFieldTree`, default `true` on
    `ParseContext.Empty`), replay flag, optional `PacketIndex` (with eager protocol and index-group presence recording acting
    as zero-overhead no-ops when unindexed), physical call-chain depth tracking, and an engine-created read-only
    `DispatchContext` provenance describing the table hop (key kind among `None`, `U64`, `String`, `Bytes`, `Bool`, `Any`,
    `HasDispatch`, table ID, caller protocol ID, and exact typed key extraction returning `false` for non-matching key kinds).
  - **Done when:** A protocol inspects `ParseContext.Empty` (verifying unindexed, `HasFieldTree == true`, `IsReplay == false`,
    no stack, `ProtocolId.Invalid`, `DispatchContext.None`, and no-op recording) and inspects `DispatchContext` inside a
    dispatched protocol across all five key kinds plus direct calls (verifying exact table ID, caller protocol ID, and typed
    key extraction while wrong-kind accessors return `false`).
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ParseContext.cs`](../../NetworkInspector.Core/Protocols/ParseContext.cs) `ParseContext`, [`DispatchContext.cs`](../../NetworkInspector.Core/Protocols/DispatchContext.cs) `DispatchContext`

- **REQ-STACK-INGEST-GATE** — The system shall provide a first-parse-versus-replay gate (`IngestGate`) and scoped guard
    (`IngestScope`) for stateful protocols that reports replay status lock-free from any thread whenever either the parse
    context's `IsReplay` flag is `true` or `packetId <= watermark` (with the watermark initialized to `-1`), refuses entering
    a first-parse scope on any replay, supports nested same-packet first-parse scopes on the single first-parse thread so
    inner scopes remain first-parse, monotonically advances the watermark with release publication only when the outermost
    scope ends (including on exception), and refuses closing a scope when no scope is open.
  - **Done when:** A stateful protocol enters nested scopes for packet `5` observing non-replay inside the inner scope and
    watermark `5` with replay `true` after the outermost scope exits (even if an exception occurred inside), verifies the
    parse context's `IsReplay` flag forces replay `true` for skipped packet IDs, verifies entering on a replay and closing an
    unheld scope are refused, and verifies concurrent replay threads observing replay `true` see every effect published
    inside the scope.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`IngestGate.cs`](../../NetworkInspector.Core/Protocols/IngestGate.cs) `IngestGate`

- **REQ-STACK-PACKET-PROTOCOL** — The system shall include built-in `root` (`RootProtocol` owning the synthetic root field)
    and `packet` (`PacketProtocol` registering index groups `packet` and `packet.unparsed` and fields `packet`, `packet.id`,
    `packet.timestamp`, `packet.frame_source_id`, `packet.info`, `packet.unparsed_data`;
    [core-stack § Built-in packet protocol](../../docs/reference/core-stack.md#built-in-packet-protocol)) protocols; during
    parsing `PacketProtocol` shall record `packet` group presence, emit metadata fields only when field consumers exist,
    dispatch to `FirstProtocolOverride` if valid else `Stack.FrameProtocolId` with isolated exception containment so
    registered post-parsers always run in order with isolated exception containment, append `packet.unparsed_data` (and
    record `packet.unparsed`) only when main dispatch succeeded with unconsumed trailing bytes, append `packet.info` as a
    deferred string when demanded, contain field-limit overflow on trailing fields without rolling back the packet index, and
    report the full frame byte length consumed.
  - **Done when:** A developer parses frames through a stack observing `packet`, `packet.id`, `packet.timestamp`,
    `packet.frame_source_id`, `packet.unparsed_data` (only on partial success), and deferred `packet.info`, observes
    `FirstProtocolOverride` taking precedence over `frame`, observes post-parsers still running when main dispatch or an
    earlier post-parser fails, observes tree-free parses without consumers skipping field emission while still indexing, and
    observes a full field tree containing trailing-field overflow without index rollback.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`PacketProtocol.cs`](../../NetworkInspector.Core/Protocols/PacketProtocol.cs) `PacketProtocol`, [`RootProtocol.cs`](../../NetworkInspector.Core/Protocols/RootProtocol.cs) `RootProtocol`

### Parse plans, parse outcomes, and stack runtime

- **REQ-STACK-PARSE-PLAN** — The system shall combine zero or more consumer parse demands (`ParseDemand`, each declaring a
    requested `ParseDepth` `None < Packet < FieldTree`, an optional `IFieldObserver` paired with its watched-fields filter
    and its per-field `DisplayText` watch—defaulting to `FieldWatch.None` so tree-free parses format custom text and gated
    custom representations only for explicitly watched fields—an optional `ValueCache`, an optional `PacketIndex`, and a
    `RecordOnReplay` flag; `ParseDemand.ForFields` refuses a `null` observer) into one validated `ParsePlan` and effective
    `ParseOptions` ([core-stack § Parse demands, options, and plans](../../docs/reference/core-stack.md#parse-demands-options-and-plans)):
    an empty demand sequence shall yield depth `None` and require no parsing; any demand carrying an observer, value cache,
    or packet index shall raise the effective depth to at least `Packet`; field-tree construction shall be enabled only when
    the combined depth is `FieldTree` and skipped otherwise; identical cache or index references repeated across demands
    shall deduplicate while conflicting distinct caches, conflicting distinct indexes, foreign-stack caches or indexes,
    invalid `ParseDepth` values, missing observers when a watch or display-text watch is specified, and duplicate observer
    instances shall be refused with structured `ParsePlanErrorCode` values; observer order and each observer's watches shall
    be preserved; replay recording shall be enabled when any demand requests it; and `ParsePlan.ToString()` shall format the
    exact depth, watched-field and observer counts, cache, and index presence.
  - **Done when:** A developer combines demands from a field-tree viewer, a packet index, a value cache, and two observers
    (one specifying a per-field `DisplayText` watch) observing `FieldTree` depth, `Build` mode, preserved observer order and
    display-text watch, and the exact summary string; combines only an observer watching `3` fields observing `Packet` depth,
    `Skip` mode, and summary `"fields only, no tree (3 fields, 1 observer)"`; passes an empty demand list observing `None`
    depth and no parse needed; and triggers a missing-observer `ForFields` call and all seven `ParsePlanErrorCode` values
    observing structured refusal with no plan produced.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ParsePlan.cs`](../../NetworkInspector.Core/ParsePlan.cs) `ParsePlan.TryCreate`, [`ParseDemand.cs`](../../NetworkInspector.Core/ParseDemand.cs) `ParseDemand`

- **REQ-STACK-PARSE-RESULT** — The system shall represent protocol dissection outcomes (`ParseResult`) as three mutually
    exclusive states—a non-negative consumed byte count, a distinct `NotDispatched` marker (distinct from zero consumed
    bytes), or an expected `ParseError` (stored in a 4-byte tagged struct using synchronous thread-local detail storage for
    zero-overhead hot-path dispatch)—and shall represent generic sub-parse outcomes (`ParseResult<T>`) as either a typed
    value or an inline expected `ParseError` that propagates cleanly across threads without thread-local overwrite and
    without heap allocation on success paths.
  - **Done when:** A protocol returns consumed `0`, consumed `42`, `NotDispatched`, and a `ParseError` (observing `0`
    distinct from `NotDispatched` and zero heap allocations on success and not-dispatched paths), and `ParseResult<T>`
    returns a typed value or an inline `ParseError` preserved across thread boundaries while refusing reads of the absent
    side.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ParseResult.cs`](../../NetworkInspector.Core/ParseResult.cs) `ParseResult`, [`ParseResult.cs`](../../NetworkInspector.Core/ParseResult.cs) `ParseResult<T>`

- **REQ-STACK-REGISTRY-EXEC** — The system shall provide an immutable post-build runtime stack (`Stack`) exposing lock-free
    O(1) lookups by dense identifier and ordinal machine name for protocols, fields, field alias groups, index groups,
    protocol tables (plus full entry iteration for all five key types), heuristic tables, post-parsers, stream reassembly
    configurations, `BuildDiagnostics`, `Settings`, live `CoreLimitSet`, the shared `FrameInterfaceRegistry`,
    `IncludeExceptionStackTrace`, and direct parse-delegate resolution (returning `null` for unknown IDs or names); it shall
    allow registering and removing persistent stack-level field observers (`REQ-FIELD-OBSERVER`, incurring zero overhead on
    parses when none are registered); during
    dissection it shall track a monotonic first-parse packet-ID watermark (`0, 1, 2, ...`, refusing gaps and classifying any
    packet ID at or below the watermark as lock-free concurrent replay), return an expected `"stack"` parse error for unknown
    protocol IDs, unwind protocol call depth on error, invoke every protocol's `OnShutdown` hook once in registration order
    across concurrent callers isolating per-protocol failures into one `AggregateException` for explicit `Shutdown()`, and
    provide idempotent `Dispose()` that waits for any concurrent `Shutdown()` on another thread (or defers owned
    `SettingsManager` disposal on re-entrant same-thread `Dispose()` inside `OnShutdown`) while publishing captured shutdown
    exceptions in `ShutdownDiagnostics` rather than throwing.
  - **Done when:** Four reader threads concurrently query protocol, field, alias-group, index-group, table, and heuristic
    lookups and replay packets at or below the watermark while verifying unknown IDs return `null` (and unknown dispatch IDs
    return a `"stack"` parse error), a packet-ID gap is refused, persistent stack-level field observers can be registered and
    removed cleanly with zero overhead once removed, explicit `Shutdown()` runs every protocol in registration
    order even when the first throws (throwing `AggregateException` once and ignoring second calls), and concurrent or
    re-entrant `Dispose()` waits safely without disposing settings mid-shutdown and publishes shutdown failures in
    `ShutdownDiagnostics`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Stack.cs`](../../NetworkInspector.Core/Stack.cs) `Stack`

### Stack building and deferred registration

- **REQ-STACK-BUILDER-REG** — The system shall provide a single-threaded stack builder (`StackBuilder`) initialized with a
    `SettingsManager` (transferred to the built stack) and a shared `FrameInterfaceRegistry` that immediately registers
    built-in `root` and `packet` protocols, built-in fields (`root`, `packet`, `packet.id`, `packet.timestamp`,
    `packet.frame_source_id`, `packet.info`, `packet.unparsed_data`, `packet.error`, `packet.choice`), and all ten core
    limits (assigning `SessionReset` activation to `reassembly.*` limits, `Immediate` activation to all others, registering
    the three stream limits as inherited limits, and recording refused stored core limits as `BuildSettingWarning` entries);
    it shall allow registering protocols (with optional post-registration callback), fields (every field always belongs to a
    valid `IndexGroupId`: an explicitly supplied shared index group, or an automatically created/bound index group named
    identically to the field's machine name when none is given, including built-in fields), lazy-container output
    declarations (`DeclareLazyProducedGroups`, `DeclareProtocolLocalLazyOutput`, or open/undeclared default), field alias
    groups (non-empty, duplicate-free, owning-protocol members, defensively copied, preserving order and allowing
    heterogeneous field types), index groups, protocol tables and typed table entries (`U64`, `String`, `Bytes`, `Bool`,
    `Any`, by ID or name), heuristic protocol tables and parsers, post-parsers (kept sorted by ascending priority then
    registration order), stream reassembly configs (one per protocol, refusing a static buffer ceiling smaller than the
    static PDU ceiling), and settings through a scoped `SettingsRegistrar`; protocols, fields, and field alias groups shall
    share one ordinal conflict namespace where only a protocol's own container field may carry its owning protocol's name
    while protocol tables and heuristic tables keep separate namespaces; every registration shall validate all inputs
    (including non-null descriptions per `REQ-STACK-NAME-GRAMMAR`) before mutating state so failed calls leave no partial
    entry behind; and registration after `Build()` shall throw `InvalidOperationException`.
  - **Done when:** A developer registers protocols, fields (including a container field matching its owning protocol's name,
    an auto-grouped field, a declared lazy-produced-groups container, and an alias group coexisting with a same-named
    protocol table), dispatch tables, heuristic tables, post-parsers (observing priority-then-registration ordering), stream
    reassembly configs, and protocol settings; verifies cross-kind name collisions report the conflicting
    `RegistrationHolderKind`, invalid names/descriptions, unknown IDs, cross-protocol or duplicate alias members, duplicate
    reassembly configs, and a buffer ceiling smaller than the PDU ceiling leave builder state untouched; and verifies
    registration after `Build()` throws.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`StackBuilder.cs`](../../NetworkInspector.Core/StackBuilder.cs) `StackBuilder`

- **REQ-STACK-BUILDER-BUILD** — The system shall support order-independent deferred registration callbacks for protocols,
    fields, and protocol tables (validating name grammar at subscription, invoking immediately if already registered, else
    queuing in subscription order and firing after target commit with re-entrant subscriptions answered immediately and all
    waiting subscribers invoked even if an earlier subscriber throws without rolling back the registration) and a single-shot
    `Build()` operation that freezes all registries, name maps, sorted post-parsers, and pre-bound parse delegates,
    auto-discovers the `"frame"` protocol by name (recording a `MissingFrameProtocol` build warning when absent), emits
    `BuildCallbackWarning` entries for every still-unresolved deferred callback, binds live `frames.maxInterfaces` and
    `frames.maxCachedPayload` holders onto the shared `FrameInterfaceRegistry` only upon `Build()` (never while a replacement
    builder is still being configured), invokes every protocol's `OnStart` hook once in registration order isolating startup
    failures into `BuildStartupError` entries so sibling protocols still start, attaches all build diagnostics to the
    returned `Stack`, and refuses building a second stack from the same builder.
  - **Done when:** A developer subscribes deferred callbacks for a protocol, field, and table (one already registered, one
    registered later with a failing first subscriber and succeeding second subscriber, and one never registered), builds the
    stack without `"frame"` and with one protocol failing startup, and observes immediate firing for existing names, both
    subscribers executing on late commit without rollback, `MissingFrameProtocol` warning, unresolved callback warnings, and
    isolated `BuildStartupError` entries on `Stack.BuildDiagnostics` while later protocols still started, live interface/cache
    limits bound to the shared registry only after `Build()`, and a second `Build()` throwing `InvalidOperationException`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`StackBuilder.cs`](../../NetworkInspector.Core/StackBuilder.cs) `StackBuilder.Build`

### Declarative protocol authoring

- **REQ-STACK-PROTO-DECL** — The system shall provide a zero-reflection, compile-time declarative protocol authoring
    mechanism via the Roslyn incremental source generator `ProtocolGenerator` in `NetworkInspector.Generators` lowering onto
    the same public `IProtocol` and `IStackBuilder` API that authors can also implement directly in plain C#
    ([core-stack § Declarative protocol authoring](../../docs/reference/core-stack.md#declarative-protocol-authoring-protocolgenerator)),
    allowing a protocol author to declare a protocol's machine name, display name, and optional description, its typed fields
    (all thirteen `FieldType` values, with an explicit shared index group or an auto-assigned field-named index group, and
    optional description), its owned dispatch tables (all five key types, generating stable compile-time protocol-name and
    table-name constants and table-ID accessors), its external dispatch-table references (resolved via deferred table
    registration), its registrations into parent dispatch tables (`U64`, `String`, `Bool`, `Bytes`, `Any`), its protocol
    settings (all fourteen non-limit setting types — including `[PathSetting]` and `[PathArraySetting]` with `Kind`,
    `Filters`, `AllowRelative`, and optional `Placeholder` — registered via `SettingsRegistrar` and loaded into protocol
    backing fields before `OnRegisterCustom` runs), and optional custom setup, startup, and shutdown hooks; index groups
    shall be resolved in deterministic ordinal order regardless of declaration order, and compile-time diagnostics
    (`NIGEN001`–`NIGEN019`) shall reject duplicate field, setting, or table names within a protocol, invalid identifier
    characters, non-numeric enum-setting values, invalid hex byte-setting defaults, invalid boolean dispatch keys, invalid
    path-setting kinds, filters, or placeholders, and `null` elements in array-setting defaults without generating broken
    output.
  - **Done when:** A protocol author declares a protocol with fields (across multiple index groups), an owned `U64` table, an
    external table reference, a parent table registration, typed settings (including enum, byte-hex, `[PathSetting]`, and
    `[PathArraySetting]` with placeholders), and custom hooks, builds it observing stable name constants, deterministic
    registration order, loaded setting values visible in `OnRegisterCustom`, and compile-time diagnostics (`NIGEN001`–`NIGEN019`)
    rejecting duplicate field/setting/table names, invalid identifier characters, non-numeric enum pairs, odd-length hex
    defaults, and invalid path-setting metadata.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ProtocolGenerator.cs`](../../NetworkInspector.Generators/ProtocolGenerator.cs) `ProtocolGenerator`, [`SettingAttributes.cs`](../../NetworkInspector.Protocols/Attributes/SettingAttributes.cs) `PathArraySettingAttribute`
