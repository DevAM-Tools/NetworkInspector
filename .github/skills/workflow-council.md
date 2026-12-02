# Council Workflow

Load on `/council`, and in Spec mode from `workflow-requirements.md` Stage 8 or `workflow-evolve.md` Stage 2. Apply `copilot-instructions.md`. Never implement or edit code.

Five named views, not job titles. Rule Priority §4.13.

❗ **Never spawn one subagent per view.** One agent writes all five views in order, then chairs (this session, or one fresh-context subagent per § Fresh context). Write **Skeptic first**, before other views exist, so later views cannot unsay a kill shot. Chairman records clashes without smoothing.

## When

**Run:** architecture, public API, security vs performance, irreversible choice, genuine multi-option fork (plus Exam/Spec per § Modes).
**Skip:** lookups, post-choice how-to, `/review` (Exam is not a review substitute), casual should-I, write-X. On explicit trigger for validation-only asks, still run without rubber-stamping. Ask one clarifier if vague, then run.

## Modes

| Mode | When | How | Artifact |
|------|------|-----|----------|
| **Sweep** | `/plan` Stage 2, `/review` Stage 4 | `tech-sweep.md`; do not load this skill | none |
| **Lite** | Plan Decision Loop default; `quick`/`lite` | 5 views + chairman | `councils/council_<slug>[_<n>].md` |
| **Full** | `/council` default; security, public API, irreversible | 5 views (longer) + chairman | same |
| **Exam** | User asks (`exam`/`with exam`/`/council exam`) after Ready Closing Review | Full unless `quick`/`lite`; Skeptic uses Exam addendum | `councils/council_<slug>-exam[_<n>].md` |
| **Spec** | `workflow-requirements.md` Stage 8; `workflow-evolve.md` Stage 2; `/council spec` | Always Full; Skeptic uses Spec addendum | `councils/council_<slug>-spec[_<n>].md` |

No peer-review round. Chairman **Blind spots** = what all five views missed.

## Views

Read `tech-sweep.md` now; run all five views.

**Constraint Block** (all except Outsider): §4.13, loaded test stack (cite skill), New Dependency Protocol (Section 4.7, MIT/Apache-2.0/BSD-like), no scope expand, no edits, cite path/symbol for code claims.

Give **Outsider** the framed question only — no Constraint Block, no tech-skill dump.

## Exam

Target: the **built result**. Frame: *"Does this implementation hold against the plan requirement IDs, test IDs, and in-scope code?"* Pass plan path, requirements path, every requirement ID + Done-when, every test ID, briefing path, Implementation Status Table, in-scope paths, each `### Step check`, and latest Closing Review path. Open briefing card links and try to break every **How it serves** clause. Closing Review **Ready** is not evidence; never steer toward Holds or rubber-stamp. Never edit code.

**Skeptic Exam addendum** (mandatory; 400–700 words, no preamble):
- Assume it cannot work. Read shipped code, tests, and `Verify`; cite path/symbol for every claim.
- Dissect every invariant, happy/error path, and "obvious" guard: wrong default, off-by-one, silent swallow, copy-paste, unfalsifiable tests, weak `Verify`.
- Test both axes: dumbest caller mistake and most malicious misuse. Never stop at the first flaw; list kill shots first, then compounding nits.
- Schema: Position · Argument · Fatal risks (ordered) · Nits · Evidence (path/symbol) · Do this.

Other views stay 150–250 words (Lite: 2–5 bullets).

| View | Exam Ask |
|------|----------|
| Skeptic | Why can the shipped result not work? Apply Skeptic Exam addendum. |
| Problem-First | Did we solve the stated requirements? Match each **How it serves** clause to source. |
| Upside | What in-scope defect remains in what shipped? Defects only; no gold-plating. |
| Outsider | Would a first-time user or caller understand this API/product? |
| Builder | Does `Verify` prove the claim? Name the first command that must fail if it broke. |

**Chairman:** **Holds** · **Does not hold** (kill shots and §4 violations → Does not hold; non-fatal nits → risks, still Holds; no "it depends" without Grill Me; omit `C{n}`). When **Does not hold**, read `tech-reporting.md` § Blocker now and write every kill shot as a blocker. Loop status: `done` (Holds) · `exam-fail` · `grill-me` · `re-council`. Parent remediates `exam-fail` and re-runs `_<n>`; cap 2 reruns on one root cause → blocker.

