# Command

Every input that changes or reads application state, from a window, an agent, the command line, a plugin, or a replay,
is a command and passes one pipeline. That gives one place for checks, logging, tracing, and replay.

## User stories

- As an application developer, I declare a command once with typed parameters and a result, so that the UI, REST, MCP,
    and the command line all offer it. → REQ-CMD-ONE-DEFINITION
- As a developer hunting a bug, I record the commands of a session and replay them into a fresh start, so that I can
    reproduce what a user did. → REQ-CMD-JOURNAL, REQ-CMD-REPLAY

### Command

- **REQ-CMD-ONE-DEFINITION** — The system shall let a command be declared once (name, description, typed parameters,
    typed result, read-only or changing, destructive with dry run, examples) and offer it on the UI, REST, MCP, and the
    command line from that one declaration; a destructive declaration without dry run shall be refused at start.
  - **Done when:** The sample's command `sample.counter.add` appears in the REST catalog, the MCP command search, and
    `sample help sample.counter.add` with the same parameters, and its UI button submits it.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/CommandRegistry.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandRegistry.cs) `CommandRegistry`, [`NetworkInspector.BaseApp/Agents/Rest/OpenApiDocumentWriter.cs`](../../NetworkInspector.BaseApp/Agents/Rest/OpenApiDocumentWriter.cs) `OpenApiDocumentWriter.Build`
- **REQ-CMD-ONE-PIPELINE** — The system shall run every command from every origin (ui, rest, mcp, cli, plugin, replay)
    through one pipeline that checks, in this order: known name, origin allowed, license gate, parameters, target, confirm
    for destructive commands; then runs it, and logs the outcome.
  - **Done when:** The same invalid call made from REST, MCP, the command line, and the UI gives the same error code and
    sentence, and each call is one entry in the command log with its origin.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs) `CommandPipeline.RunJsonAsync`, [`NetworkInspector.BaseApp/Agents/AgentCommandRunner.cs`](../../NetworkInspector.BaseApp/Agents/AgentCommandRunner.cs) `AgentCommandRunner.RunAsync`
- **REQ-CMD-TARGETS** — The system shall run commands of one target instance one after another and commands of different
    targets in parallel; targets are application-defined kinds with instances that come and go; a command for an ended
    instance shall answer `NotFound`; the queue per target shall be a limit.
  - **Done when:** Two slow commands for target `counter:1` finish one after another while a command for `counter:2`
    finishes in between; a command for a removed instance gets `NotFound`; the 1,001st queued command gets
    `LimitExceeded` naming the limit.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/CommandQueues.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandQueues.cs) `CommandQueues`, `SerialQueue`, [`NetworkInspector.BaseApp.Core/Commands/Targets.cs`](../../NetworkInspector.BaseApp.Core/Commands/Targets.cs) `TargetRegistry`, [`NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs) `CommandPipeline`
- **REQ-CMD-STRICT** — The system shall refuse an unknown parameter, a missing or blank required parameter, a wrong
    kind, or a value outside a closed choice with `InvalidParameters` naming the parameter and the allowed values; an
    unknown id with `NotFound`; a command that does not fit the current state with `InvalidState`.
  - **Done when:** An agent sends `{"amount": 1, "colour": "x"}` to `sample.counter.add` and gets `InvalidParameters`
    naming `colour` and listing `amount`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/StrictParameters.cs`](../../NetworkInspector.BaseApp.Core/Commands/StrictParameters.cs) `StrictParameters.TryRead`, [`NetworkInspector.BaseApp/Agents/Rest/RestCommands.cs`](../../NetworkInspector.BaseApp/Agents/Rest/RestCommands.cs) `RestCommands.RunFromRequestAsync`
- **REQ-CMD-ERRORS** — Every failed command shall answer one of the codes `UnknownCommand`, `InvalidParameters`,
    `InvalidState`, `NotFound`, `NotAllowed`, `LicenseNotAccepted`, `LimitExceeded`, `Cancelled`, `Failed` with one
    English sentence that says how to fix the call; no answer on any surface shall carry a stack trace, a file path of the
    application, or an internal type name.
  - **Done when:** A handler that throws an exception with a path in its message gives `Failed` with
    `sample.counter.fail failed: see the Messages page`, and the REST body contains no stack trace and no path.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs) `CommandPipeline.RunJsonAsync`, [`NetworkInspector.BaseApp/Agents/Rest/RestAnswers.cs`](../../NetworkInspector.BaseApp/Agents/Rest/RestAnswers.cs) `RestAnswers.WriteErrorAsync`
- **REQ-CMD-ORIGIN-POLICY** — The system shall let an application mark a command as not available to named origins; such
    a call shall answer `NotAllowed` naming the command, the origin, and where it can be done.
  - **Done when:** `access.token.rotate` called over REST answers `NotAllowed` with `… can only be done in the
    application window or on the command line`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs) `CommandPipeline._TryRefuseEarly`, [`NetworkInspector.BaseApp/Access/AccessCommands.cs`](../../NetworkInspector.BaseApp/Access/AccessCommands.cs) `AccessCommands.Rotate`
