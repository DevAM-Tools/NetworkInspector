# Instruction and Skill Authoring

Load when `.github/copilot-instructions.md`, `.github/skills/**`, `.github/prompts/**`, `.cursor/**`, `.claude/skills/**`, `.agents/**`, `AGENTS.md`, `CLAUDE.md`, or `custom_instructions.md` is in scope.

The reader is an agent, sometimes a weak one with 100k tokens. Every token is paid on every load. Quality beats length: never shorten text if it degrades agent behavior.

## Rules

- Write short, imperative English — one rule per bullet (`Do X.` · `Never X.`).
- Mark with ❗ sparingly (target ≤ 15 in `copilot-instructions.md`, ≤ 3–6 per large skill, 0–2 in small/template files) and only when a rule meets at least one criterion AND is not already enforced by a compiler/analyzer or marked ❗ in `copilot-instructions.md`:
  1. Irreversible harm, security, or host boundary (git write, outside workspace, secret leak, unapproved dependency, host mutation, `unsafe`/silent-truncate bypass).
  2. Hard workflow or human gate (explicit approval, mandatory read-before-edit, read-only workflow boundary, no false "done").
  3. Frequent silent agent shortcut uncaught by compilers (deleting/weakening tests, gaming markers, stubs as done, working from memory, treating exit 2 / 0 tests as pass, stopping on trivia).
- State the observable: what exists, where, in what form. Ban uncheckable adjectives ("clean", "robust", "good").
- Give a reason only when it settles unlisted cases (one clause).
- Prefer a Wrong/Right pair, template, or table over prose. Label worked examples "Copy the depth, not the content."
- Put closed sets (statuses, kinds, IDs) in a table or fence. Write thresholds as numbers.
- Use `copilot-instructions.md` §5.1 terms; add one row there for any new term.
- Never write "if needed", "when appropriate", "everything important", or "relevant" without the condition or list.
- ❗ Make every step leave a checkable trace (line, table row, status, file). Steps without a trace get skipped.
- Supply a template or filled example for every required artifact section; give each workflow skill at least one filled example of its main artifact.
- Give every boundary term (Error vs Cosmetic, slice, hot path, Decision class) a decision rule and one example per side.
- Never write a table cell that only names a topic ("Boundaries", "Section 4.7"): state what to settle or check.
- Keep an example only when it shows what words alone cannot (a trap, form, or Wrong/Right contrast). Cut examples that repeat the rule; keep the smallest fragment carrying the point.

```text
Wrong: It is important to make sure that documentation is always kept reasonably up to date.
Right: ❗ Update every affected doc in the same change (Sync check, tech-docs.md).
```

## Structure

- Keep one home per rule; link elsewhere by section name (`tech-docs.md` § Sync check), never paraphrase.
- ❗ A pointer replaces rule text, never a checklist. Check tables and review hunts state what to check inline — an agent mid-review does not open the target section.

```text
Wrong: | Repo | Section 4.7 |
Right: | Repo | Section 4.7: OS/CPU matrix; UTF-8 console; Debug = Release; line length; copyright; lint; dependencies; license |
```

- Keep intent, top-level ❗ gates, and routers in `copilot-instructions.md`; put mechanisms in trigger-loaded skills.
- Structure workflow skills as: purpose, load trigger, stage order, stages, completion.
- ❗ Name every required skill in the stage that uses it (`Read x.md now.`); implied loads from distant tables get forgotten.
- Move templates into companion skills loaded at the writing stage (`workflow-plan-templates.md`, `workflow-review-templates.md`).
- Move implementation into a package/project (cite in one bullet) and rationale into a decision record.
- Limit pointer files to name, short trigger-focused `description` (~100–160 chars), argument hint, and read list.
- Cite repository files in `SKILL.md`, `.cursor/commands/*.md`, `.agents/rules/*.md`, and `.cursor/rules/*.mdc` as repo-root paths in backticks (`.github/copilot-instructions.md`), never `../`. Keep `[...](../...)` links inside `.github/prompts/*.prompt.md`.
- Keep [`.agents/skills/repo-workflow/SKILL.md`](../../.agents/skills/repo-workflow/SKILL.md) pointed at Sections 3 and 6.
- Keep [`.agents/skills.json`](../../.agents/skills.json) listing `.claude/skills` for Antigravity; never copy pointers into `.agents/skills/` (causes duplicates) and never create `.agents/workflows/` (deprecated).
- ❗ Never inline `copilot-instructions.md` into an Antigravity rule via `@[label](path)` — Antigravity silently truncates rules over 24,000 bytes. Point to it instead.
- Separate artifacts by reader (`tech-reporting.md`); never require a person to read an agent handoff.

