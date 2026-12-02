# Live Capture

Live frame capture from local operating-system network interfaces (`Npcap` on Windows, `libpcap` on Linux and macOS), integrated into the plugin registry and the `ni` command-line tool.

## User stories

- As an application developer, I enumerate local network interfaces, open a live `IFrameSource` on a chosen adapter or across `any` available adapters, and follow tested README and guide examples so that `Stack` and `Session` pipelines analyse live traffic identically to capture files. → REQ-LIVE-PACKAGE, REQ-LIVE-DISCOVER, REQ-LIVE-SELECTOR, REQ-LIVE-ANY, REQ-LIVE-CAPTURE, REQ-LIVE-DOCS
- As an end user or agent, I list local capture interfaces and record or stream live traffic from a chosen interface or `any` local interfaces in `ni` without writing code, guided by step-by-step setup and troubleshooting documentation. → REQ-LIVE-INTERFACES-CLI, REQ-LIVE-PLUGIN-CLI, REQ-LIVE-ANY, REQ-LIVE-MULTI-CLI, REQ-LIVE-STOP, REQ-LIVE-DOCS
- As a security-conscious operator, I rely on bounded kernel and managed memory (including tapered multi-interface kernel buffers and zero idle slab retention) under traffic floods, safe native library loading, configurable trust-boundary limits, and zero outbound transmission of captured data. → REQ-LIVE-SAFE-LOAD, REQ-LIVE-OVERLOAD, REQ-LIVE-ANY-BUFFER, REQ-LIVE-SLAB-PERF, REQ-LIVE-LIMITS, REQ-LIVE-NO-EGRESS

### Package and runtime availability

- **REQ-LIVE-PACKAGE** — The system shall ship live network interface capture in a dedicated `NetworkInspector.Sources.Live` package targeting Windows, Linux, and macOS on x64 and ARM64 with no third-party NuGet dependencies beyond `NetworkInspector.Core`.
  - **Done when:** An in-process assembly inspection of `NetworkInspector.Sources.Live` shows references only to `NetworkInspector.Core` (plus `NetworkInspector.Limits`, `NetworkInspector.Values`, `InvariantStringHelper`, and .NET runtime assemblies) with zero third-party packages, and `BaseAssemblyReferencesTests` lists `NetworkInspector.Sources.Live` among domain assemblies that base packages never reference.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/NetworkInspector.Sources.Live.csproj`](../../NetworkInspector.Sources.Live/NetworkInspector.Sources.Live.csproj), [`NetworkInspector.BaseApp.Tests/Architecture/BaseAssemblyReferencesTests.cs`](../../NetworkInspector.BaseApp.Tests/Architecture/BaseAssemblyReferencesTests.cs) `BaseAssemblyReferencesTests`

- **REQ-LIVE-AVAILABILITY** — The system shall report whether a compatible host capture runtime (`Npcap` on Windows, `libpcap` on Linux and macOS) is installed and usable, and shall return `false` with a structured error code and actionable fix message instead of throwing when the runtime is missing or the process lacks capture privileges.
  - **Done when:** A caller invokes `LiveSource.IsAvailable`, `LiveSource.TryListInterfaces`, or `LiveSource.TryOpen` when the native library is absent or returns `PCAP_ERROR_PERM_DENIED`, and receives `false` with `DriverNotInstalled` or `PermissionDenied` and an OS-specific remediation hint (`Npcap`, `cap_net_raw`/`cap_net_admin`, or `/dev/bpf*`) without an exception.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource.IsAvailable`, [`NetworkInspector.Sources.Live/Discovery/InterfaceDiscovery.cs`](../../NetworkInspector.Sources.Live/Discovery/InterfaceDiscovery.cs) `InterfaceDiscovery.TryList`, [`NetworkInspector.Sources.Live/Native/LibPcapLoader.cs`](../../NetworkInspector.Sources.Live/Native/LibPcapLoader.cs) `LibPcapLoader.TryLoad`

