# Tests — App

Cards that prove how an application on the base starts, runs, ends, and keeps its state.

### TEST-APP-START-MODES

- **Proves:** REQ-APP-START-MODES
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs in the test process. `sample` prints `http://127.0.0.1:<port>/` and asks its browser launcher (a recorder in the test) to open that address, which the test opens in Playwright to see the shell. `sample --desktop` with a recording desktop shell hands the shell one start address with `host=desktop`; Playwright opens it and sees the shell. `sample --no-ui` prints the address, asks for no browser and no window, and answers `GET /api/status` with 200. In the release gate the sample process with `--desktop` shows one top-level window titled `Sample Application`, and the dry run of `app.exit` lists 1 window. Catches a mode that opens the wrong surface, no surface, or hides the address.
- **Out:** `--no-browser` (TEST-APP-START-OPTIONS starts with it)
- **State:** active · **Status:** ✅

### TEST-APP-START-OPTIONS

- **Proves:** REQ-APP-START-OPTIONS
- **Class:** happy
- **Layer:** integration
- **Content:** The stored profile has `ui.theme` dark. `sample --set ui.theme=blue` exits 2 with `--set ui.theme: blue is not one of dark, light` on standard error. `sample --set ui.theme=light --no-browser` starts, `GET /` renders `data-theme="light"`, and after the process ends the stored settings file still holds `ui.theme` dark. Catches an invalid override accepted or a run override written to disk.
- **Out:** other usage errors and `--help` (TEST-APP-START-OPTIONS-USAGE)
- **State:** active · **Status:** ✅

### TEST-APP-START-OPTIONS-USAGE

- **Proves:** REQ-APP-START-OPTIONS
- **Class:** error
- **Layer:** integration
- **Content:** `sample --port`, `sample --port 80`, `sample --bogus`, `sample --set ui.theme`, `sample --desktop --no-ui`, and `sample --profile Nope` (no such profile) each exit 2 with one sentence on standard error that names the option, and start nothing. `sample --help` exits 0 and its output lists each of `--desktop`, `--no-ui`, `--no-browser`, `--port`, `--settings-path`, `--profile`, `--set`, `--accept-licenses`, `--mcp-stdio`, and `--help`. Catches a syntax error that starts the application anyway, a wrong exit code, or an option missing from the help.
- **State:** active · **Status:** ✅

### TEST-APP-PORT

- **Proves:** REQ-APP-PORT
- **Class:** concurrency
- **Layer:** integration
- **Content:** A `TcpListener` holds 127.0.0.1:5100 and the sample's preferred port is 5100. The sample starts on another free port, prints it, and shows the Info message `Port 5100 is taken; Sample Application uses <port>` with that port. A second process of the sample on the same settings folder starts at once on its own port, both change `ui.theme` through REST, and the settings file afterwards parses and holds the last value. Catches a start failure on a taken port, a silent port change, or two processes corrupting shared settings.
- **Out:** `--port` range (TEST-APP-START-OPTIONS-USAGE); `app.port` range (settings area)
- **State:** active · **Status:** ✅

### TEST-APP-PORT-AUTO

- **Proves:** REQ-APP-PORT-AUTO
- **Class:** happy
- **Layer:** integration
- **Content:** Two hosts of the sample start in the test process with `app.portAuto` on: both listen, on different ports that each start line names, and neither emits a taken-port message; `--port auto` does the same for one run with the switch off; `--port 0` and `--port automatic` are refused with the allowed values; with the switch off a stored `app.port` stays in use. Catches `auto` read as a number.
- **State:** active · **Status:** ✅

### TEST-APP-START-EARLY

- **Proves:** REQ-APP-START-EARLY
- **Class:** happy
- **Layer:** UI
- **Content:** Run with [NotInParallel]. A test plugin `Slow Start Plugin` whose start takes 3 s is configured; within 1 s of process start Playwright sees the shell with the loading screen naming `Slow Start Plugin`, and a click on a menu entry does nothing. When the plugin has started, the loading screen ends and the shell is operable. Catches a shell that waits for all plugins or a shell operable before the plugins are in.
- **Out:** a failing plugin ending the loading screen (TEST-APP-START-EARLY-FAILED); license popup operable while loading (license area)
- **State:** active · **Status:** ✅

