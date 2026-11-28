<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Concepts

How the solution works inside, across components. Structure: [architecture](architecture.md).

## Packet field model

**Idea:** A parsed packet is one flat array of 64-byte field slots that link each other by 16-bit indices, written by one thread at a time.
The parse writer publishes the initial tree at seal. Later expansion appends to it. Read-only walks follow published links. Display texts
(custom text, custom representation, the info line) are built lazily, when first read, and cached in the place that was read.

**Where:** [Core](architecture.md#core) · [`Packet`](../NetworkInspector.Core/Packet.cs) (split by responsibility into `Packet.cs`,
`Packet.Fields.cs`, `Packet.Lazy.cs`, `Packet.Hooks.cs`, `Packet.Buffers.cs`) · [`FieldStorage`](../NetworkInspector.Core/Fields/FieldStorage.cs) ·
[`FieldBody`](../NetworkInspector.Core/Fields/FieldBody.cs) · [`LazyPopulatorRegistry`](../NetworkInspector.Core/Fields/LazyPopulatorRegistry.cs) ·
[`LazyString`](../NetworkInspector.Core/Fields/LazyString.cs) · cursors [`Field`](../NetworkInspector.Core/Fields/Field.cs) (read) and
[`MutField`](../NetworkInspector.Core/Fields/MutField.cs) (write)

### Storage

A slot is a `FieldBody` of 64 bytes. The packet keeps a 16-slot slice of a thread-local slab and grows in chunks of 16 slots.
Links are 16-bit storage indices. The two reserved values leave 65,534 addressable slots including the root.
Recycling clears used fields, keeps up to four follow-up chunks and returns surplus chunks to the pool.
Short lazy registrations store only the callback. Explicit input and shared state occupy a separate table.
Recycling releases pending callback references from both tables.

### Lifecycle

![Packet writer lifecycle from TryParse through Seal, post-seal claimed append, and PrepareForReuse](images/packet-lifecycle.svg)
Mirrors: [`Packet.TryParse`](../NetworkInspector.Core/Packet.cs) · [`Packet.Seal`](../NetworkInspector.Core/Packet.cs) · [`Packet.MaterializeLazyField`](../NetworkInspector.Core/Packet.Lazy.cs) · [`Packet.PrepareForReuse`](../NetworkInspector.Core/Packet.cs).

The parse writer releases its claim at seal. Recycle acquires the same writer word and returns
`MaterializerActive` when a reader is expanding the packet. Successful recycle starts a new parse generation.

### Writing and reading

The writer prepares a slot and publishes its count before linking it to its parent. A reader following a link can read
the entire field. Pre-seal inserts support append, prepend and insert-after. After seal, callbacks can append beneath
their container and descendants they created. A failed check consumes no slot. The field count includes the root and
each committed field. Read-only child and depth-first cursors follow indices without acquiring the writer.

### Lazy fields

Each lazy insertion stores a delegate, an input `FieldValue` and an optional shared object in the packet.
The short overload passes the visible container value as input. A separate input can carry the bounded header
slice for a value-less container. The callback reads `LazyContext.Input` in Build and Skip and appends to
`LazyContext.Container`. A tree-free parse runs callbacks synchronously when consumers request their output.
A tree can retain nested pending callbacks. A request to expand a complete subtree propagates to nested insertions.

A materializing reader acquires the packet writer, consumes the pending entry before invoking user code and releases
its retained input and shared state. Reentrant callbacks can see partial children. Other materializing readers wait
for the writer. Packets can expand independently. A non-materializing walk sees the fields linked when it visits them.
A cache or observer receives a new field after its value, links and lazy registration are ready. A cache failure leaves
the committed field visible next to the diagnostic. [Writer ownership](decisions/field-model-single-writer.md)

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

A field is final when appended. The append supplies its value and optional display text to all consumers.

The parse thread links the field, registers any lazy callback, then notifies the cache and the observers in that order. Plain values, string
representations, and payloads are recorded at that point. If the cache fails during notification, the packet retains the field,
detaches the cache and records the error. A deferred custom text or custom representation is kept until dissectors
finish. The parse writer drains these entries before ending observers, then drains any new entries produced by those
observers before detaching the cache and sealing the packet. A formatter fault of a kept text is recorded as `packet.error`
and the text is skipped. Reentrant callbacks can enqueue more work during the drain.

**Rules:**
- Do not keep a `Field` across a recycle: after `TryParse(recycle, …)` every handle of the earlier parse is stale (`IsValid` is
  `false`, `Value` and `CustomText` throw, the `Try` members and enumerations report nothing). A handle kept across exactly a
  multiple of 32 768 recycles matches again.
- A populator appends under its container and under fields it created. The packet summary is final at the seal. A callback that reenters materialization can observe a partial tree; only an outside caller can require completion.
- Never keep a deferred text in a `static readonly` field: a read writes the cached string into the field.
- `packet.maxLazyDepth` bounds simultaneous callback calls in Build and Skip. A refused call increments `ErrorCount` and reports the limit at that container.

**Rejected:** A per-slot
fence in the stores (the published count already orders the slots, and the fence costs a barrier per element on ARM64); an
interlocked row counter in the value cache (one writer needs only a volatile store); containing a formatter fault only in the
exporters (a UI list or a debugger display would still crash on the same text).