- **REQ-LIVE-SAFE-LOAD** — The system shall resolve native capture libraries exclusively from trusted operating-system directories (`%SystemRoot%\System32\Npcap` and `%SystemRoot%\System32` on Windows; standard dynamic-linker library paths on Linux and macOS) and shall never load a capture library from the current working directory.
  - **Done when:** On Windows, native library resolution probes only the system `Npcap` directory and `DllImportSearchPath.System32` and ignores any `wpcap.dll` placed in the process working directory.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/Native/LibPcapLoader.cs`](../../NetworkInspector.Sources.Live/Native/LibPcapLoader.cs) `LibPcapLoader.GetWindowsProbeOrder`

### Interface discovery and selection

- **REQ-LIVE-DISCOVER** — The system shall list local capture interfaces (returning an empty list when the host exposes zero capture interfaces) with their OS device name, a shell-safe `Selector` (the bare adapter GUID without braces on Windows NPF GUID devices, or `DeviceName` elsewhere), a control-character-free `UiName` and optional `Description`, MAC address, assigned IPv4 and IPv6 addresses, loopback flag, and operational up state.
  - **Done when:** Calling `LiveSource.TryListInterfaces` returns `true` with `Count == 0` when zero interfaces exist, and for Windows NPF GUID and Linux/macOS adapters returns `LiveInterfaceInfo` entries with correlated friendly `UiName`, control characters replaced by spaces, brace-free `Selector`, MAC address, IP list, `IsLoopback`, and `IsUp`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/Discovery/InterfaceDiscovery.cs`](../../NetworkInspector.Sources.Live/Discovery/InterfaceDiscovery.cs) `InterfaceDiscovery.TryList`, [`NetworkInspector.Sources.Live/Discovery/InterfaceSanitizer.cs`](../../NetworkInspector.Sources.Live/Discovery/InterfaceSanitizer.cs) `InterfaceSanitizer`, [`NetworkInspector.Sources.Live/LiveInterfaceInfo.cs`](../../NetworkInspector.Sources.Live/LiveInterfaceInfo.cs) `LiveInterfaceInfo`

- **REQ-LIVE-SELECTOR** — The system shall resolve a single-interface selector in deterministic priority order—exact OS device name, Windows adapter GUID with or without braces (case-insensitive), exact `UiName`, and case-insensitive `UiName`—returning `AmbiguousInterface` naming all matching candidates when more than one adapter shares the display name, shall treat the case-insensitive selector `any` (when no single OS device is named `any`) as selecting all available frame-delivering local interfaces (REQ-LIVE-ANY), and shall return `InterfaceNotFound` when no interface matches.
  - **Done when:** Calling `LiveSource.TryOpen` with `\Device\NPF_{GUID}`, bare `GUID`, or a unique `UiName` opens the matching single interface, `any` / `ANY` opens multi-interface capture when usable adapters exist, a `UiName` shared by two adapters returns `AmbiguousInterface` listing both candidate selectors, and an unknown selector returns `InterfaceNotFound`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/Discovery/InterfaceResolver.cs`](../../NetworkInspector.Sources.Live/Discovery/InterfaceResolver.cs) `InterfaceResolver.TryResolveSelector`, [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource.TryOpenCore`

