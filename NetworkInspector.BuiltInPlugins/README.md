<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.BuiltInPlugins

[![NuGet](https://img.shields.io/nuget/v/NetworkInspector.BuiltInPlugins?logo=nuget&label=NuGet)](https://www.nuget.org/packages/NetworkInspector.BuiltInPlugins)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](../LICENSE)

The functionality of NetworkInspector as five plugins of the kind `networkinspector` on the same contract that external plugins use
([`NetworkInspector.Plugins`](../NetworkInspector.Plugins/README.md)). The `ni` command-line tool gets its protocols,
sources, and export formats from them. An application that loads plugins with
[`NetworkInspector.Plugins.Loader`](../NetworkInspector.Plugins.Loader/README.md) passes them to the loader and gets the
same inputs, outputs, and option names as `ni`.

## Install

```bash
dotnet add package NetworkInspector.BuiltInPlugins
```

## Use

```csharp
using NetworkInspector.BuiltInPlugins;
using NetworkInspector.Plugins.Loader;

IReadOnlyList<Type> builtIns = NetworkInspectorBuiltIns.Types;   // PluginLoaderOptions.BuiltInPlugins
```

`NetworkInspectorBuiltIns.Types` lists the entry types of the five plugins in their fixed load order; the loader creates
one instance of each per load, so two loaders never share plugin state. A built-in always wins its name: a copy
of this assembly in a plugin folder is listed as skipped ("a built-in plugin has this name"). The full sequence of
load, start, use, and stop is in the [loader README](../NetworkInspector.Plugins.Loader/README.md#load-run-and-stop-plugins).

Each plugin's identity is the `[PluginEntry]` attribute of its entry type and its version is this assembly's version; the
licenses are the inventory `NetworkInspector.Licenses.json` that `NetworkInspector.Licensing.Build` embeds in this assembly
at build (license `MIT`, with one entry per shipped dependency). Package facts the build cannot find are stated in
[`licenses.overrides.json`](licenses.overrides.json) with their texts in [`licenses/`](licenses/).

## The five plugins

| Plugin (UI name) | Contributes |
| --- | --- |
| `NetworkInspector.StandardProtocols` (Standard protocols) | Every protocol of [`NetworkInspector.Protocols`](../NetworkInspector.Protocols/README.md) with its heuristic parsers, stream reassembly, and protocol settings; registered first, so the tables of the standard protocols exist before any other plugin's stack contribution runs |
| `NetworkInspector.FileSources` (File sources) | The source kinds `PCAPNG`, `PCAP` (legacy), `BLF`, and `ASC` from [`NetworkInspector.Sources`](../NetworkInspector.Sources/README.md) plus `cache.memoryBudget` and `cache.maxSpillSize` |
| `NetworkInspector.RandomSource` (Random source) | The source kind `Random`: seeded synthetic traffic |
| `NetworkInspector.LiveSource` (Live source) | The source kind `Live` from [`NetworkInspector.Sources.Live`](../NetworkInspector.Sources.Live/README.md) plus the four `live.*` profile limits (`live.snapLength`, `live.kernelBufferSize`, `live.maxFilterLength`, `live.maxInterfaces`) |
| `NetworkInspector.Exporters` (Exporters) | The frame formats `PCAPNG`, `BLF`, and `ASC` and the packet formats `CSV`, `JSON`, `Text`, `PBF`, `Parquet`, and `DuckDB` from [`NetworkInspector.Exporters`](../NetworkInspector.Exporters/README.md) and [`NetworkInspector.Exporters.DuckDb`](../NetworkInspector.Exporters.DuckDb/README.md) |

Every registration returns the Core source or exporter itself and declares its options as Core settings with the
defaults of the command line (for example `scanMode`, `errorTolerance`, `preloadBudgetBytes`, `frameSlabBytes`,
`timestampTimeZone`, `delimiter`, `columns`, `style`). The option names and values are listed in the
[CLI README](../NetworkInspector.CLI/README.md); `ni plugins list` shows the counts per plugin.

Every exporter registration also declares how its format receives the output: `ExporterCreation.ForStreams` (the host hands a
`StreamExportRequest` with an `IExportTarget` of named write-only streams; all formats except DuckDB) or
`ExporterCreation.ForFile` (a `FileExportRequest` with a prepared path; DuckDB). `ni` builds a file target for a file format,
a folder target for a format without a file extension (the Parquet dataset), and a standard-output stream target (`-o -`, or
omitted `-o` on `ni export`) for stream formats. The contract is in the
[plugin reference](../docs/plugins/reference.md#exporters).

## Thread safety

The stack contributions and the source and exporter factories keep no shared state and may run concurrently, as the
contract requires. Each created source or exporter follows the thread-safety rules of its Core type.
