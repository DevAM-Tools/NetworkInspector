# Test Strategy

Load whenever tests or production APIs are in scope (Section 4.5). Case design lives here; runner mechanics live in `tech-tunit.md`, `tech-pytest.md`, `tech-rust-test.md`, `tech-playwright.md`.

## What exhaustive means

Test **behavior classes**, never value enumeration:
- happy path · expected errors / `Err` / `false` · boundaries (empty, min, max, off-by-one)
- collections of size 0, 1, 2 · `null`/absence where allowed
- concurrency on shared state · trust-boundary/misuse cases on public APIs · limits (`tech-limits.md` § Tests)

```text
Wrong: [Arguments(0), (1), (2), … (int.MaxValue)] for Clamp
Right: empty, 1 item, 2 items, min, max, min-1, overflow-relevant, null if allowed
```

## Speed

- Keep unit tests ≤ 100 ms (Section 4.5); mark slower tests slow/integration. Never sleep (`Sleep`/`time.sleep`/`thread::sleep`), hit network, wait on real clocks, or spawn processes when deterministic fakes suffice.
- Assert one behavior per test; parametrize related inputs instead of copy-pasting.

## Host safety

Classify every test by host effect (agent integrated browser counts as Contained, Section 4.8):

| Effect | Examples | Default run |
|--------|----------|-------------|
| Contained | In-process code, fakes, test's temp dir, OS-picked loopback port, headless browser, owned child process | Allowed |
| Visible | Window, dialog, tray icon, notification, sound, focus/cursor grab, headed browser, desktop automation | Never |
| Global | Clipboard, registry, user/machine settings or env vars, writes outside temp dir, system time, certs, services, printers, network config, other processes | Never |
| Heavy | Exceeds § Resource budget; load/stress runs; exceeds time budget | Never |

- Prevent OS crash dialogs on deliberate crash tests (Windows TUnit: [crash-test check](tech-tunit.md#fixtures-and-parallelism)). Never modify registry keys or OS error-reporting settings to suppress them (Global, Section 4.5).
- Design for Contained: put OS services (clipboard, window, dialog, file picker, registry, clock, process start) behind narrow interfaces; test logic via fakes and keep real adapters branchless pass-throughs.
- Treat any Visible, Global, or Heavy card/test as Decision class (Section 4.5, Section 4.16): ask before writing (`/plan` Stage 3 or `/evolve` Spec delta), never write on your own judgment. Offer:

| Option | Reader gets |
|--------|-------------|
| A) Fake only | Logic tested via fake; adapter reviewed (`Proof: review — {reason}`) |
| B) Opt-in host test | Runs only when started by name (§ Opt-in); never in default run or `Verify` |
| C) Demo | Person tries once (`Proof: demo — {reason}`) |
| D) No proof | `Proof: waived — {reason}` |

