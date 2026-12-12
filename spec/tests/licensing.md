<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Licensing

Cards proving the standalone licensing runtime library (`NetworkInspector.Licensing`), consent persistence and gate, and the offline build collector (`NetworkInspector.Licensing.Build`).

### TEST-LICENSING-STANDALONE

- **Proves:** REQ-LICENSING-STANDALONE
- **Class:** absence
- **Layer:** unit
- **Content:** The test inspects `GetReferencedAssemblies()` on `NetworkInspector.Licensing` and `InternalsVisibleToAttribute` on both `NetworkInspector.Licensing` and `NetworkInspector.Licensing.Build`, and verifies `LicenseInventory.DefaultMaxInventoryBytes == 16 MiB`. Catches unintended non-runtime references or leaked `InternalsVisibleTo` attributes.
- **State:** active · **Status:** ✅

### TEST-LICENSING-ENTRY-MODEL

- **Proves:** REQ-LICENSING-ENTRY-MODEL
- **Class:** boundary
- **Layer:** unit
- **Content:** The test validates exact Unicode scalar boundary lengths (`256`, `128`, `1,024`, `2,048`) including multi-code-unit supplementary characters, verifies CR/LF/TAB are allowed in `Text`, and submits whitespace-only fields, `Cc` controls, `U+2028`, bidi overrides/isolates, unpaired surrogates, whitespace-padded links, hostless links, and userinfo links, verifying every invalid input is refused naming the broken field.
- **State:** active · **Status:** ✅

### TEST-LICENSING-INVENTORY-SET

- **Proves:** REQ-LICENSING-INVENTORY-SET
- **Class:** happy
- **Layer:** unit
- **Content:** The test builds inventories with shuffled/duplicate entries and cross-plane Unicode names (`U+E000` and `U+1F600`), merges them, verifies canonical UTF-8 scalar sort order (`U+E000` before `U+1F600`) and deduplication, and checks `Summary()`, `EntriesByKind()`, and `Filter()` (including whitespace-only query and excluding `Text`).
- **State:** active · **Status:** ✅

### TEST-LICENSING-JSON-CODEC

- **Proves:** REQ-LICENSING-JSON-CODEC
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** The test verifies deterministic 2-space LF JSON round-trip, exact `maxBytes` vs `maxBytes + 1` bounded reading on seekable and non-seekable streams (at most one probe byte), strict schema refusals (including UTF-8 BOM, duplicate object keys, and float `formatVersion`), and sanitization + 200-scalar capping of untrusted JSON reader error messages containing long ANSI/bidi unknown keys.
- **State:** active · **Status:** ✅

### TEST-LICENSING-HASH

- **Proves:** REQ-LICENSING-HASH
- **Class:** happy
- **Layer:** unit
- **Content:** The test verifies `LicenseHash.IsValid`, `TryFormatShort`, `KindName`, refusal of null required members in `Compute`, stability across order/line ends/display-only facts, length framing, empty-set digest, and exact framed SHA-256 parity for `U+E000` vs `U+1F600` in canonical UTF-8 scalar order.
- **State:** active · **Status:** ✅

### TEST-LICENSING-CONSENT-STORE

- **Proves:** REQ-LICENSING-CONSENT-STORE
- **Class:** happy
- **Layer:** unit
- **Content:** The test exercises `MemoryLicenseConsentStore` with multiple hashes, `maxBytes` overflow (`TooLarge`), raw damaged payloads, and `SimulatedWriteFailure`, verifying clean non-throwing storage responses.
- **State:** active · **Status:** ✅

### TEST-LICENSING-FILE-STORE

- **Proves:** REQ-LICENSING-FILE-STORE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** The test exercises `FileLicenseConsentStore`: normalizes a relative root folder to its full path at construction (unaffected by later working-directory changes), writes exact 72-byte `sha256 {hash}\n` marker, replaces a damaged regular marker, preserves foreign files with zero leftover `.tmp` files, and refuses a junctioned/symlinked root folder on both read and write.
- **State:** active · **Status:** ✅

### TEST-LICENSING-CONSENT-GATE