- **REQ-LIVE-ANY** — Opening `LiveSource` with selector `any` (case-insensitive, in C# or via CLI `live:interface=any`) shall capture across all local interfaces on Windows, Linux, and macOS that are available and capable of delivering frames: using the native OS `any` device when exposed by the capture runtime, and otherwise opening every discovered interface that is operational or loopback (`IsUp || IsLoopback`), skipping down adapters and individual adapters that refuse activation or link-specific BPF filter compilation with control-character-sanitized diagnostics while at least one interface opens, registering each opened adapter with its own `FrameInterfaceId`, `LinkType`, and PCAPNG `if.*` metadata in `FrameInterfaceRegistry`, reading across all active handles without an idle interface blocking active ones, continuing on remaining handles when one disconnects mid-capture in `Tolerant` mode, aggregating `KernelDroppedFrameCount` and `InterfaceDroppedFrameCount` monotonically across all handles, and returning `false` (closing all handles) with deterministic `LiveCaptureErrorCode` precedence (`DriverNotInstalled`, `InvalidFilter` when every open attempt failed BPF compilation, `PermissionDenied` when permission failure prevented opening any interface, `InterfaceNotFound` when zero usable interfaces exist, else `ActivationFailed`) when zero interfaces can capture.
  - **Done when:** On a multi-adapter fake host (active Ethernet, active Loopback, a Down adapter, and an adapter with control characters in its driver error refusing activation) with no native `any` device, `LiveSource.TryOpen("any", ...)` opens Ethernet and Loopback, skips the down and failing adapters with sanitized diagnostics and zero leaked handles, registers distinct `FrameInterfaceInfo` entries (`Ethernet` and `Null`) that round-trip through PCAPNG export, delivers frames immediately from active interfaces while others stay idle, keeps capturing on Ethernet after Loopback emits `PCAP_ERROR` in `Tolerant` mode, sums drop counters monotonically across handles, and returns `InvalidFilter` (CLI exit 1) when a bad BPF expression fails on every adapter, `PermissionDenied` when all fail on permissions, and `InterfaceNotFound` when zero usable adapters exist.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource._TryOpenAnyCore`, [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource._NextFrameMulti`, [`NetworkInspector.Sources.Live/Native/LibPcapNative.cs`](../../NetworkInspector.Sources.Live/Native/LibPcapNative.cs) `LibPcapNative.TrySetNonBlock`

- **REQ-LIVE-ANY-BUFFER** — When `any` opens $N \ge 1$ capture handles, the system shall size per-handle OS kernel ring buffers using 64-bit integer arithmetic with a monotonically decreasing tapering function of `live.kernelBufferSize` ($B$, default 64 MiB)—requesting $B$ when $N = 1$ and $\lfloor (2 \times B) / (N + 1) \rfloor$ per handle when $N > 1$ so aggregate kernel buffer memory stays strictly below $2B$ without 32-bit overflow up to $B = 2\text{ GiB} - 1$—refusing with `LimitExceeded` and `CoreLimitPolicy.HitMessage` naming `live.kernelBufferSize` when $\lfloor (2 \times B) / (N + 1) \rfloor$ falls below the 1 MiB minimum (unless `live.kernelBufferSize` is `off`, which passes `2,147,483,647`), and shall allocate user-space frame slabs on demand only as frames arrive so silent interfaces retain zero frame-buffer bytes.
  - **Done when:** Opening `any` across 1, 2, 3, 15, and 31 active interfaces at default `live.kernelBufferSize = 64 MiB` requests per-handle buffers of 64 MiB, 44,739,242 B (~42.6 MiB), 32 MiB, 8 MiB, and 4 MiB respectively (total always `< 128 MiB`), `live.kernelBufferSize = 1536 MiB` across 2 interfaces requests `1 GiB` per handle without 32-bit overflow, opening across 4 active interfaces with `live.kernelBufferSize = 1 MiB` returns `false` with `LimitExceeded` naming `live.kernelBufferSize`, `live.kernelBufferSize = off` passes `2,147,483,647`, and 15 silent interfaces paired with 1 active interface allocate zero slab bytes for the silent interfaces.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource.TryComputePerHandleBufferSize`, [`NetworkInspector.Core/FrameSlabAllocator.cs`](../../NetworkInspector.Core/FrameSlabAllocator.cs) `FrameSlabAllocator.Allocate`

- **REQ-LIVE-MULTI-CLI** — When `ni convert` or `ni export` opens two or more live capture sources in one command (for example `live:interface=eth0 live:interface=wlan0`), an idle live source with no arriving frames shall not block reading, parsing, or writing frames arriving on other active sources.
  - **Done when:** Running `ni convert` and `ni export` with two `live:` sources where the first source stays silent (native read timeouts) and the second source delivers 5 frames writes all 5 frames promptly without stalling on the silent source and finishes cleanly on `count`, `duration`, or the first stop signal.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.CLI.Core/Commands/CliMultiLiveSourcePump.cs`](../../NetworkInspector.CLI.Core/Commands/CliMultiLiveSourcePump.cs) `CliMultiLiveSourcePump`, [`NetworkInspector.CLI.Core/Commands/CliCommandSupport.cs`](../../NetworkInspector.CLI.Core/Commands/CliCommandSupport.cs) `CliCommandSupport.OpenSources`, [`NetworkInspector.CLI.Core/Commands/RoundRobinSourceIterator.cs`](../../NetworkInspector.CLI.Core/Commands/RoundRobinSourceIterator.cs) `RoundRobinSourceIterator`

