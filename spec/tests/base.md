# Tests — Base

Cards that prove the base requirements: packages, identity, the UI-free core, fault containment, shared state, status, and limits.

### TEST-BASE-PACKAGES

- **Proves:** REQ-BASE-EXTEND
- **Class:** happy
- **Layer:** UI
- **Content:** In the release gate, a test project created with `dotnet new web` (a project that starts a host needs the Web SDK) references only the `NetworkInspector.BaseApp` package, states identity `Empty.Application`, runs, and the browser shows the shell with the page rail and the app-menu button. The UI test hosts `samples/Sample.Application` in its process and finds its one item per extension point: page `Counter` with its own top row, the app-menu branch `Sample` with `New counter`, status item `sample.counter`, command `sample.counter.add`, target kind `counter`, a setting, a setting scope, a page popup, a widget popup, widget `Counter`, a German text, plugin kind `sample`, the plugin folder with the sample plugin, a close-confirmation line, and Welcome and About content. Catches an extension point that needs an edit of base code or that the shell never shows.
- **Out:** a faulty contribution (TEST-BASE-FAULT-CONTAINED)
- **State:** active · **Status:** ✅

### TEST-BASE-SAMPLE-TRYOUT

- **Proves:** REQ-BASE-SAMPLE-DEMO-PAGE
- **Class:** happy
- **Layer:** UI
- **Content:** The sample starts on a fresh settings folder and the licenses are accepted. The rail has a Demo group with Messages demo, Jobs demo, Popups demo, Gallery, and Lists. On Messages demo the user creates one Info, Warning, and Error; Messages lists all three. On Jobs demo the user starts a job, stops it, and starts one that fails; Jobs shows them `stopped` and `failed`. On Popups demo the user opens three stacked page popups and the trail names all three, then a widget popup. The Gallery shows every base component with its name. The sample plugin's page is in the rail. Catches a base feature a person cannot try without code or an agent.
- **State:** retired · **Replaced by:** TEST-BASE-SAMPLE-DEMO-PAGE · **Why:** the try-outs moved onto one Demo page

### TEST-BASE-SAMPLE-DEVPAGE

- **Proves:** REQ-BASE-SAMPLE-DEVPAGE
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs with the failing-page test plugin. The user opens the developer page: it shows the UI state as `ui.state` returns it, the log file path, and the log level. The user raises the level to diagnostic, opens the failing page, and returns: the developer page lists the new Error with its exception, names the plugin behind that Error under Plugin faults, and shows the command log entry of the navigation; the journal replay of the last three commands repeats them; the link opens the debugging guide. Catches a developer page that shows stale or partial facts.
- **State:** active · **Status:** ✅

### TEST-BASE-TEST-AIDS-INTERNAL

- **Proves:** REQ-BASE-TEST-AIDS-INTERNAL
- **Class:** absence
- **Layer:** unit
- **Content:** The test reflects over the public and protected API of `NetworkInspector.BaseApp`, `NetworkInspector.BaseApp.Core`, and `NetworkInspector.BaseApp.Desktop` and reads their XML docs: no member's name or doc calls it a test seam, test hook, probe, or demo, and no type of the sample or of a test project is referenced. The packages hold no page, command, or widget that exists for demonstration. Catches test-only surface that application authors would see and depend on.
- **State:** active · **Status:** ✅

### TEST-BASE-TEST-AIDS-PROBES

- **Proves:** REQ-BASE-TEST-AIDS-INTERNAL
- **Class:** boundary
- **Layer:** UI
- **Content:** The sample's Lists page with probes not turned on renders no `data-pending` attribute and dispatches no list acknowledgement event while scrolling; a test host that turns probes on in code sees both. Catches probe output in normal runs.
- **Out:** the README section on the `data-test` contract: reviewed, because no test reads Markdown (owner rule).
- **State:** active · **Status:** ✅

### TEST-BASE-NO-DOMAIN

