# Plan Templates

Load at `workflow-plan.md` Stage 6. Rules live there.

## Plan Structure

1. Step Overview (linked rows)
2. Expected Experience
3. Requirements (links to area files)
4. Test cases (index; cards live in `spec/tests/`)
5. Summary / Context Anchor
6. Target Solution
7. Slices
8. API and interfaces (immediately before steps)
9. Steps (Shared Block; last = Requirements fit)
10. Edge Cases and Risks
11. Decisions & Trade-offs (`C{n}`; omit if none)
12. Open Questions (blockers per `tech-reporting.md`)
13. Closing Summary

## Step Overview

Keep narrow. Link every Step cell to its heading (`#` + GitHub slug: lowercase, drop punctuation except `-`, spaces → `-`).

```markdown
| Step | Status | Delivers |
|------|--------|----------|
| [Step 1 — Create export](#step-1---create-export) | ⬜ | {one sentence} |
| [Step 2 — Requirements fit](#step-2---requirements-fit) | ⬜ | Every requirement Met |
```

## Expected Experience

Place directly after Step Overview; aggregate step `Experience` without new claims.
- Use `### Result` when unphased; use `### Phase {P} — {title}` when phased (>10 steps or multiple areas; each step in one phase).
- Describe cumulative state; mark additions with `New:`. Provide a runnable `How to try`. Cover every `Not yet` in a later phase or Out (last block: `nothing` or Out).

```markdown
## Expected Experience

### Phase 1 — Create and list exports
Steps: [Step 1](#step-1---create-export) · [Step 2](#step-2---list-exports)
After this phase a person can: create an export and see it listed.
They should see: one row per export; duplicate name shows an error.
How to try: `dotnet run --project src/App -c Release -- export create Report`
Not yet: deleting an export.
```

## Requirements

```markdown
## Requirements

Source: [spec/requirements/export.md](../spec/requirements/export.md) — REQ-EXPORT-CREATE, REQ-EXPORT-NO-DUPLICATE
```

## Test cases

```markdown
| ID | Case | Step | Status |
|----|------|------|--------|
| [TEST-EXPORT-NO-DUPLICATE](../spec/tests/export.md#test-export-no-duplicate) | Duplicate name rejected | [Step 2](#step-2---list-exports) | ⬜ |
```

Mirror card `Status`. Plan test code never replaces card **Content**.

## Summary / Context Anchor

Include every line; write `none` when empty.

```markdown
## Summary / Context Anchor

**Goal:** {one sentence: what exists after the last step}
**Loaded skills:** tech-csharp.md, tech-test.md, tech-tunit.md, tech-docs.md, tech-spec.md, tech-sweep.md
**Read:** architecture Overview, § Export · domain § Export names · missing: docs/concepts.md
**Sweep:** {table of `tech-sweep.md`}
**Councils:** {links or `none`} · **Decision Loop:** {n} iterations
**Topics:**
- Outcomes: {settled decision} ({Covered: source | Assumption | Decision: Q{n} or C{n} | n/a — why})
- {one line per Stage 3 topic, in table order}
**Assumptions:** {default taken — what changes if wrong}
**Step dependencies:** Step 2 → Step 1 · Step 3 → Step 1, Step 2
**Coverage:** {both tables of § Coverage tables}
```

## Target Solution

- Show concrete end state in snippets (types, files, APIs, data flow, invariants, algorithms); no slogans or step order.
- Map every requirement to a design element (do not paste Done-when); justify or cut unrequired design.
- SSOT for file layout, data flow, invariants, and algorithms (**API and interfaces** is SSOT for signatures).
- **Limits:** one row per limit (threat + posture required); cover each with `tech-limits.md` § Tests cards.
- **Doc delta:** one line per changed doc (`tech-docs.md` § Doc set); add an ADR for decisions with rejected options and agreed architecture changes; land domain facts in `docs/domain/`.

```markdown
| Limit | Default · range | Kind · who | Posture · why |
|-------|-----------------|------------|---------------|
| Import size (memory exhaustion) | 1 GB · 1 MB–host RAM | config · end user | secure: untrusted files |
```

## Slices

One line per slice (steps + tryable outcome; `workflow-plan.md` § Step Rules):

```markdown
## Slices

1. Create and list — Steps 1–2 — create an export and see it listed.
2. Reject duplicates — Step 3 — second create with same name returns visible error.
```

