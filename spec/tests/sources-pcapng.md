<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Sources (PCAP and PCAPNG)

### TEST-SOURCES-PCAPNG-DETECT

- **Proves:** REQ-SOURCES-PCAPNG-DETECT
- **Class:** error
- **Layer:** unit
- **Content:** Test all 6 valid magic prefixes (PCAPNG LE/BE, Legacy PCAP LE/BE µs/ns) observing exact format, byte order, and timestamp precision. Submit 0-byte, 6-byte truncated, unknown-magic, 16-byte truncated legacy header, and corrupt first SHB inputs to both `PcapngSource` and `PcapngStreamSource`, asserting explicit `PcapException`/`FrameSkipped` errors and zero silent empty completions.
- **State:** active · **Status:** ✅

### TEST-SOURCES-PCAPNG-BLOCKS

- **Proves:** REQ-SOURCES-PCAPNG-BLOCKS
- **Class:** happy
- **Layer:** unit
- **Content:** Parse a multi-section LE+BE PCAPNG containing SHB options, IDBs with decimal (`10^9`, `10^0`, unsupported `10^20`) and binary (`2^10`, unsupported `2^64`) `if_tsresol`, positive and negative `if_tsoffset`, `SnapLength == 0`, unmapped DLT `999`, valid string `if_filter` (code `0`) vs binary BPF `if_filter` (code `1`, ignored), hostile `if_description` with `\0`/`\x1B`/`U+202E` (no unhandled `ArgumentException`), malformed IDB placeholder preserving subsequent interface indices, EPB, SPB, OPB, and NRB/ISB/Custom blocks. Assert exact UTC nanosecond timestamps, lossless DLT `999`, preserved indices, and clean sanitized `if.*`/`capture.*` properties.
- **State:** active · **Status:** ✅

### TEST-SOURCES-PCAPNG-LEGACY

- **Proves:** REQ-SOURCES-PCAPNG-LEGACY
- **Class:** happy
- **Layer:** unit
- **Content:** Read LE/BE microsecond and nanosecond Legacy PCAP captures including `SnapLength == 0`, an oversize record stepped over cleanly in `Tolerant` mode, a record exceeding `DeclaredSnapLength` (`MalformedHeader`), and a trailing truncated record (`TruncatedStream`). Assert exact timestamps, payloads, `"Default Interface"` properties, and error counts.
- **State:** active · **Status:** ✅

### TEST-SOURCES-PCAPNG-FILE

- **Proves:** REQ-SOURCES-PCAPNG-FILE
- **Class:** concurrency
- **Layer:** integration
- **Content:** Open PCAP and PCAPNG files across preloaded/mapped and `Full`/`Lazy` modes, verifying 0-byte files fail with `PcapException` before any OS mapping attempt. Assert bit-identical `NextFrame`, `FrameById`, and 64-ID batched `FramesById` under 4 concurrent reader threads while lazy scanning runs. Assert `Full`, `Lazy`, and `Stream` stop at the exact same frame in `Strict` mode on an oversize first SHB and oversize non-packet block; assert empty-span `FramesById` honors disposal and cancellation; assert disposal inside `FrameSkipped` exits without deadlock or spurious `SourceFileChanged`; assert opt-in 64 KiB `FrameSlabAllocator` reduces sequential allocations.
- **State:** active · **Status:** ✅

### TEST-SOURCES-PCAPNG-STREAM

- **Proves:** REQ-SOURCES-PCAPNG-STREAM
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** Stream multi-section PCAPNG and Legacy PCAP captures from non-seekable streams including a truncated 4 GiB block header (asserting bounded buffer allocation without pre-allocating 4 GiB), an oversize block stepped over with `CancellationToken`, an unresolved interface in Legacy PCAP `Tolerant` mode (continuing past frame 0), and a truncated oversize legacy record (reporting `TruncatedStream`). Assert exact frame parity with `PcapngSource`.
- **State:** active · **Status:** ✅

### TEST-SOURCES-PCAPNG-LIMITS

- **Proves:** REQ-SOURCES-PCAPNG-LIMITS
- **Class:** boundary
- **Layer:** unit
- **Content:** Test all 6 limits (`pcapng.maxPreloadSize`, `pcapng.maxBlockSize`, `pcap.maxRecordSize`, `pcap.maxRecordSizeWithoutSnapLength`, `pcapng.maxInterfaces`, `pcapng.maxReportedSkips`) at ceiling, ceiling + 1 (checking `CoreLimitPolicy.HitMessage` and summary-at-N+1 / scan-stop semantics), `off`, default, and out-of-range values. Lower a bound live `pcapng.maxBlockSize` after indexing a large frame and assert `FrameById` still returns the already-indexed frame while newly scanned blocks enforce the lowered limit.
- **State:** active · **Status:** ✅