- **Proves:** REQ-BASE-NO-DOMAIN
- **Class:** absence
- **Layer:** unit
- **Content:** For each base assembly (`NetworkInspector.BaseApp.Core`, `NetworkInspector.BaseApp`, `NetworkInspector.BaseApp.Desktop`, `NetworkInspector.Jobs`, `NetworkInspector.Licensing`, `NetworkInspector.Plugins.Abstractions`, `NetworkInspector.Plugins.Loader`) the test reads `GetReferencedAssemblies()`. No name is `NetworkInspector.Core`, `NetworkInspector.Protocols`, `NetworkInspector.Sources`, `NetworkInspector.Sessions`, `NetworkInspector.Exporters*`, or `NetworkInspector.Filter`, and every `NetworkInspector.*` reference is one of the settings, limits, plugin, jobs, and license packages or another base assembly. Catches a domain dependency that slips into the base.
- **State:** active · **Status:** ✅

### TEST-BASE-TYPED-SEAMS

- **Proves:** REQ-BASE-TYPED-SEAMS
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** The test walks every public type and member of the base assemblies by reflection. No parameter, return, or property type is `object`, `JsonElement`, `JsonNode`, or a dictionary keyed by `string` with `string` or `object` values, except on the members of an allow list of the agent JSON readers and writers (`UiStateStore.ReadJson`, the command JSON binding, `OpenPopup.ParametersJson`, `DashboardColumn.StateJson`, `PageRef.ParametersJson`, `MainMenuEntry.ParametersJson`). Catches an untyped extension seam that moves validation from the compiler to run time.
- **State:** active · **Status:** ✅

### TEST-BASE-IDENTITY

- **Proves:** REQ-BASE-IDENTITY
- **Class:** happy
- **Layer:** UI
- **Content:** The sample starts with identity `Sample.Application`, display name `Sample Application`, settings folder name `SampleApplication`. The browser title shows `Sample Application`, the settings folder ends in `SampleApplication`, the About page shows the name and version, and `GET /api/status` returns the same name and version. The version is a semantic version without a build suffix (it matches `^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$`, no `+`), equal to the informational version of the sample assembly cut at `+`, and it is the version the plugin scan compares (the Plugins page of a plugin that needs a newer host names it). Catches identity facts that are hard-coded or taken from the base package, or a version that carries the build hash.
- **Out:** an invalid identity (TEST-BASE-IDENTITY-INVALID)
- **State:** active · **Status:** ✅

### TEST-BASE-IDENTITY-INVALID

- **Proves:** REQ-BASE-IDENTITY
- **Class:** error
- **Layer:** integration
- **Content:** A test application process is started three times: with an empty name, with an empty version, and with the version `1.0`. The first ends with exit code 2 and standard error `Application identity: Name is empty.`; the second with exit code 2 and `Application identity: Version is empty.`; the third with exit code 2 and `Application identity: Version is not a semantic version.`; none creates a settings folder or a plugin scan cache. Catches a start that runs on with a broken identity or a non-semantic version (which plugins could not compare), or fails without naming the fact.
- **State:** active · **Status:** ✅

### TEST-BASE-MINIMAL-START

- **Proves:** REQ-BASE-MINIMAL-PAGES
- **Class:** happy
- **Layer:** UI
- **Content:** The minimal test application states only its identity. The user starts it, accepts the licenses in the popup, and opens Welcome, Messages, Jobs, Commands, Settings, and About from the page rail (six base pages, no Plugins); each shows its heading and no fault card, and About shows the licenses. Catches a base page or service that only works when the application adds own content, or a Plugins page shown while plugins are off.
- **Out:** the gate before acceptance (TEST-LICENSE-GATE)
- **State:** active · **Status:** ✅

### TEST-BASE-UI-FREE-CORE

- **Proves:** REQ-BASE-UI-FREE-CORE
- **Class:** happy
- **Layer:** integration
- **Content:** The test lists the references of `NetworkInspector.BaseApp.Core` and finds none starting with `Microsoft.AspNetCore`, `Microsoft.JSInterop`, or `Avalonia`. A console test tool process composes the core with `StartMode.Tool`, runs `license.accept` with the hash from `license.read`, then runs `messages.list` and exits 0 with an answer `ok`. Catches a UI or web dependency in the core that a tool without UI cannot load.
- **State:** active · **Status:** ✅

### TEST-BASE-PLATFORMS

