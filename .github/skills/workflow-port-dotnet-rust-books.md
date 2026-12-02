# .NET → Rust Port Books — Templates and Worked Example

Load with `workflow-port-dotnet-rust.md`. Follow these fixed field names for every file under `port/` (English only; statuses: `workflow-port-dotnet-rust.md` §5; default `IM-*`: `tech-dotnet-rust.md` §2).

## 1) ID scheme

| ID | Meaning | Lives in |
|----|---------|----------|
| `T:` `M:` `P:` `F:` `E:` | .NET doc-comment ID of public member | inventory, unit records |
| `Namespace.Class.Method(args)` | .NET test case from runner | inventory, unit records |
| `BH-nn` | Behavior item per unit (`VlanId:BH-04`) | unit record |
| `IM-nn` | Idiom Map rule | `tech-dotnet-rust.md`, MANIFEST amendments |
| `PA-nn` | Pre-approved deviation class | MANIFEST |
| `EX-nn` | Exclusion | MANIFEST |
| `HS-nn` | Hard spot + decision | MANIFEST |
| `DV-nnn` | Deviation record | `DEVIATIONS.md` |
| `BL-nnn` | Blocker (human question) | `BLOCKERS.md` |
| `SB-nnn` | Suspected .NET source bug | `BLOCKERS.md` |

## 2) `port/MANIFEST.md`

```markdown
# Port Manifest — {Solution} → Rust

**Status:** Draft | Approved
**Approved by:** {name} · **Amendments:** {BL-* list}

## Scope
| Assembly | Crate | Tests |
|----------|-------|-------|
| {Assembly} | `{crate}` | {TestProject} |
- **Out:** {excluded assemblies + reason}
- **Exclusions:** `EX-01` {member/feature} — {reason} — {decider}

## Workspace
- Path: `rust/` · edition 2024 · `rust-version = "1.85"` · resolver 3
- Approved crates: `{crate}` {version} — {purpose} — {license}
- `unsafe` approved at: {module/pattern} — {invariant}. Elsewhere `#![forbid(unsafe_code)]`.

## Idiom Map
Defaults: `tech-dotnet-rust.md` §2 unless overridden:
- Changed: `IM-04` {new wording}
- Added: `IM-40` {rule}

## Pre-approved deviation classes
- `PA-01` {class} · **Allowed when:** {condition} · **Required test:** {pattern}

## Hard spots
- `HS-01` {spot, location} · **Decision:** {handling} · **Rows:** {IDs or "all of type X"}

## Oracle
- Ported .NET tests: {projects}
- Golden fixtures: `port/oracle/{Harness}` writes `port/fixtures/{area}/…` via `{command}`
- Differential runs: {inputs, comparison}

## Performance
| Scenario | .NET command | Rust command | Target |
|----------|--------------|--------------|--------|

## Limits
- {limit}: {value/range} · {threat} · constant | configurable ({where, who, default}) · secure | open by default ({why}). Matches source unless approved here.

## Priority targets
- {unit list} (order only).

## Units
1. `{Assembly}/{Unit}` — types: {list} — depends on: {units}
```

## 3) `port/STATUS.md`

Keep short; read first on resume.

```markdown
# Port Status

**Position:** `{Assembly}/{Unit}` ({status}) · **Next:** `{Unit}`, `{Unit}`
**Waits on:** `{Unit}` ← `BL-nnn`
**Last completed:** `{Unit}`
**Balance:** ok | broken ({what})

## Balance per assembly
- **{Assembly}** API {n}: ported {n} · deviated {n} · excluded {n} · blocked {n} · wip {n} · open {n}
  - Behavior {n}: ported {n} · deviated {n} · n/a {n} · blocked {n} · wip {n} · open {n}
  - Tests {n} (.NET) + {n} added: ported {n} · deviated {n} · n/a {n} · excluded {n} · blocked {n} · wip {n} · open {n}
  - Units {n}: done {n} · wip {n} · open {n} · blocked {n} · Milestone: ⬜ | ✅ {review path}

## Open blockers
- `BL-nnn` {one-line question} — holds {n} rows
```

## 4) Unit record `port/units/<Assembly>/<Unit>.md`

```markdown
# {Unit} — {Assembly}

