<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Core stack, tables, and protocol contracts reference

Exact enumerations, dispatch cache bounds, built-in `packet` / `root` fields, parse options, parse plan rules, stack
execution, builder rules, and Roslyn source-generator protocol authoring for `NetworkInspector.Core` and
`NetworkInspector.Generators`.

## Protocol tables and dispatch caches

### `ProtocolTableKeyType` and `DispatchKeyKind`

| Value | `ProtocolTableKeyType` | `DispatchKeyKind` | Semantics |
|-------|------------------------|-------------------|-----------|
| `0` | `U64` | `None` (no table hop) | — |
| `1` | `String` (ordinal) | `U64` | Unsigned 64-bit numeric key |
| `2` | `Bytes` (`BytesKey`) | `String` | Ordinal case-sensitive string key |
| `3` | `Bool` | `Bytes` | Content-equal byte key; `BytesKey.ToString()` formats uppercase hex with no separators (`"AB01"`, `""` for empty) |
| `4` | `Any` (keyless catch-all) | `Bool` | Boolean `false` / `true` dispatch |
| `5` | — | `Any` | Keyless wildcard dispatch |

- **Table lifecycle:** Populated single-threaded during build; immutable and lock-free readable after build. Duplicate registration of the same `ProtocolId` under one key is a no-op; distinct protocols keep registration order. Registering a key of the wrong `KeyType` throws `InvalidOperationException`.
- **Heuristic table (`HeuristicProtocolTable`):** Evaluates `IHeuristicParser.Test(ReadOnlySpan<byte>)` in registration order without allocation and returns the first matching `ProtocolId`.
- **Pre-computed `U64` dispatch caches (`DispatchCacheHelper`):**
  - Built once in `IProtocol.OnStart(Stack)`.
  - Only keys with **exactly one** registered protocol are cached; keys with `0` or `>= 2` protocols remain uncached so callers fall back to full table dispatch. Unknown `ProtocolTableId` yields an empty cache.
  - **Dense domain bound (`FACT`):** `domainSize` must be in `1..65,536` (16-bit protocol key domain); values `< 1` or `> 65,536` throw `ArgumentOutOfRangeException`.
  - Dense and sparse `ulong` dispatch caches forward `DispatchContext.ForU64(tableId, key, context.SelfProtocolId)` to `Stack.CallDispatchedProtocol`.

## Built-in packet protocol

- **`RootProtocol`:** `Name = "root"`, `UiName = "Root"`, `Description = "Owning protocol for the root field"`. Owns the synthetic root field (`RootFieldId`). `Parse` returns `0`.
- **`PacketProtocol`:** `Name = "packet"`, `UiName = "Packet"`, `Description = "Top-level packet protocol with metadata fields and frame dispatch"`.
  - Index groups: `"packet"` (recorded on every parse), `"packet.unparsed"` (recorded only when main dispatch succeeded and `frameConsumed < data.Length`).
  - Fields registered by `PacketProtocol`:

| Field name | UI name | `FieldType` | Index group | Description |
|------------|---------|-------------|-------------|-------------|
| `packet` | `Packet` | `None` | `packet` | Container for packet-level metadata |
| `packet.id` | `Packet Id` | `U64` | `packet` | Unique sequential packet identifier |
| `packet.timestamp` | `Timestamp` | `Timestamp` | `packet` | Capture timestamp |
| `packet.frame_source_id` | `Frame Source` | `U64` | `packet` | Frame source identifier |
| `packet.info` | `Info` | `String` | `packet` | Packet summary/info line set by sub-protocols (appended deferred at step 5) |
| `packet.unparsed_data` | `Unparsed Data` | `Bytes` | `packet.unparsed` | Trailing bytes the frame protocol did not consume (zero-copy slice) |

- **Execution order:**
  1. Record `"packet"` group presence (`root` group is recorded eagerly by `Packet` when indexing starts).
  2. If the packet has field consumers: emit `packet`, `packet.id`, `packet.timestamp`, `packet.frame_source_id`.
  3. Dispatch to `FirstProtocolOverride` (if valid) else `stack.FrameProtocolId` inside exception containment (errors recorded as `packet.error` / `ErrorCount`; already-appended fields survive).
  4. Execute all `stack.PostParsers` in order (each receiving root as parent, errors isolated individually).
  5. Inside a `FieldAppendException` guard (so full-tree packets never trigger outer index rollback):
     - If main dispatch succeeded and `frameConsumed < data.Length`: record `"packet.unparsed"` group and (if field consumers are active) append `packet.unparsed_data`.
     - If field consumers are active and `packet.info` is wanted: append deferred `packet.info` and record its slot index.
  6. Return `data.Length`.

