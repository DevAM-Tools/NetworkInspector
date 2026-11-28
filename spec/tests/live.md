# Live Capture tests

### TEST-LIVE-PACKAGE

- **Proves:** REQ-LIVE-PACKAGE, REQ-LIVE-NO-EGRESS
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Inspect `typeof(LiveSource).Assembly.GetReferencedAssemblies()` and confirm every `NetworkInspector.*` reference is in `{NetworkInspector.Core, NetworkInspector.Limits, NetworkInspector.Values}` and zero third-party packages or `System.Net.Http` are referenced. Reflect over `LibPcapNative` methods to confirm no `pcap_sendpacket` or `pcap_inject` entry points exist, and run `BaseAssemblyReferencesTests` to confirm `NetworkInspector.Sources.Live` is listed as a domain package not referenced by any base assembly. Catches accidental NuGet dependencies, layer violations, or packet-injection imports.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-AVAILABILITY

- **Proves:** REQ-LIVE-AVAILABILITY
- **Class:** absence
- **Layer:** unit
- **Content:** Configure a fake `IPcapNative` in three failure modes: native library missing (`IsAvailable == false`), `findalldevs` failing, and `activate` returning `PCAP_ERROR_PERM_DENIED` (`-8`) or `PCAP_ERROR_PROMISC_PERM_DENIED` (`-11`). Verify `LiveSource.IsAvailable(out string? reason)`, `LiveSource.TryListInterfaces`, and `LiveSource.TryOpen` return `false` without throwing, set `LiveCaptureErrorCode.DriverNotInstalled` or `PermissionDenied`, and include the OS remediation hint (`Npcap`, `cap_net_raw`, or `/dev/bpf*`). Catches unhandled `DllNotFoundException` or opaque error codes.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-SAFE-LOAD

- **Proves:** REQ-LIVE-SAFE-LOAD
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Create a temporary folder via `TestRunTemp.CreateFolder` containing a dummy `wpcap.dll` and invoke `LibPcapLoader` Windows path resolution with a simulated system folder (`System32` and `System32\Npcap`) versus the temporary working folder. Verify candidate paths include only `<System32>\Npcap\wpcap.dll` and `DllImportSearchPath.System32`, and that the file in the working directory is never probed or loaded. Catches Windows DLL planting through the current working directory.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-DISCOVER

- **Proves:** REQ-LIVE-DISCOVER
- **Class:** collection
- **Layer:** unit
- **Content:** Call `LiveSource.TryListInterfaces` with fake native adapter sets of size 0, 1 (loopback), and 2 (`\Device\NPF_{4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F}` correlated with OS `NetworkInterface` friendly name `"Wi-Fi\r\nAdapter"`, MAC `00:11:22:33:44:55`, IPv4 `192.168.1.10`, IPv6 `fe80::1`, plus Linux `eth0` without OS match). Verify size 0 returns `true` with an empty list, the Windows adapter exposes `Selector == "4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F"` (no braces), sanitized single-line `UiName == "Wi-Fi  Adapter"`, MAC, both IPs, `IsUp`, and `IsLoopback`, and `eth0` falls back to `UiName == "eth0"` and `Selector == "eth0"`. Catches failure on empty adapter lists, `{}` metacharacters in selectors, or control-character leakage.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-RESOLVE

- **Proves:** REQ-LIVE-RESOLVE
- **Class:** boundary
- **Layer:** unit
- **Content:** Against an adapter table containing `\Device\NPF_{4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F}` (`UiName: "Wi-Fi"`), `\Device\NPF_{11111111-2222-3333-4444-555555555555}` (`UiName: "VLAN"`), and `\Device\NPF_{AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE}` (`UiName: "VLAN"`), resolve by exact `DeviceName`, bare GUID in lower and upper case, `{GUID}` with braces, `"Wi-Fi"`, and `"wi-fi"`. Verify each opens the expected device, `"missing"` returns `InterfaceNotFound`, `""` / `"   "` returns `InvalidOption`, and `"VLAN"` returns `AmbiguousInterface` naming both candidate selectors. Catches silent first-match selection on duplicate friendly names or case-sensitivity bugs.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-CAPTURE

