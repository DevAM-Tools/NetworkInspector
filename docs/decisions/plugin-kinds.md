<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — Applications define plugin kinds; Network Inspector's registry is its own package

**Status:** accepted

**Context:** The plugin system served only `ni`: the loader knew Network Inspector's contract and Core and ordered plugins
in fixed tiers. A second application on the same base needs its own plugin interface and builder, so that its plugins
contribute exactly what it supports, and it must not carry Network Inspector's contract to load them.

**Decision:** Each application defines its plugin kinds: a plugin interface derived from `IPluginModule<TBuilder>` and a
builder that implements `IPluginBuilderStage`, described by a `PluginKind<TPlugin, TBuilder>` with a name and a builder
factory. The loader and the abstractions define no kind and name no application type. A plugin implements the interfaces
of the kinds it contributes to and is configured once per kind the application defines; the builders of one plugin are
committed together or discarded together. Network Inspector's kind (`networkinspector`, `IPlugin`) and its contribution
registry live in the package `NetworkInspector.Plugins.Registry`.

**Rejected:** Tiers with configurable names — one ordered list of steps does not let two applications contribute different
things · The registry inside the loader behind a flag — the loader would still reference Network Inspector's contract and
Core · The registry in `NetworkInspector.CLI.Core` — another host of Network Inspector's plugins would have to reference
the command line.

**Consequences:** A plugin of two kinds is configured once per defined kind; a plugin with only unknown kinds is skipped
naming them. There are no ordered tier steps. One more package exists. The builder handed to `Configure` is the object the
loader commits, so `Commit` and `Discard` are refused while a configure call of the plugin runs: a plugin that commits early
fails and publishes nothing.

**Enforced in:** `PluginKind` in [PluginKind.cs](../../NetworkInspector.Plugins.Loader/Kinds/PluginKind.cs),
`PluginLoader.LoadAsync` in [PluginLoader.cs](../../NetworkInspector.Plugins.Loader/PluginLoader.cs),
`NetworkInspectorPlugins` in [NetworkInspectorPlugins.cs](../../NetworkInspector.Plugins.Registry/NetworkInspectorPlugins.cs),
the staging builder of `PluginRegistry` in [PluginRegistry.cs](../../NetworkInspector.Plugins.Registry/PluginRegistry.cs).
