# Tests — Command

Cards that prove the command requirements: one declaration, one pipeline, targets, strict parameters, errors, log, journal, and replay.

### TEST-CMD-ONE-DEFINITION

- **Proves:** REQ-CMD-ONE-DEFINITION
- **Class:** happy
- **Layer:** integration
- **Content:** The sample declares `sample.counter.add` once with parameter `amount` (integer, required) and one example. `GET /api/commands/sample.counter.add`, the MCP tool `search_commands("counter")` followed by `describe_command("sample.counter.add")`, and the process `sample help sample.counter.add` each return the name, the description, and a parameter schema with exactly `amount` as integer and required, and the help output shows the example. Catches a surface that keeps its own copy of the command list or schema and drifts from the declaration.
- **Out:** the UI button submitting the command (TEST-CMD-LOG sees its entry with origin `ui`); destructive without dry run (TEST-CMD-DEFINITION-NO-DRYRUN)
- **State:** active · **Status:** ✅

### TEST-CMD-DEFINITION-NO-DRYRUN

- **Proves:** REQ-CMD-ONE-DEFINITION
- **Class:** error
- **Layer:** unit
- **Content:** A `CoreBuilder` registers a test command `test.items.purge` of kind `Destructive` whose declaration offers no dry run. `CoreBuilder.BuildAsync` refuses the start with a problem sentence naming `test.items.purge` and the missing dry run, and no composition is returned. Catches a destructive command reaching agents without a way to preview it.
- **State:** active · **Status:** ✅

### TEST-CMD-ONE-PIPELINE

- **Proves:** REQ-CMD-ONE-PIPELINE
- **Class:** error
- **Layer:** integration
- **Content:** The sample runs with an empty command log. The same invalid call `sample.counter.add` with `{"amount":"x"}` is made as `POST /api/commands/sample.counter.add`, as MCP `run_command`, as `sample run sample.counter.add --param amount=x`, and through `CommandPipeline.RunJsonAsync` with origin `Ui` as the shell calls it. All four answers carry `InvalidParameters`, parameter `amount`, and the identical sentence, and the command log holds exactly four entries with origins `rest`, `mcp`, `cli`, and `ui`. Catches a surface that validates on its own or skips the log.
- **Out:** check order (TEST-CMD-PIPELINE-ORDER)
- **State:** active · **Status:** ✅

### TEST-CMD-PIPELINE-ORDER

- **Proves:** REQ-CMD-ONE-PIPELINE
- **Class:** error
- **Layer:** unit
- **Content:** A pipeline with the license gate closed holds a test command `test.order.probe` denied to origin `Rest`, not reachable before acceptance, with a required parameter and target kind `counter`. Calls built to fail several checks at once each answer the first failing check in the order known name, origin, license gate, parameters, target, confirm: an unknown name with all faults gives `UnknownCommand`, origin `Rest` gives `NotAllowed`, origin `Mcp` gives `LicenseNotAccepted`, and after the gate opens a missing parameter plus unknown target `counter:9` gives `InvalidParameters`. Catches a reordered pipeline that leaks a later check's detail or runs a check that should never be reached.
- **State:** active · **Status:** ✅

### TEST-CMD-TARGETS

- **Proves:** REQ-CMD-TARGETS
- **Class:** concurrency
- **Layer:** unit
- **Content:** Target kind `counter` has instances `counter:1` and `counter:2`, and a test command `test.counter.slow` waits on a gate the test controls. Two calls for `counter:1` and one for `counter:2` are submitted; the `counter:2` call finishes while the first `counter:1` call still holds the gate, and the second `counter:1` call starts only after the first finished. After `TargetRegistry.Remove(counter:2)` a new call and a call still queued for `counter:2` both answer `NotFound`. Catches a global lock, parallel runs on one target, or a queued command running against an ended instance.
- **Out:** queue limit (TEST-CMD-LIMIT-QUEUE)
- **State:** active · **Status:** ✅

### TEST-CMD-LIMIT-QUEUE

- **Proves:** REQ-CMD-TARGETS
- **Class:** boundary
- **Layer:** unit
- **Content:** `counter:1` is blocked by `test.counter.slow` waiting on a gate, with `commands.queuePerTarget` at its default 1,000. 1,000 queued calls are accepted and the 1,001st answers `LimitExceeded` with the hit sentence naming `commands.queuePerTarget` and 1,000; with the limit `off`, 2,000 queued calls are accepted and all run after the gate opens. Catches an unbounded queue, an off-by-one at the limit, or a refusal that does not name the key.
- **State:** active · **Status:** ✅

### TEST-CMD-STRICT

