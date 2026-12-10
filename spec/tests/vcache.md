<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Test cards — ValueCache

Cards for [`spec/requirements/vcache.md`](../requirements/vcache.md). Every card is Contained
and isolated for parallel execution.

### TEST-VCACHE-CONFIG-OPTS

- **Proves:** REQ-VCACHE-CONFIG
- **Class:** happy
- **Layer:** unit
- **Content:** A developer checks default `ValueCacheBuildOptions` (chunk exponent `12`, default capture mode `FirstOccurrence`, `RecordAllFields == false`, `RecordContainerPresence == false`), constructs valid chunk exponents `4` and `20`, verifies per-field and per-group default flags (`FirstOccurrence`, `RecordValue == true`, text flags `false`), and verifies `ValueCacheSeriesRange` accepts `0 <= Start <= End` (empty when `Start == End`, `Count == End - Start`). Catches wrong default chunk shift or broken config defaults.
- **State:** active · **Status:** ✅

### TEST-VCACHE-CONFIG-GUARDS

- **Proves:** REQ-VCACHE-CONFIG
- **Class:** error
- **Layer:** unit
- **Content:** A developer attempts chunk exponents `0`, `3`, and `21`, and constructs `ValueCacheSeriesRange` with negative start or end below start. Every invalid value throws `ArgumentOutOfRangeException`. Catches zero chunk exponent creating 1-slot chunks or inverted range underflow.
- **State:** active · **Status:** ✅

### TEST-VCACHE-SERIES-CONCURRENT

- **Proves:** REQ-VCACHE-SERIES-SOA
- **Class:** concurrency
- **Layer:** unit
- **Content:** A writer appends thousands of rows across multiple chunks (`ChunkShift = 4`) in both `FirstOccurrence` and `AllOccurrences` modes while multiple reader threads concurrently read indexed rows, clipped chunks (observed counts `-1`, `0`, current count, and `int.MaxValue` never exposing unpublished slots), and zero-copy read-only byte slices via `TryGetBytes`. Every published row has matching packet ID, timestamp, and value across all three columns, out-of-range row indices throw, and recording a decreasing packet ID or timestamp permanently clears its monotonic flag before the offending row becomes visible. Catches misaligned three-column appends, unpublished slot leaks, or optimistic monotonic flags.
- **State:** active · **Status:** ✅

### TEST-VCACHE-HANDLE-SEARCH

- **Proves:** REQ-VCACHE-SNAPSHOT-HANDLE
- **Class:** happy
- **Layer:** unit
- **Content:** On a series with `ChunkShift = 4` and 100 rows including repeated packet IDs and timestamps (`AllOccurrences`), a reader captures a frozen `ValueCacheSeriesHandle<T>` at row `50`, verifies `Count` remains `50` after the writer appends 50 more rows, verifies exact and closed-interval packet-ID and timestamp binary searches return exact half-open ranges (empty on miss or inverted `[min, max]`, and `false` after a decreasing row clears monotonicity), and verifies scalar iteration from watermark `20` and SoA chunk iteration from `20` or over a range yield identical rows with the first chunk sliced at slot `4` (`20 & 15`) and matching column lengths. Catches snapshot count drift, binary-search off-by-one on duplicates, or re-reading pre-watermark chunk rows.
- **State:** active · **Status:** ✅

### TEST-VCACHE-HANDLE-GUARDS

- **Proves:** REQ-VCACHE-SNAPSHOT-HANDLE
- **Class:** error
- **Layer:** unit
- **Content:** On a frozen snapshot handle of `20` rows, a reader passes `-1`, `20`, and `int.MaxValue` to indexed reads, passes `-1` and `21` to watermarked `RowsFrom`/`ChunksFrom` (verifying `20` succeeds with 0 rows), and passes out-of-bounds ranges to ranged iteration. Every out-of-bounds call throws `ArgumentOutOfRangeException`. Catches silent reads past the frozen snapshot boundary into concurrently appended rows.
- **State:** active · **Status:** ✅

### TEST-VCACHE-ENGINE-RECORD

- **Proves:** REQ-VCACHE-ENGINE
- **Class:** happy
- **Layer:** integration
- **Content:** A developer creates `ValueCache` instances covering all 13 `FieldType` mappings (verifying exact stored types, `Bytes` owned copy surviving packet recycle via `TryGetBytes`, custom text and custom representation string series, explicit field config overriding group expansion, and `RecordAllFields` lazily publishing newly seen fields while skipping valueless containers unless `RecordContainerPresence` is enabled), exercises both parse-time (`Build` and `Skip`, with `RecordOnReplay` false vs true) and pull (`RecordPacket`) recording, verifies `PacketIdsStrictlyIncreasing` and `TimestampsStrictlyIncreasing` stay `true` across multiple fields of one packet and clear permanently on decreasing packet ID or equal/decreasing timestamp of a distinct packet, verifies typed and ordinal-name lookups return `false` on a mismatched payload type, and verifies `Abandon()` refuses further writes while preserving all published reads. Catches broken field-type mapping, aliased packet byte buffers corrupting after recycle, or abandonment breaking concurrent readers.
- **State:** active · **Status:** ✅

