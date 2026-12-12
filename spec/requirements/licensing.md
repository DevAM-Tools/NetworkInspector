<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Licensing

**Purpose:** Collect, represent, serialize, hash, present, and persist explicit user acceptance of all open-source and
third-party license inventories shipped by an application, library, or plugin — covering direct and transitive
dependencies, runtimes, and bundled assets — so every user sees the complete structured license inventory once and is
re-prompted automatically whenever any dependency, version, license, copyright holder, or license text changes.
**Consumers:** Library developer (loads embedded or streamed inventories, merges application and plugin inventories,
computes deterministic SHA-256 inventory hashes, groups/filters/summarizes entries for structured presentation, and
guards startup behind a pluggable consent store and gate) · Build and release engineer (collects complete offline
direct and transitive license inventories automatically during builds without hand-kept lists) · Operator and end user
(reviews structured license entries and grants explicit hash-bound acceptance remembered across runs).
**Not for:** Legal advice or license compatibility judging (the library determines and reports licenses; it judges
none), UI popup/page widgets or visual layout styling, application command routing / HTTP / MCP transport, storing user
secrets or credentials in consent markers, or programmatic consent revocation and automatic pruning of superseded
markers.

## User stories

- As an end user, I see every shipped component, its copyright holder, license, link, and full license text in a
  structured list, accept once, and am not asked again until any shipped entry or license text changes. →
  REQ-LICENSING-ENTRY-MODEL, REQ-LICENSING-INVENTORY-SET, REQ-LICENSING-HASH, REQ-LICENSING-CONSENT-GATE
- As a library developer, I plug in my host's persistence backend (memory or filesystem) through one uniform store
  contract without changing consent logic or pulling in UI or base packages. →
  REQ-LICENSING-STANDALONE, REQ-LICENSING-CONSENT-STORE, REQ-LICENSING-FILE-STORE
- As a developer building an application or plugin, my build automatically resolves direct and transitive dependencies
  offline, embeds the canonical inventory, and fails immediately if any license fact is unknown or escapes its package
  folder. → REQ-LICENSING-BUILD-CLOSURE, REQ-LICENSING-BUILD-FACTS, REQ-LICENSING-BUILD-OVERRIDES,
  REQ-LICENSING-BUILD-CONFINEMENT

### Packaging and standalone boundary

