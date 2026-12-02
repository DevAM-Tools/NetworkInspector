<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Domain — Live packet capture

The problem world of capturing frames from operating-system network interfaces through `libpcap` and `Npcap`: true even if the code were rewritten.

## Glossary

| Term | Meaning | In code | Avoid |
|------|---------|---------|-------|
| Device name | Operating-system capture device identifier (`eth0`, `en0`, `\Device\NPF_{GUID}`) passed to `pcap_create` | `LiveInterfaceInfo.DeviceName` | "interface name" alone (ambiguous with display name) |
| Friendly name | Human-assigned adapter label (`Ethernet`, `Wi-Fi`) shown by the operating system | `LiveInterfaceInfo.UiName` | "description" (means the hardware/driver string) |
| Snapshot length | Maximum number of bytes copied per packet from the kernel ring buffer (`snaplen`) | `LiveSource.SnapLengthLimit` | "MTU" (wire payload limit, excludes headers and LRO/GRO) |
| Kernel drop | A packet matched by the capture filter that the OS discarded because the kernel capture ring buffer was full (`ps_drop`) | `LiveSource.KernelDroppedFrameCount` | "skipped frame" (means a corrupt record rejected in user space) |

## Rules

### Link-layer codes (`DLT_*`) differ from capture-file codes (`LINKTYPE_*`)

`pcap_datalink` returns an operating-system-dependent `DLT_*` constant, whereas capture files (PCAP, PCAPNG) and NetworkInspector's `LinkType` enum use platform-independent `LINKTYPE_*` numbers (`DLT_RAW` is `12` on Linux, Windows, and macOS, or `14` on OpenBSD, while `LINKTYPE_RAW` is `101`). Every live interface translates its `DLT_*` value to `LINKTYPE_*` (`pcap_dlt_to_linktype` with a symbolic-name fallback) before registering its `LinkType`. **Source:** [tcpdump link-layer header types](https://www.tcpdump.org/linktypes.html). **In code:** [`DltMap`](../../NetworkInspector.Sources.Live/Native/DltMap.cs).

### `pcap_pkthdr` binary layout differs across 64-bit Windows, Linux, and macOS

`pcap_next_ex` yields a pointer to `struct pcap_pkthdr` whose `struct timeval ts` width follows the C ABI of each host operating system:
- **Windows x64 and ARM64 (`wpcap.dll`, LLP64 Winsock2 `timeval`):** 32-bit `tv_sec` (offset 0), 32-bit `tv_usec` (offset 4), 32-bit `caplen` (offset 8), 32-bit `len` (offset 12) — 16 bytes total.
- **Linux x64 and ARM64 (`libpcap.so.1`, LP64 `timeval`):** 64-bit `tv_sec` (offset 0), 64-bit `tv_usec` (offset 8), 32-bit `caplen` (offset 16), 32-bit `len` (offset 20) — 24 bytes total.
- **macOS x64 and ARM64 (`/usr/lib/libpcap.A.dylib`, LP64 Darwin `timeval`):** 64-bit `tv_sec` (offset 0), **32-bit `int32_t tv_usec`** (offset 8), 4 bytes of struct alignment padding (offset 12), 32-bit `caplen` (offset 16), 32-bit `len` (offset 20), followed by Apple's `char comment[256]` extension. Reading `tv_usec` as 64-bit on macOS incorporates 4 uninitialized padding bytes into every timestamp.

**Source:** Windows SDK `winsock2.h`, POSIX/glibc `bits/types/struct_timeval.h`, Apple XNU `sys/_types/_timeval.h`, and `libpcap` `pcap/pcap.h`. **In code:** [`PcapPacketHeaderDecoder`](../../NetworkInspector.Sources.Live/Native/PcapPacketHeaderDecoder.cs).

### Timestamp sub-second unit depends on negotiated timestamp precision

Before `pcap_activate`, calling `pcap_set_tstamp_precision(handle, PCAP_TSTAMP_PRECISION_NANO)` requests nanosecond sub-second units in `tv_usec` (`0..999_999_999`). Drivers or adapters that do not support nanosecond timestamps return `PCAP_ERROR_TSTAMP_PRECISION_NOTSUP` and keep microsecond units (`0..999_999`), which must be multiplied by `1,000` when converting to UTC nanoseconds (`Timestamp`). **Source:** `libpcap` `pcap_set_tstamp_precision(3PCAP)`. **In code:** [`LibPcapNative`](../../NetworkInspector.Sources.Live/Native/LibPcapNative.cs), [`PcapPacketHeaderDecoder`](../../NetworkInspector.Sources.Live/Native/PcapPacketHeaderDecoder.cs).

### Windows Npcap device names vs. OS friendly names and CLI shell rules

