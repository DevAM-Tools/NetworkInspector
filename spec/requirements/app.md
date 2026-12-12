# App

How an application built on the base starts, where it runs, how it ends, and where it keeps its state.

### App

- **REQ-APP-START-MODES** — The system shall start in web mode (loopback server, default browser opened unless
    `--no-browser`), desktop mode (`--desktop`, one desktop window showing the same UI), or without UI (`--no-ui`, agent
    surfaces only); the address shall be printed at start.
  - **Done when:** `sample` opens the browser on the printed address; `sample --desktop` opens a window with the shell;
    `sample --no-ui` prints the address and answers REST status.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/WebSession.cs`](../../NetworkInspector.BaseApp/Hosting/WebSession.cs) `WebSession.RunAsync`, [`NetworkInspector.BaseApp/Hosting/DesktopRun.cs`](../../NetworkInspector.BaseApp/Hosting/DesktopRun.cs) `DesktopRun.RunOnCallingThread`
- **REQ-APP-START-OPTIONS** — The system shall accept the start options `--desktop`, `--no-ui`, `--no-browser`, `--port`,
    `--settings-path`, `--profile`, `--set key=value` (this run only, never stored), `--accept-licenses <hash>`,
    `--mcp-stdio`, and `--help`; a syntax error, an invalid `--set`, or an unknown profile shall exit with code 2 and a
    sentence naming the option.
  - **Done when:** `sample --set ui.theme=blue` exits 2 with `--set ui.theme: blue is not one of dark, light`;
    `sample --set ui.theme=light --no-browser` starts light and the stored theme stays dark.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/CommandLineParser.cs`](../../NetworkInspector.BaseApp/Hosting/CommandLineParser.cs) `CommandLineParser.Parse`
- **REQ-APP-PORT** — The system shall use the preferred port setting (1024–65535, default chosen by the application),
    `--port` for one run, and fall back to a free port with an Info message when the port is taken; a second start of the
    same application shall run as an independent process on its own port.
  - **Done when:** With port 5100 taken, the sample starts on another port and shows `Port 5100 is taken; Sample
    Application uses <port>` with the port it listens on; two processes of the sample run at once and keep their settings intact.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/WebHost.cs`](../../NetworkInspector.BaseApp/Hosting/WebHost.cs) `WebHost.StartAsync`
- **REQ-APP-PORT-AUTO** — The application shall offer the switch `app.portAuto` (off by default) and accept `--port auto`
    for one run: the application then ignores `app.port`, listens on a free port that the system picks at each start, and
    shows no taken-port message (extends REQ-APP-PORT).
  - **Done when:** With `app.portAuto` on two starts of the sample run side by side on two ports, each
    named in its start line, and neither shows a taken-port message.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/WebHost.cs`](../../NetworkInspector.BaseApp/Hosting/WebHost.cs) `WebHost.StartAsync`; [`NetworkInspector.BaseApp/Hosting/WebSettings.cs`](../../NetworkInspector.BaseApp/Hosting/WebSettings.cs) `WebSettings.ReadPortAuto`; [`NetworkInspector.BaseApp/Hosting/CommandLineParser.cs`](../../NetworkInspector.BaseApp/Hosting/CommandLineParser.cs) `CommandLineParser`
- **REQ-APP-START-EARLY** — The system shall show the shell before plugins have finished starting, with a loading screen
    until every plugin is loaded or failed; only the license popup is operable meanwhile.
  - **Done when:** A test plugin whose start takes 3 s is configured; the window shows the loading screen with the
    plugin's name within 1 s of start, then the shell.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/LoadingScreen.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/LoadingScreen.razor.cs) `LoadingScreen`, [`NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs) `Shell`