## Ingest gate and parse context rules

- **`IngestGate`:** Watermark starts at `-1` (none). `IsReplay(in context, id)` is `context.IsReplay || id.Value <= Volatile.Read(ref _Watermark)`. `Enter(in context, id)` throws `InvalidOperationException` if `IsReplay`, increments single-thread nesting depth, and returns an `IngestScope` `ref struct` guard. Disposing `IngestScope` decrements nesting depth, and when nesting reaches `0` and `id.Value > watermark`, release-stores `_Watermark = id.Value`.
- **`ParseContext`:** Stack-scoped `readonly ref struct` (`ParseContext.Empty` has `HasIndex = false`, `HasFieldTree = true`, `IsReplay = false`, `SelfProtocolId = ProtocolId.Invalid`, `Dispatch = DispatchContext.None`). Carries thread-local physical protocol depth across nested/reentrant parses.
- **`LazyContext`:** Stack-scoped `readonly ref struct` carrying `Container` (`MutField`), `Input` (`FieldValue`), and optional `Shared` state object.

## Parse demands, options, and plans

### `ParseDepth`

| Value | Name | Meaning |
|-------|------|---------|
| `0` | `None` | Frames only; do not parse into packets |
| `1` | `Packet` | Parse packets with `FieldTreeMode.Skip` (index, value cache, observers, packet metadata) |
| `2` | `FieldTree` | Parse packets with `FieldTreeMode.Build` (full field tree) |

- Convenience presets on `ParseDemand`: `FramesOnly` (`Depth = None`), `FieldTree` (`Depth = FieldTree`), `ForFields(observer, watch)` (`Depth = Packet`).
- `ParseObserver`: `Observer` (required), `Watch` (defaults to `FieldWatch.None`), `DisplayText` (`FieldWatch`, default `FieldWatch.None`: selects which fields have custom text and gated custom representation built in a tree-free parse).
- `ParseOptions`: `FieldTree` (default `Build`), `Cache` (default `null`), `RecordOnReplay` (default `false`), `Index` (default `null`), `FirstProtocol` (default `null`), `Observers` (default empty).

### `ParsePlanErrorCode`

| Value | Name | Trigger |
|-------|------|---------|
| `0` | `None` | No error |
| `1` | `MultipleValueCaches` | Two or more demands specify distinct `ValueCache` instances |
| `2` | `MultipleIndexes` | Two or more demands specify distinct `PacketIndex` instances |
| `3` | `CacheStackMismatch` | A demand's `ValueCache` belongs to a different stack |
| `4` | `MissingObserver` | A demand specifies a non-`None` `Watch` or `DisplayText` watch without an `Observer` |
| `5` | `InvalidDepth` | A demand carries a `ParseDepth` outside `{None, Packet, FieldTree}` |
| `6` | `DuplicateObserver` | The same `IFieldObserver` instance appears in more than one demand |
| `7` | `IndexStackMismatch` | A demand's `PacketIndex` belongs to a different stack |

### `ParsePlan.ToString()` summary format

| Effective depth & observers | Base text | Optional suffixes (in order) |
|-----------------------------|-----------|------------------------------|
| `Depth == None` | `"none"` | — |
| `Depth == FieldTree`, `0` observers | `"field tree"` | `", value cache"`, `", index"` |
| `Depth == FieldTree`, `N >= 1` observers | `"field tree (N observer[s])"` | `", value cache"`, `", index"` |
| `Depth == Packet`, `0` observers | `"packet only, no tree"` | `", value cache"`, `", index"` |
| `Depth == Packet`, `N >= 1` observers, any observer watches `All` | `"fields only, no tree (all fields, N observer[s])"` | `", value cache"`, `", index"` |
| `Depth == Packet`, `N >= 1` observers, none watches `All` | `"fields only, no tree (K field[s], N observer[s])"` (`K` = distinct watched field count across observers) | `", value cache"`, `", index"` |

## Parse outcomes and stack runtime

- **Protocol outcome (`ParseResult`):**
  - Compact 4-byte tagged struct with three mutually exclusive states: consumed byte count (`int >= 0`), `ParseResult.NotDispatched` (distinct from `0` consumed bytes), or `ParseError` (error detail kept in synchronous TLS for zero-overhead per-frame dispatch; read on the producing thread via `TryGetError` or propagated via `TryPropagateError`).
  - `ToString()` formats: `"Ok(<n>)"`, `"NotDispatched"`, `"Error(<error.Message>)"`.
  - Generic fallible sub-parse outcome (`ParseResult<T>`): carries `ParseError` inline so error details survive `async` and cross-thread boundaries.
