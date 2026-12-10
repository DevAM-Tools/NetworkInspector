<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Field

**Purpose:** Represent, store, build, inspect, observe, and format typed packet fields and deferred display texts with low
per-field memory overhead, read-only immutability after parsing, and zero-allocation scalar reads and formatting.
**Consumers:** Library developers reading dissected packet fields, contract authors (protocol dissectors) constructing fields
and custom display representations, exporters and user interfaces rendering display lines, and filter engines comparing field
values.
**Not for:** Network address parsing/classification ([values](values.md)), protocol registration and dispatch
([stack](stack.md)), or packet-level parse orchestration and lazy container lifecycle ([packet](packet.md)).

### Typed field values and deferred text

- **REQ-FIELD-VALUE-TYPES** — The system shall represent a field value across the closed set of thirteen field types (`None`,
    `I64`, `U64`, `F64`, `String`, `Bytes`, `MacAddress`, `IPv4Address`, `IPv6Address`, `Eui64`, `Uuid`, `Timestamp`, `Bool`)
    defined in [core-fields § Field types](../../docs/reference/core-fields.md#field-types), preserving signedness and exact
    payload bits, mapping `null` on optional string or byte-array convenience conversions to `FieldValue.None` while
    preserving empty `""` strings and empty byte slices as `String`/`Bytes`, referencing shared byte payloads without copying when possible,
    carrying an optional custom display representation alongside the data, and extracting a typed payload only when the stored
    type matches exactly without cross-type coercion.
  - **Done when:** A developer constructs values for all thirteen field types (including a `U64` value `42` with a custom
    display representation `"SYN"`), verifies each type discriminant and exact-type extraction succeeds while mismatched
    extractions (such as reading `U64(42)` as `I64` or `F64`) return `false`, and confirms that replacing the custom
    representation changes only the display text while leaving the underlying data unchanged.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FieldType.cs`](../../NetworkInspector.Core/Fields/FieldType.cs) `FieldType`, [`FieldValueData.cs`](../../NetworkInspector.Core/Fields/FieldValueData.cs) `FieldValueData`, [`FieldValue.cs`](../../NetworkInspector.Core/Fields/FieldValue.cs) `FieldValue`

- **REQ-FIELD-VALUE-ORDER** — The system shall compare and hash field values strictly by their underlying value data
    (ignoring any custom display representation), defining value equality and hashing as strict same-type matching
    (IEEE-754 bit-pattern equality for floating-point values, ordinal comparison for strings, and byte-content equality for
    byte sequences regardless of backing buffer) and defining total ordering per
    [core-fields § Ordering rules](../../docs/reference/core-fields.md#ordering-rules) so mixed numeric types (`I64`, `U64`,
    `F64`) compare by exact mathematical value without rounding loss above 2^53, `MacAddress` and `Eui64` compare by raw
    unsigned value in one shared family rank, `IPv4Address` sorts before `IPv6Address`, `NaN` sorts below all non-`NaN`
    floating-point values, and unrelated families sort by family rank.
  - **Done when:** A developer verifies that two field values with equal data and different custom representations are equal,
    produce equal hashes, and compare as `0`; that `I64(5)` is not equal to `U64(5)` or `F64(5.0)` yet compares as `0` against
    both; that `I64(9_007_199_254_740_993)` compares strictly greater than `F64(9_007_199_254_740_992.0)` and `U64(ulong.MaxValue)`
    compares strictly greater than `F64(18446744073709549568.0)`; that `F64(+0.0)` and `F64(-0.0)` are unequal in bit-pattern
    equality while `NaN` equals an identical-bit `NaN`; and that `IPv4Address` sorts before `IPv6Address`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FieldValueData.cs`](../../NetworkInspector.Core/Fields/FieldValueData.cs) `FieldValueData.CompareTo`, [`FieldValue.cs`](../../NetworkInspector.Core/Fields/FieldValue.cs) `FieldValue.CompareTo`

