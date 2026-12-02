# Plan Workflow

Load on `/plan` or from `/evolve`. Load now: `tech-spec.md`, `tech-reqtrace.md`, `tech-docs.md`, `tech-sweep.md`. Apply `copilot-instructions.md`.

Write every plan as a handoff to a **weaker executing agent**: locked `How`, Before/After, and test cards leave zero choice. People read Step Overview and Expected Experience. Prefer fenced snippets over prose for types, APIs, algorithms, control flow, and file shape; use prose for why and constraints. Never compress step `How`. Link requirements and test cards — never copy them. Never treat `plans/` files as style templates unless named.

## Modes

| Mode | When | Approval | Open points |
|------|------|----------|-------------|
| Interactive | `/plan` | User approves plan | Grill Me in chat |
| Autonomous | Inside `/evolve` | Covered by Gate A; start implementing | Decision class → `spec/open.md`; independent steps continue |

## Stages

0. Requirements → 1. Gather Context → 2. Perspective Sweep → 3. Grill Me → 4. Reconcile → 5. Decision Loop → 6. Write Plan (`read workflow-plan-templates.md now`) → 7. Coverage Check.

## Stage 0 — Requirements

- Existing requirements (`spec/`, user path, attached doc) → read in-scope entries in full; never rewrite clear outcomes into tasks. Else run `workflow-requirements.md` first.
- Link area files in the plan; map every in-scope requirement in Target Solution and Coverage. Never cite requirement IDs inside step `How`.

## Stage 1 — Gather Context

- Run Tech Load (Section 3) and tiered doc reads (`tech-docs.md` § Reading tiers); record read and missing docs on Context Anchor `Read:`.
- Read relevant code, tests, docs, interfaces, build config, and attached docs in full (Section 1).
- Run Impact search (`tech-docs.md`); land every affected file/doc in a step `Where`/`Docs` or Out with reason.
- If a mockup or reference design exists, replacing one of its patterns (e.g. entries → table) is Decision class + ADR, never a silent step choice.
- ❗ Verify every existing member named in the plan against source by exact name; calling a missing member is a gap.
- Identify interfaces, hot paths, public API surface, and web UI journeys.

## Stage 2 — Perspective Sweep

Run all five views (`tech-sweep.md`). Route **Ask** → Stage 3, **Council candidate** → Stage 5, **Act** → plan constraint.

## Stage 3 — Grill Me

Walk every row below; classify per Section 4.16 (decide Covered/Detail/Assumption). Ask only Decision class, all in one batch; never re-ask unless new ambiguity arises (cite prior answer).

❗ Record one line per topic in Context Anchor **Topics** (decision + class + source, or `n/a — {why}`). A topic without a line was not walked.

```text
Right: Performance: hot path = `InvoiceReader.Read` row loop; 0 alloc/row (Assumption: no budget stated)
Right: Limits: import size 1 GB, end-user setting, secure by default (Decision: Q2 answered)
Right: Concurrency: n/a — single-threaded CLI, no shared state
Right: Host: all cards Contained; clipboard behind IClipboard; real write shown by demo (Decision: Q4, option A)
Wrong: Host: UI tests open the app window; acceptable.
Wrong: Performance: considered.
```

| Topic | Settle |
|-------|--------|
| Outcomes | Concrete acceptance, never "it builds" |
| Test content | Card minimum in `spec/tests/`: scenarios, edges, constellations, contradictions, gaps, Out, time budget (`tech-test.md`). Never settle code tests here |
| Host | Classify each card (`tech-test.md` § Host safety): Contained, or Visible/Global/Heavy (name effect). Put OS services (clipboard, window, dialog, registry, clock, process) behind fakeable interfaces. Non-Contained card or non-default resource budget = Decision class (4 options of that section) |
| Public API | Snippet + usage; interfaces, traits, or contracts implemented by steps |
| Agent surface | Surface (CLI, REST, MCP, library) + UI parity, or waiver (`tech-agent-access.md`) |
| Web UI | Dark-only vs dark+light + switcher (unsaid = Decision class); tokens/palette, responsive, density per pointer, entries vs table vs card, icon actions/tooltips, journeys, debug (`tech-web.md`, `tech-playwright.md`, `tech-test.md`); mockup page per step |
| Performance | Named hot paths, time/memory budgets, allocations per item |
| Errors | Expected failures, result types/codes, empty/missing/malformed/oversized input |
| Security | Trust boundaries; STRIDE threats and mitigations per external input |
| Limits | Threat, default/range, constant vs configurable, posture + why, register/policy slots (`tech-limits.md`) |
| Concurrency | Shared mutable state, TOCTOU, async interleaving, chosen primitive (Section 4.3) |
| Compatibility | Breaking changes to formats, public API, config keys, and migration |
| Dependencies | New packages/vendors/tools: id, exact version, purpose, license, alternatives including none (Section 4.7) |
| Architecture | Owning component, **May depend on** (break = Decision class + ADR, Section 4.6); under `/evolve` approved Spec delta **Architecture** binds (`workflow-evolve.md` Stage 4); new component/dep Overview row, section, component/flow diagrams in step `Docs` |
| Debug | Smallest repro command, filterable tests, traces |
| Misuse | Caller misuse, attacker abuse, and compile-time/call-site preventions |
| Scale | >10 identical call-site edits: approved script or codemod |
| Docs | Changed docs, Stage 1 mismatches (which side holds), out-of-scope doc gaps (Out + `/docs-repair`, or in scope) |

