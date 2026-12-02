<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector

[![NuGet](https://img.shields.io/nuget/v/NetworkInspector.Core?logo=nuget&label=NuGet)](https://www.nuget.org/packages?q=NetworkInspector)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Platforms](https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS-informational)](#build-from-source)
[![License: MIT](https://img.shields.io/github/license/DevAM-Tools/NetworkInspector)](LICENSE)

Packet analysis for .NET 10: read network and automotive captures, dissect them into typed fields, filter them
with display-filter expressions, and export them to formats for tools, spreadsheets, and SQL. Use it as a
library, or from the command line with `ni`.

```bash
dotnet tool install -g NetworkInspector.CLI
ni export capture.pcapng -o packets.duckdb      # every packet, every field, queryable with SQL
```

## Why NetworkInspector

- **Enterprise and automotive traffic in one stack.** Ethernet, IP, TCP/UDP, DNS, DHCP, HTTP/1.x, HTTP/2, TLS,
  WebSocket *and* CAN, CAN FD, CAN XL, LIN, FlexRay, SOME/IP, and JSON-configured signal decoding.
- **Capture formats both worlds use.** PCAP, PCAPNG, Vector BLF, and Vector ASC in and out, with round trips that
  keep interface metadata and bus details (CAN DLC 9–15, LIN protected id).
- **Huge captures without huge RAM.** Open, browse, and analyse captures with hundreds of millions of frames:
  random access costs well under 2 bytes of RAM per frame (see
  [Large Captures With Bounded Memory](#large-captures-with-bounded-memory)).
- **Fast.** Millions of frames per second from memory-mapped files and streams, allocation-aware parsing with
  packet recycling, skip-parse modes, and Roaring-bitmap presence indexes for filtering huge captures.
- **Analytics built in.** Export to JSON, CSV, Text, PBF, Parquet, or a single DuckDB file with a field catalog
  and native types; export only the fields you name (an export of two fields builds no field tree, many times
  faster than a full export); record selected fields into columnar RAM caches while parsing.
- **Display-filter expressions, compiled.** `tcp.port in {80, 443} && !tls`, checked against the stack at compile
  time with "did you mean" hints, plus subtree scopes and edge detection across packets.
- **Live sessions for applications.** Multi-source, multi-listener sessions with per-listener filters, background
  value caches, and hot protocol-stack swaps.
- **Verified against a reference dissector.** More than 5,000 tests; dissectors, readers, writers, and the frame builder are
  cross-validated against an independent reference implementation (version 4.6).
- **Extensible with plugins.** Add protocols, capture sources, export formats, and settings as a plugin DLL that `ni`
  loads from a folder; the built-in protocols, sources, and formats use the same contract
  ([plugin guide](docs/plugins/guide.md)).
- **Modular.** Take only what you need: values, parser, readers, writers, filters, sessions, plugins, or the CLI.

## Large Captures With Bounded Memory

NetworkInspector reads, parses, and analyses capture files far larger than RAM. Memory-mapped file sources keep
only a compact frame index, and a session keeps only a packed packet → frame map; no frame bytes and no parsed
packets stay on the heap. A capture with a billion CAN frames needs about 0.7 GB for random access instead of
38 GB, and a session over it stays browsable.

The index remembers only where each frame starts, packed in groups of 64 with bit-sliced deltas. Everything else is
re-read from the file by the same parser that read it the first time, so `FrameById` returns exactly the frame the
sequential read returned — or no frame, never a different one. While a source reads a file, Windows denies other
writers and Linux/macOS detect changes.

Retained managed memory per frame after a full scan, memory-mapped (measured A/B with `NetworkInspector.Profiling`,
scenarios `footprint-*`):

| Capture | Before | Now |
| --- | --- | --- |
| PCAPNG, 1 M × 64-byte frames | 24.1 B | 0.40 B |
| PCAPNG, 500 k IMIX frames | 24.2 B | 1.58 B |
| BLF, 1 M CAN frames | 38.2 B | 0.67 B |
| ASC, 1 M CAN lines (absolute / relative time) | 32.0 B | 0.40 B / 1.71 B |
| Session over one PCAPNG source, per packet | 32.3 B | 1.87 B |

Details: [Sources README](NetworkInspector.Sources/README.md#open-very-large-captures),
[source guide §11.6](NetworkInspector.Sources/SOURCE_GUIDE.md#116-compact-frame-index).

## Quick Start

### Command Line

```bash
dotnet tool install -g NetworkInspector.CLI

ni export live:interface=any                                   # live packet view from all local interfaces on stdout
ni export live:interface=any -o - -f "json:style=lines,fields=ip.src;udp.dstport"  # live NDJSON stream for jq / agents
ni convert capture.blf -o capture.pcapng                       # Vector BLF -> PCAPNG
ni export capture.pcapng -o packets.json                       # parsed packets as JSON
ni export capture.pcapng -o dns.json --filter "udp.port == 53" # only DNS
ni export capture.pcapng -o out -f parquet                     # Parquet dataset for pandas, Polars, Spark
ni export capture.pcapng -o ports.duckdb -f "duckdb:fields=udp.srcport;udp.dstport" --verbose  # two fields, no field tree
ni settings set plugins.paths /opt/ni-plugins --scope application  # load your plugins
ni plugins list                                                # what each plugin contributes
```

More: [CLI README](NetworkInspector.CLI/README.md).

### Library

```bash
dotnet add package NetworkInspector.Sources
dotnet add package NetworkInspector.Protocols
dotnet add package NetworkInspector.Filter
```

Read a capture, parse every frame, and print the DNS packets:

```csharp
using NetworkInspector.Core;
using NetworkInspector.Core.Ids;
using NetworkInspector.Filter;
using NetworkInspector.Filter.Errors;
using NetworkInspector.Protocols;
using NetworkInspector.Settings;
using NetworkInspector.Sources.Pcapng;

// One registry for the stack and the source.
FrameInterfaceRegistry registry = new();
StackBuilder builder = new(new SettingsManager(), registry);
builder.RegisterStandardProtocols();
using Stack stack = builder.Build();

if (!Filter.TryCompile("udp.port == 53", stack, out Filter? dns, out FilterError? error))
{
    throw new InvalidOperationException(error.ToString());
}

using PcapngSource source = PcapngSource.Open("capture.pcapng"); // PCAPNG and legacy PCAP
source.Start(registry.RegisterSource(source), registry);

ParseOptions options = new();
int nextId = 0; // first-parse ids are dense: 0, 1, 2, ...
while (source.NextFrame() is { } frame)
{
    if (!Packet.TryParse(nextId, stack, frame, in options, out Packet? packet, out ParseFailure failure)
        || packet is null)
    {
        Console.Error.WriteLine($"frame {frame.Id.Value}: {failure}");
        continue;
    }

    nextId++;
    if (dns.TryIsMatch(packet, out bool matched, out _) && matched)
    {
        Console.WriteLine($"#{packet.Id.Value} {frame.Timestamp} {packet.Info}");
    }
}
```

Next steps: walk the field tree ([Core](NetworkInspector.Core/README.md)), write the packets to a file
([Exporters](NetworkInspector.Exporters/README.md)), or run the same pipeline on background threads with
listeners ([Sessions](NetworkInspector.Sessions/README.md)).

## Packages

| Package | Version | Downloads | Purpose |
| --- | --- | --- | --- |
| [NetworkInspector.Core](NetworkInspector.Core/README.md) | [![v][core-v]][core] | [![d][core-d]][core] | Parser engine, field tree, index, value cache |
| [NetworkInspector.Protocols](NetworkInspector.Protocols/README.md) | [![v][prot-v]][prot] | [![d][prot-d]][prot] | Built-in dissectors |
| [NetworkInspector.Sources](NetworkInspector.Sources/README.md) | [![v][src-v]][src] | [![d][src-d]][src] | Read PCAP, PCAPNG, BLF, ASC (plus RAM/disk-spilling cache) |
| [NetworkInspector.Sources.Live](NetworkInspector.Sources.Live/README.md) | [![v][live-v]][live] | [![d][live-d]][live] | Capture live frames from local NICs (`Npcap` / `libpcap`) |
| [NetworkInspector.Exporters](NetworkInspector.Exporters/README.md) | [![v][exp-v]][exp] | [![d][exp-d]][exp] | Write capture and analysis formats |
| [NetworkInspector.Exporters.DuckDb](NetworkInspector.Exporters.DuckDb/README.md) | [![v][duck-v]][duck] | [![d][duck-d]][duck] | Write a DuckDB database |
| [NetworkInspector.Filter](NetworkInspector.Filter/README.md) | [![v][filt-v]][filt] | [![d][filt-d]][filt] | Compiled display filters |
| [NetworkInspector.Sessions](NetworkInspector.Sessions/README.md) | [![v][sess-v]][sess] | [![d][sess-d]][sess] | Multi-threaded capture sessions |
| [NetworkInspector.FrameBuilder](NetworkInspector.FrameBuilder/README.md) | [![v][fb-v]][fb] | [![d][fb-d]][fb] | Build wire frames from typed layers |
| [NetworkInspector.Values](NetworkInspector.Values/README.md) | [![v][val-v]][val] | [![d][val-d]][val] | MAC, IP, EUI-64, UUID, timestamp values |
| [NetworkInspector.Limits](NetworkInspector.Limits/README.md) | [![v][lim-v]][lim] | [![d][lim-d]][lim] | Trust-boundary limits for any .NET application |
| [NetworkInspector.Settings](NetworkInspector.Settings/README.md) | [![v][set-v]][set] | [![d][set-d]][set] | Typed, persisted settings and profiles for any .NET application |
| [NetworkInspector.Plugins](NetworkInspector.Plugins/README.md) | [![v][plug-v]][plug] | [![d][plug-d]][plug] | Plugin contract for sources, exporters, protocols |
| [NetworkInspector.Plugins.Loader](NetworkInspector.Plugins.Loader/README.md) | [![v][load-v]][load] | [![d][load-d]][load] | Find, load, start, and stop plugins |
| [NetworkInspector.BuiltInPlugins](NetworkInspector.BuiltInPlugins/README.md) | [![v][bip-v]][bip] | [![d][bip-d]][bip] | Standard protocols, sources, and formats as plugins |
| [NetworkInspector.Jobs](NetworkInspector.Jobs/README.md) | [![v][jobs-v]][jobs] | [![d][jobs-d]][jobs] | Background jobs with progress, cancel, and retention |
| [NetworkInspector.Licensing](NetworkInspector.Licensing/README.md) | [![v][lic-v]][lic] | [![d][lic-d]][lic] | License inventory model, JSON form, hash |
| [NetworkInspector.Licensing.Build](NetworkInspector.Licensing.Build/README.md) | [![v][licb-v]][licb] | [![d][licb-d]][licb] | Determines and embeds the license inventory at build |
| [NetworkInspector.Plugins.Abstractions](NetworkInspector.Plugins.Abstractions/README.md) | [![v][plabs-v]][plabs] | [![d][plabs-d]][plabs] | Generic plugin contract: kinds, entry, builder stage |
| [NetworkInspector.Plugins.Registry](NetworkInspector.Plugins.Registry/README.md) | [![v][preg-v]][preg] | [![d][preg-d]][preg] | Network Inspector's plugin kind and contribution registry |
| [NetworkInspector.BaseApp.Core](NetworkInspector.BaseApp.Core/README.md) | [![v][bcore-v]][bcore] | [![d][bcore-d]][bcore] | UI-free core of a local tool: commands, settings, messages, plugins, licenses |
| [NetworkInspector.BaseApp](NetworkInspector.BaseApp/README.md) | [![v][bweb-v]][bweb] | [![d][bweb-d]][bweb] | Loopback web host, Blazor shell, REST, MCP, command line |
| [NetworkInspector.BaseApp.Desktop](NetworkInspector.BaseApp.Desktop/README.md) | [![v][bdesk-v]][bdesk] | [![d][bdesk-d]][bdesk] | Desktop window with the system WebView |
| [NetworkInspector.CLI](NetworkInspector.CLI/README.md) | [![v][cli-v]][cli] | [![d][cli-d]][cli] | `ni` command-line tool |

[core]: https://www.nuget.org/packages/NetworkInspector.Core
[core-v]: https://img.shields.io/nuget/v/NetworkInspector.Core?label=
[core-d]: https://img.shields.io/nuget/dt/NetworkInspector.Core?label=
[prot]: https://www.nuget.org/packages/NetworkInspector.Protocols
[prot-v]: https://img.shields.io/nuget/v/NetworkInspector.Protocols?label=
[prot-d]: https://img.shields.io/nuget/dt/NetworkInspector.Protocols?label=
[src]: https://www.nuget.org/packages/NetworkInspector.Sources
[src-v]: https://img.shields.io/nuget/v/NetworkInspector.Sources?label=
[src-d]: https://img.shields.io/nuget/dt/NetworkInspector.Sources?label=
[live]: https://www.nuget.org/packages/NetworkInspector.Sources.Live
[live-v]: https://img.shields.io/nuget/v/NetworkInspector.Sources.Live?label=
[live-d]: https://img.shields.io/nuget/dt/NetworkInspector.Sources.Live?label=
[exp]: https://www.nuget.org/packages/NetworkInspector.Exporters
[exp-v]: https://img.shields.io/nuget/v/NetworkInspector.Exporters?label=
[exp-d]: https://img.shields.io/nuget/dt/NetworkInspector.Exporters?label=
[duck]: https://www.nuget.org/packages/NetworkInspector.Exporters.DuckDb
[duck-v]: https://img.shields.io/nuget/v/NetworkInspector.Exporters.DuckDb?label=
[duck-d]: https://img.shields.io/nuget/dt/NetworkInspector.Exporters.DuckDb?label=
[filt]: https://www.nuget.org/packages/NetworkInspector.Filter
[filt-v]: https://img.shields.io/nuget/v/NetworkInspector.Filter?label=
[filt-d]: https://img.shields.io/nuget/dt/NetworkInspector.Filter?label=
[sess]: https://www.nuget.org/packages/NetworkInspector.Sessions
[sess-v]: https://img.shields.io/nuget/v/NetworkInspector.Sessions?label=
[sess-d]: https://img.shields.io/nuget/dt/NetworkInspector.Sessions?label=
[fb]: https://www.nuget.org/packages/NetworkInspector.FrameBuilder
[fb-v]: https://img.shields.io/nuget/v/NetworkInspector.FrameBuilder?label=
[fb-d]: https://img.shields.io/nuget/dt/NetworkInspector.FrameBuilder?label=
[val]: https://www.nuget.org/packages/NetworkInspector.Values
[val-v]: https://img.shields.io/nuget/v/NetworkInspector.Values?label=
[val-d]: https://img.shields.io/nuget/dt/NetworkInspector.Values?label=
[lim]: https://www.nuget.org/packages/NetworkInspector.Limits
[lim-v]: https://img.shields.io/nuget/v/NetworkInspector.Limits?label=
[lim-d]: https://img.shields.io/nuget/dt/NetworkInspector.Limits?label=
[set]: https://www.nuget.org/packages/NetworkInspector.Settings
[set-v]: https://img.shields.io/nuget/v/NetworkInspector.Settings?label=
[set-d]: https://img.shields.io/nuget/dt/NetworkInspector.Settings?label=
[plug]: https://www.nuget.org/packages/NetworkInspector.Plugins
[plug-v]: https://img.shields.io/nuget/v/NetworkInspector.Plugins?label=
[plug-d]: https://img.shields.io/nuget/dt/NetworkInspector.Plugins?label=
[load]: https://www.nuget.org/packages/NetworkInspector.Plugins.Loader
[load-v]: https://img.shields.io/nuget/v/NetworkInspector.Plugins.Loader?label=
[load-d]: https://img.shields.io/nuget/dt/NetworkInspector.Plugins.Loader?label=
[bip]: https://www.nuget.org/packages/NetworkInspector.BuiltInPlugins
[bip-v]: https://img.shields.io/nuget/v/NetworkInspector.BuiltInPlugins?label=
[bip-d]: https://img.shields.io/nuget/dt/NetworkInspector.BuiltInPlugins?label=
[cli]: https://www.nuget.org/packages/NetworkInspector.CLI
[cli-v]: https://img.shields.io/nuget/v/NetworkInspector.CLI?label=
[cli-d]: https://img.shields.io/nuget/dt/NetworkInspector.CLI?label=
[jobs]: https://www.nuget.org/packages/NetworkInspector.Jobs
[jobs-v]: https://img.shields.io/nuget/v/NetworkInspector.Jobs?label=
[jobs-d]: https://img.shields.io/nuget/dt/NetworkInspector.Jobs?label=
[lic]: https://www.nuget.org/packages/NetworkInspector.Licensing
[lic-v]: https://img.shields.io/nuget/v/NetworkInspector.Licensing?label=
[lic-d]: https://img.shields.io/nuget/dt/NetworkInspector.Licensing?label=
[licb]: https://www.nuget.org/packages/NetworkInspector.Licensing.Build
[licb-v]: https://img.shields.io/nuget/v/NetworkInspector.Licensing.Build?label=
[licb-d]: https://img.shields.io/nuget/dt/NetworkInspector.Licensing.Build?label=
[plabs]: https://www.nuget.org/packages/NetworkInspector.Plugins.Abstractions
[plabs-v]: https://img.shields.io/nuget/v/NetworkInspector.Plugins.Abstractions?label=
[plabs-d]: https://img.shields.io/nuget/dt/NetworkInspector.Plugins.Abstractions?label=
[preg]: https://www.nuget.org/packages/NetworkInspector.Plugins.Registry
[preg-v]: https://img.shields.io/nuget/v/NetworkInspector.Plugins.Registry?label=
[preg-d]: https://img.shields.io/nuget/dt/NetworkInspector.Plugins.Registry?label=
[bcore]: https://www.nuget.org/packages/NetworkInspector.BaseApp.Core
[bcore-v]: https://img.shields.io/nuget/v/NetworkInspector.BaseApp.Core?label=
[bcore-d]: https://img.shields.io/nuget/dt/NetworkInspector.BaseApp.Core?label=
[bweb]: https://www.nuget.org/packages/NetworkInspector.BaseApp
[bweb-v]: https://img.shields.io/nuget/v/NetworkInspector.BaseApp?label=
[bweb-d]: https://img.shields.io/nuget/dt/NetworkInspector.BaseApp?label=
[bdesk]: https://www.nuget.org/packages/NetworkInspector.BaseApp.Desktop
[bdesk-v]: https://img.shields.io/nuget/v/NetworkInspector.BaseApp.Desktop?label=
[bdesk-d]: https://img.shields.io/nuget/dt/NetworkInspector.BaseApp.Desktop?label=

The source generator ([NetworkInspector.Generators](NetworkInspector.Generators/README.md)) ships inside
`NetworkInspector.Core`. Packages pull in their own dependencies: Sources, Sources.Live, Exporters, and Filter bring Core;
Core brings Values; Plugins brings Core; Plugins.Loader brings Plugins; BuiltInPlugins brings Plugins, Protocols,
Sources, Sources.Live, Exporters, and Exporters.DuckDb. BaseApp brings BaseApp.Core, which brings Jobs, Licensing, Plugins.Abstractions, and
Plugins.Loader; BaseApp.Desktop brings BaseApp and Avalonia.

### Which Packages Do I Need?

| Goal | Packages |
| --- | --- |
| Convert or export captures without code | `NetworkInspector.CLI` (tool) |
| Parse frames you already have | Core + Protocols |
| Read capture files | Sources (+ Protocols to parse) |
| Capture live traffic from local network interfaces | Sources.Live ([Package README](NetworkInspector.Sources.Live/README.md), [Live capture guide](docs/guides/live-capture.md)) |
| Write captures or analysis files | Exporters (+ Exporters.DuckDb for DuckDB) |
| Filter packets | Filter (+ Protocols) |
| Build an analysis application with live views | Sessions + Protocols |
| Generate test traffic | FrameBuilder (+ Exporters to save it) |
| Typed addresses and timestamps only | Values |
| Write your own dissector | Core + Protocols ([Protocol guide](NetworkInspector.Protocols/PROTOCOL_GUIDE.md)) |
| Write a plugin (protocol, source, exporter, setting) | Plugins ([Plugin guide](docs/plugins/guide.md), [Sample plugin](samples/Sample.Protocol/README.md)) |
| Load plugins in your own application | Plugins.Loader + BuiltInPlugins ([Loader README](NetworkInspector.Plugins.Loader/README.md)) |
| Build a local tool with a web UI, agents, plugins, and licenses | BaseApp (+ BaseApp.Desktop for a desktop window) ([Base app guide](docs/guides/base-app.md)) |
| Drive a base application as an agent (MCP, REST, command line) | BaseApp ([Agents](docs/agents.md), [BaseApp README](NetworkInspector.BaseApp/README.md)) |

## Base App For Local Tools

The base application packages turn a .NET project into a local tool with a browser or desktop window, agents, plugins, and
licenses: a loopback-only host with an optional access token, a shell with pages, widgets, popups, and settings, every action
as one typed command for the UI, REST, MCP, and the command line, a plugin system with application-defined kinds, and a license
inventory determined at build. Try the sample with `dotnet run --project samples/Sample.Application -c Release`. Start with the
[BaseApp README quickstart](NetworkInspector.BaseApp/README.md#quickstart), then the [base app guide](docs/guides/base-app.md);
agents: [docs/agents.md](docs/agents.md); limits: [docs/limits/base-app.md](docs/limits/base-app.md).

## Capabilities

### Protocols

| Layer | Protocols |
| --- | --- |
| Link | Ethernet II, VLAN (802.1Q, 802.1ad), LLC/SNAP, Linux SLL, Linux SLL2 |
| Network | IPv4, IPv6 (with fragment reassembly), ARP (including ATMARP), ICMPv4, ICMPv6 (Neighbor Discovery, Multicast Listener Discovery) |
| Transport | TCP (stream reassembly and analysis), UDP |
| Application | DNS, DHCPv4, DHCPv6, HTTP/1.x, HTTP/2, TLS, DTLS, WebSocket, JSON, Text |
| Automotive | CAN (classic, FD, XL), LIN, FlexRay, SOME/IP (service discovery, segmented messages, typed payloads from a service description, end-to-end protection, method timing), PDU Transport, signal messages |

Details and configuration: [Protocols README](NetworkInspector.Protocols/README.md).

### Formats

| Format | Read | Write | Kind |
| --- | :---: | :---: | --- |
| PCAPNG | ✅ | ✅ | frames |
| PCAP (legacy) | ✅ | — | frames |
| Vector BLF | ✅ | ✅ | frames |
| Vector ASC | ✅ | ✅ | frames |
| JSON, CSV, Text | — | ✅ | packets |
| PBF (NetworkInspector binary) | — | ✅ | packets |
| Apache Parquet | — | ✅ | packets |
| DuckDB | — | ✅ | packets |

### Performance

Measured with the `NetworkInspector.Profiling` scenarios on 50 000 PCAPNG frames (64 KiB frame slabs):

| Read path | Frames per second |
| --- | --- |
| Stream source, frames dropped | 7.55 M |
| Memory-mapped file, frames dropped | 3.72 M |
| Stream source, frames held | 3.45 M |
| Memory-mapped file, frames held | 2.40 M |

The parser recycles packets, decodes lazily, and can skip the field tree entirely when only values, indexes, or
filter verdicts are needed. Run `NetworkInspector.Profiling` to measure parse, filter, export, and session
throughput on your hardware. To compare two builds, run the newer build with
`--ab <baselineExe> --repeat 5 --set <scenario,…> --out <csv>` (interleaved child processes, one CSV row per run) and
turn the CSV into a Markdown table with a gate verdict through `--report <csv> --out <md>`. The
[profiling guide](NetworkInspector.Profiling/README.md) covers best-run comparisons, stability, repeat batches and field digests. Add
`--affinity 0x<mask>` to pin every child to a processor set (for example the performance cores of a hybrid CPU), and
`--warmup <s>` / `--duration <s>` to shorten the phases of a series. `--write-filter-verdicts <dir> --out <file>` and
`--write-session-digest <dir> --out <file>` write byte-comparable correctness oracles for filter and session changes
over the captures in `<dir>` (for example the ones `--write-golden-inputs <dir>` writes). To compare export file
sizes, `--write-export-sizes <dir> --out <csv> [--frames <n>]` exports a fixed sample (20 000 frames by default) in every
configuration and records the bytes of each, and `--compare-export-sizes <beforeCsv> <afterCsv> --out <md>` reports the change per configuration
(exit 1 when one grew or is missing); run the first command with the baseline build and with the new build.

## Quality

- More than 5,000 tests (TUnit on Microsoft.Testing.Platform), including round trips through every capture format.
- Dissectors, capture readers and writers, and frame-builder output are cross-validated against an independent reference implementation (version 4.6).
- Warnings are errors; .NET analyzers and a style checker run on every build.
- Untrusted-input hardening: bounded lengths, counts, and nesting; decompression-bomb limits; process-seeded
  connection hashing; linear-time regular expressions where possible.

## Limits And Thread-Safety Notes

- Build a protocol stack once and reuse it; construction is single-threaded. First parses run in packet-id order;
  re-parses may run concurrently.
- Exporters and filters are single-threaded per instance. `Session` is thread-safe. Package READMEs state the rules
  for each type.
- Dispose stacks, sources, exporters, and sessions to release memory maps, capture handles, and files promptly. An open file source
  keeps its capture locked against writers (Windows) or checks it for changes (Linux/macOS).
- Live network interface capture lives in [`NetworkInspector.Sources.Live`](NetworkInspector.Sources.Live/README.md)
  (zero third-party NuGet dependencies, host-installed `Npcap`/`libpcap`); `NetworkInspector.Sources` stays pure-managed
  for files, streams, and in-memory/disk-spilling caches. See the [live capture guide](docs/guides/live-capture.md).
- NativeAOT and trimming are not supported.

## Safe Usage (STRIDE)

- **Spoofing**: Treat captures as untrusted input and check their provenance where it matters.
- **Tampering**: Expect malformed records; use tolerant processing and inspect the reported errors.
- **Repudiation**: Keep source metadata and command settings when results must be reproducible.
- **Information disclosure**: Captures and exports can contain credentials and personal data; control access. Building
  the repository and running `dotnet test` never opens a host network capture interface, never captures host or
  `localhost` traffic, and never persists or transmits live network data (all live-capture tests run strictly in-memory
  against deterministic fakes; see [Build From Source](#build-from-source)).
- **Denial of service**: Use split, count, size, and cancellation limits on large or unknown inputs.
- **Elevation of privilege**: Run processing with least-privilege file-system and process rights.

## Build From Source

Requires the .NET SDK 10.0.100 or newer (see [`global.json`](global.json)). Windows, Linux, and macOS on x64 and
ARM64.

```bash
dotnet build NetworkInspector.slnx -c Release
dotnet test --solution NetworkInspector.slnx -c Release
```

The run is built to leave the machine usable while it runs (shared files in
[`NetworkInspector.Testing.TestRun/`](NetworkInspector.Testing.TestRun/), compiled into every test project; why:
[decision record](docs/decisions/test-run-isolation.md)):

- Every test process lowers itself to below-normal priority; the applications and browsers it starts inherit it on Windows.
  On Linux the priority reaches only part of the threads, so start the run there with `nice -n 10 dotnet test …`.
- Every test process switches off the Windows crash dialogs (`TestRunCrashDialogs`), and the processes it starts inherit
  that: a test that ends the sample on purpose, or a test host that rejects its command line, ends without a window. The
  exception stays on standard error and in the exit code.
- Test processes use workstation garbage collection; tests that host an application or drive a browser run under a limit
  from the processors and the memory (`TestRunBudget`), test browsers run headless without the GPU.
- A run guard fails any test during which a process of the run showed a window, took the foreground, changed the clipboard,
  started a build, or ran at normal priority; the failure names the process. On Linux and macOS it sees only the processes
  (a build) and the priority: no interface reaches the windows of every display server there.
- Test settings are test parameters, never environment variables: `--test-parameter browser-channel=chrome` picks another
  browser (see the [base README](NetworkInspector.BaseApp/README.md#build-and-test)).
- Every test process keeps its temporary folders in its own run folder below `NetworkInspector.TestRun/runs/` in the system's
  temporary folder, held by a lock file while the process lives. A folder that could not be deleted at the end (a plugin
  assembly still loaded, a file still held) is deleted by the next run, so repeated runs leave nothing behind.
- **Host network privacy (no live capture during builds or tests):** Building the solution and running `dotnet test`
  (default or release-gate runs) never opens a real host network capture interface (`Npcap`/`libpcap`), never captures
  host or `localhost` traffic, and never persists, logs, or transmits live network payloads. All live-capture tests run
  100 % in-memory against deterministic fakes (enforced mechanically across every test project by
  [`TestCodeHygieneTests`](NetworkInspector.BaseApp.Tests/TestRun/TestCodeHygieneTests.cs); policy:
  [`custom_instructions.md`](custom_instructions.md#host-network-privacy)).

- Every test process raises the thread pool's floor to four threads per processor, so tests that block threads on purpose
  (barriers, hanging plugin callbacks) never wait for the pool to grow.
- Priority and processors are set when the test assembly loads, before the test framework starts: a quarter of the logical
  processors stays free for the person (children inherit the mask on Windows).
- At most four test projects run their tests at once, whatever the command line says: each test process takes one of four slots
  (lock files in the temporary folder) and waits while all are taken. `--max-parallel-test-modules 4` only saves the waiting
  processes.

Measured on 24 logical processors and 64 GB (2026-11-19, `dotnet test --solution NetworkInspector.slnx -c Release`): 12,492
tests in about 3 min 5 s, processor time 41 % on average and never above 83 %, at least 16 GB of memory free, no window. The
UI tests of the base (`NetworkInspector.BaseApp.UiTest`) need Windows with Edge; the
base is verified on Windows x64 and on Linux x64 under WSL 2.

For a focused Core run, use a single test-tree path. The four segments select assembly, namespace, class and method.
Put alternatives inside their shared segment. Quote the entire expression so the shell passes `|` to the runner.

```bash
dotnet test --project NetworkInspector.Core.Tests -c Release --treenode-filter "/*/*/ValueCache*/*"
dotnet test --project NetworkInspector.Core.Tests -c Release --treenode-filter "/*/*/(MutFieldTests|PacketExitPointTests|ParsePlanTests)/*"
```

Joining complete paths with `|` can make Microsoft.Testing.Platform throw in `TreeNodeFilter` before any test starts.
The Core test executable prints that managed stack trace to standard error and exits unsuccessfully. For a Windows dialog
showing `0xe0434352`, use the exception type and stack from the same invocation to identify the failure. The code alone
identifies a managed exception. [Windows CLR exception codes](https://learn.microsoft.com/en-us/shows/inside/e0434352)

The release gate adds what the default run never does: the tests that build or restore projects (typed texts, the plugin guide,
the license build package, the sample's inventory, an empty project from the packed packages) and the checks of the real
desktop window with WebView2, which takes the screen and the focus. They are `[Explicit]` classes with the property
`Gate=release` and run only when named, with a person at the machine:

```bash
dotnet test --solution NetworkInspector.slnx -c Release --max-parallel-test-modules 4 --report-trx --results-directory artifacts/trace-results/default
dotnet test --solution NetworkInspector.slnx -c Release --max-parallel-test-modules 2 --report-trx --results-directory artifacts/trace-results/gate --treenode-filter "/**[Gate=release]" --ignore-exit-code 8
dotnet tool run reqtrace check --results artifacts/trace-results
```

Each run writes its own results folder: the result files are named per project, so a second run into the same folder would
replace the first one's. Each trace run also adds one timestamped folder per test project there (the HTML report attached to
the result file; the command line cannot switch it off), so empty `artifacts/trace-results` before a trace run when its size
matters. The package test needs the packages of this version in `artifacts/` (`dotnet pack NetworkInspector.slnx -c Release`
first). When an agent runs which gated class: [custom instructions](custom_instructions.md#test-runs).

### Helper folders

Next to the package projects and their test projects, three folders hold code that ships in no package:

- [`NetworkInspector.BaseApp.UiTest.Apps/`](NetworkInspector.BaseApp.UiTest.Apps/): three small applications on the base
  for the UI tests: one without own content, one that replaces the base stylesheet, one with a broken license inventory.
- [`NetworkInspector.Testing.TestRun/`](NetworkInspector.Testing.TestRun/): the shared test-run files (run guard, budget,
  priority, temporary folders); `Directory.Build.targets` compiles them into every test project.
- [`NetworkInspector.BaseApp.LimitRegisterTool/`](NetworkInspector.BaseApp.LimitRegisterTool/): the tool that writes
  [`docs/limits/base-app.md`](docs/limits/base-app.md) from the limit declarations.

Write the limit register after a change of a base limit:

```bash
dotnet run --project NetworkInspector.BaseApp.LimitRegisterTool -c Release -- docs/limits/base-app.md
```

### Pack the NuGet packages

```bash
dotnet pack NetworkInspector.slnx -c Release
```

`dotnet pack` is the only command that produces packages; a build never writes to `artifacts/`. Every pack starts clean:

- Every packed project starts from empty `bin/<Configuration>` and `obj/<Configuration>` folders, so no older output can reach
  a package. A solution pack empties them once for every project except the test projects, before anything builds (the SDK
  builds every project before it packs any), including the generator bundled into `NetworkInspector.Core`; a pack of a single
  project empties its own folders and does not clean the projects it references.
- A solution pack first deletes the `*.nupkg` and `*.snupkg` files in `artifacts/<Version>/`, so that folder holds exactly the
  packages of this run and can be uploaded as a whole. Other versions and the other folders in `artifacts/` stay.
- A pack of a single project deletes only that project's own package of the current version, because the other packages in
  the folder may be wanted. Pack the solution for a release.
- `dotnet pack --no-build` fails with `NIPACK001`, because it would package the binaries of the last build.
- The base packages land in the same folder; `NetworkInspector.Licensing.Build` is a development dependency with its tool
  under `tools/net10.0/`.

The rules live in [`Directory.Build.targets`](Directory.Build.targets) and [`Directory.Solution.targets`](Directory.Solution.targets).

### Cross-validation tests

The cross-validation tests need the command-line dissector tshark 4.6.x on `PATH`: install it with the package of your
system that provides the `tshark` command (on Ubuntu and Debian `sudo apt-get install tshark`), or with the installer of its
project's download page on Windows and macOS.

Without tshark, run with `--test-parameter allow-missing-tshark=true` to skip the tests that opt into
`TsharkAvailability.ShouldSkip()`; all other tests still run. Never pass it in CI or release runs, so cross-validation
evidence is never discarded silently. `--test-parameter tshark-dump-folder=<folder>` writes the reference dissector's TCP
trees of the TCP analysis tests into a folder, for debugging.

`NetworkInspector.Core` bundles `NetworkInspector.Generators` in its analyzer assets, and the library packages
have no third-party runtime dependency besides the ones listed in their package READMEs.

## Links

- [Changelog](CHANGELOG.md)
- [GitHub repository](https://github.com/DevAM-Tools/NetworkInspector) ·
  [Issue tracker](https://github.com/DevAM-Tools/NetworkInspector/issues) ·
  [Packages on NuGet](https://www.nuget.org/packages?q=NetworkInspector)

## License

[MIT License](LICENSE)
