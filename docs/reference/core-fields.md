<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Core fields reference

Exact discriminants, ordering rules, formatting rules, size hints, storage layouts, cursors, display lines, observers,
and fault strings for core packet fields in `NetworkInspector.Core`.

## Field types

Closed 13-value `FieldType` enumeration:

| Value | Name | Payload width / kind | Default / `None` behavior |
|-------|------|----------------------|---------------------------|
| `0` | `None` | Empty (container / grouping field) | `FieldValue.None`, `FieldValueData.None` |
| `1` | `I64` | Signed 64-bit integer (`long`) | Extracted only as `I64` (`TryGetAsI64`) |
| `2` | `U64` | Unsigned 64-bit integer (`ulong`) | Extracted only as `U64` (`TryGetAsU64`) |
| `3` | `F64` | IEEE-754 64-bit binary floating point (`double`, raw 64-bit bits stored) | Extracted only as `F64` (`TryGetAsF64`) |
| `4` | `String` | Direct `string` or deferred `LazyString` | Empty `""` is valid `String`; `null` convenience conversion maps to `FieldValue.None` |
| `5` | `Bytes` | Byte slice (`ReadOnlyMemory<byte>` / array slice `(buffer, offset, length)`) | Empty slice is valid `Bytes`; `null` array convenience conversion maps to `FieldValue.None` |
| `6` | `MacAddress` | 48-bit MAC address | Inline 64-bit raw value |
| `7` | `IPv4Address` | 32-bit IPv4 address | Inline 32-bit raw value |
| `8` | `IPv6Address` | 128-bit IPv6 address | Inline `(High, Low)` |
| `9` | `Eui64` | 64-bit EUI-64 identifier | Inline 64-bit raw value |
| `10` | `Uuid` | 128-bit UUID | Inline `(High, Low)` |
| `11` | `Timestamp` | Signed 64-bit nanosecond UTC timestamp | Inline `long` nanoseconds |
| `12` | `Bool` | Boolean (`false` = `0`, `true` = `1`) | Extracted only as `Bool` (`TryGetAsBool`) |

**Convenience widening rules** (implicit/factory conversions into `FieldValue`): signed integers (`sbyte`, `short`, `int`, `long`) widen to `I64`; unsigned integers (`byte`, `ushort`, `uint`, `ulong`) widen to `U64`; `double` maps to `F64`; `bool` maps to `Bool`; `null` `string?` or `byte[]?` maps to `FieldValue.None`.

## Ordering rules

1. **Custom representation isolation:** `FieldValue` equality, hashing, and ordering delegate exclusively to `FieldValueData` and ignore `CustomRepresentation`.
2. **Value equality (`IEquatable<T>`) and hashing (`GetHashCode`):**
   - Different `FieldType` values are **never equal**.
   - `None == None`.
   - `F64`: exact IEEE-754 64-bit bit-pattern equality (`+0.0 != -0.0`; `NaN == NaN` when raw bits match).
   - `String`: ordinal content equality (`StringComparison.Ordinal`; evaluates deferred strings).
   - `Bytes`: byte-by-byte content equality and content hashing regardless of backing array or slice offset.
   - All other scalar/address/UUID/timestamp/bool types: exact bit equality.
3. **Total ordering (`IComparable<T>`):**
   - **Same type:** `None` → `0`; `I64` and `Timestamp` → signed integer order; `F64` → total floating-point order (`NaN` sorts below `-Infinity` and all numbers; `NaN` compares `0` with `NaN`; `-0.0` compares `0` with `+0.0`); `String` → ordinal; `Bytes` → unsigned byte lexicographic; `IPv6Address` / `Uuid` → 128-bit unsigned big-endian order; remaining inline types → unsigned integer order.
   - **Cross-type numeric family (`I64`, `U64`, `F64`):**
     - `I64` vs `U64`: every negative `I64 < U64`; non-negative `I64` compares directly as `ulong`.
     - `I64` vs `F64`: `NaN` or `< long.MinValue` → `I64 > F64`; `>= 2^63` (`9223372036854775808.0`) → `I64 < F64`; otherwise truncate `F64` to `long`, compare integer parts first, and on tie compare `(double)truncated` to `F64`. Preserves full 64-bit precision above `2^53`.
     - `U64` vs `F64`: `NaN` or `< 0.0` → `U64 > F64`; `>= 2^64` (`18446744073709551616.0`) → `U64 < F64`; otherwise truncate `F64` to `ulong`, compare integer parts first, and on tie compare `(double)truncated` to `F64`. Preserves exact order at `18446744073709549568.0` (largest finite `double < 2^64`) vs `ulong.MaxValue`.
   - **Cross-type address pairs:**
     - `MacAddress` vs `Eui64`: compared by raw unsigned 64-bit value. Both share order-family rank `6` (`MacAddress`), so neither sorts across `IPv4Address` or `IPv6Address`.
     - `IPv4Address` vs `IPv6Address`: `IPv4Address` always sorts before `IPv6Address` (`-1`).
   - **Unrelated families:** ordered by order-family discriminant rank (`0: None`, `1: I64`, `2: U64`, `3: F64`, `4: String`, `5: Bytes`, `6: MacAddress / Eui64`, `7: IPv4Address`, `8: IPv6Address`, `10: Uuid`, `11: Timestamp`, `12: Bool`).