### Capture pipeline, ABI fidelity, and filtering

- **REQ-LIVE-CAPTURE** — The system shall implement `IFrameSource` and `IErrorTolerantFrameSource` on `LiveSource`, registering one capture interface in `FrameInterfaceRegistry` on `Start` with a sanitized non-blank `UiName` (falling back to `Interface 0`), translated `LinkType` (passing unmapped non-negative `DLT_*` codes through numerically), and PCAPNG-compatible `if.*` metadata (`if.snap_length`, `if.raw_link_type`, `if.os`, and optional `if.filter`, `if.hardware`, `if.speed`), exposing `EstimatedFrameCount` (`(int)MaxFrames` when `1 <= MaxFrames <= int.MaxValue`, else `null`), and returning sequential `Frame` values from `NextFrame`.
  - **Done when:** A caller registers and starts `LiveSource` on a `FrameInterfaceRegistry`, reads frames across mapped and unmapped `DLT_*` codes and blank/control-char adapter names, and observes valid fallback `UiName`, accurate `EstimatedFrameCount`, dense `FrameId` values `0, 1, ...`, registered `FrameInterfaceInfo` properties that round-trip into `PcapngExporter`, and exact frame payload bytes.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource.Start`, [`NetworkInspector.Sources.Live/Native/DltMap.cs`](../../NetworkInspector.Sources.Live/Native/DltMap.cs) `DltMap.ToLinkType`

- **REQ-LIVE-HEADER-ABI** — The system shall decode native `pcap_pkthdr` structures using the exact C ABI of Windows (LLP64 32-bit `tv_sec` and `tv_usec`), Linux (LP64 64-bit `tv_sec` and `tv_usec`), and macOS (LP64 64-bit `tv_sec`, 32-bit `tv_usec`, and 4-byte padding), converting microsecond and nanosecond precisions to UTC `Timestamp` values without reading uninitialized padding or overflowing.
  - **Done when:** Decoding binary header buffers for Windows, Linux, and macOS (with non-zero garbage bytes in the macOS padding word at offset 12) in both microsecond and nanosecond modes produces the exact nanosecond `Timestamp`, `CapturedLength`, and `OriginalLength`, and rejects negative timestamps or out-of-range sub-second fields cleanly.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/Native/PcapPacketHeaderDecoder.cs`](../../NetworkInspector.Sources.Live/Native/PcapPacketHeaderDecoder.cs) `PcapPacketHeaderDecoder.TryDecode`

- **REQ-LIVE-FILTER** — The system shall compile and attach an optional BPF capture filter (`CaptureFilter`) in the kernel before frames are read and shall return `false` with `InvalidFilter` and the native compiler diagnostic when compilation fails.
  - **Done when:** Opening `LiveSource` with a valid BPF expression compiles, applies, and frees the native `bpf_program` and records `if.filter` on the registered interface, whereas an invalid BPF expression returns `false` with `InvalidFilter` and releases the native capture handle without leaking it.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource.TryOpenCore`, [`NetworkInspector.Sources.Live/Native/LibPcapNative.cs`](../../NetworkInspector.Sources.Live/Native/LibPcapNative.cs) `LibPcapNative.TryApplyFilter`

### Overload, performance, fault tolerance, and lifecycle

- **REQ-LIVE-OVERLOAD** — Under frame arrival bursts exceeding consumer read speed, the system shall rely on the configured OS kernel capture ring buffer (`KernelBufferSize`) to tail-drop excess packets in kernel space without an unbounded managed queue and shall expose monotonically non-decreasing `KernelDroppedFrameCount` and `InterfaceDroppedFrameCount` properties.
  - **Done when:** While reading from a capture stream where native `pcap_stats` reports increasing `ps_drop` and `ps_ifdrop` counts (including across 32-bit unsigned counter wrap-around), `LiveSource` retains no unread packet queue in managed memory and `KernelDroppedFrameCount` and `InterfaceDroppedFrameCount` advance monotonically.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource.KernelDroppedFrameCount`

