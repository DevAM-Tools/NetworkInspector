<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Licensing reference (`NetworkInspector.Licensing` & `NetworkInspector.Licensing.Build`)

Complete specification reference for the zero-dependency licensing runtime library (`NetworkInspector.Licensing`) and
the offline build-time collector tool (`NetworkInspector.Licensing.Build`).

## Entry model and validation rules

Each shipped item is represented by an immutable `LicenseEntry`:

| Field | Type | Constraints | Hashed |
|-------|------|-------------|--------|
| `Kind` | `LicenseEntryKind` | Closed enum: `Application` (`application`), `Component` (`component`), `Runtime` (`runtime`), `Asset` (`asset`), `Plugin` (`plugin`), `PluginDependency` (`pluginDependency`) | Yes (wire name via `LicenseHash.KindName`) |
| `Name` | `string` | `1..=256` Unicode scalar values; non-whitespace-only; no `Cc`, `U+2028`, `U+2029`, bidi controls, or unpaired surrogates | Yes |
| `Version` | `string` | `1..=128` Unicode scalar values; non-whitespace-only; no `Cc`, `U+2028`, `U+2029`, bidi controls, or unpaired surrogates | Yes |
| `License` | `string` | `1..=1,024` Unicode scalar values; non-whitespace-only; no `Cc`, `U+2028`, `U+2029`, bidi controls, or unpaired surrogates | Yes |
| `Holder` | `string` | `1..=1,024` Unicode scalar values; non-whitespace-only; no `Cc`, `U+2028`, `U+2029`, bidi controls, or unpaired surrogates | Yes |
| `Text` | `string` | Non-empty and non-whitespace-only; round-trips verbatim; allows `\r`, `\n`, `\t`; forbids all other `Cc`, bidi controls, and unpaired surrogates | Yes (normalized) |
| `Link` | `string?` | When non-null: `1..=2,048` scalar values; no whitespace, `Cc`, `U+2028`, `U+2029`, bidi controls, or unpaired surrogates; absolute `http://` or `https://` URI with non-empty host and no userinfo (`@` refused in authority) | No |
| `RequiredBy` | `string?` | When non-null: `1..=256` scalar values; non-whitespace-only; no `Cc`, `U+2028`, `U+2029`, bidi controls, or unpaired surrogates | No |

Bidirectional controls forbidden everywhere: `U+202A`–`U+202E` and `U+2066`–`U+2069`. Validation runs in field order
(`Kind` → `Name` → `Version` → `License` → `Holder` → `Text` → `Link` → `RequiredBy`) and reports the first broken rule.

## Canonical ordering and presentation

`LicenseInventory` stores deduplicated entries in strict UTF-8 / Unicode scalar value order by:
`Kind` wire name → `Name` → `Version` → `License` → `Holder` → `Text` → `Link` (`null` first) → `RequiredBy` (`null`
first).

Structured presentation helpers on `LicenseInventory`:
- `TryCreate(entries, out inventory, out problem)`: non-throwing constructor equivalent.
- `Summary()`: returns `IReadOnlyList<LicenseSummaryItem>` grouped by exact `License`, sorted descending by `Count` and
  then ascending in UTF-8 scalar order by `License`.
- `EntriesByKind(kind)`: returns entries of `kind` in canonical inventory order.
- `Filter(query)`: trims leading/trailing whitespace; returns all entries if empty; otherwise performs
  case-insensitive substring matching (`StringComparison.OrdinalIgnoreCase`) across `Name`, `Version`, `License`,
  `Holder`, and `RequiredBy` (never `Text` or `Link`) preserving canonical order.
- `NoticesFileName = "THIRD-PARTY-NOTICES.txt"`, `FormatNoticesText()`, and `WriteNoticesText(Stream)`: renders the
  complete inventory in canonical order as deterministic UTF-8 (without BOM) LF plain text carrying the inventory
  SHA-256 hash, entry count, entry metadata, and normalized license/notice texts.

## JSON format (version 1)

- Logical embedded resource name: `LicenseInventory.ResourceName = "NetworkInspector.Licenses.json"`
- Format version: `LicenseInventory.FormatVersion = 1`
- Default byte limit constant: `LicenseInventory.DefaultMaxInventoryBytes = 16 MiB` (aligned with
  `licenses.inventorySize`)
- Indentation: 2 spaces, LF (`\n`) line endings, explicit `null` for `link`/`requiredBy`
- Maximum JSON nesting depth: `8`
- Strict schema: UTF-8 BOM, duplicate object keys, non-integer `formatVersion` tokens, unknown members, missing
  members, and `null` in non-nullable members are refused. Untrusted `JsonException.Message` details are sanitized
  (replacing `Cc`, `U+2028`, `U+2029`, bidi controls, and unpaired surrogates with `U+FFFD`) and capped at `200` total
  Unicode scalar values (including `…`).
- Bounded reads (`TryRead`, `TryReadEmbedded`): seekable streams larger than `maxBytes` are refused before reading;
  non-seekable streams consume at most one overflow probe byte; streams of exact length `Array.MaxLength` check EOF
  cleanly before rejecting.

## Hash specification (`LicenseHash`)

1. **Text normalization (`LicenseHash.NormalizeText`):**
   - Replace `\r\n` and standalone `\r` with `\n`.
   - Trim trailing ASCII spaces (`0x20`) and tabs (`0x09`) from every line; preserve leading indentation and inner empty
     lines.
   - Strip all trailing `\n` characters.
2. **Tuple projection & deduplication (`LicenseHash.Compute`):**
   - Refuse null collection, null entries, undefined kinds, and null required string members (`Name`, `Version`,
     `License`, `Holder`, `Text`).
   - Extract `(KindName(Kind), Name, Version, License, Holder, NormalizeText(Text))` (`Link` and `RequiredBy` excluded).
   - Sort tuples in UTF-8 / Unicode scalar value order and skip adjacent duplicates.
