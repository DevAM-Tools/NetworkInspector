# Docs Repair Workflow

Load on `/docs-repair`. Load now: `tech-docs.md`, `tech-docs-templates.md`, plus scope tech skills (Section 3). Apply `copilot-instructions.md`.

**Purpose:** Realign an existing project's docs and code comments with implementation and `tech-docs.md`. Evidence decides; when evidence does not decide, ask via a self-contained decision card.

## 1) Principles

- Presume neither side right: neither code nor docs alone prove intent.
- Fix doc-side drift here; hand code-side drift as review findings to `workflow-implement.md` (behavior edits need tests and review).
- Write only source-backed facts; never invent motivation (`why-unknown` card when non-obvious).
- Keep state in the git-ignored ledger (`docs-repair/<slug>.md`) so runs resume; move every durable answer, domain fact, or decision to its home (`docs/domain/`, `docs/decisions/`, `docs/architecture.md`) when applied (Section 4.6).
- Scope: docs vs code (requirements, test content, trace → `/dream`).
- Evidence tools (Section 4.11, git read-only): `git log -S`, `git log --follow`, `git blame`, `git show`.

## 2) Phases

`0 Intake → 1 Unit loop → (2 Decision round → 3 Apply decisions → 1) → 4 Close (findings → 3).`

## 3) Ledger

Path: `docs-repair/<slug>.md` (slug per `workflow-plan.md`). Sections in order:

````markdown
# Docs repair — {scope}

**Status:** intake | looping | waiting | closing | done
**Position:** {current unit} · next: {units}
**Counts:** units {aligned}/{total} · drift {open} open · {waiting} waiting · {applied} applied · findings {n}

## Units
| Unit | Paths | Status |
|------|-------|--------|
| Cli | [`src/Cli/`](../src/Cli/) | aligned |

## Docs inventory
| Doc | Category (home) | Status |
|-----|-----------------|--------|
| [`README.md`](../README.md) | README | aligned |
| [`docs/design.md`](../docs/design.md) | misplaced: architecture + guide | open |

## Drift
{Drift cards grouped by unit.}

## Findings
{Links to `reviews/review_docs-repair-<slug>_<n>.md`.}
````

Closed status sets:
- **Unit:** `open` · `wip` · `aligned` · `waiting` (holds a card) · `excluded`
- **Drift card:** `open` · `waiting` · `answered` · `applied` · `excluded`

## 4) Drift kinds and autonomy

| Kind | Meaning | Action |
|------|---------|--------|
| `doc-stale` | Doc describes old behavior; evidence shows code intended | Fix doc |
| `doc-missing` | Behavior, structure, or member lacks doc at home | Backfill per `tech-docs.md` |
| `doc-misplaced` | Fact outside home or copied | Move to home; link elsewhere |
| `doc-orphan` | Doc describes removed item | Remove if git proves removal; else card |
| `comment-stale` | Comment contradicts code | Fix comment; card if code breaks stated intent |
| `code-drift` | Contract (requirement, accepted ADR, architecture boundary/dep, published API doc, test) conflicts with code | Card, then finding |
| `conflict` | Both sides plausible | Card |
| `why-unknown` | Non-obvious choice with no recorded reason | Low-priority card; no comment until answered |

**Decide alone** only when nothing contradicts it and one holds:
- Passing test asserts current behavior and no contract disagrees.
- Git commit message or CHANGELOG shows deliberate change after doc was written.
- Internal doc/comment whose only consumer is the code.

**Always card:**
- Any change to a contract doc (requirement, accepted ADR, architecture boundary/dep, published README/API doc, security/limits doc, data format, persisted state, CLI/wire output).
- Any disagreement among test, contract, and code.
- Code resembling a defect (off-by-one, swallowed error, unreachable branch) or any caller-visible fix.

Never fix code silently. Never mark drift `applied` before Sync check ran.

## 5) Decision card

Write standalone cards (Section 4.16) so a reader decides without watching the audit:

````markdown
### DRIFT-EXPORT-RETRY-COUNT — Retries: docs say 3, code does 5

Status: waiting · Kind: conflict · Unit: Export · Impact: High