- **Proves:** REQ-LIVE-CAPTURE
- **Class:** happy
- **Layer:** integration
- **Content:** Open `LiveSource` over deterministic fake captures with `DLT_EN10MB` (`1 → LinkType.Ethernet`), BSD/Linux `DLT_RAW` (`12` and `14 → LinkType.Raw` `101`), `DLT_LINUX_SLL2` (`276`), `DLT_CAN_SOCKETCAN` (`227`), and an unmapped custom DLT (`200` passed through as `(LinkType)200`), plus an adapter whose raw name is control characters (`"\u0007"` → fallback `UiName` `"Interface 0"`). Verify `EstimatedFrameCount` is `null` when `MaxFrames == 0` and `3` when `MaxFrames == 3`, `Start` registers one `FrameInterfaceInfo` with `if.snap_length`, `if.raw_link_type`, `if.os`, and `if.filter`, `NextFrame` yields dense `FrameId`s `0, 1, 2` with exact payload bytes and timestamps, `Packet.TryParse` dissects the Ethernet/IPv4/UDP packet, and `PcapngExporter` → `PcapngSource` round-trips the interface metadata. Catches wrong `DLT_RAW` mapping, crash on control-char adapter names, or broken PCAPNG metadata round-trip.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-HEADER-ABI

- **Proves:** REQ-LIVE-HEADER-ABI
- **Class:** boundary
- **Layer:** unit
- **Content:** Feed `PcapPacketHeaderDecoder` raw native memory buffers for Windows LLP64 (16 bytes: 32-bit `tv_sec`, 32-bit `tv_usec`, `caplen`, `len`), Linux LP64 (24 bytes: 64-bit `tv_sec` above `int.MaxValue`, 64-bit `tv_usec`), and macOS Darwin LP64 (24 bytes: 64-bit `tv_sec`, 32-bit `tv_usec` at offset 8, `0xDEADBEEF` garbage padding at offset 12, `caplen` at offset 16, `len` at offset 20) in both microsecond (`1_700_000_000 s + 123_456 us`) and nanosecond (`1_700_000_000 s + 999_999_999 ns`) precision. Assert exact `Timestamp` nanosecond output and lengths, and verify negative `tv_sec`, `tv_usec >= 1_000_000` in microsecond mode, `tv_usec >= 1_000_000_000` in nanosecond mode, and overflow past `long.MaxValue` nanoseconds return `false` instead of wrapping. Catches macOS 4-byte padding corruption and 64-bit timestamp overflow.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-FILTER

- **Proves:** REQ-LIVE-FILTER
- **Class:** error
- **Layer:** unit
- **Content:** Open `LiveSource` with `CaptureFilter = null` (no `compile` call), with valid `CaptureFilter = "udp and port 53"` (verifying `compile`, `setfilter`, and `freecode` run in order and `if.filter` equals `"udp and port 53"`), and with invalid `CaptureFilter = "not a bpf syntax"` where fake `compile` fails with `"syntax error"`. Verify the invalid filter returns `false` with `LiveCaptureErrorCode.InvalidFilter` containing `"syntax error"` and closes the `pcap_t` handle immediately. Catches native `bpf_program` or `pcap_t` leaks on filter compilation failure.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-OVERLOAD

- **Proves:** REQ-LIVE-OVERLOAD
- **Class:** boundary
- **Layer:** unit
- **Content:** Drive `LiveSource` through a sequence of packets while fake `pcap_stats` reports cumulative 32-bit `ps_drop` values `0 → 250 → 4_294_967_290 → 15` (32-bit unsigned wrap-around) and `ps_ifdrop` values `0 → 7`. Verify `KernelDroppedFrameCount` advances monotonically to `4_294_967_311` (`0x1_0000_000F`), `InterfaceDroppedFrameCount` reaches `7`, and `LiveSource` holds no queued unread frames in memory. Catches 32-bit `pcap_stat` counter wrap-around regression or hidden user-space queueing.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-SLAB-PERF

- **Proves:** REQ-LIVE-SLAB-PERF
- **Class:** boundary
- **Layer:** unit
- **Content:** Warm up `LiveSource` (`FrameSlabSize = 65_536`) and run five measurement rounds of 200 sequential 64-byte frames (`12,800` bytes per round, fitting inside one pre-warmed 64 KiB slab), recording `GC.GetAllocatedBytesForCurrentThread()` per round and asserting that the minimum round allocates `0` bytes. Also read a 20,000-byte frame (`> 65_536 / 4`) to verify it receives its own array without replacing the active slab for subsequent 64-byte frames, and verify `FrameSlabSize = 0` allocates distinct backing arrays per frame. Catches per-frame `byte[]`, closure, or boxing allocations on the `NextFrame` hot path.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-TOLERANCE

