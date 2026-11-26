# Jobs

A job is long-running work with a state, progress, and a way to stop it. The jobs library is independent of the base;
the base uses it for its Jobs page, and Network Inspector's sessions use it for their work.

## User stories

- As an end user, I see what runs, how far it is, and stop it. → REQ-JOBS-PAGE-ITEMS
- As an application developer, I start work as a job and report progress without caring about threads. → REQ-JOBS-START

### Jobs

- **REQ-JOBS-INDEPENDENT** — The jobs library shall reference no base, UI, or Network Inspector package.
  - **Done when:** A test reads the jobs assembly's references and finds only the .NET runtime and the limits package.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Jobs/NetworkInspector.Jobs.csproj`](../../NetworkInspector.Jobs/NetworkInspector.Jobs.csproj)
- **REQ-JOBS-START** — The system shall start a job from asynchronous work or from blocking work on its own thread, with
    UI name, description, kind, owner, and a never-reused id; a job shall pass the states pending, running, then completed,
    cancelled, or failed, with start and end time.
  - **Done when:** A test starts one asynchronous and one blocking job; both pass pending, running, completed with
    times, and their ids differ.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Jobs/JobManager.cs`](../../NetworkInspector.Jobs/JobManager.cs) `JobManager.TryStart`, `JobManager.TryStartBlocking`
- **REQ-JOBS-PROGRESS** — The system shall let a job report a status text, a fraction from 0 to 1 or a count with an
    optional total and unit, without allocating per report; a reader shall get a consistent snapshot with a rate.
  - **Done when:** A job reports 1,000,000 counts; a reader sees counts that never decrease, the fraction, and a rate in
    units per second; the reports allocated nothing.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Jobs/JobProgress.cs`](../../NetworkInspector.Jobs/JobProgress.cs) `JobProgress`
- **REQ-JOBS-TEXT-BOUND** — The system shall bound the status text and the failure reason of a job, as windows and agents
    read them, by the limit `jobs.textLength` (default 2,000 characters, 100 to 1,000,000, may be off): a longer text
    shall show its first characters and a mark with the kept and the original length, on the Jobs page, in its details,
    and in every agent read; the job itself shall not be stopped or slowed.
  - **Done when:** The sample starts a job that reports a status of 1,000,000 characters ten thousand times a second;
    the Jobs page keeps answering input within the time of REQ-LIST-FLUID, the details show 2,000 characters and
    `shortened · 2 000 of 1 000 000 characters kept`, and `jobs.list` answers the same text and mark.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Jobs/JobText.cs`](../../NetworkInspector.BaseApp.Core/Jobs/JobText.cs) `JobText`, [`NetworkInspector.BaseApp.Core/BaseAppLimits.cs`](../../NetworkInspector.BaseApp.Core/BaseAppLimits.cs) `BaseAppLimits.JobsTextLength`
- **REQ-JOBS-CANCEL** — The system shall cancel a running or pending job cooperatively without blocking the caller; a
    cancel of an ended job shall be refused naming the job and its state.
  - **Done when:** The user cancels a running job; it ends `cancelled` within its next check; cancelling it again answers
    `InvalidState` with `Job 7 (Import) has already ended: cancelled`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Jobs/JobManager.cs`](../../NetworkInspector.Jobs/JobManager.cs) `JobManager.TryCancel`, [`NetworkInspector.BaseApp.Core/Commands/Base/JobCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/JobCommands.cs) `JobCommandHandlers.CancelAsync`
- **REQ-JOBS-FAILURE** — A job whose work throws shall end `failed` with a one-line reason and never end the process.
  - **Done when:** A job throws `IOException("disk full")`; it shows `failed: IOException: disk full` and the application
    keeps running.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Jobs/JobManager.cs`](../../NetworkInspector.Jobs/JobManager.cs) `JobManager._End`
