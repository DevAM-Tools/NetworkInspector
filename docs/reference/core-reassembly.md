<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Core reassembly reference

Exact presets, enums, validation rules, admission order, and stream/PDU rules for core datagram and stream reassembly in
`NetworkInspector.Core`.

## Fragment reassembly presets and enums

### Presets

| Option | `IPv4` preset | `IPv6` preset | Validation rule (`Validate`) |
|--------|---------------|---------------|------------------------------|
| `MaxPending` | `1,024` (`reassembly.maxPendingDatagrams`) | `1,024` | `> 0` |
| `MaxBufferedBytes` | `67,108,864` (`64 MiB`, `reassembly.maxFragmentStorage`) | `67,108,864` (`64 MiB`) | `> 0` (`long.MaxValue` = unbounded) |
| `MaxDatagramLength` | `65,535` (IP 16-bit length, `FACT`) | `65,535` | `>= 1` |
| `MaxFragments` | `8,192` (`reassembly.maxFragmentsPerDatagram`) | `8,192` | `> 0` (`int.MaxValue` = unbounded) |
| `NonLastAlignment` | `1` (no alignment restriction) | `1` | `>= 1` |
| `OverlapPolicy` | `KeepLargestDuplicate` | `DiscardDatagram` | Defined `FragmentOverlapPolicy` member |
| `EvictionPolicy` | `OldestCreated` | `OldestCreated` | Defined `FragmentEvictionPolicy` member |
| `RestartOnZeroOffset` | `false` | `false` | Boolean |
| `GapPolicy` | `WaitForCompletion` | `WaitForCompletion` | Defined `FragmentGapPolicy` member |

### Enumerations

| Enum | Values |
|------|--------|
| `FragmentOverlapPolicy` | `KeepLargestDuplicate` (0), `DiscardDatagram` (1), `KeepFirst` (2) |
| `FragmentEvictionPolicy` | `OldestCreated` (0), `LeastRecentlyUsed` (1) |
| `FragmentGapPolicy` | `WaitForCompletion` (0), `PrefixOnLastThenComplete` (1) |
| `FragmentOutcomeKind` | `NotRecorded` (0, default), `Pending` (1), `Complete` (2), `PartialPrefix` (3), `Discarded` (4) |
| `FragmentDiscardReason` | `None` (0), `ExtentLimit` (1), `Alignment` (2), `BufferLimit` (3), `FragmentLimit` (4), `Overlap` (5), `ConflictingEnd` (6), `BeyondEnd` (7) |
| `FragmentOutcomeFlags` (`[Flags]`) | `None` (0), `Restarted` (1), `OverlapConflict` (2), `EvictedForCount` (4), `EvictedForBudget` (8) |

## Fragment admission and policy rules

| Step | Check / Rule | Behavior on hit |
|------|--------------|-----------------|
| 1. Extent | `offset < 0 \|\| offset >= MaxDatagramLength \|\| (long)offset + data.Length > MaxDatagramLength` | Releases any open datagram of `key`; returns `Discarded(ExtentLimit)` |
| 2. Alignment | `NonLastAlignment > 1 && moreFragments && (data.IsEmpty \|\| data.Length % NonLastAlignment != 0)` | Leaves open datagrams intact; returns `Discarded(Alignment)` |
| 3. Lookup / create | Look up `key`; create if absent and link at eviction tail; if present and `LeastRecentlyUsed`, move to tail | — |
| 4. Restart | `RestartOnZeroOffset && offset == 0 && buffer.HasStart` | Releases existing fragments, resets eviction position to tail, sets `Restarted` flag |
| 5. Validation & overlap | `KeepLargestDuplicate`: larger same-offset replaces, smaller/equal ignored, different-offset overlaps stored; `DiscardDatagram` (RFC 5722): different-offset overlap or same-offset growth intersecting next fragment poisons buffer (`Overlap`); `KeepFirst`: stores only uncovered disjoint pieces, compares covered bytes setting `OverlapConflict` if different, empty last fragment stored as 0-byte marker. Second last fragment with different total length, or under `KeepFirst` a first last fragment ending before already-stored bytes → `ConflictingEnd` (poisons). Non-last fragment past known end under `KeepFirst` → `BeyondEnd` (keeps open datagram) | Poisons & releases datagram on `Overlap`, `ConflictingEnd`, `FragmentLimit`, `BufferLimit`; keeps existing non-empty open datagram on `BeyondEnd` |
| 6. Net-growth admission | Checked only after semantic validation: if `growth > MaxBufferedBytes - buffer.StoredBytes` → `BufferLimit` (unrelated datagrams untouched); else evict other open datagrams (excluding active buffer) for `MaxPending` (`EvictedForCount`) and `MaxBufferedBytes` (`EvictedForBudget`), recording `FirstEvictedKey` | Evicted datagrams zeroed and released; 64-bit `EvictedCount` incremented via saturating interlocked |
| 7. Empty cleanup | If stored fragment count is `0` after admission (e.g., empty non-last fragment under `KeepFirst`) | Removes empty buffer so floods cannot occupy slots; returns `Pending` |
| 8. Completion | `TotalLength >= 0`, `StoredBytes >= TotalLength`, contiguous coverage `[0, TotalLength)` | Assembles contiguous payload & deduplicated offset-ordered contributors; removes buffer; if `TotalLength <= 0` or fragment extends past total → `Discarded(BeyondEnd)`; else increments 64-bit `ReassembledCount`, returns `Complete` |
| 9. Gap policy | `PrefixOnLastThenComplete && TotalLength >= 0 && HasStart && !PartialReported` | Marks `PartialReported = true`; builds concatenated covered runs (`PrefixLength`, `Gaps`, `CoveredAfterGap`); keeps datagram open; returns `PartialPrefix` |
| 10. Pending | Otherwise | Returns `Pending` with zero array allocations |

