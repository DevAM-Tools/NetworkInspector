# Tests — Jobs

Cards that prove the jobs library and its use by the base and the sessions: start, progress, cancel, failure, retention, stop-all, page, commands, and limits.

### TEST-JOBS-INDEPENDENT

- **Proves:** REQ-JOBS-INDEPENDENT
- **Class:** absence
- **Layer:** unit
- **Content:** The test reads `GetReferencedAssemblies()` of `NetworkInspector.Jobs`. Every name is `System.*`, `Microsoft.*` of the .NET runtime, or `NetworkInspector.Limits`; none is a base, UI, or other Network Inspector assembly. Catches a jobs library that pulls in the base or the domain.
- **State:** active · **Status:** ✅

### TEST-JOBS-START

- **Proves:** REQ-JOBS-START
- **Class:** happy
- **Layer:** unit
- **Content:** A `JobManager` with a fake `TimeProvider` starts `Import` with `TryStart` (asynchronous work) and `Export` with `TryStartBlocking`, recording each snapshot on `Changed`. Both pass `Pending`, `Running`, `Completed` with `Started` and `Ended` from the fake clock, the blocking work ran on a thread that is not a pool thread, and the ids are 1 and 2. Catches a skipped state, missing times, blocking work that occupies the thread pool, or a reused id.
- **Out:** request field lengths and `NotAccepting` after stop — code tests; concurrent starts — code test of the id counter
- **State:** active · **Status:** ✅

### TEST-JOBS-PROGRESS

- **Proves:** REQ-JOBS-PROGRESS
- **Class:** concurrency
- **Layer:** unit
- **Content:** A job with total 1,000,000 and unit `rows` calls `AddCount(1)` 1,000,000 times while a reader thread calls `Progress.Read()` in a loop. Every read count is at least the one before, the last read is 1,000,000 with fraction 1, and the rate is in rows per second from the fake clock; allocation measured in several rounds of 100,000 reports is 0 bytes in the smallest round. Catches torn snapshots, decreasing counts, or an allocation per report.
- **Out:** fraction clamping and NaN — code tests
- **State:** active · **Status:** ✅

### TEST-JOBS-CANCEL

- **Proves:** REQ-JOBS-CANCEL
- **Class:** error
- **Layer:** unit
- **Content:** Six jobs ran before, so job 7 `Import` is running a loop that checks its token every 10 ms. `jobs.cancel` with id 7 returns before the job ends, and the job ends `Cancelled` after its next check; `jobs.cancel` with id 7 again answers `InvalidState` with `Job 7 (Import) has already ended: cancelled`. Catches a cancel that blocks the caller, kills the work, or silently accepts an ended job.
- **Out:** a pending job (TEST-JOBS-CANCEL-PENDING); an unknown id — code test (`NotFound`)
- **State:** active · **Status:** ✅

### TEST-JOBS-CANCEL-PENDING

- **Proves:** REQ-JOBS-CANCEL
- **Class:** boundary
- **Layer:** unit
- **Content:** A job is started and cancelled with `TryCancel` while it is still `Pending`. It ends `Cancelled` with `Started` unset, and its work delegate was never called. Catches a pending job that starts running after it was cancelled.
- **State:** active · **Status:** ✅

### TEST-JOBS-FAILURE

- **Proves:** REQ-JOBS-FAILURE
- **Class:** error
- **Layer:** unit
- **Content:** An asynchronous job and a blocking job each throw `IOException("disk full")`. Both end `Failed` with reason `IOException: disk full`, `Completion` completes without fault, no unobserved task exception is raised, and a further job starts and completes. Catches a job exception that ends the process or a multi-line reason.
- **State:** active · **Status:** ✅

### TEST-JOBS-RETENTION

- **Proves:** REQ-JOBS-RETENTION
- **Class:** boundary
- **Layer:** unit
- **Content:** With `jobs.endedKept` at 3, one job keeps running while five others end one after the other. `Read()` holds the running job first and then the newest three ended jobs, newest first. Catches removal of a running job or of the newest ended jobs.
- **Out:** removing ended jobs (TEST-JOBS-RETENTION-REMOVE); the limit cases (TEST-JOBS-LIMIT-ENDED-KEPT)
- **State:** active · **Status:** ✅

### TEST-JOBS-RETENTION-REMOVE

- **Proves:** REQ-JOBS-RETENTION
- **Class:** error
- **Layer:** unit
- **Content:** Two ended jobs and one running job exist. `TryRemove` of an ended job succeeds; `TryRemove` of the running job fails with `StillRunning`; `RemoveEnded()` returns 1 and leaves the running job, and a second `RemoveEnded()` returns 0. Catches removing work that still runs or a wrong removed count.
- **State:** active · **Status:** ✅