Use Section 4.16 question form with `**Source:** Sweep | Council | Plan | Requirements`.

## Stage 4 — Reconcile

- Cross-check request, requirements, answers, Sweep, councils, code, docs, ADRs, and Section 4.
- Record mutually exclusive choices as `C{n}` (`workflow-plan-templates.md` § Closing sections) via Section 4.13 → user choice → scope split.
- Align unclear doc/code/test SSOT (ask only if Decision class). Proceed to Stage 6 if no blocking fork remains; else Stage 5.

## Stage 5 — Decision Loop

Alternate Grill Me ↔ Council (`workflow-council.md`) until no blocking fork remains (Lite default; Full for `/council`, security, public API, or irreversible choices; verdict → `C{n}`; cap 3 iterations). Never write the plan with a blocking fork open (Autonomous mode: card it and plan around it).

## Stage 6 — Write Plan

Read `workflow-plan-templates.md` now.

- Path: user path, else `plans/plans_<slug>.md` (English; slug: lowercase, punctuation/whitespace → `-`, collapse/trim, fallback `task`).
- Write new/changed test cards to `spec/tests/<area>.md` first (`tech-spec.md` § Test card): cover every applicable `tech-test.md` class (happy, error, boundary, collection 0/1/2, absence, concurrency, trust-boundary) and Stage 3 edge/constellation/contradiction, or add `Out` with reason. State setup, action, and observable in **Content**. Write non-Contained cards only with approved **Host** answer (name effect + opt-in in **Content**; Autonomous without answer → Contained card + decision card).
- Mark new cards `proposed` (Interactive) or `active` (Autonomous). Before editing/retiring a card, run `reqtrace show <TEST-ID>` and plan a step for every listed test.
- Run `reqtrace check` (L4/L6 for unbuilt plan entries are expected; fix all other Errors).
- Write every section of `workflow-plan-templates.md` § Plan Structure in order from templates, using clickable relative links (Section 4.6). Do not present yet — run Stage 7.

## Step Rules

Soft budgets (justify overruns; never split an atomic cutover solely for count):
- ≤ 12 production files and ≤ ~3,000 production LOC per step (tests excluded; in Autonomous `/evolve` with a Builder, prefer ≤ ~5 files and ≤ ~600 LOC so each step fits one handoff); prefer additive edits.
- List a file as `primary` in multiple steps only when each increment delivers a complete tryable Experience.

Required:
- Freeze Target Solution file shape; write new types complete (signature, body, errors, tests) before consumers call them.
- Separate rename/move from behavior change; ship tests with the behavior they prove (never dump all tests at end).
- Order topologically with explicit `Depends on`; size steps so Before/After is reviewable; close with `Requirements fit`.
- ❗ Reject any `How` allowing >1 implementation or any primary-file `After` not in Target Solution shape.
- ❗ Reject any step `After` whose public signature or interface member differs from **API and interfaces**.
- Name the mockup page in `Context` for any page-building step when a mockup/reference design exists (checked in Step check UI parity).

**Slices:** group by tryable behavior, cut thin real slices (no faked end-to-end or throwaway scaffolding), build cross-cutting concerns in target shape, extract repeated patterns before a second slice copies them, preserve layer boundaries.

## Stage 7 — Coverage Check

❗ Walk twice after writing; patch until clean; re-run both walks and all four checks after every patch:

1. **Requirements walk:** re-read linked entries in full. Every in-scope requirement lands in Target Solution + step `Acceptance`; every test ID lands in step `Tests` with card **Content**; no applicable class lacks card or Out; no non-Contained card lacks **Host** answer; zero IDs in `How`.
2. **Conversation walk:** re-read conversation, answers, Sweep, council, and attached docs in full. Every ask, constraint, non-goal, named type/path/command, accepted proposal, rejected option constraint, and edge lands on an ID, card **Content**, Out, or `C{n}`. "Implied" without citation = gap.

Then run all four checks:
- **Link check:** every `#` link matches a heading slug.
- **Experience check:** every Expected Experience claim traces to a step `Experience`; every `Not yet` lands in a later block or Out.
- **Doc check:** every Impact hit and Doc delta lands in a step `Docs` or Out with reason.
- **Standalone check:** no step `How`/`Context` cites another step's content without linking a shared section (`workflow-plan-templates.md` § Shared Block).

## Completion

Present only when both walks pass. Chat: plan path only. Interactive: wait for explicit approval (Section 6). Autonomous: continue.

On Interactive approval, before `/implement` starts:
1. Set linked `proposed` requirements and cards to `active`.
2. Run `reqtrace accept --allow-gap "tests follow in /implement of plans/plans_<slug>.md"` per `tech-reqtrace.md` § Accept.

Questions or change requests are not approval (`tech-reqtrace.md` § Accept): patch, re-run Stage 7, wait again.
