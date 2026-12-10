<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Test cards — Reassembly

Test content proving [reassembly](../requirements/reassembly.md). All cards are Contained and isolated for parallel execution.

### TEST-REASSEMBLY-KEYS-PRESETS

- **Proves:** REQ-REASSEMBLY-FRAG-KEYS
- **Class:** happy
- **Layer:** unit
- **Content:** A developer constructs `DatagramFragmentKey` 4-tuple keys and `IPv6DatagramFragmentKey` 3-tuple keys verifying equality and hashing on identical and differing fields, inspects `FragmentReassemblyOptions.IPv4` and `IPv6` presets verifying default core limits (`1,024` pending, `64 MiB` storage, `8,192` fragments, `65,535` max datagram length, `KeepLargestDuplicate` vs `DiscardDatagram`), and overlays a custom `CoreLimitSet` observing updated ceilings with format policies preserved. Catches mismatched preset defaults, broken key equality, or limit overlays clobbering format policies.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-OPTS-INVALID

- **Proves:** REQ-REASSEMBLY-FRAG-KEYS
- **Class:** error
- **Layer:** unit
- **Content:** A developer validates `FragmentReassemblyOptions` with non-positive `MaxPending`, `MaxBufferedBytes`, `MaxDatagramLength`, `MaxFragments`, `NonLastAlignment`, and undefined `OverlapPolicy`, `EvictionPolicy`, and `GapPolicy` enum values. Each invalid configuration throws with a message naming the offending option. Catches silently accepting zero budgets or undefined policies.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-FRAG-OVERLAP

- **Proves:** REQ-REASSEMBLY-FRAG-ENGINE
- **Class:** happy
- **Layer:** unit
- **Content:** A developer reassembles out-of-order and overlapping fragments under all three overlap policies (`KeepLargestDuplicate`, `DiscardDatagram` per RFC 5722, and `KeepFirst` with `OverlapConflict` flag and deduplicated offset-ordered contributors), verifying pending outcomes allocate no payload arrays and `ReassembledCount`/`EvictedCount` expose 64-bit `long` saturating counters. Catches wrong overlap semantics, missing RFC 5722 discard, eager pending-outcome allocations, or duplicate contributor IDs.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-FRAG-PARTIAL

- **Proves:** REQ-REASSEMBLY-FRAG-ENGINE
- **Class:** boundary
- **Layer:** unit
- **Content:** Under `FragmentGapPolicy.PrefixOnLastThenComplete`, delivering `0..8`, skipping `8..16`, and delivering last fragment `16..24` yields `PartialPrefix` once with prefix length `8`, datagram length `24`, gap `[(8, 8)]`, covered-after-gap `[(16, 8)]`, keeping the datagram open; a subsequent duplicate does not re-emit `PartialPrefix`, and delivering `8..16` yields `Complete` with the full 24-byte payload; with `RestartOnZeroOffset`, a second offset `0` clears earlier fragments and sets `Restarted`, whereas a late offset `0` after offset `8` does not restart. Catches re-emitting partial prefixes, premature close, or falsely restarting out-of-order transfers.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-FRAG-DISCARDS

- **Proves:** REQ-REASSEMBLY-FRAG-ENGINE
- **Class:** error
- **Layer:** unit
- **Content:** A developer sends fragments triggering `ExtentLimit`, `Alignment` (leaving open datagrams intact), `ConflictingEnd` (releasing the datagram), and `BeyondEnd`, and verifies `Clear()` resets pending count, buffered bytes, `ReassembledCount`, and `EvictedCount` to `0`. Catches leaking open datagrams on poison discards, empty-fragment slot leaks, or accidentally discarding an open datagram on misaligned/beyond-end stray packets.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-PEND-AT

