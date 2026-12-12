<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Changelog

All notable changes to this project are documented here.
Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

---

## [0.27.0] — Unified exporter contracts, opt-out dashboard layout persistence, and cross-library hardening

Delta since 0.26.0. Version is `0.27.0` in `Directory.Build.props`.

**Unified exporter lifecycle, limits, and error contracts.** All nine exporters (`PcapngExporter`, `BlfExporter`,
`AscExporter`, `TextExporter`, `CsvExporter`, `JsonExporter`, `PbfExporter`, `ParquetExporter`, and `DuckDbExporter`)
now share one lifecycle and error contract: calling `OnFinish()` with zero items (without a fatal error or pre-open
cancellation) always writes a valid empty file or dataset, `ItemSkipped` fires once for the triggering error in
`ErrorToleranceMode.Strict` mode as well as for fatal errors and non-fatal advisories, and `ExporterLimits.All` expands
to six trust-boundary limits registered via `ExporterLimits.Register(settings)`.

**Capture, text, binary, and columnar format alignment.** PCAPNG aligns default `export.pcapngSnapLength` to `128 MiB`
and decimal timestamp resolutions to `0..=9`; BLF and ASC align Vector CAN/CAN FD/CAN XL/LIN/Ethernet/FlexRay bounds,
anchor clamping, channel validation, and enhanced default LIN checksums (adding `AscExporter.Builder.WithTimestampTimeZone`
and built-in ASC `timeZone`); Text enforces `export.maxTextLength` via `LimitValue` and escapes Unicode bidi/line
separators; PBF writes deterministic headers without wall-clock timestamps and accepts field IDs `>= 32,768` in both
`Standard` and `Columnar` formats; and DuckDB aligns its schema with Parquet (`packet_id BIGINT`, `value_timestamp_ns`,
ascending `catalog` ordering, and symlink-checked staging).

**Opt-out dashboard layout persistence and BaseApp hardening.** Applications can disable dashboard layout persistence
before build via `WidgetBuilder.DisableLayoutPersistence()` (or `WidgetRegistry.DisableLayoutPersistence()`), starting
from `DefaultLayout` without reading or writing `"dashboard"` in `ui-state.json` and omitting the dashboard layout menu,
layout transfer/reset commands, and `ui.layoutImportSize`. UI state saves are serialized and drained asynchronously on
shutdown (`UiStateFile.CloseAsync`), default layouts are validated and frozen before disk access, and widget ID
allocation, body buffering, access-token reads, clipboard/shell JS imports, log redaction, and file matching are hardened.

**Cross-library hardening.** Added atomic `FrameInterfaceRegistry.RegisterBatch`, hardened `LiveSource` startup/disposal
and cancellation cleanup, prevented untouched legacy built-in source defaults from shadowing live limits, fixed ASC
date-offset detection, validated `RegexTimeout` on blank filters, isolated throwing job and license-consent observers,
added single-pass JSON depth tracking and preflight save sizing in `NetworkInspector.Settings`, and made plugin
cancellation asynchronous with full multi-kind commit rollback in `PluginRegistry`.

### Highlights

| Area | What you get | Start here |
| --- | --- | --- |
| Exporters contracts & limits | 6 limits in `ExporterLimits.All`, valid empty outputs, `Strict` `ItemSkipped`, `WithLimits` | [Exporters reference](docs/reference/exporters.md) |
| Exporters agent guide | Worked examples for PCAPNG, BLF, ASC, Text, CSV, JSON, PBF, Parquet, and DuckDB | [Exporters agent guide](docs/agents/exporters.md) |
| Opt-out dashboard layout | `WidgetBuilder.DisableLayoutPersistence()`, `CoreComposition.IsLayoutPersistenceEnabled` | [Widget requirements](spec/requirements/widget.md) |
| Atomic interface batches | `FrameInterfaceRegistry.RegisterBatch`, `FrameInterfaceRegistration`, `LiveSource` batch start | [Frame contracts](docs/reference/core-frames-contracts.md) |

### Breaking

- **`TextExporter.Builder.WithMaxTextLength(int)` replaced by `WithMaxTextLength(LimitValue)`.** Pass
  `LimitValue.Of(length)` (range `1`–`16,777,216`) or `LimitValue.Off` for unlimited output; `0` is now rejected.
- **`PcapngExporter.Builder.WithTimestampResolution(byte)` restricts exponents to `0..=9`.** Values above `9` are now
  rejected to prevent 64-bit tick overflow, and default `export.pcapngSnapLength` increases from `262,144` B to
  `128 MiB` (`134,217,728` B; pass `LimitValue.Off` for IDB `snaplen = 0`).
- **DuckDB schema aligns with Parquet (`packet_id BIGINT`, `value_timestamp_ns`).** `packet_id` changes from `INTEGER`
  to `BIGINT` across `packets`, `packet_buffers`, `topology`, and `field_{id}`, and `Timestamp` field tables rename
  `value` to `value_timestamp_ns`. Update SQL queries or readers expecting 32-bit `packet_id` or `field_{id}.value` on
  timestamp columns.
- **`ExporterLimits` constructor expands from 3 to 6 optional parameters and bounds `export.maxBatchSize` at `1 GiB`.**
  Binary callers compiled against the 3-parameter constructor must recompile, and explicit `WithMaxBlockSize` values
  above `1 GiB` are now rejected.
- **Zero-item `OnFinish()` now creates a valid empty output file or dataset across all nine exporters.** Callers or
  scripts asserting that no output file exists when zero frames or packets were written must check `WrittenCount == 0`
  instead (fatal errors and pre-open cancellation still suppress output creation).
- **`IErrorTolerantExporter.ItemSkipped` now fires once in `ErrorToleranceMode.Strict` mode.** Handlers expecting
  `ItemSkipped` only in `Tolerant` mode must account for the single triggering error event in `Strict` mode, fatal
  errors, and non-fatal advisories.
- **Unspecified BLF LIN checksum model (`0`) now writes `enhanced` (model `1`).** Previously BLF wrote `classic`
  (model `0`), diverging from `AscExporter`.
- **`SemanticVersion` constructor and `StorageNames` enforce stricter validation.** `SemanticVersion(major, minor,
  patch, preRelease)` throws `ArgumentOutOfRangeException` above `MaxTextLength` (`256`), and
  `StorageNames.TryReadNameFile` / `DeleteNameFile` throw `ArgumentException` on separators, colons, traversal segments,
  or control characters.

### Added

- **Expanded `ExporterLimits` catalog and `WithLimits` across all nine exporters.** Added `ExporterLimits.MaxTextLength`
  (`export.maxTextLength`, default `256`), `ExporterLimits.BlfMaxContainerSize` (`export.blfMaxContainerSize`, default
  `10 MiB`, `64 KiB`–`64 MiB`), `ExporterLimits.PcapngSnapLength` (`export.pcapngSnapLength`, default `128 MiB`,
  `1 B`–`2,147,483,612 B`, `off` allowed), `ExporterLimits.Register(SettingsManager)`, and `WithLimits(ExporterLimits)`
  on every exporter builder with uniform `explicit > live Limit > default` precedence.
- **Exporter reference, agent guide, and living specifications.** Added [Exporters reference](docs/reference/exporters.md),
  [Exporters agent guide](docs/agents/exporters.md) (indexed from [docs/agents.md](docs/agents.md)), and exporter
  requirement and test specs (`spec/requirements/exporters*.md`, `spec/tests/exporters*.md`).
- **ASC header time-zone support and CAN error frames.** Added `AscExporter.Builder.WithTimestampTimeZone(TimeZoneInfo)`
  (default `TimeZoneInfo.Utc`), built-in ASC plugin `timeZone` option, and `AscWriter.WriteCanErrorFrame` for SocketCAN
  error frames (`ErrorFrame`).
- **Per-item flush option on `ExportOutput` and stream targets.** Added optional `flushPerItem` parameter on
  `ExportOutput.FromStream`, `ExportOutput.FromTarget`, and `ToTarget` (enabled by default for `ExportOutput.Stdout()`).
- **Opt-out dashboard layout persistence.** Added `WidgetBuilder.DisableLayoutPersistence()`,
  `WidgetRegistry.DisableLayoutPersistence()`, `WidgetBuilder.IsLayoutPersistenceEnabled`,
  `WidgetRegistry.IsLayoutPersistenceEnabled`, and `CoreComposition.IsLayoutPersistenceEnabled`. When disabled, the
  dashboard starts from `DefaultLayout`, neither reads nor writes `"dashboard"` in `ui-state.json`, omits the dashboard
  layout menu popover, omits `dashboard.export`/`import`/`importUndo`/`restoreKept`/`reset` and `ui.layoutImportSize`,
  and omits the dashboard layout from the close report's saved list.
- **Atomic frame interface batch registration (`NetworkInspector.Core`).** Added `FrameInterfaceRegistry.RegisterBatch`
  and `FrameInterfaceRegistration` so multi-interface sources register all interfaces under one capacity check and
  snapshot publication or leave the registry unchanged on failure.
- **Nullable legacy BLF source overrides (`NetworkInspector.Sources`).** Added `LegacyPreloadBudget`,
  `LegacyCacheBudget`, `LegacyMaxUncompressedContainerSize`, and `LegacyMaxDecompressionConcurrency` on
  `BlfSourceOptions` so built-in plugin defaults do not shadow configured live limits.

### Changed

- **Deterministic PBF headers and large field-ID parity.** `PbfExporter` omits wall-clock creation timestamps from file
  headers and writes field IDs `>= 32,768` normally in both `Standard` and `Columnar` layouts (omitting only those IDs
  from the 4 KiB presence bitmaps).
- **Built-in exporter plugin options.** Exposed `maxNestingDepth` across hierarchy packet exporters, `maxTextLength` on
  `text`, `blfMaxContainerSize` on `blf`, and `pcapngSnapLength` on `pcapng` alongside legacy aliases without shadowing
  live limits when untouched.
- **Unified Vector bus bounds and anchor behavior.** `BlfExporter` and `AscExporter` validate Classic CAN (`<= 8` B),
  CAN XL (`1..=2,048` B), and LIN (`<= 8` B), set the relative-time anchor strictly from the first valid written frame,
  clamp earlier timestamps to `0` with one advisory, and skip invalid channel properties with `SerializationError`.
- **Single-pass non-seekable JSON depth tracking and lazy settings enumeration.** `JsonConfigFile.TryLoadFromStream`
  tracks nesting depth while streaming through `BoundedReadStream` so non-seekable streams report `settings.maxJsonDepth`,
  and `SettingsManager.Load` lazily enumerates `FileSettingsStore` files to bound directory work under
  `settings.maxGroupFiles`.

### Fixed

- **Exporters safety, error sanitization, and pipeline cleanup (`NetworkInspector.Exporters`, `DuckDb`).** Sanitized
  untrusted text echoed in export errors to 32 Unicode scalar values with `U+FFFD` replacement (`ExportErrorText`),
  escaped Unicode line/paragraph separators and bidi controls in `TextExporter`, prevented 32-bit overflow in
  `TextExporter` byte truncation, guarded `DuckDbBulkWriter` destination/WAL/staging/parent paths against symlinks,
  preserved `BatchWriterPipeline` lost-batch visibility with full memory barriers and aggregated disposal cleanup,
  checked `BlfWriter` 32-bit `object_count` overflow and returned `ArrayPool` buffers on errors, aligned `Pbf`
  `StandardBlockBuilder` nesting depth checks with `FieldTreeCursor`, and removed the redundant `PreviousFieldStore`
  duplicate.
- **BaseApp UI state, dashboard, auth, and HTTP buffering (`NetworkInspector.BaseApp*`).** Serialized `UiStateFile`
  saves and awaited timer drainage in `CloseAsync()` while reading state files through a single handle without TOCTOU
  size windows; validated and froze `DefaultLayout` before touching disk; prevented floating-point overflow on
  `DashboardState.Resize` and `Int64` wrap-around on single/batch widget ID reservation; restored split shares on
  `pointercancel` in `DashboardPage.razor.js` and aligned `DashboardView` divider width calculation; guarded
  `AccessToken.TryRead` / `Matches` against concurrent rotation zeroing; fixed `ArrayPool` buffer leaks on canceled or
  faulted HTTP body reads via `BoundedBodyBuffer`; retried failed/canceled JS module imports in `ClipboardWriter` and
  `ShellScript`; matched typed filenames exact-first and rejected ambiguous case-folded matches in `FileBrowser`;
  redacted log categories in `BaseLoggerProvider`; checked `_Broken` in `LogFile.Enabled`; serialized popup answers
  before closing the popup; and wrapped `TextRegistry` languages in a read-only snapshot.
- **Core, Sources, Filter, Jobs, Licensing, Settings, Plugins, and Values.** Fixed `SequenceStreamBuffer` offset-addition
  overflow and validated `Enum.IsDefined(fieldType)` in `StackBuilder`; guarded `LiveSource.Start` against concurrent
  `Dispose` via `_StateStarting` and released cancellation registrations on stop/bound/cancel; prevented untouched
  built-in ASC/BLF/PCAPNG source defaults from overriding live limits; fixed `AscDateParser` mistaking calendar hyphens
  for time-zone offsets; validated `FilterCompileOptions.RegexTimeout` on blank expressions and bound evaluation contexts
  inside `try/finally`; committed unlocked FIFO job promotions before rejecting a full queue, isolated throwing
  `JobManager.HandlerFailed` observers, and replaced the `long.MinValue` sentinel in `JobProgress` with explicit flags;
  resolved `FileLicenseConsentStore.RootFolder` to a full path, isolated throwing `LicenseConsentGate.Opened` listeners,
  excluded design-only `contentFiles` (`buildAction=None`, `copyToOutput=false`) in `AssetsGraph`, and rejected
  colliding input/output paths in `CollectOptions`; preflighted serialized group and manifest sizes against
  `settings.maxFileSize` in `SettingsManager.Save` / `SaveChanged` before mutating disk and returned read-only
  `PathRules` filters; canceled plugin stopping and timeout tokens asynchronously (`SignalStoppingAsync` /
  `_CancelAsync`) and rolled back partial multi-kind commits in `PluginRegistry` while snapshotting
  `SourceRegistration.FileExtensions`; and prevented spurious intermediate `TimeSpan` overflow in `Timestamp.Add` /
  `Subtract` via `Int128` alongside up-front length checks in `IPv6Address.TryParse`.

---

## [0.26.0] — Pluggable stores, license consent gate, file picker UX, stack observers, and Sources hardening

Delta since 0.25.0. Version is `0.26.0` in `Directory.Build.props`.

**Pluggable settings and license consent.** Library callers and embedded hosts can now persist settings through any
`ISettingsStore` (`FileSettingsStore` or `MemorySettingsStore`) and enforce hash-bound license acceptance via
`LicenseConsentGate` + `ILicenseConsentStore` without direct filesystem coupling. The CLI adds `ni licenses` to print
the embedded open-source license inventory and third-party notices offline.

**File picker, drives, and shell feedback.** `FileBrowser` and `SettingEditor` now offer Windows drive switching
(`files.drives`), entry metadata (compact IEC sizes and nullable modified timestamps), multi-folder selection,
narrow-viewport responsive layout, and bounded `ui.fileListTimeout` enumeration off the UI thread so stalled disks or
blocked network shares never freeze the application. Interactive controls give immediate press feedback and never
silently drop disabled clicks.

**Stack observers, jobs limits, filter lexing, values, and generators.** `Stack.RegisterFieldObserver(in ParseObserver)`
attaches reusable observers via a disposable `FieldObserverRegistration` handle; `NetworkInspector.Jobs` adds
`jobs.maxActive`, `jobs.maxQueued`, and `jobs.textLength` (`JobText`); filter lexing fixes `0b:`-prefixed MAC, hex-byte,
and IPv6 literals outside brackets alongside nesting/regex hardening; `NetworkInspector.Values` adds `CivilTime`,
`TimeParseOptions`, and `TimeTextOptions`; and `NetworkInspector.Generators` adds `NIGEN017`–`NIGEN019`.

**Capture sources hardening, limit alignment, and live-capture fixes.** All capture readers (`PcapngSource`,
`PcapngStreamSource`, `BlfSource`, `BlfStreamSource`, `AscSource`, `AscStreamSource`, `CachedFrameSource`,
`RandomFrameSource`, and `LiveSource`) now share uniform `explicit > LiveLimits > default` option precedence,
`SourcesLimits.All` (18 limits including `asc.maxReportedSkips`, `blf.containerCacheSize` up to `64 GiB`, and
`pcapng.maxInterfaces` aligned to `536,870,908`), hardened untrusted metadata/compression/timestamp parsing, and
low-overhead Windows/Linux/macOS live capture.

### Highlights

| Area | What you get | Start here |
| --- | --- | --- |
| Settings stores | `ISettingsStore`, `FileSettingsStore`, `MemorySettingsStore`, FIFO lock timeout | [Settings README](NetworkInspector.Settings/README.md) |
| License consent & CLI | `LicenseConsentGate`, `ILicenseConsentStore`, `LicenseInventory`, `LicenseBuildCli`, `ni licenses` | [Licensing agent guide](docs/agents/licensing.md) |
| File picker & UX | `files.drives`, `ui.fileListTimeout`, entry metadata, multi-folder rules, press feedback | [File picker ADR](docs/decisions/file-picker-timeout-and-multipick.md) |
| Stack, Jobs, Filter, Values | `Stack.RegisterFieldObserver`, `jobs.maxActive`/`maxQueued`/`textLength`, `0b:` lexing, `CivilTime` | [Core agent guide](docs/agents/core.md) |
| Capture Sources | Hardened PCAPNG/BLF/ASC/Cache/Random/Live readers, `SourcesLimits.All`, `asc.maxReportedSkips`, agent guide | [Sources agent guide](docs/agents/sources.md) |

### Breaking

- **`FileEntry.Modified` is now nullable (`DateTimeOffset?`).** JSON `"modified"` in `files.list` results may be `null`
  when the operating system cannot supply a modification timestamp. Callers must handle `null`.
- **`CoreLimits.MaxLazyDepth` / `CoreLimitSet.MaxLazyDepth` (`packet.maxLazyDepth`) removed.** Protocol encapsulation
  recursion is governed by `CoreLimits.MaxProtocolDepth` (`packet.maxProtocolDepth`). Remove references to
  `MaxLazyDepth` and `packet.maxLazyDepth`.
- **`JobText` moved from `NetworkInspector.BaseApp.Core.Jobs` to `NetworkInspector.Jobs`.** Update imports to
  `NetworkInspector.Jobs.JobText` (`BoundedJobText`, `BoundText`, `BoundDescription`).
- **`JobManager` constructor adds optional limit parameters.** Binary callers targeting the old 2-parameter constructor
  must recompile against `JobManager(TimeProvider, Limit, Limit? maxActive = null, Limit? maxQueued = null, Func<LimitDefinition, string>? changeHint = null)`.

### Added

- **Pluggable settings stores (`ISettingsStore`, `FileSettingsStore`, `MemorySettingsStore`).** `SettingsManager` and
  `SettingsManagerFactory.Create` / `CreateApplication` accept any `ISettingsStore`, supporting FIFO sync/async folder
  locking with `settings.folderLockTimeout`, cancellation, transactional rollback on dispose, and confined external
  JSON configs.
- **Standalone license consent gate, inventory API, and CLI command.** Added `LicenseConsentGate`,
  `ILicenseConsentStore` (`FileLicenseConsentStore`, `MemoryLicenseConsentStore`), `LicenseInventory.TryCreate`,
  `Summary`, `EntriesByKind`, `Filter`, `DefaultMaxInventoryBytes` (16 MiB), `LicenseHash.IsValid`/`TryFormatShort`/
  `KindName`, bundled SPDX templates (`Apache-2.0`, `BSD-2-Clause`, `ISC`, `Zlib`) in `LicenseBuildCli`, `ni licenses
  [--summary | --json]`, and automatic `LICENSE` file packing in all NuGet packages.
- **File picker drives, metadata, multi-folder selection, and `ui.fileListTimeout`.** Added `files.drives` command,
  `ui.fileListTimeout` (default `30 s`, `1 s`–`5 min`, `off`), `BoundedFileAccess`, compact IEC file sizes and nullable
  modified timestamps, deduplicated `Folder` multi-selection in `base.fileBrowser` and `PathArray` editors, responsive
  narrow-viewport layout (`320 × 568`), immediate `transition: none` press feedback, and `aria-disabled="true"` /
  `data-tip` / `aria-description` disabled reasons.
- **Persistent stack observers, jobs limits, calendar timestamps, and generator diagnostics.** Added
  `Stack.RegisterFieldObserver(in ParseObserver)` / `FieldObserverRegistration` / `RemoveFieldObserver` /
  `FieldObserverCount`, `FieldInfo.LazyProducedGroups`, `MutField.TryGetEffectLayerKey`, `SaturatingInterlocked`,
  `NameValidation.IsValidDescription`, `FragmentReassembler.ReassembledCount`/`EvictedCount`, and `long`
  `SequenceStreamBuffer.BufferedLength`; `JobsLimits.MaxActive` (`jobs.maxActive`), `JobsLimits.MaxQueued`
  (`jobs.maxQueued`), `JobsLimits.TextLength` (`jobs.textLength`), and `NetworkInspector.Jobs.JobText`; `CivilTime`,
  `TimeParseOptions` (`Rfc3339`, `ShortForms`), `TimeTextOptions`, and
  `Timestamp.TryFromCivil`/`FromCivil`/`ToCivil`/`MinValue`/`MaxValue`; and source-generator error diagnostics
  `NIGEN017`–`NIGEN019` for path-setting attributes and placeholders.
- **Capture sources limits and diagnostics.** Added `AscSource.MaxReportedSkipsLimit` (`asc.maxReportedSkips`, default
  `100,000`), `SourcesLimits.All` (18 limits), `CachedFrameSource.CorruptedBlockCount` and
  `CachedFrameSource.TryFrameById(id, out frame, out corrupted)`, public read-only `LiveSource.StartupWarnings`, and
  [Sources agent guide](docs/agents/sources.md).
- **Living specifications, reference docs, and agent guides.** Added synchronized requirement/test specifications,
  domain specs, reference tables, and library agent guides across Core, Filter, Jobs, Licensing, Limits, Settings,
  Sources, and BaseApp; retired the unbuilt FrameBuilder draft specification so a future redesign starts fresh.

### Changed

- **Cross-format source limits and precedence.** Aligned `pcapng.maxInterfaces` maximum to `536,870,908` (matching
  `frames.maxInterfaces`), widened `blf.containerCacheSize` maximum to `64 GiB` with KiB-weighted 2Q caching, raised
  ASC Ethernet `MaxDataLength` to `9,018` B (supporting 802.1Q VLAN and jumbo frames), and enforced uniform
  `explicit > LiveLimits > default` option precedence across ASC, PCAPNG, BLF, Cache, and Live options.
- **Exact extraction watches.** `FieldWatch.ForExtraction` now delivers strictly the requested field IDs while still
  expanding deferred containers that hold them.
- **Live capture `off` defaults and multi-interface tuning.** `live.snapLength = off` now requests `16 MiB` and reports
  the active numeric ceiling on cut; `live.kernelBufferSize = off` tapers per-handle shares across multi-handle `"any"`
  captures; idle `pcap_stats` polling is amortized once per read timeout with an event-driven wakeable wait instead of
  busy-sleeping.

### Fixed

- **Filter lexing and hardening (`NetworkInspector.Filter`).** Fixed `0b:`/`0B:`-prefixed MAC addresses, hex-byte
  sequences, and IPv6 addresses outside `[...]` brackets being misread as binary integers (while keeping slice/binary
  bounds inside brackets intact), exposed `FilterProgram.MaxDepth`/`TermCount` and `FilterError.UnknownField`, and
  hardened parser nesting depth, regex quantifiers, string escaping, and diagnostic sanitization.
- **Limits, Core, and Protocols (`NetworkInspector.Limits`, `NetworkInspector.Core`, `NetworkInspector.Protocols`).**
  Made 64-bit `Limit` reads/writes tear-free on 32-bit processes (`Interlocked` on 32-bit, zero-overhead `Volatile` on
  64-bit), validated custom `ILimitUnit` contracts and Unicode scalar text lengths in `LimitDefinition`, and keyed
  per-packet `EffectStore<TEffect>` entries by `ulong LayerKey` across IPv4, IPv6, TCP, UDP, HTTP/1.1, HTTP/2, TLS,
  WebSocket, and SOME/IP so encapsulated or tunneled layers do not collide.
- **BaseApp UI, contrast, virtual lists, and attach startup (`NetworkInspector.BaseApp`).** Darkened seven light-theme
  state and palette tokens (`ok-line`, `bad-line`, `idle`, `data-2`, `data-4`, `data-7`, `data-10`) to meet WCAG AA
  contrast (`>= 4.5:1`) on hovered and active surfaces, derived `accent-hover`/`accent-active` via `color-mix()` when
  applications override `--accent` alone, kept pressed/armed icon buttons filled under pointer hover, prevented
  `ListController.Measure` from jumping a short list at row `0` to the bottom when measured row heights exceed the
  viewport, and wrote the host attach record in `WebSession` before printing the entry URL to standard output.
- **Live capture (`NetworkInspector.Sources.Live`).** Fixed Windows `wpcap.dll` loading via `LoadLibraryExW` with
  `LOAD_LIBRARY_SEARCH_SYSTEM32` / `LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR`, widened `NativePcapStatStruct` to 24 bytes for
  Windows `pcap_stats`, serialized `pcap_compile` under a static lock, added `pcap_get_tstamp_precision` verification,
  deferred `FrameSlabAllocator` creation until first slab-eligible frame, set non-blocking mode only when multiple
  handles actually opened, sanitized control-only and Unicode bidi/separator adapter names, rejected embedded NUL bytes,
  normalized IPv6 scope IDs, fixed macOS DLT 14 mapping, cleaned up cancel registration state on cancellation, and fixed
  the `NextFrame` vs. `Dispose` race so concurrent disposal throws `ObjectDisposedException`.
- **PCAP and PCAPNG (`NetworkInspector.Sources.Pcapng`).** Sanitized untrusted `if_description` / `if_name` before
  registry registration, restricted `if_filter` UTF-8 decoding to filter kind `0`, fixed Lazy + Strict stopping after
  oversize SHB and non-packet blocks, ensured shrunk live limits never break already-indexed `FrameById` reads, guarded
  empty-span `FramesById` against disposed/cancelled states, verified open-time file stability on preloaded lazy opens,
  and reported truncated stream headers and oversize legacy records as `TruncatedStream` while observing cancellation.
- **BLF (`NetworkInspector.Sources.Blf`).** Rejected `LOBJ` `HeaderSize` underflow below full header size, fixed
  multi-container spanning objects across empty `LOG_CONTAINER`s and leading alignment zeros, validated zlib RFC 1950
  headers and max DEFLATE/LZ4 expansion ratios before allocating output buffers, mirrored O(1) payload-length checks in
  `TryGetChannel`, preserved nested CAN XL classic RTR requested DLC, clamped pre-1970 `BlfDate` underflow to `0`,
  trimmed multiple trailing NULs and rejected bidi controls in `AppTextParser`, avoided double-inflating Container 1 on
  spanning reads, used weak references in the per-thread container memo, and freed `BlfStreamSource` buffers on dispose.
- **ASC (`NetworkInspector.Sources.Asc`).** Fixed relative-mode invalid-clock sentinel and omitted absolute-mode
  unfolded clock overrides (preventing unbounded memory growth on hostile timestamps), fixed exact power-of-two EOF
  disk reads without trailing `\n`, fixed 3-character FlexRay `PDU` channel discovery and contiguous-hex V9 payload
  parsing, stripped leading UTF-8 BOMs, accepted tab delimiters in headers and classifier, handled UTF-8 `Mär` / `Mrz`
  and explicit-offset ISO dates without leaking host local timezone, enforced strict CAN ID bounds and full-token
  parsing in LIN/CAN FD, prevented `AscCanXlParser` from mutating `out busType` on failure, and honored `options.UiName`
  and dense `FrameId` assignment in `AscStreamSource`.
- **Shared, Cached, Guard, Collections, and Random.** Fixed `CaptureFileGuard` timer cleanup on GC, `StopMonitoring`
  races, and disposed `ReadAll()`; fixed `PreloadDecision.ShouldPreload` for `0`-byte ceilings; validated gate identity
  in `ReaderGate.Exit`; wrapped `BitPlanes` prefix sums in `unchecked`; sealed full `PackedLongSequence` groups before
  publishing `Count`; synchronized `FileSpillStorage.EnsureOpen()` with `ReaderGate`, rejected leaf symlinks/junctions
  and unsafe Unix permissions, scoped default Unix spill folders per user, caught `UnauthorizedAccessException` without
  double-wrapping, excluded jumbo blocks from `SpillThreadMemo`, guarded `InMemoryCacheBackend` against duplicate IDs,
  and fixed `RandomFrameSource` atomic `Start()`, TCP `EstimatedFrameCount`, and `ArrayIndexIdRange.MaxCount` bounds.

---

## [0.25.0] — Profiles folder, opt-in plugins, typed path settings, Windows network-path guard, tooltips, and placeholders

Delta since 0.24.0. Version is `0.25.0` in `Directory.Build.props`.

**Profiles live in `profiles/`.** Profile folders now sit exclusively under `<settings>/profiles/<name>` for both
`NetworkInspector.BaseApp` applications and `ni`, so host folders (`webview`, `developer`, `logs`) at the top of the settings
folder are never listed as profiles and every valid folder name is allowed as a profile. Applications can choose a custom
settings root via `CoreBuilder.UseSettingsFolder(fullPath)`.

**Plugins are opt-in.** Plugins stay completely off (six base pages, no plugin scan, no `plugins.*` settings, limits,
commands, status fields, or `/_plugins/` route) until an application calls `EnablePlugins()` and registers at least one kind.

**Typed path settings and pickers.** `SettingType.Path` and `SettingType.PathArray` carry `SettingPathKind`, `*.ext`
filters, and relative-path rules; `SettingEditor` renders `File…` and `Folder…` pickers purely by type, and `plugins.paths`,
`access.agent*Folders`, and the four protocol `*.config_file` settings use the new types.

**Windows network-path guard (`access.networkPaths`).** Off by default on Windows, `access.networkPaths` prevents path
editors, the file browser, `files.list`, every agent file command, and `plugins.paths` scanning from contacting UNC shares,
network drives, unknown device paths, or links resolving to a share.

**Placeholders, explanations, and tooltips.** Text, number, byte-array, path, and list settings can declare one-line
placeholder hints shown while inputs are empty; pages, profiles, Settings scope tabs, Settings groups, and every base menu
and drawer entry carry clear descriptions and non-obscuring tooltips.

```csharp
builder.Core.UseSettingsFolder(@"C:\Data\MyAppSettings");
PluginSetup plugins = builder.EnablePlugins();
plugins.AddKind<ISamplePlugin, SamplePluginBuilder>("sample", SamplePluginBuilder.Create);
```

### Highlights

| Area | What you get | Start here |
| --- | --- | --- |
| Profiles & storage | `<settings>/profiles/<name>`, `CoreBuilder.UseSettingsFolder`, no reserved folder list | [Profiles folder ADR](docs/decisions/profiles-folder.md) |
| Plugins opt-in | `EnablePlugins()` (`CorePluginSetup` / `PluginSetup`), silent off state, six minimal base pages | [Plugin opt-in ADR](docs/decisions/plugin-opt-in.md) |
| Path settings | `SettingType.Path` / `PathArray`, `SettingPathKind`, `[PathSetting]`, type-driven pickers | [Settings guide](docs/guides/settings.md) |
| Network paths | `access.networkPaths`, `NetworkPaths` classifier, `FileBrowserParameters.Network`, `PluginLoaderOptions.PathRefusal` | [Network paths ADR](docs/decisions/network-paths-rule.md) |
| Placeholders | Trailing `placeholder` parameter on `Setting` / `SettingsRegistrar`, CLI/REST output, contrast-checked input hints | [Settings README](NetworkInspector.Settings/README.md) |
| Explanations & tips | `PageDeclaration.Description`, `MenuBarItem.Tooltip`/`DisabledReason`, profile/scope/group/menu tooltips (en + de) | [BaseApp README](NetworkInspector.BaseApp/README.md) |

### Added

- **Dedicated `profiles/` folder and application-chosen settings root.** `SettingsStorageLayout.ProfilesFolderName`
  (`"profiles"`) isolates profile directories under `<settings>/profiles/<name>`. `CoreBuilder.UseSettingsFolder(fullPath)`
  and `CoreBuilder.SettingsFolder` let an application choose a full settings root (still overridable for one run via
  `--settings-path`) while keeping attach records and desktop WebView data under the identity's default folder.
- **Opt-in plugin setup (`CorePluginSetup`, `PluginSetup`).** `CoreBuilder.EnablePlugins()` and
  `BaseApplicationBuilder.EnablePlugins()` return the setup object hosting `AddKind`, `AddApplicationFolder`, and
  `AddBuiltIn`; read-only `CoreBuilder.PluginsEnabled`, `CorePluginSetup.HasKinds`, and `CoreComposition.PluginsEnabled`
  expose the state.
- **Typed path settings (`SettingType.Path`, `SettingType.PathArray`, `SettingPathKind`, `[PathSetting]`).**
  `Setting.Path` and `Setting.PathArray` declare `SettingPathKind` (`ExistingFile`, `NewFile`, `Folder`, `FileOrFolder`),
  validated `*.ext` `PathFilters`, and `AllowsRelativePath` (single paths only). `SettingProblemKind.InvalidPath` reports
  control characters, disallowed relative paths, Windows bare `\\`/`\\server`, and lexically duplicate entries across all
  entry points. `[PathSetting]` is supported by `NetworkInspector.Generators` for protocol dissectors. `settings.read` and
  `ni settings list --json` expose `pathKind`, `pathFilters`, and `allowsRelativePath`.
- **Windows network-path switch (`access.networkPaths`).** Added `access.networkPaths` (default `false`; opt in via
  `CoreBuilder.NetworkPathsDefault = true`; non-writable by agents), `NetworkPaths` classifier (UNC, `\\?\UNC\`, `\\.\UNC\`,
  `\??\UNC\`, unknown device forms fail-closed, `DriveType.Network`, hop-by-hop link walk up to 63 hops without contacting
  targets), `AgentFileAccess.TryCheckNetwork`, `FileBrowserParameters.Network` (`NetworkPermission.FollowSwitch` / `Deny`),
  and `PluginLoaderOptions.PathRefusal`. While off on Windows, agent file commands refuse network paths with `NotAllowed`
  independent of `access.restrictAgentFiles`, file browsers and path editors refuse new shares and fall back to local start
  folders with notes while keeping stored network list entries removable, and `plugins.paths` network entries become
  `failed` rows (the application's own plugin folders are always scanned).
- **Declared setting placeholders.** Added `IReadOnlySetting.Placeholder`, `ReadOnlySettingView.Placeholder`,
  `Setting.Placeholder`, trailing optional `placeholder` parameter on all twelve text/number/bytes/path/list `Setting`
  factories and matching `SettingsRegistrar.Register…Setting` methods, `SettingRow.Placeholder` (marked `[UntrustedText]`)
  on `SettingsService.Read` and `OptionFormSession.Rows()`, `"placeholder"` in `ni settings list --json`, and
  `Placeholder:` / `"placeholder"` in `ni settings describe`. Added `--muted` full-opacity placeholder styling in
  `SettingEditor` and English placeholders on all non-limit base, loader, and sample text-input settings.
- **Explanations, page descriptions, and menu tooltips.** Added `PageDeclaration.Description` (with English and German
  descriptions on every base page, rail tooltips, and `ui.pages` output), `SettingRow.GroupDescription` with one-line
  ellipsized Settings group headers and full tooltips, Settings scope-tab tooltips naming the active profile or scope,
  localized profile management explanations and status/menu tooltips, tooltips on every base app-menu and drawer entry
  (hover, focus, long press without activation, accessible description) placed clear of entries and submenus, and
  `MenuBarItem.Tooltip` / `MenuBarItem.DisabledReason`.

### Changed

- **Shipped path settings now use `Path` / `PathArray`.** `plugins.paths` (`PathArray`, `FileOrFolder`, `["*.dll"]`),
  `access.agentReadFolders` and `access.agentWriteFolders` (`PathArray`, `Folder`), and the four protocol `*.config_file`
  settings (`can.config_file`, `pdu_transport.config_file`, `someip.config_file`, `signal_message.config_file` as `Path`,
  `ExistingFile`, `["*.json"]`, relative allowed) now declare typed path settings; `SettingEditor` selects pickers solely
  from `PathKind` with no hardcoded keys.
- **`ni settings set` resolves relative paths by declared type.** Relative values on `PathArray` and non-relative `Path`
  settings are resolved against the current working directory before validation; relative values on `AllowsRelativePath`
  settings are kept as written.

### Breaking

- **Profiles folder layout (no migration, no downgrade).** Profile folders moved from `<settings>/<profile>/` to
  `<settings>/profiles/<profile>/` for both BaseApp and `ni`. Earlier top-level profile folders remain untouched on disk
  (BaseApp starts with one `Info` message and creates `profiles/default`). Downgrading an earlier release onto a settings
  folder of this release is not supported: the earlier release lists `profiles` as a profile and deleting it removes every
  profile.
- **`SettingsStorageLayout.Create` signature and `BaseFolders.Reserved` removed.** Remove the `reservedFolderNames`
  argument when calling `SettingsStorageLayout.Create(applicationName, lockFileName, ownedManifestFileName)`.
- **Plugins opt-in (`AddPluginKind` / `CoreBuilder.PluginKinds` removed).** Replace `builder.AddPluginKind` and
  `builder.Core.PluginKinds` with `builder.EnablePlugins()` / `coreBuilder.EnablePlugins()`. Applications that do not call
  `EnablePlugins()` now have six base pages (no Plugins page) and no `plugins.*` settings, limits, commands, or `/_plugins/`
  route.
- **Agent-visible setting type names.** `settings.read` and `ni settings list --json` now report `Path` / `PathArray`
  instead of `String` / `StringArray` for `plugins.paths`, `access.agent*Folders`, and the four `*.config_file` settings
  (persisted and wire JSON value shapes are unchanged).

---

## [0.24.0] — Live capture, a frame cache that spills to disk, streaming `ni` output, and a FrameBuilder that refuses invalid frames

Delta since 0.23.0. Version is `0.24.0` in `Directory.Build.props`.

**Live capture from local interfaces.** `ni interfaces list` shows the local capture adapters, and the source kind `live:`
captures from one of them or from all of them (`live:interface=any`) through Npcap on Windows and libpcap on Linux and macOS.
`NetworkInspector.Sources.Live` offers the same as `LiveSource` to C# callers. Builds and tests never open a real capture
interface.

**`ni` streams to standard output and stops cleanly.** `ni export` without `-o` prints one line per packet, `-o -` streams
any stream format (`json:style=lines` for NDJSON, PCAPNG on `ni convert`), and the first Ctrl+C publishes what was written
instead of deleting it.

**A frame cache that spills to disk.** `EnableDiskSpill` keeps a stream or live capture in RAM up to `cache.memoryBudget` and
then spills checked blocks to a private temporary file up to `cache.maxSpillSize`, with random access kept.

**FrameBuilder refuses invalid frames.** Stacks the protocols do not allow no longer compile, and values a field cannot hold
throw instead of being cut. Fields in Core are final when appended, and lazy callbacks take `in LazyContext`.

```sh
ni interfaces list
ni export live:interface=any
ni export live:interface=any,duration=30s -o - -f "json:style=lines"
ni convert live:interface=any,count=100 -o - > capture.pcapng
```

### Highlights

| Area | What you get | Start here |
| --- | --- | --- |
| Live capture | `live:` source, `ni interfaces list`, `LiveSource`, four `live.*` limits | [Live capture guide](docs/guides/live-capture.md) |
| Command line | Standard output (`-o -`), `text:level=line`, `json:style=lines`, two-stage Ctrl+C, exit code `130` | [CLI README](NetworkInspector.CLI/README.md) |
| Frame cache | RAM-first disk spill with CRC32C blocks, 2Q cache, and batch range reads | [Spilling frame cache guide](docs/guides/spilling-frame-cache.md) |
| FrameBuilder | Compile-time protocol namespaces, checked values, correct edge-case frames | [FrameBuilder README](NetworkInspector.FrameBuilder/README.md) |
| Core fields | Final values on append, `in LazyContext` callbacks, one writer per packet | [Protocol guide](NetworkInspector.Protocols/PROTOCOL_GUIDE.md#93-how-data-flows-to-the-populator) |

### Added

- **Standard output for `ni convert` and `ni export`.** `ni export` without `-o`, or with `-o -`, streams packets to
  standard output and flushes after every record; the default format there is the new `text:level=line` (one summary line
  per packet, no field tree). `json:style=lines` writes newline-delimited JSON (one object per packet, zero bytes when
  nothing matches), and PBF defaults to `writeMode=sync,batchPackets=1` on standard output. `ni convert -o -` streams PCAPNG
  by default; BLF and ASC flush per frame. `--overwrite`, `--split-size`, `--split-count`, Parquet, and DuckDB are refused
  with `-o -` (exit code `1`); a closed pipe prints one error line and exits `3`. Diagnostics stay on standard error.
- **Two-stage Ctrl+C for `ni`.** The first Ctrl+C or SIGTERM prints `Stopping...`, stops reading at the next frame boundary,
  finalizes and publishes every open output with at least one record, and exits `0`. After one second without an end, stderr
  names the step it waits on (`Still stopping while <step>. Press Ctrl+C again to end at once.`). A second Ctrl+C ends at
  once with exit code `130` and never publishes an unfinished staging file over an existing target.
- **Two-stage stop for BaseApp verb runs.** An application's command-line verbs (`<app> <verb> …`, standalone or
  `--attach`) run under `AppStop`: the first Ctrl+C or SIGTERM shuts down in order and exits `0` without stopping an attached
  server, stderr names the step after one second, and a second signal ends at once with exit code `130`.
- **`ni interfaces list [--json]`.** Lists local capture adapters with shell-safe selectors (Windows GUIDs without braces),
  state, and addresses; several `live:` inputs are polled without blocking so a silent adapter never stalls the others.
- **Live network interface capture (`NetworkInspector.Sources.Live`, `NetworkInspector.LiveSource`, and `ni interfaces list`).**
  Discover local capture adapters and record bounded or kernel BPF-filtered live traffic on Windows (`Npcap`), Linux,
  and macOS (`libpcap`) from the CLI (`ni interfaces list [--json]`, `ni convert live:interface=...`,
  `ni export live:interface=...`) and from C# (`LiveSource.IsAvailable`, `LiveSource.TryListInterfaces`,
  `LiveSource.TryOpen`, `LiveSourceOptions`, `LiveInterfaceInfo`, `LiveCaptureError`). Native libraries load strictly
  from trusted OS system directories, packets copy once into 64 KiB `FrameSlabAllocator` slabs (`NetworkInspector.Core`)
  with O(1) kernel ring-buffer tail-drop counters (`KernelDroppedFrameCount`, `InterfaceDroppedFrameCount`), packets
  cut at the snapshot length are delivered and counted in `TruncatedFrameCount` (the first cut raises `FrameSkipped` with
  the `live.snapLength` hit sentence), `ni` warns on stderr after a run that dropped or cut packets, and four
  profile limits (`live.snapLength`, `live.kernelBufferSize`, `live.maxFilterLength`, `live.maxInterfaces`) bound kernel
  and discovery resources. See [Live capture guide](docs/guides/live-capture.md).
- **Tiered RAM-first disk spill and batch range reads in `CachedFrameSource` and `Session`.** Pass
  `CachedFrameSourceOptions` with `EnableDiskSpill = true` (or `FrameSourceAddOptions.EnableDiskSpill = true` on
  `Session.TryAddFrameSource`) so forward-only stream and live sources stay purely in RAM up to `cache.memoryBudget`
  (`256 MiB` default) with zero disk files, then spill cold 64 KiB Castagnoli CRC32C-verified blocks sequentially to an
  exclusive `FileShare.None` / Unix `0600` / `DeleteOnClose` temporary file up to `cache.maxSpillSize` (`64 GiB`
  default, `SourcesLimits.Cache`). Random access (`FrameById` and `FramesById`) uses a `< 2 B/frame`
  `PackedLongSequence` offset index, coalesces contiguous uncached spill blocks (up to `1 MiB`) into sequential
  positional reads, combines a KiB-weighed scan-resistant `TwoQueueCache` (with jumbo bypass) and a lock-free
  per-thread block memo, and supports `Session.TryRestart` across spilled captures while keeping default RAM-only
  `CachedFrameSource` behavior unchanged. See [Spilling frame cache guide](docs/guides/spilling-frame-cache.md).
- **Public `FrameSlabAllocator` in `NetworkInspector.Core`.** Promoted `FrameSlabAllocator` from an internal
  `NetworkInspector.Sources` helper to `NetworkInspector.Core` (`MinSlabSize` `1 KiB` to `MaxSlabSize` `16 MiB` with
  quarter-slab jumbo bypass) so file, stream, live, and custom `IFrameSource` implementations share one zero-per-frame
  allocation slab policy.
- **Surrogate-safe `TextClip` helper (`NetworkInspector.BaseApp.Core.Texts.TextClip`) and design-language concept reference.**
  Added `TextClip.WithEllipsis` and `TextClip.Prefix` for UTF-16 surrogate-safe display and tooltip truncation across
  `BaseApp.Core` and `BaseApp`, and documented tokens, the muted `DataPalette`, pointer-driven density, and recurring UI
  patterns in [Concepts § Design language](docs/concepts.md#design-language).

### Changed

- **FrameBuilder rejects invalid stacks at compile time and invalid values at construction (breaking).** Stacks the
  protocols do not allow (ICMPv4 directly under Ethernet, ARP or a VLAN tag under IPv4, ICMPv6 over IPv4) no longer
  compile: the generic `<TKind>` next-protocol interfaces, `EtherTypeKind`, and `IpNextProtocolKind` are replaced by
  `ProtocolNamespace` capabilities (`ILinkChild`, `INetworkChild`, `IAcceptsLinkChild`, `IAcceptsNetworkChild`,
  `IRequiresIPv6Carrier`), and `IStackNode` members changed. Values a wire field cannot hold now throw with the parameter
  named instead of being shortened, masked, or wrapped: CAN, CAN FD, CAN XL, LIN, FlexRay data and fields, SLL/SLL2
  addresses, VLAN, SNAP OUI, PDU transport ids and lengths, IPv6 routing data that does not fill whole 8-octet units,
  signal values that are NaN, infinite, or outside their width, mux selectors, DNS names and TXT strings (non-ASCII
  included), TLS, HTTP/2, WebSocket control frames, and DHCP options. `TcpConnection` accepts an MSS of 1..65,515 at
  `Open` and per call. `Session.HeaderSize`, `TrailerSize`, and `MaxFrameSize` throw after `Dispose`; a stale copy of a
  frame sequence throws on `MoveNext`. DHCPv4 Pad and End options are single octets.
- **FrameBuilder public API additions.** `MuxGroupSpec(ulong, ImmutableArray<SignalSpec>)`, public
  `MuxGroupSpec.Signals` init, `SignalSpec.ValueNames`, `DnsLayer.DnsType`, the `DelegateInterceptor` constructor,
  parameterless constructors on ICMP echo, router solicitation and advertisement, and SLL/SLL2 layers, 26
  `Write…(IBufferWriter<byte>, …)` twins of the application builders, `TcpOptionsBuilder.PaddedLength` and
  `CopyPaddedTo`, and `WebSocketFrameOptions.AllowMalformedControlFrame`. The assembly no longer grants
  `InternalsVisibleTo`.
- **Fields are final when appended (breaking).** `MutField.SetValue`, `SetCustomText`, `AppendCustomText`, and
  `ClearCustomText` are removed; supply the final value and optional display text at append (`Append`,
  `AppendWithCustomText`, `Prepend*`, `InsertAfter*`).
- **Lazy callbacks take `in LazyContext` (breaking).** Migrate `LazyPopulator` implementations to
  `ParseResult Populate(in LazyContext context)`, append via `context.Container`, and read input via `context.Input`
  (plus optional `context.Shared`) in both `FieldTreeMode.Build` and `FieldTreeMode.Skip`. After `Seal`, callbacks
  append only under their claimed container or descendants created during that claim; `Prepend*` and `InsertAfter*`
  are parse-time only. See [Protocol guide](NetworkInspector.Protocols/PROTOCOL_GUIDE.md#93-how-data-flows-to-the-populator).
- **A checksum the capture cut short is `[Unverified]` for every transport.** When the enclosing IPv4 or IPv6 header
  declares more bytes than were captured, `tcp.checksum.status` is now 2 (unverified) and `udp.checksum.status` is
  `[Unverified]`, as ICMP and ICMPv6 already reported; before, TCP and UDP reported the cut message as bad.
- **`someip.tp.segments` and `someip.timing` carry no value (breaking for exports).** Both containers showed an internal
  record key as an unsigned value; the key now goes only to their lazy callback. Their children are unchanged.
- **HTTP decodes and binds every body on every parse.** A chunked or compressed body without a decoder for its content type
  is now decoded on an ingest parse too (Skip, with or without an index, no `http.details` consumer), not only when the
  details are opened. It costs the decoding on ingest (bounded by `http.max_decompressed_bytes`) and counts against
  `http.max_derived_bytes_per_packet` in every mode; in exchange, opening a packet binds the same buffers as its ingest did.

### Fixed

- **Opening a packet finds the records of every layer behind a decoded HTTP body.** HTTP bound a decoded body only when
  the details were wanted, so a later message of the same TCP segment sat at a different buffer index on ingest than on
  opening; protocols that key their records on that position (HTTP upgrade, WebSocket, HTTP/2, TLS) could miss their record
  or read another layer's. Every protocol now binds the same buffers in every parse mode.
- **TCP and UDP show the stream the same way, and never a guessed `tcp.stream` 0.** A layer without a known stream shows
  one named field instead of an index: `{tcp,udp}.error.stream_limit` (table full), `{tcp,udp}.error.no_ip` (no enclosing
  IP layer), or the new `{tcp,udp}.error.stream_unknown` (a re-parse whose first parse recorded no stream for the layer).
  Before, TCP showed `tcp.stream` 0 with default analysis fields in the last two cases, and a UDP re-parse without a record
  failed the layer with `packet.error`, which hid DNS, SOME/IP and everything above it.
- **TCP and ICMPv6 checksum status no longer depends on when the details are opened.** The verdict is decided while the
  packet is parsed and handed to the lazy callback through `LazyContext.Shared`; the callback no longer reads per-thread IP
  state or the `ip.src`/`ipv6.src` fields of another layer. TCP, UDP, ICMP, ICMPv6 and SOME/IP find the enclosing IP layer by
  one rule: the innermost IP layer being parsed, also when a non-IP protocol sits between it and the transport.
- **An untracked TCP layer inside TCP no longer lends the outer connection to its application protocols.** HTTP, HTTP/2,
  TLS and WebSocket above it see "no stream" instead of mixing their per-connection state (for example HPACK tables) into
  the outer connection's.
- **FrameBuilder writes correct frames in edge cases.** `new()` and `default` of option and layer structs give the
  documented defaults (ICMP echo request type 8, MSS 1460, WebSocket FIN, CAN FD/XL flags; PDU transport defaults fail
  the build instead of writing an empty header). Stateful TCP sequence numbers count inner-layer bytes. IPv6 routing
  headers have the RFC 8200 layout and checksum against the final destination. Tunnel fragmentation patches only the
  inner IP header, SOME/IP-TP over automatic IPv4 identification gives each datagram its own ID, and IPv4 options
  without the copy flag are left out of later fragments. Internet checksums are exact above 128 KiB, scratch sizing and
  length sums cannot overflow, CAN FD padding is always zero, `TcpConnection` restores sequence and window state when a
  sink throws, is safe against re-entrant writes, and allocates nothing per segment after warm-up.
- **`journal.replay` enforces agent file-access rules and bounds error paths.** With `access.restrictAgentFiles` enabled,
  `journal.replay` from `Rest`, `Mcp`, `Cli`, or `Replay` now checks `access.agentReadFolders` (including symlink and
  junction resolution) before opening or counting lines and fails closed with `NotAllowed`. Paths over 4,096 characters
  fail with `InvalidParameters`, and unreadable-file `NotFound` messages clip both the path and OS exception message.
- **Desktop WebView crash recovery stays authenticated under `access.requireToken`.** `AccessGateMiddleware` now redirects
  clients that already hold a live `ni-session` cookie straight to `/` on `GET /start`, preventing `ShellWindow.OnProcessEnded`
  from locking out a token-protected desktop window with HTTP 401 on renderer restarts while keeping one-time start links
  single-use for unauthenticated clients.
- **Desktop clipboard bridge handles empty clipboards, platform faults, and `ui.clipboardReadSize` pre-checks.**
  `DesktopBridge` (`NetworkInspector.BaseApp.Desktop`), `desktop-host.js`, and `PasteButton.razor.js` now map an empty or
  non-text clipboard to `""` (`ClipboardEmpty` instead of a browser-refusal error), answer non-fatal clipboard and
  closing-WebView exceptions immediately without hanging for 10 seconds, and pre-check the live `ui.clipboardReadSize`
  ceiling before serializing clipboard text into WebView script memory.
- **Display and tooltip clippers no longer split UTF-16 surrogate pairs.** `TipSources.Clip`, `PluginsPage.LineText`,
  `SettingsPageModel.CutForDisplay`, `PageRegistry.CutForDisplay`, `WebMessages.Clip`, `AgentFileAccess.ClipPath`, and
  `StrictParameters.Clip` delegate to `TextClip` so non-BMP characters at cut boundaries never break JSON or Blazor JS
  interop UTF-8 encoding.
- **Lower per-segment allocations in `AgentFileAccess.Resolve`.** Replaced per-call `char[]` / `string.Split` arrays and
  unconditional `DirectoryInfo` / `FileInfo` instantiation with span slicing (`SearchValues<char>`) and a
  `FileAttributes.ReparsePoint` fast path while keeping full symlink/junction resolution.
- **`ui.fileListEntries` limit documentation and `NetworkInspector.BaseApp.LimitRegisterTool` CLI hygiene.** Updated
  `BaseAppLimits.UiFileListEntries` and regenerated [docs/limits/base-app.md](docs/limits/base-app.md) to reflect
  whole-folder refusal (`LimitExceeded`), and updated `LimitRegisterTool` to set UTF-8 console input/output, exit `2` on
  blank output paths, and report file-write failures cleanly on stderr with exit `1`.
- **Windows test run guard and BaseApp docs/spec consistency.** `RunGuard` now ignores zero-area and DWM-cloaked helper
  `HWND`s (such as headless Edge helper windows) while still catching real visible windows; `CommandsPageTests` waits for
  async cancellation logging before reading `/commands`; retired conflicting `REQ-PROFILE-MENU` in favor of
  `REQ-PROFILE-APP-MENU`; trimmed oversized `Built in` lists; and fixed stale counts, XML doc comments, and `GlobalUsings`
  ordering across BaseApp packages and docs.
- **HTTP bodies stay within `http.max_derived_bytes_per_packet` when details are expanded later.** A body refused during
  parsing stays refused when its details are expanded after the packet is sealed, so several pipelined compressed responses in
  one segment cannot pass the limit one body at a time.
- **ICMP and ICMPv6 details expanded in Skip mode see the enclosing IP header.** Lazy populators receive
  `EnclosingIpFacts` (whether the IP header cut the message, and the IPv6 hop limit) through `LazyContext.Shared`, interned so
  no object is allocated per packet.
- **`NetworkInspector.Licensing.Build` accepts license texts when the folder is spelled in another letter case.** On
  Windows, `NILIC003 … the license text leaves its permitted folder` no longer fires when MSBuild passes the project folder
  as `e:\…` (for example from a Git Bash working directory) while the file system reports `E:\…`; the containment check
  of the open file compares Windows paths case-insensitively.
- **Row source notices never go back.** Under load, two overlapping growth ticks of `GrowingStoreRowSource<T>` could raise
  their `Changed` notices in reverse order, so a list saw the row count fall within one generation, and a tick of a new
  store could arrive before its replace notice. Notices are now raised one at a time; one raised while another runs is
  folded into one notice of the newest state right after it.
- **Paste buttons mark when a click reads the clipboard.** `PasteButton` sets `data-paste-ready="true"` once its click
  listener is attached, so UI tests and agents driving the page wait for it instead of clicking a button that does
  nothing yet.

### Upgrade notes

| Before (0.23) | Now |
| --- | --- |
| `FrameStack.Start(eth).Then(icmpV4)`, ARP or VLAN inside IPv4, ICMPv6 over IPv4 compiled | they do not compile; build the stack the protocol defines (for example Ethernet → IPv4 → ICMPv4) |
| A custom layer implemented a generic `<TKind>` next-protocol interface with `EtherTypeKind` or `IpNextProtocolKind` | implement the `ProtocolNamespace` capabilities (`ILinkChild`, `INetworkChild`, `IAcceptsLinkChild`, `IAcceptsNetworkChild`, `IRequiresIPv6Carrier`) |
| `new SocketCanLayer(0x123, new byte[9])` wrote 8 data bytes; other layers and builders masked or cut values | throws `ArgumentOutOfRangeException` or `ArgumentException` naming the parameter; pass a value the field holds |
| A copy of a frame sequence kept working after its sibling ended | pass the sequence by `ref`; a stale copy throws on `MoveNext` |
| `Session.HeaderSize`, `TrailerSize`, `MaxFrameSize` after `Dispose` | throw `ObjectDisposedException` |
| `MutField.SetValue`, `SetCustomText`, `AppendCustomText`, `ClearCustomText` | supply the value and display text at append (`Append`, `AppendWithCustomText`, `Prepend*`, `InsertAfter*`) |
| A `LazyPopulator` read its own state | `ParseResult Populate(in LazyContext context)`; append via `context.Container`, read `context.Input` and `context.Shared` |
| `ni export … ` without `-o` failed with a usage error | streams `text:level=line` to standard output; pass `-o <path>` for a file |
| A single Ctrl+C deleted the output that was still open | it publishes every open output with at least one record and exits `0`; a second Ctrl+C exits `130` and publishes nothing new |
| `FrameSlabAllocator` was internal to `NetworkInspector.Sources` | it is public in `NetworkInspector.Core` |
| A filter on `tcp.checksum.status == 0` or `udp.checksum.status == "[Bad]"` also matched segments the capture cut short | those read unverified (`2` / `"[Unverified]"`); filter on the unverified value to find them |
| An export or filter read `someip.tp.segments` or `someip.timing` as a number | the containers have no value; read `someip.tp.segment` and `someip.timing.request_in` / `.delay` |
| `tcp.stream == 0` matched TCP without an IP layer or a re-parse without a recorded stream | `tcp.stream` is absent there; filter on `tcp.error.no_ip` or `tcp.error.stream_unknown` to find them |
| A UDP re-parse without a recorded stream reported `packet.error` and stopped | the layer and its payload stay; `udp.error.stream_unknown` replaces `udp.stream` |

### Dependencies

No new NuGet packages. Live capture needs a capture library on the machine at run time: Npcap on Windows
(`System32\Npcap\wpcap.dll`), libpcap on Linux (`libpcap.so.1` or `libpcap.so.0.8`) and macOS (system `libpcap.A.dylib`).
Without it, `LiveSource.IsAvailable` and `ni interfaces list` report an install hint, and every other feature works as
before.

---

## [0.23.0] — Base application packages for local tools, generic plugins with licenses, and limits as settings everywhere

Delta since 0.22.0. Version is `0.23.0` in `Directory.Build.props`.

**A base for local tools with a window, agents, and a command line.** `NetworkInspector.BaseApp.Core`,
`NetworkInspector.BaseApp`, and `NetworkInspector.BaseApp.Desktop` start an application that a person uses in the browser or
a desktop window and an agent uses over REST (with a generated OpenAPI document), MCP on standard input and output, or the
executable as a command-line client: one command pipeline, one shared UI state, and one journal for all of them. Every
application gets the base pages Messages, Jobs, Commands, Plugins, Settings, and About, a dashboard with widgets, popups, a
page rail and app menu, profiles, a license gate, and a compact dark look from tokens that works from a 320 px phone up.
`samples/Sample.Application` shows every extension point:

```sh
dotnet run --project samples/Sample.Application -c Release
```

**Plugins run on a generic plugin system and list their licenses without running.** An application declares plugin kinds;
a plugin carries `[PluginEntry(name, uiName, description)]`, a semantic version, an optional host range, and a license
inventory that `NetworkInspector.Licensing.Build` embeds at build time. The loader reads all of that from the file before
anything runs, keeps one plugin per name by version, and bounds every call into plugin code.

**Limits are settings across the stack.** Filter, exporter, source, protocol stream, SOME/IP, cached-source, and plugin bounds
are named limits with a default, a range, and `off`, settable per profile (`ni settings set`, `--set`) and named in the
sentence of every hit.

**Core's field model is safer, and readers keep going.** A `Field` belongs to one parse, a sealed tree refuses late writes,
failed formatters become errors instead of exceptions, and PCAPNG, BLF, and ASC readers skip and report an oversized record
instead of ending the read. New decoders: raw IP link types, IPv6 jumbograms, DHCPv6 relays, HTTP/2 PUSH_PROMISE, stateful
WebSocket, and signal messages with signed and float values.

Bullets marked "breaking for code built on the unreleased base packages" concern only pre-release builds of the base packages
from this repository; against 0.22.0 those packages are new.

### Highlights

| Area | What you get | Start here |
| --- | --- | --- |
| Base app | Window, REST, MCP, and CLI over one command pipeline; base pages, dashboard, profiles, license gate | [Base app guide](docs/guides/base-app.md) |
| Desktop | An Avalonia window with the system WebView: `--desktop` | [Architecture](docs/architecture.md) |
| Plugins | Kinds, `[PluginEntry]`, semantic versions, one plugin per name, contained calls | [Plugin guide](docs/plugins/guide.md) |
| Licenses | Build-time inventory per assembly, `NILIC001`–`NILIC005`, licenses on About and `ni plugins list` | [Licensing.Build README](NetworkInspector.Licensing.Build/README.md) |
| Jobs | `NetworkInspector.Jobs`: pooled or own-thread jobs, progress, bounded history; sessions run on it | [Architecture](docs/architecture.md) |
| Limits | `filter.*`, `export.*`, `asc.*`, `pcapng.*`, `pcap.*`, `blf.*`, `http.*`, `tls.*`, `http2.*`, `frames.maxCachedPayload` | [Limits guide](docs/guides/limits.md) |
| Core | One parse per `Field`, sealed trees, lazy containers, protocol-local containers, reassembly bounds | [Concepts](docs/concepts.md) § Packet field model |
| Protocols | Raw IP, jumbograms, DHCPv6 relays, PUSH_PROMISE, WebSocket, CAN `can.dlc`, typed signals | [Protocols README](NetworkInspector.Protocols/README.md) |
| Tests | A run that leaves the machine alone; a release gate with requirement trace | [README](README.md) § Build From Source |

### Changed

- **Messages keep stack traces only by choice.** A message with an exception keeps the exception's type and message, but its
  stack trace only while the new setting Settings › Messages `Keep stack traces` (`messages.stackTraces`) is on; it is off by
  default, because stack frames name files, folders, and user names. So by default the details show `—` under `Stack trace`,
  and Copy and `messages.list` (`stackTrace: null`) hold no frames; before, every thrown exception kept them. The switch counts
  for the next message: an entry keeps what it got at its arrival, and equal messages still count on one entry. The log file
  keeps every stack trace either way. For applications: `MessageHub` takes the live switch as an optional last constructor
  parameter (`Func<bool>? stackTraces`, none keeps no stack trace); the doc of `IPluginLog.Error` now says what each host keeps.
- **`Narrow by text` is now `Filter`, with four modes.** The field of the bar on Messages, Jobs, and Commands reads `Filter`
  (German `Filter`; the Licenses filter too). A mode button beside it (the icon `text-search`, tooltip `Filter mode: Contains`,
  German `Filtermodus: Enthält`) opens a menu of Contains, Starts with, Ends with, and Pattern with the mode in use checked; the
  Pattern entry's tooltip says `A regular expression; case is ignored`. For example Starts with and `port`, or Pattern and
  `^port \d+ is taken`, leave only `Port 5100 is taken; Sample Application uses 5101`, while Contains and `^port` shows nothing.
  The page matches with the same `TextMatcher` as `messages.list`, `jobs.list`, and `commands.log`, and the chip counts follow it.
  A pattern that cannot match, such as `(`, or one longer than `ui.filterPatternSize`, is named under the field with its sentence
  (`The pattern is not valid: …`, or the limit's hit sentence) and hides nothing; in Pattern mode the field takes one character
  past the limit, so a longer pattern is named, never cut. The window keeps the mode with the text and the chips after a reload
  (the stored filter gains `match`; a filter stored before restores as Contains), and the clear tool keeps the mode. New hooks:
  `data-tool="filter-mode"`, the menu's `data-mode` entries, and `data-test="filter-problem"`; the hooks `narrow-*` stay. For
  applications: `NarrowState` gains `Mode` and `Matcher` (its constructor takes both) and a page matches with `Matcher`; the
  text `BaseTexts.NarrowPlaceholder` is replaced by `FilterPlaceholder`, and `FilterMode`, `FilterModes`, `FilterContains`,
  `FilterStartsWith`, `FilterEndsWith`, `FilterPattern`, and `FilterPatternTip` are new; `Icons.TextSearch` is new. The rest of
  the bar says filter too: the clear tool reads `Clear filter` (German `Filter aufheben`; also on Licenses), its disabled reason
  `Nothing is filtered` (`Nichts ist gefiltert`), the phone tool and the bar's name `Filter` (before `Narrow`, `Eingrenzen`), an
  empty filtered list `No messages match; clear the filter to see all.` (`Keine Meldungen passen; heben Sie den Filter auf, um
  alle zu sehen.`), and the line under a capped chip group `12 more — filter to reach them` (`12 weitere — filtern Sie, um sie zu
  erreichen`). The member names (`NarrowClear`, `NothingNarrowed`, `NarrowTool`, `NoMatch`, `MoreChoices`) stay.
- **Each origin on Commands has a color of its own.** The origin word of a call and its Origin chip in the filter bar show one
  fixed color of the data palette: `ui` blue, `rest` green, `mcp` yellow, `cli` orange, `plugin` red, `replay` purple (palette
  colors 1 to 6). So a call from the window and one from an agent read apart at a glance, and the chips read as the list's
  legend; before, every origin showed in the plain text color. The word stays; a selected entry shows its origin in the
  selection's text color, and a pressed or hovered chip keeps the chip's own text color. For applications: `EntryView` takes an
  optional last parameter `factColors` (one palette color 1 to 10 or null per fact; another count than the facts, or a color
  outside the palette, throws) and exposes `FactColors`; `NarrowChoice` gains an optional `Color` (1 to 10, checked with the
  facets). The fact and the chip carry `data-color`.
- **The details panel works on a phone: a visible grip and Maximize.** The divider above the details panel of Messages, Jobs,
  Commands, and Plugins draws a short gray bar in its middle at every width and pointer, so a finger finds the edge and drags it;
  before, the edge showed only under a hovering mouse. A new tool Maximize before the close tool (`Use the whole height for the
  details`) gives the panel the whole list area and then reads Restore (`Give the list its space back`), which returns to the share
  before. The maximized state belongs to the window and the page: the next open, also after a reload, is maximized again; another
  window keeps its own, and `ui-state.json` is unchanged. New texts: `BaseTexts.DetailsMaximize`, `DetailsRestore`.
- **Wide list pages read as tables.** Where all columns fit, Messages, Jobs, Commands, and Plugins show one heading row
  (Commands: `State`, `Command`, `Time`, `Origin`, `Duration`; Messages `Type`, `Message`, `Count`, `First · latest`; Jobs
  `State`, `Job`, `Duration`, `Progress`; Plugins `State`, `Plugin`, `Kinds`, `License`, `Contributions`, `Load time`; German
  `Zustand`, `Befehl`, `Meldung`, `Auftrag`, …) and every column starts at the same x in every entry; a value longer than its
  column ends in an ellipsis and shows whole in its tooltip. Below that width the entries are the cards as before; the pages no
  longer use the one-line form, whose columns sized per entry. Plugin cards now name their facts too. An application's
  `EntryList` gains `Table` (an `EntryTable`: the state and main titles, one width in rem per fact, an optional progress
  column); a table whose fact widths do not match `FactNames` throws at parameter set. An empty fact now renders nothing and
  keeps its position. The heading row is the grid's first row, so screen readers announce the column headers with the rows:
  `VirtualList` gains `Head`, an owner's heading row rendered inside the grid above the scrolling view. The style value
  `--entry-progress-jobs` is gone; the Jobs table gives its progress column the same 9.5rem. New texts:
  `BaseTexts.Column("message")`, `Column("job")`.
- **A list shows its selection count only from two selected rows.** The bar under a list reads `2 selected` with two rows and
  shows nothing with none or one, where the highlight already says it; before, every list showed `0 selected` or `1 selected`.
  The hook `output[data-test=list-selected]` is rendered only from two rows.
- **The sample's try-outs live on one Demo page, and every page has an icon of its own.** The page Demos (`demo`, the icon
  `flask-conical`, right after Counter) holds the sections Messages, Jobs, and Popups with the buttons of the former pages Messages
  demo, Jobs demo, and Popups demo, which are gone (`messages-demo`, `jobs-demo`, `popups-demo`), plus `Start job with a very long
  status`: the new command `sample.job.longStatus` starts a job whose status has 1,000,000 characters for 5 s. The Demo group keeps
  Lists (`rows-3`), Ten lists (`layout-list`), Gallery (`layout-grid`), and Developer (`bug`); a page added with
  `sample.page.add` without an icon shows `file-plus`. Before, Lists and Ten lists shared one icon, and three demo pages and the
  developer page borrowed the icons of Messages, Jobs, Commands, and the Gallery, so a person had to hover to tell them apart.
- **The widget type decides whether a widget's state outlives the application** (breaking for code that declares widget
  types). A `WidgetType<TState>` is now a plain widget: its state lives while the application runs and is never written to
  `ui-state.json`, so the sample's clock starts with its default zone after a restart. The new `PersistentWidgetType<TState>`
  stores the state with the layout together with its `stateVersion` (1 or more), and its optional `Restore` step checks,
  converts, or refuses a stored state (`StoredWidgetState`, `WidgetRestore.Ok`, `WidgetRestore.Refused<TState>`); `Export`
  leaves parts of a state out of a layout export. The sample's counter is persistent (version 2) and keeps its value across a
  restart. A state stored without a version reads as version 1, so earlier files keep their counters and the file's format
  version stays 1. A newer version than the type reads, a refusal, or a restore step that throws gives that widget its default
  state at its place and one Warning (`The state of widget 2 (sample.counter) has version 3; this type reads up to 2. Its default
  state is used.`); before, the base read every stored state as the current one and gave no type a say. A plugin's widget types
  register after the file was read, so the base restores their kept states right after the plugins load with the new command
  `dashboard.restoreKept` (one change of the dashboard; a later call finds nothing kept).
- **Exit sits at the foot of the page rail and asks first.** The rail and the phone drawer end with one Exit control below a line:
  a power icon, `Exit Sample Application` while the rail is expanded and as its tooltip while collapsed. A press shows the close
  question of the desktop window in every mode, the browser included, also when nothing is affected; Close ends the application,
  Keep open leaves it running. Before, the app menu ended with an Exit entry that ended the application without a question. The
  app menu now reads the application's branches, the plugins' branches, Profiles, and Help; an application may name a branch
  `Exit`. In the drawer the menu and the pages scroll above the control, which stays in view.
- **The phone drawer keeps the menu apart from the pages.** The drawer opens with one closed node `Menu` and, below it, the heading
  `Pages` (German `Menü`, `Seiten`) with every page; a tap on Menu shows Sample, Sample plugin, Profiles, and Help, each closed.
  Enter on the app-menu button lands on Menu, and ArrowDown walks on from the last menu entry into the pages. Before, the drawer
  showed the menu's top level and the pages in one list.
- **Count badges stop at `999+`.** Messages with 1,500 unseen warnings reads `999+`, its tooltip `1 500`; the entry keeps its size
  in the collapsed rail, the expanded rail, and the drawer. `Badge` takes an optional `Tip` for such a tooltip.
- **A card on a phone names its facts and keeps its first line for the text.** Messages shows `Count 4` and `First · latest 10:01 ·
  10:03` under the source, Jobs `Duration 2 s`, Commands `Time …`, `Origin ui`, `Duration 3 ms` (German `Anzahl`, `Erste · letzte`,
  `Dauer`, `Zeit`, `Herkunft`); before, the facts were bare numbers. The first line of a card holds the state word, the main text,
  and More: an entry's tools (the Gallery's Restart and Remove) leave the card and stay in the row menu that More opens; before,
  they shared the line and cut the text. In the one-line form of a wide list the values stand alone and each name is its fact's
  tooltip. The row menu of a job now always offers Cancel and Remove, each disabled with its reason (`The job has ended`,
  `The job is still running`); before, it offered only the one that could act. An application's `EntryList` gains `FactNames`
  (one name per fact position); its entry tools hide in the card, so give each an entry in the list's `ContextMenu`. New texts:
  `BaseTexts.FactNameCount`, `FactNameArrivals`, `FactNameDuration`, `FactNameTime`, `FactNameOrigin`.
- **An entry offers each of its actions once, in its menu.** On Messages, Jobs, Commands, and Plugins an entry shows one button,
  More (`⋮`), at every width; More, a right click, a long press, Shift+F10, and the context menu key open the same menu: the
  list's `Copy ▸ Text`, the page's actions (Delete of a message; Cancel and Remove of a job), and `Details` last, each once and
  each with its tooltip (`Delete this message; the next equal message starts a new entry`, `Cancel this job; its partial result is
  dropped`, `Remove this job from the list`, `Show the details of this entry`). Before, a message showed Copy and Delete beside the
  text and again in the menu, a job Cancel and Remove, and a wide entry had no More. The menu of an entry no longer starts with
  `Row 1`: an entry names a thing by its text, so `EntryList` opens its menu without the header line, through the new
  `VirtualList.NumberRowsInMenu` (default `true`, which keeps `Row 7` on a list of numbered rows). An application's own
  `EntryList` keeps its entry tools in the one-line form and gains More there too. A disabled menu entry keeps its look under the
  pointer and on focus, and the toast of a list copy names one row in the singular (`Copied 1 row.`, German `1 Zeile kopiert.`).
- **Today's times on list entries show their time of day.** The arrival fact of Messages and the time fact of Commands show
  `19:10:59` for a time of the current local day and keep date and time for an older one (`2026-11-23 19:10:59`), on cards and
  rows; before, every entry repeated today's date, and a phone card cut its facts. Details, copy lines, and agent answers keep
  date and time. New: `DisplayFormat.TimeOfDayOrFull(time, zone, now)`.
- **Entries look like the mockup's cards.** Every entry of an `EntryList` (Plugins, Commands, Jobs, Messages, an application's
  lists) is a card of its own: a frame with rounded corners whose left edge is the 3 px stripe in the state's colour, a small gap
  to the next card, and the selection colour on the card; before, entries were rows divided by a line. Jobs and Messages align
  their state words, and Jobs its bars, so the texts start in line. A card and its gap take the row
  heights of the density tokens (`--list-row`, `--list-entry`) where the content allows, so the frames cost a list no rows.
- **Job texts are bounded where windows and agents read them.** A new limit `jobs.textLength` (default 2,000 characters, 100 to
  1,000,000, or off; `BaseAppLimits.JobsTextLength`) cuts a job's status text and failure reason on the Jobs page (entry, copy
  line, details, narrowing) and in every job answer (`jobs.list`, `jobs.read`, `jobs.cancel`, `jobs.remove`); before, a plugin's
  job could send a text of any size to every window ten times a second and into every agent answer. A cut text keeps its first
  characters (never half a character) and shows the mark `shortened · 2 000 of 1 000 000 characters kept · jobs.textLength`; agents
  read it in the new `JobItem.StatusShortened` and `FailureReasonShortened`. The details of a job gain the status text. The text
  narrowing of the page and of `jobs.list` matches only the shown part. The job itself keeps its text and runs on unchanged. New
  texts: `BaseTexts.JobTextShortened`, the column name `status`. The test plugin's `test.job.flood` reports a status of any size as
  fast as it can.
- **Go-to-row shows only beside row numbers.** `VirtualList` gains `ShowRowNumbers` (default `false`): with it each row shows its
  1-based number (`9 999 999 999`) in a column as wide as the widest number, a list with columns gets the header `#`, and the bar
  offers the go-to input; without it the list shows neither. Before, every list offered go-to by a row number that no row showed.
  Plugins, Commands, Jobs, and Messages no longer show the input. The sample's Lists page numbers its three lists and drops its own
  `No.` column. An application that wants go-to sets `ShowRowNumbers="true"`. An end-aligned sortable header ends its title where its
  values end; before, a short title in a touch-sized sort button ended a few pixels early.
- **Commands and Plugins show their details in the panel at the bottom; no entry of the four list pages opens in place.** A
  command's entry carries its outcome as stripe and word (`ok`, `refused`, `failed`, `cancelled`), as Jobs and Messages carry
  their state, and its origin (`ui`, `rest`, …) as a plain fact beside time and duration; before, the origin was the stripe and
  word and the outcome a coloured pill, and the parameters folded out in the entry. The details show the parameters as a structure
  with folds (`JsonTree`, new and public): one property per line, names and values in their own colours, the two outer levels
  open as far as 2,000 lines reach (so 500 arrays of 500 items open fast; the rest opens by hand), a fold button first in each object's or array's line (click, Enter, Space, ArrowRight, ArrowLeft), a long string in a scroll
  area of its own, at most 500 children per node with a line that says how many more, and Copy for the exact stored text. The
  Plugins page gets the details panel (Enter, double click, Details in the row menu, the top-row Details tool): its
  contributions in one group per kind, each closable on its own and set apart from the next, every name over its full description.
  Details in an entry's menu marks its entry as selected and makes it the keyboard row, so arrow keys go on from there. New texts:
  `BaseTexts.Fold`, `Unfold`, `JsonRootName`, `JsonMoreChildren`.
- **Every control that opens something in place stands first in its line, with one icon pair.** An entry of an application's
  `EntryList` with `Expanded` shows its expand button right after the stripe in the card and in the one-line form; before, it stood
  at the end of the line. A branch of the app menu in the phone drawer reads chevron, icon, label, badge, and its chevron turns from
  `Icons.Expand` to `Icons.Collapse` while the branch is open; before, the chevron ended the line and never turned. Settings groups,
  license entries, and plugin contribution groups already led with the pair. The menu's fly-out branches from 744 px keep their
  trailing chevron: they open to the side.
- **Apply stays in view on Settings, and profiles are managed with named icon tools** (breaking for code that reads
  `BaseTexts.Switch` or `BaseTexts.Rename`: both are gone). The Settings page fills the page: the tabs stay at the top, the
  settings scroll between them and the Apply bar, and the bar stays at the lower edge at every scroll position, width, and UI scale;
  before, on a long tab Apply lay below the last group. Each profile is one line: the name, cut with its full text in the tooltip,
  and the icon tools Switch, Rename, and Delete, whose tooltips name the profile (`Switch to profile work`); Switch of the active
  profile is disabled with `This profile is active`. The rename field shows only after Rename: Enter renames, Escape keeps the
  name, and a refusal keeps the field open with its sentence; before, every row showed a rename field and the text buttons
  Switch and Rename. New texts: `BaseTexts.ProfileIsActive`, `SwitchToProfile`, `RenameProfile`, `DeleteProfile`; new icons
  `Icons.Switch` (`arrow-right-left`) and `Icons.Rename` (`pencil`).
- Independent lazy protocol containers can appear anywhere under ordinary field groups. Requesting another lazy field
  below one fills that field immediately. Sealed packet readers join the owning callback when they need its completed
  subtree. Exact lookup, filtering and selective value caching also find fields emitted by extension protocols.
- Every valid HTTP/1 message groups its descriptive fields under `http.details`. A decoded protocol such as `json`
  is its sibling under `http`, so readers can open either subtree independently. Consumers walking direct HTTP children
  should descend through `http.details` to find headers or payload fields. Existing field names and filters still apply.
- `packet.maxProtocolDepth` defaults to 64 synchronous calls. HTTP/1 and TLS have configurable stream defaults. Explicit
  global stream limits cap protocol policies. IP and TCP preserve the effective loss reason on packet replay. [Core limits](docs/limits/core.md)
- A formatter recording `packet.info` can now open a lazy container and immediately find its children through a flat lookup.
  Projected HTTP details also honor `packet.maxLazyDepth` when a plugin dispatches HTTP from an active callback.
- The Core test executable reports malformed tree filters on standard error and returns a failure code. Concurrency tests report
  exceptions from their dedicated worker threads under the owning test.

- **UI scale 90 % to 200 % replaces the text size; `ui.scale.set` replaces `ui.textSize.set`** (breaking for agents and for
  stored profiles). Settings ▸ Profile ▸ Appearance offers `UI scale` as a list of twelve steps, `90 %` to `200 %`; before, `Text
  size` was a number field from 90 to 140. Every window scales text and controls with it, borders and focus rings stay one
  pixel. Agents send `ui.scale.set` with `{"value":150}` and read `scale` instead of `textSize` from `ui.state` and the answer;
  `125`, `210`, or `"abc"` answer `ui.scale: '125' is not allowed. Use 90 to 200 in steps of 10.` `--set ui.scale=120` takes
  the number or the name `120 %`. A stored `ui.textSize` is no longer read: set the scale again once.
- **Settings opens on Profile ▸ Appearance with named choices, in one column, with groups that stand apart** (breaking for code
  and agents that rely on the scope order). `SettingsService.Scopes()` and the tabs list Profile first, then Application, then the
  instances; the page opens on Profile with the Appearance group open, so Theme (Dark, Light), UI scale (90 % to 200 %), and
  Language (English, Deutsch) are in view at once; before, it opened on Application with every group closed. An unknown tab in
  the address (`/settings?tab=nope`), a link without a tab, and an ended instance tab fall back to Profile instead of Application.
  `settings.read` without a scope lists the profile rows first. The language is a choice list instead of a text field; every
  choice shows its name in the window language and sends its value (German: Dunkel, Hell). `SettingRow` gains `ChoiceLabels`
  (JSON `choiceLabels`, untrusted text), the English names of `Choices` in the same order, and `Choices` of `ui.language` lists the
  language codes (`en`, `de`); before, it was null. Every setting row is at most 40 rem wide at every width and scale, its control
  below its name; before, from 744 layout px the control sat at the right edge of the window. Each group head has a background
  of its own and an open head a line below it. New texts: `BaseTexts.ThemeDark`, `ThemeLight`.
- **The licenses are part of About; the rail has seven base pages** (breaking for code that reads `BasePages.All`). The rail
  lists Welcome, Messages, Jobs, Commands, Plugins, Settings, and About; before, a Licenses page sat between Commands and
  Plugins. About shows the licenses below the program card (`id="licenses"`) and takes `AboutPageParameters(Part)`.
  `licenses` stays as an alias: `ui.navigate` with `{"page":"licenses"}` opens `about` with `{"part":"licenses"}`, and the
  address `/licenses` opens `/about?part=licenses`, so old links keep working. `ui.pages` no longer lists `licenses`, and before
  acceptance lists only About. Only About cannot be hidden: `Hide("licenses")` and `Hide("about")` both answer
  `The page about cannot be hidden: it must stay reachable.`
- **The licenses on About are one list with headings and a filter** (breaking for code that renders the `LicensesPage` component: it
  is gone; About renders the new `LicenseEntries`). Each entry shows its name, version, license, copyright holder, and link. Where
  these columns fit, the list is one table with the headings `Name`, `Version`, `License`, `Copyright holder`, and `Link` and
  columns of one width for all entries, a cut value with its tooltip; narrower, each entry is a card with the name in full as its
  title (`Avalonia.Controls.WebView` on a phone) and `Version 12.1.6  License MIT` and the holder with the link below it. An
  entry opens in place to every value in full, its required by, and the license text. Before, each group was a table of six
  columns with `Show text` per row. Typing `avalonia` narrows the list to the matching entries in their groups and says `2 of 43 entries match`; `zzz` says
  `No entry matches "zzz".` with a tool that clears it. Groups without entries are left out. The style tokens `license-label`
  and `license-col-*` are gone with the table. New texts: `BaseTexts.EntriesMatch`, `NoEntryMatches`, `LicenseHeading`
  (`Copyright holder`, German `Urheberrechtsinhaber`).
- **About shows each plugin's state, a preview of the copied program information, and the application's license.** The program
  card adds one row per plugin, for example `Path Reason Plugin  failed · plugin … failed to start: … cannot open
  Sample.Application.TestPlugins.PluginsPage.dll`: a reason keeps only the file name of every absolute path (drive, UNC, or Unix),
  so the copied text holds no folder and no user name; before, the card had the counts only. `What is copied` opens a preview that is exactly
  the copied text and keeps `Never copied: paths, user and machine names, tokens.` in view. A card `License · MIT` shows the
  application's own license text above the components. `/licenses` and `ui.navigate` to `licenses` scroll About to its
  components; before, About opened at its top. New texts: `BaseTexts.WhatIsCopied`, `NeverCopied`, `ApplicationLicense`.
- **The license popup starts with a summary and lists the entries as About does.** Its first line reads, for example,
  `44 entries · MIT 38 · Apache-2.0 3 · custom 1 · ISC 1 · OFL-1.1 1` (every license with its count, the most frequent first);
  below it the entries show as on About (a table with headings at 1440 px, cards on a phone), each opening in place to its text,
  in the groups of About, a plugin with its dependencies under it. Before, the popup was a box of flat lines
  `{name} {version} · {license} · {holder}`. New text: `BaseTexts.EntryCount` (`1 entry`, `312 entries`).
- **The license popup offers Accept only, and no page opens before acceptance** (breaking for an application that overrode
  `BaseTexts.Decline`, `LicensesDeclined`, or `ShowAgain`: they are gone). Accept is the popup's one button and has the focus;
  Escape and a click outside leave the popup open, and neither the rail nor an address such as `/about` opens a page under it.
  The statement reads `Read the licenses of this application and its components, then accept them to use it.` (German `Lesen Sie
  die Lizenzen dieser Anwendung und ihrer Bestandteile und nehmen Sie sie an, um sie zu verwenden.`). Before, Decline closed the
  popup in one window and its notice `You declined the licenses; this window opens only About, where the licenses are listed.`
  offered `Read licenses` and `Show again`, and About opened before acceptance. A page addressed before acceptance opens after it;
  agents keep `license.read`, `license.accept`, and `ui.navigate` to About as before. With no page before acceptance, the card
  `This page opens after the licenses are accepted.` (`data-test="gate-closed"`) with its link `Read licenses`, the rail tooltip
  with that sentence, and About's license states `Not accepted` and `Broken` are gone (breaking for an application that overrode
  `BaseTexts.GateClosed`, `ReadLicenses`, `NotAccepted`, or `Broken`); About's license row reads `Accepted`.
- **`ui.navigate` refuses an unknown About part.** `{"page":"about","parameters":{"part":"x"}}` answers `InvalidParameters`
  naming `part`: `The About page has no part "x"; the allowed part is "licenses".`; before, About opened at its top.
- **A saved open page `licenses` restores About at its licenses.** A UI state file written while Licenses was a page of its own
  opens About at its licenses part; before, it showed the start page with a Warning.
- **A plugin whose start failed keeps its error in the reason.** `plugins.list` and the Plugins page show
  `plugin testplugins.pluginspage.startfail failed to start: StartAsync failed: InvalidOperationException: missing setting x`;
  before, the reason was only `plugin … failed to start` and the plugin's message was lost. A plugin disabled later for another
  cause names that cause.
- **The Plugins page shows each plugin as an entry with its named contributions.** The entry carries the state as stripe and word,
  `Sample plugin 1.0.0` over its path, the kinds, the license, a summary in words such as `1 page · 4 commands · 1 setting group ·
  1 menu entry · +2 more` (`no contributions` for none; German `2 Seiten · 1 Befehl`), and the load time; the path's tooltip holds
  the full path, and a failed or skipped plugin shows its reason on a line of its own below the path. Its details list the
  contributions in one closable group per kind (`Commands · 4`) with their names over their full descriptions, then name, required
  host, origin, faults, and the full reason. The entry's reason line shows plugin text as characters on one line with a tooltip of
  at most 600 characters and `… the text continues.`. Before, the page was a table of twelve columns; `BaseTexts.PluginDetails` is
  gone. New texts:
  `BaseTexts.ContributionKindWords`, `ContributionKindCount`, `ContributionKindHeading`, `NoContributions`,
  `MoreContributionKinds`.
- **An entry of an `EntryList` can carry a tooltip on its second line and a line of its own below it.** `EntryView` gains the
  optional `detailTip` (shown also where the line fits, for example a full path) and `note` (`EntryNote(Text, Test)`: a muted
  line cut with its text as tooltip, with an optional `data-test` hook). A tip without a second line, an empty note, and a hook
  that is no plain word of letters, digits, and `-` are refused with `ArgumentException`. Existing calls compile unchanged.
- **Narrow-bar chips keep the target size in width too.** A short chip such as `ui 2` on Commands was 38 px wide with touch; every
  chip is now at least 40 × 40 px with touch (24 × 24 with a mouse).
- **A message can name its instance and its exception together** (breaking for classes that implement `IMessageSink` on the
  unreleased base packages). `IMessageSink.Emit(type, source, text, instance)` became
  `Emit(type, source, text, instance, exception = null)`, so an instance that fails shows its badge on Messages and its stack
  trace in the details; before, a plugin had to drop one of the two. Callers compile unchanged; an implementer adds the
  parameter.
- **A `Field` belongs to one parse.** `Packet.TryParse(recycle, …)` starts a new parse generation, so a `Field` kept from the earlier
  parse is stale: `IsValid` is `false`, `Value` and `CustomText` throw `InvalidOperationException`, the `Try` members,
  `HasChildren`, `ChildCount`, `Children`, `Descendants`, and `ToString` report nothing. `Field` stays 16 bytes. Before, such a
  handle silently read the field that sat in the same slot of the new parse.
- **A failing text formatter no longer throws from the display members.** `LazyString.AsString`, `Field.ToString`,
  `FieldValue.ToString`, `FieldValueData` formatting, and `Packet.Info` show `LazyString.FormatFailedText` and cache it.
  `LazyString.TryGetString` returns `false` for a failed text on every read, not only on the call that ran the formatter.
- **`MutField.SetValue` is refused after the seal** with `InvalidOperationException`, like `SetCustomText`.
- **After the seal a lazy populator appends only under its own container** (and under fields it created); an append under another
  field of the sealed tree outside a materialization claim throws `FieldAppendException`.
- Ordinary groups can defer children at any depth. Below a lazy container all lazy insertion methods now fill their fields
  immediately in Build and Skip. Only the parse thread registers callbacks. `packet.maxLazyDepth` limits simultaneous
  callback calls and reports a hit at the refused container.
- **Flat readers skip failed inserts.** `IterFieldsFlat`, `TryGetNextField`, and `ValueCache.RecordPacket` no longer return the
  unlinked slot that a failed insert leaves behind; `FieldCount` still counts it.
- **A deferred custom representation is recorded by the value cache after the parse**, like a deferred custom text, and its
  formatter fault becomes a `packet.error` without dropping the field.
- **`EffectStore.Clear` overlapping `Record` throws `InvalidOperationException`**; before it threw `ArgumentOutOfRangeException` or
  lost a nested layer.
- **`AddBuffer` is gone** (internal): `TryBindBuffer` is the one entry for an additional buffer.
- **Plugin registry in its own package.** `PluginRegistry`, `ExportTargets`, `TargetReplacement`, `RegistrationOptions`, and
  `PluginContributionFailure` moved from `NetworkInspector.Plugins.Loader` to the new package `NetworkInspector.Plugins.Registry`
  (namespace `NetworkInspector.Plugins.Registry`); `PluginFailures.Describe` is the public one-line failure text of the loader.
  The package also holds `NetworkInspectorPlugins.Kind(registry)` (the kind `networkinspector`) and
  `NetworkInspectorContributionKinds` (`Protocol`, `Heuristic`, `PostParser`, `Reassembly`, `Setting`, `Source`, `Exporter`,
  `All`).
- **Sessions run on the jobs library.** Every session job (sources, listeners, value caches, restart events, user jobs, exports)
  runs on the session's `JobManager` from `NetworkInspector.Jobs`. `JobContext` gains `Progress` (constructor change: the token
  is now the last member), and `JobInfo.Progress` reads what the work reported; an export counts its visited packets there. A job
  thread is named `session-job-{n}-{name}` with the manager's job id `n` (from 1), no longer the session's `JobInfo.Id`.
- **Plugin entry types need `[PluginEntry]`.** `IPluginContext` and `IPluginLog` moved to the namespace
  `NetworkInspector.Plugins.Abstractions`; `IPlugin` derives from `IPluginModule<IPluginBuilder>`; every plugin entry type needs
  `[PluginEntry(name, uiName, description)]`, and `IPluginBuilder` derives from `IPluginBuilderStage` (`Commit`, `Discard`).
- **Generic plugin loader.** `PluginLoader.Scan` and `LoadAsync` replace `Load(PluginTier, …)`; plugins load by
  application-defined kinds (`PluginKind<TPlugin, TBuilder>`), and Network Inspector's kind is `networkinspector`.
  `PluginTier`, `PluginTierStep`, `IPluginBuilderFactory`, and `PluginRecordDraft` are removed. Construction, `Configure`,
  and every guarded call after the start are bounded by the new limit `plugins.callTimeout` (120 s). The settings
  `plugins.startTimeoutSeconds` and `plugins.stopTimeoutSeconds` (1 to 2,147,483 s, no off) are replaced by the limits
  `plugins.startTimeout` (120 s) and `plugins.stopTimeout` (60 s), each 1 s to 24 h or `off` (stored old values are kept as
  orphans and ignored); `plugins.metadataSize` bounds the plugin metadata read before acceptance. `ni plugins list` shows the
  required host and the kinds instead of the tier; its JSON form drops `tier`, adds `kinds`, `uiName`, `description`,
  `entryType`, and `requiresHost`, renames a dependency's `copyrightHolder` to `holder`, writes `not stated` for a missing
  license, and lists contribution kinds in a fixed order. The required host is checked against the informational version of
  `ni`.
- **Plugin folders are searched non-recursively.** A folder in `plugins.paths` contributes only the `.dll` files directly
  inside it; a plugin in a subfolder needs its own `plugins.paths` entry (any number of folders and files may be listed). A
  plugin whose name, UI name, or description breaks the rules, or whose version is not a semantic version, is listed as
  skipped instead of loading.
- **Agents narrow the Messages, Jobs, and Commands reads like the pages.** `messages.list` takes `text`; `jobs.list` takes
  `states` and `text`; `commands.log` takes `origins`, `outcomes`, `instance` (the target), and `text`. The text is plain text,
  matched ignoring case in what the page shows, at most 1,000 characters. For example `commands.log` with
  `{"origins":["ui"],"outcomes":["failed"]}` returns only the failed calls of the window. A cursor belongs to its narrowing: a
  cursor read with other filters is refused naming `cursor`. An unknown value of a fixed set (a state, origin, outcome, or
  message type) now lists the allowed values: `Parameter 'states' expects a list of: pending, running, completed, cancelled,
  failed.` instead of `… expects a list.`
- **`commands.log` takes `CommandLogParameters`** (breaking for code that runs `CatalogCommands.Log` typed on the unreleased base
  packages): replace `new PageParameters(pageSize, cursor)` with `new CommandLogParameters(PageSize: pageSize, Cursor: cursor)`.
  JSON callers are unaffected: `{"pageSize":20}` reads as before.
- **Command log entries say when their parameters were shortened.** `CommandLogEntry` and `CommandLogItem` carry
  `ParametersShortened` and `ParametersBytes` (`parametersShortened` and `parametersBytes` in `commands.log`): a call whose
  compact parameters pass `commands.logEntrySize` is marked, with its size before the cut, so an agent tells a cut entry without
  reading the sentence. A call of exactly the limit stays whole and unmarked. Code that constructs `CommandLogItem` adds the two
  values.
- **`IPv4Address.TryParse` refuses a leading zero** (breaking for callers that parse such text). `010.0.0.1`, `00.0.0.0`, and
  `192.168.001.010` return `false`; before, they parsed as decimal (`010` as 10), while other tools read `010` as octal 8, so one
  text named two addresses. `0.0.0.0` and `10.0.0.1` parse as before; the text form never wrote a leading zero.
- **`new MacAddress(ulong)` refuses a value wider than 48 bits** (breaking). `new MacAddress(0xFFFF_0011_2233_4455)` throws
  `ArgumentOutOfRangeException`; before, it dropped the upper 16 bits and returned `00:11:22:33:44:55` without a signal. Mask the
  value before the call when the drop is intended.
- **`IPv4Address` and `Timestamp` refuse a format specifier** (breaking for callers that pass one). `ip.ToString("x", null)`,
  `$"{ts:O}"`, and `TryFormat(…, "D", …)` throw `FormatException`; before, the specifier was ignored and the normal text came out.
  The empty specifier, `ToString()`, and `$"{ip}"` work as before; the hex types already refused a specifier other than `X`
  and `x`.
- **The value parsers and the limit parser ignore the same whitespace around the text.** Every `TryParse` of `MacAddress`,
  `Eui64`, `IPv4Address`, `IPv6Address`, `Uuid`, and `Timestamp` accepts space, tab, carriage return, and line feed before and
  after the value (` 10.0.0.1\r\n`); before, it refused them. Whitespace inside the text stays refused. `LimitDefinition.TryParse`,
  `TryParseShape`, and `TableUnit.TryParse` trim the same four characters; before, they trimmed every Unicode white space, so a
  no-break space around a limit value is now refused.
- **The More button of a list card says what it offers.** Its tooltip reads `More actions` (German `Weitere Aktionen`); before, it
  read `Opens the same menu as a right click` (`Öffnet dasselbe Menü wie ein Rechtsklick`). The menu it opens is unchanged.
- **One widget chooser at every width lists the dashboard's widgets with their colours.** The dashboard's top row shows the widgets
  icon with how many widgets show of how many (`3/4`, tooltip `3 of 4 widgets shown`, German `3 von 4 Widgets sichtbar`) at 1920,
  1280, and 390 px alike. Its list names every widget in column order with its colour swatch, its title (cut with a tooltip), a
  check on those that show, and `Detached` on a detached widget; it scrolls when 64 widgets do not fit, and the arrow keys and Enter
  choose. With no widget it is disabled and says `No widget on the dashboard`. Before, a column of look-alike buttons beside the
  widgets listed the hidden ones from 744 px, and a `1 / 4` switcher replaced it below; two clocks could not be told apart there.
  Without that column beside them, the widgets get its 50 px: a third column shows 50 px sooner. The texts `HiddenWidgets`,
  `ShowWidget`, and `SwitcherLabel` of `BaseTexts` are gone; `ChooserCount`, `ChooserTip`, `NoWidgets`, and `ChooserShown` are new.

### Added

- **Agents filter the Messages, Jobs, and Commands reads by Contains, Starts with, Ends with, or Pattern.** `messages.list`,
  `jobs.list`, and `commands.log` take `match` next to `text`: `contains` (when omitted), `startsWith`, `endsWith`, or `pattern`,
  case ignored in each. For example `messages.list` with `{"text":"^port \\d+","match":"pattern"}` returns
  `Port 5100 is taken; Sample Application uses 5101`. A pattern is a regular expression matched in linear time, so `(a+)+$`
  against 50,000 characters answers at once; backreferences, lookarounds, and atomic groups are refused by name. An invalid
  pattern answers `InvalidParameters` naming `text` with `The pattern is not valid: …`; a `match` outside the four names answers
  `Parameter 'match' expects one of: contains, startsWith, endsWith, pattern.` The public `TextMatcher` and `TextMatchMode` of
  `NetworkInspector.BaseApp.Core` hold this one rule for the reads and the pages.
- **The limit `ui.filterPatternSize` bounds a filter pattern.** Default 1,024 characters, 16 to 65,536, or `off`; a longer
  pattern is refused with the hit sentence, for example `The pattern holds 1025 characters. Limit: 1024 (setting
  ui.filterPatternSize). …`. Plain texts keep their bound of 1,000 characters. The base application has 38 limits.
- **Details field names explain themselves.** In the details of a message, `Count` carries the tooltip `Counts the arrivals of
  equal messages: an equal message adds to this entry instead of starting a new one`, and so do `First`, `Last`, `Source`,
  `Instance`, `Exception`, and `Stack trace`; Jobs explain `Owner`, `Count`, and `Rate`, Commands `Origin`, `Target`, `Outcome`, and
  `Duration`, Plugins `Requires host`, `Origin`, and `Faults`. The tooltip shows on hover, on keyboard focus (the name is a Tab
  stop), and on a long press; a name that explains itself, such as `Text`, has none. Applications pass the same with the new
  optional last parameter `Tip` of `DetailsField`. New text: `BaseTexts.FieldTip(page, field)`.
- **Ctrl+Shift adds a span to a list's selection.** With rows 2 and 4 selected by Ctrl-click, Ctrl+Shift-click on row 6 (or
  Ctrl+Shift+Down twice) selects rows 2 and 4 to 6: the span from the anchor joins the selected rows. Shift alone still replaces
  the selection by the span, so the next Shift-click on row 8 leaves rows 4 to 8 (Cmd for Ctrl on macOS).
- **Every Lucide icon by name.** The base bundles all 2,359 icons of Lucide 1.73.0, so an application or a plugin names `plug`,
  `flask-conical`, or any other Lucide name for a page, an app-menu entry, a tool, or a status item without adding an icon; it
  works offline. Before, the base bundled only the 48 icons it used itself. The icons the base uses keep their drawings, and every
  bundled drawing passes the same check as an application icon. An application icon still may not take a bundled name.
  `Icons.Names` (now public) lists every name. The sample's Gallery has a card Icons that lists every icon with its name: typing
  `plug` leaves the 6 icons whose name holds it and reads `6 icons`, and Copy name copies a name. The sample plugin's page shows
  `plug` instead of the Plugins page's puzzle.
- **Closing work runs first on every exit.** An application registers work that must run however it ends on
  `CoreBuilder.Closing` (`builder.Core.Closing.Add("sample.flush", cancel => …, owner)`), a plugin with
  `AddClosingWork(name, work)` on its builder. Exit in the UI, `app.exit`, the close of the main desktop window, Ctrl+C, and
  SIGTERM all run it first, one piece after another, while the jobs, the settings, the UI state, and the commands are still
  usable; then the jobs are stopped, the state is saved, and the plugins stop as before. Each piece is bounded by the new limit
  `app.closingWait` (5 s, 1 s to 10 min, or off): a piece that has not ended is left and named in one Warning with the limit and
  its key, a piece that throws is named in one Error, and the shutdown goes on. A core without a host runs it first in
  `CoreComposition.DisposeAsync`; `CoreComposition.Shutdown` names the step the shutdown is in. The sample writes
  `Sample Application closed cleanly (open page …, … running jobs).` to the log, and its plugin a line of its own.
- **Ctrl+C once ends in order, twice at once.** The first Ctrl+C, Ctrl+Break, or SIGTERM writes
  `Sample Application is stopping.` to standard error and the log and starts the orderly shutdown. Only when the shutdown still
  waits a second later, one more line names what it waits for and offers the way out, for example `Sample Application is still
  stopping while waiting for jobs: Demo (job 3). Press Ctrl+C again to end it at once.`; an application that ends at once shows
  the first line only. A second signal while the application stops (also after `app.exit` or the window's close) ends the
  process within a second with the new exit code 130, after one line that names the step it interrupted, for example
  `Sample Application ended at once while waiting for jobs: Demo (job 3).`; before, a second Ctrl+C did nothing and a job that
  ignored its cancellation held the end for `jobs.stopWait`. Files the shutdown writes are replaced in one move, so they hold their
  old or new content, and the next start deletes the temporary file of an interrupted UI state save without a Warning.
- **Several copies side by side without choosing ports.** The new setting Settings › Application `Pick a free port at each start`
  (`app.portAuto`, off by default, read at start) lets the system pick a free port on 127.0.0.1 at each start, and `--port auto`
  does the same for one run; `app.port` is then ignored and no `Port … is taken` message appears, because nothing was taken. Each
  start prints its own address, for example two starts of `sample --port auto` print `http://127.0.0.1:52031/` and
  `http://127.0.0.1:52034/`. `--port 5200` still wins for one run, also over the switch. `--port 0` and `--port automatic` are
  refused like any other value (`--port 0 is not a port between 1024 and 65535 or auto.`); the refusals of `--port` now name
  `auto`.
- **A dashboard travels as one layout document, checked on the way back, and an import can be undone.** The new commands
  `dashboard.export`, `dashboard.import`, and `dashboard.importUndo` (REST, MCP, command line) move the dashboard as one JSON
  document (`"format":"base-app.layout","formatVersion":1`, the application's name and version, and per widget its type, the
  plugin that publishes the type, share, colour, and the state of persistent widgets). The export holds no widget id, path, user,
  machine, or token; a persistent type's new `Export` step (`PersistentWidgetType<TState>.Export`) leaves out what must not leave
  the machine, and a file is written through a temporary file, so a failed write leaves none. The import checks the document as
  untrusted input and refuses with one sentence that changes nothing: larger than the new limit `ui.layoutImportSize` (1 MiB,
  16 KiB to 256 MiB, or off), not JSON or nested deeper than 64 levels, a newer format version (`This layout has format version
  2; this application reads version 1.`), another application (`This layout belongs to Other.App.`), an unknown member, or more
  widgets than `ui.widgets`. Each widget is then restored as tolerantly as the stored layout, one Warning each: a widget of a
  plugin that is not loaded is kept for later and named with its plugin, a refused state gives the default. The import replaces
  every window's dashboard in one step with new widget ids; its dry run answers how many widgets go, come, and stay hidden. One
  Undo brings the replaced layout back until the next change of the dashboard. Agents' paths obey `access.agentReadFolders` and
  `access.agentWriteFolders`. In the window the Dashboard menu gains Export to file (through the file browser; the toast names
  the file and says when the document is larger than the import limit), Copy layout, Import from file, Paste layout, and Undo
  import; an import asks first with what changes (`4 widgets go, 3 come.`) and its toast counts the Warnings. New texts:
  `BaseTexts.ExportToFile`, `CopyLayout`, `ImportFromFile`, `PasteLayout`, `UndoImport`, `ImportLayoutTitle`, `ImportLayout`,
  `ImportQuestion`, `LayoutExported`, `LayoutCopied`, `LayoutAboveImportLimit`, `LayoutImported`, `ImportUndone`,
  `NoImportToUndo`.
- **A setting row says when a change takes effect, before any edit; agents read it.** On Settings the row of `plugins.paths`
  reads `Takes effect after a restart`, the reset value on the tab of counter 1 `Takes effect after Reset counter 1`, and a value
  that waits for a reset where no reset action exists `Takes effect at the next reset`; before, the person learned it only from
  the notice after Apply. A setting that takes effect at once (theme, UI scale, language) has no mark. `SettingRow` gains
  `Activation` (`SettingRowActivation`: `Immediate`, `Reset`, `Restart`, read from the setting's declaration), so `settings.read`
  answers `"activation":"restart"` on REST, MCP, and the command line. New texts: `BaseTexts.ActivationRestart`,
  `ActivationAfter`, `ActivationNextReset`.
- **`Timestamp` reads its binary form and gives the exact difference.** `Timestamp.TryFromBytes` and `FromBytes` read the
  8-byte big-endian nanoseconds that `TryWrite` writes, like the other value types; `Timestamp.SubtractNanos(a, b)` returns
  `a − b` in nanoseconds and throws `OverflowException` when it does not fit 64 bits.
- **The value types offer the same capabilities.** `Eui64` gains `IsZero`, `IsMulticast`, `IsUnicast`, `IsLocal`, `IsGlobal`
  (the group and local bits of its first byte, as on `MacAddress`), and `ToBytesArray`; `Uuid` gains `IsZero`, `ToBytesArray`,
  `new Uuid(UInt128)`, and `RawValue` (`UInt128`); `IPv6Address` gains `IsZero`, `new IPv6Address(UInt128)`, and `RawValue`;
  `Timestamp` gains `IsZero` (the epoch).
- **`app.exit` names what closing affects, what would be lost, and what is kept.** The answer adds `sections` (one per affected
  kind, in the order `jobs`, `agents`, `windows`, then one `closeLine` per group of the close lines; each with `count`, `title`,
  `consequence`, and `items`), `lost` (the unapplied Settings edits per tab with `tab`, `tabName`, `count`, and `firstKey`), and
  `saved` (the open page, the dashboard layout, the heights of the details panels, applied settings, appearance). A dry run with
  one count job of counter 1 and one MCP agent answers, for example, `1 running job` · `Cancelled when the application closes.` ·
  `sample.job.count · Count to 0 1 Front door` and `1 agent` · `The connection closes; later calls fail.`; before, it answered
  only lines such as `Jobs: 1 running job will be stopped.`. `affected` stays unchanged; `AppExitResult` gains the trailing
  `Sections`, `Lost`, and `Saved` (new records `CloseSection`, `CloseLost`). An agent's call counts every window and titles them
  `1 window` (a window asking says `1 other window`). Titles, consequences, items, and tab names are marked untrusted. New texts:
  `BaseTexts.CloseRunningJobs`, `JobsCancelled`, `Agents`, `AgentConnectionsClose`, `OtherWindows`, `Windows`, `WindowsClose`, `WouldBeLost`, `EditsOnTab`, `ReviewTab`, `SavedAtNextStart`,
  `SavedOpenPage`, `SavedDashboardLayout`, `SavedDetailsHeights`, `SavedAppliedSettings`, `SavedAppearance`. The sample's close line
  `The counter value N is not kept` shows only while the value is above 0.
- **The close question of the desktop window shows what closing affects, what would be lost, and what is kept** (breaking for code
  that calls `PopupService.TryAskToClose` on the unreleased base packages: it takes `CloseQuestionParameters` and answers
  `PopupHandle<CloseQuestionResult>`). The new popup type `base.closeQuestion` (`BasePopups.CloseQuestion`, view
  `CloseQuestionPopup`) shows one card per affected kind from the same read as `app.exit`, for example `1 running job` ·
  `Cancelled when the application closes.` · `sample.job.count · Count to 0 1 Front door`, `1 agent`, `1 other window`, and
  `Sample Application` · `The counter value 5 is not kept`; a section "Would be lost" with one line per Settings tab, for example
  `2 unapplied edits on Profile`, and a Review button each; and the list "Saved and restored at the next start". With nothing
  affected it says `Nothing else is affected.` and still lists what is kept. Before, the question was one confirm statement such as
  `Windows: 1 window · Jobs: 1 running job will be stopped.`. Keep open has the focus; Close is destructive and ends through
  `app.exit`; Review keeps the run and opens Settings on that tab in every window with the first edited key as the search (a tab
  that is gone by then opens the first tab with `There is no settings tab "counter:1".` as a Warning). The answers are the buttons
  `Close`, `Keep`, and `Review` with `{"tab":"profile"}` (`BasePopups.CloseButton`, `KeepButton`, `ReviewButton`); an agent that
  opens the type through `ui.popup.open` with a missing list or a count below 1 is refused naming the member. From 744 px the
  question is a card like the confirm, and its answers stay at its foot while the content scrolls. New records:
  `CloseQuestionParameters`, `CloseQuestionSection`, `CloseQuestionLost`, `CloseQuestionResult`. New text:
  `BaseTexts.CloseQuestionTitle` (`Close the application`, the type's name in lists).
- **Plugins name their contributions** (breaking for code that constructs `PluginItem` on the unreleased base packages: it gained
  the trailing `Items`). `plugins.list` answers `items` beside the counts: every contribution in record order with `kind`, `name`,
  and an English `description`, the name and description marked untrusted, for example
  `{"kind":"action","name":"Say hello to this counter","description":"Greets this counter in Messages"}`. Fourteen kinds are
  recorded: `command`, `page`, `popup`, `widget`, `settings` (one item per group, `2 settings`), `status`, `statusitem`, `menuentry`,
  `menusubmenu`, `action`, `subjectkind`, `closeimpact`, `welcome`, and `texts`; the counts come from the same items. Before, app menu entries,
  status items, and Welcome content were not counted, and pages, popups, widgets, actions, and subject kinds carried their id as
  their description. `PluginRow.Items` (`ContributionItem`) holds the same list; a builder of an application records its own
  kinds with the protected `RecordContribution` and reads a title's English text with `EnglishText`.
- **A target kind declares its reset.** `AddTargetKind(kind, uiName, owner, resetCommand: "sample.box.reset")` names the command
  that resets one instance; the start refuses a reset command that does not exist or is not targeted at the kind
  (`The reset command … of the kind … does not exist or is not targeted at ….`). After that command answers ok for an instance,
  from any surface and not as a dry run, the instance's settings that waited for a reset take effect (their rows leave
  `waitingForReset`). `TargetRegistry.TryGetReset(kind, out command)` answers the declared command. Before, such values stayed
  marked as waiting for the rest of the run. The sample's counters show it: `sample.counter.resetValue` (0 to 1,000,000, after a
  restart) and the counter kind's reset `sample.counter.restart` (target `counter:1`), which sets the counter to that value;
  `sample.counter.reset` (Reset to 0) is unchanged.
- **`SettingsService.EditedCount(scope)`** counts the values of a scope that wait for Apply, the same in every window.
- **The Settings page takes a group.** `SettingsPageParameters(Tab, Search, Group)`; `ui.navigate` to Settings refuses a tab that no
  scope has now with `InvalidParameters` naming `tab` (`There is no settings tab "nope".`, the text cut to 64 characters and `…`).
  Before, the window opened another tab without saying so.
- **Links open Settings at their target.** The address `settings?tab=counter:1&group=counter&search=step`, `ui.navigate`, and
  the new top-row tool Plugin paths of the Plugins page (opens the Application tab at `plugins.paths`) show the tab, open only the
  named group with its first shown row in view, and set the search. A tab no scope has shows the Application tab and
  `There is no settings tab "nope".`; a group the tab does not have closes every group and shows
  `There is no settings group "nothing".` (the text shown literally, cut to 64 characters and `…`). The address with an unknown tab
  now opens Settings without it in every window and names it in its own window; before, it kept the previous page and added a
  notice. New texts: `BaseTexts.NoSettingsTab`, `NoSettingsGroup`, `PluginPathsTool`, `PluginPathsToolTip`.
- **The Settings page guides.** A hint under the search names the groups (`8 groups`) or, while searching, the hits and their
  groups (`3 hits in 2 groups`); a search without a hit says `No setting matches "zzz".` with the search as text. Each group
  head counts its settings (`1 setting`, `12 settings`). Each setting takes one compact row of its own (the control on the right from 744 px,
  never two settings side by side): its description is cut to one line, and the tooltip of the description holds the full text,
  `Default: …`, and `Range: … to …` where the setting has one. All limits sit in the Limits group in one part per owner (the
  base first, then the application, then the plugins by UI name); before, a plugin's limits sat in the plugin's group. A refused
  value ends with `Apply keeps the old value.` Every tab whose scope holds values waiting for Apply carries a count mark
  (`2 edits waiting for Apply`) in every window. `SettingEditor` gains `DescriptionTip`; `Compact` now cuts the description to
  one line with that tooltip instead of leaving it out.
- **Apply on the Settings page names what waits, in window notices.** One notice for the values that wait for a restart
  (`plugins.paths take effect after a restart.`) and one per scope for the values that wait for a reset
  (`sample.counter.resetValue take effect after a reset of counter 1.`). When the instance's kind declares a reset, the notice
  offers it (`Reset counter 1`, the kind's command with origin Ui); a kind without a reset gets no button. The notices stay across
  tabs and pages until the person closes them, the reset ran, or no value waits any more (for example after a reset by an
  agent). A value in effect at once makes no notice. Before, one line on the Settings page said `Restart the application to
  use: …` or `Reset the instance to use: …` and went with the page. New texts: `BaseTexts.TakeEffectAfterRestart`,
  `TakeEffectAfterReset`, `TakeEffectAtNextReset`, `ResetInstance`.
- **The path editor and the file browser say what they do.** Move up of the first list entry and Move down of the last are
  disabled with `Already the first entry` and `Already the last entry`; before, they did nothing without saying so. The add field
  of a path list shows `Type a path or choose one`; Folder… and File… show `Add a folder` and `Add a file`. The file browser
  opened from a path list names the setting in its head (`Choose a file for plugins.paths`) through the new trailing
  `FileBrowserParameters.ForSetting`, and the one of `plugins.paths` filters to `*.dll`; before, it showed every file. While a
  filter hides files, a line says how many (`3 files are hidden by the type filter *.dll`). `files.list` answers the new
  `filteredOut` (`FilesListResult.FilteredOut`, trailing): the files of the folder that the filter left out, the same on every
  page; folders and hidden or system files never count. New texts: `BaseTexts.FileBrowserForSetting`,
  `FolderBrowserForSetting`, `FilesHiddenByFilter`, `PathPlaceholder`, `AddFolderTip`, `AddFileTip`, `AlreadyFirstEntry`,
  `AlreadyLastEntry`.
- **The sample plugin declares a limit.** `sampleplugin.emitTextSize` (1,000 characters by default, 1 to 1,000,000, or off)
  bounds the text of `sampleplugin.emit`; a longer text is refused with `LimitExceeded` and the hit sentence naming the key.
  Before, a fixed bound of 1,000 characters refused it with `InvalidParameters` that the user could not change.
- **`MessageView.TryReadFields`** reads the id, type, source, text, instance, and exception text of one message row as a
  `MessageRowFields` struct without building its `MessageEntry`, so a scan of every row allocates nothing; it returns `false`
  past the end and at a row the ring overwrote since the view was taken. The narrowed Messages page scans with it.
- **Try members that report a failed text:** `FieldValueData.TryGetAsString(out text, out error)` and
  `Packet.TryGetInfo(out info, out error)`. The exporters read every deferred text through them, so a packet whose text failed is
  still skipped and reported, and the file never holds the stand-in text.
- **`LazyString.FormatFailedText`**, the fixed text that a failed deferred text shows.
- **`docs/concepts.md` § Packet field model.**
- **License inventory library.** `NetworkInspector.Licensing` holds one entry per shipped thing (kind, name, version,
  license, holder, text, link, required-by), writes and strictly reads its JSON form (`formatVersion` 1) with a size bound, reads it
  from an assembly's embedded resource `NetworkInspector.Licenses.json`, and computes a SHA-256 hash over six facts that ignores
  order, line ends, and display facts. It references only the .NET runtime.
- **License build package.** `NetworkInspector.Licensing.Build` (a development dependency) determines at build time, offline from
  the restore output, the license, holder, and text of every shipped package, project, shared framework, and declared asset
  (`NiLicenseAsset`), and embeds them as `NetworkInspector.Licenses.json`. An unknown fact fails the build with `NILIC001` naming
  the entry and the fix; `licenses.overrides.json` states facts per exact version, and its text files lie in a `licenses/` folder
  next to it (a text elsewhere fails with `NILIC003`, because a change there would not rebuild the inventory); a license file
  outside its package folder fails with `NILIC002` and is never read; a text above 16 MiB on disk fails with `NILIC003` before it
  is read; `NILIC003` also stops an inventory above 16 MiB; `NILIC004` names a declared asset that misses a fact or its text
  file; `NILIC005` says the collecting tool was not found. MSBuild surface: `NiLicenseKind` (`Application`, `Component`, or
  `Plugin`; derived from `OutputType` when unset), `NiLicenseCollect` (`false` turns collection off; off for test projects),
  `NiLicenseOverridesFile`, `NiLicenseAsset` items, and `NiLicenseIgnore` metadata on a `ProjectReference`. A plugin's
  inventory leaves out `Private="false"` project references and their closure (the host ships them); runtime entries carry the
  framework band (`10.0`); packages that ship no file (analyzers) are not listed; a failed run deletes the old inventory, so a
  stale one is never embedded. Projects of this repository opt in with `NiLicenseInRepo` (defined in `Directory.Build.targets`,
  not part of the package), and every project answers the target `NiGetLicenseFacts`.
- **Jobs library.** `NetworkInspector.Jobs` starts asynchronous work on the thread pool or blocking work on its own thread as a
  job (`JobManager.TryStart`, `TryStartBlocking`), with the states Pending, Running, Completed, Cancelled, and Failed,
  allocation-free progress (status, fraction, or count with total and rate), a cooperative cancel that stops a pending job
  before it runs, a list of ended jobs bounded by the limit `jobs.endedKept` (1,000; 1 to 1,000,000), and `StopAllAsync(wait)`,
  which waits the time the caller passes and returns the jobs that did not end (applications pass the limit `jobs.stopWait`,
  30 s; 1 s to 1 h). The rest of the surface: `TryCancel(id, reason)`, `TryRemove`, `RemoveEnded`, `Read`, `TryRead`,
  `Version`, the events `Changed`, `LimitHit`, and `HandlerFailed`, `JobEndReason` (`None`, `Completed`, `Cancelled`,
  `Failed`, `Shutdown`, `Superseded`), and `JobFailureCode` (`NotFound`, `AlreadyEnded`, `StillRunning`, `NotAccepting`,
  `InvalidRequest`). A job name has 1 to 200 characters; a blocking job's thread is named `{Kind}-{Id}-{UiName}`; no job
  inherits the starter's `ExecutionContext`. It references only `NetworkInspector.Limits`.
- **Generic plugin contract.** `NetworkInspector.Plugins.Abstractions` holds `[PluginEntry]`, `IPluginModule`,
  `IPluginModule<TBuilder>`, `IPluginBuilderStage`, `IPluginContext`, and `IPluginLog`; a plugin's identity is read from its
  file without loading it. The loader scans plugin files for kinds an application declares (`PluginKind<TPlugin, TBuilder>`),
  lists a plugin of a kind the application does not define as skipped, and reads a plugin's embedded license inventory; the
  limit `plugins.metadataSize` (4 MiB) bounds every identity, version, and license read before the licenses are accepted.
- **Plugin versions.** `SemanticVersion` (SemVer 2.0.0) and `[PluginRequiresHost(minimum, MaximumExclusive = maximum)]`: a
  plugin's version is its assembly's informational version and must be a semantic version (at most 256 characters; build
  metadata is dropped); the scan checks name, UI name, and description by rule and lists a plugin that breaks one as skipped.
  The rules: a name has 1 to 256 characters of dotted identifiers, a UI name 1 to 100 characters, a description at most 1,000
  characters (line breaks allowed), and a kind name 1 to 64 lower-case letters and digits.
- **One plugin per name.** Plugin names are unique (ignoring case). When several files carry one name the highest semantic
  version wins (a pre-release ranks below its release); equal versions keep the first in load order; a built-in plugin
  always wins; a plugin that needs another host version (`[PluginRequiresHost(minimum, MaximumExclusive = maximum)]`) or
  whose version is not a semantic version is listed skipped with the reason.
- **Contained plugin calls.** `PluginGuard` and `PluginCalls` bound and report calls into plugin code: every guarded call is
  bounded by `plugins.callTimeout`, its outcome is a `PluginCallResult` or `PluginCallResult<T>`, and `AbandonedCount` and
  `FaultCount` count per plugin. The new limit `plugins.abandonedCalls` (8; 1 to 1,000, or `off`) fails a plugin that keeps
  hanging, and the event `PluginCalls.PluginFaulted` (`PluginFaultedEventArgs`) reports it.
- **Base application core.** The new package `NetworkInspector.BaseApp.Core` composes the UI-free core of an application:
  `ApplicationIdentity` (its version must be a semantic version), the settings folder with every limit of `BaseAppLimits`
  (34 limits, register in `docs/limits/base-app.md`), `--set` values that are never saved, a `MessageHub` that accepts every
  message at any rate in a ring of `messages.entries` entries with O(1) views and counts, a `LogFile` per process start with
  rotation and a file limit across starts, and typed texts (`TextSet`, `TextRegistry`, `LocalText`) with English and German.
- **Typed commands with one pipeline.** `NetworkInspector.BaseApp.Core` declares commands as
  `CommandDefinition<TParameters, TResult>` and runs every origin through one check order with stable error codes. Parameters
  are read strictly (`BaseJson.Options`: unknown, duplicate, or missing members are refused with their names). Changes wait
  on one serial queue per target instance, bounded by `commands.queuePerTarget`. Every submission lands in a `CommandLog`
  ring with secrets masked. A plugin-owned handler that throws or hangs answers `Failed` within `plugins.callTimeout`, and
  the queue goes on. A start with a destructive command without dry run exits 1 and names the command.
- **Base commands, journal, and status.** The core registers the base command families (`messages.*`, `jobs.*`,
  `commands.search`, `commands.describe`, `commands.log`, `journal.replay`, `app.status`, `texts.*`). With the new setting
  `commands.journalEnabled`, every successful changing command is written to a rotated journal with secrets masked;
  `journal.replay` runs such a file through every check of the pipeline and stops at the first refused line. `app.status` reads
  the `StatusRegistry`; a hung plugin field answers after one `plugins.callTimeout` at most. The composition owns a `JobManager`
  and names every job still running at exit.
- **License gate and plugins in the base core.** `CoreBuilder.BuildAsync` now returns a usable core: it scans the plugins by
  metadata only, hashes the application inventory with the admitted plugins, and composes the pipeline. Until the person
  accepts that hash (`license.accept`, `--accept-licenses`, or another process of the installation), only the license,
  plugin-list, catalog, and status commands answer and no plugin code runs; the acceptance is remembered in
  `licenses/accepted-<hash>.txt`. `StartPluginsWhenAcceptedAsync` loads the plugins once the gate opens. Applications define
  plugin kinds with `PluginKindRegistry` and derive their builder from `BasePluginBuilder`, which stages commands, texts, and
  status fields and publishes them all or nothing; every plugin call is contained, and `plugins.list` shows each plugin's
  state, license, contributions, and fault count.
- **Settings and profiles in the base core.** Applications declare settings per scope (`CoreBuilder.Settings`: application,
  profile, and one in-memory scope per live target instance). `settings.read`, `settings.set`, `settings.apply`,
  `settings.discard`, and `settings.restoreDefault` edit one pending set shared by every window and agent; a refused value
  names the key, the value, and the rule (`ui.textSize: '145' is refused: a whole number from 90 to 140.`), and only applied
  keys are saved. `profiles.*` switches the active profile for everybody at once, creates, renames, and deletes profiles
  (never the active or the last one; names must be valid folders on every system). Before the licenses are accepted only
  `plugins.paths` can be read, set, and applied; agents never set an `access.*` key. A `--set` key that no setting holds stops the start with exit 2, and
  `--profile` names a profile that must exist. Plugins declare settings with `BasePluginBuilder.AddSettings` and now start and
  stop with a context (data folder, live profile settings, contained `SettingsApplied`); a failed start disables the plugin.
  The command journal records a command when the journal was on as it started.
- **Shared UI state, pages, popups, and widgets in the base core.** One UI state for every window and agent, changed only by
  commands: `ui.state`, `ui.pages`, `ui.navigate` (typed page parameters), appearance commands (`ui.theme.set`, …), the popup
  stack (`ui.popup.open`, `.answer`, `.cancel`, bounded by `ui.popupsOpen`), and the dashboard (`dashboard.*`, `widget.*`,
  bounded by `ui.widgets`, ids never reused). Window modes save the page, the dashboard, and application parts to
  `ui-state.json` a second after a change and restore them tolerantly (a damaged file is kept as `ui-state.json.damaged`;
  widgets of a missing plugin are kept). Plugins add pages, popups, widgets, and close-impact lines; their availability, answer
  checks, and providers run contained. Base page titles come in English and German.
- **Rows for large lists.** `GrowingStore<T>` appends up to 2^48 values on one thread while any number of threads read slices
  without a lock or an allocation; `GrowingStoreRowSource<T>` notices growth at most once per interval and supports replacing the
  store; `FixedRowHeights` and `MeasuredRowHeights` map scroll positions to the scroll bar, exactly below 100,000 rows.
- **Base application web host.** The new package `NetworkInspector.BaseApp` starts an application with
  `BaseApplication.CreateBuilder(args, identity)` → `Build()` → `RunAsync()`: Kestrel on `127.0.0.1` only, a preferred port that
  falls back to a free one (`Port 5100 is taken; … uses 5101`), a guard that answers 400 to a foreign `Host` and 403 to a
  foreign `Origin` before any body is read, and the Blazor Server window. With `access.requireToken` the first output line is
  `Access token: <token>` (memory only, never in a file or log line, new on every start) and the printed address is a
  single-use start link (`access.startLinkLifetime`, 60 s) that sets an HttpOnly, SameSite Strict session cookie;
  `access.token.rotate` prints `Access token rotated: <token>`. Start options: `--no-ui`, `--no-browser`, `--port`,
  `--settings-path`, `--profile`, `--set`, `--accept-licenses`, `--help`; exit codes 0, 1 (unusable settings folder, bind
  failure), 2 (usage, identity, `--set` value). `log.level` writes framework and application `ILogger` lines into the log file
  with secrets masked; `app.exit` ends the application for agents and lists the open windows and running jobs
  (`1 window`, `1 running job will be stopped.`). An unhandled exception ends the process with one line on standard error and in
  the log file that names a plugin whose code is on the failing stack. The new `samples/Sample.Application` shows every
  registration; `ui.textSize` now takes 90 to 140 in steps of 10 everywhere, `--set` included, an unknown `--set` key names the
  closest key of either scope, `jobs.stopWait` `off` waits for every job, and the first start writes `active-profile.txt`.
- **REST for agents with a generated OpenAPI document.** `GET /api/openapi.json` (OpenAPI 3.1) lists one `POST
  /api/commands/<name>` per command with its parameter and result schemas; `GET /api/commands?search=&max=` and
  `GET /api/commands/{name}` find and describe commands. Every `/api/` answer is `no-store` without CORS headers, a wrong
  method answers 405 with `Allow`. `messages.list`, `jobs.list`, `commands.log`, `plugins.list`, and `license.read` answer one
  page (`entries`, `cursor`, `cut`) bounded by `agent.pageRows` and `agent.pageDataSize`, with tamper-proof cursors; a
  message flood never invalidates a message cursor. Every answer object with text from files, plugins, or other clients names
  those members in `untrusted`. A refused origin now reads `… is not allowed from origin rest: it can only be done in …`, and
  `commands.search` takes any `max` from 1 (REST bounds it by `agent.pageRows`).
- **MCP for agents and bounded agent traffic.** `<app> --mcp-stdio` serves MCP on standard input and output (protocol lines
  only; console writes of plugins go to standard error), and `/mcp` serves it over loopback HTTP (stateless). Both offer six
  fixed tools: `search_commands`, `describe_command`, `run_command`, `read_status`, `read_licenses`, `accept_licenses`; a
  failed command is a tool result with `isError` and the same error object as REST. Agent HTTP traffic is bounded by
  `agent.connections` with `agent.connectionWait` (503), `agent.requestSize` (413, also chunked), and `agent.requestTime`
  (408). `agents.list` and the status fields `agentClients` and `agentClientsUnlisted` show the connected agent clients
  (surface, stated name, times, requests), at most `agent.clientsListed` rows. New: `CoreBuilder.Composed`,
  `CoreComposition.Paging` (public `ReadPaging`), `CommandDescriptor.SupportsDryRun`. The license hash changes once because the
  inventory lists the MCP packages.
- **The executable as a command-line client.** `<app> run <command> --param name=value --json`, `<app> help [<command>]`,
  `<app> license show [--json]`, and `<app> license accept <hash>` attach to the running instance of the same settings folder
  (found through an attach record that holds no secret) or run standalone; `--attach` and `--standalone` force the mode. With the
  access token on, an attached call reads it from standard input with `--token-stdin`; no argument or environment variable takes
  it. Exit codes 0, 1, 2; only results on standard output. `docs/agents.md` describes every connection way, the tools, the error
  codes, and worked calls that are the bodies of tests. The window now opens on the application's start page, an outdated license
  hash is refused naming both hashes, and a command that needs the running application says so with the application's name.
- **One look from tokens, with a bundled font and icons.** The window paints its first frame in the profile's theme, text size,
  and language. Every color, length, and duration is a CSS custom property of `/_base/tokens.css` (dark and light); the base
  component sheet `/_base/base.css` sits in `@layer ni-base`, so an application's own rules always win. `builder.Shell.Style`
  overrides a token, adds a sheet, or replaces the base sheet. JetBrains Mono 2.304 and the Lucide 1.73.0 icons are bundled (listed
  as license assets of every application that ships the package; `NetworkInspector.Licensing.Build` now collects the assets of
  referenced projects too). `IconView`, `IconButton`, and one shared tooltip are new.
- **The shell.** Every window now has a page rail (from 744 px, collapsible to icons) with the one keyboard-operable app menu on
  top, a top row that the shown page owns, a page area that is the only scroll region, a status bar, and notices; below 744 px one
  app-menu button opens a drawer with the menu and the pages. The rail lists every page; the app menu holds the commands, each
  once: the application's own branches, one badged branch per plugin, Profiles (a radio per profile and Manage profiles), Help
  (the application's guides), and Exit. Applications add `AppMenuEntry` items under a
  branch of their own (`builder.Shell.AddMenuEntry`; Profiles, Help, and Exit are refused with a sentence naming the
  application's branch), guides (`AddGuide`), status items, and Welcome and About content; plugins add entries inside their own
  branch (`WebPluginBuilder.AddMenuEntry`), status items, and Welcome content; a throwing item is left out with one Error. A
  page shapes its own top row with `PageTopRow`, its declared tools (`Tool`, drawn by `ToolRow`), and `MenuBar` with
  `MenuBarItem`; Messages, Jobs, and the Dashboard keep their tools there. The status bar is one line of information that
  nothing in it reacts to: `builder.Shell.AddStatusItem(id, priority, read)` and `WebPluginBuilder.AddStatusItem` declare an
  item whose read returns a `StatusValue` (text, icon, `StatusState` dot, tooltip) and whose `StatusItem.Refresh()` any thread
  may call (each window reads at most ten times per second); the lowest priorities leave where the line is full, and a read
  that throws leaves its item out with one Error. The base items show activity (`idle`, `busy`), running jobs (`1 job`), connected
  agents (`1 agent`, the clients in the tooltip), the active profile, and the language (`EN`); `HideStatusItem` hides one. Theme,
  text size, and language change on the Settings page only. The license popup gates every window until acceptance, a loading screen names the plugins that
  still start, the window reconnects on its own and says when the application has ended, and a page that throws shows a card with
  `Try again`. Welcome (with the connected agent clients on its agent card), About (with a copy of the program information that holds no secret), and Licenses (grouped, every text
  readable before acceptance) are the first base pages. Deep links (`/counter?instance=2`) and `ui.navigate` move every window;
  `ui.pages` names each page's typed parameters. Texts follow the language at once (`ITexts<T>`, `ShellView`), German included;
  numbers and times have one display form (`DisplayFormat`). Plugin files are served under `/_plugins/<name>/` only after
  acceptance. A plugin without license inventory is listed as `not stated` with one Warning. Removing the open page from inside a
  command now returns every window to the start page (before, the return was refused as a call waiting for itself).
- **Popups.** Every window renders the one shared popup stack (only the top popup is operable, Escape cancels it, focus returns to
  the opener). An accepted answer runs the type's answer command afterwards with the answerer's origin. New: `builder.Popups`
  (`Add`, `AddOptionForm`), `WebPluginBuilder.AddPopup` and `AddOptionForm`, `PopupView<TParameters, TResult>`, the confirm popup,
  option forms built from setting declarations (`OptionFormType<TResult>`, same problem sentences as the Settings page), the file
  browser (open, save, folder; filter, typed path, multi-select), `SettingEditor`, and the command `files.list` (paged, refused
  above `ui.fileListEntries`). The agent file rule (`access.restrictAgentFiles`, `access.agentReadFolders`,
  `access.agentWriteFolders`) is now enforced and **open by default** (before, the switch was declared on but did nothing).
  Each popup belongs to a page (`OpenPopup.Page`, the `page` of `ui.popup.open`) and covers only that page's area, so the page
  rail, the app menu, and the status bar stay usable; a trail names the page's stack (`New counter › Discard changes?`). A widget
  popup (`OpenPopup.WidgetId`, the `widget` of `ui.popup.open`) covers one dashboard widget and leaves the others usable; a widget
  view opens one with `OpenPopupAsync`. Only the base opens the application-wide close question (`PopupService.TryAskToClose`).
  `ui.state` lists popup and widget ids as plain numbers (`"id":7`, `"widget":1`), the form `ui.popup.answer` takes; before, they
  were objects (`{"value":7}`).
- **Virtual list.** `VirtualList<TItem>` shows a `RowSource<TItem>` of up to 2^63 − 1 rows with its own scrolling (no element
  grows with the count; 10^10 rows scroll by wheel, touch, thumb, and keys), placeholders and `Could not read rows: …` with
  Retry on exactly the failing rows, growth that follows the end or keeps the shown rows, a replace that keeps the selected items,
  64-bit range selection, go-to by row number, copy of the selection, and the row menu (base Copy plus the owner's entries).
  `PasteButton` reads the clipboard only inside the person's click. `ui.copyRows` now refuses a larger copy with its hit
  sentence (before, its texts promised a cut copy); `ui.clipboardReadSize` and `ui.listReadsParallel` are enforced. The sample
  has a Lists page (10^10 synthetic rows, a growing list at up to 1,000,000 rows per second, a fault switch).
- **Entry list.** `EntryList<TItem>` shows things with a state on the virtual list: per entry a stripe in the color of its
  `EntryTone` with the state word, a main line, an optional muted second line, trailing facts, and its tools (`EntryView`), an
  expand button that shows the owner's `Expanded` part below the entry, and `EmptyText` for an empty list. Where the list is
  narrower than 36rem each entry becomes a card of at most three lines. The sample's Gallery shows 100,000 entries (also in a
  300 px column) whose tools run the new demo commands `sample.entry.restart` and `sample.entry.remove` on the target
  `entry:<number>`.
- **Details of a list entry in a panel at the bottom.** `DetailsPanel<TItem>` shows the selected entry's details in a panel below
  the list, closed until Enter, a double click on a row, the row menu entry Details, or the page's Details tool opens it; Escape
  or its close tool closes it and puts the focus back on the list. A divider changes the panel's share of the page height (drag,
  or ArrowUp and ArrowDown, 15 % to 85 %); the share is kept per page for every window in `ui-state.json` and set by the new
  command `ui.details.resize`. At every width the open panel takes half of the height at first and the list stays usable above it.
  `DetailsFields` lists each field as its name over its value and gives
  every long value a scroll area of its own and a Copy tool. Messages, Jobs, Commands, and Plugins show every field of the
  selected entry that way, each with a top-row tool Details (`data-tool=details`), and say `This entry no longer exists.` when
  the shown entry leaves the list. `BasePages` names the page ids `MessagesId`, `JobsId`, `CommandsId`, and `PluginsId`.
- **Pages that fill the window and anchored popovers.** A page root with the class `ni-page-fill` takes the height between the top
  row and the status bar (the base list pages and the dashboard use it), so a list or a tall widget scrolls inside itself instead
  of the page. A popover opens at its trigger (`data-popover-trigger`) and moves to stay inside the window.
- **License table.** The Licenses page shows per group (application, components, runtime, assets, plugins) a table of name,
  version, license, holder, link, and required by; narrow screens show cards with labelled fields.
- **Settings page and profiles.** The base page Settings edits every setting and limit: one tab per scope (instance tabs follow
  their instance), groups with edited counts, search, the shared editors, limit facts with the off switch, an Apply bar per tab,
  the token row (Show, Copy, Rotate), and profile management; the app menu switches profiles. The sample has counter instances
  with a `sample.counter.step` setting and the command `sample.instance.end`.
- **List columns and row heights.** `ListColumn<TItem>` adds a header, columns widened by drag or keys, a sort request the
  owner handles (`ListSortRequest`), and cards where the columns do not fit; `MeasuredRowHeights` gives rows of different heights.
  The sample shows four columns, a mixed-height list, a styled-rows variant, and a Ten lists page.
- **Messages, Jobs, Commands, and Plugins pages.** The base pages list messages (a repeat counts in place; details with the
  exception and its stack trace, copy, delete, and Clear all in two presses), jobs (progress, Stop, Remove, Clear ended), the command log live
  with secrets as `***`, and the plugins with the rows `plugins.list` answers (a plugin disabled by its faults turns `failed` in
  every window at once). The rail badges count unseen Errors and Warnings and pending and running jobs. A flood of messages costs at most ten refreshes per second. The busy pulse is the
  only animation and stops under reduced motion. `BaseApplicationBuilder.Time` and `DisplayTimeZone` set the clock and the
  zone of times on screen; `CoreBuilder.Time` is public.
- **Messages as entries.** Each message is one entry: its type as stripe and word, the text over its source, the instance badge,
  the count and `first · latest` (one time when both are equal), and the tools Copy and Delete. A hint line, Copy all (one
  tab-separated line per message, newest first), and Clear all head the list; Clear all arms on its first press and clears on
  the second, with Cancel beside it, and no longer opens a confirmation. Counts follow within one second while the page shows.
  A message that arrives again after its entry was deleted starts a new entry marked `new` (`messages.list` answers
  `returned`). The details add the instance and the exception's stack trace, shortened at `messages.textSize`
  (`messages.list` answers `stackTrace`); the log file keeps it whole. An empty list says what appears there.
- **Jobs as entries.** Each job is one entry: pending and running jobs first in the order they were created, then ended jobs
  newest first; its state as stripe and word, `kind · name`, the instance badge, its status text (a failed job shows its failure
  reason), a bar with its percent or, without a total, the pulse with `no total`, and the duration. Cancel and Remove sit on the
  entry with tooltips that say what they do and, when disabled, why (`The job has ended`, `The job is still running`); the
  selection-based Stop and Remove of the top row are gone. Clear ended arms on its first press and removes the ended jobs on the
  second, with Cancel beside it, and no longer opens a confirmation; running jobs stay. A hint line states the order, an empty
  list says what appears there, and the narrow bar narrows Jobs by text, state, and instance. The details show the description,
  owner, state, end reason, created, started, and ended times, count, rate, and the full failure reason. The sample's demo job
  `sample.job.count` reports `Counting {k} of {n}` as its status text.
- **Commands as entries.** Each call of the command log is one entry, newest first, in place of the column table: its origin as
  stripe and word (`ui`, `rest`, …, each origin group in its own colour), the command name, the target as its instance badge, the
  outcome as a coloured mark, the error code of a refused or failed call (`InvalidParameters`), and its time and duration. The
  entry folds out its parameters as indented JSON with a Copy tool that copies the stored text exactly; an entry whose parameters
  the log shortened says `shortened · 4 KiB of 10 KiB kept · The command ran with its full parameters.` A hint line names the
  order, `commands.logEntries`, `commands.logEntrySize`, and the current count, and the narrow bar narrows Commands by text,
  origin, outcome, and instance. The details keep following the selected call when new calls arrive on top.
- **Dashboard and widgets.** `builder.Widgets` registers widget types with views (`WidgetView<TState>`: `SetStateAsync`,
  `SetStatus`, `SetBlock`, header tools in `Tools`), the default layout, and the dashboard page; plugins use
  `AddWidget`. Each widget has a status line of a state (dot and word: idle, busy, live, …) and text parts with tooltips
  (`WidgetStatus`, `WidgetStatusPart`), one row with an ellipsis, information only: the view sets it with
  `SetStatus(WidgetStatus)`, the application by widget id with `WidgetStatuses.TrySet` (injectable, `builder.Widgets.Statuses`),
  agents with `widget.setStatus`, and `dashboard.read` reports `status`; an update repaints only the line in every window, never
  the body; a type declared with `hasStatusLine: false` has none. The sample's clock shows `live` and the time, its counter
  `idle · 5 counts`, and `sample.widget.count` sets a counter's line by id while it counts. The dashboard shows the longest prefix of columns that fits and one widget below
  744 px, with one widget chooser in its top row; header drag, move buttons, divider drag and arrow keys, add (with a creation popup), close, detach, return, and
  Reset are commands (`dashboard.*`, `widget.*`). A failing widget shows a failure panel with Retry, a failing header tool
  disappears, a blocked widget offers Close; the layout returns after a restart and keeps the columns of a missing plugin.
  `CoreComposition.Dashboard` reads the layout; `WidgetRegistry.TryGet` is public. The sample has counter and clock widgets and a
  Tools ▸ New counter entry. A frame keeps its title first (below 24 rem of header width the widget's own controls fold into a
  header menu), a bar marks where a dragged widget lands, a double click on a divider gives both neighbors the same width, and a
  palette colors the frame's top edge (`widget.setColor`, 1 to 10 or none; `dashboard.read` reports `color`; stored as the
  optional member `color` in `ui-state.json`, a stored color outside the palette restores as none with one Warning). The header's
  Close asks in a widget popup first unless the profile setting `widgets.confirmClose` is off.
- **Data palette and the color check.** Ten named, muted colors (blue, green, yellow, orange, red, purple, teal, gray, pink, olive)
  in both themes as the custom properties `--data-1` to `--data-10`, for marks, badges, series, and widgets; `PaletteColors.All`
  lists them for application code and `DataPalette.Count` in the core is their number. In the dark theme every palette color,
  state color, and the accent text keeps a channel spread of at most 128 and a contrast of 4.5:1 to 13:1 to the panel; an
  application checks its own colors with `PaletteColors.CheckMuted` (for example `#4da3ff: channel spread 178, at most 128
  allowed …`). The sample's Gallery shows the palette, and its Counter page draws a mark in `var(--data-3)`.
- **Instance names and colors.** Every instance carries a display name and a palette color (`InstanceFace`), and every target
  kind a UI name (`AddTargetKind(kind, uiName, owner)`). A name is 1 to 64 letters, digits, spaces, and `. _ - ( ) #`, no space at
  either end, unique within its kind; REST, MCP, the command line, and code (`TargetRegistry.TrySetName`) refuse a broken name
  with one sentence (`An instance name may hold letters, digits, spaces, and . _ - ( ) # only.`) and change nothing.
  `instances.list` answers kind, kind name, name, color, and color name (`DataPalette.NameOf`); `instances.rename` and
  `instances.setColor` change one, and `TargetRegistry.Changed` lets every window follow at once. `instances.list` is paged like
  `jobs.list` (`pageSize`, `cursor`; a cursor belongs to its `kind`). An instance added without a face is named by its instance
  text clipped to 64 characters, with ` (2)`, ` (3)`, … when that name is taken. The sample names counter 1 `Front door`
  (color 4) and counter 2 `Workshop` (color 7), and its Counter page shows the name.
- **Jobs and messages name their instance.** `JobRequest.Instance` (`kind:instance`; the jobs library checks only the form and
  still depends on nothing but the runtime and `NetworkInspector.Limits`) and the message overload
  `IMessageSink.Emit(type, source, text, instance)`; the same text of two instances is two message entries. `jobs.list` and
  `messages.list` answer `instance` and `instanceName` (null once the instance ended) and narrow with `instance`; a malformed
  filter answers `InvalidParameters`, and a cursor belongs to its filter. `jobs.list` takes `JobListParameters` instead of
  `PageParameters`. The sample's `sample.job.count` takes `counter`, and its job and message name `counter:{n}`.
- **Instance settings in the application's own manager.** `SettingsService.AddInstanceManager(scope, manager)` hands an
  instance scope's settings to a manager of the application: the Settings page, the pending values, Apply, and `settings.*` work on
  it as on a base-owned instance, the base never saves or disposes it, and the returned handle ends the hand-over. When the
  instance ends or the handle is disposed, the tab goes and its pending values are dropped with one Info. A manager lacking a
  declared setting is refused naming the key. The sample keeps counter 2 in an in-memory manager of its own (step 5), reads it
  with `sample.instance.step`, and gives one Info per apply.
- **Subject menus and actions in menu entries and tools.** An element declares the subject it stands for through
  `ContextMenuService.RegisterSubject` (the browser sends only the key the window made); its menu holds the owner's entries, the
  application's actions for the kind, then one submenu per plugin in load order. A disabled action shows its reason in the window
  language; a throwing check leaves the action out with one Error. `AppMenuEntry.Action` with `Subject` and `Tool.ForAction` take
  label, icon, tooltip, state, and command from the action; the start refuses an entry that names a missing action. The subject is
  the call's target when the command runs on its kind. A widget stands for a subject through `WidgetView.Subject`. The sample's
  Counter page lists its counters, a counter widget can stand for a counter, and `Reset counter 1` and that widget's Reset tool
  share the action `sample.counter.reset`; `sampleplugin.greet` runs on its counter as target. `ActionState` refuses a disabled
  state without a reason.
- **Messages rows stand for their message.** Each row of Messages declares `message:{id}`, so its menu shows the actions the
  application and plugins define for messages between `Delete` and `Details`.
- **Context menu parts.** A `ContextMenuEntry` takes a header line (`IsHeader`), a wrapping text block (`TextBlock`), an icon,
  a trailing detail, and a tooltip. Submenus open on hover, ArrowRight, and a click; from 744 px they fly out to the side and flip
  to the left (and move up) at the window edge, below 744 px they show inline, indented. The row menu of every list starts with
  `Row {n}` and `Copy ▸ Text` (detail `{n} ch`, the row text as tooltip). Cards of the virtual list and the entry list offer a
  More button (`Opens the same menu as a right click`). The Gallery's context menu shows its long value as a text block.
- **Actions per subject kind.** The base, the application (`builder.Actions.AddAction`, `AddSubjectKind`), and plugins
  (`AddAction`, `AddSubjectKind` on the plugin builder) define actions: id, label, icon, tooltip, the subject kind or none, the
  command they run with parameters built from the subject (`Subject`, for example `counter:1`), and a check answering
  `ActionState` (enabled, or disabled with a reason). The base declares the subject kinds `message`, `job`, `command`, `plugin`,
  and `widget`, and every target kind is one. The start refuses an undeclared kind (`Subject kind nosuch is not declared.`), a
  command that does not exist, and a second definition of an id or kind, naming both owners; a plugin that does so is `failed`
  and keeps none of its contributions. `actions.list` lists them for agents on every surface, paged and narrowed by `kind`
  (an undeclared kind answers `NotFound`). The sample defines `Reset to 0` for counters (disabled at 0 with `Already 0`);
  `sample.counter.reset` takes an optional `counter` that must exist. The sample plugin defines `Say hello to this counter`
  with its new command `sampleplugin.greet`. The base defines `base.jobs.clearEnded` (`Clear ended jobs`, no subject kind), disabled
  with `No job has ended` while none has. A disabled reason is a `LocalText`, so each window shows it in its language
  (`Bereits 0`). `ActionRegistry.ForSubject` and `Find` let the web package and applications read the actions of a subject.
- **Instance badge.** `InstanceBadge` shows an instance as its id in a pill of its palette color, the name beside it from 744 px
  (cut with an ellipsis), and the tooltip `Counter 1 · Front door`; it follows a rename in every window. The Settings tab of an
  instance scope and the target of a Commands page entry show it; the tab reads `1 Front door` and its tooltip names the
  instance on keyboard focus too.
- **Detached widgets.** Detach opens the widget in its own browser window that follows the shared appearance; the column shows a
  placeholder with the live status, Show window, and Return; closing the window returns the widget with its state.
- **Desktop windows.** The new package `NetworkInspector.BaseApp.Desktop` (Avalonia 12.1.6 with the system WebView,
  `Avalonia.Controls.WebView` 12.1.2) and `builder.UseDesktop()` let `--desktop` show the application in its own maximized window.
  Closing the main window asks the close question in the page (what closing affects, what would be lost, what is kept); Close
  ends through `app.exit`.
  A detached widget opens a desktop window of its own size, and closing it returns the widget. Links to other sites open in the
  default browser; browser keys and the browser context menu do nothing; copy and paste use the system clipboard. An `IExternalOpener`
  in `builder.Services` replaces the default handler of external links. Before the first window opens, the shell removes every
  `WEBVIEW2_*` variable and WebKit's inspector servers from its own process, so no variable set outside the application opens a
  debugging port into the window or redirects the engine. Without a
  usable WebView the run continues in the default browser with one Warning naming the runtime. With `--desktop`, `RunAsync`
  blocks the calling thread for the whole run (call it from `Main` before any `await`); `--desktop` without the package exits 2.
  On Windows the apphost needs an application manifest with a `supportedOS` list (the sample ships `app.manifest`).
- **Plugin folders of the application and rail groups.** `PluginKindRegistry.AddApplicationFolder` ships plugin folders with the
  application: they load by default, before `plugins.paths`, under the same rules, and their rows carry the origin `application`
  (`PluginRow.Origin`; the Plugins page shows Built in, Application, or Setting). A page may name a rail group
  (`PageDeclaration.Group`); the rail shows each group's heading once, and `ui.pages` answers each page's `group`.
- **Debugging guide and the sample's developer page.** `docs/guides/debugging.md` follows each fault kind (a failing page,
  widget, command, popup, or plugin) from the symptom to its cause with the commands an agent uses. The sample's developer page
  shows the UI state as `ui.state` returns it, the log file and level, the newest Errors with their exception, plugin faults, and
  the command log, replays the journal, and links the guide. The sample's Demo page and its Demo group (Lists, Ten lists, Gallery,
  Developer) let a person try every base feature without code.
- **Ctrl+Break stops the application** like Ctrl+C.
- **Guides, register, and quickstarts of the base.** `docs/guides/base-app.md` (every extension point, with the sample's code),
  `docs/guides/texts.md`, the plugin guide § 14 for plugins of an application on the base, and `docs/limits/base-app.md`, generated
  by `NetworkInspector.BaseApp.LimitRegisterTool` with the new `LimitRegister.Render` (an application renders its own register with it). Every
  base package README has a quickstart that runs as a test.
- **A deep link no longer rebuilds its page.** Typing right after opening `settings?tab=profile` kept the text; before, the page
  was built again when the shared page arrived in the core's normalized form. The profile fields keep typed text on every input.
- **A page's Error names its owner.** A page that fails to show is one Error from its owner (a plugin's UI name) with the text
  `Page {id} failed to show: {reason}`; before, the source was `page {id}` and the text did not name the failure.
- **A compact size scale chosen by the pointer, not the window width.** With a mouse a one-line list row and the list header are
  24 px, buttons, inputs, and menu entries 28 px; with touch rows are 36 px and every base control (inputs, tabs, menu entries,
  the main menu, group heads, row links) is at least 40 × 40 px. Body text is 12.5 px; only count badges are below
  11 px (10 px).
- **Every page is on the page rail; the app menu holds commands only** (breaking for UI tests and for code that read
  `BasePages.AppMenuIds`, which is gone). Welcome leads the rail; the base pages form a fixed lower block that ends with Plugins,
  Settings, and About (Licenses moves before Plugins, `Order` 35). The rail starts collapsed to icons with tooltips
  (`ui.menuCollapsed` is on by default; a count badge stays as a mark on the icon) and keeps the person's choice. The Application
  branch is gone: Profiles is a top-level branch (node keys `profiles/…`), Help holds only the guides and is left out without
  them, and `Profiles` is a reserved branch name for applications (`Application` is free again).
- **Every shortened text shows its full value as tooltip.** A list cell, a list header, a title, or any other text cut with an
  ellipsis now shows its full text on hover and on keyboard focus, without a mark on the element; before, only elements marked
  `data-tip-overflow` did. Every tooltip shows at most 600 characters and 12 lines and then ends with the note `… the text
  continues.` (German `… der Text geht weiter.`); line breaks show, a long word breaks, and the tooltip is never higher than half
  the window. A list row's copy stays whole. The sample's Gallery has a card with texts at and past the bound.
- **Tooltips computed when they show.** `TipSources.Register(text, owner)` gives an element (`data-tip-source`) a tooltip whose
  text a function computes at the moment of hovering, and `VirtualList.RowTooltip` gives list rows one, with one attribute on the
  list and none per row. A function that throws shows no tooltip and writes one Error naming the owner. A focused list shows the
  tooltip of its active row and follows it with the arrow keys. The sample's Gallery shows the counter's current value as
  tooltip, and its Lists page gives each synthetic row a tooltip.
- **Page and widget tools are declared icon buttons that fold by priority.** A page passes `PageTopRow.Tools` and a widget view
  overrides `WidgetView.Tools`, a list of `Tool` (id, label, icon, tooltip, run, priority, a state check answering `ToolState`:
  enabled, the reason while disabled, the pressed state of a toggle, and `destructive`); `ToolRow` draws them as icon buttons whose
  tooltip names the action, or the reason while disabled. When the row lacks room the tools of the lowest priority move into one
  More menu (`⋮`) that lists them with icon and name, highest first; nothing scrolls sideways. On a widget header below 24 rem the
  tools are the entries of the header menu. A tool without a label or tooltip is refused when it is built (`Tool follow needs a
  tooltip.`); a state check that throws leaves that tool out with one Error (`Tool {id} of {owner} failed: …`). Messages and Jobs
  show Clear all and Clear ended as icon tools now. The sample's Gallery declares six tools (two and More at 390 px), its Lists
  page a toggle that pauses and resumes adding rows to the growing list, and its counter widget Rename and Reset (disabled at 0 with
  `Already 0`).
- **App menu entries with parts.** An `AppMenuEntry` of the application or of a plugin may carry an `Icon`, a `Tooltip`, a check
  mark (`Checked`, shown as `menuitemcheckbox` with `aria-checked`), an enabled state (`State`, answering `MenuEntryState`: a disabled
  entry shows its reason as tooltip and runs nothing on click or Enter), and a `Group` (a separator between the groups of one
  branch). The parts are read each time the menu opens; a check that throws, or a disabled state without a reason, leaves that entry
  out with one Error (`App menu entry {path} failed: …`). The entries of a plugin that failed to start stay, disabled, with the
  plugin's disabled text as tooltip. The sample adds `Reset counter 1` (disabled at 0 with `Already 0`) and, in a second group,
  `Count on start` with an icon, a tooltip, and a check mark bound to the new setting `sample.countOnStart` (on, the sample adds one
  to the counter when it starts; `sample.countOnStart.toggle` switches it).
- **App menu entries added and removed while running.** The singleton `AppMenuEntries` (inject it) adds an application entry to
  every window's menu (`Add`), and the returned handle's `Dispose` removes it again; every window follows without a reload, and
  `Changed` is raised after each change. An entry whose owner is a plugin's unique name is refused (`Only the application adds app
  menu entries while running; plugins add theirs at commit.`). The sample's branch Sample ▸ Counters lists one entry per named
  counter, and the new command `sample.counter.remove` removes a named counter.
- **One menu node per app menu entry** (breaking for an application or plugin that relied on it). An entry whose path equals
  another's in any case, or that another entry's path would make a submenu (`Sample/More` next to `Sample/More/Deep`), is refused
  with a sentence that names both paths, at build, at a plugin's `AddMenuEntry`, and at a live `Add`; before, both rendered
  under one key.
- **App menus nest up to 8 submenu levels, and submenus carry parts** (an application path may now hold 2 to 10 segments, a
  plugin path 1 to 9; before, 2 to 4 and 1 to 3). A deeper path is refused when it is added with `The app menu path '{path}' is 9
  submenu levels deep; at most 8 are allowed below its branch.`: `ShellBuilder.AddMenuEntry` and `AppMenuEntries.Add` throw, and
  a plugin's too-deep entry is left out with one Error `Plugin {UiName}: …` in Messages while the plugin keeps its other entries.
  `ShellBuilder.AddMenuSubmenu` and a plugin builder's `AddMenuSubmenu` declare a submenu's label, `Icon`, and `Tooltip`
  (`AppMenuSubmenu`); a submenu still shows only while an entry lies under it, and a second declaration of one path is refused.
  `plugins.list` records a plugin's declaration as the kind `menusubmenu`. The sample gives Sample ▸ Counters an icon and the
  tooltip `One entry per counter`, and adds `Sample ▸ Demo ▸ Level 2 ▸ Level 3 ▸ Level 4 ▸ Deep entry`; its plugin adds
  `Plugin demo ▸ Plugin level 2 ▸ Plugin level 3 ▸ Plugin deep entry`.
- **The phone drawer unfolds the app menu one level at a time, and submenus fly out beside their parent.** The drawer opens with
  only the top level (Sample, Sample plugin, Profiles, Help, Exit) and every branch closed; a tap, a click, Enter, or ArrowRight
  opens a branch with its direct children only and closes the other open branch of its level, and each opening of the drawer
  starts closed again; before, the drawer showed the whole tree open. Each level is indented under its parent, and labels that do
  not fit are cut with their full text as tooltip. When the application removes the focused entry or branch, the focus moves to
  the nearest remaining branch above it. From 744 px a submenu stands beside its parent entry (before, below it inside the same
  list), on its left where the right side lacks room and scrolling where it is taller than the window. A submenu's `Icon` and
  `Tooltip` show in the menu and in the drawer.
- **Applications add their own icons, and an unknown icon name shows the neutral icon everywhere** (breaking for code that relied
  on a `Tool` refusing an icon outside the bundled set, or on a status item's unknown icon showing nothing). `ShellBuilder.AddIcon(name,
  svg)` adds an SVG icon that every icon place can name like a bundled one: rail pages, app menu entries and submenus, tools,
  status items, and context menus. It draws inline in the text colour of its place in both themes and needs no network. The name is
  lower-case letters, digits, and dashes in parts joined by dots, at most 64 characters (`sample.flask`); page and action icon
  names accept the dots as well. An icon that is not one plain SVG image is refused when it is added, with a sentence naming it
  and the reason, for example `The icon test.script holds a script element; an icon may hold drawing elements only.`,
  `… holds the event attribute onload.`, `… links an external reference https://example.com/x.svg.`, `… embeds a document
  (foreignObject).`, `… uses the colour #ff0000; icons draw in currentColor.`, or `The icon menu is taken: a base icon.`; only the
  allowed drawing elements and attributes reach a page. A name no one added shows the neutral icon (`file`) at every place:
  before, a `Tool` threw at its declaration, a context menu entry broke its menu, and a status item showed no icon (its Warning
  now ends `; the neutral icon is shown.`). An app menu entry of an action whose icon is unknown shows the neutral icon instead of
  none. The sample adds `sample.flask` and shows it on its Counter page, on New counter, on Sample ▸ Counters (before `hash`),
  and on the Gallery tool Count to 10 (before `list-checks`).
- **Agent answers write times as UTC with `Z`** (`2026-11-16T13:05:09Z`); before, an offset form such as `+00:00` was written.
  Reading accepts both forms.
- **Plugin licenses from the build.** The four built-in plugins and `Sample.Protocol` embed their license inventory through
  `NetworkInspector.Licensing.Build`; `ni plugins list` shows their license (`MIT`) and, in its JSON form, every shipped
  dependency with license, holder, and link.

### Removed

- **`BaseTexts.ShowText`** (breaking for a text set that overrides it). The licenses open in place with their text, so no
  `Show text` summary is left; remove the override.
- **`PluginInfo` and `PluginDependency`** (breaking). A plugin's identity is `[PluginEntry(name, uiName, description)]` on its
  entry type and its version is the assembly's informational version, which must be a semantic version; its licenses are the
  inventory `NetworkInspector.Licenses.json` that `NetworkInspector.Licensing.Build` embeds. Remove the `Info` property and
  rebuild the plugin with the build package; a plugin without an inventory is listed with license `not stated`.
- **The toolbar and the main menu of the shell preview** (breaking for code built on the unreleased base packages).
  `MainMenuEntry` is renamed `AppMenuEntry` (same members); an application path starts with its own branch (`Sample/New
  counter`, no longer `Tools/…`), and a plugin path lies inside the plugin's branch (`Say hello`). The roots File, View, and
  Tools, `ShellBuilder.AddToolbarItem`, `WebPluginBuilder.AddToolbarItem`, the toolbar row, the theme switch, and the profile menu
  are gone: page tools go into the page's `PageTopRow`, the theme into Settings, and profile switching into the app
  menu's Profiles branch.
- **`PageToolbar`** (breaking for code built on the unreleased base packages). A page declares its tools as `Tool`s in
  `PageTopRow.Tools` instead of placing controls in a `PageToolbar`; the More button's hook is `data-test="tools-more"` and each
  tool's is `data-tool="{id}"`.
- **`WidgetHeader` and `WidgetView.HeaderSectionName`** (breaking for code built on the unreleased base packages). A widget view
  declares its header actions as `Tool`s in `protected override IReadOnlyList<Tool> Tools` instead of placing controls in a
  `WidgetHeader`; a failing tool is left out with one Error, as a failing header control was.
- **Test aids from the public API of the base packages** (breaking for code built on the unreleased base packages).
  `MessageHub.Read()` is internal; an application reads the messages with `MessageHub.View()`. The list's probe output for UI
  tests (the `data-pending` attribute and the `ni-list-ack` event) is off in an application; only the base's own UI tests turn
  it on. The `data-test` and other attributes an application's browser tests may rely on are listed in the README of
  `NetworkInspector.BaseApp` (§ UI test hooks); class names are no contract.
- **`MasterDetail<TItem>`, the details popup `base.details`, `BasePopups.Details`, and `DetailsParameters`** (breaking for code
  built on the unreleased base packages). A page shows the details of its selected entry with `DetailsPanel<TItem>` and
  `DetailsFields` instead; an agent no longer opens a details popup with `ui.popup.open`.
- **`BaseTexts.ClearMessagesTitle`, `BaseTexts.ClearMessagesStatement`, and `BaseTexts.Clear`** (breaking for code built on
  the unreleased base packages). Clear all on Messages arms on its first press and clears on the second, so no confirmation uses these texts; an
  application that overrode them removes the overrides. Its tooltips are `ClearMessagesIdle` and `ClearMessagesArmed`.
- **`BaseTexts.Stop` and `BaseTexts.SelectRowFirst`** (breaking for code built on the unreleased base packages): Jobs cancels and
  removes on each entry, so no tool acts on a selection any more; an application that overrode them removes the overrides.
- **`BaseTexts.ClearEndedTitle` and `BaseTexts.ClearEndedStatement`** (breaking for code built on the unreleased base packages).
  Clear ended on Jobs arms on its first press and removes on the second, so no confirmation uses these texts; an application that
  overrode them removes the overrides. Its tooltips are `ClearEndedIdle` and `ClearEndedArmed`. `BaseTexts.NoEndedJobs` now reads
  `No ended jobs` (German `Keine beendeten Aufträge`), also as the reason of the base action `base.jobs.clearEnded`.
- **`BaseTexts.RestartNeeded` and `BaseTexts.ResetNeeded`** (breaking for code built on the unreleased base packages). The
  Settings page shows what an Apply left waiting as window notices with `TakeEffectAfterRestart`, `TakeEffectAfterReset`,
  `TakeEffectAtNextReset`, and `ResetInstance`; an application that overrode the old texts overrides the new ones.

### Core: limits, reassembly, dispatch, and lazy containers

- **A cached source has a payload budget.** The new limit `frames.maxCachedPayload` (`CoreLimits.MaxCachedPayload`,
  `CoreLimitSet.MaxCachedPayload`, live through `FrameInterfaceRegistry.CachedPayloadLimit`; 4 GiB per cached source, 1 B to
  1 PiB, or `off`) ends the capture of a source at the first frame over the budget; the frames accepted before stay readable.
  Before, a cached source grew without bound. Sessions and `CachedFrameSource` enforce it (see the sources section).
- **`packet.maxProtocolDepth` is public and refuses with a parse error.** `CoreLimits.MaxProtocolDepth` and
  `CoreLimitSet.MaxProtocolDepth` (range 4 to 256): the refused protocol call records a `ParseError` of kind `stack` with the
  limit's hit sentence. The bound also covers the cached delegates of `ResolveParseDelegate` and `DispatchCacheHelper`.
- **A stored limit value the stack refuses is a build diagnostic.** `StackBuilder` reports it as the new
  `BuildSettingWarning(Key, Reason, Detail)` in the build diagnostics; before, the refusal was silent.
  `CoreLimitPolicy.ChangeHint(LimitDefinition)` returns the sentence that names where to change a limit.
- **`valuecache.maxRows` is no longer sticky.** A value cache refuses rows only while it is at the limit: raise the setting and
  recording continues; the gap stays and `RecordingLimitMessage` keeps the first hit. Before, recording stopped for good.
- **Stream reassembly takes protocol and wire bounds.** `StreamReassemblyConfig` gains `ProtocolPduLimit` and
  `ProtocolBufferLimit` (`Limit?`, read once per direction), `BufferHeadroomAboveProtocolPdu`, `WirePduMaximum`,
  `PduLimitDefinition`, `BufferLimitDefinition`, and the read-only `PduLimitedByWireFormat`. `RegisterStreamReassemblyConfig`
  no longer refuses a buffer below the PDU size when a protocol or wire bound is set, and an explicitly set global
  `reassembly.maxStream*` value caps a protocol's own value. `PduBoundaryResult.AwaitingLength(int)` and `MinimumLength` let a
  detector say how many bytes it needs (`IsIncomplete` is true for it; `LengthPrefixDetector` returns it; a negative length
  throws `ArgumentOutOfRangeException`). `IResyncHeuristic.WithMaximumPdu(int)` (a default interface method, called once per
  direction) hands a heuristic the PDU bound.
- **Fragment reassembly names its limit hits.** `FragmentOutcome.FirstEvictedKey`, `FragmentOutcome.DescribeLimitHit(in
  FragmentReassemblyOptions)` (a hit sentence naming the `reassembly.*` key), and `FragmentReassembler.Options` are new. A
  refused fragment, or a datagram that cannot fit alone, no longer evicts other datagrams: eviction runs only after validation
  and counts only the net growth. With `FragmentOverlapPolicy.DiscardDatagram` a same-offset replacement whose new tail overlaps
  the next fragment now discards the datagram (`Overlap`); before, the larger duplicate won.
- **A direct protocol call starts with an empty dispatch** (breaking for protocols that read `ParseContext.Dispatch` after
  `CallProtocol` or a heuristic call). The callee sees `TableId` and `CallerProtocolId` as `Invalid`; before, the previous
  table match leaked into it. `SelfProtocolId` is `Invalid` when there is no stack.
- **Protocols can ask what anyone consumes.** `MutField.HasFieldConsumers`, `MutField.WantsFieldContents(FieldId)`, and
  `MutField.CallCachedProtocolU64(protocolId, tableId, key, data, in context)` (a dispatch through the per-stack cache) are
  public; `ParseResult.TryGetError` is public. When nothing consumes fields, `PacketProtocol` no longer adds `packet`,
  `packet.id`, `packet.timestamp`, `packet.frameSourceId`, and `packet.unparsedData`, and adds `packet.info` only when something
  wants it.
- **A protocol can keep its lazy containers closed for extraction.** `IStackBuilder.DeclareProtocolLocalLazyContainer(FieldId)`
  (a default method; before `Build`; an unknown id throws `ArgumentOutOfRangeException`) and `FieldInfo.HasProtocolLocalLazyOutput`.
  `FieldWatch.ForExtraction` now opens every undeclared lazy container, and every container when `packet.error` is requested;
  a declared container of another protocol stays closed. Before, only the containers of the owning protocols opened, so a field
  that an extension protocol added below them was missed.

  ```csharp
  builder.DeclareProtocolLocalLazyContainer(myDetailsContainerId);
  ```

- **The value cache reads bytes and says when recording is incomplete.** `IReadOnlyValueCache.TryGetBytes(fieldId, row, out
  ReadOnlyMemory<byte>)`, `IsRecordingIncomplete`, and `RecordingLimitMessage` (default methods; implemented by
  `ReadOnlyValueCache` and `ValueCache`). `IsMaterializationIncomplete` no longer reflects a pass cap (there is none); it is
  set only when a pull from inside a populator meets a container that is still being filled. A payload-only cache no longer
  runs custom-text or representation formatters, and with one display column selected the other formatter does not run.
- **The packet index knows complete entries.** `PacketIndex.HasCompleteEntry(uint)` is new and an aborted parse is marked rolled
  back. `PresenceQuery` and `IPacketIndexReader` document their results as index-group candidates, not exact per-field
  presence.
- **`LazyString` may run a formatter more than once.** Readers that arrive at the same time can each run it; the doc promised
  at most once. A formatter must tolerate concurrent calls (the Core README says so).
- **Smaller changes.** `default(Xoroshiro128PlusPlus)` behaves like seed 0 for `NextU64` and `FillBytes`; before, the all-zero
  state returned zeros for ever. `NameValidation.IsValidInterfaceName` is public, and a null interface name throws
  `ArgumentNullException`. `FrameSourceInfo` no longer confuses a stop callback that was registered again. `Field.FieldInfo`
  returns null for a stale or default field. `IFrameSource.Start` documents `InvalidOperationException` (already started) and
  `ObjectDisposedException`. A protocol's `OnShutdown` that disposes the `Stack` is deferred until the shutdown ends; before,
  later `OnShutdown` callbacks saw a disposed settings manager.

### Protocols: stream limits, SOME/IP endpoints, and more decoders

- **Stream limits per protocol, named in the hit.** New limits `http.maxStreamPduSize` (16 MiB), `http.maxStreamBufferSize`
  (16 MiB), `tls.maxStreamPduSize` (2 MiB), `tls.maxStreamBufferSize` (4 MiB), `http2.maxStreamBufferSize` (16 MiB + 9 bytes),
  and `http2.maxPendingHeaderBlock` (256 KiB, 1 KiB to 64 MiB; before a constant). The new field `http2.header_block.limit`
  marks a dropped HPACK block, after which the decoder resynchronizes on a table-size update. `tcp.error.reassembly_limit` now
  carries the hit sentence of the limit that applied (stream index, direction, key) instead of one fixed sentence listing three
  keys.
- **SOME/IP learns endpoints precisely and pairs only within a flow.** The new limit `someip.maxLearnedEndpoints` (65,536) and
  the field `someip.sd.learned_endpoint_limit`. Port learning matches family, address, port, capture interface, and innermost
  VLAN (before: the port only) and learns multicast event endpoints from subscribe and acknowledge. Response timing and TP keys
  include the flow (addresses, ports, carrier, VLAN), so a request and a response on unrelated flows no longer pair. All 12
  SOME/IP limits accept `off`. A TCP message above `tcp_max_message_size` is refused at its header packet (before, it was
  dropped when the buffer overflowed). The SD label `(unicast)` or `(multicast)` comes from the IP destination (before: the
  unicast flag) and is absent when the destination is unknown. New field `someip_sd.option.discardable`;
  `someip_sd.option.reserved` holds only the low 7 bits (check saved filters); `someip_sd.error.subscribe_after_stop` is no
  longer emitted (the field stays for saved filters); `config_malformed` needs a flags byte and a final zero-length item. E2E
  is not verified on a message the capture cut, and a TP segment cut by the capture shows its bytes and leaves the transfer open.
- **CAN shows the raw DLC.** The new field `can.dlc` (classic CAN) carries the raw data length code, 9 to 15 included;
  `can.len` keeps its value and is now displayed as `Length`. An RTR frame has no `can.data` and needs no payload bytes.
- **Signal messages declare a value type.** The JSON configuration takes `value_type` (`unsigned`, `signed`, or `float`; a float
  is 32 or 64 bits and has no `value_names`) and `significant_digits` (1 to 17); `SignalFieldConfig.ValueType` and
  `SignificantDigits` are public. Signed `value_names` keys such as `"-1"` are allowed. A typed signal prints with automatic
  precision; an untyped one keeps two decimals. A signal entry (other keys left out):

  ```json
  { "name": "temperature", "start_bit": 8, "bit_length": 32, "value_type": "float", "significant_digits": 4 }
  ```

- **Raw IP captures decode.** Link types Raw (101, dispatched by the IP version nibble), IPv4 (228), and IPv6 (229); before,
  nothing was registered for them.
- **IPv6 jumbograms and limit fields.** RFC 2675 jumbograms are dispatched, and UDP with length 0 uses the jumbo length. The
  fields `ip.reassembly.limit` and `ipv6.reassembly.limit` mark a reassembly limit hit.
- **ICMPv6** walks the extension headers of the quoted packet to find its ports and adds `icmpv6.orig_ipv6.echo_identifier` and
  `icmpv6.orig_ipv6.echo_sequence`.
- **DHCPv6 relays.** Relay-Forw and Relay-Reply decode with `dhcpv6.hopcount`, `dhcpv6.linkaddr`, `dhcpv6.peeraddr`, the
  nested `OPTION_RELAY_MSG` (option 9, at most 32 levels), and `dhcpv6.relay.error`.
- **FlexRay** symbol records (2 bytes) decode with `flexray.symbol_length`.
- **HTTP/2** decodes PUSH_PROMISE headers with `http2.push_promise.promised_stream_id`, frames an unknown frame type instead of
  refusing it, and detects a connection preface split across TCP segments. On TCP port 8443 TLS record bytes go to TLS and
  anything else to HTTP/2 cleartext.
- **TLS and DTLS.** After ChangeCipherSpec, or after a ServerHello that selects TLS 1.3, records are no longer parsed as
  cleartext handshake messages. DTLS decodes every handshake message of a record, not only the first.
- **WebSocket is stateful.** TCP frames the upgraded stream, a `101` upgrade applies to both directions, fragmented messages are
  joined, and permessage-deflate follows `Sec-WebSocket-Extensions` with a 32 KiB context-takeover history. Before, every frame
  was inflated alone and continuation frames were misread.
- **HTTP/1** accepts any RFC token as a method (WebDAV and others), and `Connection: upgrade` must be a whole token.

### Capture sources: every reader bound by named limits

- **Limits you can list and set.** `SourcesLimits.Asc`, `SourcesLimits.Pcapng`, and `SourcesLimits.Blf` list the reader limits
  (each also a static property of its source); every key accepts `off`, and `ni settings describe --limits` lists them.

  | Reader | Limits (default) |
  | --- | --- |
  | ASC | `asc.maxPreloadSize` (256 MiB), `asc.maxLineLength` (64 KiB), `asc.maxEthernetRecordSize` (32 KiB) |
  | PCAPNG, PCAP | `pcapng.maxPreloadSize`, `pcapng.maxBlockSize` (134,348,832 B), `pcap.maxRecordSize` (134,348,832 B), `pcap.maxRecordSizeWithoutSnapLength` (262,144 B), `pcapng.maxInterfaces` (1,048,576), `pcapng.maxReportedSkips` (100,000) |
  | BLF | `blf.maxPreloadSize`, `blf.maxContainerSize` (128 MiB), `blf.containerCacheSize` (32 MiB), `blf.maxParallelDecompressions` (8), `blf.maxChannelNameLength` (256), `blf.maxReportedSkips` (100,000) |

- **Typed options.** `AscSourceOptions`, `PcapngSourceOptions`, and `BlfSourceOptions` take each limit as a `LimitValue`
  (checked in `init`; out of range throws `ArgumentOutOfRangeException` with the refusal text) and `LiveLimits`
  (`Func<LimitDefinition, Limit?>`) for live values. The old members (`PreloadBudget`, `CacheBudget`,
  `MaxUncompressedContainerSize` with 0 for off, `MaxDecompressionConcurrency`, `DefaultMaxUncompressedContainerSize`,
  `AscSourceOptions.DefaultPreloadBudget`) stay and map onto the typed ones, and so do the request options
  `preloadBudgetBytes`, `cacheBudgetBytes`, `maxContainerBytes`, and `maxDecompressionConcurrency`; an explicit old option wins.
  The built-in file sources plugin registers all of them as profile settings and typed source options.

  ```csharp
  var options = new BlfSourceOptions
  {
      MaxContainerSize = LimitValue.Of(128L << 20),
      MaxParallelDecompressions = LimitValue.Of(2),
  };
  ```

- **Defaults that changed.** The preload threshold is 256 MiB on 32-bit processes too (before 64 MiB), and BLF decompresses at
  most 8 containers at once (before `Environment.ProcessorCount`).
- **PCAPNG and PCAP skip what is too large and keep reading.** A block above `pcapng.maxBlockSize` is skipped with the hit
  sentence while its trailing length matches; before, it ended the scan (`exceeds the 128 MiB safety cap`). A first section
  header above the limit opens the section without its options and reports the hit at the first `NextFrame`; before, it threw
  `PcapException` (`not a valid PCAPNG file`). A legacy record above a limit is stepped over (`FrameReadErrorKind.Other`); a
  record larger than the declared snap length is `MalformedHeader`; too many interfaces stop the read with the hit sentence; an
  unsupported `if_tsresol` is reported once per interface (before: once per packet) and its packets are only counted; after
  `maxReportedSkips` one summary event follows and later problems are only counted; a cut record header or record is
  `TruncatedStream`. Strict mode stops after any report.
- **BLF.** A container above `blf.maxContainerSize` is skipped (tolerant) or stops the read (strict); before, it always threw
  `BlfDecompressionLimitExceededException`, which now happens only when the old `MaxUncompressedContainerSize` is set and no
  live limit is bound, with the hit sentence as its text. A channel name that is too long, blank, or holds control characters
  keeps the default name (`CAN 1`) with one report; before, control characters made the interface registry throw. A cut file
  header or object is `TruncatedStream` or `CorruptedBlock`.
- **ASC.** `asc.maxLineLength` applies to every line in all three readers, with a report; before, only a line across a 4 MiB
  chunk boundary was bounded, and it was dropped silently. An Ethernet packet above `asc.maxEthernetRecordSize` is skipped with
  a report; before, it was cut at a hidden 16 KiB. A file with no data line is `MalformedHeader`, and a line with an unusable
  timestamp is reported. CAN and FlexRay channels must be 1 to 65,535 and Ethernet channels at most 255, written in full. A CAN
  data length above 64 or a LIN DLC above 8 is refused (before clamped), and a CAN line with fewer data bytes than its DLC is
  refused (before zero-padded): a file that relied on either now reports those lines. A full interface registry no longer
  throws at `Start`.
- **`CachedFrameSource` enforces `frames.maxCachedPayload`** (breaking for callers that expect an unbounded cache). The first
  frame over the budget makes `NextFrame` throw `InvalidOperationException` with the hit sentence, later `Start` calls rethrow
  it, and `IsRunning` turns false. An `OutOfMemoryException` is rethrown; before, it only stopped caching. `EstimatedPayloadBytes`
  costs O(1); the statistics come from the inner `IFrameSourceStatistics`, and without one `ReadFrameCount` counts the returned
  frames (before 0). A second `Start` throws.
- **`RandomFrameSource`.** A second `Start` throws `InvalidOperationException`; `RandomSourceOptions` refuses an undefined `Mode`
  and a null `TcpStreamOptions`.

### Filter: limits as settings, and failures that stop a filter

- **Four filter limits are profile settings** (`FilterLimits`): `filter.maxExpressionLength` (65,536 UTF-16 code units, new),
  `filter.nesting` (64), `filter.terms` (1,024), and `filter.regexTimeout` (1,000 ms); each accepts `off`. Before, nesting,
  terms, and the regex timeout were fixed. `FilterLimits.Register(SettingsManager)` returns load warnings; `ni` registers them
  per profile. An explicit `FilterCompileOptions.RegexTimeout` still wins, and the stack-free `TryParse` uses the defaults.

  ```sh
  ni settings set filter.terms 512
  ni export capture.pcapng -o out.csv --set filter.nesting=128
  ```

- **An oversized expression is refused everywhere.** `Compile`, `TryParse`, and `GetCompletions` refuse it with `InvalidValue`,
  spanning from the limit to the end (white space counts). The new `FilterCompletions.Error` (`FilterError?`) is set when
  completion is refused; the items and the prefix are then empty and the range is zero-width at the caret.
- **Limit errors use the standard hit sentence**, for example `… more than 1024 terms (term 1025). Use a set for long value
  lists` followed by the limit text. An error span may have length 0, and the unknown-name error of a scope points at the name
  instead of `$`.
- **A filter that cannot decide now fails instead of not matching** (breaking in behavior). A string field whose deferred
  formatter failed is a runtime error that poisons the filter (before, a silent non-match); `TryIsMatch` with a packet of
  another stack returns `Packet belongs to another stack…`; `FilterObserver.EndPacket(complete: false)` fails with
  `Incomplete field observation.`, and `IsMatch` is `TryReadMatch && matched`. So `ni export` and `ni convert` with `--filter`
  stop with `Error: filter evaluation failed: …` where they kept or dropped the packet silently.
- **Colon literals match mixed-type aliases.** `eth.addr == 00:11:22:33:44:55` also matches the MAC-as-bytes reading of an
  alias, and an 8-group colon literal the bytes-as-IPv6 reading.
- **The lexer accepts `_` only between digits** (`0x_FF` and a trailing `_` end the number). `default(FilterResult<T>).Error`
  returns `Filter result was not initialized.` instead of null.

### Exporters: batch limits as settings, and a replace that keeps the old database

- **Batch and nesting limits are live profile settings** (`ExporterLimits`): `export.maxBatchPackets` (50,000),
  `export.maxBatchSize` (16 MiB), and `export.maxNestingDepth` (16, PBF Standard; before fixed), each read at every flush and
  accepting `off`. The PBF, Parquet, and DuckDB builders gain `WithLimits(ExporterLimits)`; the format options
  `maxBatchPackets`, `maxBatchSize`, and PBF `maxNestingDepth` are new, and an explicit `batchPackets` or `batchBytes` still
  wins. The batch byte estimate counts superseded bytes and the topology too. Example: `--set export.maxBatchPackets=10000`.
- **No exporter recurses into the tree.** PBF, CSV hierarchy, JSON, Text, and the columnar formats walk the field tree with an
  explicit stack, so a deep tree cannot overflow the thread stack; the PBF nesting warning ends with `Change the
  maxNestingDepth export setting.`
- **DuckDB replaces a database only when the new one is complete** (breaking for scripts that relied on the old WAL being
  deleted). The export writes a sibling `.export-{guid}.duckdb` and moves it over the destination after the checkpoint; a fatal
  error or a cancel keeps the old database. An existing `<destination>.wal` throws `IOException` (`The destination database has
  a write-ahead log. Close and checkpoint it before replacing it.`); before, the old file and its WAL were deleted up front. The
  fields catalog lists every selected field, and a container field has `TableName` null.
- **JSON stops on a write failure.** A failed stream write or flush ends the export with `IoError` in both tolerance modes;
  before, it skipped the packet. The skip message reads `could not be serialized`.
- **Error positions and progress.** `ExportError.ItemIndex` is the input index (skipped packets counted) in every exporter;
  before, the accepted count. `EstimatedOutputBytes` counts only committed bytes, never decreases, and keeps its final value
  after finish (BLF, PBF, JSON, PCAPNG, CSV, Text), which moves the points where `--split-size` splits.
- **Fixes.** BLF, ASC, and PCAPNG key interfaces by registry and interface id, so two registries no longer share a channel or an
  interface block; the ASC time anchor is cut to whole milliseconds; the BLF timestamp delta no longer overflows; the CSV and
  compact "previous value" store copies byte values instead of aliasing packet memory. Closing a Parquet entry that fails
  raises `AggregateException` (`Closing Parquet dataset entries failed.`), and a dataset entry that is a link or reparse point
  is refused with `IOException` (`Linked dataset entry … cannot be used`).
- **Faster flat layouts.** The per-field lookup of the flat CSV and JSON layouts is no longer a scan of all entries, and byte
  slices in filters are no longer copied.

### Command line (`ni`)

- **Every output is staged and published when finished.** Each split is written into `.ni-stage-{guid}` next to its target and
  moved in only when complete; a split whose listener stopped is discarded. Before, `--overwrite` moved the old output aside and
  settled it after the run. `ni convert` writes directory (dataset) formats, and cancellation is checked more often.
- **`ni profile` refuses options it does not take** (breaking for scripts). `--profile`, `--set`, and other unknown options end
  with a usage error (exit code 2), and `--copy-from` is accepted only by `create`; before, they were ignored.

  ```sh
  ni profile list --set x=1      # now: usage error, exit code 2
  ni profile create work --copy-from default
  ```

- **`ni.log` is shared safely between processes.** Every writer takes a named mutex per path and opens the file for each line,
  and rotation is coordinated across processes, so two writes in the same instant no longer lose a line. A writer that waits
  more than 5 s fails the write with `Timed out waiting for another log writer.`
- **Filter, source, and export limits** are registered per profile and settable with `ni settings set` or `--set` (see the
  filter, sources, and exporters sections).

### Sessions

- **`SubscriptionStatus.Failed`** is new (breaking for exhaustive switches): a listener whose worker failed ends in it, and its
  job records the exception. The first terminal transition wins.
- **Lifecycle rules.** `OnAllSourcesCompleted` fires at most once per generation and never while restarting. `TryUnsubscribe`
  refuses a call from the job's own callback (`InvalidPhase`), a second request (`JobTerminal`), and any call after shutdown
  started. `TryRestart` throws `ArgumentException` when the factory returns a stack already installed in the session, and a
  restart during shutdown is refused. A graceful shutdown drains in-flight source reads, and late errors of the stack disposal
  appear in `ShutdownErrors`.
- **Session exports and value caches.** `SessionExport` refuses a blank `uiName` (`JobUiNameEmpty`), and a setup failure
  followed by a cleanup failure throws `AggregateException`. A `ValueCacheRequest` is copied at registration, so later edits are
  ignored; a null list or entry gives `SessionException` `ValueCacheInvalidRequest`. Range windows near `int.MaxValue` no longer
  overflow. Cached sources honor `frames.maxCachedPayload`.

### FrameBuilder: signal encodings and checked layouts

- **Signals encode signed and float values.** `SignalValueEncoding` (`Unsigned`, `Signed`, `Float`) and `SignalSpec.ValueEncoding`:
  `Signed` writes two's complement, `Float` the IEEE 754 bits (32 or 64 bits). An unsigned value above 2^63 now encodes
  correctly (before, it went through a `long`), and rounding is half away from zero.

  ```csharp
  new SignalSpec("temperature", "Temperature", StartBit: 8, BitLength: 32, SignalEndian.Little, Factor: 1, Offset: 0, "°C")
  {
      ValueEncoding = SignalValueEncoding.Float,
  }
  ```

- **A layout is checked when it is built** (breaking for invalid layouts). `SignalMessageLayout.Signals` and `MuxGroups` throw
  `ArgumentException` for a negative start bit, a width outside 1 to 64, an unknown byte order or encoding, or a float that is
  not 32 or 64 bits; the `SignalMessageLayer` constructor throws when a signal, the multiplexer selector, or a mux group does not
  fit in `ByteLength`. Before, bits outside the buffer were dropped silently.
- **`SignalMessageLayer` takes a snapshot.** The constructor encodes at once and keeps its own bytes, so the value set can be
  reused or changed afterwards and the layer written from several threads; `FromRawBytes` copies its input. A signal with
  factor 0 accepts only its `Offset` (encoded as raw 0) and throws `InvalidOperationException` for any other value; before,
  factor 0 counted as 1.
- **`SomeIpTpLayer`** throws `ArgumentOutOfRangeException` for `tpOffsetIn16Bytes > 0x0FFF_FFFF`; before, the upper bits were
  lost.

### Plugin loader and registry API

These are breaking for hosts that drive `NetworkInspector.Plugins.Loader` directly; plugins see them only through the
contract changes described above.

- **`PluginLoaderOptions`** is `(ScanCacheFile, ApplicationName, HostVersion, Kinds, BuiltInPlugins, Limits, Texts)`: the
  application name has 1 to 200 characters, `HostVersion` is a `SemanticVersion`, `Kinds` lists the `PluginKind`s, and
  `BuiltInPlugins` lists entry types (the loader creates one instance of each per load) instead of `IPlugin` instances.
  `PluginLoaderLimits(MetadataSize, CallTimeout)` and `PluginLimitTexts` (with `WithChangeHint(Func<LimitDefinition, string>)`)
  are new.
- **`PluginRecord`** is `(Identity, State, Reason, LoadTime, Contributions, Licenses, Instance)` with the new
  `PluginIdentity(Name, UiName, Description, Version, RequiresHost, Kinds, Path, EntryType, BuiltIn)`; `PluginState` (`Waiting`,
  `Starting`, `Loaded`, `Failed`, `Skipped`) replaces `PluginLoadState`. The scan returns `PluginScan` with
  `ScannedPlugin(Identity?, Path, State, Reason, Licenses)`, `Admitted`, and `AdmittedLicenses()`.
- **`ContributionKind`** is a `readonly record struct ContributionKind(string Name)` instead of an enum of 16 tier values;
  `ContributionEntry` gains a leading `Kind`, and `ContributionRecorder.IsConfiguring` is new.
- **`PluginLifecycle.StartAsync` and `StopAsync`** take a `PluginLimitTexts` and accept `Timeout.InfiniteTimeSpan` (limit off).
  `PluginLimits` (`Group`, `MetadataSize`, `CallTimeout`, `StartTimeout`, `StopTimeout`, `AbandonedCalls`, `All`,
  `Register(SettingsManager)`, `TimeoutOf(Limit)`) replaces `PluginTimeoutSettings`.
- **The loader package references `NetworkInspector.Plugins.Abstractions` and `NetworkInspector.Licensing`** instead of
  `NetworkInspector.Plugins`, so it no longer brings Core along; code that relied on that transitive reference must reference
  Core itself.
- **`PluginRegistry`** no longer implements `IPluginBuilderFactory`: its kind comes from `NetworkInspectorPlugins.Kind(registry)`,
  `Create(PluginRecordDraft, …)` and `TierSteps` are gone, and the staging builder's `Commit` and `Discard` are public and throw
  `InvalidOperationException` during `Configure`. `TargetReplacement.Restore()` puts the moved-aside output back after a failed
  publication. A stored limit seeds a request option as inherited (`Setting.TryInheritLimitOption`), so an option text
  overrides it even when it equals the stored value.
- **`NetworkInspectorBuiltIns.CreateAll()` is replaced by `NetworkInspectorBuiltIns.Types`** (`IReadOnlyList<Type>`).

### Settings and limits libraries

- **Inherited and migrated limits.** `SettingsRegistrar.RegisterInheritedLimit(definition, activation)` stores an explicitly
  applied value, even one equal to the default, and lets it override consumers; a reset restores inheritance.
  `RegisterMigratedUnsignedLimit` still accepts an old unsigned 64-bit value, and `RegisterI64Alias` lets an explicit default
  override the profile. Core's `StackBuilder`, SOME/IP, and the BLF and file sources use them.
- **"Set to default" is a change.** `Setting.FromLimitOption` keeps an explicitly set default, so `IsDirty`, `Apply`, and `Save`
  treat it as a change and sparse files keep it. New members: `Setting.TryInheritLimitOption`,
  `ReadOnlySettingView.HasExplicitValue` and `GetLimitOverride()`, `SettingsManager.WasKeyLoaded(group, name)`, and
  `SettingsManager.GroupJsonMaxDepth`.
- **`SettingsManager.Save` never replaces what it did not read.** It throws `InvalidOperationException` while a `Load` runs.
  After a load that stopped at `settings.maxGroupFiles`, a full save refuses to replace a group file it did not read
  (`JsonException`: `Cannot replace '<file>': the last load did not read this group…`). An oversized or unreadable ownership
  manifest aborts the save (before, it counted as empty), and the manifest is written atomically.
- **Profiles are safe across processes.** `SettingsProfiles` holds the lock file `.profiles.lock` in the profiles folder while it
  creates, renames, or deletes a profile; new refusals read `Profile 'x' cannot be created: <lock error>` (also renamed,
  deleted) and `Profile 'x' does not exist.` when the folder is missing.
- **Limits.** `LimitDefinition.FromLegacyKey(key, unit, default, min, max, texts)` admits a published key that ends with a unit
  word (`someip.tp_max_buffered_bytes`). `UnitWordSet.With` refuses a word equal to a reserved spelling (`MB` in a binary set:
  `the spelling is reserved for a unit correction`). `TableUnit` refuses a fraction with a decimal unit with a correct hint:
  `1.5 MB` gives `'MB' is a decimal unit and is not accepted; express the full quantity as a whole number in a binary unit`
  (before, it suggested `use 1 MiB`). A text refusal of `LimitDefinition` names the parameter `texts`. The Limits package lists
  no dependency.

### Fixed

- `RandomFrameSource` wrote IPv6 UDP datagrams with checksum 0; they now carry a valid pseudo-header checksum (`0xFFFF` when
  the sum is 0).
- An ASC file with CRLF line ends ended a wrapped Ethernet packet after its first line; the packet is now read in full.
- Several selected rows collapsed to one on a list whose rows are replaced while a person works, so on Messages and Jobs a
  Ctrl or Shift selection fell back to the keyboard row at the next refresh (every 250 to 500 ms) and Copy copied one line. A
  replace now keeps every selected item the source still finds at its new row, and a selection of all rows (Ctrl+A) stays all
  rows of the new count. Selected rows whose items are gone, or were never read (a Shift range far beyond the rows read around
  the view), leave the selection, and the list's bar says so: `3 selected rows left the list` (German `3 ausgewählte Zeilen sind
  nicht mehr in der Liste`; new text `BaseTexts.ListSelectionLeft`) until the person selects again.
- A popover list taller than the window jumped back to its top while it was scrolled (for example the widget chooser with many
  widgets): every scroll, its own included, placed it again, and the placement dropped its scroll position. Its own scroll no
  longer places it, and a placement on a page scroll or resize keeps the position.
- A paste of an empty clipboard said `The browser refused to read the clipboard.`. Every paste button now answers `The clipboard
  holds no text.` (new text `BaseTexts.ClipboardEmpty`) and pastes nothing.
- A disabled icon or text button lit up under the pointer like an enabled one (Restore default of a value at its default, Cancel
  of an ended job, Apply with nothing edited). It now keeps its muted look; its tooltip still gives the reason, and keyboard focus
  still shows the focus ring.
- A tooltip stayed on screen after a drawer, popup, or menu closed: when one of them closed after a click or a tap, the focus
  went back to its button and the button's tooltip showed with no pointer on it (for example `App menu` on a phone) until the
  focus moved. A tooltip now opens on focus only for keyboard focus or for focus that a press moved.
- A plugin command cancelled by its caller (an agent request that gave up, a window that cancelled) was answered and logged
  `failed`, counted as a fault of the plugin on the Plugins page, and reported as an Error on Messages. It now answers
  `Cancelled` (`<command> was cancelled.`), is logged `cancelled`, leaves the plugin's fault count alone, and writes no Error.
  A call that the time bound `plugins.callTimeout` ended stays `failed`.
- Leaving Messages or Jobs while a refresh was on its way could end in the Error "A background task failed without being
  awaited." on Messages: the late refresh read the cancel source the page had already disposed. Both pages now keep their
  stop token from the start, and a refresh after the page left does nothing.
- Two lists of different row types on one page could share an element id (each row type counted on its own), so the active row
  a screen reader announced, the tooltip of the active row, and the focus return of the row menu could name the other list's
  row. Every list now takes its id from one counter.
- A loaded plugin that ships a private library failed at random after the start: nothing kept its collectible load context
  referenced, so the runtime unloaded it at the next garbage collection, and the first use of the library then threw
  `AssemblyLoadContext is unloading`. The loader now keeps the context of every file with a loaded plugin for the process.
- A plugin file whose type nesting forms a cycle ended the application with a stack overflow during the scan, before anybody
  accepted the file. The scan now walks the nesting with a bound and treats such a file as no plugin assembly.
- `SettingsManager.ResetChanges`, `ResetAllToDefaults`, and `Unset` met the load guard of a setting half way while a `Load` ran:
  part of the settings was reset and no `PendingChanged` was raised. They now refuse with `InvalidOperationException` before they
  change anything.
- `LimitMessages.HitMessage` kept white space between final periods (`x. .` became `x. . Limit: …`); every trailing period and
  white space is now dropped, in any order.
- A paste click while the clipboard read of the previous click still ran started a second read; the two reads overwrote each
  other's bytes and the paste failed. The paste button now ignores a click until the running paste is handled.
- A tooltip that keys showed no longer disappears when the page re-renders under a mouse pointer that does not move; only focus
  leaving, Escape, or a real pointer move onto another target replaces it.
- A lazy populator registered while the populator table grew after the seal could be lost, and the thread that claimed its
  container waited for it for ever.
- `MaterializeAll` and `FieldCount(materialize: true)` called from a populator or an observer before the seal hung the parse.
- A failed tombstone write after the seal froze every later insert; chunk waiters now stop with a `FieldAppendException` when the
  chunk owner failed.
- A failed column append left the columns of a value-cache series out of step; the row limit `valuecache.maxRows` counted values
  that were skipped; a refused re-registration kept its populator reachable.
- `TryGetNextField(packet.error)` could return the empty slot of a failed insert instead of the recorded error.
- `dotnet pack NetworkInspector.slnx -c Release` failed with `NU5026` and `CS0006`: the SDK builds every project before it packs
  any, so the per-project clean before the pack deleted the fresh build. A solution pack now empties the outputs of every
  non-test project once, before anything builds.
- The test run no longer takes the developer's machine: no window, no focus change, no clipboard write, no build in the default
  run, below-normal priority, bounded processes and memory, and a run guard that fails any test that touches the machine. UI
  journeys host the sample in the test process, the desktop shell is tested on Avalonia's headless platform, and builds and the
  real WebView2 window run in the named release gate (README § Build From Source). The sample reads no environment variable.
- Repeated test runs no longer fill the temporary folder: tests left several hundred folders per run there (about 10 GB in ten
  days), because a delete fails while a plugin assembly is loaded. Each test process now keeps its folders in its own locked run
  folder, and the next run deletes the folders of ended processes.
- The tshark switches of the cross-validation tests are test parameters instead of environment variables:
  `--test-parameter allow-missing-tshark=true` replaces `NETWORKINSPECTOR_ALLOW_MISSING_TSHARK=1`, and
  `--test-parameter tshark-dump-folder=<folder>` replaces `NI_TSHARK_DUMP_DIR`.
- A test start of the sample that should fail passes `--no-browser` too, so a regression can never open the developer's browser.
  On macOS the run guard reads the process table and detects builds.
- The `Parse` members of the value types (`IParsable<T>` and `ISpanParsable<T>` of `MacAddress`, `Eui64`, `IPv4Address`,
  `IPv6Address`, `Uuid`, `Timestamp`) quoted the refused input unchanged in the `FormatException` message, line feeds and
  terminal escape sequences included, at any length. The message now quotes at most 32 characters, replaces each control
  character with U+FFFD, and ends a cut quote with `…`.
- `Timestamp.Subtract(Timestamp, Timestamp)` and `a - b` cut the nanoseconds below 100 (a `TimeSpan` counts 100 ns ticks) while
  the doc comment promised an exact conversion. The doc now states the cut; `Timestamp.SubtractNanos` returns the exact
  difference.
- `Timestamp.TryParse` refused `2023-11-14t22:13:20.000000000z`; it now reads `t` and `z` in either case, as RFC 3339 allows
  and as every hex parser of the package already did.

### Performance

- Frame, Ethernet, IPv4, IPv6, UDP, and VLAN skip building fields when nothing consumes them, the DNS, TLS, DTLS, and HTTP/2
  group walks run only when an index is present, and repeated dispatch goes through the per-stack cache
  (`CallCachedProtocolU64`).
- `RandomFrameSource` keeps one cursor per TCP stream in sequential mode, so each frame costs O(1) instead of replaying the
  earlier segments; the bytes are the same.
- `IPv6Address.TryFormat` splits the groups and searches the zero run once per text instead of twice. The `TryFrom*`
  factories and `TryParse` of `Timestamp` refuse an out-of-range value with a range check in 128 bits instead of a thrown and
  caught exception.
- The value cache counts rows with a volatile store instead of a locked add; the chunked stores write slots without a per-slot
  fence (the published count orders them) and read the sort key of a binary-search probe in place.

### Upgrade notes

| Before (0.22) | Now |
| --- | --- |
| `PluginInfo` on a plugin | `[PluginEntry(name, uiName, description)]` on the entry type; the version is the assembly's informational version |
| `IPlugin.Info` | removed; rebuild the plugin with `NetworkInspector.Licensing.Build` for its licenses |
| `PluginTier` and tiers | plugin kinds (`IPluginModule<TBuilder>`, `PluginKind<TPlugin, TBuilder>`) |
| `PluginRegistry` in `NetworkInspector.Plugins.Loader` | `NetworkInspector.Plugins.Registry` (package and namespace) |
| `new MacAddress(wide)` dropped bits above 47 | mask first: `new MacAddress(wide & 0xFFFF_FFFF_FFFF)` |
| `IPv4Address.TryParse("010.0.0.1")` gave 10.0.0.1 | refused; strip the leading zeros only when the source means decimal |
| `ip.ToString("x")`, `$"{ts:O}"` ignored the specifier | throws; drop the specifier |
| `PluginRegistry` as `IPluginBuilderFactory`, `registry.Create(draft, …)` | `NetworkInspectorPlugins.Kind(registry)` in `PluginLoaderOptions.Kinds` |
| `new PluginLoaderOptions(cacheFile, builtInInstances)` | `new PluginLoaderOptions(cacheFile, applicationName, hostVersion, kinds, builtInTypes, limits, texts)` |
| `PluginLoadState`, `record.Name`, `record.Tier` | `PluginState`; `record.Identity.Name`; `record.Identity.Kinds` |
| `ContributionKind.Protocol` (enum) | `NetworkInspectorContributionKinds.Protocol` (`ContributionKind(string Name)`) |
| `PluginTimeoutSettings.Register(manager)` | `PluginLimits.Register(manager)`; pass `PluginLimitTexts` to `PluginLifecycle.StartAsync` and `StopAsync` |
| `NetworkInspectorBuiltIns.CreateAll()` | `NetworkInspectorBuiltIns.Types` |
| The loader package brought Core along | reference `NetworkInspector.Core` (or `NetworkInspector.Plugins`) yourself |
| A filter treated a failed string formatter, a packet of another stack, or an incomplete observation as no match | the filter fails with a runtime error; `ni export --filter` stops with `Error: filter evaluation failed: …` |
| A protocol read `ParseContext.Dispatch` after `CallProtocol` | the dispatch is empty after a direct call; pass what the callee needs explicitly |
| A `switch` over `SubscriptionStatus` without a default | add `SubscriptionStatus.Failed` |
| DuckDB deleted `<destination>.wal` before replacing a database | checkpoint and close the database first; an existing WAL is refused with `IOException` |
| `ni profile list --set …` or `--profile` on `ni profile` | drop the option; `--copy-from` only with `ni profile create` |
| `CachedFrameSource` grew without bound | it stops at `frames.maxCachedPayload` (4 GiB); raise it or set `off` |
| An ASC file whose CAN lines carry fewer bytes than their DLC, or a DLC above 64 | those lines are refused and reported; fix the file |
| A `SignalSpec` with factor 0, or a layout with bits outside `ByteLength` | factor 0 accepts only `Offset`; the layout throws `ArgumentException` |
| A saved filter on `someip_sd.option.reserved` above 127 | the field holds the low 7 bits; the high bit is `someip_sd.option.discardable` |
| `TsharkVerifier.AllowMissingEnvVar` (test support) | `TsharkVerifier.AllowMissingParameter` (`allow-missing-tshark`) and `AllowMissing(bool)` |
| A UI test pressed the app menu entry `data-menu="exit"` | press the Exit control `data-test="rail-exit"` at the foot of the rail, then Close in the close question (`data-test="confirm-ok"`) |
| A UI test pressed `data-tool="message-copy"`, `message-delete`, `job-cancel`, or `job-remove` on an entry | open the entry's menu with its More `data-test="list-more"`, then pick `Copy ▸ Text`, `Delete`, `Cancel`, or `Remove` in `data-test="context-menu"` |
| A UI test expected the header `Row {n}` in the menu of an entry list | an entry list's menu starts with `Copy`; a `VirtualList` keeps the header unless it passes `NumberRowsInMenu="false"` |
| An application overrode `BaseTexts.MessageCopyTip` | removed with the message's own Copy; the list's `Copy ▸ Text` names the line it copies as its tooltip |
| A UI test tapped a top-level app menu node right after opening the drawer | tap the drawer's Menu node `data-menu="menu"` first |
| A UI test pressed `data-test="dash-strip"` buttons or `data-test="dash-switch"` | press the chooser `data-test="dash-chooser"`, then the entry `[data-popover=dash-chooser] [data-widget-id='4']` |
| An application overrode `BaseTexts.HiddenWidgets`, `ShowWidget`, or `SwitcherLabel` | override `ChooserCount`, `ChooserTip`, `NoWidgets`, and `ChooserShown` |
| `new WidgetType<TState>(id, title, width, stateStored: true, state, owner)` | `new PersistentWidgetType<TState>(id, title, width, state, owner, stateVersion: 1)`; add a `Restore` step when the stored shape changes |
| `new WidgetType<TState>(id, title, width, stateStored: false, state, owner)` | `new WidgetType<TState>(id, title, width, state, owner)` |
| `WidgetType.StateStored` | removed; the type is plain (`WidgetType<TState>`) or persistent (`PersistentWidgetType<TState>`) |
| A UI test pressed `data-test="license-decline"` or the notice `data-notice="licenses-declined"` to reach About before acceptance | read the licenses in the popup's list `[data-test=license-popup] [data-test=license-list]`; About opens after `data-test="license-accept"` |
| An application overrode `BaseTexts.Decline`, `LicensesDeclined`, or `ShowAgain` | removed with Decline; the popup has Accept only |
| An application overrode `BaseTexts.GateClosed`, `ReadLicenses`, `NotAccepted`, or `Broken` | removed: no window shows a page before acceptance, so the gate card, its link, the rail's gate tooltip, and About's states before acceptance are gone |
| A UI test waited for `data-test="gate-closed"` in the page area | wait for the license popup `data-test="license-popup"`; the page area stays empty until `data-test="license-accept"` |
| A UI test read a license entry's `[data-field=holder]` or `[data-field=link]` only after opening it | both stand in the entry's line (`[role=row]`), open or closed; the opened part holds `requiredBy` and `text` |

Plugins built against 0.22 must be rebuilt: the contract assemblies changed, and a plugin now needs `[PluginEntry]` and a
semantic informational version.

### Dependencies

New packages (none removed or upgraded):

| Package | Version | Used by |
| --- | --- | --- |
| `Avalonia`, `Avalonia.Desktop` | 12.1.6 | `NetworkInspector.BaseApp.Desktop` |
| `Avalonia.Controls.WebView` | 12.1.2 | `NetworkInspector.BaseApp.Desktop` (system WebView) |
| `ModelContextProtocol.AspNetCore` | 2.4.0 | `NetworkInspector.BaseApp` (MCP over standard input and output) |
| `Avalonia.Headless` | 12.1.6 | desktop shell tests only |
| `TUnit.Playwright` | 1.* | browser journeys (`NetworkInspector.BaseApp.UiTest`) only |

The base bundles the Lucide 1.73.0 icons and a font as recorded assets with their digest
([bundled assets](docs/decisions/bundled-assets.md)). `global.json` keeps SDK `10.0.100` and rolls forward to the latest
installed major version (`rollForward: latestMajor`, before `latestFeature`).

### Contributors

- **New projects in `NetworkInspector.slnx`.** Jobs, Licensing, Licensing.Build, Plugins.Abstractions, Plugins.Registry,
  BaseApp.Core, BaseApp, and BaseApp.Desktop with their tests; `NetworkInspector.BaseApp.UiTest` (browser journeys) with the
  fixture applications in `NetworkInspector.BaseApp.UiTest.Apps`; `NetworkInspector.BaseApp.Core.Tests.Tool` (a console core
  without UI that the core tests start as a process); `NetworkInspector.BaseApp.LimitRegisterTool`; and the samples below.
- **Samples.** `samples/Sample.Application` is the base app with every extension point; `Sample.Application.Contract` holds its
  plugin kind and the commands plugins may run, `Sample.Application.Plugin` a plugin with settings, a job, a command call, and a
  private dependency (`Sample.Application.Plugin.Greeting`, loaded into the plugin's own load context), and eight
  `Sample.Application.TestPlugins*` projects feed the UI tests. The build copies the plugin into `plugins/sample/` next to the
  executable. `Sample.Protocol` is a plugin of kind `networkinspector` with version 0.1.0 and an embedded license inventory.

  ```sh
  dotnet run --project samples/Sample.Application -c Release
  dotnet run --project samples/Sample.Application -c Release -- --desktop
  ```

- **The test run leaves the machine alone** (see Fixed for the effect). The files of `NetworkInspector.Testing.TestRun` are
  compiled into every test project: `RunGuard` (a sampler that fails the next test when a window, a foreground change, a build,
  a clipboard write, or a priority change appears; tests marked `Gate=release` are exempt), `TestRunBudget` (512 MB per heavy
  test, two heavy processes, at most four test projects at once through lock-file slots), `TestRunPriority` (below-normal
  priority, a quarter of the processors left free, a raised thread-pool floor), `TestRunCrashDialogs` (no Windows crash
  dialog), `TestRunTemp` (per-process run folders), and `TestParameters` (`--test-parameter name=value`, for example
  `browser-channel=chrome`). Test projects (`*.Tests` and `*.UiTest`) collect with workstation GC. On Linux start a run with
  `nice -n 10`.

  ```sh
  dotnet test --solution NetworkInspector.slnx -c Release
  dotnet test --project NetworkInspector.Core.Tests -c Release --treenode-filter "/*/*/ValueCache*/*"
  dotnet test --solution NetworkInspector.slnx -c Release --max-parallel-test-modules 2 --treenode-filter "/**[Gate=release]"
  ```

  The release gate with requirement trace is in README § Build From Source; it ends with
  `dotnet tool run reqtrace check --results artifacts/trace-results`.
- **Living spec.** `spec/` holds the requirements (`REQ-…`) and test cards (`TEST-…`) of the base application, one file per
  area (action, agent, app, base, cmd, doc, i18n, instance, jobs, license, list, log, msg, page, plugin, popup, profile,
  settings, signal, state, ui, values, widget, and more), with `spec/index.md`, `spec/open.md`, `spec/state.md`, and
  `spec/trace.lock` (335 requirements, 562 test cards) checked by `reqtrace`.
- **Docs.** `docs/architecture.md` gains sections and SVG diagrams (components, jobs flow, limits flow, settings flow) for
  Jobs, Licensing, Licensing.Build, the plugin packages, BaseApp.Core, BaseApp, BaseApp.Desktop, and Sessions. New decision
  records in `docs/decisions/`: batch hand-off, bundled assets, packet bytes opt-in, license build tool, limit units, limits
  policy, list row heights, log file per process, plugins in process, plugin kinds, plugin metadata identity, plugin version
  selection, settings and limits libraries, style layer, test run isolation, tooltip follows target, and typed texts. New
  domain pages in `docs/domain/` (network identifiers, time, UI terms), the limit register `docs/limits/filter.md`,
  `docs/packet-field-model-alternatives.md`, and revised guides `docs/plugins/guide.md`, `docs/plugins/reference.md`,
  `docs/guides/settings.md`, and `docs/guides/limits.md`. The README lists the new packages and gains § Base App For Local
  Tools and install hints for tshark 4.6.x.
- **Tools.** `dotnet run --project NetworkInspector.BaseApp.LimitRegisterTool -c Release -- docs/limits/base-app.md` writes
  the base limit register (exit code 0 written, 2 usage error). `pwsh scripts/Test-SourceWidth.ps1 [-Project …]` fails on a
  `.cs` line above 160 characters (by default for CLI.Core, CLI.Tests, Licensing, Licensing.Build, and Licensing.Tests).
  `/.tools/` is ignored for a local `dotnet-trace` installed with `--tool-path`.
- **Build.** `ReferenceInvariantStringHelper=false` leaves out the InvariantStringHelper analyzer (Limits, Jobs, Licensing, and
  Licensing.Build list no dependency). The `Append/Prepend/InsertAfter[Lazy]WithCustomText<T0..T8>` overloads of `MutField`
  (54) are generated by the internal `MutFieldLadderGenerator`; their behavior is unchanged.
- **Agent workflow kit.** The default test run must keep the machine usable (no window, no clipboard, setting, or environment
  change, no process flood, no product switch through environment variables; `tech-test.md` § Host safety with the host effect
  classes Contained, Visible, Global, and Heavy, and an opt-in mark per test framework). Lines default to 120 characters unless
  a language skill sets a project width; diagrams are SVG by default and never ASCII; architecture docs require a component and
  a flow diagram; product UIs are compact and dark with a light theme only on request (`tech-web.md` § Density, § Lists and
  tables); browser traces are headless unless the person asks to watch; one-off tasks may use file-based C# apps
  (`dotnet run --file`). `/council` gains a Spec mode, Spec deltas name the architecture impact, `/dream` checks architecture
  coverage, `/illustrate` has an SVG-only form, and `AGENTS.md` adds the Codex integration with
  `.agents/skills/repo-workflow/SKILL.md`.

---

## [0.22.0] — Exports write through host targets

Delta since 0.21.0. Version is `0.22.0` in `Directory.Build.props`. Exports write through named streams that the host hands out.

### Added

- **Export targets.** `IExportTarget` (in `NetworkInspector.Core`) is where an export writes: the host hands an exporter a target
  instead of a path, and the exporter receives one write-only stream per entry. The streams need not seek or report a position.
  A single-file format opens one entry, `ExportEntryName.Main`; the Parquet exporter opens one entry per table file
  (`packets.parquet`, `protocols.parquet`, `export_info.parquet`, `catalog.parquet`, `topology.parquet`,
  `packet_buffers.parquet`, and `fields/field_{id}.parquet`). `ExportEntryName` has a closed grammar (lower case, no `..`, no
  backslash, no device names, at most 255 characters per segment), so every target can rely on it. A refused entry is an
  export error with the target's reason, never an exception.
- **Three ready targets** in `NetworkInspector.Exporters`: `FileExportTarget` (one lazy file), `StreamExportTarget` (a caller
  stream that stays open, or standard output), and `DirectoryExportTarget` (named entries below a folder).
- **`ToTarget(IExportTarget)`** on the builders of CSV, JSON, Text, PBF, PCAPNG, BLF, ASC, and Parquet. `ToFile`, `ToStream`,
  `ToStdout`, and `ToDirectory` stay and build a target; they behave as before.
- **Plugin contract.** A registration says how its format receives the output: `ExporterCreation.ForStreams<T>(create)` for a
  format that writes forward (it gets a `StreamExportRequest` with the host's `IExportTarget`) or `ExporterCreation.ForFile<T>(create)`
  for a format whose library opens the file itself (it gets a `FileExportRequest` with a prepared path). DuckDB is the one
  built-in file format. The loader refuses a file registration without a file extension.

### Changed

- **Parquet writes through a target.** `ParquetExporter` holds no path: `ToDirectory` builds an internal target that creates the
  folder and removes an earlier dataset on the first entry, as before; `ToTarget` uses the host's target as given.
- **`ToStream(null)` throws at the call** (`ArgumentNullException`) instead of failing at the first item; a stream that cannot
  be written is an `ArgumentException` at the call.
- The sample plugin writes the main entry of its target and no longer checks paths or deletes a partial file: the host owns
  the target.
- **The output methods replace each other.** `ToFile`, `ToStream`, `ToStdout`, and `ToTarget` of a builder (`ToDirectory` and
  `ToTarget` for Parquet) do not add up: the last call before `Build` wins, and a replaced output was never opened, so it
  creates no file and holds no resource. Every builder documents it. Build each exporter from its own builder: a second
  `Build` hands both exporters the same output.
- The error of `Build` without an output now names `ToTarget` next to the other output methods.
- The DuckDB exporter stays on `ToFile`: its library opens the file itself, so it has no stream, stdout, or target output (the
  README says so).
- **For contributors:** the exporter tests read their output from memory instead of temporary folders, one shared contract test
  runs every exporter kind, and a test above 100 ms (measured one test at a time) carries `[Category("Slow")]`, so
  `--treenode-filter "/*/*/*/*[Category!=Slow]"` runs the fast set.

### Upgrade notes

| Before (0.21) | Now |
| --- | --- |
| `ExportRequest` | `StreamExportRequest` (with `Target`) or `FileExportRequest` (with `FilePath`) |
| `ExporterCreate<T>` | `StreamExporterCreate<T>` or `FileExporterCreate<T>` |
| `ExporterRegistration(..., Create: TryCreate)` | `ExporterRegistration(..., Creation: ExporterCreation.ForStreams<T>(TryCreate))` or `ForFile<T>(TryCreate)` |
| `request.TargetPath` | `request.Target.TryOpenWrite(ExportEntryName.Main, out stream, out failure)`, or `FileExportRequest.FilePath` |

Plugins built against 0.21 must be rebuilt: the contract assembly changed.

## [0.21.0] — Settings and limits as packages, invariant text, and a full review of Core

Delta since 0.20.0. Version is `0.21.0` in `Directory.Build.props`.

**Text is formatted with the invariant culture everywhere.** Numbers, GUIDs, and other values that the code writes into text
(export cells, messages, display lines) no longer depend on the machine's culture. On a machine whose culture writes decimals
with a comma, such text now writes a point, as the CLI README has always said. Inside the repository every interpolated string
that formats such a value is `Invariant($"…")` (`InvariantStringHelper`, referenced by every .NET 6+ project;
`NetworkInspector.Limits` uses `string.Create(CultureInfo.InvariantCulture, …)` and keeps no package dependency).

Two new packages, `NetworkInspector.Limits` and `NetworkInspector.Settings`, hold what `NetworkInspector.Core` used to hold for
trust-boundary limits and for typed, persisted settings. Both work in any .NET 10 application and know nothing of
NetworkInspector: the applications choose the file names of the settings folder (`SettingsStorageLayout`) and the sentence that
tells a user how to change a limit. Each package has a README and a guide whose code is the body of a passing test.
`NetworkInspector.Core` depends on both. The settings folders of `ni` are unchanged: the lock file and the ownership manifest
keep the names of every earlier release (`.ni-settings.lock`, `.ni-settings-owned`), and the messages of `ni` are unchanged.

**A small core and optional unit parts.** `NetworkInspector.Limits` holds the record that describes a limit (`LimitDefinition`:
key, UI title, seven texts, unit, a fixed default that is checked to lie inside the range, the range, `allowOff`, `readOnly`),
the value (`LimitValue`, a number or `off`), a lock-free live holder for hot loops (`Limit` is the read side: `Ceiling` is one volatile read and
allocates nothing, and it cannot change the value; `LimitWriter` is the only way to change it), a duplicate-key check (`LimitCatalog.Check`), and the unit seam `ILimitUnit`. The namespace
`NetworkInspector.Limits.Utility` holds the optional parts the core never uses: `UnitWordSet` (`Binary("B")`, `Decimal("bit/s")`,
`Of("ms").With("s", 1000)`), `TableUnit`, the ready units `LimitUnits.Count`, `Bytes`, `Duration`, and the hit sentence
(`LimitMessages.HitMessage`). Durations accept `d` and `w`; a month or a year is an unknown word because it has no fixed length.
A definition can refuse `off` (`allowOff: false`) and can be read-only (`readOnly: true`: only the default is valid).
NetworkInspector keeps `off` for every limit and has no read-only limit.

**No machine-dependent values.** A default is one fixed number. The defaults of NetworkInspector are sized for a reference
machine of 8 logical processors and 16 GB of memory; no default is read from the memory or the processors of the machine.

**Settings.** A limit setting owns a live holder (`Setting.LiveLimit`, `SettingsManager.GetLiveLimit`,
`ReadOnlySettingsManagerView.GetLiveLimit`) that follows the current value: apply, load, and reset change it, a pending value does
not. A read-only limit refuses every value but its default in the pending value, the text form, and a file
(`SettingProblemKind.ReadOnly`, appended at the end of the enumeration).

**The loader limits are limits.** The settings library bounds what it reads with five `LimitDefinition`s in `SettingsLimits`:
`settings.maxFileSize` (64 MiB), `settings.maxJsonDepth` (64), `settings.folderLockTimeout` (2 s, was a constant),
`settings.maxGroupFiles` (1,024 files, new), and `settings.maxTextLength` (1,048,576 characters, new). `SettingsLimitValues` carries their starting values into the `SettingsManager`
constructor and `SettingsManagerFactory.Create`; `LimitValue.Off` removes a limit and `0` is refused. A file above the size limit
is a `FileTooLarge` warning, a text above the length limit is a `TextTooLong` problem, and a refused folder lock names the limit;
all three use the standard hit sentence with the limit and its key.

**The loader limits are settings, on request.** `SettingsManager.RegisterOwnLimits()` registers the five limits as settings of the
group `settings` (file `settings.json`). `Load` then reads that file first, so a stored limit bounds every other file; the value
given to the constructor is the start value, and a sparse save stores only a value that differs from it. The call is opt-in: a
manager that does not make it lists no extra setting, as before. `SettingsManager.Limits` now returns the values in effect.
`ni` calls it on its application manager (see the command line below). `RegisterOwnLimits(defaults)` takes the default values of the settings, and returns the warnings for stored values that the registration refused.

**Limits on the command line.** The five loader limits are settings of the application scope in `ni`: `ni settings get`, `set`,
`reset`, and `list` work on `settings.maxFileSize`, `settings.maxJsonDepth`, `settings.folderLockTimeout`,
`settings.maxGroupFiles` (new), and `settings.maxTextLength`, with unit forms (`256 MiB`, `off`); a stored limit lives in
`application/settings.json` and bounds every other settings file of the run. `--set <key>=<value>` on every command overrides one
setting for one run and writes nothing (`settings set` and `settings reset` refuse it); the loader limits are in effect before the
first file is read. `ni settings describe <key>` and `ni settings describe --limits` (text, JSON, Markdown) print what a limit
bounds, why it exists, what a smaller and a larger value do, and what `off` means. **Breaking:** `--settings-max-config-file-bytes`
and `--settings-max-json-depth` are refused and name the `--set` to use. `--blf-cache-size` stays until the BLF limits are
settings.

**Hardening.** `Save` reads every file it would replace or delete before it writes the first, and throws when `Load` had skipped
one of them (too large, too deep, not valid JSON), so a typo in a hand-edited file no longer costs its group. A depth hit is the
warning `JsonTooDeep`, a folder over the file limit is `TooManyGroupFiles`, and a key in the file of another group is
`WrongGroupFile` (not applied, kept by a save); a file that vanishes during a load is skipped. `SettingValueText` refusals and load
warnings quote at most 32 characters of the input and replace control characters. `JsonConfigStream.TryLoad` is bounded by default
(64 MiB, depth 64) and takes the limits as a last optional argument; `JsonConfigFile` returns a path with a NUL character or an
unknown type discriminator as an error instead of throwing. A repeated key makes `SaveChanged` and `Unset` throw the documented
`PersistenceSettingsException`. The folder lock retries only a sharing violation and `SaveChangedAsync` waits without blocking a
thread. A late registration returns the refusal text in `SettingRegistrationResult.Warning`. `SettingValueText.TryParse` in `ni
settings set` and in the option texts now uses the text length limit of its manager. The manager uses one plain lock for its
registries; JSON conversion no longer runs under it, and a save streams to the file. The key rule of `LimitUnits` also refuses
`MiB`, `KiB`, `GiB`, `TiB`, `Secs`, `Mins`, and `Hrs`, and the Limits package has no package dependency.

**Breaking:** `Limit` has no public constructor and no `TrySet`: `LimitWriter` creates and changes it, and
`IReadOnlySettingsManager.GetLiveLimit` and `IReadOnlySetting.LiveLimit` return the read side.
`SettingProblemKind.InvalidPath` and `UnknownSetting` are removed, `JsonConfigFile` has no overload without limits, and a refused
document of the SOME/IP configuration stream is the warning of `JsonConfigStream` (kind `ExternalConfigUnavailable`).
`SettingsManager.MaxConfigFileBytes`, `MaxJsonDepth`, the two `Default…` constants, and the matching constructor and
factory parameters are replaced by `SettingsManager.Limits` (`SettingsLimitValues`); the defaults are now 64 MiB and depth 64 (were
1 GiB and 1024), and `0` or less no longer switches a check off (the CLI flags refuse it). The property that returns the definition of a limit setting is named `LimitDefinition` (was `Limit`) on
`Setting`, `IReadOnlySetting`, and `ReadOnlySettingView`. A `Setting` can be registered with one manager only; a second registration throws
`InvalidOperationException`. Temporary files of a save carry a 32-digit id and `Save` deletes only those, no longer every
`*.json.tmp`. The namespace `NetworkInspector.Core.Settings` moved to `NetworkInspector.Settings`, and the settings errors
(`SettingsException` and its subclasses) moved with it; `SettingScope` stays in `NetworkInspector.Core.Settings`. Plugins built
against 0.20.0 must be rebuilt. Creating a persisting `SettingsManager`, a profile, or a settings path takes a
`SettingsStorageLayout` (`CoreSettingsLayout.Instance` for NetworkInspector). An invalid UI name of a setting throws the new
`InvalidUiNameSettingsException`, and the group name `default` is refused where a limit becomes a setting. The limit types
(`LimitDefinition`, `LimitValue`, `Limit`, `ILimitUnit`, the `Utility` parts, `CoreLimitPolicy`) are new in this release.

### Core: a full review of `NetworkInspector.Core`

**Fixed.** A field insert whose value-cache record throws no longer leaves a linked tombstone that cuts later siblings out of the
tree (`Packet`: the cache records before the links are written). A packet at the field limit keeps its index entry and its limit
error (`PacketProtocol` guards its two trailing appends). `MutField.AsField` works on a tree-free packet. A lazy field that waits
for a table growth no longer invokes an empty populator slot. `OutOfMemoryException` is never contained at a parse boundary (all
eight catch blocks use one filter). `Stack.Dispose` waits for a `Shutdown` that another thread started before it releases the
settings manager. A replay that reaches a stateful protocol whose gate never saw the packet is a replay (the gate asks the stack).
Held TCP segments sit in a binary heap, so a crafted segment order no longer costs a list shift per segment. The SIMD set
operations of the array container bound both counts to the arrays they hold. `FrameInterfaceRegistry` registers in amortized
constant time (snapshot with spare capacity, doubling) instead of copying its array per registration. `RunContainer.Or`/`Xor` fill
bitmaps with word masks, rank and select of run and array containers no longer probe every value, and `RoaringBitmap.AndWith`/
`AndNotWith` take one pass per container pair.

**Registration is checked.** Every `StackBuilder` registration member throws `InvalidOperationException` after `Build`. Unknown
protocol ids (post-parsers, parser entries, heuristic table owners, stream reassembly configs) throw `NotFoundRegistrationException`,
null arguments throw `ArgumentNullException`, a field registered with an index group has the group when its subscribers run, and
`RegisterStreamReassemblyConfig` refuses a buffer smaller than the PDU and names the protocol of a duplicate. `ParsePlan.TryCreate`
refuses a packet index of another stack (`ParsePlanErrorCode.IndexStackMismatch`). `LazyString.Lazy` and `FormatLazy` refuse a null
delegate; a null result of a delegate reads as an empty text. The HTTP/2 stream buffer is as large as its largest frame (16 MiB plus
8 bytes) so a maximal frame can complete.

**API changes in `NetworkInspector.Core`.**
- Added: `Packet.ErrorCount` (dissector errors, caught exceptions, observer failures; counts also in `FieldTreeMode.Skip`),
  `ParseContext.IsReplay`, `ParsePlanErrorCode.IndexStackMismatch`, `TwoQueueCache.GhostDroppedCount`.
- Changed: `IngestGate.IsReplay` and `IngestGate.Enter` take the `ParseContext` (`IsReplay(in context, id)`, `Enter(in context, id)`);
  `IStack.TryMatchHeuristic` returns `bool` with `out ProtocolId` (it returned `ProtocolId?`); `Packet.TryParse`, the
  `ValueCache.TryGet*Series` members, `DispatchContext.TryGetString`, and `TwoQueueCache.TryGet` carry `[NotNullWhen(true)]` or
  `[MaybeNullWhen(false)]`; `RecycleError` is internal.
- Removed: `RoaringTreemap` (no use in the repository), `LazyString.TryWriteTo`, `Packet.PackEffectLayerKeyForTests`.
- A scope of an `IngestGate` that is disposed twice (through a copy) throws `InvalidOperationException`.
- Changed behavior found by the closing review: `PresenceQuery.SelectProtocol`/`SelectGroup`/`SelectField` start the query again and
  discard the result built so far (they intersected with it before, which made `Select*(a).Select*(b)` an AND). A `default` `Field`
  has no tree: `HasFieldTree` is false, so `TryGetParent`/`TryGetNext`/`TryGetPrev`/`TryGetFirstChild`/`TryGetLastChild`/`HasChildren`/
  `ChildCount` return false and 0 instead of throwing `NullReferenceException`. `AppendLazy` with a `null` populator records a
  `packet.error` (counted in `ErrorCount`) and nothing is thrown. A series that hits its index limit leaves its monotonic flags as they were.

### Core limits are settings

Nine limits of Core are `LimitDefinition`s in `CoreLimits`, registered by every `StackBuilder` as settings and shown by
`ni settings describe --limits`; each allows `off`: `reassembly.maxStreamBufferSize` (1 MiB), `reassembly.maxStreamPduSize` (64 KiB),
`reassembly.maxStreamRebases` (64, new), `reassembly.maxPendingDatagrams` (1,024), `reassembly.maxFragmentStorage` (64 MiB, was
unbounded), `reassembly.maxFragmentsPerDatagram` (8,192), `packet.maxLazyDepth` (128), `valuecache.maxRows` (100 million, new), and
`frames.maxInterfaces` (1,048,576, new). `Stack.Limits` (`CoreLimitSet`) holds the live holders. A stream configuration that assigns
no size follows the setting (`StreamReassemblyConfig.WithLimits`); the IP reassemblers apply the settings when the stack starts
(`FragmentReassembler.ApplyLimits`). `SequenceStreamBuffer.TryAppend(…, out StreamAppendRefusal)` names the limit that refused a
segment, and descending segments stop at the rebase limit. A value cache stops recording at its row limit and sets
`ValueCache.IsRecordingIncomplete`; `RecordingLimitMessage` names the limit. `LengthPrefixDetector.DefaultMaxPduSize` is removed (a
detector without a `maxPduSize` has no limit of its own; the stream's PDU limit bounds it). `FragmentReassemblyOptions.IPv4`/`IPv6`
use a finite byte budget of 64 MiB (it was `long.MaxValue`).

---

## [0.20.0] — Exports that parse only what they write, a writer thread for the big formats, and SOME/IP names you can type

Delta since 0.19.0. Version is `0.20.0` in `Directory.Build.props`.

**An export parses only what it writes.** Every field exporter (CSV, JSON, Text, PBF, Parquet, DuckDB) takes an
`ExportContent`: selected fields, all fields, or all fields with their hierarchy. A run states what its exporter, its filter,
and its caches need (`ParsePlan`) and parses each frame once with exactly that, so an export of two fields builds no field
tree. `ni export capture.pcapng -o ports.duckdb -f "duckdb:fields=udp.srcport;udp.dstport" --verbose` prints
`parse: fields only, no tree (2 fields, 1 observer)` and is many times faster than the full export.

**DuckDB, Parquet, PBF, and BLF write on a second thread.** A full batch is encoded, compressed, and written while the next
one fills, with memory bounded by two batches. `WithWriteMode(ExportWriteMode.Synchronous)` keeps every write on the calling
thread. The overlap needs a free core: BLF gains about 3 % on an idle machine, and on a machine with busy cores it is up to
7 % slower than 0.19.0 in the background mode, so choose `Synchronous` there (`-f "blf:writeMode=sync"`).

**SOME/IP services, methods, and values have names you can type.** `ClimateControl.v2` selects a service,
`ClimateControl.v2.SetTemperature` a method, `ClimateControl.v2.SetTemperature.req.request.zone == 7` a value; the filter input
completes them, none needs quotes, and the names are the ones of the service description, unchanged.

**A session can export a range of its packets** (`SessionExport.TryStart`) on a job thread while ingest keeps running.

### Highlights

| Area | What you get | Start here |
| --- | --- | --- |
| Export content | Selected fields, all fields, or the hierarchy; first, last, or all occurrences of a field | [Exporter guide](NetworkInspector.Exporters/EXPORTER_GUIDE.md) §14 |
| Parse plan | One parse per frame with the least work all consumers allow; `--verbose` says what was chosen | [Core README](NetworkInspector.Core/README.md) |
| Writer thread | DuckDB, Parquet, PBF, and BLF overlap parsing and writing | [Exporter guide](NetworkInspector.Exporters/EXPORTER_GUIDE.md) §9.5 |
| CLI | `fields`, `occurrence`, `shape`, `info`, `frames`, `buffers`, `text`, `repr`, `writeMode`, `batchPackets`, `batchBytes`, `containerSize` for every format; DuckDB `storageVersion`; Parquet `compression` and `compressionLevel` | [CLI README](NetworkInspector.CLI/README.md) |
| Smaller exports | Frame bytes and buffers are opt-in, addresses are integers in the binary formats, Parquet is Zstandard, DuckDB storage is `v1.5.0` | [Exporter guide](NetworkInspector.Exporters/EXPORTER_GUIDE.md) §12.3 |
| Sessions | `ISessionReader.TryVisitPackets`, `SessionExport.TryStart` | [Session guide](NetworkInspector.Sessions/SESSION_GUIDE.md) §8.6 |
| SOME/IP | Filter names for services, methods, and values; `someip.field_prefix` | [Protocols README](NetworkInspector.Protocols/README.md) |
| Field observers | `EndPacket`, custom text in a tree-free parse | [Core README](NetworkInspector.Core/README.md) |
| Ids | `PacketId` and `FrameId` convert implicitly from `int` | [Core README](NetworkInspector.Core/README.md) |

### Upgrade notes

Every breaking change is described in detail in the sections below. In short, besides the table of the exporter rework:

| You used | Now |
| --- | --- |
| `someip.payload.<service>.v<major>.<member>[.in\|.out].<path>` in filters and exports | `[<prefix>.]<service>.v<major>.<member>[.req\|.resp].<path>`; the names of the description are used unchanged (no lower-casing, no replaced characters, no numeric suffixes) |
| `filter_name` in a SOME/IP description (usage sites, bitfield members) | Remove it; the filter name is the `name`, and `ui_name` sets the display text on every level |
| `RegisterProtocol`, `RegisterField`, `RegisterFieldInGroup`, `RegisterFieldAliasGroup` with a name another kind holds | `DuplicateNameRegistrationException` (its `HolderKind` names the holder); the first registration keeps the name |
| `SomeIpServiceInfo` / `SomeIpMemberInfo` `Token` | `Path`, `Segment`, `GroupName`, `FieldId`, `Group`, `UiName` |
| A Text export that read `Label: custom text` lines or lower-case hex | A custom text is the whole line (no UI name in front of it, so a dissector that wants the label writes it into the text; a custom text that holds no label, such as the value part of many built-in protocol fields, shows without a label in Text lines and in `Field.ToString()`), a flat shape line is `name=<display line>`, and bytes are upper-case hex (`0A FF 00`) |
| A reader of the PBF Columnar custom-text and custom-representation columns (fields 15 and 18) that expected one entry per row | The columns list the rows as entries: sub-field 1 is a row with a text (also an empty one), sub-field 2 is a run of rows without a text; a column without any text is not written. The PBF format version stays 1 |
| A reader of the address values in DuckDB, Parquet, PBF Standard, or PBF Columnar that expected `BLOB` / byte-array / length-delimited bytes | Addresses are unsigned integers: IPv4 `UINTEGER` / `UINT_32` / fixed32 (PBF field 19 packed in Columnar), MAC and EUI-64 `UBIGINT` / `UINT_64` / varint or fixed64 (field 20 packed), IPv6 `UHUGEINT`, UUID `UUID`; in Parquet and PBF the 128-bit types are the two halves `value_hi` and `value_lo` (PBF fields 5 and 11, columns 20 and 21). The big-endian reading of the address bytes, so `ORDER BY value` is the address order; `WHERE value BETWEEN 3232235776 AND 3232236031` selects `192.168.1.0/24`. Conversion back to text: [exporter guide](NetworkInspector.Exporters/EXPORTER_GUIDE.md) § 12.3, Address values. CSV, JSON, and Text keep the notation |
| An export that relied on the frame bytes (`ExportContent.FrameBytes` was true by default: DuckDB, Parquet, PBF Columnar) | `FrameBytes` is false by default in every exporter; set `FrameBytes = true` (`WithContent(DuckDbExporter.DefaultContent with { FrameBytes = true })`) or pass `frames=true` on the CLI (`-f duckdb:frames=true`). The field tree already holds the parsed bytes of every layer, so a default export is smaller |
| `WithContent` of CSV, JSON, Text, or the standard PBF layout refused `FrameBytes = true` | JSON, Text, and both PBF layouts accept it; CSV takes the frame as a column (`WithColumn(CsvColumnKind.FrameBytes)`) and still refuses the content member, naming the column kind |
| A Parquet dataset read by a tool without Zstandard support (the library default was Snappy) | Parquet files are written with Zstandard at the optimal level by default; export with `-f parquet:compression=snappy` (or `WithCompression(ParquetCompression.Snappy)`) for the former codec |
| A CSV export with an ASCII letter, a digit, or one of `-+.:` as the delimiter (`WithDelimiter`, `csv:delimiter=`) | The delimiter is refused with a message that names the set: such a character occurs in the unquoted number, timestamp, and hex cells and would split them, so the file was corrupt; use `,`, `;`, a tab, `\|`, or another character |
| `WithCancellationToken(token: …)` of the CSV, JSON, and Text builders | The parameter is `cancellationToken`, like every other builder; only a call with the named argument `token:` changes |
| A DuckDB export opened by a DuckDB older than 1.5 | The file is written with storage version `v1.5.0` by default and an older DuckDB refuses it; export with `storageVersion=v1.0.0` (or the version of that DuckDB, for example `-f duckdb:storageVersion=v1.2.0`), or `WithStorageVersion` in code |
| A protocol that binds a buffer with `MutField.BindParseBuffer` (returned an empty slice on failure) | `MutField.TryBindBuffer(buffer, out bound, out BufferBindFailure failure)`: the only bind, it returns `false` with `TableFull` (255 buffers) or `Sealed` and stores nothing then. It has no limit that a caller could omit; the packet knows no protocol. A protocol that derives bytes from untrusted input reads `MutField.BoundBytes` (the sum of all bound bytes) and applies its own total before it binds (`DerivedBytesLimit.TryBind` does it for the built-in protocols) |
| `MutField.TryBindDerivedBuffer` and `DerivedBindFailure` (never released) | Removed with `BindParseBuffer`; use `TryBindBuffer` and, for a per-packet total, `BoundBytes` |
| `Packet.TryGetNextFieldValue(id, ref cookie, out value, materialize)` | Removed: `Packet.TryGetNextField(id, ref cookie, out Field field, materialize)` returns the field; read the value with `ref readonly FieldValue value = ref field.Value;` (no 32-byte copy). `Packet.TryGetFieldValue` stays for the first occurrence |
| A dispatch with `TryCallNextProtocolU64`, `TryCallNextProtocolString`, `TryCallNextProtocolBytes`, `TryCallNextProtocolBool`, or `TryCallNextProtocolAny` on a table of another key type | An error result that names the table and both key types; it read as `NotDispatched` (no protocol for the key) before |
| A packet with many decoded HTTP bodies, unmasked or inflated WebSocket payloads, or reassembled SOME/IP-TP messages beyond 256 MiB (SOME/IP-TP: 64 MiB) | The body, payload, or message that passes the total is not parsed and `packet.error` names `http.max_derived_bytes_per_packet`, `ws.max_derived_bytes_per_packet`, or `someip.tp_max_derived_bytes_per_packet`; raise the setting if the capture needs it. The total counts every byte bound to the packet when the protocol binds, whichever protocol bound it (the TCP PDUs of the same packet included), not only the bytes of that protocol; because of that the minimum of the three totals is 2 KiB (a smaller total would refuse a body whenever the PDU or the reassembled datagram alone passes it) |
| A plugin built against 0.19.0 | Rebuild it against 0.20.0: Core changed public signatures (`ref readonly` field properties, `IFieldObserver.EndPacket`), so an old plugin fails when its code runs |

### Exporter rework: exports parse only what they write, batch writing on a second thread

**Field observers get what a parse without field tree needs.** `IFieldObserver.EndPacket(id, complete)` is called once for
every `BeginPacket` that ran, before the packet is sealed (a required member: every observer implements it, and an observer
without per-packet state leaves the body empty); `FieldVisit.CustomText` is a `ref readonly LazyString` to the text set at append (the field's own slot in a parse with tree, so a deferred
text evaluated through it is cached for the tree and later readers); `ParseObserver.DisplayText` makes dissectors build custom
text and gated custom representations for the fields of a tree-free parse; `FieldWatch.ForExtraction(stack, ids)` accepts the
ids plus every field of their owning protocols, so a field inside a lazy container outside its index group is no longer missed.
`FilterObserver.ExtractionWatch` and `FilterObserver.ParseDemand` replace the internal owner-expanding watch.

**One parse for all consumers.** `ParseDemand`, `IParseDemandSource`, and `ParsePlan` let an exporter, a filter, and a value cache
state what they need (nothing, a parse without field tree, a field tree) and take the least parse work that serves all of them.
`ParsePlan.ToString()` describes the choice in one line.

**Custom text is final at append.** `MutField.SetCustomText`, `AppendCustomText`, and `ClearCustomText` are discouraged and now
throw `InvalidOperationException` after the packet is sealed (a sealed packet is read by other threads and the text store is
not synchronized). The SOME/IP array and union texts are set at append, so a tree-free export shows the same text as the field
tree; an empty union inside an array keeps its element prefix (`[2] union X (empty)`).

**DuckDB, Parquet, PBF, and BLF write on a writer thread.** A full batch is encoded, compressed, and written by a thread named
`"{format} export writer"` while the caller fills the next batch (`ExportWriteMode.Background`, the default); the new
`WithWriteMode(ExportWriteMode.Synchronous)` keeps every write on the calling thread. Memory stays bounded by two batches. A
batch that fails to write is reported one batch later in background mode (at the latest by `OnFinish`) and by the completing
call in synchronous mode; its packets leave `WrittenCount` and count as skipped. Batch sizes are validated with a message that
names the range (`1`–`int.MaxValue` packets, `1`–`long.MaxValue` bytes); `BlfExporter.Builder.WithMaxContainerSize` sets the BLF
container size (64 KiB – 64 MiB, default 10 MiB). Parquet writes value columns from pooled arrays (no array per column and flush),
PBF writes `Bytes` values, frame bytes, and address values straight from their memory (no array per value), and `ByteSlab` is now
`BatchByteArena` with the allocator lifetime models documented at the three allocator types.

**Exports write what you ask for, and parse only what that needs.** Every field exporter (CSV, JSON, Text, PBF Standard, PBF
Columnar, Parquet, DuckDB) takes an `ExportContent` (`WithContent`) with a shape: selected fields, all fields, or all fields with
hierarchy. A field that occurs several times in a packet is kept with its `occurrence` (`All`, `First`, or `Last` per field); the
values, types, and custom texts are the same in every shape and from every feed. The exporter states its parse need
(`IParseDemandSource`), and a run parses each frame once with exactly what its consumers need: an export of two fields builds no
field tree (`duckdb-selected` about 291 000 packets/s against about 11 000 for the hierarchy; `csv-selected` about 1.29 million
against about 174 000 for the former column export), `ni convert` without a filter parses nothing, and a filter on plain fields
adds no tree either. A packet the filter rejects is simply never committed, so it leaves no row.

**`ni` chooses the parse work and says so.** `ni export` takes the same options for every format (`fields`, `occurrence`,
`shape`, `info`, `frames`, `buffers`, `text`, `repr`, `separator` for CSV, `writeMode`, `batchPackets`, `batchBytes`, and `containerSize` for
BLF); `--verbose` prints one line such as `parse: fields only, no tree (2 fields, 1 observer)` and, when a filter needs the field
tree (a subtree scope, a protocol-presence term), why the run builds it. An output that received no packet is discarded instead
of left behind empty, and a split is decided after the packet that reached the threshold, so the packets of a split are never
shared between two outputs.

**Sessions run exports as pull-driven jobs.** `SessionExport.TryStart` exports a packet range of a session (any shape, optional
filter) on a job thread through the new `ISessionReader.TryVisitPackets`, which parses a range with your own `ParseOptions`
under one stack lease. Ingest keeps running; `SessionExportJob` reports visited and exported counts and why a job ended early.

**Breaking changes (migration):**

| Change | Migration |
|--------|-----------|
| A caller-owned stream passed to the PBF or BLF exporter (`ToStream`, `ToStdout`) is written by the writer thread | Do not use the stream until `OnFinish` returned, or choose `WithWriteMode(ExportWriteMode.Synchronous)` |
| DuckDB, Parquet, PBF, BLF report a failed batch one batch later (background mode) | Read the counters after `OnFinish`, or choose the synchronous mode for the old timing |
| `MutField.SetCustomText` / `AppendCustomText` / `ClearCustomText` throw after seal | Set the text when appending the field (`AppendWithCustomText`) |
| `WithMaxPacketsPerBlock(0)` / `WithMaxBlockSize(0)` now throw `ArgumentOutOfRangeException` naming the range (was `ThrowIfNegativeOrZero`) | Pass a value of at least 1 |
| `FilterObserver.CreateOwnerExpandingWatch()` (internal) is gone | Use `FilterObserver.ExtractionWatch` |
| `ColumnarDetailFlags`, `WithDetailFlags(…)` on DuckDB, Parquet, and PBF Columnar | `WithContent(new ExportContent { … })`; `IncludeTopology` is `Shape = ExportShape.Hierarchy`, the other flags are `ExportContent` members |
| CSV `WithFieldColumn(name, FieldId, header)`, `CsvColumnKind.Field`, the field members of `CsvColumnDefinition` | `WithContent` with `Shape = SelectedFields` and a `FieldSelection` (the header is the field name); start from `CsvExporter.ContentTemplate`, which is a starting point and not the default: without `WithContent` CSV still writes packet rows, so `DefaultContent` exists on every field exporter except CSV |
| CLI `csv:columns=a;b` | `csv:fields=a;b` (the same names; `name:first` / `name:last` choose the occurrence); `columns` is refused as an unknown option, and the message lists the options, `fields` among them. Custom texts and representations are written as extra columns by default; add `text=false,repr=false` for one column per field as before |
| CSV wrote only the first occurrence of a field | one cell per field with all occurrences joined by `\|` (option `separator`); `csv:fields=ip.src:first` keeps the old result |
| DuckDB `field_{id}` tables, Parquet `field_{id}` files, PBF Columnar field blocks | the second column of a flat shape is `occurrence`, not a node id; the hierarchy shape keeps `node_id` and the topology; new `export_info` table / `export_info.parquet` / PBF header shape; `layout_version` is 1 (the first released layout) |
| PBF files | The format version stays 1 although the layout changed incompatibly (shape code in the header, `occurrence` position column, presence-encoded texts, integer addresses): a reader written for the files of 0.19.0 must read the shape code of the header first (absent means hierarchy) and the new encodings of the columns and fields named in the upgrade notes |
| A packet exporter received only packets with a field tree | an exporter fed by its own observer receives packets without a tree; a packet with neither a tree nor staged fields is skipped with a message that says why |
| `IFieldObserver` implementations | add `EndPacket(id, complete)`, a required member; an observer without per-packet state leaves the body empty, and one that keeps state per packet closes or discards it there |
| `Field.Value`, `Field.CustomText`, `MutField.Value`, `MutField.CustomText`, `FieldValue.CustomRepresentation` return `ref readonly` | Source: reading them is unchanged (`FieldValue v = field.Value;` copies); keep `ref readonly FieldValue v = ref field.Value;` to read repeatedly, and an evaluated deferred text then replaces the deferred object in the field. Expression-tree lambdas over these properties no longer compile (CS8153). Binary: rebuild every plugin against 0.20.0 |
| `LazyString.Lazy(factory)` | builds the string once per call however many copies are read, and allocates a small wrapper besides the delegate; `LazyString.FromRawValue` throws `ArgumentException` for a value `RawValue` cannot return |
| `FieldValue.DataText` and the nested type `FieldValue.DefaultText` | `FieldValue.Data` (a `FieldValueData`): `value.Data.ToString()`, `$"{value.Data}"`, and `value.Data.TryFormat(…)` give the same default text of the data, ignoring the custom representation |

Performance: the profiling tool gained export scenarios that include the parse (`export-*-hierarchy`, `export-*-frames`, the
`-sync` controls, `writer-handoff`) and a recorded baseline in `artifacts/perf/exporter-rework/`.

### SOME/IP: filter names for services, methods, and values

Before, a decoded value was reachable only as `someip.payload.<service>.v<major>.<member>[.in|.out].<path>` with names that
were lower-cased, stripped of characters, and sometimes numbered (`_2`) — names nobody had written — and a service or a method
could not be filtered without a quoted string compare on `someip.service.name`. Now every service, every method, and every value
in a payload is a field whose filter name is built from the names of the service description, unchanged and with their exact case:
`[<prefix>.]<service>.v<major>.<member>[.req|.resp].<path>`.

```text
ClimateControl.v2                                         every message of the service, version 2
ClimateControl.v2.SetTemperature                          every message of the method
ClimateControl.v2.SetTemperature && someip.msgtype == 0x80      the responses of the method
ClimateControl.v2.SetTemperature.req.request.zone == 7    a value of the request
```

- **Names.** A name starts with an ASCII letter or an underscore and continues with letters, digits, and underscores. The
  direction `req` or `resp` appears for methods and for the getter and setter of a field; events and notifiers have none. The
  filter input completes all of them. `ui_name` (service, member, parameter, member of a type, bit) is the display text and defaults
  to the name; `filter_name` is gone.
- **A broken name is one warning and the entry is skipped, nothing is renamed.** An invalid or repeated service is skipped; an
  invalid or repeated member is not registered (its messages show the method as unknown); an invalid or repeated parameter,
  structure member, TLV member, or union alternative stops the decode of that payload at its position with a diagnostic that names
  it, and the bytes from there on are `someip.payload.unparsed`; an invalid or repeated bit is left out.
- **`someip.field_prefix`** (default empty) puts a text such as `acme` or `acme.car` in front of every filter name, for users who
  need the names to stay clear of protocols and plugins. An invalid value is reported and not used.
- **The service node and the method node exist on every message of the member** (also an empty request, an error, a segment, or a
  payload another parser took); `someip.payload` is always the raw bytes of a payload that no other parser took, so
  `len(someip.payload) > 100` selects by size with or without a description. A filter on a service or a method is answered from
  the packet index without decoding any payload.
- **A protocol, a field, and a field alias group can no longer share a name.** The three kinds are one namespace in the stack
  builder and the first registration keeps a name: a later `RegisterProtocol`, `RegisterField`, `RegisterFieldInGroup`, or
  `RegisterFieldAliasGroup` with a name that another kind holds throws `DuplicateNameRegistrationException`, whose new
  `HolderKind` (`RegistrationHolderKind`) is `Protocol`, `Field`, or `FieldAliasGroup`. Before, the filter resolved such a name to one holder by a fixed
  order and the other one silently stopped working. A protocol's own container field may still carry the protocol's name
  (protocol `someip`, field `someip`). A SOME/IP name that another component holds skips the service, or else the member, with one
  warning that names the name and its holder.

### DuckDB export

- **Every topology node has a name.** Protocols and groups get a catalog row without a table (`table_name` is `NULL`,
  `field_type` is 0), so the tree of a packet can be rebuilt with the query of the README; `topology.custom_text` holds the display
  line of a structure node (for example the summary of a protocol layer). The Parquet catalog has the same nullable `table_name`.
- **A failing last batch no longer loses the catalog.** `OnFinish` always completes the catalog and counts a lost batch once:
  `WrittenCount` equals the rows in `packets`, `SkippedCount` the lost packets.
- **A rejected packet leaves no trace.** A packet the batch rejects (for example a value it cannot store) is rolled back with its
  catalog rows and its frame bytes, so a batch never holds half a packet.
- **No byte array per frame and per bytes value.** Frame bytes and `Bytes` values are copied once into pooled chunks
  (`BatchByteArena`), so a warm export allocates nothing for them.
- Flush thresholds (`WithMaxPacketsPerBlock`, `WithMaxBlockSize`) are labeled secure by default and refuse a value outside their
  range with a message that names it.

### Packet and frame ids convert implicitly from `int`

- **`PacketId id = 7;` and `source.FrameById(7)` compile.** `PacketId` and `FrameId` gain `implicit operator` from `int`
  (the other direction existed already), so the plain index a caller has no longer needs `new PacketId(index)` /
  `new FrameId(index)`: `Packet.TryParse(nextId, stack, frame, in options, out packet, out failure)`.
  The conversion runs the same range check as the constructor, so a value below `-1` or above `ArrayIndexIdRange.MaxValue`
  throws `ArgumentOutOfRangeException` at the conversion, and `-1` is `Invalid`. `new PacketId(int)` still works.
- **Comparing an id with an `int` is now an id comparison.** `id == 5` and `id < count` convert the `int` side to the id type
  (the user-defined operators of the id win over the predefined `int` operators), so an out-of-range `int` throws instead of
  comparing as a number. An id still converts to `int` for indexing and arithmetic.

### A field prints its display line

- **`field.ToString()`, `$"{field}"`, and `TryFormat` give the display line.** `Field` and `MutField` implement `ISpanFormattable` and
  `IUtf8SpanFormattable`, like `FieldValue`. The line is the custom text alone when a dissector set one
  (also an empty one); the UI name for a field without a value; otherwise the UI name, `: `, and the value's default string.
  `FieldValue.ToString()` stays the value part, so the parts (`FieldInfo.UiName`, `Value`, `Value.Data`,
  `Value.CustomRepresentation`, `CustomText`) still build an own line. Before, `ToString()` of a field printed the type name. The
  members never throw: a default field gives the empty line, and every cursor of a skip-tree packet except its root shows its
  label alone. A field id that the stack does not know (no `FieldInfo` at all) has no label: its line is the value part alone (no
  label, no `: `).

### Custom texts in the exports

- **A custom text and a custom representation are written only when a dissector set one, and an empty one is not an absent
  one.** DuckDB and Parquet write NULL for an absent text and `''` for an empty one, PBF Standard writes field 6 / 7 only for a set
  text (a zero-length field for an empty one), PBF Columnar presence-encodes its text columns (absent rows are runs, an empty text
  is an entry), JSON writes the key only for a set text, and CSV writes an empty unquoted cell for an absent text and `""` for an
  empty one (one occurrence per cell; a wide cell that joins several occurrences cannot show the difference). Breaking: a reader of
  the PBF Columnar columns must walk the entries (see the upgrade note). The rule that rebuilds a display line from these parts is
  in the [exporter guide](NetworkInspector.Exporters/EXPORTER_GUIDE.md) § 12.3 and in the README of every field exporter.
- **The Text export writes the display line of every field.** A custom text is the whole line (before, the UI name was written in
  front of it, so a text that already held the label showed it twice), a field without a value shows its UI name, and every other
  field shows UI name, `: `, and the custom representation or the default text; bytes are upper-case hex everywhere (before:
  lower case). A flat shape writes `name=<display line>`. Breaking for anything that parsed the old lines.
- **Every format keeps the text of a protocol layer.** The custom text of a node without a value (`Ethernet II, Src: …`) was kept by
  DuckDB, PBF Standard, CSV, JSON, and Text but not by Parquet and PBF Columnar, so a reader of those two showed the UI name.
  Now `topology.parquet` has the nullable string column `custom_text` and the PBF Columnar topology message has the
  presence-encoded text column in field 5 (both only with `CustomText`; null or an absent row for a value node and for a node whose
  dissector set no text). A reader rebuilds the same layer lines as the Text export. The tree-free shapes have no layers.
- **The Text export escapes C1 controls and the backslash.** A value with U+0080–U+009F (U+009B is a control sequence introducer on
  terminals that honor C1) is written as `\u009b`, and a backslash as `\\`, so a literal `\n` in a value no longer looks like an
  escaped line feed. Breaking for anything that read a backslash verbatim from a Text export.
- **A JSON tree export honors `Info = false`.** The tree styles (compact, pretty, array) wrote `info` (`IN`) whatever the content
  said; now the key is left out when `Info` is off. The Text exporter has no info line and ignores the member.

### Addresses are integers in the binary formats

- **DuckDB, Parquet, PBF Standard, and PBF Columnar store IPv4, MAC, EUI-64, IPv6, and UUID values as unsigned integers**, the
  big-endian reading of the address bytes, so the numeric order is the address order and a subnet is a range query
  (`WHERE value BETWEEN 3232235776 AND 3232236031`). DuckDB: `UINTEGER`, `UBIGINT`, `UBIGINT`, `UHUGEINT`, and the native `UUID`;
  Parquet: `UINT_32`, `UINT_64`, `UINT_64`, and the two `UINT_64` halves `value_hi` and `value_lo` for IPv6 and UUID; PBF Standard:
  field 5 fixed32, varint, fixed64, and fixed64 plus field 11; PBF Columnar: packed fixed-width columns 19, 20, and 21. The
  PBF encodings are never larger than the length-delimited bytes they replace (an IPv4 value in a Standard record is 5 bytes instead
  of 6; a Columnar row is 4 instead of 6).
  CSV, JSON, and Text keep the readable notation. The exporter guide ([§ 12.3](NetworkInspector.Exporters/EXPORTER_GUIDE.md), Address
  values) lists how a reader turns each integer back into the display text. Breaking for readers of the old byte forms (see the
  upgrade note).
- **`layout_version` is 1.** 0.20.0 is the first release that writes it, so the layout of the new exports is its first version.
  The PBF format version stays 1 although the PBF layout changed incompatibly.
- **DuckDB writes IPv6 values without a heap object per value.** The appender of DuckDB.NET takes a 128-bit integer only as a
  `BigInteger`; the exporter appends the two 64-bit halves to a temporary staging table and moves each batch into the field table
  with one `INSERT … SELECT` inside the batch transaction, so a failed batch still rolls back as a whole.

### Frame bytes are opt-in in every packet exporter

- **A default export no longer copies the frame of every packet.** The field tree is the leading content of an export and already
  holds the parsed bytes of every layer, so `ExportContent.FrameBytes` is `false` by default in DuckDB, Parquet, and PBF Columnar
  (it was `true`). The default files are smaller by the size of the captured frames. Breaking for a reader that expected the
  `frame_bytes` column or the PBF column 13 (see the upgrade note).
- **Every packet exporter can write the frame on request** (`FrameBytes = true`, CLI `frames=true`): DuckDB `packets.frame_bytes`
  and Parquet `frame_bytes` (an empty frame is an empty value, not NULL), PBF Columnar column 13, **PBF Standard** packet field 6,
  **JSON** the key `frame_bytes` in every style and shape (standard Base64 with padding), **CSV** the column
  `CsvColumnKind.FrameBytes` (upper-case hex without separators; packet rows and the selected-fields layout; the all-fields and
  hierarchy layouts refuse it, also as `csv:shape=all,frames=true`), and **Text** a hex dump `Frame bytes (n):` after the lines of
  each packet (16 bytes per line, upper-case hex, no ASCII column). The option `frames` is registered for all of them and
  defaults to `false`.
- **No measured export configuration grew.** Measured on a synthetic sample of 20 000 identical 512-byte IPv6/UDP frames, the default
  Parquet dataset shrank from 7,384,267 to 1,961,128 bytes (no frame copy, Zstandard instead of Snappy), the default DuckDB file
  from 31,731,712 to 29,634,560 bytes, the default PBF Columnar file from 849,202 to 793,496 bytes, and the default Text output by
  2,000,000 bytes; the CSV and JSON outputs kept their size to the byte. Because every sample frame carries the same bytes, the
  numbers show that nothing got larger, not how much a real capture shrinks.

### Additional packet buffers in every packet exporter

- **A packet exporter can write the bytes that protocols attach to a packet** (`ExportContent.Buffers = true`, CLI `buffers=true`,
  off by default): the datagram an IPv4 or IPv6 fragment completes, the PDU a TCP stream completes, a SOME/IP-TP message, a decoded
  (dechunked or inflated) HTTP body, an unmasked or inflated WebSocket payload. Each buffer is written with its index (1 to 255;
  index 0 is the frame): DuckDB the table `packet_buffers(packet_id, buffer_index UTINYINT, bytes BLOB)`, Parquet the file
  `packet_buffers.parquet`, **PBF Columnar** the block field 16, **PBF Standard** the repeated packet field 7, **JSON** the key
  `buffers` (`[{"index":1,"bytes":"<Base64>"}]`, in every style and shape), **CSV** the column `CsvColumnKind.Buffers`
  (`<index>:<HEX>` records joined by `;`; packet rows and the selected-fields layout only, refused next to the all-fields and
  hierarchy layouts, also as `csv:shape=all,buffers=true`), and **Text** a block `Buffer i (n):` with a hex dump per buffer. A packet
  without additional buffers has no record, and a bound empty buffer is an empty value. The frame exporters (PCAPNG, BLF, ASC) have
  no such option.
- **The field tree stays the leading content**: the field tables, the topology, the catalog, and the protocols of an export are the
  same with `frames` and `buffers` on and off. A buffer can hold decoded content that the frame does not show in clear and can be
  much larger than the frames; the estimate of a batch counts the buffers, so `batchBytes` bounds the memory they take.

### DuckDB storage version

- **The DuckDB file format is chosen, never the library default.** `DuckDbExporter.Builder.WithStorageVersion(DuckDbStorageVersion)` and
  the CLI option `duckdb:storageVersion=v1.0.0|v1.1.0|v1.2.0|v1.3.0|v1.4.0|v1.5.0` (enum members `V1Dot0` to `V1Dot5`) set DuckDB's
  `storage_compatibility_version` when the file is created. The default is `v1.5.0` (`DuckDbExporter.DefaultStorageVersion`), so a file needs DuckDB 1.5 or later to open;
  an older reader needs `storageVersion=v1.0.0` (opens in DuckDB 1.0 and later) or the version of its release. An undefined
  enum value throws `ArgumentOutOfRangeException` that lists the six texts, and a CLI value outside them is refused with the allowed
  values before any file is created. There is no compaction or copy option: the export only appends, and it ends with the checkpoint.

### Parquet compression

- **Every Parquet file is compressed with a codec the exporter chooses, never the library default.** The default is Zstandard at the
  optimal level (`ParquetExporter.DefaultCompression`, `DefaultCompressionLevel`); Parquet.Net would write Snappy.
  `Builder.WithCompression(codec, level)` and the CLI options `parquet:compression=none|snappy|gzip|brotli|lz4|zstd` and
  `compressionLevel=fastest|optimal|smallest` set the codec and the level on every writer of the dataset (`packets`,
  `packet_buffers`, `topology`, `catalog`, `protocols`, `export_info`, and every field file). `lz4` is written as the `LZ4_RAW` codec of the
  Parquet specification (a reader reports `LZ4_RAW`); `brotli` is not read by every tool. An undefined enum value throws
  `ArgumentOutOfRangeException` that lists the allowed values, and a CLI value outside the list is refused with the allowed values before
  any file is created. A reader that predates Zstandard needs `compression=snappy` or `gzip`.

### Fixed

- **JSON and Text honored `text` and `repr` only in the flat shapes.** The JSON tree styles (`Pretty`, `Array`, `Compact`)
  wrote `custom_text` and `custom_representation` whatever the content said, and the Text tree wrote the custom text always; they
  now leave a switched-off text out and do not read it. A CSV export wrote an empty text as an empty cell, the same as an absent
  one; it now writes `""`.
- **The decoded HTTP body and the unmasked or inflated WebSocket payload were not among the packet's buffers.** HTTP handed the
  dechunked and/or inflated body, and WebSocket the unmasked and/or inflated payload, to the nested protocol as a fresh array
  that is not a slice of any packet buffer. A stateful nested protocol then refused it ("Parse data is not a slice of this
  packet's buffers"), and `Packet.Buffer(i)` did not show the bytes. Both protocols now bind the derived bytes once before the
  nested dispatch, so `Packet.BufferCount` is one higher for such a packet (an undecoded body and an unmasked, uncompressed
  frame add nothing). An empty decoded body is not dispatched. A packet that already holds 255 additional buffers reports
  `packet.error` with a message that names the limit (`Decoded HTTP body cannot be parsed further: …` and `Unmasked or
  decompressed WebSocket payload cannot be parsed further: …`) instead of parsing the payload; every masked frame takes one
  buffer, so a packet with more than 255 masked frames reports it at the first frame beyond that and does not dispatch the later
  ones. The bound bytes stay alive as long as the packet and one packet can complete many messages, so HTTP, WebSocket, and
  SOME/IP-TP each bound the sum of the bytes bound to one packet (all protocols together) when they bind, with a setting of
  their own, next to their per-item limit:
  `http.max_derived_bytes_per_packet` and `ws.max_derived_bytes_per_packet` (default 256 MiB each, four times the per-item
  default, 2 KiB to 128 GiB) and `someip.tp_max_derived_bytes_per_packet` (default 64 MiB, the buffered-bytes default, 2 KiB to
  16 GiB). The body, payload, or message that would pass the total is not parsed, `packet.error` names the setting and says it
  is the total per packet, and the later payloads of the packet are not dispatched. The per-item limits are unchanged
  (`http.max_decompressed_bytes`, `ws.max_decompressed_bytes`, `someip.tp_max_message_size`: a larger item stays undecoded or is
  refused by its own field). Unmasked, uncompressed payloads and undecoded bodies bind nothing and do not count. The protocol
  guide (§22.4) states the rule for dissector authors. A buffer export (`buffers=true`) lists these bytes.
- **A file written on the first nine days of a month read back with every timestamp 0 (ASC).** The header date pads a one-digit
  day with a blank (`Sun Nov  1 10:00:00.250 2026`); the reader demanded two digits for the day, so the start time stayed 0.
  It now reads a one-digit day with and without milliseconds, in the 24-hour and the 12-hour style.
- **The BLF exporter allocated about 0.5 MiB per export on its writer thread.** The first container compressed on the new thread
  grew its output buffer from an empty per-thread pool cache; the buffer is now rented on the calling thread at the container
  size, where the pool has the arrays (see the exporter guide, §11.7). With compression the exporter holds a buffer of the
  container size for the compressed output besides the two containers.
- **The BLF exporter wrote a CAN FD or CAN XL frame on a channel above 255 on another channel.** The objects store the channel in
  one byte, so channel 300 was written as 44. Such a frame is now skipped as `MalformedData` with a message that names the limit.
- **The BLF exporter cut a CAN FD frame that declared more than 64 data bytes to 64 bytes.** The frame is corrupt; it is now
  skipped as `MalformedData` instead of becoming a plausible 64-byte frame.
- **The ASC exporter repaired a corrupt or cut CAN payload count without a word.** A CAN FD frame that declared more than 64 data
  bytes, or a classic frame that declared more than 8, was written with its count cut to the maximum; a frame that declared
  more bytes than it carried was written with the bytes present. A count above the maximum is now skipped as `MalformedData`
  with a message that names the declared count and the limit, like the BLF exporter does for CAN FD. A frame cut by a snap length
  is still written with the bytes present, and the first such frame now raises one advisory `ItemSkipped` event
  (`MalformedData`, not counted as skipped) that names the declared and the present bytes.
- **The ASC exporter repaired a corrupt or cut LIN data length without a word.** A LIN frame that declared more than 8 data
  bytes was written with 8, and a frame that declared more bytes than it carried was written with the bytes present. A length
  above 8 is now skipped as `MalformedData` with a message that names the declared length and the limit, like for CAN. A frame cut
  by a snap length is still written with the bytes present, and the first such LIN frame now raises one advisory `ItemSkipped`
  event (`MalformedData`, not counted as skipped) that names the declared and the present bytes. A well-formed frame is unchanged.
- **The ASC exporter reported every write exception as `IoError`.** A failure of the line writer that is not an `IOException`
  is now `SerializationError`, like in the other exporters.
- **A strict BLF export reported one frame too many.** When the synchronous write of a container failed, the call that
  completed the container returned `true`; it now returns `false`. A write failure that is not an I/O failure is reported as
  `SerializationError`, not `IoError`.
- **`BlfExporter.Builder.WithCompressionLevel` accepted any number.** `(BlfCompressionLevel)7` became the default level without a
  message; it now throws `ArgumentOutOfRangeException`.
- **A CSV export with the apostrophe as delimiter shifted the columns of every neutralized cell.** With formula neutralization on
  (the default), a text cell such as `=1` was written as `'=1`; the added apostrophe is the delimiter, so readers saw an extra
  empty column. Such a cell is now quoted (`"'=1"`).
- **`CsvExporter.Builder.WithColumn` accepted a `CsvColumnKind` that is not defined.** `(CsvColumnKind)9` added a column with
  the header `9` and an empty cell on every row; it now throws `ArgumentOutOfRangeException` that names the defined kinds.
- **A CSV export reported a failed write of the output as a serialization error.** A packet whose rows could not be written
  because the output threw an `IOException` (a full disk, a closed pipe) raised `ItemSkipped` with `SerializationError`; it is now
  `IoError`, like in the other exporters.
- **A compact JSON export that spanned a session restart named the fields of the second stack with the names of the first.** The
  compact format writes a field name once per document and refers to it by field id afterwards, and field ids are dense per
  stack, so id 17 names another field after a restart. `JsonExporter` now refuses a packet of another stack than its first
  written packet's with `ExportErrorKind.StackMismatch`; the packets written before stay a valid document. Pretty, Array, and the
  flat shapes write the name of every field and are not affected.
- **The text export at its default level `standard` (and at `summary`) printed hardly more than the packet header.** A protocol
  layer (`frame`, `eth`, `ip`, `udp`, …) carries its raw bytes as a `Bytes` value, and the detail levels dropped every `Bytes`
  field together with its subtree, so the default output had no protocols. A protocol layer now stays visible below `full` as
  `Label: display text` without hex, `standard` goes on with its value fields, and `summary` writes one line per layer. Only a
  `Bytes` field without children, such as a payload, is still left out below `full`. `full` is unchanged. The "Known issue"
  notes about `text:level=full` are gone from the READMEs.
- **A text export wrote control characters of a capture unescaped.** A line feed in a DNS name or an HTTP header forged
  `Packet N` lines in logs, and an escape character reached the terminal of a text export to standard output. The C0 controls and
  DEL in field values and display texts are now written as `\n`, `\r`, `\t`, or `\xHH`; an escape counts with its escaped width
  toward `truncate`. Printable text, including non-ASCII, is unchanged.
- **A text export reported a failed write of the output as a serialization error.** An `IOException` now raises `ItemSkipped`
  with `IoError`, like in the other exporters.
- **The text, JSON, and CSV exports reported a hierarchy packet without a field tree differently from the other exporters.** A
  packet parsed with `FieldTreeMode.Skip` was reported as `ExportErrorKind.Other` (CSV with its own message). The Text, JSON, and
  CSV exporters now report it like DuckDB, Parquet, and PBF: skipped and counted, `ItemSkipped` with
  `ExportErrorKind.SerializationError` and the message `Skip packets cannot be exported (HasFieldTree is false).`, no exception.
- **`TextExporter.Builder.WithDetailLevel` accepted any number.** `(TextDetailLevel)7` behaved like `Full` without a message; it
  now throws `ArgumentOutOfRangeException`.
- **A PCAPNG interface with a very long name lost every frame, and other unusable interface metadata vanished without a word.**
  An `if_name` above 65 535 UTF-8 bytes made the interface description fail again for every frame of that interface (one
  `ItemSkipped` per frame, no frame written). A longer description and a negative, mistyped, or oversized option were dropped
  silently. Such metadata is now left out (never truncated), the frames are written, and one advisory `ItemSkipped` event
  (`SerializationError`, not counted as skipped) per interface names the options that were left out.
- **A PCAPNG export cut frames at the snap length without telling the caller.** The first frame above the snap length (262 144
  bytes by default) now raises one advisory `ItemSkipped` event that names the snap length and `WithSnapLength`, and the new
  `PcapngExporter.TruncatedFrameCount` counts all cut frames.
- **`PcapngExporter.Builder.WithHardware`, `WithOs`, `WithApplication`, and `WithComment` accepted a text the format cannot
  hold.** A text above 65 535 UTF-8 bytes ended the export with a failed start at the first frame; the setter now throws
  `ArgumentException`, and the `comment` option of the PCAPNG export reports it as an invalid option.
- **A packet whose parse ended in an error of a nested protocol lost the error and the nested parse when it was parsed again.**
  The TCP layer recorded the reassembled messages of such a packet with the dispatch mode "nothing dispatched", so a view, a
  filter, or a session that parsed the packet again showed no `packet.error` and none of the messages that had parsed before the
  error (for example after HTTP refused a body because of `http.max_derived_bytes_per_packet`). The mode of an error exit is now
  recorded, and the second parse equals the first.

### Dependencies

- `DuckDB.NET.Data.Full` 1.5.5 → 1.5.6.1.

### Contributors

- The commit-message workflow and the instructions state that a commit message, `CHANGELOG.md`, and review text carry no
  attribution trailer and no tool name: the person who commits is the only author.
- `NetworkInspector.Profiling` measures the exporters with the parse included (`export-*-hierarchy`, `export-*-selected`,
  `export-*-selected-tree`, `export-*-frames`) and has a `-sync` control next to every writer-thread scenario; compare a change
  with `--ab <baseline-exe> --repeat <n> --set <names>` against a frozen baseline executable. `--write-export-sizes <dir>
  --out <csv> [--frames <n>]` exports a fixed sample in every configuration and records the bytes of each, and
  `--compare-export-sizes <beforeCsv> <afterCsv> --out <md>` reports the change per configuration and exits 1 when one
  grew or is missing.

---

## [0.19.0] — Plugins for `ni`, reference-grade TCP, TLS, HTTP/2, and SOME/IP analysis, and restarts you can steer

Delta since 0.18.0. Version is `0.19.0` in `Directory.Build.props`.

**NetworkInspector can now be extended without changing it.** A plugin is an ordinary .NET class library with one entry
class. `ni` loads it from the folders in the application setting `plugins.paths`, and every command uses what it
contributes: a plugin protocol is decoded and filterable, a plugin source is an input of `ni convert` and `ni export`, a
plugin format is an output, and a plugin setting is listed and changed with `ni settings`. The standard protocols, the
file and random sources, and the nine export formats run on the same contract as four built-in plugins, so a plugin can do
whatever the built-ins do. Three packages carry the plugin system: `NetworkInspector.Plugins` (the contract),
`NetworkInspector.Plugins.Loader` (find, load, start, and stop plugins in any application), and
`NetworkInspector.BuiltInPlugins`. `ni` also gained settings profiles (`ni settings`, `ni profile`, `--profile`), the CSV
format, and `--overwrite`.

**The protocol stack analyses traffic the way the reference does.** TCP analysis is rewritten on an ordered list of
unacknowledged segments (lost, out-of-order, retransmitted, and spurious segments, duplicate and partial ACKs, bytes in
flight, connection state, completeness), TLS records and HTTP/2 frames are reassembled across segments with a stateful
HPACK decoder, SOME/IP is rewritten with typed payloads from a service description, service discovery, SOME/IP-TP
reassembly, end-to-end protection, and method timing, and ICMP, ICMPv6 (Neighbor Discovery, MLDv2), and ARP decode
everything their messages carry. Fragmenting protocols share one bounded `FragmentReassembler<TKey>`.

**Sessions make a restart observable and controllable.** A restart is a generation change (`ISessionReader.Generation`),
`TryRestart` takes options (what happens to running jobs), returns a report, and raises an event, and a restart that fails
leaves the session `Faulted` instead of resuming with inconsistent ids. The `ZeroAlloc` dependency is gone; the fixed
headers of IPv4, IPv6, TCP, UDP, VLAN, BLF, and PCAPNG are decoded by hand and faster.

### Highlights

| Area | What you get | Start here |
| --- | --- | --- |
| Plugins | Protocols, sources, formats, and settings as a DLL that `ni` loads | [Plugin guide](docs/plugins/guide.md) |
| Own host | Load the same plugins in your application | [Loader README](NetworkInspector.Plugins.Loader/README.md) |
| CLI | `ni plugins`, `ni settings`, `ni profile`, `--profile`, CSV, `--overwrite` | [CLI README](NetworkInspector.CLI/README.md) |
| TCP, TLS, HTTP/2 | Reference-grade analysis and reassembly | `tcp.analysis.*`, `tcp.completeness` |
| SOME/IP | Typed payloads, SD, TP, E2E, method timing | `someip.*`, `Schemas/someip-config.schema.json` |
| ICMP, ICMPv6, ARP | Complete message decoding, common field names | `icmp.*`, `icmpv6.*`, `arp.*` |
| Sessions | Restart generations, options, reports, `Faulted` | [Session guide](NetworkInspector.Sessions/SESSION_GUIDE.md) |

Try the plugin system with the sample plugin:

```bash
dotnet build samples/Sample.Protocol/Sample.Protocol.csproj -c Release
ni settings set plugins.paths samples/Sample.Protocol/bin/Release/net10.0 --scope application
ni plugins list
ni export "SampleGen:count=5" -o sample.sampletxt -f SampleText
```

### Upgrade notes

Every breaking change is described in detail in the sections below. In short:

| You used | Now |
| --- | --- |
| `ISession.Restart(factory)` | `TryRestart(factory, out report, out failure)` or the overload with `RestartOptions`; a restart ends running stack-bound jobs by default |
| `SessionPhase` switches | Handle the new value `Faulted` |
| Own `ISessionReader`, `ISession`, `IReadOnlySetting` implementations | Add `Generation`, `CurrentStack`, `Fault`, the new `TryGetPacket` overload, `TryRestart`, `Restarted`, the `TryAddJob` overload, and `Activation` |
| `ISession.TryRemoveJob` exceptions | `false` with `JobStillRunning` |
| `DatagramDefragmenter<TKey>` | `FragmentReassembler<TKey>` with `FragmentReassemblyOptions.IPv4` or `.IPv6` |
| `ZeroAlloc` (`LazyString`, `ZA.Lazy`, `FormatTemp`, `ToTempString`) | `NetworkInspector.Core.Fields.LazyString`, `LazyString.FormatLazy`, `Format`, `ToString`, `TryFormat` |
| `LinkType.WiresharkUpperPdu` | `LinkType.UpperPdu` |
| The old `someip.config_file` format, `SomeIpProtocol.UdpPortKey` and `TcpPortKey` | The new format with `schema_version`, `SomeIpRegistration.Register(builder)`, `SomeIpProtocol.DefaultPort` |
| ICMP, ICMPv6, and TCP field names and texts in filters and exports | The new names (listed under Changed and Fixed) |
| `tcp.max_tracked_streams` default 100000 | Default 10000; set it back per profile if you need more |
| CLI settings in the settings base folder | Move them to `<base>/default/`; application settings live in `<base>/application/` |
| `ni` replacing existing outputs | Add `--overwrite` |
| `ExportErrorKind` switches | Handle `StackMismatch` |

### Known limitations

- **Only the core tier exists.** `PluginTier.Host` and `PluginTier.App` are reserved for applications of a higher tier;
  `ni` is a core-tier application, and a plugin that declares a higher tier is listed as `Skipped` and its assembly is not
  loaded.

### Added

- **`SomeIpRegistration`** — the one place where a SOME/IP configuration becomes stack state: 21 `someip.*` settings (the
  configuration file, nine switches, the ports that are never learned, and ten limits with their range and seven texts each),
  `Register(builder)`, `Register(builder, stream)`, `Register(builder, config)` and `TryLoadConfig`. Every problem is a returned
  `SettingsLoadWarning`; a missing or broken file still registers the protocol without names. TCP framing uses
  `someip.tcp_max_message_size` (16 MiB) and `someip.tcp_resync`; a message above the limit is never framed and its drop is
  reported as `tcp.error.reassembly_limit`.
- **`SomeIpSettings`** — the immutable effective settings of the SOME/IP parser.
- **Content-based SOME/IP detection** (`someip.heuristic`, off by default) on `udp.heuristic` and `tcp.heuristic`: a plausible
  header (length of at least 8, protocol version 1, a defined message type) is decoded on any port.
- **Plaintext of an encrypted transport.** A protocol that decrypts TLS or DTLS owns the dispatch table of its transport
  (`tls.port`, `dtls.port`, keyed by the server port) and marks the plaintext it hands on (thread-local `PlaintextHandoff`,
  guarded by the packet id); SOME/IP binds the ports of `tls_ports` and `dtls_ports` in that table and accepts a unit when the
  marker carries a listed port. The TLS and DTLS parsers of this version do not decrypt and register no table, so a configuration
  that lists such ports is reported with one warning per list: the ports have no effect until a decrypting protocol is in the
  stack.
- **`TcpPortCache`** — the thread-local ports of the TCP segment being dispatched, the counterpart of `UdpPortCache`, so an
  application protocol reached without a dispatch key can tell whether it is on one of its ports.
- **SOME/IP service discovery is decoded by the new parser.** The `someip_sd` container is lazy and expands on demand; an eager
  scan announces to the index exactly the groups the expanded tree will hold, including one group per diagnostic, so a filter on a
  diagnostic is answered without opening the message. New: the option runs an entry references (`options_referenced`), the service
  and eventgroup names from the description (`someip_sd.entry.service.name`, `someip_sd.entry.eventgroup.name`), the annotations
  `(ANY)`, `(other service)`, `(infinite)` and `(unknown)`, the entry kind in the type ("Stop Offer Service", "Subscribe
  Eventgroup Nack"), configuration items split into key and value, load balancing, raw bytes for what is not a whole entry or
  option (`someip_sd.entries.raw`, `someip_sd.options.raw`), and the diagnostics `someip_sd.error.*` (13 kinds). The packet info
  lists the kinds of the entries (`SOME/IP-SD [Find] [Offer] (multicast)`). The reserved bits of an eventgroup entry
  (`someip_sd.entry.reserved2`) and the reserved byte of an endpoint option (`someip_sd.option.reserved2`) are shown, and
  configuration items go through the payload text decoder, so a control character from the wire is escaped (`\x1B`) instead of
  reaching a console that prints the tree.
- **A SOME/IP message with the TP flag and fewer than four payload bytes is malformed.** It shows its bytes raw and one
  `someip.tp.error.malformed` that names the shortfall; its bytes are no longer decoded as method parameters.
- **SOME/IP port learning (`someip.learn_sd_ports`, off by default).** UDP endpoints that service discovery announces decode from
  the announcement on and are marked `someip.learned_port`; TCP endpoints, ignored ports (`someip.learn_sd_ports_ignore`), the
  other-service id and withdrawn offers teach nothing. A packet's decision is recorded by its first parse, so a re-parse never
  changes.
- **SOME/IP-TP is reassembled by the Core `FragmentReassembler`.** Segments of a message are collected across packets (key: service,
  method, client, session, base message type, interface version) with alignment 16, first bytes winning on overlap, restart on a second
  segment at offset 0, least-recently-used eviction and the three limits `someip.tp_max_sessions`, `someip.tp_max_message_size` and
  `someip.tp_max_buffered_bytes`. The segment that completes the message shows the payload, `someip.tp.segments` (the contributors
  in offset order), `segment_count`, `reassembled_length` and `partial`; the last segment behind a hole delivers the decodable prefix
  once (`someip.tp.region`, `someip.tp.error.gap`) and a late segment completes the message. New diagnostics: `someip.tp.error.reset`,
  `.overlap`, `.malformed`, `.size_limit`, `.evicted`, `.dropped`.
- **SOME/IP payloads are decoded into typed fields from the service description.** Every usage site of a type is its own
  filterable field (`someip.payload.<service>.v<major>.<member>[.in|.out].<path>`, or the `filter_name` of the site) with the
  type of its value: unsigned and signed integers, floating-point values, booleans, strings, UUIDs; containers carry no value.
  The decode is lazy: a parse records the index group of the member direction and attaches `someip.payload`, and the
  parameters are built when somebody reads them. Covered: base types with byte order and lookup names, strings (UTF-8, ASCII,
  UTF-16BE/LE; control characters and invalid bytes are escaped, one terminating NUL and a byte order mark are removed),
  padding, variable, fixed and nested arrays with element bounds, structures with or without a length field, aliases, TLV
  lists and structures (all eight wire types, tag length instead of inline length, unknown ids as `someip.payload.tlv.unknown`),
  unions and bitfields. Anything that does not fit is a `someip.payload.error` and never an exception; bytes behind the last
  parameter are `someip.payload.unparsed`. `someip.decode_payload` and `someip.show_type_metadata` act; `someip.max_type_depth`
  and `someip.max_payload_nodes` stop a decode with a diagnostic that names the setting and its value.
- **SOME/IP end-to-end protection (profiles 04, 44, 08).** A protected member shows `someip.e2e` with its header fields before
  the parameters, which decode as for an unprotected member. `someip.verify_e2e_crc` (off by default) verifies profiles 04 and 44
  with CRC-32/AUTOSAR over the header bytes (TP flag cleared), the first eight header bytes and the payload behind the header, and
  adds `someip.e2e.crc_calculated` and `someip.e2e.crc_valid`; a segmented message verifies on the segment that completes it. A
  payload shorter than the header and an unknown profile are shown raw with `someip.e2e.error`.
- **SOME/IP method timing (`someip.method_timing`, off by default).** A response shows `someip.timing` with `request_in` and `delay`
  (or `request_missing`); a request shows nothing. Pairing uses service, method, client, session, interface version and capture
  interface (`someip.method_timing_ignore_interface` pairs across interfaces) and takes the latest pending request. A segmented
  request registers with its first segment, a segmented response pairs on the segment that completes it. `someip.timing_max_pending`
  bounds the pending requests; the oldest is forgotten and its response says so. The pair is stored with the response, so a re-parse
  shows what the first parse showed.
- **SOME/IP DTLS detection (`someip.detect_dtls`, off by default).** A datagram on a SOME/IP UDP port that starts with a DTLS
  record header (content type 20 to 63, version 0xFEFC to 0xFEFF, a first record that fits) and is not a plausible SOME/IP message goes
  to the DTLS parser. On UDP, `someip.heuristic` now also requires the first message to fit into the datagram.
- **`HexCase` and a letter-case choice for the hex text of `MacAddress`, `Eui64`, `Uuid`, and `IPv6Address`.** Upper case stays
  the default. `Format(HexCase.Lower)`, `FormatInto(destination, HexCase.Lower)`, and the format specifier `x` (`ToString("x")`,
  `$"{address:x}"`, `TryFormat` with the span, also the UTF-8 overload) write lower case; `X` and the empty format give upper
  case. Another specifier throws `FormatException` instead of being ignored.
- **`icmpv6.nd.error.hop_limit`:** a Neighbor Discovery message whose enclosing IPv6 hop limit is not 255 is reported (RFC 4861
  section 6.1.2).
- **`FragmentReassembler<TKey>`, `FragmentReassemblyOptions`, and `FragmentOutcome`** — one generic, bounded, pooled fragment
  reassembler for every fragmenting protocol. The options choose the limits (open datagrams, total buffered bytes, datagram
  extent, fragments per datagram), the alignment of non-last fragments, the overlap policy (largest duplicate wins, discard
  the datagram, first bytes win), the eviction policy (oldest created, least recently used), restart on offset 0, and the gap
  policy (report the decodable prefix once, then the full datagram). Contributor tags come back in offset order, so a
  completing outcome lists the packets that contributed.
- **`udp.heuristic` table.** UDP tries content-based parsers after no `udp.port` parser consumed the payload; the standard
  stack registers the table empty and parsers add themselves. A parser reached this way reads the datagram's ports through
  the thread-local `UdpPortCache`. The decision is stateless, so a re-parse behaves the same.
- **`tcp.error.resync`.** A TCP stream that skipped bytes to resynchronize its message boundary now shows the number of
  skipped bytes on the segment that carried them (and again on a re-parse). `PayloadDispatchEffect` gained the optional last
  parameter `ResyncSkippedBytes`.
- **Schemas and examples ship in the `NetworkInspector.Protocols` package** under `Schemas/`: the three JSON schemas (PDU
  Transport, Signal Message, SOME/IP) and a compact example for every configuration under `Schemas/examples/` —
  `pdu-transport/pdu_names.json`, `signal-message/can_and_pdu_bindings.json` and `multiplexed.json`, four `someip/`
  examples, and the settings group files of a profile in `profile/`. Before, no schema was packed.
- **`IngestGate` and `IngestScope`** (`NetworkInspector.Core.Protocols`) — the first-parse versus replay decision of a
  stateful protocol in one type: `IsReplay(id)`, `Enter(id)` (a scope whose outermost end raises the watermark, also on an
  exception), and `Watermark`. IPv4, IPv6, TCP, and UDP use it instead of four copies of the watermark and nesting fields;
  their behavior is unchanged.
- **`NetworkInspector.Plugins`** — the core-tier plugin contract: `IPlugin` (entry point found by the pre-scan through its
  own interface list), `IPluginBuilder`, `IPluginContext`, `IPluginLog`, `PluginInfo`, `PluginDependency`,
  `SourceRegistration`/`SourceCreate`/`SourceRequest` for Core `IFrameSource` sources,
  `ExporterRegistration<TListener>`/`ExporterCreate<TListener>`/`ExportRequest` for Core `IFrameListener` and
  `IPacketListener` exporters, and `PluginError`/`PluginErrorCode` for expected failures. Options and settings are Core
  settings; the contract adds registrations and lifecycle only.
- **`samples/Sample.Protocol`** — the tier 1 sample plugin: a protocol on UDP 40000 (`sample.counter`, `sample.gear`,
  `sample.speed`), a `NIS1` heuristic parser on the TCP heuristic table, a post-parser, the `SampleGen` source, the
  `SampleText` exporter, and the application setting `sample.greeting`.
- **`SettingsRegistrar`** has a public, validated constructor, so plugins can register settings into managers they own;
  `default(SettingsRegistrar)` now fails with an `InvalidOperationException` that names the missing manager.
- **`SettingScope`** (`Application`, `Profile`, `Session`) — the one scope enumeration of Core settings.
- **`NetworkInspector.Plugins.Loader`** (new package) — the plugin loader of `ni` and of every application that wants to
  load the same plugins: a metadata-only pre-scan (`System.Reflection.Metadata`; no assembly is loaded to look at it) that finds entry types by the
  plugin interfaces they list, a per-file scan cache keyed by path, length, and last write time, one collectible load
  context per plugin assembly, `PluginRegistry` (stack contributions, plugin settings, source kinds, and export formats with
  one consistent snapshot for readers), `PluginLifecycle` (start in load order and stop in reverse order, each bounded by the
  application settings `plugins.startTimeoutSeconds` and `plugins.stopTimeoutSeconds`), `PluginContext`, and the settings
  helpers `PluginPathsSetting`, `PluginTimeoutSettings`, and `RegistrationOptions`. Every failure of a plugin is a `Failed`
  record with a reason; plugins of a higher tier than the application are `Skipped` and their assemblies are not loaded. A
  plugin built against a newer version of an application assembly (contract, Core, framework) is refused before any of its
  code runs, with a reason that names both versions (`The plugin was built against NetworkInspector.Plugins 0.20.0.0, but
  this application provides 0.19.0.0; build the plugin against 0.19.0.0 or older, or update the application.`); the same
  or an older version runs with the application's copy.
  `ExportTargets` adds the target rules every export runner applies: `TryPrepare` (full path, parent folder, refused overwrite,
  folder-versus-file mix-ups), `TryCheck` (the same rules without deleting anything, for a check before a long run), and
  `DeletePartial` (cleanup of an export that ended without `OnFinish`). The package README shows the whole sequence of
  load, stack build, start, source use, and stop in one compilable program.
- **`NetworkInspector.BuiltInPlugins`** (new package) — the functionality of the application as four core-tier plugins on the
  same contract as external ones, created by `NetworkInspectorBuiltIns.CreateAll()`: `NetworkInspector.StandardProtocols`,
  `NetworkInspector.FileSources` (BLF, PCAPNG, legacy PCAP, ASC), `NetworkInspector.RandomSource`, and
  `NetworkInspector.Exporters` (frames as BLF, PCAPNG, ASC; packets as CSV, JSON, Text, PBF, Parquet, DuckDB). Every
  registration returns the Core source or exporter itself and takes its options as Core settings (for example `scanMode`,
  `errorTolerance`, `preloadBudgetBytes`, `frameSlabBytes`, `timestampTimeZone`, `delimiter`, `columns`, `style`), with the
  defaults of the command line.
- **Core settings: one text form, one JSON form, and problems instead of exceptions.** `SettingValueText.TryParse`/`Format`
  and `SettingValueJson.TryRead`/`Write` convert values for command lines and files; a wrong value is a `SettingProblem`
  (`SettingProblemKind`: `WrongType`, `BelowMinimum`, `AboveMaximum`, `NotFinite`, `UnknownEnum`, `InvalidPath`,
  `UnknownSetting`) with one message that names the setting and the accepted values. `Setting.TryValidate` and
  `Setting.TrySetPendingValue` do not throw for wrong values. `SettingActivation` (`Immediate`, `SessionReset`, `Restart`)
  and `Setting.Activation` say when an application should use a changed value.
- **Core settings: lookup, per-key apply, and merge saves.** `SettingsManager.TryGetSetting` and `FindSimilar`; the per-key
  `ApplyChanges(names)` and `ResetChanges(names)` with the `PendingChanged` event; `SaveChanged(names)` merges single
  keys into the group files under the cross-process folder lock `.ni-settings.lock` (waits up to two seconds, then
  `PersistenceSettingsException`); `Unset(name)`; `Orphans` and `TrySetOrphanValue` for stored values whose plugin is not
  loaded.
- **Core settings: profiles.** `SettingsProfiles` (`List`, `Exists`, `TryCreate`, `TryRename`, `TryDelete`), `ProfileNames`,
  and `StorageNames`: profile names of up to 256 characters (letters, digits, spaces, dots, dashes, underscores); names
  longer than 120 characters get a shortened folder name with a hash and a `.name` file.
- **CLI: `ni plugins list`, `ni settings list|get|set|reset`, `ni profile list|create|rename|delete`.** Plugins are loaded
  from the application setting `plugins.paths`; the commands print one precise line per mistake, with a suggestion for a
  misspelled name or key. Plugin log lines (`<level> <plugin>: <text>`) go to the error output and to `logs/ni.log`
  (10 MiB, 5 files) in the settings base. `plugins.paths` is empty by default, so no foreign code is loaded until you add
  a folder.
- **CLI: CSV export** (`-f csv:delimiter=;,header=false,bom=false,columns=ip.src;udp.dstport`), plugin source kinds
  (`SampleGen:count=10`) and plugin formats, and `--overwrite` for `convert` and `export`.
- **`NetworkInspector.Testing.Traces`** (test support, not packed) — deterministic capture files for tests, built once per
  cache folder and shared by parallel tests and processes: `TraceKit` (`GetAsync(recipe)`), `TraceRecipe`, and the recipes
  `MixedEthernetRecipe`, `CanSignalsRecipe` (with `CanSignalTrace` and `SignalConfigFixture`), `JumboFramesRecipe`,
  `OutOfOrderRecipe`, `RepeatedFailureRecipe`, `SampleProtocolRecipe`, and `LargeRandomRecipe`.
- **Plugin documentation** — [`docs/plugins/guide.md`](docs/plugins/guide.md) (a quick start that builds and runs, project
  setup, entry point rules, contributions, options and settings, lifecycle, build and distribution, registration with
  `plugins.paths`, isolation, security, troubleshooting, and a walkthrough of the sample plugin),
  [`docs/plugins/protocols.md`](docs/plugins/protocols.md) (protocol class, fields, dispatch tables, heuristic parsers,
  post-parsers, stream reassembly, protocol settings, checklist), [`docs/plugins/reference.md`](docs/plugins/reference.md)
  (one entry per contract type with a usage example), and package READMEs for `NetworkInspector.Plugins.Loader` and
  `NetworkInspector.BuiltInPlugins`. The root README lists the two new packages and when you need them.
- **Sessions: a restart is a generation change.** `ISessionReader.Generation` (0 for the constructor stack, plus one per swap;
  one volatile read) and `ISessionReader.CurrentStack`, the immutable `StackView(Stack, Generation)` pair with `IsCurrent`.
  The generation rides on the stack holder that every read already leases, so noticing a restart adds no operation to the
  read path; a poller that reads only `Generation` and `QueriesEnabled` sees stable, in progress, and done.
- **Sessions: `TryRestart` with options, a report, and an event.** `RestartOptions` (`RestartJobPolicy`: `CancelNow`,
  `WaitThenCancel`, `Refuse`; `JobWaitTimeout` 1 s to 1 h, default 30 s; `WaitCancellation`), `RestartReport` (new generation,
  re-parsed packets, jobs waited for and cancelled, listeners whose filter could not be re-bound, durations), and
  `ISession.Restarted` with `RestartNotification`: one queue and one thread per handler (an independent job named
  `restart-event`), so a blocking or throwing handler cannot influence another or the restart.
- **Sessions: jobs declare a binding and carry an end reason.** `JobStackBinding` (`StackBound` is the default of the old
  `TryAddJob`, `Independent` is the opt-in), the `TryAddJob(…, binding, Action<JobContext>, …)` overload with `JobContext`
  (the `StackView` the job started in, the reader, the token), and `JobInfo.Binding`, `Generation`, and `EndReason`
  (`JobEndReason`: `Completed`, `UserCancelled`, `StackReplaced`, `SessionShutdown`, `Failed`), stored before the terminal
  status so a snapshot never sees one without the other.
- **Sessions: a failed restart is a state.** `SessionPhase.Faulted` and `ISessionReader.Fault`: a restart that fails after
  the swap keeps its failure, refuses reads and new work with `SessionFaulted`, keeps ingest parked, and is left by another
  `TryRestart` (ids stay dense, ingest resumes without a gap) or `Shutdown`.
- **Sessions: `TryGetPacket(id, in options, builtFor, recycle, …)`** parses one packet with caller-built `ParseOptions`
  (observers, first protocol, field-tree mode) under the session's stack lease and refuses options built for another
  generation with `OptionsStackMismatch`.
- **`SessionErrorCode`:** `RestartPending`, `RestartFromJob`, `JobsRunning`, `SessionFaulted`, `OptionsStackMismatch`,
  `RestartInProgress`, `RestartOptionOutOfRange` (appended; existing values are unchanged).
- **Exporters: `ExportErrorKind.StackMismatch`.** PBF columnar, Parquet, and DuckDB build their catalog from the first packet's
  stack and now refuse a packet of another stack (reported through `ItemSkipped`, fatal for the export, the earlier rows stay a
  valid dataset) instead of writing field ids that name other fields.
- **Profiling: scenario `session-restart-reparse`** measures the restart itself (re-parsed frames per second over a
  200 000-frame memory source).

### Changed

- **SOME/IP messages are decoded by a new message core.** A unit holds any number of messages (up to
  `someip.max_messages_per_unit`, default 100). The tree adds `someip.msgtype.base` (the message type without the TP and ACK
  flags, so one filter selects a request whether or not it is segmented or acknowledged), the names of the service, the method
  and the client from the service description, the display text `0x1234 (Name)` (`(unknown)` where a description exists but
  does not know the id), and named diagnostics for a length below 8, a message cut off by the data, a protocol version other
  than 1, bytes behind the last message and a header cut short. The ids are shown in upper-case hex. The packet info reads
  `SOME/IP 0xF232 (ClimateControl) REQUEST`, or `SOME/IP (3 messages)` for a bundle.
- **A TCP stream that resynchronizes now delivers the message behind the skipped bytes at once.** The buffer looks for the next
  message again in the same call instead of at the next segment, so a stream that ends right behind a damaged region still
  delivers it. The skipped bytes are reported as before (`tcp.error.resync`).

- **A message that the capture length cut shows `[Unverified]` instead of `[Bad]`** in `icmp.checksum.status` and
  `icmpv6.checksum.status`: the parsers compare the payload length of the enclosing IP header with the message they received.
- **ICMP, ICMPv6 (Neighbor Discovery, Multicast Listener Discovery) and ARP decode what the messages carry.** ICMPv4 and
  ICMPv6 error messages show the next-hop MTU (`icmp.mtu`, `icmpv6.mtu`), the parameter pointer (`icmp.pointer`,
  `icmpv6.pointer`), the RFC 4884 length (`icmp.length`, `icmpv6.length`) and the unused or reserved bytes. The quoted
  datagram shows addresses, protocol, TTL or hop limit and, for quoted TCP, UDP and echo, the ports or the identifier and
  sequence number (`icmp.orig_ip.*`, `icmpv6.orig_ipv6.*`); quoted bytes that do not start with an IP header are shown as
  `data` instead of being dropped, and Source Quench is an error type. ICMPv6 echo payloads are shown as `icmpv6.data`.
  Router Advertisement flags are decoded completely (M, O, H, preference, P, S), the Prefix Information option shows
  the R and P flags, and the Route Information, DNS Search List, PREF64, Captive-Portal, Redirected Header, Advertisement
  Interval, Home Agent, Nonce and RA Flags Extension options are decoded. The link-layer address option follows its
  length (8 bytes MAC, 16 bytes EUI-64, other lengths raw bytes) instead of showing six bytes of any address as a MAC. MLDv2
  queries and reports are decoded (`icmpv6.mld.*`, `icmpv6.mldr.*`) and a query no longer shows its raw response code as a
  delay. A zero-length or truncated option ends the option walk with `icmpv6.nd.error.option_length`. ICMP and ICMPv6 codes
  have display text, the type, code, option, ARP opcode and hardware type tables are complete, and the packet info shows
  echo identifiers, error codes, Neighbor Discovery targets and link-layer addresses. ARP flags follow RFC 5227
  (`arp.isgratuitous` only for requests and replies, new `arp.isannouncement`, `arp.isprobe` excludes gratuitous packets),
  the info text names gratuitous, announcement and probe packets, and the ATM hardware types (16, 19, 21) use the RFC 2225
  layout. The container text of an ICMP or ICMPv6 message names its real length instead of "8 bytes". ICMPv4 Router
  Advertisement (`icmp.num_addrs`, `icmp.addr_entry_size`, `icmp.lifetime`, one `icmp.router_address` and `icmp.pref_level` per
  complete entry), Timestamp Request and Reply (identifier, sequence number and the three `icmp.*_timestamp` fields in
  milliseconds) and Address Mask Request and Reply (identifier, sequence number and `icmp.address_mask`) are decoded; a message
  that the capture cut short shows the fields up to the last complete one and the rest as `icmp.data`. These types no longer
  show their whole body as `icmp.data`.
- **Breaking: field names of ICMP and ICMPv6 follow the common abbreviations.** `icmp.redirect_gw` is `icmp.redir_gw`;
  `icmp.resp_in_ip` and its children are `icmp.orig_ip`; `icmpv6.nd.ra.flags` / `.flag.managed` / `.flag.other` are
  `icmpv6.nd.ra.flag` / `.flag.m` / `.flag.o`; `icmpv6.nd.na.flags` and its flags are `icmpv6.nd.na.flag` and `.flag.r`,
  `.s`, `.o`; `icmpv6.nd.target_address` is split into `icmpv6.nd.ns.target_address`, `icmpv6.nd.na.target_address` and
  `icmpv6.nd.rd.target_address`; `icmpv6.nd.redirect.dst` is `icmpv6.nd.rd.destination_address`; the option fields
  `icmpv6.nd.opt*` are `icmpv6.opt*` (`.len` is `.length`, `.prefix.flag.onlink` and `.auto` are `.prefix.flag.l` and `.a`).
  Filters, exports and value caches that use the old names must change.
- **Allocation: the ICMP, ICMPv6 and ARP parsers no longer box precomputed texts.** Table strings are passed as `LazyString`
  (a bare `string` bound to the generic overload and boxed a copy per field), the container titles and byte counts come from
  shared tables, and Neighbor Discovery addresses are no longer copied into `System.Net.IPAddress` objects; their display text now uses the same upper-case IPv6 format as every other IPv6 text (`Target Address: 2001:DB8::1`).
- **TCP analysis rewritten on an ordered list of unacknowledged segments.** Per direction the tracker remembers the segments
  that are not yet acknowledged (bounded at 10000, allocated on the first data segment) and compares every segment and ACK
  against them with serial-number arithmetic. Result: a gap is only `lost_segment`, a late segment is `out_of_order` (not a
  retransmission), a retransmission names the first transmission (`rto`, `rto_frame`), `spurious_retransmission` and
  `fast_retransmission` are reported next to `retransmission`, duplicate ACKs keep counting across data segments of the
  receiver and restart only when the acknowledgement number moves, ACKs of lost, partially acknowledged or retransmitted data
  are flagged (`ack_lost_segment`, `partial_ack`, `ambiguous_ack`), `bytes_in_flight` is the sum of the unacknowledged bytes,
  and the window scale is applied from the SYNs (including the "scale unknown" and "scale off" cases). The per-direction ring
  buffers are gone, so an idle connection no longer carries them. The result is compared field by field with the reference
  decoder in twelve recorded scenarios.
- **TCP connection state, completeness and packet info.** `tcp.analysis.connection_state` is derived from recorded FIN and ACK
  facts and follows RFC 9293 for the side that closed first (TIME_WAIT only when both FINs are acknowledged; a retransmitted FIN
  no longer moves it; a reset is final; a connection without handshake reads `ESTABLISHED (handshake not captured)`). New
  fields: `tcp.completeness` with `tcp.completeness.str` and one flag per part, `tcp.nxtseq`, the 12-bit `tcp.flags` word with
  `tcp.flags.ae`, `tcp.window_size_scalefactor`, and `tcp.segment`/`tcp.segment.count` on reassembled PDUs. The packet info reads
  `49152 → 80 [PSH, ACK] Seq=1 Ack=1 Win=65535 Len=100`.
- **TCP stream lifecycle.** A FIN from both sides or an RST ends the reassembly of a stream and frees its buffers; a SYN on the
  same address and port pair after the close starts a new stream (`tcp.analysis.reused_ports`). A reassembly that reaches its
  limit reports `tcp.error.reassembly_limit` with the limit's name and goes on with a fresh buffer instead of staying silent.
- **Reassembly for TLS and HTTP/2.** TLS records and handshake messages that span segments or records are joined
  (`TlsRecordDetector`, PDU 2 MiB, buffer 4 MiB per direction). HTTP/2 frames are framed by `Http2FrameDetector` (it follows
  `SETTINGS_MAX_FRAME_SIZE`, 16 MiB buffer per direction), header blocks across CONTINUATION frames are joined (up to 256 KiB),
  and HPACK is decoded with a stateful decoder per direction (dynamic table, size updates, at most 64 KiB), so indexed headers
  of later requests resolve. A protocol chosen by the heuristic table gets the same reassembly. HTTP/1 framing keeps a cursor per
  direction and handles `HEAD`/`CONNECT` replies and bodies that end with the connection.
- **`SequenceStreamBuffer`:** held out-of-order segments are kept sorted (binary search, no scan per insertion, ordered across the
  sequence wrap), the buffer remembers which packets delivered which bytes (`TryAppend(sequence, payload, packetId)`,
  `GetContributingPacketIds`), and exposes `BufferedLength` and `RebaseCount`.
- **FrameBuilder:** `TcpOptionsBuilder` has `Nop`, `Eol`, `SackPermitted`, `WindowScale` (shift up to 14), `Timestamps`,
  `Sack` (one to four blocks) and `Unknown`; `SynOptions` is built from these blocks.
- **Dependency removed:** `ZeroAlloc` is no longer referenced by any package. Deferred display text is now
  `NetworkInspector.Core.Fields.LazyString` (same members, same cache-in-place semantics); eager text uses
  `string.Create(CultureInfo.InvariantCulture, $"…")`; the fixed headers of IPv4, IPv6, TCP, UDP, VLAN, BLF, and PCAPNG are
  decoded by hand with one length check (parsing is faster in the profiling gate set); FrameBuilder headers write
  themselves. No per-thread scratch buffer remains: the former formatting path kept a 2 Mi-char `char[]` (4 MiB) per thread
  and allocated another one for every nested call. NIGEN015 now reports a prebuilt `LazyString.FormatLazy` / `LazyString.Lazy`
  as the last argument of a custom-text append. `UpperHex8` (internal) replaces the package's `Hex8` fragment where the text
  shows eight uppercase hex digits. The size hint `TryGetStringSize` of `MacAddress`, `Eui64`, `Timestamp`, and `Uuid` is
  now `static` (their text length is a constant).

- **CLI: profiles are applied.** `--profile` selects a settings profile for every command; a profile that does not exist is
  an error. The default profile moved from the settings base to `<base>/default` (application settings live in
  `<base>/application`). Files in the old location were never applied by the CLI.
- **CLI: an existing output is refused** (exit code 1, or 3 for a split file left over from an earlier run) unless
  `--overwrite` is given. A run that is cancelled or fails deletes the output that was still open and keeps the finished
  split files; before, Ctrl+C finalized a partial output.
- **CLI: `convert` always builds the protocol stack of the profile** (an exporter request carries it); frames are still
  parsed only with `--filter`. Source and format options go through the registered options of plugins, so an unknown key
  is refused with the closest valid one.
- **Core: `SettingsManager.Save` is sparse.** Only values that differ from their default are written, values of settings that
  are not registered are written back unchanged, and the save runs under the folder lock. A later change of a default
  reaches every folder that never chose a value.
- **Core: the exception texts of `Setting.SetPendingValue`** are the texts of the `SettingProblem` of the same mistake.
- **Core: `SettingsManagerFactory.ResolvePath`** accepts spaces and dots in profile names and refuses names that break
  `ProfileNames` (path separators, traversal, device names, leading or trailing space or dot).
- **Core: the `Setting` factory methods** take an optional `activation` parameter, and `IReadOnlySetting` has the member
  `Activation`; code that implements `IReadOnlySetting` must add it.
- **BREAKING (default): `tcp.max_tracked_streams` defaults to 10000** (was 100000), and the new `udp.max_tracked_streams`
  (default 10000) bounds the UDP stream tracker; both are secure by default and configurable. Past the limit a packet is
  still parsed, but not tracked, and a named message says so.
- **BREAKING (minor): `ISession.TryRemoveJob`** returns `false` with `SessionFailure` code `JobStillRunning` instead of
  throwing. `SessionErrorCode.ValueCacheInvalidRequest` is new (appended) for invalid value-cache options.
- **Random source:** `MaxFrameSize`, `TcpStreamOptions.MaxPayloadSize`, and `TimestampInterval` are range-checked against
  the length fields of the formats (the registration and the CLI refuse out-of-range values with the range); timestamps
  saturate at `long.MaxValue`; seeds of CAN FD frames with a DLC code above 8 now produce a different byte 4.
- **Protocols:** HTTP header-limit overruns are reported as `http.error.header_limit`; `json.error.string_limit` reports a
  truncated JSON string; `icmpv6.checksum.status` is always emitted when verification is on (`[Unverified]` without an IPv6
  layer); DHCP shows `dhcp.hw.mac_addr` only for a hardware address length of 6; the HTTP/2 client preface is shown as
  `http2.magic`.
- **Exporters:** the DuckDB exporter and the Parquet exporter drop a failed batch and count its packets as skipped; the
  Text exporter counts a skipped packet in Strict mode as skipped, like the other exporters.
- **Sessions: a stack replaced by `Restart` is disposed as soon as the last in-flight read on it ends** (a per-stack lease
  counter; no lock and no allocation on the read path) instead of immediately under running reads. Packets handed out before
  a restart keep their materialised fields; unmaterialised lazy parts run on the retired protocols and may yield an error
  child. `Shutdown` now also throws the `OnShutdown` errors of session-owned stacks, which were lost before.
- **Sessions: one stack lease per read call.** `ReadPackets` (both overloads) and `TryReadPackets` (both modes, including the
  skip-parse pre-check) take one lease for the whole call instead of one per 64-packet chunk or per packet, so a call parses on
  one stack generation and never returns packets of two stacks in one buffer; a restart that starts during the call leaves the
  remaining slots `null`. The cost is that a replaced stack lives until the call returns (bounded by the caller's buffer).
- **Core: a recycled packet is rebound to the stack of the new parse** when both stacks share the frame registry (a session
  restart replaces the stack but keeps the registry), so a buffer of recycled packets survives a restart without one allocation
  per slot. A stack of another registry is still refused (`ParseFailure.StackMismatch`, packet untouched). The internal
  `Packet.PrepareForReuse` takes the target stack.
- **Sessions: job end reasons for the session's own slots.** Sources, listener slots, and value-cache slots are independent jobs;
  `TryUnsubscribe` records `UserCancelled`, the shutdown `SessionShutdown`.
- **Sessions: `Shutdown` delivers queued `Restarted` notifications** within its time budget and reports the undelivered count in
  its `AggregateException`.
- **Documentation:** `SESSION_GUIDE.md` (generation, phases, jobs, restart, faulted state, parse with options, checklist),
  the Sessions `README.md`, and `EXPORTER_GUIDE.md` ("one stack per export") follow the new contract; the guide samples are
  compiled by `SessionGuideSamplesTests`.

### Removed

- `FormatTemp()` on `IPv4Address`, `IPv6Address`, `MacAddress`, `Eui64`, `Timestamp`, `Uuid`, and `SettingValue`;
  `ToTempString()` on `FieldValue`, `FieldValue.DefaultText`, and `FieldValueData`; `TryGetWrittenSize` on the six value
  types; the `IStringSize` and `IBinarySerializable` implementations of the value types, `FieldValue`,
  `FieldValue.DefaultText`, `FieldValueData`, and `SettingValue`.

### Fixed

- **TCP: `TcpConnection.WriteFromClient` / `WriteFromServer` sent nothing for a payload close to `int.MaxValue`.** The segment
  count was computed in 32 bits and wrapped negative; it is computed in 64 bits now.
- **TCP:** the window-size, flags and checksum fields now follow the common model: `tcp.flags` is the 12-bit word (text
  `0x012 [SYN, ACK]`, `0x000 [None]`), `tcp.checksum.status` is numeric (0 bad, 1 good), the option fields are named
  `tcp.options.sack_perm`, `tcp.options.timestamp.tsval`/`tsecr`, `tcp.options.wscale.shift`/`multiplier`, and the SYN-ACK
  acknowledgement is shown relative. Filters, exports and value caches that used the old names or texts change accordingly.
- **HPACK:** the decoder had no dynamic table, so every header that referred to an earlier entry was lost; it is stateful now.
- **SOME/IP: the packet info showed the service id with a doubled prefix** (`SOME/IP 0x0x1234 …`); it now reads
  `SOME/IP 0x1234 …`. Exports that contain the packet info of SOME/IP packets change accordingly.
- **IPv6: the Encapsulating Security Payload header was never shown.** `ipv6.esp` (with `ipv6.esp.spi` and `ipv6.esp.seq`)
  was recorded in the presence index but not emitted, and the 8 bytes of SPI and sequence number counted as payload of
  protocol 50. They now belong to the header part: the fields appear (`Encapsulating Security Payload (SPI: 0x0A0B0C0D,
  Seq: 100000)`), and the payload handed to the next stage starts after them.
- **CLI: `--profile` was ignored** by `convert --filter` and `export`; the protocol settings of the profile now apply.
- **Core: `SettingsManager.Save` dropped stored values** of settings that were not registered in the saving process (for
  example the settings of a plugin that was not loaded).
- **Core: field trees deeper than 16** no longer return stale entries from the traversal stack; `ChunkedGrowOnlyStore.ReadRange`
  stops for start indices above the maximum; more than 32767 lazy containers in one packet are refused with a field error
  instead of corrupting the materialization marker; `FieldValueData.Equals` is consistent with `GetHashCode` for equal byte
  slices of one array; `ValueCache` can no longer pair a stale payload type with a new series under concurrent first-seen
  recording; the array-container linear search can no longer read past its array during a torn read; `TempString` buffers of
  `FieldValue`, `FieldValueData`, and `SettingValue` formatting are released again; `TwoQueueCache` budget checks no longer
  overflow `int`; `LengthPrefixDetector` reports a total length below the header as invalid; reassembly keeps the first total
  length of a datagram and discards it on a conflicting last fragment.
- **Values: `FormatTemp()` released nothing.** `IPv4Address`, `IPv6Address`, `MacAddress`, `Eui64`, `Uuid`, and `Timestamp` built
  their `TempString` without the acquire epoch, so `Dispose` never matched and the thread-static char buffer stayed locked on
  that thread for good; every later `TempString` there silently fell back to a heap allocation and a buffer check on a reused
  pool thread failed at random. The epoch now travels into the `TempString`.
- **Core: concurrent readers of a lazy container** wait for a populator that another thread is running. The `materialize: true`
  guards of `Field` (`HasChildren`, `ChildCount`, `TryGetFirstChild`, `TryGetLastChild`), of every field iterator, and of
  `Packet.TryGetNextField` skipped a field that another thread had already claimed, so the second reader could return a child
  list that was still being built (rarely visible as missing children, about one run in a few hundred of the eight-thread
  growth test). A thread that is itself inside a populator still does not wait, so a populator that reads its own container
  cannot block on itself.
- **Core: settings.** `Save` no longer lets a refused stored value overwrite a registered setting's value, replaces a group
  file that another reader has open (Windows), and reports invalid storage paths as `PersistenceSettingsException`; a
  wrong-type preload reports `TypeMismatch`; `SettingsManager(string)` and `Setting.EnumWithMetadata` reject null;
  `EnumSettingMetadata.AllowedValues` is read-only; `SettingValueJson.Write` fails loudly for a value without a JSON form;
  `SettingsProfiles.TryDelete` can no longer remove the last two profiles concurrently and a failed rename rollback no
  longer throws; `StackBuilder.Build` throws on a second call, and protocol tables reject Bool/Any registrations on tables
  of another key type.
- **Filter:** an out-of-range `FilterCompileOptions.RegexTimeout` fails the compile with an `InvalidValue` error that names
  the allowed range (it was reported as "invalid pattern"); digit separators work in flank windows (`1_000ms`); a long-lived
  `Filter` no longer keeps the last queried `PacketIndex` and its bitmaps alive.
- **Sessions:** registrations, `TryStart`, and `Shutdown` are serialized (no lost random-access sources, `TryStart` succeeds
  once, user jobs are cancelled, joined, and disposed, late slots are refused); source-loop and shutdown phase transitions
  are atomic; listener and value-cache slots drain flags raised before cancellation and end `Cancelled`; the `Get*` lists
  are read-only views; a PullFill value cache rebinds when a restart races its registration; a rejected parse fails the
  slot; a restart re-parse recycles one packet.
- **Protocols (HTTP, HTTP/2, TLS, WebSocket, TCP, UDP):** HTTP/1 framing crashes and off-by-ones (status line, chunk sizes
  near `int.MaxValue`, trailers, header terminators), HPACK integer and Huffman decoding, the HTTP/2 client preface, TLS
  GREASE lookups (`KeyNotFoundException`), exact WebSocket index groups, the TCP checksum inside tunnels, a UDP length below
  8, and a zero UDP checksum over IPv6 (invalid there). A segment that the reassembly buffer refuses is dispatched raw
  instead of dropped.
- **Protocols (other):** DNS (`0x0x` ids, truncated records, NSEC bitmaps, DNS over TCP accepts the maximum message), JSON
  (lone trailing backslash, over-long strings), PDU transport (length of 0x80000000 or more), SOME/IP (service discovery
  array lengths of 0x7FFFFFF8 or more, TP segment validation, exact SD index groups), IPv6 (the extension walk stops at
  fragments), DTLS (handshake decoded for epoch 0 only, connection-id records), SLL and SLL2 (0x0600 is an EtherType),
  ICMP/ICMPv6 index groups, DHCP hardware address length, signal messages (`max_enum_values` minimum 1, duplicate
  `value_names` keys reported), repeated CAN configuration ids are reported, and the IP address caches are cleared per
  parse so a stale pair of another packet or stack cannot be read.
- **Sources:** BLF header dates from 2262 on saturate instead of wrapping or throwing; huge file-header sizes and
  uncompressed-container size mismatches are rejected; a failed decompression no longer leaves readers waiting forever;
  classic frames of types 100 and 101 keep their DLC like type 1; ASC hex payload lines with blanks no longer end an Ethernet
  packet early, FlexRay slots above 2047 and negative decimal CAN/LIN ids are rejected, keyword lines are matched by
  position, German dates in the trigger block parse, and oversized Ethernet records are reported; PCAPNG keeps the index of a
  malformed Interface Description Block and reports it, an empty mapped file reports a format error, and
  `EstimatedFrameCount` stays unknown after disposing a partial scan; the random source stores the byte count of CAN FD
  frames in byte 4.
- **Exporters:** file-open failures are reported through `ItemSkipped` instead of thrown; the columnar batch and the PBF
  standard block builder are all-or-nothing per packet; a failed Parquet or DuckDB batch is dropped and counted as skipped;
  the BLF header patch respects the stream start position; BLF LIN DLC is limited to 8 and equals the data written;
  ASC skips negative channels and limits the LIN length to 8; the Text exporter cuts at exactly `MaxTextLength` and shows
  the ellipsis only when something was cut; PBF Strict mode no longer counts a dropped truncated block in the trailer;
  PCAPNG skips link types above 65535; compact JSON writes the next packet in full after a failed write; the DuckDB
  database path is no longer interpreted as connection-string syntax; `PooledBuffer` rejects oversized requests with a
  clear message.
- **CLI:** the overwrite refusal of a split run names the first split file; `convert` honours a stopping exporter; `--tolerant`
  drops a source that fails twice in a row without delivering a frame (it looped forever); `export` and `convert` exit with
  code 3 when the output format stops early; `ni profile` file-system failures exit with code 3; a source option pair
  without `key=value` is an error; profile load warnings and plugin contribution failures are printed once; the `timestampSorted`
  and CSV delimiter option descriptions are correct.

### Security

- **CSV: formula neutralization.** Text cells that start with `=`, `+`, `-`, `@`, TAB, or CR get a leading `'` by default
  (`CsvExporter.Builder.WithFormulaNeutralization`, registration option `neutralizeFormulas`; turn it off for machine
  processing).
- **Protocols: decompression limits.** HTTP bodies and WebSocket permessage-deflate payloads are inflated through a bounded
  buffer that stops at `http.max_decompressed_bytes` and `ws.max_decompressed_bytes` (default 64 MiB, range 1 KiB to
  128 GiB); a hit is reported in a named field instead of truncating silently.

### Breaking

- **The SOME/IP parser is rewritten; the old configuration format, service discovery and SOME/IP-TP reassembly are
  replaced.** `SomeIpProtocol` takes a compiled service description and the effective settings
  (`new SomeIpProtocol(model, in settings)`; `SomeIpRegistration.Register(builder)` creates it), and `SomeIpProtocol.UdpPortKey`
  and `TcpPortKey` are removed (`DefaultPort` replaces both). The old `someip.config_file` format (`services[].methods[]` with
  `service_id`/`method_id` only) is no longer read: the new format carries a `schema_version` and is described by the schema
  `Schemas/someip-config.schema.json`. The segmented-message fields changed (see below). A unit on a
  port that is not bound to SOME/IP is accepted only with `someip.heuristic` on or as the declared plaintext of an encrypted
  transport.

- **`DatagramDefragmenter<TKey>` is replaced by `FragmentReassembler<TKey>`** (namespace `NetworkInspector.Core.Reassembly`).
  `ProcessFragment(key, offset, moreFragments, data)` becomes `Add(in key, offset, moreFragments, data, contributor)` and
  returns a `FragmentOutcome` instead of `byte[]?`: the completed datagram is `outcome.Payload` when `outcome.Kind` is
  `Complete`, and every refusal carries a `DiscardReason` (extent, alignment, buffer limit, fragment limit, overlap,
  conflicting end, beyond end). The constructor takes `FragmentReassemblyOptions` (presets `FragmentReassemblyOptions.IPv4`
  and `.IPv6` reproduce the former `new()` and `new(dropOnOverlap: true)`). `DatagramFragmentBuffer` and `FragmentAddResult`
  are removed. IPv4 and IPv6 behave as before.
- **`LinkType.WiresharkUpperPdu` is now `LinkType.UpperPdu`** (value 252 and the wire format are unchanged); its display name is  `Upper PDU`. Change the name where you refer to the enum member.
- **The lazy text moved out of the `ZeroAlloc` namespace.** `LazyString`, `LazyStringError`, and `LazyStringErrorCode` are now in
  `NetworkInspector.Core.Fields`; change the `using` (no other change: the members are the same). `ZA.Lazy(…)` becomes
  `LazyString.FormatLazy(tuple, static s => string.Create(CultureInfo.InvariantCulture, $"…"))`; `FormatTemp()` becomes
  `Format()` or `TryFormat(Span<char>, …)`; `ToTempString()` becomes `ToString()` or `TryFormat`; `TryGetWrittenSize(out size)`
  becomes the return value of `ToBytes`. `TryGetStringSize` of `MacAddress`, `Eui64`, `Timestamp`, and `Uuid` is `static` now
  (call it on the type, not on a value). Plugins that referenced `ZeroAlloc` directly must drop that reference.

- **`ISession.Restart(factory)` is removed; use `TryRestart`.** Every expected refusal is now a result (`false` plus a
  `SessionFailure`) instead of an exception: a wrong phase (`InvalidPhase`), a second restart (`RestartInProgress`, was
  `InvalidOperationException`), running stack-bound jobs under `Refuse` (`JobsRunning`), an ingest value-cache request the new
  stack cannot satisfy (`ValueCacheUnknownField` and its siblings, decided before any job is ended, nothing changed), and a frame that cannot be re-read
  (`FrameUnavailable`, the session is `Faulted`). Only caller bugs throw (null arguments, a disposed session, a factory that
  returns `null` or a stack of another registry); an exception the factory itself throws propagates unchanged. A restart now
  ends running stack-bound jobs by default (`RestartJobPolicy.CancelNow`); a job added with the old `TryAddJob` overload is
  stack-bound.
- **A failed restart no longer resumes ingest.** The session becomes `Faulted` (new `SessionPhase` value) and parks the source
  threads until another `TryRestart` or `Shutdown`; before, ingest resumed with a counter that contradicted the new stack's
  watermark (`ParseIdGap`). Code that switches over `SessionPhase` must handle `Faulted`.
- **New abstract members.** `ISessionReader` gained `Generation`, `CurrentStack`, `Fault`, and the `TryGetPacket` overload with
  `ParseOptions`; `ISession` gained `TryRestart` (two overloads), `Restarted`, and the `TryAddJob` overload with a binding.
  Implementations outside this repository must add them.
- **`ExportErrorKind` has a new member `StackMismatch`;** a columnar exporter that receives a packet of a second stack stops with
  it instead of writing a mixed dataset.

---

## [0.18.0] — Very large captures, faster filters and matching reads, and faster Core internals

Delta since 0.17.0. Version is `0.18.0` in `Directory.Build.props`.

Random access to file captures now needs well under 2 bytes of RAM per frame instead of 24–38 bytes, and a session
needs about 0.25–0.5 bytes per packet for its packet → frame map instead of 8. `FrameById` still returns exactly the
frame the first sequential read returned. Filter compilation is about 1 750 times faster, presence pruning and
matching reads skip most rejected packets, and the Core hot paths (field storage, value caches, packet index) are
rewritten behind the same API. The public API only gains members: `IRandomAccessFrameSource.FramesById` (with a
default implementation, so existing sources compile unchanged) and `FrameReadErrorKind.SourceFileChanged`. Text and
JSON exports are byte-identical to 0.17.0 on the golden inputs; filter verdicts, session results, and filtered exports
are byte-identical to the build before the filter changes on the reference corpus.

### Added

- **`FrameReadErrorKind.SourceFileChanged`** — raised once by `PcapngSource`, `BlfSource`, and `AscSource` when the
  capture file changed (length or modification time) while it was read; sequential reading then stops and
  `FrameById` returns `null`. Detected on Linux and macOS for file-backed reads; a preloaded source serves its
  in-memory copy and never raises it. Windows denies writers instead.
- **`IRandomAccessFrameSource.FramesById(FrameId first, Span<Frame?> frames, CancellationToken)`** — reads the range
  `first … first + frames.Length − 1` in one call and returns how many frames it found; ids that are not indexed or lie
  past the valid id range give `null` entries. A default implementation calls `FrameById` per id, so existing sources
  support it unchanged; `PcapngSource` and `BlfSource` read the range forward (index cursor, block prefetch, shared
  container bytes). Ranges of 64 ids in random order: 19.1 M frames/s against 5.9 M frames/s with one `FrameById` per
  id (memory-mapped PCAPNG, IMIX).
- **Profiling A/B harness** — `NetworkInspector.Profiling --ab <baselineExe> --repeat N [--set a,b] --out <csv>` runs
  baseline and candidate as interleaved child processes and writes one CSV row per run;
  `--report <csv> [--noise <aa.csv>] [--set …] --out <md>` turns it into a Markdown table with a gate verdict
  (exit 0 pass, 3 fail). `--min-improvement <fraction>` and `--floor <fraction>` are accepted with `--report` only.
  `--affinity <mask>` pins A/B children, `--warmup` and `--duration` override the phase lengths, and
  `--write-golden-inputs <dir>` writes deterministic PCAPNG inputs for export comparisons. `--write-filter-verdicts`
  and `--write-session-digest` write the oracles of the filter and session changes; a timed phase also reports its
  lock-contention count.
- **Retained-memory measurement** — `IProfilingScenario.RetainedBytesPerUnit`, CSV column `retained_bytes_per_unit`,
  a retained-memory table and a GC pause column in `--report`. CSV files without the retained column still read.
- **Profiling scenarios** — `footprint-*` (retained bytes per frame or packet), `access-*` (`FrameById` in random,
  sequential, and reverse order, also on four threads), `access-session-*` (`Session.TryGetFrame`),
  `access-pcapng-large-random` and `access-pcapng-large-sequential` (5 000 000 IMIX frames, about 2 GB),
  `access-session-readpackets` and `access-session-readpackets-interleaved`, `access-pcapng-batch-random` and
  `access-pcapng-batch-sequential` (ranges of 64 ids), `read-pcapng-full`, `read-asc`, `parse-combo-build-index`,
  `parse-combo-skip-index`, `filter-multi-nomatch`, `filter-compile`, `session-read-matching`,
  `session-read-matching-pruned`, `session-read-matching-sparse`, and `parse-combo-filter-observer-flank`. Filter
  scenarios repeat their timed workload over a reused batch so a timed phase measures seconds, not milliseconds.

### Changed

- **Filter evaluation backend.** `EvalTreeCodegen` replaces `ExpressionTreeCodegen`: logic, presence, value,
  `contains`/`matches`, flank, and scope nodes evaluate directly; no `System.Linq.Expressions` or `DynamicMethod`
  remains in `NetworkInspector.Filter`. `Filter.Compile` builds a tree of typed evaluation nodes instead of generating
  code at run time: 594 → 1 040 238 compiles per second, 13.3 → 5.3 KB allocated per compile. Evaluation throughput
  is unchanged.
- **Presence pruning.** `PrunePlan` resolves the dependency tree against the packet index once per index and
  evaluates it with the same short-circuit order as before; the per-packet walk of `CandidateBitmapBuilder` is gone.
  It stops at the first decisive child (filter-complex-nomatch +25 %, filter-indexed-nomatch +14 %, filter-complex
  +13 %, filter-scoped +10 %).
- **Matching reads.** `Session.TryReadPackets(…, PacketReadMode.Matching, …)` consults the filter's match cache first
  and runs an adaptive skip-parse pre-check with an equivalent `FilterObserver` that only rules packets out. The
  pre-check parse opens the same lazy containers the field-tree lookup would materialize (every container of the
  watched fields' protocols); the field-tree filter still decides every returned packet. A packet that survives the
  pre-check is re-parsed from the frame the pre-check already read, so it costs one source read instead of two. For
  stateless filters without scopes and without `matches`, most rejected packets are ruled out with a parse without
  field tree (session-read-matching-sparse +40 %, 950 → 192 bytes allocated per packet). The pre-check switches itself
  off with a doubling backoff while most packets match (match-all reads within noise).
- **Filter and session A/B.** Measured against the build before the filter changes, with the profiling scenarios
  pinned to the performance cores; every other Filter and Session scenario stays within its noise.
- **Compact frame index (PCAPNG/PCAP, BLF, ASC).** The index keeps only where each accepted frame starts, packed in
  groups of 64 with bit-sliced deltas; interface, length, timestamp, and bytes are re-read from the file with the
  scanner's own parser. Retained memory per frame after a full scan (memory-mapped / disk-backed):

  | Capture | Before | After |
  | --- | --- | --- |
  | PCAPNG, 1 M × 64 B | 24.1 B | 0.40 B |
  | PCAPNG, 500 k IMIX | 24.2 B | 1.58 B |
  | BLF, 1 M CAN | 38.2 B | 0.67 B |
  | ASC, 1 M CAN, absolute | 32.0 B | 0.40 B |
  | ASC, 1 M CAN, relative | 32.0 B | 1.71 B |
  | Session over 500 k IMIX packets | 32.3 B/packet | 1.87 B/packet |

- **Session packet → frame map** packed per 64 packets (0.25 B per packet for one source, 0.5 B for two
  interleaved sources, 8 B before; exact for any input).
- **Field storage** — a packet keeps its field slots in a first chunk of 16 slots that it owns for its whole life,
  plus 16-slot follow-up chunks from a thread-local slab; a recycle clears only the used slots, keeps up to 64
  follow-up slots, and hands the surplus to a per-thread pool of at most 1 024 slots (64 KiB), so a recycled packet
  that keeps parsing similar frames allocates no field storage (1 553 → 528 B per packet). A classic CAN packet fits
  in the first chunk alone. Own A/B step: +6.1 %, four-thread re-dissection +16.6 %.
- **Field insert path** — append, prepend, and insert-after share one insert core that reads the seal state once and
  skips value-cache and observer work with one flag when neither is active. Own A/B step: +15.5 %, tree-building
  parses +20 … +27 %, skip-mode parses +5.6 … +7.8 %.
- **Value-cache appends** — the series gate already serializes appends, so the column stores append without their
  own compare-exchange and keep a tail-chunk cache. Own A/B step: +5.6 %, all-field caches +6 … +17 %.
- **Packet index** — roaring-bitmap adds take an append fast path for ascending ids, the seqlock end is a release
  store, and `TryBeginPacket` skips the bitmap for ids above the highest indexed one. Own A/B step: +8.4 %, index
  recording +14.5 % (tree-building) and +23.6 % (skip mode).
- **File sources keep the capture locked for their lifetime.** `Open` holds the file with `FileShare.Read` until
  `Dispose`, now also for preloaded files: on Windows other processes cannot write it meanwhile, and `Open` fails
  while another process writes it. Linux and macOS get an advisory lock plus change detection at `Open`, every
  4 096 sequential frames, at the end of a read, and by a background check once per second that sets an atomic
  flag; `FrameById` makes no system call and only reads that flag. Windows runs no background check.
- **ASC in-memory backend** keeps one buffer instead of a slice per line (16 B less per line).
- **ASC disk backend** reads each frame with one positional read sized by the index: the open-time scan stores, per
  group of 64 frames, the power-of-two window that covers every record of the group (the line, and for Ethernet its
  continuation lines plus the line that ends the packet), at 1/64 B per frame. Reading ids in order (`NextFrame`, or
  `FrameById` forward or backward) is served from a per-thread 64 KiB read-ahead window. Before, a line took a 512-byte
  read, a 64 KiB read when the line was longer, and a 16 KiB read for Ethernet. Best of ten runs against the earlier
  compact-index build: `NextFrame` +297 % (CAN), +82 % (Ethernet); `FrameById` in order +526 % (CAN), +140 %
  (Ethernet), +3 534 % on four threads (CAN); random `FrameById` +1 % (CAN), +97 % (Ethernet).
- **BLF** resolves frame interfaces from an immutable snapshot without a lock (the lock is taken only to register a
  new interface), and the sequential path keeps its current container row, so neither random nor sequential access
  pays for the smaller index.
- **PCAPNG** packet blocks are read with direct field access instead of a generic struct parse (scan and random
  access), and `FrameById` on a memory-mapped file copies the packet while it holds the view lease.
- **In-order `FrameById` and session reads** decode each group of 64 index entries once per thread through a
  lock-free per-thread cache (2 KiB per reading thread): +11 % for PCAPNG and +12 % for `Session.TryGetFrame` in id
  order, measured against the same build without the cache.
- **Speed trade-off:** `NextFrame` is as fast or faster everywhere (PCAPNG up to +23 %, ASC +75 %); `FrameById` is
  faster for BLF (+18 % random) and ASC (+183 % random), but slower for PCAPNG (−36 % random, −19 % in order on one
  thread, −4 % on four threads), because the block header is re-parsed instead of cached; that re-parse is what lets
  a changed or corrupt block return `null` instead of a wrong frame.
- **`Dispose` of a memory-mapped `PcapngSource` and of a `BlfSource` waits for `FrameById`/`FramesById` calls running
  on other threads** (at most one frame, or one chunk of 64 ids). Calls that start after `Dispose` throw
  `ObjectDisposedException`, as before; a PCAPNG call already running when disposal began returns `null` for the frames
  it could no longer read. `NextFrame` keeps its view lease, so a dispose from a `FrameSkipped` handler never waits for
  its own thread.
- **Reads by id share no written cache line between threads** (a per-thread reader slot replaces the per-call
  reference count of PCAPNG and the read lock of BLF), **a PCAPNG re-read requests the cache lines of its block at once**
  (at most 4 KiB), the interface of a re-read packet is resolved with one field read, and **BLF keeps the last container
  per reading thread**.
- **Session:** `ReadPackets` and `Restart` read frames 64 packets at a time, one range call per run of consecutive frame
  ids of a source; the random-access sources are kept in a sorted table instead of a dictionary.
- **Performance** (median of five interleaved runs against the build with the compact index;
  `GATE: PASS`, geomean +22 %, retained memory unchanged):

  | Scenario | Change |
  | --- | --- |
  | PCAPNG `FrameById` random / in order / reverse | +10.6 % / +10.5 % / +14.6 % |
  | PCAPNG `FrameById` 4 threads in order / reverse / random | +209 % / +162 % / +36 % |
  | BLF `FrameById` random / in order / 4 threads | +18.7 % / +30 % / +288 % |
  | Session `TryGetFrame` random / in order / 4 threads | +13.7 % / +9.6 % / +197 % |
  | Session `ReadPackets` (one source / two sources) | +4.9 % / +5.2 % |
  | 2 GB capture, `FrameById` random / in order | +6.8 % / +3.9 % |

### Fixed

- **ASC:** `Dispose` racing a `FrameById` could dereference a registry that `Dispose` had just cleared
  (`NullReferenceException`). A read now takes one snapshot of the registry and returns `null` when it is gone, so the
  documented outcomes are `null` or `ObjectDisposedException`.
- **BLF:** a sequential read after a full scan with `CacheBudget = 0` decompressed the container again for every
  frame; it now decompresses each container once. After a full scan the source no longer keeps the last
  decompressed container alive.
- **BLF:** concurrent `FrameById` calls that waited for the same container returned `null` when the container cache
  could not keep the result (`CacheBudget = 0` or a container larger than the budget); the waiting calls now get the
  decompressed bytes.
- **BLF lazy scan:** when every frame indexed so far failed to build, `NextFrame` ended the stream although the scan
  had not reached the end of the file; it now scans on, so lazy and full scans return the same frames.

### Breaking

- **Open file sources hold their capture for their whole lifetime, preloaded files included.** Code that opens a
  capture and then overwrites, renames, or deletes the same path while the source is still open now fails (Windows) or
  sees `FrameReadErrorKind.SourceFileChanged` (Linux and macOS). Dispose the source first.
- The public API otherwise only gains members (see Added).

---

## [0.17.0] — FrameBuilder hardening and package READMEs that compile

Delta since 0.16.0. Version is `0.17.0` in `Directory.Build.props`.

This release makes FrameBuilder keep its promises: a build allocates nothing per frame (proven for single-frame,
fragmenting and session builds), the stateless and the stateful path run one engine and report the same
`BuildStatus`, length fields never wrap, padding never leaks buffer residue, constructors reject values the wire
format cannot carry, and `TcpConnection` fails loudly instead of delivering empty or partial segments. Sequences
gain `Dispose` and are declared with `using`. Every package README is rewritten around a quick start that compiles
against the current API, and Filter ships its own package readme.

### Added

- **`FrameSequence.Dispose` / `StatefulFrameSequence.Dispose`** — declare sequences with `using`; disposing a
  sequence that stopped before its last fragment releases the per-thread scratch buffer. Before, one abandoned
  fragmenting build made every later fragmenting build on that thread allocate a private buffer.
- **`BuildStatus.SessionDisposed`** — a `StatefulFrameSequence` whose `Session` was disposed (and maybe re-rented)
  returns `false` with this status instead of writing into the new session's counters.
- **Limit constants** — `IPv6HopByHopLayer.MaxOptionBytes` (2046), `IPv6RoutingLayer.MaxTypeSpecificDataBytes`
  (2040), `FlexRayLayer.MaxPayloadBytes` (254).

### Fixed

- **FrameBuilder allocations** — the capability probes boxed the layer struct about seven times per Eth/IPv4/UDP
  frame; builds now allocate 0 bytes after warm-up.
- **Stateful status** — sessions rejected nothing a layer reported: UDP over IPv6 with a pinned zero checksum was
  emitted in a session but rejected stateless. Both paths now return `InvalidLayerState`, and a packet that fails
  before its first frame leaves IP ids, TCP sequence numbers and SOME/IP session ids unchanged.
- **Length fields** — IPv4 TotalLength, IPv6 PayloadLength and UDP Length above 65 535 wrapped silently (raw-IP
  roots, large MTUs); the build now returns `InvalidLayerState` and writes no frame.
- **IPv6 Hop-by-Hop padding** — the options form left up to five padding bytes uninitialised (previous-frame residue);
  they are Pad1 zero bytes now.
- **`TcpConnection`** — SYN with options ignored a failed build and handed an empty span to the sink, a late fragment
  failure was lost, and the mutator and session window were bypassed for SYN / SYN-ACK with options. A segment the
  carrier cannot build now throws `InvalidOperationException` naming the status, none of its frames reaches the sink,
  and sequence, ACK and window state stay unchanged; `OnSegment` sees SYN and SYN-ACK with options.
- **`TcpConnection.Open`** — an explicit `WindowSize: 0` was rewritten to 65535; it is emitted as a zero window now.
- **Debug and Release** — the IPv6 fragment layer no longer asserts in Debug builds only.

### Changed

- **WebSocket masking** — writes straight into the writer span: one copy less and no `ArrayPool` rental per frame.
- **Producer buffer cap** — `TcpConnection.WriteFromClient<TProducer>` / `WriteFromServer` keep producer buffers up
  to 64 KiB per thread and release larger ones after the write.
- **Docs** — every package README is rewritten around highlights, install, and a quick start that compiles and
  runs against the current API; shields show NuGet version, downloads, .NET 10, and license. New
  [`NetworkInspector.Filter/README.md`](NetworkInspector.Filter/README.md), now the Filter package readme instead of
  `FILTER_GUIDE.md`. The root README lists the Filter package and maps goals to packages.
- **Docs fixes** — Values constructors and text formats (uppercase hex, ISO-8601 timestamps), Generators hook names
  and attribute assembly, Sessions `TryStart(out failure)`, the lifecycle diagram (`Idle → Stopped`,
  `Idle → ShuttingDown`, no `Stopped → ShuttingDown`), CLI `pcap` alias, export extension inference, exit codes,
  `--tolerant` scope, exporter defaults, the Parquet `value_timestamp_ns` column, and the CSV delimiter rule.
  Removed links to the missing `docs/` folder.
- **FrameBuilder docs** — [`FRAMEBUILDER_GUIDE.md`](NetworkInspector.FrameBuilder/FRAMEBUILDER_GUIDE.md) describes
  FrameBuilder as the public library it ships as, lists every file, the constructor limits and the `using` rule; the
  FrameBuilder README "Limits" states the memory-ownership rule (`ReadOnlyMemory<byte>` arguments are referenced, not
  copied), the closed session-state slot set and the scope of the TCP helper.

### Breaking

- **Constructor validation** — out-of-range values throw `ArgumentOutOfRangeException`: `SocketCanLayer` /
  `SocketCanFdLayer` ids above 0x7FF (standard) or 0x1FFFFFFF (extended), `LinLayer` checksum types other than 1 and
  2, `FlexRayLayer` payloads above 254 bytes and type indexes above 127, `IPv6HopByHopLayer` options above 2046 bytes,
  `IPv6RoutingLayer` data above 2040 bytes. Before, the layers masked or wrapped the value and emitted a
  self-inconsistent frame.
- **`TcpConnection.Open`** — `options` is `TcpConnectionOptions?`; omit it for the defaults. `Mss: 0` throws.
  `default(TcpConnectionOptions)` passed explicitly has every field at zero and is rejected.
- **`IcmpV4EchoLayer` / `IcmpV6EchoLayer`** — constructors are `(identifier, sequenceNumber, isReply, code,
  checksum)`; `type` is gone. Positional calls such as `new IcmpV4EchoLayer(8, 1)` still compile but now mean
  identifier 8, sequence 1; use named arguments. Other ICMP types go through `IcmpV4Layer` / `IcmpV6Layer`.
- **`IPv6Layer`** — the `mtu` parameter and `MaxPayloadSize` are removed; they never limited anything. Use
  `EthernetLayer(maxFrameSize: …)` and an `IPv6FragmentExtensionLayer`.
- **`WebSocketLayer`** — implements only `IStreamProducer`; `Then(new WebSocketLayer(...))` no longer compiles (it
  emitted a TCP segment without WebSocket bytes). Pass it to `TcpConnection.WriteFromClient` / `WriteFromServer` or
  call `WriteStream`.
- **`ArpWriter`** — removed; use `ArpLayer.OpcodeRequest` / `ArpLayer.OpcodeReply`.
- **`TcpStreamLayer`** — public (its constructor stays internal), because the public `TcpConnection` session types
  name it.

---

## [0.16.0] — Filter completion, frame slabs, and capture round-trip fidelity

Delta since 0.15.0. Version is `0.16.0` in `Directory.Build.props`.

This release adds editor completion and "did you mean" suggestions for filter expressions, shared frame slabs and a single memory-mapped view for faster PCAPNG, BLF, and ASC reading, and lock-light chunked stores for faster value-cache ingest. CAN DLC 9–15, the LIN protected identifier, PCAPNG interface metadata, and unknown link types survive a read/write round trip. Session restart and shutdown no longer leave a half-changed session when they race a running source. TCP and UDP connection keys use a process-seeded hash, the Internet checksum is exact on every SIMD path, and settings loads enforce their size cap on the bytes actually read. `PcapSource` is renamed `PcapngSource`.

### Added

- **`Filter.GetCompletions(expression, caret, stack?)`** — editor completion for filter expressions while typing: the word or operator at the caret (`ReplaceStart`, `ReplaceLength`, `Prefix`) and the candidates that fit the grammar there (protocols, fields, aliases, keywords, operators, `flank` arguments) in alphabetical order, with kind and value type (`FilterCompletions`, `FilterCompletionItem`, `FilterCompletionKind`). Names come from a per-stack catalog built once.
- **`FilterError.Suggestion`** — an unknown name close to a known one reports `… Did you mean 'udp.srcport'?` and carries the name for a quick fix.
- **`RoaringBitmap.OrWith(ReadOnlyRoaringBitmap)`** — in-place OR from a view without cloning the viewed bitmap.
- **Filter limits** — expressions nest at most 64 levels and hold at most 1024 terms; beyond that `Compile` / `TryParse` fail with a positioned `SyntaxError` instead of overflowing the stack.
- **Frame slabs** — `FrameSlabSize` on `PcapngSourceOptions`, `BlfSourceOptions`, `AscSourceOptions` (0 = off, 1 KiB … 16 MiB) groups sequentially read frames into shared slabs: +5 % to +35 % read throughput in the PCAPNG measurement, at the cost that one held frame keeps its slab alive. `FrameById` is unaffected.
- **BLF Ethernet types 121–123** (forwarded, error EX, error forwarded) are read like Type 120.
- **BLF time zone and channel names on export** — `BlfExporter.Builder.WithTimestampTimeZone(zone)`; interface names other than the default are written as AppText channel names, which the BLF reader turns back into interface names.
- **ASC timestamp precision** — `AscExporter.Builder.WithTimestampDecimals(6..9)` (default 6); integer formatting, rounded, 9 digits round-trip nanoseconds.
- **PCAPNG interface metadata round trip** — the reader stores `if_hardware`, `if_txspeed`, `if_rxspeed` as well; the writer writes `if_description` and every stored `if.*` option back, and SHB options fall back to the source file's `capture.*` values.
- **Columnar catalogs** — `description` column in the Parquet and DuckDB field catalogs and a `protocols` table (`protocols.parquet`, DuckDB `protocols`).
- **DuckDB resource settings** — `DuckDbExporter.Builder.WithMemoryLimit(bytes)` / `WithThreads(n)`; without them DuckDB's own defaults apply.
- **Stream options** — `PcapngStreamSource.FromStream` and `BlfStreamSource.FromStream` take the file options class (`ErrorTolerance`, `FrameSlabSize`, BLF limits); unbuffered streams are wrapped in a 64 KiB `BufferedStream`.
- **`ProtocolRegistration.RegisterFairProfilingProtocols`** — registers only Frame, Ethernet, IPv4, IPv6, UDP, and TCP, in this order: no TCP heuristics, no stream reassembly configurations, no application protocols. The profiling tool's parse scenarios use it; its export and read scenarios keep `RegisterStandardProtocols`.

### Fixed

- **Session restart race** — a source thread that passed the parse gate just before `Restart` closed it now parks again under the parse lock instead of allocating id 0 from the reset counter; the source job no longer fails and no frame is lost.
- **Restart with an unsatisfiable ingest cache** — `Restart` builds the new ingest value cache and packet index before it changes anything. `ValueCacheUnknownField` / `ValueCacheInvalidFieldName` now leave the session as it was (old stack, open parse gate, queries enabled) instead of a closed gate and phase `Restarting`. A stack installed by the restart is owned by the session from the swap on and is no longer disposed when a later step fails.
- **Runtime value cache during restart** — a read refused with `QueriesDisabled` pauses a PullFill window instead of failing the slot.
- **Listener filters from another stack** — `TryAddListener` re-binds a filter whose `Stack` is not the session stack (and re-checks after registration, so a concurrent `Restart` cannot leave a retired-stack filter installed). A filter that cannot be re-bound throws `ArgumentException`.
- **Shutdown with a timeout** — a source that returns from `NextFrame` after `Shutdown(timeout)` ends `Cancelled`; the parse gate is no longer disposed under it and the job keeps its cancellation token.
- **Filter slices with two-digit bounds** — `udp.payload[10:12] == 0a:0b` parses; `10:12` inside brackets is no longer lexed as a byte literal.
- **Observer with `flank` and other terms** — `FilterObserver.TryReadMatch` evaluates the whole expression (`A && flank(…)`, `!flank(…)`); before, only the flank verdict counted.
- **Stateful filter without match cache** — `EnableMatchCache = false` is ignored for `flank` filters, so re-querying a packet no longer advances the tracker twice.
- **`len (name)` with spaces** — the name span reported to `OnFieldNameSpan` covers the name.
- **Oversized `within:` windows and scope indexes** — rejected with `InvalidValue` instead of a silent saturation or wrap.
- **PCAPNG error tolerance** — `PcapngSource.Open` / `FromData` apply `ErrorTolerance`; strict mode after a full scan returns the frames in front of the first error instead of none.
- **Legacy PCAP records** — the file reader bounds `incl_len` by the snaplen (`MalformedHeader`) and reports a record cut by the end of the file as `TruncatedStream` instead of a shortened frame.
- **PCAPNG interfaces** — a section with more than 65 536 IDBs no longer attributes packets to `id mod 65536`; an invalid `if_name` falls back to `Interface {n}`; `FrameById` works during a lazy scan for every indexed frame (PCAPNG and BLF).
- **CAN DLC 9–15** — BLF and ASC readers keep the payload count in SocketCAN byte 4 and the bus DLC in `len8_dlc` (byte 7); the BLF and ASC writers restore it (ASC writes the DLC as one hex digit). ASC remote frames keep their requested DLC.
- **LIN** — both readers write the protected identifier with parity; the checksum model (`CSM = classic|enhanced`) survives ASC and BLF round trips.
- **BLF robustness** — Type 71 keeps a VLAN tag with TCI 0; unparsable or truncated objects raise `FrameSkipped` (file and stream); absolute timestamps saturate instead of wrapping; a container header above the largest array is a format error; `Dispose` reports mapping failures.
- **Exporter cleanup** — all exporters finish through one sequence: a failing trailer is reported, every buffer and the output are still released, release failures arrive as one `AggregateException`.
- **BLF channel routing** — interfaces from ASC (`asc.channel`) and interface names like `CAN 3` keep their channel; an unusable channel property skips the frames with `ItemSkipped`.
- **Filter lexing and observers** — hex-like identifiers inside brackets stay identifiers and literals after `]` keep their kind; a flank leaf no longer leaks into the next frame; `EnableMatchCache = false` is also ignored on derived `flank` filters.
- **Dispose during reads** — `Dispose` of a memory-mapped PCAPNG or BLF source while `NextFrame` or `FrameById` runs (for example a `Shutdown` with a timeout) defers the unmap until the running copy ends instead of unmapping under it.
- **LIN error objects** — BLF LIN error objects v1 and v2 carry the protected identifier with both parity bits, like LIN frames.
- **Parquet and DuckDB failures** — in tolerant mode an unwritable table file or database path raises `ItemSkipped` and the export ends cleanly; strict mode aborts the export.
- **PBF strings** — consecutive strings are laid out back to back, also when the buffer grows between them.
- **Connection-key hashing** — TCP and UDP connection keys hash with the process-seeded `HashCode` over 32-bit words. The previous fixed XOR-rotate mix let colliding connections be computed offline from a crafted capture and turn every table insert into a long probe (denial of service).
- **Internet checksum** — every SIMD path sums the RFC 1071 network-order words and keeps every carry: u32 lanes move into the u64 sum before they can wrap (payloads above 1 MiB), and large pseudo-header sums fold until no carry is left. TCP over IPv6 uses the 32-bit upper-layer length in the pseudo-header (jumbograms, reassembled payloads).
- **TCP reassembly with a zero-length PDU** — a boundary detector that reports a complete PDU of length 0 moves the stream to `Error` instead of keeping the dispatch loop alive forever.
- **IPv6** — an Authentication Header with payload length 0 is malformed instead of taking its sequence number from the next header; option texts read `Pad1` / `PadN` without an underscore; the container text names the stored length including the extension-header chain.
- **UDP and TCP re-parse** — a UDP re-parse without a recorded stream effect reports a missing stream instead of a misleading insufficient-data error; TCP analysis timings keep double precision on re-parse and print with the invariant culture (`0.025`, not `0,025`, on a German thread).
- **TCP heuristic table** — TCP finds its heuristic table by `TcpProtocol.HeuristicTableName` when the stack starts, so a custom stack that registers the table under that name gets heuristic detection without the internal setter.
- **Protocol configuration and display texts** — CAN signal configs skip JSON `null` message entries with a warning; `ConfigLoader` reports a path the OS cannot represent (NUL character) as a configuration error instead of throwing; the CAN XL VCID text has a single `0x` prefix; unknown TCP option kinds print their number once; the LLC SAP lookup uses the full byte, so group addresses get their names.
- **`RoaringBitmap` readers on ARM64** — the seqlock fences both edges, so a reader no longer validates half-updated data; a read section that throws because a writer grew an array under it retries instead of throwing.
- **Empty cloned index containers** — `ArrayContainer` and `RunContainer` cloned from an empty container grow on the first add instead of writing past a zero-length array.
- **`ChunkedOuterArray` concurrent allocation** — two threads that allocated chunks at the same time could lose one: growth copied the outer array, an install landed in the old array after the copy, and the publish of the copy dropped it. The array now has one allocator (see Breaking); an overlapping allocation fails loudly instead of losing a chunk. The chunked stores and `CachedFrameSource` always allocated from one thread and were not affected.
- **Chunked store append during `Clear`** — an append that races `Clear` publishes into the new generation; readers never pair a count with chunks of another generation.
- **Full field tree** — a parse that fills the field tree still records the caught exception in `packet.error` instead of throwing out of `TryParse`; every catch boundary formats the message the same way.
- **Datagram defragmentation** — stale FIFO entries of a key that started a new datagram after a discard are ignored, so the older datagram is evicted first.
- **Stream reassembly** — a held segment is copied before its array returns to the shared pool; a payload whose size sum would wrap `int` is refused; `LengthPrefixDetector` rejects an offset plus size above `int.MaxValue`.
- **`TwoQueueCache`** — a byte-sized weight budget no longer reserves millions of map entries up front.
- **Settings size cap** — settings and configuration loads cap the bytes actually read, not only the length the file system reported, so a file that grows during the load or a non-regular file cannot bypass `MaxConfigFileBytes`.
- **Settings persistence** — access denials and saving onto a directory throw `PersistenceSettingsException` like every other file-system failure; a group file with a repeated top-level property or an undecodable property name is skipped with a warning and the other files still load; registering a preloaded setting while `Load` runs applies the preload instead of throwing; validation messages use the invariant culture.

### Changed

- **Shutdown waits** — a second `Shutdown` caller and a shutdown that waits for a running restart use kernel events instead of spin-and-sleep polling.
- **Read loops** — `ReadPackets` and `Matching` pulls snapshot the random-access source map once per call and reuse the last source lookup.
- **Value-cache ids** — the NotifyOnly listener of the ingest cache no longer burns a `ValueCacheId`; runtime caches are numbered right after the ingest cache.
- **Docs** — new [`NetworkInspector.Sessions/SESSION_GUIDE.md`](NetworkInspector.Sessions/SESSION_GUIDE.md); phase rules in `ISession` and the Sessions README match the code (listeners and value caches are refused while a restart runs).
- **Filter `matches`** — each pattern is compiled once at parse time and runs on the linear-time `NonBacktracking` engine when possible; only patterns that need backtracking use the timeout. Derived filters keep the pattern timeout.
- **Filter alias prune** — candidate bitmaps for alias groups clone only the first member bitmap.
- **Chunked stores** — `ChunkedGrowOnlyStore` and `ChunkedAppendOnlyStore` (and with them `EffectStore` and the value-cache series) publish an append with one interlocked operation instead of five: chunks and count form one generation, and `Clear` replaces it with one volatile write. Value-cache ingest +24 % to +34 %, `skip-cache-port` +13 %, parse paths that record effects +2 % to +4 %, no profiling scenario slower. Readers that overlap `Clear` still miss; `Clear` allocates one small object per call.
- **Filter docs** — [`FILTER_GUIDE.md`](NetworkInspector.Filter/FILTER_GUIDE.md) §11 documents completion, errors and spans; Sessions snippets match the current signatures; limits and `len()` / slice semantics are specified.
- **Memory-mapped reading** — PCAPNG and BLF use one mapped view for scans and concurrent `FrameById` (no accessor pool); files above `Array.MaxLength` are never preloaded.
- **BLF decompression** — each container is inflated once on the sequential path (the scanner's result is cached); output buffers are not zero-filled first.
- **ASC reading** — vectorised line classification and tokenising; disk-backed `FrameById` parses the rented line in place.
- **PBF / columnar** — string encoding without a thread-static scratch buffer; the batch size estimate is O(1).
- **Packet index** — once a packet of a higher 65 536-id chunk commits, `PacketIndex` converts the completed chunks to run containers where that is smaller (`RoaringBitmap.RunOptimizeKeys`); the values do not change.
- **LZ4 decompression** — overlapping matches use doubling block copies instead of a byte loop.
- **Dependencies** — `ZeroAlloc` 0.6.2; `CSharpStyleChecker` is pinned to `1.0.*` until Protocols absorbs the new CSC009 rule.
- **Docs** — [`SOURCE_GUIDE.md`](NetworkInspector.Sources/SOURCE_GUIDE.md) (backends, frame slabs with measurements, error tolerance in file order, volatile fields), [`EXPORTER_GUIDE.md`](NetworkInspector.Exporters/EXPORTER_GUIDE.md) (finish sequence, BLF nanosecond timestamps and time zone, shared bus-field representation, test layout) and the Sources / Exporters READMEs match the code; the Sources Quick Start compiles.

### Breaking

- **`PcapSource` renamed `PcapngSource`** — also `PcapSourceOptions` → `PcapngSourceOptions`, `PcapStreamSource` → `PcapngStreamSource` (CLI: `PcapngSourceConfig`). The types read PCAPNG and legacy PCAP as before.
- **Removed `PcapngSourceOptions.MaxHandles` and `BlfSourceOptions.MmapSlotCount`** — there is no view pool any more.
- **BLF timestamps default to UTC** — `BlfSourceOptions.TimestampTimeZone` and the BLF writer use `TimeZoneInfo.Utc` instead of `TimeZoneInfo.Local`. Pass `TimeZoneInfo.Local` for files from or for Vector tools and `tshark`.
- **Stream factories** — `PcapngStreamSource.FromStream(stream, uiName, leaveOpen, options)` and `BlfStreamSource.FromStream(stream, uiName, leaveOpen, options)` replace the overloads without options (the BLF time-zone parameter moved into the options); `BlfStreamSource.MaxUncompressedContainerSize` is read-only.
- **Unknown DLTs pass through** — PCAPNG frames with a link type outside `LinkType` are returned as `(LinkType)raw` with their bytes instead of being skipped, and the PCAPNG exporter writes them back.
- **SocketCAN byte 4 from BLF** — classic CAN frames with DLC 9–15 now carry 8 in byte 4 (was the raw DLC) and the DLC in byte 7.
- **LIN byte 5 from BLF** — the protected identifier with parity (was the bare 6-bit id).
- **`IErrorTolerantFrameSource`** — the contract now states what the sources do: `FrameSkipped` is raised in both modes, strict mode stops in file order.
- **`ISession.TryAddListener(ISessionListener, IFilter?, …)`** takes `NetworkInspector.Filter.Filter?`. Other `IFilter` implementations were rejected at runtime before; now the compiler rejects them.
- **`TryAddJob` after `Shutdown`** returns `false` with `InvalidPhase`; before, it started a thread nobody would cancel or join. `Stopped` without shutdown still accepts jobs.
- **`len()` is a byte length** — strings count UTF-8 bytes (was UTF-16 units); `Bool`, `I64`, `U64`, `F64`, `Timestamp` and `Uuid` can now be sliced, big-endian, matching their `len()`.
- **`IFilter.TryDerive`** returns `out IFilter?`; `Filter.TryDerive` keeps the concrete `out Filter?` overload.
- **Removed `FilterCompileOptions.CaretPosition`** (never read; use the caret parameter of `Filter.GetCompletions`) and **`FilterErrorKind.UnknownProtocol`** (never produced; value 5 stays unused, the other values are unchanged).
- **`ChunkedOuterArray` has one allocator** — allocating `GetOrAllocateChunk` calls and `Clear` must not overlap; an overlap throws `InvalidOperationException` from a compare-exchange gate that never waits (no lock). Reading an installed chunk (`GetChunk`, or `GetOrAllocateChunk` when the chunk exists) stays lock-free on any thread. Calls may follow one another on different threads. The factory runs once per allocation and must not call back into the instance; the spare chunk of a lost install race is gone.
- **Removed `InsufficientDataInfo`** — the record struct was never produced by any parser.
- **Settings group name `default` is reserved** — the default group is stored as `default.json`, so a group of that name would share its file. `NameValidation.IsValidGroupName("default")` returns `false`.

---

## [0.15.0] — SessionFailure host control and filter observer hardening

Delta since 0.14.0. Version is `0.15.0` in `Directory.Build.props`.

This release makes `Session` operable after a capture stops: operational `Try*` calls return a `SessionFailure`, listeners and value caches may attach in `Stopped` and backfill the current packet range, and multi-source ingest records the packet-to-frame map under the parse lock. `FilterObserver` rejects a second `flank`, fails containerless protocol presence closed, throws from `IsMatch` when `HasFlank` is true, and densifies field dispatch. Classic filters can turn off the match cache and prune via index groups; decimal digit separators lex as one integer.

### Added

- **`SessionFailure`** — operational `Try*` refusals return `false` with a `SessionFailure` (`SessionErrorCode` plus invariant message). New codes include `QueriesDisabled`, `PacketNotFound`, `JobNotFound`, and `JobTerminal`. Validation faults still throw `SessionException`.
- **`QueriesEnabled`** — false while restart rewrites packets, after restart fails closed, and after shutdown disables reads. A false packet read means “no row” only when this is true.
- **`FilterCompileOptions.EnableMatchCache`** — defaults to `true`. Set `false` for forward-only convert/export so per-id match bitmaps do not grow without bound. Derive keeps the caller's flag.

### Changed

- **Post-Stopped attach** — listeners, value caches, and jobs may be added in `Idle`, `Running`, `Restarting`, or `Stopped`. `ShuttingDown` is refused. An attach after packets exist is notified for the current id range. Frame sources stay `Idle` only.
- **Listener filter gate** — `Matching` `TryReadPackets` and restart rebind share one gate per listener. `All` reads do not take the gate.
- **Wait and shutdown timeout** — one budget for every source job together, not a fresh timeout per source.
- **Idle source remove** — `TryUnsubscribe` can remove a not-yet-started source. `FrameSourceInfo.Stop` clears the callback only when unsubscribe returns true.
- **Packet-to-frame chunks** — 8192 `long` entries (64 KB), under the large-object heap threshold.
- **Observer field dispatch** — dense field-id → slot tables; leaf tests can stop once the boolean root is permanently decided (flank still samples).
- **Index-group prune** — `CandidateBitmapBuilder` uses `FilterSymbol.IndexGroup` bitmaps when present.
- **`UnknownProtocol`** — reserved; unknown protocol names report `UnknownField` (same message shape as unknown fields).

### Breaking

- **Session `Try*` outs** — operational methods take a trailing `out SessionFailure?`. `TryReadPackets` keeps `out FilterError?` and adds `out SessionFailure? sessionFailure`; exactly one is set on failure. Update every call site.
- **`FrameSourceInfo.RegisterStopCallback`** — takes `Func<bool>` instead of `Action`. Return true only when stop/unsubscribe succeeded.
- **`FilterObserver.IsMatch`** — throws when `HasFlank` is true. Call `TryReadMatch` for flank observers.
- **Observer multi-flank** — a second `flank(...)` in one observer expression is a compile error (at most one flank).
- **Containerless protocol presence on observers** — fails compile with `NeedsFieldTree` instead of throwing from `FieldWatch.Only`.

### Fixed

- **Multi-source ingest** — allocate, parse, and append the packet-to-frame map under one lock so a second source cannot observe the next id before the first frame is stored.
- **Restart / Shutdown** — mutually exclusive; shutdown waiters are always released; the restart factory must not call `Shutdown`, `Restart`, `Dispose`, or `TryStart`.
- **Source-job publication** — `_SourceJobs` is published only when every slot is filled.
- **Foreign listener filter** — a non-`Filter` `IFilter` is rejected before any listener state is stored.
- **Observer `by:` check** — non-integer fields fail the same integer-field check as tree `Filter.Compile`.
- **Decimal digit separators** — `1_000` lexes as one integer (radix forms already did).
- **Lazy materialize coverage** — Filter.Tests exercise two-pass lazy field materialization on miss.

## [0.14.0] — Field watches, Vector ASC layout, and TCP corrections

Delta since 0.13.0. Version is `0.14.0` in `Directory.Build.props`.

This release parses through `Packet.TryParse` and a `ParseOptions` struct, so a field tree, a value cache, and a field watch are independent choices on one call. A filter expression can compile to a tree-free `FilterObserver`. ASC import and export cover Ethernet and CAN XL. TCP analysis, reassembly, and port dispatch match the handshake that was actually seen. `PacketId.Invalid`, a default field cursor, and a full parse-buffer table fail closed.

### Added

- **Field watch** — `ParseOptions.Observers` is a `ParseObserver` list (`IFieldObserver` plus `FieldWatch`) for that parse only. `FieldWatch.None` is the default and reports nothing. `FieldWatch.All` reports every produced field and expands every deferred group. `FieldWatch.Only` names one field or several. `BeginPacket` runs before any `OnField`. The synthetic packet root is not reported. A skip parse delivers `FieldVisit.Value` and no cursor. A build parse can navigate to the parent and to siblings already linked.
- **Filter observer** — `Filter.Compile(expression, stack, in FilterObserverOptions)` or `Filter.TryCompile` returns a `FilterObserver`. It is not a `Filter`. Read `IsMatch` after `TryParse`. When `HasFlank` is true, read `TryReadMatch` before the next frame. A subtree scope (`$udp { ... }`) fails with `FilterErrorKind.NeedsFieldTree`.
- **ASC Ethernet and CAN XL export** — `AscExporter` writes Ethernet as one `ETH` line (hex length, no FCS) and CAN XL as `CANXL` / `XLFF`. 0.13 skipped both as `UnsupportedType`. A length outside the allowed range is `ExportErrorKind.MalformedData`.
- **TCP stream-key settings** — `tcp.stream_key_last_vlan` and `tcp.stream_key_frame` default to false. Set either to true to split `tcp.stream` on the innermost VLAN id or the capture interface.

### Changed

- **ASC timestamps** — line time is whole seconds plus a nanosecond fraction, scaled in `long`. A tenth digit of 5 or more rounds up. Absolute lines replace the clock and add to the header date. Relative lines accumulate, including timestamped lines that are not frames. A relative split file starts at the previous-log absolute time.
- **ASC Ethernet import** — `ETH` and `AFDX` data frames are Ethernet. Wrapped hex joins until `DataLen` is met. `ETH STAT`, `ETH RxEr`, `AFDX STAT`, and `AFDX BUS` are not frames.
- **ASC CAN XL import** — `XLFF` is CAN XL. `CBFF` / `CEFF` stay classic. `FBFF` / `FEFF` stay CAN FD. Channel and the data-length column are decimal. Other numeric columns stay hex under `base dec`. Error and overload frames are SocketCAN error frames.

### Breaking

- **Parse entry** — `Packet.ParseFrame`, `ParseFrameIndexed`, `TryParseFrame`, and `TryParseFrameIndexed` are removed. Parse with `Packet.TryParse` and a `ParseOptions` struct. An id jump and a recycle precondition return `ParseFailure` and do not throw. `RecycleError` remains the code used inside packet recycle.
- **ASC text from 0.13** — CAN FD DLC is one hex digit under `base hex` (`12` becomes `C`). LIN channel 1 is `Li`, not `L1`. FlexRay writes a hex cycle, NM `0`, sync `0`, and a hex byte count, not a payload-word count and a decimal cycle. `AscSource` reads this layout. The token `L1` is not channel 1.

### Fixed

- **TCP keep-alive, FIN, and window scale** — a keep-alive (one sequence before next, 0 or 1 data bytes) sets `tcp.analysis.keep_alive` and not `tcp.analysis.retransmission`. After a handshake, the server `FIN, ACK` is `CLOSE_WAIT`. A FIN with no pure SYN stays `FIN_WAIT_1`. `tcp.window_size` uses that sender's own SYN shift. SYN and SYN-ACK do not publish `tcp.window_size`.
- **TCP reassembly and HTTP** — an out-of-order segment waits for the hole. A retransmission is not appended twice. The first payload sequence is the left edge. An HTTP/1 request split across segments is one message on the completing segment. Non-HTTP bytes on port 80 set `http.error.not_http`. A client source port of 80 does not select HTTP when the learned server port is elsewhere. HTTP/2 heuristic accepts only the connection preface.
- **TCP stream table** — when `tcp.max_tracked_streams` is full, the next five-tuple sets `tcp.error.stream_limit` and omits `tcp.stream`.
- **ASC CAN FD, classic CAN, LIN, and FlexRay columns** — hex-base FD DLC `12` is rejected; decimal-base DLC `12` is twelve; FD DLC 15 is 64 bytes; classic DLC 15 stores 8 bytes. A remote frame with no DLC is RTR and length 0. LIN channel 1 is `Li`. FlexRay cycle and byte count follow the file base.
- **Invalid packet id** — `Packet.TryParse` with `PacketId.Invalid` returns false and `ParseFailure.InvalidPacketId`. The creating overload leaves `packet` null. The recycle overload leaves the packet unchanged. Id 0 on a fresh stack still parses. The invalid id is not a replay.
- **`IsRoot`** — `Field.IsRoot` and `MutField.IsRoot` are true only for a valid cursor whose storage index is 0. `default(Field)` and `default(MutField)` are not the root.
- **`BindParseBuffer` cap** — the 255th additional buffer is stored and `BufferCount` becomes 256. The next `MutField.BindParseBuffer` returns empty, does not store, and `TryGetEffectLayerKey` on that empty memory is false. The cap is a constant (effect-key bits 31–24).
- **`ChunkedGrowOnlyStore`** — after `Append` returns, every index in `0 .. Count-1` is a published value, or a concurrent `Clear` has set `Count` to 0. `Clear` does not leave a hole at index 0. `Get` returns the constructor's unset sentinel on a miss, not null unless that sentinel is null. `ReadRange(int.MinValue, buffer)` fills every slot with null and returns `buffer.Length`.
- **Name lookup** — a null name throws `ArgumentNullException` from `GetProtocolId`, `GetFieldId`, `GetFieldAliasGroupId`, `GetIndexGroupId`, `GetProtocolTableId`, and `GetHeuristicProtocolTableId` on `Stack` and `StackBuilder`. An unknown name returns null.
- **Invariant error text** — `Invalid protocol ID: {n}` and `Slab allocation failed after {attempts} attempts (requested {count} slots).` format those integers with `CultureInfo.InvariantCulture`.

## [0.13.0] — Vector LIN events, Type 120 Ethernet, and PCAPNG limits

Delta since 0.12.0. Version is `0.13.0` in `Directory.Build.props`.

This release writes Vector LIN event objects and Ethernet Type 120, keeps an explicit BLF channel of 0, and reads PCAPNG captured bytes under one block-size cap. `FrameInterfacePropertyKeys` is no longer a public Core type; the property strings are unchanged.

### Added

- **BLF Ethernet Type 120 export** — `BlfExporter` writes `ETHERNET_FRAME_EX`: a 32-byte header, then the raw frame. VLAN TCI 0, QinQ inner tags, and an FCS trailer survive. Type 71 is not the exporter path. Direction is 0 (RX).
- **`blf.hw_channel`** — a `ushort` on the interface is written at Type 120 offset 6 with flags bit `0x0002`. Readers store a valid Type 120 or Type 102 hardware channel on the same key and keep that interface separate. Absent means the field is omitted.
- **BLF CAN error Type 2** — a SocketCAN frame with the error flag is `CAN_ERROR`, not classic Type 1.
- **BLF LIN events** — data frames (error byte 0, message type 0) are Type 57 with `object_version` 1. CRC / receive / send errors (bits `0x08` / `0x02` / `0x01`) are Types 60, 61, and 58. Sleep (event byte `0x01` or `0x02`) is Type 20. Wakeup (`0x04`) is Type 62. Any other LIN shape is skipped.
- **BLF CAN XL nested classic and FD** — Type 139 with the XLF flag clear reconstructs classic (8 bytes plus the data length) or CAN FD from FDF, BRS, ESI, and the remote-frame flag. Type 140 stays skipped.
- **FlexRay Type 50 channel and dual CRC on export** — Channel A/B is `channelMask`. The ISO header CRC is written to both `headerCrc1` and `headerCrc2`.

### Changed

- **PCAPNG captured length** — `PcapSource` / `PcapStreamSource` expose captured packet bytes only (`Frame.Data` / `Frame.Length`). EPB, obsolete PB, and legacy `orig_len` are not stored.
- **PCAPNG scan continues after a packet skip** — `Open` / `FromData` index the rest of the file. Skips from that pass are raised as `FrameSkipped` on the first `NextFrame` after `Start`. `ErrorToleranceMode.Strict` makes later `NextFrame` calls return null after the first skip. A malformed packet, a missing interface, an unknown DLT (`FrameReadErrorKind.Other`, message `Unknown link-layer type {raw}; frame skipped.`), or an unsupported `if_tsresol` skips that packet and continues. A block boundary that cannot be rounded, is below the minimum size, runs past EOF, exceeds 134348832 bytes, reads short, or has a mismatched trailer raises `FrameSkipped` with `CorruptedBlock` and then stops. The first section header that fails this check throws, and the source does not open.
- **ASC channel lookup** — `AscExporter` still reads `asc.channel`, then `blf.channel`, then its default.
- **PCAPNG `if_name` and `if_fcslen`** — `PcapngExporter` writes `FrameInterfaceInfo.UiName` as IDB `if_name`. A byte at `if.fcs_length` is `if_fcslen`; omit it and option 13 is absent. Per-packet EPB flags are not written. Snap truncation stores `orig_len` from the pre-snap `Frame.Length`.
- **PCAPNG `WithTimestampResolution`** — decimal power-of-ten exponent 0..19 (6 = microseconds, 9 = nanoseconds). Bit 7 or a value above 19 throws `ArgumentOutOfRangeException`.
- **Ethernet Type 120/102 length** — `frame_length` must be at least 14 and those bytes must all be present. A short object fails. Alignment zeros after the frame are not a packet.
- **FlexRay Type 50/66 payload** — ISO length is the even `payloadLength`. Copied bytes come from `payloadLengthValid` and are zero-padded to that length. Exclusive Channel B (`channelMask == 2`) uses `headerCrc2`; every other mask uses `headerCrc1`. Slot and cycle are masked to 11 and 6 bits.
- **BLF object timestamps on export** — nanoseconds (flags word 2) relative to the millisecond `start_date` anchor. A timestamp before that anchor clamps to 0.

### Breaking

- **`FrameInterfacePropertyKeys` left Core.** Use the strings: `blf.channel`, `blf.hw_channel`, `blf.object_type`, `blf.bus_type`, `if.fcs_length`, `if.speed`, `if.snap_length`, `if.filter`, `if.os`, `if.raw_link_type`, `capture.hardware`, `capture.os`, `capture.application`. The C# holders are internal to Sources and Exporters.
- **`blf.channel` 0 is stored as 0.** Omit the property for channel 1. 0.12.0 rewrote 0 to 1.
- **Classic CAN frames are 8 bytes plus the captured data length.** DLC 8 stays 16 bytes. RTR stays 8 bytes and keeps the DLC in byte 4. A fixed 16-byte buffer is gone.
- **LIN byte 5 is the 6-bit id.** Parity bits are not added. Type 57 checksum model 0 or 1 becomes classic or enhanced in byte 4 bits 1-0.
- **BLF timestamp flags must be exactly 1 (10 µs) or 2 (nanoseconds).** Any other word, including a value whose low nibble is 1 or 2, yields timestamp 0.
- **FlexRay channel mapping.** Type 29/41: channel 0 is A, any other value is B. Type 50/66: `channelMask` 1 is A; 0, exclusive B, and A+B are B.
- **`LinLayer` pads the DLT_LIN payload.** Data length 0..4 stores 4 payload bytes; 5..8 stores 8. A 2-byte payload is 12 bytes. The length nibble stays the real data length. Pad bytes are not checksummed.
- **Unsupported `if_tsresol` skips the interface.** A decimal exponent above 19 no longer falls back to nanoseconds. A binary exponent above 63 no longer wraps the clock.

### Fixed

- PCAPNG readers round a leading `block_total_length` up to a multiple of 4 before reading the block. The trailer must equal that rounded length, or round up to it. File and stream readers share one maximum block size (134348832 bytes).
- PCAPNG `if_tsoffset` is applied as seconds after tick conversion. Tick counts above `long.MaxValue` saturate instead of becoming negative.
- PCAPNG export throws `ArgumentOutOfRangeException` when the padded block length does not fit in 32 bits, before any block byte is written.
- `PcapPadding.OptionSize(0)` is 4. An empty SHB hardware string writes a valid section header.
- Disposing a memory-mapped capture throws `AggregateException` when a native view cannot be released. A second dispose does not throw.
- The PCAPNG frame index grows by 4096-entry chunks and does not copy earlier entries.

---

## [0.12.0] — Vector-compatible BLF objects

Delta since 0.11.0. Version is `0.12.0` in `Directory.Build.props`.

This release reads and writes Vector BLF objects using Vector object layouts. Vector captures reconstruct as SocketCAN, DLT_LIN, FlexRay, and Ethernet frames, and `BlfExporter` files those tools can open. CAN XL Type 139 is in the frame-producing set. Inner objects that straddle decompressed containers are stitched.

### Added

- **BLF CAN XL Type 139** — `BlfSource` / `BlfStreamSource` reconstruct SocketCAN XL from Vector `CAN_XL_CHANNEL_FRAME` objects. `BlfExporter` writes the same object from SocketCAN XL (`XLF` on byte 4). Type 140 (XL error) is still skipped.
- **BLF cross-container stitch** — a leftover inner `LOBJ` at a decompressed container tail is prepended to the next blob, capped by `BlfSourceOptions.MaxUncompressedContainerSize` (or `BlfStreamSource.MaxUncompressedContainerSize` before `Start()`). `FrameById` stitches later containers when `object_length` overruns the first blob. Nested containers stay rejected.
- **`/requirements` and `/illustrate`** — freeze `REQ{n}` user-view shall-statements before `/plan` when none exist, and ship a zippable HTML illustration of one concept without product code.

### Changed

- **Breaking (pre-1.0): classic CAN BLF Type 1/86 layout matches Vector `CAN_MESSAGE`.** `flags` is at offset 2, `dlc` at offset 3, extended IDs use CAN ID bit 31, RTR is flags `0x80`. Files written by earlier NetworkInspector builds used a private `dlc@2 flags@3` layout and are not compatible.
- **Breaking (pre-1.0): CAN FD, Ethernet, FlexRay, and LIN BLF payloads match Vector object layouts.** Type 100 is 20 bytes; FD export is Type 101 (40-byte header). Type 71 EtherType/VLAN fields are little-endian in the BLF struct; VLAN detection also accepts QinQ `0x9100` and `0x88A8`. Type 120 is 32 bytes (`frame_length` at 22). Type 102 RX-error is 20 bytes (channel at 2). FlexRay Type 29 is 12 bytes; Type 41 ISO flags come from `frameState`; Type 50/66 flags match Vector `FRAME_FLAG_*` and Type 66 payload starts at 84. LIN frames are DLT_LIN (8-byte header, data padded to 4 or 8). Earlier NetworkInspector-private layouts for those objects are not compatible.
- **BLF `object_length` is unpadded.** Readers advance `max(max(16, object_length), header_size)` and scan one byte at a time for the next `LOBJ`, so packed writers that omit 0–3 alignment zeros still parse.
- **`BlfExporter` stores channel 0 as 1** — Vector tools often reject channel 0. A non-zero `FrameInterfacePropertyKeys.BlfChannel` value is preserved.
- **ASC LIN uses the same DLT_LIN layout** as `BlfSource` (PID at byte 5, DLC in the high nibble of byte 4). The compact pid-plus-length header is gone.

### Fixed

- Classic CAN extended and RTR frames from Vector BLF were mis-parsed because DLC and flags were swapped and EFF lived in the flags byte.
- CAN FD Type 100/101, Ethernet Type 71/120/102, FlexRay Type 29/41/50/66, and LIN objects from Vector BLF were reconstructed with the wrong header sizes, endianness, or compact LIN bytes.

---

## [0.11.0] — Automotive dispatch, packet safety, and settings limits

Delta since 0.10.0. Version is `0.11.0` in `Directory.Build.props`.

This release corrects CAN, LIN, and FlexRay sub-protocol dispatch so Signal Message and other bindings sit beside the container on one identifier table and only for real application payloads. Packet parse, recycle, skip-tree reads, and concurrent field walks fail closed instead of throwing or tearing. Settings and referenced-config JSON honor configurable size and depth caps at construction. ZeroAlloc is 0.6.0.

### Added

- **`Field.TryGetValue` / `Field.TryGetCustomText`** — return `false` for skip-tree children outside the synthetic root and an in-flight skip-tree populator. Skip packets should read only the root; use these instead of `Value` / `CustomText` when a miss is expected.
- **`MutField.TryGetEffectLayerKey` / `MutField.BindParseBuffer`** — protocol parse entry points for effect-layer keys and nested-parse buffer binding. A miss returns `false` or `ReadOnlyMemory<byte>.Empty`; it does not throw.
- **`SettingsManager.MaxConfigFileBytes`** (default 1 GiB = 1073741824) and **`SettingsManager.MaxJsonDepth`** (default 1024) — construction-only caps for persisted settings JSON, the owned-group manifest, and `TryLoadReferencedJsonConfig` (Signal Message, PDU Transport, CAN, SOME/IP, …). Values `<= 0` disable that check.
- **`SettingsManager` / `SettingsManagerFactory.Create`** overloads that take `maxConfigFileBytes` and `maxJsonDepth`.
- CLI `convert` / `export` **`--settings-max-config-file-bytes <bytes>`** — sets `SettingsManager.MaxConfigFileBytes` at construction, before any settings or referenced-config load. Omit for 1 GiB. Values `<= 0` disable the file-size check.
- CLI `convert` / `export` **`--settings-max-json-depth <n>`** — sets `SettingsManager.MaxJsonDepth` at construction. Omit for 1024. Values `<= 0` disable the depth check.
- **`RecycleError.InvalidFieldTree`**, **`CacheStackMismatch`**, **`ParseIdGap`** — `TryParseFrame(recycle)` leaves the recycle packet unchanged and returns the error instead of mutating state.
- **`Stack.WouldJump(PacketId)`** — read-only first-parse gap check used before recycle.

### Changed

- **Breaking (pre-1.0): `Packet.GetEffectLayerKey` and `Packet.BindParseBuffer` are internal.** From `IProtocol.Parse`, call `MutField.TryGetEffectLayerKey` and `MutField.BindParseBuffer`. IPv4, IPv6, TCP, UDP, and SOME/IP return a parse error when the parse slice is not a buffer of the packet.
- **Breaking (pre-1.0): CAN dispatch uses exclusive tables.** Standard 11-bit classic and CAN FD frames (EFF clear) dispatch on `can.id`. Extended 29-bit frames (EFF set) and CAN XL acceptance fields dispatch on `can.extended_id`. CAN XL priority is not a `can.id` key. RTR and error CAN frames do not dispatch. Sub-protocols are siblings of the CAN container (`parentField`), not children of the CAN field.
- **Breaking (pre-1.0): LIN dispatch keys the 6-bit frame ID**, not the protected ID / PID byte. Event frames (`msgType = 3`) and captures with a non-zero error-flags byte do not dispatch. Sub-protocols are siblings of the LIN container.
- **Breaking (pre-1.0): FlexRay null frames (`NFI = 0`) do not dispatch** even when a payload length is declared. Sub-protocols are siblings of the FlexRay container.
- **Breaking (pre-1.0): settings and referenced-config file size cap default is 1 GiB** (`SettingsManager.DefaultMaxConfigFileBytes` = 1073741824), up from 1 MiB. The cap is `SettingsManager.MaxConfigFileBytes` (`long`, construction-only / `SettingsManagerFactory.Create`). Values `<= 0` disable the check.
- **Breaking (pre-1.0): settings and referenced-config JSON depth cap is `SettingsManager.MaxJsonDepth`** (default 1024, was a hardcoded 64). Construction-only. Values `<= 0` disable the check; System.Text.Json still applies a library ceiling.
- **Breaking (pre-1.0): `JsonConfigStream.TryLoad` is not size- or depth-capped.** Callers must bound untrusted streams. File loads still honor `MaxConfigFileBytes` and `MaxJsonDepth`.
- Concurrent field-tree walks wait on **`Packet.WaitUntilFieldPublished`** so a walker that observed a child/sibling pointer cannot read a default `FieldBody` before the matching publish.
- Lazy populator storage is a single published **`LazyPopulatorTable`** so concurrent nested `AppendLazy` cannot tear array/offset on growth.
- Recycle takes an exclusive **`_RecycleGate`** vs concurrent `MaterializeAll`; holding a `Field` across `TryParseFrame(recycle)` is unsupported.
- Additional packet buffers freeze at **`Seal`**; at most 255 additional buffers (effect-layer key packs the index in 8 bits).
- ZeroAlloc **0.6.0**.

### Fixed

- False automotive dispatch from overlapping CAN tables, CAN XL priority on `can.id`, LIN protected-ID keys, FlexRay null-frame payloads, and LIN Event / error-flag captures.
- Torn packet field walks during concurrent parse when a tree link was published before its `FieldBody` slot.
- Effect-layer key lookup throwing on a foreign slice; protocols now fail closed with a parse error.

---

## [0.10.0] — Skip-field-tree parse, frame cache, and grow-only ValueCache

Delta since 0.9.0. Version is `0.10.0` in `Directory.Build.props`.

This release separates decode work from what you keep in memory. Session ingest always uses `FieldTreeMode.Skip` and recycles the throwaway packet; `TryGetPacket` and export Build-reparse from the captured frame. ValueCache is grow-only First/All series with snapshot handles for concurrent reads. `ParseFrameRecorded`, the packet store, and packed frame copy are removed.

### Added

- **`FieldTreeMode`** — last-optional parse argument on `ParseFrame` / `ParseFrameIndexed` and recycle `Try*` variants. `Skip` keeps protocol decode, packet-index presence, and ValueCache record without retaining a FieldBody tree (`HasFieldTree == false`). Default remains `Build`. `ParseFrame` / `TryParseFrame` also take optional `ValueCache? cache` and `bool recordOnReplay` so a replay id can still record (Session PullFill).
- **`ValueCacheSeries.Handle`** — count snapshot with index access, `TryFindPacketId(s)` / `TryFindTimestamp(s)`, row `foreach` / `EnumerateFrom`, SoA `EnumerateChunks` / `EnumerateChunksFrom` (SIMD spans; first chunk sliced from the watermark), and `TryGet*Chunk` clipped to the snapshot.
- **`ReadOnlyValueCache`** — read-only façade (replaces `ValueCacheReaderView`). `ValueCache` and the struct implement `IReadOnlyValueCache`; series implement `IReadOnlyValueCacheSeries` / `IReadOnlyValueCacheSeries<T>`. Session listeners get `ReadOnlyValueCache` and `ReadOnlyValueCacheSeries<T>` (structs; do not box onto the interface). Class `GetSeries<T>` still returns `ValueCacheSeries<T>`; interface/struct getters return `ReadOnlyValueCacheSeries<T>`. `IReadOnlyValueCache.AllSeries` is the read-only list (`ValueCache.Series` stays the writer list). Untyped series interface uses `GetHandle()` so the typed `Handle` property can stay `ValueCacheSeriesHandle<T>`.
- **`ValueCacheBuildOptions` is a `readonly struct`.** `ChunkShift` is validated on assign (4…20). `ValueCache` still takes `ValueCacheBuildOptions?`; omit or pass `null` so defaults (`ChunkShift` 12) apply. Do not pass `default(ValueCacheBuildOptions)`.
- **ZeroAlloc generic `AppendWithCustomText` / `AppendLazyWithCustomText`** — format fragments are not wrapped in `ZA.Lazy` first; skip parse omits display-text allocation unless the tree or cache needs it. Leftover last-arg `ZA.Lazy` is NIGEN015.
- **Filter `NoFieldTree`** — `TryIsMatch` on a skip packet returns `FilterErrorKind.NoFieldTree` (not a negative match), except `AlwaysMatch`.
- Profiling skip counterparts: `parse-random-frames-recycled-skip`, `parse-random-frames-recycled-recorded-skip`, `value-cache-build-all-fields-skip`.
- **`FrameSourceAddOptions`** — per-`TryAddFrameSource` `CacheRandomAccess`. Stream sources are always wrapped. RA wrap is opt-in and holds the inner `Frame` (payload bytes are not copied).
- Profiling `IProfilingScenario.PrepareIteration` is an optional `Action?` (null = no prepare, tight `Run` loop). Throughput and alloc/packet use net `Run` time. Scenario: `cached-frames-hold-reference`.
- **`VALUECACHE_GUIDE.md`** — fill paths, snapshot handles, and Session integration.

### Changed

- Session never retains parsed packets. Ingest always `FieldTreeMode.Skip` and recycles the throwaway packet. `TryGetPacket` / bulk reads always Build-reparse from the cached or RA frame. Caller recycle is per slot.
- On-demand Session caches (`TryAddValueCache`) skip-tee from `TryGetFrame` with `recordOnReplay: true`. They do not walk FieldBodies and do not call `ValueCache.RecordPacket`.
- `ISessionReader.TryGetFrame` returns the captured frame without parsing.
- `SessionOptions.RedissectOnly` is `IndexPackets = false` only. Profiling session scenarios construct the session in `PrepareIteration`, not in `Run`.
- `CachedFrameSource` always holds the inner `Frame`. It does not copy payload bytes. `EstimatedPayloadBytes` / `EstimatedIndexBytes` report held `Frame.Data` lengths and index backing.
- UDP/TCP/ICMPv6 checksum status on Skip uses the IP address caches; ICMPv6 no longer maps a cache miss to `[Bad]`.
- Packet exporters reject skip packets (`HasFieldTree` false) via `ItemSkipped` instead of writing an empty tree.
- Restart re-parses with the original `PacketId` and fails closed (`SessionErrorCode.FrameUnavailable`) when `FrameById` cannot load a mapped frame. PullFill does the same on a `TryGetFrame` miss. A failed Restart leaves pull queries disabled so callers cannot read a torn `PacketCount` / mapping.
- **Breaking (pre-1.0): ValueCache is grow-only First/All series.** `ValueCaptureMode.LastOccurrence`, `ValueCache.BeginPacket` / `EndPacket`, `ValueCacheLimits`, `IsCapacityReached`, `ByteSize`, and specialized series types (`ValueCacheStringSeries`, `ValueCacheBytesSeries`, `ValueCacheIPv6Series`, `ValueCacheUuidSeries`) are gone. Callers use `GetSeries<T>` including `string`, `byte[]`, `IPv6Address`, and `Uuid`. `ValueCacheBuildOptions.ChunkShift` (default 12, allowed 4…20) is passed into every series store. Rows are visible as soon as `Record` appends; concurrent readers may observe a packet that is still being parsed. The cache has no silent capacity drop — it grows with traffic.
- **Breaking (pre-1.0): `ChunkedGrowOnlyStore<T>` mutation is `Append` / `AppendRange` only.** Published slots `0 .. Count-1` are immutable. `Set` / `SetRange` and `ChunkedGrowOnlyLongStore` were removed. Session stores PacketId → (FrameId, FrameSourceId) as packed `long` in `ChunkedGrowOnlyStore<long>` (dense sequential appends).

### Removed

- **Breaking:** `StoreParsedPackets`, `SessionOptions.WithoutPacketStore`, `ISession.StoreParsedPackets`, and `PacketStore`. There is no packet store.
- **Breaking:** `CachedFramePayloadMode`, `CachedFrameSource` payload-mode constructors, `PackedFramePayloadStore`, `SessionOptions.CachedFramePayloadMode`, and `FrameSourceAddOptions.PayloadMode`. Packed-arena copy was removed after it measured ~3× slower than hold.
- **Breaking:** `ValueCacheReaderView`, `ParseFrameRecorded`, `TryParseFrameRecorded`, and `teeOnReplay`. Pass `ValueCache?` and `recordOnReplay` into `ParseFrame` / `TryParseFrame` instead.

### Fixed

- `ValueCache.RecordPacket` begins custom-text and custom-representation series before staging so pull ingest publishes those rows (same begin/commit contract as payload and parse-time tee).
- Session ingest ValueCache profiling reused a `Stack` across iterations so packet ids 0…N were replays and the ingest tee skipped (`udp.srcport` stayed at 0 rows until timeout). Each iteration now builds a fresh `Stack`.
- Session `_TryReparseFrame` no longer swallows parse exceptions (truncated frames already become error packets; OOM and invariant failures propagate).
- `CachedFrameSource` concurrent `FrameById` tests compare against a payload clone taken at `NextFrame`, so a torn publish cannot pass by aliasing the writer’s `Frame.Data`.

---

## [0.9.0] — ValueCaches: parse-time tee and session on-demand fill

Delta since `3c7e46c` (0.8.0). Version is `0.9.0` in `Directory.Build.props`.

This release introduces RAM columnar **ValueCaches**. There are two fill paths: a parse-time tee on the first walk of each packet (`Packet.ParseFrameRecorded`, session ingest via `SessionOptions.ValueCache`), and on-demand fill from sealed packets (`ValueCache.RecordPacket`, session runtime caches via `ISession.TryAddValueCache`). Replays never tee. Filters still read the field tree, not the cache.

### Added

- **`ValueCache`** (`NetworkInspector.Core.ValueCaches`) — single-writer RAM columnar series for selected fields (or all fields). Fill with `RecordPacket` (sealed packet, lookup order) or parse-time tee (`ParseFrameRecorded`). Capture modes first/last/all occurrence; optional custom-text and custom-representation series; sticky packet-id and timestamp monotonic flags; optional row/byte limits (`ValueCacheLimits`). `ValueCacheReaderView` is the zero-allocation read-only façade. `Abandon()` / `IsAbandoned` are public so Session can evict a writer without Core internals.
- **`Packet.ParseFrameRecorded` / `TryParseFrameRecorded`** — first-parse tee into a `ValueCache`, including indexed overloads, first-protocol override, and recycle variants. Replays of an already first-parsed id do not write the cache. Unrecorded `ParseFrame` keeps a predicted null check on the active cache so the tee cannot inflate `AppendChild`.
- **Session ingest value cache** — `SessionOptions.ValueCache` / `ValueCacheListener`. The parse thread tees into the ingest writer (`NotifyOnly` when a listener is set). Exposed as `ISessionReader.IngestValueCache`. Ingest without a listener is listed by `GetValueCaches()` with UiName `ingest`.
- **Session on-demand value caches** — `ISession.TryAddValueCache(IValueCacheListener, ValueCacheRequest, …)` always constructs a new cache and fills it on a dedicated slot thread (`PullFill`: `TryGetPacket` then `RecordPacket`). Runtime caches never tee on the parse thread. `IValueCacheListener.OnNewRows` uses the same coalesced packet-id window as `OnNewPackets`; series indexes come from `ValueCacheSeries.Count`. `ValueCacheId`, `ValueCacheInfo`, `ValueCacheRequest` / `ValueCacheFieldRequest`. Restart abandons writers and rebinds surviving slots.
- **`ChunkedGrowOnlyStore.TryGetPublishedChunk`** — readers slice a published inner chunk by a caller-loaded committed count (used by value-cache series).
- Profiling scenarios: `session-value-cache-ingest-all-fields`, `session-value-cache-ingest-udp-srcport`, `session-value-cache-ondemand-all-fields`, `session-value-cache-ondemand-udp-srcport`, `value-cache-build-all-fields`, `value-cache-read-udp-srcport`, `packet-reparse-read-udp-srcport`, `parse-random-frames-recycled-recorded`. Session value-cache scenarios construct a new `Stack` and `Session` per `Run` so packet ids are first-parses. `session-listener` pulls without `MaterializeAll`; `session-listener-materialized` keeps the full-tree walk. `random-source-parse` / `random-source-parse-materialized` are the no-session counterparts.

### Changed

- **Breaking (pre-1.0): `Packet.TryGetFieldAt` is internal.** Storage indexes stay packet-owned. External navigation uses `RootField()`, Field parent/child/sibling APIs, `IterFieldsDfs` / `IterFieldsFlat`, or `TryGetFieldValue` / `TryGetNextField`.
- Session value-cache bind checks field and group names with `NameValidation.IsValidName` (same rule as stack registration). Invalid identifiers throw `SessionException(ValueCacheInvalidFieldName)` at construction, `TryAddValueCache`, and Restart; well-formed names missing from the stack still throw `ValueCacheUnknownField`. `ValueCacheListener` without `ValueCache` is `ValueCacheListenerWithoutRequest`.
- `MutField.SetCustomText` / `ClearCustomText` / `AppendCustomText` go through `Packet` so parse-time tee can record custom-text series.
- `ValueCache` parse tee uses a compact field-id array (linear scan) when at most 16 fields are recorded, otherwise a dense probe plus a bitset miss. There are no `FrozenDictionary` lookups. Tee hits run through `_TeeHitCold` (`NoInlining`); compact scans unroll one- and two-field lists. `BeginPacket` / `EndPacket` commit only series touched in the active packet (epoch tracking). `Tee` / `TeeCustomText` stay `NoInlining` so they cannot be pulled into `AppendChild`.
- Listener and value-cache slots skip redundant wake signals when the target flag is already set.
- Session first-parse uses a Monitor (`_ParseMutex`) instead of `SpinLock`. One frame parse is long enough that waiting source threads kernel-wait. Re-parse of announced ids stays lock-free. Dense packet ids and protocol-instance mutation remain serialized.
- Value-cache fill no longer rolls back on a protocol exception. Fields already teed (for example Ethernet before a UDP throw) stay in the cache; `packet.error` is still recorded. `RollbackCurrentPacket` / `RollbackActiveValueCache` are gone. `PacketIndex.RollbackCurrentPacket` is unchanged.
- `ValueCache` types live in namespace and folder `NetworkInspector.Core.ValueCaches`. Session listener/slot types live in `NetworkInspector.Sessions.ValueCaches`. Request types (`ValueCacheRequest`, `ValueCacheFieldRequest`) live in `NetworkInspector.Sessions`. Sessions talks to the cache only through public APIs (`RecordPacket`, `Abandon`, `ValueCacheReaderView`); Core does not grant `InternalsVisibleTo` to Sessions.
- `FILTER_GUIDE.md`: filters do not read `ValueCache`; values still come from the field tree. Core and Sessions package READMEs document parse-time tee and session ingest / on-demand caches.
- Version bumped to `0.9.0`.

---

## [0.8.0] — Settings arrays of scalar types, PDU Transport UDP port list

Delta since `36dee43` (0.7.0). Version is `0.8.0` in `Directory.Build.props`.

Settings can now store homogeneous JSON arrays of `bool`, `string`, `double`, `ulong`, and `long`. Protocol authors declare them with `[U64ArraySetting]` (and siblings); generated `RegisterFields` registers and loads them. PDU Transport uses that vehicle to bind several UDP ports.

### Added

- **`SettingType` array arms** — `BoolArray` (7), `StringArray` (8), `F64Array` (9), `U64Array` (10), `I64Array` (11). `SettingValue` factories, equality, hash, and format labels (`[N u64]`, same shape as `[N bytes]`). Getters return **defensive copies**. Empty arrays are valid. Duplicates are preserved.
- **`SettingsRegistrar.Register*ArraySetting`** and **`IReadOnlySettingsManager.Get*ArraySetting`** for all five types. Numeric arrays accept optional per-element `min`/`max` (same `Setting.MinValue` / `MaxValue` as scalars). F64 arrays reject non-finite elements the same way as scalar F64.
- **JSON persistence** — profile/group files store `"name": [1, 2]`. Load of a scalar, a non-array JSON value, a mixed-type array, or a `null` element is `TypeMismatch`, keeps the default, and does not apply a prefix. Out-of-range elements are `OutOfRange` and keep the default (whole array rejected by setting validation).
- **Protocol attributes** — `[BoolArraySetting]`, `[StringArraySetting]`, `[F64ArraySetting]`, `[U64ArraySetting]`, `[I64ArraySetting]` on matching array fields. `ProtocolGenerator` emits `Register*ArraySetting` and `{Field} = Get*ArraySetting(...) ?? {default}`.
- **`pdu_transport.udp_dispatch_ports`** (`U64Array`, default `[]`) — UDP ports in 1–65535 that select PDU Transport on `udp.port`. Protocol-side filter skips out-of-range elements with one `SettingsLoadWarningKind.OutOfRange`; in-range ports still bind. Empty means UDP never calls this parser. Listing a port is parser selection, not a socket listen. UDP still looks up `min(src,dst)` first, then `max` if the first lookup did not consume.

### Changed

- **Breaking (pre-1.0): `pdu_transport.udp_dispatch_port` (U64) removed.** Use `pdu_transport.udp_dispatch_ports` (JSON `[47290, 47291]`). A leftover scalar key or a JSON number (not an array) does not bind PDU Transport.
- `PROTOCOL_GUIDE.md` §10.9 documents the JSON array, host `PreloadValue(..., SettingValue.U64Array([...]))`, leftover-key miss, and UDP first-consumer collisions (for example source `53`).
- Version bumped to `0.8.0`.

---

## [0.7.0] — Concurrent re-parse, protocol-local effects, PDU Transport and Signal Message fixes

Delta since `d4d3511` (0.6.0). Version is `0.7.0` in `Directory.Build.props`.

After the first ordered parse of a packet, later parses of that same packet id are lock-free, field-identical, and safe on any number of threads — including while later ids are still being ingested. Stateful dissectors record a compact protocol-local effect during ingest and replay it on re-parse, so UI, filters, export, and session listeners no longer race on connection trackers, reassembly engines, or fragment buffers.

PDU Transport and Signal Message now share the Ethernet / IPv6 / UDP sibling-dispatch field tree, load extra JSON from a stream or object, and return every `SettingsLoadWarning` to the caller.

### Added

- **`EffectStore<TEffect>`** (`NetworkInspector.Core/Collections/EffectStore.cs`) — append-only sparse store keyed by `(PacketId, layerKey)`. First-parses write in ascending packet-id order; replay binary-searches the packed row, then the nested-layer chain. Duplicate layer keys on the same packet throw. Single ordered ingest writer; lock-free readers.
- **`Packet.GetEffectLayerKey(ReadOnlyMemory<byte> data)`** — packs buffer index (bits 31–24; `0` = `Frame.Data`, `1…` = `Packet.AddBuffer`) and byte offset of the `Parse` slice (bits 23–0). First match wins. `ReadOnlyMemory<byte>.Empty` throws `ArgumentException`; a slice that sits in no packet buffer throws `InvalidOperationException`.
- **`Packet.BindParseBuffer`** — attaches a reassembled payload as an additional packet buffer before nested `Parse`, so inner `GetEffectLayerKey` is stable across ingest and replay. Protocols must pass an owned copy when the payload would otherwise alias `Frame.Data` (TCP single-segment extract).
- **`JsonConfigStream`** — typed JSON load from a caller-owned `Stream` (does not close it; 1 MiB cap, same as file load). Failures map to `SettingsLoadWarning`.
- **`PduTransportRegistration`** — `Register(builder, warnings)`, plus stream and `PduTransportConfig` overloads that merge extra PDU names on top of `pdu_transport.config_file` (empty file is valid). Schema: `Schemas/pdu-transport-config.schema.json`. `PduTransportConfig` / `PduTransportPduEntry` are public.
- **`SignalMessageRegistration.TryLoadConfig(Stream)`** and `Register(builder, Stream)` / `Register(builder, SignalMessagesConfig)` — additional messages on top of `signal_message.config_file`. After `RegisterStandardProtocols`, a later stream register leaves settings untouched. Config models (`SignalMessagesConfig`, `SignalMessageConfig`, `DispatchBinding`, `SignalFieldConfig`, `MuxSignalConfig`, `MuxGroupConfig`) are public.
- **`SessionOptions`** — `Default` (store + index), `WithoutPacketStore`, `RedissectOnly`. `Session(Stack, SessionOptions? options = null)`. `ISession.StoreParsedPackets` / `IndexPackets`.
- **`ISessionReader.TryGetPacket(PacketId, Packet? recycle, out Packet?)`** — reuses the caller’s packet on re-parse. A store hit returns the stored instance and leaves `recycle` untouched. A rejected recycle falls back to a fresh allocation.
- Profiling scenarios: `ParseIngestUdpScenario`, `RedissectParallelUdpScenario`, `SessionConcurrentRedissectScenario`, plus `MemoryFrameSource`.

### Changed

- **Breaking (pre-1.0): first parse requires dense packet ids `0, 1, 2, …`.** `Packet.ParseFrame` / `ParseFrameIndexed` throw `InvalidOperationException` on a jump (for example id 5 after id 0). `Stack.ObserveParse` / `CompleteFirstParse` enforce this on every entry. Re-parse of an already first-parsed id is allowed from any thread. CLI `export` / `convert` packet-id allocator starts at 0.
- **There is no parse-mode parameter.** `ParseContext` does not carry ingest/redissect intent. Each stateful protocol decides via its own `volatile int _IngestWatermark` (`id.Value <= watermark` → replay). The watermark is raised in the outermost `finally` of ingest, including error and exception exits. Nested calls of the same protocol on one packet raise it only once.
- **Stateful protocols record and replay protocol-local effects** instead of mutating shared trackers on re-parse:
  - `UdpProtocol` — `EffectStore<StreamEffect>`; missing effect omits `udp.stream`.
  - `TcpProtocol` — `EffectStore<TcpLayerEffect>` (analysis flags, dispatch mode, reassembled PDU bytes); missing effect falls back to stateless raw-port dispatch. Reassembled PDUs are bound as owned `byte[]`.
  - `IPv4Protocol` / `IPv6Protocol` — `EffectStore<DefragLayerEffect>` on the completing fragment only; missing effect reports fragment fields without reassembly.
  - `SomeIpProtocol` — `EffectStore<SomeIpTpReassemblyResult>`; missing effect reports the segment without reassembly.
- **`IProtocol.Parse` remains the only parser contract.** `Stack.CallProtocol` stamps `ParseContext.SelfProtocolId` only. A raw `protocol.Parse(...)` or a cached `ParseDelegate` is a valid entry; effect keys do not depend on that stamp. Ethernet / Frame / VLAN / LLC / SLL / SLL2 keep `ProtocolId` plus `MutField.CallProtocol` caches.
- **Session ingest stays under `_ParseLock`** with monotonic ids. When `StoreParsedPackets` is `false`, listeners re-parse lock-free via `_TryReparseFrame` while later ids continue to ingest; the source thread recycles its ingest `Packet`. Shutdown keeps queries enabled until listener slots drain, so redissect still works on the last `NewPackets` window. `ISessionReader.PacketIndex` stays `null` when `IndexPackets` is `false`.
- **`PacketIndex.TryBeginPacket`** returns `false` for an already-indexed id (Contains first), so indexed re-parse during a live session is a no-op instead of throwing or double-counting presence bits.
- **Chunk stores stay split:** dense `ChunkedGrowOnlyStore<T>` (`Set` / `Get`) and packed `ChunkedAppendOnlyStore<T>` (`Append` / `Count` / `BinarySearch`) over shared `ChunkedSlotStore<T>`. Mixing `Set` and `Append` on one public instance is unrepresentable. `JsonConfigFile` confines referenced paths with `Path.GetFullPath` plus `_IsPathUnderBase` against the settings storage directory.
- `PROTOCOL_GUIDE.md` section 2 documents first-parse vs re-parse, watermark, packed layer key, `BindParseBuffer`, and the audit of every protocol that keeps cross-packet mutable state. Section 10.9 documents PDU Transport → Signal Message hops, settings vs external JSON, stream merge, sibling field tree, and silent-miss misconfiguration.
- Version bumped to `0.7.0`.

### Fixed

- **PDU Transport field tree put Signal Message under `pdu_transport`.** Dispatch ran on the protocol container and `pdu_transport.pdu` / `id` / `length` / `name` were built lazily in a second pass, so unmatched payload bytes sat as siblings of the PDU metadata and index recording diverged from the visible tree. `Parse` now appends header fields eagerly under `pdu_transport.pdu` and dispatches on `parentField` (`TryCallNextProtocolU64` on `pdu_transport.id`). Signal Message containers are siblings of `pdu_transport`, never children of `pdu_transport.pdu`. `pdu_transport.payload` is appended only when no sub-protocol consumed the payload.
- **PDU Transport / Signal Message registration warnings were incomplete or silent.** File-load failures, additional-stream failures, and field-size clamps are copied onto the caller list (`AppendRegistrationWarnings` / `Register` return values). An additional-stream warning is kept independent of the file warning. Empty Signal Message `dispatch_bindings.table` names now produce an explicit per-message warning instead of being skipped with no diagnostic.
- **TCP single-segment reassembly keyed ingest as the frame and replay as an additional buffer.** Zero-copy extract aliased `Frame.Data`; replay bound `ToArray()` as buffer 1, so `EffectStore.TryGet` missed and nested stateful fields (for example `udp.stream`) disappeared on redissect. Ingest now binds an owned copy, matching IPv4 / IPv6 / SOME/IP-TP.

### Removed

- Lazy PDU Transport populator (`_PopulatePduTransportFields`). Header fields, name lookup, and payload dispatch share the eager `IProtocol.Parse` walk.

---

## [0.6.0] — Filter language, columnar exporters, ParseResult two-method API

Delta since `2edfc3cf` (0.5.0). Version is already `0.6.0` in `Directory.Build.props`.

### Added

- **`NetworkInspector.Filter`** — packable JIT filter language (`Filter.Compile` / `TryIsMatch` / `TryDerive`). Presence-index pruning, subtree `$Name[i?]{…}` scope, and stateful `flank`. Language spec: `NetworkInspector.Filter/FILTER_GUIDE.md`.
- CLI `convert` / `export` **`--filter <expr>`** — keep matching frames/packets. Convert stays a raw frame copy unless a non-empty filter forces parse.
- **Sessions** — `TryAddListener(..., IFilter?)` and filtered `ISessionReader` reads; listeners still notify unfiltered.
- **`NetworkInspector.Exporters` Parquet** — `ParquetExporter` writing a directory dataset (`packets` / `topology` / `catalog` / `fields/field_{id}.parquet`) via shared `ColumnarPacketBatch`. See `Parquet/README.md`.
- **`NetworkInspector.Exporters.DuckDb`** — standalone package for `DuckDbExporter`, writing a single `.duckdb` via `DuckDBAppender` bulk-load (txn-per-flush, single final `CHECKPOINT`). See `NetworkInspector.Exporters.DuckDb/README.md`. `NetworkInspector.Exporters` no longer depends on `DuckDB.NET.Data.Full`.
- Shared `NetworkInspector.Exporters/Columnar/` model: `FieldValueData` / topology / detail flags / `IColumnarBatchSink`.
- **`NetworkInspector.CLI.Core`** — class library hosting convert/export (ExitPointGaps-gated). The `ni` executable is a thin `CliEntry.Run` host. Not a NuGet package (`IsPackable=false`).
- CLI `export`/`convert` `--split-size` uses live `IExportByteProgress.EstimatedOutputBytes` (no filesystem size probes). Parquet/DuckDB also support `--split-count` (sibling dirs / numbered files).
- **Signal Message** — JSON-driven per-message automotive dissectors (`SignalMessageRegistration`, `Schemas/signal-message-config.schema.json`) replacing Signal PDU. FrameBuilder `SignalMessageLayer` / `SignalMessageLayout` match the decoder. Physical signal values are `FieldType.F64`.

### Changed

- **`ParseResult` is a named three-way result** (breaking, pre-1.0): **Ok** (consumed bytes), **`ParseResult.NotDispatched`** (table present, key has no protocol), and **Error**. Public consumption is exactly two methods: `TryPropagateError` (error path; `return` the `out` result) and `TryGetConsumed` (Ok path; `consumed == 0` on miss). `IsSuccess` / `IsNotDispatched` / `IsError` / `TryGetError` are internal. `Value`, `Error`, and `TryGetValue` are removed. `ParseErrorKind.NotDispatched` and `ParseError.NotDispatched` remain removed. Missing or invalid dispatch tables return `ParseErrorKind.ProtocolTableMissing`. Migration: `if (r.IsError) return r;` → `if (r.TryPropagateError(out ParseResult error)) return error;`; miss fallback `r.IsNotDispatched` → `!r.TryGetConsumed(out _)` after the error return; consumed-or-zero `TryGetValue` ternary → `_ = r.TryGetConsumed(out consumed);`.
- Settings read-only surface now returns struct views (`ReadOnlySettingView`, `ReadOnlySettingGroupView`) from `IReadOnlySettingsManager` / `IStack.Settings` instead of `IReadOnlySetting` / `IReadOnlySettingGroup`. Do not assign those structs to the interface types (boxing). Mutable `SettingsManager` / `SettingGroup.Settings` still expose `Setting`.
- Docs and comments no longer describe a shipped `ValueCacheSeries` / parse-time value-cache. That type was never implemented; eager field appends exist so downstream parsers and the presence index can read key fields without materialising lazy groups.
- **PBF format is v1** (magic `NETWORK-INSPECTOR-PBF-FORMAT-v1`). Columnar blocks use the shared `ColumnarPacketBatch` model with native typed columns (plain strings for `FieldType.String` / customs).
- **`StandardBlockBuilder`** — payloads and same-as-previous use Core `FieldValue` / `FieldValueData` plus `PreviousFieldValueStore` (no `FieldValueFormatter` on the Standard value path). JSON Compact uses typed `PreviousFieldStore` (`FieldValue`); PBF Standard uses `PreviousFieldValueStore` (`FieldValueData`).
- Packet IDs in the columnar batch / topology / Parquet / DuckDB schemas use Core `PacketId` as `int` (`INTEGER` / INT32). PBF wire still encodes packet-ID columns as sint64 varints.
- Parquet / DuckDB re-export overwrites prior artifacts at the target path.
- DuckDB export lives in `NetworkInspector.Exporters.DuckDb` (CLI still supports `--format duckdb`).
- Version bumped to `0.6.0`.

### Fixed

- **`Icmpv6Protocol` checksum used the outermost IPv6 addresses.** `_ValidateChecksum` scanned the flat field array with `TryGetFieldValue` (first occurrence wins). UDP/TCP walk previous siblings via `IpAddressExtractor` and take the innermost IP layer — required for tunneled packets. ICMPv6 now uses the same sibling walk.

### Removed

- **`LargeBuffer`** / `LargeBufferElement` / `LargeBufferStreamExtensions` — unused Core buffer type and tests.
- Signal PDU public names (`SignalPduProtocol`, `SignalPduConfig`, `SignalDecoder`) — replaced by Signal Message.
- Exporter-local `TypedFieldValue` / `FieldValueExtractor` — columnar and Standard sinks read `Field` / `FieldValueData` directly.
- String dictionary encoding across PBF Columnar, Parquet, and DuckDB (`StringDictionaryEncoder`, `GlobalStringDictionary`, `WithDictionaryEncoding`, dict index/raw columns and dict tables/files). Strings are stored plainly; a future dedicated compression approach may return later.
- Legacy PBF columnar helpers superseded by `ColumnarPacketBatch` (`ColumnBuilder`, `TopologyEncoder`, `DictionaryEncoder`, `DeltaEncoder`) — deleted from the tree.

---

## [0.5.0] — FlexRay dispatch key, CSharpStyleChecker, ExitPointGaps

Historical section restored from the 0.5.0 release commit (`2edfc3cf`). Changelog at that tag still ended at 0.3.0.

### Fixed

- **FlexRay `flexray.id` dispatch omitted cycle count.** Keys used slot + Channel B only; the same slot on the same channel in different cycles could bind the wrong sub-protocol (including Signal PDU). Keys now encode Frame ID, Channel B, and cycle count via `FlexRayLinkTypeFrame.EncodeDispatchKey`.

### Changed

- CSharpStyleChecker (with bundled ExitPoints) applied to SDK-style C# projects via `Directory.Build.targets`. ExitPointGaps registered as a local dotnet tool; the written release gate is `summary.exitGapCount == 0` (coverage was improved, not yet complete).
- MSBuild/CPM centralised: `RepoRoot`, LangVersion 14, AnalysisLevel `10-recommended`, test-project conventions, floating `CSharpStyleChecker` / `TUnit` `1.*`.
- Agent instructions split into `.github/skills/` (tech + workflow). `CUSTOM_INSTRUCTIONS.md` removed.
- **`.github/workflows/ci.yml` removed** from this repository (CI expected externally or restored later).
- Version bumped to `0.5.0`.

---

## [0.4.0] — ValueCache removal, field alias groups, protocol index fixes

Historical section restored from the 0.4.0 release commit (`8f9b096`). Changelog at that tag still ended at 0.3.0.

### Added

- **Field alias groups** — independent namespace (`eth.addr`, `ip.addr`, `udp.port`, …) on `IStackBuilder` / `IStack`. `GetFieldId` resolves canonical names only and never falls through to aliases.
- `IStack.FrameInterfaceRegistry` and `IncludeExceptionStackTrace` (no downcast to `Stack`).
- `NetworkInspector.Values.Tests` — dedicated coverage for IPv4/IPv6/MAC/EUI-64/UUID/Timestamp.
- Cross-platform GitHub Actions test job (tshark 4.6.x on Ubuntu/Windows/macOS). Removed again in 0.5.0.

### Changed

- TLS index groups: pre-pass over every record in the segment (not only the first) before recording handshake/SNI/ALPN/… groups.
- HTTP (and HTTP/2) body sub-protocol dispatch runs eagerly with a real `ParseContext` so nested index groups are recorded.
- Version bumped to `0.4.0`.

### Removed

- **ValueCache subsystem** (series, builders, `index.value_cache_fields`, `IPacketIndexReader` value-cache members). Presence index is bitmap-only.

---


## [0.3.0] — Bug fixes, copyright update, dependency cleanup

### Fixed

- **`AscExporter` — CAN XL frames misidentified as CAN classic/FD:** CAN XL frames share `LinkType.CanSocketcan` with classic CAN and CAN FD but are distinguished by the XLF bit (bit 7 of byte 4 in the SocketCAN header). Previously the exporter forwarded CAN XL frames into `TryParseCanFrame`, which interpreted the 12-byte CAN XL header as a malformed classic/FD frame. An early XLF-bit guard now rejects CAN XL frames as `ExportErrorKind.UnsupportedType` before any CAN parsing occurs.
- **`StackBuilder` — post-parser execution order not deterministic:** `RegisterPostParser` appended post-parsers in registration order without sorting, and `Build()` copied the list unsorted. The documented contract (ascending `Priority`, then ascending `Id` as a stable tie-breaker) was not honoured. `RegisterPostParser` now re-sorts the list after every call, and `Build()` sorts the final snapshot before freezing it into the `Stack`.

### Added

- `NetworkInspector.Core.Tests/PostParserTests.cs` — 884-line test file covering sort order with mixed, equal, and negative priorities; full lifecycle (all post-parsers execute, correct protocol context, root-level parent); indexed-parse integration; exception isolation (one failing post-parser does not suppress subsequent ones); and `StackBuilder` round-trips.
- `NetworkInspector.Exporters/README.md` — top-level package readme added to the Exporters project; now included in the NuGet package via `PackageReadmeFile`.

### Changed

- **Copyright notices** — all source files updated to the canonical form `Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.` The `COPYRIGHT` root file now includes the licence statement.
- **`CUSTOM_INSTRUCTIONS.md`** — added an "Implementation Guides" table listing the four mandatory per-component guides (protocol dissectors, frame source readers, exporters, FrameBuilder layers) with their applicability conditions.
- **`NetworkInspector.Core.csproj`** — replaced the hard-coded generator DLL pack path with a dynamic `_PackGenerator` MSBuild target that calls `GetTargetPath` on the generator project, ensuring the correct Debug/Release artifact is always selected.
- **`NetworkInspector.Exporters.csproj`** — added `PackageReadmeFile` and the corresponding `<None Include="README.md" />` pack item so the readme appears on NuGet.org.
- **`Directory.Packages.props`** — `Microsoft.CodeAnalysis.Analyzers` updated from `5.3.0` to `5.3.0-2.25625.1`.
- **`NetworkInspector.Generators.csproj`** — package reference order corrected: `Microsoft.CodeAnalysis.Analyzers` now precedes `Microsoft.CodeAnalysis.CSharp`.
- **`.gitignore`** — added `.vs` directory exclusion.
- Version bumped to `0.3.0`.

---

## [0.2.0] — FrameBuilder, Sources, Exporters, CLI and Test Projects

### Added

**`NetworkInspector.FrameBuilder`** — Typed, allocation-free frame builder library:
- Generic cons-list API for composing protocol stacks at compile time with full type safety.
- Layers: Ethernet, VLAN, Linux SLL/SLL2, LLC/SNAP, IPv4, IPv6 (with extension headers), TCP, UDP, ICMP, ICMPv6, ARP, DHCP/DHCPv6, DNS, TLS, DTLS, HTTP/1.x, WebSocket, SOME/IP, PDU Transport, Signal Message, CAN (classic/FD/XL), FlexRay, LIN.
- Automatic checksum calculation, IP fragmentation, TCP segmentation, and pseudo-header computation.
- Stateful builder for multi-frame streams (TCP sessions, fragmented IP, etc.).

**`NetworkInspector.Sources`** — Frame source readers for capture file formats:
- PCAPNG reader with streaming, random-access, error-tolerance, and memory-mapped I/O.
- Vector BLF reader with LZ4 container decompression, multi-channel demux, and configurable cache budget.
- Vector ASC reader with timestamp normalization and channel filtering.
- Random frame source for synthetic test data generation.
- `CachedFrameSource` — in-memory caching wrapper for repeated random-access reads.

**`NetworkInspector.Exporters`** — Frame and packet exporters:
- PCAPNG exporter with optional LZ4 compression and SHB/IDB metadata.
- BLF exporter with configurable compression (off / fast / best).
- CSV exporter with configurable column definitions and delimiter.
- JSON exporter (compact, pretty, array styles).
- PBF exporter (row-oriented and columnar with optional LZ4 compression).
- ASC exporter for Vector CANalyzer ASCII log files (CAN classic, CAN FD, LIN, FlexRay).
- Plain-text exporter with configurable verbosity levels (summary / standard / full) and value truncation.

**`NetworkInspector.CLI`** — Command-line tool (`ni`):
- `ni convert` — Frame-level format conversion between PCAPNG, BLF, and more. Supports file splitting, progress reporting, error tolerance, and BLF cache budgets.
- `ni export` — Parse and export packets to JSON, PBF, or plain-text with full protocol stack dissection. Supports settings profiles.

**Test Projects:**
- `NetworkInspector.Core.Tests` — 100% coverage of Core internals (roaring bitmap, slab allocator, etc.).
- `NetworkInspector.Protocols.Tests` — Per-dissector tests for all 30 protocols including tshark UAT integration tests.
- `NetworkInspector.FrameBuilder.Tests` — Smoke tests, integration tests, and negative compilation tests for FrameBuilder.
- `NetworkInspector.Sources.Tests` — Reader tests for PCAPNG, BLF, ASC, random, and cached sources.
- `NetworkInspector.Exporters.Tests` — Exporter tests for all formats including round-trip verification with tshark.
- `NetworkInspector.Testing.Tshark` — Shared tshark test helper library used by Protocols.Tests, FrameBuilder.Tests, and Exporters.Tests.

### Changed
- Version bumped to `0.2.0`.
- `NetworkInspector.Core.csproj`: added `InternalsVisibleTo` for `NetworkInspector.Core.Tests` and `NetworkInspector.Exporters.Tests`.
- `NetworkInspector.Protocols.csproj`: added `InternalsVisibleTo` for `NetworkInspector.Protocols.Tests`.
- `NetworkInspector.Exporters` — fixed CA2014: moved `stackalloc` for timestamp formatting buffer outside the column loop in `CsvExporter`.
- `Directory.Packages.props`: added `TUnit` package version entry.

---

## [0.1.0] — Initial Release

### Added

**`NetworkInspector.Core`**
- Protocol stack (`StackBuilder` / `Stack`) — build, configure, and freeze the protocol registry; parse raw frames into typed packet trees.
- Flat field tree — fields stored as a contiguous array of `FieldBody` structs; parent/child/sibling relationships encoded as `ushort` indices for cache-efficient traversal with zero heap pointers.
- Thread-local slab allocators (`SlabAllocator<T>`) — eliminate per-packet GC allocations; three slabs per parsing thread (FieldBody, ChunkDescriptor, LazyPopulator).
- Lazy fields (`LazyPopulator`) — deferred, cached field materialization for expensive computations (formatting, crypto, deep inspection).
- `PacketIndex` — cross-packet roaring bitmap index for constant-time presence queries across captures.
- `FieldValue` — 16-byte discriminated union covering all field types without heap allocation.
- `ParseResult` — 4-byte struct encoding consumed byte count and error code; no exceptions on parse errors.
- Typed dispatch tables (`ProtocolTable`) — `U8`, `U16`, `U32`, `U64`, `String`, and heuristic variants; protocol routing built at stack-construction time with no runtime reflection.
- `DatagramDefragmenter` — IPv4 fragment reassembly with roaring-bitmap completion tracking and FIFO eviction.
- `TwoQueueCache<K,V>` — generic 2Q eviction cache with weight-based capacity.
- `SettingsManager` — typed runtime settings with JSON persistence; loaded by generated `RegisterFields`.
- Roslyn source generator (`NetworkInspector.Generators`, bundled) — processes `[Protocol]`-annotated partial classes and generates: field ID assignment, `RegisterFields`, `OnStart`, `OnShutdown`, dispatch table registration, setting loading, index group wiring, and public name constants. Supported field attributes: `[NoneField]`, `[BoolField]`, `[I64Field]`, `[U64Field]`, `[F64Field]`, `[StringField]`, `[BytesField]`, `[MacField]`, `[IPv4Field]`, `[IPv6Field]`, `[Eui64Field]`, `[UuidField]`, `[TimestampField]`. Diagnostics NIGEN001–NIGEN013.

**`NetworkInspector.Protocols`** — 30 built-in dissectors:
- Link: `FrameProtocol`, `EthernetProtocol`, `VlanProtocol`, `SllProtocol`, `Sll2Protocol`, `LlcProtocol`
- Network: `IPv4Protocol` (with fragment reassembly), `IPv6Protocol` (with extension headers), `ArpProtocol`, `IcmpProtocol`, `Icmpv6Protocol`
- Transport: `TcpProtocol` (with options and heuristic sub-protocol detection), `UdpProtocol`
- Application: `DnsProtocol`, `DhcpProtocol`, `Dhcpv6Protocol`, `HttpProtocol` (HTTP/1.x), `Http2Protocol`, `TlsProtocol` (1.0–1.3), `DtlsProtocol`, `WebSocketProtocol`, `JsonProtocol`, `TextProtocol`
- Automotive: `CanProtocol` (CAN classic / FD / XL), `FlexRayProtocol`, `LinProtocol`, `SomeIpProtocol`, `PduTransportProtocol`, Signal messages via `SignalMessageRegistration`
- Fallback: `DataProtocol`

**`NetworkInspector.Values`** — strongly-typed value types:
- `MacAddress` — 48-bit EUI-48, formatted as `00:1a:2b:3c:4d:5e`
- `IPv4Address` — 32-bit, dotted-decimal notation
- `IPv6Address` — 128-bit, RFC 5952 compressed notation
- `Eui64` — 64-bit EUI-64 identifier
- `Uuid` — 128-bit UUID
- `Timestamp` — nanosecond-precision UNIX timestamp with arithmetic operators and ISO 8601 formatting
