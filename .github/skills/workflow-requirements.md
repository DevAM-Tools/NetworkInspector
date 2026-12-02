# Requirements Workflow

Load on `/requirements`, or from `/plan` or `/evolve`. Load now: `tech-spec.md`, `tech-reqtrace.md`. Apply `copilot-instructions.md`. Never implement, edit production code, or write a plan.

**Purpose:** Maintain one atomic, contradiction-free requirement list per project. Each entry states one obligation (`shall`, `shall not`, `shall exhibit`). Stay implementation-far: types, files, APIs, frameworks, and tests belong in `/plan`.

## Modes

| Mode | When | Result |
|------|------|--------|
| Full | First project requirements; `/requirements` | `spec/index.md` + area files |
| Delta | `spec/` exists; `/evolve`; new request | Area file edits + Spec delta (skips Stage 2 unless user group, boundary, or scope cut changes `spec/index.md`) |

If the user supplied requirements, read the file in full (Section 1), keep their IDs, and import per `tech-spec.md`. Ask before turning a task list or design into shall-statements.

## What gets an ID

- Assign an ID only to one `shall`, `shall not`, or property (`tech-spec.md` § IDs). Never assign IDs to intro, headings, context, boundary, stories, examples, notes, cross-references, or open questions.
- State every obligation in this list only; move prose obligations into the list and turn behavior-forbidding cuts into requirements. Never keep a second list of behaviors, limits, or KPIs.
- Keep UI requirements focused on function, behavior, information, or layout that changes use — never per look detail (radius, shadow, spacing = style token; recurring pattern = `tech-web.md` § Visual language).
- Never drop a use-changing presentation rule (icon actions, shortened-text tooltips, state-marked entries) when merging or consolidating.

```text
Wrong: REQ-JOBS-CARD-RADIUS "Job cards shall have a 6 px corner radius." → style token.
Keep:  REQ-JOBS-STATE-MARK "Each job entry shall show its state as a colored stripe and the state word." → changes use.
```

## Atomic

- Write one independently acceptable/rejectable obligation per entry. Split outcomes that pass or fail independently; never split steps/widgets of one outcome or write implementation tasks.
- One claim, one ID: cite existing IDs instead of restating. Never cap count; omit nothing required.

```text
Split: "The system shall export a CSV file and send it by mail." → REQ-EXPORT-CSV + REQ-EXPORT-MAIL (mail can fail while export holds).
Keep:  "The list shall show name, date, and size of each export." → one ID (three columns of one outcome).
Wrong: REQ-EXPORT-ADD-SERVICE "Add an ExportService class." → implementation task (/plan).
Wrong: REQ-EXPORT-GOOD-UX "The export shall be user-friendly." → uncheckable.
```

## Contradiction-free

❗ Check every new entry against the existing spec before writing: read its area file in full, grep key terms across other areas, and read hits.

- Never publish two entries that one situation cannot satisfy together; merge, drop, or decide.
- A narrower entry may add a limit the broader allows (cite broader ID); denying the broader conflicts.
- Contradiction with an `active` requirement:

| Situation | Do |
|-----------|----|
| User clearly replaces it | Retire old ID, mint new ID, show both under **Conflicts resolved** |
| Unclear which holds | Card (Section 4.16); keep old ID `active` |

- Use one term for one meaning everywhere (`docs/domain/` glossary). Undecided forks are questions, never `open`/`TBD` requirements.

```text
Conflict: REQ-EXPORT-OFFLINE "create without network" vs "upload on creation" → card; old stays active.
Narrower: REQ-IMPORT-FILE vs REQ-IMPORT-SIZE-LIMIT "reject above import limit (limits REQ-IMPORT-FILE)" → both hold.
Term:     "user" means operator in one entry and API client in another → name each actor.
```

## Stages

1. Gather → 2. System picture (Full only) → 3. Behavior & properties → 4. Agent access → 5. Grill Me → 6. Write → 7. Coverage → 8. Council.

### Stage 1 — Gather

Read `spec/index.md` and attached docs in full (Section 1). Record only user/source facts; never invent groups, neighbors, KPIs, or limits. Capture domain facts (`tech-spec.md` § Domain knowledge).

### Stage 2 — System picture

Write `spec/index.md` so a newcomer needs no code. Prose only; no IDs.

```markdown
# Spec — {system}

{Who asked, the job, why now, what this is, who it serves, where it sits.}

## User groups
- {group, ≥1} — {expectations and differences}

## Boundary
{Operating context (desk, CI, embedded, unattended, on/offline — not hosting design); inside vs outside; edge neighbors; boundary inputs/outputs and how each group recognizes results.}

## In scope
## Out of scope
{Cuts; never restate a shall-not that has an ID.}

## Areas
{Table per tech-spec.md}
```

