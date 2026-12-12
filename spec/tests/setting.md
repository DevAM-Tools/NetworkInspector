<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Setting — test cards

Requirements: [setting](../requirements/setting.md). Reference: [settings reference](../../docs/reference/settings.md).

### TEST-SETTING-STANDALONE

- **Proves:** REQ-SETTING-STANDALONE
- **Class:** happy
- **Layer:** integration
- **Content:** The `NetworkInspector.Settings` assembly references only the .NET runtime, `InvariantStringHelper`, and `NetworkInspector.Limits`, and exposes internals only to its own test project.
- **State:** active · **Status:** ✅

### TEST-SETTING-NAME-GRAMMAR

- **Proves:** REQ-SETTING-NAME-GRAMMAR
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingNames.IsValidName`, `IsValidGroupName`, `IsValidUiName`, and `IsValidDescription` accept valid identifiers, groups, UI names, and tooltip-safe descriptions while refusing invalid forms, reserved `default`, and forbidden control characters.
- **State:** active · **Status:** ✅

### TEST-SETTING-LAYOUT

- **Proves:** REQ-SETTING-STORAGE-LAYOUT
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingsStorageLayout` writes and reads only its configured lock and manifest names, rejects invalid application/lock/manifest names, and exposes fixed `application` and `profiles` constants.
- **State:** active · **Status:** ✅

### TEST-SETTING-STORAGE-DIRECT

- **Proves:** REQ-SETTING-STORAGE-NAMES
- **Class:** happy
- **Layer:** unit
- **Content:** `StorageNames` keeps direct names up to 120 code units unchanged, maps longer and device names deterministically with `.name` sidecars, detects collisions, and refuses traversal, rooted, separator, and control-character storage-name components without touching outside files.
- **State:** active · **Status:** ✅

### TEST-SETTING-STORAGE-SURROGATE

- **Proves:** REQ-SETTING-STORAGE-NAMES
- **Class:** boundary
- **Layer:** unit
- **Content:** `StorageNames.ToStorageName` never splits a UTF-16 surrogate pair at the 100-code-unit mapped prefix boundary, stepping back to 99 so no unpaired surrogate enters the filename prefix.
- **State:** active · **Status:** ✅

### TEST-SETTING-PROFILE-NAMES

- **Proves:** REQ-SETTING-PROFILE-SYNTAX
- **Class:** happy
- **Layer:** unit
- **Content:** `ProfileNames.TryValidateSyntax` accepts valid ASCII profile names including `application`, `logs`, and `webview`, and refuses invalid characters, edge spaces/dots, overlong names, and OS device names.
- **State:** active · **Status:** ✅

### TEST-SETTING-VALUE-TYPES

- **Proves:** REQ-SETTING-VALUE-TYPES
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingValue` constructs, isolates, extracts, hashes, and compares all thirteen value payload kinds including IEEE 754 bit-pattern equality on `double`.
- **State:** active · **Status:** ✅

### TEST-SETTING-VALUE-LABEL

- **Proves:** REQ-SETTING-VALUE-LABEL
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingValue` formats culture-independent display labels into strings and caller spans and fails cleanly on short buffers.
- **State:** active · **Status:** ✅

### TEST-SETTING-ENUM-METADATA

- **Proves:** REQ-SETTING-ENUM-METADATA
- **Class:** happy
- **Layer:** unit
- **Content:** `EnumSettingMetadata` preserves registration order, performs case-insensitive name and numeric lookups, and rejects duplicates or invalid entries.
- **State:** active · **Status:** ✅

### TEST-SETTING-ACTIVATION

- **Proves:** REQ-SETTING-ACTIVATION
- **Class:** happy
- **Layer:** unit
- **Content:** Settings record default `Immediate` and explicit `SessionReset`/`Restart` activation modes while still updating current values immediately upon apply.
- **State:** active · **Status:** ✅

### TEST-SETTING-ORPHANS

- **Proves:** REQ-SETTING-ORPHANS
- **Class:** happy
- **Layer:** unit
- **Content:** Unregistered stored keys survive save as isolated `OrphanedSettingValue` entries and apply when the matching setting is registered later.
- **State:** active · **Status:** ✅

### TEST-SETTING-FAILURE-MODEL

- **Proves:** REQ-SETTING-FAILURE-MODEL
- **Class:** error
- **Layer:** unit
- **Content:** `SettingsException` subtypes carry structured offending names, UI names, descriptions, type mismatches, validation messages, and persistence causes.
- **State:** active · **Status:** ✅

### TEST-SETTING-FILESIZE-DEFAULT