- **REQ-CMD-UI-PARITY** — Every state change a user can make in the UI shall be a command an agent can run; transient
    view state (hover, scroll, an unfinished drag, an open tooltip) shall never become a command; a finished gesture
    shall be exactly one command.
  - **Done when:** A test lists the UI controls of the base pages and finds a command for each; a drag of a widget gives
    one `dashboard.move` entry in the command log and no entries while dragging.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/ShellCommands.cs`](../../NetworkInspector.BaseApp/Components/Shell/ShellCommands.cs) `ShellCommands`, [`NetworkInspector.BaseApp/Dashboard/DashboardBridge.cs`](../../NetworkInspector.BaseApp/Dashboard/DashboardBridge.cs) `DashboardBridge`
- **REQ-CMD-AGENT-SAFE** — No command shall ask back; a destructive command shall need `confirm` from agents and the
    command line and shall offer a dry run that reports what it would do and changes nothing.
  - **Done when:** `profiles.delete` over REST without `confirm` answers `InvalidParameters` naming `confirm`; with
    `dryRun` it answers what would be deleted and the profile still exists.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs) `CommandPipeline.RunJsonAsync`, [`NetworkInspector.BaseApp/Agents/Rest/RestCommands.cs`](../../NetworkInspector.BaseApp/Agents/Rest/RestCommands.cs) `RestCommands.RunFromRequestAsync`
- **REQ-CMD-LOG** — The system shall record every command call, refused, cancelled, and failed ones included, with
    sequence number, time, origin, target, name, outcome, duration, and parameters as compact JSON without secrets,
    bounded by an entry-count and an entry-size limit, and show it live, newest first, on the base page Commands.
  - **Done when:** The user adds to the counter, opens Commands, and sees the entry on top with origin `ui` and outcome
    `ok`; the sample command `sample.secret.set` shows its parameters as `{"secret":"***"}`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/CommandLog.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandLog.cs) `CommandLog.Read`, [`NetworkInspector.BaseApp/Components/Pages/CommandsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/CommandsPage.razor.cs) `CommandsPage`
- **REQ-CMD-PAGE-CALLS** — The Commands page shall show each logged call as an entry (narrows REQ-CMD-LOG): the outcome as
    stripe and word, with the error code when it failed; then time, name, the origin as its word in a fixed colour of its own (the same on the filter chip), the target as instance badge, and the
    duration; its details shall show the parameters as a structure, one property per line, nested values indented and
    foldable by pointer and by keyboard, names and values told apart by colour, with a Copy tool that copies them as
    JSON; parameters the log
    shortened shall carry a mark with the kept and the original size and that the command ran with its full parameters,
    and agents shall read the same mark; the head shall carry a hint line with the entry-count and entry-size limits and
    the current count.
  - **Done when:** The user adds to the counter and sees the entry on top with the stripe and word `ok` and the origin
    `ui` in a colour that differs from that of `rest`; a refused call shows `refused` with `InvalidParameters` as stripe and word; the user opens the
    details of a call with nested parameters, folds one object, and Copy puts the complete JSON on the clipboard; a call
    with 10 KiB of parameters shows `shortened · 4 KiB of 10 KiB kept` and the sentence about the full run, and
    `commands.log` returns it as shortened with the original size; the hint names `1,000` entries, `4 KiB`, and the
    current count.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/CommandsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/CommandsPage.razor.cs) `CommandsPage.OriginColor`; [`NetworkInspector.BaseApp/Lists/EntryView.cs`](../../NetworkInspector.BaseApp/Lists/EntryView.cs) `EntryView.FactColors`; [`NetworkInspector.BaseApp/Components/Shared/NarrowBar.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/NarrowBar.razor.cs) `NarrowChoice.Color`
- **REQ-CMD-JOURNAL** — The system shall, when the journal setting is on (off by default), write every accepted changing
    command as one JSON line to a journal file below the settings folder, bounded by size and file-count limits, without
    secrets; a replay is written as the commands it ran, not as `journal.replay`.
  - **Done when:** The user turns the journal on, adds to the counter twice, and the journal file holds two lines with
    name `sample.counter.add` and the parameters.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/CommandJournal.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandJournal.cs) `CommandJournal.WriteAsync`, [`CommandPipeline.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs) `CommandPipeline._JournalAsync`
- **REQ-CMD-REPLAY** — The system shall replay a journal file on request through the same pipeline with origin `replay`,
    in recorded order, stopping at the first refused command and reporting how many commands ran and which one stopped
    it.
  - **Done when:** A fresh start replays the journal of the previous story; the counter shows 2 and the replay result
    reads `2 of 2 commands replayed`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/CommandJournal.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandJournal.cs) `CommandJournal.ReplayAsync`

## Retired

- **REQ-CMD-PAGE-ROWS** — The Commands page shall show each logged call as an entry (narrows REQ-CMD-LOG): the outcome as
    stripe and word, with the error code when it failed; then time, name, origin, the target as instance badge, and the
    duration; its details shall show the parameters as a structure, one property per line, nested values indented and
    foldable by pointer and by keyboard, names and values told apart by colour, with a Copy tool that copies them as
    JSON; parameters the log
    shortened shall carry a mark with the kept and the original size and that the command ran with its full parameters,
    and agents shall read the same mark; the head shall carry a hint line with the entry-count and entry-size limits and
    the current count.
  - **State:** retired · **Replaced by:** REQ-CMD-PAGE-CALLS · **Why:** owner feedback at Gate B (2026-11-25): each origin gets its own colour
- **REQ-CMD-PAGE-ENTRIES** — The Commands page shall show each logged call as an entry (narrows REQ-CMD-LOG): time,
    origin as stripe and word, the target as instance badge, the outcome with the error code when it failed, the name,
    and the duration; the entry shall fold out its parameters formatted, with a Copy tool; parameters the log shortened
    shall carry a mark with the kept and the original size and that the command ran with its full parameters, and agents
    shall read the same mark; the head shall carry a hint line with the entry-count and entry-size limits and the
    current count.
  - **State:** retired · **Replaced by:** REQ-CMD-PAGE-ROWS · **Why:** the outcome becomes the stripe and word like the state on Jobs and Messages, and the parameters move into the details as a structure (owner, 2026-11-24).