- **Proves:** REQ-REASSEMBLY-LIMIT-PENDING
- **Class:** boundary
- **Layer:** unit
- **Content:** With `reassembly.maxPendingDatagrams` configured to `2`, admitting first fragments for two distinct keys keeps both pending (`PendingCount == 2`, `EvictedCount == 0`, no eviction flag). Catches off-by-one eviction at the exact pending limit.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-PEND-ABOVE

- **Proves:** REQ-REASSEMBLY-LIMIT-PENDING
- **Class:** error
- **Layer:** unit
- **Content:** With `reassembly.maxPendingDatagrams` set to `2` and two datagrams pending (keys A then B; under LRU touching A makes B the victim), admitting a third key C evicts one other datagram, sets `EvictedForCount`, records `FirstEvictedKey`, increments `EvictedCount`, and `DescribeLimitHit` contains `reassembly.maxPendingDatagrams` and the victim key. Catches evicting the incoming datagram or missing limit hit diagnostics.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-PEND-RANGE

- **Proves:** REQ-REASSEMBLY-LIMIT-PENDING
- **Class:** error
- **Layer:** unit
- **Content:** Attempting to configure `reassembly.maxPendingDatagrams` to `0` or `1,048,577` is refused naming the allowed range `1` to `1,048,576`. Catches accepting values outside the declared hard range.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-PEND-OFF

- **Proves:** REQ-REASSEMBLY-LIMIT-PENDING
- **Class:** boundary
- **Layer:** unit
- **Content:** With `reassembly.maxPendingDatagrams` set to `off` overlaid via `WithLimits`, opening more pending datagrams than the default `1,024` keeps all open with `0` evictions. Catches ignoring the `off` state.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-PEND-DEFAULT

- **Proves:** REQ-REASSEMBLY-LIMIT-PENDING
- **Class:** happy
- **Layer:** unit
- **Content:** Default `IPv4` and `IPv6` presets enforce `1,024` open datagrams. Catches mismatched default pending ceiling.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-STOR-AT

- **Proves:** REQ-REASSEMBLY-LIMIT-STORAGE
- **Class:** boundary
- **Layer:** unit
- **Content:** With fragment storage budget set to `1 MiB` (minimum of `reassembly.maxFragmentStorage`), admitting fragments totalling exactly `1,048,576` bytes plus a same-size duplicate under `KeepLargestDuplicate` keeps all buffered with `0` evictions. Catches off-by-one eviction or double-charging duplicate bytes.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-STOR-ABOVE

- **Proves:** REQ-REASSEMBLY-LIMIT-STORAGE
- **Class:** error
- **Layer:** unit
- **Content:** With fragment storage budget `100` bytes and two 40-byte datagrams open, admitting a 30-byte fragment for a third key evicts the oldest other datagram (`EvictedForBudget`, `DescribeLimitHit` naming `reassembly.maxFragmentStorage`), and admitting a single 101-byte fragment discards it for `BufferLimit` without evicting existing datagrams. Catches evicting innocent datagrams for un-admittable single datagrams or omitting `reassembly.maxFragmentStorage` in hit diagnostics.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-STOR-RANGE

- **Proves:** REQ-REASSEMBLY-LIMIT-STORAGE
- **Class:** error
- **Layer:** unit
- **Content:** Attempting to configure `reassembly.maxFragmentStorage` to `512 KiB` or `2 TiB` is refused naming the allowed range `1 MiB` to `1 TiB`. Catches accepting storage limits outside `1 MiB..1 TiB`.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-STOR-OFF

- **Proves:** REQ-REASSEMBLY-LIMIT-STORAGE
- **Class:** boundary
- **Layer:** unit
- **Content:** With `reassembly.maxFragmentStorage` set to `off` overlaid via `WithLimits`, the resolved ceiling equals `long.MaxValue` and admitting fragments past `1 MiB` triggers zero budget evictions. Catches treating `off` as zero or retaining a finite cap.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-STOR-DEFAULT