3. **Length-framed SHA-256:**
   - For each unique sorted tuple, frame each of the six UTF-8 strings with its 4-byte little-endian byte length before
     appending its UTF-8 bytes.
   - Encode the 32-byte digest as `64` lowercase ASCII hex characters (`0-9a-f`).
4. **Helpers & reference vectors:**
   - Empty set `[]` → `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`
   - `LicenseHash.IsValid(hash)`: true iff 64 lowercase ASCII hex characters.
   - `LicenseHash.TryFormatShort(hash, out formatted)` / `LicenseHash.Short(hash)`: `sha256 {first4}…{last4}`.

## Consent stores and gate (`LicenseConsent.cs`)

- Canonical marker filename (`FileLicenseConsentStore`): `{RootFolder}/accepted-{hash}.txt`
- Canonical marker payload (`LicenseConsentGate.FormatMarkerContent`): `sha256 {hash}\n` (exact 72 ASCII bytes)
- Maximum marker read size (`LicenseConsentGate.MaxMarkerBytes`): `128` bytes (`LicenseMarkerReadKind.TooLarge` treated
  as damaged)
- `ILicenseConsentStore`: thread-safe persistence abstraction implemented by `MemoryLicenseConsentStore` and
  `FileLicenseConsentStore`
- `FileLicenseConsentStore`: refuses leaf symbolic links and Windows directory junctions on both `RootFolder` and
  `accepted-{hash}.txt`, writes flushed `accepted-{hash}.txt.<32-hex>.tmp` via `FileMode.CreateNew`, atomically moves
  with bounded retry on transient Windows sharing violations, removes `.tmp` in `finally`, replaces damaged regular
  markers, and never modifies other hashes or foreign files
- `LicenseConsentGate`: thread-safe four-state machine (`Closed`, `Accepted`, `AcceptedThisRunOnly`, `Broken`)
  exposing `InitialMarkerDamaged` and `InitialMarkerWarning` (populated when startup marker reading encounters corrupt,
  oversized, or unreadable/refused storage), executing all store I/O and single-shot `Opened` callbacks strictly
  outside internal locks, preventing losing concurrent writes from setting `MarkerProblem` once `Accepted`, and
  promoting `Closed`/`AcceptedThisRunOnly` to `Accepted` on `Refresh()` or retry `TryAccept()`.
  `NetworkInspector.BaseApp.Core.Licenses.LicenseGate` wraps `LicenseConsentGate`, implements `IDisposable`, and
  publishes its `FileSystemWatcher` before enabling events.

## Build collector (`NetworkInspector.Licensing.Build`)

- Public in-process entry point: `LicenseBuildCli.Run(string[] args, TextWriter errors)` (returns `0` ok, `1` errors,
  `2` usage; `Program.Main` sets UTF-8 console input and output encodings).
- Diagnostic codes:
  - `NILIC001`: unknown `license`, `holder`, or `text` (reports entry, version, missing fact, and where to declare it).
  - `NILIC002`: package license file escapes its package folder (rooted, `..`, or OS-canonicalized symlink/junction).
  - `NILIC003`: unreadable/invalid input, DTD in `.nuspec`, escaping `PackagePath`, invalid/blank/all-null overrides,
    override `textFile` outside canonicalized `licenses/`, empty/whitespace-only text, or text/inventory `> 16 MiB`.
  - `NILIC004`: declared asset missing `Name`, `Version`, `License`, `Holder`, or text file.
- Confinement & determinism:
  - `ConfinedFile.IsInside` canonicalizes BOTH the root directory (Windows `CreateFileW` + `GetFinalPathNameByHandleW`,
    Linux/macOS `realpath`) and the open file handle before prefix comparison, failing closed on unexpected prefixes.
  - `AssetsGraph` sorts child dependencies ordinally for deterministic BFS `RequiredBy` attribution.
  - `NuspecFacts` reads only direct children of `<package>/<metadata>` (depth 2).
  - `StandardTexts` bundles six SPDX `v3.29.0` templates (`MIT`, `Apache-2.0`, `BSD-3-Clause`, `BSD-2-Clause`, `ISC`,
    `Zlib`, each carrying `{holder}` and zero unpopulated boilerplate placeholders) and composes compound `OR`/`AND`
    expressions of known templates deterministically; `LicenseCollector` also discovers confined root
    `LICENSE*`/`COPYING*`/`COPYRIGHT*` files in ordinal filename order, extracts copyright holder lines when manifest
    `copyright`/`authors` are omitted, always discovers confined root companion notice files (`NOTICE*`,
    `THIRD-PARTY*`, `THIRD_PARTY*`, `THIRDPARTY*`, `PATENTS`, `PATENTS.*`) even when an explicit `license-file` or
    SPDX expression is used (appending them in ordinal filename order separated by `\n\n---\n\n` unless overridden by
    `textFile`), normalizes historic ASCII form-feed page breaks (`\f`) to `\n`, and rejects invalid UTF-8 files with
    `NILIC003`.
  - Optional `--notices-out <file>` (enabled by default in MSBuild via `NiLicenseEmitNotices`) atomically writes
    `THIRD-PARTY-NOTICES.txt` matching `LicenseInventory.FormatNoticesText()`, copies/publishes it alongside the
    project's binary without transitive `NETSDK1152` collisions, and deletes any stale notices file on failure.
  - `--package-inputs` is written only after inventory validation and size checks succeed, immediately before atomic
    output publication (keeping MSBuild incremental timestamps monotonic).