- **Proves:** REQ-CMD-STRICT
- **Class:** error
- **Layer:** integration
- **Content:** An agent sends `POST /api/commands/sample.counter.add` with body `{"amount": 1, "colour": "x"}`. The answer is 400 with `{"ok":false,"error":{"code":"InvalidParameters","parameter":"colour",…}}` whose message names `colour` and lists `amount`, and the counter is unchanged. Catches an unknown member silently ignored by the JSON binding.
- **Out:** other strict cases (TEST-CMD-STRICT-CASES); hostile JSON (TEST-CMD-STRICT-HOSTILE)
- **State:** active · **Status:** ✅

### TEST-CMD-STRICT-CASES

- **Proves:** REQ-CMD-STRICT
- **Class:** error
- **Layer:** unit
- **Content:** Through `CommandPipeline.RunJsonAsync`: `sample.counter.add` with `{}` and with `{"amount":"two"}`, `profiles.create` with `{"name":"  "}`, and `ui.theme.set` with `{"value":"blue"}` each answer `InvalidParameters` naming the parameter, the last one listing `dark, light`. `messages.delete` with an id that does not exist answers `NotFound`, and `ui.popup.answer` for a popup already answered answers `NotFound` (the popup no longer exists). Catches a missing required check, blank accepted as a value, a closed choice without its allowed values, or the wrong code for unknown ids and state conflicts.
- **State:** active · **Status:** ✅

### TEST-CMD-STRICT-HOSTILE

- **Proves:** REQ-CMD-STRICT
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** `CommandPipeline.RunJsonAsync` for `sample.counter.add` receives `amount=1` (not JSON), `[1]` (an array), `{"amount":null}`, `{"amount":1e400}`, and `{"amount":9223372036854775808}`. Each answers `InvalidParameters` naming `amount` or the body, no handler runs, and no answer carries a serializer type name or exception text. Catches lenient binding that turns hostile input into a default value or leaks parser internals.
- **Out:** path parameters against the agent folder lists (popup area, file restriction)
- **State:** active · **Status:** ✅

### TEST-CMD-LIMIT-PARAMS

- **Proves:** REQ-BASE-LIMITS
- **Class:** boundary
- **Layer:** unit
- **Content:** With `commands.parametersSize` set to 1 KiB, `profiles.create` with a parameters body of exactly 1,024 UTF-8 bytes is parsed (it answers the name check, not a limit), and 1,025 bytes answer `LimitExceeded` with the hit sentence naming `commands.parametersSize`, the measured size, and 1 KiB before any parsing. With the limit `off`, a 2 MiB body reaches the parameter check. Catches parsing of oversized input or an off-by-one at the limit.
- **State:** active · **Status:** ✅

### TEST-CMD-ERRORS

- **Proves:** REQ-CMD-ERRORS
- **Class:** error
- **Layer:** integration
- **Content:** The sample's command `sample.counter.fail` throws `InvalidOperationException` with the message `C:\secret\counter.dat is locked`. `POST /api/commands/sample.counter.fail` answers 500 with code `Failed` and message exactly `sample.counter.fail failed: see the Messages page`; the body contains no `   at `, no `C:\`, no `InvalidOperationException`, and no `counter.dat`. The message hub holds one Error from source `sample.counter.fail` with the exception. Catches exception text, stack traces, or paths leaking to agents, and a lost failure.
- **Out:** status per error code (TEST-AGENT-REST-STATUS); the same sentence on MCP and the command line (TEST-CMD-ONE-PIPELINE)
- **State:** active · **Status:** ✅

### TEST-CMD-ORIGIN-POLICY

- **Proves:** REQ-CMD-ORIGIN-POLICY
- **Class:** error
- **Layer:** integration
- **Content:** The sample runs with the access token on. `POST /api/commands/access.token.rotate` answers 403 with `NotAllowed` and a sentence naming `access.token.rotate`, origin `rest`, and `… can only be done in the application window or on the command line`, and the token is unchanged. The same command through `CommandPipeline.RunAsync` with origin `Cli` succeeds and the token changes. Catches a denied origin that still runs the command or a refusal that does not tell where to do it.
- **State:** active · **Status:** ✅

### TEST-CMD-UI-PARITY

- **Proves:** REQ-CMD-UI-PARITY
- **Class:** collection
- **Layer:** UI
- **Content:** Playwright visits every base page (Welcome, About, Settings, Messages, Jobs, Commands, Plugins, Dashboard) and operates each state-changing control (button, switch, choice, input, menu entry). Each operation adds exactly one command log entry with origin `ui` whose name `GET /api/commands` lists. Hovering, scrolling, and opening a tooltip add no entry, and dragging a widget to a new column adds no entry while moving and exactly one `dashboard.move` entry on drop. Catches a UI-only state change agents cannot make, or a gesture that floods the log.
- **State:** active · **Status:** ✅