- **Proves:** REQ-REASSEMBLY-LIMIT-STORAGE
- **Class:** happy
- **Layer:** unit
- **Content:** Default `IPv4` and `IPv6` presets enforce `67,108,864` bytes (`64 MiB`). Catches mismatched default fragment storage limit.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-FRAGS-AT

- **Proves:** REQ-REASSEMBLY-LIMIT-FRAGS
- **Class:** boundary
- **Layer:** unit
- **Content:** With `MaxFragments` set to `3`, admitting three distinct non-overlapping fragments plus a same-offset duplicate succeeds without discard. Catches off-by-one refusal or counting in-place duplicates as new entries.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-FRAGS-ABOVE

- **Proves:** REQ-REASSEMBLY-LIMIT-FRAGS
- **Class:** error
- **Layer:** unit
- **Content:** With `MaxFragments` set to `3` and three fragments stored, admitting a fourth distinct fragment discards the datagram for `FragmentLimit`, releases its buffered bytes back to `0`, and `DescribeLimitHit` names `reassembly.maxFragmentsPerDatagram`. Catches leaking buffered bytes or missing limit key on fragment-count discard.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-FRAGS-RANGE

- **Proves:** REQ-REASSEMBLY-LIMIT-FRAGS
- **Class:** error
- **Layer:** unit
- **Content:** Attempting to configure `reassembly.maxFragmentsPerDatagram` to `0` or `1,000,001` is refused naming the allowed range `1` to `1,000,000`. Catches accepting fragment limits outside `1..1,000,000`.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-FRAGS-OFF

- **Proves:** REQ-REASSEMBLY-LIMIT-FRAGS
- **Class:** boundary
- **Layer:** unit
- **Content:** With `reassembly.maxFragmentsPerDatagram` set to `off` overlaid via `WithLimits`, a datagram accepts more fragments than a previously configured finite limit without `FragmentLimit` discard. Catches treating `off` as zero.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-FRAGS-DEFAULT

- **Proves:** REQ-REASSEMBLY-LIMIT-FRAGS
- **Class:** happy
- **Layer:** unit
- **Content:** Default `IPv4` and `IPv6` presets enforce `8,192` fragments per datagram. Catches mismatched default per-datagram fragment ceiling.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-PDU-DETECTORS

- **Proves:** REQ-REASSEMBLY-PDU-DETECT
- **Class:** happy
- **Layer:** unit
- **Content:** A developer exercises `DelimiterDetector`, `LengthPrefixDetector` (1/2/4-byte big/little endian, length including vs excluding header, explicit vs default header size, incomplete, awaiting-length, complete, invalid), and `PatternResyncHeuristic` (ignoring offset `0`, returning skip `>= 1` for later match, failure on absent or length `<= 1`). Catches off-by-one length math, zero-byte infinite resync loops, or aliasing caller arrays.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-PDU-GUARDS

- **Proves:** REQ-REASSEMBLY-PDU-DETECT
- **Class:** error
- **Layer:** unit
- **Content:** A developer passes invalid configurations to `DelimiterDetector`, `PatternResyncHeuristic`, `LengthPrefixDetector`, `PduBoundaryResult`, and `ResyncResult` (empty delimiter/pattern, 3-byte length width, negative offset/header, overflowing offset+width, zero max PDU size, header smaller than length offset + width when length excludes header, negative lengths). Every invalid call throws; `AwaitingLength(0)` and `AwaitingLength(1)` normalize to `Incomplete`. Catches silent zero-length PDU traps or inconsistent header configurations.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-STREAM-ORDER

- **Proves:** REQ-REASSEMBLY-STREAM-BUF
- **Class:** happy
- **Layer:** unit
- **Content:** A developer feeds segments into `SequenceStreamBuffer` crossing the 32-bit sequence wrap (`0xFFFF_FFFC` length 6 → `0x0000_0002`), out-of-order segments held behind a hole then drained on gap fill, retransmissions, pre-consume rebase (preserving packet attribution and incrementing rebase count), post-consume earlier segment (dropped without rebase), contributing packet-ID queries, 64-bit `BufferedLength`, copy, consume, and clear. Catches 32-bit wrap bugs, lost attribution on rebase, or post-consume rebase corruption.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-STREAM-GUARDS