On Windows, `pcap_findalldevs` returns NPF device paths such as `\Device\NPF_{4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F}` (plus `\Device\NPF_Loopback`) whose `description` is the hardware driver name rather than the user's adapter label (`Ethernet`, `Wi-Fi`), while `.NET`'s `NetworkInterface.Id` carries the matching `{GUID}`. Because CLI source specifications reject `{` and `}` as shell metacharacters, a bare GUID without braces (`4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F`) or a unique friendly name serves as the portable, shell-safe selector on Windows. **Source:** Npcap API guide and Windows `GetAdaptersAddresses` (`NetworkInterface.GetAllNetworkInterfaces`). **In code:** [`InterfaceResolver`](../../NetworkInspector.Sources.Live/Discovery/InterfaceResolver.cs), [`InterfaceSanitizer`](../../NetworkInspector.Sources.Live/Discovery/InterfaceSanitizer.cs).

### Kernel ring-buffer tail-drop under capture overload

`libpcap` and `Npcap` place captured frames into a fixed-size kernel ring buffer (`pcap_set_buffer_size`) using `TPACKET_V3` (Linux), NDIS ring buffers (Windows Npcap), or BPF buffers (macOS). `pcap_set_buffer_size` takes effect only before `pcap_activate` (calling it on an activated handle returns `PCAP_ERROR_ACTIVATED`). When user space reads slower than wire arrival, the kernel tail-drops newly arriving packets in O(1) without growing process memory and increments `pcap_stat.ps_drop` (`ps_ifdrop` counts NIC/driver drops before the capture filter). **Source:** `libpcap` `pcap_set_buffer_size(3PCAP)` and `pcap_stats(3PCAP)`. **In code:** [`LiveSource`](../../NetworkInspector.Sources.Live/LiveSource.cs).

### All-interfaces capture (`any`) differs across Linux, Windows, and macOS

Linux `libpcap` exposes a kernel pseudo-device named `any` in `pcap_findalldevs` (`DLT_LINUX_SLL` `113` or `DLT_LINUX_SLL2` `276`) that captures across all active local interfaces (including `lo`) through one socket and one kernel ring buffer. Windows `Npcap` and standard macOS `libpcap` expose no `any` device in `pcap_findalldevs`; capturing across all local interfaces there (as Wireshark `dumpcap` does) requires opening one `pcap_t` handle per eligible local interface simultaneously and writing one PCAPNG Interface Description Block per adapter so each frame preserves its adapter's link-layer type (`DLT_EN10MB`, `DLT_NULL`, `DLT_RAW`, etc.). **Source:** `libpcap` `pcap(3PCAP)`, Npcap Users' Guide, and Wireshark `dumpcap` multi-interface architecture. **In code:** [`LiveSource`](../../NetworkInspector.Sources.Live/LiveSource.cs), [`InterfaceResolver`](../../NetworkInspector.Sources.Live/Discovery/InterfaceResolver.cs).

### Captured network data stays on the capture host

Live traffic (including `localhost` / loopback traffic) and host adapter identifiers can contain credentials, personal data, and private internal topology. Captured frames and discovered interface metadata never leave the local machine through the capture library, logs, test outputs, or AI agent contexts. Automated tests must never record or emit real host network or `localhost` payloads into test assertions, logs, artifacts, or agent transcripts; all automated tests run strictly in-memory against deterministic `IPcapNative` and `IOsNetworkInterfaceProvider` doubles, enforced by `TestCodeHygieneTests.TestCodeNeverCapturesRealHostNetworkTraffic` and `LiveTestIsolationTests`. **Source:** user requirement. **In code:** [`LiveSource`](../../NetworkInspector.Sources.Live/LiveSource.cs), [`LibPcapNative`](../../NetworkInspector.Sources.Live/Native/LibPcapNative.cs), [`TestCodeHygieneTests`](../../NetworkInspector.BaseApp.Tests/TestRun/TestCodeHygieneTests.cs).

## External facts

| Fact | Source |
|------|--------|
| Standard Npcap installs `wpcap.dll` and `Packet.dll` into `%SystemRoot%\System32\Npcap` rather than `%SystemRoot%\System32` unless WinPcap compatibility mode is chosen | [Npcap Users' Guide](https://npcap.com/guide/) |
| `pcap_breakloop` sets an internal flag that interrupts a blocking `pcap_next_ex` call; thread safety with `Dispose` requires ensuring `pcap_close` runs only after the reading thread has left `pcap_next_ex` | [pcap_breakloop(3PCAP)](https://www.tcpdump.org/manpages/pcap_breakloop.3pcap.html) |
| Offloaded segments (TSO, GSO, LRO, GRO) and USBPcap/loopback frames commonly exceed standard 1,518-byte Ethernet MTU and reach up to 256 KiB | [Wireshark default snapshot length](https://www.wireshark.org/docs/wsug_html_chunked/ChCapCaptureOptions.html) |
