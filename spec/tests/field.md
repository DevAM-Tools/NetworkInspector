<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Field

Cards for [`spec/requirements/field.md`](../requirements/field.md). Every card is Contained
and isolated for parallel execution.

### TEST-FIELD-VALUE-ALL-TYPES

- **Proves:** REQ-FIELD-VALUE-TYPES
- **Class:** happy
- **Layer:** unit
- **Content:** A developer constructs field values for all thirteen types (`None`, `I64`, `U64`, `F64`, `String`, `Bytes`, `MacAddress`, `IPv4Address`, `IPv6Address`, `Eui64`, `Uuid`, `Timestamp`, `Bool`), attaches and clears a custom display representation, checks empty `""` string and empty byte slices preserve `String`/`Bytes` while `null` on optional string or byte-array conversions produces `FieldValue.None`, and extracts each value by exact type while confirming mismatched extractions (such as `U64(42)` as `I64` or `F64`, or `None` as `Bool`) return `false`. Catches discriminant misclassification, silent numeric coercion on extraction, or mutating data when setting custom display text.
- **State:** active · **Status:** ✅

### TEST-FIELD-VALUE-BYTES-GUARDS

- **Proves:** REQ-FIELD-VALUE-TYPES
- **Class:** error
- **Layer:** unit
- **Content:** A developer constructs a `Bytes` field value from a sub-slice (offset `3`, length `4`) of a shared byte buffer (verifying exact bytes extracted without losing offset/length), from a byte array (verifying content extraction), and verifies `null` array conversion maps to `FieldValue.None`. Catches offset/length packing bugs, broken shared-buffer slicing, or wrong null mapping.
- **State:** active · **Status:** ✅

### TEST-FIELD-VALUE-EQ-HASH

- **Proves:** REQ-FIELD-VALUE-ORDER
- **Class:** happy
- **Layer:** unit
- **Content:** A developer checks equality and hash consistency across all thirteen field types: equal values produce identical hashes, two values with equal data and different custom representations are equal and hash equally, cross-type numeric values (`I64(5)`, `U64(5)`, `F64(5.0)`) are unequal, `F64(+0.0)` does not equal `F64(-0.0)` while identical-bit `NaN` values are equal, `Bytes` slices from distinct arrays or distinct offsets with identical bytes are equal and hash equally, and deferred vs direct `String` values with identical text are equal and hash equally. Catches custom representation leaking into equality/hashing, cross-type equality conflation, or byte-slice identity comparison breaking hash consistency.
- **State:** active · **Status:** ✅

### TEST-FIELD-VALUE-COMPARE

- **Proves:** REQ-FIELD-VALUE-ORDER
- **Class:** boundary
- **Layer:** unit
- **Content:** A developer orders field values across type boundaries: `I64(-1) < U64(0)`, `I64(5)` compares `0` with `U64(5)` and `F64(5.0)`, `I64(9_007_199_254_740_993) > F64(9_007_199_254_740_992.0)` and `U64(ulong.MaxValue) > F64(18446744073709549568.0)` (largest finite `double < 2^64`) while `< F64(18446744073709551616.0)`, `F64(NaN)` sorts below `-infinity` and all integers, `MacAddress` and `Eui64` compare by unsigned numeric value in the same family rank relative to `Bytes` and `IPv4Address`, `IPv4Address` sorts before `IPv6Address`, and custom representations do not alter sort order. Catches `2^53` float-rounding transitivity bugs, `Eui64` sorting after `IPv6Address`, or `NaN` misordering.
- **State:** active · **Status:** ✅

### TEST-FIELD-VALUE-TEXT

- **Proves:** REQ-FIELD-VALUE-FORMAT
- **Class:** happy
- **Layer:** unit
- **Content:** A developer formats all thirteen field types (including deferred `String` field values into `Span<char>` and UTF-8 `Span<byte>` buffers) and a value with a custom representation and reads: `""` (`None`), `"True"`/`"False"` (`Bool`), `"-9223372036854775808"` (`I64`), `"18446744073709551615"` (`U64`), invariant `F64` (dot decimal separator), `"hello"` (`String`), `"0A FF 00"` (`Bytes`), canonical forms for all six value types, and the custom representation on `FieldValue` while raw `FieldValueData` still formats the underlying data; and verifies size hints return `0` (`None`), `4`/`5` (`Bool`), `20` (`I64`/`U64`), unknown (`F64`), `0` (empty `Bytes`), `8` (3-byte `Bytes`), and exact length for `String` and custom representation. Catches locale-dependent number formatting, missing deferred-string dispatch, trailing spaces on hex bytes, or custom representation overriding raw data formatting.
- **State:** active · **Status:** ✅