- **Proves:** REQ-BASE-PLATFORMS
- **Class:** happy
- **Layer:** UI
- **Content:** On the test machine the UI test starts the sample process in web mode, opens the loopback address it prints, and opens Settings from the page rail; the Settings heading is visible. In the release gate the sample process starts with `--desktop`: a top-level window titled `Sample Application` appears, an agent runs `ui.navigate` to `settings` over REST, and the UI state read on the agent surface reports the page `settings` with one connected window. Catches a start path that works in one mode only.
- **Out:** Linux x64 under WSL 2 — a person runs the same steps there (Proof demo); other platforms are not verified
- **State:** active · **Status:** ✅

### TEST-BASE-NO-ENV-SWITCHES

- **Proves:** REQ-BASE-NO-ENV-SWITCHES
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** The test reads every `.cs`, `.razor`, and `.razor.cs` file of the production projects `NetworkInspector.BaseApp`, `NetworkInspector.BaseApp.Core`, `NetworkInspector.BaseApp.Desktop`, and `samples/Sample.Application` and finds no `GetEnvironmentVariable` or `ExpandEnvironmentVariables`, and `GetEnvironmentVariables` only in `AvaloniaDesktopPlatform.cs`, which lists the names it removes and reads no value. With `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`, `WEBVIEW2_USER_DATA_FOLDER`, and `WEBKIT_INSPECTOR_SERVER` set in the test process, the desktop window platform's preparation removes all three, keeps `PATH`, and keeps a variable named `WEBVIEW2X`; the test restores the variables afterwards. Catches a new switch read from the environment, or a debugging port opened into the window from outside the application.
- **State:** active · **Status:** ✅

### TEST-BASE-TEST-RUN-NEUTRAL

- **Proves:** REQ-BASE-TEST-RUN-NEUTRAL
- **Class:** absence
- **Layer:** integration
- **Content:** Every test module of the solution compiles the run guard in. In `NetworkInspector.BaseApp.UiTest` and `NetworkInspector.BaseApp.Desktop.Tests` a test asserts that the guard's sampler runs and has taken samples, that the test process runs below normal priority, and that no violation was recorded since the session started; after every test of every module, except the release-gate tests (property `Gate` = `release`, run only when named), the guard fails that test when, during it, a process below the test process showed a visible top-level window, owned the foreground window, started `MSBuild` or `VBCSCompiler`, or the clipboard sequence number changed while a window of such a process owns the clipboard (a change by the person, whose windows are no part of the run, is no violation). Catches a test that shows a window, takes the focus, overwrites what the person copied, or builds during the run.
- **Out:** the guard's own detection (TEST-BASE-TEST-RUN-GUARD); Linux and macOS, where the guard checks priority and build processes only (no window or clipboard API is used there)
- **State:** active · **Status:** ✅

### TEST-BASE-TEST-RUN-GUARD

- **Proves:** REQ-BASE-TEST-RUN-NEUTRAL
- **Class:** error
- **Layer:** unit
- **Content:** `RunGuard.Find` gets a snapshot with processes 10 (the test process), 11 (parent 10), 12 (parent 11), 13 `MSBuild.exe` (parent 10), and 20 (parent 1); visible top-level windows of 12 and 20; the foreground window of 11. It reports the window of 12, the foreground of 11, and the build process 13, and nothing of 20. An empty snapshot reports nothing; parent ids that form a cycle (30 parent 31, 31 parent 30) end without a hang and report nothing. `RunGuard.IsInRun` with a link check that rejects 12 → 11 (12 started before 11: its parent id was reused) says 12 is no part of the run while 11 is. Catches a guard that misses grandchildren, blames foreign processes, or hangs on reused process ids.
- **State:** active · **Status:** ✅

### TEST-BASE-TEST-RUN-LOAD

- **Proves:** REQ-BASE-TEST-RUN-LOAD
- **Class:** boundary
- **Layer:** unit
- **Content:** `TestRunBudget.HostLimit(processors, memoryBytes)` is max(2, min(processors / 4, memoryBytes / 4 / 512 MiB)): 24 processors and 64 GiB give 6, 4 processors and 8 GiB give 2, 1 processor and 64 GiB give 2, 64 processors and 4 GiB give 2. In the running test process `GCSettings.IsServerGC` is false, the browser launch options of the UI tests hold `--disable-gpu`, the process holds one of the four module slots (`TestRunBudget.TryTakeSlot` with two slots gives two holders and refuses a third until one lets go), and its processor mask leaves a quarter free (`UsableProcessors`: 24 → 18, 4 → 3, 3 → 3). Catches a limit that lets dozens of hosts run at once, a server GC with one heap per processor in every host, or test browsers on the GPU.
- **State:** active · **Status:** ✅