### TEST-VCACHE-ENGINE-GUARDS

- **Proves:** REQ-VCACHE-ENGINE
- **Class:** error
- **Layer:** integration
- **Content:** A developer attempts invalid `ValueCache` construction (`null` stack, undefined capture mode, empty field and group configs without `RecordAllFields`, foreign/unknown field ID, foreign/unknown group ID, all three recording flags `false`, duplicate explicit payload/text/representation config for one field, and zero chunk exponent) and invalid `RecordPacket` calls (foreign-stack packet, `FieldTreeMode.Skip` packet, pull after `Abandon()`). Every invalid call throws. Catches silent empty caches, cross-stack field-ID corruption, or reading unbuilt Skip trees.
- **State:** active · **Status:** ✅

### TEST-VCACHE-ENGINE-LAZY

- **Proves:** REQ-VCACHE-ENGINE
- **Class:** happy
- **Layer:** integration
- **Content:** On a stack with a protocol-local lazy container A (protocol P1), an unrelated protocol-local lazy container B (protocol P2), and an undeclared lazy container C, a cache configured solely for a P1 payload field expands A and C while leaving B unpopulated and never evaluates custom-text or custom-representation formatters; selecting only custom text leaves sibling custom-representation formatters unevaluated; selecting `packet.error` expands all containers; while one thread holds a lazy container claim via materialization, a concurrent pull recording waits and records emitted fields with `IsMaterializationIncomplete == false`; and a re-entrant pull invoked from inside an active lazy populator permanently latches `IsMaterializationIncomplete == true` without deadlocking. Catches over-materializing unrelated protocol-local containers, wasted display formatting, or re-entrant deadlock.
- **State:** active · **Status:** ✅

### TEST-VCACHE-ENGINE-CONCURRENT

- **Proves:** REQ-VCACHE-ENGINE
- **Class:** concurrency
- **Layer:** integration
- **Content:** On a `ValueCache` configured with `RecordAllFields`, a writer records packets across diverse field types while concurrent reader threads inspect `Series.Count`, iterate published series, and perform matching-type and mismatched-type series lookups. Readers observe non-decreasing series counts and valid row counts without tearing, matching lookups find newly published columns, and mismatched-type lookups return `false` on every call. Catches unsynchronized series-list publication or a payload-type race returning a series under the wrong element type.
- **State:** active · **Status:** ✅

### TEST-VCACHE-ROWS-AT

- **Proves:** REQ-VCACHE-LIMIT-ROWS
- **Class:** boundary
- **Layer:** integration
- **Content:** With `valuecache.maxRows` configured to `5`, recording `5` accepted rows across two series plus one repeated first-occurrence duplicate on the same packet and one type-mismatched value stores all `5` accepted rows with `IsRecordingIncomplete == false` and `RecordingLimitMessage == null`. Catches off-by-one refusal at the exact limit or charging quota for skipped duplicates or type mismatches.
- **State:** active · **Status:** ✅

### TEST-VCACHE-ROWS-ABOVE

- **Proves:** REQ-VCACHE-LIMIT-ROWS
- **Class:** error
- **Layer:** integration
- **Content:** With `valuecache.maxRows` configured to `5` and `5` rows already recorded, a `6`th accepted row is not appended, `IsRecordingIncomplete` latches `true`, and `RecordingLimitMessage` holds the core limit hit sentence naming `valuecache.maxRows`, `5`, and `5`; raising `valuecache.maxRows` to `10` allows a subsequent row to record while keeping `IsRecordingIncomplete == true` and preserving the first refusal message; with `valuecache.maxRows = 1` and `RecordAllFields` + `RecordContainerPresence`, both Build and Skip parses record only the root presence row and latch incomplete. Catches silent row drops, losing earlier rows, or clearing the incomplete flag on live raise.
- **State:** active · **Status:** ✅

### TEST-VCACHE-ROWS-RANGE

- **Proves:** REQ-VCACHE-LIMIT-ROWS
- **Class:** error
- **Layer:** unit
- **Content:** Attempting to configure `valuecache.maxRows` to `0` or `1,099,511,627,777` (`2^40 + 1`) is refused naming the allowed range `1` to `1,099,511,627,776`. Catches accepting row limits outside the declared hard range.
- **State:** active · **Status:** ✅

### TEST-VCACHE-ROWS-OFF

- **Proves:** REQ-VCACHE-LIMIT-ROWS
- **Class:** boundary
- **Layer:** integration
- **Content:** With `valuecache.maxRows` set to `off` (after previously sitting at `5`), recording `10` rows across series stores all `10` rows cleanly and `IsRecordingIncomplete` stays `false` when starting with `off`. Catches treating `off` as zero or retaining a cached finite ceiling.
- **State:** active · **Status:** ✅

### TEST-VCACHE-ROWS-DEFAULT

- **Proves:** REQ-VCACHE-LIMIT-ROWS
- **Class:** happy
- **Layer:** unit
- **Content:** A stack built with default settings resolves `valuecache.maxRows` to `100,000,000`. Catches mismatched default value-cache row ceiling.
- **State:** active · **Status:** ✅