### TEST-CMD-AGENT-SAFE

- **Proves:** REQ-CMD-AGENT-SAFE
- **Class:** error
- **Layer:** integration
- **Content:** Profile `Work` exists. `POST /api/commands/profiles.delete` with `{"name":"Work"}` answers 400 `InvalidParameters` naming `confirm`; with `?dryRun=true` it answers 200 with a result naming `Work` as what would be deleted, and `profiles.list` still lists `Work`. In both calls no popup opens (`ui.state` shows an empty popup stack), and with `?confirm=true` the profile is gone. Catches a destructive command that runs without confirm, a dry run that changes state, or a command that asks back.
- **State:** active · **Status:** ✅

### TEST-CMD-LOG

- **Proves:** REQ-CMD-LOG
- **Class:** happy
- **Layer:** UI
- **Content:** The user clicks Add on the sample's counter page, opens Commands, and sees on top the entry `sample.counter.add` with origin `ui`, outcome `ok`, sequence number, time, duration, and parameters `{"amount":1}`. While Commands stays open, `POST /api/commands/sample.counter.add` appears on top with origin `rest` without a reload. The sample command `sample.secret.set` with `{"secret":"hunter2"}` shows its parameters as `{"secret":"***"}`. Catches a missing UI origin entry, a wrong order, a page that does not update live, or a secret in the log.
- **Out:** refused, cancelled, failed entries (TEST-CMD-LOG-OUTCOMES); size and count bounds (TEST-CMD-LIMIT-LOG-ENTRIES, TEST-CMD-LIMIT-LOG-BYTES)
- **State:** active · **Status:** ✅

### TEST-CMD-PAGE-ENTRIES

- **Proves:** REQ-CMD-PAGE-CALLS
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080 the user adds to counter 1 from the Counter page and opens Commands. The entry on top shows its
    time, a stripe and the word `ui` in the colour of that origin, outcome `ok`, the name `sample.counter.add`, and its
    duration; a call of `sampleplugin.greet` on counter 1 shows the target as the badge `1 Front door`. The user expands
    the add entry, reads `{"amount":1}` formatted, and Copy puts exactly that JSON on the clipboard (the context grants
    clipboard read) with a toast. A call over REST shows origin `rest` in another colour. The head's hint names the entry
    limit `1,000`, the size limit `4 KiB`, and the current count, which grows with the next call. Catches a column
    table, origins told apart by colour alone, and a hint with stale numbers.
- **State:** retired · **Replaced by:** TEST-CMD-PAGE-ROWS · **Why:** its test proves the outcome stripe and the parameters in the details now.

### TEST-CMD-PAGE-OUTCOMES

- **Proves:** REQ-CMD-PAGE-CALLS
- **Class:** error
- **Layer:** UI
- **Content:** Commands shows a refused `sample.counter.add` with `{"amount":"x"}`, a cancelled `test.counter.slow`, and a failed
    `sample.counter.fail`. Each entry shows its outcome word in the outcome colour; the refused one adds
    `InvalidParameters` and the failed one its error code; the details of each show its parameters. Catches failures shown as
    `ok` or without their code.
- **State:** active · **Status:** ✅

### TEST-CMD-PAGE-SHORTENED

- **Proves:** REQ-CMD-PAGE-CALLS
- **Class:** boundary
- **Layer:** UI
- **Content:** With `commands.logEntrySize` at 4 KiB, a call of `sampleplugin.emit` whose compact parameters are exactly 4,096
    bytes shows no mark; the details of one with 10,240 bytes show the mark that 4 KiB of 10 KiB are kept and that the
    command ran with its full parameters. `commands.log` over REST returns the second entry as shortened with the
    original size 10,240 and the first as not shortened. Catches an off-by-one at the size, a cut without its mark, and
    an agent read that cannot tell a shortened entry.
- **State:** active · **Status:** ✅

### TEST-CMD-PAGE-HOSTILE

- **Proves:** REQ-CMD-PAGE-CALLS
- **Class:** trust-boundary
- **Layer:** UI
- **Content:** An agent calls `sampleplugin.emit` with the text `</pre><img src=x onerror=alert(1)>`. The expanded entry shows the
    parameters as characters, no dialog opens, and no element is added to the page. Catches parameters rendered as
    markup.
- **State:** retired · **Replaced by:** TEST-CMD-PAGE-PARAMETERS-HOSTILE · **Why:** the hostile parameters are proven in the details structure now.