### TEST-JOBS-LIMIT-ENDED-KEPT

- **Proves:** REQ-JOBS-RETENTION
- **Class:** boundary
- **Layer:** unit
- **Content:** With `jobs.endedKept` at 3, three ended jobs are all kept. A fourth ended job removes the oldest ended one, and the trim is reported once with the hit sentence naming `jobs.endedKept`; with the limit `off`, 2,000 ended jobs are all kept. Catches an off-by-one at the limit, a silent trim, or a bound that `off` does not lift.
- **State:** active · **Status:** ✅

### TEST-JOBS-STOP-ALL

- **Proves:** REQ-JOBS-STOP-ALL
- **Class:** error
- **Layer:** integration
- **Content:** The sample process runs with `jobs.stopWait` at 1 s and a test job `Stubborn` that ignores its cancellation token. The test asks the process to exit; it exits within 5 s of the request, and the log file names `Stubborn` as a job that did not end. Catches an exit that waits forever for a job or loses the fact that a job was abandoned.
- **Out:** the wait limit cases (TEST-JOBS-LIMIT-STOP-WAIT)
- **State:** active · **Status:** ✅

### TEST-JOBS-LIMIT-STOP-WAIT

- **Proves:** REQ-JOBS-STOP-ALL
- **Class:** boundary
- **Layer:** unit
- **Content:** With `jobs.stopWait` at 1 s, `CoreComposition.DisposeAsync` waits for a job that ends 0.5 s after its cancel and reports nothing. A job that ignores cancellation is left after about 1 s with the hit sentence naming `jobs.stopWait` and the job's name in the log; with the limit `off` a job that ends 1.5 s after its cancel is awaited. Run with [NotInParallel]. Catches a shutdown that cuts cooperative jobs short or never ends.
- **State:** active · **Status:** ✅

### TEST-JOBS-PAGE

- **Proves:** REQ-JOBS-PAGE-ITEMS
- **Class:** happy
- **Layer:** UI
- **Content:** One job of the sample has ended. The user starts the sample's demo job for counter 1, sees `1` on the Jobs entry
    of the rail, and opens Jobs: the running job is first with `kind · name`, the badge `1 Front door`, a stripe and
    the word `running` in the running colour, a bar with its percent that grows between two reads, its status text, and
    its duration; the ended job follows. The head shows the hint line and Clear ended. Hovering Cancel in the entry's menu reads that the job
    is cancelled and its partial result dropped. The user cancels: the entry shows `cancelled`, the rail count is gone,
    Cancel is disabled with its reason, and Remove removes the entry. Catches an entry without its state mark, a missing part, a status
    text that never shows, and tools that act on a selection elsewhere.
- **Out:** the status bar items for activity and running jobs (TEST-UI-STATUS-BASE-ITEMS).
- **State:** active · **Status:** ✅

### TEST-JOBS-PAGE-STATES

- **Proves:** REQ-JOBS-PAGE-ITEMS
- **Class:** boundary
- **Layer:** UI
- **Content:** The sample holds a pending job, a running job without a total, a job at 100 %, a failed job with the reason
    `disk full`, and a cancelled job. The pending and running jobs come first, then the ended ones newest first. The job
    without a total shows a pulse and `no total`, whose tooltip says the job knows no total; with reduced motion the pulse
    stands still. The job at 100 % shows `100 %` uncut. The failed job shows `failed` and `disk full` as its status text.
    Remove is disabled on the pending and running jobs with the reason. Catches a cut percent, an empty progress cell, a
    failure without its reason, and a wrong order.
- **State:** active · **Status:** ✅

### TEST-JOBS-PAGE-DETAILS

- **Proves:** REQ-JOBS-PAGE-ITEMS
- **Class:** happy
- **Layer:** UI
- **Content:** The user opens the details panel of the failed job of TEST-JOBS-PAGE-STATES and reads its description, owner,
    created, started, and ended times, count, rate, and the full failure reason; a reason of 2,000 characters is complete
    in the panel. Catches details that drop the description or the end time.
- **State:** active · **Status:** ✅

### TEST-JOBS-PAGE-EMPTY

- **Proves:** REQ-JOBS-PAGE-ITEMS
- **Class:** absence
- **Layer:** UI
- **Content:** With no jobs, Jobs shows a sentence that says started jobs appear here and that the Jobs entry of the rail counts
    the running ones; Clear ended is disabled with its reason. Catches an empty box.
- **State:** active · **Status:** ✅

### TEST-JOBS-COMMANDS

