<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Setting

**Purpose:** Hold, validate, format, and persist the typed configuration values and trust-boundary limits of an application
across restarts, profiles, and concurrent processes, writing only what a user changed.
**Consumers:** library and application developers who declare settings, groups, storage layouts, and profiles and read values
in code; operators and end users who write setting values as text or JSON and read warnings and refusals.
**Not for:** choosing which settings exist or who may change them, rendering a settings user interface (covered by
[settings](settings.md)), storing secrets, credentials, or tokens, or enforcing limits inside a parser loop (covered by
[limit](limit.md)).

Exact grammars, types, warning kinds, and file formats: [settings reference](../../docs/reference/settings.md). Architecture:
[settings](../../docs/architecture.md#settings).

### Foundation, names, and values

- **REQ-SETTING-STANDALONE** — The system shall offer the settings as a reusable library that depends on no other library of
    the product except the [limits library](limit.md) and carries no application-specific folder names, file names, or
    application-specific vocabulary in user-facing messages and loader-limit texts.
  - **Done when:** A test inspects the settings assembly's references and finds only the runtime, the invariant text helper,
    and `NetworkInspector.Limits`, and loader-limit texts contain no application-specific vocabulary.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/NetworkInspector.Settings.csproj`](../../NetworkInspector.Settings/NetworkInspector.Settings.csproj)

- **REQ-SETTING-NAME-GRAMMAR** — The system shall accept a setting name only in the
    [setting name grammar](../../docs/reference/settings.md#name-grammars), a group name only as `""` or a lower-case setting
    name other than `default`, a UI name only as non-empty Unicode text free of control characters, and a description (when
    present) as arbitrary tooltip-safe Unicode prose allowing `\n` and `\r` while refusing all other `Cc` control characters,
    running each check in linear time without heap allocation.
  - **Done when:** `app.greeting`, `_a.B_2`, group `""`, group `net.tls`, UI name `Größe (MiB)`, and descriptions `""` and
    `"100% & flags\nLine 2"` are accepted; `""`, `.a`, `a.`, `a..b`, `1a`, `a-b`, `ä`, group `default`, group `Net`, UI name
    `""`, UI name `"Line\n2"`, and descriptions `"bad\0desc"`, `"bad\tdesc"`, and `"bad\x1Bdesc"` are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingNames.cs`](../../NetworkInspector.Settings/SettingNames.cs) `SettingNames`

- **REQ-SETTING-STORAGE-LAYOUT** — The system shall require an immutable storage layout for every filesystem-persisting
    settings manager, profile operation, and path resolution, exposing fixed folder constants `"application"` and `"profiles"`
    and validating application name, lock file name (default `.settings.lock`), and manifest file name (default
    `.settings-owned`) by the [storage layout rules](../../docs/reference/settings.md#storage-layout-rules).
  - **Done when:** Creating a layout for `TestApp` exposes `application`, `profiles`, `.settings.lock`, and `.settings-owned`;
    invalid names, reserved collisions, missing leading dots, `.json` endings, and colliding lock/manifest names are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsStorageLayout.cs`](../../NetworkInspector.Settings/SettingsStorageLayout.cs) `SettingsStorageLayout`

- **REQ-SETTING-STORAGE-NAMES** — The system shall map any name of 1 to 256 UTF-16 code units to a portable storage name by
    the [storage name mapping](../../docs/reference/settings.md#storage-name-mapping) — keeping direct names up to 120 code
    units (except device names), mapping longer or device names to `<prefix>~<16-hex-fnv1a>` without splitting UTF-16
    surrogate pairs at the 100-code-unit prefix boundary, storing full names in atomic `.name` sidecars with collision refusal,
    validating every storage-name component passed to sidecar read, write, or delete helpers as a single plain filename
    segment (refusing empty names, `.`, `..`, path separators, drive/root prefixes, and control characters so sidecar I/O can
    never escape the parent folder),
    and refusing empty names or names above 256 code units.
  - **Done when:** Direct names stay unmapped, long and device names round-trip via `.name` sidecars, a supplementary-plane
    character at index 99 is never split, oversized or tampered sidecars are rejected, traversal/separator storage names are
    refused without touching outside files, and collisions are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/StorageNames.cs`](../../NetworkInspector.Settings/StorageNames.cs) `StorageNames`

