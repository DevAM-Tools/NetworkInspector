# Reporting to a Person

Load before writing a blocker, decision card, Spec delta, briefing, progress note, or run report. Decide/ask rule and question form: `copilot-instructions.md` Section 4.16.

Write every human-facing packet so a person judges it fast without asking back.

## Reader-first rules

- ❗ Separate readers: plans and review findings are agent handoffs; show people Spec deltas, decision cards, and briefings.
- Lead with verdict, rank by risk, show evidence (command, observable, link), stop once decidable. Never restate links/diffs or copy between artifacts. Make every item standalone.
- Rank human attention as words only — never red/yellow/green symbols (readers read red as failure; use Section 5 legend for status):

| Mark | Meaning | Examples |
|------|---------|----------|
| **Judge** | Person must judge correctness | Security, public API, format, migration, limit, dependency, architecture break |
| **Sample** | Spot-check; tests cover logic | Non-trivial logic, new type with behavior |
| **Routine** | Mechanical; machine-verified | Renames, usings, wiring, Sync-checked docs |

| Artifact | Budget |
|----------|--------|
| Spec delta | 1 screen / 10 requirements |
| Decision card | 25 lines |
| Briefing | Head & Concept 1 screen each; ≤ 15 lines per Judge/Sample card |
| Batch head | 1 screen |
| Progress note | 3 lines (4 with item list) |
| Run report | Open items only; `none` otherwise |

## Decision card

Saved Section 4.16 question in `spec/open.md` (or run report without spec):

```markdown
### Q-EXPORT-ATOMIC-ADD — Two parallel creates can both succeed

Status: waiting · Blocks: saving exports · Continues: listing exports
{Section 4.16 fields: What this is about, Today, Why it matters, Question, Options, Recommendation}
**Answer:**
**Applied:**
```

- ID: `Q-<AREA>-<TOPIC>` (`tech-spec.md` token rules). Show title + full text to a person, never ID alone.
- `Status`: `waiting` · `answered` · `applied`. Remove from `spec/open.md` once applied (outcome lives at its home).
- Always fill `Continues` (what proceeds meanwhile, or `nothing — {why}`). Copy chat answers into **Answer**.

## Blocker

Stops a plan, step, finding, review verdict, loop, or port unit:
- **What blocks:** defect, missing fact, or failed check; ID; clickable location.
- **Evidence:** command + output, file + symbol, or quoted source.
- **Impact:** what fails, for whom, what ships wrong if ignored.
- **Scope:** what stops and what continues.
- **To unblock:** decision, fact, or fix; options + consequences; who acts.

| Kind | Also state |
|------|------------|
| Requirement not met | Requirement link, Done-when, what ran, observed, gap |
| Conflict | Both sides quoted + location, chosen side + why, what other changes |
| Failed check | Exact command, key output lines, collision check (Section 4.14) |

Before filing: reproduce, read full error, try two **different** remedies (repeating one counts once; Section 4.15). An ID or "blocked" alone is incomplete.

## Spec delta

Gate A packet (`reviews/delta_<slug>.md`; show same text in chat). ❗ Where `reqtrace` is available, append `reqtrace report` **unedited** under `## Generated report` (never summarize).

```markdown
# Spec delta — {input in a few words}

**Verdict needed:** approve · change · reject

| | ID | Obligation | Done when |
|-|----|------------|-----------|
| ➕ | REQ-EXPORT-XLSX | The system shall export XLSX. | Operator picks XLSX and opens the file. |
| ♻️ | REQ-EXPORT-FORMATS (replaces REQ-EXPORT-CSV-ONLY) | … | … |
| ➖ | REQ-EXPORT-LEGACY | Retired: user dropped legacy. | — |

**Conflicts resolved:** {old ID vs new; winner + why; or `none`}
**Assumptions:** {default; what changes if wrong; or `none`}
**Tests:** {count/class; only cards needing eyes}
**Host effects:** {per Visible/Global/Heavy card: effect, options, recommendation (`tech-test.md` § Host safety); or `none`}
**Public API / agent surface / limits / dependencies:** {snippet/row; or `none`}
**Architecture:** {`unchanged` + owners; or Overview rows, link to `reviews/delta_<slug>_components.svg`, choices + rejected options (`workflow-evolve.md` Stage 2)}
**Builder:** {tool model string or `none — {reason}`; omit once `spec/state.md` sets `Builder`}
**Council:** {verdict + link to `councils/council_<slug>-spec.md`; each gap + action + landing}
**Domain facts added:** {links; or `none`}
**Needs an answer:** {full cards; or `none`}

## Coverage
| Input | Lands in |
|-------|----------|
| {one-line item} | REQ-… · TEST-… · domain page · out of scope ({why}) |
```