## Formatting and size hints

Both `ISpanFormattable` (`Span<char>`) and `IUtf8SpanFormattable` (`Span<byte>`) ignore format strings and `IFormatProvider`; every value has one locale-independent form.

| Type | Canonical text form | `TryGetFormattedCharLength` hint |
|------|---------------------|----------------------------------|
| Custom representation present (`FieldValue` only) | Exact text of `CustomRepresentation` (evaluates deferred text) | Exact length (`true`) |
| `None` | `""` (empty) | `0` (`true`) |
| `Bool` | `"True"` or `"False"` | `4` or `5` (`true`) |
| `I64` / `U64` | Invariant base-10 integer | `20` (tight upper bound, `true`) |
| `F64` | Invariant shortest round-trip float (`"G"`) | Unknown (`false`, `0`) |
| `String` | Exact string content (evaluates deferred text) | Exact length (`true`) |
| `Bytes` | Uppercase hex byte pairs separated by single spaces (`"0A FF 00"`); empty → `""` | `0` if empty, else `3 * len - 1` (`true`; `false` on integer overflow) |
| `MacAddress` | Uppercase colon-separated (`XX:XX:XX:XX:XX:XX`) | `17` (`true`) |
| `IPv4Address` | Dotted decimal (`a.b.c.d`) | Exact length `7..15` (`true`) |
| `IPv6Address` | RFC 5952 compressed uppercase (matching `REQ-VALUES-IPV6-TEXT`) | Exact length `2..39` (`true`) |
| `Eui64` | Uppercase colon-separated 8 bytes | `23` (`true`) |
| `Uuid` | Uppercase hyphenated 8-4-4-4-12 (matching `REQ-VALUES-UUID-TEXT`) | `36` (`true`) |
| `Timestamp` | Fixed UTC ISO-8601 (`YYYY-MM-DDTHH:MM:SS.nnnnnnnnnZ`) | `30` (`true`) |

- **Short-buffer rule:** When the caller's destination span is smaller than required, `TryFormat` returns `false` with `0` units written and leaves the span unmodified (no partial writes, including UTF-8 encoding of multi-byte strings).
- **Stack scalar scratch limit (`FACT`):** `64` chars/bytes covers the largest canonical scalar text (`IPv6Address` = `39`, `Uuid` = `36`, `Timestamp` = `30`, `F64` ≤ `24`, `I64`/`U64` ≤ `20`, `Bool` ≤ `5`).

## Deferred text and fault containment

| Item | Exact value / rule |
|------|--------------------|
| Fallback display text (`LazyString.FormatFailedText`) | `"<text unavailable: formatter failed>"` |
| Earlier-fault error message | `"The formatter of this text failed in an earlier read."` |
| Error codes (`LazyStringErrorCode`) | `None = 0`, `FactoryThrew = 1` |
| `LazyStringError` fields | `Code` (`LazyStringErrorCode`), `Message` (`string`, `""` when `None`) |
| Absent vs empty | Absent (`default(LazyString)`, `IsNull == true`, `IsEmpty == true`, `Length == 0`, `AsString == ""`) vs `LazyString.Empty` (`IsNull == false`, `IsEmpty == true`, `Length == 0`) |
| Null factory output | Normalized to `""`, never treated as absent or fault |
| Equality & comparison | Ordinal on evaluated text; absent equals only absent and sorts before every present value (including `""`) |
| `Append` / `Prepend` | If either side is absent or a direct empty string, returns the other side unchanged without evaluating a deferred side; otherwise evaluates both and concatenates eagerly |
| Fault persistence | A private failure state distinguishes a faulted formatter from a legitimate string equal to `FormatFailedText`; once a deferred text faults, `AsString` returns `FormatFailedText` without throwing and `TryGetString` returns `false` with `FactoryThrew` on every subsequent read |

