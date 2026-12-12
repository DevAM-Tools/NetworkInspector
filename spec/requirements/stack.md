<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Stack

**Purpose:** Provide the core protocol stack infrastructure: name validation, settings layout, core trust-boundary limit catalog, link-type registry, binary/compression/PRNG primitives, strong identifiers, metadata descriptors, source/exporter/protocol contracts, dispatch tables, stack assembly, and declarative protocol authoring.
**Consumers:** Library developers assembling and querying stacks, contract authors implementing protocols, capture sources, and exporters, data readers interpreting link types and metadata, and operators configuring core limits and settings.
**Not for:** Concrete protocol dissectors, concrete capture-file readers, concrete export writers, display-filter evaluation, or user-interface presentation.

### Core primitives, layout, limits catalog, and link types

- **REQ-STACK-STANDALONE** — The system shall build and run `NetworkInspector.Core` with no third-party runtime NuGet
    dependencies beyond `NetworkInspector.Values`, `NetworkInspector.Limits`, and `NetworkInspector.Settings` (plus the
    compile-time `NetworkInspector.Generators` analyzer), exposing one uniform cross-platform `.NET 10` API across Windows,
    Linux, and macOS (x64 and ARM64).
  - **Done when:** A library developer inspects `NetworkInspector.Core.csproj` confirming only `Values`, `Limits`, and
    `Settings` runtime references and runs a smoke test using the public core primitives without external runtime packages.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Core.csproj`](../../NetworkInspector.Core/NetworkInspector.Core.csproj) `ProjectReference`

- **REQ-STACK-NAME-GRAMMAR** — The system shall validate identifier names, display names, interface display names, and
    descriptions (`NameValidation`) according to the exact rules in
    [core-primitives § Name grammars](../../docs/reference/core-primitives.md#name-grammars) (descriptions permit arbitrary
    tooltip-safe prose including line breaks `\n`/`\r`, `%`, `&`, punctuation, and Unicode with no formal length limit while
    refusing all other Unicode control characters), completing in linear time without heap allocation.
  - **Done when:** A contract author validates `ip.src` (accepted), `1ip` and `ip..src` (refused as identifier names),
    `"   "` (accepted as a display name, refused as an interface display name), `"eth0"` (accepted as an interface display
    name), `"eth0\n"` (refused as both display and interface display name), and `"100% & flags\nLine 2"` (accepted as a
    description) versus `"bad\0desc"` and `"bad\u001Bdesc"` (refused as descriptions).
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NameValidation.cs`](../../NetworkInspector.Core/NameValidation.cs) `NameValidation`

- **REQ-STACK-STORAGE-LAYOUT** — The system shall provide the fixed application settings storage layout
    (`CoreSettingsLayout`: application folder `NetworkInspector`, fixed top-level folders `application` and `profiles` with
    no reserved-folder list, lock file `.ni-settings.lock`, ownership manifest `.ni-settings-owned`) and the three setting
    scopes (`SettingScope.Application`, `SettingScope.Profile`, and `SettingScope.Session`) specified in
    [core-primitives § Application settings storage layout and scopes](../../docs/reference/core-primitives.md#application-settings-storage-layout-and-scopes)
    so every front end reads and writes the same disk layout and names the same scopes.
  - **Done when:** A library developer inspects `CoreSettingsLayout` and `SettingScope` and observes application folder
    `NetworkInspector`, fixed folder constants `application` and `profiles`, lock file `.ni-settings.lock`, ownership
    manifest `.ni-settings-owned`, and setting scopes `Application` (0), `Profile` (1), and `Session` (2).
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`CoreSettingsLayout.cs`](../../NetworkInspector.Core/Settings/CoreSettingsLayout.cs) `CoreSettingsLayout`, [`SettingScope.cs`](../../NetworkInspector.Core/Settings/SettingScope.cs) `SettingScope`

- **REQ-STACK-LIMIT-POLICY** — The system shall format the application limit change hint and limit hit sentence for any
    limit declaration (`CoreLimitPolicy`) using the exact templates in
    [core-primitives § Core limit policy](../../docs/reference/core-primitives.md#core-limit-policy), refusing an empty,
    whitespace-only, punctuation-only, or control-character (`Cc`, `U+2028`, `U+2029`) event description.
  - **Done when:** An operator triggers a limit hit for key `valuecache.maxRows` with event `"Recorded 1000001 rows"` and
    effective limit `1000000` and reads `"Recorded 1000001 rows. Limit: 1000000 (setting valuecache.maxRows). Change it with
    ni settings set valuecache.maxRows <value> or --set valuecache.maxRows=<value>."`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`CoreLimitPolicy.cs`](../../NetworkInspector.Core/Limits/CoreLimitPolicy.cs) `CoreLimitPolicy`

