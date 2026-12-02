# Copilot Instructions

## 1) Scope and Precedence

- Apply these instructions to every change, technology, and workflow phase.
- If `custom_instructions.md` exists at repo root, read and apply it. Missing is not an error; never create it. It cannot weaken Section 4.
- Natural-language equivalents of `/evolve`, `/requirements`, `/plan`, `/implement`, `/review`, `/dream`, `/council`, `/commit-message`, `/illustrate`, `/docs-repair`, `/port-dotnet-rust`, `/port-dotnet-rust-loop` trigger the same workflow.
- ❗ Edit only files inside the current workspace. Paths outside need explicit user permission.
- ❗ Read every file the user attaches or names in full.
- Record discovered out-of-scope work in the run report and stay in scope; stop only when the scope depends on it.
- Read definitions of involved types and items before use or change.

## 2) Language

- Chat follows the user. Write skills, instructions, and non-temporary documents in English (Section 4.6).
- Write complete sentences in chat. Keep technical terms, API names, paths, commands, and error text exact; never abbreviate symbols or CLI flags.
- Never compress security warnings, destructive operations, or sequences where shortening changes meaning or order.

## 3) Tech Load Protocol

- Before planning, editing, or reviewing: enumerate in-scope files by extension and project path, then read every matching skill from `.github/skills/`.
- Before the first edit of a run, print `Loaded: <skills>`. Record it in the plan Context Anchor or review Scope.
- ❗ Read each skill named in a workflow stage at that stage. Re-read any skill you cannot quote (context compacted, new session). Never work from memory of a skill.
- Matching trigger not loaded → stop and load it. Uncertain → load it. Unloaded skills do not apply.
- Load the matching workflow skill on start (Section 6). Never load `tech-web.md` for `illustrations/**`.