- **REQ-LICENSING-STANDALONE** — The licensing runtime library (`NetworkInspector.Licensing`) shall depend exclusively
    on the .NET runtime with zero third-party or sibling-package references and zero `InternalsVisibleTo` attributes on
    both `NetworkInspector.Licensing` and `NetworkInspector.Licensing.Build`, publishing
    `LicenseInventory.DefaultMaxInventoryBytes` (`16 MiB`, aligned with `licenses.inventorySize`) and a public
    `LicenseBuildCli.Run` entry point on the build tool.
  - **Done when:** An assembly inspection test reads `GetReferencedAssemblies()` and `InternalsVisibleToAttribute` on
    `NetworkInspector.Licensing` and `NetworkInspector.Licensing.Build` and observes only .NET runtime references on
    `NetworkInspector.Licensing` and zero `InternalsVisibleTo` attributes on either assembly.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing/NetworkInspector.Licensing.csproj`](../../NetworkInspector.Licensing/NetworkInspector.Licensing.csproj), [`NetworkInspector.Licensing.Build/Program.cs`](../../NetworkInspector.Licensing.Build/Program.cs) `LicenseBuildCli`

### Inventory model, JSON format, presentation, and hashing

- **REQ-LICENSING-ENTRY-MODEL** — The licensing library shall model each shipped item as an immutable `LicenseEntry`
    carrying a closed `LicenseEntryKind` (`Application`, `Component`, `Runtime`, `Asset`, `Plugin`, `PluginDependency`;
    wire names `application`, `component`, `runtime`, `asset`, `plugin`, `pluginDependency` via public
    `LicenseHash.KindName`), `Name`, `Version`, `License`, `Holder`, `Text`, optional `Link`, and optional `RequiredBy`,
    validated in deterministic field order: `Name` (`1..=256` Unicode scalar values), `Version` (`1..=128`), `License`
    (`1..=1,024`), `Holder` (`1..=1,024`), and optional `RequiredBy` (`1..=256`) shall be non-whitespace-only and shall
    forbid Unicode control characters (`Cc`), `U+2028`, `U+2029`, bidirectional controls (`U+202A`–`U+202E`,
    `U+2066`–`U+2069`), and unpaired UTF-16 surrogates; `Text` shall be non-empty and non-whitespace-only, round-trip
    verbatim when serialized, and forbid all `Cc` controls except `\r`, `\n`, and `\t`, bidirectional controls, and
    unpaired surrogates; and optional `Link` shall contain `1..=2,048` scalar values with no whitespace, control, or
    bidirectional characters and a valid absolute `http://` or `https://` URI with a non-empty host and no userinfo
    ([reference § Entry model](../../docs/reference/licensing.md#entry-model-and-validation-rules)).
  - **Done when:** Valid entries at exact scalar-value boundaries (`256`, `128`, `1,024`, `2,048`) succeed, while empty,
    whitespace-only, over-length, control-character, bidi-override, unpaired-surrogate, whitespace-padded, hostless,
    userinfo, and non-HTTP/HTTPS links fail validation naming the first broken field rule.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing/LicenseEntryRules.cs`](../../NetworkInspector.Licensing/LicenseEntryRules.cs) `LicenseEntryRules`

- **REQ-LICENSING-INVENTORY-SET** — The licensing library shall provide an immutable, thread-safe `LicenseInventory`
    (`LicenseInventory.Empty`, throwing constructor, non-throwing `LicenseInventory.TryCreate`, and `Merge` set union)
    that sorts entries into one fixed canonical UTF-8 / Unicode scalar value order (`Kind` wire name → `Name` →
    `Version` → `License` → `Holder` → `Text` → `Link` with `null` first → `RequiredBy` with `null` first) and removes
    identical duplicate entries, and shall provide structured presentation helpers: `Summary()` returning
    `LicenseSummaryItem` counts sorted descending by count then ascending in UTF-8 scalar order, `EntriesByKind(kind)`
    preserving canonical order, and `Filter(query)` trimming whitespace and performing case-insensitive substring
    matching across `Name`, `Version`, `License`, `Holder`, and `RequiredBy` (excluding `Text` and `Link`).
  - **Done when:** Shuffled and duplicate entries including BMP private-use (`U+E000`) and supplementary-plane
    (`U+1F600`) characters sort in exact UTF-8 scalar order (`U+E000` before `U+1F600`), `Summary()` places the most
    frequent license first with ordinal tie-breaking, `EntriesByKind` filters by kind, and `Filter` matches expected
    fields while ignoring `Text`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing/LicenseInventory.cs`](../../NetworkInspector.Licensing/LicenseInventory.cs) `LicenseInventory`

- **REQ-LICENSING-JSON-CODEC** — The licensing library shall serialize and strictly deserialize format version `1`
    (`FormatVersion = 1`, `ResourceName = "NetworkInspector.Licenses.json"`) UTF-8 JSON with maximum depth `8`:
    `Write` shall emit deterministic 2-space LF UTF-8 JSON with exact camelCase keys and explicit `null` for absent
    `link`/`requiredBy` so equal inventories produce byte-identical bytes; `TryRead` and `TryReadEmbedded` shall enforce
    the caller's `maxBytes` ceiling (refusing seekable over-limit streams before reading, consuming at most one overflow
    probe byte on non-seekable streams, and checking EOF cleanly at `Array.MaxLength`), refuse UTF-8 BOM, duplicate
    object keys, non-integer `formatVersion` tokens (such as `1.0`), unsupported format versions, unknown/missing/null
    fact fields, deep nesting, and invalid entries, and sanitize and cap untrusted JSON reader error details to at most
    200 total Unicode scalar values without raw control or bidirectional characters.
  - **Done when:** Equal inventories built in opposite orders emit byte-identical 2-space LF JSON, seekable and
    non-seekable streams succeed at exact `maxBytes` and fail at `maxBytes + 1` (consuming at most one probe byte), and
    crafted JSON with long ANSI/bidi unknown keys returns a sanitized error detail of at most 200 scalar values.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing/LicenseInventory.cs`](../../NetworkInspector.Licensing/LicenseInventory.cs) `LicenseInventory.TryRead`, [`NetworkInspector.Licensing/LicenseJson.cs`](../../NetworkInspector.Licensing/LicenseJson.cs) `LicenseJsonContext`

- **REQ-LICENSING-HASH** — The licensing library shall provide validated canonical hash helpers
    (`LicenseHash.IsValid`, `LicenseHash.TryFormatShort`, `LicenseHash.Short`, `LicenseHash.KindName`) and deterministic
    SHA-256 computation (`LicenseHash.Compute`) over the six accepted facts (`Kind` wire name, `Name`, `Version`,
    `License`, `Holder`, and `NormalizeText(Text)`), refusing null entries or null required members before encoding,
    sorting 6-fact tuples in canonical UTF-8 / Unicode scalar value order, deduplicating equal tuples, framing each fact
    with its 4-byte little-endian UTF-8 byte count, and returning `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`
    for an empty set.
  - **Done when:** Entries hashed in shuffled order with altered line endings, trailing blanks, and display-only facts
    produce the same 64-character lowercase hex digest, supplementary-plane entries sort after `U+E000` matching the
    UTF-8 framed SHA-256 vector, null required entry members throw `ArgumentException`, and `IsValid`/`TryFormatShort`
    validate and format `sha256 {first4}…{last4}`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing/LicenseHash.cs`](../../NetworkInspector.Licensing/LicenseHash.cs) `LicenseHash`