## Spec

Target: **draft specification** before human approval. Frame: *"Does this specification cover the job completely, without contradiction, testably, and buildably?"* Pass full user request/dictated input, `spec/index.md`, new/changed/retired entries + Done-when, existing `active` entries in touched areas, test cards, draft **Host effects**, **Architecture**, **Coverage**, and added domain facts. Never steer toward Complete, rubber-stamp, or edit `spec/` (parent applies verdict).

**Skeptic Spec addendum** (mandatory; 400–700 words): assume users will hit an unspecified case. Walk every gap class per touched area; resolve each as covered by `{ID}`, out of scope (`spec/index.md`), or gap:

| Gap class | Hunt for |
|-----------|----------|
| Errors | Invalid/empty/malformed/oversized input; neighbor failure (disk full, network down, timeout, permission) |
| Limits | Untrusted input without a bound (`tech-limits.md`) |
| Security and privacy | Auth/authz; data leaving machine; STRIDE per trust boundary |
| Concurrency | Parallel users, processes, or agents on same item |
| Lifecycle | Create, edit, delete, undo, archive, dependent items |
| States | First run, empty, 1 item, many items, partial/interrupted failure |
| Data | Persisted format, migration, import/export |
| People | User groups, a11y, language/locale |
| Operation | Install, upgrade, config, logging, diagnostics |
| Agent access | Surface or waiver (`tech-agent-access.md`) |
| Consistency | Conflicting entries; new vs `active`; duplicate IDs for one obligation |
| Testability | Done-when missing actor/action/observable; unfalsifiable card |
| Architecture | Requirement without owner; multi-responsibility component; cycle or layer bypass |

| View | Spec Ask |
|------|----------|
| Skeptic | What will the user hit that nobody specified? Apply Skeptic Spec addendum. |
| Problem-First | Does this solve `spec/index.md` + request? Which entry solves a non-problem? |
| Upside | What in-scope obligation would users expect unspoken? No gold-plating. |
| Outsider | Would a newcomer understand each requirement and Done-when without chat history? |
| Builder | Can every Done-when run through the real boundary? Can **Architecture** be sliced? Name first slice. |

**Chairman:** **Complete** · **Gaps found** (omit `C{n}`). Never drop a gap as small. Assign each gap its class and one action:

| Action | Parent does |
|--------|-------------|
| `add` | Add `proposed` requirement/card (`Source: Council` in Spec delta) |
| `fix` | Reword/merge/retire entry or fix **Architecture** |
| `ask` | User-only fact → Grill Me or `/evolve` card |
| `out` | Propose exclusion + reason in Spec delta |

Loop status: `done` (Complete or every gap assigned) · `grill-me`. Scope/Architecture change after `ask` → re-run `_<n>` (cap 2 reruns → remaining gaps become `ask` in Spec delta).

## Fresh context

Where supported (Section 4.14), run Full, Spec, or Full Exam in one fresh-context subagent on the strongest available model (Lite, Lite Exam, Sweep stay in session).
- Parent passes mode, artifact path, Stage 1 paths (§ Exam / § Spec), and raw text without files (Full decision/user text, Spec request, Exam status table).
- Subagent runs § Stages 1–4 and 6 and writes only the artifact. Parent records **start lists** (Section 4.14), edits nothing meanwhile, and reverts disallowed diffs via **Undo** (Section 4.14).
- Parent outputs full verdict in chat (Stage 6), runs Stage 5 (Grill Me), and applies verdict.
- No subagent, or fails twice → run in session and log `Council: in session — {reason}` once in run report.

## Grill Me ↔ Council

Grill Me gathers user facts (Section 4.16); Council pressure-tests forks. Never skip requested Exam because the plan already chose.

| From → To | When |
|-----------|------|
| Sweep/Council → Grill Me | Needs user fact (`Source: Sweep` / `Source: Council`) |
| Grill Me → Council | ≥2 valid options, high error cost, not taste |
| Council → Plan `C{n}` | Chairman recommendation |
| Grill Me only | User-only fact, no technical fork (do not council) |

**Stop:** no blocking ambiguity · repeating question · 3 iterations → Open Questions.

## Stages

