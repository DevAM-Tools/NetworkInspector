# Plugin

One generic plugin system serves every application on the base and Network Inspector's `ni`. The application defines
its plugin kinds; the plugin system finds, checks, loads, and runs plugins of those kinds.

## User stories

- As a plugin author, I mark my entry type with my plugin's name and implement my application's plugin interface, so
    that the application lists my plugin and its licenses before it runs any of my code. → REQ-PLUGIN-METADATA-ONLY
- As an application developer, I define my own plugin interface and builder, so that plugins contribute exactly the
    things my application supports. → REQ-PLUGIN-KINDS

### Plugin

- **REQ-PLUGIN-KINDS** — The system shall let each application define its plugin kinds, each a plugin interface with a
    typed builder; the plugin system shall define no kind of its own and shall name no application type.
  - **Done when:** The sample defines kind `sample` with interface `ISamplePlugin` and its builder; Network Inspector
    defines its kind with `IPlugin`; both load their plugins through the same loader; a test finds no type name of either
    application inside the plugin system assemblies.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/PluginHosting/CorePluginSetup.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/CorePluginSetup.cs) `CorePluginSetup.AddKind`, [`NetworkInspector.Plugins.Loader/PluginLoader.cs`](../../NetworkInspector.Plugins.Loader/PluginLoader.cs) `PluginLoader`
- **REQ-PLUGIN-NI-SAME-SYSTEM** — Network Inspector's `ni` and its built-in plugins shall load through the generic plugin
    system, with the Network Inspector plugin interface defined as one plugin kind.
  - **Done when:** `ni plugins list` lists the four built-in plugins and the sample protocol plugin, each with its
    license, and `ni convert` with the sample protocol plugin configured parses as before.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Registry/NetworkInspectorPlugins.cs`](../../NetworkInspector.Plugins.Registry/NetworkInspectorPlugins.cs) `NetworkInspectorPlugins.Kind`, [`NetworkInspector.CLI.Core/Plugins/CliPluginSession.cs`](../../NetworkInspector.CLI.Core/Plugins/CliPluginSession.cs) `CliPluginSession`
- **REQ-PLUGIN-METADATA-ONLY** — The system shall read every plugin's identity (name, UI name, description, version,
    kinds, required host version) and license inventory from the assembly file without loading the assembly or running
    plugin code; an entry type without declared identity shall be listed `skipped` with the reason.
  - **Done when:** A test plugin whose static constructor writes a marker file is scanned; the Plugins list shows its
    name, version, and license, and the marker file does not exist.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Loader/Scanning/PluginMetadataReader.cs`](../../NetworkInspector.Plugins.Loader/Scanning/PluginMetadataReader.cs) `PluginMetadataReader.Inspect`, [`NetworkInspector.Plugins.Loader/Scanning/PluginScanner.cs`](../../NetworkInspector.Plugins.Loader/Scanning/PluginScanner.cs) `PluginScanner`
- **REQ-PLUGIN-NAMES-VALID** — The system shall validate at the scan the identity a plugin declares: the name (1–256
    characters of dot-separated identifiers), the UI name (1–100 characters without control characters, the rule that
    protocol and field names of Network Inspector follow), and the description (at most 1,000 characters, no control
    characters except line breaks); a plugin with an invalid value shall be listed `skipped` naming the value and the
    rule. UI names and descriptions need not be unique; only names are.
  - **Done when:** Test plugins named `Bad Name`, with a UI name holding a tab, and with a 1,001-character description
    are each listed `skipped` with the broken rule; two valid plugins with the same UI name and the same description
    both load.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Loader/PluginIdentityRules.cs`](../../NetworkInspector.Plugins.Loader/PluginIdentityRules.cs) `PluginIdentityRules.TryValidate`
- **REQ-PLUGIN-HOST-VERSION** — The system shall require every plugin to carry a semantic version (SemVer 2.0, taken
    from its assembly's informational version without the build suffix, with `SemanticVersion` enforcing the canonical 256-character
    maximum length on both parsing and direct construction so every constructed version round-trips through parsing) and let a plugin declare the host versions it
    needs (a minimum, optionally an exclusive maximum); the check against the application's own semantic version shall
    use metadata only; a plugin whose version is not semantic or whose host requirement is not met shall be listed
    `skipped` naming both versions, and its assembly shall not be loaded.
  - **Done when:** A host of version 1.4.0 scans a plugin that needs 2.0.0 or newer and a plugin with the version `1.0`;
    the first is `skipped: needs Sample Application 2.0.0 or newer, this is 1.4.0`, the second `skipped: version '1.0'
    is not a semantic version`, neither assembly is loaded, and constructing a `SemanticVersion` whose canonical text exceeds
    256 characters throws `ArgumentException`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Loader/Scanning/PluginSelection.cs`](../../NetworkInspector.Plugins.Loader/Scanning/PluginSelection.cs) `PluginSelection.Apply`, [`NetworkInspector.Plugins.Loader/Scanning/HostRequirement.cs`](../../NetworkInspector.Plugins.Loader/Scanning/HostRequirement.cs) `HostRequirement.Fits`
