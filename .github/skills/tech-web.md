# Web UI Rules

Load whenever a **product** web UI is in scope (Blazor, Rust+HTML, Python web, app HTML/CSS), including **planning** before files exist (Section 4.8). Stack extras: `tech-blazor.md` + language skill; journeys/debug: `tech-playwright.md`; case design: `tech-test.md`. Never load for `illustrations/**` (`workflow-illustrate.md`).

## Visual language

- Keep one look across pages (type, color, spacing, chrome). Ship **dark mode** by default (`color-scheme: dark`).
- Add a light theme only when requested, sharing one token set with a switcher; if the user requested two themes without specifying selection (system, UI switch, both, persistence), ask as Decision class before planning. Build no unrequested theme or palette.
- ❗ Define every color as an app-sheet token (including a named data palette for marks/badges/series); components/plugins never use color literals.
- Keep the dark theme low-glare and desaturated on very dark gray (never pure black):
  - Base surface: RGB channels 18–32 (`#121212`–`#202020`).
  - Text & marks: RGB channel spread ≤ 128 (desaturated), contrast vs surface `4.5:1`–`13:1` (catches both saturated glare and 21:1 white-on-black).
  - Lines & focus rings: ≥ `3:1`.
- ❗ Add one automated test walking every dark-theme color token paired with its surface and failing on any out-of-bound color; add new colors to the token list first.
- Record tokens, data palette, and recurring patterns in `docs/concepts.md` § Design language (gallery page if kept; look details are not requirements: `workflow-requirements.md`).

```text
Wrong: #ffffff on #000000 (contrast 21:1, glaring) · #4da3ff on #181818 (spread 178, saturated glare)
Right: #d4d4d4 on #181818 (12.0:1) · #7cb7e8 on #181818 (spread 108, 8.3:1)
```

## Responsive (mandatory)

Build every product UI **responsive** by default (desktop-only requires explicit user waiver).
- Design phone-first from a **320 CSS px** floor, then enhance at locked breakpoints; never squeeze desktop layouts.
- Forbid page-level horizontal scroll (code blocks, charts, and maps may scroll internally; tables may not). Never hide overflow via `overflow-x: hidden` on `body`/viewport — fix the overflowing box.
- Stack on phone; never hide primary actions off-canvas without a visible control. Use breakpoints for layout changes only — use `clamp()` / fluid spacing for font/padding scaling.
- Include `<meta name="viewport" content="width=device-width, initial-scale=1">`.

## Breakpoints

Lock these pixel literals (repeat literals in CSS and `matchMedia`; CSS variables do not work in `@media`); invent no extra bands unless asked. Always write mobile-first `min-width` queries (never `max-width` for phone):

| Band | CSS | Reference devices | Layout duty |
|------|-----|-------------------|-------------|
| **phone** | no query (default) | iPhone SE (320 / 375) | 1 column; cards; stacked chrome |
| **tablet** | `@media (min-width: 744px)` | iPad Mini (744 / 1133) | 2 columns; fitting tables |
| **notebook** | `@media (min-width: 1280px)` | 14" notebook (1280–1536) | full chrome; side nav |
| **desktop** | `@media (min-width: 1920px)` | Full HD; 4K @ 200 % | more columns/panels |
| **ultrawide** | `@media (min-width: 2560px)` | 4K @ 150 %; ultrawide | per § Width policy |

```css
/* Right — phone default; larger bands add layout */
.toolbar { display: flex; flex-direction: column; gap: 0.75rem; }
@media (min-width: 744px) { .toolbar { flex-direction: row; align-items: center; } }
@media (min-width: 1280px) { .shell { grid-template-columns: 16rem minmax(0, 1fr); } }

/* Wrong — desktop-first */
.toolbar { display: flex; flex-direction: row; }
@media (max-width: 743px) { .toolbar { flex-direction: column; } }
```

**Verify viewports** (`tech-playwright.md`): phone `320 × 568` (always) · tablet `744 × 1133` (always) · notebook `1440 × 900` (always) · desktop `1920 × 1080` (if changed at 1920) · ultrawide `3440 × 1440` (if changed at 2560).