- **REQ-FIELD-VALUE-FORMAT** — The system shall format every field value in one locale-independent canonical text form
    ([core-fields § Formatting and size hints](../../docs/reference/core-fields.md#formatting-and-size-hints)), preferring
    the custom display representation when present and otherwise formatting the underlying data (empty for `None`,
    `True`/`False` for booleans, invariant decimal or shortest round-trip for numbers, uppercase space-separated hex pairs
    for bytes, and each value type's canonical text form), writing into caller `Span<char>` and UTF-8 `Span<byte>` buffers
    without partial output on insufficient space, allocating zero heap memory when formatting scalar values into a caller
    buffer, and reporting an exact or tight upper-bound O(1) size hint (returning unknown for `F64` and guarding byte-hex
    length calculation against overflow).
  - **Done when:** A developer formats all thirteen field types and a custom-represented value into caller char and UTF-8
    buffers and reads exact canonical strings, verifies that a buffer one unit too short returns `false` with zero units
    written and leaves the buffer untouched, verifies size hints (`0` for `None`, `4`/`5` for booleans, `20` for 64-bit
    integers, unknown for `F64`, `3n - 1` for `n` bytes), and confirms zero heap allocations for scalar formatting into a
    reused buffer.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FieldValueData.cs`](../../NetworkInspector.Core/Fields/FieldValueData.cs) `FieldValueData.TryFormat`, [`FieldValue.cs`](../../NetworkInspector.Core/Fields/FieldValue.cs) `FieldValue.TryFormat`

- **REQ-FIELD-DEFERRED-TEXT** — The system shall provide a deferred text value (`LazyString`) that holds either an absent
    state, an eager string, or a deferred formatter evaluated on first read, caches and shares the winning string across
    copies and concurrent first readers so subsequent reads return the cached text without re-running the formatter,
    normalizes a `null` formatter output to the empty string, distinguishes absent text from empty text, compares and orders
    by ordinal text content with absent sorting before all present values, and concatenates two texts without evaluating a
    deferred side when the other side is absent or empty.
  - **Done when:** A developer creates a deferred text whose formatter counts invocations, verifies the count stays `0` until
    first read, reads it concurrently from multiple threads and copies and observes identical winning text with subsequent
    reads returning the cached result without further invocations, verifies absent differs from empty and sorts before empty,
    and confirms concatenating an absent or empty text with a deferred text preserves the deferred text unevaluated.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`LazyString.cs`](../../NetworkInspector.Core/Fields/LazyString.cs) `LazyString`

- **REQ-FIELD-TEXT-FAULT** — The system shall contain deferred text formatter exceptions so display reads never throw,
    instead caching and returning the fixed fallback `<text unavailable: formatter failed>` while recording a distinct
    internal failure state (never confused with a legitimate string equal to that fallback), and checked read operations
    (`TryGetString`) on both deferred text and string-typed field values shall report a formatter-faulted error with the
    formatter's message on the evaluating call and an earlier-fault message on every subsequent read of that failed text,
    even after an earlier display read contained the fault.
  - **Done when:** A developer reads a deferred text whose formatter throws: an unchecked display read returns
    `<text unavailable: formatter failed>` without throwing and does not invoke the formatter again; a subsequent checked
    read on the same text (and through a string field value wrapping it) still returns a formatter-faulted failure, whereas a
    legitimate text whose content is literally `<text unavailable: formatter failed>` succeeds on checked reads.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`LazyString.cs`](../../NetworkInspector.Core/Fields/LazyString.cs) `LazyString.TryGetString`, [`FieldValueData.cs`](../../NetworkInspector.Core/Fields/FieldValueData.cs) `FieldValueData.TryGetString`

### Display lines, watches, observers, and storage

- **REQ-FIELD-DISPLAY-LINE** — The system shall render the canonical unescaped display line of a field from its public parts
    in fixed precedence ([core-fields § Display line](../../docs/reference/core-fields.md#display-line)): (1) custom text
    alone when present (including an empty custom text), (2) the field display label alone when the value type is `None`,
    (3) `<label>: <value>` using the value's formatted text (or `<value>` alone when the field has no known label), returning
    empty for an invalid cursor and the label alone for a non-root cursor of a tree-free parse, preserving raw characters
    without escaping so each downstream sink escapes for its own target, and formatting directly into caller `Span<char>` and
    UTF-8 `Span<byte>` buffers with zero heap allocation (returning `false` with `0` written when the buffer is too small).
  - **Done when:** A developer formats fields covering custom text (including `""`), container (`None`), labeled typed value,
    custom-represented value, unknown field ID, invalid cursor, skip-tree non-root cursor, and control-character payload into
    reused caller buffers and reads exact unescaped lines with zero heap allocations, and verifies a buffer one unit too short
    returns `false` with `0` written.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FieldDisplayLine.cs`](../../NetworkInspector.Core/Fields/FieldDisplayLine.cs) `FieldDisplayLine`, [`Field.cs`](../../NetworkInspector.Core/Fields/Field.cs) `Field.TryFormat`

- **REQ-FIELD-WATCH** — The system shall filter observed fields and parse-time lazy container expansion through an immutable,
    thread-safe field watch (`FieldWatch`) supporting four shapes: none (accepts nothing, expands nothing), all (accepts and
    expands everything), explicit subset (`Only`: validates one or more stack-assigned field IDs, rejecting empty lists and
    unassigned IDs, accepting strictly the listed IDs, and precomputing O(1) lazy-container expansion for containers matching
    a watched ID, sharing a watched field's index group, or declaring a lazy-produced index group matching a watched field's
    index group), and extraction (`ForExtraction`: validates one or more stack-assigned field IDs, accepts strictly the
    requested IDs with zero spurious callbacks for unrelated sibling fields of the same protocol, retains the requested set
    for parse planning, and precomputes an O(1) lazy-container expansion bitset at construction covering watched containers,
    shared-group containers, declared-group containers whose produced groups intersect a requested field's index group,
    protocol-local containers of owning protocols, open/undeclared extension containers, and all containers when
    `packet.error` is requested, while leaving disjoint declared-group containers—even within the same protocol—and disjoint
    protocol-local containers closed), testing both membership and lazy-container expansion in O(1) without heap allocation
    and answering `false` for invalid or out-of-range field IDs, with value equality determined by shape, extraction flags,
    and ordered ID list.
  - **Done when:** A developer constructs none, all, single-ID subset, small-list subset (`<= 16` IDs), bitset subset
    (`> 16` IDs), and extraction watches against a built stack, confirms empty or out-of-range ID lists are rejected,
    verifies both membership and lazy-container expansion checks allocate zero heap bytes and return `false` for invalid or
    foreign IDs, verifies extraction accepts strictly the requested fields (rejecting unrelated sibling fields of the same
    protocol) while expanding matching shared-group, declared-group, protocol-local, open/undeclared, and `packet.error`
    lazy containers and keeping disjoint declared-group and foreign protocol-local containers closed, and verifies equality
    and hashing semantics.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FieldWatch.cs`](../../NetworkInspector.Core/Fields/FieldWatch.cs) `FieldWatch`

- **REQ-FIELD-OBSERVER** — The system shall notify field observers (`IFieldObserver`) on every parse (initial parse and
    replays) — both per-parse observers supplied via `ParseOptions`/`ParsePlan` and optional persistent observers registered
    on a `Stack` (with a field watch, optional display-text watch, and explicit unregistration/removal, incurring zero
    overhead on parses when no stack-level observers are registered) — in the sequence `BeginPacket` (packet ID and
    timestamp), `OnField` for each non-root field accepted by the observer's watch (passing a call-scoped `FieldVisit` with
    packet ID, field ID, borrowed value, borrowed custom text, and a navigable `Field` cursor only when a field tree is
    built), and exactly one `EndPacket` notification (with packet ID and completion flag) per `BeginPacket` that ran,
    detaching observers before any `EndPacket` callback runs (so lazy expansion inside `EndPacket` never re-enters field
    notification), capturing the completion flag once before notifying observers (so a failure in one observer's `EndPacket`
    callback does not flip the flag for subsequent observers), and containing any observer exception without aborting the
    parse by recording the error, muting further `BeginPacket` and `OnField` calls for that packet, passing completion
    `false` to `EndPacket`, and still invoking `EndPacket` on remaining observers even if one observer throws inside
    `EndPacket`.
  - **Done when:** A developer parses frames in both Build and Skip tree modes with a normal per-parse observer, a
    stack-registered persistent observer, and a failing observer: normal observers receive `BeginPacket`, watched non-root
    field visits (with cursor present only in Build mode), and `EndPacket` with completion `true` on first parse and replay;
    removing the stack-registered observer stops subsequent parse notifications and restores the zero-overhead fast path;
    lazy expansion performed inside `EndPacket` does not re-enter field notification; when an observer throws in
    `BeginPacket` or `OnField`, the parse completes, further callbacks are muted for that packet, `EndPacket` receives
    completion `false`, and when one observer throws inside `EndPacket`, remaining observers still receive `EndPacket` with
    the snapshotted completion flag.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`IFieldObserver.cs`](../../NetworkInspector.Core/Fields/IFieldObserver.cs) `IFieldObserver`, [`FieldVisit.cs`](../../NetworkInspector.Core/Fields/FieldVisit.cs) `FieldVisit`, [`FieldObserverRegistration.cs`](../../NetworkInspector.Core/Fields/FieldObserverRegistration.cs) `FieldObserverRegistration`, [`Stack.cs`](../../NetworkInspector.Core/Stack.cs) `Stack.RegisterFieldObserver`, [`Packet.Hooks.cs`](../../NetworkInspector.Core/Packet.Hooks.cs) `Packet`

- **REQ-FIELD-STORAGE-REUSE** — The system shall exhibit per-packet field storage (`FieldStorage`) using compact 16-bit
    per-packet field slot indices (addressing up to `65,534` fields per packet) that accommodates at least 16 fields
    (including root and materialized frame fields) without follow-up chunk growth, reuses retained storage on packet recycle
    with zero heap allocations for frames up to at least 80 fields, releases surplus storage beyond the retention cap on
    recycle so a single unusually large frame does not retain unbounded memory across subsequent parses, clears all prior
    parse values and pending lazy callbacks on recycle so no state crosses between parses, and keeps already-published field
    slot addresses stable across growth up to `65,534` fields and `32,767` lazy registrations per packet.
  - **Done when:** A developer parses small packets (`<= 16` fields) confirming no follow-up chunk allocation, recycles a
    packet across repeated medium packets (`<= 80` fields) confirming zero field-storage heap allocations, parses one large
    packet (e.g., 500 fields) followed by a recycle confirming surplus storage is released and no values or pending lazy
    callbacks survive into the next parse, and confirms published slot references remain valid across follow-up chunk growth.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FieldStorage.cs`](../../NetworkInspector.Core/Fields/FieldStorage.cs) `FieldStorage`, [`LazyPopulatorRegistry.cs`](../../NetworkInspector.Core/Fields/LazyPopulatorRegistry.cs) `LazyPopulatorRegistry`

### Read cursors, write cursors, tree iteration, and protocol dispatch

- **REQ-FIELD-READ-CURSOR** — The system shall provide a lightweight read-only field cursor (`Field`) bound to one parse of
    its owning packet that exposes field identity, stack metadata lookup, borrowed value and custom display text (with
    checked `TryGetValue`/`TryGetCustomText` returning `false` for invalid cursors or non-root cursors of a tree-free parse,
    while unchecked reads throw), root and tree-presence queries, parent, first-child, last-child, next-sibling, and
    previous-sibling navigation, child existence and count queries with explicit opt-in lazy materialization (materializing
    mode populates pending children before reading; non-materializing mode observes only already-linked children), and cursor
    equality by owning packet, slot, and parse generation so handles from an earlier parse can never read slots of a recycled
    packet.
  - **Done when:** A developer navigates a dissected packet's root, children, siblings, and parent via `Field` cursors,
    checks that non-materializing reads report zero children on an unmaterialized lazy container while materializing reads
    run its populator and expose its children, verifies invalid and tree-free non-root cursors return `false` on checked reads
    and navigation, and verifies a stale handle cannot read fields of a subsequent recycled parse.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Field.cs`](../../NetworkInspector.Core/Fields/Field.cs) `Field`

- **REQ-FIELD-ITERATION** — The system shall provide zero-allocation iteration over direct children (sibling order), rooted
    subtree descendants (depth-first pre-order excluding the subtree root), whole-packet depth-first pre-order (including the
    root), and whole-packet flat storage order (including the root), each supporting explicit opt-in lazy materialization
    (materializing walks populate lazy containers encountered during traversal and visit newly appended children;
    non-materializing walks visit only already-linked/published slots), yielding empty sequences for tree-free or stale
    views, and traversing read-only trees at arbitrary depth without heap allocation.
  - **Done when:** A developer iterates a packet containing lazy containers and > 32 levels of nesting using direct-children,
    descendant, whole-packet depth-first, and whole-packet flat walks in both non-materializing and materializing modes,
    confirms exact pre-order vs storage-order visit sequences, confirms zero heap allocations on read-only traversals, and
    confirms empty results on tree-free and invalidated views.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FieldIterators.cs`](../../NetworkInspector.Core/Fields/FieldIterators.cs) `FieldIterators`, [`Packet.cs`](../../NetworkInspector.Core/Packet.cs) `Packet.IterFieldsDfs`

