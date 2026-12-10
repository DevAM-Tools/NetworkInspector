<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Reassembly

**Purpose:** Provide generic, trust-boundary-limited datagram fragment reassembly (for IPv4, IPv6, and framed protocols such as SOME/IP-TP) and sequence-ordered byte-stream reassembly with PDU boundary detection and resynchronization.
**Consumers:** Contract authors implementing fragmenting or stream-oriented protocols, library developers testing or configuring reassembly buffers, and operators tuning fragment and stream trust-boundary limits.
**Not for:** Protocol-specific header parsing (covered by Protocols), effect-store persistence (covered by Packet), or capture-file reading (covered by Sources).

### Datagram fragment reassembly

- **REQ-REASSEMBLY-FRAG-KEYS** — The system shall provide immutable value-compared fragment keys for IPv4 datagrams (4-tuple:
    source IPv4, destination IPv4, 16-bit identification, 8-bit protocol per RFC 791) and IPv6 datagrams (3-tuple: 128-bit
    source address, 128-bit destination address, 32-bit identification without upper-layer protocol per RFC 8200 § 4.5), and
    immutable fragment reassembly options (`FragmentReassemblyOptions`) with validated presets (`IPv4` and `IPv6`), live
    core-limit overlay (`WithLimits`), and explicit option validation refusing non-positive open-datagram, buffered-byte,
    datagram-length, or per-datagram-fragment ceilings, non-last alignment below `1`, or undefined policy enum values with a
    message naming the offending option
    ([core-reassembly § Fragment reassembly presets and enums](../../docs/reference/core-reassembly.md#fragment-reassembly-presets-and-enums)).
  - **Done when:** A protocol author constructs `DatagramFragmentKey` and `IPv6DatagramFragmentKey` observing value equality and hashing
    across all fields, inspects the `IPv4` and `IPv6` presets observing `KeepLargestDuplicate` vs `DiscardDatagram` overlap
    policies and default core limits, overlays a live `CoreLimitSet` observing updated ceilings, and validates invalid option
    values observing refusal naming each offending option.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`DatagramFragmentKey.cs`](../../NetworkInspector.Core/Reassembly/DatagramFragmentKey.cs) `DatagramFragmentKey`, [`IPv6DatagramFragmentKey.cs`](../../NetworkInspector.Core/Reassembly/IPv6DatagramFragmentKey.cs) `IPv6DatagramFragmentKey`, [`FragmentReassemblyOptions.cs`](../../NetworkInspector.Core/Reassembly/FragmentReassemblyOptions.cs) `FragmentReassemblyOptions`

- **REQ-REASSEMBLY-FRAG-ENGINE** — The system shall provide a single-writer datagram fragment reassembler
    (`FragmentReassembler<TKey>`) parameterized by key type and validated options that never throws on hostile fragment
    content, returning an immutable `FragmentOutcome` value (not-recorded, pending, complete, partial-prefix, or
    discarded with reason, flags, eviction count, and optional first-evicted key); admission shall follow the exact validation
    and policy rules in [core-reassembly § Fragment admission and policy rules](../../docs/reference/core-reassembly.md#fragment-admission-and-policy-rules)
    (extent check releasing poisoned open datagrams, non-last alignment check leaving open datagrams intact, LRU/oldest-created
    eviction order, optional restart-on-zero-offset only when offset `0` already exists, overlap policies
    `KeepLargestDuplicate`, `DiscardDatagram` per RFC 5722, and `KeepFirst` with overlap-conflict detection, conflicting-end
    and beyond-end checks, completion assembling the payload and deduplicated offset-ordered contributors, optional one-time
    partial-prefix delivery on last fragment while keeping the datagram open for late completion, zero payload/array
    allocation on pending outcomes, zeroing released fragment buffers, clearing all state and counters on reset, and
    thread-safe 64-bit saturating monitoring reads of `ReassembledCount` and `EvictedCount`).
  - **Done when:** A protocol author feeds in-order, out-of-order, duplicate, overlapping (under all three overlap policies),
    conflicting-end, beyond-end, misaligned, extent-overflow, restarted-at-offset-0, and partial-prefix-then-complete
    fragment sequences into `FragmentReassembler<TKey>` and observes exact outcome kinds, discard reasons, flags, payloads,
    deduplicated contributors, gaps, covered ranges, and 64-bit counters without throwing.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FragmentReassembler.cs`](../../NetworkInspector.Core/Reassembly/FragmentReassembler.cs) `FragmentReassembler<TKey>`, [`FragmentOutcome.cs`](../../NetworkInspector.Core/Reassembly/FragmentOutcome.cs) `FragmentOutcome`

- **REQ-REASSEMBLY-LIMIT-PENDING** — The system shall enforce the open-datagram limit (`reassembly.maxPendingDatagrams`,
    default `1,024`, range `1`–`1,048,576` or `off`, secure by default against incomplete datagram floods exhausting memory;
    developers, operators, and end users may change it;
    [core-primitives § Core limit catalog](../../docs/reference/core-primitives.md#core-limit-catalog)) on fragment admission:
    when admitting a new datagram would exceed the limit, the reassembler shall evict the oldest-created or least-recently-used
    other open datagram (never evicting the datagram being admitted), increment the 64-bit `EvictedCount`, flag count
    eviction, record the first evicted key, and format the core limit hit sentence naming `reassembly.maxPendingDatagrams`,
    the limit, and the first evicted datagram key.
  - **Done when:** With `reassembly.maxPendingDatagrams` set to `2`, an operator admits fragments for two distinct keys
    (zero evictions), admits a third key observing one eviction of the oldest/LRU key with count-eviction flagged and
    `DescribeLimitHit` naming `reassembly.maxPendingDatagrams`, and with the limit set to `off` admits additional keys with
    zero evictions.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FragmentReassembler.cs`](../../NetworkInspector.Core/Reassembly/FragmentReassembler.cs) `FragmentReassembler<TKey>.Add`, [`CoreLimits.cs`](../../NetworkInspector.Core/Limits/CoreLimits.cs) `CoreLimits.MaxPendingDatagrams`

- **REQ-REASSEMBLY-LIMIT-STORAGE** — The system shall enforce the total fragment-storage byte limit
    (`reassembly.maxFragmentStorage`, default `64 MiB`, range `1 MiB`–`1 TiB` or `off`, secure by default against memory
    exhaustion across open datagrams; developers, operators, and end users may change it;
    [core-primitives § Core limit catalog](../../docs/reference/core-primitives.md#core-limit-catalog)) on fragment admission
    using net retained byte growth after semantic validation: if the single datagram's own bytes plus net growth exceed the
    limit, the reassembler shall discard that datagram for exceeding the buffer budget without evicting unrelated datagrams;
    otherwise it shall evict other open datagrams in eviction order until net growth fits, flagging budget eviction, recording
    the first evicted key, and formatting the core limit hit sentence naming `reassembly.maxFragmentStorage`.
  - **Done when:** With fragment storage budget set to `100` bytes (and via `reassembly.maxFragmentStorage` live limit),
    admitting fragments summing to `100` bytes succeeds with zero evictions, admitting a fragment whose net growth pushes
    total bytes to `120` evicts the oldest other datagram with budget-eviction flagged and `DescribeLimitHit` naming
    `reassembly.maxFragmentStorage`, admitting a single datagram exceeding `100` bytes discards it for `BufferLimit`
    leaving other datagrams intact, and setting `reassembly.maxFragmentStorage` to `off` admits without budget eviction.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FragmentReassembler.cs`](../../NetworkInspector.Core/Reassembly/FragmentReassembler.cs) `FragmentReassembler<TKey>.Add`, [`CoreLimits.cs`](../../NetworkInspector.Core/Limits/CoreLimits.cs) `CoreLimits.MaxFragmentStorage`

- **REQ-REASSEMBLY-LIMIT-FRAGS** — The system shall enforce the per-datagram fragment count limit
    (`reassembly.maxFragmentsPerDatagram`, default `8,192`, range `1`–`1,000,000` or `off`, secure by default against
    tiny-fragment floods degrading sorted insertion; developers, operators, and end users may change it;
    [core-primitives § Core limit catalog](../../docs/reference/core-primitives.md#core-limit-catalog)) on fragment admission:
    when a new distinct offset (or uncovered split pieces under keep-first overlap policy) would cause a datagram to exceed
    the limit, the reassembler shall discard the datagram for `FragmentLimit`, release its buffered fragments, and format the
    core limit hit sentence naming `reassembly.maxFragmentsPerDatagram`.
  - **Done when:** With `reassembly.maxFragmentsPerDatagram` set to `3`, admitting three non-overlapping fragments for one
    datagram succeeds, admitting a fourth distinct fragment discards the datagram for `FragmentLimit` with `DescribeLimitHit`
    naming `reassembly.maxFragmentsPerDatagram` (releasing buffered bytes to `0`), and setting the limit to `off` accepts the
    fourth fragment.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FragmentReassembler.cs`](../../NetworkInspector.Core/Reassembly/FragmentReassembler.cs) `FragmentReassembler<TKey>.Add`, [`CoreLimits.cs`](../../NetworkInspector.Core/Limits/CoreLimits.cs) `CoreLimits.MaxFragmentsPerDatagram`

### Stream reassembly and PDU boundary detection

- **REQ-REASSEMBLY-PDU-DETECT** — The system shall provide PDU boundary detection and resynchronization contracts and built-in
    implementations ([core-reassembly § PDU boundary detection and resynchronization](../../docs/reference/core-reassembly.md#pdu-boundary-detection-and-resynchronization)):
    a boundary result (`PduBoundaryResult`) distinguishing complete (non-negative length), incomplete (with optional announced
    minimum length of at least `2`), and invalid; stateless (`IPduBoundaryDetector`) and context-aware stateful
    (`IStreamPduBoundaryDetector`) detector contracts; an immutable, thread-safe `DelimiterDetector` (defensively copying a
    non-empty delimiter, returning complete including the delimiter or incomplete); an immutable, thread-safe
    `LengthPrefixDetector` (1-, 2-, or 4-byte big- or little-endian length at a non-negative length offset, configurable
    whether length includes the header, configurable header size, optional positive maximum PDU size, returning incomplete,
    awaiting-length with total size, complete with total size, or invalid on too-short, overflowing, or oversized lengths);
    and `ResyncResult`, `IResyncHeuristic`, and `PatternResyncHeuristic` searching from offset `1` so resynchronization always
    makes forward progress.
  - **Done when:** A protocol author tests `DelimiterDetector` (split across segments, matching at end, empty delimiter
    refused), `LengthPrefixDetector` (1/2/4-byte big/little endian, length including vs excluding header, awaiting-length
    when partial, invalid when shorter than header or above maximum PDU size, inconsistent configuration refused), and
    `PatternResyncHeuristic` (ignoring a match at offset `0`, returning skip `>= 1` for a later match, failure when absent or
    input length `<= 1`).
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`DelimiterDetector.cs`](../../NetworkInspector.Core/Reassembly/DelimiterDetector.cs) `DelimiterDetector`, [`LengthPrefixDetector.cs`](../../NetworkInspector.Core/Reassembly/LengthPrefixDetector.cs) `LengthPrefixDetector`, [`PatternResyncHeuristic.cs`](../../NetworkInspector.Core/Reassembly/PatternResyncHeuristic.cs) `PatternResyncHeuristic`

- **REQ-REASSEMBLY-STREAM-BUF** — The system shall provide a single-owner sequence-ordered byte-stream buffer
    (`SequenceStreamBuffer`) operating in wrapping 32-bit serial-number arithmetic (RFC 1982 / TCP) that defines its origin on
    the first non-empty segment (empty payload is a no-op success), drops retransmitted bytes at or before the cursor, trims
    partial overlaps to the tail, appends contiguous bytes into a single readable prefix while draining unblocked out-of-order
    segments from a min-heap in O(log k) per segment, holds segments behind holes (optionally copying held segments), rebases
    the left edge when an earlier segment arrives before the first consume (preserving per-packet attribution and incrementing
    the rebase count, then fixing the left edge permanently once any byte is consumed), tracks contributing packet identifiers
    in stream order across unconsumed prefix ranges (merging consecutive runs from the same packet and omitting untracked
    appends), exposes 64-bit `BufferedLength`, supports copying and consuming contiguous bytes (refusing out-of-range counts),
    and releases prefix, held segments, and contributors on `Clear`.
  - **Done when:** A protocol author feeds wrapped 32-bit sequence segments (crossing `0xFFFF_FFFE -> 0x0000_0002`),
    out-of-order segments behind a hole, retransmissions, partial overlaps, an earlier pre-consume segment triggering a
    rebase, and a post-consume earlier segment (dropped as retransmission), observing exact contiguous bytes, 64-bit
    `BufferedLength`, rebase count, contributing packet identifiers, copy, consume, and clear behavior.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`SequenceStreamBuffer.cs`](../../NetworkInspector.Core/Reassembly/SequenceStreamBuffer.cs) `SequenceStreamBuffer`

- **REQ-REASSEMBLY-LIMIT-STREAM-BUF** — The system shall enforce the per-direction stream buffer limit
    (`reassembly.maxStreamBufferSize`, default `1 MiB`, range `4 KiB`–`1 GiB` or `off`, secure by default against peers that
    stall streams or leave permanent holes; developers, operators, and end users may change it;
    [core-primitives § Core limit catalog](../../docs/reference/core-primitives.md#core-limit-catalog)) on every stream append
    and rebase using 64-bit summed contiguous plus held plus incoming byte lengths: an append exceeding the resolved buffer
    ceiling shall store nothing, leave the cursor unchanged, and report `StreamAppendRefusal.BufferSize` (never truncating
    silently), and an explicitly applied global `reassembly.maxStreamBufferSize` override shall cap protocol-specific buffer
    limits while resolving limits also constrains the effective PDU ceiling to the buffer ceiling.
  - **Done when:** With `reassembly.maxStreamBufferSize` configured to `4,096` bytes, appending segments totalling `4,096`
    bytes (across prefix and held segments) succeeds, appending 1 additional byte returns `StreamAppendRefusal.BufferSize`
    leaving `BufferedLength` at `4,096`, and setting the limit to `off` permits buffering beyond `4,096` bytes.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`SequenceStreamBuffer.cs`](../../NetworkInspector.Core/Reassembly/SequenceStreamBuffer.cs) `SequenceStreamBuffer.TryAppend`, [`CoreLimits.cs`](../../NetworkInspector.Core/Limits/CoreLimits.cs) `CoreLimits.MaxStreamBufferSize`

- **REQ-REASSEMBLY-LIMIT-STREAM-PDU** — The system shall enforce the per-direction stream PDU size limit
    (`reassembly.maxStreamPduSize`, default `64 KiB`, range `1 KiB`–`1 GiB` or `off`, secure by default against oversized
    framed messages; developers, operators, and end users may change it;
    [core-primitives § Core limit catalog](../../docs/reference/core-primitives.md#core-limit-catalog)) through
    `StreamReassemblyConfig.WithLimits` ([core-reassembly § Stream limit resolution](../../docs/reference/core-reassembly.md#stream-limit-resolution)):
    an unassigned configuration falls back to `reassembly.maxStreamPduSize`, a protocol may supply a local ceiling, live
    protocol PDU limit, wire-format maximum PDU, and buffer headroom above the protocol PDU limit, an explicitly applied
    global `reassembly.maxStreamPduSize` override caps even protocol-specific limits, effective `MaxPduSize` equals the
    minimum of the resolved PDU limit, resolved buffer limit, and wire-format maximum while preserving whether the wire format
    bound won and which `LimitDefinition` governed the ceiling, and any attached resync heuristic is configured with that
    effective maximum PDU size.
  - **Done when:** A developer resolves stream configs with no custom limits (default `64 KiB`), with a custom global
    `reassembly.maxStreamPduSize` of `4 KiB` (capping a `32 KiB` protocol limit down to `4 KiB` with `PduLimitDefinition`
    naming `reassembly.maxStreamPduSize`), with a wire-format maximum tighter than settings (`PduLimitedByWireFormat == true`),
    and with `reassembly.maxStreamPduSize` set to `off` (constrained only by the buffer ceiling and wire maximum).
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`StreamReassemblyConfig.cs`](../../NetworkInspector.Core/Reassembly/StreamReassemblyConfig.cs) `StreamReassemblyConfig.WithLimits`, [`CoreLimits.cs`](../../NetworkInspector.Core/Limits/CoreLimits.cs) `CoreLimits.MaxStreamPduSize`

- **REQ-REASSEMBLY-LIMIT-REBASES** — The system shall enforce the per-direction stream rebase limit
    (`reassembly.maxStreamRebases`, default `64`, range `1`–`65,536` or `off`, secure by default against quadratic buffer-copy
    work from descending out-of-order segments; developers, operators, and end users may change it;
    [core-primitives § Core limit catalog](../../docs/reference/core-primitives.md#core-limit-catalog)): once the stream's
    rebase count reaches the resolved ceiling, a further pre-consume segment starting before the stream origin shall be
    refused with `StreamAppendRefusal.RebaseLimit` without mutating the buffer.
  - **Done when:** With `reassembly.maxStreamRebases` set to `2`, sending a first segment followed by two descending earlier
    segments succeeds (rebase count `2`), sending a third descending earlier segment returns `StreamAppendRefusal.RebaseLimit`
    leaving buffered data intact, and setting the limit to `off` accepts further rebases.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`SequenceStreamBuffer.cs`](../../NetworkInspector.Core/Reassembly/SequenceStreamBuffer.cs) `SequenceStreamBuffer.TryAppend`, [`CoreLimits.cs`](../../NetworkInspector.Core/Limits/CoreLimits.cs) `CoreLimits.MaxStreamRebases`