- **REQ-SETTING-PROFILE-SYNTAX** — The system shall validate a profile name by syntax only using the
    [profile name grammar](../../docs/reference/settings.md#name-grammars) (1 to 256 ASCII `[A-Za-z0-9 ._-]`, no leading or
    trailing space or dot, not an OS device name, with no reserved-folder exclusion) reporting exact refusal strings in order.
  - **Done when:** `Work Profile_1`, `application`, `logs`, and `webview` are accepted; `""`, 257-char names, `a/b`, leading or
    trailing spaces/dots, and `NUL` are refused with the exact rule text.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/ProfileNames.cs`](../../NetworkInspector.Settings/ProfileNames.cs) `ProfileNames`

- **REQ-SETTING-VALUE-TYPES** — The system shall represent immutable setting values across all thirteen value payload kinds
    (defaulting to boolean `false`, with `Path` and `PathArray` reusing string and string-array payloads), isolating byte and
    array payloads from caller mutation, extracting only on matching type, and comparing/hashing by type and content with IEEE
    754 bit-pattern equality on 64-bit floats.
  - **Done when:** All thirteen value types round-trip, caller mutation of source/extracted arrays does not mutate stored
    values, `NaN` bit patterns equal with equal hash, `+0.0 != -0.0`, and wrong-type extraction returns `false`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingValue.cs`](../../NetworkInspector.Settings/SettingValue.cs) `SettingValue`, [`NetworkInspector.Settings/SettingType.cs`](../../NetworkInspector.Settings/SettingType.cs) `SettingType`

- **REQ-SETTING-VALUE-LABEL** — The system shall format any setting value into a culture-independent short display label by the
    [display labels](../../docs/reference/settings.md#display-labels), both as a string and into caller-supplied character or
    UTF-8 byte buffers without heap allocation (returning `false` with zero written when the buffer is too small).
  - **Done when:** Display labels for bool, bytes, enum, arrays, integers, and limits format into caller spans with zero
    allocations and fail cleanly with zero written when the span is too short.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingValue.cs`](../../NetworkInspector.Settings/SettingValue.cs) `SettingValue.TryFormat`, `SettingValue.ToString`

- **REQ-SETTING-ENUM-METADATA** — The system shall hold allowed enum entries as an immutable, thread-safe sequence of name and
    64-bit unsigned number pairs in registration order with case-insensitive name lookup and numeric lookup, refusing duplicate
    numbers, duplicate names ignoring case, or unnamed entries.
  - **Done when:** Metadata looks up names ignoring case and numbers concurrently while preserving registration order, and
    refuses duplicate numbers, duplicate names, or empty names at construction.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/EnumSettingMetadata.cs`](../../NetworkInspector.Settings/EnumSettingMetadata.cs) `EnumSettingMetadata`

- **REQ-SETTING-ACTIVATION** — The system shall record an activation mode (`Immediate` by default, `SessionReset`, or
    `Restart`) on each declared setting as readable metadata while updating the setting's current value immediately on apply.
  - **Done when:** Default and restart activation settings report their declared modes and both update current values
    immediately upon apply.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingActivation.cs`](../../NetworkInspector.Settings/SettingActivation.cs) `SettingActivation`, [`NetworkInspector.Settings/Setting.cs`](../../NetworkInspector.Settings/Setting.cs) `Setting.Activation`

- **REQ-SETTING-ORPHANS** — The system shall retain stored JSON values for unregistered settings as orphaned entries carrying
    group name, setting name, and isolated JSON payload, saving them back unchanged and applying them upon late registration.
  - **Done when:** Loading an unregistered key preserves it as an isolated orphan across save and applies it when the setting
    is later registered.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/OrphanedSettingValue.cs`](../../NetworkInspector.Settings/OrphanedSettingValue.cs) `OrphanedSettingValue`, [`NetworkInspector.Settings/SettingsManager.cs`](../../NetworkInspector.Settings/SettingsManager.cs) `SettingsManager`

