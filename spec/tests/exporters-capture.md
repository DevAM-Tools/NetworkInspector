<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Exporters (capture frame formats: PCAPNG, BLF, ASC)

### TEST-EXPORTERS-PCAPNG-BLOCKS

- **Proves:** REQ-EXPORTERS-PCAPNG-BLOCKS
- **Class:** happy
- **Layer:** integration
- **Content:** Round-trip PCAPNG exports through `PcapngSource`: verify empty 0-frame export produces a valid SHB-only PCAPNG file; verify explicit builder SHB options > 65,535 UTF-8 B throw at `Build()` while oversized inherited `capture.*` properties (> 65,535 B) omit the option with one advisory instead of failing export start; verify lazy IDBs per `(InterfaceId, LinkType)` with custom `ushort` link types, cached invalid link-type refusal, `if.*` option omission advisories, IDB `snaplen = 0` when `export.pcapngSnapLength` is `Off` vs `128 MiB` default vs bounded truncation with one advisory on first cut, resolution exponents `0..=9` (asserting `10` and bit-7 values throw `ArgumentOutOfRangeException`), pre-1970 timestamp clamp advisory, and EPB 32-bit zero padding and length ceiling.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-BLF-FORMAT

- **Proves:** REQ-EXPORTERS-BLF-FORMAT
- **Class:** happy
- **Layer:** integration
- **Content:** Round-trip BLF exports through `BlfSource`: verify empty 0-frame export produces a valid 144-byte LOGG header (`object_count = 0`, deterministic Unix epoch header in configured timezone); verify seekable header patching and forward-only non-seekable streaming; verify all `BlfCompressionLevel` variants and `export.blfMaxContainerSize` bounds (`64 KiB..=64 MiB`), `Background` vs `Synchronous` byte parity, `WithTimestampTimeZone` (UTC default and non-UTC offset), `AppText` channel names (channels `1..=255`, unencodable name/channel advisory, marked only after successful write), checked `uint.MaxValue` object count ceiling, and zero `ArrayPool` leak on failing header/flush streams.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-ASC-FORMAT

- **Proves:** REQ-EXPORTERS-ASC-FORMAT
- **Class:** happy
- **Layer:** integration
- **Content:** Round-trip ASC exports through `AscSource`: verify empty 0-frame export writes valid header (`date` at Unix epoch in configured timezone, `base hex timestamps absolute`, `no internal events logged`) + empty trigger block (`Begin Triggerblock` / `End TriggerBlock`); verify `WithTimestampTimeZone` (UTC default and non-UTC offset); verify `WithTimestampDecimals(6..=9)` exact integer rounding including carry across `.9999995` into the next second (and refusal of `5` and `10`); and verify a failing flush latches the error without counting lost buffered lines as written.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-VECTOR-BUS

- **Proves:** REQ-EXPORTERS-VECTOR-BUS
- **Class:** boundary
- **Layer:** integration
- **Content:** Feed identical frames to both `BlfExporter` and `AscExporter` and round-trip through `BlfSource` / `AscSource`: verify Ethernet (14..65,535 B BLF; 0..9,018 B incl. 802.1Q/jumbo ASC), Classic CAN (0..8 B, `len8_dlc` 9..15, RTR, 29-bit ID), CAN FD (0..64 B, BRS/ESI), CAN XL (1..2,048 B, SDT/AF/VCID), CAN error frames (`SocketCanErr` written as `CAN_ERROR` Type 2 / `ErrorFrame`, never data frames), LIN (0..8 B, `LinProtectedId`, unified `enhanced` default on checksum `0`, LIN error/sleep/wakeup frames never corrupted into data frames), and FlexRay (distinct errors for `< 7` B, `type_index != 0x01`, truncated payload). Assert invalid lengths (`CAN > 8`, `CAN FD > 64`, `LIN > 8`, `CAN XL 0 / 2049`), invalid channel properties, and BLF 8-bit channels `> 255` on Types 101/139 skip with named errors in both formats, and assert anchor is fixed from the first valid written frame with exactly one early-timestamp clamp advisory per export in both BLF and ASC.
- **State:** active · **Status:** ✅
