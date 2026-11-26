# Doc

What an application developer, a plugin author, and an agent read to use the base.

### Doc

- **REQ-DOC-README** — Each base package shall have a README with a quickstart whose code is compiled and run by tests;
    the web package README shall explain the concepts (identity, commands, pages, widgets, popups, plugins, licenses,
    texts) and what the base does not do.
  - **Done when:** A developer follows the web package README quickstart in an empty folder and sees the shell; the
    quickstart code is the body of a passing test.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/README.md`](../../NetworkInspector.BaseApp/README.md), [`NetworkInspector.BaseApp.Core/README.md`](../../NetworkInspector.BaseApp.Core/README.md), [`NetworkInspector.BaseApp.Desktop/README.md`](../../NetworkInspector.BaseApp.Desktop/README.md)
- **REQ-DOC-AGENTS** — The system shall ship an agent document with the connection ways, the tool set, the error codes,
    and worked calls that run as tests.
  - **Done when:** An agent reads `docs/agents.md`, connects over MCP as described, and every worked call of the document
    is the body of a passing test.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`docs/agents.md`](../../docs/agents.md) `agents.md`
- **REQ-DOC-LIMITS** — The system shall publish a register of every base limit with key, threat, default, range, and
    posture, generated from the limit declarations.
  - **Done when:** A test runs the register generator over `BaseAppLimits.All` and `JobsLimits.All` and finds one row
    per limit with key, threat, default, range, and posture; `docs/limits/base-app.md` is that generator's output.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/LimitRegister.cs`](../../NetworkInspector.BaseApp.Core/LimitRegister.cs) `LimitRegister.Render`, [`NetworkInspector.BaseApp.LimitRegisterTool/Program.cs`](../../NetworkInspector.BaseApp.LimitRegisterTool/Program.cs)
- **REQ-DOC-DEBUGGING** — The system shall document how an application or plugin developer finds the cause of a fault:
    where messages, the log file, the diagnostic log level, the command log, journal and replay, the UI state read, page
    and widget fault cards, and plugin faults show, with one worked example per fault kind whose commands run as tests.
  - **Done when:** A developer follows the guide for the test plugin's failing page and finds the exception in the log
    file; every command of the guide is the body of a passing test.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`docs/guides/debugging.md`](../../docs/guides/debugging.md) `debugging.md`
- **REQ-DOC-PLUGINS** — The system shall document how an application defines plugin kinds and how a plugin author writes,
    builds, and ships a plugin with its license inventory.
  - **Done when:** A developer follows the plugin guide, builds the sample plugin from it, configures its folder, and sees
    it on the Plugins page with its licenses.
  - **State:** active · **Met:** ✅
  - **Proof:** demo — following a guide is a person's walk; the guide's snippets are compiled by tests. The owner accepted
    the guide on `PluginGuideTests` (the guide's plugin builds, loads, and lists its licenses); the newcomer's walk follows
    separately, and a step a reader cannot follow reopens this entry.
  - **Built in:** [`docs/plugins/guide.md`](../../docs/plugins/guide.md) § 14, [`samples/Sample.Application.Plugin`](../../samples/Sample.Application.Plugin)
