<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — Direct libpcap/Npcap interop and kernel tail-drop in NetworkInspector.Sources.Live

**Status:** accepted

**Context:** NetworkInspector needs Wireshark-equivalent live packet capture on Windows, Linux, and macOS (x64 and
ARM64) implementing `IFrameSource` without permissive-license violations (repository rule §4.7), without polluting the
pure-managed file-reader package [`NetworkInspector.Sources`](../../NetworkInspector.Sources/README.md), and without
unbounded memory growth when wire arrival exceeds consumer throughput. Domain constraints:
[`docs/domain/live-capture.md`](../domain/live-capture.md).

**Decision:** Ship live capture in a dedicated `NetworkInspector.Sources.Live` package referencing only
`NetworkInspector.Core`. Bind host-installed `Npcap` (Windows, loaded strictly from `%SystemRoot%\System32\Npcap` and
`DllImportSearchPath.System32`) and `libpcap` (Linux and macOS, via `SafeDirectories`) directly through `.NET`
`NativeLibrary` and unmanaged function pointers behind an internal `IPcapNative` seam. Do not introduce a second
user-space packet queue: rely on the OS kernel capture ring buffer (`live.kernelBufferSize`, default `64 MiB`) with
O(1) kernel tail-drop, expose monotonic 64-bit `KernelDroppedFrameCount` and `InterfaceDroppedFrameCount` counters,
copy each packet once into a 64 KiB uninitialized `FrameSlabAllocator` slice, and keep all tests 100% in-memory against
deterministic fakes (zero real host NIC or `localhost` capture in builds or tests).

**Reasons:**
1. Zero third-party dependencies and clean MIT licensing — avoids `SharpPcap` pulling `PacketDotNet` (`MPL-2.0`) and
   keeps `NetworkInspector.Sources` completely free of `unsafe` native interop.
2. Predictable overload behavior — a second managed queue would double copies and allocate until `OutOfMemoryException`
   during floods; kernel tail-drop sheds overload in O(1) before any managed allocation occurs.
3. Cross-OS ABI correctness — explicit Windows LLP64 (16 B), Linux LP64 (24 B), and macOS Darwin LP64 (24 B skipping
   4 padding bytes) header decoding prevents silent timestamp corruption on macOS.
4. Host network privacy — binding read-only capture symbols only (zero `pcap_sendpacket` / `pcap_inject`, zero outbound
   HTTP/sockets) and enforcing in-memory `IPcapNative` test doubles ensures builds and `dotnet test` never inspect,
   persist, or expose private host traffic.

**Rejected:**
- **Wrapping `SharpPcap`:** pulls `PacketDotNet` (`MPL-2.0`, incompatible with the MIT/Apache-2.0/BSD dependency policy)
  and hides low-level `pcap_pkthdr` / slab control behind extra allocations.
- **Adding live capture directly to `NetworkInspector.Sources`:** forces file-only callers to pull native interop and
  `unsafe` code blocks.
- **Background managed producer thread with `Channel<Frame>`:** duplicates kernel buffering, adds context switches and
  allocations on the hot path, and risks heap exhaustion when consumers stall.
- **Opt-in loopback host tests capturing real `127.0.0.1` traffic:** breaks neutral, private builds and test runs on
  developer machines.

**Consequences:** Live capture ships with zero third-party NuGet dependencies, bounded kernel and slab memory, and 100 %
deterministic in-memory CI tests. Host OS dynamic-linker symbol binding and real NIC driver quirks are not executed by
`dotnet test` and require manual operator verification via `ni interfaces list` on target OS hosts; `LiveSource` stays
forward-only and pairs with `CachedFrameSource` (`EnableDiskSpill = true`) when `Session` needs random access.

**Enforced in:** `LiveSource` in [`NetworkInspector.Sources.Live/LiveSource.cs`](../../NetworkInspector.Sources.Live/LiveSource.cs),
`LibPcapLoader` in [`NetworkInspector.Sources.Live/Native/LibPcapLoader.cs`](../../NetworkInspector.Sources.Live/Native/LibPcapLoader.cs),
`LibPcapNative` in [`NetworkInspector.Sources.Live/Native/LibPcapNative.cs`](../../NetworkInspector.Sources.Live/Native/LibPcapNative.cs),
and `TestCodeHygieneTests.TestCodeNeverCapturesRealHostNetworkTraffic` in
[`NetworkInspector.BaseApp.Tests/TestRun/TestCodeHygieneTests.cs`](../../NetworkInspector.BaseApp.Tests/TestRun/TestCodeHygieneTests.cs).
