# Review Workflow

Load on `/review`, or from `/implement`, `/evolve`. Load now: `tech-spec.md`, `tech-reqtrace.md`, `tech-docs.md`, `tech-sweep.md`. Apply `copilot-instructions.md`.

Write findings for a person deciding accept/reject and for a **weaker executing agent**: locked `How` + Problem/Fix is the handoff. Never compress `How`, Evaluate, or Summary. Exam is not a `/review` substitute.

Answer directly in Summary: is this **scope** ready for public release? Write `Ready for public release` only when every hunt ran with 0 open Errors and 0 High Performance findings; else `Blocked by {IDs}` (`tech-reporting.md` § Blocker). Never hedge or judge out-of-scope files. Ignore existing `reviews/review_*.md` unless named; prior Ready is not evidence.

## Stance

Audit skeptically as a newcomer. Assume every claim is false until source proves it. Trust no author, test, doc, prior review, or green path. Expect traps in every routine; never sample or rubber-stamp.

## Modes

Default **full review**. Use **static review** only on explicit request (`static review`, `code only`, `code-only`, `reduced scope`, `without running tests`, `ohne Testausführung`, `nur Code-Analyse`). Record mode in **Scope**.

| Mode | Do |
|------|----|
| Full | Read sources, tests, docs, call sites. Run in-scope Release build, scoped tests (`tech-test.md`), Playwright journeys; inspect changed UI in integrated browser (Section 4.8). Record commands in **Test Execution**. Red build/test → Error with output in `Context`. Never explore beyond those commands |
| Static | Read sources, tests, docs; judge tests from source. **Test Execution:** `Not run — static review`. Run no build, tests, Playwright, debugger, or app |
| Step check | Per-step mini review (`workflow-implement.md` Stage 2 item 10, every step of `/implement` and `/evolve` including Size M and L): all new/modified files in step diff + interaction surface, run by session/Lead. § Step check. No file |
| Closing Review | Full built scope (`workflow-implement.md` Stage 5) + plan, requirements, briefing, each `### Step check`, Closing hunts. Reuse Stage 3 build/tests if only `reviews/` changed since (state in **Test Execution**). Re-review `_<n+1>`: fix diffs + `_<n>` findings + interaction surface (§ Step check **Scope**) + full suite. File: `reviews/review_<slug>-closing_<n>.md`, `Mode: full review · Closing Review` |

## Fresh context

Run Closing Review and its re-reviews in one fresh-context subagent (on `/implement` model or strongest available) where supported (Section 4.14). Parent writes brief; subagent runs this skill end to end. Copy the depth, not the content:

```text
Review in Closing Review mode per .github/skills/workflow-review.md. Read .github/copilot-instructions.md unless loaded.
Scope: Files table of reviews/briefing_export.md · plan plans/plans_export.md · spec/requirements/export.md.
Load: tech-csharp.md, tech-test.md, tech-tunit.md, tech-docs.md and this skill's loads.
Tests: reuse artifacts/trace-results from Final Verification if only reviews/ changed since (§ Modes).
Write only: reviews/review_export-closing_1.md. Never edit another file or run git writes.
Report: path, Release line, bucket counts.
```

- Parent records **start lists** (Section 4.14) before start and checks after return: any diff outside the review file → **Undo** (Section 4.14), re-run review.
- Parent edits nothing during the run and never edits the review file; remediates per `workflow-implement.md` Stage 5.
- Subagent fails or writes no file → retry once, then run in session and log `Closing Review: in session — {reason}` once in run report.

## Step check

Mandatory per-step mini review of `/implement` and `/evolve` (never skipped, including `/evolve` Size M and L). Reviews at least every new and modified file of the step's diff plus what it can break — never the whole repo (Closing Review covers full integration). Runs inside the step: no Stage 1 question, step's loaded skills, no Stage 5 file (`Scope` + `Result` replace review file).