### TEST-APP-START-EARLY-FAILED

- **Proves:** REQ-APP-START-EARLY
- **Class:** error
- **Layer:** unit
- **Content:** A composition loads two test plugins: one whose start throws and one whose start completes after a gate opens. The loading state names both plugins, stays on after the throwing plugin failed, and ends only when the second has started; the failed plugin is reported as failed with an Error message. Catches a loading screen that never ends after a failure or ends before every plugin is loaded or failed.
- **State:** active · **Status:** ✅

### TEST-APP-START-FAILURE

- **Proves:** REQ-APP-START-FAILURE
- **Class:** error
- **Layer:** integration
- **Content:** `sample --settings-path F`, where F is an existing file, exits 1 with one line `Settings folder F cannot be used: …` on standard error and nothing else there. Catches a stack trace, a hang, or a wrong exit code when the settings folder is unusable.
- **Out:** loopback bind failure and cancelled start (TEST-APP-START-FAILURE-CASES)
- **State:** active · **Status:** ✅

### TEST-APP-START-FAILURE-CASES

- **Proves:** REQ-APP-START-FAILURE
- **Class:** error
- **Layer:** integration
- **Content:** In process, `BaseApp.RunAsync` with a host seam that fails to bind the loopback address returns 1 and writes one sentence naming the loopback address to standard error. A `RunAsync` whose cancellation token is cancelled before the host listens returns 0 and writes nothing to standard error. Catches a bind failure reported as success or a cancelled start reported as failure.
- **State:** active · **Status:** ✅

### TEST-APP-DESKTOP

- **Proves:** REQ-APP-DESKTOP
- **Class:** happy
- **Layer:** UI
- **Content:** On the headless window platform the desktop shell's window lets a navigation to its own origin proceed, cancels a navigation to the project site `https://example.org/` and hands that address to the external opener, turns a new-window request for an own page into a further window and one for a foreign address into an external open, and drops `file:` and `javascript:` addresses with one log line each. In headless Edge the shell page opened with `host=desktop` and a stand-in for the WebView message channel ignores F5, Ctrl+F, Alt+Left, and Ctrl+Plus (no reload, the address stays) and opens no context menu on a right click. With `IDesktopShell.TryCheckWebView` reporting `Microsoft Edge WebView2 Runtime` missing, the default browser opens on the address and one Warning names that runtime. Catches browser keys reloading the UI, links navigating the window away, or a start that fails without a WebView.
- **State:** active · **Status:** ✅

### TEST-APP-DESKTOP-MAXIMIZED

- **Proves:** REQ-APP-DESKTOP-MAXIMIZED
- **Class:** happy
- **Layer:** UI
- **Content:** The window layout of the desktop package gives the main window the state maximized with the restore size 1280 × 720 centered on the screen, and a further window the state normal with 480 × 640. On the headless window platform the shell's main window has the state maximized, a further window opened through `OpenWindow` has the state normal and the size 480 × 640, and a second shell run after the first one ended starts maximized again (no remembered window state). In the release gate the sample process with `--desktop` shows a top-level window that the operating system reports as maximized. Catches a main window that starts at its restore size, a detached window that starts maximized, or a remembered state that overrides the rule.
- **State:** active · **Status:** ✅

### TEST-APP-CLOSE

- **Proves:** REQ-APP-CLOSE
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs in the test process with `--desktop` and a recording desktop shell; Playwright shows the start address the shell received. A test job runs; the shell's close question (the callback the window calls when the person closes it) shows an in-page confirmation listing `1 running job`, the user confirms, and the run returns exit code 0. On the headless window platform, closing the main window cancels the close and calls the close question once; a second close while the question is open calls it no second time. A web-mode sample process gets the stop signal (Ctrl+Break on Windows, SIGINT on Linux) after `dashboard.move` moved a widget, and exits 0 with the moved widget in the saved UI state file. Catches a close without asking, a confirmation that hides what closing affects, or a stop that loses the UI state.
- **Out:** browser tabs, detached windows, cancelled confirmation (TEST-APP-CLOSE-KEEPS)
- **State:** active · **Status:** ✅