- **REQ-SETTING-FAILURE-MODEL** — The system shall report registration, name, UI-name, description, type-mismatch, validation,
    and persistence failures through structured exception types carrying the offending name/text, expected/actual types,
    constraint text, or persistence cause without exposing secret values.
  - **Done when:** Duplicate names, invalid names/UI names/descriptions, type mismatches, validation failures, and persistence
    failures carry their exact structured properties and messages.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsException.cs`](../../NetworkInspector.Settings/SettingsException.cs) `SettingsException`, [`NetworkInspector.Settings/PersistenceSettingsException.cs`](../../NetworkInspector.Settings/PersistenceSettingsException.cs) `PersistenceSettingsException`

### Loader limits, validation, and codecs

- **REQ-SETTING-LIMIT-FILE-SIZE** — The system shall enforce `settings.maxFileSize` (bytes, default `64 MiB`, range `1 KiB` –
    `1 TiB` or `off`) on settings files, manifests, referenced configuration files, and configuration streams, checking both
    reported length and actual bytes read on input as well as newly serialized outgoing group files and ownership manifests
    before writing or deleting files on disk, and reporting the limit hit sentence.
  - **Done when:** Files or streams exceeding the configured size limit are skipped or refused on read, outgoing group files
    and ownership manifests exceeding the limit fail closed before touching disk with the hit sentence naming
    `settings.maxFileSize`, while values at the limit or with `off` succeed.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsLimits.cs`](../../NetworkInspector.Settings/SettingsLimits.cs) `SettingsLimits.MaxFileSize`, [`NetworkInspector.Settings/SettingsFileAccess.cs`](../../NetworkInspector.Settings/SettingsFileAccess.cs) `BoundedReadStream`

- **REQ-SETTING-LIMIT-JSON-DEPTH** — The system shall enforce `settings.maxJsonDepth` (count, default `64`, range `4` – `1,024`
    or `off`) on settings files, referenced configuration files, and configuration streams, with `JsonDepthProbe` clamping
    closing brackets at `0` so leading closing brackets never undercount depth.
  - **Done when:** Files exceeding `settings.maxJsonDepth` (including files with leading `}}}}`) are reported with the hit
    sentence naming `settings.maxJsonDepth`, while nesting within range or `off` loads.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsLimits.cs`](../../NetworkInspector.Settings/SettingsLimits.cs) `SettingsLimits.MaxJsonDepth`, [`NetworkInspector.Settings/SettingsFileAccess.cs`](../../NetworkInspector.Settings/SettingsFileAccess.cs) `JsonDepthProbe`

- **REQ-SETTING-LIMIT-LOCK-WAIT** — The system shall enforce `settings.folderLockTimeout` (duration, default `2 s`, range
    `100 ms` – `1 h` or `off`) when acquiring settings or profile folder locks, failing closed with the hit sentence naming
    `settings.folderLockTimeout` when contention exceeds the timeout.
  - **Done when:** A save against a held folder lock fails closed naming `settings.folderLockTimeout` and the configured
    duration without modifying the folder.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsLimits.cs`](../../NetworkInspector.Settings/SettingsLimits.cs) `SettingsLimits.FolderLockTimeout`, [`NetworkInspector.Settings/SettingsManager.cs`](../../NetworkInspector.Settings/SettingsManager.cs) `SettingsManager`

- **REQ-SETTING-LIMIT-GROUP-FILES** — The system shall enforce `settings.maxGroupFiles` (count, default `1,024`, range `1` –
    `1,000,000` or `off`) during folder loads by enumerating directory entries lazily without buffering an unbounded listing
    before enforcing the cap (resolving `settings.json` directly first when own limits are registered), emitting
    `TooManyGroupFiles` naming `settings.maxGroupFiles` while keeping
    already loaded groups.
  - **Done when:** Loading more group files than `settings.maxGroupFiles` stops enumerating lazily at `maxGroupFiles + 1`
    (resolving `settings.json` first when own limits are registered), loads up to the cap, and emits one `TooManyGroupFiles`
    warning naming `settings.maxGroupFiles`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsLimits.cs`](../../NetworkInspector.Settings/SettingsLimits.cs) `SettingsLimits.MaxGroupFiles`, [`NetworkInspector.Settings/SettingsManager.cs`](../../NetworkInspector.Settings/SettingsManager.cs) `SettingsManager.Load`

- **REQ-SETTING-LIMIT-TEXT-LENGTH** — The system shall enforce `settings.maxTextLength` (count, default `1,048,576`, range `1`
    – `1,073,741,824` or `off`) before parsing or allocating for value text, reporting `SettingProblemKind.TextTooLong` with
    the hit sentence naming `settings.maxTextLength`.
  - **Done when:** Parsing text longer than `settings.maxTextLength` returns `TextTooLong` naming the measured length and
    `settings.maxTextLength`, while texts within range or with `off` parse.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsLimits.cs`](../../NetworkInspector.Settings/SettingsLimits.cs) `SettingsLimits.MaxTextLength`, [`NetworkInspector.Settings/SettingValueText.cs`](../../NetworkInspector.Settings/SettingValueText.cs) `SettingValueText`

