<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Test cards — Stack

Test content proving [stack](../requirements/stack.md). All cards are Contained and isolated for parallel execution.

### TEST-STACK-STANDALONE-TARGETS

- **Proves:** REQ-STACK-STANDALONE
- **Class:** happy
- **Layer:** integration
- **Content:** Inspects `NetworkInspector.Core.csproj` confirming zero third-party runtime package references beyond `NetworkInspector.Values`, `NetworkInspector.Limits`, and `NetworkInspector.Settings` (plus analyzer `NetworkInspector.Generators`), and exercises core primitives cleanly without external dependencies. Catches accidental third-party dependency drift.
- **State:** active · **Status:** ✅

### TEST-STACK-NAME-VALID

- **Proves:** REQ-STACK-NAME-GRAMMAR
- **Class:** happy
- **Layer:** unit
- **Content:** Validates `ip`, `ip.src`, `tcp.flags.syn`, and `_a.b_2` as identifier names, `"Ethernet"`, `"   "`, and `"Übung 1"` as display names, `"eth0"` and `"Loopback 1"` as interface display names, and `""`, `"TCP flags & options (100%)\nLine 2"`, and `"Übersicht\r\nDetail"` as descriptions. All return `true`. Catches overly strict character rejection on valid identifiers, Unicode display labels, or multi-line tooltip descriptions.
- **State:** active · **Status:** ✅

### TEST-STACK-NAME-REFUSED

- **Proves:** REQ-STACK-NAME-GRAMMAR
- **Class:** error
- **Layer:** unit
- **Content:** Validates `""`, `.a`, `a.`, `a..b`, `1a`, `a.1b`, `a-b`, `a b`, and Unicode letters/digits as identifier names; `""`, `"a\nb"`, `"a\tb"`, `"a\0b"`, and `"a\u0085b"` as display names; `""`, `"   "`, and `"eth0\n"` as interface display names; and `"a\0b"`, `"a\u001Bb"`, `"a\tb"`, `"a\u007Fb"`, and `"a\u0085b"` as descriptions. All return `false`. Catches leading/trailing dots, leading digits, Unicode identifiers, control characters, or blank interface names slipping through.
- **State:** active · **Status:** ✅

### TEST-STACK-NAME-NO-ALLOC

- **Proves:** REQ-STACK-NAME-GRAMMAR
- **Class:** boundary
- **Layer:** unit
- **Content:** Validates identifier, display, interface display, and long multi-line description spans in a loop confirming zero heap allocations and no artificial description length cap. Catches regex or temporary string allocation inside `NameValidation`.
- **State:** active · **Status:** ✅

### TEST-STACK-STORAGE-LAYOUT

- **Proves:** REQ-STACK-STORAGE-LAYOUT
- **Class:** happy
- **Layer:** unit
- **Content:** Inspects `CoreSettingsLayout` and `SettingScope` observing application folder `"NetworkInspector"`, fixed folder constants `"application"` and `"profiles"`, lock file `".ni-settings.lock"`, ownership manifest `".ni-settings-owned"`, and scope values `Application = 0`, `Profile = 1`, `Session = 2`. Catches silent rename of on-disk bookkeeping files or altered scope discriminants.
- **State:** active · **Status:** ✅

### TEST-STACK-LIMIT-POLICY-HIT

- **Proves:** REQ-STACK-LIMIT-POLICY
- **Class:** happy
- **Layer:** unit
- **Content:** Formats `CoreLimitPolicy.ChangeHint` and `CoreLimitPolicy.HitMessage` for `valuecache.maxRows` with event `"Recorded 1000001 rows"` and effective limit `1000000` (ungrouped). Verifies exact wording `"Recorded 1000001 rows. Limit: 1000000 (setting valuecache.maxRows). Change it with ni settings set valuecache.maxRows <value> or --set valuecache.maxRows=<value>."`. Catches wording or punctuation drift in limit hit diagnostics.
- **State:** active · **Status:** ✅

### TEST-STACK-LIMIT-POLICY-BLANK

- **Proves:** REQ-STACK-LIMIT-POLICY
- **Class:** error
- **Layer:** unit
- **Content:** Calls `CoreLimitPolicy.HitMessage` with `""`, `"   "`, `"..."`, and control characters (`"bad\nevent"`, `"bad\u2028event"`, `"bad\u2029event"`). Every invalid event description throws `ArgumentException`. Catches emitting malformed hit sentences without an event cause or injecting line separators.
- **State:** active · **Status:** ✅