### TEST-FIELD-VALUE-SMALL-BUF

- **Proves:** REQ-FIELD-VALUE-FORMAT
- **Class:** boundary
- **Layer:** unit
- **Content:** A developer formats scalar values, multi-byte UTF-8 strings, `Bytes` (`0A FF`), and custom-represented values into caller buffers one unit shorter than required (pre-filled with a sentinel), verifies every call returns `false` with `0` written and leaves the buffer unmodified, and formats scalar values in a loop into a reused buffer verifying zero heap allocations. Catches partial writes on short buffers, UTF-8 truncation, or unexpected heap allocation on scalar formatting.
- **State:** active · **Status:** ✅

### TEST-FIELD-TEXT-LAZY-CACHE

- **Proves:** REQ-FIELD-DEFERRED-TEXT
- **Class:** happy
- **Layer:** unit
- **Content:** A developer creates a `LazyString` with an invocation-counting formatter and verifies: deferred status is `true` and counter is `0` before first read; first read invokes the formatter once and shares the memoized text across copies; a `null` formatter return normalizes to `""`; a `null` factory is refused; absent (`default`) text is distinct from `LazyString.Empty` (`""`) and sorts before empty text; ordinal equality and comparison evaluate deferred texts; and `Append` or `Prepend` with an absent or empty side returns the other deferred side without invoking its formatter. Catches eager evaluation on construction, re-running formatters per copy, or conflating absent with empty.
- **State:** active · **Status:** ✅

### TEST-FIELD-TEXT-CONCURRENT

- **Proves:** REQ-FIELD-DEFERRED-TEXT
- **Class:** concurrency
- **Layer:** unit
- **Content:** Multiple threads concurrently read the same deferred `LazyString` after a barrier. Every thread receives the exact same string value with no data race, and subsequent reads after the barrier never invoke the formatter again. Catches torn publication, lost memoization across copies, or race-induced corruption.
- **State:** active · **Status:** ✅

### TEST-FIELD-TEXT-FAULT-FALLBACK

- **Proves:** REQ-FIELD-TEXT-FAULT
- **Class:** error
- **Layer:** unit
- **Content:** A developer creates a `LazyString` whose formatter throws with message `"boom"`, reads it first through unchecked `AsString` (receiving `<text unavailable: formatter failed>` without throwing and confirming the formatter invocation count stays `1` on repeated reads), then calls `TryGetString` on both the `LazyString` and a string `FieldValueData` wrapping a failing `LazyString` (receiving `false`, `<text unavailable: formatter failed>`, and `LazyStringErrorCode.FactoryThrew` with `"boom"` on first evaluation and the earlier-fault message on later reads), and confirms a legitimate string equal to `"<text unavailable: formatter failed>"` succeeds with `LazyStringErrorCode.None`. Catches exceptions escaping display reads, infinite retry loops, lost failure status after containment, or false fault detection on literal fallback text.
- **State:** active · **Status:** ✅

### TEST-FIELD-LINE-PRECEDENCE

- **Proves:** REQ-FIELD-DISPLAY-LINE
- **Class:** happy
- **Layer:** unit
- **Content:** A developer renders field display lines for: a field with non-empty custom text (wins over label and value), a field with empty `""` custom text (renders `""`), a valueless container (`None`, renders label alone), a typed field without custom text (renders `<label>: <value>`), a typed field with custom representation (renders `<label>: <customRep>`), an unknown field ID (omits label and `": "` separator; empty for `None`), an invalid cursor (renders `""`), a tree-free non-root cursor (renders label alone), a field containing raw control/ANSI characters (preserved unescaped), and a faulting deferred custom text (renders `<text unavailable: formatter failed>`). Catches wrong precedence order, stray `": "` prefixes on unknown labels, or unintended escaping.
- **State:** active · **Status:** ✅

### TEST-FIELD-LINE-BUFFER

- **Proves:** REQ-FIELD-DISPLAY-LINE
- **Class:** boundary
- **Layer:** unit
- **Content:** A developer formats a field display line into reused char and UTF-8 caller buffers verifying zero heap allocations, and tests buffers shortened by 1 unit across the label, the `": "` separator, and the value portion (each returning `false` with `0` written). Catches hidden allocations or wrong written counts on insufficient buffers.
- **State:** active · **Status:** ✅

