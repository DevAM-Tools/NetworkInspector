# Illustrate Workflow

Load on `/illustrate`, or when a plan, requirement, or concept needs an interactive HTML illustration. Apply `copilot-instructions.md`. Never implement product code unless asked.

**Purpose:** Make a person understand one thing they did not understand before. Animate the subject itself, not captions. Ship offline-ready output: relative paths, no build, no CDN.

## Stages

1. Confirm scope → 2. Teaching design → 3. Choose form → 4. External dependencies → 5. Build → 6. Verify.

## Stage 1 — Confirm scope

- Read the source (plan, requirement set, architecture, API, flow, or concept) in full.
- Output path: user path, else `illustrations/<slug>.html`, `illustrations/<slug>/` (multi-file), or `illustrations/<slug>.svg` (SVG-only).

## Stage 2 — Teaching design

❗ Design the lesson before drawing anything; write this card as an HTML comment at the top of the file:

```text
Learner:        who, and what they already know
Insight:        one sentence they understand afterwards and did not before
Mechanism:      what changes, what causes it, what stays constant
Misconception:  wrong mental model to break
Example:        one concrete case with real values (3-row invoice, "cat" hashing to 7)
Failure:        where it breaks or the naive approach loses
Check question: what the learner can answer at the end
```

Write a beat storyboard (`Beat | What visibly changes | What learner realizes | Caption`) following this 6-beat arc (drop a beat only if absent):
1. **Problem** (pain shown happening) → 2. **Naive attempt** (how it fails) → 3. **Idea** (the fixing change) → 4. **Worked example** (step-by-step real values) → 5. **Failure or edge** (limits/cost) → 6. **Takeaway** (Insight + Check question).

## Stage 3 — Choose form

Not a product UI: never load `tech-web.md` or apply Section 4.8. Default: single HTML file with inline SVG + JS.

❗ Show real state changes of the subject in every motion (data transforms, values update, structures grow/split, pointers move, buffers fill, queues drain).

```text
Wrong: Dots travel along arrows; clicking "next" thickens box borders; bullets fade in beside static art.
Right: Array bars swap as comparison count rises and matching code line highlights.
Right: Hash table hits load limit, doubles, and keys visibly rehash into new buckets.
```

| Subject | Show |
|---------|------|
| Algorithm | Traced real input: moving data, live variable values, current code line |
| Protocol / flow | Real message payloads on timeline; each party's state updates |
| Data structure / memory | Actual cells/pointers growing, splitting, reclaiming |
| Concurrency | Parallel timelines; learner picks interleaving and sees the race |
| Architecture / API | One concrete request end to end + failure path |
| Trade-off / performance | Parameter slider with live curves/counters showing break-even |
| Before and after | Same input side by side with visibly different outcomes |

Use a still or stepped diagram if nothing changes over time. **SVG-only:** if the Insight needs no controls/input (one still or loop), output one `.svg` (`Read tech-docs-templates.md § Diagrams now`; Stages 2 and 6 still apply).

**Interaction changes the outcome** (clicking through fixed slides is paging, not interaction): offer at least one — learner edits input/slider/element, **Predict then reveal**, or learner triggers the failure case.

## Stage 4 — External dependencies

Skip if inline HTML/CSS/SVG/JS suffices. Otherwise ask before any download or `<script>` (Section 4.16, `**Source:** Illustrate`): name, exact version, purpose, license, full URL. Never default to yes or proceed unanswered.

- **Yes:** download exact URL/version into `illustrations/<slug>/vendor/` via `curl -L --fail -o <Save as> "<URL>"`, link as `./vendor/…`, leave zero CDN URLs (failed download stops run — no CDN fallback), log URL/version/license in HTML comment, never edit vendored files, never use `npm`/`npx`/bundlers. Any `vendor/` file requires a folder.
- **No:** download nothing; use inline CSS/SVG; no 3D.

