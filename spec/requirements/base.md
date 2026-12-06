# Base

The base is the set of packages an application references. It has no name, no domain, and no content of its own beyond
the base pages; every application states who it is and adds what it needs.

## User stories

- As an application developer, I create an empty project, reference the base package, state my identity, and run it, so
    that I get a working shell before I write my own content. → REQ-BASE-EXTEND, REQ-BASE-MINIMAL-PAGES
- As an application developer, I build a command-line tool without UI on the same core, so that my tool shares settings,
    plugins, and commands with the UI application. → REQ-BASE-UI-FREE-CORE

### Base

- **REQ-BASE-EXTEND** — The system shall let an application start from the base packages alone and extend every
    extension point (pages with their top rows, app-menu branches, status bar items, commands, command targets,
    settings, setting scopes, page popups, widget popups, widgets, texts, plugin kinds, plugin folders,
    close-confirmation lines, Welcome and About content) without editing base code.
  - **Done when:** A developer references the web package from an empty project, states an identity, runs it, and sees
    the shell; the sample application adds one item to every listed extension point and each shows up.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/BaseApplicationBuilder.cs`](../../NetworkInspector.BaseApp/BaseApplicationBuilder.cs) `BaseApplicationBuilder`, [`samples/Sample.Application/SampleApplication.cs`](../../samples/Sample.Application/SampleApplication.cs) `SampleApplication.Configure`
- **REQ-BASE-SAMPLE-DEMO-PAGE** — The sample application shall make every base feature tryable from its own UI: it loads
    its demo plugin by default, and one Demo page (titled `Demos`, apart from the app menu's `Demo` branch) with a
    section per feature lets a person create messages of each type, start, stop, and fail jobs, start a job with a very
    long status text, open each base popup and a widget popup, and stack page popups; the Gallery (every base component
    and the icon catalog) and the list pages stay pages of their own; every page of the sample shall carry an icon that
    no other page of its rail uses.
  - **Done when:** A person starts the sample on a fresh settings folder, accepts the licenses, opens Demos, and from that
    one page creates an Error message, starts and stops a job, and opens three stacked popups; the rail shows the
    plugin's page and no two pages with the same icon.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`samples/Sample.Application/Pages/Demo/DemoPage.razor.cs`](../../samples/Sample.Application/Pages/Demo/DemoPage.razor.cs) `DemoPage`; [`samples/Sample.Application/SampleApplication.cs`](../../samples/Sample.Application/SampleApplication.cs) `SamplePages`
- **REQ-BASE-SAMPLE-DEVPAGE** — The sample application shall offer a developer page that shows the UI state as agents read
    it, the log file path and level with a way to change the level, the latest Errors with their exceptions, the command
    log with replay of a journal, and the plugin faults, with a link to the debugging guide.
  - **Done when:** A person opens the developer page, raises the log level to diagnostic, triggers the failing page of the
    test plugin, and sees its Error with the exception and the log file path.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`samples/Sample.Application/Pages/Demo/DeveloperPage.razor.cs`](../../samples/Sample.Application/Pages/Demo/DeveloperPage.razor.cs) `DeveloperPage`
- **REQ-BASE-TEST-AIDS-INTERNAL** — The base packages shall carry no demo or developer utility and no public member that
    exists only for tests: test aids stay internal and reachable only by the base's own test projects, probe output of the
    list is emitted only when the application turns it on in code, and the `data-test` attributes are a documented test
    contract for application authors.
  - **Done when:** A test scans the public API of the base assemblies and finds no member documented or named as a test
    seam; a list page of the sample without probes turned on renders no probe attribute; the web package README names
    the `data-test` contract.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/WebRegistrations.cs`](../../NetworkInspector.BaseApp/Hosting/WebRegistrations.cs) `WebRegistrations.ListProbes`, [`NetworkInspector.BaseApp/Lists/VirtualList.razor.js`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.js) `observe` (probes)
