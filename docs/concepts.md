<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Concepts

How the solution works inside, across components. Structure: [architecture](architecture.md).

## Packet field model

**Idea:** A parsed packet is one flat array of 64-byte field slots that link each other by 16-bit indices, written by one thread
until the packet is sealed and, after that, by several threads that each own one container. Readers never lock: a slot becomes
visible when the published field count moves past it, and every link a reader follows points below that count. Display texts
(custom text, custom representation, the info line) are built lazily, when first read, and cached in the place that was read.

**Where:** [Core](architecture.md#core) · [`Packet`](../NetworkInspector.Core/Packet.cs) (split by responsibility into `Packet.cs`,
`Packet.Fields.cs`, `Packet.Lazy.cs`, `Packet.Hooks.cs`, `Packet.Buffers.cs`) · [`FieldStorage`](../NetworkInspector.Core/Fields/FieldStorage.cs) ·
[`FieldBody`](../NetworkInspector.Core/Fields/FieldBody.cs) · [`LazyPopulatorRegistry`](../NetworkInspector.Core/Fields/LazyPopulatorRegistry.cs) ·
[`LazyString`](../NetworkInspector.Core/Fields/LazyString.cs) · cursors [`Field`](../NetworkInspector.Core/Fields/Field.cs) (read) and
[`MutField`](../NetworkInspector.Core/Fields/MutField.cs) (write)

### Storage

A slot is a `FieldBody` of 64 bytes (`SizeTests.FieldBodyIsSixtyFourBytes` guards the size). The first chunk holds 16 slots, every
follow-up chunk 16 more; chunks are slices of per-thread slabs (`SlabAllocator`, 1 024 slots = 64 KiB, below the large-object
threshold, which holds only at 64 bytes per slot). Links (`ParentIndex`, `FirstChildIndex`, `NextIndex`, …) are `ushort` storage
indices; `0xFFFF` (`NullIndex`) and `0xFFFE` (`SkipStorageIndex`) are reserved, so the packet holds at most 65 534 slots. A recycle
clears the used slots, keeps 64 follow-up slots and gives the surplus to a per-thread pool of at most 1 024 slots.

### Lifecycle

```mermaid
stateDiagram-v2
    direction TB
    [*] --> Parsing: TryParse (new or recycled)
    Parsing --> Sealed: Seal (release store of _Finalized)
    Sealed --> Sealed: lazy materialization (claimed, in-order publish)
    Sealed --> Parsing: PrepareForReuse (gate held until the next Seal)
```

Before the seal one thread parses; a plain count and plain stores suffice. The seal is the publication point for every other
thread. A recycle takes the recycle gate first and refuses while any materializer is counted in `_ActiveLazyMaterializations`;
on success it starts a new **parse generation**, so a `Field` handle of the earlier parse no longer matches (see Rules).

### Who writes what, and when

| Word | Before the seal | After the seal |
|------|-----------------|----------------|
| Slot contents and links of a parent | the parse thread | the thread that claimed the parent |
| `_AllocatedFieldCount` (reservation) | plain increment | compare-exchange |
| `_FieldCount` (publication) | plain store | in-order release store (slot `n` waits for `n − 1`) |
| `LazyIndex` of a field | the parse thread | compare-exchange claim, release clear |
| Populator slots | the parse thread | each claim owner consumes its preassigned slot |

After the seal a parent has **one writer**. The executing callback may insert children under its claimed outer container
and descendants it created. Each new slot carries the outer owner's identity. The insertion path checks the destination
before reserving a slot, including when a callback navigates to a different container that another reader is filling.
The packet summary belongs to the parse writer. Ordinary read-only traversal takes no writer lock.

### Lazy fields

```mermaid
stateDiagram-v2
    direction TB
    NotLazy --> Pending: RegisterLazyPopulator (slot stored, index set)
    Pending --> InProgress: Set bit 15 (parse writer before seal, compare-exchange after seal)
    InProgress --> Expanded: FinishLazyMaterialization
```

Ordinary groups at any depth can contain independent lazy containers. Below a lazy container, every insertion creates an
ordinary field. An `AppendLazy`, `PrependLazy` or `InsertAfterLazy` there executes its callback before returning. Sibling
insertion uses the sibling's parent to determine ancestry. The rule survives early expansion and later cursor navigation.
Skip cursors carry this ancestry because they have no stored parent links. Only the active populator cursor can read its
scratch value. An ordinary unretained child cannot borrow its parent's scratch, even when both share a field ID.

