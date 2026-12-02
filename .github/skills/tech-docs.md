# Documentation Standards

Load whenever code, comments, or project docs are in scope (`/plan`, `/implement`, `/review`, `/docs-repair`). Applies Section 4.6; language syntax lives in each language skill's **Comments and docs** section; templates in `tech-docs-templates.md`.

## Doc set

| Doc | Holds | Belongs here when |
|-----|-------|-------------------|
| `README.md` | Purpose, quickstart, build/test, doc links | Newcomer needs it first |
| `docs/architecture.md` | **Overview** (component table: folder, entry, responsibility, may depend on); per component: flows, invariants, **Easy to miss** | Defines responsibilities and allowed dependencies |
| `docs/concepts.md` | Cross-component models, algorithms, formats, state machines | Explains internal solution mechanics |
| `docs/domain/` | Glossary, sourced domain rules, external facts (`tech-spec.md` § Domain knowledge) | True even if code were rewritten |
| `docs/decisions/<slug>.md` | Context, decision, rejected options, consequences | Answers "why A not B" |
| `docs/agents.md` | How agents call the product (`tech-agent-access.md`) | Agent needs it to use software |
| `spec/` | Requirements, test content, trace, loop state (`tech-spec.md`) | States what software must do |

- ❗ Keep at minimum `README.md` and `docs/architecture.md` per project (single-component projects may use `## Architecture` in `README.md`). Create missing ones on production edits (Overview from build files + touched component sections).
- Create `concepts.md`, `docs/domain/`, and ADRs with their first fact; never create empty shells.
- Use relative links (Section 4.6): e.g. from `plans/`/`reviews/`, [`src/Foo.cs`](../src/Foo.cs). Bare backticks, absolute paths, and unlinked names are insufficient.
- Optional: `docs/guides/<slug>.md`, `CHANGELOG.md`. Keep contracts in doc comments and why-comments at code; docs link symbols instead of copying signatures.
- Never cite git-ignored workflow folders (`plans/`, `reviews/`, `councils/`, `illustrations/`, `docs-repair/`) from product docs; move durable outcomes to their home in the same run (Section 4.6).

## Reading tiers

Read only what the task needs; read a whole doc only when scope covers it.

| Tier | Read | When |
|------|------|------|
| 1 | `README.md`, architecture **Overview** | Before any plan, edit, or review |
| 2 | In-scope component architecture sections | Component in scope |
| 3 | Matching concept, domain, ADR entries | Task uses term/component (`docs/domain/index.md` → grep → heading) |

- **Builder** (`workflow-evolve.md` § Builder): tier 1 = architecture Overview; tiers 2–3 = docs named in step `Docs`/`Context` (read `README.md` only if `Docs` names it).
- Keep tier-1 Overview within one screen; move detail to component sections.
- Record read docs in plan Context Anchor or review Scope: `Read: architecture Overview, § Import · domain § Credit note`. Note missing non-mandatory docs there, continue from code, and recommend `/docs-repair`.

## Architecture stays true

- Treat Overview **May depend on** as a hard dependency contract (Section 4.6).
- Link each component's architecture section from its entry type (or module/namespace doc).
- Name types and paths in architecture — never signatures or per-file lists.

## Diagrams

- Never draw ASCII art; read `tech-docs-templates.md` § Diagrams before drawing.
- ❗ Keep required component and flow diagrams in `docs/architecture.md` (`tech-docs-templates.md` § docs/architecture.md), covered by Impact search and Sync check.

## Doc comments

Document every type and member, private included (Section 4.6). When the name says everything, state what it cannot: unit, range, empty meaning, ownership, cost.

| Field | States | When |
|-------|--------|------|
| Summary | Behavior in caller terms (never reworded name) | Always |
| Parameters | Meaning, unit, valid range, empty/absent meaning | Each param |
| Returns | Meaning; failure value | Non-void |
| Errors | Error/exception + condition | Can fail |
| Side effects | I/O, state change, events, logging | Any |
| Thread safety | Per language skill | Shared types |
| Cost | Complexity, allocation, blocking | Hot path / non-obvious |
| Omitted validation | Unchecked input, why, caller guarantee | Section 4.1 |
| Example | Typical call + order | Public entries / non-obvious |
| Related | § References | Bound items exist |

Add role, lifecycle, ownership, and invariants on types.

```text
Wrong: Gets the rejected count.
Right: Counts invoice rows in the file that failed validation; 0 when none failed.
```