- **REQ-LIVE-SLAB-PERF** — On the `NextFrame` hot path after setup, the system shall copy captured frames of at most one quarter of `FrameSlabSize` (default 64 KiB) into shared uninitialized byte slabs rather than allocating one `byte[]` per frame.
  - **Done when:** Reading sequential 64-byte frames within a warmed 64 KiB slab allocates zero per-frame `byte[]` objects (measured across multiple rounds, asserting on the minimum round), while frames larger than `FrameSlabSize / 4` receive dedicated arrays and `FrameSlabSize = 0` allocates one array per frame.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource.NextFrame`, [`NetworkInspector.Core/FrameSlabAllocator.cs`](../../NetworkInspector.Core/FrameSlabAllocator.cs) `FrameSlabAllocator.Allocate`

- **REQ-LIVE-TOLERANCE** — When a captured packet header is malformed or reports a captured length above the active `SnapLength`, or when the network interface goes down or disconnects during capture, the system shall report recoverable faults via `FrameSkipped`, obey `ErrorToleranceMode` (`Tolerant` vs `Strict`), and end capture cleanly (`NextFrame` returning `null`) on device disconnect. When the kernel cut a packet at the snapshot length (wire length above captured length), the system shall deliver the cut frame, count it in `TruncatedFrameCount`, and report the first cut of the capture via `FrameSkipped` with the `live.snapLength` hit message; `ni` shall warn on standard error after the run when packets were cut or dropped.
  - **Done when:** A packet record whose `caplen` exceeds `SnapLength` raises `FrameSkipped` (with the `live.snapLength` hit message), increments `SkippedFrameCount`, and continues in `Tolerant` mode or stops in `Strict` mode; a native read fault (`PCAP_ERROR` / adapter removal) raises `FrameSkipped` once and returns `null` on that call and all subsequent calls; two records with `len` above `caplen` are both delivered with `caplen` bytes, `TruncatedFrameCount` is `2`, and exactly one `FrameSkipped` names `live.snapLength`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource.NextFrame`

- **REQ-LIVE-STOP** — The system shall terminate `NextFrame` promptly without hanging on an idle link when `Stop()` is called from any thread, when `MaxFrames` or `MaxDuration` is reached, when `CancellationToken` is cancelled, or when `Dispose()` is called (including `Dispose()` before `Start()` or repeated `Dispose()` calls), synchronizing disposal so the native `pcap_t` handle is closed exactly once and never while `NextFrame` or statistics polling is inside a native call.
  - **Done when:** Calling `Stop()`, reaching `MaxFrames` or `MaxDuration` on a silent link, cancelling `CancellationToken` (throwing `OperationCanceledException`), disposing before `Start()` or twice, or racing `Stop()` and `Dispose()` from concurrent threads while `NextFrame` reads completes deterministically without hanging, leaking, or calling a closed native handle.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource.Stop`, [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource.Dispose`

### Limits, privacy, plugins, CLI, and host verification

- **REQ-LIVE-LIMITS** — The system shall declare and enforce four trust-boundary limits in `LiveLimits.All`—`live.snapLength` (default 256 KiB, range 64 B–16 MiB), `live.kernelBufferSize` (default 64 MiB, range 1 MiB–2 GiB), `live.maxFilterLength` (default 8 KiB, range 64 B–1 MiB), and `live.maxInterfaces` (default 4,096, range 1–65,536, refusing excess interface lists with `LimitExceeded` instead of silently truncating)—each allowing `off`, carrying all seven `LimitTexts`, and reporting hits with `CoreLimitPolicy.HitMessage`.
  - **Done when:** `LimitCatalog.Check(LiveLimits.All)` passes with zero problems, each limit accepts values at the limit and `off`, rejects out-of-range configuration, and reports hits at `limit + 1` (including `live.maxInterfaces + 1` during enumeration) with the `ni settings set` and `--set` change hint.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/LiveLimits.cs`](../../NetworkInspector.Sources.Live/LiveLimits.cs) `LiveLimits.All`, [`NetworkInspector.Sources.Live/LiveSourceOptions.cs`](../../NetworkInspector.Sources.Live/LiveSourceOptions.cs) `LiveSourceOptions`, [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs) `LiveSource.TryOpenCore`

- **REQ-LIVE-NO-EGRESS** — The system shall never transmit captured packets, interface identifiers, or telemetry outside the local process or over any network interface, and shall import no packet-injection entry points (`pcap_sendpacket`, `pcap_inject`).
  - **Done when:** Inspecting `NetworkInspector.Sources.Live` shows zero references to `System.Net.Http`, outbound socket APIs, `pcap_sendpacket`, or `pcap_inject`, and zero automated tests capture real host or `localhost` network traffic.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/Native/LibPcapNative.cs`](../../NetworkInspector.Sources.Live/Native/LibPcapNative.cs) `LibPcapNative`, [`NetworkInspector.Sources.Live/NetworkInspector.Sources.Live.csproj`](../../NetworkInspector.Sources.Live/NetworkInspector.Sources.Live.csproj)

