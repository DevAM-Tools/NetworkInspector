<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# One writer per packet

A packet has one writer during the initial parse. After sealing, concurrent readers can walk published links.
A reader that expands a pending container acquires the packet writer. Writers on different packets are independent.

An insertion checks its capacity and ownership before publishing its initialized slot. Publication orders the count and links
so a reader can follow a newly published child. Each committed field occupies one slot. Callbacks can append only within
their claim. Prepend and insert-after remain available to the initial parser. Recycling uses the same writer claim and
reports an active materializer to the caller.

A callback may reenter the writer on its own thread. Consuming the pending delegate before invocation prevents a second
invocation through that path. A callback already writing another packet can return a partial result when joining a busy
writer would introduce a wait cycle. Cache traversal reports incomplete materialization to its caller.

Per-container parallel writers required slot reservations, in-order publication, ownership tags and recovery slots after
failed reservations. Packet ownership removes these mechanisms. Its cost is serialization when several readers expand
different containers of one packet. The shared-reader benchmarks exercise that cost with four and eight readers.

[Packet field model](../concepts.md#packet-field-model) · [Profiling scenarios](../../NetworkInspector.Profiling/README.md)