### `FragmentOutcome.DescribeLimitHit` sentences

- `EvictedForCount`: `reassembly.maxPendingDatagrams` hit sentence (`"Open datagram capacity reached while admitting a fragment"`, `LimitValue.Of(options.MaxPending)`)
- `EvictedForBudget` or `BufferLimit`: `reassembly.maxFragmentStorage` hit sentence (`"Fragment payload exceeded storage capacity; {evictedCount} earlier datagrams evicted; outcome {kind}"`, `LimitValue.Of(options.MaxBufferedBytes)`)
- `FragmentLimit`: `reassembly.maxFragmentsPerDatagram` hit sentence (`"The datagram needed another fragment entry"`, `LimitValue.Of(options.MaxFragments)`)
- Joined by `" "` when multiple limits hit; appends `" First evicted datagram: {victim}."` when `FirstEvictedKey` is present; returns `null` when no configurable limit was hit.

## PDU boundary detection and resynchronization

| Component | Exact rules & validation |
|-----------|--------------------------|
| `PduBoundaryResult` | `Complete(len)` (`IsComplete`), `Incomplete` (`IsIncomplete`, `MinimumLength == 0`), `AwaitingLength(minLen)` (`minLen < 2` normalizes to `Incomplete`, else `IsIncomplete` & `MinimumLength == minLen`), `Invalid` (`IsInvalid`) |
| `StreamDetectionContext` | `StreamId`, `ProtocolId`, `HandshakeObserved`, `IsForward`, `StreamClosed` |
| `IStreamPduBoundaryDetector` | Context-aware `Detect(ReadOnlySpan<byte>, in StreamDetectionContext)` + idempotent `ResetStream(long streamId)` |
| `DelimiterDetector` | Defensively copies non-empty `delimiter` (throws on empty); returns `Complete(idx + delimiter.Length)` including delimiter or `Incomplete` |
| `LengthPrefixDetector` | `lengthSize in {1, 2, 4}`, `lengthOffset >= 0`, `maxPduSize > 0` if set; `effectiveHeaderSize = headerSize > 0 ? headerSize : lengthOffset + lengthSize`; refuses `!lengthIncludesHeader && headerSize > 0 && headerSize < lengthOffset + lengthSize`; `minPduLength = Math.Max(effectiveHeaderSize, lengthOffset + lengthSize)`. Returns `Incomplete` if `data.Length < lengthOffset + lengthSize`, `Invalid` on overflow / `< minPduLength` / `> maxPduSize`, `Complete(total)` if `data.Length >= total`, else `AwaitingLength(total)` |
| `ResyncResult` | `Skip(bytes)` (`IsSuccess`), `Failure` (`!IsSuccess`) |
| `IResyncHeuristic` | `WithMaximumPdu(max)` (default returns `this`; called once at stream direction open) + `Resync(ReadOnlySpan<byte>)` |
| `PatternResyncHeuristic` | Defensively copies non-empty `pattern` (throws on empty); searches `data[1..]` (skipping offset `0` so it never returns `Skip(0)`); returns `Failure` when `data.Length <= 1` or pattern absent, else `Skip(idx + 1)` |

## Stream limit resolution

| Property | Unassigned fallback | Validation | Resolution in `WithLimits(CoreLimitSet)` |
|----------|---------------------|------------|------------------------------------------|
| `MaxPduSize` | `ProtocolPduLimit` → `WirePduMaximum` → `64 KiB` (`reassembly.maxStreamPduSize`) | `> 0` | Tightest of: local/`WirePduMaximum`, sampled `ProtocolPduLimit`, explicit global `reassembly.maxStreamPduSize` override (even when equal to default), and resolved `MaxBufferSize`; `PduLimitedByWireFormat = WirePduMaximum <= pdu && WirePduMaximum <= buffer`; `PduLimitDefinition` preserves tightest source |
| `MaxBufferSize` | `ProtocolBufferLimit` → `ProtocolPduLimit + BufferHeadroomAboveProtocolPdu` → `1 MiB` (`reassembly.maxStreamBufferSize`) | `> 0` | Tightest of: local/derived buffer, sampled `ProtocolBufferLimit`, explicit global `reassembly.maxStreamBufferSize` override; `BufferLimitDefinition` preserves tightest source |
| `MaxRebases` | `64` (`reassembly.maxStreamRebases`) | `> 0` | Tightest of: local `MaxRebases` and explicit global `reassembly.maxStreamRebases` override |
| `BufferHeadroomAboveProtocolPdu` | `0` | `>= 0` | Retained in resolved config only when derived buffer won from `ProtocolPduLimit` |
| `WirePduMaximum` | `null` | `> 0` if set | Upper wire-format ceiling on `MaxPduSize` |
| `CopySegments` | `false` | Boolean | `true` copies held out-of-order segments; `false` retains caller memory zero-copy (in-order prefix always copied) |
| `StreamAppendRefusal` | `None` (0), `BufferSize` (1), `RebaseLimit` (2) | Closed enum | Reported when `TryAppend` refuses a segment |
| `SequenceStreamBuffer.BufferedLength` | `long` (`(long)_ContiguousLength + _HeldBytes`) | — | 64-bit total buffered byte count avoiding 32-bit overflow |
| `SequenceStreamBuffer.Clear` | Resets prefix, held segments, contributors, origin/cursor, initialized and ever-consumed flags | — | Clears buffered state while keeping configured limits |