- **Proves:** REQ-LIVE-TOLERANCE
- **Class:** error
- **Layer:** unit
- **Content:** Configure a fake capture yielding (1) a valid frame, (2) a frame whose `caplen` exceeds `SnapLength`, (3) a valid frame, and (4) `PCAP_ERROR` (`-1`, adapter disconnected). In `ErrorToleranceMode.Tolerant`, verify frame 1 and frame 3 are returned, frame 2 raises `FrameSkipped` (`MalformedHeader` with the `live.snapLength` hit sentence) and increments `SkippedFrameCount` to `1`, and step 4 raises `FrameSkipped` (`Other`) and returns `null` (and stays `null` on repeat calls). In `ErrorToleranceMode.Strict`, verify frame 1 is returned and frame 2 raises `FrameSkipped` once and returns `null` without reading frame 3. Catches silent truncation of oversized packets, infinite error loops on unplugged USB NICs, or broken `Strict` mode.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-STOP

- **Proves:** REQ-LIVE-STOP
- **Class:** concurrency
- **Layer:** unit
- **Content:** Verify six stop/lifecycle scenarios: (1) `MaxFrames = 2` returns two frames then `null`; (2) `MaxDuration = 20 ms` on a silent link (fake `next_ex` returning `0` timeout) returns `null` once elapsed; (3) cancelling `CancellationToken` while `next_ex` blocks triggers `breakloop` and throws `OperationCanceledException`; (4) calling `Stop()` from another thread triggers `breakloop` and makes `NextFrame` return `null`; (5) calling `Dispose()` right after `TryOpen` (before `Start()`) and calling `Dispose()` twice closes the native handle exactly once; (6) a concurrent race with threads calling `NextFrame`, `Stop()`, `Dispose()`, and reading drop counters records via fake atomic flags that `pcap_close` never runs while `next_ex` or `stats` is active. Catches native use-after-free, hang on idle links, or handle leak on pre-start disposal.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-LIMITS

- **Proves:** REQ-LIVE-LIMITS
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Verify `LimitCatalog.Check(LiveLimits.All)` returns empty and all four definitions (`live.snapLength`, `live.kernelBufferSize`, `live.maxFilterLength`, `live.maxInterfaces`) have `AllowOff == true` and non-empty seven `LimitTexts`. For each of the four limits, test: unset default applies; value at maximum (or configured ceiling) succeeds; value one above ceiling (`caplen = ceiling + 1`, `KernelBufferSize` above range, `CaptureFilter` of `maxFilterLength + 1` UTF-8 bytes, and `maxInterfaces + 1` native adapters) fails with `CoreLimitPolicy.HitMessage` naming the key, measured value, effective limit, and `ni settings set` / `--set` hint (refusing excess interfaces rather than truncating); out-of-range `LiveSourceOptions` property throws `ArgumentOutOfRangeException`; and `LimitValue.Off` disables the policy check (`live.maxInterfaces = off` lists > 4,096 simulated adapters). Catches missing limit texts, silent truncation, or unguarded options.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-PLUGIN-CLI

- **Proves:** REQ-LIVE-PLUGIN-CLI
- **Class:** happy
- **Layer:** integration
- **Content:** Load `NetworkInspectorBuiltIns.Types` and verify `NetworkInspector.LiveSource` is `Loaded`, contributes source `Live` and the four `live.*` profile settings, `ni settings describe --limits` lists all four `live.*` keys, and `SourceConfig.Parse("live:interface=eth0,count=3,promiscuous=false", registry)` creates a `LiveSource` directly (zero wrapper types). Verify `live:` without `interface` and `Live` with a file path fail with `PluginErrorCode.InvalidOption` (CLI exit `1`, message naming `ni interfaces list` when `interface` is empty), unavailable runtime exits `2`, and running `ni convert` and `ni export` against an injected fake `IPcapNative` with `live:interface=eth0,count=3` exits `0` and writes a valid 3-frame PCAPNG and 3-packet JSON file. Catches missing limit registration, wrong CLI exit code, or deleted output on bounded live capture.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-INTERFACES-CLI