## New language skill

Give every language skill (`tech-<language>.md`) a **Comments and docs** section defining these four mechanisms before the first plan in that language:

| Need | C# · Rust · Python (examples) |
|------|-------------------------------|
| Doc comment form (`tech-docs.md` § Doc comments) | XML docs · `///` with `# Errors`, `# Panics` · Google docstrings |
| Checked link for Related | `<see cref>` · intra-doc link · qualified name in backticks (grep-checked) |
| Section marker (`tech-docs.md` § Large files) | `#region` · `// region:` · `# region` |
| Build-failing doc lint | CS1591, CS1574 · `missing_docs`, `rustdoc::broken_intra_doc_links` · ruff `D` |

## Size budgets

| File | Budget |
|------|--------|
| `copilot-instructions.md` | 24 KB |
| Workflow skill (without templates) | 20 KB |
| Templates companion | 16 KB |
| Language skill (`tech-csharp.md`, `tech-rust.md`, `tech-python.md`) | 20 KB |
| `tech-reporting.md` | 15 KB |
| Other tech skill loaded on most runs | 12 KB |

Exceeding a budget requires a reason in a decision record or a split by trigger. Workflow skills load once per task: precision wins over size — never cut a decision rule, trace, template, or example to fit. `copilot-instructions.md` and frequent tech skills load on most runs: move detail to trigger-loaded skills.

## Compaction without loss

1. List every behavior the text causes (one line each); this list is the contract.
2. Cut restated rules, non-deciding reasons, hedges, filler ("please", "make sure to", "it is important"), synonym lists, and duplicate examples of the same depth.
3. Keep every ❗, number, closed set, template field, Wrong/Right pair, trigger, cross-file reference, loophole-closer (`never because …`, `… alone is not enough`, `never only X and skip Y`), definition examples, and check-table keywords.
4. Re-read compacted text against the list; restore any lost behavior.
5. Never change a rule during pure compaction; rule changes get their own edit and CHANGELOG line.

## Change coupling (workflow kit)

Files below change together; nothing compiles them. Skill names below live under `.github/skills/` unless prefixed.