- **Proves:** REQ-JOBS-COMMANDS
- **Class:** happy
- **Layer:** integration
- **Content:** An agent connected over MCP runs `jobs.list` and finds the demo job running. It runs `jobs.cancel` with its id, then `jobs.read`, and reads state `cancelled`. Catches job commands missing from an agent surface or answering stale state.
- **Out:** the destructive clear (TEST-JOBS-COMMANDS-CLEAR); `jobs.remove` — code test
- **State:** active · **Status:** ✅

### TEST-JOBS-COMMANDS-CLEAR

- **Proves:** REQ-JOBS-COMMANDS
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Two jobs have ended. `jobs.clearEnded` with origin `rest` and neither `confirm` nor `dryRun` is refused and both jobs remain; with `dryRun` it answers 2 and both remain; with `confirm` it answers 2 and both are gone. Catches an agent clearing jobs without an explicit confirm.
- **State:** active · **Status:** ✅

### TEST-JOBS-SESSIONS

- **Proves:** REQ-JOBS-SESSIONS
- **Class:** happy
- **Layer:** unit
- **Content:** The whole `NetworkInspector.Sessions.Tests` suite passes with sessions on `JobManager`, with no session behavior assertion weakened. A session export of the test capture reports a growing count through its job's `JobProgress` and ends `Completed`. Catches a change of stack binding, restart policy, or shutdown from the move to the jobs library.
- **State:** active · **Status:** ✅

### TEST-JOBS-TEXT-BOUND

- **Proves:** REQ-JOBS-TEXT-BOUND
- **Class:** boundary
- **Layer:** integration
- **Content:** With `jobs.textLength` at 2,000 a job reports a status of 2,000 characters, then of 2,001, then one whose character 2,000 is the first half of a surrogate pair; a second job fails with a reason of 5,000 characters. `jobs.list` and `jobs.read` answer the first text complete without a mark, the second as its first 2,000 characters with the mark naming 2,000 kept of 2,001 and the key `jobs.textLength`, the third without half a character, and the reason marked the same way. With the limit `off` every text is complete. Catches an off-by-one at the limit, a split character, a cut without a mark, and a limit that only the page applies.
- **State:** active · **Status:** ✅

### TEST-JOBS-TEXT-FLOOD

- **Proves:** REQ-JOBS-TEXT-BOUND
- **Class:** concurrency
- **Layer:** UI
- **Content:** One job reports a status of 1,000,000 characters as fast as it can for two seconds while the Jobs page is open. The page refreshes at most ten times a second, a click on another entry selects it within the input time of REQ-LIST-FLUID, the entry shows the start of the text on one line, the details show 2,000 characters and the mark, and the job finishes its fixed number of reports within its time budget. Slow by design: two seconds of load on one thread. Catches a window that freezes on a talkative job and a bound that slows the job.
- **State:** active · **Status:** ✅

### TEST-JOBS-TEXT-LIBRARY

- **Proves:** REQ-JOBS-TEXT-BOUND
- **Class:** boundary
- **Layer:** unit
- **Content:** `JobText.BoundText` and `JobText.BoundDescription` return clean texts within the ceiling zero-copy and unmarked, sanitize `Cc` controls, `U+2028`, `U+2029`, bidi controls, and unpaired surrogates to `' '`, normalize `\r\n` and lone `\r` to `\n` in descriptions without splitting `\r\n` across the ceiling, count Unicode scalar values so surrogate pairs are never split, emit the invariant English mark `shortened · <kept> of <original> characters kept · jobs.textLength`, accept `LimitValue.Off`, and refuse finite `0`. Catches UTF-16 surrogate splits, unsanitized controls, or broken `\r\n` normalization.
- **State:** active · **Status:** ✅

### TEST-JOBS-ERRORS

- **Proves:** REQ-JOBS-ERRORS
- **Class:** error
- **Layer:** unit
- **Content:** Every `JobFailureCode` (`NotFound`, `AlreadyEnded`, `StillRunning`, `NotAccepting`, `LimitExceeded`, `InvalidRequest`) is produced and verified to carry a single-line invariant English message free of `\r`/`\n` with canonical wording (including `Job <id> (<UiName>) has already ended: <state>` and `Job <id> (<UiName>) is still <state>; cancel it and wait for its end first.`). Catches missing refusal codes or multi-line messages.
- **State:** active · **Status:** ✅

### TEST-JOBS-REQUEST-VALIDATION