### TEST-FIELD-WATCH-SHAPES

- **Proves:** REQ-FIELD-WATCH
- **Class:** happy
- **Layer:** unit
- **Content:** Against a stack with > 20 fields across multiple protocols and index groups (including explicit shared groups, auto-assigned single-field groups, a declared-group lazy container, a sibling declared-group lazy container in the same protocol, a protocol-local lazy container, and an open/undeclared extension lazy container), a developer builds `None`, `All`, single-ID `Only`, small-list `Only` (`2..16`), bitset `Only` (`17+`), and `ForExtraction` watches, verifies `Accepts` returns exact requested IDs with zero heap allocation (extraction rejecting unrelated sibling fields of the same protocol) and `false` for invalid or out-of-range IDs, verifies precomputed O(1) lazy-container expansion opens only matching ID / shared-group / declared-group containers on `Only` watches while on `ForExtraction` watches it opens matching shared-group, matching declared-group, owning-protocol local, open/undeclared extension, and all containers for `packet.error` while keeping disjoint declared-group containers (even within the same protocol) and foreign protocol-local containers closed, and verifies equality and hashing reflect shape, extraction flags, and ID order. Catches bitset indexing bugs, spurious sibling callbacks on extraction watches, over-expanding disjoint declared-group containers, missing container expansion on auto-grouped or extension fields, or out-of-range faults on foreign field IDs.
- **State:** active · **Status:** ✅

### TEST-FIELD-WATCH-GUARDS

- **Proves:** REQ-FIELD-WATCH
- **Class:** error
- **Layer:** unit
- **Content:** A developer builds `Only` and `ForExtraction` watches with a `null` stack, an empty field-ID list, and an unassigned/foreign field ID at or above the stack's registered field count. Every invalid call throws. Catches silent empty watches or out-of-bounds bitset allocations from untrusted IDs.
- **State:** active · **Status:** ✅

### TEST-FIELD-OBSERVER-LIFECYCLE

- **Proves:** REQ-FIELD-OBSERVER
- **Class:** happy
- **Layer:** integration
- **Content:** A developer attaches an `IFieldObserver` paired with a watch and parses frames in Build mode (first parse and replay, including with an attached value cache) and Skip mode: verifies `BeginPacket` precedes all field visits, each visited field is already committed in the packet field count and recorded in the value cache when `OnField` fires, the synthetic packet root is not emitted to `OnField`, only watched fields are visited, a navigable `Field` cursor is present in Build mode and absent in Skip mode, deferred custom text arrives still deferred during `OnField` and evaluating a kept copy in `EndPacket` shares memoization with the finalized field tree, watching a lazy container's child expands the container and visits the watched leaf in both Build and Skip modes, and `EndPacket` with `complete == true` runs once per `BeginPacket` on both initial parse and replay. Catches skipped replay notifications, wrong commit/cache/observer order, lost shared memoization, root leakage into field visits, or mismatched `BeginPacket`/`EndPacket` pairing.
- **State:** active · **Status:** ✅

### TEST-FIELD-OBSERVER-TEXT

- **Proves:** REQ-FIELD-OBSERVER, REQ-STACK-PARSE-PLAN, REQ-FIELD-WRITE-CURSOR
- **Class:** happy
- **Layer:** integration
- **Content:** On a stack with a protocol emitting fields with custom text and gated custom representations, a developer parses the same frame in Build mode and in tree-free (`Skip`) mode with an observer watching field A under three `DisplayText` watches: matching field A (observer receives the exact custom text and custom representation produced in Build mode without a tree cursor), `None` (observer receives absent custom text and absent gated custom representation), and matching only sibling field B (observer receives absent custom text for field A). Catches eager display-text formatting when unrequested or missing display text when explicitly watched in tree-free mode.
- **State:** active · **Status:** ✅

### TEST-FIELD-OBSERVER-STACK

