<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Sources (Vector BLF)

### TEST-SOURCES-BLF-HEADER

- **Proves:** REQ-SOURCES-BLF-HEADER
- **Class:** error
- **Layer:** unit
- **Content:** Parse valid V1, V2, and V3 BLF files including leap-year `BlfDate`, `1970-01-01` under `UTC+2` (non-negative `0` floor), year `2300` saturation to `long.MaxValue`, `10 µs` and `1 ns` timestamp flags, and 0–3 alignment zero bytes. Reject bad-magic/truncated `LOGG` with `BlfException`; reject crafted `LOBJ` with `HeaderSize = 16` (< `32`) or `ObjectLength = 0` without exposing header bytes as payload; verify non-zero inter-object garbage reports `CorruptedBlock`.
- **State:** active · **Status:** ✅

### TEST-SOURCES-BLF-CONTAINERS

- **Proves:** REQ-SOURCES-BLF-CONTAINERS
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Decode uncompressed (`0`), raw LZ4 (`1`), and RFC 1950 zlib (`2`) `LOG_CONTAINER`s, rejecting unknown compression method `99` as `UnsupportedCompression` and rejecting a 1-byte forged container claiming `128 MiB` *before* allocating a `128 MiB` LOH buffer. Verify a spanning object split across Container 1 → empty 0-byte Container 2 → Container 3 and a 3-container spanning object with trimmed leading alignment zeros read identically in `BlfSource` and `BlfStreamSource`. Verify non-zero corrupt tail reports `CorruptedBlock`.
- **State:** active · **Status:** ✅

### TEST-SOURCES-BLF-APPTEXT

- **Proves:** REQ-SOURCES-BLF-APPTEXT
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Parse `APP_TEXT` channel entries with trailing multiple NUL bytes (`Path;BodyCAN;\0\0`), an over-length name exceeding `blf.maxChannelNameLength` (emitting limit-hit skip and falling back to `"CAN 1"`), a name containing bidi `U+202E` or `Cc` control (falling back safely), and a corrupt `APP_TEXT` header in `Strict` mode (ignored without aborting). Assert exact `blf.channel`, `blf.object_type`, `blf.bus_type`, and `blf.hw_channel` properties.
- **State:** active · **Status:** ✅

### TEST-SOURCES-BLF-BUSES

- **Proves:** REQ-SOURCES-BLF-BUSES
- **Class:** happy
- **Layer:** unit
- **Content:** Decode every supported BLF bus object type through both `BlfSource` and `BlfStreamSource`: Classic CAN (`1`, `86`, `2`, `3`, `73`, including DLC `15` `len8_dlc` and RTR), CAN FD (`100`, `101`, `104`, including `EDL == 0` classic fallback), CAN XL (`139`, including `XLF`, nested FD, and nested classic RTR preserving DLC), LIN (`11`, `57`, `12`, `14`, `15`, `58`, `60`, `61`, `20`, `21`, `62` with `LinProtectedId`), FlexRay (`29`, `41`, `50`, `66` with `FlexRayLinkTypeFrame`), and Ethernet (`71` with VLAN, `102`, `120`–`123`). Include short/oversize invalid payloads and assert identical contiguous `FrameId` sequences and exact wire bytes across both sources.
- **State:** active · **Status:** ✅

### TEST-SOURCES-BLF-FILE

- **Proves:** REQ-SOURCES-BLF-FILE
- **Class:** concurrency
- **Layer:** integration
- **Content:** Open multi-container BLF captures in `Full`/`Lazy` and preloaded/mapped modes. Verify `< 0.8` B/frame index footprint on regular CAN, verify 4 concurrent `FrameById`/`FramesById` readers share one in-flight decompression per container within `blf.maxParallelDecompressions`, verify spanning reads with `ContainerCacheSize = 0` do not double-inflate Container 1, verify per-thread container memo never pins containers larger than budget or past `Dispose()`, and verify `Full == Lazy == Stream` strict-mode parity and safe disposal from `FrameSkipped`.
- **State:** active · **Status:** ✅

### TEST-SOURCES-BLF-STREAM

- **Proves:** REQ-SOURCES-BLF-STREAM
- **Class:** error
- **Layer:** integration
- **Content:** Stream multi-container, spanning, and malformed BLF captures from non-seekable streams including 16-byte corrupt containers/frame objects (asserting error reports rather than silent drops) and a `FrameSkipped` callback that calls `Dispose()` in `Tolerant` mode (asserting clean exit with zero unhandled exceptions and freed read buffer).
- **State:** active · **Status:** ✅

### TEST-SOURCES-BLF-LIMITS

- **Proves:** REQ-SOURCES-BLF-LIMITS
- **Class:** boundary
- **Layer:** unit
- **Content:** Exercise all 6 BLF limits (`blf.maxPreloadSize`, `blf.maxContainerSize`, `blf.containerCacheSize`, `blf.maxParallelDecompressions`, `blf.maxChannelNameLength`, `blf.maxReportedSkips`) at ceiling, ceiling + 1 (checking `CoreLimitPolicy.HitMessage`), `off`, default, and out-of-range configuration across both `BlfSource` and `BlfStreamSource`.
- **State:** active · **Status:** ✅
