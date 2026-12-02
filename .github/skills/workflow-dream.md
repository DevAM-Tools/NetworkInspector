# Dream Workflow

Load on `/dream` or from `workflow-evolve.md` Stage 5. Load now: `tech-spec.md`, `tech-reqtrace.md`, `tech-reporting.md`, `tech-docs.md`. Apply `copilot-instructions.md`.

**Purpose:** Consolidate and repair repository knowledge — domain pages, requirements, test content, trace links, and docs — into one consistent state.

Edit knowledge only. ❗ Never change production code or tests here; turn needed code changes into review findings.

## Modes

| Mode | Scope | When |
|------|-------|------|
| `touched` | Areas and domain topics of last slice | End of each `/evolve` slice |
| `full` | All areas, one at a time | On request; `/evolve` proposes after 10 slices or 20 inbox lines |

In `touched` right after a Ready Closing Review of the same slice — when nothing changed since except `reviews/` and `spec/state.md` — reuse that review's Docs hunt for Stage 5 items 2–3 and cite the review file in the run report. Run Stages 1–4, Stage 5 item 1, and Stage 6 in full.

In `full` on a ≤ 200k-token context window, process one area per session and record position in `spec/state.md`.

## Authority

Decide alone only when nothing contradicts it and one holds:
- Meaning stays unchanged (merge duplicate, fix typo, move to home, add index row).
- Code and a passing test both prove the fact and no requirement conflicts.
- Stale trace link has one clear new target by search.

Always write a card (`tech-reporting.md`) when:
- A requirement's obligation would change.
- Two active requirements conflict.
- Requirement, test, and code disagree.
- Two domain sources disagree.
- A requirement's code is gone.

Retire duplicate requirements with `Replaced by`. Never rename an ID. Never delete an entry holding a fact until moved to its home.

## Stages

Run per area; re-read each file before editing (`tech-spec.md` § Editing shared knowledge).

### 1 Check
Run `reqtrace check`, then search remaining `tech-spec.md` integrity checks. Book every Error, open area gap, and miss. In `full` with .NET tests, run `check --results` after Stage 5 tests.

### 2 Domain
1. Empty `inbox.md` line by line into existing or new pages.
2. Merge duplicate entries; keep all sources.
3. Card conflicts; keep both marked until answered.
4. Remove obsolete facts; move non-domain facts to their home.
5. Split pages over ~200 lines by subject; refresh `index.md`.
6. Match glossary terms against code names; fix glossary or file a finding.

### 3 Requirements
1. Read the area as one contract; grep key terms across other areas and read hits.
2. Retire duplicates or card conflicts. Before retiring/merging: run `reqtrace show <ID>` and move listed cards to the surviving entry. For UI entries, check `workflow-requirements.md` § What gets an ID (look details vs use-changing presentation rules).
3. Tighten adjective/source-dependent Done-whens if meaning holds; else card.
4. Move leftover `proposed` entries to a card.

### 4 Test content
1. Read `tech-test.md` now; walk applicable classes per requirement and add a `proposed` card or `Out` with reason for missing classes.
2. Merge duplicate cards; flag empty `Content` as a gap.
3. For a lost marker on an existing proving test, file a finding to restore the marker (keep `Status ⬜` until restored and verified); if no test proves the card, set `Status ⬜` and file a finding.

### 5 Code and docs
1. Repair `Built in` links the same way.
2. Run Sync check (`tech-docs.md`) on area docs; fix doc-side drift under § Authority. Large drift → recommend `/docs-repair` (do not start it).
3. Read `tech-docs-templates.md` § docs/architecture.md now; verify each area component has its Overview row, section, component-diagram edges, and required flow diagram; add missing doc-side items (including new unnamed areas).
4. In `full`, run the full test suite; reset failing requirements to `Met ❌` and file a finding.

### 6 Close
- Run `reqtrace check` → 0 Errors, except C3 on cards whose requirement this dream reworded (list under **Not done** for next review's **Meaning** hunt; the writer never confirms its own change).
- Never run `accept` (no user approval here).
- Read `workflow-review-templates.md` now when filing code-side fixes in `reviews/review_dream-<slug>_<n>.md` for `/implement`.
- Update `Last dream` in `spec/state.md` from `git rev-parse --short HEAD`.

## Completion

Output the run report (`tech-reporting.md`) in chat. **Outcome** states counts per stage: fixed, merged, retired, cards, findings; never recap fixed items.