## Display line

1. **Invalid cursor:** `""` (`0` written).
2. **Non-root cursor on a `FieldTreeMode.Skip` packet** (only root index `0` has a body): field display label (`UiName`) alone (or `""` when field ID is unknown to the stack).
3. **Precedence for a valid cursor with a stored body (`FieldDisplayLine`):**
   - **Rule 1:** If custom text is present (`!CustomText.IsNull`), emit custom text alone (even if `""`).
   - **Rule 2:** Else if `Value.Type == FieldType.None`, emit `label` alone (`""` when unknown).
   - **Rule 3:** Else if `label` is non-empty, emit `<label>: <value>` (separator `": "`, value formatted via `FieldValue` — preferring `CustomRepresentation` over raw `FieldValueData`); if `label` is empty (unknown ID), emit `<value>` alone without a leading `": "`.
4. **Escaping (`Security:`):** Display lines are **never escaped** by Core. Downstream consumers (terminal UI, CSV/Text exporters, HTML) apply target-appropriate escaping.
5. **Short buffer:** `TryFormat` returns `false` with `0` written when the destination span is too small.

## Field watch and observer contract

| Item | Exact value / rule |
|------|--------------------|
| Inline watch span threshold | `16` (`TUNE` constant): `1` ID → `One` (0 alloc); `2..16` IDs → linear scan over copied ID array; `> 16` IDs → stack-sized bitset `(stack.FieldCount + 63) / 64` × `ulong` |
| `FieldWatch` validation | Rejects null stack, empty ID span, and any ID `< 0` or `>= stack.FieldCount` |
| `FieldWatch.ForExtraction` | Accepts strictly the requested field IDs (zero spurious callbacks for unrelated sibling fields of the same protocol); retains requested IDs for `ParsePlan`; precomputes an O(1) lazy-container expansion bitset once at construction; tracks `wantsError` if `packet.error` was requested |
| `FieldWatch.Expands` | Precomputed O(1) bitset test at watch construction (`0` stack lookups, `0` loops, `0` allocs during parse): `All` → `true`; `None` → `false`; `Only` → `true` when container ID watched, container shares a watched field's `IndexGroupId`, or container's declared `LazyProducedGroups` intersect a watched field's `IndexGroupId`; `ForExtraction` → `true` when container ID watched, container shares a requested field's `IndexGroupId`, container's declared `LazyProducedGroups` intersect a requested field's `IndexGroupId`, container is protocol-local and owned by a requested field's protocol, container is open/undeclared (safe extension fallback), or `wantsError` is set (leaves disjoint declared-group containers—even in the same protocol—and foreign protocol-local containers closed) |
| `FieldWatch` equality | Same shape, single ID, extraction/error flags, and ordered ID list (`(a, b) != (b, a)`) |
| `IFieldObserver` order | `BeginPacket(id, timestamp)` → `OnField(in visit)` (for each watched non-root field) → `EndPacket(id, complete)` (exactly once per `BeginPacket`); per-parse observers run first, followed by persistent stack-level observers (`Stack.RegisterFieldObserver` / `Stack.RemoveFieldObserver` via `FieldObserverRegistration`) |
| Observer fault containment | Exception in `BeginPacket` or `OnField` is caught, recorded as `packet.error` / `ErrorCount`, mutes further `BeginPacket`/`OnField` for that packet, and still calls `EndPacket(id, false)`; exception in `EndPacket` is recorded and does not suppress remaining observers |
| `FieldVisit` fields | `PacketId`, `FieldId`, `Value` (`ref readonly FieldValue`), `CustomText` (`ref readonly LazyString` — do not evaluate inside `OnField`, defer to `EndPacket`), `HasField` / `Field` (`true` in Build mode, `false` in Skip mode) |

## Field storage constants