- **REQ-SETTING-LIMIT-CATALOG** — The system shall publish all five loader limits in group `settings` as one duplicate-free
    catalog (`SettingsLimits.All`) and provide `SettingsLimitValues` validating every member against its declaration range.
  - **Done when:** `LimitCatalog.Check(SettingsLimits.All)` returns zero problems, defaults match the table, and invalid
    starting values are rejected.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsLimits.cs`](../../NetworkInspector.Settings/SettingsLimits.cs) `SettingsLimits`, [`NetworkInspector.Settings/SettingsLimitValues.cs`](../../NetworkInspector.Settings/SettingsLimitValues.cs) `SettingsLimitValues`

- **REQ-SETTING-VALIDATE** — The system shall validate every candidate setting value through one shared rule set
    (`SettingValidation`) across programmatic edits, text parsing, and JSON reading — checking type, finiteness, inclusive
    bounds, allowed enum numbers, path rules, and limit rules with 1-based `element {i}: ` array prefixes.
  - **Done when:** Invalid float (`NaN`), out-of-range integers/arrays, unknown enums, invalid paths, and read-only limits
    produce identical `SettingProblem` kinds and messages across mutators, text codec, and JSON codec.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingValidation.cs`](../../NetworkInspector.Settings/SettingValidation.cs) `SettingValidation`

- **REQ-SETTING-QUOTE-SAFE** — The system shall sanitize untrusted input echoed in refusal and warning messages to at most `32`
    Unicode scalar values (and `200` for parser details) without splitting UTF-16 surrogate pairs, replacing `Cc` control
    characters, `U+2028`, `U+2029`, bidi controls (`U+202A`–`U+202E`, `U+2066`–`U+2069`), and unpaired surrogates with `U+FFFD`
    and appending `…` when cut.
  - **Done when:** `SettingValidation.Quote` and `QuoteMessage` keep surrogate pairs intact at boundaries 32/200 and replace
    every control, line/paragraph separator, bidi control, and lone surrogate with `U+FFFD`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingValidation.cs`](../../NetworkInspector.Settings/SettingValidation.cs) `SettingValidation.Quote`, `SettingValidation.QuoteMessage`

- **REQ-SETTING-TEXT-CODEC** — The system shall parse and format setting values in the culture-independent
    [text form](../../docs/reference/settings.md#validation-problems-text-form-and-json-form) across all setting types,
    round-tripping every formatted value and classifying integer overflow by sign without throwing.
  - **Done when:** All setting types format and re-parse culture-independently (including comma-decimal locales), overflow
    classifies as `BelowMinimum`/`AboveMaximum`, and invalid arrays name the failing 1-based element.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingValueText.cs`](../../NetworkInspector.Settings/SettingValueText.cs) `SettingValueText`

- **REQ-SETTING-JSON-CODEC** — The system shall read and write setting values in the
    [JSON form](../../docs/reference/settings.md#validation-problems-text-form-and-json-form) across all setting types,
    canonicalizing enum names by authoritative numeric value with `EnumNameMismatch` warnings, accepting numeric strings and
    limit unit strings on read, and distinguishing structural type mismatch from content deserialization errors.
  - **Done when:** All setting types round-trip through JSON, mismatched enum names canonicalize with warning, invalid base64
    reports `DeserializationError`, and malformed JSON values never throw unhandled exceptions.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingValueJson.cs`](../../NetworkInspector.Settings/SettingValueJson.cs) `SettingValueJson`

- **REQ-SETTING-EXTERNAL-JSON** — The system shall load typed external JSON from caller-owned streams (without closing them) or
    from files confined to a mandatory base directory — checking both lexical normalization and resolved symlink/junction
    targets against the canonical base directory before opening, enforcing `settings.maxFileSize` and `settings.maxJsonDepth`,
    rejecting JSON `null` roots, and naming only the safe file label in errors.
  - **Done when:** Valid streams and in-base files load, traversal paths, sibling-prefix paths, missing base directories,
    out-of-base symlink targets, null roots, and oversized/over-deep files fail closed without leaking host paths.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/JsonConfigFile.cs`](../../NetworkInspector.Settings/JsonConfigFile.cs) `JsonConfigFile`, [`NetworkInspector.Settings/JsonConfigStream.cs`](../../NetworkInspector.Settings/JsonConfigStream.cs) `JsonConfigStream`

### Model, views, warnings, and registration

