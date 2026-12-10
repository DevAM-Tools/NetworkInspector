<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Live capture limits register

This audit covers [`NetworkInspector.Sources.Live`](../../NetworkInspector.Sources.Live/README.md): interface discovery,
kernel capture ring-buffer sizing, BPF capture filter compilation, and per-packet snapshot bounds.
The catalog defines the defaults, ranges, and seven help texts. The code is authoritative for the installed version.
[Catalog](../../NetworkInspector.Sources.Live/LiveLimits.cs) · [Project policy](../decisions/limits-policy.md) ·
[Decision record](../decisions/live-capture-libpcap.md)

## User settings

`LiveSourcePlugin` registers all four keys in `SettingScope.Profile` and `LiveSourceRegistration` exposes each as an
inline `live:` option (`snapLength`, `kernelBufferSize`, `maxFilterLength`, `maxInterfaces`). All four default to an
active, finite value sized for the reference machine (8 logical processors, 16 GB RAM) and accept `off`. Operators
change a limit with `ni settings set live.kernelBufferSize 256MiB` or `--set live.kernelBufferSize=256MiB`.

| Key and class | Default and sizing basis in the catalog | Inclusive range | Effective scope and hit |
| --- | --- | --- | --- |
| `live.snapLength` · INPUT | `256 KiB` (covers TSO/GSO/LRO/GRO offloaded packets and USBPcap/loopback frames; ≥ 4× largest ordinary 64 KiB segment) | `64 B–16 MiB` or `off` | Per opened `LiveSource` (`pcap_set_snaplen` and user-space header guard; `off` requests `16 MiB`). The kernel copies at most this many bytes per packet: a longer packet is delivered cut to its prefix and counted in `TruncatedFrameCount`, the first cut of a capture raises `FrameSkipped` (`Other`) with `CoreLimitPolicy.HitMessage`, and `ni` prints the count after the run. A header reporting a `caplen` above the ceiling is skipped and reported: `FrameSkipped` (`MalformedHeader`), `SkippedFrameCount` increments, and `Strict` stops capture. |
| `live.kernelBufferSize` · RESOURCE | `64 MiB` (absorbs ~540 ms at 1 Gbps or ~54 ms at 10 Gbps while remaining < 0.5% of 16 GB RAM) | `1 MiB–2 GiB - 1` or `off` | Per opened `LiveSource` (`pcap_set_buffer_size`): `B` when opening 1 handle and 64-bit $\lfloor (2 \times B)/(N+1) \rfloor$ per handle across $N > 1$ multi-interface `"any"` handles (refusing shares `< 1 MiB` with `LimitExceeded` and `CoreLimitPolicy.HitMessage`; `off` requests `2,147,483,647` on 1 handle and tapered $\lfloor (2 \times 2,147,483,647)/(N+1) \rfloor$ per handle across $N > 1$ handles). Out-of-range values are refused at option validation (`ArgumentOutOfRangeException` / CLI exit `1`). When the kernel buffer fills under overload, the kernel tail-drops packets in O(1) and increments `KernelDroppedFrameCount`. |
| `live.maxFilterLength` · INPUT | `8 KiB` (10×+ ordinary multi-clause BPF expressions; prevents unmanaged heap abuse before `pcap_compile`) | `64 B–1 MiB` or `off` | Checked in `LiveSource.TryOpen` before UTF-8 encoding or `ArrayPool<byte>` rental. Excess filter text fails open with `LiveCaptureErrorCode.LimitExceeded` and `CoreLimitPolicy.HitMessage` without opening a `pcap_t` handle. |
| `live.maxInterfaces` · INPUT | `4,096` interfaces (generous for dense container/VM hosts while bounding `pcap_findalldevs` linked-list traversal) | `1–65,536` or `off` | Checked during `LiveSource.TryListInterfaces` and `ni interfaces list`. Exceeding the ceiling refuses enumeration with `LiveCaptureErrorCode.LimitExceeded` and `CoreLimitPolicy.HitMessage` rather than silently truncating the interface list. |

## Constants that are not limits

| Constant | Value | Why it is a constant |
| --- | --- | --- |
| `LiveSourceOptions.DefaultFrameSlabSize` | `65,536` B (`64 KiB`, valid `0` or `1 KiB–16 MiB`) | Internal memory-pooling tuning parameter shared with `FrameSlabAllocator` across all frame sources. |
| `LiveSourceOptions.MinReadTimeoutMs` / `MaxReadTimeoutMs` | `1 ms`–`60,000 ms` (default `10 ms`) | Internal polling cadence bounding responsiveness of `MaxDuration`, cancellation, and `pcap_stats` on idle links. |
| `LiveSource._StatsPollMask` | `1,023` (every `1,024` frames) | Internal hot-path tuning constant amortizing `pcap_stats` syscalls while keeping drop counters current. |
