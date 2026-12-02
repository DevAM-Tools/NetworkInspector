# ReqTrace — the Trace Check

Load with `tech-spec.md` on `/requirements`, `/plan`, `/implement`, `/review`, `/evolve`, `/dream`, and when `spec/trace.lock`, `spec/trace.ignore`, or `.config/dotnet-tools.json` is in scope.

`reqtrace` reads `spec/requirements/`, `spec/tests/`, C#/Python/Rust card markers, `spec/trace.lock`, and optional TRX files (read-only; builds/runs nothing). Only new or changed entries fail; unchanged gaps are counted **open gaps** and never fail.

Sync: [`docs/agents.md`](https://github.com/DevAM/CopilotAIWorkflow/blob/main/docs/agents.md) (product reference for the same commands, rules, and output).

## Call form

Run `reqtrace <command>` from anywhere inside the repo (finds root via `spec/index.md`) using the first matching row:

| Repository | Call |
|------------|------|
| Holds `src/ReqTrace/ReqTrace.csproj` (kit repo) | `dotnet run --project src/ReqTrace -c Release -- <command>` |
| `.config/dotnet-tools.json` lists `reqtrace` | `dotnet tool run reqtrace <command>` |
| Neither | § Setup, then row above |

- Never pass `--no-build` to row 1 (breaks after clean/pack or runs stale build).
- On `Run "dotnet tool restore"`, run `dotnet tool restore` once and retry.
- `syntax` requires ReqTrace ≥ 0.2.0 and runs without `spec/`. On `Unknown command: syntax`, use `tech-spec.md` templates and note the upgrade in the run report.

## Setup

Once per repo (each step produces the trace after `→`):
1. `dotnet --version` → `10.0`+ (lower/missing: never install SDK; use § Without the tool).
2. Confirm `spec/index.md` exists (else run `/requirements` first; missing exits `2`).
3. Ask approval as a new dependency (Section 4.7): `ReqTrace`, exact version from `dotnet package search ReqTrace --exact-match`, "checks that every requirement reaches a passing test", MIT, alternative "checks by search; weak models can miss broken links". If denied → § Without the tool.
4. If `.config/dotnet-tools.json` is missing → `dotnet new tool-manifest`.
5. `dotnet tool install ReqTrace --version <approved>` → manifest lists `reqtrace`.
6. `reqtrace check` → exit `0`/`1` + `No accepted state yet. Run accept to record the starting point.`
7. At next approval run first `reqtrace accept` → `spec/trace.lock` created (`This is the starting point`; existing gaps stay open gaps).
8. Add to run report **Needs you:** *"Commit `.config/dotnet-tools.json`, `spec/trace.lock`, and `spec/trace.ignore` (when present) with the change."*

For a local `.nupkg` not yet on nuget.org, ask for its folder and add `--add-source <folder>` (in this repo: `artifacts/release`) to step 5; note in the run report that future `dotnet tool restore` needs it too.

## When to run what

| Moment | Run | Then |
|--------|-----|------|
| Before changing/retiring/merging `REQ-` or `TEST-` (`/requirements`, `/plan`, `/dream`) | `show <ID>` | Include every listed card/test in change, or stop |
| Before closing a step, stage, Spec delta, or review that edited `spec/` or tests (once, not per edit) | `check` | Fix every Error (§ Findings) |
| Form finding (F1–F5) or first entry of fresh spec | `syntax <kind>` (`requirement`, `card`, `marker`, `ignore`) | Rewrite line in printed form |
| `/implement` step 9 & Stage 3; `/review` Tests (.NET) | Tests w/ TRX (§ Test evidence) + `check --results artifacts/trace-results` | Fix E1–E4 Errors |
| Spec delta (Gate A), briefing (Gate B, `/implement` Stage 4) | `report` | Paste unedited under `## Generated report` (`tech-reporting.md`) |
| `/review` Trace hunt | `report` | Run § Confirm per `Not confirmed yet` line |
| Spec approval (Gate A, Spec delta, plan) | Set entries `active`, then `accept` | § Accept |
| Gate B accept or `/implement` user replies `accept` | `accept` | § Accept (records markers for C2) |

```text
Wrong: Plan wrote 3 cards; agent skips `check` because "tests come later".
Right: Run `check`. L6 on those 3 cards is expected until their test step; fix any other Error now.
```

## Exit codes and output

| Exit | Means | Do |
|------|-------|----|
| `0` | 0 Errors (open gaps allowed) | Continue |
| `1` | ≥ 1 Error (file, line, rule, `Fix:`) | § Findings |
| `2` | Invalid call/input (bad option, missing `spec/index.md` or `--results`, invalid XML) | Fix call/file. ❗ Never count exit `2` as pass |

```text
> reqtrace check
spec/tests/export.md:14  L6  TEST-EXPORT-NO-DUPLICATE has no marked test.
  Fix: Add the marker to the test that proves it.
Read: 4 requirements · 5 test cards · 4 markers · 0 ignored paths
Evidence not checked: no --results given.
Result: 1 error · 2 open gaps
```

Use `check --json` when parsing programmatically (`schemaVersion`, `counts`, `findings[]`).

## Findings

Follow `Fix:` while obeying every **Never**:

| Rule | Means | Do | Never |
|------|-------|----|-------|
| F1–F5 | Spec line/ID/field/value violates `tech-spec.md`, or empty file | Match `Fix:` or `syntax <kind>` | Delete text to silence |
| L1 | Duplicate ID | Keep older; give newer a fresh ID | Rename cited ID |
| L2 | Card proves missing/retired REQ | Update `Proves` to `Replaced by`, or retire card | Revive retired ID |
| L3 | Marker names missing/retired card | Fix typo (`Did you mean …`) or add card | Delete marker |
| L4 | Active REQ lacks active card | Write card (`/plan`) | Set `Proof` ≠ `test` unapproved |
| L5 | No test method within 8 lines of marker | Move marker directly above test | — |
| L6 | Active card lacks marked test | Write test for **Content** + marker | Mark unrelated test |
| L7 | Invalid `spec/trace.ignore` line | `path/inside/repo — reason` | Entry without reason |
| C1 | Accepted entry vanished | Restore, or move to `## Retired` + reason | Delete entry |
| C2 | Card lost last marked test | Restore test | Retire card to get green |
| C3 | Card's requirement wording changed | § Confirm | Confirm without reading |
| E1 | `Met ✅` test missing from TRX | Run test + pass fresh TRX | Untick `Met` if Done-when holds |
| E2 | `Met ✅` test failed | Fix code (test changes only via card) | Weaken test |
| E3 | TRX older than marked test file | Re-run tests, then `check --results` | — |
| E4 | Same method name marked in 2 files | Rename one method | — |

- L4/L6 on unbuilt later steps/slices are expected while building; zero may remain when the writing step or Closing Review finishes.
- ❗ Never edit or delete `spec/trace.lock` by hand (only `accept` and `confirm` write it).
- ❗ Never move or add a marker to clear a finding (Section 4.5): a wrong marker passes tool checks and fails `/review` **Meaning** (`workflow-review.md` § Trace).
- Open gaps never block (fix only if in scope). Two failed attempts on one finding → decision card (`tech-reporting.md`).

## Accept

Records the approved baseline.
- ❗ Run only right after explicit human approval in this session (Gate A, Gate B, Spec delta, plan, or `accept` reply to `/implement` run report). Questions, comments, or silence are never approval.
- Refuses on any Error (`Not accepted. Resolve these first:`). Approved entries with deferred proof (L4/L6) require `--allow-gap "<where proof follows>"` naming slice/plan/workflow (never bare `"gap"`).
- New markers gain C2 protection only after the next `accept`.

```text
> reqtrace accept
Not accepted. Resolve these first: ...
> reqtrace accept --allow-gap "tests follow in the create-and-list slice"
Accepted 9 entries.
Wrong: reqtrace accept --allow-gap "gap"
```

## Confirm

For each `Not confirmed yet` card in `report` (C3):
1. Read `report` § `Changed` (old vs new wording; `Possibly weakened` flags lost strong words/changed numbers).
2. Read card **Content** and marked test (`show <TEST-ID>`).
3. Still proves new wording → `confirm <TEST-ID> --note "<what you checked>"`; else update card **Content** first, then test, then `check`.

```text
Right: reqtrace confirm TEST-EXPORT-NO-DUPLICATE --note "new wording adds message; test asserts 1 row + message"
Wrong: reqtrace confirm TEST-EXPORT-NO-DUPLICATE --note "ok"
```

❗ In a review, run `confirm` only in a session that did not write the change (`workflow-review.md` § Trace).

## Test evidence

`--results` reads `.trx` files (.NET only; folder = recursive, repo-relative); E1/E2 apply only to `Met ✅` entries:

```bash
dotnet test --solution <Solution>.slnx -c Release --report-trx --results-directory artifacts/trace-results
reqtrace check --results artifacts/trace-results
```

- Run tests right before `check` (older TRX = E3).
- Pass `--report-trx --results-directory` with **no preceding `--`**: with `--`, .NET 10 SDK treats the directory as a project path, writes no TRX, and `check` reads stale files.
- Python/Rust: run `check` without `--results`; verify I7 from test output by search and note in run report.

## Ignoring a path

In `spec/trace.ignore`, add one line per non-test file holding marker text: `tests/fixtures/markers — sample files with marker text, not tests` (repo-relative; outside repo = L7).

## Without the tool

Without .NET 10 SDK or install approval, run all `tech-spec.md` integrity checks by search (never write a script) and add to run report **Not done:** *"reqtrace not available: integrity checks ran by search."*
