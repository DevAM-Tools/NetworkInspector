# Implement Workflow

Load on `/implement`, or from `/docs-repair`, `/port-dotnet-rust`, `/port-dotnet-rust-loop`, or `/evolve`. Load now: `tech-spec.md`, `tech-reqtrace.md`, `tech-docs.md`. Apply `copilot-instructions.md`.

**Purpose:** Implement approved plan steps or accepted review findings **exactly**, review every step, write the briefing, run one Closing Review, and end with the run report.

## Stages

1. Prepare → 2. Execute Steps → 3. Final Verification → 4. Briefing (`read tech-reporting.md now`) → 5. Closing Review → 6. Run report.

## Gates

Each gate catches a distinct defect class. Never skip a gate because a later one runs.

| Gate | Scope | Catches |
|------|-------|---------|
| Sync check | Touched code and docs | Stale docs and comments |
| `Verify` | Step's claim | Step fails its own check |
| Step check | Step's new/modified files, callers, earlier touched steps | Intra-step defects and step-boundary breaks |
| Closing Review | Full built result with plan and requirements | Cross-step integration and end-to-end gaps |

## Stage 1 — Prepare

- Require an approved plan, accepted findings, or passed Gate A (Section 6); stop otherwise.
- ❗ Read the entire plan or finding file before the first edit. Never read only Step Overview and skip `How`. Read linked requirements, test cards, and linked docs in full. (Builder reads its brief instead: `workflow-evolve.md` § Builder.)
- Run Tech Load Protocol (Section 3) and tiered doc reads (`tech-docs.md` § Reading tiers).
- Resume at the first `⚠️`, else `🚧`, else `⬜`.

## Stage 2 — Execute Steps

Execute every step, test step, and finding in topological order; skip none. Read `tech-reporting.md` now (Progress note, Blocker, Run report) and `workflow-review.md` § Step check now. Under `/evolve` with a Builder, items 2, 3, 4, and 6 run in the Builder; Lead checks each handoff and after the step's final handoff continues from item 7 (`workflow-evolve.md` § Builder).

