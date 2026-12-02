# Review Templates

Load at `workflow-review.md` Stage 5, and from `workflow-dream.md` / `workflow-docs-repair.md` when writing findings. Rules live there.

## Shared Block (every finding)

Field order: `What` → `Why` → `Evaluate` → `How` → `[Context]` → `[Where]` → `Verify` (omit `Context` only with no constraint/source; omit `Where` when no file changes).

- Cover in `Why`: what is wrong, why it matters, and what breaks if left (caller, security, data, ops, release).
- Make `What`, `Why`, and `Evaluate` clear enough that a reader who did not write the code can accept or reject both finding and fix.
- Specify the concrete fix in `How` so another agent invents nothing (types, visibility, signatures, params, returns, call sites, validation, error paths, flow, concurrency, perf/security, state, rationale, edge cases). Reject multi-interpretation `How`, except when Consistency lists two Fix options.
- ❗ Include fenced **Problem** and **Fix** code in every `How` (real signatures + key bodies anchored by path/symbol; never stubs, comments-as-code, or intermediate shapes).
- Add a diagram in `Why`/`How` only where `tech-docs-templates.md` § Diagrams (In plans and reviews) calls for one (read it first; never replaces Problem/Fix).
- Cite external sources in `Context` (relative links, Section 4.6). `Where`: relative link, ~lines, symbol. `Verify`: exact Release command + expected result (record even if run; static: do not run).
- Set `Status: ⬜` on both the finding line and Summary **Findings** cell (Section 5); each new review file starts all rows at `⬜`. Include `Severity` only for Error and Performance.

```markdown
## {ID} - {Title}
Status: ⬜ · Severity: {High | Medium | Low} · Depends on: {IDs or —}
### What
### Why
{what is wrong; why it matters; what follows if left}
### Evaluate
Look at: {link / symbol or command}
Accept when: {observable check}
Must not change: {preserved behavior}
### How
Fenced **Problem** / **Fix** (extra snippets welcome).
### Context
### Where
### Verify
```

### Worked example

Copy the depth, not the content.

````markdown
## E1 - Export accepts a duplicate name
Status: ⬜ · Severity: High · Depends on: —
### What
`Export.Create` adds a second export for an existing name; `_Store.Contains` is never called.
### Why
Two "Report" rows violate REQ-EXPORT-NO-DUPLICATE; lookups return only the older row while users think their new report saved.
### Evaluate
Look at: [`src/Export.cs`](../src/Export.cs) `Create`
Accept when: second `Create("Report")` returns `ExportError.DuplicateName` and one row remains.
Must not change: first `Create("Report")` succeeds and returns its id.
### How
Problem ([`src/Export.cs`](../src/Export.cs) ~L20):
```csharp
public static Result<ExportId> Create(string name)
{
    return _Store.Add(name);
}
```
Fix:
```csharp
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
Test that must fail before the fix:
```csharp
[Test]
public async Task CreateTwiceWithSameNameReturnsDuplicateName()
{
    Export.Create("Report");

    Result<ExportId> second = Export.Create("Report");

    await Assert.That(second.Error).IsEqualTo(ExportError.DuplicateName);
}
```
### Context
Skeptic (parts). REQ-EXPORT-NO-DUPLICATE in [`spec/requirements/export.md`](../spec/requirements/export.md).
### Where
[`src/Export.cs`](../src/Export.cs) ~L20 `Export.Create` (primary)
### Verify
`dotnet test --project src/Export.Tests/Export.Tests.csproj -c Release --treenode-filter "/*/*/ExportTests/*"` → all pass, including `CreateTwiceWithSameNameReturnsDuplicateName`.
````

## Findings Overview

❗ Link every finding ID in Overview, **Findings**, and **Priority** to its heading (`#` + GitHub slug: lowercase, drop punctuation except `-`, spaces → `-`).

```markdown
| ID | Bucket | Title | Summary |
|----|--------|-------|---------|
| [E1](#e1---export-accepts-a-duplicate-name) | E | {title} | {one sentence with location} |
```

## Summary

Use tables, never prose paragraphs.
- **Release:** one line when Ready; one blocker block per blocker (`tech-reporting.md`) when Blocked. Keep **Release** and **Counts** frozen to the review that wrote the file; `/implement` updates only **Findings** Status.
- **Checks:** one row per hunt (`none` = ran clean; `n/a` requires reason; missing row = incomplete).
- **Priority:** ordered fix list or `none`.

```markdown
## Summary

**Release:** Ready for public release | Blocked by {IDs}

**Execution:** {build/test outcome, or `Not run — static review`}

**Counts:** Error {n} · Cosmetic {n} · Refactoring {n} · Performance {n}

**Hot paths:** {names or `none`}

### Findings

| ID | Status | Bucket | Result |
|----|--------|--------|--------|
| [E1](#e1---export-accepts-a-duplicate-name) | ⬜ | Error · High | {defect and location, one sentence} |

### Checks

| Check | Result |
|-------|--------|
| Security | |
| Limits | |
| Races | |
| Correctness | |
| API | |
| Agent access | |
| Trace | |
| Docs code | |
| Docs project | |
| Design decisions | |
| Orphans | |
| Tests | |
| Performance complexity | |
| Performance allocations | |
| Performance latency | |
| Performance throughput | |
| Performance memory | |
| Performance CPU | |
| Repo | |
| UI | |
| Debug | |
| Consistency | |
| Skeptic parts | |
| Skeptic whole | |
| Outsider | |
| Closing requirements | {or `n/a — not Closing Review`} |
| Closing verify | {or `n/a — not Closing Review`} |
| Closing leftovers | {or `n/a — not Closing Review`} |
| Closing briefing | {or `n/a — not Closing Review`} |
| Custom instructions | {`present` or `none`} |
| Skills | {loaded skills} |
| Unloaded trigger | {`none` or Error ID} |

### Priority

1. [E1](#e1---export-accepts-a-duplicate-name) — {what fix changes}
```

If zero findings: Findings row `| — | — | — | none |`, Priority `none`. Patch before Completion if any Checks row, Findings row, Status, or heading anchor is missing/broken.

## Output Modes

- **File mode (default):** write `reviews/review_<slug>_<iteration>.md` (from 1); never repost blocks in chat (`workflow-review.md` § Completion).
- **Chat-only** (only on `chat only` / `ohne Review-Datei`): output all sections in chat, no file.

## Review File Sections

1. Findings Overview · 2. Summary · 3. Scope · 4. Test Execution · 5. Perspective Sweep (`tech-sweep.md`, Skeptic + Outsider rows) · 6. Errors · 7. Cosmetic Issues · 8. Refactoring Opportunities · 9. Performance and Allocations · 10. Priority Action List.

Write `none` for empty bucket sections; never omit them.

```markdown
## Scope

**Mode:** full review
**Loaded skills:** tech-csharp.md, tech-test.md, tech-tunit.md, tech-docs.md, tech-spec.md, tech-sweep.md
**Read:** architecture Overview, § Export · domain § Export names
**In scope:** [`src/Export.cs`](../src/Export.cs) · [`src/Export.Tests/ExportTests.cs`](../src/Export.Tests/ExportTests.cs)
**Excluded:** {paths and why, or `none`}

## Test Execution

| Command | Result |
|---------|--------|
| `dotnet build src/Export/Export.csproj -c Release` | 0 warnings, 0 errors |
| `dotnet test --project src/Export.Tests/Export.Tests.csproj -c Release --treenode-filter "/*/*/ExportTests/*"` | 12 passed, 0 failed |
```
