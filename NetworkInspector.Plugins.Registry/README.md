<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.Plugins.Registry

Network Inspector's store of plugin contributions: the staging builder each plugin configures, the stack contributions,
plugin settings, source kinds, and export formats it publishes, and the target rules every export runner applies. The
generic loader ([NetworkInspector.Plugins.Loader](../NetworkInspector.Plugins.Loader/README.md)) finds, loads, and runs
plugins; this package is what Network Inspector does with them.

## Quickstart

```csharp
// The registry publishes what the plugins of the kind networkinspector contribute; the built-ins add the standard sources.
using PluginRegistry registry = new();
PluginKind kind = NetworkInspectorPlugins.Kind(registry);
using SettingsManager application = new();
PluginLimits.Register(application);
PluginLoader loader = new(new PluginLoaderOptions(cacheFile, "My Analyzer", new SemanticVersion(1, 0, 0), [kind],
    NetworkInspectorBuiltIns.Types, new PluginLoaderLimits(application.GetLiveLimit(PluginLimits.MetadataSize.Key)!,
        application.GetLiveLimit(PluginLimits.CallTimeout.Key)!), PluginLimitTexts.WithChangeHint(static _ => "Change it in the settings.")));
PluginLoadReport report = await loader.LoadAsync(loader.Scan([], CancellationToken.None), CancellationToken.None);
bool hasFiles = registry.TryGetSource("pcapng", out _, out _);
```

`cacheFile` is the scan cache of the application (any writable path). The full flow with plugin folders, settings, a stack,
start, and stop is the [loader quickstart](../NetworkInspector.Plugins.Loader/README.md#load-run-and-stop-plugins).

<!-- Sync: NetworkInspector.Plugins.Tests/ReadmeQuickstartTests.cs RegisterTheNetworkInspectorKind. -->

## What the package contains

| Type | Role |
|------|------|
| `PluginRegistry` | The published contributions: `Sources`, `FrameExporters`, `PacketExporters`, `TryGetSource`, `TryGetFrameExporter`, `TryGetPacketExporter`, `ApplyStackContributions`, `ApplySettings`, `Disable` |
| `NetworkInspectorPlugins` | `Kind(registry)`: the plugin kind `networkinspector` for `PluginLoaderOptions.Kinds`; each plugin gets a staging builder of the registry |
| `NetworkInspectorContributionKinds` | The contribution kinds Network Inspector records, in the order `ni plugins list` prints them |
| `PluginContributionFailure` | A contribution that threw while it was applied to a real stack or settings manager |
| `RegistrationOptions` | Option managers of a source or format from defaults and `key=value` texts, with Core validation; the overload with a stored-limit lookup seeds every limit option from the stored limit of the same key, and an option text still overrides it |
| `ExportTargets`, `TargetReplacement` | Target rules every export runner applies: full path, parent folder, refused overwrite, an existing output moved aside until the new one is complete, cleanup of a partial output |

## Thread safety

`PluginRegistry` publishes one consistent snapshot for readers and is safe to read from any thread; `Disable` and the apply
methods are meant for the application's composition thread.
