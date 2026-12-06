# Decision — Plugins are opt-in on BaseApp

## Status

Accepted.

## Context

`NetworkInspector.BaseApp` hosts both plugin-extensible applications (such as `Sample.Application` and Network Inspector) and focused applications that define no plugin kind of their own. Turning the plugin system on unconditionally exposed the Plugins page, `plugins.*` settings and limits, `plugins.list`, `/_plugins/`, the scan cache, and the plugin rows on About even for applications that never declared a plugin kind, and caused startup to read any stored `plugins.paths` on disk.

## Decision

The plugin system of an application on `NetworkInspector.BaseApp.Core` or `NetworkInspector.BaseApp` is off by default and turns on only when the application calls `EnablePlugins()` on its builder (`CoreBuilder.EnablePlugins()` returning `CorePluginSetup`, or `BaseApplicationBuilder.EnablePlugins()` returning `PluginSetup`):

1. All plugin declarations (`AddKind`, `AddBuiltIn`, `AddApplicationFolder`) live exclusively on `CorePluginSetup` and `PluginSetup`; calling `EnablePlugins()` more than once returns the same setup.
2. Calling `EnablePlugins()` without declaring at least one plugin kind via `AddKind` is refused at build time before any file is touched (`InvalidOperationException` on `BaseApplicationBuilder.Build`, exit code `1` on `CoreBuilder.BuildAsync`) with one sentence naming `EnablePlugins` and `AddKind`.
3. While plugins are off, no plugin part is composed or exposed: no plugin file is read, no scan cache is created or read, no plugin loads, `plugins.*` settings and limits are not registered (so `--set plugins.paths=…` and `settings.set` fail as unknown), `plugins.list` is not registered, `app.status` omits `plugins.settled`, the Plugins page is hidden and has no registered view, `/_plugins/` is not mapped, About omits the Plugins count and plugin rows, and earlier plugin files or `plugins.*` settings on disk stay untouched.
4. `NetworkInspector.CLI` (`ni`) is not affected; it defines its plugin kind and keeps its plugin system.

## Consequences

- Minimal applications without plugins start with six base pages (Welcome, Messages, Jobs, Commands, Settings, About), zero plugin surface, and zero plugin I/O.
- Applications that want plugins call `EnablePlugins()` and declare at least one kind; `CoreBuilder.PluginKinds` and `BaseApplicationBuilder.AddPluginKind` are removed.
- `CoreBuilder.PluginsEnabled`, `CorePluginSetup.HasKinds`, and `CoreComposition.PluginsEnabled` expose the read-only switch state so the web package composes its plugin views, routes, and About rows without needing internal access to the core package.
