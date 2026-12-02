# Evolve Workflow

Load on `/evolve` or when the user dictates what the software must do and asks to build it. Apply `copilot-instructions.md`. Load now: `tech-spec.md`, `tech-reqtrace.md`, `tech-reporting.md`, `tech-docs.md`.

**Purpose:** Continuously build one product from requirements across any stack by composing existing workflows. Person acts only at three gates; agent specifies, plans, builds, tests, verifies, reviews, documents, and heals.

## Gates

| Gate | When | Person sees | Budget |
|------|------|-------------|--------|
| A — Spec | After Spec delta | Spec delta | `tech-reporting.md` |
| E — Escalation | Decision-class point or blocker | Decision cards | Batched when nothing selectable remains, or at next gate |
| B — Release | After a batch | Briefing | `tech-reporting.md` |

Stop at no other gate. Print a progress note after each step (§ Progress note; never ask/wait). Plans and findings are agent handoffs; show only on request. Projects may add `plan` to `spec/state.md` `Gates:`.

**Flow:** `0 Resume → 1 Intake → 2 Spec delta → Gate A (change → 2; approve → 3) → 3 Select slice → 4 Build (2 failed remedies → card + 3) → 5 Heal (batch open → 3; batch full/queue empty → Gate B: change → 2, accept → 1).`

## Stage 0 — Resume

- Read `spec/state.md`, then `spec/open.md` (if missing, create `spec/` per `tech-spec.md`).
- Resolve `reqtrace` call form (`tech-reqtrace.md` § Call form); if unmatched, request install in next Spec delta (§ Setup step 3) and check by search until approved.
- Read **Builder** (if unset: use request model, else ask via next Spec delta **Builder** line; until set, Lead builds).
- Apply answered cards first: patch spec, re-queue blocked slice, fill **Applied**.
- Existing code without spec: specify only what this input touches (full backfill only on request).
- Read unmarked **Queue** lines as `⬜` (write next update) and missing `Run` as `slice`. Resume at **Position**; print progress note (§ Progress note) before first edit.

Keep these exact fields in `spec/state.md`; update at every stage change, plan step, and stop. `Status`: `intake` · `gate-spec` · `building` · `gate-release` · `waiting` · `idle`. `Position`: slice + stage (Stage 4 adds `Step {n} of {total}`). `Queue`: one line per slice since last Gate B accept (`status — name — REQ IDs — depends on — blocked by`; `⬜` queued · `🚧` building · `✅` built/proved/healed · `⚠️` blocked). ❗ Keep `✅` lines in **Queue** until Gate B accept removes them (progress notes and run reports read done slices here). `Builder`: tool model string or `none — {reason}` (§ Builder). `Run`: `slice` (default) or `all` (§ Run all).

```markdown
# State

Status: building
Position: reject-duplicates · Stage 4 · Step 2 of 3
Gates: spec, release
Builder: {cheaper model as named by user}
Run: slice
Queue:
- ✅ create-and-list — REQ-EXPORT-CREATE, REQ-EXPORT-LIST
- 🚧 reject-duplicates — REQ-EXPORT-NO-DUPLICATE — depends on create-and-list
- ⚠️ rename — REQ-EXPORT-RENAME — depends on create-and-list — blocked by Q-EXPORT-RENAME-HISTORY
- ⬜ import — REQ-EXPORT-IMPORT — depends on create-and-list
Batch: slices 1 · production lines ~180 · since last Gate B
Last dream: 3f2a91c · full: 9be01d4
```

## Stage 1 — Intake

Read all dictated input; lose nothing. Sort every statement:

| Kind | Goes to |
|------|---------|
| Obligation | Requirement |
| Test idea, edge, "it must not…" | Test card |
| Domain fact (also in passing) | `docs/domain/` now (`tech-spec.md`) |
| Structure (components, layers, dependencies) | Spec delta **Architecture** line (Stage 2) |
| Build preference | Model → `Builder` (§ Builder); all slices → `Run: all` (§ Run all); lasting preference → propose `custom_instructions.md`/skill change in Spec delta (never edit unasked); one-off → plan constraint |
| Open fork | Section 4.16: decide or card |

