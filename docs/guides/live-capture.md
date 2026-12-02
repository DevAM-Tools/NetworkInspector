<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Guide — Capture live network traffic from local interfaces

**For:** operators, end users, application developers, and AI agents · **Prerequisites:** `Npcap` (Windows) or
`libpcap` (Linux and macOS) with capture permissions ([package prerequisites](../../NetworkInspector.Sources.Live/README.md#host-prerequisites-and-permissions)),
plus the `ni` CLI ([CLI README](../../NetworkInspector.CLI/README.md)) or the `NetworkInspector.Sources.Live` NuGet
package.

> **Host privacy note:** Live traffic stays strictly local on the capture machine. Automated builds and `dotnet test`
> never open host capture interfaces or sniff host/`localhost` packets; only explicit user invocations of `ni` or
> `LiveSource.TryOpen` touch a local capture adapter.

## Steps

### 1. Discover local interfaces and copy the `Selector`

<!-- Sync: NetworkInspector.CLI.Tests/LiveCliIntegrationTests.cs (GuideCliWorkflowsExecuteCleanly) -->
```bash
# Human-readable single-line table (selector column is shell-safe on all operating systems)
ni interfaces list

# Machine-readable JSON for scripts and agents
ni interfaces list --json
```

On Windows, copy the brace-free `Selector` column (for example `4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F`) rather than the
raw `\Device\NPF_{GUID}` device path, because `ni` rejects `{` and `}` as shell metacharacters. On Linux and macOS,
`Selector` equals the interface name (`eth0`, `en0`, `lo`). Pass `interface=any` to capture across all operational and
loopback local interfaces on Windows, Linux, and macOS without picking one adapter.

### 2. Stream a live packet view on standard output or record raw PCAPNG (`ni export` / `ni convert`)

Omit `-o` on `ni export` to stream one escaped summary line per packet (`text:level=line`, tree-free parsing) straight to
standard output, or pass `-o -` to pipe newline-delimited JSON (`json:style=lines`) or raw PCAPNG frames:

<!-- Sync: NetworkInspector.CLI.Tests/LiveCliIntegrationTests.cs (LiveStdoutAnyAndGracefulStopDocumentationSamplesAndHelpAlign & GuideCliWorkflowsExecuteCleanly) -->
<!-- Sync: NetworkInspector.Sources.Live.Tests/LiveReadmeAndGuideSnippetTests.cs (CaptureAcrossAnyInterfacesSnippet) -->
```bash
# Live single-line packet view across all local interfaces (press Ctrl+C once to stop cleanly)
ni export live:interface=any

# Stream selected fields as newline-delimited JSON (NDJSON) into jq or an AI agent
ni export live:interface=any -o - -f "json:style=lines,fields=ip.src;udp.dstport"

# Stream raw PCAPNG frames from live capture to standard output
ni convert live:interface=any,count=100 -o - > capture.pcapng

# Stop automatically after 10 seconds and publish capture.pcapng
ni convert live:interface=eth0,duration=10s -o capture.pcapng

# Or capture an exact frame count
ni convert live:interface=eth0,count=1000 -o capture.pcapng
```

### 3. Filter in the kernel and export parsed packets (`ni export`)

Combine a coarse kernel BPF filter (`filter=`, evaluated before packets leave the kernel) with a deep protocol display
filter (`--filter`, evaluated on dissected fields):

<!-- Sync: NetworkInspector.CLI.Tests/LiveCliIntegrationTests.cs (GuideCliWorkflowsExecuteCleanly) -->
```bash
ni export "live:interface=eth0,filter=udp and port 53,count=500" -o dns.json -f json

# Combine kernel BPF pre-filtering with a display filter into DuckDB or Parquet
ni export "live:interface=eth0,filter=udp and port 53,duration=30s" -o dns.duckdb --filter "dns.qry.name contains 'example'"
```

### 4. Stop cleanly with `Ctrl+C` or split long captures

`ni` uses a two-stage stop signal ([CLI README § Operational Notes](../../NetworkInspector.CLI/README.md#operational-notes)):
pressing `Ctrl+C` once stops reading new frames at the earliest frame boundary, flushes and publishes the open file,
Parquet directory, or standard-output stream whenever at least one record was written, and exits `0`. Pressing `Ctrl+C` a
second time during a hung shutdown aborts within one second with exit code `130` without overwriting existing
`--overwrite` files. For multi-hour captures, combine this with `--split-size` or `--split-count`:

```bash
ni convert live:interface=any -o ring/part.pcapng --split-size 100
```

Each finished 100 MiB segment is published atomically as it completes, and pressing `Ctrl+C` once finalizes and publishes
the active segment as well.

### 5. Tune kernel buffer and snapshot limits (`any` buffer tapering)

When `live:interface=any` opens $N$ capture handles, `LiveSource` tapers per-handle kernel ring buffers via
$\lfloor (2 \times B)/(N+1) \rfloor$ ($B$ = `live.kernelBufferSize`, default `64 MiB`), keeping aggregate kernel memory
strictly below $2B$ and allocating `0` user-space slab bytes for silent adapters. Override limits for one command with
`--set`, or persist them in a settings profile with `ni settings set`:

```bash
# One-off override for a 10 Gbps burst
ni convert live:interface=eth0,duration=30s -o burst.pcapng --set live.kernelBufferSize=256MiB --set live.snapLength=1518B

# Persist in the active profile and inspect all live.* limits
ni settings set live.kernelBufferSize 256MiB
ni settings describe --limits
```

Option table: [Options Reference](../../NetworkInspector.Sources.Live/README.md#options-reference) · Audit register:
[`docs/limits/live.md`](../limits/live.md).

### 6. Embed live capture in a C# application (`Stack` vs. `Session`)

- Use `LiveSource` directly for streaming pipelines (`Stack` dissection, `PcapngExporter`, custom drop-counter
  telemetry) with zero per-frame `byte[]` allocations inside 64 KiB frame slabs.
- Wrap `LiveSource` in `new CachedFrameSource(liveSource, new CachedFrameSourceOptions { EnableDiskSpill = true })`
  when feeding `Session` so multi-threaded listeners can re-read frames by ID while keeping RAM bounded by
  `cache.memoryBudget` and disk spill bounded by `cache.maxSpillSize`.

Complete C# quickstarts (compiled and tested via `Sync:`):
[`NetworkInspector.Sources.Live/README.md` § Quick Start](../../NetworkInspector.Sources.Live/README.md#quick-start)
and `LiveReadmeAndGuideSnippetTests.ExportLiveFramesToPcapngSnippet`.

## Verify

1. Run `ni interfaces list --json` and confirm `"available": true` with your target adapter's `selector`.
2. Run a bounded capture (`ni convert live:interface=<selector>,count=3 -o verify.pcapng`) and verify exit code `0`.
3. Inspect the saved PCAPNG (`ni export verify.pcapng -o verify.txt -f text`) to confirm timestamps, link type, and
   interface metadata round-tripped cleanly.

## Troubleshoot

| Symptom | Cause | Fix |
| --- | --- | --- |
| `DriverNotInstalled` (exit `2`) | `Npcap` (`wpcap.dll`) or `libpcap.so.1` is missing from trusted OS folders | Install [Npcap](https://npcap.com/) on Windows or `libpcap0.8` / `libpcap` on Linux |
| `PermissionDenied` (exit `2`) | Process lacks capture privileges (`cap_net_raw`/`cap_net_admin`, `/dev/bpf*`, or admin-only `Npcap`) | Run `sudo setcap cap_net_raw,cap_net_admin=eip` on Linux, install `ChmodBPF` on macOS, or run elevated on Windows |
| `Source specification contains forbidden character '{'` (exit `1`) | Raw Windows `\Device\NPF_{GUID}` passed on the CLI | Pass the brace-free `Selector` GUID from `ni interfaces list` or the adapter's `UiName` |
| `Source specification contains forbidden character '('` or `'&'` (exit `1`) | C-style `&&`, `\|\|`, or `()` used inside CLI `live:...,filter=...` | Write BPF keywords `and`, `or`, `not` (for example `filter=udp and port 53`), or pass complex expressions via `LiveSourceOptions.CaptureFilter` in C# |
| `AmbiguousInterface` (exit `2`) | Two or more adapters share the same friendly `UiName` (such as `"VLAN"`) | Use one of the explicit candidate `Selector` values listed in the error message |
| No output file created after `Ctrl+C` | Zero frames or packets matched `--filter` (or arrived) before `Ctrl+C` | Verify traffic on the chosen interface (`ni export live:interface=any`) or widen `--filter`; `ni` never creates empty output files |
| `LimitExceeded` on `live.kernelBufferSize` with `interface=any` | Tapered per-interface share $\lfloor (2 \times B)/(N+1) \rfloor$ fell below the `1 MiB` minimum across $N$ interfaces | Raise `--set live.kernelBufferSize=64MiB` (or higher for large $N$) or capture on a specific `interface=<selector>` |
| `Warning: live capture dropped N packets in the kernel buffer and M in the driver; …` after the summary | The kernel capture buffer filled (or the NIC/driver discarded packets) while `ni` was busy | Raise `--set live.kernelBufferSize=256MiB` or add a kernel BPF `filter=` |
| `Warning: live capture cut N packets at live.snapLength; …` after the summary | Packets on the wire were longer than `live.snapLength`; each arrived as its first `live.snapLength` bytes | Raise `--set live.snapLength=<value>` (default `256 KiB`) |
| `KernelDroppedFrameCount` rises during bursts | Consumer thread or disk stalled longer than `live.kernelBufferSize` can buffer | Raise `--set live.kernelBufferSize=256MiB`, add a kernel BPF `filter=`, and keep `FrameSlabSize` at `65536` |
| `LimitExceeded` on `live.maxInterfaces` or `live.snapLength` | Host adapter count or offloaded packet size exceeded default ceiling | Inspect `ni settings describe <key>` and raise with `--set <key>=<value>` or `off` |