- **REQ-PLUGIN-NAME-UNIQUE** — The system shall keep plugin names unique (ignoring case): among plugins of one name,
    those that do not fit the host shall be listed `skipped` first; of the rest the highest semantic version shall win
    (higher major first, then higher minor, then higher patch; a pre-release ranks below its release), the others shall
    be listed `skipped` naming the winner; the same version found twice shall keep the first in load order; a built-in
    plugin shall always win against an external plugin of its name.
  - **Done when:** A folder holds `Test.Healthy` 1.2.0, 1.10.0, 2.0.0, and 2.1.0 (which needs a newer host): 2.0.0
    is loaded, 1.2.0 and 1.10.0 are `skipped: superseded by Test.Healthy 2.0.0`, and 2.1.0 is `skipped` with the host
    requirement; a file named like a built-in plugin is `skipped: a built-in plugin has this name`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Loader/Scanning/PluginSelection.cs`](../../NetworkInspector.Plugins.Loader/Scanning/PluginSelection.cs) `PluginSelection.Apply`
- **REQ-PLUGIN-NO-EARLY-CODE** — The system shall not load a plugin assembly for execution, construct a plugin, or
    serve a plugin's files before the licenses of this start are accepted.
  - **Done when:** The test plugin with the marker-writing constructor is configured; before acceptance the marker file
    does not exist and its page is not in the menu; after acceptance the marker exists and the page is listed.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/ShellEndpoints.cs`](../../NetworkInspector.BaseApp/Hosting/ShellEndpoints.cs) `ShellEndpoints.MapShellEndpoints`, [`NetworkInspector.BaseApp.Core/CoreComposition.cs`](../../NetworkInspector.BaseApp.Core/CoreComposition.cs) `CoreComposition.StartPluginsWhenAcceptedAsync`
- **REQ-PLUGIN-KIND-MATCH** — The system shall load a plugin only when the application defines at least one of the
    plugin's kinds, configure it once for each defined kind, and list a plugin with only unknown kinds as `skipped`
    naming the missing kinds, without loading its assembly.
  - **Done when:** A plugin of kind `other` is listed `skipped: needs plugin kind other, which Sample Application does
    not define`; a plugin of kinds `sample` and `other` loads and is configured for `sample` only.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Loader/PluginLoader.cs`](../../NetworkInspector.Plugins.Loader/PluginLoader.cs) `PluginLoader.LoadAsync`, [`NetworkInspector.Plugins.Loader/Scanning/KindMatcher.cs`](../../NetworkInspector.Plugins.Loader/Scanning/KindMatcher.cs) `KindMatcher.Match`
- **REQ-PLUGIN-PATHS** — The system shall load plugins from the application setting of plugin paths: any number of
    folders and files, empty by default, full paths only; a folder shall be searched for `*.dll` files directly inside
    it, never in its subfolders; each file shall be inspected once, however often it is named; a missing path shall give
    a `failed` row while the rest loads; a changed set shall take effect after a restart, with a notice saying so; the
    setting shall be reachable before license acceptance.
  - **Done when:** The user adds two folders, one file, and a missing path, sees the restart notice, restarts, and sees
    the plugins of both folders and of the file plus one `failed` row naming the missing path; a plugin in a subfolder
    of a listed folder is not found; a relative path is refused with a sentence naming it.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Loader/Scanning/PluginScan.cs`](../../NetworkInspector.Plugins.Loader/Scanning/PluginScan.cs) `PluginScan`
