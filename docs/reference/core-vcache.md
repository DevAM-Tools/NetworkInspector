<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Core ValueCache reference

Exact configuration defaults, capture modes, series column rules, snapshot search/iteration contracts, type mappings, and
recording limits for the columnar value cache in `NetworkInspector.Core`.

## Configuration and series types

### `ValueCaptureMode`

| Value | Name | Semantics |
|-------|------|-----------|
| `0` | `FirstOccurrence` | Default; stores only the first occurrence per consecutive packet ID (skips row if `packetId == lastPacketId`) |
| `1` | `AllOccurrences` | Stores every occurrence in a packet as its own adjacent row sharing the same packet ID and timestamp |

- **Note on ordering:** Parse-time recording sees append/prepend/insert call order, whereas `ValueCache.RecordPacket` walks flat field-storage order (`Packet.IterFieldsFlat`, matching sequential field lookup order); after `Prepend` or deferred lazy expansion, the first occurrence can differ between the two paths.
- **`ValueCacheFieldConfig`:** `(FieldId, CaptureMode = FirstOccurrence, RecordValue = true, RecordCustomText = false, RecordCustomRepresentation = false)`. At least one of the three `Record*` flags must be `true`.
- **`ValueCacheGroupConfig`:** `(GroupId, CaptureMode = FirstOccurrence, RecordValue = true, RecordCustomText = false, RecordCustomRepresentation = false)`. Expanded once at cache construction against the immutable stack; explicit field configs take precedence per individual series (value, custom text, custom representation independently); empty groups create no series.
- **`ValueCacheBuildOptions`:**
  - `RecordAllFields` (`bool`, default `false`): lazily creates payload series only for fields that appear during recording; never pre-creates empty series and never auto-creates custom-text or custom-representation series.
  - `DefaultCaptureMode` (`ValueCaptureMode`, default `FirstOccurrence`).
  - `RecordContainerPresence` (`bool`, default `false`): when `true`, `RecordAllFields` also creates presence series for `FieldType.None` containers.
  - `ChunkShift` (`int`, default `12` = `4,096` rows/chunk; inclusive range `4` (`16`) to `20` (`1,048,576`); `0` rejected).
- **`ValueCacheSeriesRange`:** Half-open `[Start, End)` (`0 <= Start <= End`, `Count = End - Start`, `IsEmpty = (Start == End)`; default is `[0, 0)`).

## Series publication, monotonic flags, and snapshot handles

- **Three-column atomic publication:** Each series owns three `ChunkedGrowOnlyStore` columns (`PacketIds`, `Timestamps`, `Values`). Under the series write gate:
  1. `PrepareNextSlot()` runs on all three columns before any mutation (so row-cap/OOM leaves all three aligned).
  2. Keys (`packetId`, `timestampNanos`) append; if `count != 0` and the new key is strictly less than the previous row's key, the corresponding monotonic flag (`PacketIdsMonotonic` / `TimestampsMonotonic`) is cleared permanently to `false` **before** publishing the row.
  3. Value appends.
  4. `Count` is release-stored last — the sole visibility boundary for readers.
- **Snapshot handle (`ValueCacheSeriesHandle` / `ValueCacheSeriesHandle<T>`):**
  - Loads `Count` (acquire) **first**, then `PacketIdsMonotonic` and `TimestampsMonotonic` — guarantees a snapshot can be at worst pessimistic (claiming unsorted on a sorted prefix), never optimistic (claiming sorted on an unsorted prefix).
  - `TryFindPacketId` / `TryFindPacketIds` / `TryFindTimestamp` / `TryFindTimestamps`: binary search (`LowerBound` / `UpperBound`) over `[0, Count)` when monotonic; returns `true` with empty range on miss or `min > max`; returns `false` with empty range when non-monotonic.
  - `RowsFrom(watermark)` / `ChunksFrom(watermark)`: accepts `0 <= watermark <= Count` (`watermark == Count` yields 0 items; outside `0..Count` throws `ArgumentOutOfRangeException`). Chunk iteration slices the first chunk from `watermark & chunkMask` and clips the last chunk to `Count`.
  - Chunk getters (`GetChunk(chunkIndex, observedCount)`) clamp `observedCount` to `[0, publishedCount]`.
  - Read-only byte access (`TryGetBytes(fieldId, row, out ReadOnlyMemory<byte> bytes)`): zero-copy immutable byte slice avoiding mutable aliasing.

## Payload type mapping, probe shapes, and row limits

### `FieldType` → columnar stored payload type

| `FieldType` | Stored `T` | Encoding note |
|-------------|------------|---------------|
| `None` | `byte` | Presence marker (`0`) |
| `Bool` | `byte` | `0` (`false`) or `1` (`true`) |
| `I64` | `long` | Exact signed 64-bit integer |
| `U64` | `ulong` | Exact unsigned 64-bit integer |
| `F64` | `double` | Exact IEEE-754 binary64 |
| `String` | `string` | Immutable string |
| `Bytes` | `byte[]` | Copied away from packet buffer; read via `ReadOnlyMemory<byte>` |
| `MacAddress` | `ulong` | `MacAddress.RawValue` |
| `IPv4Address` | `uint` | `IPv4Address.RawValue` |
| `IPv6Address` | `IPv6Address` | 16-byte value |
| `Eui64` | `ulong` | `Eui64.RawValue` |
| `Uuid` | `Uuid` | 16-byte value |
| `Timestamp` | `long` | `Timestamp.AsNanos` |

- Custom-text and custom-representation series always store `string` with `FieldType.String`.
- **Probe shapes (zero dictionary on parse hot path):**
  - Compact linear scan (up to `16` total configured series when `!RecordAllFields`, unrolled for `1` and `2` IDs).
  - Dense stack-indexed slot array + 1-bit-per-field bitset when explicit subset exceeds 16.
  - Dense stack-indexed slot array without bitset when `RecordAllFields` or every stack field is recorded.
- **Row budget (`valuecache.maxRows`):**
  - Default `100,000,000` rows across all series of one cache; hard range `1..2^40` (`1,099,511,627,776`) or `off`.
  - Hit diagnostic text: `valuecache.maxRows` hit sentence (`"Value cache stopped recording after <rows> rows"`).
  - First refusal latches `IsRecordingIncomplete = true` and `RecordingLimitMessage` permanently; raising the limit allows later rows to record without clearing the diagnostic.
- **Parse-time hook order:**
  1. Field linked into packet tree and any lazy callback registered.
  2. Cache notified, then observers notified (if cache throws, field stays in tree, cache is detached, error recorded).
  3. Deferred custom texts and representations queued until dissectors finish; drained in occurrence order before `EndPacket`, then drained again for any entries produced by observers before detaching cache and sealing; faulting deferred texts record `packet.error` and are skipped.