### TEST-APP-CLOSE-KEEPS

- **Proves:** REQ-APP-CLOSE
- **Class:** absence
- **Layer:** UI
- **Content:** In web mode the user closes every browser tab and `GET /api/status` still answers 200. The sample runs in the test process with `--desktop` and a recording desktop shell: detaching a widget asks the shell for a further window; running that window's close callback returns the widget to the dashboard while the run keeps running; cancelling the close confirmation leaves the run and the running job in place. On the headless window platform, closing a further window calls its close callback once and never the close question. Catches an application that ends when it should not.
- **State:** active · **Status:** ✅

### TEST-APP-CLOSE-QUESTION

- **Proves:** REQ-APP-CLOSE-QUESTION
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs in the test process with `--desktop` and a recording desktop shell; Playwright shows the start
    address. The demo job runs for counter 1, one agent is connected over MCP, a second window is open, and the sample
    adds its close line. The shell's close question shows a section per kind with its count in singular or plural and
    the consequence in words: `1 running job` with the job's name and badge and that it is cancelled, `1 agent` with its
    client and that its connection closes, `1 other window`, and the sample's line. A list names what is saved and
    restored at the next start (the open page, the dashboard layout, the heights of the details panels, applied settings, appearance). The user confirms and the run returns
    exit code 0. Catches one sentence that hides what closing affects and counts without consequence.
- **State:** active · **Status:** ✅

### TEST-APP-CLOSE-QUESTION-LOST

- **Proves:** REQ-APP-CLOSE-QUESTION
- **Class:** happy
- **Layer:** UI
- **Content:** As in TEST-APP-CLOSE-QUESTION, with one unapplied edit on the tab of counter 1 and two on the Profile tab. The
    close question shows the section "would be lost" with one line per tab and its count and a button each. The button
    of counter 1 closes the question, keeps the run, and opens Settings on that tab with the edit in view. Catches edits
    lost without warning and a review button that ends the run.
- **State:** active · **Status:** ✅

### TEST-APP-CLOSE-QUESTION-NOTHING

- **Proves:** REQ-APP-CLOSE-QUESTION
- **Class:** absence
- **Layer:** UI
- **Content:** With no job, no agent, no other window, no close line, and no unapplied edit, the close question says that nothing
    else is affected, shows no "would be lost" section, and still lists what is saved. Catches empty sections and counts
    of zero shown as if something were affected.
- **State:** active · **Status:** ✅

### TEST-APP-CLOSE-QUESTION-AGENT