### Pluggable consent persistence and acceptance gate

- **REQ-LICENSING-CONSENT-STORE** — The licensing library shall define a thread-safe `ILicenseConsentStore` contract
    (`StorageLabel`, `TryReadMarker`, `TryWriteMarker`) with `LicenseMarkerReadKind` (`NotFound`, `Found`, `TooLarge`)
    and ship an in-memory multi-hash `MemoryLicenseConsentStore` supporting simulated write failures and raw marker
    injection for headless hosts and tests.
  - **Done when:** `MemoryLicenseConsentStore` persists multiple hashes independently, enforces `maxBytes` (`TooLarge`),
    and returns configured write errors cleanly without throwing.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing/LicenseConsent.cs`](../../NetworkInspector.Licensing/LicenseConsent.cs) `ILicenseConsentStore`, `MemoryLicenseConsentStore`

- **REQ-LICENSING-FILE-STORE** — The licensing library shall ship `FileLicenseConsentStore` normalizing any relative root
    folder to its full canonical path once at construction (so later working-directory changes cannot redirect marker reads
    or writes) and storing one marker per
    accepted hash at `{root}/accepted-{hash}.txt` holding exact `sha256 {hash}\n`: refusing leaf symbolic links or
    directory junctions on both the root folder and marker path (while tolerating OS ancestor symlinks), bounding reads
    to `maxBytes + 1` bytes, writing through a flushed `accepted-{hash}.txt.<32-hex>.tmp` file and atomic replace with
    bounded transient retry on sharing violations, deleting `.tmp` on every exit path, replacing damaged regular markers
    on write, and never touching markers for other hashes or foreign files.
  - **Done when:** Concurrent writers persist the exact 72-byte marker with zero leftover `.tmp` files, a store constructed
    from a relative root keeps reading and writing at the original resolved folder after working-directory changes, foreign files
    and older markers remain untouched, damaged regular markers are replaced cleanly, and a junctioned/symlinked root
    folder is refused on both read and write.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing/LicenseConsent.cs`](../../NetworkInspector.Licensing/LicenseConsent.cs) `FileLicenseConsentStore`