- **REQ-APP-START-FAILURE** — The system shall end the start with exit code 1 and one sentence on standard error when the
    settings folder cannot be used or the loopback address cannot be bound, and with code 0 when the start is cancelled.
  - **Done when:** `sample --settings-path` pointing to a file exits 1 with `Settings folder … cannot be used: …`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/WebSession.cs`](../../NetworkInspector.BaseApp/Hosting/WebSession.cs) `WebSession.RunAsync`, [`NetworkInspector.BaseApp/Hosting/WebHost.cs`](../../NetworkInspector.BaseApp/Hosting/WebHost.cs) `WebHost.StartAsync`
- **REQ-APP-DESKTOP** — In desktop mode the system shall show the full UI in a desktop window with the operating
    system's WebView, open external links in the default browser, turn off browser keys (reload, find, back, zoom) and
    the WebView context menu, and, when no usable WebView exists, continue in the default browser with one Warning
    naming what to install.
  - **Done when:** `sample --desktop` shows the shell; F5 does nothing; a link to the project site opens the default
    browser; with the WebView runtime missing the browser opens and the Warning names the runtime.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Desktop/DesktopShell.cs`](../../NetworkInspector.BaseApp.Desktop/DesktopShell.cs) `DesktopShell.Run`, [`NetworkInspector.BaseApp.Desktop/ShellWindow.cs`](../../NetworkInspector.BaseApp.Desktop/ShellWindow.cs) `ShellWindow`, [`NetworkInspector.BaseApp/wwwroot/js/desktop-host.js`](../../NetworkInspector.BaseApp/wwwroot/js/desktop-host.js)
- **REQ-APP-DESKTOP-MAXIMIZED** — In desktop mode the main window shall always start maximized on the screen it opens
    on; the window that un-maximizing restores shall have the default size, and further windows (detached widgets) shall
    start at their own size, not maximized.
  - **Done when:** `sample --desktop` opens the main window maximized; un-maximizing gives a centered window of the
    default size; a detached widget opens in a window that is not maximized.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Desktop/ShellWindowLayout.cs`](../../NetworkInspector.BaseApp.Desktop/ShellWindowLayout.cs) `ShellWindowLayout.For`
- **REQ-APP-CLOSE** — Closing browser tabs shall never end the application; closing the main desktop window shall first
    ask in the page, listing what closing affects (agent clients, other windows, running jobs, application lines), and
    then end all windows; closing a detached widget window shall only return the widget; a stop signal shall save state
    and exit with code 0.
  - **Done when:** With a running job, the user closes the desktop window, sees the confirmation listing `1 running job`,
    confirms, and the process exits 0; `Ctrl+C` in web mode exits 0 after saving the UI state.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/DesktopCloseFlow.cs`](../../NetworkInspector.BaseApp/Hosting/DesktopCloseFlow.cs) `DesktopCloseFlow.ConfirmAsync`, [`NetworkInspector.BaseApp.Desktop/ShellWindow.cs`](../../NetworkInspector.BaseApp.Desktop/ShellWindow.cs) `ShellWindow._OnClosing`, [`NetworkInspector.BaseApp/Hosting/AppStop.cs`](../../NetworkInspector.BaseApp/Hosting/AppStop.cs) `AppStop`
- **REQ-APP-STOP-SIGNAL** — The first stop signal (Ctrl+C or a termination request) shall start the orderly shutdown and
    write one line that says the application is stopping; when the shutdown still
    waits one second later, one more line shall name the step it waits for and say that a second signal ends the application at
    once; a second stop signal during the
    shutdown shall end the process within one second with exit code 130, after one line that names the step it
    interrupted; a file the shutdown was writing shall then hold its old or its new content, never a part (extends
    REQ-APP-CLOSE).
  - **Done when:** In web mode, with a job that ignores cancellation, the user presses Ctrl+C, reads that the
    application is stopping and, a second later, that it waits for the job and that Ctrl+C again ends it at once; a second Ctrl+C ends the process within one second
    with exit code 130 and a line naming the job it did not wait for; the next start reads the settings and the UI state
    without a Warning. Without a job, Ctrl+C writes only
    `Sample Application is stopping.` and the process ends with code 0.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/AppStop.cs`](../../NetworkInspector.BaseApp/Hosting/AppStop.cs) `AppStop`, [`NetworkInspector.BaseApp/Hosting/WebSession.cs`](../../NetworkInspector.BaseApp/Hosting/WebSession.cs) `WebSession.RunAsync`
- **REQ-APP-VERB-STOP-SIGNAL** — Command-line verb runs of the application (`run`, `help`, `license show`, `license accept`) shall apply the two-stage stop-signal rule of REQ-APP-STOP-SIGNAL: the first stop signal (`Ctrl+C`, `Ctrl+Break`, or `SIGTERM`) shall write `{DisplayName} is stopping.` to standard error, cancel the in-flight client request in attached mode without stopping the attached application server, or run the orderly shutdown of the standalone core (closing plugins and settings without partial files) in standalone mode before exiting with code 0; when shutdown still waits one second later, standard error shall name what it waits for and say that a second signal ends it at once; a second stop signal during shutdown shall end the process within one second with exit code 130 after naming the interrupted step on standard error (extends REQ-APP-STOP-SIGNAL, REQ-AGENT-CLI).
  - **Done when:** A standalone `sample run` executing a command that waits for cancellation receives one stop signal, writes `Sample Application is stopping.` to standard error, closes cleanly without partial files, and exits 0; an attached `sample run` cancelled by one stop signal exits 0 while the attached server stays running; when a standalone command or closing step ignores cancellation, one second later standard error names the step and says that `Ctrl+C` again ends it at once, and a second stop signal ends the run within one second with exit code 130 naming the step.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/VerbRunner.cs`](../../NetworkInspector.BaseApp/Hosting/VerbRunner.cs) `VerbRunner.RunAsync`, [`NetworkInspector.BaseApp/Hosting/AppStop.cs`](../../NetworkInspector.BaseApp/Hosting/AppStop.cs) `AppStop.SetActivity`