### TEST-CMD-LOG-OUTCOMES

- **Proves:** REQ-CMD-LOG
- **Class:** error
- **Layer:** unit
- **Content:** Through the pipeline: `sample.counter.add` with `{"amount":"x"}`, `test.counter.slow` cancelled through its token, `sample.counter.fail`, and `app.status` with origin `Mcp`. `CommandLog.Read()` returns four entries newest first with strictly increasing sequence numbers and outcomes `Ok`, `Failed`, `Cancelled`, `Refused` (error `InvalidParameters`), each with origin, target, duration, and parameters as compact JSON without spaces. Catches refused or cancelled calls missing from the log, or a wrong outcome mapping.
- **State:** active · **Status:** ✅

### TEST-CMD-LIMIT-LOG-ENTRIES

- **Proves:** REQ-CMD-LOG
- **Class:** boundary
- **Layer:** unit
- **Content:** With `commands.logEntries` at 10, ten calls of `app.status` leave ten entries; the eleventh call leaves ten entries without the oldest, and one Warning message names `commands.logEntries` and 10. With the limit `off`, 2,000 calls leave 2,000 entries. Catches unbounded log growth, an off-by-one at the limit, or a silent trim.
- **State:** active · **Status:** ✅

### TEST-CMD-LIMIT-LOG-BYTES

- **Proves:** REQ-CMD-LOG
- **Class:** boundary
- **Layer:** unit
- **Content:** With `commands.logEntrySize` at 256 B, a call of `profiles.create` whose compact parameters JSON is exactly 256 bytes is logged whole, and one with 257 bytes is logged shortened with a visible mark whose sentence names `commands.logEntrySize` and 256 B. With the limit `off`, a 64 KiB parameters JSON is logged whole. Catches large entries kept in memory or cut without a mark.
- **State:** active · **Status:** ✅

### TEST-CMD-SECRETS

- **Proves:** REQ-CMD-LOG, REQ-CMD-JOURNAL
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** The journal is on and a test command `test.secret.set` has parameters `user` and `password` marked `[CommandSecret]`. A call with `{"user":"ann","password":"Hunter2!x"}` gives the command log parameters `{"user":"ann","password":"***"}` and a journal line with the same masked parameters, and neither `CommandLog.Read()` nor the journal file contains `Hunter2!x`. Catches a secret written to the log or the journal.
- **State:** active · **Status:** ✅

### TEST-CMD-JOURNAL

- **Proves:** REQ-CMD-JOURNAL
- **Class:** happy
- **Layer:** unit
- **Content:** A composition on an empty temporary settings folder has no journal file while `commands.journalEnabled` keeps its default off and `sample.counter.add` runs. After `settings.set` turns the journal on, `sample.counter.add` with `{"amount":1}` runs twice, `app.status` runs once, and `{"amount":"x"}` is refused. `CommandJournal.CurrentFile` lies below the settings folder and holds exactly two JSON lines, each with name `sample.counter.add` and parameters `{"amount":1}`. Catches a journal on by default, read or refused commands written, or a file outside the settings folder.
- **State:** active · **Status:** ✅

### TEST-CMD-LIMIT-JOURNAL-BYTES

- **Proves:** REQ-CMD-JOURNAL
- **Class:** boundary
- **Layer:** unit
- **Content:** With `commands.journalFileSize` at 64 KiB, journal lines are written until the file holds exactly 65,536 bytes, and the next line goes to a new file while the first stays at 65,536 bytes, with one Info message naming `commands.journalFileSize`. With the limit `off`, 200 KiB of lines stay in one file. Catches a journal file growing without bound or a line split across files.
- **State:** active · **Status:** ✅

### TEST-CMD-LIMIT-JOURNAL-FILES

- **Proves:** REQ-CMD-JOURNAL
- **Class:** boundary
- **Layer:** unit
- **Content:** With `commands.journalFiles` at 2 and `commands.journalFileSize` at 64 KiB, enough lines for two files leave two files; one more rotation deletes the oldest file, leaves two, and emits one Warning naming `commands.journalFiles` and 2. With the limit `off`, five rotations leave six files. Catches unbounded disk use or deletion of the current file.
- **State:** active · **Status:** ✅

### TEST-CMD-JOURNAL-REPLAY

- **Proves:** REQ-CMD-JOURNAL
- **Class:** happy
- **Layer:** unit
- **Content:** With the journal on, `sample.counter.add` with `{"amount":1}` runs twice, and the current journal file is replayed with `journal.replay`. The current journal then holds four lines: the two recorded ones and the two replayed `sample.counter.add` lines with origin `replay`, and no `journal.replay` line. Catches a replay journaled as itself (which a later replay could never run).
- **State:** active · **Status:** ✅