| Item | Value | Classification | Meaning |
|------|-------|----------------|---------|
| Reserved slot sentinels (`NullIndex` / `SkipStorageIndex`) | `0xFFFF` / `0xFFFE` | `FACT` | Reserved 16-bit sentinel indices leaving `65,534` addressable field slots (`0..65,533`) |
| First chunk size | `16` slots | `TUNE` | Holds root + materialized frame + small packet without follow-up chunk |
| Follow-up chunk size | `16` slots | `TUNE` | Follow-up chunk granularity; chunks never move once published |
| Retained slots across recycle | `64` slots (`4` chunks) | `TUNE` | Maximum follow-up slots retained per packet across recycle |
| Lazy populator registry cap | `32,767` (`0x7FFF`) | `FACT` | Combined short (`1..0x7FFF`) + explicit (`0x8001..0xFFFF`) lazy registrations per packet |

## Cursors, iterators, and dispatch reference

### Read cursor (`Field`) and iterators

| Capability | Behavior |
|------------|----------|
| Handle identity & stale detection | Lightweight value type (`Packet` reference + storage index + `FieldId` + generation stamp); equality/hash compare packet identity, storage index, and generation stamp so stale cursors from recycled parses are rejected cleanly |
| Skip-mode cursor | `HasFieldTree == false`; only root (`storageIndex == 0`) has readable value/custom text; non-root `TryGetValue`/`TryGetCustomText` return `false`, navigation and iterators yield empty |
| `Children(materialize)` | Direct children in sibling order (`FirstChild` → `NextSibling`); O(1) per step, 0 alloc |
| `Descendants(materialize)` | All descendants in DFS pre-order (root excluded); stackless parent/next-sibling climb, 0 alloc at any depth |
| `IterFieldsDfs(materialize)` | Whole packet in DFS pre-order (root included); stackless climb, 0 alloc at any depth |
| `IterFieldsFlat(materialize)` | Whole packet in linear storage index order `0..FieldCount` (root included); dynamic count check visits lazily appended children when index reaches them |

### Write cursor (`MutField`) and dispatch rules

| Capability | Behavior |
|------------|----------|
| Tree insertion | `Append` (last child), `Prepend` (first child), `InsertAfter` (next sibling; throws on root). Each supports custom text and lazy container registration (`AppendLazy`/`PrependLazy`/`InsertAfterLazy`) strictly during eager parsing (nested lazy containers inside an active `LazyPopulator` are refused cleanly) |
| Custom-text gating | `WantsCustomText(fieldId)` is `true` iff a field tree is built, an attached value cache records display text for `fieldId`, or an observer requested display text (`ParseObserver.DisplayText`). Lazy-formatter overloads skip capture and formatting when `false` |
| Mutable iterators | `MutField.Children(materialize)` reads `NextSibling` live on each step; `MutField.Descendants(materialize)` uses an inline 16-entry stack (spilling to heap above depth 16) |
| Packet summary | `SetPacketInfo`, `AppendPacketInfo`, `PrependPacketInfo`, `PacketInfo`; final at seal (post-seal writes throw) |
| Buffer binding & effect keys | `TryBindBuffer` attaches derived bytes (max 255 buffers/packet; `BufferBindFailure.TableFull` or `BufferBindFailure.Sealed`); `AdditionalBufferBytes` reports total bound bytes; `TryGetEffectLayerKey` packs 64-bit `((ulong)(uint)bufferIndex << 56) | (uint)offset` (8-bit `bufferIndex` in bits 63..56, 56-bit `offset` in bits 55..0) |
| Table dispatch (`CallNextProtocol*`) | Five key types (`U64`, `String`, `Bytes`, `Bool`, `Any`) plus cached `ulong` dispatch, direct protocol call, and heuristic table call. Config faults (invalid/unregistered table or wrong key type → `ProtocolTableMissing`) return `ParseResult` error. Key/heuristic miss returns `ParseResult.NotDispatched` without allocating |
| Multi-match `packet.choice` | `>= 2` protocols on one key create a `packet.choice` container (display text `"Choice: <tableName>: <key>"` when `WantsCustomText` is `true`, key `"*"` for `Any`), record `packet.choice` group presence, dispatch all alternatives with the same `data` and `DispatchContext`, ignore individual alternative errors, and return `maxConsumed` (`0` if none consumed) |