### TEST-STACK-LIMIT-CATALOG-ALL

- **Proves:** REQ-STACK-LIMIT-CATALOG
- **Class:** happy
- **Layer:** unit
- **Content:** Inspects all ten declarations in `CoreLimits.All` against [core-primitives § Core limit catalog](../../docs/reference/core-primitives.md#core-limit-catalog), checks duplicate-key validation passes, verifies every declaration has a finite default inside its range, allows `off`, is not read-only, carries all seven non-empty help texts, and verifies `frames.maxInterfaces` accepts up to `536,870,908` (and refuses `536,870,909`) while `packet.maxLazyDepth` is absent. Catches missing catalog entries, duplicate keys, or mismatched hard-range ceilings.
- **State:** active · **Status:** ✅

### TEST-STACK-LIMIT-SET-LIVE

- **Proves:** REQ-STACK-LIMIT-CATALOG
- **Class:** concurrency
- **Layer:** integration
- **Content:** Reads `CoreLimitSet.Defaults` (observing all ten default ceilings), registers `CoreLimits` on a `SettingsManager`, binds a live `CoreLimitSet`, updates `valuecache.maxRows` to `5000` on one thread while reading its ceiling from concurrent reader threads verifying readers observe `5000` while `CoreLimitSet.Defaults` remains `100,000,000`; missing keys fall back to immutable defaults. Catches stale cached ceilings, missing fallback on unregistered keys, or mutation leaking into global defaults.
- **State:** active · **Status:** ✅

### TEST-STACK-LIMIT-CACHED-PAYLOAD

- **Proves:** REQ-STACK-LIMIT-CATALOG
- **Class:** boundary
- **Layer:** unit
- **Content:** Inspects `frames.maxCachedPayload` on a default stack (`4 GiB`), sets valid values `1 B`, `1024 TiB`, and `off` (observing the live registry holder update), and attempts out-of-range values `0` and `1,125,899,906,842,625 B` (refused naming `1 B` to `1024 TiB`). Catches missing range/`off`/default coverage on `frames.maxCachedPayload`.
- **State:** active · **Status:** ✅

### TEST-STACK-LINK-TYPES-TABLE

- **Proves:** REQ-STACK-LINK-TYPES
- **Class:** happy
- **Layer:** unit
- **Content:** Checks all 165 named `LinkType` values in [core-primitives § Link types](../../docs/reference/core-primitives.md#link-types) for their exact numeric value and `GetDisplayName` text. Catches mismatched `LINKTYPE_*` numbers or typos in UI labels.
- **State:** active · **Status:** ✅

### TEST-STACK-LINK-TYPES-UNKNOWN

- **Proves:** REQ-STACK-LINK-TYPES
- **Class:** boundary
- **Layer:** unit
- **Content:** Constructs unknown `LinkType` values `11`, `999`, and `65535` confirming numeric preservation and invariant decimal display names `"11"`, `"999"`, and `"65535"`. Catches throwing or mapping unknown capture link types to a sentinel.
- **State:** active · **Status:** ✅

### TEST-STACK-ENDIAN-READ-SWAP

- **Proves:** REQ-STACK-ENDIAN-READ
- **Class:** happy
- **Layer:** unit
- **Content:** Reads big-endian and little-endian 16-, 32-, and 64-bit signed and unsigned integers via `EndianReader` and conditionally byte-swaps 16-, 32-, and 64-bit signed and unsigned values with both byte-swapped and native readers, verifying exact bit patterns and zero heap allocation. Catches wrong endianness dispatch or missing signed/unsigned swap behavior.
- **State:** active · **Status:** ✅

### TEST-STACK-ENDIAN-SHORT

- **Proves:** REQ-STACK-ENDIAN-READ
- **Class:** error
- **Layer:** unit
- **Content:** Calls 16-bit read on a 1-byte span, 32-bit read on a 3-byte span, and 64-bit read on a 7-byte span for both big-endian and little-endian `EndianReader`. Every call throws `ArgumentOutOfRangeException`. Catches out-of-bounds reads on truncated capture slices.
- **State:** active · **Status:** ✅

### TEST-STACK-LZ4-ROUNDTRIP

- **Proves:** REQ-STACK-LZ4-CODEC
- **Class:** happy
- **Layer:** unit
- **Content:** Computes `Lz4Codec.MaxCompressedSize(1024)` (`1044`), compresses a 1,024-byte repetitive pattern into a caller buffer observing compressed length `< 1024`, decompresses back byte-for-byte into a 1,024-byte buffer, and confirms empty input compresses and decompresses to `0` bytes. Catches broken token, literal, or match encoding/decoding.
- **State:** active · **Status:** ✅

### TEST-STACK-LZ4-OVERLAP-RLE

- **Proves:** REQ-STACK-LZ4-CODEC
- **Class:** boundary
- **Layer:** unit
- **Content:** Decompresses crafted valid raw LZ4 blocks with overlapping back-references at `offset = 1`, `offset = 3`, and `offset = 7` across match lengths > 300 bytes, decompresses a 5-byte literals-only block, computes `MaxCompressedSize(0x7E000000)`, compresses a valid block to exact `outputLength == inputLength`, and tests 11-byte vs 12-byte compression refusal. Catches broken doubling-copy overlap logic or off-by-one boundary checks.
- **State:** active · **Status:** ✅

### TEST-STACK-LZ4-HOSTILE

- **Proves:** REQ-STACK-LZ4-CODEC
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Passes crafted hostile LZ4 blocks (`offset = 0`, offset exceeding output position, truncated literal/match continuations, truncated literals/offset, undersized output buffer, `0xFF` length-continuation overflow) and out-of-range sizes (`-1`, `0x7E000001`) to `Lz4Codec`. Every hostile input is refused cleanly without writing past the caller buffer. Catches out-of-bounds writes, integer overflows, or decompression bombs.
- **State:** active · **Status:** ✅

### TEST-STACK-LZ4-CONCURRENT

- **Proves:** REQ-STACK-LZ4-CODEC
- **Class:** concurrency
- **Layer:** unit
- **Content:** Multiple threads concurrently compress and decompress distinct 16 KiB repetitive and mixed payloads without external locking. Every round-trip matches its input byte-for-byte with zero cross-thread corruption. Catches shared mutable hash-table state between threads.
- **State:** active · **Status:** ✅

### TEST-STACK-PRNG-DETERMINISM

- **Proves:** REQ-STACK-PRNG-SEQUENCE
- **Class:** happy
- **Layer:** unit
- **Content:** Two `Xoroshiro128PlusPlus` generators seeded with `42` produce identical 64/32/16/8-bit draws and per-frame derived seeds matching Stafford Mix13 applied to `master ^ frameId`; a default-initialized generator produces the exact same draws and bulk bytes as seed `0`. Catches non-determinism, wrong bit shifts on narrow draws, or stuck `(0, 0)` default state.
- **State:** active · **Status:** ✅

### TEST-STACK-PRNG-BULK-BOUNDARY

- **Proves:** REQ-STACK-PRNG-SEQUENCE
- **Class:** boundary
- **Layer:** unit
- **Content:** Fills byte spans of lengths `0`, `1`, `7`, `8`, `31`, `32`, `33`, `63`, `64`, and `100`, verifying identical output across scalar and SIMD paths and across consecutive calls. Catches SIMD/scalar divergence, endianness bugs, or uninitialized tail bytes.
- **State:** active · **Status:** ✅

### TEST-STACK-PRNG-RANGE

- **Proves:** REQ-STACK-PRNG-SEQUENCE
- **Class:** boundary
- **Layer:** unit
- **Content:** Draws bounded ranges `[5, 5)` observing `5`, `[10, 3)` observing `10`, `[-10, 10)` observing all outputs in `[-10, 10)`, and full signed 32-bit and 64-bit bounds without arithmetic overflow. Catches overflow on full-domain range subtraction or infinite rejection loops.
- **State:** active · **Status:** ✅

### TEST-STACK-IDS-FAMILY

- **Proves:** REQ-STACK-STRONG-IDS
- **Class:** happy
- **Layer:** unit
- **Content:** Exercises all eleven strong identifier spaces in [core-types § Strong identifier spaces](../../docs/reference/core-types.md#strong-identifier-spaces), verifying `IsValid`, `Invalid` distinct from `0`, out-of-range negative rejection, equality, total ordering (`0 < 42`), equal hashes for equal values, and invariant decimal text `"42"`. Catches broken ordering/hashing, missing negative guards, or zero-confused-with-invalid bugs.
- **State:** active · **Status:** ✅

### TEST-STACK-METADATA-IMMUTABLE

- **Proves:** REQ-STACK-METADATA-INFOS
- **Class:** happy
- **Layer:** unit
- **Content:** Creates a `FrameInterfaceInfo` with display name `"eth0"`, link type Ethernet, and a property dictionary, then mutates the caller's dictionary confirming the descriptor remains unchanged; verifies a `FieldAliasGroupInfo` with heterogeneous member fields preserves exact registration order. Catches aliasing mutable caller maps or reordering alias members.
- **State:** active · **Status:** ✅

### TEST-STACK-INTERFACE-BAD-NAME

- **Proves:** REQ-STACK-METADATA-INFOS
- **Class:** error
- **Layer:** unit
- **Content:** Attempts to construct `FrameInterfaceInfo` with display names `""`, `"   "`, and `"eth0\n"` and invalid control-character descriptions (`"bad\0desc"`). Every attempt throws. Catches untrusted capture interface names or descriptions bypassing validation.
- **State:** active · **Status:** ✅

### TEST-STACK-SOURCE-STOP-FLOW

- **Proves:** REQ-STACK-SOURCE-STOP
- **Class:** happy
- **Layer:** unit
- **Content:** Exercises `FrameSourceInfo` fallback display name (`"7"` when source is `null`), duplicate stop-callback refusal, retry when callback returns `false`, clearing on `true`, and `ClearStopCallback` without invocation. Catches dropping callbacks on refused stop or allowing silent overwrite.
- **State:** active · **Status:** ✅

### TEST-STACK-SOURCE-STOP-RACE

- **Proves:** REQ-STACK-SOURCE-STOP
- **Class:** concurrency
- **Layer:** unit
- **Content:** While stop callback A is executing on thread 1, thread 2 clears and registers replacement callback B; callback A then returns `true`. The source descriptor remains stoppable and a subsequent `Stop()` invokes callback B. Catches unconditional clear clobbering a concurrently installed replacement callback.
- **State:** active · **Status:** ✅

### TEST-STACK-REG-ERRORS-KINDS

- **Proves:** REQ-STACK-REG-ERRORS
- **Class:** happy
- **Layer:** unit
- **Content:** Constructs `DuplicateNameRegistrationException` (unspecified and each of `Protocol`, `Field`, `FieldAliasGroup`), `InvalidNameRegistrationException`, `InvalidUiNameRegistrationException`, and `NotFoundRegistrationException`, verifying exact properties and formatted messages. Catches collapsed error kinds or wrong conflicting holder nouns.
- **State:** active · **Status:** ✅

### TEST-STACK-PARSE-ERRORS-ALL

- **Proves:** REQ-STACK-PARSE-ERRORS
- **Class:** happy
- **Layer:** unit
- **Content:** Constructs all seven `ParseErrorKind` values (including expected/actual byte counts and field type mismatch), verifies an empty message formats as the kind name, and measures zero heap allocations across repeated successful `ParseResult` values. Catches missing error kinds, empty text output, or per-call allocation on the success path.
- **State:** active · **Status:** ✅

### TEST-STACK-PARSE-ERRORS-THREAD

- **Proves:** REQ-STACK-PARSE-ERRORS
- **Class:** concurrency
- **Layer:** unit
- **Content:** Thread 1 produces a failed `ParseResult<int>` with `InvalidData("ip", "bad ihl")` and hands it to thread 2 while thread 1 immediately produces a different parse error `Custom("tcp", "bad flag")`. Thread 2 still reads `InvalidData("ip", "bad ihl")` intact. Catches inline error loss or thread-local interference across threads.
- **State:** active · **Status:** ✅

### TEST-STACK-BUILD-DIAGNOSTICS

- **Proves:** REQ-STACK-BUILD-DIAGNOSTICS
- **Class:** happy
- **Layer:** unit
- **Content:** Constructs `BuildCallbackWarning` (`MissingFrameProtocol`, `Field`), `BuildSettingWarning`, and `BuildStartupError`, verifying exact severities and formatted messages matching [core-types § Build diagnostics](../../docs/reference/core-types.md#build-diagnostics). Catches wrong severity classification or missing protocol/key details.
- **State:** active · **Status:** ✅

### TEST-STACK-MODES-VOCAB

- **Proves:** REQ-STACK-MODES-ERRORS
- **Class:** happy
- **Layer:** unit
- **Content:** Verifies all enumerated members of `FieldTreeMode`, `ScanMode`, `ErrorToleranceMode`, `BufferBindFailure`, `ParseFailure`, `FrameReadErrorKind`, and `ExportErrorKind`, and constructs `FrameReadErrorEventArgs` and `ExportErrorEventArgs` with both `null` and 64-bit offsets (`5_000_000_000L`). Catches missing error kinds, wrong defaults, or 32-bit truncation of error indices.
- **State:** active · **Status:** ✅

### TEST-STACK-EXPORT-NAME-VALID

- **Proves:** REQ-STACK-EXPORT-TARGET
- **Class:** happy
- **Layer:** unit
- **Content:** Inspects `ExportEntryName.Main` and validates `"packets.parquet"`, `"fields/field_12.parquet"`, `"a-b_c.0"`, device-prefix non-device names (`"nulx.parquet"`, `"com10.parquet"`), and a 255-character segment via `ExportEntryName.TryParse`, and opens two concurrent entries against an in-memory `IExportTarget`. Catches valid relative entry names rejected or target blocking concurrent open entries.
- **State:** active · **Status:** ✅

### TEST-STACK-EXPORT-NAME-HOSTILE

- **Proves:** REQ-STACK-EXPORT-TARGET
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Attempts to parse `""`, `"/a"`, `"a/"`, `"a//b"`, `"."`, `".."`, `"a/../b"`, `".hidden"`, `"a."`, `"a\\b"`, `"C:foo"`, `"Packets.parquet"`, `"a b"`, `"con"`, `"nul.parquet"`, `"com0.txt"`, `"lpt9.bin"`, and a 256-character segment via `ExportEntryName.TryParse`. Every input is refused with a descriptive one-sentence problem naming the broken rule. Catches path traversal, case-insensitive collision, or Windows device-name escapes.
- **State:** active · **Status:** ✅

### TEST-STACK-SOURCE-RANGE-CANCEL

- **Proves:** REQ-STACK-SOURCE-CONTRACTS
- **Class:** boundary
- **Layer:** unit
- **Content:** Exercises default `IRandomAccessFrameSource.GetFramesById` across gaps, pre-populated destination buffers (verifying stale slots are overwritten with invalid frames), empty buffers, pre-cancelled tokens, mid-batch cancellation within 64 IDs, and ranges near `int.MaxValue` without overflow. Catches stale buffer slots, overflow on ID addition, or ignoring cancellation in range reads.
- **State:** active · **Status:** ✅

### TEST-STACK-LISTENER-EXPORTER

- **Proves:** REQ-STACK-LISTENER-EXPORTER
- **Class:** happy
- **Layer:** unit
- **Content:** Exercises `IFrameListener`/`IPacketListener` unsubscribing on `false` with idempotent `OnFinish`, `IParseDemandSource`, and `IErrorTolerantExporter`/`IExportByteProgress` tolerant vs strict error handling (`Strict` notifies `ItemSkipped` once for the triggering error and aborts immediately) and monotonic in-memory byte progress. Catches non-idempotent finish, silent strict failures, or non-monotonic byte progress.
- **State:** active · **Status:** ✅

### TEST-STACK-AGENT-CALLS

- **Proves:** REQ-STACK-AGENT-GUIDE
- **Class:** happy
- **Layer:** integration
- **Content:** Executes all three worked C# API calls documented in [`docs/agents/core.md`](../../docs/agents/core.md) (field tree lookup, columnar value cache, and tree-free field observer in `CoreApiSampleTests`) and verifies each call produces its exact expected output. Catches stale API examples or drifted agent-guide signatures.
- **State:** active · **Status:** ✅

### TEST-STACK-SETTINGS-LAYOUT

- **Proves:** REQ-STACK-SETTINGS-LAYOUT
- **Content:** Retired: replaced by `TEST-STACK-STORAGE-LAYOUT` when `REQ-STACK-SETTINGS-LAYOUT` was replaced by `REQ-STACK-STORAGE-LAYOUT`.
- **State:** retired · **Status:** ⬜
