<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — ValueCache

**Purpose:** Record selected packet field values, custom display texts, and custom representations into grow-only columnar in-memory series during parsing so analytical readers, plots, and exporters can scan millions of rows concurrently with scalar or SIMD chunk traversal and monotonic range search.
**Consumers:** Library developers caching and scanning field columns, data readers querying values and byte payloads concurrently, and operators configuring row-budget limits.
**Not for:** Packet tree topology or arbitrary field navigation (covered by Field and Packet), cross-packet presence bitmaps (covered by Index), or on-disk columnar file formats (covered by Exporters).

### Configuration, columnar series, and snapshot handles

- **REQ-VCACHE-CONFIG** — The system shall configure columnar value caches via per-field configurations
    (`ValueCacheFieldConfig`: capture mode `FirstOccurrence` default or `AllOccurrences`, and independent flags for payload
    value, custom text, and custom representation requiring at least one enabled), per-index-group configurations
    (`ValueCacheGroupConfig`: expanded once at cache creation against the stack's immutable fields, with explicit field
    configurations taking precedence per series and empty groups creating no series), and cache build options
    (`ValueCacheBuildOptions`: `RecordAllFields` defaulting to `false` and lazily creating payload series only for observed
    fields without auto-creating text series, `DefaultCaptureMode` defaulting to `FirstOccurrence`,
    `RecordContainerPresence` defaulting to `false` and controlling whether `RecordAllFields` creates presence series for
    valueless containers, and `ChunkShift` in `4..20` defaulting to `12` = `4,096` rows per chunk while refusing values
    outside `4..20` including `0`; [core-vcache § Configuration and series types](../../docs/reference/core-vcache.md#configuration-and-series-types)).
  - **Done when:** A developer constructs `ValueCacheBuildOptions` verifying defaults (chunk exponent `12`,
    `FirstOccurrence`, `RecordAllFields` false, `RecordContainerPresence` false), refuses chunk exponents `0`, `3`, and `21`,
    configures per-field and per-group selections verifying explicit field configs override group expansion per series and an
    empty group creates zero series, and verifies `RecordAllFields` skips valueless containers unless
    `RecordContainerPresence` is enabled.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ValueCacheBuildOptions.cs`](../../NetworkInspector.Core/ValueCaches/ValueCacheBuildOptions.cs) `ValueCacheBuildOptions`, [`ValueCacheFieldConfig.cs`](../../NetworkInspector.Core/ValueCaches/ValueCacheFieldConfig.cs) `ValueCacheFieldConfig`, [`ValueCacheGroupConfig.cs`](../../NetworkInspector.Core/ValueCaches/ValueCacheGroupConfig.cs) `ValueCacheGroupConfig`

- **REQ-VCACHE-SERIES-SOA** — The system shall store each recorded series (`ValueCacheSeries<T>`) as three aligned grow-only
    non-moving columns (packet identifier, 64-bit nanosecond timestamp, and typed payload in power-of-two chunks) published
    through one release-acquire published row count written strictly after all three columns hold the new row (pre-allocating
    all three column slots before mutating so an allocation or capacity refusal leaves all three columns aligned and
    unchanged), serialize concurrent appends per series, apply `FirstOccurrence` (skipping a record whose packet identifier
    equals the last stored row's packet identifier) versus `AllOccurrences` (storing every occurrence adjacently), track
    permanent sticky non-decreasing flags for packet identifiers and timestamps (clearing a flag before publishing any
    decreasing row so readers never observe a false sorted claim), clamp caller-supplied observed bounds on chunk reads to
    `[0, publishedCount]` so unpublished slots are never exposed, and expose read-only cache and series views (including
    zero-copy read-only byte payload access via `TryGetBytes` without permitting caller mutation of cached bytes).
  - **Done when:** A writer appends rows to typed and text series in `FirstOccurrence` and `AllOccurrences` modes while four
    reader threads concurrently read indexed rows, clipped chunks (including negative and above-count observed bounds), and
    zero-copy byte payloads; every published row has aligned packet ID, timestamp, and payload, consecutive duplicate packet
    IDs are skipped under `FirstOccurrence` and kept under `AllOccurrences`, monotonic flags clear permanently on the first
    decreasing packet ID or timestamp, and out-of-range row indices are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ValueCacheSeriesOfT.cs`](../../NetworkInspector.Core/ValueCaches/ValueCacheSeriesOfT.cs) `ValueCacheSeries<T>`, [`ReadOnlyValueCache.cs`](../../NetworkInspector.Core/ValueCaches/ReadOnlyValueCache.cs) `ReadOnlyValueCache`

- **REQ-VCACHE-SNAPSHOT-HANDLE** — The system shall expose zero-allocation frozen-prefix snapshot handles
    (`ValueCacheSeriesHandle` and `ValueCacheSeriesHandle<T>`) that load published row count strictly before monotonic flags
    so later appends remain invisible on the handle: supporting O(1) indexed access within `[0, Count)` (refusing
    out-of-range indices), monotonic binary-search queries for exact or closed-interval `[min, max]` packet identifiers or
    timestamps returning half-open index ranges (`0 <= Start <= End <= Count`, returning `false` when the column is
    non-monotonic and an empty range when unmatched or inverted), incremental tail-following from a prior snapshot's count
    watermark (slicing the first chunk at the watermark slot so prior rows are never re-read), range-scoped scalar row
    iteration, and contiguous unaligned SIMD-ready SoA chunk iteration exposing equal-length spans of packet IDs, timestamps,
    and payloads.
  - **Done when:** A reader captures a snapshot handle at `5,000` rows while a writer concurrently appends `5,000` more rows,
    verifies the handle's row count stays `5,000`, queries exact and closed-interval packet-ID and timestamp ranges
    (observing exact half-open ranges including `AllOccurrences` duplicates, empty ranges on inverted bounds, and `false` once
    monotonic flags clear), scans via both row iteration and SIMD chunk iteration over full, ranged, and watermark-resumed
    prefixes (verifying the first resumed chunk starts at the watermark slot), and observes out-of-range indices, watermarks,
    and ranges refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ValueCacheSeriesHandle.cs`](../../NetworkInspector.Core/ValueCaches/ValueCacheSeriesHandle.cs) `ValueCacheSeriesHandle`, [`ValueCacheSeriesHandleOfT.cs`](../../NetworkInspector.Core/ValueCaches/ValueCacheSeriesHandleOfT.cs) `ValueCacheSeriesHandle<T>`

### Value cache engine and row budget limit

- **REQ-VCACHE-ENGINE** — The system shall provide a single-writer, multi-reader columnar value cache (`ValueCache`) bound to
    one stack that validates construction inputs before mutating state (refusing `null` stack, undefined capture mode, empty
    configuration when `RecordAllFields` is `false`, unknown field or index-group IDs, configurations with all three record
    flags `false`, out-of-range chunk exponent, and duplicate explicit payload, custom-text, or custom-representation series
    for one field), maps every registered field type to its fixed columnar payload type
    ([core-vcache § Payload type mapping](../../docs/reference/core-vcache.md#payload-type-mapping-probe-shapes-and-row-limits))
    copying `Bytes` payloads into cache-owned storage so packet recycling never corrupts cached rows, supports both
    parse-time recording (in `Build` and `Skip` modes, recording only on first parse unless `RecordOnReplay` is `true`) and
    pull recording (`RecordPacket` from finalized `Build`-mode packets of the same stack, refusing foreign-stack or
    `Skip`-mode packets), lazily creates payload series on first sight under `RecordAllFields` (skipping valueless containers
    unless `RecordContainerPresence` is set and publishing each new series concurrently to series listings without
    invalidating readers), expands only lazy containers capable of supplying selected columns (permanently marking
    `IsMaterializationIncomplete` if a re-entrant pull encounters an in-progress container), skips display formatting when no
    display column is selected, maintains permanent cache-level sticky strictly-increasing packet-ID and timestamp flags
    across distinct packets, supports typed and ordinal-name series lookup (returning `false` or throwing on mismatched
    payload type), and supports permanent writer abandonment (`Abandon`) that refuses further writes while keeping all
    published reads available.
  - **Done when:** A developer builds caches with explicit field/group configs and with `RecordAllFields`, populates them via
    both parse-time (`Build` and `Skip`) and pull-recording paths across all thirteen field types (including recycling the
    packet after caching `Bytes` payloads), verifies targeted lazy container expansion and incomplete-materialization
    latching, verifies strictly-increasing packet-ID and timestamp flags clear permanently on equal/decreasing distinct
    packets, verifies wrong-type series lookups return `false`, and abandons a cache writer observing subsequent writes
    refused while earlier published series remain readable.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ValueCache.cs`](../../NetworkInspector.Core/ValueCaches/ValueCache.cs) `ValueCache`