**Status:** open | wip | done | blocked
**Source:** [`{path}.cs`](../../../{path}.cs)
**Rust:** [`{path}.rs`](../../../rust/{path}.rs) · `{crate}::{Type}`
**Depends on:** `{Unit}` · **Used by:** `{Unit}`

## Contract
{Purpose, invariants, thread safety, post-failure state; 3–8 sentences from source.}

## Design
- **Rust form:** {struct/enum/trait/newtype}, derives
- **Ownership:** {memory class} · **Rejected:** {C#-shaped form + why}
- **Idiom rules applied:** `IM-nn` {short}, …
- **Source optimizations:** {opt} → mapped | adapted ({how}) | dropped ({why})
- **Strings:** {Text / &str / String choices + why}

## API rows
- `{doc ID}` → `{Rust item}` — **{status}** — tests: `{rust_test}` · {IM/DV/BL ref}

## Behavior items
- `BH-nn` [L{line}] {observable outcome} → `{Rust location}` — **{status}** — tests: `{rust_test}`

## Test rows
- `{.NET test case}` → `{rust_test}` — **{status}** · {note if not 1:1}

## Deviations / blockers
- `DV-nnn` {title} · `BL-nnn` {title}

## Verification
- `{command}` → {result}
- Hunt: {counts compared, markers = 0}
```

## 5) `DV-nnn` in `port/DEVIATIONS.md`

```markdown
### DV-nnn — {title}
- **Rows:** `{doc ID}`, `{Unit}:BH-nn`
- **Class:** forced | improvement | scope · **Approval:** `PA-nn` | `BL-nnn` answer | MANIFEST `HS-nn`
- **.NET behavior:** {exact + source line}
- **Rust behavior:** {exact}
- **Observable differences:** {every one; "none besides the listed" is forbidden}
- **Why:** {reason}
- **Caller gains / loses:** {…} / {…}
- **Pinning test:** `{rust_test}`
```

## 6) `BL-nnn` and `SB-nnn` in `port/BLOCKERS.md`

```markdown
### BL-nnn — {one-sentence question}
- **Rows:** {IDs} · **Holds units:** {list}
- **Context:** {source link + findings}
- **Evidence:** {quoted source, command output, or failing test}
- **Impact:** {what stays unported/wrong; risk if guessed}
- **Options:** A {…, consequence} · B {…, consequence}
- **Agent recommendation:** {A/B + why}
- **Answer:** {human}
- **Applied:** {loop: MANIFEST amendment, reopened rows}

### SB-nnn — {suspected .NET bug}
- **Source:** [`{path}`](../{path}) L{line}
- **Reproducer:** {input → .NET output → expected}
- **Port keeps .NET behavior:** yes · **Pinning test:** `{rust_test}`
- **Answer:** {keep | fix in both | fix in Rust only → DV}
```

## 7) `port/BENCHMARKS.md` and `port/REPORT.md`

```markdown
### {Scenario}
- Workload: {input, counts, warmup} · Machine: {cpu, os}
- .NET: {throughput, wall time} · Rust: {throughput, wall time} · Target: {met | missed by x %}
- Owning units: `{Unit}`
```

```markdown
# Port Report — {Solution}
**Verdict:** complete | waiting ({n} blockers)
**Balance:** {per-assembly lines from STATUS}
**Deviations:** {count by class + links}
**Suspected source bugs:** {list}
**Performance:** {scenarios vs target}
**Reviews:** {review paths per crate}
**How to verify:** {commands}
```

## 8) Worked example — `VlanId`

Copy the depth, not the content. Complete unit record for an illustrative 12-bit VLAN tag (`0..=4095`) with zero ellipses:

```markdown
# VlanId — Sample.Values

**Status:** done
**Source:** [`src/Sample.Values/VlanId.cs`](../../../src/Sample.Values/VlanId.cs)
**Rust:** [`rust/sample-values/src/vlan_id.rs`](../../../rust/sample-values/src/vlan_id.rs) · `sample_values::VlanId`
**Depends on:** `ValueError`, `InlineText` · **Used by:** `EthernetFrame`

## Contract
12-bit IEEE 802.1Q VLAN identifier (`0..=4095`). Constructor masks to the low 12 bits so every constructed value is valid. Text form is unsigned decimal without leading zeros (`"0"`..`"4095"`); binary form is 2 bytes big-endian (`u16` low 12 bits). Equality, hash, and order follow raw value. Immutable `Copy` value; thread-safe by construction.

## Design
- **Rust form:** `#[derive(Clone, Copy, PartialEq, Eq, Hash, PartialOrd, Ord, Default)] struct VlanId(u16)`
- **Ownership:** `Copy` (2 bytes) · **Rejected:** `&VlanId` params (nothing to borrow)
- **Idiom rules applied:** `IM-01` ctor → `new`, `IM-03` Try/throw pair → one `Result` fn, `IM-05` out-param on failure not observable, `IM-07` null args, `IM-08` `object` overloads, `IM-10` `IParsable` → `FromStr`, `IM-12` `ToString` → `Display`, `IM-13` equality derives, `IM-14` hash values not ported, `IM-20` count-or-zero → `Result<usize, _>`, `IM-22` `FormatTemp` → `InlineText<4>`
- **Source optimizations:** `AggressiveInlining` → `#[inline]` + `const fn` · `TempString` thread-static buffer → `InlineText<4>` stack value (no TLS/aliasing) · `stackalloc char[4]` → `[u8; 4]`
- **Strings:** parse takes `&str`; `format_inline()` returns `InlineText<4>`; `format_into(&mut [u8])` writes caller buffer

## API rows
- `T:Sample.Values.VlanId` → `VlanId` — **ported**
- `M:Sample.Values.VlanId.#ctor(System.UInt16)` → `VlanId::new` — **ported** — tests: `ctor_masks_to_12_bits`, `ctor_valid_stored` · IM-01
- `P:Sample.Values.VlanId.RawValue` → `raw_value()` — **ported** — tests: `ctor_valid_stored`
- `M:Sample.Values.VlanId.TryFromBytes(System.ReadOnlySpan{System.Byte},Sample.Values.VlanId@)` → `from_bytes` — **ported** — tests: `try_from_bytes_short_fails` · IM-03
- `M:Sample.Values.VlanId.FromBytes(System.ReadOnlySpan{System.Byte})` → `from_bytes` — **ported** — tests: `from_bytes_big_endian`, `from_bytes_short_throws` · IM-03
- `M:Sample.Values.VlanId.TryParse(System.ReadOnlySpan{System.Char},Sample.Values.VlanId@)` → `parse` — **ported** — tests: `try_parse_valid`, `try_parse_invalid_fails` · IM-03
- `M:Sample.Values.VlanId.System#IParsable{Sample#Values#VlanId}#Parse(System.String,System.IFormatProvider)` → `impl FromStr` — **ported** — tests: `from_str_invalid_returns_err` · IM-10
- `M:Sample.Values.VlanId.FormatInto(System.Span{System.Char})` → `format_into` — **ported** — tests: `format_into_short_writes_nothing` · IM-20
- `M:Sample.Values.VlanId.FormatTemp` → `format_inline() -> InlineText<4>` — **ported** — tests: `format_temp_matches`, `format_inline_no_aliasing` · IM-22
- `M:Sample.Values.VlanId.ToString` → `impl Display` — **ported** — tests: `display_matches_decimal` · IM-12
- `M:Sample.Values.VlanId.CompareTo(System.Object)` → `impl Ord` — **ported** — tests: `compare_ordering` · IM-08
- `M:Sample.Values.VlanId.Equals(System.Object)` → `impl PartialEq` — **ported** — tests: `equality_and_hash` · IM-08, IM-13, IM-14

## Behavior items
- `BH-01` [L18] ctor masks to low 12 bits (`value & 0x0FFF`) → `new` — **ported** — tests: `ctor_masks_to_12_bits`
- `BH-02` [L32] `TryFromBytes`/`FromBytes` < 2 bytes → failure (`ArgumentException` on throw path); trailing bytes ignored → `from_bytes` `Err(ValueError::ShortInput)` — **ported** — tests: `try_from_bytes_short_fails`, `from_bytes_short_throws`, `from_bytes_ignores_trailing` · IM-03
- `BH-03` [L33] failure sets `out id = default` → — **n/a** (IM-05: no out-param on `Err`)
- `BH-04` [L48] `TryParse` rejects empty, >4 UTF-16 units, non-ASCII digits, leading `+`/`-`, or value > 4095 → `parse` `Err(InvalidFormat)` — **ported** — tests: `try_parse_invalid_fails`, `parse_non_ascii_returns_invalid_format`
  Note: UTF-16 vs UTF-8 length differs only on non-ASCII; any non-ASCII char fails digit check in both .NET and Rust (proven by added non-ASCII test).
- `BH-05` [L61] `IParsable.Parse(null)` → `ArgumentNullException` → — **n/a** (IM-07)
- `BH-06` [L75] `FormatInto` short buffer → returns 0, writes nothing → `format_into` `Err(BufferTooSmall)` — **ported** — tests: `format_into_short_writes_nothing` · IM-20
- `BH-07` [L89] `FormatTemp` TLS buffer aliased across calls → `format_inline` owned stack value (no aliasing) → **ported** — tests: `format_temp_matches`, `format_inline_no_aliasing` · IM-22
- `BH-08` [L102] `CompareTo(null)` → 1; wrong type → `ArgumentException` → — **n/a** (IM-07, IM-08)
- `BH-09` [L108] order, equality, hash follow raw value; `default` is `0` → derives — **ported** — tests: `compare_ordering`, `equality_and_hash`, `default_is_zero`

## Test rows
- `Sample.Values.Tests.VlanIdTests.Ctor_MasksTo12Bits` → `ctor_masks_to_12_bits` — **ported**
- `Sample.Values.Tests.VlanIdTests.Ctor_Valid_Stored` → `ctor_valid_stored` — **ported**
- `Sample.Values.Tests.VlanIdTests.FromBytes_BigEndian` → `from_bytes_big_endian` — **ported**
- `Sample.Values.Tests.VlanIdTests.TryFromBytes_Short_Fails` → `try_from_bytes_short_fails` — **ported** · `out == default` is BH-03 n/a
- `Sample.Values.Tests.VlanIdTests.FromBytes_Short_Throws` → `from_bytes_short_throws` (asserts `Err(ValueError::ShortInput)`) — **ported**
- `Sample.Values.Tests.VlanIdTests.TryParse_Valid("0","4095")` 2 rows → `try_parse_valid` (2 rows) — **ported**
- `Sample.Values.Tests.VlanIdTests.TryParse_Invalid("","4096","-1")` 3 rows → `try_parse_invalid_fails` (3 rows) — **ported**
- `Sample.Values.Tests.VlanIdTests.FormatTemp_Matches` → `format_temp_matches` — **ported**
- `Sample.Values.Tests.VlanIdTests.CompareTo_Null_Returns1` → — **n/a** (IM-07)
- `Sample.Values.Tests.VlanIdTests.CompareTo_WrongType_Throws` → — **n/a** (IM-08)
- (Rust only) `from_bytes_ignores_trailing`, `parse_non_ascii_returns_invalid_format`, `from_str_invalid_returns_err`, `format_into_short_writes_nothing`, `format_inline_no_aliasing`, `display_matches_decimal`, `compare_ordering`, `equality_and_hash`, `default_is_zero` — **added**

## Deviations / blockers
- none

## Verification
- `cargo test --manifest-path rust/Cargo.toml -p sample-values --release vlan_id` → 17 passed
- `cargo clippy --manifest-path rust/Cargo.toml -p sample-values --all-targets --all-features -- -D warnings` → clean
- Hunt: 12 API IDs = 12 rows · 2 `throw` sites = BH-02, BH-04 (+ null BH-05 n/a) · 0 markers · 0 `clone`/`Box`/`Arc`/`unsafe`
```

**Takeaways:** (1) Two .NET members (`TryFromBytes`/`FromBytes`) may map to one Rust fn, but both rows stay booked with `IM-03`. (2) Rust-impossible assertions (`out == default`, `null`, `object`) become explicit `n/a` rows citing `IM-*`, never silently dropped. (3) UTF-16 vs UTF-8 traps are analyzed and pinned by an `added` test.

### Counter-example (forbidden)

```markdown
## VlanId
- Status: **shape** — parse/format/bytes ported, minor API differences
```

This hides missing `Ord`, missing throw paths, unported data rows, `FormatTemp` mapping, and `null`/`object` cases — nobody can tell what is missing.