- **REQ-LICENSING-CONSENT-GATE** — The licensing library shall provide a thread-safe `LicenseConsentGate` combining a
    `LicenseInventory` (including `LicenseInventory.Empty`, which starts `Closed` until accepted) or a broken reason
    (`CreateBroken`) with an `ILicenseConsentStore`, executing all store I/O and single-shot `Opened` notifications
    strictly outside internal locks with per-subscriber exception isolation on `Opened` (a throwing listener shall never
    suppress later `Opened` listeners or turn a committed `TryAccept`/`Refresh` transition into a failure): supporting `Closed`, `Accepted`, `AcceptedThisRunOnly`, and `Broken` states,
    recording `InitialMarkerWarning` when startup marker reading encounters corrupt, oversized, or unreadable/refused
    storage, refusing invalid, broken, or mismatched hashes via `TryAccept`, preventing a losing concurrent write from
    setting `MarkerProblem` once `Accepted`, and promoting `Closed` or `AcceptedThisRunOnly` to `Accepted` on
    `Refresh()` or a subsequent successful `TryAccept()`. `BaseApp.Core`'s `LicenseGate` shall wrap `LicenseConsentGate`
    and publish its `FileSystemWatcher` before enabling events with idempotent `IDisposable` cleanup.
  - **Done when:** Re-entrant store and `Opened` callbacks read `gate.State` without deadlocking, a throwing `Opened`
    listener still lets later listeners run and keeps `TryAccept`/`Refresh` succeeding, a racy losing write
    leaves `MarkerProblem` null on an `Accepted` gate, `AcceptedThisRunOnly` promotes to `Accepted` on `Refresh()`
    without firing `Opened` a second time, and `Broken` refuses every acceptance.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing/LicenseConsent.cs`](../../NetworkInspector.Licensing/LicenseConsent.cs) `LicenseConsentGate`, [`NetworkInspector.BaseApp.Core/Licenses/LicenseGate.cs`](../../NetworkInspector.BaseApp.Core/Licenses/LicenseGate.cs) `LicenseGate`

- **REQ-LICENSING-NOTICES-TEXT** — The licensing runtime library shall render a deterministic UTF-8 (without BOM) LF
    plain-text third-party notices document (`LicenseInventory.NoticesFileName = "THIRD-PARTY-NOTICES.txt"`,
    `FormatNoticesText`, `WriteNoticesText`) containing the inventory SHA-256 hash, entry count, and every entry in
    canonical order with its kind, name, version, license, holder, optional link/required-by, and normalized license
    text; the offline build collector shall support `--notices-out <file>` (enabled by default in MSBuild via
    `NiLicenseEmitNotices`) writing `THIRD-PARTY-NOTICES.txt` atomically alongside the inventory and deleting any stale
    notices file on collection failure; and the `ni` CLI shall embed its application inventory, ship `LICENSE` and
    `THIRD-PARTY-NOTICES.txt` alongside the tool, and expose `ni licenses [--summary | --json]`.
  - **Done when:** `FormatNoticesText` and `--notices-out` produce byte-identical LF UTF-8 notices containing the
    inventory hash and all companion notices, a failing build deletes any stale notices file, and `ni licenses` /
    `ni licenses --summary` / `ni licenses --json` emit the embedded CLI inventory with exit code `0`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing/LicenseInventory.cs`](../../NetworkInspector.Licensing/LicenseInventory.cs) `LicenseInventory.FormatNoticesText`, [`NetworkInspector.Licensing.Build/LicenseCollector.cs`](../../NetworkInspector.Licensing.Build/LicenseCollector.cs) `LicenseCollector`, [`NetworkInspector.CLI.Core/Commands/LicensesCommand.cs`](../../NetworkInspector.CLI.Core/Commands/LicensesCommand.cs) `LicensesCommand`

### Offline build collector (`NetworkInspector.Licensing.Build`)

- **REQ-LICENSING-BUILD-CLOSURE** — The offline build collector (`NetworkInspector.Licensing.Build`, invokable via
    MSBuild targets and public `LicenseBuildCli.Run`, configuring UTF-8 console input and output encodings) shall walk
    the shipped closure of `project.assets.json` breadth-first with ordinally sorted child dependencies for
    deterministic `RequiredBy` attribution, include the self project (`Application`, `Plugin`, or `Component`), shipped
    direct/transitive packages and projects, declared assets, and shared framework bands (for `Application` only), and
    exclude host-provided `Private="false"` shared references and build-only/non-shipping libraries.
  - **Done when:** Shuffling `dependencies` order in `project.assets.json` produces identical `RequiredBy` attribution
    and byte-identical `NetworkInspector.Licenses.json`, and runtime framework bands appear only for `Application`
    builds.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing.Build/AssetsGraph.cs`](../../NetworkInspector.Licensing.Build/AssetsGraph.cs) `AssetsGraph`, [`NetworkInspector.Licensing.Build/LicenseCollector.cs`](../../NetworkInspector.Licensing.Build/LicenseCollector.cs) `LicenseCollector`

- **REQ-LICENSING-BUILD-FACTS** — The build collector shall extract package metadata strictly from direct children of
    `<package>/<metadata>` in DTD-prohibited `.nuspec` files (ignoring colliding nested elements), discover confined
    root `LICENSE*`/`COPYING*`/`COPYRIGHT*` files in deterministic ordinal filename order (requiring strict UTF-8,
    normalizing historic ASCII form-feed page breaks `\f` to `\n`, failing closed with `NILIC003` on invalid UTF-8, and
    extracting concrete copyright holder lines when manifest `copyright`/`authors` are omitted), always discover
    confined root companion notice files (`NOTICE*`, `THIRD-PARTY*`, `THIRD_PARTY*`, `THIRDPARTY*`, `PATENTS`,
    `PATENTS.*`) even when an explicit `license-file` or SPDX expression is used (skipping duplicates and appending them
    in ordinal filename order separated by `\n\n---\n\n` unless overridden by `textFile`), substitute verified vendored
    SPDX standard texts (`MIT`, `Apache-2.0`, `BSD-3-Clause`, `BSD-2-Clause`, `ISC`, `Zlib`, each carrying `{holder}`
    and zero unpopulated boilerplate placeholders) for both single SPDX IDs and deterministic compound `OR`/`AND`
    expressions of known bundled templates, omit invalid/credential-bearing optional web links, report all unknown facts
    (`NILIC001`) and incomplete assets (`NILIC004`) in one run, and delete any prior output inventory and notices file
    on failure.
  - **Done when:** Nested `<license>`/`<copyright>` elements inside `<dependencies>` are ignored, unsafe package URLs
    with userinfo are omitted, unknown facts report `NILIC001` naming entry/version/fact/override file, and a failing
    run removes any stale output file.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing.Build/NuspecFacts.cs`](../../NetworkInspector.Licensing.Build/NuspecFacts.cs) `NuspecFacts`, [`NetworkInspector.Licensing.Build/StandardTexts.cs`](../../NetworkInspector.Licensing.Build/StandardTexts.cs) `StandardTexts`