### TEST-BASE-TEST-RUN-REPEATABLE

- **Proves:** REQ-BASE-TEST-RUN-REPEATABLE
- **Class:** absence
- **Layer:** unit
- **Content:** The running test process holds its own run folder and the lock file beside it. In an empty folder, two run folders are claimed; one claim ends with a file left in its folder. `TestRunTemp.Sweep` deletes the ended folder and its lock file and keeps the held one; a folder without a lock file is deleted too, and the folder passed as the caller's own stays. A scan of every test project finds no `Directory.CreateTempSubdirectory`, `Path.GetTempPath`, or `Path.GetTempFileName` outside `NetworkInspector.Testing.TestRun/`. Catches a run that leaves its temporary files for good, a sweep that deletes the folder of a run still working, or a test that writes past the run folder.
- **Out:** files of the person's profile, such as the sample's attach records (TEST-APP-STATE-LOCATION); the trace runs with `--report-trx`, which add a report folder per run by design (README § Build From Source)
- **State:** active · **Status:** ✅

### TEST-BASE-FAULT-CONTAINED

- **Proves:** REQ-BASE-FAULT-CONTAINED
- **Class:** error
- **Layer:** UI
- **Content:** The sample runs with `FaultyPartsPlugin` of `samples/Sample.Application.TestPlugins`, whose page `faulty.page` throws on render, whose status item `faulty.status` throws, and whose command `faulty.hang` never returns. The user opens the faulty page and sees its fault card, sees the other status items, starts `faulty.hang`, and `sample.counter.add` still answers; Messages holds one Error per fault naming the plugin's UI name. Catches a contributor fault that takes down the shell, the status bar, or the command queue of others.
- **Out:** handler exceptions at the core (TEST-BASE-FAULT-HANDLERS)
- **State:** active · **Status:** ✅

### TEST-BASE-FAULT-HANDLERS

- **Proves:** REQ-BASE-FAULT-CONTAINED
- **Class:** error
- **Layer:** unit
- **Content:** A command handler registered by owner `Test Owner` throws `InvalidOperationException("boom")`, and the first of two `JobManager.Changed` handlers throws. The command answers `Failed` with `<name> failed: see the Messages page` and no exception text, one Error naming `Test Owner` is in the hub, and the second `Changed` handler still runs. Catches an exception that leaks to the caller or stops the remaining handlers.
- **State:** active · **Status:** ✅

### TEST-BASE-MULTI-CLIENT

- **Proves:** REQ-BASE-MULTI-CLIENT
- **Class:** concurrency
- **Layer:** UI
- **Content:** Two browser windows show the sample in theme `dark`, and a REST client runs `ui.theme.set` with `light`. Both windows show `data-theme="light"` within one second; run with [NotInParallel]. Catches a change that reaches only the client that made it, or arrives late.
- **State:** active · **Status:** ✅

### TEST-BASE-STATUS

- **Proves:** REQ-BASE-STATUS
- **Class:** happy
- **Layer:** integration
- **Content:** With the sample running, accepted, and one running job, an agent reads `GET /api/status` and calls MCP `read_status()`. Both answers hold identity, version, start mode, license state, active profile, plugin counts by state, message counts by type, running jobs, connected agent clients, hit limits, and `sampleCounter` with equal values. Catches a status field missing on one surface or computed twice with different results.
- **State:** active · **Status:** ✅

### TEST-BASE-LIMITS

- **Proves:** REQ-BASE-LIMITS
- **Class:** boundary
- **Layer:** UI
- **Content:** The user opens Settings, group Limits. Each entry of `BaseAppLimits.All` and `JobsLimits.All` is listed once with its value, range, default, and an off switch, and switching one off and applying shows `off` as its value. Catches a limit that is not a setting or cannot be turned off.
- **Out:** each limit driven over its value (the TEST-…-LIMIT-… cards of each area)
- **State:** active · **Status:** ✅

### TEST-BASE-LIMITS-CATALOG