- **Proves:** REQ-SETTING-LIMIT-FILE-SIZE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** `BoundedReadStream` and `SettingsManager` enforce `settings.maxFileSize` at the limit, one byte above, and `off` across reported lengths, streamed bytes, and preflight-serialized outgoing group files and ownership manifests before writing or deleting files on disk.
- **State:** active · **Status:** ✅

### TEST-SETTING-JSONDEPTH-DEFAULT

- **Proves:** REQ-SETTING-LIMIT-JSON-DEPTH
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** `SettingsManager` and `JsonConfigFile` enforce `settings.maxJsonDepth`, reporting hits with the limit sentence while allowing nesting within range or `off`.
- **State:** active · **Status:** ✅

### TEST-SETTING-JSONDEPTH-CLAMP

- **Proves:** REQ-SETTING-LIMIT-JSON-DEPTH
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** `JsonDepthProbe.FileExceeds` clamps closing brackets at `0` so leading `}}}}` cannot push depth negative and hide subsequent deep nesting.
- **State:** active · **Status:** ✅

### TEST-SETTING-LOCKWAIT-DEFAULT

- **Proves:** REQ-SETTING-LIMIT-LOCK-WAIT
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** Contention on a held settings folder lock fails closed after `settings.folderLockTimeout` with the hit sentence naming the key and limit.
- **State:** active · **Status:** ✅

### TEST-SETTING-GROUPFILES-DEFAULT

- **Proves:** REQ-SETTING-LIMIT-GROUP-FILES
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Loading more group files than `settings.maxGroupFiles` enumerates directory entries lazily stopping at `maxGroupFiles + 1` (resolving `settings.json` directly first when own limits are registered), loads up to the limit, and emits `TooManyGroupFiles` naming `settings.maxGroupFiles`.
- **State:** active · **Status:** ✅

### TEST-SETTING-TEXTLEN-DEFAULT

- **Proves:** REQ-SETTING-LIMIT-TEXT-LENGTH
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Parsing value text exceeding `settings.maxTextLength` returns `TextTooLong` before allocating payload buffers.
- **State:** active · **Status:** ✅

### TEST-SETTING-LIMIT-CATALOG

- **Proves:** REQ-SETTING-LIMIT-CATALOG
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingsLimits.All` passes `LimitCatalog.Check` with zero duplicate keys and `SettingsLimitValues` validates defaults and bounds.
- **State:** active · **Status:** ✅

### TEST-SETTING-VALIDATE

- **Proves:** REQ-SETTING-VALIDATE
- **Class:** error
- **Layer:** unit
- **Content:** `SettingValidation` refuses bad values across mutators and codecs with identical `SettingProblem` kinds and messages while leaving state unchanged.
- **State:** active · **Status:** ✅

### TEST-SETTING-QUOTE-SHORT

- **Proves:** REQ-SETTING-QUOTE-SAFE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** `SettingValidation.Quote` and `QuoteMessage` count Unicode scalar values without splitting surrogate pairs and replace controls, `U+2028`/`U+2029`, bidi controls, and lone surrogates with `U+FFFD`.
- **State:** active · **Status:** ✅

### TEST-SETTING-TEXT-ROUNDTRIP

- **Proves:** REQ-SETTING-TEXT-CODEC
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingValueText` parses and formats all setting types culture-independently, round-tripping formatted text and handling overflow/hex/arrays cleanly.
- **State:** active · **Status:** ✅

### TEST-SETTING-JSON-ROUNDTRIP

