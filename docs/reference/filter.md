<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Reference — Filter

Exact names, closed vocabularies, limits, defaults, grammar tables, and operator rules of `NetworkInspector.Filter`.

## Error kinds

`FilterError` carries a `FilterErrorKind` enum, a human-readable message, optional UTF-16 source coordinates (`Position` and `Length`, `-1` when unpositioned), and an optional closest-name quick-fix `Suggestion`.

| Kind | Phase | Span | Canonical message / rule |
|------|-------|------|--------------------------|
| `LexerError` | Front-end | Positioned | Unexpected character (full `Rune` length) or malformed token |
| `SyntaxError` | Front-end | Positioned | Malformed expression, unexpected token, or nested `flank(...)` inside `when:` |
| `InvalidValue` | Front-end / Options | Positioned (or unpositioned for invalid `FilterCompileOptions.RegexTimeout`) | Malformed literal, invalid regex, out-of-range value, or exceeded `filter.maxExpressionLength` |
| `UnsupportedFeature` | Front-end | Positioned | `'<feature>' was removed from the filter language in v1` (`seq`, `stream`, `window`, `let`, `where`, `step`, `nav`) |
| `UnknownField` | Binding | Positioned | `Unknown field or protocol '<name>'` or `Unknown field or protocol '<name>'. Did you mean '<suggestion>'?` |
| `TypeMismatch` | Binding | Positioned | Operator applied to incompatible operand kinds |
| `StackRequired` | Binding | Unpositioned | `A non-empty filter expression requires a protocol stack. Use Filter.Compile(expression, stack).` |
| `CompilerError` | Back-end | Unpositioned | Internal compilation failure |
| `CallbackFailed` | Front-end | Unpositioned | `Filter compile callback threw: <message>` |
| `RuntimeError` | Runtime | Unpositioned | Packet evaluation error (deferred-text formatter failure, foreign-stack packet, incomplete observer observation, backtracking regex timeout, invalid `PacketId` on stateful filter) |
| `OutOfOrder` | Runtime | Unpositioned | `Stateful filter requires ascending packet order: packet <id> follows <highest>. Call ResetState() before replaying earlier packets.` |
| `NoFieldTree` | Runtime | Unpositioned | `Filter evaluation requires a packet parsed with FieldTreeMode.Build.` |
| `NeedsFieldTree` | Observer compile | Unpositioned | `This expression selects a subtree and needs a field tree.` |

Error text formatting (`FilterError.ToString()`):
- Positioned (`HasPosition == true`): `[<Kind>] at <Position> (length <Length>): <Message>`
- Unpositioned (`HasPosition == false`): `[<Kind>]: <Message>`
- Quoted untrusted input (`FilterError.Quote`) is bounded to at most `32` Unicode scalar values (`Rune`s, appending `…` when longer and never splitting surrogate pairs), replacing all `Cc` control characters, `U+2028`, `U+2029`, bidirectional formatting controls (`U+202A`–`U+202E`, `U+2066`–`U+2069`), and unpaired surrogates with `U+FFFD`. `RuntimeError` never includes raw packet payload bytes.
- All parsing, formatting, and error text are culture-independent (`CultureInfo.InvariantCulture`).

## Name-span kinds

| Kind | Meaning |
|------|---------|
| `FieldPath` | Name used as a value operand (comparison, set, range, string predicate, slice, `len(...)`) or `flank` target |
| `ProtocolName` | Bare name used as a presence test (protocol or bare field path) |
| `ScopeAnchor` | Scope anchor name following `$` |
| `Incomplete` | Trailing incomplete name reported during partial parsing so editors can offer completions mid-edit |

## Compile options

| Option | Default | Allowed / behavior |
|--------|---------|--------------------|
| `OnFieldNameSpan` | `null` | Optional callback `(ReadOnlySpan<char> expression, int start, int length, FilterFieldNameKind kind)` using UTF-16 offsets; invoked even if later stages fail; thrown exceptions abort compile with `CallbackFailed` |
| `EnableMatchCache` | `true` | Enables per-packet evaluated/matched bitmap cache (`MatchCache`) for stateless filters (no cache allocated when `false`); always enabled for stateful filters (`flank`) |
| `RegexTimeout` | `null` (live `filter.regexTimeout`) | Per-compilation match timeout override for backtracking fallback regexes; validated in `(0, int.MaxValue - 1]` ms or `Regex.InfiniteMatchTimeout` |

## Filter limit catalog

All four declarations live in `FilterLimits.All` (idempotently registered via `FilterLimits.Register(SettingsManager)`), are read live at the start of each compile or completion call (falling back to catalog defaults when stackless or unregistered), and format hit sentences using `CoreLimitPolicy.HitMessage`.

| Key | Unit | Default | Hard range | `off` | Posture |
|-----|------|---------|------------|-------|---------|
| `filter.maxExpressionLength` | `Count` (UTF-16 code units) | `65,536` | `1` – `2,147,483,647` | Yes | Secure by default |
| `filter.nesting` | `Count` | `64` | `1` – `2,147,483,647` | Yes | Secure by default |
| `filter.terms` | `Count` | `1,024` | `1` – `2,147,483,647` | Yes | Secure by default |
| `filter.regexTimeout` | `Duration` | `1,000` ms (`1 s`) | `1` ms – `2,147,483,646` ms | Yes | Secure by default |

## Lexical grammar