- **REQ-SETTING-PATH-TYPES** — The system shall provide `SettingType.Path` (tag `13`) and `SettingType.PathArray` (tag `14`)
    reusing string and string-array value payloads, carrying `SettingPathKind`, validated `*.<alnum+>` filters (refused on
    `Folder` and deduplicated ignoring case), and `AllowsRelativePath` (`Path` only), loading legacy string files unchanged and
    formatting `PathArray` text as JSON arrays so commas and spaces round-trip intact.
  - **Done when:** `Path` and `PathArray` declarations expose kind, filters, and relative flag, load legacy JSON files
    byte-identically, round-trip comma paths in JSON array text form, and refuse invalid filters or filters on folders.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/Setting.cs`](../../NetworkInspector.Settings/Setting.cs) `Setting.Path`, `Setting.PathArray`, [`NetworkInspector.Settings/PathRules.cs`](../../NetworkInspector.Settings/PathRules.cs) `PathRules`

- **REQ-SETTING-PATH-VALUES** — The system shall validate every `Path` and `PathArray` value across defaults, edits, preloads,
    text, JSON, and loads with `SettingProblemKind.InvalidPath` — refusing control characters, disallowed relative paths
    (including bare `\\?\UNC` / `\\.\UNC` on Windows), empty `PathArray` entries, and lexically duplicate `PathArray` entries
    without touching disk or refusing UNC/network paths.
  - **Done when:** Invalid paths, bare `\\?\UNC`, and normalized duplicates are refused with sanitized messages across every
    entry path, while non-existent and valid UNC paths are accepted.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/PathRules.cs`](../../NetworkInspector.Settings/PathRules.cs) `PathRules.ValidateSingle`, `PathRules.ValidateArray`, `PathRules.IsFullyQualified`

- **REQ-SETTING-PLACEHOLDER** — The system shall allow declaring an optional one-line `Placeholder` on every setting type except
    `Bool`, `Enum`, and `Limit` (both on `Setting` factories and `SettingsRegistrar` shortcuts), refusing empty,
    whitespace-only, control-character, or `U+2028`/`U+2029` placeholders and never persisting or returning a placeholder as a
    setting value.
  - **Done when:** Supported types and registrar shortcuts round-trip placeholders on the read-only surface, invalid or
    `U+2028`/`U+2029` placeholders are refused, and saved JSON files contain zero placeholder text.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/Setting.cs`](../../NetworkInspector.Settings/Setting.cs) `Setting.Placeholder`, [`NetworkInspector.Settings/SettingsRegistrar.cs`](../../NetworkInspector.Settings/SettingsRegistrar.cs) `SettingsRegistrar`

- **REQ-SETTING-DECLARE** — The system shall let developers declare settings for all types (validating machine name, group
    name, UI name, optional description, bounds, enum entries, path declarations, placeholders, and limit definitions), bind
    each setting instance to at most one manager, and register groups and settings via the scoped `ref struct`
    `SettingsRegistrar` (including `RegisterPathSetting` and `RegisterPathArraySetting`).
  - **Done when:** All setting factories and registrar shortcuts work, invalid bounds/names/descriptions/double-registration are
    refused, and `SettingsRegistrar` exposes registration without bulk mutation or persistence.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/Setting.cs`](../../NetworkInspector.Settings/Setting.cs) `Setting`, [`NetworkInspector.Settings/SettingsRegistrar.cs`](../../NetworkInspector.Settings/SettingsRegistrar.cs) `SettingsRegistrar`

- **REQ-SETTING-PENDING-APPLY** — The system shall store each setting's current and pending values in one atomic immutable
    snapshot so concurrent readers never observe torn pairs, staging validated edits into pending, promoting pending to current
    on apply, discarding on reset, restoring both to default on reset-to-default, raising `PendingChanged` outside locks only
    when pending state changes, and refusing edits while `SettingsManager.Load` is active.
  - **Done when:** Concurrent readers observe untorn pairs across stage/apply/reset/reset-to-default, notifications fire outside
    locks only on real changes, and edits during load throw `InvalidOperationException`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/Setting.cs`](../../NetworkInspector.Settings/Setting.cs) `Setting.SetPendingValue`, `Setting.TrySetPendingValue`, `Setting.Apply`

- **REQ-SETTING-LIVE-HOLDER** — The system shall give each limit setting its own live `Limit` holder whose object identity
    never changes, isolated per `SettingsManager`, updating atomically on every current-value change while staying unaffected
    by unapplied pending edits.
  - **Done when:** Two managers registering the same `LimitDefinition` hold independent live limits whose ceilings update only
    when current values change and keep stable identity.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/Setting.cs`](../../NetworkInspector.Settings/Setting.cs) `Setting.LiveLimit`