- **Stack runtime (`Stack`):**
  - Immutable post-build name lookups (ordinal case-sensitive) and dense zero-based ID arrays for protocols, fields, field alias groups, index groups, protocol tables, heuristic tables, post-parsers, stream reassembly configs, build diagnostics, settings manager, live core limits (`CoreLimitSet`), shared `FrameInterfaceRegistry`, and `IncludeExceptionStackTrace`.
  - Persistent stack-level field observers: thread-safe registration (`Stack.RegisterFieldObserver`) and idempotent removal (`Stack.RemoveFieldObserver` or `FieldObserverRegistration.Dispose`) on `Stack` (with `FieldWatch`, optional `DisplayText` watch, and `FieldObserverCount`), merged after per-parse observers when non-empty and incurring zero per-parse overhead when empty.
  - Protocol dispatch: unknown `ProtocolId` returns `ParseError.Custom("stack", "Invalid protocol ID: <id>")`.
  - Depth limit (`packet.maxProtocolDepth`, minimum depth `4`): shallow dispatches with zero-based `depth < 4` skip reading the live limit; at `depth >= 4`, if `depth >= effective.Ceiling`, returns `ParseError.Custom("stack", ...)` with the `packet.maxProtocolDepth` hit sentence (`"Protocol dispatch requested level <depth + 1>"`).
  - Shutdown latch states: `0` (running) → `1` (shutting down on owning thread) → `2` (done). `Shutdown()` runs every `IProtocol.OnShutdown(Stack)` once in registration order and throws `AggregateException` to the first caller if any failed; `Dispose()` triggers shutdown if not yet run, captures shutdown exceptions into `ShutdownDiagnostics` without throwing, and waits until state `2` (or defers final settings-manager disposal on re-entrant same-thread `Dispose()` inside `OnShutdown`).

## Stack builder rules and built-in registrations

