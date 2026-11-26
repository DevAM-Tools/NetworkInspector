<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Contract Reference

One entry per public type of [`NetworkInspector.Plugins`](../../NetworkInspector.Plugins/README.md), the contract of the kind `networkinspector`
(and the types it uses from NetworkInspector.Plugins.Abstractions). The XML documentation of each type is the normative text; this page groups the types and shows how
they are used together. How to build a plugin: [plugin guide](guide.md).

| Group | Types |
| --- | --- |
| Entry and metadata | [`IPlugin`](#iplugin), [`IPluginModule`](#ipluginmodule), [`IPluginModule<TBuilder>`](#ipluginmoduletbuilder), [`PluginEntryAttribute`](#pluginentryattribute), [`PluginRequiresHostAttribute`](#pluginrequireshostattribute), [`SemanticVersion`](#semanticversion) |
| Licenses | [Embedded inventory](#licenses) |
| Selection | [One plugin per name](#selection) |
| Configuration | [`IPluginBuilder`](#ipluginbuilder), [`IPluginBuilderStage`](#ipluginbuilderstage) |
| Running plugin | [`IPluginContext`](#iplugincontext), [`IPluginLog`](#ipluginlog), [Calls into plugins](#calls-into-plugins) |
| Sources | [`SourceRegistration`](#sourceregistration), [`SourceCreate`](#sourcecreate), [`SourceRequest`](#sourcerequest) |
| Exporters | [`ExporterRegistration<TListener>`](#exporterregistrationtlistener), [`ExporterCreation<TListener>`](#exportercreationtlistener), [`StreamExportRequest`](#streamexportrequest), [`FileExportRequest`](#fileexportrequest), [`StreamExporterCreate<TListener>`, `FileExporterCreate<TListener>`](#streamexportercreatetlistener-and-fileexportercreatetlistener) |
| Expected failures | [`PluginError`](#pluginerror), [`PluginErrorCode`](#pluginerrorcode) |

The contract adds registrations and a lifecycle only. Sources and exporters are the Core types `IFrameSource`,
`IFrameListener`, and `IPacketListener`; options and settings are the types of the settings library (`SettingsRegistrar`,
`ReadOnlySettingsManagerView` in `NetworkInspector.Settings`) and `SettingScope` of `NetworkInspector.Core.Settings`.

## Entry and metadata

### IPlugin

Network Inspector's plugin kind (`networkinspector`): `IPlugin : IPluginModule<IPluginBuilder>` with no member of its own.
The entry class carries [`[PluginEntry]`](#pluginentryattribute) (its identity), is public, not abstract, not generic, has
a public parameterless constructor, and lists `IPlugin` in its own interface list; the scan reads it from the file's
metadata without loading the assembly. Its license inventory is embedded at build ([Licenses](#licenses)).

| Member (from `IPluginModule<IPluginBuilder>`) | Called | Bound |
| --- | --- | --- |
| `void Configure(IPluginBuilder builder)` | once, in load order, after the licenses are accepted | `plugins.callTimeout` |
| `ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)` | once, in load order, after composition; default does nothing | `plugins.startTimeout` |
| `ValueTask StopAsync(CancellationToken cancellationToken)` | once, in reverse load order; default does nothing | `plugins.stopTimeout` |

A throw from any member marks only this plugin as failed. The application calls the members sequentially; state that
stack contributions or event handlers use later must be thread-safe.

Usage:

```csharp
[PluginEntry("My.Plugin", "My plugin", "My protocol on UDP 40000.")]
public sealed class MyPlugin : IPlugin
{
    public void Configure(IPluginBuilder builder) =>
        builder.AddStackContribution(static stack => MyRegistration.Register(stack));
}
```

### IPluginModule

`interface IPluginModule` in `NetworkInspector.Plugins.Abstractions` — the lifecycle every plugin has, whatever its kinds:
`StartAsync` and `StopAsync` with default implementations that do nothing. The constructor and every `Configure` run
after the licenses are accepted, `StartAsync` in load order, `StopAsync` in reverse load order; a throw or a timeout of
any member fails only this plugin.

### IPluginModule\<TBuilder\>

`interface IPluginModule<in TBuilder> : IPluginModule where TBuilder : class, IPluginBuilderStage` — one plugin kind. An
application derives its plugin interface from it (`IPlugin : IPluginModule<IPluginBuilder>`); a plugin implements the
interfaces of the kinds it contributes to and is configured once per kind the application defines. `Configure(TBuilder)`
declares every contribution of the kind; nothing is visible before every configure call of the plugin succeeded and the
application committed it.

### PluginEntryAttribute

`sealed class PluginEntryAttribute(string name, string uiName, string description)` in
`NetworkInspector.Plugins.Abstractions` — the identity of an entry type, read from the file without loading it.

| Value | Rule |
| --- | --- |
| `Name` | 1–256 characters of dot-separated identifiers (letters, digits, underscores); compares ignoring case |
| `UiName` | 1–100 characters without control characters |
| `Description` | At most 1,000 characters; line breaks are the only control characters allowed; may be empty |

Only the name must be unique; two plugins may share a UI name or a description. A plugin that breaks a rule is listed as
skipped with the reason. Usage: see [`IPlugin`](#iplugin).

### PluginRequiresHostAttribute

`sealed class PluginRequiresHostAttribute(string minimum)` with the optional property `string? MaximumExclusive`, in
`NetworkInspector.Plugins.Abstractions` — the application versions the plugin runs on, as semantic versions. Without the
attribute the plugin runs on every version. A value that is not a semantic version, or a maximum that is not above the
minimum, lists the plugin as skipped.

Usage: `[PluginRequiresHost("2.0.0", MaximumExclusive = "3.0.0")]` reads `2.0.0 ≤ host < 3.0.0`.

### SemanticVersion

`readonly record struct SemanticVersion : IComparable<SemanticVersion>` in `NetworkInspector.Plugins.Abstractions` — a
SemVer 2.0.0 version. `TryParse` accepts three numeric parts without leading zeros, an optional pre-release of
dot-separated identifiers, and build metadata, which it drops; at most 256 characters. Numbers compare numerically, a
pre-release ranks below its release, and numeric pre-release identifiers rank below alphanumeric ones. A plugin's version
is its assembly's informational version without build metadata and must parse.

Usage: `SemanticVersion.TryParse("1.10.0", out SemanticVersion version)`; `version > new SemanticVersion(1, 9, 0)` is `true`.

## Licenses

A plugin's licenses are the inventory `NetworkInspector.Licenses.json` that
[`NetworkInspector.Licensing.Build`](../../NetworkInspector.Licensing.Build/README.md) embeds in the plugin assembly: one
entry of kind `plugin` for the plugin itself and one of kind `pluginDependency` per shipped package or project, each with
license, holder, text, and link. The scan reads it from metadata with the entry attribute; the license column of a plugin
list is the license of the `plugin` entry, `not stated` without an inventory or without such an entry. Project references
with `Private="false"` are provided by the host and left out. Reading an inventory: `LicenseInventory.TryReadEmbedded` of
[`NetworkInspector.Licensing`](../../NetworkInspector.Licensing/README.md).

## Selection

The scan admits at most one plugin per name (ignoring case), before any code runs, in this order:

1. A row that does not fit the host (`needs <application> <range>, this is <host version>`) or whose version is not a
   semantic version (`version '…' is not a semantic version`) is skipped first.
2. A built-in plugin always wins; a file of its name is skipped: `a built-in plugin has this name`.
3. Of the rest the highest semantic version wins; the others are skipped: `superseded by <name> <version> at <path>`.
4. The same version found twice keeps the first in load order: `the same version was found first at <path>`.

UI names and descriptions are free text and never unique. Enforced by `PluginSelection` and `HostRequirement` in
[`NetworkInspector.Plugins.Loader`](../../NetworkInspector.Plugins.Loader/README.md); the reasons:
[decision record](../decisions/plugin-version-selection.md).

## Configuration

### IPluginBuilder

Network Inspector's builder (`IPluginBuilder : IPluginBuilderStage`): collects the contributions of one plugin while
`Configure` runs. Every rule violation throws inside `Configure`, so the plugin fails and the application continues; using
the builder after `Configure` returned throws `InvalidOperationException`. Single-threaded.

| Member | Contributes |
| --- | --- |
| `string PluginName` | Name of the plugin being configured |
| `void AddStackContribution(Action<IStackBuilder> register)` | A callback that runs for every stack the application builds; must be stateless or thread-safe |
| `void AddSettings(SettingScope scope, Action<SettingsRegistrar> register)` | Application or profile settings; `SettingScope.Session` throws `ArgumentOutOfRangeException` |
| `void AddSource(SourceRegistration source)` | A source kind, unique ignoring case |
| `void AddFrameExporter(ExporterRegistration<IFrameListener> exporter)` | A frame format |
| `void AddPacketExporter(ExporterRegistration<IPacketListener> exporter)` | A packet format |

Format names are unique across frame and packet formats.

Usage:

```csharp
public void Configure(IPluginBuilder builder)
{
    builder.AddStackContribution(static stack => SampleRegistration.Register(stack));
    builder.AddSource(SampleSource.Registration);
    builder.AddPacketExporter(SampleTextExporter.Registration);
    builder.AddSettings(SettingScope.Application, static registrar =>
        registrar.RegisterStringSetting("sample.greeting", "Greeting", "sample", "Hello"));
}
```

### IPluginBuilderStage

`interface IPluginBuilderStage` in `NetworkInspector.Plugins.Abstractions` — the staging of one plugin's contributions for
one kind, all or nothing. `IPluginBuilder` extends it. The loader calls `Commit()` on every builder of a plugin only when
every configure call of that plugin succeeded, else `Discard()` on all of them; a `Discard()` after a successful `Commit()`
withdraws what the commit published. A plugin receives the same object in `Configure`, so both calls are refused while a
configure call of its plugin runs: a plugin that commits or discards its own builder fails and publishes nothing.

## Running plugin

### IPluginContext

Namespace `NetworkInspector.Plugins.Abstractions`. What a started plugin gets from the application. Members are
thread-safe; events are raised on one application thread, and a throwing handler becomes one error log entry.

| Member | Meaning |
| --- | --- |
| `string PluginName` | Name of the plugin |
| `IPluginLog Log` | The plugin's log |
| `string DataDirectory` | `<settings base>/plugins-data/<storage name>/`; throws `IOException` with the reason when the folder could not be created |
| `ReadOnlySettingsManagerView ApplicationSettings` | Application settings, including the plugin's own |
| `ReadOnlySettingsManagerView ProfileSettings` | Settings of the active profile (in `ni`: the `--profile` of the run) |
| `event EventHandler<SettingsAppliedEventArgs>? SettingsApplied` | Raised after application or profile settings were applied |
| `CancellationToken Stopping` | Cancelled when the shutdown starts, before `StopAsync` |

Usage:

```csharp
public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
{
    string greeting = context.ApplicationSettings.GetStringSetting("sample.greeting") ?? string.Empty;
    context.Log.Info("started; greeting=" + greeting);
    return ValueTask.CompletedTask;
}
```

### IPluginLog

Namespace `NetworkInspector.Plugins.Abstractions`. The log of one plugin; thread-safe. Each entry is one line. In `ni` an entry goes to the error output and to
`logs/ni.log` as `<level> <plugin>: <text>`; control characters become spaces.

| Member | Use |
| --- | --- |
| `void Info(string text)` | Progress worth knowing |
| `void Warning(string text)` | Something is off; the plugin keeps working |
| `void Error(string text, Exception? exception = null)` | A failure; the exception adds its type and message. `ni` never writes its stack trace; a base application keeps it in the message only while `messages.stackTraces` is on and always in its log file |

Usage: `context.Log.Warning("configuration file not found; using defaults")`. Never log secrets or personal data.

### Calls into plugins

After the start the application calls plugin-provided code (stack contributions, factories, event handlers) through
`PluginGuard` and `PluginCalls` of
[`NetworkInspector.Plugins.Loader`](../../NetworkInspector.Plugins.Loader/README.md#guard-calls-into-plugins): an exception
is reported once per plugin and contributor, a call that does not end within `plugins.callTimeout` is abandoned, and a
plugin whose abandoned calls reach `plugins.abandonedCalls` is marked failed with its contributions disabled. A plugin
call therefore returns promptly; long work is a job. Containment is not a sandbox: a thread the plugin created, an
`async void` method, a stack overflow, and out-of-memory still end the process
([decision record](../decisions/plugin-in-process.md)).

## Sources

### SourceRegistration

`sealed record SourceRegistration(string Kind, string UiName, string Description, IReadOnlyList<string> FileExtensions,
bool AllowsMultipleFiles, Action<SettingsRegistrar> RegisterOptions, SourceCreate Create)` — a source kind.

| Parameter | Rule |
| --- | --- |
| `Kind` | 1 to 256 characters matching `[A-Za-z][A-Za-z0-9_.-]*`; unique ignoring case; the word users type (`SampleGen:count=10`) |
| `UiName` | Not empty |
| `Description` | One sentence, never `null` |
| `FileExtensions` | Each starts with `.`; used to pick the kind for a bare path; empty for kinds without files |
| `AllowsMultipleFiles` | Several files may be selected; the application creates one source per file |
| `RegisterOptions` | Registers the option settings (group `""`) into a fresh manager per request |
| `Create` | The factory |

Usage:

```csharp
builder.AddSource(new SourceRegistration("AcmeLog", "Acme log", "Reads Acme ECU logs.", [".acl"], true,
    static options => options.RegisterBoolSetting("strict", "Strict", "", false, "Stop at the first damaged record."),
    AcmeLogSource.TryCreate));
```

### SourceCreate

`delegate bool SourceCreate(SourceRequest request, out IFrameSource? source, out PluginError? error)` — creates a Core
source that is not started yet. Returns `false` with an error for every expected failure (missing or unreadable file,
unsupported format, invalid option combination) and never throws for them; a throw signals a bug. May run concurrently.

Usage:

```csharp
public static bool TryCreate(SourceRequest request, [NotNullWhen(true)] out IFrameSource? source,
    [NotNullWhen(false)] out PluginError? error)
{
    source = null;
    if (!File.Exists(request.Paths[0]))
    {
        error = new PluginError(PluginErrorCode.FileNotFound, "File not found: " + request.Paths[0], "paths");
        return false;
    }

    source = new AcmeLogSource(request.Paths[0], request.Options.GetBoolSetting("strict") ?? false);
    error = null;
    return true;
}
```

### SourceRequest

`sealed record SourceRequest(IReadOnlyList<string> Paths, ReadOnlySettingsManagerView Options,
ReadOnlySettingsManagerView SessionSettings)` — one request: the file of this source (empty for kinds without files),
the applied options, and the settings of the receiving session (in `ni`: the profile settings).

Usage: `request.Options.GetI64Setting("count") ?? 100` reads an option that Core already validated.

## Exporters

### ExporterRegistration<TListener>

`sealed record ExporterRegistration<TListener>(string Format, string UiName, string Description, string FileExtension,
Action<SettingsRegistrar> RegisterOptions, ExporterCreation<TListener> Creation) where TListener : class` — an export
format. `TListener` is `IFrameListener` (frame formats, `ni convert`) or `IPacketListener` (packet formats,
`ni export`). `Format` follows the rule of source kinds and is unique across all formats; `FileExtension` starts with
`.` or is empty for directory output. A format that receives a file path (`ExporterCreation.ForFile`) must have an
extension: the loader refuses the plugin otherwise.

Contract rule: a listener that is disposed without `OnFinish` leaves no partial output. A format that writes through the
streams of a target leaves the removal to the host, which owns the target; a format that opens a file itself deletes its
file itself, or the host deletes the path afterwards.

Usage:

```csharp
builder.AddPacketExporter(new ExporterRegistration<IPacketListener>("SampleText", "Sample text",
    "One line per sample packet.", ".sampletxt",
    static options => options.RegisterBoolSetting("includeHeader", "Header line", "", true),
    ExporterCreation.ForStreams<IPacketListener>(SampleTextExporter.TryCreate)));
```

### ExporterCreation<TListener>

`sealed class ExporterCreation<TListener> where TListener : class` — how a format receives its output: exactly one of a
target of named streams or a prepared file path. Create it with `ExporterCreation.ForStreams<TListener>(create)` for every
format that writes forward (the host hands it an [`IExportTarget`](../../NetworkInspector.Core/Interfaces/IExportTarget.cs)),
or with `ExporterCreation.ForFile<TListener>(create)` for a format whose library opens the file itself, such as DuckDB. The
factories sit on the non-generic static class `ExporterCreation`; the type has no public constructor, so a registration
cannot hold both kinds or none. `WritesFile`, `TryGetForStreams`, and `TryGetForFile` tell the host which kind it holds.

Usage: `ExporterCreation.ForStreams<IPacketListener>(SampleTextExporter.TryCreate)`.

### StreamExporterCreate<TListener> and FileExporterCreate<TListener>

`delegate bool StreamExporterCreate<TListener>(StreamExportRequest request, out TListener? listener, out PluginError?
error)` and `delegate bool FileExporterCreate<TListener>(FileExportRequest request, out TListener? listener, out
PluginError? error)`, both `where TListener : class` — create the listener for one export. The host prepared the target or
the path before the call. Return `false` with an error for every expected failure; a throw signals a bug.

Usage: open the entry in the stream delegate and return `PluginErrorCode.FileUnreadable` with the reason the target gave
when it refuses (`request.Target.TryOpenWrite(ExportEntryName.Main, out Stream? stream, out string failure)`).

### StreamExportRequest

`sealed record StreamExportRequest(IExportTarget Target, ReadOnlySettingsManagerView Options, IStack Stack, long
ExpectedItemCount, CancellationToken CancellationToken)` — one export through streams: the host's target, the applied
options, the stack that parsed the packets (resolve field ids by name here, once), an informational item count for
progress, and the cancellation of the export. A single-file format opens the one entry `ExportEntryName.Main`; a dataset
format opens one named entry per file. The names follow the grammar in the doc comment of
[`ExportEntryName`](../../NetworkInspector.Core/Interfaces/ExportEntryName.cs). The format never sees a path.

Usage: `FieldId? speed = request.Stack.GetFieldId("sample.speed");` once in the delegate, then read the field per packet.

### FileExportRequest

`sealed record FileExportRequest(string FilePath, ReadOnlySettingsManagerView Options, IStack Stack, long
ExpectedItemCount, CancellationToken CancellationToken)` — one export through a file the library opens itself: the full
path of the output file, which the host prepared (its folder exists and nothing lies at the path), and the same options,
stack, item count, and cancellation as `StreamExportRequest`.

Usage: pass `request.FilePath` to the library that opens the file.

## Expected failures

### PluginError

`readonly record struct PluginError(PluginErrorCode Code, string Message, string? Option = null)` — an expected failure
of a source or exporter factory, returned and never thrown. `Message` is one English line for the user; `Option` names
the option at fault, `paths` when the file list is at fault, or `null`.

Usage: `new PluginError(PluginErrorCode.InvalidOption, "count must be even.", "count")`.

### PluginErrorCode

| Value | Meaning |
| --- | --- |
| `InvalidOption` | An option or the file list has a value the registration cannot use |
| `FileNotFound` | A file or folder the request needs does not exist |
| `FileUnreadable` | A file or folder exists but cannot be read or written |
| `UnsupportedFormat` | The file is not valid for this source kind |
| `TargetExists` | The export target exists and the caller did not ask to replace it |
| `Failed` | Any other expected failure; the message says what happened |

Usage: callers map the code to exit codes and dialog texts; `ni` prints the message as one line.