- **Proves:** REQ-REASSEMBLY-STREAM-BUF
- **Class:** error
- **Layer:** unit
- **Content:** On a `SequenceStreamBuffer` with `4` contiguous bytes, empty append is a no-op, empty copy returns `0`, `Consume(0)` is a no-op, `Consume(-1)` and `Consume(5)` throw `ArgumentOutOfRangeException`, and invalid `StreamReassemblyConfig` budgets throw on validation. Catches out-of-bounds consume or invalid zero stream configs.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-SBUF-AT

- **Proves:** REQ-REASSEMBLY-LIMIT-STREAM-BUF
- **Class:** boundary
- **Layer:** unit
- **Content:** With `reassembly.maxStreamBufferSize` configured to `4,096` bytes, appending a 2,048-byte contiguous segment and a 2,048-byte held segment succeeds with `BufferedLength == 4,096` and `StreamAppendRefusal.None`. Catches off-by-one refusal at the exact stream buffer ceiling.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-SBUF-ABOVE

- **Proves:** REQ-REASSEMBLY-LIMIT-STREAM-BUF
- **Class:** error
- **Layer:** unit
- **Content:** With `reassembly.maxStreamBufferSize` configured to `4,096` bytes, a 4,097-byte first segment and a 1-byte append/rebase past `4,096` return `false` with `StreamAppendRefusal.BufferSize` leaving `BufferedLength` and cursor unchanged. Catches silent truncation or cursor corruption on buffer overflow.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-SBUF-RANGE

- **Proves:** REQ-REASSEMBLY-LIMIT-STREAM-BUF
- **Class:** error
- **Layer:** unit
- **Content:** Attempting to configure `reassembly.maxStreamBufferSize` to `2 KiB` or `2 GiB` is refused naming the allowed range `4 KiB` to `1 GiB`. Catches accepting stream buffer limits outside `4 KiB..1 GiB`.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-SBUF-OFF

- **Proves:** REQ-REASSEMBLY-LIMIT-STREAM-BUF
- **Class:** boundary
- **Layer:** unit
- **Content:** With `reassembly.maxStreamBufferSize` set to `off` overlaid via `WithLimits`, a `SequenceStreamBuffer` accepts payloads exceeding the `1 MiB` default with no refusal. Catches treating `off` as zero or retaining the default 1 MiB cap.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-SBUF-DEFAULT

- **Proves:** REQ-REASSEMBLY-LIMIT-STREAM-BUF
- **Class:** happy
- **Layer:** unit
- **Content:** A default `StreamReassemblyConfig` with no custom setting resolves a `1,048,576`-byte (`1 MiB`) stream buffer ceiling. Catches mismatched default stream buffer ceiling.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-SPDU-AT

- **Proves:** REQ-REASSEMBLY-LIMIT-STREAM-PDU
- **Class:** boundary
- **Layer:** unit
- **Content:** With `reassembly.maxStreamPduSize` configured to `4,096` bytes (and buffer ceiling `>= 4,096`), `WithLimits` resolves `MaxPduSize == 4,096`, configures the attached resync heuristic with `4,096`, and a `LengthPrefixDetector` configured with that ceiling accepts a 4,096-byte PDU as complete. Catches off-by-one PDU ceiling enforcement.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-SPDU-ABOVE