- **Built-ins registered by `StackBuilder` constructor (before any caller registration):**
  - Protocols: `root` (`RootProtocol`), `packet` (`PacketProtocol`).
  - Fields (every field always belongs to a valid `IndexGroupId` — explicit shared group, or auto-assigned group named identically to the field): `root` (owned by `root`, `FieldType.None`, auto-group `root`), `packet` (`None`, group `packet`), `packet.id` (`U64`, group `packet`), `packet.timestamp` (`Timestamp`, group `packet`), `packet.frame_source_id` (`U64`, group `packet`), `packet.info` (`String`, group `packet`), `packet.unparsed_data` (`Bytes`, group `packet.unparsed`), `packet.error` (`String`, auto-group `packet.error`), `packet.choice` (`String`, auto-group `packet.choice`, description `"Groups alternative parse results from ambiguous protocol dispatch"`).
  - Lazy-container output scopes (frozen at `Build()`): (1) **Declared index groups** (`DeclareLazyProducedGroups` — exact non-empty list of index groups the container may emit, keeping sibling lazy containers in the same protocol closed when disjoint), (2) **Protocol-local** (`DeclareProtocolLocalLazyOutput` — emits only fields of its owning protocol, keeping foreign protocols' watches from expanding it), or (3) **Open / undeclared** (default safe fallback for extension containers that may emit foreign-protocol fields).
  - Core limits: all 10 registered on `SettingsManager` (`reassembly.*` with `SettingActivation.SessionReset`, all others with `SettingActivation.Immediate`; `reassembly.maxStreamPduSize`, `reassembly.maxStreamBufferSize`, and `reassembly.maxStreamRebases` registered as inherited limits); refused preloaded/stored values recorded as `BuildSettingWarning` entries in `BuildDiagnostics`.
- **Conflict namespaces (all ordinal case-sensitive):**
  - Shared namespace: **protocols**, **fields**, and **field alias groups** (first registration wins; duplicate throws `DuplicateNameRegistrationException` with `RegistrationHolderKind`: `Protocol`, `Field`, or `FieldAliasGroup`). Sole exception: a protocol's own container field may share its owning protocol's name.
  - Separate namespaces: **protocol tables**, **heuristic protocol tables**, and **index groups** (may share names with fields/aliases, e.g. alias `"udp.port"` and table `"udp.port"`).
- **Build sequence (`StackBuilder.Build`):**
  1. Marks the builder built so a second build or post-build registration throws `InvalidOperationException`.
  2. Collects registration diagnostics (`BuildSettingWarning`) + unresolved deferred callbacks (`BuildCallbackWarning` for `Protocol`, `Field`, `ProtocolTable`).
  3. Freezes arrays, pre-binds protocol parse delegates, sorts post-parsers by `(Priority asc, Id asc)`, freezes ordinal name maps and stream reassembly configs, and auto-discovers `"frame"` protocol (`MissingFrameProtocol` warning if absent).
  4. Binds live `frames.maxInterfaces` and `frames.maxCachedPayload` holders onto `FrameInterfaceRegistry` (deferred until `Build()` so preparing a replacement builder never alters an active capture).
  5. Calls `IProtocol.OnStart(Stack)` in registration order, catching any startup exception into `BuildStartupError` on `Stack.BuildDiagnostics` so later protocols still start.

## Declarative protocol authoring (`ProtocolGenerator`)

Protocol authors have two equivalent authoring paths targeting the same `IProtocol` contract and `IStackBuilder` API:

- **Manual authoring:** Implement `IProtocol` (`Name`, `UiName`, `Description`, `OnStart`, `OnShutdown`, `Parse`) and call `IStackBuilder` registration methods directly.
- **Declarative authoring (`NetworkInspector.Generators` Roslyn source generator):** Annotate a `partial` protocol class with `[Protocol(...)]`, `[Field(...)]`, `[ProtocolTable(...)]`, `[ExternalProtocolTable(...)]`, `[RegisterIn*Table(...)]`, and setting attributes (`[BoolSetting]`, `[StringSetting]`, `[DoubleSetting]`, `[ULongSetting]`, `[LongSetting]`, `[BytesSetting]`, `[EnumSetting]`, `[*ArraySetting]`, `[PathSetting]`, `[PathArraySetting]`, with optional `Placeholder`, `Filters`, `AllowRelative`, and `Kind` where applicable). The generator validates declarations at compile time and emits:
  - Stable compile-time constants (`ProtocolName`, table name constants) and `IProtocol` metadata properties.
  - `RegisterFields(IStackBuilder, ProtocolId)` executing in deterministic order:
    1. Resolve referenced index groups sorted in ordinal order (`StringComparer.Ordinal`).
    2. Register declared fields across all 13 `FieldType` values.
    3. Register owned dispatch tables (`U64`, `String`, `Bytes`, `Bool`, `Any`) and expose public table-ID properties.
    4. Subscribe external table references via `WhenProtocolTableRegistered`.
    5. Register declared settings via `SettingsRegistrar` (including `RegisterPathSetting`, `RegisterPathArraySetting`, and `placeholder`).
    6. Register protocol into parent dispatch tables.
    7. Load current setting values from `builder.Settings` into protocol backing fields (falling back to declared defaults).
    8. Invoke optional `OnRegisterCustom(IStackBuilder, ProtocolId)` partial hook.
  - Lifecycle wrappers delegating `OnStart` / `OnShutdown` to optional partial hooks.

### Compile-time validation diagnostics (`NIGEN001`–`NIGEN019`)

| Diagnostic | Condition |
|------------|-----------|
| `NIGEN001`–`NIGEN003` | Duplicate field, setting, or dispatch table name within one protocol |
| `NIGEN004` | Invalid character outside `[A-Za-z0-9._]` in protocol, field, index-group, or dispatch-table name |
| `NIGEN005` | Non-numeric value in `[EnumSetting]` `Name=Value;...` allowed-values pair |
| `NIGEN006`–`NIGEN008` | Generic protocol class, nested protocol class, or protocol class in global namespace |
| `NIGEN009` | Non-boolean key in `[RegisterAtBoolTable]` |
| `NIGEN010` | Unknown `*FieldAttribute` type (warning) |
| `NIGEN011` | Odd-length or non-hex `DefaultHex` in `[BytesSetting]` |
| `NIGEN012`–`NIGEN014` | Non-`partial` protocol class, incomplete attribute payload (warning), or `null` element in array-setting default |
| `NIGEN015`–`NIGEN016` | Lazy-append analyzer diagnostics (preventing premature custom-text allocation and capturing closures in lazy populators) |
| `NIGEN017` | Invalid `SettingPathKind` on `[PathSetting]` or `[PathArraySetting]` |
| `NIGEN018` | Invalid `Placeholder` (control character, `U+2028`, or `U+2029`) on setting attributes |
| `NIGEN019` | Invalid `Filters` syntax or filters specified on `SettingPathKind.Folder` |