Omit a section only when settled as inapplicable; never leave blank or write "n/a". Never invent types, folders, frameworks, or test files. User-required products/constraints may appear in shall-statements while the ID names the subject.

### Stage 3 — Behavior and properties

Group entries by area (`tech-spec.md` § Requirement entry); start new entries as `proposed`:
- **Shall** — *The system shall …*
- **Shall not** — *The system shall not …*
- **Property** (quality, KPI, performance, limit) — *The system shall exhibit …* (measure, target, stakeholder; no cache/allocation recipes).

Put user stories (*As a {group}, I {interaction}, so that {outcome}. → REQ-…*) under `## User stories` when helpful; they never replace requirements.

Write **Done-when** with **actor**, **boundary action**, and **observable** so anyone runs it without reading code. Rewrite adjectives into concrete examples; if only the user knows the threshold, treat as Decision class.

```text
Reject: Export works · API is robust · add ExportService · summary.json projects.length==2 · use Dictionary cache
        · The system shall let an operator create an export (shall-sentence) · it builds · tests exist · docs updated
Accept: The operator submits "Report" and sees one row titled Report.
Accept: The user raises the import limit in Settings from 1 GB to 4 GB, sees why it exists and its range, and imports a 3 GB file.
```

### Stage 4 — Agent access

For any new application or user-visible capability, add agent-surface requirements (`tech-agent-access.md`) or waiver `REQ-AGENT-NONE` with reason. Ask only if Decision class; else propose in Spec delta.

### Stage 5 — Grill Me

Ask only Decision-class points (Section 4.16) in one batch; log others under **Assumptions**. Never re-ask; follow up only on new ambiguity citing prior answers.

Common Decision-class topics: user groups, boundary, exclusions, hard constraints (legal/platform/offline/data residency), limits in user terms (`tech-limits.md`), requirement conflicts. Never ask about API signatures, test content, Playwright journeys, file shape, or types (`/plan`).

```text
Ask:        "May exports leave the machine?" → security posture (Decision class).
Assumption: "Which date format?" → operator locale; log what changes if wrong.
Never ask:  "Should the store be an interface?" → /plan decides.
```

Use Section 4.16 form with `**Source:** Requirements` (under `/evolve`, write cards to `spec/open.md`). Leave zero open forks in the list.

### Stage 6 — Write

- Edit per `tech-spec.md` § Editing shared knowledge; update `spec/index.md`.
- Before retiring, replacing, or rewording an entry: run `reqtrace show <ID>` and list affected cards/tests under **Conflicts resolved** or Spec delta (`/plan` updates them).
- Run `reqtrace check` → 0 Errors (`proposed` raises no L4; fix F1–F5, L1).
- Start `Met` as `⬜`; tick only after Done-when **ran**. In Delta mode, read `tech-reporting.md` § Spec delta now and write the Spec delta.

### Stage 7 — Coverage

Re-read conversation and attached docs in full. Map every ask, group, boundary fact, I/O, exclusion, obligation, and non-goal: obligations land on IDs (never headings), orientation on prose. Patch and re-run on duplicates, conflicts, or unmapped obligations. Place Coverage table in Spec delta (Full mode without Spec delta: `reviews/delta_<slug>.md`; never inside `spec/`).

### Stage 8 — Council

❗ Read `workflow-council.md` now and run Spec mode on new/changed/retired entries, touched areas, and Coverage. (Skip under `/evolve`: `workflow-evolve.md` Stage 2 runs it on the full delta.) Apply verdict gaps:
- `add`/`fix`: edit per Stage 6, update Coverage, run `reqtrace check` once after last gap.
- `ask`: one follow-up Grill Me round (`**Source:** Council`).
- `out`: add proposed exclusion to Spec delta.

Fill the Spec delta **Council** line (`tech-reporting.md`); never present a Spec delta for approval without it.

```text
Wrong: Council flags "no full-disk case"; agent calls it minor and omits it from delta.
Right: Add REQ-EXPORT-DISK-FULL as proposed (Source: Council) and list `add` on the Council line.
```

## Completion

In chat, give delta path, one-line goal verdict, and every risk ordered by impact (never cap/drop risks). Put blocking questions in Section 4.16 form.

Approval activates entries:

| Run | Approver | Then |
|-----|----------|------|
| `/requirements` alone | User in chat | Set entries `active`; run `reqtrace accept --allow-gap "cards and tests follow in /plan"` per `tech-reqtrace.md` § Accept |
| From `/plan` Stage 0 | Plan approval | `workflow-plan.md` § Completion |
| From `/evolve` | Gate A | `workflow-evolve.md` § Gate A |

Approval requires explicit words (`tech-reqtrace.md` § Accept); questions or comments leave entries `proposed`.
