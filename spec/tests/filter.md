<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Filter

Cards proving [`spec/requirements/filter.md`](../requirements/filter.md). Every card is Contained and isolated for parallel execution.

### TEST-FILTER-STANDALONE

- **Proves:** REQ-FILTER-STANDALONE
- **Class:** absence
- **Layer:** unit
- **Content:** Inspects `NetworkInspector.Filter`'s referenced assemblies confirming only the runtime, `InvariantStringHelper`, `NetworkInspector.Core`, `NetworkInspector.Limits`, `NetworkInspector.Settings`, and `NetworkInspector.Values` (zero protocol-pack, source, exporter, session, or UI references), and compiles/evaluates a `Filter` and `FilterObserver` against a synthetic in-memory protocol. Catches accidental upstream or UI dependencies.
- **State:** active · **Status:** ✅

### TEST-FILTER-ERRORS-CATALOG

- **Proves:** REQ-FILTER-ERRORS
- **Class:** happy
- **Layer:** unit
- **Content:** Constructs and formats every `FilterErrorKind` (positioned and unpositioned, plus `UnknownField` with and without `Suggestion`) and shares one error instance across concurrent reader threads. Verifies exact `[<Kind>] at <Position> (length <Length>): <Message>` and `[<Kind>]: <Message>` outputs. Catches missing error kinds or broken formatting.
- **State:** active · **Status:** ✅

### TEST-FILTER-ERROR-QUOTE

- **Proves:** REQ-FILTER-ERROR-QUOTE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Feeds an oversized unknown identifier containing ANSI escape, `\n`, `U+2028`, and bidi override `U+202E` into `FilterError.UnknownField` and verifies the quoted excerpt is bounded to 32 `Rune`s plus `…` with forbidden controls replaced by `U+FFFD`, and verifies deferred-string `RuntimeError` contains zero raw payload bytes. Catches log/terminal injection and unbounded error amplification.
- **State:** active · **Status:** ✅

### TEST-FILTER-LIMIT-CATALOG

- **Proves:** REQ-FILTER-LIMIT-CATALOG
- **Class:** happy
- **Layer:** unit
- **Content:** Verifies `FilterLimits.All` passes `LimitCatalog.Check` with all four declarations (`filter.maxExpressionLength`, `filter.nesting`, `filter.terms`, `filter.regexTimeout`), idempotent `FilterLimits.Register` returns load warnings on invalid persisted values once, and stackless calls fall back to defaults. Catches duplicate keys or non-idempotent registration.
- **State:** active · **Status:** ✅

### TEST-FILTER-LIMIT-EXPRESSION-LEN

- **Proves:** REQ-FILTER-LIMIT-EXPRESSION-LEN
- **Class:** boundary
- **Layer:** unit
- **Content:** Verifies default `65,536`, exact limit accepted, one above refused with `InvalidValue` naming `filter.maxExpressionLength` across `Compile`, observer `Compile`, `TryParse`, and `GetCompletions` without invoking `OnFieldNameSpan`, surrogate-pair boundary step-back, `off` lifting the cap, and `0` refused naming range. Catches off-by-one length checks or split UTF-16 surrogates.
- **State:** active · **Status:** ✅

### TEST-FILTER-LIMIT-NESTING

- **Proves:** REQ-FILTER-LIMIT-NESTING
- **Class:** boundary
- **Layer:** unit
- **Content:** Verifies default `64`, exact limit accepted across `(`, `!`, `not`, scope, and `when:` gate, one above refused with positioned `SyntaxError` naming `filter.nesting`, `off` accepting > `64`, and `0` refused naming range. Catches unbounded recursion or missing `when:` depth accounting.
- **State:** active · **Status:** ✅

### TEST-FILTER-LIMIT-TERMS

- **Proves:** REQ-FILTER-LIMIT-TERMS
- **Class:** boundary
- **Layer:** unit
- **Content:** Verifies default `1,024`, exact limit accepted, one above refused at the excess term with positioned `SyntaxError` naming `filter.terms`, `off` accepting > `1,024` terms, and `0` refused naming range. Catches off-by-one term counting.
- **State:** active · **Status:** ✅

### TEST-FILTER-LIMIT-REGEX-TIMEOUT

- **Proves:** REQ-FILTER-LIMIT-REGEX-TIMEOUT
- **Class:** boundary
- **Layer:** unit
- **Content:** Verifies default `1,000` ms, linear-time `RegexOptions.NonBacktracking` completing on nested quantifiers without timeout, backtracking pattern timing out under a tight limit with `RuntimeError` naming `filter.regexTimeout`, invalid `FilterCompileOptions.RegexTimeout` refused before lexing including on blank/whitespace-only expressions, `off` lifting the timeout, and `0 ms` refused naming range. Catches ReDoS hangs, blank-expression option bypasses, or bad timeout option handling.
- **State:** active · **Status:** ✅

### TEST-FILTER-COMPILE-OPTIONS