- **Proves:** REQ-JOBS-REQUEST-VALIDATION
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Invalid `JobRequest` values (blank, whitespace-only `CountUnit`, 201 Unicode scalar values, `\r`/`\n`/`\0`/`\t`/`\x1B`/`U+2028`/`U+2029`/bidi/unpaired surrogates in single-line fields, forbidden controls in `Description`, malformed `Instance`) return `JobFailureCode.InvalidRequest` without issuing a `JobId` or bumping `Version`, while valid 200-scalar emoji names and multi-line `\r\n` descriptions are accepted starting at `JobId` 1. Catches control injection, whitespace units, or ID leaks on refused starts.
- **State:** active · **Status:** ✅

### TEST-JOBS-QUEUE-FIFO

- **Proves:** REQ-JOBS-QUEUE
- **Class:** happy
- **Layer:** unit
- **Content:** With `jobs.maxActive` at 1 and `jobs.maxQueued` at 5, excess starts wait FIFO in `Pending`, cancel-while-queued ends `Cancelled` with `Started == null` and never invokes work, finishing the running job dispatches waiting jobs in strict FIFO order, raising `jobs.maxActive` live promotes queued FIFO jobs ahead of newly submitted starts and commits pending promotions before queue-full refusal without consuming a `JobId`, and `StopAllAsync` cancels queued jobs with `JobEndReason.Shutdown` without running work. Catches out-of-order dispatch, queue-jumping, lost promotions on queue-full checks, or running cancelled queued jobs.
- **State:** active · **Status:** ✅

### TEST-JOBS-LIMIT-MAX-ACTIVE

- **Proves:** REQ-JOBS-QUEUE
- **Class:** boundary
- **Layer:** unit
- **Content:** Verifies `jobs.maxActive` default (128), configured ceiling (2 running, 3rd waits `Pending`), `off` (150 concurrent jobs run without queueing), live lowering (does not cancel active jobs), and hard range rejection (`0` and `10,001`). Catches off-by-one active bounds, unhonored `off`, or wrong hard range.
- **State:** active · **Status:** ✅

### TEST-JOBS-LIMIT-MAX-QUEUED

- **Proves:** REQ-JOBS-QUEUE
- **Class:** boundary
- **Layer:** unit
- **Content:** Verifies `jobs.maxQueued` default (1,000), finite `0` (disables queueing immediately with `JobFailureCode.LimitExceeded` naming `jobs.maxQueued` without issuing an ID), configured `2` (3rd excess start refused), `off` (1,100 queued jobs accepted without refusal), and hard range rejection (`1,000,001`). Catches conflating `0` with `off` or leaking IDs on refusal.
- **State:** active · **Status:** ✅

### TEST-JOBS-READ-AND-NOTIFY

- **Proves:** REQ-JOBS-READ-AND-NOTIFY
- **Class:** happy
- **Layer:** unit
- **Content:** Verifies deterministic `Read()` ordering (active ascending ID, ended newest first), monotonic `Elapsed` frozen on end, `IsCancelRequested` with a single `Version`/`Changed` increment on first cancel of a running job (and zero extra increments on repeated cancel or progress updates), and `HandlerFailed` isolation when a `Changed` handler throws as well as per-subscriber isolation when a `HandlerFailed` subscriber itself throws (remaining `HandlerFailed` subscribers still fire and job admission/dispatch/completion continue uninterrupted). Catches wrong UI ordering, duplicate cancel notifications, broken handler isolation, or throwing `HandlerFailed` observers interrupting dispatch.
- **State:** active · **Status:** ✅

### TEST-JOBS-LIMIT-CATALOG

- **Proves:** REQ-JOBS-LIMIT-CATALOG
- **Class:** happy
- **Layer:** unit
- **Content:** Verifies `JobsLimits.All` passes `LimitCatalog.Check` across all five keys (`jobs.maxActive`, `jobs.maxQueued`, `jobs.endedKept`, `jobs.stopWait`, `jobs.textLength`), `JobManager` refuses mismatched `Limit` definitions with `ArgumentException`, a valid custom change-hint formatter overrides the default hint in hit sentences, and a throwing or invalid custom formatter notifies `HandlerFailed` and falls back to `JobsLimits.ChangeHint`. Catches incomplete catalogs, mismatched limit bindings, or crashes from custom hints.
- **State:** active · **Status:** ✅

### TEST-JOBS-AGENT-CALLS

- **Proves:** REQ-JOBS-AGENT-GUIDE
- **Class:** happy
- **Layer:** unit
- **Content:** Executes all three worked .NET API calls documented in `docs/agents/jobs.md` (blocking job with zero-allocation progress reporting, cooperative cancellation with `IsCancelRequested`/`Elapsed` and `JobText.BoundText`, and bounded `StopAllAsync` shutdown) and asserts each produces its documented outcome. Catches stale or broken agent guide examples.
- **State:** active · **Status:** ✅