| Lib | License | Save as | URL |
|-----|---------|---------|-----|
| Pico CSS 2.0.6 | MIT | `vendor/pico.min.css` | `https://cdn.jsdelivr.net/npm/@picocss/pico@2.0.6/css/pico.min.css` |
| Mermaid 11.4.1 | MIT | `vendor/mermaid.min.js` | `https://cdn.jsdelivr.net/npm/mermaid@11.4.1/dist/mermaid.min.js` |
| three.js 0.170.0 (server-only) | MIT | `vendor/three.module.js` | `https://cdn.jsdelivr.net/npm/three@0.170.0/build/three.module.js` |
| three OrbitControls 0.170.0 (server-only) | MIT | `vendor/OrbitControls.js` | `https://cdn.jsdelivr.net/npm/three@0.170.0/examples/jsm/controls/OrbitControls.js` |
| Babylon.js 7.54.0 | Apache-2.0 | `vendor/babylon.js` | `https://cdn.jsdelivr.net/npm/babylonjs@7.54.0/babylon.js` |

- Any other lib/version requires another question; Playwright is never an illustration library.
- **3D & `file://`:** Chromium blocks ES modules from `file://` and three.js ≥ r160 is module-only → default to Babylon.js classic `<script>`. Offer three.js only if user accepts a local static server (state in question and Completion; use import map `"three"` → `./vendor/three.module.js`, matching versions).

## Stage 5 — Build

**Simulate, never choreograph:** run real logic and render its states so stepping back, input edits, and failure cases work automatically.

```js
const trace = runAlgorithm(input); // real logic; one state per step
function render(step) { draw(trace[step]); caption(trace[step].why); }
```

- **Controls:** play/pause, step forward/back, restart, speed; default to learner-paced stepping (not autoplay); honor `prefers-reduced-motion`.
- **Attention:** move one thing at a time (dim rest); place 1-sentence what+why caption beside moving object (no legends or bullet walls); state claims in titles ("Doubling keeps inserts cheap", not "Resizing").
- **Visuals:** intentional palette/type scale/spacing (no default browser look); one color per concept (meaning, not decoration); 200–600 ms eased transitions; truthful scales.
- **Rules:** semantic keyboard-usable HTML; English visible strings; responsive not required; 3D/Mermaid only after Stage 4 Yes (3D only when depth explains structure); copyright header on `.html`/`.svg` (`tech-solution.md`, else `<!-- {COPYRIGHT} -->`).
- **Slideshows require:** clickable overview (title + index), Prev/Next + `3 / 12` counter + `←`/`→` (`Home`/`End`), one slide visible at a time.

## Stage 6 — Verify

Load `tech-playwright.md`. Never eyeball; shipped files never mention Playwright/Node/runners.

❗ **Teaching checks:** inspect screenshots at start, middle, and end; fix every failure:

| Check | Fails when |
|-------|------------|
| Mute | Without captions, screenshots do not show what happened |
| Freeze | Middle screenshot conveys the same as the animation |
| Replace | Replacing motion with a highlight loses nothing |
| Insight | Check question cannot be answered from the illustration |
| Real data | Any step omits concrete values |

**Technical checks:**
- Assert page loads, stepping changes **displayed values** (not just CSS classes), step-back restores them, input changes output (slides: overview count, next/prev, counter; 3D: non-empty canvas; SVG-only: start ≠ middle screenshot).
- Quick look: `playwright screenshot … file:///…` or integrated browser. Asserted spec: `tests/illustrations/<slug>.spec.ts` (outside illustration folder; delete after run unless kept; commands in `tech-playwright.md`).
- No approved Playwright runner → New Dependency Protocol (Section 4.7). Never `npm init`, `package.json`, `npx`, or `.ps1` wrappers in the illustration folder.
- Zip test: copy outside repo, open via `file://` offline, verify `./vendor/…` resolves (static server only for debugging or accepted three.js).

## Completion

Chat: output path, how to open (`file://` offline or local server for accepted three.js), the Insight, and every risk ordered by impact.