- **REQ-SETTING-INHERITED-OVERRIDE** — The system shall distinguish untouched defaults from explicit overrides on inherited
    limits, local limit options, and signed 64-bit aliases — persisting explicit overrides even when equal to the default until
    reset/unset, allowing non-explicit profile seeding, and converting preloaded unsigned counts on migrated unsigned limits.
  - **Done when:** Explicit defaults persist and report as overrides until reset, seeded options stay non-explicit, and
    preloaded unsigned counts convert cleanly on migrated unsigned limits.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsRegistrar.cs`](../../NetworkInspector.Settings/SettingsRegistrar.cs) `RegisterInheritedLimit`, `RegisterMigratedUnsignedLimit`, `RegisterI64Alias`

- **REQ-SETTING-GROUPS** — The system shall organize settings into named groups (plus default group `""` / `"General"`),
    validating group name, UI name, and optional description at construction and publishing settings as immutable copy-on-write
    snapshots in registration order.
  - **Done when:** Groups validate metadata, preserve registration order, keep prior snapshots immutable on new registrations,
    and serve concurrent readers lock-free.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingGroup.cs`](../../NetworkInspector.Settings/SettingGroup.cs) `SettingGroup`

- **REQ-SETTING-READONLY-SURFACE** — The system shall provide read-only views (`IReadOnlySettingsManager`,
    `ReadOnlySettingsManagerView`, `ReadOnlySettingGroupView`, `ReadOnlySettingView`) exposing counts, storage path, loader
    limits, snapshots, live limits, path metadata, placeholders, and typed lookups without mutation capabilities.
  - **Done when:** Consumers holding only read-only views inspect metadata, values, path rules, placeholders, and live limits
    while having zero mutation or persistence methods.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/ReadOnlySettingsManagerView.cs`](../../NetworkInspector.Settings/ReadOnlySettingsManagerView.cs) `ReadOnlySettingsManagerView`, [`NetworkInspector.Settings/ReadOnlySettingView.cs`](../../NetworkInspector.Settings/ReadOnlySettingView.cs) `ReadOnlySettingView`

- **REQ-SETTING-LOAD-WARNINGS** — The system shall report non-fatal persistence issues via `SettingsLoadWarning` across all
    twelve `SettingsLoadWarningKind` values and return `SettingRegistrationResult` distinguishing `NoPersistedValue` from
    refused persisted values that fell back to defaults.
  - **Done when:** Registration results distinguish default vs. loaded vs. refused values and `SettingsLoadWarning.ToString()`
    formats both group-level and setting-level warnings.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsLoadWarning.cs`](../../NetworkInspector.Settings/SettingsLoadWarning.cs) `SettingsLoadWarning`, [`NetworkInspector.Settings/SettingRegistrationResult.cs`](../../NetworkInspector.Settings/SettingRegistrationResult.cs) `SettingRegistrationResult`

### Manager, persistence, and concurrency

- **REQ-SETTING-MANAGER** — The system shall provide in-memory (refusing persistence with no-storage-path),
    filesystem-backed, and pluggable `ISettingsStore`-backed `SettingsManager` instances (validating starting limits without
    touching disk until I/O), implicit/explicit group registration, case-sensitive lookups, effective JSON depth
    (`1,000,000` when `off`), and rollback-safe validation on duplicate registration.
  - **Done when:** In-memory managers refuse save, persisting managers construct without touching disk, store-backed
    managers expose their store and label, lookups are case-sensitive, and failed registrations never leave half-created
    groups.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManager.cs`](../../NetworkInspector.Settings/SettingsManager.cs) `SettingsManager`

- **REQ-SETTING-STORE-CONTRACT** — The system shall route all `SettingsManager` persistence (`Load`, `Save`, `SaveChanged`,
    `SaveChangedAsync`, `Unset`, ownership manifest reads/writes, temporary-file cleanup, and non-filesystem external
    configuration reads) through a pluggable `ISettingsStore` and exclusive `ISettingsStoreLock` returning bounded
    `SettingsStoreReadResult` (`NotFound` / `Found` / `TooLarge`), providing built-in `FileSettingsStore` (lazy folder
    creation, shared reads, atomic replace, cross-process folder lock) and `MemorySettingsStore` (thread-safe, FIFO
    sync/async exclusive write locking honoring `settings.folderLockTimeout` and cancellation, transactional rollback on
    uncommitted lock disposal, and confined in-memory external configs), refusing non-plain `*.json` group file names and
    never falling back from a non-filesystem store to host disk paths.
  - **Done when:** `MemorySettingsStore` round-trips sparse saves, merges, unsets, own-limits-first loads, lock timeout and
    cancellation, uncommitted lock rollback, and confined external configs without touching disk; `FileSettingsStore` stays
    lazy on construction, enforces bounded reads and filename validation, and cleans only own temp files; custom stores
    work with null `StorageLabel`, skip vanished files, fail closed on unsupported external configs, and map I/O errors to
    `PersistenceSettingsException`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsStore.cs`](../../NetworkInspector.Settings/SettingsStore.cs) `ISettingsStore`, `ISettingsStoreLock`, `FileSettingsStore`, `MemorySettingsStore`