- **Proves:** REQ-SETTING-JSON-CODEC
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingValueJson` round-trips all setting types through JSON, canonicalizing enums and distinguishing type mismatch from content decoding errors.
- **State:** active · **Status:** ✅

### TEST-SETTING-EXTJSON-LOAD

- **Proves:** REQ-SETTING-EXTERNAL-JSON
- **Class:** happy
- **Layer:** unit
- **Content:** `JsonConfigFile` loads valid in-base JSON files and caller streams while refusing missing bases, traversal paths, null roots, and invalid JSON with safe file labels.
- **State:** active · **Status:** ✅

### TEST-SETTING-EXTJSON-SYMLINK

- **Proves:** REQ-SETTING-EXTERNAL-JSON
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** `JsonConfigFile.TryLoad` resolves symlinks/junctions inside `baseDirectory` and refuses any target resolving outside canonical `baseDirectory`.
- **State:** active · **Status:** ✅

### TEST-SETTING-PATH-DECLARE

- **Proves:** REQ-SETTING-PATH-TYPES
- **Class:** happy
- **Layer:** unit
- **Content:** `Setting.Path` and `Setting.PathArray` expose kind, filters, and relative-path metadata, reject invalid filters/folder filters, and round-trip legacy string JSON files and comma-bearing path arrays.
- **State:** active · **Status:** ✅

### TEST-SETTING-PATH-VALID

- **Proves:** REQ-SETTING-PATH-VALUES
- **Class:** error
- **Layer:** unit
- **Content:** `PathRules` enforces control-character refusal, platform full qualification, and lexical duplicate detection on `PathArray` across defaults, edits, preloads, text, JSON, and loads.
- **State:** active · **Status:** ✅

### TEST-SETTING-PATH-UNC

- **Proves:** REQ-SETTING-PATH-VALUES
- **Class:** boundary
- **Layer:** unit
- **Content:** `PathRules.IsFullyQualified` on Windows returns `false` for bare `\\?\UNC`, `\\.\UNC`, `\\?\UNC\`, and `\\?\UNC\server`, and `true` when `\server\share` is present.
- **State:** active · **Status:** ✅

### TEST-SETTING-PLACEHOLDER

- **Proves:** REQ-SETTING-PLACEHOLDER
- **Class:** happy
- **Layer:** unit
- **Content:** Supported factories and registrar shortcuts round-trip placeholders on the read-only surface, refuse blank/control/`U+2028`/`U+2029` placeholders, and omit placeholders from persisted files.
- **State:** active · **Status:** ✅

### TEST-SETTING-DECLARE

- **Proves:** REQ-SETTING-DECLARE
- **Class:** happy
- **Layer:** unit
- **Content:** `Setting` factories and `SettingsRegistrar` shortcuts (including `RegisterPathSetting` and `RegisterPathArraySetting`) declare settings, validate constraints and descriptions, and enforce single-manager binding.
- **State:** active · **Status:** ✅

### TEST-SETTING-PENDING-APPLY

- **Proves:** REQ-SETTING-PENDING-APPLY
- **Class:** concurrency
- **Layer:** unit
- **Content:** `Setting` stages validated pending values, raises `PendingChanged` outside locks only on real changes, applies/resets atomically, and refuses edits during load.
- **State:** active · **Status:** ✅

### TEST-SETTING-LIVE-HOLDER

- **Proves:** REQ-SETTING-LIVE-HOLDER
- **Class:** happy
- **Layer:** unit
- **Content:** Limit settings own per-manager `Limit` holders with stable identity updated only when current values change.
- **State:** active · **Status:** ✅

### TEST-SETTING-INHERIT-EXPLICIT

- **Proves:** REQ-SETTING-INHERITED-OVERRIDE
- **Class:** happy
- **Layer:** unit
- **Content:** Inherited limits, local limit options, and migrated unsigned limits track explicit overrides, non-explicit seeding, and unsigned preload conversion accurately.
- **State:** active · **Status:** ✅

### TEST-SETTING-GROUPS

- **Proves:** REQ-SETTING-GROUPS
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingGroup` validates metadata, preserves registration order, and serves immutable copy-on-write snapshots.
- **State:** active · **Status:** ✅

### TEST-SETTING-READONLY-VIEW

- **Proves:** REQ-SETTING-READONLY-SURFACE
- **Class:** happy
- **Layer:** unit
- **Content:** `ReadOnlySettingsManagerView`, `ReadOnlySettingGroupView`, and `ReadOnlySettingView` expose metadata, values, path rules, placeholders, and live limits without mutation surface.
- **State:** active · **Status:** ✅

### TEST-SETTING-REG-RESULT

- **Proves:** REQ-SETTING-LOAD-WARNINGS
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingRegistrationResult` and `SettingsLoadWarning` distinguish loaded, default, and refused values and format group/setting warnings accurately.
- **State:** active · **Status:** ✅

### TEST-SETTING-MANAGER-MODES

- **Proves:** REQ-SETTING-MANAGER
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingsManager` handles in-memory vs. persisting modes, duplicate/invalid registration rollback, case-sensitive lookups, and loader-limit snapshots.
- **State:** active · **Status:** ✅

### TEST-SETTING-STORE-CONTRACT

- **Proves:** REQ-SETTING-STORE-CONTRACT
- **Class:** happy
- **Layer:** integration
- **Content:** `ISettingsStore`, `ISettingsStoreLock`, `FileSettingsStore`, `MemorySettingsStore`, and custom stores enforce bounded reads, plain `*.json` filename validation, sparse saves, concurrent sync/async locking with timeout and cancellation, transactional rollback on uncommitted `MemorySettingsStore` locks, confined non-filesystem external configuration loading, and I/O fault mapping.
- **State:** active · **Status:** ✅

### TEST-SETTING-PRELOAD-APPLY