- **REQ-FIELD-WRITE-CURSOR** — The system shall restrict field-tree mutation to a stack-scoped write cursor (`MutField`)
    available only during parsing or an active lazy-populator claim so a finalized packet is read-only and no mutable handle
    can escape the parse or callback scope, supporting append, prepend, and insert-after operations (refusing insert-after on
    the root), custom display text gated by whether any consumer wants custom text for that field (`WantsCustomText`,
    avoiding text construction and allocation when no tree, cache, or observer needs display text), lazy container insertion
    strictly during eager parsing (using either the container value or an explicit input plus optional shared state as
    callback input; nested lazy-container insertion inside an active lazy populator is refused cleanly and recorded as
    `packet.error`), selective in-parse materialization, mutable tree navigation and child/descendant iteration, consumer
    demand queries (`HasFieldConsumers`, `WantsFieldContents`), packet summary updates (set, append, and prepend, refused
    after finalization), derived-buffer binding (up to 255 buffers per packet with cumulative bound-byte accounting and
    structured `BufferBindFailure` codes), and 64-bit effect-layer-key derivation.
  - **Done when:** A protocol author builds a field tree using append, prepend, insert-after, gated custom display text, lazy
    containers, selective in-parse materialization, packet summary updates, and derived-buffer binding with effect-layer-key
    derivation, verifies insert-after on root, nested lazy insertion inside a populator, and post-seal mutations are refused,
    verifies unused custom text is skipped in tree-free mode, and confirms the finalized packet exposes no write operations.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`MutField.cs`](../../NetworkInspector.Core/Fields/MutField.cs) `MutField`, [`MutFieldIterators.cs`](../../NetworkInspector.Core/Fields/MutFieldIterators.cs) `MutFieldIterators`