- **REQ-VCACHE-LIMIT-ROWS** — The system shall enforce the total recorded-row limit (`valuecache.maxRows`, default
    `100,000,000`, range `1` to `1,099,511,627,776` (`2^40`) or `off`, unit `Count`, secure by default against memory
    exhaustion from long or hostile captures; developers, operators, and end users may change it;
    [core-primitives § Core limit catalog](../../docs/reference/core-primitives.md#core-limit-catalog)) across all series
    (payload, custom text, and custom representation) of a value cache, charging quota only for accepted rows (never for
    skipped first-occurrence duplicates or type-mismatched values); upon reaching the live ceiling, the cache shall stop
    recording additional rows without discarding previously recorded rows, permanently latch `IsRecordingIncomplete` to
    `true`, and record the first refusal's core limit hit sentence in `RecordingLimitMessage` naming `valuecache.maxRows`,
    the recorded row count, and the effective ceiling; raising the limit live (or setting it to `off`) shall permit
    subsequent rows to record while preserving `IsRecordingIncomplete` and the first refusal message.
  - **Done when:** An operator configures `valuecache.maxRows` to `5`, records `5` accepted rows across two series plus a
    skipped first-occurrence duplicate (all `5` stored, `IsRecordingIncomplete` false), attempts a `6`th accepted row observing
    it refused with `IsRecordingIncomplete` true and `RecordingLimitMessage` naming `valuecache.maxRows`, `5`, and `5` while
    all `5` prior rows remain readable, then raises `valuecache.maxRows` to `10` (or `off`) and records a new row observing
    `6` stored rows with `IsRecordingIncomplete` still `true` and the first refusal message preserved.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ValueCache.cs`](../../NetworkInspector.Core/ValueCaches/ValueCache.cs) `ValueCache.TryReserveRow`, [`CoreLimits.cs`](../../NetworkInspector.Core/Limits/CoreLimits.cs) `CoreLimits.MaxValueCacheRows`