## Width policy

Set width per page type in the plan: reading text `≤ ~75ch` centered · forms `≤ ~40rem` · data/lists/dashboards/editors full width (add columns/panels at larger bands; offer ultrawide where useful, else cap and center shell).

## Density

Keep data UIs compact by default (chrome above content `< 25 %` of phone viewport height). Gain density from form first (1-line entries with shortened text, icon buttons, icon nav rail, 2–3-line cards). Define the scale once as `rem` tokens in app CSS; never go below it or raise above it without a comment reason ("air" is no reason). Select mouse vs finger strictly via `@media (pointer: coarse)`, never screen width (1133 px tablet uses finger):

| Element | Mouse (default) | Finger (`pointer: coarse`) |
|---------|-----------------|----------------------------|
| Body text (font size) | 12–13 px | Same |
| Secondary text (second lines, keys, badges) | ≥ 11 px | Same |
| Smallest text (count pills only) | 10 px | 10 px |
| List row, 1 line | 24 px | 36 px |
| List entry, 2 lines | 40 px | 48 px |
| List header | 24 px | 36 px |
| Icon button, text button, input | 28 px | 40 px |
| Icon button in row | 24 px | 40 px hit area |
| Menu entry | 28 px | 40 px |
| Page top row, widget/card header | 34–40 px | 40–44 px |
| Status line (non-target text) | 22–24 px | Same |

**Target size:** enforce ≥ `24 × 24` CSS px (mouse, WCAG 2.2 AA) and ≥ `40 × 40` CSS px (finger; avoids 44 px row loss while staying hittable), or ≥ `36 px` height on full-width finger list rows. Small icons may keep drawn size if non-overlapping hit areas meet the target.

```css
/* Right — pointer class picks target scale */
:root { --row: 1.5rem; --control: 1.75rem; --target: 1.5rem; }
@media (pointer: coarse) { :root { --row: 2.25rem; --control: 2.5rem; --target: 2.5rem; } }
/* Wrong — screen width picks size (1133px tablet gets mouse targets) */
@media (max-width: 743px) { :root { --control: 2.5rem; } }
```

## Lists and tables

- Render stateful items (messages, jobs, logs, plugins) as **entry lists**, not column tables: state mark (colored stripe + state word, never color alone), main line, optional muted 2nd line, trailing facts, icon actions. Open overflow details on demand via inline expander or closed-by-default bottom panel.
- Use column tables only for uniform column-compared records and only where all columns fit; design the small-screen card layout first (primary field as title, icon action row, remaining fields on 1–2 lines — never 1 label–value row/column; card height ≤ 3 table rows collapsed).
- ❗ Never let a table scroll horizontally or hide a column on small screens without showing its value in the card or expanded view.
- Default CSS to card layout and promote to table via `@container` at the sum of column minimum widths (one markup; set `data-label` only for non-self-describing values like bare numbers/dates; restore `role="table"`/`row`/`columnheader`/`cell` when `display` overrides table semantics; keep sort/filter accessible in card mode).

```css
.list-slot { container-type: inline-size; }
.data-table, .data-table tbody { display: block; }
.data-table thead { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); }
.data-table tr { display: flex; flex-wrap: wrap; column-gap: 0.75rem; }
.data-table td { display: block; min-width: 0; color: var(--text-muted); }
.data-table td.primary { flex: 1 1 0; order: -2; color: var(--text); font-weight: 600; }
.data-table td.actions { order: -1; }
.data-table tr::after { content: ""; order: -1; flex-basis: 100%; } /* line break after actions */
.data-table td[data-label]::before { content: attr(data-label) " "; }

@container (min-width: 52rem) {
  .data-table { display: table; }
  .data-table thead { display: table-header-group; position: static; width: auto; height: auto; clip-path: none; }
  .data-table tbody { display: table-row-group; }
  .data-table tr { display: table-row; }
  .data-table tr::after, .data-table td::before { content: none; }
  .data-table td { display: table-cell; color: inherit; }
}
```

