# Spec — NetworkInspector Base App

The owner of this repository asked for a domain-neutral application base: a set of .NET packages from which any
application gets a complete local tool with a browser UI, a desktop window, agent surfaces, plugins, license acceptance,
settings, profiles, messages, jobs, and a virtual list for very large, growing lists. Network Inspector is the first
application that will be rebuilt on it; the base itself knows nothing about networks. It exists now because two earlier
attempts proved the pieces but grew too slow; this spec is the lean, outcome-level contract for a fresh build.

An application references the base packages, states its identity, adds its own pages, commands, settings, widgets,
popups, texts, and plugin kinds, and gets everything else from the base. A person uses it in a browser on the same machine
or in a desktop window; an agent uses the same functions through REST, MCP, or the command line.

## User groups

- **Application developer** — builds an application on the base packages; expects to add own content through typed
  extension points without editing the base, and to replace the look completely when wanted.
- **Plugin author** — builds a plugin for one application's plugin kinds; expects one contract, isolation from other
  plugins, and that the license facts of the plugin and its private dependencies are shown without extra work.
- **End user** — runs an application built on the base; expects to accept the licenses once, then a responsive UI on a
  phone-sized browser up to a large desktop screen, in English or German, dark or light.
- **Agent** — a program (for example an AI assistant) that drives the application; expects every function the UI offers,
  stable English names, typed parameters, errors that say how to fix the call, and no question back.
- **Frame author** — a developer or a test that calls the frame builder library to build synthetic network and bus
  frames; expects valid frames by default, every header field reachable for malformed frames, and no dependency on the
  parser engine.

## Boundary

The application runs on the user's machine (Windows, Linux, macOS on x64 and ARM64), as one process per start. It listens
on the loopback address only. Inside: the base packages, the application, and the plugins the user configured. Outside:
the browser or the desktop WebView engine of the operating system, agents connected over HTTP or standard streams, the
file system below the settings folder and the paths a user or agent names, and NuGet packages whose license facts the
build reads.

Inputs: start options, settings files, plugin assemblies, HTTP requests and MCP messages from local clients, command
line calls, user input in the UI, and—when the live capture source is used—frames read locally from operating-system
network interfaces through an installed `Npcap` or `libpcap` runtime without transmitting captured data off the machine.
Outputs: the UI, REST and MCP answers, command line output and exit codes, files below
the settings folder (settings, profiles, license markers, logs, journals, UI state), and the files a command writes on
request.

## In scope

- Packages: a UI-free core, a web package (Blazor UI, REST, MCP, command line), a desktop package (Avalonia window with a
  WebView), a jobs library, a license model library, a license build package, and the generic plugin system that
  Network Inspector also uses.
- A sample application and a sample plugin that use every extension point once and make every base feature tryable; demo
  and developer utilities live only in the sample, never in the base packages.
- English and German for the base texts; the mechanism for an application to add further languages.
- The value types package of Network Inspector (MAC address, EUI-64, IPv4 and IPv6 address, UUID, nanosecond timestamp):
  a standalone library that the domain packages share; it is specified here because it has no spec of its own.
- Newly specified Network Inspector domain capabilities: numeric signal-message decoding and encoding, capture-file,
  stream, and synthetic frame sources (`NetworkInspector.Sources`: PCAP, PCAPNG, Vector BLF, Vector ASC, compact
  bit-sliced indexing, file-integrity guarding, and deterministic synthetic traffic), cross-platform
  live packet capture (`NetworkInspector.Sources.Live`, including `any`-interface fan-in and tapered kernel buffers) with
  its built-in plugin registration and CLI interface listing, tiered random-access frame caching with scan-resistant `2Q`
  memory retention and optional disk spill (`CachedFrameSource`), frame and packet exporters (`NetworkInspector.Exporters`
  and `NetworkInspector.Exporters.DuckDb`: PCAPNG, BLF, ASC, Text, CSV, JSON, PBF, Parquet, DuckDB), and `ni`
  command-line graceful two-stage stop signals plus standard-output frame and packet streaming (`Text` single-line
  summary and `JSON` line-delimited output).

## Out of scope