| When you | Also update |
|----------|-------------|
| Add, rename, or remove a workflow | `workflow-<name>.md` · `.claude/skills/workflow-<name>/SKILL.md` · `.cursor/commands/<name>.md` · `.github/prompts/<Name>.prompt.md` · `copilot-instructions.md` §1 & §6 · `.cursor/rules/copilot-ai-workflow.mdc` · `.agents/rules/copilot-ai-workflow.md` · `AGENTS.md` · `CLAUDE.md` · `README.md` (phases, structure, skills, overview, Cursor) · `CHANGELOG.md` |
| Add, rename, or remove a tech skill | `tech-<name>.md` · `.claude/skills/tech-<name>/SKILL.md` · `copilot-instructions.md` §3 · `README.md` On-Demand skills · `AGENTS.md` · `CHANGELOG.md` |
| Add/change an agent tool entry | Tool entry files · `copilot-instructions.md` §3 · `tech-instructions.md` trigger & § Structure · `.claude/skills/tech-instructions/SKILL.md` · `AGENTS.md` · `README.md` (intro, structure, SSOT, precedence, usage, Adopting) · `docs/architecture.md` (Overview, § Tool pointers) · `docs/decisions/evolve-builder.md` · `tech-playwright.md` § Integrated browser & IDE debug & pointer · `CHANGELOG.md` |
| Change a workflow description | `.claude/skills/*/SKILL.md` · `.github/prompts/*` · `README.md` Workflow overview |
| Rename a cited stage | Grep old name in `.github/`, `README.md`, `CHANGELOG.md` |
| Add a term | `copilot-instructions.md` §5.1 |
| Change Shared Block / Summary | `workflow-implement.md` and companion template skills |
| Change run report (`tech-reporting.md`) | `workflow-implement.md` Stage 6 & § Review until clean · `workflow-docs-repair.md` · `workflow-port-dotnet-rust-loop.md` · `workflow-evolve.md` · `workflow-dream.md` |
| Change doc set or doc sections | `tech-docs.md` § Doc set · `tech-docs-templates.md` · `workflow-docs-repair.md` |
| Change test layers / Code tests ledger | `tech-test.md` § Two layers, § Code tests · `tech-spec.md` § Test card · `workflow-implement.md` Stage 2 item 3, Stage 3 · `workflow-evolve.md` Stage 4, § Builder · `workflow-review.md` § Tests · `copilot-instructions.md` §4.5 |
| Change spec format / integrity check | `tech-spec.md` · `tech-reqtrace.md` · `workflow-requirements.md` · `workflow-plan-templates.md` · `workflow-dream.md` · `workflow-review.md` § Trace |
| Change `reqtrace` CLI / rule / output | `src/ReqTrace/` · `docs/agents.md` · `tech-reqtrace.md` · `src/ReqTrace/PACKAGE_README.md` |
| Change when `accept` runs | `tech-reqtrace.md` § When to run what, § Accept · `workflow-requirements.md` · `workflow-plan.md` · `workflow-implement.md` Stage 6 · `workflow-evolve.md` Gate A & B |
| Change gate or `spec/state.md` | `workflow-evolve.md` · `tech-reporting.md` · §5.1 |
| Change progress note field/point | `tech-reporting.md` § Progress note · `workflow-implement.md` Stage 2 item 12 · `workflow-evolve.md` · §5.1 |
| Change breakpoint | `tech-web.md` · `tech-playwright.md` |
| Change tooltip open/close | `tech-web.md` § Icons and tooltips · `tech-playwright.md` § Specs · `workflow-review.md` **UI** hunt |
| Change density, targets, color bounds | `tech-web.md` § Density, § Visual language · `tech-playwright.md` § Specs |
| Change host-effect class, resource budget, or opt-in | `tech-test.md` § Host safety · `tech-tunit.md` · `tech-pytest.md` · `tech-rust-test.md` · `tech-playwright.md` · `tech-flet.md` · `workflow-plan.md` Stage 3, 6, 7 · `workflow-evolve.md` Stage 2, Gate A, Stage 4, § Builder · `workflow-implement.md` Stage 2 items 3, 9 · `workflow-review.md` § Tests · `tech-reporting.md` § Spec delta · `copilot-instructions.md` §4.5, §5.1 |
| Change Step check, Start lists, Undo, or Fresh context | `copilot-instructions.md` §4.14, §5.1 · `workflow-review.md` · `workflow-implement.md` · `workflow-evolve.md` · `workflow-council.md` · `README.md` |
| Change diagram form or SVG rules | `copilot-instructions.md` §4.6 · `tech-docs.md` · `tech-docs-templates.md` · `tech-reporting.md` · `workflow-plan-templates.md` · `workflow-review-templates.md` · `workflow-illustrate.md` · `workflow-evolve.md` · `workflow-dream.md` |

## Review

- Walk changed rules against `copilot-instructions.md`, router tables, pointer descriptions, `README.md`, and `AGENTS.md`.
- Flag as Error: any rule stated in two files (§ Structure), any pointer file stating a rule, or any compaction dropping a loophole-closer, definition example, or check-table keyword (§ Compaction without loss).