- **REQ-APP-CLOSING-WORK** — The application and plugins shall be able to register closing work that runs first in the
    orderly shutdown, while jobs, settings, and the UI state are still usable, each piece bounded by the limit
    `app.closingWait` (default 5 s, 1 s to 10 min, may be off); then the jobs are cancelled and waited for, the state is
    saved, and the plugins stop; closing work that fails or overruns shall be named in the log and shall not stop the
    shutdown;
    Exit in the UI, `app.exit`, closing the main desktop window, and a stop signal shall all run this same shutdown.
  - **Done when:** The sample registers closing work that writes `closed cleanly` to the log; the user ends the sample by
    Exit in the UI, an agent by `app.exit`, and the user by Ctrl+C, and each time the log holds the line; a test
    application whose closing work never returns exits after the wait limit, and the log names that work.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Status/ClosingWork.cs`](../../NetworkInspector.BaseApp.Core/Status/ClosingWork.cs) `ClosingWorkRegistry`; [`NetworkInspector.BaseApp.Core/CoreComposition.cs`](../../NetworkInspector.BaseApp.Core/CoreComposition.cs) `CoreComposition.RunClosingWorkAsync`; [`NetworkInspector.BaseApp.Core/BaseAppLimits.cs`](../../NetworkInspector.BaseApp.Core/BaseAppLimits.cs) `BaseAppLimits.AppClosingWait`
- **REQ-APP-CLOSE-QUESTION** — The close question shall show one section per kind of affected thing (connected agents,
    other windows, running jobs, each line of the application and of plugins) with its count and the consequence in
    words; a section "would be lost" for unapplied settings, per tab, each with a button that closes the question and
    opens that tab; and a list of what is saved and restored at the next start; `app.exit` shall answer the same sections
    (narrows REQ-APP-CLOSE).
  - **Done when:** With the demo job running, one agent connected, and one unapplied edit on the tab of counter 1, the
    close question shows `1 running job` with what happens to it, `1 agent`, the unapplied edit with its button, and the
    saved list; the button closes the question and opens the tab of counter 1; an agent's `app.exit` dry run answers
    the same sections.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/CloseReport.cs`](../../NetworkInspector.BaseApp/Hosting/CloseReport.cs) `CloseReport`, [`NetworkInspector.BaseApp/Hosting/DesktopCloseFlow.cs`](../../NetworkInspector.BaseApp/Hosting/DesktopCloseFlow.cs) `DesktopCloseFlow`, [`NetworkInspector.BaseApp/Components/Shell/CloseQuestionPopup.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/CloseQuestionPopup.razor.cs) `CloseQuestionPopup`
- **REQ-APP-AGENT-EXIT** — The system shall let an agent end the application by command without a confirmation popup;
    the answer shall list what the exit affected.
  - **Done when:** An agent runs `app.exit` with `confirm`; the answer lists the open windows and running jobs; the
    process exits 0.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/AppExitCommand.cs`](../../NetworkInspector.BaseApp/Hosting/AppExitCommand.cs) `AppExitCommand.ExitAsync`, [`NetworkInspector.BaseApp/Hosting/WindowConnections.cs`](../../NetworkInspector.BaseApp/Hosting/WindowConnections.cs) `WindowConnections.CloseAll`
