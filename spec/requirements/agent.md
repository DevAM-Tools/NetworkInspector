# Agent

An agent uses the application completely: every function of the UI is reachable over REST, MCP, and the command line,
with the same names, parameters, and errors.

## User stories

- As an agent, I search the command catalog, read a command's parameter schema, and run it, so that I can drive the
    application without reading its source. → REQ-AGENT-MCP, REQ-AGENT-REST
- As an end user, I switch on the access token so that other local programs cannot drive my application without it.
    → REQ-AGENT-TOKEN

### Agent

- **REQ-AGENT-SAME-READS** — Every read the UI shows shall be readable on every agent surface with the same fields and
    values; long reads shall be paged with an opaque cursor and bounded by row and byte limits; an invalid cursor shall
    answer `InvalidParameters`.
  - **Done when:** An agent pages the messages list over REST and over MCP with `agent.pageRows` set to 2 and gets the same rows
    in the same order as the Messages page; a changed cursor answers `InvalidParameters` naming `cursor`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Agents/AgentCommandRunner.cs`](../../NetworkInspector.BaseApp/Agents/AgentCommandRunner.cs) `AgentCommandRunner.RunAsync`, [`NetworkInspector.BaseApp.Core/Commands/ReadPaging.cs`](../../NetworkInspector.BaseApp.Core/Commands/ReadPaging.cs) `ReadPaging.TryPage`
- **REQ-AGENT-REST** — The system shall offer REST under `/api/` with a generated OpenAPI document that matches the
    command catalog: catalog, describe, run, and status operations; JSON error bodies with the error code and sentence;
    HTTP status per error code; `Cache-Control: no-store`; 405 with `Allow`; 415 for a non-JSON body; no CORS headers.
  - **Done when:** An agent fetches `/api/openapi.json`, validates it as OpenAPI 3.1, finds the operation for
    `sample.counter.add` with its parameter schema, and runs it; a PUT on the command path answers 405 with `Allow: GET, POST`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Agents/Rest/RestEndpoints.cs`](../../NetworkInspector.BaseApp/Agents/Rest/RestEndpoints.cs) `RestEndpoints.Map`, [`NetworkInspector.BaseApp/Agents/Rest/OpenApiDocumentWriter.cs`](../../NetworkInspector.BaseApp/Agents/Rest/OpenApiDocumentWriter.cs) `OpenApiDocumentWriter.Build`, [`NetworkInspector.BaseApp/Agents/Rest/RestAnswers.cs`](../../NetworkInspector.BaseApp/Agents/Rest/RestAnswers.cs) `RestAnswers.WriteAsync`
- **REQ-AGENT-MCP** — The system shall offer MCP over standard streams and over loopback HTTP with a small fixed tool
    set (search commands, describe command, run command, read status, read licenses, accept licenses); a failed call shall
    be an error result carrying the error code and sentence; standard output of a stdio session shall carry protocol
    messages only.
  - **Done when:** An MCP client connects over stdio, searches `counter`, describes and runs `sample.counter.add`, and
    sees the result; a plugin writing to the console during that session leaves the protocol stream intact.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Agents/Mcp/AgentTools.cs`](../../NetworkInspector.BaseApp/Agents/Mcp/AgentTools.cs) `AgentTools.CallAsync`, [`NetworkInspector.BaseApp/Agents/Mcp/McpStdioSession.cs`](../../NetworkInspector.BaseApp/Agents/Mcp/McpStdioSession.cs) `McpStdioSession.RunAsync`, [`NetworkInspector.BaseApp/Hosting/WebHost.cs`](../../NetworkInspector.BaseApp/Hosting/WebHost.cs) `WebHost._Build`
- **REQ-AGENT-CLI** — The application executable shall offer `run <command>` with parameters from `--param name=value` or
    `--params-file`, `help [command]`, `--json`, `--yes` for confirm, `--dry-run`, and exit codes 0 (done), 1 (understood
    but failed, including `LicenseNotAccepted`), 2 (usage error); only the result goes to standard output.
  - **Done when:** `sample run sample.counter.add --param amount=2 --json` prints one JSON object and exits 0; an unknown
    option exits 2 with the usage line on standard error.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/VerbRunner.cs`](../../NetworkInspector.BaseApp/Hosting/VerbRunner.cs) `VerbRunner.RunAsync`, [`NetworkInspector.BaseApp/Hosting/VerbLineParser.cs`](../../NetworkInspector.BaseApp/Hosting/VerbLineParser.cs) `VerbLineParser.Parse`