- **REQ-FIELD-DISPATCH** — The system shall allow a protocol dissector holding a `MutField` write cursor to dispatch payload
    slices to downstream protocols via keyed dispatch tables (`U64`, `String`, `Bytes`, `Bool`, `Any`), cached unique `U64`
    matches, direct protocol calls, and heuristic tables, returning `ParseResult.NotDispatched` on a key or heuristic miss
    without allocating or copying dispatch context, returning a structured parse error (`InternalError` or
    `ProtocolTableMissing`) on missing stack, invalid or unregistered table ID, or key-type mismatch (naming table and both
    key types), invoking a single table match or first heuristic match directly without adding a wrapper field, and wrapping
    two or more table matches in a `packet.choice` container (display text `"Choice: <tableName>: <key>"` when custom text is
    wanted) that runs every alternative independently over the same bytes, isolates individual alternative failures, and
    returns the maximum consumed bytes across alternatives (or `0` when every alternative fails).
  - **Done when:** A protocol dissector dispatches payloads through all five keyed table types, cached unique `U64` dispatch,
    direct protocol call, and heuristic table dispatch, observing `NotDispatched` on misses, structured parse errors on
    missing stack or wrong key type, direct invocation with dispatch provenance on a single match, and a `packet.choice`
    container returning the maximum consumed bytes across independent alternatives when multiple protocols match one key.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`MutField.cs`](../../NetworkInspector.Core/Fields/MutField.cs) `MutField.CallNextProtocol`
