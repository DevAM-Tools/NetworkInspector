# .NET → Rust Port Loop

Load on `/port-dotnet-rust-loop` or from `workflow-port-dotnet-rust.md` Phase 2. Apply `copilot-instructions.md`. Requires `port/MANIFEST.md` **Approved** (else stop and run Phases 0–1). Also load `workflow-port-dotnet-rust.md` and its full load list.

**Purpose:** Port one unit per iteration completely, keeping books balanced, without human input until a stop condition holds.

## Stage Flow

**Flow:** `1 Resume → 2 Select unit (none → Stop: Complete/Waiting) → 3 Read and book → 4 Tests first → 5 Implement → 6 Verify and hunt (gap → 5; 2 failed fixes → book BL + 7) → 7 Close the books → (assembly done → 8 Milestone → 1; else → 1).`

## Stage 1 — Resume

- After context reset, read in order: `port/STATUS.md` → **Position** unit record → answered `port/BLOCKERS.md` records → needed `port/MANIFEST.md` sections. Read full `MANIFEST.md` once per session.
- Apply answered `BL-*` first: reopen rows `open`, re-queue unit, fill **Applied**, amend `MANIFEST.md` with `BL-*` ref if adding `IM-*`/`PA-*`/`EX-*`/crate.
- Resume `wip` units at first undone row; re-verify `ported` rows by running their tests, never by trust.

## Stage 2 — Select unit

Pick first match: (1) unit reopened by answered `BL-*` → (2) `wip` unit → (3) next MANIFEST **Priority target** with done deps → (4) next topological unit with done deps.

- Dependency is done when all its rows are done (`deviated` counts). Skip units with `blocked` deps and log **Waits on** in `STATUS.md`.
- ❗ Never stub a dependency to unblock a unit; push the missing dependency unit first.
- None selectable → stop (**Complete** if all rows done; **Waiting** if remaining are `blocked`/waiting) → go to **Final Report**.

## Stage 3 — Read and book

Before writing Rust:
1. Read all unit `.cs` files in full (`partial` parts, nested types, private helpers, constants, attributes, bases/interfaces, and assembly callers when meaning depends on use) plus all targeting .NET tests.
2. Create/update `port/units/<Assembly>/<Unit>.md` (`wip` API rows, behavior items, test rows; Design: Rust form, ownership class + rejected C#-shaped form, `IM-*` rules, optimization mappings).
3. Mark unit `wip` in `STATUS.md` **Position**.

### Source walk (behavior items)
List one item per observable outcome per public/protected member (cite source line):
- Guards and `throw`s (exception type + condition); every return path (`false`/`null`/default).
- Publicly visible state changes; emitted bytes/text/fields/events/logs.
- Loop bounds, limits, constants, default params; settings/options read and effect.
- Overloads and behavior-adding explicit interfaces (`IParsable.Parse` throw vs `TryParse` false = 2 items).
- Ordering, equality, hash, comparison; thread safety, reentrancy, disposal; culture, encoding, overflow, rounding, UTF-16 length.

Private helpers have no rows; book their observable effects under calling public members.

## Stage 4 — Tests first

- Port every unit test row (`workflow-port-dotnet-rust.md` §9) + write `added` tests for uncovered behavior items and `tech-test.md` classes.
- Generate structured-output golden fixtures via `port/oracle/` (never hand-type).
- Confirm tests fail or fail to compile before Stage 5 (passing before body exists proves nothing).

## Stage 5 — Implement

- Port the **whole** unit (all API rows + behavior items; no partial done).
- Follow Stage 3 Design (record ownership changes in unit record first), `IM-*` rules, and `tech-dotnet-rust.md`.
- Add rustdoc on public items (`Port of Namespace.Type.Member.`, plus ownership model & rejected C# form on types).
- For large units (> ~40 API rows or 1,500 source LOC), implement member-group by member-group, running tests and ticking rows per group (unit stays `wip` until all groups finish).
- Unportable row without `PA-*` → stop row, write `BL-*`, mark `blocked`, finish rest of unit; never ship a weaker body.

## Stage 6 — Verify and hunt

Run in order; return to Stage 5 on failure. After 2 failed fixes for one root cause, rule out collision once (Section 4.14); if still failing, book technical `BL-*`, mark affected rows `blocked`, go to Stage 7.

1. `cargo fmt --check`
2. `cargo clippy -p <crate> --all-targets --all-features -- -D warnings`
3. `cargo test -p <crate> --release <unit filter>` (all ported + `added` tests)
4. Unit golden fixtures
5. ❗ **Hunt:** re-open `.NET` source **from disk** (never memory):
   - Map every behavior item to its Rust line and passing test (missing = gap).
   - Compare counts: public members vs API rows; `throw` sites vs error items; enums, constants, defaults, overloads.
   - Grep unit Rust files for `todo!`, `unimplemented!`, `unreachable!`, `TODO`, `FIXME`, `simplif`, `minimal`, `for now`, `not yet`, `stub`, `placeholder`, `subset`, `unsupported`, `ignored`, `only supports` (remove or tie to undone row).
   - Audit `clone`, `Box`, `Rc`, `Arc`, `RefCell`, `Mutex`, `RwLock`, `unsafe` vs Design and approved sites.
   - Verify every `deviated` row's `DV-*` lists all observable diffs + passing pinning test.
6. Run assembly balance check (`workflow-port-dotnet-rust.md` §7).

## Stage 7 — Close the books

In the same change as the code:
- Set final row statuses (unit done iff all rows done), update `DV-*`/`BL-*`/`SB-*`, fill unit **Verification**, update `STATUS.md` (balance, next **Position**, **Waits on**, last completed).
- Chat (1 short paragraph, user language): unit, status counts, new `DV-*`/`BL-*`/`SB-*`, balance status (no code recap).

## Stage 8 — Milestone (assembly complete)

When every assembly unit is done or blocked:
1. Run `cargo test -p <crate> --release` + all assembly fixtures.
2. Run MANIFEST benchmarks → `BENCHMARKS.md` (slower than target → open optimization row in owning unit; never trade behavior for speed without `PA-*`/`BL-*`).
3. Read `workflow-implement.md` § Review until clean and `workflow-review.md` now; run Review until clean on crate (fix via Stages 5–7; missing behavior item re-opens unit).
4. Update `STATUS.md` milestone line.

## Final Report (on stop)

- **Complete:** start `workflow-port-dotnet-rust.md` Phase 3.
- **Waiting:** list every open `BL-*` (question, options, held rows); resume after human answers in `BLOCKERS.md`.
- **Stopped (error):** cause, last consistent `STATUS.md`, repro command.

Read `tech-reporting.md` § Run report now. Chat: run report — **Outcome** (counts + paths), **Not done** (unported units), **Needs you** (open `BL-*` with question + options); no code recap.

## Loop rules

- Keep one writer (never split units across parallel agents); books are the checkpoint, human commits (Section 4.11).
- ❗ Never mark a row done because code "should" cover it; done requires green tests after the Hunt.
- Never downgrade `ported` to soft text; later gaps re-open rows to `open` with a new behavior item.
