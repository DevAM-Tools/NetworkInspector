<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Architecture

This document holds the components of the limits and settings libraries, Core's use of them, the jobs and license libraries,
the plugin system, and the base application packages (BaseApp.Core, BaseApp, BaseApp.Desktop); the other Network Inspector
components follow with the next `/docs-repair` run.

## Overview

| Component | Folder | Entry | Responsibility | May depend on |
|-----------|--------|-------|----------------|---------------|
| Limits | `NetworkInspector.Limits/` | `LimitDefinition` | Declares a trust-boundary limit, holds its live value, parses and formats it, reports a hit | nothing |
| Settings | `NetworkInspector.Settings/` | `SettingsManager` | Typed settings, text and JSON forms, sparse files, safe saving, profiles; its own loader limits | Limits |
| Jobs | `NetworkInspector.Jobs/` | `JobManager` | Jobs with state, progress, cancel, retention, stop-all | Limits |
| Licensing | `NetworkInspector.Licensing/` | `LicenseInventory`, `LicenseConsentGate` | License entry model, JSON form, embedded resource read, hash, consent stores and gate | nothing |
| Licensing.Build | `NetworkInspector.Licensing.Build/` | `build/*.targets`, `LicenseBuildCli` | Determines the inventory at build and embeds it | Licensing |
| [Plugins.Abstractions](#pluginsabstractions) | `NetworkInspector.Plugins.Abstractions/` | `IPluginModule` | Generic plugin contract: entry attribute, kinds, builder stage, context, log | Settings, Limits |
| [Plugins.Loader](#pluginsloader) | `NetworkInspector.Plugins.Loader/` | `PluginLoader` | Scan by metadata, load by kinds, bounded calls, lifecycle | Plugins.Abstractions, Licensing, Settings, Limits |
| [Plugins](#plugins) | `NetworkInspector.Plugins/` | `IPlugin` | Network Inspector's plugin kind and builder contract | Plugins.Abstractions, Core |
| [Plugins.Registry](#pluginsregistry) | `NetworkInspector.Plugins.Registry/` | `PluginRegistry` | Network Inspector's contribution registry and export target rules | Plugins, Plugins.Loader, Core |
| [BaseApp.Core](#baseappcore) | `NetworkInspector.BaseApp.Core/` | `CoreComposition` | Commands, gate, plugins, settings, profiles, messages, log, jobs, texts, UI state, registries, row sources | Jobs, Licensing, Plugins.Abstractions, Plugins.Loader, Settings, Limits |
| [BaseApp](#baseapp) | `NetworkInspector.BaseApp/` | `BaseApplication` | Loopback web host, request guard, access token and start links, diagnostic log, Blazor window, first REST routes, `app.exit` | BaseApp.Core, ASP.NET Core shared framework, ModelContextProtocol.AspNetCore |
| [BaseApp.Desktop](#baseappdesktop) | `NetworkInspector.BaseApp.Desktop/` | `DesktopExtensions.UseDesktop` | Desktop windows (Avalonia with the system WebView) around the loopback host: close question, detached widget windows, navigation and key guards, clipboard bridge | BaseApp, Avalonia, Avalonia.Desktop, Avalonia.Controls.WebView |
| Core | `NetworkInspector.Core/` | `Stack` | Parser engine; passes its layout and its change hint to the two libraries | Values, Settings, Limits |
| [Sources.Live](#sourceslive) | `NetworkInspector.Sources.Live/` | `LiveSource` | Live frame capture from local OS interfaces over host `Npcap`/`libpcap`, interface discovery/resolution, kernel ring-buffer drop counters | Core, Limits, Values |
| Sessions | `NetworkInspector.Sessions/` | `Session` | Sources, listeners, value caches, restart, jobs over one stack | Core, Filter, Sources, Jobs |
| [FrameBuilder](#framebuilder) | `NetworkInspector.FrameBuilder/` | `FrameStack` | Builds synthetic network and bus frames from typed layer stacks: lengths, checksums, fragments, TCP conversations | Values |

![Allowed package dependencies](images/components.svg)

Mirrors the **May depend on** column above.

[`AssemblyReferencesTests`](../NetworkInspector.Limits.Tests/AssemblyReferencesTests.cs) of both test projects enforce the first
two rows: Limits references nothing of NetworkInspector, Settings references only Limits.
[`AssemblyReferencesTests`](../NetworkInspector.Jobs.Tests/AssemblyReferencesTests.cs) of the jobs tests: Jobs references only
Limits.
[`AssemblyReferencesTests`](../NetworkInspector.Licensing.Tests/AssemblyReferencesTests.cs) of the licensing tests: Licensing
references only the runtime.
[`AssemblyReferencesTests`](../NetworkInspector.Plugins.Tests/Loader/AssemblyReferencesTests.cs) of the plugin tests enforce the
Plugins.Abstractions and Plugins.Loader rows: the abstractions reference only the settings library, and the loader references
neither Network Inspector's contract nor Core.
[`CoreDependencyTests`](../NetworkInspector.BaseApp.Core.Tests/Composition/CoreDependencyTests.cs) of the core tests: BaseApp.Core
and the NetworkInspector assemblies it reaches reference no web, desktop, or extensions framework.
[`BaseAssemblyReferencesTests`](../NetworkInspector.BaseApp.Tests/Architecture/BaseAssemblyReferencesTests.cs) and
[`TypedSeamsTests`](../NetworkInspector.BaseApp.Tests/Architecture/TypedSeamsTests.cs) of the web tests enforce the base rows: no
base assembly references a domain package (Core, Protocols, Sources, Sources.Live, Sessions, Exporters, Filter), and the public surface of
the base has no untyped seam outside the allow list of agent JSON members.
[`AssemblyReferencesTests`](../NetworkInspector.Sources.Live.Tests/AssemblyReferencesTests.cs) enforces the Sources.Live row: zero
third-party NuGet dependencies, only Core/Limits/Values internal references, zero outbound HTTP/socket references, and zero
packet-injection native imports.

## Limits

![Limits publication and lifecycle](images/limits-flow.svg)

Mirrors [LimitWriter](../NetworkInspector.Limits/LimitWriter.cs).

**Flows.** A definition is built once (the constructor checks key, range, default, and the seven texts), shown with `Format`,
parsed with `TryParse`, held in one `LimitWriter` per consumer, and reported with `LimitMessages.HitMessage`. A settings store
keeps the writer and changes the value through it; enforcing code receives only the read side, `Limit`, and reads
`Limit.Value` once when a decision also reports the effective limit.

**Invariants.** A default lies inside its range. `0` never means off: `LimitValue.Off` is a separate state, and `default(LimitValue)`
is `Of(0)`, which fails closed. `Limit.Ceiling` is `long.MaxValue` when the limit is off. The core never uses the `Utility`
namespace. No default is read from the machine.

**Easy to miss.** The grammar in [`TableUnit.cs`](../NetworkInspector.Limits/Utility/TableUnit.cs) is described in the
[Limits README](../NetworkInspector.Limits/README.md) § Value grammar (`Sync:`). The README and guide snippets are the bodies of
`GuideSnippetTests`. The policies with their numbers are decisions of the application:
[`limits-policy.md`](decisions/limits-policy.md). The unit model (a small interface plus composable parts) is
[`limit-units.md`](decisions/limit-units.md).

## Settings

![Settings publication and lifecycle](images/settings-flow.svg)

Mirrors [SettingsManager](../NetworkInspector.Settings/SettingsManager.cs).

**Flows.** `SettingsManager` routes all persistence through an `ISettingsStore` (`FileSettingsStore` for path + layout
constructors, or `MemorySettingsStore` / custom backends via `SettingsManager(ISettingsStore)`). `Load` reads each
`<group>.json` from the store (bounded by `settings.maxFileSize`, `settings.maxJsonDepth`, and `settings.maxGroupFiles`),
applies valid values, and keeps unknown keys as orphans; a manager that called `RegisterOwnLimits` reads `settings.json`
first, so a stored limit bounds the other files. `Save` writes only values that differ from their default and deletes the
stale group files it owns, after preflight-reading every file it would replace or delete. `SaveChanged` / `SaveChangedAsync`
merge single keys. All writers acquire an exclusive `ISettingsStoreLock` for at most `settings.folderLockTimeout` and call
`Commit()` before releasing it.

**Invariants.** A filesystem-persisting manager has a `SettingsStorageLayout` (held by `FileSettingsStore`); a custom or
in-memory store does not require one, and non-filesystem stores never fall back to host disk paths for referenced external
JSON configs. A `Setting` has one owner manager for its life. No store I/O and no JSON conversion runs under the instance
lock, a plain lock for a few dictionary operations. Events are raised after every lock is released. A group publishes
immutable snapshots, so it needs no lock. Every loader limit is a `LimitDefinition` of `SettingsLimits`;
`SettingsLimitValues` carries the starting values, checked when the manager is created, and the manager enforces through a
live `Limit` per limit. `Save` never replaces or deletes a file that `Load` skipped. A key is applied only from the file of
its group.

**Easy to miss.** The lock file and manifest names are the format on disk: `CoreSettingsLayout` in Core and
`SettingsDiskCompatTests` in the Core tests keep them (`Sync:`). The default group is the file `default.json`:
`SettingNames.DefaultGroupStem` is used by the name rule, the save, and the load (`Sync:`). Temporary files carry a 32-digit id
(`SettingsFileAccess.NewTempPath` and `IsTempFileName`, `Sync:`), because a save deletes only files of that form. The name
grammar of `SettingNames` is copied by the protocol layer and proved by `NameGrammarSyncTests` in the Core tests.
Decision: [`settings-limits-libraries.md`](decisions/settings-limits-libraries.md).

## Jobs

![Jobs publication and lifecycle](images/jobs-flow.svg)

Mirrors [JobManager](../NetworkInspector.Jobs/JobManager.cs).

**Flows.** `TryStart` (asynchronous work on the thread pool) or `TryStartBlocking` (blocking work on its own background thread)
validates the request (rejecting control, line-break, bidi, and unpaired surrogate characters), checks `Accepting`, `jobs.maxActive`,
and `jobs.maxQueued` in one atomic compare-exchange, and either reserves an active slot or queues the job FIFO in Pending (returning
`JobFailureCode.LimitExceeded` with the `jobs.maxQueued` hit sentence when full, without consuming an ID or leaking a token source).
Ready jobs publish Running and dispatch to their thread; the work's end publishes Completed, Cancelled, or Failed (sanitizing failure
reasons to one safe line). `TryCancel` ends a pending or queued job at once without running its work, or sets `IsCancelRequested` and
fires the token of a running job (bumping `Version` and raising `Changed` once on the first cancel request). An ended job moves to
the ended list (trimming above `jobs.endedKept`), promotes the next FIFO queued jobs up to `jobs.maxActive`, and `TryRemove`/`RemoveEnded`
take ended jobs only. `StopAllAsync` stops accepting, cancels every active and queued job with the reason Shutdown, and waits for the
supplied duration. `JobText.BoundText` and `JobText.BoundDescription` bound and sanitize display texts on the reader side under
`jobs.textLength`.

**Invariants.** States only move forward (Pending → Running → one end state). Active slot count equals `Active.Length - Queued.Length`
under one immutable `JobListState` replaced by compare-exchange. The facts of a transition (times, reason) are stored before the state
that publishes them. The first requested end reason wins; Failed always wins. A job's `Completion` completes after its end state is
published and the list is updated, and before `Changed` for that end is raised. A per-entry lock coordinates cancellation with disposal.
Registered callbacks run asynchronously, and failures (including throwing or malformed custom change-hint delegates) are delivered to
`HandlerFailed`. Neither thread kind flows the starter's `ExecutionContext`. `JobProgress` uses a 64-bit seqlock (32-bit-safe atomics)
capturing counts, fraction, and monotonic timestamps consistently; numeric reports allocate nothing and ignore non-finite fractions.

**Easy to miss.** The 200-scalar-value bound of request names (`JobManager._MaxNameLength`) is copied by the display name of
the sessions' jobs (`Sync:`). Raising `jobs.maxActive` live promotes queued FIFO jobs ahead of newly submitted starts; lowering
`jobs.maxActive` or `jobs.maxQueued` never cancels existing jobs. Only the first `jobs.endedKept` trim of a manager's life is reported
through `LimitHit`; later trims stay silent. `JobsLimits.All` declares all five limits (`jobs.maxActive`, `jobs.maxQueued`,
`jobs.endedKept`, `jobs.stopWait`, `jobs.textLength`). The README Quickstart is the body of `GuideSnippetTests` (`Sync:`).
Reference: [`reference/jobs.md`](reference/jobs.md).

## Licensing

**Flows.** A build writes the inventory of an application or a plugin as the embedded resource `NetworkInspector.Licenses.json`
(`LicenseInventory.Write`); the plugin scan and the license gate read it (`TryRead`, `TryReadEmbedded`) with the caller's size
bound (default `LicenseInventory.DefaultMaxInventoryBytes`, 16 MiB); `LicenseHash.Compute` hashes the accepted six facts; and
`LicenseConsentGate` persists explicit hash-bound consent through an `ILicenseConsentStore` (`FileLicenseConsentStore` or
`MemoryLicenseConsentStore`), executing all store I/O and `Opened` notifications outside internal locks.

**Invariants.** Zero non-runtime dependencies and zero `InternalsVisibleTo` attributes on `NetworkInspector.Licensing` and
`NetworkInspector.Licensing.Build`. One fixed canonical order (UTF-8 / Unicode scalar value order by kind name, name, version,
license, holder, text, link, required-by, null first), so equal sets write byte-identical JSON and match cross-language hashes
across all Unicode planes. Single-line facts reject whitespace-only values, `Cc` controls, `U+2028`/`U+2029`, bidirectional
controls (`U+202A`–`U+202E`, `U+2066`–`U+2069`), and unpaired surrogates; `Text` allows CR/LF/TAB and rejects other controls,
bidi controls, unpaired surrogates, and whitespace-only text; `Link` requires absolute `http://` or `https://` with a non-empty
host, no userinfo, and no whitespace/control/bidi characters. Strict JSON (format version 1, depth at most 8, UTF-8 BOM, duplicate object keys, non-integer `formatVersion`, and
unknown/missing/null fact members refused; untrusted JSON reader error messages sanitized and capped at 200 total scalar
values). Bounded streaming reads
refuse seekable over-limit streams before reading, consume at most one overflow probe byte for non-seekable streams, and verify
EOF cleanly at `Array.MaxLength`. `FileLicenseConsentStore` refuses leaf symbolic links/junctions on both root folder and marker
path, writes via flushed `.tmp` + atomic move with transient Windows sharing-violation retry, and leaves other files untouched.

**Easy to miss.** The kind names appear in the JSON attributes of `LicenseEntryKind` and in public `LicenseHash.KindName` (`Sync:`).
The resource name is shared with the build targets of `NetworkInspector.Licensing.Build` (`Sync:`). `LicenseEntry` and
`LicenseEntryDocument` list the same members in the same order (`Sync:`). Reference: [`reference/licensing.md`](reference/licensing.md).

## Licensing.Build

**Flows.** The fact targets (`NiGetLicenseFacts`, imported into every project of this repository by the root
`Directory.Build.targets`) gather each project's facts; a project that collects writes them with its assets list into three TSV
files, `NiCollectLicenses` starts `LicenseBuildCli` with `dotnet exec` when an input changed (UTF-8 stdin/stdout), the tool walks
the shipped closure of `project.assets.json` with ordinally sorted child dependencies for deterministic `RequiredBy`, reads direct
`<package>/<metadata>` children from nuspecs, applies validated overrides, writes `NetworkInspector.Licenses.json` through a temporary file, writes `--package-inputs` only after validation and
size checks succeed (before publishing the output so incremental builds stay up to date), and `_NiEmbedLicenses` embeds it. A project of this
repository collects only when it sets `NiLicenseInRepo`.

**Invariants.** Offline: only the restore output, the package folders, the project facts, and the shipped standard texts are read.
An override holds for its exact version only and rejects blank or all-null entries. Both `PackagePath` (rooted or `..` escaping
its package root) and package/override license text files (canonicalized via OS directory + open-handle path resolution in
`ConfinedFile`) are strictly confined; escaped files are never read or added to package inputs. A failed run deletes the old
output and never writes `--package-inputs`, so a stale inventory is never embedded. A host-provided reference (`Private="false"`)
and its closure are left out of a plugin's inventory.

**Easy to miss.** The resource name is `LicenseInventory.ResourceName` (`Sync:` with `_NiEmbedLicenses`). The TSV columns are
written by the targets and read by `FactsFiles.cs` (`Sync:`). The 16 MiB checks of the tool follow
`LicenseInventory.DefaultMaxInventoryBytes` and `licenses.inventorySize` (`Sync:`). The `Runtime` entry names the framework band
(`10.0`), never a patch version. The vendored texts and their digests: [`bundled-assets.md`](decisions/bundled-assets.md). Decision:
[`license-build-tool.md`](decisions/license-build-tool.md).

## Plugins.Abstractions

**Flows.** An application derives its plugin interface from `IPluginModule<TBuilder>` and its builder from
`IPluginBuilderStage`; a plugin marks its entry type with `PluginEntryAttribute` (and optionally
`PluginRequiresHostAttribute`) and implements the interfaces of its kinds. The loader reads both attributes from metadata;
the plugin receives `IPluginContext` and `IPluginLog` when it starts.

**Invariants.** The package defines no plugin kind and names no application type. `SemanticVersion` is the one version
grammar of plugins and hosts.

**Easy to miss.** An entry type must list its kind interface in its own declaration; the scan does not walk base types.
`IPluginBuilderStage.Discard` after `Commit` withdraws what the commit published.

## Plugins.Loader

**Flows.** Scan → accept → load → configure → commit → start → stop. `PluginLoader.Scan` reads every candidate file's
metadata (no code runs) and applies the selection (host fit, built-in, highest version, first in load order); the
application shows the rows and licenses and gets acceptance; `LoadAsync` loads each admitted assembly in its own
`PluginLoadContext`, constructs the entry type, configures it once per defined kind, and commits all its builders or
discards them; `PluginLifecycle` starts the plugins in load order and stops them in reverse. Calls after the start go
through `PluginGuard` and `PluginCalls`.

**Invariants.** No plugin code runs before `LoadAsync`. Kinds are matched by namespace, name, and defining assembly of the
interface. Every assembly the application ships is shared with the plugins; a plugin's other dependencies resolve from its
folder. All or nothing per plugin. One plugin per name; a built-in always wins its name. The loader and the abstractions
name no application type. Decisions: [`plugin-metadata-identity.md`](decisions/plugin-metadata-identity.md),
[`plugin-version-selection.md`](decisions/plugin-version-selection.md), [`plugin-kinds.md`](decisions/plugin-kinds.md),
[`plugin-in-process.md`](decisions/plugin-in-process.md), [`list-row-heights.md`](decisions/list-row-heights.md).

**Easy to miss.** The scan cache stores facts of a file, never decisions; the selection runs on every scan. `Commit` and
`Discard` are refused while a configure call runs: the loader sets `ContributionRecorder.IsConfiguring` around every
configure call, and every kind's builder must read it in both members (the compiler cannot check that a new kind does).
The name grammar of `PluginIdentityRules` calls `SettingNames` of the settings library instead of copying it. The
context-name prefix `Plugin:` of `PluginLoadContext.NamePrefix` is what an application's fault handler reads to name a
plugin. Calls are contained inside the process, but a thread the plugin creates, `async void`, a stack overflow, and
out-of-memory still end it. A folder in the plugin paths is searched non-recursively.

## Plugins

**Flows.** A plugin of Network Inspector's kind implements `IPlugin` and declares its contributions on `IPluginBuilder`
in `Configure`: stack contributions, settings, sources, and exporters.

**Invariants.** `IPlugin` has no member of its own; identity, version, and licenses come from metadata.

**Easy to miss.** The contract assemblies are provided by the application; a plugin references them with
`Private="false"`, so its license inventory leaves them out.

## Plugins.Registry

**Flows.** Stage → probe → publish snapshot → disable. `NetworkInspectorPlugins.Kind(registry)` gives each plugin a staging
builder; at commit the registry probes the staged stack contributions and settings against a real stack and settings
manager and publishes one immutable snapshot; `Disable` withdraws a plugin's contributions with a reason.

**Invariants.** Readers see one consistent snapshot. A registration that breaks a rule fails its plugin at commit and
publishes nothing of it.

**Easy to miss.** `NetworkInspectorContributionKinds` is the order `ni plugins list` prints the counts in.

## BaseApp.Core

**Flows.** Build: `CoreBuilder.BuildAsync` checks the identity (its version must be a semantic version), creates the settings
folder, registers every shared settings group with its UI name, then the settings library's own limits, the 41 limits of
`BaseAppLimits.All`, the base settings, and the application's `SettingsDeclarations` of the application scope, loads the stored
values, applies the `--set` values of the run (checked by `ValueRules` like any other value), opens the log file and the message
hub, reports every load warning as a Warning, attaches the texts, and opens the active profile (`ProfileService.TryOpen`: the
`--profile` name, else `active-profile.txt` (written with `default` on a fresh folder), else `default`; base profile
settings, profile declarations, load, the stored-value check of `ValueRules` (`ui.scale` through its enum choices; `ui.scale.set`
through `ScaleRule`), then the profile-scope overrides). Emit: `MessageHub.Emit` probes the published
table lock-free; a repeat counts on its entry with one compare-exchange, and only a count that is a power of two reaches the log
file and raises `Changed`; a new entry takes the one insert lock, joins the table and the ring in arrival order, and a full ring
replaces its oldest entry. Under the same lock the insert looks its identity up in the deletion memory (the identities
`TryDelete` recorded, oldest first, at most the live `messages.entries` ceiling; `Clear` records none): a found identity leaves
the memory and the new entry starts with `Returned` set, which the page shows as the mark `new` and `messages.list` as
`returned`. Log writer: `LogFile.Write` queues a line into a bounded channel without blocking; one writer task
escapes, writes, rotates at `log.fileSize`, and trims the folder to `log.files` across starts. Commands:
`CoreBuilder.Commands` holds the `CommandRegistry` while plugins and the application add typed commands; `BuildAsync` freezes
it (a destructive command without dry run, an unknown target kind, a broken example, a secret that is not a string, or a
target kind's reset command that does not exist or is not targeted at that kind stops the start with exit 1). Actions: `CoreBuilder.Actions` holds the `ActionRegistry` (subject kinds and `ActionDefinition`s);
`BuildAsync` freezes it right after the commands, adds every target kind as a subject kind, and stops the start with exit 1 for
an undeclared subject kind, a missing command, or an id or kind taken twice; a plugin's commit adds its kinds and actions after
its commands, all or nothing, and its parameters and check functions run through `PluginContainment`. `CommandPipeline` runs every submission, from every origin, through one check order; the first failing check answers: name → origin → license gate →
running application → `commands.parametersSize` → strict parameters → validator → target → confirm and dry run → disabled
plugin → dispatch. A `Read` runs inline; every other kind waits on one serial queue, keyed by the command's own queue, else by
its target instance (`kind:instance`), else `app`. A full queue answers with the `commands.queuePerTarget` sentence. A
plugin-owned handler or validator runs through `PluginContainment`, which bounds it by `plugins.callTimeout`, counts its
faults, and disables the plugin once its abandoned calls reach `plugins.abandonedCalls`. Base commands: `BuildAsync` registers
the base families (`BaseCommandSet`: messages, jobs, catalog, journal, `app.status`, texts, licenses, plugins, settings,
profiles, files, instances, actions, UI, popups, dashboard, widgets) with owner `Base` before the freeze;
their handlers read `BaseServices`, to which the composition binds the pipeline and the plugin seam. Journal: after a
successful change or destructive command (not a dry run, not `journal.replay` itself, whose replayed lines are written with
origin `replay`, while `commands.journalEnabled` is on), the queue
consumer serializes the parameters with secrets masked and queues one JSON line; one writer task writes it into
`journal/journal-{UTC stamp}-{pid}.jsonl` and rotates by `commands.journalFileSize` and `commands.journalFiles`. Replay:
`journal.replay` reads the file line by line with a `PipeReader` and runs each line through `RunJsonAsync` with origin
`Replay`; the first answer that is not ok, or a line whose secret holds the mask, stops it with the line number, and it runs
only the lines it counted first. Status: `app.status` reads the `StatusRegistry`, whose
plugin fields run side by side through `PluginContainment`, so one read waits at most one `plugins.callTimeout`. Jobs: the
composition owns one `JobManager`; its dispose stage stops the jobs within `jobs.stopWait` (`off` waits for every job) and names
each job left running with the hit sentence of `jobs.stopWait`.
Start sequence after the commands are frozen: the plugin scan reads metadata only (paths: the application plugin folders of
`PluginKindRegistry.AddApplicationFolder`, each inside `AppContext.BaseDirectory`, then `plugins.paths`; host version and name
from the identity); the `PluginHost` gives each row its origin (`PluginOrigin`: built in, application folder, or setting) from
that order, because the scan names each file once by its first path; the `PluginHost` and the `PluginContainment` are built
before any plugin builder exists; the
`LicenseGate` hashes the application's embedded inventory (read bounded by `licenses.inventorySize`) merged with the admitted
plugins and opens on a valid marker `licenses/accepted-{hash}.txt`; then the pipeline and the base status fields. Acceptance:
`license.accept` (or `--accept-licenses`) with the shown hash writes the marker and opens the gate; another process's marker
opens it too (a file watcher, and a re-read of the marker by a closed-gate check: every check without a watcher, at most once
a second with one). `StartPluginsWhenAcceptedAsync` waits for the gate,
then loads the plugins: construct, configure per kind through `BasePluginBuilder`, commit (commands through `TryAddLate`,
status fields, texts, settings), then starts them in load order through `PluginLifecycle.StartAsync` with one
`CorePluginContext` each; a start that throws or passes `plugins.startTimeout` disables that plugin through the containment,
and `plugins.settled` turns true only when every plugin started or failed. Settings: `settings.set` and the Settings page call
`SettingsService.TrySetPending`, which parses with the library, checks `ValueRules`, and stores the value as the pending value
shared by every window and agent (a refusal is kept as state `Invalid`); `settings.apply` applies the pending keys of one scope
and saves only those keys with `SaveChangedAsync` (application and profile scopes; an instance scope lives in memory and ends with
its target instance). UI: the shared state is named parts of `UiStateStore` (`ui.page`, `ui.popups`, `ui.dashboard`,
`ui.detailsShares`, and the application's);
only a changing command handler sets a part (`ui.navigate`, `ui.popup.*`, `dashboard.*`, `widget.*`, `ui.details.resize`), each change raises its
version by one, and a `Watch` delivers the newest value at most `maxPerSecond` times a second with one trailing delivery. The
popup stack, its count check against `ui.popupsOpen` (one bound over all pages), the one-per-widget check of a widget popup
(`OpenPopup.WidgetId`; `InvalidState` naming the open one), and the page stamp of the new entry
(`OpenPopup.Page`: the named page, else the open page for origin `ui`, else the start page; none for the close question,
`PopupService.TryAskToClose`) are one compare-exchange on the part. `widget.close`, `dashboard.reset`, `dashboard.import`, and
`dashboard.importUndo` cancel the widget popups of the widgets they remove (`PopupService.CancelForWidget`) inside their handler; the handler of `ui.popup.open` refuses a
widget that is not in the layout, which holds because the open and every remover run one at a time on queue `app`. The close question is the one change of a part outside a
command: the service pushes it in a scope of the base (`base.closeQuestion`), so it is never journaled and a replay never asks
to close; at most one is open (published by compare-exchange). `PageRegistry.PagesChanged` cancels the popups of a page
that is no longer visible: in one compare-exchange inside the remover's command, else through `ui.popup.cancel` on the answer
loop. The origin reaches `TryOpen` through `CommandScope.Origin`. Widget ids come from one counter
that continues after the largest restored id. `ui-state.json` is written a second after a change (one timer per burst) and at
exit, through a temporary file and a move; at start it is restored only in a window mode (`Web`, `Desktop`): structural damage
(over `ui.stateFileSize`, invalid JSON, deeper than 64, no object, another format) gives the defaults, one Warning, and
`ui-state.json.damaged`; a bad entry gives its default with one Warning; a widget of a type no one registered is kept. The file
holds an optional object `"detailsShares": {"messages": 0.4}` (the share of the page height per page id, keys in ordinal order,
written by `DetailsSharesState` through `ui.details.resize`); a file without it reads as no stored share, so the format version
stays 1; an entry with a key over 256 characters or a value outside 0.15 to 0.85 is left out with one Warning and its page
shows the default share.
`CloseImpactRegistry.ReadAsync` runs base and application providers inline and plugin providers through the containment side
by side. Rows: one writer appends to a `GrowingStore<T>` (chunks of 65,536 values, two directory levels, 64-bit indexes) and
publishes the count after the value; a `GrowingStoreRowSource<T>` notices growth once per interval and pairs each count with
its generation, one notice at a time and never going back; a list reads below the count of the notice it acts on.
`MeasuredRowHeights` maps scroll fractions exactly below 100,000 rows and by row / count above ([list-row-heights](decisions/list-row-heights.md)). Profile switch: `ProfileService.TrySwitch` opens the new profile's manager fully, then publishes it with
one volatile write, writes `active-profile.txt`, and raises `ProfileChanged` once with the discarded pending keys. Shutdown: stop
accepting commands, stop the gate's watcher, save the UI state, stop jobs, stop the plugins (`Stopping` first, then reverse load order, bounded by
`plugins.stopTimeout`), close the journal, flush the log, release the settings.

**Invariants.** The repeat path is lock-free and allocation-free. A slot's count word holds the arrival count while live and its
bitwise complement once retired, so a repeat never counts on a removed entry. Every message is kept (in a type count), removed by
the ring (in `MessageCounts.Removed`), or deleted by a person; there is no rate limit. The list is in arrival order, and a view
never copies it. The core never calls `SettingsManager.Save()`; a run override is never written. Profiles live only under
`<settings folder>/profiles/<name>`; nothing at the top of the settings folder is listed as a profile, and any valid
folder name is allowed inside `profiles/`. Plugins stay completely off (no scan, no load, no plugin settings, limits,
pages, commands, status fields, license groups, or `/_plugins/` routes) unless the application calls `EnablePlugins()`
with at least one plugin kind. The core references no web, desktop, or extensions framework
(`CoreDependencyTests`). Every submission writes exactly one `CommandLog` entry, refusals included. A handler exception never
reaches the answer: the caller gets `Failed` with a fixed sentence, the hub gets the exception. Every answer object with text from files, plugins, or other
clients carries `untrusted` naming those members (`UntrustedMarks`, a modifier of `BaseJson.Options`, so every surface gets it).
List cursors (`ReadPaging`) are sealed per process: by version and position, or by a strictly decreasing key for the message list
and the command log, which a new entry at the front never invalidates. Each queue has one consumer, so
two changes to one target never overlap. After start, plugin code is never called raw: every call goes through
`PluginContainment`. A disabled plugin stays disabled for the rest of the run. A replay runs every line through the pipeline,
so the name check, the origin policy, the license gate, and strict parameters apply as for any caller; a line also runs only
when its command allows the origin that started the replay, so an agent cannot replay a command denied to agents. A journal line never holds
a secret value, and no journal line is dropped: a full queue makes the submitter wait. No plugin code runs before the gate
opens: the scan reads metadata, and the load waits for `Opened`. The marker is valid only with the exact content
`sha256 {hash}\n`. A plugin's contributions reach the registries only in `Commit`, all or nothing; a later `Discard` withdraws
them by disabling the plugin. Every delegate a plugin supplies is marked where `BasePluginBuilder` takes it (the command
carries the unique plugin name, a status field is a plugin field), so nothing calls plugin code raw. A reader takes the active
profile once per read (`ProfileService.Current`), so it never mixes two profiles. Run overrides are never saved. A value enters
only through `ValueRules`: the page, `settings.set`, and `--set` refuse it with the same sentence. A plugin's settings
handler runs through the containment and never on the thread that applied the settings. An agent origin (REST, MCP, replay)
never sets or restores an `access.*` key, and neither does any call over HTTP (`CommandContext.ViaHttp`, also with the `cli`
label). UI state changes only inside a command handler (`UiStateStore.Set` throws elsewhere). Widget and
popup ids are never reused in a run. A store value is written before the count that covers it; a store has one writer; a row
notice pairs a count with the generation of the store it was read from, and within one generation counts never fall. Dashboard entries of a missing plugin are kept in the layout and the file. Decisions:
[`log-file-per-process.md`](decisions/log-file-per-process.md), [`typed-texts.md`](decisions/typed-texts.md),
[`plugin-in-process.md`](decisions/plugin-in-process.md), [`list-row-heights.md`](decisions/list-row-heights.md),
[`tooltip-follows-target.md`](decisions/tooltip-follows-target.md), [`profiles-folder.md`](decisions/profiles-folder.md),
[`plugin-opt-in.md`](decisions/plugin-opt-in.md), [`network-paths-rule.md`](decisions/network-paths-rule.md),
[`file-picker-timeout-and-multipick.md`](decisions/file-picker-timeout-and-multipick.md).

**Popup answers and agent files.** An accepted `ui.popup.answer` closes the popup and writes the type's answer command to the
`PopupService` answer channel; one loop (started with the composition, ended in the shutdown) runs it with the answerer's origin.
Invariant: no command runs inside the `ui.popup.answer` handler (it would wait on queue `app` for itself). `AgentFileAccess` reads
the live application settings on every call and is the one check of an agent's path (`files.list`, `files.drives`, the file
browser answer, `dashboard.export`, `dashboard.import`, `journal.replay`, `sample.import`). `BoundedFileAccess` runs
`files.drives`, `files.list`, and `FileBrowserRules.CheckAsync` off the calling thread behind a bounded worker pool and the
live `ui.fileListTimeout` duration limit (abandoning blocked OS calls without freezing the UI or command pipeline, observing
late faults, and answering `LimitExceeded` or `Cancelled`). On Windows, `NetworkPaths` classifies every UNC form,
unknown device form, network drive, and symlink/junction chain (up to 63 hops, fail closed) without contacting targets; while
`access.networkPaths` is off, `AgentFileAccess` refuses network paths before any file-system touch regardless of
`access.restrictAgentFiles`, and `PluginLoaderOptions.PathRefusal` enforces the same rule at plugin scan (exempting the
application's own plugin folders).

**Security (residual).** In-process containment covers exceptions and hangs (a hung call is abandoned, not stopped); a plugin's settings
registration and its views are contained against exceptions only, because an abandoned registration would keep writing into the
live settings and a view runs on its window's renderer. An unhandled
exception on a thread a plugin created, an `async void` method that throws, a stack overflow, and out of memory end the process;
.NET offers no way to contain them in one process. A link or network drive created between the file or network check and the use
of the path (by a process of the same user) passes the check.

**Easy to miss.** The group `limits` of the Settings page is a page group (`SettingsPageModel`), not a settings group: a limit
row keeps its own settings group in `settings.read`.
**Easy to miss.** A kind reset crosses three types without a call between the command and the settings: after a command answers ok
(not a dry run) whose name equals `TargetRegistry.TryGetReset(target kind)`, `CommandPipeline` raises `TargetRegistry.ResetDone`
on the instance's queue, and `SettingsService` (subscribed in its constructor) runs `ActivateReset` for the instance's scope,
which releases the base's own `WaitingForReset` marks (the settings library applies every value at once). The reset command's
name lives in the application's `AddTargetKind(…, resetCommand)` and in its command definition (`Sync:` in the sample's
`SampleApplication.Configure` and `SampleCounter.Restart`).
**Easy to miss.** An application plugin folder is resolved against the base directory of the process that composes the
application: the sample's folder `plugins/sample` is filled by the build of the sample and, for the in-process hosts, by the builds
of `NetworkInspector.BaseApp.UiTest` and `NetworkInspector.BaseApp.Tests` (`Sync:` in the three project files and
`SampleApplication`). `PluginHost.PathComparer` must compare paths as the scan does (`ScanCache.PathComparer`, `Sync:`).
**Easy to miss.** `BaseAppLimits.All` and the register [docs/limits/base-app.md](limits/base-app.md) list the same keys in the same
order (`Sync:`). The last segment of an option form's field key is the result property (`sample.counter.startValue` →
`NewCounterResult.StartValue`, `Sync:` in the sample). The log file name pattern is written by `LogFile.TryOpen` and the rotation and parsed by the trim (`Sync:` in
`LogFile`). A repeat does not move its entry; agents page messages by id, not by version. Rejected for the message list: a rate
bucket (it drops messages), an order by last arrival (a repeat would reorder every page), a copy per refresh (cost grows with the
list). `ApplicationIdentity.AttachFolderName` and `BaseFolders.Run` name the attach-record folder below the identity's default
application data folder (`UseSettingsFolder` changes only the settings root, not attach records). `CommandScope` is async-local: a
command that submits to the queue it runs on (directly or through a chain A → B → A) is refused with `InvalidState` instead of
waiting for itself. The factories of `CommandResult<T>` live on the non-generic `CommandResult` (CA1000). Plugin-owned means
`RegisteredCommand.PluginName` (the unique plugin name), never the owner text, which is a display name and may repeat.
`journal.replay` runs on its own queue `journal`: its lines run on queue `app` or a target queue, and the re-entrancy refusal
would stop them if the replay held one of those. Journal lines of one queue are in run order because the consumer writes the
line before it starts the next command; lines of different queues interleave. The marker name embeds the hash, so `LicenseHash.IsValid` and `LicenseHash.Compute` share one format (64 lower-case hex). The delegate
list of `BasePluginBuilder` and the guard rows of [plugins/guide.md](plugins/guide.md) § 10 describe the same calls (`Sync:`).
A plugin kind is accepted only when its interface comes from an application assembly, never from the plugin file itself (the
loader's kind matcher): a kind interface belongs in a contract assembly, as the core tests' `TestKind` shows. Built-in plugins
are part of the application's own license inventory and get no entry of their own. `active-profile.txt` sits in the settings
root, not in a profile folder (a profile folder holds only group files). The journal decision is taken as a command starts:
the `settings.apply` that turns the journal on is not recorded, the one that turns it off is. A `--set` key whose first word no
setting uses waits for the plugin load when plugins are admitted, then becomes one Warning; any other unknown key exits 2.
Plugin settings declarations run again on each new profile manager and each new instance scope; their stored values on disk
belong to the plugin's own group. The base page icon names are `Sync:` with the `Icons` constants of the web package. The part
prefix `ui.` is the base's. A plugin page is registered with `Owner` = the unique plugin name and a guarded availability
(`PageRegistry.Guarded`); a plugin popup carries its containment (`PopupType.AttachContainment`, the same plugin may attach again
in a new composition). A one-shot tool or an agent-only run never restores or writes `ui-state.json`, so it cannot overwrite what
a running window saved.

## BaseApp

**Flows.** Start (`BaseApp.RunAsync`, one run per `BaseApp`): (1) the identity is checked first, so a broken one exits 2
without creating anything; (2) a usage problem of `CommandLineParser.Parse` exits 2, `--help` prints `CommandLineParser.Usage`;
(3) `CoreBuilder.BuildAsync` composes the core (settings folder, profile, run overrides, log, plugin scan, gate); (4)
`WebSessionParts.Open` wires the token, the sessions, and the start links (the token line is the first output line when
`access.requireToken` is on), the logging provider, and the agent runner; (5) `WebHost.StartAsync` builds Kestrel on
`127.0.0.1` only (configuration sources that could add an endpoint are cleared), takes `--port <n>`, else a port the system
picks (`--port auto` or the setting `app.portAuto`, no fallback and no taken-port message), else `app.port`, and falls back to a
free one when that preferred port is taken; (6) the address (a start link when the token is on) is printed, the fallback becomes one
Info message, the browser opens in web mode; (7) the plugin start begins (`StartPluginsWhenAcceptedAsync`) and the run waits for
a stop source (`app.exit`, Ctrl+C, SIGTERM, the caller's token). Request pipeline: `LoopbackGuardMiddleware` (exactly one own
`Host` and loopback peer, else 400; every `Origin` own, else 403; before routing and before any body read) →
`AccessGateMiddleware` (bearer token or `ni-session` cookie when the token is on; `/start?key=` consumes a start link) →
`WindowConnectionMiddleware` (tracks `/_blazor`) → `ApiHeadersMiddleware` (`no-store`, no `Access-Control-*` on every
`/api/` answer, also the 404 and 405 of routing) → `AgentLimitsMiddleware` (`/api/…` and `/mcp` only: the connection
is recorded in `AgentClients`, a slot of `AgentSlots` is taken within `agent.connectionWait`, the body is read into a
pooled buffer within `agent.requestSize` and `agent.requestTime`, so no handler reads from the network) → routing
→ REST (`RestEndpoints`: each route builds the parameters of one command and runs it through `AgentCommandRunner`
→ `CommandPipeline` with origin `rest`; `GET /api/openapi.json` is written by `OpenApiDocumentWriter` from the
catalog and cached per catalog by `OpenApiDocumentCache`) and the Blazor Server components (`App`, `Routes`, `Shell`,
`PageHost`). MCP: a tool call (`/mcp`, stateless streamable HTTP, or `--mcp-stdio`) → `AgentTools` (argument checks,
mapping) → `AgentCommandRunner` → `CommandPipeline` with origin `mcp`; the stdio form (`McpStdioSession`) takes the
raw standard output first, redirects `Console.Out` to standard error, composes the core without a host, and serves until
the input ends. The listen endpoint's connection middleware removes a closed connection from `AgentClients`. Command-line verb
(`run`, `help`, `license show`, `license accept`; `VerbRunner`): the settings folder of the call → `AttachRecords.FindLive` →
exactly one live instance: `AttachedChannel` (REST with `X-Ni-Client: cli`, the token from standard input with `--token-stdin`)
→ origin `cli`; else `StandaloneChannel` (a core of its own in `StartMode.Tool`, origin `cli`), wrapped in `AppStop` (`SetActivity`
names the verb step before channel disposal and `ShutdownProgress` names closing steps during standalone disposal: first stop
signal exits 0 without stopping an attached server, 1 s waiting hint on stderr, second stop signal exits 130). `WebSession` writes the attach
record after the address line and deletes it at shutdown. Shutdown:
`WebHost.EndWindowsOnDisconnect` first shortens the disconnected-circuit retention to 500 ms and snapshots the windows connected
now (`WindowCounter`, fed by `WindowCircuitHandler`); then the window connections are aborted (`WindowConnections.CloseAll`: one stop token whose registrations each open window request
disposes when it ends, so no abort reaches a request that already ended), the host stops
with `agent.requestTime` as the drain wait and disposes only after the snapshotted windows have ended (at most 10 s), so no
circuit ends on disposed services; the plugin start ends, then the core disposes. An unhandled exception writes one
line to standard error and, through `LogFile.TryWriteNow`, to the log file before the runtime ends the process
(`UnhandledExceptionReporter`, which names a plugin through `PluginAttribution`).

**Invariants.** The host listens on loopback only. The guard runs before routing and before any body read. `App` is the one
owner of `<title>`. The host stops before the core. The token lives only in memory and on standard output; the redactor masks
it, every live start key, and the last 16 retired keys in every log line. A rotation ends every session except the one the
rotating window reserved (`WindowSession.RunKeepingSessionAsync`). Agents (REST, MCP, replay) never reveal the token and never
set or restore an `access.*` key; a REST call labelled `cli` counts as an agent for that key family. Standard output of a
stdio session carries protocol lines only. Agent bodies are buffered before routing,
within the agent limits.

**Security (residual).** An open Blazor circuit needs no further HTTP request, so a window connected before a rotation keeps
working until it reloads. A process that reads standard output or the browser history before the window uses the start link can
enter first. A fault that ends the process (a thread a plugin created, `async void`, stack overflow) is named, not contained.

**Easy to miss.** The web package declares four settings of its own (`app.port`, `app.portAuto`, `access.requireToken`,
`log.level`; `WebSettings`). A project that starts a host must use the Web SDK; a test project referencing such a project must not set
`RequiresAspNetWebAssets` again (the framework script would be added twice). The static web assets manifests
(`{name}.staticwebassets.*.json`) and the scoped CSS bundle follow the host's application name: the entry assembly in a process,
`HostSeams.ApplicationName` in a test; the UI tests host the sample with the name `sample` and copy its two manifests into their
output (`_CopySampleAssetManifests`), so they serve exactly the sample's assets without the Web SDK. `CommandLineParser.Usage` and the README § Start
options are one text (`Sync:`). A process-level plugin fault ends the process with one line naming the plugin, the same text the
plugin guide § 11 shows. The framework writes the request line of `/start?key=…` again after the key was consumed, which is why
retired keys stay redacted.
The fold rule of a tool row lives twice, in `ToolOrder.Fold` and in `ToolRow.razor.js` (`rank`; `Sync:`). The status bar's order
lives twice too: `ShellContributions` sorts the items by priority (ties by declaration) and `StatusBar.razor.js` ranks the rendered
`data-priority` the same way to fold. The `data-state` words of `StatusBar.StateName` are the selectors of the dots in
`Styles/shell.css`. Every icon place draws through the run's one `IconCatalog` (a singleton built at `Build` from `Icons` and the
icons of `ShellBuilder.AddIcon`, which `ApplicationIconCheck` re-serialized through its allow list), so `IconView` is the only
component that places icon markup raw and an unknown name draws `Icons.File`; the icon name rule lives twice, in
`IconCatalog.IsValidName` and in BaseApp.Core's `PageRegistry` and `ActionRegistry` (`Sync:`). The declared `Tool`
shares its name with `ModelContextProtocol.Protocol.Tool`: the package's and its unit tests' `GlobalUsings.cs` alias `Tool` to the
declared tool, and the MCP code (`AgentTools`) names its type in full.
The OpenAPI document is generated from the command catalog, never edited; a new command or a changed schema changes it with no
edit in the web package. `RestErrorBody` and the hand-written error path of `RestAnswers` are one shape (`Sync:`).
The MCP HTTP transport is stateless on purpose: a session or a GET event stream would hold agent slots without end. The
license hash includes the MCP packages (`ModelContextProtocol.*`), so adding or updating them changes the hash once.
`CommandErrorJson` is the one error object of REST and MCP. `docs/limits/base-app.md` is generated by `NetworkInspector.BaseApp.LimitRegisterTool`
(`LimitRegister.Render` over `BaseAppLimits.All`); a limit changes in its declaration, then the tool runs again.
The first frame of a window (`App.razor`) takes theme, UI scale, and language from the profile (`Appearance`) and links
`/_base/tokens.css`, then `/_base/base.css` (or the application's replacement), then the application's sheets (`StyleAssets.HeadLinks`);
the breakpoint literals of `Styles/*.css` follow the `StyleValues` constants and `BaseStylesheet.Order` lists the files of `Styles/`
(both `Sync:`). The layout bands follow the UI scale through the window container on `body` (`ni-window`): each band is a
container query in rem, and `shell.js` caps the scale a narrow window shows (320 layout px at least) and names the band in
`html[data-band]`; the first frame carries the chosen scale, the script corrects a narrow window when it starts. The license
inventory of an application lists the assets of the libraries it references (the font and icons of this package).
Attach records live below the default settings folder (`run/`), whatever folder an instance uses; they hold no secret (no
token, no key), and no `token` verb exists. The `X-Ni-Client: cli` header is a label, not a proof (the access gate still
applies), and it is not in the OpenAPI document.

**Shell flows.** A window opens at `/` or `/{page id}` (`Shell`, the routed component, inside `AppearanceHost`, which cascades
`ShellView` and renders the context menu and the toast). The prerender paints the shared open page (`PageRegistry.OpenPage`) or a
deep-linked page that is reachable now; the interactive start runs `ui.navigate` for a deep link that differs from the shared page
(`PageHost`; a refusal keeps the shared page and adds a notice, except an unknown Settings tab: the window opens Settings on its first tab, Profile, and the page names the tab), and every later change of the shared page moves the address of
every window. Page popups: the shell's `.ni-page-popups` box spans the page column from the top row to the page area (grid lines
`top-start` to `page-end`, every band) and holds `PopupLayer` of kind `Page` for the shown page; it renders the entries of every
page (`PopupLayer.Arrange`), shows those of the shown page, and keeps the others hidden, so their views survive a page switch. While
one shows, the top row, the notice slot, and the page area are `inert`; the rail and the status bar are not. Gate layer: the
application-wide gates make the whole shell body `inert`: while the licenses wait, each window shows `LicensePopup` above
everything and no page (the shell renders `PageHost` only after acceptance, so a deep link opens then); Accept is its one action
and runs `license.accept`; Escape and a press outside do nothing. Loading screen: after acceptance and until
`PluginHost.AllSettled`, `LoadingScreen` lies over the shell and names the plugins still waiting or starting. The close question (no
page, `PopupService.TryAskToClose`) renders in `.ni-window-popups` (`PopupLayer` of kind `Window`) over the whole window, above
the loading screen and below the license popup; while it shows, no page popup is operable. A detached window (`DetachedPage`)
shows no page, so it renders only the window layer. Below 744 layout px `AppMenuPhoneButton` has its own grid cell (`menu`) at the start
of the top row line and lies, with the drawer, on `--layer-drawer` above page popups, so the one global button stays usable. The layer numbers have one home, the `--layer-*` tokens of `StyleValues`
(their comment states the order and why); `Shell/LayerOrderTests` checks it pair by pair. Plugin files are
served under `/_plugins/{name}/` only after acceptance and only for a loaded plugin (`ShellEndpoints`). Blazor starts from
`shell.js` with its reconnect options; `#components-reconnect-modal` (`ReconnectNotice`) shows `Reconnecting…`, and a failed probe of
`/_base/alive` while the browser is online shows that the application ended. A UI action runs a command with origin `ui`
(`ShellCommands`); events from other threads reach a view through one `RefreshCoalescer` per view (at most ten refreshes per
second), UI state parts through `UiStateStore.Watch`. The frame: the page rail (`PageRail`, every visible page in `MenuOrder`:
the working pages arranged into rail groups per owner block by `RailGroups.ArrangeByBlock`, then the base pages of `MenuOrder.BaseRank` as a fixed lower block;
collapsed to icons by default) with `AppMenu` on
top from 744 layout px; below it `AppMenuPhoneButton` opens the drawer with `AppMenu InDrawer` and the pages. `AppMenuTree.Build` makes
the menu, commands only, from the live state (profiles, the application's and plugins' `MenuContribution`s, then the
application's live entries of `AppMenuEntries`, the guides) on a settings, profile, contribution, or `AppMenuEntries.Changed`
event and each time the menu button opens it, so each entry's check mark and enabled state
(`AppMenuEntry.Checked`, `State`) are read at the opening and a disabled plugin's entries show disabled (`PluginHost.TryGetDisabled`);
keys and submenus are `shell.js` (`initMenu`); the menu button's opening is deferred (`data-menu-defer`): `AppMenu` rebuilds
the tree and opens it through `openMenuRoot` only after that tree rendered, so an open menu never shows an earlier tree; a leaf's
click runs its command unless the leaf is disabled.
The top row: `PageTopRowOutlet` shows the
default title and the `SectionOutlet` that a page's `PageTopRow` (`SectionContent`) fills; its declared `Tool`s render through
`ToolRow`, whose module (`ToolRow.razor.js`) hides the tools of the lowest priority that do not fit and reports their ids
(`ToolRowBridge`), so the More menu lists them from the data by the same rule (`ToolOrder`). The status bar: `StatusBar` reads
the declared `StatusItem`s of `ShellContributions` (by priority) through their read functions on the window's dispatcher, at most
ten times per second through its `RefreshCoalescer`, signalled by `StatusItem.Refresh` (`ShellContributions.StatusRefresh`), a
plugin commit, and the sources of the base items (`JobManager.Changed`, `AgentClients.Changed`, the profile events; a new
`ShellView` for the language); it renders spans without handlers, and its module (`StatusBar.razor.js`) hides the lowest
priorities until the row fits one line. `BaseStatusItems.Declare` adds the base items in `Build`, skipping hidden ones.

**Shell invariants.** No command and no subscription runs during the prerender. One popover is open per window (`PopoverService`
over `ShellSession`). `shell.js` places it next to its trigger in fixed coordinates (`anchorPopover`): the preferred side when it
fits, else the side with more room; the start or end alignment by the trigger's half of the window; within 8 px of the edges. It
follows scrolls and resizes while open. Its DOM stays with its owner, so it keeps the owner's layer. `ShellScript` is the one caller of `shell.js`; modules are imported, never script-tagged twice. Exactly one
app-menu button shows per band (the CSS hides the other). Each application-wide function has one menu place: the base branches
Profiles and Help belong to the base (`AppMenuTree.CheckApplicationPath` refuses them as an application's branch), Exit is no
menu entry but the one control at the foot of the page rail (`RailExit`), a
plugin's entries sit under its own branch keyed by its unique name, and theme, UI scale, and language have no control outside the
Settings page. Nothing in the status bar reacts to a click or a key. A throwing welcome or about item (`ContributionBoundary`), a
status item whose read throws (`StatusBar.Read`), and an app menu entry whose check throws or that is disabled without a reason
(`AppMenuTree.Build`) are left out in every window with one Error per item and run; a
throwing page shows `PageFaultCard` inside its boundary while the shell keeps working. The page area hands its height to
`PageHost` and the host to the page root; only a root with `ni-page-fill` takes it, growing or shrinking to it but never below
its content's minimum, so parts that scroll themselves (lists, widget bodies) scroll inside the page.

**Shell, easy to miss.** The base page ids (`BasePages`) and the README page table are one list (`Sync:`). The class names and
`data-*` hooks of `Components/Shell` and `Components/Pages` are the UI tests' contract (`Sync:` with `Styles/shell.css`); the
`AppMenuTree` node keys (`profiles/…`, `app/<branch>/…`, `plugin/<name>`, `help/guide/…`) are the `data-menu` hooks of the UI
tests; a group separator is `role="separator"` without a hook. The top row's `SectionContent` belongs to the page: its faults reach the page's error
boundary, and it leaves with the page. The 744 layout px band is a literal in `shell.css` (as `46.5rem`) and in `BANDS` of `shell.js`
(the drawer close reads it there through the `ni:band` event, the context submenus and the app menu's fly-out submenus through
`layoutAtLeast`, `DashboardPage.razor.js` reads `html[data-band]`) (`Sync:`). An
unnamed `@container` query binds to the window container on `body` when no nearer container exists, so every container of the
base is named. The container also makes `body` the containing block of `position: fixed`; the fixed layers stay in place only
because `body` fills the window at (0, 0). `.ni-page-popups` is placed by the grid area names `top` and `page` of
`.ni-shell-body`, so a new row or area of the shell grid must keep them spanning the page's rows. A hidden page popup gives its focus trap up (a hidden
trap would hold Tab on the other page) and traps again when its page shows. The
reconnect texts of `BaseTexts` and `ReconnectNotice` are one pair (`Sync:`). `BaseStylesheet.Order` lists `Styles/foundation.css`,
`shell.css`, `overlays.css`, `pages.css`, `popups.css`, `forms.css`, `lists.css`, `settings.css`, `listpages.css`, `dashboard.css` (`Sync:`). The core's automatic return to the
start page after the open page was removed starts without the remover's execution context, so a remover that is itself a
command on queue `app` does not refuse it as a call that waits for itself.

**List flows.** Input (wheel, touch pan and momentum, thumb, keys, tap, right click, long press) → `VirtualList.razor.js`, which
shifts the rendered rows at once by the pixels not answered yet and queues one bridge call at a time with a rising sequence →
`ListBridge` → `VirtualList` (`IListInput`) → `ListController` (every value through `ListInput`) → `ListLayout` over the
`IRowHeights` → `RowCache.Cover` and `Pump` (at most `ui.listReadsParallel` reads, visible rows first, read-ahead one view in the
move direction) → `RowSource.ReadAsync`. The render writes `data-seq` (the last processed sequence); the module's
`MutationObserver` drops the acknowledged calls before the paint. `RowSource.Changed` arrives on a pool thread and is merged
into a `PendingChange` under one short lock; one posted call applies it on the circuit (growth follows the end or keeps the
rows; a replace keeps the reference item through `TryFind`). Copy reads the selection in row order once `ui.copyRows` allows it
and writes through `ClipboardWriter` (`clipboard.js`); `PasteButton` reads the clipboard only inside its own trusted click.

**List invariants.** No element height depends on the row count (a window renders at most 1,000 rows). Row indexes cross into
the browser only as decimal text in attributes, never as JS numbers. Reads ask only below the count of the applied notice, and a
read of an older generation or of a range the view left is dropped. Count and generation are always taken as one pair.

**List, easy to miss.** The `data-seq` protocol, the bridge method names and argument order, the key names, and the modifier
bits are one coupling between `VirtualList.razor.js`, `ListBridge`, and `ListInput` (`Sync:`); `PasteButton.razor.js` and
`PasteRules` share the status names (`Sync:`). Each list with columns writes one generated `@container` rule for its own container name: numbers and the
generated list id only, never owner text (`VirtualList.ContainerRule`). Measured heights move nothing on screen: the module
places the window by the anchor row's real `offsetTop`, and a list at its end stays at its end after a report. A native scroll of
the view (find in page, `scrollIntoView`) is turned into a list scroll and the native offset reset. The Windows clipboard stores line feeds as CR LF, so a copied text read back
there has CR LF line ends.

**Base page flows.** Messages: `MessageHub.Changed` (any thread) → one `RefreshCoalescer` per page (at most ten refreshes per
second) → `MessageRowSource.Refresh` takes an O(1) `MessageView` (narrowed: see below) → a replace notice → the `EntryList` (on `VirtualList`) keeps the
selected entry by its id and draws each shown row from `MessagesPage.EntryOf`; while the page shows, `messages.markSeen` runs at
most once per second, and a throttled mark schedules one trailing refresh. The hub raises `Changed` for a repeat only at the
powers of two, so a `PeriodicTimer` (every half second, `TimeProvider.System`) signals the same coalescer while the window is
visible and keeps counts and latest arrivals current within one second; it stops with the page. Clear all is an `ArmedClear`
(two presses, no popup) that the page disarms when it leaves; Copy all reads the whole view in steps of 256 rows into one
clipboard write. Narrowing (Messages): the `NarrowBar` keeps the window's narrowing in the tab's `sessionStorage`
(`ni.narrow.{pageId}`, read once at its first interactive render, written on every change), never in the circuit or a shared
service, so a reload keeps it and another window never sees it; it raises a `NarrowState`, which the page turns into a
`MessageNarrowing` for `MessageRowSource.Narrow`. While that narrows, each refresh that finds a new hub `Version` or a new
narrowing scans the view row by row, reading each row's fields in place (`MessageView.TryReadFields`, no allocation per row),
and keeps the passing rows in a reused index (the narrowed index, grown by doubling); the same pass counts the chips (each counts the entries that pass every other part). `Count`, reads,
and find then go through the index; a refresh with neither change keeps view and index. Without a narrowing the rows stay the
O(1) view and the pass only counts the source and instance chips, at most once a second; the type chips read `MessageHub.Counts`.
The index and the count tables belong to the page's circuit. Jobs, Commands, Plugins: their `Changed` event (Jobs also a 250 ms timer while a job runs, since progress raises no
event) → the coalescer → a fresh snapshot into `SnapshotRowSource.Replace`, which keeps its order (Jobs: pending and running
first, then ended newest first) and its narrowing (`Narrow`, a match function: Jobs by text, state, and instance; Commands by
text, origin, outcome, and instance, keeping the selected call by its sequence number; the chip counts come from one pass over
the snapshot) across every replace. The Plugins page reads `PluginHost.Rows`, the rows
`plugins.list` answers, so page and agents never disagree. The menu badges come from `BaseBadges` (unseen Errors and Warnings,
running jobs); the base status items `base.activity`, `base.jobs`, and `base.agents` follow `JobManager.Changed` and
`AgentClients.Changed` through the status bar's coalescer. The Welcome agent card reads `AgentClients.Read` in process (not
`agents.list`, so it writes no command-log entry) on `AgentClients.Changed` through its own coalescer and once a second while it
shows (the last request moves without an event).
Settings notices (across pages): the Settings page hands the `ApplyResult` of `settings.apply` to the window's `SettingsNotices`
(scoped, one per circuit), which adds `ShellNotice`s to `ShellSession` (`settings.restart`, `settings.reset.{scope}`; the action of
an instance's reset notice is the command `TargetRegistry.TryGetReset` names, run through `ShellCommands`). The notices outlive the
page. `SettingsService.Changed` (any thread) → `SettingsNotices` reads two volatile flags and hands one check to the dispatcher the
`NoticeStrip` attached (the strip lives as long as the window) → on the dispatcher it reads the rows of each named scope and
removes a notice none of whose values waits any more, so a reset by an agent clears the notice in every window that shows it.
Details: each list page wraps its `VirtualList` in `DetailsPanel` with its page id (`BasePages.MessagesId`, …) and passes its
selection (re-read on every refresh by id; `null` with `Gone` when the entry left the list, which the page also keeps when the list
then drops its selection, `DetailsPageRules.GoneAfterDrop`). The list's `OnEnter` (Enter or a double click; the module sends them
only when `data-enter` is set), the row menu's Details, or the top-row tool Details (`DetailsPageRules.DetailsTool`, `ToggleAsync`)
opens the panel after the next render; `OpenChanged` gives the page the state for the tool's pressed state. The open state lives in
`ShellSession` per window and page; the share lives in the UI state part `ui.detailsShares`, which `DetailsPanel.razor.js` changes
only through `ui.details.resize` (one call per finished drag or arrow key) and every window follows through `UiStateStore.Watch`.
The panel renders the selected entry only; the layout is CSS (`Styles/listpages.css`: covering on a phone, below the list from
744 layout px).

**Base page invariants.** A page re-renders per coalesced refresh, never per message, and reads only the visible rows. Every page
action is a command with origin `ui`. A disabled control always carries its reason. The busy pulse (`BusyPulse`) is the only
animation of the base, and reduced motion stops it. The pointer, never the window width, chooses the size scale: one pointer token
(`--target`, `Styles/foundation.css`) sets the target floor of every base control (`target-fine` for a mouse, `target-coarse` for
touch), and the last block of the token sheet (`StyleSheetWriter.CoarsePointerBlock`, unlayered after the `:root` blocks) switches
the list row and entry heights (`--list-row`, `--list-entry`) to their coarse tokens. Agent answers write times as UTC with `Z`
(`UtcTimeJsonConverter` in `BaseJson.Options`); the screen shows them in `DisplayZone` through `DisplayFormat`.

**Base page, easy to miss.** A replace clears the row cache; `ListController` keeps the item of the selected row from the last
replace, so a second replace before the row is read again keeps the selection (the Jobs page republishes every 250 ms).
Messages from a plugin carry the source `plugin <UI name>: <source>`, so no plugin can pose as another source.
The list drops the selection of an entry that left it after the page's refresh already marked it gone; a page that cleared the
mark on every dropped selection would show `Select an entry` instead of the gone sentence.

**Dashboard flows.** Gesture (header drag, divider drag, key, or double click, move button) → `DashboardPage.razor.js` (measures
the dashboard, shows the drag preview and the drop mark, sends one call per finished gesture: a double click is one `Resize` with
the left part 0.5, a press below 2 px of travel and a drag cancelled with Escape send none) → `DashboardBridge` →
`DashboardInput` checks → `DashboardPage` →
`dashboard.*` or `widget.*` command with origin `ui` on queue `app` → the layout part (`CoreComposition.Dashboard`) →
`UiStateStore.Watch` (at most ten per second) → every window computes its own view with `DashboardView.Compute` (the longest
prefix of the order that fits the scaled minimum widths; the widget chooser in the page's top row lists every column, shown or
hidden) → `WidgetFrame` per
column → `WidgetRegistration.Render` (strict state read) → the application's or plugin's `WidgetView<TState>`. Status lines go
through `WidgetStatusBoard` (one latest-wins slot per widget, set by the view, by `WidgetStatuses` by id, and by `widget.setStatus`)
to every window, where `WidgetStatusLine` repaints only itself through its own coalescer (the body never renders for a status);
the core reaches the board through `WidgetRegistry.StatusRoute` (`dashboard.read` `status`, `widget.setStatus`), which the web
package sets at build; `widget.close` and `dashboard.reset` drop the slot of every widget that left (`Forget`). The block state
stays per rendering. The palette runs `widget.setColor`; the frame
builds the class `ni-widget-c{n}` from the stored number only.

Header menu: the frame renders the widget's `SectionOutlet` once, inside `.ni-widget-own`. The header is a CSS container: from
24 rem the element stands inline; below, it is hidden, and while its popover id is open in `PopoverService` it is the menu's body,
placed and focus-trapped by the shell script (`TrapFocusAsync` and `ReleaseFocusAsync` from `WidgetFrame`, since `Popover` renders
nothing while closed). So the own controls stay one instance at every width. An own control that opens a popover of its own closes
the menu (one popover per window); the body stays shown at its place while that popover is open (`:has(.ni-popover)`).

Widget popups: `WidgetView.OpenPopupAsync` → `WidgetFrameContext` → `WidgetFrame` runs `ui.popup.open` with the widget and the
dashboard page (origin `ui`) and awaits `PopupService.WaitAsync` → every `WidgetFrame` of that widget watches the popup stack and
renders the entry in `.ni-widget-popups` (a box over the frame on `--layer-widget-popup`) with `PopupFrame` of scope `Widget` (no
focus trap; its own Escape); header, body, and status line turn `inert`, and the window's open popover closes. `PopupLayer` and the
shell's page `inert` skip entries with a widget.

Detach: the Detach click → `widget.detach` → `DetachLauncher` opens `/detached/{id}` from the issuing window (`openDetached` of the
dashboard module, inside the click's user activation) → `DetachedPage` (inside `AppearanceHost`: the window services without the
shell frame) attaches its circuit (`DetachedCircuitHandler`) → `DetachedWindows` counts the windows per widget → at the end of
the last window's circuit `widget.return`. A Return elsewhere turns the window into the notice and releases it without a return.

**Dashboard invariants.** One dashboard per application. The layout changes only by commands. Entries of a type that is not
loaded stay in the layout (hidden) and show again with their plugin. A widget's failure stays in its frame: the body's error
boundary shows the failure panel, and a header tool whose state check throws is left out alone (`WidgetToolsHost`); each failure is one
Error from the owner. The view of a window (width, UI scale, front widget, phone pick) is no command and is not shared. A widget
popup renders in every frame of its widget except a detached widget's dashboard placeholder, so each window shows it at most once;
a widget has at most one; closing the widget cancels it.

**Dashboard, easy to miss.** A view hands its `Tools` to its frame after each of its renders (`WidgetView` implements
`IHandleAfterRender` again), and only the header's `WidgetToolsHost` renders then, never the frame (that would render the view again).
The phone band is `@container ni-window (min-width: 46.5rem)` in `Styles/dashboard.css` and `html[data-band]` (with the
`ni:band` event of `shell.js`) in the module, the divider width in the module, `--divider`, and
`DashboardView.DividerPx` (`Sync:`). The palette size and names are `DataPalette` in the core; the size is repeated in `PaletteColors.All`,
`WidgetFrame`, the tokens `data-1` to `data-10`, the classes of `Styles/dashboard.css`, the `data-color` rules 1–10 of
`Styles/lists.css`, and `EntryView.PaletteValue` (`Sync:`). The header's containment makes it a stacking
context, so it rises to `--layer-toolbar-popover` while a popover or its menu is open inside it (`:has`). Razor finds only public
components, so `WidgetFrame`, `WidgetErrorBoundary`, and
`DashboardPage` are public and not meant for direct use. A page's Error names the page's owner (a plugin's UI name). The return of
a closed detached window depends on the circuit's end: the unload beacon, or the retention time when the window dies. The page host
compares parameters by meaning (null members left out), so the core's normalized form of a deep link keeps the shown page instead
of building it again.

## BaseApp.Desktop

**Flows.** Start with `--desktop`: `WebSession` asks `builder.Services` for an `IDesktopShell` (none → exit 2 naming
`builder.UseDesktop()`), and `DesktopRun.RunOnCallingThread` moves the web run (steps 2–7 of § BaseApp) to the pool while the
calling thread waits for the host. Once it listens, `IDesktopShell.TryCheckWebView` decides the surface: without a WebView the run
continues in the default browser with one Warning (`DesktopRun.WebViewMissingText`); with one, `DesktopHostState` is marked and
`IDesktopShell.Run` blocks the calling thread with the window loop (`DesktopShell` on `IDesktopPlatform`: Avalonia's detected
platform in a run, `AvaloniaDesktopPlatform`), so the caller of `BaseApp.RunAsync` must call it from `Main` before any `await`
(macOS needs the main thread). A window reaches its engine through `IShellWebView` (`NativeShellWebView` around Avalonia's
`NativeWebView`) and its clipboard through `IShellClipboard`; the shell's tests run the same shell on the headless platform with
stand-ins, so they open no native window and never touch the person's clipboard. The main window (`ShellWindow`, maximized by
`ShellWindowLayout`) enters through `RunningApp.IssueEntryAddress` (a start link with a one-time key, never the token) with
`host=desktop`; `DesktopHostMarker` turns the parameter into the cookie `ni-host`, and `App.razor` writes `data-host="desktop"`
and loads `desktop-host.js` (key and context-menu guards, the clipboard bridge). Close: `ShellWindow` cancels the close of the
main window (not an operating-system shutdown) and `DesktopShell.AskToClose` runs `DesktopCloseFlow` on the pool: the flow builds
`CloseReport` once (the one builder behind the dry run of `app.exit`, so the person and an agent read the same counts; the windows
section counts the windows besides the asking one) and copies it into `CloseQuestionParameters`, `PopupService.TryAskToClose`
shows it as the popup type `base.closeQuestion` (view `CloseQuestionPopup`) over every window (detached ones too; a second
request gets the same question). Close runs `app.exit` with origin `ui`; Keep, Escape, and a cancel change nothing; Review keeps
the run and runs `ui.navigate` (origin `ui`) to Settings on the answered tab with its first edited key as the search, falling back
to the first tab with the refusal's sentence as one Warning when the tab is gone; a refused popup (limit) closes with a Warning; a
failed question shuts the windows down. The end of the web run (`app.exit`,
Ctrl+C or Ctrl+Break, SIGTERM) stops the loop through `Stopping`. Detach in desktop mode: `DetachLauncher` opens a further
window through `IDesktopShell.OpenWindow` (`/detached/{id}?host=desktop`, title `<display name> - widget <id>`), and the window's
close returns the widget (`widget.return`, quiet when it was returned already).

**Invariants.** A window shows only pages of its own loopback origin (`LoopbackOrigin`); every other top-level navigation and
every new-window request with a foreign address leaves for the default browser, and only http, https, and mailto leave at all
(`ExternalAddress`). An `IExternalOpener` of the application replaces the default handler for the addresses that leave. Before
the first engine starts, `AvaloniaDesktopPlatform.RemoveEngineOverrides` removes every `WEBVIEW2_*` variable and WebKit's
inspector servers from the process environment, so nothing outside the application opens a debugging port or redirects the
engine; no value is read. DevTools are off. All windows share one WebView data folder below the identity's default settings location
(`DesktopDataFolder`: `<application data>/<settings folder name>/webview`), also with `--settings-path`, so they share the session
cookie. Closing a detached window never ends the application. The close question never runs inside a command handler.

**Security (residual).** The shared persistent WebView store may keep the `ni-session` cookie on disk; it is worthless after the
run, because session ids live only in the memory of the run that issued them. A desktop executable without a console cannot show
the printed token line; the token is then reachable through the Settings page only, still memory only.

**Easy to miss.** The op names and message shape of `desktop-host.js` and `DesktopBridge`/`BridgeMessage` are one protocol
(`Sync:`). `DesktopAddresses.HostParameter`, `DesktopHostMarker`, and `data-host` are one marker (`Sync:`). `WebViewRuntime` names
and the Desktop README § Platforms are one list (`Sync:`). An apphost on Windows needs an application manifest with a
`supportedOS` list, or Avalonia cannot create the WebView's child window (the sample ships `app.manifest`). Only one desktop run
per identity can hold the WebView data folder's browser process; a second run joins it. The list of removed engine variables in
`AvaloniaDesktopPlatform` and the Desktop README § What the window does are one list (`Sync:`).

## Sessions

Each source has one capture job. The first parse publishes the packet-to-frame mapping before the packet count. Listeners
receive a range of packet IDs on their own thread and can pull the bytes again while the source is registered.
Forward-only sources retain frames in a per-source cache. Native random-access sources can reread their original data.

```mermaid
flowchart TD
    Source["Frame source"] -->|NextFrame| Ingest["Parse under the session parse lock"]
    Ingest --> Map["Publish packet ID to source and frame IDs"]
    Map --> Count["Publish packet count and wake listeners"]
    Count --> Pull["Listener requests packet IDs"]
    Map --> Fetch["Locate original frames"]
    Pull --> Fetch
    Source -->|FrameById or FramesById| Fetch
    Fetch --> Parse["Replay on a leased stack"]
    Parse --> Reader["Return packets to the reader"]
```

Restart pauses ingest, swaps to a fresh stack on the shared interface registry, replays the map and resets listener and
cache cursors before resuming capture. A failed replay leaves the session faulted. The caller owns the initial stack.
The session retires each installed replacement when its last reader leaves. Shutdown closes registrations, drains
listeners, then closes source-read admission. Graceful shutdown waits for outstanding source reads before disposal.
A finite timeout allows disposal once the remaining budget expires. [Session guide](../NetworkInspector.Sessions/SESSION_GUIDE.md)

**Flows.** Every session job (a source, a listener, a value cache, a restart-event subscription, a user job, an export) is a
blocking job of the session's one `JobManager` (`NetworkInspector.Jobs`). The internal `Job` starts it with
`TryStartBlocking`, maps the manager's state to `JobStatus`, and keeps the session facts the library does not know: the stack
binding and generation, the failure's exception object, and the session end reason. `TryRemoveJob` and `Job.Dispose` remove an
ended job from the manager too.

**Invariants.** The session's registries (`_AllJobs`, the slot registries) decide which jobs exist; the manager mirrors them
with `jobs.endedKept` off and never trims. The session end reason is stored by the work before the manager publishes the end
state, so a snapshot that sees an end status sees its reason. A cancel that comes before the start is applied when the job starts,
so the work begins with a cancelled token.

**Easy to miss.** The kind `session-job` forms the thread name `session-job-{n}-{name}` that `SessionRestartEventTests` checks
(`Sync:`); `n` is the manager's job id (from 1 per session), not `JobInfo.Id`. The reason mapping (`StackReplaced` to
Superseded, `SessionShutdown` to Shutdown, the rest to Cancelled) lives in `Job._ToGeneric` (`Sync:` with both `JobEndReason`
enums). `Job._ManagerNameLength` copies the 200-character name bound of the manager (`Sync:`).

## Core

**Flows.** Core registers its settings through `SettingsRegistrar` and turns a limit hit into the `ni` sentence with
`CoreLimitPolicy.HitMessage`, which supplies the change hint (`ni settings set` and `--set`) that the library leaves to the
application. The field tree of a packet follows the field model in [concepts](concepts.md#packet-field-model): one parse thread
until the seal, then one materializing writer per packet. Lazy callbacks get their input and shared state through
`LazyContext`. A reader requesting children can expand another pending container on the same writer thread.
Read-only traversal follows published links. Recycle acquires exclusive writer ownership.
See the [writer decision](decisions/field-model-single-writer.md) and the [Core limits register](limits/core.md) for dispatch depth, callback depth and the diagnostics visible during replay.

**Invariants.** Every front end passes `CoreSettingsLayout.Instance` to the manager, the factory, and the profile functions. A
`Field` handle belongs to one parse of its packet; a recycle makes every earlier handle stale.

**Easy to miss.** The change hint in `CoreLimitPolicy` names commands of the CLI (`Sync:` with `custom_instructions.md` § Trust-boundary
limits). Three couplings that the compiler does not check: the 64-byte `FieldBody` that the chunk sizes of
[`FieldStorage`](../NetworkInspector.Core/Fields/FieldStorage.cs) rely on (`SizeTests.FieldBodyIsSixtyFourBytes`); the field type → CLR type mapping of `_CreatePayloadSeries`, `_RecordPayload`, and
`_PayloadTypeMatches` in [`ValueCache`](../NetworkInspector.Core/ValueCaches/ValueCache.cs) (`Sync:` at all three); and the typed
custom-text overloads of `MutField`, which `MutFieldLadderGenerator` in `NetworkInspector.Generators` emits for the struct marked
`[CustomTextLadders]`. The exporters read texts only through the Try members of Core (`ExportTextReader`), so a failed text is
skipped and reported instead of written as its stand-in.

The [source guide](../NetworkInspector.Sources/SOURCE_GUIDE.md) covers capture readers, indexing, EOF and disposal.

## Sources.Live

![Live capture pipeline](images/sources-live-flow.svg)

Mirrors [`LiveSource`](../NetworkInspector.Sources.Live/LiveSource.cs).

**Flows.** `LibPcapLoader` resolves host `Npcap` (`%SystemRoot%\System32\Npcap\wpcap.dll` and `DllImportSearchPath.System32`,
never CWD) or `libpcap` (`SafeDirectories`) into read-only unmanaged function pointers behind `IPcapNative` (including optional
`pcap_setnonblock`). `InterfaceDiscovery` enumerates adapters (enforcing `live.maxInterfaces`), correlates OS metadata via
`IOsNetworkInterfaceProvider`, strips control characters (`InterfaceSanitizer`), and emits brace-free `Selector` values.
`InterfaceResolver.TryResolveSelector` resolves selectors in priority order (`DeviceName` → Windows GUID → `Selector` → `UiName` →
case-insensitive `"any"` when no single OS device is named `"any"`). Multi-interface `"any"` sizes per-handle kernel buffers via
64-bit $\lfloor (2 \times B)/(N+1) \rfloor$ from `live.kernelBufferSize` (refusing `< 1 MiB` with `LimitExceeded`), opens all
`IsUp || IsLoopback` adapters in non-blocking mode, registers each slot with its own `FrameInterfaceId` and `LinkType` in
`FrameInterfaceRegistry`, and shares one on-demand `FrameSlabAllocator` (`0` slab bytes for silent interfaces).
`LiveSource.NextFrame` enters `ReaderGate`, polls `pcap_next_ex` (single-handle fast path or round-robin across active `"any"`
slots, surviving single-slot `PCAP_ERROR` disconnects in `Tolerant` mode), decodes OS-specific `pcap_pkthdr` bytes in
`PcapPacketHeaderDecoder`, copies once into a 64 KiB `FrameSlabAllocator` slice, polls `pcap_stats` every 1,024 frames and on
timeouts/EOF into wrap-safe 64-bit summed drop counters, and raises `FrameSkipped` strictly outside `ReaderGate`.

**Invariants.** Zero third-party NuGet packages, zero `pcap_sendpacket`/`pcap_inject` bindings, zero outbound HTTP/socket
references, and zero managed unread-packet queues (overload tail-drops in O(1) inside the kernel ring buffer). `Dispose`
wakes any blocked `pcap_next_ex` with `pcap_breakloop` and drains `ReaderGate` before `pcap_close`. Automated tests never open
real host adapters (`TestCodeHygieneTests.TestCodeNeverCapturesRealHostNetworkTraffic` and `LiveTestIsolationTests`).

**Easy to miss.** Six internal helper files are link-compiled from `NetworkInspector.Sources`
into `NetworkInspector.Sources.Live.csproj` (`Sync:` comments in the `.csproj`). Option names in `LiveSourceRegistration`
are `Sync:`-paired with [`NetworkInspector.Sources.Live/README.md`](../NetworkInspector.Sources.Live/README.md#options-reference)
and [`NetworkInspector.CLI/README.md`](../NetworkInspector.CLI/README.md#inputs). See
[`docs/decisions/live-capture-libpcap.md`](decisions/live-capture-libpcap.md), [`docs/limits/live.md`](limits/live.md), and
[`docs/domain/live-capture.md`](domain/live-capture.md).

## FrameBuilder

Mirrors [`StackThenExtensions`](../NetworkInspector.FrameBuilder/Composition/StackThenExtensions.cs) and
[`FrameEngine`](../NetworkInspector.FrameBuilder/Build/FrameEngine.cs).

**Flows.** A frame author composes layer structs outermost first with `FrameStack.Start(...).Then(...)` (stateless) or
`StatefulFrameStack` (layers with automatic IPv4 identification, TCP sequence numbers, SOME/IP-TP counters); the result is
a compile-time cons-list. `Create()` computes the static layout once (header sum, depth, MTU bound, fragmentable layer, the
post-fix phases any layer takes part in). `FrameEngine` writes the headers outer to inner, copies the payload, then runs
only the active post-fix phases in their fixed order: Length, PublishPseudoHeader, InnerChecksum, OuterChecksum, Trailer.
A payload above the MTU of the innermost fragmentable layer becomes fragments; only that layer is patched per fragment,
and stateful outer headers are rewritten per SOME/IP-TP segment. `TcpConnection` drives handshake, data, window updates,
and close over a carrier stack. The complete guide is
[`FRAMEBUILDER_GUIDE.md`](../NetworkInspector.FrameBuilder/FRAMEBUILDER_GUIDE.md).

**Invariants.** The package references only Values and grants no `InternalsVisibleTo`. A stack the protocols do not allow
(ICMPv4 directly under Ethernet, ARP or a VLAN tag under IPv4, ICMPv6 over IPv4) does not compile; the
capability interfaces of `ProtocolNamespace` carry the rule, and the negative compile snippets of the tests prove it.
Builds report `BuildStatus` and do not throw on runtime situations; an invalid caller value throws at construction and
names the parameter; no builder shortens, masks, or wraps a value. After the first frame a prepared stack allocates
nothing per frame (`AllocationTests`); the thread-local scratch buffer is leased with a generation token, so a copied
sequence cannot release it twice.

**Easy to miss.** Each library layer declares its post-fix phases in `FixPhases()` next to `ApplyPostFix` (`Sync:` at
both); a phase a layer acts in but does not declare is skipped. `SignalMessageLayout` mirrors the signal profile schema
that `NetworkInspector.Protocols` reads (`SignalMessageConfigBridge` in `NetworkInspector.Protocols.Tests` maps one to the
other), and the protocol numbers in `Constants/` must match the parsers' dispatch values. Wire output is checked against
the parsers and the reference dissector in `NetworkInspector.Protocols.Tests` and through
`NetworkInspector.Testing.Tshark` in the frame builder tests.