- **REQ-PLUGIN-APP-FOLDER** — The system shall let an application ship plugins in folders of its own installation that are
    loaded by default in addition to the plugin paths setting, under the same scan, license, host-version, and containment
    rules, and listed on the Plugins page with the origin `application`.
  - **Done when:** A fresh start of the sample with empty plugin paths lists the sample plugin with origin `application`
    in the license popup and, after acceptance, shows its page and its app-menu branch.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/PluginHosting/CorePluginSetup.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/CorePluginSetup.cs) `CorePluginSetup.AddApplicationFolder`, [`NetworkInspector.BaseApp.Core/PluginHosting/PluginHost.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/PluginHost.cs) `PluginRow.Origin`
- **REQ-PLUGIN-LOAD-ORDER** — The system shall load plugins in a stable order: built-in plugins first, then by full path,
    then by entry type name; start in that order and stop in reverse order.
  - **Done when:** Three plugins in two folders log their start and stop; the start lines follow the stated order and the
    stop lines are reversed.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Loader/Scanning/PluginScanner.cs`](../../NetworkInspector.Plugins.Loader/Scanning/PluginScanner.cs) `PluginScanner.Collect`, [`NetworkInspector.Plugins.Loader/Lifecycle/PluginLifecycle.cs`](../../NetworkInspector.Plugins.Loader/Lifecycle/PluginLifecycle.cs) `PluginLifecycle.StartAsync`, `StopAsync`
- **REQ-PLUGIN-ISOLATION** — The system shall contain each plugin: a plugin that fails in its constructor, configure,
    or commit shall publish nothing (all or nothing); a plugin that fails later, in start or in a contribution call,
    shall have its contributions disabled with the reason while its settings stay editable; either way it is listed
    `failed` with a one-line reason without stack trace and all other plugins keep working; construction, configure,
    start, and stop shall be bounded by limits, and signalling a plugin's `Stopping` token during shutdown shall run
    asynchronously without letting synchronous plugin cancellation callbacks block the supervisor past the stop limit.
  - **Done when:** The test plugins for each failure mode load next to a healthy plugin; each failing one is `failed`
    with its reason, none of its contributions exists, and the healthy plugin's page works; a hanging start ends at the
    start limit, and a blocking `Stopping` callback does not delay stop past the stop limit.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Loader/PluginLoader.cs`](../../NetworkInspector.Plugins.Loader/PluginLoader.cs) `PluginLoader.LoadAsync`, [`NetworkInspector.Plugins.Loader/Calls/PluginCalls.cs`](../../NetworkInspector.Plugins.Loader/Calls/PluginCalls.cs) `PluginCalls.RunAsync`
- **REQ-PLUGIN-CALLS-GUARDED** — The system shall contain every call from the application into plugin-provided code
    after start (command handlers and validators, event handlers, status and menu contributions, close-impact
    and status readers, page, widget, and popup views): an exception shall be caught and reported as one Error per
    contributor naming the plugin; a call that does not end within the call limit shall be abandoned, so that a command
    answers `Failed` and its queue continues and a contribution shows as not available; a plugin whose abandoned calls
    exceed the abandoned-call limit shall be marked `failed` with its contributions disabled; no plugin call shall block
    a command queue, a window, or another plugin. Page, widget, and popup views render in their window and are contained
    against exceptions only (error boundaries): a view that blocks its window's renderer is not abandoned. A plugin's settings
    registration is contained against exceptions only as well: it writes into live settings, so an abandoned registration
    would keep changing them; it must return promptly.
  - **Done when:** The test plugin has a command that throws, a command that never returns, and a status item that never
    returns; with the call limit at 1 s and the abandoned-call limit at 2, the throwing command answers `Failed` and one
    Error names the plugin, the hanging command answers `Failed` after 1 s and the next untargeted changing command runs
    at once, the status item shows as not available, and a third hung call marks the plugin `failed` while another
    plugin's commands and pages keep working.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/PluginHosting/PluginContainment.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/PluginContainment.cs) `PluginContainment`
- **REQ-PLUGIN-PRIVATE-DEPS** — The system shall load each plugin's private dependencies in the plugin's own load
    context, share every assembly the application ships, and refuse before running any plugin code a plugin built against
    a newer version of a shared assembly, naming both versions.
  - **Done when:** Two plugins with different versions of one private library both load and use their own version; a
    plugin built against a newer plugin contract is `failed` with `built against … 2.0.0, this application provides
    1.0.0`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Loader/Loading/PluginLoadContext.cs`](../../NetworkInspector.Plugins.Loader/Loading/PluginLoadContext.cs) `PluginLoadContext.Load`, `TryFindNewerSharedReference`