Copy the depth, not the content:

```text
Dictated: "Exports need names, and, uh, no two the same. Our auditors call a corrected invoice
           a credit note, by the way. It has to be fast. Oh, and use SQLite for it."
Obligation:  The system shall let an operator name an export.
Obligation:  The system shall not accept a second export with an existing name.
Test idea:   Submit the same name twice; one row remains.
Domain fact: "Credit note" = corrected invoice. Source: user, in passing → docs/domain/ now.
Open fork:   "Fast" has no measure → propose measure and target as Assumption in Spec delta.
Preference:  SQLite → New Dependency Protocol in Spec delta.
Structure:   "keep export apart from store" → Architecture: Export, may depend on Store.
Wrong:       Keeping only the two obligations and dropping the other lines.
```

Pick the smallest size that fits; an uncertain S condition fails S:

| Size | Fits when | Route in Stage 4 |
|------|-----------|------------------|
| S | ≤ 3 production files; no public API, format, security, or architecture change (new component or **May depend on** entry) | No plan file. Failing test, fix, code tests, Sync check, Done-when proof, `/review` on the change |
| M | One slice | Plan (one step), implement with per-step **Step check** (`workflow-review.md` § Step check), Closing Review |
| L | Several slices | Full plan per slice, per-step **Step check**, Closing Review |

## Stage 2 — Spec delta

Run `workflow-requirements.md` in Delta mode. Write test cards (`tech-spec.md`): ≥ 1 per new requirement and every applicable class (`tech-test.md`). Read `tech-test.md` § Host safety now; classify each card, put Visible/Global/Heavy cards in Spec delta **Host effects** (effect, options, recommendation), and write the Contained alternative as the card until Gate A answers.

**Architecture:** read `tech-docs-templates.md` § docs/architecture.md now. Assign each new requirement to an owning component and fill **Architecture**:

| Situation | Line holds |
|-----------|------------|
| No `docs/architecture.md` yet | Full Overview (component, responsibility, **May depend on**) + component diagram |
| New component or **May depend on** entry | Added/changed rows + updated component diagram |
| Structural choice (1 vs 2 processes, shared vs split store) | Choice + rejected options with reasons |
| Fits existing components, no new dep | `unchanged` + owning components |

Copy the depth, not the content:

```text
Wrong: **Architecture:** unchanged. (Delta adds XLSX export; no component writes files yet.)
Right: **Architecture:** new component Export (src/Export/, writes CSV/XLSX) — may depend on Store.
       Cli may depend on Export. Rejected: export inside Store — adds file I/O to Store.
       Diagram: [delta_export_components.svg](delta_export_components.svg) — Cli → Export, Cli → Store, Export → Store.
```

**Council:** ❗ read `workflow-council.md` now and run Spec mode on the full draft (requirements, test cards, **Host effects**, **Architecture**, Coverage); replaces `workflow-requirements.md` Stage 8 here. Apply every gap: `add`/`fix` (edit + `reqtrace check` once after last gap) · `ask` (`spec/open.md` card under **Needs an answer**) · `out` (proposed exclusion in Spec delta).

Write the Spec delta (`tech-reporting.md`); never reach Gate A without **Council**. S-size fixes changing no obligation skip Stage 2 and Gate A.

## Gate A — Spec

Show Spec delta, set `Status: gate-spec`, stop.

- **Approve:** set delta requirements/cards `active`. Run `tech-reqtrace.md` § Setup steps 4–8 if install approved. Run `reqtrace accept --allow-gap "cards and tests follow in the slices"` (`tech-reqtrace.md` § Accept). Cut slices, fill **Queue** (`⬜`), write **Builder**, print progress note.
- **Change:** patch; re-run Spec council (`_<n>`) if requirement, scope, or **Architecture** changed; show changes and stop.
- Approve only on explicit words (`tech-reqtrace.md` § Accept); questions, comments, or silence are never approval. Approval covers listed requirements, public API, agent surface, limits, dependencies, host effects, and **Architecture**. Leave unapproved Visible/Global/Heavy tests unwritten and card them at next gate (`tech-test.md` § Host safety).