- **REQ-SETTING-PRELOAD** — The system shall let callers preload typed values before registration (precedence over orphans,
    applied even during an active load), consuming the preload on registration and reporting incompatible preloads in the
    registration result while keeping the default.
  - **Done when:** Valid preloads override orphans on registration and incompatible preloads report `TypeMismatch`/`OutOfRange`
    while keeping defaults.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManager.cs`](../../NetworkInspector.Settings/SettingsManager.cs) `SettingsManager.PreloadValue`

- **REQ-SETTING-OWN-LIMITS** — The system shall let callers opt in once via `RegisterOwnLimits` to expose the five `settings.*`
    loader limits backed by the manager's live holders and load `settings.json` first on subsequent loads so stored loader
    limits bound the rest of the same load.
  - **Done when:** Opting in registers all five limits, applies stored `settings.json` limits before other group files in the
    same load, and refuses duplicate or mid-load calls.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManager.cs`](../../NetworkInspector.Settings/SettingsManager.cs) `SettingsManager.RegisterOwnLimits`

- **REQ-SETTING-BULK-OPS** — The system shall support applying all or named dirty settings (atomic validation of named keys,
    deduplicated first-mention order, single `SettingsApplied` outside locks), resetting pending changes, and resetting all
    settings to defaults (refused during active load).
  - **Done when:** Unknown keys fail before applying any change, duplicates apply once, events fire outside locks only on real
    changes, and resets restore pending/default state cleanly.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManager.Keys.cs`](../../NetworkInspector.Settings/SettingsManager.Keys.cs) `SettingsManager.ApplyChanges`, `SettingsManager.ResetChanges`, `SettingsManager.ResetToDefaults`

- **REQ-SETTING-SUGGEST-NAMES** — The system shall rank up to a requested positive count of similar registered setting names
    outside the lock in three tiers (prefix, Levenshtein distance `<= max(2, len/4)`, last dot-segment substring) with ordinal
    tie-breaking.
  - **Done when:** Prefix, typo, and last-segment queries return exact tiered matches up to the requested cap and cap `<= 0` is
    refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManager.Lookup.cs`](../../NetworkInspector.Settings/SettingsManager.Lookup.cs) `SettingsManager.SuggestNames`

- **REQ-SETTING-LOAD** — The system shall load `*.json` group files from storage (`default.json` → `""`, shared read/delete
    access, decoding outside locks), isolating content faults as warnings, applying valid siblings to current and pending
    without change notifications, keeping wrong-group keys as orphans, ignoring explicit `null`, and refusing overlapping loads.
  - **Done when:** Valid keys load while corrupt, oversized, over-deep, invalid-name, and wrong-group entries produce exact
    warnings without aborting startup, and overlapping loads fail.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManager.cs`](../../NetworkInspector.Settings/SettingsManager.cs) `SettingsManager.Load`

- **REQ-SETTING-SAVE** — The system shall save sparse state under the cross-process folder lock within
    `settings.folderLockTimeout`, preflight-checking target and stale files as well as outgoing serialized group files and
    updated ownership manifests against `settings.maxFileSize` before writing or deleting, writing atomically via
    `<target>.<32-lower-hex>.tmp`, deleting only manifest-owned stale group files, cleaning leftover temp files, and preserving
    foreign files.
  - **Done when:** Sparse saves omit defaults, delete emptied owned files, preserve foreign `.json`/`.tmp` files, clean
    leftovers, and fail closed without touching disk when a target file is damaged, was skipped by an incomplete load, or
    when an outgoing group file or manifest exceeds `settings.maxFileSize`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManager.cs`](../../NetworkInspector.Settings/SettingsManager.cs) `SettingsManager.Save`