1. **Start:** set `🚧` on all status surfaces (Section 5; include Task Checklist / Shared Block status if present). Record **start lists** (Section 4.14) before the first edit.
2. **Edit:** implement only current scope; match `What`, `How`, Before/After or Problem/Fix exactly (types, names, signatures, visibility, control flow, error paths). Never substitute, simplify, or extend unapproved. Decide open details per Section 4.16. Run Impact search (`tech-docs.md`) before first edit per file. Unworkable `After`: fix preserving signatures/behavior = Deviation (record it); anything else needs approval first. Unplanned boundary break = Decision class (stop item, ask, continue independent work).
3. **Tests:** read `tech-test.md` § Two layers, § Code tests, § Host safety now. Implement card tests with markers (`tech-spec.md` § Trace; `Status ✅` only when falsifiable), then write Contained code tests for every added/changed member and record the Code tests ledger line per `tech-test.md` § Code tests (all cards `✅` never ends this item).
4. **Docs:** update every `Docs` file and Impact hit. Run Sync check and record its line.
5. **Knowledge:** write learned domain facts to `docs/domain/` or `docs/domain/inbox.md` (`tech-spec.md` § Domain knowledge).
6. **Verify:** [format and check edited C#](tech-csharp.md#line-length-and-formatting). Run `Verify` and scoped tests (`tech-test.md`) until green. On failure: Section 4.15 + `Debug` block.
7. **UI:** if changing a product web UI, inspect running UI + console in integrated browser (Section 4.8, `tech-playwright.md`); else skip.
8. **Align:** compare written code against `How`/`After` (or Fix); fix diffs or log Deviations (none silent). Tick `Acceptance` boxes only after running each check. Walk misuse/abuse vectors for new public APIs.
9. **Requirements:** re-read linked entries. Run Done-when for each `⬜` entry this step can satisfy through the real boundary (browser, CLI process, HTTP, library call — a green unit suite alone is not proof). ❗ Tick `Met` and fill `Built in` only after observing it, never because `How` mentioned it or a test name exists. Run host-effect Done-whens only with approved **Host** answer; else leave `⬜` for **Needs you** / Gate B (`Proof: demo`). Run `reqtrace check` (with .NET + ticked `Met`: write TRX first and pass `--results artifacts/trace-results`, `tech-reqtrace.md` § Test evidence) → 0 Errors (except L4/L6 for later steps). Every written card has its marked test.
10. **Step check:** run `workflow-review.md` § Step check on every plan step (including `/evolve` Size M and L; with a Builder, its handoff check runs first; legacy plans: treat `Step {n}R` as this check).
11. **Close:** tick `✅` on every surface after `Verify`, alignment, ticks, Code tests ledger, Sync check, and clean Step check. Never rewrite review **Release** or **Counts**; deferred findings stay `⬜`. Chat-only review: update status table.
12. **Report:** print progress note (`tech-reporting.md` § Progress note; `left:` non-`✅` steps/findings; `{Items}` at phase close or block; under `/evolve` follow `workflow-evolve.md` § Progress note; skip under `/docs-repair` and port workflows).

```text
Wrong: Plan says `bool TryAdd(string name, out ExportId id)`. Agent writes `Result<ExportId> Add(string name)`.
Right: Write `TryAdd` as planned. A better shape needs approval before editing.
Wrong: `Met ✅` because test `CreateTwice…` exists and `How` mentions duplicates.
Right: Run Done-when ("submit Report again, see one row"), observe one row, then tick.
Wrong: `Verify` fails; agent weakens assertion or marks `✅` and moves on.
Right: Reproduce, debug, fix. After 2 failed remedies: blocker, `⚠️`, continue independent items.
Wrong: Step 2 check finds an Error; agent defers it to Closing Review and starts Step 3.
Right: Fix in Step 2, re-check fix diff, start Step 3 at 0 Errors.
Wrong: Card test for TEST-EXPORT-NO-DUPLICATE is green → item 3 done.
Right: Walk `Export.Create` for empty-name guard and length limit, add code tests, write ledger line.
```

- **Phase close:** run phase `How to try`; mismatch with `They should see` = Problem.
- **Stop:** 2 failed remedies of one root cause (`tech-reporting.md` § Blocker) → `⚠️` on every surface, item 12, continue independent work. Pause/abort leaves `🚧`. Unexpected diff (Section 4.14) stops run.

## Stage 3 — Final Verification

- Confirm every scoped step, test ID, and finding is `✅`; leftovers are blockers.
- Confirm every step/finding has its Code tests ledger line and no added/changed diff member is unbooked (`git diff --stat` + untracked files).
- Re-verify all requirements `Met ✅`, test IDs `✅`, or findings resolved.
- Run full Release build + all tests per loaded tech skill; filter output to errors (Section 4.17). .NET: write TRX (`tech-reqtrace.md` § Test evidence).
- Run `reqtrace check` (.NET: `--results artifacts/trace-results`) → `Result: 0 errors` (exit `2` ≠ pass).
- Web UI: run planned journeys and walk changed pages in integrated browser.
- Print status table before entering Stage 4 (must be green):

```markdown
| Step / Finding | Status |
|----------------|--------|
| Step 1 - {title} | ✅ · Step check: 0 Errors · Code tests: 4 added · Sync check: updated `docs/architecture.md` § Run |
| TEST-EXPORT-NO-DUPLICATE | ✅ |
| REQ-EXPORT-CREATE | ✅ Met |
| E1 - {title} | ✅ Fixed · Code tests: 1 added · Sync check: none needed (private helper) |
| Briefing | ✅ reviews/briefing_<slug>.md |
| Closing Review | ✅ Ready · reviews/review_<slug>-closing_1.md |
```

## Stage 4 — Briefing

Read `tech-reporting.md` now. Write the briefing (§ Briefing) before Stage 5, even when Stage 5 is skipped. A run without a briefing is incomplete.

## Stage 5 — Closing Review

- Run `workflow-review.md` (**Closing Review** mode) on full built scope in a fresh-context subagent if supported (`workflow-review.md` § Fresh context). File: `reviews/review_<slug>-closing_<n>.md`, `n` from 1.
- **Ready** → Stage 6.
- **Blocked** → remediate Error and High Performance findings via Stage 2, re-run Stage 3 for touched scope, rewrite Stage 4, re-review `_<n+1>` on fix diffs + `_<n>` findings + interaction surface (`workflow-review.md` § Modes). Two failed remedies → blocker.
- Remediate Cosmetic, Refactoring, and non-High Performance unless user defers (deferred stays `⬜` in **Not done**).
- Skip under `workflow-docs-repair.md` or § Review until clean (still run Stage 4).
- **Exam (on request only):** `exam`/`with exam`/`/council exam` → `workflow-council.md` Exam after Ready (`quick`/`lite` → Lite Exam). **Holds** → Stage 6; **Does not hold** → fix kill shots, re-Exam `_<n>`.
- Grill Me follow-ups → ask per Section 4.16; run is not complete.

## Stage 6 — Run report

Read `tech-reporting.md` § Run report if not loaded. Write per `tech-reporting.md` § Run report on every exit (parent reports once). Mirror **Not done**, **Needs you**, and **Problems** in briefing **Open** (when Stage 4 ran). Include:
- **Not done:** non-`✅` steps/test IDs/findings, deferred findings, unrun checks.
- **Needs you:** unresolved `C{n}`, Open Questions, out-of-scope items, unapproved deviations, unnamed user-visible behavior from code tests. Outside `/evolve` with new marked tests, add: *"Reply `accept` to record the built state; until then, deleting one of the new tests stays an open gap instead of an error."* On that reply: `reqtrace accept` (`tech-reqtrace.md` § Accept).
- **Problems:** failed `Verify`, red build/tests, unmet Done-when, Closing Review **Blocked**, Exam **Does not hold**, phase mismatch, 2-attempt cap, collision.
- **Deviations:** built code differing from `How`/Before-After or Fix.

## Review until clean

Used by `workflow-docs-repair.md` and port workflows on a named scope (no plan needed):

1. Run `workflow-review.md` in file mode: `reviews/review_<slug>_<n>.md`, `n` from 1.
2. Finish when zero findings are open (`⬜`/`🚧`/`⚠️`) across all buckets (or all remaining are user-deferred in Summary). Zero Errors alone is not enough while Cosmetic, Refactoring, or Performance findings remain open.
3. Fix every open finding via Stage 2 in Priority Action List order, run Stage 3 for touched scope, write briefing (Stage 4), increment `n`, go to 1.

- Two failed remedies → blocker (`tech-reporting.md`). Cap at 10 reviews; report remaining open findings as blockers.
- Resume at first open finding of latest file (keep numbering; read scope from **Scope** if omitted). End with Stage 6 run report.
