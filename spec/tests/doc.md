# Tests — Doc

Cards that prove the documents developers, plugin authors, and agents read; snippets are test bodies that the documents
embed with a `Sync:` comment, and no test reads a Markdown file.

### TEST-DOC-README

- **Proves:** REQ-DOC-README
- **Class:** happy
- **Layer:** integration
- **Content:** The web package README quickstart (`BaseApplication.CreateBuilder`, an `ApplicationIdentity`, one page,
    `Build().RunAsync()`) is the body of a test that runs it in process with `--no-browser`, a free port, and a
    temporary settings folder; each other base package's quickstart is the body of one test in that package's test
    project. The web test requests `/` and gets HTTP 200 with the shell element and the identity's display name, and
    every quickstart test passes. Catches README code that no longer compiles or runs and a quickstart that does not
    reach the shell.
- **Out:** the person's walk in an empty folder with the packed packages: Step 30 acceptance; the concept section and
    the list of what the base does not do are prose, checked by the Step 30 review (no test reads Markdown); the
    `Licensing.Build` quickstart is project XML, built by the `LicensedApp` fixture test.
- **State:** active · **Status:** ✅

### TEST-DOC-AGENTS

- **Proves:** REQ-DOC-AGENTS
- **Class:** happy
- **Layer:** integration
- **Content:** The sample host runs in process with the token requirement on. Each worked call of the agent document is the
    body of one test: connect to `/mcp` with the token as described, `search_commands("counter", 5)`,
    `describe_command("sample.counter.add")`, `run_command("app.status")`, a `run_command` with an unknown parameter that
    answers `InvalidParameters`, `read_licenses()`, the matching REST call `POST /api/commands/app.status`, and
    `sample run app.status --json --token-stdin` with the token piped in, exit code 0. Every call answers what the document shows. Catches a document whose
    connection steps, tool names, or error codes drifted from the host.
- **Out:** MCP over standard streams (`--mcp-stdio`) needs a child process: TEST-AGENT-MCP.
- **State:** active · **Status:** ✅

### TEST-DOC-LIMITS

- **Proves:** REQ-DOC-LIMITS
- **Class:** happy
- **Layer:** unit
- **Content:** The register generator renders `BaseAppLimits.All` and `JobsLimits.All`. Its output has one row per
    declaration, 32 rows, each with the declaration's key, threat, default, range, and posture texts, and rendering twice
    gives the same text. Catches a limit added to the code but missing from the register and a register written by hand.
- **Out:** comparison with the published `docs/limits/base-app.md`: the owner rule forbids tests that read Markdown; the
    file is written only by the generator in Step 30 and its freshness is checked by the Step 30 review.
- **State:** active · **Status:** ✅

### TEST-DOC-DEBUGGING

- **Proves:** REQ-DOC-DEBUGGING
- **Class:** happy
- **Layer:** integration
- **Content:** The sample runs with the failing-page test plugin. The test runs, in the guide's order, the guide's commands
    for each fault kind: read the messages and find the page fault's Error, read the log file path from the status and
    find the exception text in that file, set the log level to diagnostic and see diagnostic lines, read the command log
    and replay a journal of two commands, read `ui.state` and find the open page, and read the plugin list with the fault
    count. Each command answers as the guide states. The guide and the test hold the same commands, marked with `Sync:`
    at both ends. Catches a guide whose steps no longer find the cause.
- **Out:** the guide's prose: reviewed, because no test reads Markdown (owner rule).
- **State:** active · **Status:** ✅

### TEST-DOC-PLUGINS

- **Proves:** REQ-DOC-PLUGINS
- **Class:** happy
- **Layer:** integration
- **Content:** The plugin guide's code is the source of `samples/Sample.Application.Plugin`; the test carries the slow
    marker. The test runs `dotnet build samples/Sample.Application.Plugin -c Release`, starts the sample host in process
    with `plugins.paths` set to the build output, and runs `plugins.list`. The build succeeds and the list holds the
    plugin with its name, version, kind `sample`, and license rows for the plugin and its private dependency. Catches a
    guide whose plugin no longer builds, loads, or shows its licenses.
- **Out:** the person's walk through the guide and the Plugins page: a newcomer's demo that follows separately, as the
    requirement's Proof says.
- **State:** active · **Status:** ✅