- **Proves:** REQ-APP-CLOSE-QUESTION
- **Class:** happy
- **Layer:** integration
- **Content:** With the state of TEST-APP-CLOSE-QUESTION-LOST, an agent runs `app.exit` as a dry run over REST: the answer holds
    the same sections with the same counts and consequence texts (the windows section counts every window, since none is the agent's own), the lost edits per tab, and the saved list, and the run
    keeps running. A close line of a plugin that throws is left out with one Error, as on the page. Catches an agent that
    learns less than the person who closes the window.
- **State:** active · **Status:** ✅

### TEST-APP-AGENT-EXIT

- **Proves:** REQ-APP-AGENT-EXIT
- **Class:** happy
- **Layer:** integration
- **Content:** The sample runs with one open browser window and one running test job. An agent sends `POST /api/commands/app.exit?confirm=true` and gets an answer listing `1 window` and `1 running job`, no confirmation popup appears in the window, and the process exits 0. Catches an exit that waits for a person or does not say what it affected.
- **Out:** missing `confirm` and dry run (TEST-CMD-AGENT-SAFE)
- **State:** active · **Status:** ✅

### TEST-APP-STATE-LOCATION

- **Proves:** REQ-APP-STATE-LOCATION
- **Class:** absence
- **Layer:** integration
- **Content:** The user's default settings location is redirected to temporary folder D, the working directory is temporary folder W, and the sample runs with `--settings-path T`, the journal on, the token on, a profile created, licenses accepted, a widget moved, a command-line call attached (the token piped in with `--token-stdin`). After exit, W is empty, D holds only the attach record below the identity's folder, and every other new file lies below T. In the release gate the same run with `--desktop` also leaves the WebView data folder below the identity's folder in D and nothing else new outside T. Catches files written to the working directory or the default location against the path the user chose.
- **State:** active · **Status:** ✅

### TEST-APP-SETTINGS-ROOT

- **Proves:** REQ-APP-SETTINGS-ROOT
- **Class:** happy
- **Layer:** integration
- **Content:** `CoreBuilder.UseSettingsFolder` refuses empty and relative paths with `ArgumentException`; an application configured with `UseSettingsFolder(A)` writes its settings and `profiles/default` to A; running with `--settings-path B` writes to B and leaves A untouched; a chosen path pointing to an existing file ends the start with exit code 1; on Windows a chosen settings folder on a network drive starts with `access.networkPaths` off. Catches ignored folder configuration or relative paths slipping through.
- **State:** active · **Status:** ✅

### TEST-APP-UI-STATE-SAVED

- **Proves:** REQ-APP-UI-STATE-SAVED
- **Class:** happy
- **Layer:** UI
- **Content:** The user opens Jobs, moves the counter widget to the second column, and the sample is stopped and started again; Jobs is open and the widget is in the second column. Overlapping background timer saves and final shutdown writes are serialized and drained so an older timer snapshot can never overwrite a newer or final shutdown state. With `ui-state.json` replaced by `{"pages":` the next start shows the default layout, one Warning about the damaged state, and `ui-state.json.damaged` next to it with the damaged bytes. Catches lost UI state, stale timer saves clobbering shutdown state, or a start that fails on a damaged file.
- **Out:** hostile content (TEST-APP-UI-STATE-HOSTILE); size bound (TEST-APP-LIMIT-STATE-FILE)
- **State:** active · **Status:** ✅

### TEST-APP-UI-STATE-HOSTILE

- **Proves:** REQ-APP-UI-STATE-SAVED
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** State files are restored one at a time. An unknown page id opens the start page, a widget entry of an unknown type is kept for the next save but not shown, and a width share of -1 becomes the default share, each with one Warning; JSON nested 10,000 levels deep, a file over `ui.stateFileSize`, and a file that is not a JSON object give the default UI state, one Warning, and a kept `ui-state.json.damaged` copy. None throws or leaves a partly restored layout. Catches hostile state content that crashes the start or produces an invalid layout.
- **State:** active · **Status:** ✅

### TEST-APP-LIMIT-STATE-FILE

- **Proves:** REQ-APP-UI-STATE-SAVED
- **Class:** boundary
- **Layer:** unit
- **Content:** With `ui.stateFileSize` at 64 KiB, a valid state file of exactly 65,536 bytes is restored, and one of 65,537 bytes (as well as short, growing, or unreadable streams read through a single open handle) gives the default state, a kept `ui-state.json.damaged` copy, and one Warning whose sentence names `ui.stateFileSize` and 64 KiB (or the read failure), without reading the file whole or leaving a TOCTOU size window. With the limit `off`, a valid 5 MiB state file is restored. Catches an oversized state file loaded into memory, TOCTOU size-check drift, or an off-by-one at the limit.
- **State:** active · **Status:** ✅

### TEST-APP-RECONNECT

- **Proves:** REQ-APP-RECONNECT
- **Class:** error
- **Layer:** UI
- **Content:** Playwright shows the counter page, the test sets the browser context offline, and the window shows `Reconnecting…`. While offline an agent raises the counter over REST; when the context is back online the window shows the new counter value without a reload. After the process exits, the window shows `Sample Application has ended.` Catches a window stuck on stale state or on reconnecting forever.
- **State:** active · **Status:** ✅

### TEST-APP-STOP-TWICE

- **Proves:** REQ-APP-STOP-SIGNAL
- **Class:** happy
- **Layer:** integration
- **Content:** A sample process that the test owns runs in web mode with a job that ignores cancellation. The first stop signal writes one line saying that the application is stopping; one second later, as the shutdown still waits for the job, a second line names the job and says that a second signal ends the application at once. The second stop signal ends the process within one second with exit code 130 and one line that names the job it did not wait for. A second run gets one signal only, with no such job: it exits with code 0 and writes the first line only. A third run gets its signal while plugins are still starting: it ends in order with code 0. The signals reach the process through the stop seam of the host, so no console window opens. Catches a second signal that is ignored, a first signal that kills at once, and an exit code that does not tell the two apart.
- **State:** active · **Status:** ✅

### TEST-APP-STOP-TWICE-FILES

- **Proves:** REQ-APP-STOP-SIGNAL
- **Class:** error
- **Layer:** integration
- **Content:** The second stop signal arrives while the shutdown writes the UI state and while it writes a settings file, each through a store that the test holds in the middle of the write. After the forced end each file holds its complete old or its complete new content, and the next start reads both without a Warning and without a `.damaged` copy. Catches a forced end that leaves half a file.
- **State:** active · **Status:** ✅

### TEST-APP-VERB-STOP-SIGNAL

- **Proves:** REQ-APP-VERB-STOP-SIGNAL
- **Class:** happy
- **Layer:** integration
- **Content:** Run `sample run` in three in-process modes through `BaseApp.RunAsync` with `ManualTimers` and `AppStop.Signal`: (1) standalone mode executing a command that waits for cancellation plus registered closing work — one stop signal writes `Sample Application is stopping.` to standard error, runs closing work and saves whole settings without a waiting line, and exits `0`; (2) attached mode against a running `InProcessSample` executing a waiting command — one stop signal on the verb's `AppStop` writes `Sample Application is stopping.` to the verb's standard error and exits `0` while the attached server stays running and answers `app.status`; (3) standalone mode where a command or closing step ignores cancellation — advancing the clock one second after the first signal writes `Sample Application is still stopping while {step}. Press Ctrl+C again to end it at once.` to standard error, and a second signal ends the verb run within one second with exit code `130` naming the interrupted step on standard error. Catches verb runs that lack `AppStop`, print `Cancelled:` errors with exit `1` on first `Ctrl+C`, stop an attached server, or hang on a second `Ctrl+C`.
- **State:** active · **Status:** ✅

### TEST-APP-CLOSING-WORK

- **Proves:** REQ-APP-CLOSING-WORK
- **Class:** happy
- **Layer:** integration
- **Content:** The sample and its plugin each register closing work that writes one log line and reads a value of the UI state. The application ends by Exit in the UI, by `app.exit`, by the close of the main desktop window (through the window seam of the test host), and by a stop signal. Each time both lines are in the log, written while the demo job still ran and before the UI state was saved, the job is cancelled after them, and the process exits with code 0. Catches an exit path that skips the closing work and closing work that runs after the state is gone.
- **State:** active · **Status:** ✅

### TEST-APP-CLOSING-WORK-OVERRUN

- **Proves:** REQ-APP-CLOSING-WORK
- **Class:** error
- **Layer:** integration
- **Content:** Three pieces of closing work are registered: one never returns, one throws, one writes a log line. With `app.closingWait` at 1 s the shutdown ends after about one second per overrun and not later, the log names the piece that overran with the limit and its key and the piece that threw with its reason, the third line is in the log, the UI state is saved, and the exit code is 0. With the limit `off` and no piece that hangs the shutdown ends as well. Catches a shutdown that hangs on one plugin and a failure that hides the other closing work.
- **State:** active · **Status:** ✅
