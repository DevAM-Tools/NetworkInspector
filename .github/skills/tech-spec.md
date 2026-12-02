# Living Spec and Domain Knowledge

Load on `/requirements`, `/plan`, `/implement`, `/review`, `/evolve`, `/dream`, and when `spec/**` or `docs/domain/**` is in scope. Defines format for the git-tracked spec (authoring: `workflow-requirements.md`; repair: `workflow-dream.md`).

## Layout

```text
spec/index.md                  System picture, user groups, boundary, scope; area table
spec/requirements/<area>.md    REQ entries for one area
spec/tests/<area>.md           TEST cards for one area
spec/state.md                  Loop position (workflow-evolve.md)
spec/open.md                   Waiting decision cards
docs/domain/index.md           Domain page table
docs/domain/<topic>.md         One topic
docs/domain/inbox.md           Unsorted captured facts
```

- Use lowercase `<area>` (`REQ-EXPORT-…` → `spec/requirements/export.md`). Split files over ~300 lines into `<area>-<topic>.md` (keep IDs; update index).
- Create files with their first entry (no empty shells). Requirement files may hold intro prose, `## User stories`, and `## Retired`.
- Import user-named requirements files into `spec/` preserving IDs unless told otherwise.

`spec/index.md` area row:
```markdown
| Area | Requirements | Tests | Covers |
|------|--------------|-------|--------|
| Export | [export](requirements/export.md) | [export](tests/export.md) | Creating and listing exports |
```

## IDs

Format: `REQ-<AREA>-<TOPIC>` · `TEST-<AREA>-<TOPIC>` · `DRIFT-<AREA>-<TOPIC>`.
- Prefix + 2–4 `-`-separated English tokens (`A–Z` and digits, ≥1 letter each); first token = short area (`MCP`, `UI`).
- ❗ Keep IDs unique across `spec/`; never rename or reuse after retirement.
- Omit kind words (`SHALL`, `SHALL-NOT`, `HAPPY`, `ERROR`) and never use `C{n}`, `Q-…`, `E{n}` as requirement IDs.
- Reuse requirement topic on primary card (`REQ-EXPORT-NO-DUPLICATE` → `TEST-EXPORT-NO-DUPLICATE`); add token for extra cases (`TEST-EXPORT-EMPTY-NAME`).
- Keep ID on meaning-preserving wording fixes; retire + mint new ID on obligation changes. Never put these IDs in production code (Section 4.1).

```text
Accept: REQ-EXPORT-FAIL-CLOSED · REQ-SESSION-STABLE-ID · TEST-EXPORT-NO-DUPLICATE
Reject: REQ1 · REQ-1 · REQ-0042 · REQ-EXPORT-1 · REQ-SHALL-NOT-REMOTE · TEST-ExportFormTests
```

## Requirement entry

```markdown
### Export

- **REQ-EXPORT-NO-DUPLICATE** — The system shall not add a second row when Report is submitted again; a duplicate-name message is visible.
  - **Done when:** Operator submits Report again, still sees one row, and sees the duplicate-name message.
  - **State:** active · **Met:** ⬜
  - **Proof:** test
  - **Built in:** [`src/Export.cs`](../../src/Export.cs) `Export.Create`
```

| Field | Closed values |
|-------|---------------|
| State | `proposed` (until Gate A / delta / plan approval) · `active` · `retired` |
| Met | `⬜` unproven · `✅` Done-when ran and held · `❌` ran and failed |
| Proof | `test` · `demo — {reason}` · `review — {reason}` · `waived — {reason}` |

- Default `Proof` to `test`; for Visible/Global/Heavy tests take `Proof` from the **Host** answer (`tech-test.md` § Host safety).
- Put 1–3 entry symbols in `Built in` at step close (never call sites). Keep retired text under `## Retired`:
```markdown
- **REQ-EXPORT-CSV-ONLY** — The system shall export CSV only.
  - **State:** retired · **Replaced by:** REQ-EXPORT-FORMATS · **Why:** user added XLSX.
```

## Test card