- **REQ-STACK-LIMIT-CATALOG** — The system shall publish the catalog (`CoreLimits`) of all ten core trust-boundary limit
    declarations with the exact keys, units, defaults, hard ranges (all finite by default, all allowing `off`, with
    `frames.maxInterfaces` allowing up to `536,870,908`), and seven help texts in
    [core-primitives § Core limit catalog](../../docs/reference/core-primitives.md#core-limit-catalog), and shall provide a
    thread-safe live limit set (`CoreLimitSet`) whose holders follow a stack's settings when registered and fall back to
    immutable fixed defaults when absent or standalone.
  - **Done when:** A library developer verifies `CoreLimits.All` passes duplicate-key validation with 10 declarations, inspects
    `CoreLimitSet.Defaults` observing each default ceiling, and builds a stack with `valuecache.maxRows` set to `5000` and
    observes the stack's live holder immediately reporting ceiling `5000` while `CoreLimitSet.Defaults` remains `100,000,000`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`CoreLimits.cs`](../../NetworkInspector.Core/Limits/CoreLimits.cs) `CoreLimits`, [`CoreLimitSet.cs`](../../NetworkInspector.Core/Limits/CoreLimitSet.cs) `CoreLimitSet`

- **REQ-STACK-LINK-TYPES** — The system shall represent link-layer header types (`LinkType`) as open numeric identifiers
    matching the tcpdump `LINKTYPE_*` registry, providing the 165 named constants and exact display names
    (`LinkTypeExtensions.GetDisplayName`) in
    [core-primitives § Link types](../../docs/reference/core-primitives.md#link-types), preserving unknown numeric values
    without loss, and returning their invariant decimal number as the display name without failing.
  - **Done when:** A capture-reader developer inspects `LinkType.Ethernet` (`1`) and reads `"Ethernet (IEEE 802.3)"`, inspects
    `LinkType.LinuxSll2` (`276`) and reads `"Linux Cooked Capture v2"`, and formats unknown `(LinkType)999` reading `"999"`
    while preserving the numeric value `999`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`LinkType.cs`](../../NetworkInspector.Core/LinkType.cs) `LinkType`

- **REQ-STACK-ENDIAN-READ** — The system shall read 16-, 32-, and 64-bit signed and unsigned integers in configured
    big-endian or little-endian byte order from byte spans (`EndianReader`) and conditionally byte-swap already-loaded 16-,
    32-, and 64-bit integers without heap allocation, refusing spans shorter than the requested integer width rather than
    reading out of bounds.
  - **Done when:** A capture-reader developer reads `[0x01, 0x02, 0x03, 0x04]` with a big-endian reader as `0x01020304`, with
    a little-endian reader as `0x04030201`, swaps `0x1234` when byte-swapped to `0x3412` and leaves it `0x1234` when native,
    and receives an `ArgumentOutOfRangeException` on a 3-byte span for a 32-bit read.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`EndianReader.cs`](../../NetworkInspector.Core/EndianReader.cs) `EndianReader`