- **REQ-LIVE-PLUGIN-CLI** — The system shall ship a built-in plugin `NetworkInspector.LiveSource` in `NetworkInspector.BuiltInPlugins` that registers the `Live` source kind (`interface`, `filter`, `promiscuous`, `immediate`, `readTimeoutMs`, `count`, `duration`, `frameSlabBytes`, `errorTolerance`, `uiName`, and the four `live.*` limit options) and registers `LiveLimits.All` in profile settings, returning `PluginErrorCode.InvalidOption` (CLI exit `1`, naming `ni interfaces list` when `interface` is omitted) on bad options, CLI exit `2` on unavailable runtime or missing adapter, and publishing completed output files when `count` or `duration` finishes in `ni convert` and `ni export`.
  - **Done when:** `ni plugins list` shows `NetworkInspector.LiveSource` as `Loaded` with `Source 1, Setting 4`, `ni settings describe --limits` includes all four `live.*` keys, `ni convert live: -o out.pcapng` exits `1` pointing to `ni interfaces list`, an unavailable adapter exits `2`, and `ni convert` / `ni export` with `live:interface=...,count=5` or `duration=...` exits `0` and publishes the finished output file.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BuiltInPlugins/LiveSourcePlugin.cs`](../../NetworkInspector.BuiltInPlugins/LiveSourcePlugin.cs) `LiveSourcePlugin`, [`NetworkInspector.BuiltInPlugins/Sources/LiveSourceRegistration.cs`](../../NetworkInspector.BuiltInPlugins/Sources/LiveSourceRegistration.cs) `LiveSourceRegistration`, [`NetworkInspector.BuiltInPlugins/NetworkInspectorBuiltIns.cs`](../../NetworkInspector.BuiltInPlugins/NetworkInspectorBuiltIns.cs) `NetworkInspectorBuiltIns`

- **REQ-LIVE-INTERFACES-CLI** — The system shall provide the `ni interfaces list [--json]` command (with `--profile`, `--settings-path`, `--set`, and `--help`) to list local capture interfaces in deterministic single-line control-character-sanitized text rows and machine-readable JSON (`available`, `unavailableReason`, `interfaces` with `selector`, `deviceName`, `uiName`, `description`, `macAddress`, `addresses`, `isLoopback`, `isUp`), returning exit code `0` on success (including zero interfaces), `1` on bad arguments, and `2` when the capture runtime is unavailable or enumeration hits an error.
  - **Done when:** Running `ni interfaces list` and `ni interfaces list --json` across 0, 1, and multiple interfaces (including control characters in descriptions) prints sanitized single-line text rows and valid JSON to stdout with exit code `0`, prints an error on stderr with exit code `2` when unavailable, and prints usage with exit code `1` on unknown options.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.CLI.Core/Commands/InterfacesCommand.cs`](../../NetworkInspector.CLI.Core/Commands/InterfacesCommand.cs) `InterfacesCommand`, [`NetworkInspector.CLI.Core/CliEntry.cs`](../../NetworkInspector.CLI.Core/CliEntry.cs) `CliEntry`, [`NetworkInspector.CLI.Core/CliIo.cs`](../../NetworkInspector.CLI.Core/CliIo.cs) `CliIo`