- **Proves:** REQ-BASE-LIMITS
- **Class:** boundary
- **Layer:** unit
- **Content:** For each `LimitDefinition` in `BaseAppLimits.All` and `JobsLimits.All` the test checks that the keys equal the 38 keys of the base limits register (`ui.filterPatternSize` among them) written out in the test (among them `messages.entries`, `agent.clientsListed`, and `plugins.abandonedCalls`, and not `messages.rate`), a finite default inside the finite range, `allowOff: true`, and that the hit sentence formatted for that definition contains its key. Catches a limit that is unbounded by default, missing from the catalog, or hit without its name.
- **State:** active · **Status:** ✅

### TEST-BASE-CALLS-THROW

- **Proves:** REQ-PLUGIN-CALLS-GUARDED
- **Class:** error
- **Layer:** unit
- **Content:** A composition with the accepted and started `ThrowingCommandPlugin` of the core test plugins runs `throwing.fail` three times, `throwing.invalid` (its validator throws) once, `throwing.ok`, and `sample.counter.add`. Each failing call answers `Failed` with `<command> failed: see the Messages page` and no exception text, and the handler of `throwing.invalid` never ran. The hub holds exactly two Errors from source `plugin Throwing Command Plugin` (one for `throwing.fail`, one for `throwing.invalid validator`), the plugin row shows `Faults` 4 and state `loaded`, and `throwing.ok` and `sample.counter.add` answer ok. Catches an exception that reaches the caller, one Error per call instead of per contributor, a validator that is not contained, or a plugin disabled for plain exceptions.
- **Out:** the loader's own guard (TEST-PLUGIN-CALLS-GUARDED); owner-registered handlers outside plugins (TEST-BASE-FAULT-HANDLERS)
- **State:** active · **Status:** ✅

### TEST-BASE-CALLS-HANG

- **Proves:** REQ-PLUGIN-CALLS-GUARDED
- **Class:** error
- **Layer:** unit
- **Content:** With `plugins.callTimeout` at 1 s, a composition with `HangingCommandPlugin` and the sample counter runs `hanging.never` (awaits a task that never completes) and submits `sample.counter.add` at once, to the same queue `app`. `hanging.never` answers `Failed` with `hanging.never did not answer within 1 s: Hanging Command Plugin may be stuck` after at least 1 s and at most 5 s; `sample.counter.add` answers ok within 500 ms after that. One Error from source `plugin Hanging Command Plugin` is in the hub. `hanging.block` (blocks its thread) gives the same kind of answer, and `hanging.watch` ends because its token was cancelled at the bound. The test releases the hanging gate at its end. Catches a queue held by one plugin, an answer that does not name the plugin, a bound that waits for a blocked thread, or a handler token that is never cancelled.
- **State:** active · **Status:** ✅

### TEST-BASE-CALLS-STATUS

- **Proves:** REQ-PLUGIN-CALLS-GUARDED
- **Class:** error
- **Layer:** unit
- **Content:** With `plugins.callTimeout` at 1 s, a composition with `HangingStatusPlugin` calls `app.status`, which answers within 3 s: the field `hangingstatus.ok` holds 7 and the field `hangingstatus.value` has no value and the problem `The status field hangingstatus.value did not answer within 1 s.`. A second `app.status` right after answers within 500 ms with the problem `The status field hangingstatus.value is still running its previous read.`, and the reader was started once. One Error from source `plugin Hanging Status Plugin` is in the hub. Catches a status read that waits per field or per call, a new thread per poll of a hung field, or a hung field that takes the other fields with it.
- **State:** active · **Status:** ✅

### TEST-BASE-CALLS-DISABLED

- **Proves:** REQ-PLUGIN-CALLS-GUARDED, REQ-BASE-FAULT-CONTAINED
- **Class:** boundary
- **Layer:** unit
- **Content:** With `plugins.callTimeout` at 1 s and `plugins.abandonedCalls` at 2, a composition with `HangingCommandPlugin` and `ThrowingCommandPlugin` runs `hanging.never` twice (each answers `Failed` after about 1 s) and then `hanging.block`, which is refused at once (within 500 ms) with `Failed`. The plugin row of `Hanging Command Plugin` is `failed`, its reason names `plugins.abandonedCalls` and the plugin, `Faults` is 2, and exactly one Error reports the disable. `hanging.ok` now answers `Failed` with `plugin Hanging Command Plugin is disabled: ` followed by the reason, at once. `throwing.ok` and `sample.counter.add` answer ok and the row of `Throwing Command Plugin` stays `loaded`. After the test releases the hanging gate the plugin stays `failed`. Catches a plugin disabled too late or too early (one hung call under the limit), a refusal that waits, a disable that spreads to another plugin, or a plugin that comes back by itself.
- **State:** active · **Status:** ✅