- **REQ-STACK-LZ4-CODEC** — The system shall compress and decompress raw headerless LZ4 blocks (`Lz4Codec`) according to
    [core-formats § LZ4 raw block format](../../docs/domain/core-formats.md#lz4-raw-block-format) and
    [core-primitives § LZ4 block codec parameters](../../docs/reference/core-primitives.md#lz4-block-codec-parameters) into
    caller-supplied spans: reporting the worst-case compressed size bound (`n + n / 255 + 16`, refusing inputs `< 0` or above
    `0x7E000000` bytes), returning `0` on empty input, refusing compression when input is shorter than 12 bytes, exceeds
    `0x7E000000`, does not fit in the output buffer, or produces output strictly larger than input, expanding overlapping
    back-references (`offset < matchLength`) accurately on decompression, refusing any truncated, out-of-bounds, zero-offset,
    backward-out-of-range, or length-overflowing compressed block without writing past the caller buffer, and supporting
    lock-free concurrent compression and decompression across threads.
  - **Done when:** A library developer compresses a 1,024-byte repetitive block and decompresses it back byte-for-byte into a
    1,024-byte buffer, observes refusal on an 11-byte input and on incompressible data, expands an overlapping `offset = 1`
    run-length match accurately, and observes refusal without out-of-bounds writes on a crafted block with `offset = 0`,
    truncated continuation bytes, and an `0xFF` length-overflow flood.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Lz4Codec.cs`](../../NetworkInspector.Core/Lz4Codec.cs) `Lz4Codec`

- **REQ-STACK-PRNG-SEQUENCE** — The system shall provide a deterministic non-cryptographic `xoroshiro128++` generator
    (`Xoroshiro128PlusPlus`) per
    [core-formats § xoroshiro128++, SplitMix64, and Lemire bounded range](../../docs/domain/core-formats.md#xoroshiro128-splitmix64-and-lemire-bounded-range)
    and [core-primitives § Deterministic generator parameters](../../docs/reference/core-primitives.md#deterministic-generator-parameters),
    producing identical 64/32/16/8-bit draws, unbiased `[min, max)` bounded draws (returning `min` when `min >= max`),
    per-frame derived seeds, and bit-for-bit identical bulk byte fills (auto-seeding an uninitialized zero state as seed `0`)
    across scalar and SIMD paths for the same seed.
  - **Done when:** A synthetic-source developer seeds two generators with `42`, draws 64-, 32-, 16-, and 8-bit values,
    draws bounded range `[5, 5)` observing `5` and `[10, 3)` observing `10`, fills 15-byte and 100-byte buffers observing
    identical bytes across runs and scalar vs vector paths, and observes a default-initialized generator producing the exact
    same sequence as seed `0`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Xoroshiro128PlusPlus.cs`](../../NetworkInspector.Core/Xoroshiro128PlusPlus.cs) `Xoroshiro128PlusPlus`

### Identifiers, metadata descriptors, errors, and modes

- **REQ-STACK-STRONG-IDS** — The system shall provide eleven distinct, strongly typed, dense zero-based identifier spaces
    (`ProtocolId`, `FieldId`, `FieldAliasGroupId`, `IndexGroupId`, `ProtocolTableId`, `HeuristicProtocolTableId`,
    `PostParserId`, `FrameSourceId`, `FrameInterfaceId`, `FrameId`, `PacketId`;
    [core-types § Strong identifier spaces](../../docs/reference/core-types.md#strong-identifier-spaces)) sharing one uniform
    value-type interface (`IsValid`, `Invalid` sentinel distinct from identifier `0`, value equality, total ordering,
    hashing, invariant decimal formatting, and raw numeric inspection) so distinct identifier spaces cannot be implicitly
    mixed while per-packet field slot indices stay compact 16-bit (`65,534` fields per packet).
  - **Done when:** A developer exercises all eleven identifier spaces, verifying distinct spaces cannot be implicitly mixed,
    identifier `0` is valid and distinct from `Invalid`, out-of-range negative integers (other than sentinel `-1`) are
    rejected, and equality, ordering, hashing, and decimal text `"42"` are consistent for identifier `42`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ArrayIndexIdRange.cs`](../../NetworkInspector.Core/Ids/ArrayIndexIdRange.cs) `ArrayIndexIdRange`, [`PacketId.cs`](../../NetworkInspector.Core/Ids/PacketId.cs) `PacketId`, [`FieldId.cs`](../../NetworkInspector.Core/Ids/FieldId.cs) `FieldId`

- **REQ-STACK-METADATA-INFOS** — The system shall expose immutable, thread-safe metadata descriptors for protocols, fields,
    field alias groups (preserving member field registration order and allowing heterogeneous member field types), index
    groups, protocol tables, heuristic protocol tables, post-parsers (ordered by ascending priority with registration ID as
    tie-breaker), and capture interfaces (validating the interface display name and any non-null description against
    `REQ-STACK-NAME-GRAMMAR` and storing a frozen defensive copy of caller-supplied metadata properties), per
    [core-types § Metadata descriptors](../../docs/reference/core-types.md#metadata-descriptors).
  - **Done when:** A developer constructs a `FrameInterfaceInfo` with name `"eth0"` and a mutable property dictionary, then
    mutates the original dictionary and observes the descriptor's properties unchanged; passing a blank name `"   "` or
    control-character description is refused; inspecting a `FieldAliasGroupInfo` returns its member field IDs in registration
    order.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FrameInterfaceInfo.cs`](../../NetworkInspector.Core/Infos/FrameInterfaceInfo.cs) `FrameInterfaceInfo`, [`FieldAliasGroupInfo.cs`](../../NetworkInspector.Core/Infos/FieldAliasGroupInfo.cs) `FieldAliasGroupInfo`, [`FieldInfo.cs`](../../NetworkInspector.Core/Infos/FieldInfo.cs) `FieldInfo`

- **REQ-STACK-SOURCE-STOP** — The system shall represent registered frame source metadata (`FrameSourceInfo`) with a display
    name falling back to the decimal source identifier when no source name exists, and a thread-safe single-slot stop
    callback that refuses duplicate registration, supports clearing without invocation, treats stopping an unregistrable
    source as a no-op, invokes the callback without holding internal locks, retains the callback for retry when it returns
    `false`, and clears the slot when it returns `true` only if no newer registration replaced it.
  - **Done when:** A developer registers a stop callback on `FrameSourceInfo`, observes a second registration refused,
    invokes `Stop()` while the callback returns `false` and observes `IsStoppable == true`, invokes `Stop()` again returning
    `true` and observes `IsStoppable == false`, and verifies a concurrent re-registration during an in-flight stop is not
    cleared by the finishing first callback.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FrameSourceInfo.cs`](../../NetworkInspector.Core/Infos/FrameSourceInfo.cs) `FrameSourceInfo`

- **REQ-STACK-REG-ERRORS** — The system shall report stack registration failures as structured `RegistrationException`
    subtypes distinguishing duplicate names (`DuplicateNameRegistrationException` reporting `RegistrationHolderKind` —
    `Protocol`, `Field`, `FieldAliasGroup`, or `Unknown` — across the shared protocol/field/alias namespace), invalid
    identifier names (`InvalidNameRegistrationException`), invalid display names (`InvalidUiNameRegistrationException`), and
    missing referenced entities (`NotFoundRegistrationException`), per
    [core-types § Registration errors and holder kinds](../../docs/reference/core-types.md#registration-errors-and-holder-kinds).
  - **Done when:** A developer triggers a duplicate name collision where a field collides with an existing protocol `"ip"`
    and observes `DuplicateNameRegistrationException` naming `"ip"` and `RegistrationHolderKind.Protocol`, and triggers
    invalid identifier, invalid display name, and not-found exceptions observing each distinct type and detail text.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`RegistrationException.cs`](../../NetworkInspector.Core/Errors/RegistrationException.cs) `RegistrationException`, [`DuplicateNameRegistrationException.cs`](../../NetworkInspector.Core/Errors/DuplicateNameRegistrationException.cs) `DuplicateNameRegistrationException`

- **REQ-STACK-PARSE-ERRORS** — The system shall report protocol dissection failures as structured `ParseError` values
    covering all seven `ParseErrorKind` values (`InsufficientData`, `InvalidData`, `Custom`, `InternalError`,
    `FieldAppendFailed`, `FieldTypeMismatch`, `ProtocolTableMissing`), optional protocol name, and detail message (falling
    back to the kind name when empty) per
    [core-types § Parse error kinds and standard messages](../../docs/reference/core-types.md#parse-error-kinds-and-standard-messages),
    with zero heap allocation on successful parses, inline `ParseError` value propagation across threads in `ParseResult<T>`
    (while synchronous 4-byte `ParseResult` keeps zero-overhead TLS error storage on the producing thread), and never
    embedding raw packet payload bytes in error messages.
  - **Done when:** A protocol author constructs each of the seven `ParseErrorKind` values (including expected/actual byte
    counts and expected/actual field types), transfers a failed `ParseResult<T>` to another thread and reads identical kind,
    protocol name, and text, observes an empty detail message formatting as the kind name, and measures zero heap allocations
    across repeated successful parse results.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ParseError.cs`](../../NetworkInspector.Core/Errors/ParseError.cs) `ParseError`, [`ParseErrorKind.cs`](../../NetworkInspector.Core/Errors/ParseErrorKind.cs) `ParseErrorKind`

- **REQ-STACK-BUILD-DIAGNOSTICS** — The system shall represent non-fatal stack-build diagnostics (`BuildDiagnostic`) with
    severity (`Warning` or `Error`) covering unresolved deferred callbacks (`BuildCallbackWarning` for protocols, fields,
    protocol tables, and missing required `frame` protocol with callback count `0`), refused stored settings falling back to
    effective defaults (`BuildSettingWarning`), and isolated per-protocol startup errors (`BuildStartupError`), formatted per
    [core-types § Build diagnostics](../../docs/reference/core-types.md#build-diagnostics).
  - **Done when:** A developer inspects a missing-frame `BuildCallbackWarning` (severity `Warning`, count `0`, text naming
    `"frame"`), an unresolved field `BuildCallbackWarning` (severity `Warning`, count `2`), a `BuildSettingWarning` (severity
    `Warning`), and a `BuildStartupError` (severity `Error`, text naming the protocol and failure reason).
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`BuildDiagnostic.cs`](../../NetworkInspector.Core/BuildDiagnostic.cs) `BuildDiagnostic`, [`BuildCallbackWarning.cs`](../../NetworkInspector.Core/BuildCallbackWarning.cs) `BuildCallbackWarning`, [`BuildStartupError.cs`](../../NetworkInspector.Core/BuildStartupError.cs) `BuildStartupError`

- **REQ-STACK-MODES-ERRORS** — The system shall provide the closed mode, failure, and recoverable-error vocabularies shared
    by capture sources, exporters, and packet parsing (`FieldTreeMode`, `ScanMode`, `ErrorToleranceMode`,
    `BufferBindFailure`, `ParseFailure`, `FrameReadErrorKind` / `FrameReadErrorEventArgs` with optional 64-bit frame index
    and file offset, and `ExportErrorKind` / `ExportErrorEventArgs` including `StackMismatch` with optional 64-bit item
    index) per [core-types § Modes, buffer-bind, parse-precondition, and source/export error vocabularies](../../docs/reference/core-types.md#modes-buffer-bind-parse-precondition-and-sourceexport-error-vocabularies).
  - **Done when:** A developer inspects all values of each mode and failure vocabulary, constructs `FrameReadErrorEventArgs`
    and `ExportErrorEventArgs` with both `null` and 64-bit offsets/indices, and verifies error tolerance defaults to
    `Tolerant` and field-tree mode defaults to `Build`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FieldTreeMode.cs`](../../NetworkInspector.Core/FieldTreeMode.cs) `FieldTreeMode`, [`ParseFailure.cs`](../../NetworkInspector.Core/ParseFailure.cs) `ParseFailure`, [`FrameReadErrorEventArgs.cs`](../../NetworkInspector.Core/Errors/FrameReadErrorEventArgs.cs) `FrameReadErrorEventArgs`

### Source, listener, and export contracts

- **REQ-STACK-EXPORT-TARGET** — The system shall validate export entry names (`ExportEntryName`: `Main` or `/`-separated
    lower-case ASCII segments of 1–255 characters `[a-z0-9_.-]` with no empty segment, no leading or trailing dot, and no
    Windows device stem `con`/`prn`/`aux`/`nul`/`com0`–`com9`/`lpt0`–`lpt9` on any OS;
    [core-frames-contracts § Export entry name grammar](../../docs/reference/core-frames-contracts.md#export-entry-name-grammar))
    and define a host export-target contract (`IExportTarget`) that opens write-only, non-seekable streams by entry name
    without thread affinity, reports expected open failures with a one-sentence reason instead of throwing, and never blocks
    waiting for previously opened entries to close.
  - **Done when:** An exporter author constructs `ExportEntryName.Main` (text `""`, display `"(main)"`) and
    `"fields/field_12.parquet"` (accepted), observes refusal with a clear reason on `""`, `"../a"`, `"a//b"`, `"A.csv"`,
    `"a."`, `"nul.parquet"`, and a 256-character segment, and opens two concurrent write-only streams on an in-memory
    `IExportTarget` without deadlock.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ExportEntryName.cs`](../../NetworkInspector.Core/Interfaces/ExportEntryName.cs) `ExportEntryName`, [`IExportTarget.cs`](../../NetworkInspector.Core/Interfaces/IExportTarget.cs) `IExportTarget`

- **REQ-STACK-SOURCE-CONTRACTS** — The system shall define the pull-based frame-source contract family (`IFrameSource`,
    `IRandomAccessFrameSource`, `IFrameSourceStatistics`, `IErrorTolerantFrameSource`, `FileSourceOptions`): single-threaded
    start-once and next-frame pull, thread-safe running state and monotonic 64-bit statistics with saturating skip/error
    counts, optional thread-safe single-frame and batch random access (`GetFramesById` writing every caller slot and polling
    cancellation before the first ID and at least once per 64 IDs), configurable error tolerance stopping after frames
    preceding the first recoverable error in `Strict` mode while preserving random access, and file-source options preserving
    distinct `null` preload budget for never-preload vs finite byte budget per
    [core-frames-contracts § Source, listener, and exporter contract summary](../../docs/reference/core-frames-contracts.md#source-listener-and-exporter-contract-summary).
  - **Done when:** A capture-source author implements `IRandomAccessFrameSource`, calls `GetFramesById` across 130 IDs with a
    pre-filled caller buffer observing stale entries overwritten with invalid frames and cancellation honored within 64 IDs,
    and verifies `FileSourceOptions` and error-tolerance semantics.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`IFrameSource.cs`](../../NetworkInspector.Core/Interfaces/IFrameSource.cs) `IFrameSource`, [`IRandomAccessFrameSource.cs`](../../NetworkInspector.Core/Interfaces/IRandomAccessFrameSource.cs) `IRandomAccessFrameSource`

- **REQ-STACK-LISTENER-EXPORTER** — The system shall define the single-threaded push listener, parse-demand, and exporter
    contract family (`IFrameListener`, `IPacketListener`, `IParseDemandSource`, `IExporterStatistics`,
    `IExportByteProgress`, `IErrorTolerantExporter`): frame and packet listeners returning `false` to unsubscribe with
    idempotent `OnFinish` notifications, parse-demand sources declaring a stable demand, saturating `int` exporter
    statistics (`WrittenCount`, `SkippedCount`, `ErrorCount`), monotonic in-memory 64-bit `EstimatedOutputBytes` without
    filesystem probing, and configurable exporter error tolerance (`Tolerant` skips and notifies `ItemSkipped`; `Strict`
    notifies `ItemSkipped` once for the triggering error and aborts immediately; non-fatal advisories do not abort
    `Strict`; fatal I/O aborts in both modes) per
    [core-frames-contracts § Source, listener, and exporter contract summary](../../docs/reference/core-frames-contracts.md#source-listener-and-exporter-contract-summary).
  - **Done when:** A developer implements a packet listener returning `false` on the third packet, observes `OnFinish` called
    once (and tolerated on a second call), verifies `EstimatedOutputBytes` increases monotonically in memory, and verifies
    `Strict` mode notifies `ItemSkipped` once for the triggering export error and aborts immediately.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`IPacketListener.cs`](../../NetworkInspector.Core/Interfaces/IPacketListener.cs) `IPacketListener`, [`IErrorTolerantExporter.cs`](../../NetworkInspector.Core/Interfaces/IErrorTolerantExporter.cs) `IErrorTolerantExporter`

### Agent access

- **REQ-STACK-AGENT-GUIDE** — The system shall ship a concise agent guide ([`docs/agents/core.md`](../../docs/agents/core.md),
    fitting within one screen) documenting `NetworkInspector.Core`'s capabilities, error conventions, and three worked C# API
    calls (field tree lookup, columnar value cache, and tree-free field observer) whose expected outputs are verified by
    automated tests.
  - **Done when:** A developer reads `docs/agents/core.md` (≤ 1 screen) and runs `CoreApiSampleTests` executing all three
    worked API calls observing exact expected outputs.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`core.md`](../../docs/agents/core.md) `Worked API Calls`

## Retired

- **REQ-STACK-SETTINGS-LAYOUT** — The system shall provide the fixed application settings storage layout and the three
    setting scopes (`Application`, `Profile`, `Session`) specified in
    [core-primitives § Application settings storage layout and scopes](../../docs/reference/core-primitives.md#application-settings-storage-layout-and-scopes)
    so every front end reads and writes the same disk layout and names the same scopes.
  - **State:** retired · **Replaced by:** REQ-STACK-STORAGE-LAYOUT · **Why:** profiles moved into the fixed `profiles/` folder,
    removing the reserved host folders from the storage layout.
