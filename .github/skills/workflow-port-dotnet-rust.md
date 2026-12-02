# .NET → Rust Port Workflow

Load on `/port-dotnet-rust`, when porting .NET/C# to Rust, or when `port/**` is in scope. Apply `copilot-instructions.md`. Load now: `workflow-port-dotnet-rust-loop.md`, `workflow-port-dotnet-rust-books.md`, `tech-dotnet-rust.md`, `tech-csharp.md`, `tech-rust.md`, `tech-test.md`, `tech-rust-test.md` (+ `tech-tunit.md` if source uses TUnit).

Keep this workflow generic for any .NET solution; put project specifics in `port/MANIFEST.md`.

**Purpose:** Produce a **complete, content-equivalent** Rust port. After one human alignment phase, port autonomously until every inventory row is booked done or waits on a human answer.

## 1) Why ports failed before

Earlier ports hid missing cases, guards, and settings behind soft status words (`short`, `shape`, "minimal field set", "cone"). This workflow closes those gaps:

| Gap | Countermeasure |
|-----|----------------|
| Unknown scope | Machine inventory of every public member and .NET test |
| Partial types | One whole type per unit; no partial "done" |
| Hidden simplification | Per-member behavior items, each tested |
| Soft status words | Closed status set; `deviated` requires a `DV-*` record |
| Drift | Balance check every iteration: inventory rows = booked rows |

## 2) Equivalence (what "ported" means)

A Rust item is **equivalent** when, across the source's full input domain:
- Result value matches (after `MANIFEST.md` Idiom Map).
- Failure class matches (exception type → mapped error variant).
- Publicly visible state transitions match.
- Emitted data (bytes, text, trees, events, **and order** where defined) matches.
- Caller guarantees hold (thread safety, idempotency, disposal, observable laziness).

Form may differ only by Idiom Map rules (`IM-*`); any other form difference is a deviation.

❗ **Forbidden as `ported`** (each is a deviation or open work, never silent):
- Subset of cases, fields, options, overloads, enum values, or settings
- Happy path only; missing guard or error branch
- Different fixed limit, default, or constant
- Collapsed states (`null`/empty/missing; absent/zero)
- Algorithm differing on edge cases (rounding, overflow, ordering, Unicode)
- Observable eager vs lazy or copy vs share change
- Dropped thread-safety or reentrancy guarantee
- Stub, `todo!()`, placeholder success, or public item doing less than its name promises

**Near the source, not forced 1:1:** keep public API close (types, mapped members, parameter meanings, defaults); design internals for idiomatic Rust ownership and performance (`tech-dotnet-rust.md`). State each unit's ownership model and optimization mappings in its unit record before writing the body.

## 3) Priority on conflict

1. Safety (no UB, no data race) → 2. Equivalent observable behavior (§2) → 3. Public API close to source (Idiom Map) → 4. Performance ≥ .NET on agreed hot paths → 5. Idiomatic internals.

## 4) Phases

**Flow:** `Phase 0 Intake → Phase 1 Alignment (MANIFEST approved) → Phase 2 Autonomous loop (blocker answered → Phase 2) → Phase 3 Closing audit (gaps found → Phase 2) → Human release review.`

### Phase 0 — Intake (agent, no product code)
1. Map solution: projects, refs, TFMs, NuGet packages, test projects/framework, `unsafe`, P/Invoke, reflection, source generators, `dynamic`, `async`, events, `lock`, `Interlocked`, SIMD, culture, regex, time, benchmarks.
2. ❗ Generate the **inventory** (§6) with tools; never write or edit API or test inventories by hand.
3. Build per-assembly type dependency graph; collapse cycles into one unit; order topologically (leaves first, assemblies in reference order).
4. Treat existing Rust code as **unverified prior art** (distrust old status words; re-audit like new work).
5. Write the **Hard-spot list** (reflection, generators, `dynamic`, `async`, culture, UTF-16, open enums, reentrant locks, GC graphs, finalizers, regex, `decimal`, `DateTime`) with proposed handling.
6. Draft `port/MANIFEST.md` (`workflow-port-dotnet-rust-books.md`, status **Draft**). Phase 0 may create tooling under `port/tools/` and `port/oracle/` (show both in alignment).

### Phase 1 — Alignment (human, Grill Me)
Walk `MANIFEST.md` section by section; ask only what code cannot answer. Human approves:
- **Scope** (assemblies, tests, `EX-*` exclusions) & **Crate map** (workspace, `rust-version`, edition 2024).
- **Dependencies** (purpose + license; unlisted crates forbidden in Phase 2).
- **`unsafe` policy** (approved sites only; `#![forbid(unsafe_code)]` elsewhere).
- **Idiom Map (`IM-*`)** (`tech-dotnet-rust.md` defaults + overrides) & **Pre-approved deviations (`PA-*`)** with required tests.
- **Hard-spot decisions**, **Oracle** (ported tests, golden fixtures, differential runs), **Performance** targets, **Trust-boundary limits** (Section 4.2), and optional **Priority targets** (order only, never completeness).

MANIFEST **Approved** = plan approval (Section 6); from here never wait for chat answers.

### Phase 2 — Autonomous loop
Run `workflow-port-dotnet-rust-loop.md` (one unit per iteration; books updated every iteration; questions become `BL-*`).

### Phase 3 — Closing audit
When the loop stops (**Complete** or **Waiting**):
1. Re-run inventory (new/changed .NET members become `open` → back to Phase 2).
2. Run balance check (§7; mismatch = Error).
3. Run full Release Rust suite, oracle fixtures, and benchmarks.
4. Read `workflow-implement.md` § Review until clean and `workflow-review.md` now; run Review until clean per crate with this skill loaded (hunt §2 simplifications first).
5. Write `port/REPORT.md` (`workflow-port-dotnet-rust-books.md`). Human approves release; "it builds" is not acceptance.