- **REQ-BASE-NO-DOMAIN** — The base packages shall contain no domain content and shall reference, of this repository's
    packages, only the settings, limits, plugin, jobs, and license packages.
  - **Done when:** A test reads the assembly references of every base assembly and finds no reference to Core,
    Protocols, Sources, Sessions, Exporters, or Filter.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/NetworkInspector.BaseApp.Core.csproj`](../../NetworkInspector.BaseApp.Core/NetworkInspector.BaseApp.Core.csproj), [`NetworkInspector.BaseApp/NetworkInspector.BaseApp.csproj`](../../NetworkInspector.BaseApp/NetworkInspector.BaseApp.csproj)
- **REQ-BASE-TYPED-SEAMS** — The system shall offer every extension point as typed .NET members; JSON appears only at the
    agent boundary and in files.
  - **Done when:** A test scans the public API of the base assemblies and finds no extension member that takes or returns
    a dictionary of strings, `object`, `JsonElement`, or `JsonNode`, except the members that read or write agent JSON.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/BaseApplicationBuilder.cs`](../../NetworkInspector.BaseApp/BaseApplicationBuilder.cs) `BaseApplicationBuilder`, [`NetworkInspector.BaseApp.Core/CoreBuilder.cs`](../../NetworkInspector.BaseApp.Core/CoreBuilder.cs) `CoreBuilder`
- **REQ-BASE-IDENTITY** — The system shall require an application identity (name, display name, settings folder name,
    version) and use it for the window title, the settings folder, agent names, and the About page; a start without a
    valid identity shall end with exit code 2 and a message naming the missing fact; the version shall be a semantic
    version (SemVer 2.0), which plugins compare against their required host version.
  - **Done when:** The sample starts with display name `Sample Application` and the browser title shows it; a test
    application with an empty name ends with exit code 2 and `Application identity: Name is empty.`; one with the
    version `1.0` ends with exit code 2 and `Application identity: Version is not a semantic version.`
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/ProgramInfo.cs`](../../NetworkInspector.BaseApp/Components/Pages/ProgramInfo.cs) `ProgramInfo.Rows`, [`NetworkInspector.BaseApp/Components/App.razor.cs`](../../NetworkInspector.BaseApp/Components/App.razor.cs) `App`
- **REQ-BASE-MINIMAL-PAGES** — The system shall give an application without own content the license gate, settings,
    profiles, messages, jobs, commands, agent surfaces, and the six base pages Welcome, Messages, Jobs, Commands,
    Settings, and About with the licenses; turning plugins on adds plugin loading and the Plugins page.
  - **Done when:** A user starts the minimal test application, accepts the licenses, and opens each of the six base
    pages from the page rail without seeing Plugins.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/BaseApplicationBuilder.cs`](../../NetworkInspector.BaseApp/BaseApplicationBuilder.cs) `BaseApplicationBuilder.Build`, [`NetworkInspector.BaseApp.UiTest.Apps/Minimal.Application/Program.cs`](../../NetworkInspector.BaseApp.UiTest.Apps/Minimal.Application/Program.cs)
