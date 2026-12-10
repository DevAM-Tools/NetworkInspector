<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Core identifiers, metadata, errors, and modes — reference

Exact vocabularies, enum discriminants, diagnostic templates, and metadata fields for core identifiers, descriptors,
errors, and modes in `NetworkInspector.Core`. Requirements: [stack](../../spec/requirements/stack.md).

## Strong identifier spaces

- All eleven identifier types are `readonly record struct` value types wrapping non-negative 32-bit `int Value` (`0..int.MaxValue`, with `Invalid` sentinel `-1` validated by `ArrayIndexIdRange`).
- Each space exposes `IsValid`, `Invalid`, value equality, total ordering (`IComparable<T>`), hashing, invariant decimal `ToString`, and explicit `int` conversion. Distinct identifier types never implicitly convert to one another.
- Per-packet field slot indices are 16-bit unsigned (`ushort`, up to `65,534` slots per packet; `0xFFFF` and `0xFFFE` reserved sentinels).

| Identifier | Identifies | Scope / notes |
|------------|------------|---------------|
| `ProtocolId` | Registered protocol | Dense index in stack protocol table and packet index protocol bitmaps |
| `FieldId` | Registered field definition | Dense index in stack field table; disjoint from `FieldAliasGroupId` |
| `FieldAliasGroupId` | Registered field alias group | Own ID space; alias names never resolve through field-ID lookup |
| `IndexGroupId` | Registered cross-packet index group | Dense index in packet index group bitmaps |
| `ProtocolTableId` | Registered keyed protocol dispatch table | Dense index in stack protocol table list |
| `HeuristicProtocolTableId` | Registered heuristic protocol dispatch table | Dense index in stack heuristic table list |
| `PostParserId` | Registered post-parser | Registration-order tie-breaker after ascending `Priority` |
| `FrameSourceId` | Registered frame source | Owned by a `FrameInterfaceRegistry` |
| `FrameInterfaceId` | Registered capture interface | Owned by a `FrameInterfaceRegistry` |
| `FrameId` | Captured frame | Zero-based frame index within a source/session |
| `PacketId` | Parsed packet | Zero-based packet index within a session/stack |

## Metadata descriptors

| Descriptor | Properties | Notes |
|------------|------------|-------|
| `ProtocolInfo` | `Id`, `Name`, `UiName`, `Description` (`string?`) | Immutable after build |
| `FieldInfo` | `Id`, `ProtocolId`, `Name`, `UiName`, `FieldType`, `Description` (`string?`), `IndexGroup` (`IndexGroupId`), `HasProtocolLocalLazyOutput`, `LazyProducedGroups` | `UiName` is the default display-line label; every field belongs to a valid `IndexGroup` |
| `FieldAliasGroupInfo` | `Id`, `ProtocolId`, `Name`, `Description` (`string?`), `Members` (`ReadOnlyMemory<FieldId>`), `MemberCount` | Members may have heterogeneous `FieldType`s |
| `IndexGroupInfo` | `Id`, `Name` | Shared by name |
| `ProtocolTableInfo` | `Id`, `Name`, `UiName`, `KeyType`, `Description` (`string?`) | Key kind is `U64`, `String`, `Bytes`, `Bool`, or `Any` |
| `HeuristicProtocolTableInfo` | `Id`, `Name`, `UiName`, `Description` (`string?`), `OwningProtocolId` | Immutable after build |
| `PostParserInfo` | `Id`, `Priority` (default `0`, lower first), `ProtocolId`, `Description` (`string?`) | Sorted ascending by `(Priority, Id)` |
| `FrameInterfaceInfo` | `Id`, `SourceId`, `UiName`, `Description` (`string?`), `LinkType` (`LinkType?`), `Properties` | `UiName` validated by interface-name grammar; non-null `Description` validated by description grammar; `Properties` defensively copied into an immutable map |
| `FrameSourceInfo` | `Id`, `Source` (`IFrameSource?`), `UiName` (source UI name or decimal `Id`), `Description` (`string?`), `IsStoppable` | Atomic one-slot stop callback (`RegisterStopCallback`, `ClearStopCallback`, `Stop`) |

## Registration errors and holder kinds

| `RegistrationHolderKind` | Value | Noun in message |
|--------------------------|-------|-----------------|
| `Unknown` | `0` | `registration` |
| `Protocol` | `1` | `protocol` |
| `Field` | `2` | `field` |
| `FieldAliasGroup` | `3` | `field alias group` |