- Record answer in plan **Topics** `Host`, card **Content**/**Out**, and requirement **Proof**; name effect (never question ID) in test doc comment. Unapproved Visible/Global/Heavy tests are review Errors.

```text
Wrong: ClipboardTests writes real clipboard, wiping the user's copied text.
Right: CopyRowCommand takes IClipboard; test asserts fake received "Report;3". Card Out: real write reviewed.
```

### Environment variables
- Never switch product behavior for tests via env var, registry key, or global flag — inject via constructor, options, CLI arg, or test host config (Section 4.5). Never mutate the test process's env vars (shared across parallel tests and children); pass child env via start info.
- Machine runner config (browser channel, cache path: `tech-playwright.md`) read once is allowed.

```text
Wrong: if (Environment.GetEnvironmentVariable("APP_TEST_MODE") == "1") { skipDialog = true; }
Right: new ExportCommand(fileDialog); test injects fake dialog returning a temp path.
```

### Resource budget
Defaults for default runs (changes require Heavy approval, Section 4.5):
- Run ≤ `max(1, logical cores / 2)` test-started processes (apps, browsers, CLIs) and ≤ 4 browser instances (new context per test, never browser per test); start the app under test once per run or class, never per test; give every started process a timeout and kill its full process tree in teardown (even on failure).
- Keep generated test data ≤ 100 MB per test (disk and RAM); never busy-wait. Enforce via runner caps (`tech-tunit.md`, `tech-pytest.md`, `tech-rust-test.md`, `tech-playwright.md`).

### Opt-in
Mark approved Visible/Global/Heavy tests using the stack skill's opt-in marker (`tech-tunit.md` § Fixtures and parallelism, `tech-pytest.md` § Markers, `tech-rust-test.md` § Host tests) so default runs skip them. Restore mutated state in teardown and document effect + run command in doc comment.

## Allocation tests

Measure allocations over several rounds and assert on the minimum round (real per-item allocations appear every round; single runs flake under load).

## Runs

- Run only change-covering tests via stack filters (`tech-tunit.md`, `tech-pytest.md`, `tech-rust-test.md`, `tech-playwright.md`) unless the change can break unnamed tests, user asks, or at final verification (`workflow-implement.md` Stage 3).
- On failure: run smallest filter, rule out collisions (Section 4.14), then debug (Section 4.15).

## Web UI (Playwright)

A green unit/component suite is not product UI coverage. Prove user-visible behavior in Playwright across all behavior classes above (happy, errors, boundaries, viewports, readable trust-boundary messages) as `TEST-<AREA>-<TOPIC>` **Content**. Never skip journeys to shrink the suite, and never assert pixels/CSS rules — assert observable UI (text, rows, errors, URL, focus, enabled/disabled, task-breaking layout). Mechanics, asserts, and host caps: `tech-playwright.md`. Component logic stays in the component runner (`tech-blazor.md`).

## Two layers

| Layer | Derived from | Written | Lives |
|-------|--------------|---------|-------|
| Card test | Requirement (actor observable) | Content before code (`/plan` Stage 6, `/evolve` Stage 2) | `spec/tests/` card + marker on test |
| Code test | Written code (members, branches, guards) | In the editing step after Edit | Test project only (no card, no marker) |

- ❗ Cards are the agreed minimum, never the whole suite; a step or finding fix is incomplete until its code tests exist and its ledger line is recorded (§ Code tests). Plan test code never replaces card **Content**, and a green build is not a test.

## Code tests

After every Edit, walk every added or changed member and book each item as a new code test, covering card ID, or `n/a — {reason}` (never duplicate a card test):

| Item | Book |
|------|------|
| Branch | Every branch and early return |
| Error path | Every failure result, error code, guard throw |
| Parameter guard | Every rejected value, absence, first accepted value |
| Loop | 0, 1, 2 iterations; first and last element |
| Arithmetic | Every overflow guard at max (Section 4.1) |
| State | Every transition + one refused transition |
| Limit | `tech-limits.md` § Tests |
| Claim | Concurrent test per thread-safety claim; § Allocation tests per allocation claim |

- Test private members via nearest internal/public member; never widen visibility for tests (Section 4.9).
- Make code tests falsifiable: assert exact values, error codes, or messages (`no exception`, `not null`, `count > 0` alone are not assertions).
- If a code test reveals unnamed user-visible behavior (message, refusal, default), keep the test and raise it (`/implement` → **Needs you**; `/evolve` → proposed card in next Spec delta). Change code tests only with their member, never to get green (Section 4.5).

Record one ledger line beside Sync check at close:
```text
Code tests: Export.Create — empty name, at limit, above limit, duplicate (= TEST-EXPORT-NO-DUPLICATE);
            ExportStore.Contains — absent, case differs · 5 added · n/a: ExportStore.Dispose (no branch)
```
```text
Wrong: All cards in Step 2 are ✅, so Step 2 is tested (missing overflow guard in Total.Add and empty-file branch).
Right: Walk Total.Add and Reader.Read, add AddAtMaxReturnsOverflow and ReadEmptyFileReturnsNoRows, log ledger line.
```

## Design

- Prefer real deterministic code; mock only external/non-deterministic dependencies. Write falsifiable tests.
- Name `unit_scenario_expected` (C#: PascalCase, `tech-tunit.md`); put `TEST-` IDs only in markers, never method names.
- Separate Arrange, Act, Assert with blank lines. Cover Windows/Linux/macOS on x64/ARM64 unless scoped narrower.