- **REQ-BASE-UI-FREE-CORE** — The system shall keep commands, the license gate, plugin composition, settings, profiles,
    messages, jobs integration, texts, UI state, page registry, and row sources in a core package without ASP.NET Core,
    JavaScript interop, or UI framework references, usable by a tool without UI.
  - **Done when:** A test lists the references of the core assembly and finds none of `Microsoft.AspNetCore.*`,
    `Microsoft.JSInterop`, or `Avalonia*`; a console test tool composes the core, accepts licenses by command, and runs
    a command.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/CoreBuilder.cs`](../../NetworkInspector.BaseApp.Core/CoreBuilder.cs) `CoreBuilder.BuildAsync`, [`NetworkInspector.BaseApp.Core/CoreComposition.cs`](../../NetworkInspector.BaseApp.Core/CoreComposition.cs) `CoreComposition`
- **REQ-BASE-PLATFORMS** — The system shall run in web mode and desktop mode on the verified platforms Windows x64 and
    Linux x64 (Ubuntu 24.04 under WSL 2); other operating systems and architectures are built but not verified.
  - **Done when:** The sample starts on Windows x64 and on Linux x64 under WSL 2, each in web and desktop mode, and opens
    Settings from the page rail.
  - **State:** active · **Met:** ⬜
  - **Proof:** demo — Windows x64 by `PlatformTests`; Linux x64 under WSL 2 (Ubuntu 24.04, WebKitGTK 2.52): web mode by
    `ExternalInstanceTests` against the WSL instance, desktop mode by a real click on Settings in the WebKitGTK window (screenshot
    and `ui.navigate` with origin `ui` in the command log)
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/WebSession.cs`](../../NetworkInspector.BaseApp/Hosting/WebSession.cs) `WebSession.RunAsync`, [`NetworkInspector.BaseApp.Desktop/DesktopShell.cs`](../../NetworkInspector.BaseApp.Desktop/DesktopShell.cs) `DesktopShell.Run`
- **REQ-BASE-NO-ENV-SWITCHES** — The base packages and the sample application shall not change their behavior because of an
    environment variable they read; the desktop window shall remove the WebView engines' debugging and redirect variables
    (every variable whose name starts with `WEBVIEW2_`, `WEBKIT_INSPECTOR_SERVER`, `WEBKIT_INSPECTOR_HTTP_SERVER`) from its own
    process before the engine starts.
  - **Done when:** A scan of the production sources of the base packages and the sample finds no read of an environment
    variable; with `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=0` set in the process, the desktop window
    platform removes it before the first window opens.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Desktop/AvaloniaDesktopPlatform.cs`](../../NetworkInspector.BaseApp.Desktop/AvaloniaDesktopPlatform.cs) `AvaloniaDesktopPlatform.RemoveEngineOverrides`, [`samples/Sample.Application/SampleApplication.cs`](../../samples/Sample.Application/SampleApplication.cs) `SampleApplication.Configure`
- **REQ-BASE-TEST-RUN-NEUTRAL** — The repository's default test run shall leave the person's machine untouched: it shall
    show no window, never take the foreground, never change the system clipboard, open no default browser, run no build or
    restore, and run below normal priority.
  - **Done when:** Every test of the default run passes the run guard, which fails a test when a process of the run shows a
    visible top-level window, owns the foreground window, changes the clipboard, or starts MSBuild or the compiler server, or
    when the test process does not run below normal priority.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Testing.TestRun/RunGuard.cs`](../../NetworkInspector.Testing.TestRun/RunGuard.cs) `RunGuard`, [`NetworkInspector.Testing.TestRun/TestRunPriority.cs`](../../NetworkInspector.Testing.TestRun/TestRunPriority.cs) `TestRunPriority`
- **REQ-BASE-TEST-RUN-LOAD** — The repository's default test run shall bound its load: test hosts and the sample use
    workstation garbage collection, tests that start an application or a browser run under a limit derived from the
    processors and the memory, test browsers run without the GPU, and the run's peak committed memory stays below a quarter
    of the physical memory.
  - **Done when:** `TestRunBudgetTests` pass; the full run, measured with `typeperf` on the reference machine (24 logical
    processors, 64 GB), adds less than 16 GB of committed memory to the idle machine, and the desktop stays usable.
  - **State:** active · **Met:** ✅
  - **Proof:** demo — the memory peak is a measurement of the whole machine during a full run (2026-11-19, plain
    `dotnet test --solution`: at most 75.1 GB committed, at least 16 GB free, processor time 41 % on average and at most 83 %;
    12,492 passed in 3 min 5 s), recorded in the README § Build From Source; the bounds themselves are checked by
    `TestRunBudgetTests`
  - **Built in:** [`NetworkInspector.Testing.TestRun/TestRunBudget.cs`](../../NetworkInspector.Testing.TestRun/TestRunBudget.cs) `TestRunBudget.HostLimit`, [`Directory.Build.props`](../../Directory.Build.props)