- **REQ-JOBS-RETENTION** — The system shall keep ended jobs up to a limit, removing the oldest ended first and never a
    pending or running one; ended jobs can be removed one by one or all at once.
  - **Done when:** With the limit at 3, five jobs end; the list holds the newest three ended jobs; a running job stays
    while the limit is full.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Jobs/JobManager.cs`](../../NetworkInspector.Jobs/JobManager.cs) `JobManager._Retire`, `JobManager.TryRemove`, `JobManager.RemoveEnded`
- **REQ-JOBS-STOP-ALL** — On shutdown the system shall cancel all jobs and wait for them up to a time limit, then
    continue the shutdown, reporting jobs that did not end.
  - **Done when:** A job that ignores cancellation is running at exit; the application exits after the wait limit and the
    log names the job.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/CoreComposition.cs`](../../NetworkInspector.BaseApp.Core/CoreComposition.cs) `CoreComposition.DisposeAsync`
- **REQ-JOBS-PAGE-ITEMS** — The system shall offer the base page Jobs: pending and running jobs first, then ended ones
    newest first, each as an entry with `kind · name`, the instance badge, the state as stripe and word, progress as a
    bar with percent or, without a total, a pulse with `no total` and a tooltip, the job's status text (the failure
    reason when it failed), the duration, and Cancel and Remove as actions of its menu whose tooltips state the consequence and, when
    disabled, the reason; its head shall carry a hint line and Clear ended; the details shall show description, owner,
    created, started, ended, count, rate, and failure reason; an empty list shall say what appears there; the Jobs entry
    of the page rail shows the number of running jobs.
  - **Done when:** The user starts the sample's demo job, sees `1` on the Jobs rail entry, opens Jobs, and sees the
    entry with its kind and name, the badge of its counter, `running`, a growing bar, and its status text; hovering
    Cancel in the entry's menu reads that the partial result is dropped; the user cancels and sees `cancelled`; Remove is then enabled and
    removes the entry; a job without a total shows `no total`; with no jobs the page says what appears there.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/JobsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/JobsPage.razor.cs) `JobsPage.RowMenuOf`, [`NetworkInspector.BaseApp/Lists/EntryView.cs`](../../NetworkInspector.BaseApp/Lists/EntryView.cs) `EntryProgress`
- **REQ-JOBS-COMMANDS** — The system shall offer list, read, cancel, remove, and clear ended jobs as commands on every
    surface.
  - **Done when:** An agent lists jobs over MCP, cancels the demo job, and reads it as `cancelled`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/Base/JobCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/JobCommands.cs) `JobCommandHandlers`
- **REQ-JOBS-SESSIONS** — Network Inspector's sessions shall run their jobs through the jobs library with unchanged
    session behavior (stack binding, restart policy, shutdown).
  - **Done when:** The sessions test suite passes with sessions using the jobs library, and a session export reports its
    progress through the job.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Sessions/src/Jobs/Job.cs`](../../NetworkInspector.Sessions/src/Jobs/Job.cs) `Job.TryStart`

## Retired

- **REQ-JOBS-PAGE-ENTRIES** — The system shall offer the base page Jobs: pending and running jobs first, then ended ones
    newest first, each as an entry with `kind · name`, the instance badge, the state as stripe and word, progress as a
    bar with percent or, without a total, a pulse with `no total` and a tooltip, the job's status text (the failure
    reason when it failed), the duration, and Cancel and Remove as tools whose tooltips state the consequence and, when
    disabled, the reason; its head shall carry a hint line and Clear ended; the details shall show description, owner,
    created, started, ended, count, rate, and failure reason; an empty list shall say what appears there; the Jobs entry
    of the page rail shows the number of running jobs.
  - **State:** retired · **Replaced by:** REQ-JOBS-PAGE-ITEMS · **Why:** owner feedback at Gate B (2026-11-25): actions move into the entry's menu (REQ-UI-ENTRY-ACTIONS-ONCE)
- **REQ-JOBS-PAGE** — The system shall offer the base page Jobs: running jobs first, then ended ones newest first, each
    with name, owner, state, progress, rate, duration, and a Stop control; the Jobs entry of the page rail shows the
    number of running jobs.
  - **State:** retired · **Replaced by:** REQ-JOBS-PAGE-ENTRIES · **Why:** the owner wants entries with kind, instance,
    status text, and Cancel and Remove in each entry; owner and rate move into the details (2026-11-20).