- **REQ-APP-STATE-LOCATION** — The system shall keep all its files below the settings folder of the identity or of
    `--settings-path`, except the attach record of the command line and the desktop WebView data folder, which live below
    the user's default settings location of the identity; on macOS the WebView data lives in the store WebKit chooses.
  - **Done when:** A run with `--settings-path` and all features used creates files only below that folder, the attach
    record, and the WebView data folder.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/BaseFolders.cs`](../../NetworkInspector.BaseApp.Core/BaseFolders.cs), [`NetworkInspector.BaseApp.Desktop/DesktopDataFolder.cs`](../../NetworkInspector.BaseApp.Desktop/DesktopDataFolder.cs) `DesktopDataFolder`
- **REQ-APP-SETTINGS-ROOT** — An application shall be able to choose its settings folder either as a folder name below
    the user's application data folder or as an explicit fully qualified folder (`UseSettingsFolder`); `--settings-path`
    shall override it for one run; a relative or empty explicit path shall be refused at configuration time, and an
    unusable folder shall end the start with exit code 1 (extends REQ-APP-STATE-LOCATION).
  - **Done when:** A test application configured with `UseSettingsFolder` writes its settings and profiles into that
    folder, `--settings-path` overrides it for one run, a relative path throws `ArgumentException`, and a path pointing
    to a file ends the start with exit code 1.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/CoreBuilder.cs`](../../NetworkInspector.BaseApp.Core/CoreBuilder.cs) `CoreBuilder.UseSettingsFolder`, [`NetworkInspector.BaseApp/Hosting/VerbRunner.cs`](../../NetworkInspector.BaseApp/Hosting/VerbRunner.cs) `VerbRunner.RunAsync`
- **REQ-APP-UI-STATE-SAVED** — The system shall save the UI state (open page, dashboard layout, theme-independent view
    state) atomically and monotonically at exit and on debounced changes (serializing concurrent background timer saves and
    draining in-flight timer saves before the final shutdown write so an older snapshot can never overwrite a newer or final
    state) and restore it at start through a single open file handle checking actual bytes read against `ui.maxStateFileSize`
    without TOCTOU size windows; a damaged, oversized, truncated, or growing state file shall give defaults, one Warning, and a kept copy of the
    damaged file.
  - **Done when:** The user opens Jobs, moves a widget, restarts, and sees Jobs and the moved widget; overlapping timer saves
    and shutdown writes always leave the newest snapshot on disk; a damaged, oversized, short, or growing state file
    gives defaults, one Warning, and `ui-state.json.damaged` next to it.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/UiStateFile.cs`](../../NetworkInspector.BaseApp.Core/Ui/UiStateFile.cs) `UiStateFile`
- **REQ-APP-RECONNECT** — A window shall reconnect on its own after sleep or a dropped connection and show the current
    state; a window of an ended application shall say that the application ended.
  - **Done when:** The test drops the browser connection; the window shows `Reconnecting…`, then the current state; after
    the process exits the window shows `Sample Application has ended.`
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/ReconnectNotice.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/ReconnectNotice.razor.cs) `ReconnectNotice`, [`NetworkInspector.BaseApp/Hosting/ShellEndpoints.cs`](../../NetworkInspector.BaseApp/Hosting/ShellEndpoints.cs) `ShellEndpoints.MapShellEndpoints`

## Retired

- **REQ-APP-STOP-TWICE** — The first stop signal (Ctrl+C or a termination request) shall start the orderly shutdown and
    write one line that says so and that a second signal ends the application at once; a second stop signal during the
    shutdown shall end the process within one second with exit code 130, after one line that names the step it
    interrupted; a file the shutdown was writing shall then hold its old or its new content, never a part (extends
    REQ-APP-CLOSE).
  - **State:** retired · **Replaced by:** REQ-APP-STOP-SIGNAL · **Why:** owner feedback at Gate B (2026-11-25): the hint to press Ctrl+C again showed also when the application ended at once