- **Proves:** REQ-FIELD-OBSERVER, REQ-STACK-REGISTRY-EXEC
- **Class:** happy
- **Layer:** integration
- **Content:** A developer registers a persistent `IFieldObserver` watching field A on a built `Stack`, parses two frames without passing per-parse observers (verifying the stack observer receives `BeginPacket`, field A visits, and `EndPacket` on both parses), registers a second failing stack observer (verifying its exception is isolated while the first stack observer and any per-parse observer still complete), removes both observers via their registration handles (verifying subsequent parses invoke neither observer and incur zero observer allocation), and confirms removing an already-removed handle is a safe no-op. Catches leaked stack observers after removal, cross-observer failure propagation, or per-parse allocation when no stack observers are registered.
- **State:** active · **Status:** ✅

### TEST-FIELD-OBSERVER-FAULT

- **Proves:** REQ-FIELD-OBSERVER
- **Class:** error
- **Layer:** integration
- **Content:** A developer registers observers where a failing observer throws in `BeginPacket` (with three observers A, B, C where B throws in `BeginPacket`, A and B receive `EndPacket(false)` while C receives neither start nor end), in `OnField`, or in `EndPacket` (including a tree-free parse with an attached value cache watching `packet.error`), plus a case where an observer expands a lazy container inside `EndPacket`. In each case the parse finishes without throwing, the fault is recorded as `packet.error` and counted in `ErrorCount`, further `BeginPacket` and `OnField` calls are muted for that packet after a start/visit fault, `EndPacket(false)` still runs after muting, observers are detached before `EndPacket` so lazy expansion inside `EndPacket` never re-enters `OnField`, and an `EndPacket` fault in the first observer does not prevent the second observer from receiving `EndPacket` with the snapshotted completion flag. Catches observer exceptions aborting parses, ending observers that never began, re-entrant field notifications during `EndPacket`, or a failing observer flipping completion for siblings.
- **State:** active · **Status:** ✅

### TEST-FIELD-STORAGE-RECYCLE

- **Proves:** REQ-FIELD-STORAGE-REUSE
- **Class:** boundary
- **Layer:** unit
- **Content:** A developer parses a small packet (`<= 16` fields) verifying zero follow-up chunk allocation, recycles a packet across repeated medium packets (`<= 80` fields) verifying zero field-storage heap allocations after warmup, parses a large packet (`500` fields) and recycles verifying surplus storage beyond the retention cap is released and no values, custom texts, or pending lazy callbacks survive into the next parse, and verifies existing slot addresses remain valid across follow-up chunk growth. Catches memory retention leaks after large frames, stale data crossing recycles, or invalidated slot addresses on growth.
- **State:** active · **Status:** ✅

### TEST-FIELD-STORAGE-LAZY-CAP

- **Proves:** REQ-FIELD-STORAGE-REUSE
- **Class:** boundary
- **Layer:** integration
- **Content:** A protocol registers `32,767` lazy containers on one packet (verifying all `32,767` populate on `MaterializeAll` with `ErrorCount == 0`) and then exceeds the `32,767` lazy-registration ceiling on a second packet. Excess registrations are refused cleanly without corrupting field count or aborting the parse, and calling `MaterializeAll` populates all accepted containers and clears `HasUnpopulatedLazyFields` to `false`. Catches silent lazy-index wrap-around or refused containers leaving the packet permanently pending.
- **State:** active · **Status:** ✅

### TEST-FIELD-READ-NAV

- **Proves:** REQ-FIELD-READ-CURSOR
- **Class:** happy
- **Layer:** integration
- **Content:** On a dissected Build-mode packet containing nested fields and a lazy container, a developer inspects the root (marked `IsRoot`, parent invalid), navigates `FirstChild`, `LastChild`, `NextSibling`, `PreviousSibling`, and `Parent`, checks field identity, stack metadata, value, custom text, and cursor equality/hashing, confirms non-materializing child existence and child count report `false` and `0` before materialization, and confirms materializing child existence, child count, and `FirstChild` populate and expose the lazy children. Catches broken doubly-linked sibling pointers, accidental eager materialization on non-materializing reads, or broken handle equality.
- **State:** active · **Status:** ✅

### TEST-FIELD-READ-STALE-SKIP

- **Proves:** REQ-FIELD-READ-CURSOR
- **Class:** error
- **Layer:** integration
- **Content:** A developer inspects an invalid cursor (not valid, not root, tree absent, checked reads return `false`, display line empty), a Skip-mode packet's root (readable value and custom text, navigation invalid) vs non-root cursor (checked value and custom text return `false`, unchecked reads throw), and confirms a cursor from an earlier parse cannot read slots after packet recycle (rejected as stale). Catches reading freed/recycled slots or dereferencing missing Skip-mode field storage.
- **State:** active · **Status:** ✅