- **REQ-PLUGIN-HOST-ACCESS** — The system shall give each plugin, through its context, its settings, messages, jobs, a
    data folder, a stopping signal, and the commands it may run; a plugin shall reach the base only through this context
    and its kind's builder.
  - **Done when:** The sample plugin reads its setting, emits a message, starts a job, and runs a command through its
    context; the message source and the job owner show the plugin's UI name.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/PluginHosting/CorePluginContext.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/CorePluginContext.cs) `CorePluginContext`, [`NetworkInspector.BaseApp.Core/PluginHosting/BasePluginBuilder.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/BasePluginBuilder.cs) `BasePluginBuilder`
- **REQ-PLUGIN-PAGE** — The system shall list every plugin found, in load order, on the Plugins page and on every agent
    surface, with UI name, name, semantic version, required host version, kinds, path, state (`waiting`, `starting`, `loaded`, `failed`, `skipped`) with
    reason, license, contribution counts, fault count, and load time.
  - **Done when:** The user opens Plugins and sees one row per found plugin with these fields; an agent reads the same
    list with the same values over REST.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/PluginsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/PluginsPage.razor.cs) `PluginsPage`, [`NetworkInspector.BaseApp.Core/PluginHosting/PluginHost.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/PluginHost.cs) `PluginHost.Rows`
- **REQ-PLUGIN-PAGE-ROWS** — The Plugins page shall show each plugin as an entry (narrows REQ-PLUGIN-PAGE): name and
    version over its path with the full path in a tooltip, kinds, the state as stripe and word, the license, a
    contribution summary in singular and plural (`1 page · 4 commands`), the load time, and for a failed or skipped
    plugin the reason as a line of its own; its details shall show the contributions in one group per kind, each group
    set apart from the next, headed by its kind and count, and closable, each contribution with its name and its full
    description wrapped, and then the remaining fields; the head shall carry the pre-scan summary and a Plugin paths tool
    that opens Settings at that setting.
  - **Done when:** The user opens Plugins, selects the sample plugin, and opens its details: the groups Pages, Commands,
    and Settings show with their counts, a command with a description of 300 characters shows it complete on several
    lines, and closing the group Commands leaves the others open; a test plugin with 500 commands shows its details
    within one second and the panel scrolls; a failing test plugin shows `failed` with its reason as its own line;
    Plugin paths opens Settings with the `plugins.paths` row in view.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/PluginsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/PluginsPage.razor.cs) `PluginsPage`, [`NetworkInspector.BaseApp/Components/Pages/PluginDetails.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/PluginDetails.razor.cs) `PluginDetails`