## Briefing

Gate B packet and shipped record (`reviews/briefing_<slug>.md`; single item: `reviews/briefing_<slug>_<item>.md`; English). Incomplete without **Try this**, **Evidence**, **Attention**, **Concept** (when >1 type changes), and a card per Judge/Sample file. Rewrite on remediation.

`````markdown
# Briefing — {scope}

**Verdict:** {ready | blocked by …; one sentence}
**Why:** {what stays broken without this}
**Out:** {exclusions}
**Open:** {Not done, Needs you, Problems; or `none`}
**Try this:** {exact command, Playwright spec, or snippet; expected observable}

**Evidence:**
| ID | Observed | How |
|----|----------|-----|
| [REQ-EXPORT-CREATE](../spec/requirements/export.md) | One row titled Report | `dotnet test --treenode-filter …` · pass |

**Attention (most important first, ≤ 5):**
1. **Judge** [`src/Store.cs`](../src/Store.cs) `TryAdd` — are check and add one atomic step?

**Public API:** {short snippet or `unchanged`}
**Architecture:** {`unchanged`; or links to `docs/images/components.svg` + changed `docs/architecture.md` sections}
**Performance:** {hot-path notes or `not in a hot path`}
**Docs:** {updated links + Sync check}

## Concept
{3–5 sentences in problem terms: solution idea and why it splits into these types.}

![ExportCommand passes name to Export.Create, calling IExportStore.TryAdd](briefing_export_concept.svg)
Mirrors: [`Export.Create`](../src/Export.cs) · [`FileExportStore`](../src/Store.cs)

| Type | Role | Why it exists | Not to be confused with |
|------|------|---------------|-------------------------|
| `IExportStore` | Stores exports under unique names | Check + add must be atomic | `ExportIndex`: read-only lookup |

## Files
| File | Change | Serves | Look |
|------|--------|--------|------|
| [`src/Store.cs`](../src/Store.cs) | Adds `TryAdd` | REQ-EXPORT-NO-DUPLICATE | Judge |
| [`README.md`](../README.md) | Option table | REQ-EXPORT-XLSX | Routine |

## Cards

### [`src/Store.cs`](../src/Store.cs) — Judge
- **Idea:** {file purpose, 1 sentence}
- **Why needed:** {what fails without it; why not merged into neighbor}
- **Works with:** {callers, callees, data passed}
- **How it serves:** {per ID: symbols, caller capability, owned Done-when}
- **Look at:** {symbol + question to judge}
- **Depends on:** {links to other **Files** rows, or —}

```csharp
public bool TryAdd(string name, out ExportId id)
{
    lock (_Gate) { … if (_ByName.ContainsKey(name)) return false; … } // atomic check + add
}
```
`````

- **Concept** (required when >1 type is added/changed): 1 row/type (`Role` = job, not name; `Why it exists` = what fails without it; `Not to be confused with` = similar repo types or `—`); SVG diagram ≤ 10 nodes (`tech-docs-templates.md` § Diagrams; omit for 1 type).
- List every created, edited, or deleted (`(deleted)`) path in **Files**. Write one card per Judge/Sample file (siblings sharing one idea share one card; Routine needs **Files** row only). Order: contracts → implementations → cutover → tests → docs.
- Keep card fields ≤ 2 sentences each (ban slogans, ID-only reasons, "as planned"). Snippet: reduced signature + core lines ≤ 15 lines (`…` for rest; required on Judge, optional on Sample; never raw diffs).
- Append `reqtrace report` unedited under `## Generated report` where available.

### Batch head

Gate B packet for multi-slice batches (`reviews/briefing_batch-<first>-<last>.md`); links slice briefings without repeating them:

