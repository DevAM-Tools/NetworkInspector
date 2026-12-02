# Documentation Templates

Load with `tech-docs.md` when creating/restructuring project docs, before drawing diagrams, and on `/docs-repair`. Rules live in `tech-docs.md`; this file defines shapes.

Copy the depth, not the content. Include all sections unless marked optional; explain omitted sections in one line (never bare `n/a`). Use clickable relative links (Section 4.6).

## README.md

```markdown
# {Name}

{One paragraph: what it is, audience, problem removed.}

## Quickstart
{Min versions, install command, smallest run, expected output.}

## Usage
{Main commands or API entries; option table or reference link.}

## Build and test
{Exact Release commands per tech skill.}

## Documentation
[Architecture](docs/architecture.md) · [Concepts](docs/concepts.md) · [Domain](docs/domain/index.md) · [Spec](spec/index.md) · [Agents](docs/agents.md) · [Decisions](docs/decisions/) · [Changelog](CHANGELOG.md)
{List existing docs only.}

## License
```

## docs/architecture.md

Keep Tier-1 Overview on one screen.

````markdown
# Architecture — {system}

## Overview

{2–3 sentences: what it does, audience, runtime.}

| Component | Folder · entry | Responsibility | May depend on |
|-----------|----------------|----------------|---------------|
| [Cli](#cli) | [`src/Cli/`](../src/Cli/) · `Program.Main` | Parses args; dispatches command | Import |
| [Import](#import) | [`src/Import/`](../src/Import/) · `ImportCommand` | Reads invoices; stores valid rows | Validation |
| [Validation](#validation) | [`src/Validation/`](../src/Validation/) · `InvoiceValidator` | Checks invoice rules | — (no I/O) |

Unlisted dependencies are defects or need a decision record.

![Components and who may depend on whom](images/components.svg)
Mirrors: the **May depend on** column above.

{Optional: context SVG — users, external systems, trust levels.}

## Cli
{Responsibility in 2 sentences; key types 1 line each.}
{Flow SVG `images/cli-flow.svg` when Flow >3 steps or crosses components.}

**Flow:**
1. `Program.Main` parses options via `CliParser.Parse`.
2. {Symbol + what crosses to which component.}

**Invariants:**
- {Rule.} Enforced by `{symbol}`.

**Easy to miss:** {changing X requires updating Y/Z; why compiler misses it. Or `none`.}

## Cross-cutting
| Concern | Approach | Enforced in |
|---------|----------|-------------|
| Errors | {result types at boundaries; exceptions for bugs} | {link} |
| Configuration and limits | {Section 4.2 rows or link} | |
| Security boundaries | {STRIDE summary} | |
| Concurrency | {threading model, shared state, primitive} | |
| Performance | {hot paths and budgets} | |
````

Required architecture diagrams (always SVG, never Mermaid):

| Diagram | Required when | File · shows |
|---------|---------------|--------------|
| Component (under Overview) | ≥ 2 Overview rows | `docs/images/components.svg` · 1 box/row; exact **May depend on** arrows |
| Flow (in component section) | **Flow** > 3 steps or crosses a component | `docs/images/<component>-flow.svg` · Flow steps labeled with symbols |

- Arrange component boxes in rows by dependency depth (top: no dependents; bottom: no dependencies); arrows point down without crossing boxes.
- Update `docs/images/components.svg` and **May depend on** together in the same edit (`tech-docs.md` § Diagrams).
- Make each Overview row a component (project, crate, package, top-level folder) — never a single type.

```text
Wrong: Overview Cli → Import → Validation; components.svg also draws Cli → Validation.
Right: components.svg draws only Cli → Import and Import → Validation across three rows.
```

## docs/concepts.md

Create on first concept; read by heading.

```markdown
# Concepts — {system}
Internal cross-component mechanics. Structure: [architecture](architecture.md). Terms: [domain](domain/index.md).

## {Concept}
**Idea:** {2–4 sentences: model/algorithm/format and why it fits.}
**Where:** [{component}](architecture.md#{component}) · `{entry symbol}`
**Rules:** {invariants; what breaks it}
**Rejected:** {simpler idea and why it fails, or ADR link}
```

## docs/domain/{topic}.md

Create on first domain fact (`tech-spec.md` § Domain knowledge); read by heading.

```markdown
# Domain — {topic}
Problem-world facts true even if rewritten.

## Glossary
| Term | Meaning | In code | Avoid |
|------|---------|---------|-------|
| Credit note | Negative-total invoice canceling an earlier one | `CreditNote` | "refund" (payment) |

## Rules
### {Rule name}
{1–2 sentences.} **Source:** {user answer / requirement / spec link}. **Enforced in:** `{symbol}`.

## External facts
| Fact | Source |
|------|--------|
| Currency codes are 3 uppercase letters | [ISO 4217](https://…) § codes |
```

## docs/decisions/{slug}.md

One decision per file (ADR); no dates in body (git tracks them); superseded records stay and link successor.

```markdown
# Decision — {decision in a few words}
**Status:** proposed | accepted | superseded by [{slug}]({slug}.md)
**Context:** {forces, constraints, evidence, links}
**Decision:** {one paragraph}
**Rejected:** {option} — {why} · {option} — {why}
**Consequences:** {gains, trade-offs, what to watch}
**Enforced in:** `{symbol}` in [{path}](../../{path})
```

## docs/guides/{slug}.md

```markdown
# Guide — {task}
**For:** {audience} · **Prerequisites:** {tools, access, state}

## Steps
1. `{command}` → {expected observable}

## Verify
{Command + observable proving success.}

## Troubleshoot
| Symptom | Cause | Fix |
|---------|-------|-----|
```

## Diagrams

Draw SVG by default: Mermaid picks its own layout and sprawls with crossing edges, while hand-written SVG stays compact and uses position, grouping, and color deliberately.

| Content | Form |
|---------|------|
| Default diagram | SVG file |
| `docs/architecture.md` and Spec delta drafts | SVG file only (never Mermaid) |
| Straight chain or simple tree (≤ 6 nodes, 1 direction, no crossing edges, layout/color carry nothing) | Inline Mermaid `flowchart TD` allowed (never `LR`) |

Treat Mermaid as a strict exception, never a shortcut: state machines, cycles, rejoining branches, layers, timelines, and comparisons are always SVG. Briefings: `tech-reporting.md`; illustrations: `workflow-illustrate.md`.

```text
Wrong: 18-node Mermaid layer stack with crossing edges; 7-state Mermaid state machine with back-edges.
Right: docs/images/layers.svg (3 bands); docs/images/export-states.svg (1 column); Mermaid TD for 4-step chain Read → Parse → Validate → Store.
```

**In plans and reviews:** most steps/findings need no diagram. Draw one (≤ 1 per step/finding, ≤ 3 per file unless asked; prioritize Target Solution, architecture edits, race/flow Errors) only for multi-place relations: structure/ownership/deps, data flow across ≥ 3 parties or trust boundary, ≥ 3-state lifecycle, timing/race/TOCTOU/lock order, memory/buffer layout, or Before/After of these. Use code snippets for 1–2-place points (cut diagrams restating snippets). Label nodes/arrows with code/Target Solution symbols; animate only when motion carries the point.
- ❗ Keep text complete without the picture: executing agents build from `How`, Before/After, and Problem/Fix, never from images.

```text
Wrong: E1 "Export accepts duplicate name" gets an SVG of Export.Create → Store.Add (snippet already shows it).
Right: E4 race gets an animated 2-lane timeline showing A/B interleaved Contains → false, Add, Add.
Right: Plan moving validation from Cli to Import gets one Before/After component SVG in Target Solution; none in steps.
```

**SVG rules:**
- Save in `docs/images/<slug>.svg` (outside `docs/`: `plans/plans_<slug>_<name>.svg`, `reviews/review_<slug>_<name>.svg`, `reviews/delta_<slug>_components.svg`, `reviews/briefing_<slug>_<name>.svg`, `illustrations/<slug>.svg`). Embed relative: `![{one-sentence alt}](images/<slug>.svg)` followed by `Mirrors: [`ImportCommand`](../src/Import/ImportCommand.cs).`
- Write by hand; never add a generator/script/package (Section 4.7).
- Use `viewBox` width ≤ 800, no fixed `width`/`height`, `<title>` + `<desc>`, `<text>` ≥ 14 units, copyright comment (`<!-- {COPYRIGHT} -->`).
- ❗ Treat SVG as active content: forbid `<script>`, `<foreignObject>`, event attributes, external `href`, `@import`, and embedded rasters.
- Define colors via CSS variables in `<style>` with `prefers-color-scheme: dark`; never encode meaning by color alone. Use real unrounded data repeated in caption/table. Use PNG only for screenshots (alt text, ≤ 1200 px).
- **Animation:** animate only state changes, order, or flow via inline CSS `@keyframes` (never script/SMIL). Put final state in base style, start in `from`, disable under `prefers-reduced-motion: reduce`, cycle ≤ 10 s, 1 element at a time, ≤ 3 flashes/s, describe sequence in `<desc>`.

Copy the depth, not the content:

```svg
<!-- {COPYRIGHT} -->
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 480 120" role="img">
  <title>Import flow</title>
  <desc>Cli hands invoices to Import, which calls Validation (no I/O).</desc>
  <style>
    :root { --box: #e8eefc; --line: #2b4a9a; --text: #101828; }
    @media (prefers-color-scheme: dark) { :root { --box: #1d2740; --line: #8fb0ff; --text: #e6ebf5; } }
    .node { fill: var(--box); stroke: var(--line); stroke-width: 2; }
    .edge { stroke: var(--line); stroke-width: 2; marker-end: url(#arrow); }
    text { fill: var(--text); font: 14px sans-serif; text-anchor: middle; }
  </style>
  <defs><marker id="arrow" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="8" markerHeight="8" orient="auto">
    <path d="M0 0 L10 5 L0 10 z" fill="var(--line)"/></marker></defs>
  <rect class="node" x="10" y="35" width="120" height="50" rx="8"/><text x="70" y="65">Cli</text>
  <rect class="node" x="180" y="35" width="120" height="50" rx="8"/><text x="240" y="65">Import</text>
  <rect class="node" x="350" y="35" width="120" height="50" rx="8"/><text x="410" y="65">Validation</text>
  <line class="edge" x1="130" y1="60" x2="178" y2="60"/><line class="edge" x1="300" y1="60" x2="348" y2="60"/>
</svg>
```

Animation add-on (`<circle class="packet" cx="70" cy="60" r="6"/>` + CSS):
```css
.packet { transform: translateX(170px); animation: send 4s ease-in-out infinite; }
@keyframes send { from { transform: translateX(0); } }
@media (prefers-reduced-motion: reduce) { .packet { animation: none; } }
```