- **REQ-LICENSING-BUILD-OVERRIDES** — The build collector shall validate optional version-pinned `licenses.overrides.json`
    (`formatVersion: 1`, strict camelCase JSON, max depth `8`), matching `name` case-insensitively and `version` exact
    ordinally, refusing duplicate `(name, version)` pairs, blank `name`/`version`, blank non-null override strings,
    all-null no-op overrides, and override `textFile` paths outside canonicalized `licenses/` with `NILIC003`.
  - **Done when:** Blank-value and all-null overrides fail with `NILIC003`, version-mismatched overrides do not apply,
    and valid version-pinned overrides fill missing facts.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing.Build/LicenseOverrides.cs`](../../NetworkInspector.Licensing.Build/LicenseOverrides.cs) `LicenseOverrides`

- **REQ-LICENSING-BUILD-CONFINEMENT** — The build collector shall enforce trust-boundary confinement, path-collision checks,
    and 16 MiB size
    bounds on every package and build input: rejecting canonical path collisions among configured output files (`--out`,
    `--notices-out`, `--package-inputs`) or between any output file and any input file (`--assets`, `--overrides`,
    `--self-license-file`, declared asset files) before reading, writing, or deleting outputs on failure; rejecting rooted or escaping `PackagePath` values (`NILIC003`), confining
    every open package or override license file against the OS-canonicalized root directory via `ConfinedFile.IsInside`
    (accepting junctioned/symlinked package roots while refusing files escaping through `..` or junctions/symlinks with
    `NILIC002` before recording package inputs), rejecting empty or whitespace-only text files (`NILIC003`), writing
    output atomically via a temporary file, and writing `--package-inputs` only after inventory validation and size
    checks succeed (never on failure).
  - **Done when:** Colliding output/output or output/input paths fail before mutating or deleting any file, a junctioned `--packages` root succeeds for confined package files, an escaping `PackagePath` or
    escaping package junction fails closed (`NILIC003`/`NILIC002`), whitespace-only license text fails with `NILIC003`,
    and `--package-inputs` is never written when collection fails.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing.Build/ConfinedFile.cs`](../../NetworkInspector.Licensing.Build/ConfinedFile.cs) `ConfinedFile`, [`NetworkInspector.Licensing.Build/LicenseCollector.cs`](../../NetworkInspector.Licensing.Build/LicenseCollector.cs) `LicenseCollector`

### Agent surface

- **REQ-LICENSING-AGENT-GUIDE** — The licensing libraries shall ship a concise agent guide
    ([`docs/agents/licensing.md`](../../docs/agents/licensing.md), linked from [`docs/agents.md`](../../docs/agents.md))
    covering `NetworkInspector.Licensing` (reading, merging, hashing, summarizing, filtering, and `LicenseConsentGate`
    over `ILicenseConsentStore`) and `LicenseBuildCli.Run`, with worked API calls verified by automated tests.
  - **Done when:** `docs/agents/licensing.md` exists, is linked from `docs/agents.md`, and its worked calls pass in
    automated tests.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`docs/agents/licensing.md`](../../docs/agents/licensing.md), [`docs/agents.md`](../../docs/agents.md)