Durable test content lives here, not in plans:

```markdown
### TEST-EXPORT-NO-DUPLICATE

- **Proves:** REQ-EXPORT-NO-DUPLICATE
- **Class:** error
- **Layer:** UI
- **Content:** Export "Report" exists. User submits "Report" again. Duplicate-name error is visible and 1 row remains. Catches silent overwrite.
- **Out:** concurrent submits (TEST-EXPORT-NO-DUPLICATE-CONCURRENT)
- **State:** active · **Status:** ⬜
```

| Field | Closed values |
|-------|---------------|
| Class | happy · error · boundary · collection · absence · concurrency · trust-boundary |
| Layer | unit · integration · UI |
| State | `proposed` · `active` · `retired` |
| Status | `⬜` no test yet · `✅` Content exists as a falsifiable test |

- Require `Proves` (`none — {reason}` for rule-only guards), `Content`, `State`; omit `Class`/`Layer`/`Out` when adding nothing. Never let tags/names replace `Content`.
- Code tests need no card or marker (`tech-test.md` § Two layers). ❗ Change a card test only through its card (Section 4.5).

## Trace

One home per link (coverage derived by search): Requirement → code (`Built in`) · Test → requirement (`Proves`) · Test → code (one card marker on the test, never production code):

```text
C#:     [Test, Property("Card", "TEST-EXPORT-NO-DUPLICATE")]
Python: @pytest.mark.card("TEST-EXPORT-NO-DUPLICATE")
Rust:   // card: TEST-EXPORT-NO-DUPLICATE
```

## Integrity checks

❗ Run `reqtrace check` per `tech-reqtrace.md` § When to run what and fix every Error before ✅. Read `tech-reqtrace.md` now (`reqtrace syntax <kind>` prints valid forms; fallback: § Without the tool).

`reqtrace` checks I1, I2, I4, I5, I11, marker half of I6, and I7 (with `--results` on .NET). Check the rest by search in `/dream` and `/review` **Trace**; never write a script.

| Check | Holds when |
|-------|------------|
| I1 Unique | Each ID heads exactly one `spec/` entry |
| I2 Form | Each ID matches § IDs |
| I3 No reuse | Retired ID has no second entry; `Replaced by` resolves or `none` |
| I4 Proven | Each active requirement is in `Proves` of an active card |
| I5 No orphan | Each active card names active requirements or `none — {reason}` |
| I6 Resolves | Each `Built in` path/symbol exists; each marker names an existing card |
| I7 Honest | `Met ✅` iff every proving card is `✅`; `Status ✅` iff marked |
| I8 Clean code | No `REQ-`/`TEST-`/`DRIFT-` in production code/comments; tests hold only their marker |
| I9 Indexed | Every spec/domain file has a resolving index row |
| I10 Consistent | No conflicting active requirements; one term = one meaning |
| I11 Closed | Required fields present; `proposed` entries exist only before approval |

## Editing shared knowledge

Applies to `spec/**`, `docs/domain/**`, `docs/architecture.md`, `docs/concepts.md`:
1. ❗ Read index/headings, grep terms, read target section in full before writing; update the existing entry instead of duplicating (add only if absent).
2. Insert where the topic belongs (never append by default); edit only in-scope entries without reformatting others.
3. Never overwrite contradicting entries silently (Section 4.16).

## Domain knowledge

Capture every domain fact in the run that hears it (also in passing, from errors, or third-party specs): edit known topic page per § Editing shared knowledge, else append one line to `inbox.md`. Keep pages < ~200 lines (`/dream` splits); never add plans, code details, or history.

```markdown
# docs/domain/index.md
| Topic | Holds | Page |
|-------|-------|------|
| Invoices | Credit notes, totals, rounding | [invoices](invoices.md) |

# docs/domain/invoices.md
## Credit note
Negative-total invoice canceling an earlier one. Say "credit note", not "refund" (payment). **Source:** user answer. **In code:** `CreditNote`.

# docs/domain/inbox.md
- Rounding happens per line, not per invoice. — Source: user, in passing.
```