## Overflow

❗ Paint nothing outside its box at any band: set `min-width: 0` on text-holding flex/grid children (`minmax(0, 1fr)`), `overflow-wrap: anywhere` on user text/IDs/paths/URLs, no fixed content widths, `max-width: 100%` on media. Using `overflow: hidden` to hide overflow is a defect unless truncating with ellipsis + full value in a tooltip.

## Icons and tooltips

- Use icon buttons with tooltips for toolbar, header, card, and row actions (keep text on dialog buttons, the page's one primary action, ambiguous actions, and unconfirmed destructive actions). Components accepting user header actions take declared tools (`icon`, `name`, `tooltip`, `state`), never raw markup slots.
- ❗ Give every icon button an `aria-label` and mark the icon `aria-hidden`.
- Show full shortened text in a tooltip (≤ 600 chars or 12 lines, whichever comes first; indicate more exists + hold rest in details view). Tooltips stay inside viewport with max width/height and may carry full text/status/badge explanations.
- ❗ Open tooltips on hover and keyboard focus (staying open while pointer is on trigger or tooltip for selection), close when pointer leaves both, on blur, or on `Escape` (staying open after leave is a defect; native `title` fails keyboard/touch). On touch, open on long-press and never hide task-required info only in a tooltip.
- Use one inline SVG icon set (one icon = one meaning; icon packages require Section 4.7 approval).

## CSS

Place rules in the highest valid layer (**app** → **layout/page** → **component**) without duplicating:
- **App** (`wwwroot/app.css`, `styles.css`): tokens, reset, `color-scheme`, typography, shared utilities.
- **Layout/page**: shell grid, header, nav, footer.
- **Component** (`Name.razor.css`, `name.css`; Blazor `::deep`: `tech-blazor.md`): that control only.

Never add Bootstrap/Tailwind unapproved. Prefer flex/grid, `gap`, `minmax(0, 1fr)`, `clamp()`, and `@container` for variable-width slots. Never put layout in `style=""` or inject breakpoint CSS from JS; keep selectors short.

```css
/* Wrong — component copies tokens and invents breakpoint */
.card { --accent: #7dd; }
@media (min-width: 900px) { .card { grid-template-columns: 1fr 1fr; } }

/* Right — tokens in app.css; host slot declares container */
.card-slot { container-type: inline-size; }
.card { display: grid; gap: 1rem; }
@container (min-width: 768px) { .card { grid-template-columns: 1fr 1fr; } }
```

## JavaScript

Reserve JS for behavior (events, fetch, dialogs, charts); CSS owns layout. Colocate scripts (`Name.razor.js` / `name.js`). Never toggle mobile/desktop classes on `window.resize`/`innerWidth`, put CSS in JS strings, or sniff user agents. When JS needs breakpoints (canvas, virtualization), use `matchMedia` with locked pixel literals + `change` listener. Forward cancellation (`AbortSignal`/`CancellationToken`).

```js
// Wrong
window.addEventListener("resize", () => document.body.classList.toggle("mobile", innerWidth < 744));
// Right
const notebook = window.matchMedia("(min-width: 1280px)");
notebook.addEventListener("change", syncChartSize);
syncChartSize(notebook);
```

## Accessibility, Limit settings & Markup

- Add `aria-*` where visible text does not name control/state; pair every input with a visible label and inline error; ensure tab order, visible focus, `Enter`/`Escape`.
- **Limit settings** (`tech-limits.md`): show unit, required texts, default, range, and visible **open by default** badge; offer reset-to-default; set `min`/`max`/`step` and validate server-side showing range on error:
```text
Wrong: "Max size: [____]"
Right: "Max import size (MB): [1024]  1–65536 · default 1024. Stops one file from filling memory. Higher values need more RAM."
```
- Use semantic HTML (`header`, `nav`, `main`, `button`); never `<div onclick="...">` as a button:
```html
<!-- Wrong --> <div onclick="save()">Save</div>
<!-- Right --> <button type="button">Save</button>
```