## 5) Status model

Closed set for API rows, behavior items, and test rows:

| Status | Meaning |
|--------|---------|
| `open` | Not started in Rust |
| `wip` | Porting in current unit |
| `ported` | Equivalent (§2); named tests pass |
| `deviated` | Observable diff in `DV-*` + pinning test |
| `n/a` | Cannot exist in Rust by cited `IM-*` (behavior/test rows only) |
| `added` | New Rust test without .NET counterpart (test rows only) |
| `excluded` | Human decision (`EX-*`) |
| `blocked` | Awaits human answer (`BL-*`) |

- **Done** = `ported`, `deviated`, `n/a`, `added`, `excluded`. Unit done iff every row done; rollup worst-first: `blocked` > `open` > `wip` > `deviated` > `ported`.
- Never use `deviated` as a shortcut; list every observable difference (omission = defect).
- Ban soft words (`short`, `shape`, `partial`, `minimal`, `simplified`, `mostly`) in books.

## 6) Inventory (debit side)

Deterministic, diffable files under `port/inventory/`:
- `<Assembly>.api.txt`: one public/protected member per line in .NET doc-comment ID format (`T:`, `M:`, `P:`, `F:`, `E:` — ctors, operators, explicit interfaces, nested public types, enum fields, constants, compiler-generated observable record members like `Equals`/`GetHashCode`/`==`/`!=`/`Deconstruct`). Prefer `PublicAPI.Shipped.txt`; else zero-NuGet reflection tool in `port/tools/ApiInventory` reading Release assemblies. Put unspeakable members (`<Clone>$`, `EqualityContract`) in a separate `filtered` block.
- `<TestProject>.tests.txt`: native list runner output (TUnit/MTP: `dotnet test --project <proj> -- --list-tests`; VSTest: `dotnet test --list-tests`), one line per data row.
- Derive behavior items per member from source (loop Stage 3); re-run inventory whenever .NET source changes.

## 7) Books (credit side) and balance

Files under `port/` (templates: `workflow-port-dotnet-rust-books.md`): `MANIFEST.md` (alignment) · `STATUS.md` (small balance sheet, read first on resume) · `units/<Assembly>/<Unit>.md` (API/BH/test rows, design, verification) · `DEVIATIONS.md` (`DV-*`) · `BLOCKERS.md` (`BL-*`, `SB-*`) · `BENCHMARKS.md` · `REPORT.md` · `inventory/`, `fixtures/`, `tools/`, `oracle/`.

❗ **Balance rule:** book every inventory line in **exactly one** unit record and ensure every booked API/test ID exists in the inventory (`inventory = open + wip + ported + deviated + n/a + excluded + blocked`). Verify every iteration via `Grep` over `port/units/` vs `port/inventory/` (counts, missing, duplicates, unknown). Unbalanced books = Error; stop porting until fixed.

In rustdoc, name the source (`Port of Namespace.Type.Member.`); never put `DV-*`/`BL-*`/`IM-*` in code (Section 4.1).

## 8) Autonomy boundaries

| Situation | Action |
|-----------|--------|
| Form diff covered by `IM-*` | Decide alone; cite `IM-*` in unit record |
| Internal design, memory ladder class, helpers, test layout, or unobservable internal change | Decide alone; note in unit record |
| Observable diff covered by `PA-*` | Decide alone; write `DV-*` citing `PA-*` + required test |
| Unapproved observable diff, new crate, new `unsafe`, public API or limit change | Write `BL-*`; mark rows `blocked`; continue elsewhere |
| Suspected .NET bug | Port .NET behavior; write `SB-*` with reproducer (never fix silently) |
| .NET test contradicts .NET code | Code is oracle; port behavior; write `SB-*`; keep test row `blocked` |
| Mid-run inventory drift, broken toolchain, unclosable balance | Stop loop; report |

In Phase 2, `BL-*` + continuing independent units satisfies Section 1/4.7 stop-and-ask rules.

## 9) Tests

- Port every .NET test case with **same inputs, same assertions, every data row**, snake_case method name (`TryParse_Invalid_ReturnsFalse` → `try_parse_invalid_returns_false`).
- Never weaken assertions: `Assert.Throws<FormatException>` maps to matching the mapped error variant, never `is_err()`.
- Mark Rust-impossible tests `n/a` citing `IM-*`; port any surviving intent.
- Add `added` tests for uncovered behavior items and `tech-test.md` classes.
- Generate golden fixtures under `port/fixtures/` via `port/oracle/` (canonical deterministic text/JSON; never hand-edit).
- Fix a .NET test only per §8 if it fails on .NET itself (record in unit record + `SB-*`).

## 10) Done for the port

- [ ] Inventory re-run; balance closes with 0 `open`, `wip`, `blocked`
- [ ] Every `deviated` row has complete `DV-*` + pinning test; every `n/a` cites `IM-*`
- [ ] All .NET tests booked; Release suite and oracle fixtures green
- [ ] `cargo fmt --check` and `cargo clippy --all-targets --all-features -- -D warnings` clean
- [ ] Zero `todo!`/placeholder/simplification markers (loop Stage 6 Hunt)
- [ ] `unsafe` only at MANIFEST sites with `// SAFETY:`
- [ ] Benchmarks vs MANIFEST targets recorded; `REPORT.md` written; human release review done
