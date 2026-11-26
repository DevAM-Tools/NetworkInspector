<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — The default test run leaves the machine untouched

**Status:** accepted

**Context:** The default run of the solution froze the developer's machine: every UI journey started its own sample process (about
150 starts, each with its own runtime, JIT, and server GC with one heap per processor), one project ran up to four times the
processor count of tests at once, tests started `dotnet build` and `restore` with one MSBuild node per processor, everything ran
at normal priority, many browser processes used the GPU, desktop tests opened real WebView2 windows that took the foreground, and
clipboard tests overwrote what the person had copied. The sample application changed its behavior through environment variables
(`SAMPLE_*`), and the desktop journeys reached the WebView through `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`.

**Decision:** The default run is neutral by construction and guarded:

- UI journeys host the sample in the test process (`UiSample`); only tests whose subject is the process boundary start the
  executable, two at a time (`ProcessTestLimit`).
- The desktop shell runs on a platform seam (`IDesktopPlatform`, `IShellWebView`, `IShellClipboard`); its tests use Avalonia's
  headless platform, and the page side of desktop mode runs in headless Edge with a stand-in for the WebView's message channel.
- Every test process runs below normal priority and on three quarters of the processors from the moment its assembly loads, with
  workstation GC, a thread pool floor, and a host limit from processors and memory (`TestRunBudget`); at most four test processes
  run their tests at once (module slots, whatever the command line says); test browsers run without the GPU.
- A run guard compiled into every test project fails the test during which a process of the run showed a window, took the
  foreground, wrote the clipboard, started a build, or ran at normal priority.
- Every test process switches off the Windows application-error and critical-error dialogs from the moment its assembly
  loads (`TestRunCrashDialogs`); the processes it starts inherit the switch. A test that ends the sample on purpose and a
  test host that ends on a rejected command line therefore end without a dialog. The guard cannot catch that dialog: a
  system process draws it, and without the switch whether it appears depends on the tool that starts the run.
- Tests that build or restore, and the real WebView2 window, are `[Explicit]` release-gate classes (`Gate=release`) in two
  tiers: the build gate runs on demand when a change touches its trigger paths, the window gate only after the person agreed
  in that moment (the agent rule and the trigger table are in [custom_instructions.md § Test runs](../../custom_instructions.md#test-runs)).
- No behavior comes from the environment: the sample reads no variable, tests configure the application in code, test
  settings are TUnit test parameters (also the tshark switches), and the desktop shell removes the WebView engines' debugging
  and redirect variables from its own process.
- Every test process keeps its temporary folders in its own run folder, held by a lock file (`TestRunTemp`); the next run deletes
  the run folders of ended processes. Before, a failed delete at the end of a test (a loaded plugin assembly, a held file) left
  the folder in the system's temporary folder for good: 22,566 folders, about 10 GB, in ten days.

**Rejected:** Opening the windows off screen without activation (`DesktopOptions`) — the windows, the WebView processes, and the
load stayed; only the symptom moved · Test switches in environment variables — anyone who sets one gets another application, and
a debugging port could be opened into the window from outside · Driving the real WebView2 over its debugging protocol in the
default run — needs the variable and a real window · A separate build-test project — the `[Explicit]` gate keeps the tests next
to what they prove and needs no second project · A hidden second desktop of the operating system for the real-window tests —
Windows only, and the tests must stay portable to Linux and macOS · Pointing `TEMP` of the test processes at the run folder —
an environment variable again · Deleting old `ni-*` folders in the system's temporary folder by name — another program's
folder with that prefix could be lost · Switching Windows Error Reporting off in the registry to keep crash dialogs away — a
machine setting · Ending the sample with an exit code instead of the runtime's end on an unhandled exception — changes the
product's crash behavior to suit a test.

**Consequences:** The default run shows nothing and can run while the person works; a test that breaks the rule fails by name.
The real engine, the operating system clipboard, and the builds are checked in the gate tiers. On Linux and macOS the guard checks
the priority and the build processes only (`/proc`, libproc; `RunGuard.Checks`): no interface reaches the windows of every display
server there, and the macOS process table is not verified in this repository's runs. On Linux the priority reaches only part of
the threads (start the run with `nice -n 10`). The real-window tier exists on Windows only. Repeated runs leave at most the
held files of the last run behind. A process that crashes during the run files no Windows error report; standard error, the exit
code, and the runtime's event log entry keep the crash visible.

**Enforced in:** `RunGuard`, `TestRunPriority`, `TestRunCrashDialogs`, `TestRunBudget`, `TestRunTemp`, `TestParameters`
in [NetworkInspector.Testing.TestRun/](../../NetworkInspector.Testing.TestRun/); `TestCodeHygieneTests` in
[TestCodeHygieneTests.cs](../../NetworkInspector.BaseApp.Tests/TestRun/TestCodeHygieneTests.cs); `UiSample` in
[UiSample.cs](../../NetworkInspector.BaseApp.UiTest/Infrastructure/UiSample.cs); `AvaloniaDesktopPlatform.RemoveEngineOverrides` in
[AvaloniaDesktopPlatform.cs](../../NetworkInspector.BaseApp.Desktop/AvaloniaDesktopPlatform.cs); `NoEnvironmentSwitchesTests` in
[NoEnvironmentSwitchesTests.cs](../../NetworkInspector.BaseApp.Tests/Architecture/NoEnvironmentSwitchesTests.cs).
