<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Sources (Vector ASC)

### TEST-SOURCES-ASC-HEADER

- **Proves:** REQ-SOURCES-ASC-HEADER
- **Class:** boundary
- **Layer:** unit
- **Content:** Parse ASC captures starting with UTF-8 BOM (`EF BB BF`), tab-delimited `base dec\ttimestamps relative`, English 12h AM/PM and 24h dates, German `"Mär"`/`"Mrz"`/`"Die"`/`"Don"` dates in both UTF-8 and Latin-1, offset-less ISO dates with and without fractional seconds (asserting date hyphens in `YYYY-MM-DD` are not misclassified as timezone offsets so caller `TimeZoneInfo` is applied), explicit-offset ISO dates (`Z`/`±HH:MM` after time `:`, asserting identical UTC nanoseconds regardless of host `TimeZoneInfo.Local`), `// <time> previous log file:` seeds, `Begin Triggerblock [date]`, and a header-only file (`MalformedHeader`, `ErrorCount == 1`, `SkippedFrameCount == 0`).
- **State:** active · **Status:** ✅

### TEST-SOURCES-ASC-TIME

- **Proves:** REQ-SOURCES-ASC-TIME
- **Class:** error
- **Layer:** unit
- **Content:** Test positive, negative fractional (`-0.250` borrow), 10th-digit half-up rounding, relative accumulation across non-frame stats lines, relative overflow (`long.MaxValue` seconds + `1.0` -> `UnusableClock` in both `AscSource` and `AscStreamSource`, never emitting a bogus `StartUnixNanos + 0` frame), and 10,000 hostile `1.2.3` unparseable timestamp lines asserting zero unbounded clock-override memory growth.
- **State:** active · **Status:** ✅

### TEST-SOURCES-ASC-BUSES

- **Proves:** REQ-SOURCES-ASC-BUSES
- **Class:** happy
- **Layer:** unit
- **Content:** Parse valid and malformed lines (including tab-delimited lines) across all 7 ASC bus families: Classic CAN (standard, extended, RTR, symbolic `ID =`, DLC 15, rejecting ID `> 0x7FF` / `> 0x1FFFFFFF`), CAN Error/Overload, CAN FD (new + v8.0 + `ErrorFrame`, rejecting short/corrupt byte tokens), CAN XL (`XLFF`/`CBFF`/`CEFF`/`FBFF`/`FEFF`), LIN (`Li`/`L2..L255`, rejecting `L1` and trailing garbage like `3Cxyz`, token-boundary `CSM`/`checksum`), FlexRay (V9, `RMSG`, and 3-char `PDU` pre-registration and exact payload byte assertions), and multi-line Ethernet/AFDX (including `1,522` B 802.1Q VLAN and `9,018` B jumbo frames, skipping `ETH STAT`/`ETH RxEr`/`AFDX BUS`). Assert exact wire bytes and `asc.channel`/`asc.bus_type` properties.
- **State:** active · **Status:** ✅

### TEST-SOURCES-ASC-FILE

- **Proves:** REQ-SOURCES-ASC-FILE
- **Class:** concurrency
- **Layer:** integration
- **Content:** Open preloaded and disk-backed ASC files including captures whose final line or multi-line Ethernet packet has no trailing `\n` and exact byte lengths `64` and `128` (asserting successful read without false file-changed error). Run 4 concurrent `FrameById`/`FramesById` readers alongside sequential reading, assert `< 1.8` B/frame index footprint, assert `RecordBeyondWindow` tags the exact offending frame index, and verify `CaptureFileGuard` change detection on Unix.
- **State:** active · **Status:** ✅

### TEST-SOURCES-ASC-STREAM

- **Proves:** REQ-SOURCES-ASC-STREAM
- **Class:** happy
- **Layer:** integration
- **Content:** Stream ASC captures from non-seekable streams including headerless first data lines, custom `options.UiName`, multi-line Ethernet resumed after `OperationCanceledException`, and malformed lines interleaved with valid frames, asserting exact frame parity with `AscSource` and strictly dense `0, 1, 2, ...` `FrameId`s.
- **State:** active · **Status:** ✅

### TEST-SOURCES-ASC-LIMITS

- **Proves:** REQ-SOURCES-ASC-LIMITS
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Exercise `asc.maxPreloadSize`, `asc.maxLineLength`, `asc.maxEthernetRecordSize`, and `asc.maxReportedSkips` at ceiling, ceiling + 1 (including a multi-megabyte newline-free stream, an oversized multi-line Ethernet stream, and a malformed-line flood asserting `N + 1` summary cap with accurate total `SkippedFrameCount` and bounded memory), `off`, default, and out-of-range values across both `AscSource` and `AscStreamSource`.
- **State:** active · **Status:** ✅