## API and interfaces

Place immediately before steps; show signatures and wiring (no bodies) with file links above each fence.
- **Public API:** signatures + usage snippet (locked per Section 4.12).
- **Interfaces:** members, implementers, callers in target language. Keep heading with one sentence if none exist.

````markdown
## API and interfaces

### Public API — [`src/Export.cs`](../src/Export.cs)
```csharp
public static class Export
{
    public static Result<ExportId> Create(string name);
}
```
Usage:
```csharp
Result<ExportId> created = Export.Create("Report");
```

### Interfaces — [`src/IExportStore.cs`](../src/IExportStore.cs)
```csharp
public interface IExportStore
{
    Result<ExportId> Add(string name);
    bool Contains(string name);
}
```
`FileExportStore` implements `IExportStore`; `Export.Create` calls `Add`.
````

## Shared Block

Follow the exact heading order in the skeleton below (`/implement` appends `Step check`). Always include `What`, `Why`, `How`, `Experience`, `Acceptance`, `Docs`, `Verify`, `Debug`; include `Tests` when shipping behavior, `Public API` when changing public surface, `Size` if near/over budget, `Context` when constraints/sources apply, `Where` when touching files, `If it fails` on schema/state/external risk.

- Specify concrete implementation in `How` so another agent invents nothing (types, visibility, signatures, params, returns, call-site edits, validation, error paths, control/data flow, concurrency, perf/security, state, edge cases).
- ❗ Make every step stand on shared sections (Context Anchor, Target Solution, **API and interfaces**) and itself: a Builder reads nothing else. Never write `as in Step 2` or `see above`; cite symbol + shared heading. Repeat every step-bound constraint (**Topics**, Assumption, `C{n}`) in `How` or `Context`.

```text
Wrong How: "Wrap the remaining constructs the same way as in Step 1."
Right How: "Wrap base lists and `where` clauses via `LineWrapper.TryBreakAt` (Target Solution § LineWrapper): break before `:` and each `where`, +4 spaces, per Target Solution § Break points."
```

- ❗ Put fenced **Before** and **After** code in every `How` (current code → Target Solution signatures + key bodies, anchored by path/symbol; never stubs or intermediate shapes; new file: After only; Requirements fit: skip unless blocked).
- Cite external references in `Context`. Extra snippets are welcome but never replace Before/After or card **Content**. Add a diagram only where `tech-docs-templates.md` § Diagrams (In plans and reviews) calls for one (read it first; never replaces Before/After).
- `Where`: relative link, ~lines, symbol, role (`primary`, `call-site`, `additive`).
- `Docs`: every Impact-search doc (link + section per `tech-docs.md` § Doc set) and code comment work (contract docs + Related, block comments, tags, sections, `Sync:` pairs), or `none — {why}`. Include doc comments for new members in `After`.
- `Verify`: exact Release command per tech skill + expected result.

```markdown
## {ID} - {Title}
Depends on: {steps, or none}
### What
### Why
### How
Fenced **Before** / **After**.
### Experience
After this step a person can: …
They should see: …
How to try: {command | Playwright spec | usage snippet}
Not yet: …
### Acceptance
- [ ] {observable check}
### Tests
- TEST-EXPORT-NO-DUPLICATE — {add | run}
### Public API
### Size
Prod files: {n} · ~LOC: {n} · over budget because: {or n/a}
### Context
### Where
### Docs
- [docs/architecture.md](../docs/architecture.md) § {component} — {what changed}
- Code: doc comments on {members}; `Sync:` pair {file ↔ file}
### Verify
### Debug
Reproduce: …
First probe if red: …
UI: {headless Playwright trace / n/a} (headed only when asked to watch)
Collision: other agents locking build or test?
### If it fails
```

### Worked example

Copy the depth, not the content.

````markdown
## Step 3 - Reject a duplicate export name
Depends on: Step 1
### What
`Export.Create` returns `ExportError.DuplicateName` when the store already holds the name.
### Why
Duplicate names make the older export unreachable by name.
### How
Check `_Store.Contains(name)` before `_Store.Add(name)` using ordinal case-sensitive comparison. Add `DuplicateName` after `EmptyName` in `ExportError`.