### TEST-FIELD-ITER-MODES

- **Proves:** REQ-FIELD-ITERATION
- **Class:** happy
- **Layer:** integration
- **Content:** On a Build-mode packet with a lazy container (populating eager children and nested eager descendants) and a nested subtree of depth `40`, a developer runs `Children`, `Descendants`, `IterFieldsDfs`, and `IterFieldsFlat` walks in both non-materializing and materializing modes, verifies zero heap allocations on read-only traversals including depth `40`, and verifies all four iterators yield empty sequences on a Skip-mode packet. Catches stack overflow or heap allocation in deep depth-first traversal, yielding the subtree root in descendant iteration, or missing dynamically appended slots in flat iteration.
- **State:** active · **Status:** ✅

### TEST-FIELD-WRITE-TREE

- **Proves:** REQ-FIELD-WRITE-CURSOR
- **Class:** happy
- **Layer:** integration
- **Content:** Inside a dissector parse, a protocol author calls `Append`, `Prepend`, `InsertAfter`, gated custom-text append (confirming text construction is skipped in Skip mode with no display-text consumer), lazy append/prepend/insert-after (both container-value and explicit-input+shared forms), selective in-parse materialization, packet summary set/append/prepend, and derived-buffer binding (verifying `AdditionalBufferBytes` increments and `TryGetEffectLayerKey` packs 64-bit buffer index + offset), and walks mutable children and descendants (including a subtree deeper than `16` levels exercising stack spill), then verifies the finalized packet exposes no write capability. Catches broken prepend/insert-after links, eager custom-text allocation in Skip mode, or mutable escape past finalization.
- **State:** active · **Status:** ✅

### TEST-FIELD-WRITE-GUARDS

- **Proves:** REQ-FIELD-WRITE-CURSOR
- **Class:** error
- **Layer:** integration
- **Content:** A dissector attempts `InsertAfter` on the packet root (refused), nested `AppendLazy`/`InsertAfterLazy` inside an active lazy populator (refused and recorded as `packet.error`), binding a derived buffer past `255` buffers (`BufferBindFailure.TableFull`) and after seal (`BufferBindFailure.Sealed`), updating packet summary after seal (refused), reading the value on a non-root Skip-mode write cursor (refused, while appending succeeds), and abandoning an attached value cache mid-parse before an eager append, prepend, or insert-after (refused before allocating or linking a slot so zero unlinked tombstone slots appear in flat iteration, detaching the cache, recording `packet.error`, and finalizing the packet). Catches corrupted root sibling links, nested lazy containers slipping past refusal, orphaned tombstone slots on cache abandonment, silent buffer table overflow, or post-seal mutation.
- **State:** active · **Status:** ✅

### TEST-FIELD-DISPATCH-TABLES

- **Proves:** REQ-FIELD-DISPATCH
- **Class:** happy
- **Layer:** integration
- **Content:** A protocol dissector dispatches payloads via all five keyed table types (`U64`, `String`, `Bytes`, `Bool`, `Any`), cached unique `U64` dispatch, direct protocol call, and heuristic table dispatch: verifies key/heuristic misses return `NotDispatched` with zero allocation, a single match invokes the callee directly with `DispatchContext` populated and no wrapper field, a heuristic match invokes only the first matching protocol with no dispatch provenance, and a key with two matching protocols creates a `packet.choice` container with `"Choice: <tableName>: <key>"`, invokes both alternatives over the same bytes, isolates individual errors, and returns maximum consumed bytes (`0` when both fail). Catches missing dispatch provenance, failing choice alternatives aborting siblings, or wrapper fields emitted on unique matches.
- **State:** active · **Status:** ✅

### TEST-FIELD-DISPATCH-FAULTS

- **Proves:** REQ-FIELD-DISPATCH
- **Class:** error
- **Layer:** integration
- **Content:** A dissector calls dispatch operations with a `ParseContext.Empty` lacking a stack (`InternalError`), an invalid table ID (`ProtocolTableMissing`), an unregistered table ID (`ProtocolTableMissing`), and a `String` lookup against a `U64`-keyed table (`ProtocolTableMissing` naming the table and both key types). Every fault returns a structured `ParseError` rather than `NotDispatched` or throwing. Catches key-type mismatches silently degrading into `NotDispatched`.
- **State:** active · **Status:** ✅