- **REQ-AGENT-CLI-ATTACH** — A command-line call shall attach to the running instance of the same application and
    settings folder when exactly one runs, else run standalone; `--attach` and `--standalone` shall force a mode; a
    standalone call of a command that needs a running application shall answer `InvalidState` saying so; an attach to an
    application that requires the token shall read the token from standard input (`--token-stdin`), never from an
    argument or an environment variable, and the attach record shall hold no token.
  - **Done when:** With the sample running, `sample run sample.counter.add` changes the counter shown in the window;
    with nothing running, `--attach` exits 1 with `No running Sample Application found`; with the token on, the same
    call without `--token-stdin` exits 1 with `Access token required: pass it on standard input with --token-stdin`
    and with the token piped in changes the counter.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/AttachRecords.cs`](../../NetworkInspector.BaseApp/Hosting/AttachRecords.cs) `AttachRecords.FindLive`, [`NetworkInspector.BaseApp/Hosting/VerbChannels.cs`](../../NetworkInspector.BaseApp/Hosting/VerbChannels.cs) `AttachedChannel`
- **REQ-AGENT-LOOPBACK** — The system shall listen on the loopback address only and refuse, before reading the request
    body, any HTTP request whose `Host` is not the loopback address and port, or whose `Origin` is present and not the
    application's own address.
  - **Done when:** A request with `Host: evil.example` answers 400 and one with `Origin: http://evil.example` answers 403;
    in both cases the handler did not read the body.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Access/LoopbackGuardMiddleware.cs`](../../NetworkInspector.BaseApp/Access/LoopbackGuardMiddleware.cs) `LoopbackGuardMiddleware.InvokeAsync`, [`NetworkInspector.BaseApp/Hosting/WebHost.cs`](../../NetworkInspector.BaseApp/Hosting/WebHost.cs) `WebHost.StartAsync`
- **REQ-AGENT-HTTP-LIMITS** — The system shall bound HTTP agent traffic by request size, request time, and connection
    limits; when the connection limit is full a further client shall wait up to the wait limit and then get 503 with the
    hit sentence.
  - **Done when:** With the connection limit set to 1, a second client waits and gets 503 naming
    `agent.connections` after the wait limit; a body above the size limit gets 413 naming its limit.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Agents/AgentLimitsMiddleware.cs`](../../NetworkInspector.BaseApp/Agents/AgentLimitsMiddleware.cs) `AgentLimitsMiddleware.InvokeAsync`, [`NetworkInspector.BaseApp/Agents/AgentSlots.cs`](../../NetworkInspector.BaseApp/Agents/AgentSlots.cs) `AgentSlots.EnterAsync`
- **REQ-AGENT-CLIENTS** — The system shall list the connected agent clients: each open HTTP connection that has carried
    an agent request and each standard-streams session, with surface (REST, MCP, or command line), client name as the
    client states it, connected since, last request, and requests served; the agent card of the Welcome page shall show
    the list; agents shall read the same list; a client shall leave the list when its connection closes. The list
    shall hold at most `agent.clientsListed` clients (a limit); a client over it shall be served but not listed, counted
    as unlisted in the status and the list, and the hit shall be reported once as a Warning naming the limit.
  - **Done when:** Two REST clients and one MCP client connect; the agent card on Welcome lists each with surface, name,
    and times; an agent reads the same three rows over REST; after one client closes its connection the card lists two.
    With `agent.clientsListed` at 2, a third client is served, not listed, and counted as 1 unlisted.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Agents/AgentClients.cs`](../../NetworkInspector.BaseApp/Agents/AgentClients.cs) `AgentClients.Touch`, [`NetworkInspector.BaseApp/Components/Pages/WelcomePage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/WelcomePage.razor.cs) `WelcomePage` (agent card)
- **REQ-AGENT-TOKEN** — The system shall offer one setting `Require access token`, off by default; when on, every HTTP
    request (UI, REST, MCP) without the token of this run shall be refused with 401; the token shall be random, held in
    memory only, and never written to any file; it shall be written to standard output when the check starts and again
    when it is rotated, shown masked with Show, Copy, and Rotate on the Settings page, and never appear in logs,
    messages, the command log, the journal, attach records, or error texts.
  - **Done when:** With the setting on, the standard output of the start holds one line with the token; a REST call
    without the token answers 401 and with the bearer token answers 200; the user's own window keeps working; after
    Rotate the old token answers 401 and standard output holds the new token; after a restart the old token answers 401;
    a search of every file below the settings folder, the attach record folder, and the log files finds no token.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Access/AccessToken.cs`](../../NetworkInspector.BaseApp/Access/AccessToken.cs) `AccessToken`; [`NetworkInspector.BaseApp/Components/Pages/Settings/TokenRow.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/TokenRow.razor.cs) `TokenRow`
- **REQ-AGENT-START-LINK** — The system shall let the browser and desktop windows the application opens itself enter
    without typing the token, through a start link that works once and expires after a time limit; the link shall carry a
    one-time key, not the token, and the window shall keep its entry through a session cookie that is not the token and
    ends with the run.
  - **Done when:** With the token on, the sample opens the browser and the user sees the shell; opening the same start
    link again shows the access page; the cookie value differs from the token, and after a restart the cookie shows the
    access page.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Access/StartLinks.cs`](../../NetworkInspector.BaseApp/Access/StartLinks.cs) `StartLinks.TryConsume`, [`NetworkInspector.BaseApp/Access/AccessGateMiddleware.cs`](../../NetworkInspector.BaseApp/Access/AccessGateMiddleware.cs) `AccessGateMiddleware.InvokeAsync`
- **REQ-AGENT-UNTRUSTED** — Text an agent reads that came from files, plugins, or other clients shall be marked as
    untrusted content in agent answers.
  - **Done when:** An agent reads a message emitted by a plugin and the answer marks the text field as untrusted.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/UntrustedMarks.cs`](../../NetworkInspector.BaseApp.Core/Commands/UntrustedMarks.cs) `UntrustedMarks.Apply`, [`NetworkInspector.BaseApp/Agents/AgentClients.cs`](../../NetworkInspector.BaseApp/Agents/AgentClients.cs) `AgentClients.CleanName`