```markdown
# Briefing — batch {first slice} … {last slice}
**Verdict:** {ready | blocked by …; one sentence}
**Open:** {merged slice Open fields; or `none`}
**Try this:** {one command + expected observable per slice}
**Attention (≤ 5 across batch, most important first):**
1. **Judge** [`src/Store.cs`](../src/Store.cs) `TryAdd` — [card](briefing_reject-duplicates.md#srcstorecs--judge)
**Architecture:** {`unchanged`; or links}
**Slices:** [create-and-list](briefing_create-and-list.md) · [reject-duplicates](briefing_reject-duplicates.md)

## Generated report
{`reqtrace report`, unedited}
```

## Progress note

Short chat status after each step of a long run (points named by workflow):
- Print immediately as its own message at each named point (never batch for run report); print and continue (never ask/wait).
- ❗ Read every field from updated state files (Step Overview, `spec/state.md`, requirements) — never from memory.
- Format as 3-line quote block starting with `▶` (add 4th `{Items}` line with Section 5 statuses only at workflow-named points). Omit `{met}/{total}` when no requirements are linked.
- **Done:** user-visible outcome + command + result (never just stage name / "done" / "as planned"). **left:** counts of non-`✅` items (never time estimates). Name open decisions by title, link plan (never paste steps/findings/test lists). Replace last point with run report.

```markdown
> ▶ **{Workflow} {status}** · {current item} · {position} · {met}/{total} Met · left: {counts}
> **Done:** {user-visible outcome} — `{command}` · {result}
> **Next:** {next item/stage} · **Waiting on you:** {open decision titles or `nothing`} · next stop: {next human stop + when}
> **{Items}:** {status} {item} · … — only at named points
```

Copy the depth, not the content:
```text
Wrong: Step 2 done. Continuing with Step 3.
Wrong: No message between Gate A and Gate B.
Right:
> ▶ **Evolve 🚧** · reject-duplicates · Step 2 of 3 ✅ · 2/5 Met · left: 1 step, 2 slices
> **Done:** Duplicate "Report" refused with `DuplicateName` — `dotnet test --treenode-filter "/*/*/ExportStoreTests/*"` · 14 pass
> **Next:** Step 3, CLI prints refusal · **Waiting on you:** Does rename keep old name? · next stop: Gate B after import
```

## Run report

End every file-editing workflow with one run report as the last chat message on every exit (complete, partial, blocked, failed, paused, aborted; parent reports once; user language). Keep all 5 sections in order (`none` when empty):

1. **Outcome:** workflow, status (`✅`/`🚧`/`⚠️`/`❌`), scope, `{done} of {total}`, artifact paths.
2. **Not done:** every non-`✅` scoped item with link + reason (`not started`/`stopped at`/`deferred`/`skipped because`).
3. **Needs you:** every open decision in full Section 4.16 form. ❗ Links, IDs, or one-line summaries alone are incomplete.
4. **Problems:** one blocker (§ Blocker) per root cause.
5. **Deviations:** planned vs built, why, approver or `needs approval` (also under **Needs you**).

❗ Never report done while **Not done** has any entry, and never mention unfinished work only in passing. Link items (Section 4.6); never paste Shared Blocks or briefings.

Copy the depth, not the content:
```markdown
**Implement ⚠️ stopped at Step 3** — export: 2 of 5 steps ✅ · Plan [`plans/plans_export.md`](plans/plans_export.md)

**Not done**
1. ⚠️ [Step 3 — Add store](plans/plans_export.md#step-3---add-store): `Verify` failed twice (Problem 1).
2. ⬜ [Step 4 — Wire UI](plans/plans_export.md#step-4---wire-ui): not started; depends on Step 3.

**Needs you**
1. **Two parallel creates can both succeed.** {full Section 4.16 card}

**Problems**
1. ❌ Requirement not met: REQ-EXPORT-NO-DUPLICATE ("second create returns `DuplicateName`"). Ran `dotnet test --treenode-filter "/*/*/ExportStoreTests/*"`: `CreateTwiceInParallel` → 2 rows. Gap: non-atomic add. Collision ruled out: reran alone. Impact: duplicates on double-click. Scope: Step 3 blocked; Steps 1–2 stand. To unblock: decision 1.

**Deviations**
none
```
