<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Plugin Guide

A plugin adds protocols, heuristic parsers, post-parsers, capture sources, export formats, and settings to
NetworkInspector without a change to NetworkInspector itself. It is an ordinary .NET class library with one entry class.
The `ni` command-line tool loads it from a folder you name, and every command of `ni` can use what it contributes: a
plugin protocol is decoded and filterable, a plugin source is an input of `ni convert` and `ni export`, a plugin format
is an output, and a plugin setting is listed and changed with `ni settings`.

The built-in functionality of `ni` uses the same contract: the standard protocols, the file, random, and live sources, and the
nine export formats are five plugins in [`NetworkInspector.BuiltInPlugins`](../../NetworkInspector.BuiltInPlugins/README.md).
Whatever they can do, your plugin can do too.

This guide covers Network Inspector's plugin kind; § 14 shows how another application defines its own kinds. Related documents:

| Document | Content |
| --- | --- |
| [Protocol chapter](protocols.md) | Writing a protocol, its fields, port registration, heuristic parsers, post-parsers |
| [Contract reference](reference.md) | One entry per type of `NetworkInspector.Plugins` and the plugin abstractions |
| [Sample plugin](../../samples/Sample.Protocol/README.md) | A complete plugin that uses every part of the contract |
| [`NetworkInspector.Plugins`](../../NetworkInspector.Plugins/README.md) | The contract package |
| [`NetworkInspector.Plugins.Loader`](../../NetworkInspector.Plugins.Loader/README.md) | The loader, for applications that load plugins themselves |
| [`NetworkInspector.Licensing.Build`](../../NetworkInspector.Licensing.Build/README.md) | The build package that embeds a plugin's license inventory |
| [CLI README](../../NetworkInspector.CLI/README.md#ni-plugins) | `ni plugins`, `ni settings`, `ni profile` |

## Contents

1. [Quick start](#1-quick-start)
2. [Project setup](#2-project-setup)
3. [Entry point and identity](#3-entry-point-and-identity)
4. [Contributions](#4-contributions)
5. [Options and settings](#5-options-and-settings)
6. [Lifecycle](#6-lifecycle)
7. [Build, publish, and distribute](#7-build-publish-and-distribute)
8. [Register and check the plugin](#8-register-and-check-the-plugin)
9. [Use the plugin from `ni`](#9-use-the-plugin-from-ni)
10. [Failures and isolation](#10-failures-and-isolation)
11. [Security](#11-security)
12. [Pitfalls and troubleshooting](#12-pitfalls-and-troubleshooting)
13. [Walkthrough: `Sample.Protocol`](#13-walkthrough-sampleprotocol)
14. [Plugin kinds of your own application](#14-plugin-kinds-of-your-own-application)
15. [Shipping a plugin with the application](#15-shipping-a-plugin-with-the-application)

## 1. Quick start

The smallest useful plugin: a protocol `hello` on UDP port 40100 with two fields, and one application setting.

<!-- Sync: NetworkInspector.Plugins.Tests/Contract/GuideQuickStartTests.cs holds the C# block below verbatim and compiles and loads it. -->

```xml
<!-- My.Hello.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <!-- The plugin's version: the scan reads it from the informational version; it must be a semantic version. -->
    <Version>1.0.0</Version>
    <!-- Facts of the plugin's own license entry, and the kind of the embedded inventory. -->
    <Authors>My Company</Authors>
    <PackageLicenseExpression>MIT</PackageLicenseExpression>
    <Copyright>Copyright (c) 2026 My Company</Copyright>
    <NiLicenseKind>Plugin</NiLicenseKind>
  </PropertyGroup>
  <ItemGroup>
    <!-- The application provides the contract and Core at run time. -->
    <PackageReference Include="NetworkInspector.Plugins" Version="0.22.0" ExcludeAssets="runtime" />
    <!-- Embeds the license inventory the application lists before it runs any plugin code. -->
    <PackageReference Include="NetworkInspector.Licensing.Build" Version="0.22.0" />
  </ItemGroup>
</Project>
```

```csharp
using NetworkInspector.Core;
using NetworkInspector.Core.Errors;
using NetworkInspector.Core.Fields;
using NetworkInspector.Core.Ids;
using NetworkInspector.Core.Interfaces;
using NetworkInspector.Core.Protocols;
using NetworkInspector.Core.Settings;
using NetworkInspector.Plugins;
using NetworkInspector.Plugins.Abstractions;
using NetworkInspector.Settings;

namespace My.Hello;

[PluginEntry("My.Hello", "Hello plugin", "Hello protocol on UDP 40100.")]
public sealed class HelloPlugin : IPlugin
{
    public const ulong Port = 40100;

    public void Configure(IPluginBuilder builder)
    {
        // Runs for every stack the application builds; creates fresh protocol objects each time.
        builder.AddStackContribution(static stack =>
        {
            HelloProtocol protocol = new();
            ProtocolId id = stack.RegisterProtocol(protocol);
            protocol.RegisterFields(stack, id);
            stack.WhenProtocolTableRegistered("udp.port", table => stack.RegisterParserInU64Table(table, Port, id));
        });

        // A new Setting per call: the action runs once per settings manager.
        builder.AddSettings(SettingScope.Application, static registrar =>
        {
            registrar.RegisterGroup("hello", "Hello plugin", "Settings of the My.Hello plugin.");
            registrar.RegisterStringSetting("hello.greeting", "Greeting", "hello", "Hello", "Text the plugin logs at start.");
        });
    }

    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        context.Log.Info("greeting: " + context.ApplicationSettings.GetStringSetting("hello.greeting"));
        return ValueTask.CompletedTask;
    }
}

internal sealed class HelloProtocol : IProtocol
{
    private FieldId _Container;
    private FieldId _Kind;
    private FieldId _Length;

    public string Name => "hello";
    public string UiName => "Hello";
    public string? Description => "First byte is the kind, the rest is the body.";

    internal void RegisterFields(IStackBuilder stack, ProtocolId id)
    {
        _Container = stack.RegisterField(id, "hello", "Hello", FieldType.None, "Hello payload.");
        _Kind = stack.RegisterField(id, "hello.kind", "Kind", FieldType.U64, "First byte of the payload.");
        _Length = stack.RegisterField(id, "hello.length", "Body length", FieldType.U64, "Bytes after the kind.");
    }

    public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        if (data.Length < 1)
        {
            return ParseError.InsufficientDataWithInfo("hello", 1, (ulong)data.Length);
        }

        MutField hello = parentField.Append(_Container, FieldValue.None);
        hello.Append(_Kind, FieldValue.NewU64(data.Span[0]));
        hello.Append(_Length, FieldValue.NewU64((ulong)(data.Length - 1)));
        return data.Length;
    }
}
```

Build it, copy `My.Hello.dll` into a folder of its own, and register the folder:

```bash
dotnet build My.Hello.csproj -c Release
ni settings set plugins.paths /opt/ni-plugins/hello --scope application
ni plugins list
```

```text
Pre-scan: 1 candidate files, 1 inspected, 0 from cache, 1 plugin assemblies, 21.4 ms
NetworkInspector.StandardProtocols  0.22.0  -  networkinspector  Loaded  -  …  MIT  load 101.0 ms  Protocol 29, Heuristic 5, Reassembly 5, Setting 47
…
My.Hello  1.0.0  -  networkinspector  Loaded  -  /opt/ni-plugins/hello/My.Hello.dll  MIT  load 6.0 ms  Protocol 1, Setting 1
```

From now on every `ni` command decodes UDP port 40100 as `hello`:

```bash
ni export capture.pcapng -o hello.csv -f "csv:fields=udp.dstport;hello.kind;hello.length,text=false,repr=false" --filter "hello.kind == 78"
ni settings set hello.greeting "Good morning"
```

## 2. Project setup

| Item | Rule | Why |
| --- | --- | --- |
| Project type | Class library, `net10.0` | `ni` runs on .NET 10; the plugin runs in the same process |
| Contract | `NetworkInspector.Plugins` (package or project reference) | Brings the contract, the plugin abstractions, and, through them, `NetworkInspector.Core` and `NetworkInspector.Values` |
| Host-provided files | `ExcludeAssets="runtime"` on the package, `Private="false"` on a project reference | The application provides the contract and Core at run time; copies in the plugin folder are ignored by the loader |
| License inventory | `NetworkInspector.Licensing.Build` with `NiLicenseKind` `Plugin` | Embeds `NetworkInspector.Licenses.json`, which the application lists before it runs plugin code |
| Version | `<Version>` of the project, a semantic version (`1.0.0`, `2.1.0-beta.1`) | It is the plugin's version; `1.0` is refused (see § 3) |
| Build against | The minor version of the `ni` that loads it, never a newer one (before 1.0 a minor release may change Core's binary contract) | See [12. Pitfalls](#12-pitfalls-and-troubleshooting) |
| Private dependencies | Normal package references; publish them next to the plugin | Each plugin assembly has its own load context that resolves them from its folder |

A project reference inside the NetworkInspector repository looks like this (the sample plugin uses it):

```xml
<ProjectReference Include="..\..\NetworkInspector.Plugins\NetworkInspector.Plugins.csproj" Private="false" />
```

`Private="false"` stops only the copy of the referenced project itself; the build may still copy
`NetworkInspector.Core.dll`, `NetworkInspector.Settings.dll`, `NetworkInspector.Limits.dll`, and
`NetworkInspector.Values.dll` into the output folder. That is harmless: the loader always gives a plugin the application's
copy of every assembly the application ships (see [10. Failures and isolation](#10-failures-and-isolation)). Do not ship
them.

**What the inventory holds.** `NetworkInspector.Licensing.Build` writes one entry for the plugin itself (kind `plugin`,
from `PackageLicenseExpression`, `Copyright`, and the version) and one entry of kind `pluginDependency` for every package
and project the plugin ships, each with license, holder, and text. A project reference with `Private="false"` is provided
by the host at run time: it and its closure are left out of the plugin's inventory, because the user accepts them with the
application's inventory. The build package leaves out only such project references; with the contract as a package
reference the contract's packages may appear as dependencies of the plugin. A package whose license, holder, or text the
build cannot determine fails the build with `NILIC001`; state its facts in `licenses.overrides.json` (see
[7. Build, publish, and distribute](#7-build-publish-and-distribute)).

The namespaces a plugin usually imports:

| Namespace | Holds |
| --- | --- |
| `NetworkInspector.Plugins` | `IPlugin`, `IPluginBuilder`, registrations, `PluginError` |
| `NetworkInspector.Plugins.Abstractions` | `[PluginEntry]`, `[PluginRequiresHost]`, `SemanticVersion`, `IPluginContext`, `IPluginLog` |
| `NetworkInspector.Core.Interfaces` | `IProtocol`, `IStackBuilder`, `IFrameSource`, `IFrameListener`, `IPacketListener`, … |
| `NetworkInspector.Core.Settings` | `SettingScope` |
| `NetworkInspector.Settings` | `SettingsRegistrar`, `Setting`, `ReadOnlySettingsManagerView`; limits as settings use `NetworkInspector.Limits` |
| `NetworkInspector.Core.Protocols`, `.Fields`, `.Ids`, `.Errors` | `ParseResult`, `ParseContext`, `MutField`, `FieldValue`, `FieldType`, `ProtocolId`, `FieldId`, `ParseError` |
| `NetworkInspector.Core` | `Frame`, `Packet`, `LazyString`, `FrameInterfaceRegistry` |

## 3. Entry point and identity

The scan finds a plugin by its entry class and reads its identity from metadata, without loading the assembly. An entry
class:

- is `public`, not `abstract`, not generic, and not nested in a generic type;
- has a `public` parameterless constructor;
- carries `[PluginEntry(name, uiName, description)]`;
- lists `IPlugin` in **its own** interface list. A class that only inherits `IPlugin` from a base class is not found,
  because the scan reads the metadata of the class itself and does not walk base types. List the interface again:
  `public sealed class MyPlugin : MyPluginBase, IPlugin`.

One assembly may hold several entry classes; they load in the ordinal order of their full type names. Each of them is a
plugin of its own with its own `[PluginEntry]`, and all of them share the assembly's version and license inventory.

```csharp
[PluginEntry("My.Hello", "Hello plugin", "Hello protocol on UDP 40100.")]
[PluginRequiresHost("0.22.0", MaximumExclusive = "0.23.0")]
public sealed class HelloPlugin : IPlugin
```

| Value | Rule | Unique |
| --- | --- | --- |
| Name | 1 to 256 characters of dot-separated identifiers of letters, digits, and underscores (`My.Hello`, `Acme.Can_Tools`). It names the plugin's data folder and is the key of its rows. | Yes, ignoring case |
| UI name | 1 to 100 characters without control characters, the rule that protocol and field UI names follow | No: two plugins may show the same UI name |
| Description | At most 1,000 characters; no control characters except line breaks | No |
| Version | The assembly's informational version without the `+build` suffix; it must be a semantic version (SemVer 2.0: `1.2.0`, `2.0.0-rc.1`) | — |
| Required host | Optional `[PluginRequiresHost(minimum, MaximumExclusive = maximum)]`: the host versions the plugin runs on, a minimum and optionally an exclusive maximum, both semantic versions | — |
| Kinds | Every plugin interface the class lists: `IPlugin` is the kind `networkinspector` | — |

The host's version is the application's own semantic version: for `ni` the version of `ni` itself. A plugin that needs
another host version is listed `skipped` and its assembly is not loaded; choose the range your plugin was built and
tested for.

**One plugin per name.** When several files carry one name, the scan decides which one loads, before any code runs:

1. A file that does not fit the host (or whose version is not a semantic version) is listed `skipped` first and never
   hides one that fits.
2. A built-in plugin always wins: a file with a built-in's name is `skipped: a built-in plugin has this name`.
3. Of the rest the highest semantic version wins: a higher major first, then a higher minor, then a higher patch; a
   pre-release ranks below its release.
4. The same version found twice keeps the first in load order.

Every loser is a row of its own that names the winner (`superseded by My.Hello 2.0.0 at …` or `the same version was found
first at …`). Choose a name with your organization as the first part.

**No code runs before acceptance.** The scan reads the attribute, the informational version, and the embedded license
inventory with metadata readers; it never loads the assembly or runs a static constructor. The application lists the
plugins and their licenses first, and only `LoadAsync` loads an assembly and constructs the entry class.

Keep the constructor cheap and free of side effects: the loader calls it on a pool thread, bounded by
`plugins.callTimeout`. Do the real work in `Configure` and `StartAsync`.

## 4. Contributions

`Configure(IPluginBuilder builder)` declares everything the plugin contributes. The builder only stages the
contributions; they become visible after every plugin was configured, and only when the plugin's commit succeeds. Using
the builder after `Configure` returned throws `InvalidOperationException`.

| Builder call | Contributes | Core type behind it |
| --- | --- | --- |
| `AddStackContribution(Action<IStackBuilder>)` | Protocols, fields, port registrations, heuristic parsers, post-parsers, reassembly, protocol settings | `IStackBuilder` |
| `AddSettings(SettingScope, Action<SettingsRegistrar>)` | Application or profile settings of the plugin | `SettingsRegistrar` |
| `AddSource(SourceRegistration)` | A source kind | `IFrameSource` |
| `AddFrameExporter(ExporterRegistration<IFrameListener>)` | An export format that writes frames | `IFrameListener` |
| `AddPacketExporter(ExporterRegistration<IPacketListener>)` | An export format that writes parsed packets | `IPacketListener` |

### 4.1 Stack contributions

A stack contribution is a callback that receives the Core `IStackBuilder` of every stack the application builds: one
per run of `ni convert --filter` or `ni export`, and once more for every probe the loader runs. It registers exactly what
a built-in protocol registers. Rules:

- **Stateless or thread-safe.** The callback may run more than once and on any thread. Create new protocol objects in
  every call, as the quick start does; never keep a protocol instance in a static field.
- **Built-ins come first.** The standard protocols are registered before any external plugin, so the tables they own
  (`udp.port`, `tcp.port`, `tcp.heuristic`, `ethertype`, …) already exist when your callback runs.
- **Prefer the deferred form for foreign tables.** `WhenProtocolTableRegistered("udp.port", …)` registers at once when
  the table exists and as soon as it appears otherwise, so your plugin does not depend on the registration order and a
  stack without UDP simply gets no port registration. `RegisterParserInU64TableByName("udp.port", …)` also works when the
  table exists, and throws when it does not.
- **Names are global.** Protocol, field, and table names share one name space with every other plugin. Prefix them with
  your protocol name (`hello`, `hello.kind`).

The [protocol chapter](protocols.md) explains protocols, fields, heuristic parsers, and post-parsers in detail.

### 4.2 Sources

A source kind opens a Core `IFrameSource`. The registration has three parts: metadata, option settings, and a factory.

```csharp
public static SourceRegistration Registration { get; } = new(
    Kind: "SampleGen",                      // [A-Za-z][A-Za-z0-9_.-]*, unique ignoring case
    UiName: "Sample generator",
    Description: "Generates Ethernet/IPv4/UDP or TCP frames carrying the NIS1 sample payload.",
    FileExtensions: [],                     // ".xyz" entries pick this kind for a bare path; empty for generators
    AllowsMultipleFiles: false,             // true: several files, one source per file
    RegisterOptions: RegisterOptions,
    Create: TryCreate);

public static void RegisterOptions(SettingsRegistrar options)
{
    options.RegisterI64Setting("count", "Frames", "", 100, min: 0, max: int.MaxValue,
        description: "Number of frames to generate.");
}

public static bool TryCreate(SourceRequest request, [NotNullWhen(true)] out IFrameSource? source,
    [NotNullWhen(false)] out PluginError? error)
{
    source = null;
    if (request.Paths.Count != 0)
    {
        error = new PluginError(PluginErrorCode.InvalidOption, "The sample generator reads no files.", "paths");
        return false;
    }

    long count = request.Options.GetI64Setting("count") ?? 100;
    source = new SampleFrameSource((int)count, tcp: false, port: 40000, startCounter: 0);
    error = null;
    return true;
}
```

- `TryCreate` returns the source **not started**; the application starts it.
- Every expected failure (missing or unreadable file, wrong format, an option combination that cannot work) is a
  returned `PluginError` with a `PluginErrorCode` and the name of the option at fault (`paths` for the file list). Never
  throw for them: `ni` prints the message as one line and maps the code to its exit code. A throw means a bug in the
  plugin and is reported as such.
- `TryCreate` may run concurrently; keep no unsynchronized shared state.
- A request carries **one** path for file kinds. With `AllowsMultipleFiles` the application creates one source per file.
- The source may implement more Core interfaces, and the application uses them when present:
  `IRandomAccessFrameSource` (frames by id), `IFrameSourceStatistics` (counters), and `IErrorTolerantFrameSource`
  (skip damaged records instead of stopping).

### 4.3 Exporters

An export format creates a Core listener for one export. Frame formats (`AddFrameExporter`) receive raw frames and work
in `ni convert`; packet formats (`AddPacketExporter`) receive parsed packets and work in `ni export`.

```csharp
public static ExporterRegistration<IPacketListener> Registration { get; } = new(
    Format: "SampleText",                   // same name rule as source kinds, unique across all formats
    UiName: "Sample text",
    Description: "One line per sample packet: id, counter, gear, speed.",
    FileExtension: ".sampletxt",            // empty for formats that write a directory
    RegisterOptions: static options =>
        options.RegisterBoolSetting("includeHeader", "Header line", "", true, "Write the column header line."),
    Creation: ExporterCreation.ForStreams<IPacketListener>(TryCreate));
```

- The application prepares the output before the creation runs: it resolves the path, checks the folder, and decides about
  `--overwrite`. A format that writes forward receives `StreamExportRequest.Target`, an `IExportTarget` that hands out one
  write-only stream per entry: a single-file format opens `ExportEntryName.Main`, a dataset format one named entry per
  file. The format never sees a path. A format whose library opens the file itself (DuckDB) registers
  `ExporterCreation.ForFile` and receives `FileExportRequest.FilePath`, the prepared full path.
- `Stack` of the request is the stack that parsed the packets; resolve field ids by name there once, not per packet.
- `ExpectedItemCount` of the request is for progress only, never a stop condition.
- **No partial output.** A listener that is disposed without `OnFinish` leaves nothing behind that looks complete: a format
  that writes through a target leaves the removal to the host, which owns the target; a format that opens a file itself
  deletes its file itself, or the host deletes the path afterwards. A run that ends early (an error or Ctrl+C) therefore
  never leaves a truncated file that looks complete.
- Statistics and progress come from the Core interfaces `IExporterStatistics`, `IExportByteProgress`, and
  `IErrorTolerantExporter` when the listener implements them.

## 5. Options and settings

### 5.1 Options of sources and exporters

Options are settings of the settings library (`NetworkInspector.Settings`). `RegisterOptions` registers them into a **fresh** `SettingsManager` per request, in group
`""`, with Core names, types, bounds, defaults, and enumeration values. Core parses and checks every option text before
your factory runs, so the factory only reads values that are already valid, and every application gives the same
messages for the same mistakes.

On the command line the options follow the kind or format after a colon:

```bash
ni export "SampleGen:count=10,transport=tcp" -o out.sampletxt -f "SampleText:includeHeader=false"
```

```text
Unknown option 'cout'; did you mean: count?
```

| Registrar method | Value type |
| --- | --- |
| `RegisterBoolSetting` | `true` / `false` |
| `RegisterI64Setting`, `RegisterU64Setting`, `RegisterF64Setting` | Numbers with optional `min` and `max` |
| `RegisterStringSetting` | Text |
| `RegisterBytesSetting` | Hex bytes (`0A1B`) |
| `RegisterEnumSetting` | A name from `EnumSettingMetadata.FromPairs([("udp", 0), ("tcp", 1)])` |
| `RegisterBoolArraySetting`, `RegisterI64ArraySetting`, `RegisterU64ArraySetting`, `RegisterF64ArraySetting`, `RegisterStringArraySetting` | Lists, as JSON (`[1,2]`) or comma lists |

### 5.2 Plugin settings

`AddSettings(SettingScope.Application | SettingScope.Profile, register)` adds settings that users change with
`ni settings` and that the plugin reads from its context.

| Scope | Stored in | Read through |
| --- | --- | --- |
| `Application` | `<settings base>/application/` | `IPluginContext.ApplicationSettings` |
| `Profile` | `<settings base>/<profile>/` | `IPluginContext.ProfileSettings` (the `--profile` of the run) |

- **A new `Setting` per call.** The action runs once per settings manager of that scope, and one `Setting` instance
  binds to the first manager that registers it. The registrar methods create a new instance each time, so calling them
  inside the action is always right.
- **Unique names.** Setting names share one name space with every plugin and the application. A name that is already
  registered fails the second plugin at its commit. Prefix the names with your protocol or plugin name.
- **`SettingScope.Session`** is refused with `ArgumentOutOfRangeException`: session settings belong to the application.
- **Protocol settings** that change how a protocol decodes are registered inside the stack contribution instead, like
  the built-in protocol settings (`tcp.relative_sequence_numbers`).
- **Values survive a missing plugin.** When a stored value belongs to a plugin that is not loaded, `ni settings list`
  shows it as `(not loaded)` and it stays editable as JSON; nothing is deleted.
- **Sparse storage.** Only values that differ from the default are stored, so changing a default in a new plugin version
  reaches every user who did not choose a value.

```bash
ni settings list --group hello
ni settings set hello.greeting "Good morning"
ni settings reset hello.greeting
```

## 6. Lifecycle

```mermaid
flowchart TD
  A[Scan: metadata only] --> B[Load entry types in load order]
  B --> C[Configure every plugin]
  C --> D[Commit contributions]
  D --> E[Application composed]
  E --> F[StartAsync in load order]
  F --> G[Run: stacks, sources, exports]
  G --> H[Stopping token cancelled]
  H --> I[StopAsync in reverse order]
```

| Phase | What runs | Bound |
| --- | --- | --- |
| Load | Constructor and `Configure`, each on a pool thread | `plugins.callTimeout` (default 120 s); keep them cheap |
| Configure | `Configure` once per kind for every plugin in load order, then the commit of each plugin | `plugins.callTimeout`; declare, do not work |
| Start | `StartAsync(IPluginContext, CancellationToken)` in load order | `plugins.startTimeout` (default 120 s) |
| Run | Stack contributions, source and exporter factories, `SettingsApplied` | per call |
| Stop | `Stopping` is cancelled, then `StopAsync` in reverse load order | `plugins.stopTimeout` (default 60 s) |

- **Load order.** Built-in plugins first, then the plugin assemblies in ordinal order of their full paths (so the order
  never depends on how a file system enumerates a folder), and inside one assembly the entry classes in ordinal order of
  their full type names. Do not rely on another external plugin being loaded before yours.
- **`StartAsync`** gets the context of the run: `PluginName`, `Log`, `DataDirectory`, `ApplicationSettings`,
  `ProfileSettings`, the event `SettingsApplied`, and the token `Stopping`. The default implementation does nothing.
  Long work does not belong here: the start is bounded, and `ni` waits for it before the command runs.
- **`StopAsync`** runs while the application still exists; release what you created. The default does nothing.
- **Closing work** (a base application, `AddClosingWork(name, work)` on the builder) runs before all of this when the
  application ends, however it ends (Exit, `app.exit`, the window's close, Ctrl+C): the jobs, the settings, the UI state, and
  the commands are still usable then. Each piece is bounded by `app.closingWait` (default 5 s); keep it short, and observe its
  token (§ 10).
- **Every `ni` command is one run.** `ni export` loads, starts, runs, and stops the plugins; the next command loads them
  again. A plugin keeps nothing in memory between commands; use `DataDirectory` for files that must survive.
- **Time limits are application settings:** `ni settings set plugins.startTimeout 30s --scope application`.
- **Plugins cannot be unloaded** while the process runs; a changed `plugins.paths` takes effect at the next start.

The context in detail:

| Member | Use |
| --- | --- |
| `Log` | `Info`, `Warning`, `Error(text, exception)`. `ni` writes each entry as one line `<level> <plugin>: <text>` to the error output and to `logs/ni.log`; control characters become spaces, an exception adds its type and message, never its stack trace. Never log secrets or personal data. |
| `DataDirectory` | `<settings base>/plugins-data/<storage name>/`, created when the context is made. When that failed, reading the property throws `IOException` with the reason; only your plugin fails then. The storage name is the plugin name, shortened with a hash when it is too long for a folder name. |
| `ApplicationSettings`, `ProfileSettings` | Read-only views, including your own settings |
| `SettingsApplied` | Raised after application or profile settings were applied |
| `Stopping` | Cancelled when the shutdown starts, before `StopAsync` |


## 7. Build, publish, and distribute

```bash
# Build: enough for a plugin without dependencies; embeds the license inventory.
dotnet build My.Hello.csproj -c Release

# Publish: copies private dependencies and the deps.json next to the plugin.
dotnet publish My.Hello.csproj -c Release -o dist/My.Hello
```

A distributable plugin is **one folder** with:

- the plugin assembly (`My.Hello.dll`) with its embedded license inventory `NetworkInspector.Licenses.json`;
- its private dependencies and, when it has them, its `My.Hello.deps.json` (the loader reads it to resolve them,
  including native libraries);
- nothing from NetworkInspector: the application's copies of the contract, Core, and every other assembly the
  application ships always win.

**Overrides.** When a package of the plugin's closure does not state its license, holder, or text, the build stops with
`NILIC001 <name> <version>: … unknown`. Put one entry per refused package into `licenses.overrides.json` next to the
project, with the facts from the package's own repository, and the license text into `licenses/` next to it:

```json
{ "formatVersion": 1, "overrides": [ { "name": "Some.Package", "version": "1.2.3",
  "license": "MIT", "holder": "Copyright (c) Some Author", "textFile": "licenses/Some.Package.txt", "link": null } ] }
```

An override holds for its exact version; a new version of the package must be checked again. The format and every error
code are in the [`NetworkInspector.Licensing.Build` README](../../NetworkInspector.Licensing.Build/README.md#overrides).

Give every plugin its own folder and list it. A folder in `plugins.paths` contributes the `.dll` files directly inside it,
not those in its subfolders; list each plugin folder as its own entry, and list as many folders and files as you need.

## 8. Register and check the plugin

`plugins.paths` is an application setting: a list of folders and files. It is empty by default, so `ni` loads no foreign
code until you add a path.

```bash
ni settings set plugins.paths /opt/ni-plugins --scope application
ni settings set plugins.paths "/opt/ni-plugins,/home/me/dev/My.Hello/bin/Release/net10.0" --scope application
ni plugins list
ni plugins list --json
```

- A folder in `plugins.paths` contributes the `.dll` files directly inside it, not those in its subfolders; list each
  plugin folder as its own entry, and list as many folders and files as you need. A listed file is inspected directly.
- A relative folder given on the command line is stored as a full path. A relative entry written into the settings file
  by hand is reported once and ignored, because it would mean a different folder for every working directory.
- The **scan** reads only metadata. It never loads or runs an assembly to find out whether it is a plugin. Its results
  are cached per file in `<settings base>/plugin-scan-cache.json`, keyed by path, length, and last write time, so an
  unchanged folder costs almost nothing at the next start.

The first line of `ni plugins list` is the scan summary; every further line is one plugin:

```text
Pre-scan: 2 candidate files, 1 inspected, 1 from cache, 2 plugin assemblies, 27.8 ms
My.Hello  1.0.0  -  networkinspector  Loaded  -  /opt/ni-plugins/hello/My.Hello.dll  MIT  load 6.0 ms  Protocol 1, Setting 1
```

| Column | Meaning |
| --- | --- |
| Name, version, required host | From `[PluginEntry]`, the assembly's informational version, and `[PluginRequiresHost]` (`-` without one) |
| Kinds | `networkinspector` for every plugin of this guide |
| State | `Loaded`, `Failed` (the reason column says why), or `Skipped` (the reasons of [§ 10](#10-failures-and-isolation); its assembly is not loaded) |
| Path, license, load time | Where it came from, its own license from its embedded inventory (`not stated` without one), and how long load, configure, and commit took |
| Contributions | Counts per kind: `Protocol`, `Heuristic`, `PostParser`, `Reassembly`, `Setting`, `Source`, `Exporter` |

`ni plugins list --json` writes the same rows as objects: `name`, `uiName`, `description`, `version`, `requiresHost`,
`kinds`, `entryType`, `state`, `reason`, `path`, `builtIn`, `license`, `loadMs`, `dependencies` (the `pluginDependency`
entries of the inventory with `name`, `version`, `license`, `holder`, and `link`), and `contributions` grouped by kind.

## 9. Use the plugin from `ni`

| Contribution | Where it appears |
| --- | --- |
| Protocol and fields | Decoded in `ni export`; usable in `--filter`, in CSV `columns`, in every packet format |
| Source kind | An input spec `kind:key=value,…` of `ni convert` and `ni export`; a bare path with one of its `FileExtensions` |
| Frame format | `-f <format>` of `ni convert` |
| Packet format | `-f <format>` of `ni export` |
| Settings | `ni settings list|get|set|reset` |

```bash
ni convert "SampleGen:count=200" -o sample.pcapng
ni export sample.pcapng -o slow.csv -f "csv:fields=sample.counter;sample.speed,text=false,repr=false" --filter "sample.speed == 254"
ni export "SampleGen:count=5" -o sample.sampletxt -f SampleText
```

A frame format given to `ni export`, or a packet format given to `ni convert`, is refused with a line that says which
kind of format it is.

## 10. Failures and isolation

A plugin is trusted in-process code, but one broken plugin must never stop the application or another plugin.

**Scan rows** (metadata only; the assembly is not loaded):

| Row | State and reason |
| --- | --- |
| A configured path does not exist | `Failed`: `Configured plugin path not found.` |
| A file holds no plugin entry type | `Skipped`: `not a plugin assembly` |
| An entry type without `[PluginEntry]` | `Skipped`: `Entry type '…' implements a plugin interface but has no [PluginEntry].` |
| An invalid name, UI name, or description | `Skipped`: `invalid [PluginEntry]: ` and the broken rule, for example `the name 'Bad Name' is not 1–256 characters of dot-separated identifiers (letters, digits, underscores)`, `the UI name '…' is not 1–100 characters without control characters`, `the description holds 1001 characters; the most is 1000` |
| A version that is not semantic | `Skipped`: `version '1.0' is not a semantic version` |
| A host requirement that is not met | `Skipped`: `needs Network Inspector 2.0.0 or newer, this is 0.22.0` (or `… older than …`, `… or newer and older than …`) |
| A built-in has the name | `Skipped`: `a built-in plugin has this name` |
| A higher version of the name exists | `Skipped`: `superseded by <name> <version> at <path>` |
| The same version was found earlier | `Skipped`: `the same version was found first at <path>` |
| Only kinds this application does not define | `Skipped`: `needs plugin kind other, which Network Inspector does not define` |
| Metadata above `plugins.metadataSize` | `Failed` with the limit sentence naming the key |
| An unreadable license inventory | `Failed`: `license inventory unreadable: …` |

**Load rows** (after acceptance):

| What goes wrong | What happens |
| --- | --- |
| An assembly cannot be loaded | That plugin is `Failed`; the others load |
| The plugin references an application assembly (contract, Core, framework) in a newer version than the application has | `Failed` before any of its code runs; the reason names the assembly and both versions |
| The constructor or `Configure` throws | `Failed`; none of its contributions is published |
| The constructor or `Configure` does not return within `plugins.callTimeout` | `Failed` with the sentence naming the limit; the call is abandoned and nothing of the plugin is published |
| `Commit` or `Discard` called by the plugin inside `Configure` | `Failed`; the reason says that `Commit` (or `Discard`) is the application's call; nothing is published |
| A registration breaks a rule (invalid name, a name another plugin registered, an extension without `.`) | `Failed` at its commit; nothing of it is published |
| `StartAsync` throws or exceeds `plugins.startTimeout` | `Failed`; one error line names the plugin and the setting; its sources and formats are refused with `plugin <Name> failed to start`; it is not stopped later |
| `StopAsync` exceeds `plugins.stopTimeout` | One error line; the shutdown continues |
| A source or exporter factory returns a `PluginError` | One precise line and the matching exit code |

**Calls after the start are guarded.** The application calls plugin code through a guard: an exception is caught and
reported once per contributor naming the plugin; a call that does not return within `plugins.callTimeout` is abandoned
(a command answers `Failed`, a contribution shows as not available) and the caller goes on; a plugin whose abandoned calls
reach `plugins.abandonedCalls` (default 8) is marked `Failed` and its contributions are disabled. The rule for authors:
**a command returns promptly; long work is a job.** Never block a callback on I/O, a lock held elsewhere, or a user.

For a command your plugin registers, the handler and its validator both run under this guard. At the bound the token in
`CommandContext.Cancellation` is cancelled, so a handler that checks it ends its abandoned work early. The answer of a hung
command is `Failed` with `<command> did not answer within <n> s: <UI name> may be stuck`; the next command of its queue runs
at once. A disabled plugin stays disabled until the application restarts: its commands answer
`plugin <UI name> is disabled: <reason>` without running, and commands of the base and of other plugins are not affected.
Do not write `async void` methods and do not start threads whose exceptions nobody observes: those faults end the process
(§ 11).

In a base application (`BasePluginBuilder`), these are the calls into your code and what the application sees when one
fails (Sync: the delegate list of `BasePluginBuilder`):

| Your code | Runs | When it throws or hangs |
| --- | --- | --- |
| Command handler (`AddCommand`) | On a pool thread, bounded by `plugins.callTimeout` | The command answers `Failed`; its queue goes on |
| Command validator (`validate:` of the definition) | Before the command is queued, bounded the same way | The command answers `Failed`; the handler never runs |
| Status field reader (`AddStatusField`) | Side by side with the other plugin fields, bounded; not restarted while busy | The field shows a problem; the other fields answer |
| Settings registration (`AddSettings`) | On a scratch manager when you call `AddSettings` (to list its groups as contributions) and again at commit, then on every manager of its scope (a new profile, a new instance); not bounded, because it writes into the live settings and an abandoned call would keep changing them, so it must return promptly | At commit: your plugin fails, nothing is published. Later: your plugin is disabled |
| `SettingsApplied` handler (`IPluginContext`) | On a pool thread, bounded by `plugins.callTimeout`; the apply does not wait for it | One Error per contributor; the next handler runs |
| Page availability (`AddPage`) | On a pool thread, bounded by `plugins.callTimeout`, at most one call per page at a time; the menu and commands read the last finished answer (available until the first one) | The page is not available with a reason; one Error |
| Popup answer and parameters checks (`AddPopupType`) | On a pool thread for `ui.popup.answer` and `ui.popup.open`, bounded by `plugins.callTimeout` | The answer or the open is `Failed`, an open popup stays open; one Error |
| Close-impact provider (`AddCloseImpact`) | Side by side with the other plugins' providers when the application closes, bounded by `plugins.callTimeout` | Its lines are left out |
| Closing work (`AddClosingWork`) | First when the application ends, after the application's own closing work, one piece after another on a pool thread, bounded by `app.closingWait` (default 5 s; its token is cancelled at the limit); not run for a disabled plugin | A throw is one Error naming the piece; an overrun is one Warning naming the piece, the limit, and its key, and the piece is left; the shutdown goes on |
| Action parameters and check (`AddAction`) | On the caller's thread when the actions of a subject are read (a menu opens); not bounded, so they must return promptly | The action is left out; one Error per function |
| `StartAsync` / `StopAsync` | In load order / reverse load order, bounded by `plugins.startTimeout` / `plugins.stopTimeout` | A failed start disables your plugin, and its reason keeps your message (`plugin <name> failed to start: StartAsync failed: InvalidOperationException: missing setting x`); a failed stop is one Error and the shutdown goes on |

Views (pages, widgets, popups) run in their window inside an error boundary: a throw shows a fault card, but a view that
blocks its renderer is not abandoned, so keep render work short. Validators and choice lists of your settings run inside the settings library on the thread of the `settings.*` command: a
throw there answers `Failed`, but nothing bounds a hang, so they must return promptly (bounding them would need an
asynchronous settings library).

A throwing call gives one Error per contributor, for example `plugin Throwing Command Plugin` with `throwing.fail failed: …`;
later faults of the same contributor only count. To find the cause of such a fault in a base application, step by step from the
Error to the stack trace in the log file, follow the [debugging guide](../guides/debugging.md). Your contributions become visible only when every configure call of your
plugin succeeded; a builder that you commit yourself inside `Configure` fails your plugin.

Every plugin assembly gets its own collectible load context. Assemblies that the application already has (the shared
framework, the contracts, Core, and every library `ni` ships) always come from the application, matched by name, so
contract types have exactly one identity. Other dependencies resolve from the plugin folder, through its `deps.json`
first. Two plugins may therefore ship different versions of the same private library. A plugin built against the same or
an older version of an application assembly runs with the application's copy as long as that assembly kept its binary
contract (before 1.0 a minor release may change it, which the loader does not detect, so rebuild per minor version); one
built against a newer version is refused at load with both versions in the reason, because a reference never binds to a
lower version.

## 11. Security

- **Metadata only before acceptance.** Until the person accepts the licenses of this start, the application reads only
  metadata: the entry attribute, the version, and the license inventory. No plugin assembly is loaded for execution, no
  constructor and no static constructor runs. The metadata read is bounded by `plugins.metadataSize` (default 4 MiB), so
  a crafted file cannot make the scan read without end.
- **After loading, plugins are trusted in-process code.** A plugin runs with your rights; it can do whatever `ni` can do.
  Add only folders whose content you trust, and keep them writable only for you. This is why `plugins.paths` is empty by
  default: loading foreign code is an explicit opt-in.
- **What the guard cannot contain.** Guarded calls catch exceptions and abandon calls that hang, but some faults end the
  whole process: an exception on a thread the plugin created itself, an exception in an `async void` method, a stack
  overflow, and out-of-memory. The load context of every plugin assembly is named `Plugin:` followed by the plugin file's
  name without `.dll` (`Plugin:My.Hello`), so a host's handler of unhandled exceptions can name the plugin in its last
  error line.
  A base application does this: the process ends with one line on standard error, `Unhandled exception, the application
  ends now: <type>: <message>. Code of plugin <UI name> (<name>) is on the failing stack.`, and the same line is the last
  `Error` line of its log file.
- **Why not a separate process.** One process per plugin would contain these faults too, but every contribution would
  cross a process boundary, and the plugin contract passes delegates and live objects (stack builders, listeners) that do
  not cross one. App domains, the older in-process boundary, do not exist on .NET. The residual risk above is documented
  instead ([decision record](../decisions/plugin-in-process.md)).
- **Captures are untrusted input.** A protocol parses bytes from files of unknown origin. Check every length against the
  data you have before you read (`ParseError.InsufficientDataWithInfo`), never trust a length field to allocate memory,
  and bound every loop by the data, not by a count from the wire.
- **Logs are shared.** Plugin log lines reach the console and `logs/ni.log`; never log secrets, credentials, or personal
  data from the traffic.
- **Stored widget states are untrusted input.** A widget type of a base application is plain (`WidgetType<TState>`: its state is
  never stored) or persistent (`PersistentWidgetType<TState>` with a `stateVersion`: its state is stored in `ui-state.json`, a
  file a person can edit). The `Restore` step of a persistent type gets the stored version and text: read the text strictly
  (`BaseJson.Options`), check every value as at any trust boundary, convert an older version, and answer
  `WidgetRestore.Refused<TState>(reason)` for anything else. A refusal or a throw costs only that widget (its default state and one
  Warning naming it and the reason), but a hang holds the dashboard's command queue, so return promptly. Your widget types
  register when your plugin is committed, after the base read the file: the base keeps their stored states until then and runs
  your `Restore` for them right after the plugins load, before any plugin starts, in one dashboard change
  (`dashboard.restoreKept`). The restore contract:
  [BaseApp README § Dashboard and widgets](../../NetworkInspector.BaseApp/README.md#dashboard-and-widgets).
- **An exported layout leaves the machine; your widget decides what goes with it.** A person exports the dashboard as a layout
  document (`dashboard.export`, a file or the clipboard) and passes it to a colleague; it carries the state of every persistent
  widget and your plugin's unique name, so the colleague learns which plugin a missing widget needs. Give a persistent type an
  `Export` step (`Export = state => state with { LocalPath = null }`) that leaves out what must not travel: paths of this machine,
  caches, secrets. Without one the whole state travels. A throwing step, or one that answers null, refuses the whole export rather
  than send what it meant to strip. An imported document reaches your `Restore` step like a stored layout, as untrusted input from
  another person: [Core README § Layout document](../../NetworkInspector.BaseApp.Core/README.md#layout-document).

## 12. Pitfalls and troubleshooting

| Symptom | Cause | Fix |
| --- | --- | --- |
| The plugin does not appear at all | The class lists `IPlugin` only through a base class, is not public, or the folder is not in `plugins.paths` | List `IPlugin` on the entry class itself; check `ni settings get plugins.paths` |
| The plugin does not appear although its folder is listed | It lies in a subfolder of the listed folder; folders are searched non-recursively | List the plugin's own folder |
| `Skipped: version '1.0' is not a semantic version` | The informational version has two parts | Set `<Version>1.0.0</Version>` |
| `Skipped: superseded by …` | A higher version of the same name is in another listed folder | Remove the older copy, or keep it if that is intended |
| The plugin lost its data after a rename | The data folder is named after the plugin name | Keep the name; move the folder `plugins-data/<old name>` by hand |
| License `not stated` | The plugin was built without `NetworkInspector.Licensing.Build` | Add the package and rebuild |
| `NILIC001 …: license unknown` at build | A package of the closure states no license | Add an override entry (§ 7) |
| `The plugin was built against NetworkInspector.Plugins 0.23.0.0, but this application provides 0.22.0.0; …` | The plugin was built against a **newer** NetworkInspector (or .NET) version than the running `ni`; a reference cannot bind to a lower version, so the plugin is refused before any of its code runs | Build against the version of the `ni` you run or an older one, or update `ni` |
| `Entry type '…' does not implement the loaded plugin interface …; the plugin ships its own copy of the contract.` | The plugin loads its own copy of the contract | Remove the contract from the plugin folder; use `ExcludeAssets="runtime"` or `Private="false"` |
| A setting registration fails the plugin | The setting name exists already | Prefix setting names with your plugin or protocol name |
| Values of the protocol are missing in some runs | The protocol instance is shared between stacks, or the stack contribution keeps state | Create fresh objects inside the callback |
| A change of `plugins.paths` has no effect | The value is read at start | Run the next command |
| A changed DLL is not picked up | The file has the same length and modification time as before | Rebuild, or delete `plugin-scan-cache.json` |
| A static constructor throws | It runs when the type is first used, possibly on another thread | Avoid work in static constructors |
| A base application ends with `Unhandled exception, the application ends now: … Code of plugin <UI name> … is on the failing stack.` | A thread your plugin started, or an `async void` method, threw; no guard can contain that in one process (§ 11) | Catch inside the thread or the method, or use a job or a `Task` the base observes |

## 13. Walkthrough: `Sample.Protocol`

[`samples/Sample.Protocol`](../../samples/Sample.Protocol/README.md) uses every part of the contract. Read the files in
this order:

| File | Shows |
| --- | --- |
| [`Sample.Protocol.csproj`](../../samples/Sample.Protocol/Sample.Protocol.csproj) | The version, the host-provided contract reference, and the embedded license inventory |
| [`SampleProtocolPlugin.cs`](../../samples/Sample.Protocol/SampleProtocolPlugin.cs) | The entry class: `[PluginEntry]`, `Configure` with all five builder calls, the setting `sample.greeting`, `StartAsync` reading it, `StopAsync` |
| [`SampleRegistration.cs`](../../samples/Sample.Protocol/SampleRegistration.cs) | The stack contribution: protocol, deferred UDP port registration, the TCP heuristic, the post-parser |
| [`SampleProtocol.cs`](../../samples/Sample.Protocol/SampleProtocol.cs) | A hand-written `IProtocol` with three fields and a lazily formatted packet info |
| [`SampleHeuristicParser.cs`](../../samples/Sample.Protocol/SampleHeuristicParser.cs) | Recognizing the payload in TCP data on any port |
| [`SamplePostParser.cs`](../../samples/Sample.Protocol/SamplePostParser.cs) | Annotating every frame that carries the magic |
| [`SampleSource.cs`](../../samples/Sample.Protocol/SampleSource.cs), [`SampleFrameSource.cs`](../../samples/Sample.Protocol/SampleFrameSource.cs) | The source kind `SampleGen` with four options and a random-access source with statistics |
| [`SampleTextExporter.cs`](../../samples/Sample.Protocol/SampleTextExporter.cs), [`SampleTextListener.cs`](../../samples/Sample.Protocol/SampleTextListener.cs) | The packet format `SampleText` with an option, statistics, and one entry of the host's target |

Try it:

```bash
dotnet build samples/Sample.Protocol/Sample.Protocol.csproj -c Release
ni settings set plugins.paths samples/Sample.Protocol/bin/Release/net10.0 --scope application
ni plugins list
ni export "SampleGen:count=5" -o sample.sampletxt -f SampleText
ni convert "SampleGen:count=20,transport=tcp" -o tcp.pcapng
ni export tcp.pcapng -o tcp.csv -f "csv:fields=tcp.dstport;sample.counter;sample.post.magic_offset,text=false,repr=false"
```

## 14. Plugin kinds of your own application

The plugin system is generic: `ni` is one host, and Network Inspector's plugin interface is one plugin kind. Another
application defines its own kinds and loads them with the same loader:

1. Define the kind in a contract assembly the application ships: a plugin interface derived from
   `IPluginModule<TBuilder>` and a builder that implements `IPluginBuilderStage` (it stages contributions; the loader
   commits or discards it).
2. Describe it with `PluginKind<TPlugin, TBuilder>`: the kind name and a factory that creates one builder per plugin.
   Name the kind after its interface (`ISamplePlugin` → `sample`): an application that does not define the kind names it
   that way in the skip reason, because it reads only the interface's name from metadata.
3. Pass the kinds, the application name, and the application's semantic version (`HostVersion`, which
   `[PluginRequiresHost]` is checked against) in `PluginLoaderOptions`; call `PluginLoader.Scan` (metadata only), show the
   rows and licenses, then `LoadAsync`; start and stop with `PluginLifecycle`.
4. Call plugin code after the start through `PluginGuard` and `PluginCalls`.

A plugin of two kinds is configured once per kind the application defines; a plugin with only unknown kinds is skipped
naming them. Network Inspector's own kind is `NetworkInspectorPlugins.Kind(registry)` in
[`NetworkInspector.Plugins.Registry`](../../NetworkInspector.Plugins.Registry/README.md); the standard protocols, sources,
and formats are [`NetworkInspector.BuiltInPlugins`](../../NetworkInspector.BuiltInPlugins/README.md). The
[loader README](../../NetworkInspector.Plugins.Loader/README.md) shows the sequence: register the plugin settings and
limits, scan, load, build stacks with the registry, start, run, stop.

An application on the base ([NetworkInspector.BaseApp](../../NetworkInspector.BaseApp/README.md)) keeps plugins off by
default and gets steps 2–4 once it calls `builder.EnablePlugins()`: it declares at least one kind on the returned setup,
and the base scans, shows, loads, starts, guards, and stops its plugins.

### 14.1 Define the kind

The contract assembly holds the interface and the builder; a base builder derives from `WebPluginBuilder`, so a plugin
contributes commands, settings, pages, popups, widgets, and close impact lines through it. From
[`samples/Sample.Application.Contract/SampleContract.cs`](../../samples/Sample.Application.Contract/SampleContract.cs):

```csharp
public interface ISamplePlugin : IPluginModule<SamplePluginBuilder>;

public sealed class SamplePluginBuilder : WebPluginBuilder
{
    public static SamplePluginBuilder Create(PluginIdentity plugin, CoreBuilderAccess core, WebBuilderAccess web) => new(plugin, core, web);
}
```

The application opts in and declares the kind once (`SampleApplication.Configure`):

```csharp
PluginSetup plugins = builder.EnablePlugins();
plugins.AddKind<ISamplePlugin, SamplePluginBuilder>("sample", SamplePluginBuilder.Create);
```

### 14.2 Write a plugin of the kind

From [`samples/Sample.Application.Plugin/SamplePlugin.cs`](../../samples/Sample.Application.Plugin/SamplePlugin.cs):

```csharp
[PluginEntry("sample.plugin", "Sample plugin", "Shows what a plugin of the sample can do.")]
public sealed class SamplePlugin : ISamplePlugin
{
    public void Configure(SamplePluginBuilder builder)
    {
        builder.AddCommand(Hello, (_, _) =>
        {
            _Messages?.Emit(MessageType.Info, string.Empty, "Hello from the sample plugin");
            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        });

        // An app menu entry: its path lies inside the plugin's own branch, which the base labels with the plugin's UI name.
        builder.AddMenuEntry(new AppMenuEntry("Say hello", LocalText.Fixed("Say hello"), Hello.Name, null, builder.Plugin.Name));
    }
}
```

The app menu then shows the branch `Sample plugin` (with the plugin badge) holding `Say hello`. A plugin path holds up to 8
submenu levels and the entry inside the plugin's branch (1 to 9 segments); a deeper entry is left out with one Error in Messages,
and the plugin keeps its other entries. The plugin never chooses the branch, so it cannot write into Application, Help, or the
application's branches. `AddMenuSubmenu(new AppMenuSubmenu("Tools", label) { Icon = …, Tooltip = … })` gives a submenu of its
branch a label, an icon, and a tooltip; the submenu shows while an entry lies under it.

An icon is a name: any icon of the bundled Lucide 1.73.0 set by its Lucide name (`plug`, `flask-conical`; the sample's Gallery
lists and searches them all), or an icon the application added. A plugin adds no icons of its own and needs none; a name no one
knows shows the neutral icon. See the [BaseApp README § Style values](../../NetworkInspector.BaseApp/README.md#style-values).

The base records every contribution with a name and an English description when you stage it, and `plugins.list` lists them
under `items`: here `command` `sampleplugin.hello` with the command's description and `menuentry` `Say hello` with
`Say hello: runs the command sampleplugin.hello`. Give titles, labels, and tooltips an English text (a `LocalText` of your own
text set counts once you added the set); the kinds and what each records are in the
[Core README § Plugin kinds](../../NetworkInspector.BaseApp.Core/README.md#plugin-kinds).

### 14.3 Build it with its inventory

The plugin project references the contract with `Private="false"` (the application provides it at run time) and states its
license kind; a private dependency is copied next to the plugin and listed in the plugin's inventory. From
[`samples/Sample.Application.Plugin/Sample.Application.Plugin.csproj`](../../samples/Sample.Application.Plugin/Sample.Application.Plugin.csproj):

```xml
<Version>1.0.0</Version>
<NiLicenseKind>Plugin</NiLicenseKind>

<ProjectReference Include="..\Sample.Application.Contract\Sample.Application.Contract.csproj" Private="false" />
<ProjectReference Include="..\Sample.Application.Plugin.Greeting\Sample.Application.Plugin.Greeting.csproj" />
```

A project outside this repository references the package `NetworkInspector.Licensing.Build` instead of `NiLicenseInRepo`.

### 14.4 Configure the plugin folder

`dotnet build samples/Sample.Application.Plugin -c Release`, then copy the files directly inside the output folder (the plugin
assembly, `Sample.Application.Plugin.Greeting.dll`, and the `.deps.json`) into one folder: each plugin folder is its own list
entry and is searched for `*.dll` directly inside, never in subfolders. Add the folder with
`settings.set {"scope":"application","key":"plugins.paths","value":"<folder>"}` (or on the Settings page), restart, and accept the
licenses: the Plugins page shows `Sample plugin` with kind `sample`, its version, and its license, and the licenses on About list
the plugin (`Sample plugin`, its package id `Sample.Application.Plugin` as tooltip) and its private dependency
(`Sample.Application.Plugin.Greeting`) right under it. The sample also ships
this plugin in its own folder ([§ 15](#15-shipping-a-plugin-with-the-application)): with your copy in `plugins.paths` the scan
keeps one copy of the same version, the first in path order, and lists the other `skipped`.

<!-- Sync: NetworkInspector.BaseApp.Tests/Docs/PluginGuideTests.cs GuidePluginBuildsLoadsAndShowsLicenses (14.3, 14.4);
samples/Sample.Application.Contract/SampleContract.cs (14.1) and samples/Sample.Application.Plugin/SamplePlugin.cs (14.2). -->

## 15. Shipping a plugin with the application

An application can ship plugins in folders of its own installation. They load by default, before the folders of
`plugins.paths`, under the same rules: each folder is searched for `*.dll` directly inside it (never in subfolders), each file is
inspected once, the license popup lists them before any of their code runs, and the host-version and name rules and the fault
containment apply as to any plugin. Declare each folder once, relative to the application's folder:

```csharp
PluginSetup plugins = builder.EnablePlugins();
plugins.AddApplicationFolder("plugins/sample");
```

- The folder must stay inside the application's folder: an empty or rooted path, a `..` segment, the application's folder itself,
  and a folder declared twice are refused at configure time with an `ArgumentException` that names the folder.
- On Windows, the application's own plugin folders are scanned regardless of `access.networkPaths`; network entries in
  `plugins.paths` are opened only while `access.networkPaths` is on at start (otherwise they appear as `failed` rows without
  contacting the share).
- A missing folder is a `failed` row, as a missing entry of `plugins.paths` is; the other plugins load.
- The Plugins page and `plugins.list` show the origin of every row: `builtIn`, `application` (an application folder), or
  `setting` (`plugins.paths`). A file both name keeps the origin `application`, because the application folders are read first.
- Copy the plugin's build output flat into the folder at build time. The sample does it with a `ProjectReference` that sets
  `ReferenceOutputAssembly="false"` and a target after `Build` that copies the plugin's output into `$(OutDir)plugins\sample\`
  ([`Sample.Application.csproj`](../../samples/Sample.Application/Sample.Application.csproj)).
- A test that hosts the application in its own process resolves the folder against the test's folder: copy the same files there
  (the UI test project does).