- **Proves:** REQ-LIVE-INTERFACES-CLI
- **Class:** happy
- **Layer:** integration
- **Content:** Run `ni interfaces list` and `ni interfaces list --json` in `CliSandbox` with injected fake `IPcapNative` covering 0 interfaces, 2 interfaces (including Windows `\Device\NPF_{GUID}` and an adapter description containing `\r\n\u001b[31m`), unavailable driver, and unknown flag `--bogus`. Verify 0 and 2 interfaces exit `0`, text lines replace control characters so every adapter stays on one line and prints the brace-free `Selector`, `--json` outputs deterministic camelCase fields (`available`, `unavailableReason`, `interfaces` with `selector`, `deviceName`, `uiName`, `description`, `macAddress`, `addresses`, `isLoopback`, `isUp`), unavailable driver writes to stderr and exits `2`, and `--bogus` exits `1`. Catches broken JSON schema, multi-line terminal injection, or wrong exit codes.
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-HOST-LOOPBACK

- **Proves:** REQ-LIVE-HOST-VERIFY, REQ-LIVE-NO-EGRESS
- **Class:** happy
- **Layer:** integration
- **Content:** Host effect: Global (opens a real OS `Npcap`/`libpcap` capture handle on the local loopback adapter; opt-in `[Explicit]`, `[Property("Gate", "release")]` class `LiveLoopbackGateTests`, started by name via `dotnet test --project NetworkInspector.Sources.Live.Tests/NetworkInspector.Sources.Live.Tests.csproj -c Release --treenode-filter "/*/*/LiveLoopbackGateTests/*"` on Windows x64 or WSL 2 Linux x64). Bind a local `UdpClient` to `127.0.0.1:0` to obtain an ephemeral port, open `LiveSource` on the discovered loopback interface (`IsLoopback == true`) with `Promiscuous = false`, `ImmediateMode = true`, `CaptureFilter = "udp and dst port <port>"`, and `MaxDuration = 5 s`, transmit 3 UDP datagrams containing an ASCII marker to `127.0.0.1:<port>`, read 3 frames via `NextFrame`, parse them with `Stack`, and assert the UDP payload matches byte-for-byte. Confirm the default `dotnet test` run skips `LiveLoopbackGateTests`. Catches real ABI/driver mismatches on Windows `Npcap` and Linux `libpcap`.
- **Out:** macOS and ARM64 live-driver execution on this machine (covered by 3-OS binary ABI unit tests in `TEST-LIVE-HEADER-ABI` and `DltMap` unit tests; verified hosts here are Windows x64 and WSL 2 Linux x64 per Q5).
- **State:** proposed · **Status:** ⬜

### TEST-LIVE-DOCS

- **Proves:** REQ-LIVE-DOCS
- **Class:** happy
- **Layer:** integration
- **Content:** Execute as compiled test bodies paired via `Sync:` comments (never reading Markdown files at test time, matching `spec/tests/doc.md`) every worked sample of `NetworkInspector.Sources.Live/README.md` and `docs/guides/live-capture.md`: (1) checking `LiveSource.IsAvailable` and listing interfaces via `TryListInterfaces`, (2) opening `LiveSource` with `LiveSourceOptions`, reading frames in a `NextFrame` loop, and reading `KernelDroppedFrameCount`, (3) parsing captured frames through `Stack` (`Packet.TryParse`), (4) wrapping `LiveSource` in `CachedFrameSource` inside a `Session` with an `ISessionListener`, (5) exporting live frames through `PcapngExporter`, and (6) running the guide's `ni interfaces list --json`, `ni convert live:interface=...,count=3`, and `ni export live:interface=...,duration=...` examples in `CliSandbox` against deterministic `IPcapNative` fakes. Catches README or guide C# snippets and CLI examples that stop compiling or drift from option names, exit codes, or API contracts.
- **Out:** Prose sections, SVG diagrams (`components.svg`, `sources-live-flow.svg`), `docs/limits/live.md`, and `.nupkg` `README.md` embedding — verified by `dotnet pack` in Step 5 `Verify`, the Step 5 Sync check, and the Step 5R review (`tech-docs.md` § Sync check; owner rule forbids tests that read Markdown prose).
- **State:** proposed · **Status:** ⬜