### TEST-CMD-REPLAY

- **Proves:** REQ-CMD-REPLAY
- **Class:** happy
- **Layer:** unit
- **Content:** The journal file of TEST-CMD-JOURNAL (two lines of `sample.counter.add` with `{"amount":1}`) is replayed by `journal.replay` with its path in a fresh composition on a new settings folder. The counter shows 2, the result is `Replayed 2, Total 2` with the text `2 of 2 commands replayed`, and the command log holds two `sample.counter.add` entries with origin `replay` in recorded order. Catches replay that bypasses the pipeline, reorders lines, or loses the origin.
- **Out:** stop at a refused command (TEST-CMD-REPLAY-STOP); hostile files (TEST-CMD-REPLAY-HOSTILE)
- **State:** active · **Status:** ✅

### TEST-CMD-REPLAY-STOP

- **Proves:** REQ-CMD-REPLAY
- **Class:** error
- **Layer:** unit
- **Content:** A journal file holds three lines: `sample.counter.add` with `{"amount":1}`, with `{"amount":"x"}`, and with `{"amount":5}`. Replaying it leaves the counter at 1, and the result has `Replayed 1, Total 3`, `StoppedAtLine 2`, `StoppedCommand` `sample.counter.add`, and error `InvalidParameters` naming `amount`. Catches replay that skips a refused line and continues, or a report that does not say where it stopped.
- **State:** active · **Status:** ✅

### TEST-CMD-REPLAY-HOSTILE

- **Proves:** REQ-CMD-REPLAY
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** With the license gate closed, replaying a file whose first line is `sample.counter.add` stops at line 1 with `LicenseNotAccepted` and the counter is unchanged. With the gate open, a file whose line 1 is `{"name":` stops at line 1 with `InvalidParameters`, and a file whose line 1 names a test command `test.replay.denied` declared with denied origin `Replay` stops with `NotAllowed` and its handler never runs. Catches a foreign journal that runs commands past the gate, the origin policy, or a parse failure.
- **Out:** journal path against the agent folder lists (popup area, file restriction); oversized line (TEST-CMD-LIMIT-JOURNAL-LINE)
- **State:** active · **Status:** ✅

### TEST-CMD-LIMIT-JOURNAL-LINE

- **Proves:** REQ-CMD-REPLAY
- **Class:** boundary
- **Layer:** unit
- **Content:** With `commands.journalLineSize` at 1 KiB, a journal line of exactly 1,024 bytes (a `profiles.create` call with a long name) is read and reaches the pipeline, and a line of 1,025 bytes stops the replay at that line with `LimitExceeded` naming `commands.journalLineSize` and 1 KiB, without reading the line into one string. With the limit `off`, a 2 MiB line reaches the pipeline. Catches a hostile journal that exhausts memory with one line.
- **State:** active · **Status:** ✅

### TEST-CMD-PAGE-ROWS

- **Proves:** REQ-CMD-PAGE-CALLS
- **Class:** happy
- **Layer:** UI
- **Content:** The user adds to the counter; an agent sends a call that is refused. The first entry shows the stripe and the word `ok`, the second `refused` with `InvalidParameters`, both in the form the Jobs and Messages pages use for their state; the origin (`ui`, `rest`) shows as its word, each in its own colour of the data palette, the same colour on its
    filter chip, and no pill shows. The details of a call with nested parameters show one property per line with names and values in different colours; folding one object hides its lines, by a click and by the arrow keys with a visible focus ring; Copy puts the complete JSON on the clipboard seam of the test host. The hint names `1,000` entries, `4 KiB`, and the current count. Catches an outcome shown in a second form and details that show raw JSON.
- **State:** active · **Status:** ✅

### TEST-CMD-PAGE-PARAMETERS-HOSTILE

- **Proves:** REQ-CMD-PAGE-CALLS
- **Class:** trust-boundary
- **Layer:** UI
- **Content:** With the entry-size limit off an agent sends a call whose parameters hold `<img src=x onerror=alert(1)>` as a name and as a value, one string of 100,000 characters, and an object nested 64 levels deep; a second call has 10 KiB of parameters with the limit at 4 KiB. The details of the first open within one second, show the markup as text, give the long string its own scroll area, and show the deep levels folded; Copy gives the exact JSON. The second shows `shortened · 4 KiB of 10 KiB kept` and the sentence about the full run, and `commands.log` returns the same mark. Catches markup that runs from a parameter, a window that freezes on a large call, and a lost shortened mark.
- **State:** active · **Status:** ✅