Disambiguation order (most specific to least specific):
1. Colon-separated hex pairs (`HH:HH:...`, ≥2 two-digit groups, suppressed inside `[...]`, including `0b:`/`0B:` prefixes): 6 groups → `MacAddress`; any other count ≥2 → `HexBytes`.
2. IPv6 address (`::` prefix or ≥2 colons validated by `IPv6Address.TryParse`, suppressed inside `[...]`, including `0b::1`).
3. Radix-prefixed integers: `0x`/`0X`, `0b`/`0B` (only when not a hex-pair or IPv6 literal), `0o`/`0O`, optional `_` between digits.
4. Dotted-quad IPv4 (plain decimal runs without `_` in the first segment; 4+ dotted digit runs commit and validate as exact 4-octet `IPv4Address`, so `300.1.1.1` and `1.2.3.4.5` fail with `InvalidValue`).
5. Signed/unsigned decimal integer and decimal float (`[-]?d(.d)?` with `_` separators allowed; `-` is never applied to radix integers or durations), optionally followed (when non-negative) by a case-sensitive duration suffix (`ns`, `us`, `ms`, `s`, `m`, `h`, `packet`, `packets`).
6. Dotted identifiers (`ident(.ident)*`) and case-insensitive undotted keywords (`and`, `or`, `not`, `in`, `contains`, `matches`, `true`, `false`, `flank`).

String escapes inside `"..."`: `\n`, `\r`, `\t`, `\0`; any other `\X` produces literal `X`.

## Literals, windows, and dual bindings

| Literal / window | Target value type | Rules and range |
|------------------|-------------------|-----------------|
| Non-negative decimal or `0x`/`0b`/`0o` integer | `U64` | Full `0 ..= 2^64 - 1`; `_` allowed between digits |
| Leading `-` decimal integer | `I64` | `-2^63 ..= 0`; no `-0x` or `-2s` |
| Decimal fraction (`3.14`, `1_000.5`, `-10.5`, `-1_000.5`) | `F64` | Invariant signed/unsigned finite decimal float (`_` stripped); no `-1.5s` |
| 6-pair hex (`00:11:22:33:44:55`) | `MacAddress` | Alternate reading `Bytes(6)` when compared against `Bytes` |
| 8-pair hex (`01:02:03:04:05:06:07:08`) | `Bytes` | Alternate readings `Eui64` (8-byte big-endian) and `IPv6Address` (8 hextets) |
| Time window (`ns`, `us`, `ms`, `s`, `m`, `h`) | Nanoseconds (`long`) | Non-negative; exact 64-bit integer arithmetic for whole amounts and exact `decimal` arithmetic for fractions; strictly `< long.MaxValue` ns |
| Packet window (`packet`, `packets`) | Packet count (`int`) | Non-negative whole integer up to `ArrayIndexIdRange.MaxCount` |

## Grammar, comparisons, and accessors

- **Precedence (low to high):** `||`/`|`/`or` < `&&`/`&`/`and` < `!`/`not` < primary (`(...)`, `true`, `false`, `$Name[i?] { expr }`, `flank(field, args...)`, operand comparisons/sets/ranges/`contains`/`matches`/presence).
- **Removed v1 constructs (`UnsupportedFeature`):** `let`, `where`, `step` at term start; `seq`, `stream`, `window`, `nav` before `(`.
- **Flank rules:** `from:`, `to:`, `by:` (integer-only), `changed`, mandatory `within:`, optional stateless `when:` (nested `flank(...)` inside `when:` fails with positioned `SyntaxError`). Armed: `from:` + (`to:` and/or `by:`). Pairwise: all other valid forms.
- **Comparison (`FilterCompare`):** Delegates to `FieldValueData.CompareTo` (exact cross-type numeric, ordinal string, `NaN` total order, order-family rank) with `Bool` coerced to `0`/`1` against numeric types.
- **Accessors (`ValueAccessor`):** `[start:end]` slices `Bytes` zero-copy and fixed-width types in big-endian wire order (`Bool` 1 B, `IPv4` 4 B, `Mac` 6 B, `I64`/`U64`/`F64`/`Timestamp`/`Eui64` 8 B, `IPv6`/`Uuid` 16 B); `len(...)` returns UTF-8 byte length for `String`, byte length for `Bytes`, wire width for fixed-width types.
- **Regex engine (`FilterBinder.TryBuildRegex`):** Prefers linear-time `RegexOptions.NonBacktracking`; falls back to timeout-bounded backtracking only for backtracking-only syntax (lookaround, backreferences). Linear-time `matches` is eligible for `Filter.CreatePrecheckObserver()`.

## Completion contexts and pre-check bridge

- **Completion contexts:** `Expression`, `GateExpression` (inside `when:`, excluding `flank`), `AnyName` (after `$`), `ValueName` (after `flank(` / `len(`), `FlankArgument` (after `,` in `flank`), `AfterOperand`, `AfterTerm`, `Nothing`.
- **`MatchCache`:** Allocated lazily only when `EnableMatchCache` is `true` (always on for stateful filters). Publishes `_Matched` before `_Evaluated` with a memory barrier and keeps first-recorded verdicts on duplicates.
- **Pre-check bridge:** `Filter.CreatePrecheckObserver()` derives an equivalent skip-parse observer for stateless, unscoped, observer-compatible filters (including linear-time `RegexOptions.NonBacktracking` `matches`, excluding backtracking `matches`, stateful, scoped, always-match, and containerless protocols). `Filter.RecordVerdict` ignores poisoned filters and invalid `PacketId` values.
- **Runtime guard order (`Filter.TryIsMatch`):** `IsAlwaysMatch` → foreign stack (`RuntimeError`, no poison) → skip-tree packet (`NoFieldTree`, no poison) → sticky `PoisonError` → match cache hit → stateful invalid `PacketId` (`RuntimeError`, sticky poison) / out-of-order (`OutOfOrder`, sticky poison) → evaluate (runtime fault sticky-poisons).