- **Proves:** REQ-FILTER-COMPILE-OPTIONS
- **Class:** happy
- **Layer:** unit
- **Content:** Parses valid, partial, and lex-failing expressions with `OnFieldNameSpan` verifying exact spans and kinds (`ProtocolName`, `FieldPath`, `ScopeAnchor`, `Incomplete`), and verifies a throwing callback aborts with `CallbackFailed` taking precedence over syntax errors. Catches missing partial spans or escaped callback exceptions.
- **State:** active · **Status:** ✅

### TEST-FILTER-LEXER-TOKENS

- **Proves:** REQ-FILTER-LEXER-TOKENS
- **Class:** happy
- **Layer:** unit
- **Content:** Exercises `0b:` MAC/hex/IPv6 disambiguation, bracket slice mode `[10:12]`, signed floats `-10.5`/`-1_000.5`, rejection of `-1.5s`/`-0x10`, IPv4 `_` first-segment guard and 5-octet `1.2.3.4.5` `InvalidValue`, full-`Rune` emoji unknown-char spans, string escapes, lone `=`, and lenient tokenization. Catches lexer ambiguity and split surrogate error spans.
- **State:** active · **Status:** ✅

### TEST-FILTER-LITERALS

- **Proves:** REQ-FILTER-LITERALS
- **Class:** boundary
- **Layer:** unit
- **Content:** Exercises decimal/radix `U64`/`I64`, float `_` separators (`1_000.5`, `0.125_5`), negative floats, MAC/IPv4/IPv6/hex bytes, exact 64-bit nanosecond windows above `2^53` (`9007199254740993ns`), fractional `1.5s`, packet windows, and overflow/fractional-packet refusals (`InvalidValue`). Catches float separator bugs or 53-bit `double` window precision loss.
- **State:** active · **Status:** ✅

### TEST-FILTER-GRAMMAR

- **Proves:** REQ-FILTER-GRAMMAR
- **Class:** happy
- **Layer:** unit
- **Content:** Parses precedence (`||` < `&&` < `!`), sets, ranges, slices, `len(...)`, `contains`, and `matches`, and refuses empty sets, invalid slices, bare `len(...)`/slices, trailing tokens, and removed v1 keywords (`let`, `where`, `step`, `seq(...)`, `stream(...)`, `window(...)`, `nav(...)`) with `UnsupportedFeature`. Catches grammar precedence or v1 leak regressions.
- **State:** active · **Status:** ✅

### TEST-FILTER-SCOPE-SYNTAX

- **Proves:** REQ-FILTER-SCOPE-SYNTAX
- **Class:** happy
- **Layer:** unit
- **Content:** Parses `$udp { ... }`, `$udp[0] { ... }`, and nested scopes verifying `FilterFeature.Scope` and anchor spans, and refuses `$udp[-1] { ... }` and `$ { ... }`. Catches negative scope indices or missing scope flags.
- **State:** active · **Status:** ✅

### TEST-FILTER-FLANK-SYNTAX

- **Proves:** REQ-FILTER-FLANK-SYNTAX
- **Class:** error
- **Layer:** unit
- **Content:** Parses armed and pairwise `flank(...)` forms with reordered arguments and refuses missing `within:`, `changed` combined with `from:`/`to:`/`by:`, `by:` + `to:` without `from:`, non-integer `by:`, unknown args, and nested `flank(...)` inside `when:` with positioned errors. Catches invalid flank combinations or stateful `when:` gates.
- **State:** active · **Status:** ✅

### TEST-FILTER-BINDING

- **Proves:** REQ-FILTER-BINDING
- **Class:** error
- **Layer:** unit
- **Content:** Verifies ordinal priority protocol → field → alias, refuses protocol value operands and non-integer `by:` targets with `TypeMismatch`, and reports unknown names as `UnknownField` positioned on the bare name with closest-name suggestion. Catches wrong binding precedence or misaligned spans.
- **State:** active · **Status:** ✅

### TEST-FILTER-PRUNING

- **Proves:** REQ-FILTER-PRUNING
- **Class:** happy
- **Layer:** unit
- **Content:** Verifies sound bulk `TryBuildCandidates` and zero-allocation live `TryIsPresenceCandidate` across `&&`, `||`, `!=`, aliases, scopes, negations, constants, `"root"`, stateful filters, and foreign-stack indices. Catches false-negative pruning or stale index state.
- **State:** active · **Status:** ✅

### TEST-FILTER-COMPARE

- **Proves:** REQ-FILTER-COMPARE
- **Class:** happy
- **Layer:** unit
- **Content:** Verifies `Bool` vs numeric coercion, mixed numeric equality/ordering, `NaN` and incomparable ordering matching `FieldValueData.CompareTo`, 6-pair MAC/Bytes dual-binding, and 8-pair `Bytes(8)`/`Eui64`/`IPv6Address` dual-binding. Catches coercion drift or missing `Eui64` colon-literal matching.
- **State:** active · **Status:** ✅

### TEST-FILTER-ACCESSORS

- **Proves:** REQ-FILTER-ACCESSORS
- **Class:** happy
- **Layer:** unit
- **Content:** Verifies zero-copy byte slicing and big-endian fixed-width slicing across all fixed-width field types, UTF-8 byte `len(...)` on strings and wire widths on fixed-width types, out-of-bounds slice non-match, and deferred-string fault propagation on read/`len` without triggering on slices. Catches endianness, UTF-16 length, or slice fault bugs.
- **State:** active · **Status:** ✅