- **REQ-BASE-TEST-RUN-REPEATABLE** — The repository's default test run shall leave nothing behind that grows with repeated
    runs: the temporary files of a test process shall be gone after it ends, and a file it still held at its end shall be
    removed by the start of the next run.
  - **Done when:** The person runs the default run of `NetworkInspector.BaseApp.Tests` twice in a row; after the second run,
    the temporary folder holds no folder the first run created, and `TestRunTempTests` and `TestCodeHygieneTests` pass.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Testing.TestRun/TestRunTemp.cs`](../../NetworkInspector.Testing.TestRun/TestRunTemp.cs) `TestRunTemp`
- **REQ-BASE-FAULT-CONTAINED** — The system shall keep running when a plugin, command handler, page, widget, status
    item, menu contribution, or event handler throws or hangs: the faulty part is left out or shows that it is not
    available, one Error message names the contributor, and every other function keeps working.
  - **Done when:** The test plugin with a throwing page, a throwing status item, and a hanging command is loaded; the
    user sees the page fault card, the rest of the status bar, one Error per fault naming the plugin, and other commands
    still answer.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs) `PageErrorBoundary`, [`NetworkInspector.BaseApp/Components/Shell/ContributionBoundary.cs`](../../NetworkInspector.BaseApp/Components/Shell/ContributionBoundary.cs) `ContributionBoundary`, [`NetworkInspector.BaseApp.Core/PluginHosting/PluginContainment.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/PluginContainment.cs) `PluginContainment`
- **REQ-BASE-MULTI-CLIENT** — The system shall let several windows and agent clients work at once on one shared state;
    a change made by one client shall be visible in every other client within one second.
  - **Done when:** Two browser windows and one REST client are connected; the REST client switches the theme; both
    windows show the new theme within one second.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/AppearanceHost.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppearanceHost.razor.cs) `AppearanceHost`, [`NetworkInspector.BaseApp/Components/Shell/RefreshCoalescer.cs`](../../NetworkInspector.BaseApp/Components/Shell/RefreshCoalescer.cs) `RefreshCoalescer`
- **REQ-BASE-STATUS** — The system shall offer one status read on every agent surface and on the About page: identity,
    version, start mode, license state, active profile, plugin counts by state, message counts by type, running jobs,
    connected agent clients, and hit limits; an application may add typed fields.
  - **Done when:** An agent reads the status over REST and over MCP and gets the same fields with equal values; the
    sample's added field `sampleCounter` is present.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/Base/AppCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/AppCommands.cs) `AppCommands.Status`, [`NetworkInspector.BaseApp/BaseApplicationBuilder.cs`](../../NetworkInspector.BaseApp/BaseApplicationBuilder.cs) `BaseApplicationBuilder.Build`
- **REQ-BASE-LIMITS** — The system shall bound every trust-boundary resource with a limit that is secure by default,
    finite, a setting with `off`, and named in the sentence shown when it is hit.
  - **Done when:** For each limit of the base catalog a test drives it over its value and sees the hit sentence naming
    the limit key; the Settings page lists every base limit with value, range, default, and the off switch.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/BaseAppLimits.cs`](../../NetworkInspector.BaseApp.Core/BaseAppLimits.cs) `BaseAppLimits.All`; [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs) `SettingsPage` (group Limits)

## Retired

- **REQ-BASE-MINIMAL-START** — The system shall give an application without own content the license gate, plugin
    loading, settings, profiles, messages, jobs, commands, agent surfaces, and the base pages Welcome, Messages, Jobs,
    Commands, Plugins, Settings, and About with the licenses.
  - **State:** retired · **Replaced by:** REQ-BASE-MINIMAL-PAGES · **Why:** plugins are opt-in via `EnablePlugins`.

- **REQ-BASE-SAMPLE-TRYOUT** — The sample application shall make every base feature tryable from its own UI: it loads its
    demo plugin by default, and a Demo group in the page rail lets a person create messages of each type, start, stop, and
    fail jobs, open each base popup and a widget popup, stack page popups, see every base component on a Gallery page, and
    fill lists of each size class.
  - **State:** retired · **Replaced by:** REQ-BASE-SAMPLE-DEMO-PAGE · **Why:** the try-outs move onto one Demo page and every sample page gets an icon of its own (owner, 2026-11-24).
- **REQ-BASE-PACKAGES** — The system shall let an application start from the base packages alone and extend every
    extension point (pages, menu entries, toolbar items, status bar items, commands, command targets, settings, setting
    scopes, popups, widgets, texts, plugin kinds, close-confirmation lines, Welcome and About content) without editing
    base code.
  - **State:** retired · **Replaced by:** REQ-BASE-EXTEND · **Why:** toolbar items are gone; page top rows, app-menu
    branches, widget popups, and plugin folders are new extension points.