For example, an ordinary application group can contain lazy DNS and TLS groups. A reader opening DNS realizes its sections,
records and values together. A nested lazy request for one record runs inline. TLS can stay unopened. This boundary is most
effective around an expensive protocol or payload that many consumers skip.

The parse thread registers a deferred container before delivering it to an observer. A materializing read inside
`OnField` can therefore open that container immediately. Before the seal the parse thread marks its claim before
calling parser code, so a reentrant read sees the active claim. After the seal, a reader claims a container with one
compare-exchange and consumes its slot. Other readers requesting the same container wait for that callback to finish.
Callbacks producing independent containers can run concurrently. A flat lookup can already see an eager descendant
of an in-progress container. Asking that descendant for its children with `materialize: true` waits for the owning callback. An already executing callback can observe partial data if
it asks for a container currently being populated. This prevents two callbacks from waiting for one another.

Before the seal, recording the packet summary in a value cache can call a formatter that opens another field.
Its newly linked children are available to that formatter immediately. The summary itself becomes visible after
the formatter returns. A flat search can keep its lookup cookie across the callback and resume at the next published field.

### Tombstones

A slot that was reserved but whose insert failed (a value cache that was evicted, an out-of-memory chunk) is published as an
unlinked **tombstone**, so in-order publication can continue. A tombstone has no parent (`Packet.IsTombstone`); tree walks never
reach it, and every flat reader (`IterFieldsFlat`, `TryGetNextField`, `ValueCache.RecordPacket`) skips it. `FieldCount` is the
storage count and includes tombstones. If appending a follow-up chunk fails, `FieldStorage` records the failure: waiters for that
chunk stop with a `FieldAppendException`, the count still moves past every reservation, and a slot without a chunk counts as a
tombstone.

### Deferred texts

A formatter runs when a consumer first requests its text. An observer or the cache can do this during parsing;
a UI or exporter can do it later on a reader thread. `LazyString.AsString` and every display
member built on it (`Field.ToString`, `FieldValue.ToString`, `Packet.Info`) **contain** a fault: the text reads as
`LazyString.FormatFailedText`, cached like any text, and nothing throws. A reader that must not write that stand-in as if it were
the text uses the **Try members** — `LazyString.TryGetString`, `FieldValueData.TryGetAsString(out, out LazyStringError)`,
`Packet.TryGetInfo` — which return `false` for a failed text on every read, also after another reader contained the fault. The
exporters do so (`ExportTextReader`): they skip the packet and report an export error that names the cause.
A private failure state distinguishes a formatter fault from a successful string whose characters equal the fallback.
Concurrent first readers may run the formatter more than once and share the winning published result.

### Value cache hooks

The value cache records a field at the append, inside the insert and before the field is linked. Plain values, string
representations, and payloads are recorded then. A deferred custom text or custom representation is kept until dissectors
finish. The parse writer drains these entries before ending observers, then drains any new entries produced by those
observers before detaching the cache and sealing the packet. A formatter fault of a kept text is recorded as `packet.error`
and the text is skipped. Reentrant callbacks can enqueue more work during the drain.

**Rules:**
- Do not keep a `Field` across a recycle: after `TryParse(recycle, …)` every handle of the earlier parse is stale (`IsValid` is
  `false`, `Value` and `CustomText` throw, the `Try` members and enumerations report nothing). A handle kept across exactly a
  multiple of 32 768 recycles matches again.
- A populator appends only under its container and under fields it created; it does not change values or texts of existing fields
  or the packet summary after the seal. A callback that reenters materialization can observe a partial tree; only an outside caller can require completion.
- Never keep a deferred text in a `static readonly` field: a read writes the cached string into the field.
- `packet.maxLazyDepth` bounds simultaneous callback calls in Build and Skip. A refused call increments `ErrorCount` and reports the limit at that container.

**Rejected:** A per-slot
fence in the stores (the published count already orders the slots, and the fence costs a barrier per element on ARM64); an
interlocked row counter in the value cache (one writer needs only a volatile store); containing a formatter fault only in the
exporters (a UI list or a debugger display would still crash on the same text).