## Stage 3 — Select slice

- Cut slices by tryable behavior, smallest first in dep order; every slice ends in runnable/visible behavior ("the data layer" is not a slice).
- Pick first selectable: re-queued → `Position` → next unblocked `⬜`. Mark `🚧` and set **Position**.
- ❗ Continue immediately with the next selectable slice in the same session until Gate B is due (Stage 5 / § Run all). Never stop a session only because a slice finished (§ Context).

```text
Wrong: create-and-list is ✅. Lead stops and asks user to continue in a new session.
Right: Update spec/state.md, print progress note, start reject-duplicates.
```

- None selectable → show open cards in full (Gate E), set `Status: waiting`, output run report.

## Stage 4 — Build

Load slice tech skills (Section 3).

1. **Size S:** failing test, fix, code tests + ledger (`tech-test.md` § Code tests), Sync check (`tech-docs.md`), run touched Done-whens through real boundary and tick `Met` (`workflow-implement.md` Stage 2 item 9), `/review` (`workflow-review.md`) to 0 Errors and 0 High Performance → Stage 5.
2. **Plan:** run `workflow-plan.md` (Autonomous). Set **Position** to `Step 1 of {total}`. Approved **Architecture** binds:
   - Step creating a component/dep lists Overview row, section, `docs/images/components.svg`, and `accepted` ADR (`docs/decisions/<slug>.md`) per choice in `Docs`; first slice creates missing `README.md` + `docs/architecture.md` (`tech-docs.md` § Doc set).
   - Unapproved components/deps = Decision class: card at Gate E, never build unasked.
3. **Card tests first:** Builder writes when set (§ Builder); Lead checks each vs card. Convert slice cards to marked tests (`tech-spec.md` § Trace) and run. ❗ Verify every new test fails for the expected reason before code exists (assertion fails or member missing — never typo, setup error, or missing fixture; fix test first). Run `reqtrace check` → zero L6 for these cards. Print progress note.
4. **Implement & prove:** run `workflow-implement.md` (with Builder, route steps via § Builder; Lead checks each handoff and runs `workflow-review.md` § Step check after **every** step, Size M and L included). Make card tests pass without rewriting them (card tests change only via their card). Stage 2 item 9 and `Requirements fit` prove Done-whens through the real boundary and tick `Met` before Stage 3 TRX check, Briefing, and Closing Review (failed Done-when = failed `Verify`, Section 4.15). Update **Position** before each progress note.

```text
Wrong: Tests pass, so REQ-EXPORT-NO-DUPLICATE is `Met ✅`.
Right: Run `export create Report` twice in built CLI, observe refusal and one row, then tick.
```

Two failed remedies of one root cause (Section 4.15) → write card, mark slice `⚠️` with `blocked by`, print progress note, continue next slice. Never edit an `active` requirement to make it pass (card it instead).

## Builder

Lead = `/evolve` session (strongest model); **Builder** = cheaper-model subagent executing locked plan steps one handoff at a time. Lead decides and reviews; Builder types.

**When:** Size M/L, tool can launch a cheaper-model subagent, and **Builder** ≠ `none` (else Lead builds; log `Builder: none — {reason}` once in run report). Never use a subagent for plans, test cards, step checks, or gates (Section 4.14; Closing Review/Spec council: `workflow-review.md` / `workflow-council.md` § Fresh context).

**Choose once:** use request model or ask in first Spec delta **Builder** line; Gate A saves to `spec/state.md`. Never re-ask. ❗ Copy the exact model string given; never invent a model name from memory/examples. Unavailable → `Builder: none — {name} not available here` (log in run report).

| Work | Owner | Why |
|------|-------|-----|
| Intake, Spec delta, gates, test cards (**Content**), plan (locked `How`) | Lead | Judgment and dialogue |
| Card test code, code from `How`, code tests, `Docs`, `Verify` | Builder | Token bulk; locked plan |
| Handoff check, **Step check**, Prove as user, Heal | Lead | Author never reviews own work |
| Closing Review | Fresh-context subagent if supported, else Lead (`workflow-review.md` § Fresh context) | Wrote neither plan nor code |