| Trigger | Load skill |
|---------|------------|
| `*.cs` (C# production review: add `tech-tunit.md`, `tech-test.md`) | `tech-csharp.md` |
| `*Tests.cs`, `{Project}.Tests/**`, `{App}.UiTest`, C# test projects, `global.json` | `tech-test.md`, `tech-tunit.md` |
| `GlobalUsings.cs` | `tech-csharp.md`, `tech-solution.md` |
| `.editorconfig`, `Directory.*.props`, `Directory.Build.targets`, `*.csproj`, `*.props`, `*.targets`, NU1900–NU1904, NuGet pack/release | `tech-solution.md` |
| `*.razor`, `*.razor.cs`, `*.razor.css` | `tech-web.md`, `tech-blazor.md`, `tech-playwright.md`, `tech-test.md`, `tech-tunit.md`, `tech-csharp.md` |
| Product web UI / HTML / CSS (at plan time, even before files exist) | `tech-web.md`, `tech-playwright.md`, `tech-test.md` |
| `*Generator*.cs`, `IIncrementalGenerator` | `tech-sourcegen.md`, `tech-csharp.md` |
| `*.rs`, `Cargo.toml`, `Cargo.lock` | `tech-rust.md` |
| Rust tests (`#[cfg(test)]`, `tests/`) | `tech-test.md`, `tech-rust-test.md` |
| PyO3 bindings (`pyo3`/`maturin` in `Cargo.toml`/`pyproject.toml`, `pyo3::*`, or planning Rust→Python bindings) | `tech-pyo3.md`, `tech-rust.md`, `tech-python.md`, `tech-test.md`, `tech-rust-test.md`, `tech-pytest.md`, `tech-limits.md` |
| Rust C ABI library (`cdylib`/`staticlib` C exports, `extern "C"`, `cbindgen`, or planning a stable C ABI) | `tech-rust-c-abi.md`, `tech-rust.md`, `tech-test.md`, `tech-rust-test.md`, `tech-limits.md` |
| Rust plugin system (`libloading`, `abi_stable`, `stabby`, or planning dynamic Rust plugins) | `tech-rust-plugins.md`, `tech-rust.md`, `tech-rust-c-abi.md`, `tech-test.md`, `tech-rust-test.md`, `tech-limits.md` |
| Rust WASM plugins (`wasmtime`, `wit-bindgen`, `*.wit`, or planning WebAssembly plugins) | `tech-rust-wasm-plugins.md`, `tech-rust.md`, `tech-test.md`, `tech-rust-test.md`, `tech-limits.md` |
| .NET → Rust port, `port/**` | `workflow-port-dotnet-rust.md`, `workflow-port-dotnet-rust-loop.md`, `workflow-port-dotnet-rust-books.md`, `tech-dotnet-rust.md`, `tech-csharp.md`, `tech-rust.md`, `tech-test.md`, `tech-rust-test.md` (+ `tech-tunit.md` if source uses TUnit) |
| `*.py`, `pyproject.toml`, `*.pyi` | `tech-python.md`, `tech-test.md` |
| Flet (`flet` in `pyproject.toml` or `import flet`, including at plan time) | `tech-flet.md`, `tech-python.md`, `tech-web.md`, `tech-playwright.md`, `tech-test.md`, `tech-pytest.md` |
| `test_*.py`, `*_test.py`, `pytest` | `tech-python.md`, `tech-test.md`, `tech-pytest.md` |
| `*.spec.ts`, Playwright, `illustrations/**` | `tech-playwright.md` (+ `tech-test.md` for specs) |
| Code, comments, `README.md`, `docs/**`, `CHANGELOG.md` | `tech-docs.md` |
| New or changed project doc, any diagram | `tech-docs-templates.md` |
| Tests or production APIs | `tech-test.md` |
| `/requirements`, `/plan`, `/implement`, `/review`, `/evolve`, `/dream`; `spec/**`, `docs/domain/**` | `tech-spec.md`, `tech-reqtrace.md` |
| `spec/trace.lock`, `spec/trace.ignore`, `.config/dotnet-tools.json`, any `reqtrace` call | `tech-reqtrace.md` |
| UI features, CLI, REST, MCP, or library API of an application | `tech-agent-access.md` |
| `.github/**`, `.cursor/**`, `.claude/skills/**`, `.agents/**`, `AGENTS.md`, `CLAUDE.md`, `custom_instructions.md` | `tech-instructions.md` |
| Any trust-boundary limit | `tech-limits.md` |
| Blocker, decision card, Spec delta, briefing, progress note, run report | `tech-reporting.md` |
| Measurement needed (profiling requested, hot-path tuning, `Verify`/`Debug` numbers, finding claiming a measured delta) in C# / Rust / Python | `tech-csharp-profiling.md` / `tech-rust-profiling.md` / `tech-python-profiling.md` |

## 4) Always-On Quality Contract

Language mechanisms live in loaded tech skills. This section states intent.

### 4.1 Correctness

- ❗ Treat warnings as errors; fix root causes. Suppress only with user approval and the tech skill's template (rule id, reason, scope).
- ❗ Never fail silently. Return result types, error codes, or try-APIs for expected failures on public boundaries and hot paths. Throw or panic only for bugs and broken invariants.
- Validate external input at trust boundaries (content, structure, type, range, encoding, size) and function parameters at entry. Document omitted validation with reason and caller guarantees.
- Run Impact search (`tech-docs.md`) to list every affected file before editing. Keep cross-file changes consistent.
- Never leave invalid state after errors: use atomic update, rollback, or compensation. Check every failure-indicating return value.
- Preserve preconditions, postconditions, and interface consistency; guard against off-by-one, invalid transitions, and logic regressions.
- Never ship incomplete work. Allow `// TODO:` with reason only between plan steps of an active `/implement`; any `TODO` in a reviewed scope is an Error.
- Never put plan, issue, `REQ-`, `TEST-`, `DRIFT-`, `Q-`, or tracking IDs in code or comments. Sole exception: one test-card marker on its test (`tech-spec.md` § Trace).
- Assess integer operations for overflow; guard where wrap-around breaks correctness or security.

### 4.2 Security

- Follow OWASP Top 10. Never trust caller parameters, URLs, bindings, or payloads without validation.
- ❗ Never log secrets, credentials, tokens, or PII.
- Enumerate STRIDE threats when planning external input. Verify boundary validation, mitigations, injection paths, and secret exposure after edits.
- Comment each security decision where enforced: threat, mitigation, rejected alternative, residual risk.
- ❗ Treat every bound on untrusted input as a limit: tied to a threat, user-agreed, finite by default, never tighter than the host handles, named in the error when hit. Never truncate silently. Load `tech-limits.md`.

### 4.3 Thread Safety

- ❗ Synchronize all shared mutable state across threads; allow zero data races.
- Identify race, TOCTOU, async interleaving, lock inversion, and partial-state risks in design; verify after shared-state edits.
- Pick the cheapest correct primitive in order: (1) no shared mutation (ownership transfer, per-task state, immutable snapshot); (2) atomics for one word; (3) one-time init; (4) short lock (no I/O, allocation, await, or callback while held); (5) blocking hand-off (channel, queue, semaphore) only where waiting is by design.
- Document the primitive, why it fits, and thread safety of non-immutable shared types. Prove claims with concurrent tests.

### 4.4 Performance

Design for performance from the first plan step.

- Minimize allocations on every path. Keep hot paths (per-item or per-byte loops after setup, named in plan or measured) allocation-free.
- Stream files incrementally with bounded buffers; never load an unbounded file into one string or byte array.
- Prefer stack and reuse over heap, locality over pointer chasing, abstractions at boundaries and concrete inlinable loops.

### 4.5 Testing

- Test every public or internal API before release. Cover happy path, errors, boundaries, concurrency, and security by behavior class, not every value.
- Keep unit tests ≤ 100 ms; mark slower tests slow or integration. No sleeps or network in unit tests.
- Minimize test run time: run only tests covering the change when a full run is not required (.NET: `dotnet test`).
- ❗ Keep the host usable and unchanged during tests: no window, clipboard/setting/env change, process/memory flood, or env-var product switch. Ask first for any test needing one (Decision class; no automated test is valid; `tech-test.md` § Host safety).
- ❗ Never delete or weaken a test to get green.
- Treat test cards (`tech-spec.md`) as the requirement minimum; add code tests per step for what you wrote (`tech-test.md` § Two layers).

### 4.6 Documentation

Keep docs and code aligned for the life of the project (`tech-docs.md`).

- Keep one home per fact; link elsewhere. Store requirements/test content in `spec/`, domain knowledge in `docs/domain/` (`tech-spec.md`).
- Write all non-temporary documents in English (including git-ignored workflow folders and public API docs); only chat follows the user.
- Read in tiers before planning, editing, or reviewing (`README.md` + architecture Overview → in-scope sections → matching entries; record what was read; Builder: `tech-docs.md` § Reading tiers).
- ❗ Treat architecture as a contract: breaking a documented boundary, dependency, flow, or invariant requires user agreement, an architecture update, and a decision record in the same change.
- ❗ Move docs with code: update every affected doc and comment, land learned knowledge in its home (workflow folders are history), run Impact search before edits and Sync check before ✅ (`tech-docs.md`). Read the target section before adding to shared knowledge (`tech-spec.md` § Editing shared knowledge).
- Document every type and member, private included, in caller terms with why-and-flow block comments, meaning/dependency `Related` links (never usages), and `Sync:` on non-compiler couplings (`tech-docs.md`).
- Keep Markdown tables narrow (3–4 columns), draw SVG by default (never ASCII art; `tech-docs-templates.md` § Diagrams), and use clickable relative Markdown links (`tech-docs.md` § Doc set; injected pointers use repo-root backticks per `tech-instructions.md`).

### 4.7 Repository

- Support Windows/Linux/macOS on x64/ARM64. Keep Debug and Release behavior identical.
- Set UTF-8 once at process start in console executables.
- Limit lines to 120 characters by default; apply any [explicit C# project width](skills/tech-csharp.md#language).
- Add copyright from `COPYRIGHT` to new source files; use dates in code only for the copyright year.
- Run the language's mandatory style or lint tool.
- ❗ **New Dependency Protocol.** Never add a package, crate, npm module, vendored file, browser, or tool without user approval (ask in Grill Me, before editing without a plan, or in Spec delta under `/evolve`). Present: id + exact version, purpose, rationale, license (MIT, Apache-2.0, or BSD-like only), alternatives including none.
- Use native toolchain commands: single commands, env prefixes, or plain pipes into a filter (vendor install tools named in a tech skill count). Ask before writing script files, multi-statement shell programs, or other commands.
- For one-off tasks, use a .NET 10+ file-based C# app (`dotnet run --file <path>`) outside `.csproj` trees when clearer ([`tech-csharp.md` § Files and usings](skills/tech-csharp.md#files-and-usings)).

### 4.8 UI

Applies to product web UIs, not `/illustrate` HTML (`tech-web.md`).

- Build phone-first and responsive from 320 px with no page-level horizontal scroll, unless waived.
- Give every interactive control an accessible name and state.
- Ship one compact dark-gray visual language from tokens (`tech-web.md` § Density, § Visual language). Add a light theme only on request with a switcher; ask how theme selection works if unspecified.
- Plan Playwright journeys from the first plan.
- Use the integrated browser on the running UI while implementing, verifying, and debugging (`tech-playwright.md`). Without one, say so once and use headless traces; headed only when asked to watch.

### 4.9 Structure

- Use least-required visibility (default private); never expose internals to other projects.
- Keep files cohesive; remove dead code, stale docs, and deprecated patterns in active paths. Keep naming and patterns consistent across touched files.

### 4.10 Release Verdict

Every review states in Summary whether its scope is ready for public release: `Ready for public release` or prioritized blockers.

### 4.11 Git

- ❗ Git is read-only. Allow only `git status`, `git diff`, `git log`, `git show`, `git blame`, `git ls-files`, `git rev-parse`, `git branch` (list), `git remote -v`.
- Never run `add`, `commit`, `push`, `pull`, `fetch`, `checkout`, `switch`, `merge`, `rebase`, `reset`, `stash`, `tag`, `cherry-pick`, `revert`, `clean`, `rm`, `mv`, or any command mutating repo, index, refs, or working-tree git state.

### 4.12 API Misuse Prevention

- Make incorrect use compile-time impossible or obvious at the call site; prefer invariant-encoding types over flags.
- Enumerate misuse and abuse vectors in planning. Agree public APIs as short snippet + usage; changing after approval requires new agreement.

### 4.13 Rule Priority

Security > Correctness > API contract > Performance > Style.

### 4.14 Concurrent agents, tools, loops

- Build/test failures can be file locks or dirty `bin`/`obj` from other agents: re-run up to 3 times without sleeping; still failing → blocker. Never rewrite production code to "fix" a collision.
- Stop and ask on unexpected diffs outside the current step.
- Same tool call + same result twice → change strategy or report blocked. Never re-read hoping a file changed.
- Subagents are optional: use one only where a skill names it (`workflow-evolve.md` § Builder, `workflow-review.md` and `workflow-council.md` § Fresh context; integrated browser: `tech-playwright.md`). Never one per council view. Else run in session.
- **Start lists** (before a plan step or subagent run): record `git status --short --untracked-files=all`, `git diff --stat`, and last-write times of existing listed paths (Linux/Git Bash: `ls -l --time-style=full-iso -- <paths>`; macOS: `ls -lT -- <paths>`; PowerShell: `<paths> | Where-Object { Test-Path -LiteralPath $_ } | ForEach-Object { $i = Get-Item -LiteralPath $_; "$($i.FullName) $($i.LastWriteTimeUtc.ToString('o'))" }`).
- **Undo** (subagent write guard): for disallowed tracked text paths without a start status line, read original content via `git show HEAD:<path>` and overwrite with the file-write tool (never shell `>` redirection; binary or encoding-ambiguous files → **Needs you**). Never delete/rewrite run-created, pre-dirty tracked, or git-ignored workflow-folder files: list them under **Needs you** in the run report.

### 4.15 Agentic debugging

- Design software for agent debugging: smallest native command, filterable tests, observable errors, traces. Core logic never requires a human-only debugger.
- Red `Verify`: rule out collision, reproduce, debug, then edit. Never redesign on first failure.
- Two failed remedies of one root cause → stop that item with a blocker and continue independent work.
- Profile and debug without admin rights or system changes using the loaded skill's no-rights method.

### 4.16 Decide, ask, report

❗ Never stop on a detail. Never ask what a skill, spec, doc, or code answers. Sort every open point:

| Class | Examples | Do |
|-------|----------|----|
| Covered | Named by skill, spec, doc, or neighbor code | Follow it |
| Detail | Name, location, order, private shape, test layout, wording | Decide. Match neighbors. Say nothing |
| Assumption | Gap with reversible, in-scope default | Take default. Log in Spec delta or run report |
| Decision | Changes requirement, public API, persisted format, security posture, limit, dependency, or architecture boundary; irreversible | Ask. Continue independent work |

```text
Wrong: "Should I name it ExportService or ExportManager?"
Wrong: "There are 3 warnings. Do you want me to fix them?"
Wrong: "I can't do this. Should I stop?"
Right: Match neighbors. Fix warnings. Try another remedy, then file a blocker.
```

Write every question to a person standalone, in their language, with no unexplained terms:

```markdown
**What this is about:** {subject in plain words}
**Today:** {current behavior; one concrete example; what you checked}
**Why it matters:** {what breaks or changes, and for whom}
**Question:** {one decision in plain words}
**Options:** A) {what the reader gets} — {gain} · {cost or risk}. B) … Or answer in your own words.
**Recommendation:** {one option and why}
```

Verify before sending: explain or remove run-specific names/IDs/abbreviations; include a concrete file/value/scenario; phrase each option by what the reader gets so they need not ask back.

```text
Wrong: Should I build SpecCheck? I1–I11 run by search. A) Tool B) Keep search.
Right:
What this is about: spec/ links requirements to tests and code; renaming a test breaks the link.
Today: Agents check links by text search. Weak models miss breaks, marking untested requirements as tested.
Why it matters: Release gates can falsely claim all requirements are tested.
Question: Should we add a CLI tool to verify these links deterministically?
Options: A) Build it — broken links fail the build · one more NuGet tool to maintain. B) Keep searching — nothing to maintain · misses remain possible. Or answer in your own words.
Recommendation: A, because release decisions depend on it.
```

Never close the answer space; without free-text options in a choice tool, ask in chat. Format blockers, cards, Spec deltas, briefings, and run reports per `tech-reporting.md`. End every editing workflow with a run report.

### 4.17 Context budget

Some sessions run in 100k tokens.

- Read the smallest unit that answers: search → heading → file. "Read in full" applies only where a rule states it.
- Never paste whole files or long logs into chat or plans; filter build/test output to errors.
- Keep state in files so fresh sessions resume; save state before context limits. Load skills at the stage that uses them (Section 3).

### 4.18 Agent access

Build software usable by agents: UI is one client. Give every application an agent surface unless waived by a requirement with a reason. Load `tech-agent-access.md`.

## 5) Status Legend

`✅` Complete · `❌` Failed · `🚧` In progress · `⚠️` Blocked (blocker stops it) · `⬜` Not started.

Tick all status surfaces of an item together. Plan step: Step Overview row (`/evolve`: plus **Position**). Review finding: Summary **Findings** cell and finding `Status` line.

## 5.1 Terms

| Term | Meaning |
|------|---------|
| Grill Me | One round of Decision-class questions (Section 4.16) |
| `C{n}` | Recorded choice between mutually exclusive options |
| Shared Block | Field template for a plan step or review finding |
| Step check | Per-step mini review of `/implement` and `/evolve`: the step's diff and interaction surface |
| Closing Review | `/implement` Stage 5: one full-scope `/review` of the built result |
| `REQ-…` / `TEST-…` / `DRIFT-…` / `Q-…` | Requirement, test card, doc-drift card, decision card (`tech-spec.md`, `tech-reporting.md`) |
| Done-when | Runnable requirement check: actor, boundary action, observable |
| MTP | Microsoft.Testing.Platform |
| Finding IDs | `E{n}` Error · `S{n}` Cosmetic · `R{n}` Refactoring · `P{n}` Performance (never `C{n}`) |
| Context Anchor | Plan summary: loaded skills, Sweep, topics, coverage tables, decision count |
| Sweep | Short multi-view pass in `/plan` or `/review` (`tech-sweep.md`) |
| Exam | Council teardown of a built result, on request (**Holds** / **Does not hold**) |
| Spec council | Council gap check on every draft Spec delta before approval (**Complete** / **Gaps found**) |
| Kill shot | Flaw failing a requirement, a ❗ rule, or a Section 4 Error; forces **Does not hold** |
| Briefing | `reviews/briefing_<slug>.md`: human packet of what shipped; batch head links several (`tech-reporting.md`) |
| Spec delta | Human packet of requirement changes (`reviews/delta_<slug>.md`) |
| Decision card | Saved question for a person (`spec/open.md`) |
| Slice | Smallest user-tryable set of requirements |
| Gate A / E / B | Human stops of `/evolve`: Spec · Escalation · Release |
| Lead | `/evolve` session: plans, cards, checks, reviews, gates |
| Builder | Cheaper-model subagent building plan steps under `/evolve` (`workflow-evolve.md` § Builder) |
| Host effect | Test effect on the machine: Contained · Visible · Global · Heavy (`tech-test.md` § Host safety) |
| Card test · Code test | Proves a test card · derived from written code (no card) |
| Hot path | Per-item or per-byte loop after setup |
| Limit definition | Single declaration of a trust-boundary limit (`tech-limits.md`) |
| Impact search | Pre-edit scan for every affected file, doc, and coupling |
| Sync check | Pre-✅ check proving touched docs and comments state the new truth |
| Architecture Overview | First section of `docs/architecture.md`: component table |
| Easy to miss | Architecture line naming non-compiler-checked couplings |
| Decision record | `docs/decisions/<slug>.md`: one decision, rationale, rejected options |
| Related | Doc-comment field linking meaning/dependency-bound items |
| Run report | Last chat message of an editing workflow (`tech-reporting.md`) |
| Progress note | Three-line `▶` status after each step of `/implement` and `/evolve` (`tech-reporting.md`) |
| Blocker | Stop written per `tech-reporting.md` |
| Start lists | Pre-step/subagent `git status`, `git diff --stat`, and mtime snapshot (Section 4.14) |
| Judge · Sample · Routine | Human attention ranks in briefings (`tech-reporting.md` § Reader-first rules) |

## 6) Workflow Entry

Load this file, `custom_instructions.md` when present, and the matching skill. Run `/implement` only after explicit plan approval (or equivalent intent) or inside `/evolve` after Gate A.

| Trigger | Skill |
|---------|-------|
| `/evolve` | `workflow-evolve.md` |
| `/requirements` | `workflow-requirements.md` |
| `/plan` | `workflow-plan.md` |
| `/implement` | `workflow-implement.md` |
| `/review` | `workflow-review.md` |
| `/dream` | `workflow-dream.md` |
| `/council` | `workflow-council.md` |
| `/commit-message` | `workflow-commit-message.md` |
| `/illustrate` | `workflow-illustrate.md` |
| `/docs-repair` | `workflow-docs-repair.md` |
| `/port-dotnet-rust` | `workflow-port-dotnet-rust.md` |
| `/port-dotnet-rust-loop` | `workflow-port-dotnet-rust-loop.md` |