| Exception type | Properties | Message form |
|----------------|------------|--------------|
| `DuplicateNameRegistrationException` (same kind) | `Name`, `HolderKind = Unknown` | `Duplicate name: '{name}'` |
| `DuplicateNameRegistrationException` (shared namespace) | `Name`, `HolderKind` | `Duplicate name: '{name}' is already registered as a {noun}.` |
| `InvalidNameRegistrationException` | `Name` | `Invalid name: '{name}'. Names must be dot-separated C-style identifiers (e.g. "ip.src", "tcp.flags.syn").` |
| `InvalidUiNameRegistrationException` | `UiName` | `Invalid UI name: '{uiName}'. UI names must be non-empty, single-line text without control characters.` |
| `NotFoundRegistrationException` | `Message` | Caller-supplied detail naming missing ID or name |

## Parse error kinds and standard messages

`ParseError.ToString()` returns `Message` when non-empty, else the `Kind` name. `ParseError` never embeds raw packet payload bytes.

| `ParseErrorKind` | Value | Standard factory message |
|------------------|-------|--------------------------|
| `InsufficientData` | `0` | `"Insufficient data"` or `"Insufficient data: expected {expected} bytes, got {actual}"` |
| `InvalidData` | `1` | Caller detail (or empty → `"InvalidData"`) |
| `Custom` | `2` | Caller detail (or empty → `"Custom"`) |
| `InternalError` | `3` | Caller detail (no protocol name) |
| `FieldAppendFailed` | `4` | `"Field append failed: packet may be finalized or field tree full."` (no protocol name) |
| `FieldTypeMismatch` | `5` | `"Field type mismatch for '{fieldName}': expected {expected}, got {actual}"` (no protocol name) |
| `ProtocolTableMissing` | `6` | Caller detail (optional protocol name) |

## Build diagnostics

| Diagnostic | Severity | Properties | Message form |
|------------|----------|------------|--------------|
| `BuildCallbackWarning` (`Protocol` / `Field` / `ProtocolTable`) | `Warning` | `Kind`, `Name`, `CallbackCount` | `Unresolved deferred callback(s) ({callbackCount}) for {kind} '{name}'.` |
| `BuildCallbackWarning` (`MissingFrameProtocol`) | `Warning` | `Kind = MissingFrameProtocol`, `Name = "frame"`, `CallbackCount = 0` | `Required protocol '{name}' was not registered; link-layer parsing will be skipped.` |
| `BuildSettingWarning` | `Warning` | `Key`, `Reason` (`SettingLoadResult`), `Detail` | `{key}: {detail}` |
| `BuildStartupError` | `Error` | `ProtocolId`, `ProtocolName`, `ProtocolUiName`, `Exception` | `Protocol '{protocolName}' failed during startup: {exception.Message}` |

`ToString()` on `BuildCallbackWarning` and `BuildStartupError` formats as `[{Severity}] {Message}`.

## Modes, buffer-bind, parse-precondition, and source/export error vocabularies

| Vocabulary | Values |
|------------|--------|
| `FieldTreeMode` | `Build = 0` (default; full tree), `Skip = 1` (no field storage; index/cache/observer hooks still run; only root readable) |
| `ScanMode` | `Full` (upfront scan/index; `EstimatedFrameCount` ready on open), `Lazy` (incremental scan; `EstimatedFrameCount` absent until EOF) |
| `ErrorToleranceMode` | `Tolerant` (default; skip recoverable items, count and report), `Strict` (stop on first recoverable error; already-read frames stay accessible) |
| `BufferBindFailure` | `None = 0`, `TableFull = 1` (255 additional buffers reached), `Sealed = 2` (packet buffer table frozen) |
| `ParseFailure` | `None = 0`, `InvalidFrame = 1`, `NotFinalized = 2`, `MaterializerActive = 3`, `RegistryMismatch = 4`, `StackMismatch = 5`, `InvalidFieldTree = 6`, `CacheStackMismatch = 7`, `IndexStackMismatch = 8`, `ParseIdGap = 9`, `InvalidPacketId = 10` |
| `FrameReadErrorKind` | `CorruptedBlock`, `DecompressionFailure`, `UnresolvedInterface`, `MalformedHeader`, `ChecksumMismatch`, `Other`, `TruncatedStream`, `SourceFileChanged` |
| `FrameReadErrorEventArgs` | `FrameIndex` (`int`, `-1` if absent), `FileOffset` (`long`, `-1` if absent), `Kind`, `Message` |
| `ExportErrorKind` | `UnsupportedType`, `MalformedData`, `SerializationError`, `CompressionFallback`, `IoError`, `Other`, `StackMismatch` |
| `ExportErrorEventArgs` | `ItemIndex` (`int`, `-1` if absent), `Kind`, `Message` |