**Handoff:** one Builder, one handoff at a time (single working tree); record **start lists** (Section 4.14) before each handoff.
- Cap at ~5 prod files and ~600 prod lines from `Where`; split larger steps in `How` order (`{n}a`, `{n}b`, …) with filtered `Verify`; close step after last handoff.
- **One Builder per slice:** where the tool messages active subagents (e.g. `SendMessage`), reuse it (omit `Read copilot-instructions.md` and `Load:`; repeat all other brief lines); else fresh Builder per handoff.
- ❗ Builder runs nothing broader than brief: no solution build, no unfiltered test run, no reads outside brief-named sections, skills, architecture Overview, step `Docs`/`Context`, `Where`/`Tests`, and symbol definitions in `How`.

Brief template (copy the depth, not the content):

```text
Build Step 3 of plans/plans_export.md. Read .github/copilot-instructions.md unless loaded.
Read from plan only: Summary/Context Anchor (Goal, Loaded skills, Topics, Assumptions), Target Solution, API and interfaces, Step 3, and cards named in Tests.
Load: tech-csharp.md, tech-test.md, tech-tunit.md, tech-docs.md.
Do: workflow-implement.md Stage 2 items Edit, Tests, Docs, Verify for Step 3a of 3a–3b only.
Write only: src/Export.cs, src/ExportError.cs, tests/Export.Tests/ExportTests.cs, README.md § Errors.
Read only: those files, architecture Overview, docs in Context, symbol definitions in How. Never explore the repo.
Edit: new file in one Write with doc comments; changed file in one Edit per region; one test class per Write.
Build and test: dotnet build tests/Export.Tests/Export.Tests.csproj -c Release, then
dotnet test --project tests/Export.Tests/Export.Tests.csproj -c Release --no-build --treenode-filter "/*/*/ExportTests/*".
One build per edit batch; never solution build. Format changed files once at end (tech-csharp.md § Line length and formatting).
Self-check: diff against How and After; fix every gap; list any remaining.
Stop: same error after 2 different remedies → report blocked with error lines. Never loop.
Never: spec/**, plan, other steps, altering card Content, git writes, unapproved host effects (tech-test.md § Host safety).
Card tests first: write, run, keep failure lines before production code.
Code tests after code: walk every added/changed member (tech-test.md § Code tests).
Decide no Decision-class point (Section 4.16): stop and report it.
Report: done | blocked — {reason} · model run on · builds/tests count · files changed · Verify command + last lines · red-run lines · Code tests ledger line · Sync check line · differences from How · unnamed user-visible behavior · domain facts · open questions.
```

**Verify every handoff (never trust the report):**
1. Diff vs **start lists** (Section 4.14): disallowed path → **Undo** + fail handoff.
2. Check marked tests vs card **Content** and expected red-run failure (Stage 4 step 3); unfalsifiable test fails handoff.
3. Verify every added/changed member in Code tests ledger with exact assertions (`tech-test.md` § Code tests), zero unapproved host effects, zero env-var test branches.
4. Verify brief `Docs` in diff + Sync check (all step `Docs` on final handoff), including Overview row + component-diagram edges for new components.
5. Run `Verify` yourself; log in run report if reported model ≠ **Builder** (silent fallback).
6. Record domain facts (`workflow-implement.md` Stage 2 item 5), queue unnamed user-visible behavior as proposed cards for next Spec delta, print progress note. Non-final → next handoff; final → continue Stage 2 from item 7 (including item 10 **Step check**).

**Failed handoff:** sharpen `How` and re-dispatch once; second failure → Lead builds step. Two failed remedies of one root cause → card (Section 4.15).

```text
Wrong: Builder reports "done, all green". Lead ticks the step.
Right: Diff touches disallowed spec/tests/export.md → Lead undoes it, cites Never line, re-dispatches.
Wrong: Step 1 adds 1,000 lines in 9 files in one handoff → Builder loops for an hour.
Right: Split into 1a (3 files, ~450 lines) and 1b (4 files, ~400 lines) on the same Builder; check and report each.
```