- **REQ-SETTING-MERGE-SAVE** — The system shall merge named settings and orphans into storage under the folder lock
    (synchronously or asynchronously with cancellation), avoiding disk writes when removing unstored defaults, preserving
    concurrently written sibling keys, deleting emptied group files, and failing closed on corrupt targets or when an outgoing
    serialized group file or updated ownership manifest exceeds `settings.maxFileSize`.
  - **Done when:** Two managers merge distinct keys in one group without lost updates, defaulted keys remove empty files,
    corrupt targets and oversized outgoing group files or manifests fail closed before writing, and cancellation aborts
    cleanly before writing.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManager.Merge.cs`](../../NetworkInspector.Settings/SettingsManager.Merge.cs) `SettingsManager.SaveChanged`, `SettingsManager.SaveChangedAsync`

- **REQ-SETTING-ORPHAN-EDIT** — The system shall return orphaned settings as isolated JSON clones sorted ordinally by group
    then setting name and allow replacing an existing orphan's JSON value within `settings.maxJsonDepth - 1`, rejecting
    registered, unknown, or over-deep values without mutation.
  - **Done when:** Orphans return cloned and sorted, valid orphan updates persist, and registered, unknown, or over-deep
    updates return `false` without mutation.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManager.cs`](../../NetworkInspector.Settings/SettingsManager.cs) `SettingsManager.GetOrphanedSettings`, `SettingsManager.TryUpdateOrphanedValue`

- **REQ-SETTING-UNSET** — The system shall remove a named setting or orphan from disk first under the folder lock (no disk
    touch when neither registered nor orphaned) and then reset memory and raise `SettingsApplied` / `PendingChanged` when
    changed.
  - **Done when:** Unsetting a stored setting removes it from disk and resets it to default with events, unsetting an orphan
    drops it from disk and memory, and unsetting an unknown key touches nothing.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManager.Merge.cs`](../../NetworkInspector.Settings/SettingsManager.Merge.cs) `SettingsManager.Unset`

- **REQ-SETTING-CONCURRENCY** — The system shall execute concurrent registrations, reads, pending edits, bulk ops, similarity
    searches, loads, and saves without data races or deadlocks, running zero I/O, JSON work, or event callbacks under the
    registry lock.
  - **Done when:** Concurrent threads and re-entrant event handlers run against a shared manager without deadlocks, races, or
    torn snapshots.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManager.cs`](../../NetworkInspector.Settings/SettingsManager.cs) `SettingsManager`, [`NetworkInspector.Settings/Setting.cs`](../../NetworkInspector.Settings/Setting.cs) `Setting`

### Path resolution, referenced configuration, and profiles

- **REQ-SETTING-PATH-RESOLVE** — The system shall resolve storage paths from a layout and optional explicit base (`<base>`,
    `<base>/application`, `<base>/profiles/<storageName>`, validating profile names by syntax only) and construct persisting
    managers via `SettingsManagerFactory.Create` and `CreateApplication`.
  - **Done when:** `ResolvePath`, `ResolveApplicationPath`, `Create`, and `CreateApplication` resolve explicit and platform
    default paths, map long profile names, accept names like `application` inside `profiles/`, and reject traversal/device
    names.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManagerFactory.cs`](../../NetworkInspector.Settings/SettingsManagerFactory.cs) `SettingsManagerFactory`

- **REQ-SETTING-REFERENCED-CONFIG** — The system shall load typed external JSON referenced by a `String` or `Path` setting via
    `TryLoadReferencedJsonConfig`, returning `false` with no warning when unregistered/non-string/empty/whitespace, confining
    relative paths under storage path (or app base directory), enforcing live loader limits, and attributing failures as
    `ExternalConfigUnavailable` load warnings.
  - **Done when:** Empty/unset values return `false` with no warning, valid in-base files deserialize, and traversal or missing
    files produce `ExternalConfigUnavailable` warnings with the setting's group and name.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsManagerExtensions.cs`](../../NetworkInspector.Settings/SettingsManagerExtensions.cs) `SettingsManagerExtensions.TryLoadReferencedJsonConfig`

- **REQ-SETTING-PROFILES-FOLDER** — The system shall manage named profiles exclusively inside `<base>/profiles/` serialized by
    `<base>/.profiles.lock` — failing closed naming the path whenever `<base>` or `<base>/profiles` is a regular file or
    broken link (never swallowing listing I/O errors), skipping hidden entries, symlinks/reparse points, and stray files during
    listing and recursive copy, supporting case-only renames with rollback, and refusing deletion of the last profile even
    under concurrent deletes.
  - **Done when:** Top-level folders are ignored, regular-file `<base>` or `profiles` fails closed naming the path, symlinks
    are skipped in listing and copy, case-only renames succeed, and deleting the last profile is refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsProfiles.cs`](../../NetworkInspector.Settings/SettingsProfiles.cs) `SettingsProfiles`