- **Proves:** REQ-REASSEMBLY-LIMIT-STREAM-PDU
- **Class:** error
- **Layer:** unit
- **Content:** With an explicit global override `reassembly.maxStreamPduSize = 4,096` bytes on a protocol config specifying a `32 KiB` protocol PDU limit, `WithLimits` caps `MaxPduSize` to `4,096` with `PduLimitDefinition` naming `reassembly.maxStreamPduSize` (and a tighter buffer ceiling caps `MaxPduSize` with the buffer limit definition winning), and a 4,097-byte PDU is rejected as `Invalid`. Catches protocol policies bypassing explicit global overrides or the PDU ceiling exceeding the buffer ceiling.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-SPDU-RANGE

- **Proves:** REQ-REASSEMBLY-LIMIT-STREAM-PDU
- **Class:** error
- **Layer:** unit
- **Content:** Attempting to configure `reassembly.maxStreamPduSize` to `512 B` or `2 GiB` is refused naming the allowed range `1 KiB` to `1 GiB`. Catches accepting stream PDU limits outside `1 KiB..1 GiB`.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-SPDU-OFF

- **Proves:** REQ-REASSEMBLY-LIMIT-STREAM-PDU
- **Class:** boundary
- **Layer:** unit
- **Content:** With `reassembly.maxStreamPduSize` set to `off`, `WithLimits` resolves `MaxPduSize` to the buffer ceiling (or `WirePduMaximum` with `PduLimitedByWireFormat == true` when set). Catches treating `off` as zero or ignoring wire-format maximums.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-SPDU-DEFAULT

- **Proves:** REQ-REASSEMBLY-LIMIT-STREAM-PDU
- **Class:** happy
- **Layer:** unit
- **Content:** A default `StreamReassemblyConfig` resolves `65,536` bytes (`64 KiB`) with `PduLimitDefinition == CoreLimits.MaxStreamPduSize`; overlaying live stack limits adopts them on unassigned configs while preserving explicitly assigned ceilings; wire-format maximum acts as fallback when PDU ceiling is unassigned. Catches mismatched defaults or overwriting explicit ceilings.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-REBASE-AT

- **Proves:** REQ-REASSEMBLY-LIMIT-REBASES
- **Class:** boundary
- **Layer:** unit
- **Content:** With `MaxRebases` configured to `2`, appending an initial segment at `100` then earlier segments at `90` and `80` before consume succeeds with `RebaseCount == 2` and `StreamAppendRefusal.None`. Catches off-by-one refusal at the exact rebase ceiling.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-REBASE-ABOVE

- **Proves:** REQ-REASSEMBLY-LIMIT-REBASES
- **Class:** error
- **Layer:** unit
- **Content:** With `MaxRebases` configured to `2` and `RebaseCount == 2`, appending a third earlier segment at `70` returns `false` with `StreamAppendRefusal.RebaseLimit`, leaving `RebaseCount == 2` and buffered bytes untouched. Catches unbounded quadratic buffer-copy DoS from descending segments.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-REBASE-RANGE

- **Proves:** REQ-REASSEMBLY-LIMIT-REBASES
- **Class:** error
- **Layer:** unit
- **Content:** Attempting to configure `reassembly.maxStreamRebases` to `0` or `65,537` is refused naming the allowed range `1` to `65,536`. Catches accepting rebase limits outside `1..65,536`.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-REBASE-OFF

- **Proves:** REQ-REASSEMBLY-LIMIT-REBASES
- **Class:** boundary
- **Layer:** unit
- **Content:** With `reassembly.maxStreamRebases` set to `off` overlaid via `WithLimits`, a `SequenceStreamBuffer` accepts more than `64` descending pre-consume rebases with no refusal. Catches treating `off` as zero or retaining the default 64 cap.
- **State:** active · **Status:** ✅

### TEST-REASSEMBLY-REBASE-DEFAULT

- **Proves:** REQ-REASSEMBLY-LIMIT-REBASES
- **Class:** happy
- **Layer:** unit
- **Content:** A default `StreamReassemblyConfig` enforces a ceiling of `64` rebases. Catches mismatched default stream rebase ceiling.
- **State:** active · **Status:** ✅