## Stage 5 — Heal

Run `workflow-dream.md` (`touched`) on slice areas. Update **Batch**, mark slice `✅` in **Queue**, print progress note.

For `Run: all`, see § Run all. For `Run: slice`, enter Gate B when any holds: all **Queue** lines `✅` · Batch reaches 3 slices or ~1,000 prod lines · Batch has a **Judge** change (`tech-reporting.md`). Else Stage 3. Propose `/dream full` at next gate after 10 slices or 20 inbox lines (never block).

## Context

`spec/state.md` stays current after every step:
- Context compacted → re-read this skill + `spec/state.md`, resume at **Position** (Stage 0).
- `< 20 %` context left (no compaction) → finish step, save state, stop `budget` (run report: `continue with /evolve resume`).
- Neither reported → re-read this skill + `spec/state.md` at each slice start (Stage 3) before editing.

## Run all

Build every queued slice in one run on explicit request (`/evolve all`, "build all slices in one go", "alle Slices am Stück"; questions are not requests):
- Gate A still stops; `Run: all` applies after Gate A and survives resume.
- After Stage 5, loop to Stage 3 ignoring Stage 5 batch triggers (size / **Judge**).
- Stop at Gate B once when zero `⬜`/`🚧` remain (list **Judge** items first in batch head **Attention**).
- Blocked slice → card it, continue next `⬜`. None left: Gate B if **Batch** has slices (include open cards in full), else Gate E.
- Delegate M/L steps to Builder (§ Builder). Gate B accept resets `Run: slice`.

```text
Wrong: "Build all slices in one go." Lead stops after 3 slices per Stage 5.
Wrong: "Can evolve build all slices at once?" Lead sets Run: all.
Right: Set Run: all on request, build all unblocked slices, card blocked ones, present one Gate B batch head + open cards.
```

## Gate B — Release

One slice → show briefing head (**Verdict**–**Attention**), **Architecture**, and **Concept** in chat with link. Multiple slices → write batch head (`tech-reporting.md` § Batch head), show in chat, link slice briefings. Set `Status: gate-release`, stop.

- **Accept:** run `reqtrace accept` (`tech-reqtrace.md` § Accept; for non-`✅` queued/blocked slices pass `--allow-gap "<slice> is queued"` or `"<slice> is blocked by Q-…"`). Clear `✅` lines from **Queue**, reset **Batch**, set `Run: slice`, `Status: idle`.
- **Change:** treat as new input → Stage 1.

## Progress note

Format: `tech-reporting.md` § Progress note (Lead only; Builder never prints). Print at:

| Point | **Done** names |
|-------|----------------|
| Stage 0 after state read | `Resumed` + last `✅` step or slice from files |
| Gate A approved | Active requirements + cut slices |
| Stage 4 step 3 card tests red | Card test count, command, expected-reason failure |
| Stage 4 Builder handoff checked | Handoff, `Verify` result, build count |
| Stage 4 step 4 step closed/stopped | Printed by `workflow-implement.md` Stage 2 |
| Slice blocked | Card title + continuing slice |
| Stage 5 slice `✅` | Each Done-when run as a user + observed output |

Fill from **Queue** and **Position**: Headline = `Evolve`, slice, **Position**, `{met}/{total}` over all **Queue** lines, `left:` open steps of `🚧` slice + open slices. `{Items}` = **Slices** (all **Queue** lines in order; `🚧` includes `Step {n} of {total}`) at Gate A, slice block, Stage 5 `✅`, and run report. **Waiting on you:** open `spec/open.md` titles; next stop = Gate A, Gate B + trigger, or `none`.

## Completion

Closed stop set: `gate` (Gate A/B) · `waiting` (only cards remain) · `budget` (context limit, saved) · `idle` (queue empty, batch accepted).

End every exit with the run report (`tech-reporting.md`). When **Queue** is populated, include **Slices** and `{met}/{total} Met` (including `✅` slices) in **Outcome**, and list every non-`✅` slice in **Not done**.