- **REQ-LIVE-TEST-ISOLATION** — Building and running the test suite (default or explicit) shall never open a real host capture interface (`Npcap`/`libpcap`), capture live host or `localhost` traffic, persist captured live data, or expose real host network payloads or adapter metadata to test logs or agents; all live-capture tests shall execute strictly in-memory against deterministic `IPcapNative` and `IOsNetworkInterfaceProvider` test doubles.
  - **Done when:** Running `TestCodeHygieneTests.TestCodeNeverCapturesRealHostNetworkTraffic` and `NetworkInspector.Sources.Live.Tests` scans all test projects and proves zero calls to real host capture APIs (`LiveSource.TryOpen`, `LiveSource.TryListInterfaces`, `LiveSource.IsAvailable`, `LibPcapNative.Instance`), zero real socket/loopback capture tests, and zero host driver interaction during builds or tests.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Tests/TestRun/TestCodeHygieneTests.cs`](../../NetworkInspector.BaseApp.Tests/TestRun/TestCodeHygieneTests.cs) `TestCodeHygieneTests.TestCodeNeverCapturesRealHostNetworkTraffic`, [`NetworkInspector.Sources.Live.Tests/LiveTestIsolationTests.cs`](../../NetworkInspector.Sources.Live.Tests/LiveTestIsolationTests.cs) `LiveTestIsolationTests`, [`custom_instructions.md`](../../custom_instructions.md)

- **REQ-LIVE-DOCS** — The system shall ship a comprehensive package reference in `NetworkInspector.Sources.Live/README.md` (embedded in the NuGet package) and a step-by-step task guide in `docs/guides/live-capture.md` covering OS driver and non-root permission setup, interface discovery and selector rules, C# (`Stack`, `Session`, `PcapngExporter`) and `ni` CLI (`interfaces list`, `convert`, `export`) workflows, kernel BPF versus display filters, overload ring-buffer sizing and drop counters, frame slabs, trust-boundary limits, thread safety, STRIDE, local-only data and test-isolation privacy guarantees, and troubleshooting, with every worked C# and CLI sample compiled and executed by automated tests, and shall align all affected repository documentation without stale "no live capture" statements.
  - **Done when:** A developer or operator follows `NetworkInspector.Sources.Live/README.md` and `docs/guides/live-capture.md`, every worked C# and CLI sample in both documents runs as the body of a passing test paired via `Sync:` comments (without tests reading Markdown files or touching real host adapters), `dotnet pack` embeds `README.md` into `NetworkInspector.Sources.Live`, and `docs/architecture.md` (with `components.svg` and `sources-live-flow.svg`), `docs/limits/live.md`, `docs/decisions/live-capture-libpcap.md`, `README.md`, `custom_instructions.md`, `NetworkInspector.Sources/README.md`, `NetworkInspector.Sources/SOURCE_GUIDE.md`, `NetworkInspector.BuiltInPlugins/README.md`, `docs/plugins/guide.md`, and `NetworkInspector.CLI/README.md` match the shipped behavior.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sources.Live/README.md`](../../NetworkInspector.Sources.Live/README.md), [`docs/guides/live-capture.md`](../../docs/guides/live-capture.md), [`docs/architecture.md`](../../docs/architecture.md)

## Retired

- **REQ-LIVE-RESOLVE** — The system shall resolve an interface selector in deterministic priority order—exact OS device name, Windows adapter GUID with or without braces (case-insensitive), exact `UiName`, and case-insensitive `UiName`—and shall return `InterfaceNotFound` when none matches or `AmbiguousInterface` naming all matching candidates when more than one adapter shares the display name.
  - **State:** retired · **Replaced by:** REQ-LIVE-SELECTOR · **Why:** selector `any` now opens all available frame-delivering local interfaces across Windows, Linux, and macOS instead of failing with `InterfaceNotFound` when no single adapter is named `any`

- **REQ-LIVE-HOST-VERIFY** — Retired: owner host-network privacy policy forbids any build or test (default or explicit) from opening real OS capture drivers or capturing live host/`localhost` packets.
  - **State:** retired
  - **Replaced by:** REQ-LIVE-TEST-ISOLATION