**Doc says:** “A failed upload is retried 3 times.” — [`docs/architecture.md`](../docs/architecture.md) § Upload
**Code does:** [`src/Export/Uploader.cs`](../src/Export/Uploader.cs) `Uploader.SendAsync`
```csharp
private const int MaxAttempts = 6; // first try + 5 retries
```
**Evidence:**
- Test `SendAsyncRetriesFiveTimes` asserts 5 retries ([`UploaderTests.cs`](../src/Export.Tests/UploaderTests.cs)).
- `git log -S MaxAttempts`: commit “raise upload retries for flaky proxy”.
- No requirement or ADR names a count; README is silent.
**Who is affected:** operators sizing timeouts (worst case 180 s vs 120 s).
**Assessment:** code likely intended (test + commit); medium confidence (commit omits doc update).
**Question:** Which retry count is the contract?
**Options:**
- A) 5 retries (code) — update doc; behavior unchanged; ops timeout grows to 180 s.
- B) 3 retries (doc) — `MaxAttempts = 4`; test changes; flaky-proxy uploads may fail.
- C) Configurable, default 5 — code, doc, and limit change (Section 4.2); needs `/plan`.
**Recommendation:** A (test + commit show intent; no contract says 3).
**Answer:**
**Applied:**
````

- ID: `DRIFT-<AREA>-<TOPIC>` (`tech-spec.md` token rules; stable).
- Quote doc verbatim; show fenced code with relative link and symbol; list every checked source (including silent ones); state what changes, for whom, and risks per option.

## 6) Phase 0 — Intake

1. Confirm scope and exclusions (`excluded` + reason).
2. Inventory every Markdown file outside workflow folders + generated reference docs by `tech-docs.md` § Doc set home (or `misplaced` with mixed homes).
3. Partition units by component (project/crate/package/top-level folder; split >~40 files or >~8,000 LOC by folder).
4. Draft missing `docs/architecture.md` Overview from build files, refs, and folders (refined per unit).
5. Write ledger (`Status: looping`). Chat: unit count, doc count, first unit.

## 7) Phase 1 — Unit loop (autonomous)

Process units in dependency order (leaves first):

1. Read unit architecture section, domain entries, every source file in full, tests, and build file.
2. Grep unit name, paths, public symbols, options, and messages across inventoried docs; collect matching sections + unit doc/inline comments.
3. Verify each claim against code/tests (`drift card` / `doc-missing`) and real build/import deps against architecture.
4. Gather evidence per card (tests, callers, git history, contracts, other docs).
5. Apply §4 autonomy: fix decide-alone items now; leave card items `waiting` without editing.
6. Backfill unit per `tech-docs.md`: member doc comments + Related, comment-only-read blocks, tags, named sections, `Sync:` pairs, unit architecture section (flow, invariants, **Easy to miss**), concepts/domain facts; delete repeating file headers. Never change code behavior via comment edits (card needed code fixes).
7. Run Sync check (`tech-docs.md`) + Release build and unit tests (doc comments can break cref/intra-doc links/doctests).
8. Set unit `aligned` (no waiting cards) or `waiting`; update **Position** and **Counts**. Chat: one line per unit.

Continue independent units while cards wait.

## 8) Phase 2 — Decision round (human)

- Trigger when every unit is `aligned`/`waiting` or 10 cards wait.
- Ask up to 10 cards per round (highest impact first), full text in chat (chat follows user language; ledger stays English).
- Copy chat answers into ledger **Answer**. New fork from an answer → follow-up card citing prior answer.

## 9) Phase 3 — Apply decisions

- **Doc-side:** edit, run Sync check, fill **Applied** (files + Sync line), set `applied`. Read `tech-spec.md` § Domain knowledge now when moving domain facts to `docs/domain/`, and record design choices in ADRs.
- **Code-side:** read `workflow-review-templates.md` and `workflow-implement.md` now; write finding (Problem/Fix + failing test) to `reviews/review_docs-repair-<slug>_<n>.md`, run `workflow-implement.md` (skip Stage 5), fix doc side, fill **Applied**, set `applied`.
- **Feature/new limit:** mark `excluded`, note `/plan` as next workflow.
- Re-open unit at Phase 1 step 7.

## 10) Phase 4 — Close

1. Refresh `docs/architecture.md` (one-screen Overview, component/flow SVGs per `tech-docs-templates.md`), `docs/concepts.md`, `docs/domain/`, entry-type architecture links, and `README.md` doc links.
2. Run full-scope Sync check (links, paths, symbols, commands).
3. Read `workflow-implement.md` § Review until clean and `workflow-review.md` now; run Review until clean with `tech-docs.md` loaded and route findings through Phase 3.
4. Set ledger `done` when all units are `aligned`/`excluded` and all cards `applied`/`excluded`; else `waiting`.

## 11) Completion

Read `tech-reporting.md` § Run report now. Chat: output the run report (**Outcome** = ledger path, drift counts, findings files, excluded items + next workflow; **Not done** = non-`aligned` units + non-`applied` cards; **Needs you** = waiting cards in full; no recap of fixed items).

## 12) Loop rules

- Keep one writer per ledger.
- Two failed fixes of one root cause → card or blocker (read `tech-reporting.md` § Blocker now); continue elsewhere.
- ❗ Never delete an inventoried doc without a `doc-orphan` or `doc-misplaced` card proving where its facts moved.
