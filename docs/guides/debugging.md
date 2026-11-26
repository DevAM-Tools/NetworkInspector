<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Guide — Find the cause of a fault

**For:** developers of an application on [NetworkInspector.BaseApp](../../NetworkInspector.BaseApp/README.md) and authors of its
plugins · **Prerequisites:** the application runs and its licenses are accepted; a shell in which its executable runs.

Every fault the base contains leaves facts you can read with the commands an agent uses: messages, the log file, the command
log, the UI state, and the plugin list. This guide follows them from the symptom to the cause, one worked example per fault kind.
The examples use the sample application (`samples/Sample.Application`, executable `sample`); your application's executable
takes its place. Each `sample run …` call attaches to the running instance of the same settings folder (add
`--settings-path <folder>` when it is not the default one) and prints one JSON object with `--json`; a refused or failed call
prints `{Code}: {message}` on standard error and exits with 1 ([agents](../agents.md#connect)). Every call has a REST twin,
`POST /api/commands/<command>` with the parameters as a JSON body ([agents § REST](../agents.md#rest)).

The worked examples use the sample's test plugins, whose parts fail on purpose. Build them once and start the sample with their
folder in `plugins.paths`; the short call bound lets the hang example answer after 2 s instead of 120 s:

<!-- Sync: NetworkInspector.BaseApp.UiTest/Docs/DebuggingGuideTests.cs (GuideCommandsFindEachFault, the start of the sample) -->
```bash
dotnet build samples/Sample.Application.TestPlugins -c Release
sample --set 'plugins.paths=["<repository>/samples/Sample.Application.TestPlugins/bin/Release/net10.0"]' --set "plugins.callTimeout=2 s"
```

## Steps

### Where faults show

| Fault | Where it shows | First command |
|-------|----------------|---------------|
| A page fails to render | A card in place of the page with the reason and `Try again`; one Error; the log file | `messages.list` |
| A widget fails | The widget's failure panel with `Retry`; one Error; the other widgets keep working | `messages.list` |
| A plugin fails to load or start | Plugins page: state `failed` or `skipped` with the reason; one Error | `plugins.list` |
| A plugin call throws or hangs | The call answers `Failed`; one Error per contributor; the fault count | `plugins.list` |
| A command is refused or fails | The error object of the answer; the command log | `commands.log` |
| A popup waits and nobody answers | The popup stack of the UI state, with the page it belongs to | `ui.state` |

An Error lands on the Messages page and in the log file of the run. The log line holds the exception with its whole stack trace;
the details of the Messages page and `messages.list` (`exceptionText`, `stackTrace`) hold the exception's type and message, and
its stack trace only while the setting `messages.stackTraces` is on (off by default, because frames can carry paths and user
names), shortened at `messages.textSize` (`… (shortened)` marks a cut). With the setting off, read the stack in the log file.

### A page fails

Symptom: "my page shows a red card instead of its content". The card names the reason and offers `Try again`, which renders the
page again. In the example, open the page `Faulty page` of the test plugin; it throws whenever a window renders it.

<!-- Sync: NetworkInspector.BaseApp.UiTest/Docs/DebuggingGuideTests.cs (GuideCommandsFindEachFault, step A page fails) -->
```bash
sample run messages.list --param types=error --json
sample run app.status --json
```

The first answer lists the Errors, newest first. The page's Error comes from the page's owner (a plugin's UI name, or the
application) and names the page:
`{"source":"Faulty Parts Plugin","text":"Page faulty.page failed to show: The faulty page failed on purpose.","exceptionText":"System.InvalidOperationException: The faulty page failed on purpose.",…}`.

The second answer holds the sample's status field `sampleLogFile`: the full path of this run's log file
(`<settings folder>/logs/SampleApplication-<UTC start>-<process id>.log`). An application without such a field finds the file
there too: the newest `*.log` file in the `logs` folder of its settings folder. Search the file for the text of the Error: its
line reads `<time> Error Faulty Parts Plugin: Page faulty.page failed to show: … | System.InvalidOperationException: … at …`, with
the stack trace that leads to the line of your code that threw.

### More detail: the diagnostic log level

The log file holds Warnings and Errors by default. Raise `log.level` to `debug` to see the framework's and your own `ILogger`
lines, reproduce the fault, read the file, and set the level back:

<!-- Sync: NetworkInspector.BaseApp.UiTest/Docs/DebuggingGuideTests.cs (GuideCommandsFindEachFault, step Diagnostic level) -->
```bash
sample run settings.set --param scope=application --param key=log.level --param value=debug --json
sample run settings.apply --param scope=application --json
sample run settings.set --param scope=application --param key=log.level --param value=warning --json
sample run settings.apply --param scope=application --json
```

The level applies at once, without a restart (`{"applied":["log.level"],…}`); from then on the file also holds lines such as
`<time> Debug Microsoft.<category>: …` from the web host. The levels are `off`, `error`, `warning` (the default), `information`, and `debug`; the
developer page of the sample offers the same choice. Security: diagnostic lines hold more detail of what the application does,
such as request paths. The base masks the access token and every start key (`***`) in every line and never logs a secret, but
your own log calls must not log secrets or personal data either. Set the level back when you are done, so the file does not
keep growing with diagnostic lines.

### A widget fails

Symptom: "a widget shows a failure panel". A widget view that throws shows the panel with `Retry` in its frame, and one Error from
the widget's owner names the widget; the other widgets and the page keep working. A header control of the widget that throws
disappears with one Error, and the body keeps working. Read the Error and the log line as for a page: the same
`messages.list` call and the same log file.

### A command is refused or fails

Symptom: "my button does nothing" or "my agent gets an error". Every action of a window is a command, so the command log holds
it, with its origin (`ui`, `rest`, `mcp`, `cli`, `replay`), its outcome, and its error code. In the example, the test plugin's
command `faulty.hang` never answers; at the bound `plugins.callTimeout` the call is abandoned and the command answers `Failed`:

<!-- Sync: NetworkInspector.BaseApp.UiTest/Docs/DebuggingGuideTests.cs (GuideCommandsFindEachFault, step Command fails) -->
```bash
sample run faulty.hang
sample run commands.log --param pageSize=20 --json
```

The first call exits with 1 and prints `Failed: faulty.hang did not answer within 2 s: Faulty Parts Plugin may be stuck`. The
command log lists the newest entries first:
`{"origin":"cli","name":"faulty.hang","outcome":"failed","error":"failed","parametersJson":"{}",…}`. A refused entry
(outcome `refused`) carries the code of the check that refused it; the codes and what to do about each are in
[agents § Error codes](../agents.md#error-codes). A `Failed` answer never carries the exception: it is on the Messages page and in
the log file, as for a page.

### Replay what happened

To repeat the commands that led to a fault, write them as journal lines and replay the file. A line is one JSON object per
command, taken from an entry of `commands.log`: its `time`, `origin`, `target`, and `name`, `confirm` false, and its
`parametersJson` as the object `parameters`. The example replays the last two changing commands that ended ok, the reset of the
log level:

<!-- Sync: NetworkInspector.BaseApp.UiTest/Docs/DebuggingGuideTests.cs (GuideCommandsFindEachFault, step Replay) -->
```text
{"time":"2026-11-20T10:15:02.123+00:00","origin":"cli","target":null,"name":"settings.set","confirm":false,"parameters":{"scope":"application","key":"log.level","value":"warning"}}
{"time":"2026-11-20T10:15:02.456+00:00","origin":"cli","target":null,"name":"settings.apply","confirm":false,"parameters":{"scope":"application"}}
```

```bash
sample run journal.replay --param path=<folder>/replay.jsonl --json
```

The answer counts the lines that ran: `{"replayed":2,"total":2,"stoppedAtLine":null,…}`. Each line runs through every check
again, with origin `replay`; the first refused line stops the replay, and the answer names that line and why. With
`commands.journalEnabled` on, the application writes such lines for every changing command that ended ok into the `journal`
folder of its settings folder, so you can copy them from there. The sample's developer page replays its last three listed
commands the same way.

### A popup waits

Symptom: "the page is blocked by a popup nobody answers" or "my agent waits for an answer". The popup stack is shared by every
window and agent; the UI state lists it, with the page each popup belongs to, and also names the open page:

<!-- Sync: NetworkInspector.BaseApp.UiTest/Docs/DebuggingGuideTests.cs (GuideCommandsFindEachFault, step UI state; PopupThatWaitsIsListedAndCancelled) -->
```bash
sample run ui.state --json
sample run ui.popup.cancel --param id=1 --json
```

In the answer of `ui.state`, `parts` holds `ui.page` (`{"value":{"id":"faulty.page",…}}` in the example) and `ui.popups`
(`{"value":{"stack":[{"id":1,"typeId":"sample.rename",…,"page":"counter"}]}}`; `id` is the number `ui.popup.cancel` takes). A popup shows only in a window that shows its
page, so a popup on a page nobody shows waits until someone opens the page. `ui.popup.cancel` closes it by its id in every window.

### A plugin fails to load, start, or answer

Symptom: "my plugin's page, command, or widget is missing" or "its calls fail". The plugin list shows every plugin with its
state, the reason of a failed or skipped one, and the fault count of its calls:

<!-- Sync: NetworkInspector.BaseApp.UiTest/Docs/DebuggingGuideTests.cs (GuideCommandsFindEachFault, step Plugin faults) -->
```bash
sample run plugins.list --json
```

In the example, after the hang: `{"uiName":"Faulty Parts Plugin","state":"loaded","reason":null,…,"faults":1,…}`. A plugin that
failed to load or start has the state `failed` and the reason (an exception's message, the limit that ended its start, or the
rule a registration broke); a skipped one names why it was not loaded. Each call into a plugin that throws or does not answer
within `plugins.callTimeout` counts one fault and gives one Error per contributor; at `plugins.abandonedCalls` abandoned calls
(default 8) the plugin is disabled until the next start, and its commands answer `plugin <UI name> is disabled: <reason>`. The
rows and what each reason means are in the [plugin guide § 10](../plugins/guide.md#10-failures-and-isolation).

## Verify

Follow [A page fails](#a-page-fails) for the test plugin's failing page: the log file named by `sampleLogFile` holds the line
`… Error Faulty Parts Plugin: Page faulty.page failed to show: The faulty page failed on purpose. | System.InvalidOperationException: …`
with the stack trace. Every command of this guide runs in
[`DebuggingGuideTests`](../../NetworkInspector.BaseApp.UiTest/Docs/DebuggingGuideTests.cs).

## Troubleshoot

| Symptom | Cause | Fix |
|---------|-------|-----|
| `No running Sample Application found` (with `--attach`), or answers that do not match the window | The call attaches to the instance of its settings folder, the default one unless `--settings-path` names another | Pass the instance's `--settings-path` |
| `LicenseNotAccepted: …` | The licenses of this start are not accepted yet | Accept them in the window, or `sample license accept <hash>` |
| `Access token required: …` | `access.requireToken` is on | Pipe the printed token in with `--token-stdin` |
| `sampleLogFile` is empty, or the log file has no new lines | `log.fileEnabled` is off | Turn it on; it applies at once |
| No `Debug` lines after `settings.set` | The value waits for `settings.apply` | Run `settings.apply` for the same scope |
| The plugin is not in `plugins.list` | Its folder is not in `plugins.paths`, or the change waits for a restart | Add the plugin's own folder and restart |