**Scope:**
- Every new, modified, or deleted file in the step's diff against **start lists** (Section 4.14 — any path whose status, diff stat, or mtime changed, catching second edits to new files and reverts), plus step `Where` and `Docs`.
- Interaction surface: direct callers of changed members and earlier-step files touched or calling changed members.
- Read: Summary/Context Anchor, Target Solution, **API and interfaces**, current step, and cards named in `Tests` (never other steps' `How`).

**Hunts** (scoped rows of § Property hunts and below):

| Run | Leave to Closing Review |
|-----|-------------------------|
| Correctness, Security, Limits, Races, API, Tests (Code tests + Host safety), Design decisions, Docs (Sync check of scope), Consistency inside scope, Debug, Trace (`reqtrace check` + integrity searches), Skeptic parts & whole in scope, Performance on touched hot paths, Orphans created by diff, Align (`How`/`After` vs code), mockup parity of built page (`workflow-plan.md` § Step Rules) | Repo, Agent access, other UI parity/journeys, Outsider, Trace **Meaning**, cold-path Performance, Closing hunts, Orphans outside diff |

**Tests:** reuse step `Verify` if no file changed since; else re-run `Verify`.

**Form:** append as last field of step's Shared Block (`workflow-plan-templates.md` § Shared Block); IDs/buckets/severities per § Category Rules. Copy the depth, not the content:

```markdown
### Step check
Scope: src/Export.cs, src/ExportError.cs · callers: ExportCommand.Run · earlier steps: src/Store.cs (Step 1)
- E1 — `Create` checks `Contains` before trimming, so " Report" passes. Fix: trim first, as `Add` does.
  Where: src/Export.cs `Create`. ✅ fixed · Verify 15 pass
Result: 0 Errors · 0 High Performance
```

- ❗ Close the step only at 0 Errors and 0 High Performance findings. Fix other findings now or book them under **Result** with reason for Closing Review.
- Re-check fixes on fix diff + interaction surface only.

```text
Wrong: Step 3 check rereads Steps 1–2 and runs every hunt again.
Right: Read Step 3's new/modified files and `Store.TryAdd` from Step 1 (now called by Step 3).
Wrong: Step check blocks Step 3 over a stale README line outside scope.
Right: Book it under Result for Closing Review.
```

## Stages

1. Define Scope → 2. Load Rules → 3. Gather Context → 4. Review → 5. Output (`read workflow-review-templates.md now`).

## Stage 1 — Define Scope

Confirm provided scope; otherwise ask in-scope items, exclusions, and focus.

## Stage 2 — Load Rules

Enumerate scope files, run Tech Load (Section 3), read `custom_instructions.md` if present, run Skeptic + Outsider only (`tech-sweep.md`), and record `Loaded skills:` in Scope.

## Stage 3 — Gather Context

- Read in tiers (`tech-docs.md` § Reading tiers); record `Read:`. Run Impact search (hits enter Docs hunt).
- Enumerate in-scope files and test projects. Read plans in full (Step check: § Step check **Scope**), plus linked requirements, cards, architecture, and guides in full.
- If `reviews/briefing_<slug>*.md` exists, read it first and verify every **Concept** row, diagram edge, card clause, and **Files** row against source.
- Read in-scope files, related tests, direct dependencies, call sites, and type definitions. Map composition (callers, callees, shared state, ordering, combined error paths) and name in-scope **hot paths** before Stage 4.
- Full review: run Release build (check C# width settings, `tech-csharp.md`) and scoped tests; record in **Test Execution**. Rule out collisions (Section 4.14) before calling failures defects.

## Stage 4 — Review

Run **every** hunt; never stop after N findings. Cite the hunt in `Context`.

### Authority

Leading sources: `custom_instructions.md`, loaded skills, Section 4. Walk all properties (❗ and non-❗); hunts are reminders, not exhaustive. A miss against a leading source is an Error unless its fix changes no content (§ Category Rules: Cosmetic).

Rules enforced as compiler errors (`CSC001`–`CSC009`, warnings-as-errors, and compiler doc lints only for the visibility they cover — C# `CS1591` and Python ruff `D` cover public items only, so always review internal/private doc comments and comment-only reads) are proven by a clean Release build in **Test Execution**: record `enforced by build: {IDs}` on **Checks** and skip reading only for those covered checks (static review still hunts all of them).

**Property** = rule the artifact must satisfy. **Procedure** = how agents run workflows (stage order, Tech Load, git, subagents, chat, templates) — never file procedure misses against the product. Missing skill when trigger matches = Error.

### Property hunts

Record finding IDs or `none` on Summary **Checks**.

| Hunt | Walk |
|------|------|
| Security | OWASP Top 10; unvalidated caller params/URLs/bindings/payloads; injection; secrets/tokens/PII in logs; STRIDE mitigations; security decisions commented where enforced (threat, mitigation, rejected alternative, residual risk) |
| Limits | `tech-limits.md`: single complete declaration; no bare trust-boundary bound (Error); standard hit sentence; no silent truncation; limit tests; register entry; `FACT`/`TUNE`/`PRESENT` reason; on audit scope classify every bound into tracked register |
| Races | §4.3: unsynchronized shared mutable state; race/TOCTOU/async interleaving/lock inversion/partial state; overly heavy primitive; documented primitive/reason; concurrent tests |
| Correctness | §4.1: warnings/unapproved suppressions; silent failure; throw/panic on expected failure; parameter/boundary validation; invalid post-error state; unchecked returns; `TODO`; tracking IDs in code; off-by-one; overflow |
| API | Invalid states unrepresentable; try/result at expected-failure boundaries; misuse analysis; public snippet matches plan |
| Agent access | `tech-agent-access.md`: surface or waiver; parity; contract properties; security |
| Orphans | Unused types/APIs/files; dead code; stale docs; deprecated patterns; leaked internals; least visibility |
| Repo | §4.7: Windows/Linux/macOS x64+ARM64; UTF-8 console once; Debug = Release; line length; no code dates; copyright header; clean mandatory lint; no unapproved dependency/vendor/script; MIT/Apache-2.0/BSD-like license |
| UI | `tech-web.md`: phone-first; breakpoints; density + target sizes per pointer; phone chrome <25% height; entries vs tables; ≤3-row designed cards; overflow; icon actions; declared header tools; shortened-text tooltips (open hover/focus, close leave/`Escape`); dark-gray desaturated token bounds + token-walk test; light theme only on request w/ switch; a11y; Playwright journeys (Full: run, fail=Error; Static: exist & can fail); **Mockup parity** (phone + notebook: info, entry form, state colors, actions, expanders → `parity: {page} — match` or IDs; replaced pattern w/o ADR = Error). Illustrations: `workflow-illustrate.md` only |
| Debug | Smallest native command; filterable tests; observable errors; traces; no human-only debugger for core logic |

### Trace

If scope touches `spec/` or implements requirements: run `reqtrace check` (.NET: `--results artifacts/trace-results` on this review's TRX, `tech-reqtrace.md` § Test evidence), then search remaining `tech-spec.md` integrity checks. Tool Error or miss = Error (Fix per `tech-reqtrace.md` § Findings). Exit `2` ≠ pass. L4/L6 for later plan steps = no finding. Never run `accept`.

**Meaning:** for each `Not confirmed yet` card in `reqtrace report` (in a session that did not write the change), check old text, new text, and test. Still proves requirement → `reqtrace confirm <TEST-ID> --note "<checked>"` (`tech-reqtrace.md` § Confirm); else Error. Machine checks never replace this hunt (wrong marker or assertionless test passes tool checks).

### Tests

Judge **content** and speed, not filenames.
- Check applicable classes (happy, error, boundary, collection 0/1/2, absence, concurrency, trust-boundary); happy-only where others apply = gap.
- Check important scenarios, edges, constellations, contradictions; a test that cannot fail = gap even when green.
- Plan in scope: walk every requirement and card **Content** vs code/tests (unmet = Error; missing Content or unaddressed class = gap; code test without card ≠ gap).
- **Code tests** (`tech-test.md` § Code tests): walk every new/changed member yourself (never trust ledger). Missing test/covering card/`n/a` for branch, error path, guard, loop 0/1/2, overflow, transition, limit, concurrency/alloc = gap. Ledger naming missing test or non-exact assertion = Error.
- **Host safety** (`tech-test.md` § Host safety): unapproved window/dialog, headed browser, clipboard/registry/settings/outside-temp write, test-process env var, budget overrun (>cores/2 processes, browser/app per test, missing timeout/tree-kill), env-var/global-flag test branch in product code, or missing opt-in marker = Error.
- Full: run executable Done-whens (host-effect ones only if approved; else note in **Test Execution**). Static: judge from source.

### Design decisions

Hunt undocumented encoded choices (algorithm, layout, lock/atomic, error policy, limit, security trade-off, fallback, shim, omitted validation). Undocumented = Error ("obvious" is not documentation).

### Docs

Run Sync check over scope + Impact hits; walk `tech-docs.md` § Review severity without sampling.
- **Docs code:** contract doc comments + meaning/dependency Related on every type/member; comment-only read passes; tags on perf/invariant/security/sync; no history, commented-out code, stale params, or repeating file header.
- **Docs project:** README, architecture, concepts, domain, guides, ADRs, package docs match code; boundaries/deps/flows/invariants kept or arch+ADR updated (silent break = Error); concepts/domain in homes; new/moved components in Overview; `README.md` + `docs/architecture.md` exist; ≥2 components → SVG component diagram = **May depend on**; touched flow >3 steps or cross-component → flow SVG; >2-party non-compiler coupling on **Easy to miss**; English (§4.6); one home; `Sync:` both ends; links/paths/symbols/commands resolve.

File once and cite both hunts when also a Consistency defect.

### Closing (Closing Review only)

- **Requirements end to end:** walk as actor and run executable Done-whens; per-file pass that fails end to end = Error.
- **Verify proves:** name the command that must fail if each step `Verify`/test ID broke; unfalsifiable = Error.
- **Leftovers:** scaffolding, dead code, stale docs, temporary shapes = Error.
- **Briefing claims:** every **Concept** row, diagram edge, card clause, and **Files** row holds; missing Concept row/card or Judge marked Routine = Error.

### Performance

Walk §4.4 + loaded skill. On named hot paths, any allocation is a finding; on cold/setup paths, flag dominant waste (unbounded buffer, slurped file, N², needless copies, LINQ chains, boxing). Record IDs or `none` per axis on **Checks**:

| Axis | Check |
|------|-------|
| Complexity | Time/space vs input; hidden nested loops; repeated scans |
| Allocations | Per-item heap; intermediate collections; boxing; closures; materialization; copy vs view |
| Latency | Blocking I/O on request path; sync-over-async; await in tight loop; lock across I/O |
| Throughput | Per-item vs batch; lock contention; serialized independent work |
| Memory | Retained graphs; unbounded caches; gen-1/LOH survival |
| CPU | Redundant work; virtual dispatch; reflection; exceptions on expected path; forbidden abstractions |

Source-visible cost suffices; profile only if asked or claiming measured delta. §4.13 priority governs.

### Consistency

Cross-check request, plan, requirements, code, tests, docs, comments, briefings, skills (doc ≠ code, `Verify` ≠ test result, API ≠ call sites, README ≠ CLI). If SSOT clear → `How` names changed side (`C{n}` if planned); if ambiguous → list both Fix options. Undocumented mismatch, missing misuse analysis, API drift, or unapproved dependency/script = Error.

### Skeptic (required)

Assume it fails; never stop at the first flaw. **Parts:** wrong default, off-by-one, silent swallow, copy-paste, unfalsifiable tests, missing guard, bad limit, dumbest caller + worst abuse/STRIDE. **Whole:** call graph, shared state, ordering, contract vs callers, interplay bugs. Isolated nits violating §4 or fatal together = Error. `none` only after both ran.

### Outsider (required)

First-time caller/reader: flag jargon, opaque names, missing first-caller steps, insider-only docs. `none` only after running. High-stakes fork (≥2 valid options) → recommend `/council` in `How`; competing unrecorded goals = Error.

## Stage 5 — Output

Read `workflow-review-templates.md` now (and `tech-reporting.md` § Blocker when Blocked). Write Summary last, after Findings Overview; verdict lives in Summary with no second closer.

## Category Rules

Assign one bucket (`E{n}` Error · `S{n}` Cosmetic · `R{n}` Refactoring · `P{n}` Performance; never `C{n}`). First yes wins:

| Question | Bucket | Example |
|----------|--------|---------|
| Changes content (behavior, contract, requirement, stated doc/comment fact, what tests prove)? | Error | Doc names removed parameter |
| Correct result, avoidable time/allocation/memory cost? | Performance | LINQ allocates per row in parse loop |
| Form only (private spelling, order, layout, wording; content unchanged)? | Cosmetic | Comment restates line below |
| Structure only (extract, move, split; behavior unchanged)? | Refactoring | Two methods share 20 identical lines |

`❗` status never decides the bucket; Cosmetic never changes content.

| Severity | Error | Performance |
|----------|-------|-------------|
| High | Security; data loss/corruption; wrong result on normal path; unmet requirement | Planned budget or §4.4 hot-path allocation rule violated on named hot path (blocks release like an Error) |
| Medium | Wrong result on edge/error path; untested behavior; false doc | Input-scaling cost off named hot path |
| Low | No immediate observable effect (undocumented decision, dead code, stale comment) | Constant cold-path cost |

Every open Error blocks release regardless of severity; Severity orders **Priority**. Every bucket requires `Problem/Fix`; Error and Performance require `Severity`.

| Bucket | Additional requirements |
|--------|-------------------------|
| Error | OWASP for security; missing guard for validation; covers skill misses, undocumented decisions, `tech-docs.md` Errors, unproven behavior, races, unused code |
| Cosmetic | Exact style rule |
| Refactoring | Unchanged behavior in `Why`; extract, move, or split |
| Performance | §4.4 + skill; § Performance axes + frequency and error paths in `Context` |

## Completion

**Release** answers readiness for scope; **Findings** lists all with Status; **Checks** lists every hunt. Chat: bucket counts, verdict, file path, prioritized actions.