- **Proves:** REQ-SETTING-PRELOAD
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingsManager.PreloadValue` applies valid preloads (including during load) with precedence over orphans and reports type-mismatch/out-of-range preloads cleanly.
- **State:** active · **Status:** ✅

### TEST-SETTING-OWNLIM-FIRST

- **Proves:** REQ-SETTING-OWN-LIMITS
- **Class:** happy
- **Layer:** integration
- **Content:** `SettingsManager.RegisterOwnLimits` binds the five `settings.*` limits to live holders and loads `settings.json` before other group files.
- **State:** active · **Status:** ✅

### TEST-SETTING-BULK-APPLY

- **Proves:** REQ-SETTING-BULK-OPS
- **Class:** happy
- **Layer:** unit
- **Content:** `ApplyChanges`, `ResetChanges`, and `ResetToDefaults` validate named subsets atomically, deduplicate keys, and raise events outside locks only on changes.
- **State:** active · **Status:** ✅

### TEST-SETTING-SUGGEST-TIERS

- **Proves:** REQ-SETTING-SUGGEST-NAMES
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingsManager.SuggestNames` ranks matches in prefix, Levenshtein, and last-segment tiers with ordinal tie-breaking.
- **State:** active · **Status:** ✅

### TEST-SETTING-LOAD-GROUPS

- **Proves:** REQ-SETTING-LOAD
- **Class:** happy
- **Layer:** integration
- **Content:** `SettingsManager.Load` reads valid group files while isolating corrupt syntax, duplicate keys, invalid names, and wrong-group entries as warnings.
- **State:** active · **Status:** ✅

### TEST-SETTING-SAVE-SPARSE

- **Proves:** REQ-SETTING-SAVE
- **Class:** happy
- **Layer:** integration
- **Content:** `SettingsManager.Save` writes only non-default values, deletes emptied owned group files, preserves foreign files, and fails closed before mutating disk on unread, damaged, or oversized outgoing group files or ownership manifests.
- **State:** active · **Status:** ✅

### TEST-SETTING-MERGE-KEYS

- **Proves:** REQ-SETTING-MERGE-SAVE
- **Class:** happy
- **Layer:** integration
- **Content:** `SettingsManager.SaveChanged` merges named keys concurrently across managers without lost updates, removes defaulted keys, and fails closed before writing on damaged files or oversized outgoing group files or ownership manifests.
- **State:** active · **Status:** ✅

### TEST-SETTING-ORPHAN-SORTED

- **Proves:** REQ-SETTING-ORPHAN-EDIT
- **Class:** happy
- **Layer:** unit
- **Content:** `GetOrphanedSettings` returns isolated sorted clones and `TryUpdateOrphanedValue` updates valid existing orphans while refusing registered, unknown, or over-deep inputs.
- **State:** active · **Status:** ✅

### TEST-SETTING-UNSET-APPLIED

- **Proves:** REQ-SETTING-UNSET
- **Class:** happy
- **Layer:** integration
- **Content:** `SettingsManager.Unset` removes stored settings or orphans from disk first, resets in-memory state with events, and leaves disk untouched for unknown keys.
- **State:** active · **Status:** ✅

### TEST-SETTING-SAVE-SNAPSHOT

- **Proves:** REQ-SETTING-CONCURRENCY
- **Class:** concurrency
- **Layer:** integration
- **Content:** Concurrent handlers and persistence operations run without deadlocks, races, or torn snapshots because no I/O or callback runs under the registry lock.
- **State:** active · **Status:** ✅

### TEST-SETTING-FACTORY-RESOLVE

- **Proves:** REQ-SETTING-PATH-RESOLVE
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingsManagerFactory` resolves base, application, and profile paths and creates persisting managers via `Create` and `CreateApplication`.
- **State:** active · **Status:** ✅

### TEST-SETTING-REFCONFIG-LOAD

- **Proves:** REQ-SETTING-REFERENCED-CONFIG
- **Class:** happy
- **Layer:** integration
- **Content:** `TryLoadReferencedJsonConfig` returns absent without warning for empty/unset values, loads valid in-base files under live limits, and emits `ExternalConfigUnavailable` warnings on failure.
- **State:** active · **Status:** ✅

### TEST-SETTING-LAYOUT-ISOLATION

- **Proves:** REQ-SETTING-PROFILES-FOLDER
- **Class:** happy
- **Layer:** integration
- **Content:** `SettingsProfiles` manages profiles exclusively inside `<base>/profiles/`, ignoring top-level, hidden, and invalid folders, copying without lock files, supporting case-only renames, and protecting the last profile.
- **State:** active · **Status:** ✅

### TEST-SETTING-PROFILES-NONDIR

- **Proves:** REQ-SETTING-PROFILES-FOLDER
- **Class:** error
- **Layer:** integration
- **Content:** `SettingsProfiles` fails closed naming the offending path when `<base>` or `<base>/profiles` is a regular file, and skips symlinks/reparse points during listing and recursive copy.
- **State:** active · **Status:** ✅