- **REQ-PLUGIN-CONTRIBUTIONS-NAMED** — The system shall record every contribution of a plugin by kind, name, and a
    one-line description (commands, pages, popups, widgets, settings, status fields and status items, app menu entries,
    actions, subject kinds, close lines, Welcome content, texts), show them in the plugin's details under one heading per
    kind with its count, and give agents the same list on every surface.
  - **Done when:** The user opens the details of the sample plugin and sees a heading for commands with its count and the row
    `sampleplugin.greet` with its description, a heading for actions with `Say hello to this counter`, and a heading
    for menu entries with `Say hello`; an agent reads the same contributions over REST.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/PluginHosting/PluginHost.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/PluginHost.cs) `ContributionItem`, [`NetworkInspector.BaseApp.Core/PluginHosting/BasePluginBuilder.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/BasePluginBuilder.cs) `BasePluginBuilder`
- **REQ-PLUGIN-ENABLE** — The plugin system of an application on the base shall be off until the application calls
    `EnablePlugins` on its core or web builder; plugin kinds, built-in plugins, and application plugin folders shall be
    declarable only on the setup it returns; calling `EnablePlugins` more than once shall return the same setup;
    building with plugins turned on and no plugin kind declared shall be refused before touching disk with one sentence
    naming `EnablePlugins` and `AddKind`.
  - **Done when:** The minimal application does not call `EnablePlugins` and exposes no plugin surface; the sample calls
    `EnablePlugins` and loads its plugins as before; calling `EnablePlugins` without `AddKind` is refused at build.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/CoreBuilder.cs`](../../NetworkInspector.BaseApp.Core/CoreBuilder.cs) `CoreBuilder.EnablePlugins`, [`NetworkInspector.BaseApp.Core/PluginHosting/CorePluginSetup.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/CorePluginSetup.cs) `CorePluginSetup`, [`NetworkInspector.BaseApp/BaseApplicationBuilder.cs`](../../NetworkInspector.BaseApp/BaseApplicationBuilder.cs) `BaseApplicationBuilder.EnablePlugins`, [`NetworkInspector.BaseApp/PluginSetup.cs`](../../NetworkInspector.BaseApp/PluginSetup.cs) `PluginSetup`
- **REQ-PLUGIN-OFF** — While plugins are off, the system shall read no plugin file, create or read no scan cache, load no
    plugin, register no `plugins.*` setting or plugin limit, hide and omit the Plugins page, omit `plugins.list` and
    `plugins.settled` from commands and status, omit plugin rows from About and Welcome and plugin groups from the
    license list, omit the `/_plugins/` route, refuse `--set plugins.…` and `settings.set` for `plugins.*` as unknown,
    and leave earlier plugin files and stored `plugins.*` values on disk untouched.
  - **Done when:** Starting the minimal application on a settings folder with a stored `plugins.paths` entry reads no
    plugin file, creates no scan cache, shows no plugin part on any surface, keeps the stored file unchanged, and refuses
    `--set plugins.paths=…` with exit code 2.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/CoreBuilder.cs`](../../NetworkInspector.BaseApp.Core/CoreBuilder.cs) `CoreBuilder.BuildAsync`, [`NetworkInspector.BaseApp/Hosting/ShellEndpoints.cs`](../../NetworkInspector.BaseApp/Hosting/ShellEndpoints.cs) `ShellEndpoints.MapShellEndpoints`, [`NetworkInspector.BaseApp/Components/Pages/ProgramInfo.cs`](../../NetworkInspector.BaseApp/Components/Pages/ProgramInfo.cs) `ProgramInfo.Rows`

## Retired

- **REQ-PLUGIN-PAGE-ENTRIES** — The Plugins page shall show each plugin as an entry (narrows REQ-PLUGIN-PAGE): name and
    version over its path with the full path in a tooltip, kinds, the state as stripe and word, the license, a
    contribution summary in singular and plural (`1 page · 4 commands`), the load time, and for a failed or skipped
    plugin the reason as a line of its own; the entry shall expand in place to its contributions and the remaining
    fields; the head shall carry the pre-scan summary and a Plugin paths tool that opens Settings at that setting.
  - **State:** retired · **Replaced by:** REQ-PLUGIN-PAGE-ROWS · **Why:** the details move into the details panel with grouped, closable contributions (owner, 2026-11-24).

- **REQ-PLUGIN-NETWORK-PATHS** — On Windows while `access.networkPaths` is off at start, the plugin scan shall refuse
    configured network plugin entries and discovered network `.dll` links before any file-system call, recording a
    `Failed` row with the refusal reason while healthy local plugins still load; the application's own plugin folders are
    exempt, and cache-only network entries remain unopened with no row.
  - **Done when:** Configured network paths produce `Failed` rows with zero file calls on the scan seam while local
    plugins load, application folders remain exempt, and cache-only entries produce no row.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Loader/PluginLoaderOptions.cs`](../../NetworkInspector.Plugins.Loader/PluginLoaderOptions.cs) `PluginLoaderOptions.PathRefusal`, [`NetworkInspector.Plugins.Loader/Scanning/PluginScanner.cs`](../../NetworkInspector.Plugins.Loader/Scanning/PluginScanner.cs) `PluginScanner`, [`NetworkInspector.BaseApp.Core/CoreBuilder.cs`](../../NetworkInspector.BaseApp.Core/CoreBuilder.cs) `CoreBuilder`