## References

- **Related** (1–4 checked links in doc comment): link only items bound in meaning (parser ↔ formatter, request ↔ response, invariant holder, options/limits, error type), hidden dependencies, or easy-to-forget co-changing items. Never list call sites/usages (tools find them; lists rot).
- Use the language's compiler-checked link form.
- **`Sync:`** marks non-compiler couplings (config key, CLI ↔ README table, schema ↔ type, event string, fixture ↔ format). Place at **both** ends naming path + symbol/section. For >2 parties or prose ends, add to component **Easy to miss**.

```text
Wrong (usages):  Related: called by ImportCommand, ReplayCommand, BatchScheduler.
Right (meaning): Related: InvoiceBatch (model filled by this reader).
                 Sync: README.md § Options table (--input).
```

## Inline comments

- Lead every semantic block of non-trivial bodies with an intent/watch-out comment (Section 4.6).
- ❗ **Comment-only read:** ensure signatures, doc comments, and block comments alone tell the full flow.
- Explain purpose, motivation, linked domain/concept background, rejected simpler approach, and branch edge cases. Tag greppable comments:

| Tag | Use for | Must state |
|-----|---------|------------|
| `Invariant:` | Condition other code relies on | Condition + dependents |
| `Perf:` | Optimization / hot-path constraint | Gain, cost, what breaks it |
| `Security:` | Security decision (Section 4.2) | Threat, mitigation, rejected option, residual risk |
| `Sync:` | Non-compiler coupling | Other end + what must match |

- Never write history ("was", "previously"), commented-out code, author names, dates, `TODO`/`FIXME`/`HACK` (Section 4.1), tracking IDs, or syntax restatements.

```text
Wrong: // Loop over lines (changed from string split)
Right: // Walk report lines. Perf: slicing avoids per-line string allocation.
       // Trim trailing '\r' from Windows reports before prefix check.
```

## Large files

- Group members by responsibility/flow stage in call order using the language's section marker; name for what they do (`Line parsing`), never member kind (`Fields`, `Helpers 2`).
- Omit redundant file headers repeating the type/module doc. Split files with two unrelated purposes (Section 4.9).

## Impact search (before editing)

Run in `/plan` Stage 1 and before the first edit per file (Section 4.1):
1. Read component architecture section including **Easy to miss**.
2. Read doc comments, **Related**, and `Sync:` lines of target items.
3. Grep changed/renamed/removed symbols, paths, options, keys, and messages across code, docs, and config.
4. Grep touched items in other files' `Sync:` lines.
5. Classify every hit: affected (edit) or unaffected (1-line reason).

Bring all new/changed members and created couplings to standard; log untouched pre-existing gaps once (plan Out / run report **Not done**) recommending `/docs-repair`.

## Sync check (before ✅)

Run at plan-step close, per finding fix, and in review **Docs** hunt (scope: touched files + Impact hits):
1. Re-read doc and block comments of changed members vs new body (params, returns, errors, branches, units, cost, tags, Related).
2. Verify touched architecture sections, diagrams, concepts, domain entries, guides, README, ADRs, and `Sync:` partners match new truth.
3. Verify boundaries, deps, flows, and invariants hold (or architecture + ADR updated).
4. Verify learned knowledge landed in its home.
5. Grep every link, path, and backticked symbol; verify documented commands run (full review) or match build files (static review).
6. Verify zero history comments and zero facts copied outside their home.

Record one line at close:
```text
Sync check: updated docs/architecture.md § Run (Easy to miss), docs/domain/billing.md § Retention · unaffected README.md (no option change)
```

## Review severity

- **Error:** missing/contract-less doc comment; usage-listing Related; failed comment-only read; stale doc/comment/diagram; missing minimum doc (§ Doc set); missing required diagram; component-diagram edges ≠ **May depend on**; ASCII art; invalid SVG form (`tech-docs-templates.md`); history comment; unapproved/undocumented architecture break; uncaptured knowledge; redundant file header; missing `Sync:` end; broken link/path/symbol; failing documented command; fact copied outside home.
- **Cosmetic:** comment restating code; missing tag; non-content section name (`Helpers 2`); Overview >1 screen.
- Change-scoped reviews (Step check, finding fix) file untouched pre-existing gaps once as one non-blocking Refactoring finding naming `/docs-repair`; file-scoped `/review` files them as Errors.