- **Proves:** REQ-LICENSING-CONSENT-GATE
- **Class:** concurrency
- **Layer:** unit
- **Content:** The test verifies `LicenseInventory.Empty` starts `Closed`, startup unreadable storage records `InitialMarkerWarning`, re-entrant store and `Opened` callbacks run outside internal locks without deadlocking, a throwing `Opened` subscriber still lets later `Opened` subscribers run and keeps `TryAccept`/`Refresh` succeeding, a losing concurrent write never sets `MarkerProblem` once `Accepted`, `AcceptedThisRunOnly` promotes cleanly to `Accepted` on `Refresh()` without firing `Opened` twice, and `Broken` refuses all acceptance attempts.
- **State:** active · **Status:** ✅

### TEST-LICENSING-BUILD-CLOSURE

- **Proves:** REQ-LICENSING-BUILD-CLOSURE
- **Class:** happy
- **Layer:** unit
- **Content:** The test runs `LicenseBuildCli.Run` over two synthetic restore graphs with opposite dependency key orders and checks identical `RequiredBy` attribution, byte-identical output JSON, and runtime entries limited to `Application`.
- **State:** active · **Status:** ✅

### TEST-LICENSING-BUILD-FACTS

- **Proves:** REQ-LICENSING-BUILD-FACTS
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** The test runs `LicenseBuildCli.Run` against a `.nuspec` containing colliding nested `<license>` / `<copyright>` / `<projectUrl>` elements under `<dependencies>`, a DTD-bearing `.nuspec`, a credential-bearing `projectUrl`, compound `OR`/`AND` SPDX template expressions, confined auto-discovered root `LICENSE*` files with holder extraction, companion root `NOTICE*`/`THIRD-PARTY*`/`PATENTS*` files alongside explicit license files and SPDX expressions (including `\f` page-break normalization), and invalid UTF-8 license or notice bytes, verifying nested elements are ignored, DTDs and invalid UTF-8 fail with `NILIC003`, unsafe links are omitted, and compound templates, auto-discovered files, and companion notices succeed deterministically.
- **State:** active · **Status:** ✅

### TEST-LICENSING-NOTICES-TEXT

- **Proves:** REQ-LICENSING-NOTICES-TEXT
- **Class:** happy
- **Layer:** unit
- **Content:** The test collects a package carrying an Apache-2.0 expression and a root `NOTICE` file with `--notices-out`, verifies the written `THIRD-PARTY-NOTICES.txt` matches `LicenseInventory.FormatNoticesText()`, uses LF-only UTF-8 without BOM, includes the inventory hash, populated copyright holder, and companion `NOTICE` text with zero `[yyyy]` placeholders, and verifies `ni licenses` exposes the embedded CLI inventory.
- **State:** active · **Status:** ✅

### TEST-LICENSING-BUILD-OVERRIDES

- **Proves:** REQ-LICENSING-BUILD-OVERRIDES
- **Class:** error
- **Layer:** unit
- **Content:** The test submits blank-field and all-null no-op overrides through `LicenseBuildCli.Run`, verifying `NILIC003` refusal, alongside version-pinned overrides succeeding only for the exact matching version.
- **State:** active · **Status:** ✅

### TEST-LICENSING-BUILD-CONFINEMENT

- **Proves:** REQ-LICENSING-BUILD-CONFINEMENT
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** The test verifies canonical path collisions among output paths or between output and input paths fail before touching disk, `ConfinedFile` accepts a junctioned `--packages` root for confined package files while refusing escaping `PackagePath` (`NILIC003`), escaping junctions inside a package (`NILIC002`), and whitespace-only license texts (`NILIC003`), and confirms `--package-inputs` is never written when collection fails.
- **State:** active · **Status:** ✅

### TEST-LICENSING-AGENT-GUIDE

- **Proves:** REQ-LICENSING-AGENT-GUIDE
- **Class:** happy
- **Layer:** unit
- **Content:** The test verifies `docs/agents/licensing.md` exists and is linked from `docs/agents.md`, and executes the worked licensing API and CLI calls documented in the guide end-to-end.
- **State:** active · **Status:** ✅