- Earlier Network Inspector domain packages and capabilities that predate this spec and have not been imported yet
  (protocol dissectors beyond signal messages).
- Charts: a separate package family next to the base, planned with Network Inspector as its first user and generic from
  the start; it is not part of this spec yet.
- A tree view in lists and as a base component; the list design keeps room for it, and Network Inspector builds its own.

## Later

- Presets and a widget editor panel: reopened for the chart plan, because charts need both.
- A vertical split of one dashboard column into two widgets.
- Further shipped languages beyond English and German.
- Remote access: no listening on other addresses, no multi-user server.
- Unloading plugins while the application runs.

## Areas

| Area | Requirements | Tests | Covers |
|------|--------------|-------|--------|
| Base | [base](requirements/base.md) | [base](tests/base.md) | Packages, identity, start, UI-free core, stability, status, no environment switches, the neutral test run |
| Plugin | [plugin](requirements/plugin.md) | [plugin](tests/plugin.md) | Generic plugin system, kinds, metadata scan, lifecycle, Plugins page |
| License | [license](requirements/license.md) | [license](tests/license.md) | Application license gate, popup, commands, and About licenses view |
| Licensing | [licensing](requirements/licensing.md) | [licensing](tests/licensing.md) | Standalone licensing runtime (`NetworkInspector.Licensing`), entry validation, canonical UTF-8 ordering, JSON codec, SHA-256 hash, consent stores/gate, and offline build collector (`NetworkInspector.Licensing.Build`) |
| Command | [cmd](requirements/cmd.md) | [cmd](tests/cmd.md) | Typed commands, one pipeline, targets, errors, command log, journal and replay |
| Agent | [agent](requirements/agent.md) | [agent](tests/agent.md) | REST, OpenAPI, MCP, command line, loopback guard, access token |
| Message | [msg](requirements/msg.md) | [msg](tests/msg.md) | Messages with deduplication, limits, Messages page |
| Log | [log](requirements/log.md) | [log](tests/log.md) | Log file and optional diagnostic logging |
| Jobs | [jobs](requirements/jobs.md) | [jobs](tests/jobs.md) | Jobs library, Jobs page, job commands |
| App | [app](requirements/app.md) | [app](tests/app.md) | Start modes, options, port, desktop window, closing, stored state |
| Settings | [settings](requirements/settings.md) | [settings](tests/settings.md) | Settings model, operations, Settings page, limits as settings |
| Profile | [profile](requirements/profile.md) | [profile](tests/profile.md) | Profiles: active profile, switching, managing |
| I18n | [i18n](requirements/i18n.md) | [i18n](tests/i18n.md) | Languages, typed texts, agent English, number and date form |
| UI | [ui](requirements/ui.md) | [ui](tests/ui.md) | Styling, themes, palette, UI scale, application icons, density, responsive floors, shell, page rail, app menu, status bar, page top row, tools, layers, height, entry list, details panel, narrowing, armed tools, context menu, feedback, accessibility |
| Action | [action](requirements/action.md) | [action](tests/action.md) | Actions for kinds of things, subjects, the context menu built from them, actions in menus and tools |
| Instance | [instance](requirements/instance.md) | [instance](tests/instance.md) | Name, colour, and badge of an instance; jobs and messages of an instance; settings in a manager of the application |
| Page | [page](requirements/page.md) | [page](tests/page.md) | Page contract, dynamic pages, navigation, base pages |
| State | [state](requirements/state.md) | [state](tests/state.md) | Shared UI state for all windows, refresh cost |
| List | [list](requirements/list.md) | [list](tests/list.md) | Virtual list for huge growing lists |
| Popup | [popup](requirements/popup.md) | [popup](tests/popup.md) | Page popups and their stack, widget popups, confirm, option form, file browser |
| Widget | [widget](requirements/widget.md) | [widget](tests/widget.md) | Dashboard, widget types, arranging, detaching, frame, persistence |
| Values | [values](requirements/values.md) | [values](tests/values.md) | Value types of network identifiers and time: forms, parsing, classification |
| Limit | [limit](requirements/limit.md) | [limit](tests/limit.md) | Declaring, parsing, holding, and reporting trust-boundary limits; composable and ready units |
| Setting | [setting](requirements/setting.md) | [setting](tests/setting.md) | Reusable settings library: typed settings, groups, text and JSON codecs, loader limits, sparse/merge persistence, path rules, placeholders, and profiles |
| Field | [field](requirements/field.md) | [field](tests/field.md) | Typed field values, deferred display text, field storage, read/write tree cursors, display formatting, watches, and field observation |
| Packet | [packet](requirements/packet.md) | [packet](tests/packet.md) | Captured frames, interface registry, frame slabs, effect stores, packets, parse options, lazy containers, and protocol-depth limits |
| Reassembly | [reassembly](requirements/reassembly.md) | [reassembly](tests/reassembly.md) | Datagram fragment reassembly, sequence stream buffers, PDU boundary detection, resynchronization, and reassembly limits |
| Index | [index](requirements/index.md) | [index](tests/index.md) | Compressed roaring bitmaps, live read-only bitmap views, packet presence indexing, and fluent presence queries |
| ValueCache | [vcache](requirements/vcache.md) | [vcache](tests/vcache.md) | Columnar field-value series, capture modes, frozen snapshot handles, SIMD chunk scans, monotonic range search, and row limits |
| Filter | [filter](requirements/filter.md) | [filter](tests/filter.md) | Compiled display filters, presence pruning, scopes, flanks, skip-parse observers, and editor completions |
| Stack | [stack](requirements/stack.md), [stores](requirements/stack-stores.md), [protocols](requirements/stack-protocols.md) | [stack](tests/stack.md), [stores](tests/stack-stores.md), [protocols](tests/stack-protocols.md) | Protocol stack metadata, contracts, limits catalog, settings layout, link types, core primitives, chunked stores, 2Q cache, dispatch tables, parse plans, stack builder, and source-generated protocol authoring |
| Signal Messages | [signal](requirements/signal.md) | [signal](tests/signal.md) | Signed integers, IEEE 754 signals and unsigned profiles |
| Frame Builder | [frame](requirements/frame.md) | [frame](tests/frame.md) | Retired planned draft (kept for trace history; a future FrameBuilder redesign starts from a fresh specification) |
| Sources | [sources](requirements/sources.md), [pcapng](requirements/sources-pcapng.md), [blf](requirements/sources-blf.md), [asc](requirements/sources-asc.md) | [sources](tests/sources.md), [pcapng](tests/sources-pcapng.md), [blf](tests/sources-blf.md), [asc](tests/sources-asc.md) | Capture-file, stream, and synthetic frame sources (`NetworkInspector.Sources`: limits, bus wire helpers, compact index, file guard, `RandomFrameSource`, PCAP/PCAPNG, Vector BLF, Vector ASC; tiered caching in `cache.md`, live capture in `live.md`) |
| Live Capture | [live](requirements/live.md) | [live](tests/live.md) | Live packet capture from local network interfaces, `any`-interface fan-in, overload counters, CLI interface listing |
| CLI | [cli](requirements/cli.md) | [cli](tests/cli.md) | Two-stage stop signal and standard-output live/file streaming in `ni` (`convert`, `export`, `text:level=line`, `json:style=lines`) |
| Frame Cache | [cache](requirements/cache.md) | [cache](tests/cache.md) | Tiered `IRandomAccessFrameSource` wrapper (`CachedFrameSource`) with `2Q` block cache and optional disk spill |
| Exporters | [exporters](requirements/exporters.md), [capture](requirements/exporters-capture.md), [text](requirements/exporters-text.md), [columnar](requirements/exporters-columnar.md) | [exporters](tests/exporters.md), [capture](tests/exporters-capture.md), [text](tests/exporters-text.md), [columnar](tests/exporters-columnar.md) | Frame and packet exporters (`NetworkInspector.Exporters` and `NetworkInspector.Exporters.DuckDb`: PCAPNG, BLF, ASC, Text, CSV, JSON, PBF, Parquet, DuckDB, shared targets, batch pipeline, content shapes, columnar model, and limits) |
| Doc | [doc](requirements/doc.md) | [doc](tests/doc.md) | README, agent document, limit register, plugin guide, debugging guide |
