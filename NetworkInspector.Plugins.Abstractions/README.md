<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.Plugins.Abstractions

[![NuGet](https://img.shields.io/nuget/v/NetworkInspector.Plugins.Abstractions?logo=nuget&label=NuGet)](https://www.nuget.org/packages/NetworkInspector.Plugins.Abstractions)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](../LICENSE)

The generic plugin contract that every application on the NetworkInspector plugin system shares. An application defines
one or more **plugin kinds**: an interface that derives from `IPluginModule<TBuilder>` and a builder that derives from
`IPluginBuilderStage`. A plugin is a class library with an entry type that carries `[PluginEntry]` and implements the
interface of a kind. [`NetworkInspector.Plugins.Loader`](../NetworkInspector.Plugins.Loader/README.md) reads the entry,
version, host requirement, and licenses from the plugin file without loading it, and loads only plugins of kinds the
application defines. Network Inspector's own kind is [`NetworkInspector.Plugins`](../NetworkInspector.Plugins/README.md).
How an application defines and loads its own kinds: [plugin guide § 14](../docs/plugins/guide.md#14-plugin-kinds-of-your-own-application).

## Install

```bash
dotnet add package NetworkInspector.Plugins.Abstractions
```

The application that loads a plugin already contains this package; reference it from a plugin with `Private="false"` in a
project reference (or exclude its runtime assets in a package reference): the application provides it at run time, and a
copy in the plugin folder is ignored by the loader.

## Write a plugin kind

A kind is a contract assembly of the application: one interface and one builder. The builder collects what a plugin
declares while it is configured; the loader commits it when the plugin configured without a failure and discards it
otherwise, so a failing plugin leaves nothing behind.

```csharp
namespace Sample.Application.Contract
{
    public sealed class SamplePluginBuilder : IPluginBuilderStage
    {
        private readonly ContributionRecorder _Recorder;
        public SamplePluginBuilder(string pluginName, ContributionRecorder recorder) { PluginName = pluginName; _Recorder = recorder; }
        public string PluginName { get; }
        public bool Committed { get; private set; }
        public bool Discarded { get; private set; }
        public void Add(string item) { _Recorder.Record(new ContributionKind("item"), item, ""); }
        public void Commit()
        {
            // The loader decides: a plugin that calls this while it configures must not publish itself.
            if (_Recorder.IsConfiguring || Committed || Discarded)
            {
                throw new InvalidOperationException("The builder is sealed or its plugin is still configuring.");
            }

            Committed = true;
        }

        public void Discard()
        {
            if (_Recorder.IsConfiguring)
            {
                throw new InvalidOperationException("A plugin cannot discard its own builder.");
            }

            Discarded = true;
        }
    }

    public interface ISamplePlugin : IPluginModule<SamplePluginBuilder> { }
}
```

`ContributionRecorder` comes from the loader: the application passes it to its builder so `plugins list` can show what
each plugin added. The kind is named when the application declares it to the loader (`sample`); a kind name is 1–64
lower-case letters and digits starting with a letter.

## Write a plugin

```csharp
[PluginEntry("Acme.Counter", "Acme counter", "Counts Acme frames.")]
[PluginRequiresHost("1.0.0", MaximumExclusive = "2.0.0")]
public sealed class AcmeCounterPlugin : ISamplePlugin
{
    public void Configure(SamplePluginBuilder builder) => builder.Add("acme.counter");
}
```

The entry type is public, not abstract, not generic, has a public parameterless constructor, and lists the kind's
interface in its own interface list. `StartAsync` and `StopAsync` of `IPluginModule` are optional; their defaults do
nothing.

| Value | Rule |
| --- | --- |
| Name | 1–256 characters of dot-separated identifiers (letters, digits, underscores): `Acme.Counter`. The only value that must be unique; it compares ignoring case and names the plugin's data folder |
| UI name | 1–100 characters without control characters |
| Description | At most 1,000 characters; line breaks are the only control characters allowed; may be empty |

A plugin that breaks a rule is listed as skipped with the reason and never loaded. A reason repeats at most 64 characters
of a name, with control characters written as `\uXXXX`, and never repeats a description.

<!-- Sync: NetworkInspector.Plugins.Tests/ReadmeQuickstartTests.cs DefineAPluginKind (the kind, the builder, and the plugin). -->

## Version and host requirement

The plugin's version is the informational version of its assembly (`<Version>` in the project file) without its build
metadata: `1.4.0-beta.2+3f2a1c` is version `1.4.0-beta.2`. It must be a semantic version; `1.4` is listed as skipped.

`[PluginRequiresHost(minimum, MaximumExclusive = maximum)]` states the application versions the plugin runs on:
`[PluginRequiresHost("2.0.0", MaximumExclusive = "3.0.0")]` reads `2.0.0 ≤ host < 3.0.0`. Without the attribute the
plugin runs on every version. Both values must be semantic versions, and the maximum must be above the minimum.

`SemanticVersion` follows SemVer 2.0.0:

| Rule | Example |
| --- | --- |
| Three numeric parts without leading zeros, each at most 2,147,483,647 | `1.10.0`; `1.0` and `01.2.3` are refused |
| Optional pre-release of dot-separated identifiers (letters, digits, dashes) | `1.0.0-beta.1`; `1.0.0-a..b` is refused |
| Build metadata is accepted and dropped | `1.0.0+abc` equals `1.0.0` |
| At most 256 characters | a longer text is refused |
| Numbers compare numerically | `1.9.0 < 1.10.0` |
| A pre-release ranks below its release | `2.0.0-rc.1 < 2.0.0` |
| Numeric identifiers rank below alphanumeric ones and compare by value | `1.0.0-beta.2 < 1.0.0-beta.11 < 1.0.0-beta.x` |

## What the contract contains

| Type | Purpose |
| --- | --- |
| `PluginEntryAttribute` | marks the entry type: name, UI name, description |
| `PluginRequiresHostAttribute` | the application versions a plugin runs on |
| `SemanticVersion` | parses and orders semantic versions |
| `IPluginModule`, `IPluginModule<TBuilder>` | the plugin lifecycle (`StartAsync`, `StopAsync`) and the configure call of a kind |
| `IPluginBuilderStage` | the builder of a kind: `Commit` after a clean configure, `Discard` after a failure |
| `IPluginContext`, `IPluginLog` | what a started plugin gets from the application: log, data folder, settings, stop signal |