1. **Context:** gather user text, attachments (read in full), plan/review/ADR, architecture/domain docs, in-scope code; run Tech Load when code is in scope (pass constraints, not full skill text). Reuse prior `councils/council_<slug>*` on same fork unless new evidence. Keep Outsider thin. Exam / Spec: use inputs from § Exam / § Spec.
2. **Frame:** write one neutral prompt (decision or § Exam / § Spec question, context, constraints/paths, stakes, Constraint Block omitted for Outsider); no steering; save in artifact.
3. **Advisors:** write in exact order **Skeptic → Problem-First → Upside → Outsider → Builder** without hedging (attach Exam/Spec addendum to Skeptic only). Lite: 2–5 bullets/view. Full: 150–250 words, no preamble (`Position · Argument · Fatal risk / Extra value · Evidence (path/symbol) · Do this`); Exam/Spec Skeptic: 400–700 words.
4. **Chairman:** apply §4.13; may dissent with reason; never hedge with "it depends" without recorded user fact (emit Grill Me). Fields: `Agrees · Clashes · Blind spots · Recommendation · One thing to do first · Grill Me Follow-ups (Source: Council) · C{n} mapping` (Exam / Spec: use § Exam / § Spec verdict, omit `C{n}`).
5. **Ambiguity loop:** run Grill Me (Section 4.16) on follow-ups; if answers change fork → re-frame and rerun `_<n>`; clear call → `C{n}`, return to Reconcile. Exam `exam-fail` → parent remediates and re-Exams (no plan Decision Loop).
6. **Output:** write artifact path per § Modes (reruns `_<n>` from 2; slug lowercase `-`-separated): framed question, mode, paths/skills as §4.6 links, five views, verdict, loop status (`done`/`grill-me`/`re-council`/`exam-fail`). ❗ Write verdicts at full fidelity in both chat and artifact; keep advisor text in artifact only (no advisor essays or HTML in chat).

### Worked chairman verdicts

Copy the depth, not the content.

Lite (plan Decision Loop):
```markdown
## Chairman
**Agrees:** Skeptic, Problem-First, Builder reject in-memory cache: list is read once per request (`src/ExportPage.cs` `OnGetAsync`).
**Clashes:** Upside wants cache for future search; Skeptic shows stale reads after `Export.Create` (`src/Export.cs`). Not smoothed.
**Blind spots:** none checked Q3's 10,000-row limit.
**Recommendation:** read through store per request; no cache.
**One thing to do first:** add 10,000-row case to TEST-EXPORT-LIST-LIMIT.
**Grill Me follow-ups:** none.
**C{n} mapping:** C2 — no cache; per-request read.
```

Exam (after `/implement`):
```markdown
## Chairman
**Verdict:** Does not hold.
**Kill shot 1:** REQ-EXPORT-NO-DUPLICATE fails under concurrent submits: `Export.Create` calls `Contains` then `Add` unlocked (`src/Export.cs` ~L22–28). Evidence: parallel `Create("Report")` in TEST-EXPORT-NO-DUPLICATE-CONCURRENT creates 2 rows. Impact: duplicate rows ship; name lookup returns older row. Scope: create only. To unblock: atomic `IExportStore.TryAdd`.
**Risks (not fatal):** duplicate-name message not localized.
**Loop status:** `exam-fail`.
```

Spec (draft Spec delta "export reports"):
```markdown
## Chairman
**Verdict:** Gaps found.
**Agrees:** Skeptic & Builder: REQ-EXPORT-CREATE omits full-disk case (half-written file).
**Clashes:** Upside wants re-export; Problem-First sees no ask. Not smoothed.
**Blind spots:** none checked deleting source invoice.
**Gaps:**
1. Errors — full disk → `add` REQ-EXPORT-DISK-FULL: no partial file; operator sees reason.
2. Lifecycle — source invoice deleted → `ask`: keep or delete export?
3. Testability — REQ-EXPORT-FAST "is fast" → `fix`: ≤ 2 s for 10,000 rows submit-to-file.
4. Upside — re-export → `out`: unrequested; propose exclusion.
**Loop status:** `grill-me`.
```

## Completion

Put status table (mode, path, loop status, `C{n}` except Exam/Spec), goal verdict, and full risk list (ordered by impact, never capped/dropped) in the artifact. Chat: verdict sections, risks, artifact path. Never start `/implement` from a decision verdict; Exam `exam-fail` continues the current `/implement` run.