Before ([`src/Export.cs`](../src/Export.cs) `Create`):
```csharp
public static Result<ExportId> Create(string name)
{
    return _Store.Add(name);
}
```
After:
```csharp
/// <summary>Creates an export under a name unique in the store.</summary>
/// <returns>New id, or <see cref="ExportError.DuplicateName"/> if the name exists.</returns>
public static Result<ExportId> Create(string name)
{
    // Names are unique per store; reject before adding to avoid partial rows.
    if (_Store.Contains(name))
    {
        return Result<ExportId>.Fail(ExportError.DuplicateName);
    }

    return _Store.Add(name);
}
```
### Experience
After this step a person can: submit a name twice and see a duplicate error.
They should see: `An export named "Report" already exists.` and one row in the list.
How to try: run `dotnet run --project src/App -c Release -- export create Report` twice
Not yet: case-only differences still count as distinct.
### Acceptance
- [ ] Second create prints the duplicate-name message.
- [ ] `export list` prints one row titled Report.
### Tests
- TEST-EXPORT-NO-DUPLICATE — add
### Public API
Signature unchanged; adds `ExportError.DuplicateName`.
### Where
- [`src/Export.cs`](../src/Export.cs) ~L20 `Export.Create` (primary)
- [`src/ExportError.cs`](../src/ExportError.cs) `ExportError` (additive)
### Docs
- [README.md](../README.md) § Errors — add `DuplicateName` row
- Code: doc comments on `Create` (`<returns>`) and `DuplicateName`
### Verify
`dotnet test --project src/Export.Tests/Export.Tests.csproj -c Release --treenode-filter "/*/*/ExportTests/*"` → all pass, including `CreateTwiceWithSameNameReturnsDuplicateName`.
### Debug
Reproduce: run `Verify` filtered to that single test.
First probe if red: do both calls share one store instance?
UI: n/a
Collision: rerun once alone before editing code.
````

```text
Wrong How: "Add duplicate detection to the export logic and handle the error appropriately."
           (type, check, error, message all left for the executing agent to invent)
```

## Requirements fit (last step)

```markdown
## Step {N} - Requirements fit
Depends on: all prior steps
### What
Walk the built solution as a user; verify every scoped requirement and test ID.
### Why
A green build can still miss user outcomes.
### How
- Re-read linked entries and cards; ignore implementer intent.
- Per requirement: run Done-when through the real boundary, cite evidence, confirm `Met ✅` and `Built in` in the area file.
- Per card: confirm Content exists as a falsifiable marked test (`Status ✅`).
- Tick ✅ only with zero caveats; any ❌ or leftover ⬜ = blocker (`tech-reporting.md`).
### Experience
Every Done-when runs without reading source.
### Acceptance
- [ ] Every scoped requirement Met ✅
- [ ] Every test ID ✅
### Docs
none — verification step only; all doc updates landed in prior steps.
### Verify
`reqtrace check` (.NET: `--results artifacts/trace-results`) → `0 errors`; zero leftover ⬜.
### Debug
Re-run failing Done-when alone; rule out collision before redesign.
```

## Coverage tables

Place both in Context Anchor; include every requirement, test ID, answer, and dropped item (with reason).

```markdown
**Coverage (requirements → plan):**

| ID | Lands in |
|----|----------|
| REQ-EXPORT-CREATE | Target Solution · Step 2 Acceptance |
| TEST-EXPORT-NO-DUPLICATE | Step 2 Tests |

**Coverage (conversation → plan):**

| Item | Source | Lands in |
|------|--------|----------|
| {one-line item} | User · Q{n} · Sweep · Council · Doc | REQ-… · TEST-… · Step {n} · C{n} · Out ({reason}) |
```

## Closing sections

Map every **Edge Cases and Risks** row to a step, card, `C{n}`, or Out with reason. State both options, decider, and trade-off in each `C{n}`. Write **Closing Summary** in three sentences: end state, exclusions, first command.

```markdown
## Edge Cases and Risks

| Case or risk | Handled by |
|--------------|------------|
| Empty name | Step 1 guard · TEST-EXPORT-EMPTY-NAME |
| Two parallel creates | Out — single-threaded CLI (C1) |

## Decisions & Trade-offs

- **C1 — Check then add without lock.** Options: atomic `TryAdd` · check-then-add in `Create`. Chosen by: Q3 (single-threaded CLI). Gives up: parallel-caller safety.
```