### TEST-FILTER-EVAL-TREE

- **Proves:** REQ-FILTER-EVAL-TREE
- **Class:** happy
- **Layer:** unit
- **Content:** Verifies left-to-right short-circuiting over faulting branches, existential repeated-field and alias matching, containerless protocol presence, selective lazy materialization, and unbinding after evaluation. Catches broken short-circuiting or over-materialization.
- **State:** active · **Status:** ✅

### TEST-FILTER-SCOPE-EVAL

- **Proves:** REQ-FILTER-SCOPE-EVAL
- **Class:** happy
- **Layer:** unit
- **Content:** Verifies BFS anchor ordering on nested layers (`$udp[0]`, `$udp[1]`, `$udp`), lazy anchor expansion, whole-packet index isolation inside scopes, nested scopes, and outer domain restoration after runtime faults. Catches DFS drift or cross-layer field leakage.
- **State:** active · **Status:** ✅

### TEST-FILTER-FLANK-EVAL

- **Proves:** REQ-FILTER-FLANK-EVAL
- **Class:** boundary
- **Layer:** unit
- **Content:** Verifies armed fire/expiry/promotion/2-slot cap, pairwise arrival/departure/changed/delta, `when:` gating and fault propagation, backwards timestamps, duplicate packet-ID guard, and checked signed 64-bit delta overflow. Catches double-firing, clock-rollback corruption, or integer wrap-around.
- **State:** active · **Status:** ✅

### TEST-FILTER-MATCH-CACHE

- **Proves:** REQ-FILTER-MATCH-CACHE
- **Class:** boundary
- **Layer:** unit
- **Content:** Verifies stateful filter re-query served from cache without `OutOfOrder`, stateless filter with `EnableMatchCache == false` allocating no cache and returning empty views, `Matched` published before `Evaluated` with first-verdict-wins on duplicates, and `ResetState()` clearing both bitmaps. Catches cache allocation when disabled or torn publish order.
- **State:** active · **Status:** ✅

### TEST-FILTER-OBSERVER

- **Proves:** REQ-FILTER-OBSERVER
- **Class:** happy
- **Layer:** unit
- **Content:** Verifies skip-parse `FilterObserver` compilation, `NeedsFieldTree` on scopes/containerless protocols, `SyntaxError` on multiple flanks, alias registration-order parity, `ExtractionWatch`/`ParseDemand`, incomplete observation `RuntimeError`, unread flank commit on next `BeginPacket` with zero phantom commit before first packet or after `ResetState()`, and verdict equivalence with `Filter`. Catches phantom pre-packet commits or observer/tree divergence.
- **State:** active · **Status:** ✅

### TEST-FILTER-LIFECYCLE-GUARDS

- **Proves:** REQ-FILTER-LIFECYCLE-GUARDS
- **Class:** error
- **Layer:** unit
- **Content:** Verifies `AlwaysMatch` stackless empty compile, `StackRequired` on non-empty stackless compile, non-poisoning foreign-stack and skip-tree guards, stateful invalid `PacketId` and out-of-order sticky poisoning preserving prior cache, `ResetState()`, and `TryDerive` onto compatible and incompatible stacks. Catches broken guard precedence or leaked poison on derive.
- **State:** active · **Status:** ✅

### TEST-FILTER-PRECHECK-BRIDGE

- **Proves:** REQ-FILTER-PRECHECK-BRIDGE
- **Class:** boundary
- **Layer:** unit
- **Content:** Verifies `CreatePrecheckObserver()` returns an observer for stateless unscoped expressions including linear-time `matches` and `null` for backtracking `matches`, stateful, scoped, and always-match filters; verifies `RecordVerdict` serves `TryGetCachedVerdict`, ignores poisoned filters, invalid `PacketId`, and duplicate overwrites, and throws on stateful/always-match filters. Catches poisoned cache mutation or blocking linear-time regex pre-checks.
- **State:** active · **Status:** ✅

### TEST-FILTER-COMPLETIONS

- **Proves:** REQ-FILTER-COMPLETIONS
- **Class:** happy
- **Layer:** unit
- **Content:** Verifies `Filter.GetCompletions` and `FilterNameCatalog` across all grammar contexts (including excluding `flank` inside `when:` gates), replacement ranges, prefixes, string/value suppression, stackless mode, caret/length guards, and closest-name OSA suggestions. Catches missing context rules or broken suggestions.
- **State:** active · **Status:** ✅

### TEST-FILTER-AGENT-CALLS

- **Proves:** REQ-FILTER-AGENT-GUIDE
- **Class:** happy
- **Layer:** integration
- **Content:** Executes all three worked C# API calls documented in `docs/agents/filter.md` (field-tree filter with presence pruning, skip-parse `FilterObserver` via `ParseDemand`, and `Filter.GetCompletions`) and asserts their documented outcomes. Catches stale or broken agent guide examples.
- **State:** active · **Status:** ✅