### TEST-BASE-CALLS-CONTRIBUTIONS

- **Proves:** REQ-PLUGIN-CALLS-GUARDED, REQ-BASE-FAULT-CONTAINED
- **Class:** error
- **Layer:** unit
- **Content:** With `plugins.callTimeout` at 1 s, a composition with `ThrowingContributionsPlugin` (page `throwing.page` whose availability throws, popup `throwing.popup` whose answer check throws, a close-impact provider that never returns, a settings-applied handler that throws) and one running job runs: `ui.pages` lists `throwing.page` as not enabled with a reason and the base pages enabled, and `ui.navigate` to it answers `InvalidState` `Page 'throwing.page' is disabled: …`; a valid answer to `throwing.popup` answers `Failed` and the popup is still open in `ui.state`; `CloseImpact.ReadAsync()` returns the running-jobs line within 3 s without the hung provider's lines; a settings apply returns within 500 ms while its handler throws. The hub holds one Error per contributor from source `plugin Throwing Contributions Plugin`. Catches a page, popup, close-impact read, or settings apply that a plugin can break or hold up.
- **State:** active · **Status:** ✅

### TEST-BASE-CALLS-PLUGINS-PAGE

- **Proves:** REQ-PLUGIN-CALLS-GUARDED, REQ-BASE-FAULT-CONTAINED
- **Class:** error
- **Layer:** UI
- **Content:** The sample starts with `plugins.callTimeout` 1 s, `plugins.abandonedCalls` 2, and the sample test plugins `GuardedCallsPlugin` and `GuardedBystanderPlugin` (copied with `CopyTestPlugins("GuardedCallsPlugin", "GuardedBystanderPlugin")`). Two browser windows show the Plugins page with the rows `Guarded Calls Plugin` and `Guarded Bystander Plugin` both `loaded` and faults 0; no `app.status` call is made during the test. Over REST `test.guarded.throw` is run once and the row `Guarded Calls Plugin` shows faults 1 and stays `loaded` in both windows without a reload. Then `test.guarded.hang` is run twice (each answers `Failed` after about 1 s) and a third time; within 2 s after the third call both windows, without a reload, show the row `Guarded Calls Plugin` as `failed` with faults 3 and a reason naming `plugins.abandonedCalls`, and its commands answer `Failed` with `plugin Guarded Calls Plugin is disabled: …` at once. `test.bystander.ping` over REST, the page `bystander`, the Counter page, and `sample.counter.add` work in both windows, the row `Guarded Bystander Plugin` shows faults 0 and `loaded`; Messages holds one Error per fault contributor naming the plugin that caused it. Catches a fault count or a disabled state that appears only after a reload, a plugin that stays usable after the limit, or a fault that touches the shell or another plugin.
- **State:** active · **Status:** ✅

### TEST-BASE-SAMPLE-DEMO-PAGE

- **Proves:** REQ-BASE-SAMPLE-DEMO-PAGE
- **Class:** happy
- **Layer:** UI
- **Content:** On a fresh settings folder with accepted licenses the rail shows one Demo page titled `Demos`. Its sections Messages, Jobs, and Popups create an Info, a Warning, an Error, and an Error with an exception; start, stop, and fail a job and start the job with the very long status text; and open three stacked page popups and a widget popup. Each section stays usable at 390 px. Catches a demo spread over several pages and a section that is cut on a phone.
- **State:** active · **Status:** ✅

### TEST-BASE-SAMPLE-ICONS-DISTINCT

- **Proves:** REQ-BASE-SAMPLE-DEMO-PAGE
- **Class:** collection
- **Layer:** UI
- **Content:** With the demo plugin loaded and one page added while running, the test reads the icon of every entry of the page rail. No two entries share an icon, and no sample or plugin page uses the icon of a base page. Catches two pages that can only be told apart by their tooltip.
- **State:** active · **Status:** ✅
