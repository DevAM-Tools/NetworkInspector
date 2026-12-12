<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Filter

**Purpose:** Compile display-filter expressions once against a protocol stack and evaluate them with high throughput over parsed packets, presence indices, and tree-free skip-parse streams, while giving editors exact syntax diagnostics, name spans, and caret completions.
**Consumers:** Library developer (compiles filters, evaluates packets, prunes via presence index, runs skip-parse observers, queries editor completions) · Operator (configures filter trust-boundary limits via settings or CLI) · Data reader (relies on deterministic packet-matching verdicts across tree, indexed, and observer modes).
**Not for:** Packet capture, protocol dissection, packet mutation, capture export, multi-packet stream reassembly, persisted filter bytecode formats, or direct UI rendering.

### Packaging, error model, and limits

- **REQ-FILTER-STANDALONE** — The filter library (`NetworkInspector.Filter`) shall depend only on `NetworkInspector.Core` (and transitively `Values`, `Limits`, `Settings`) with no dependency on protocol packs, capture sources, exporters, sessions, or UI assemblies.
  - **Done when:** A test inspects `NetworkInspector.Filter`'s referenced assemblies and confirms no protocol-pack, source, exporter, session, or UI reference, and compiles and evaluates both a `Filter` and a `FilterObserver` against a minimal synthetic in-memory protocol.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Filter.csproj`](../../NetworkInspector.Filter/NetworkInspector.Filter.csproj)

- **REQ-FILTER-ERRORS** — Every fallible filter compilation, validation, completion, and evaluation call shall report failures as immutable, thread-safe `FilterError` values carrying one closed `FilterErrorKind` ([reference § Error kinds](../../docs/reference/filter.md#error-kinds)), a human-readable invariant message, optional UTF-16 `Position` and `Length`, optional closest-name `Suggestion` on `UnknownField`, and canonical formatting `[<Kind>] at <Position> (length <Length>): <Message>` (or `[<Kind>]: <Message>` when unpositioned) without failing silently.
  - **Done when:** Compiling `udp.srcprot == 53` returns an immutable `UnknownField` error with `Position == 0`, `Length == 11`, `Suggestion == "udp.srcport"`, and canonical `ToString()`, and every `FilterErrorKind` formats consistently across concurrent reader threads.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterError.cs`](../../NetworkInspector.Filter/Errors/FilterError.cs) `FilterError`, [`FilterErrorKind.cs`](../../NetworkInspector.Filter/Errors/FilterErrorKind.cs) `FilterErrorKind`

- **REQ-FILTER-ERROR-QUOTE** — Whenever a filter error quotes untrusted expression text, unknown names, or literal tokens, it shall bound the quoted excerpt to at most `32` Unicode scalar values (`Rune`s, appending `…` when longer and never splitting UTF-16 surrogate pairs), replace all Unicode control characters (`Cc`), line/paragraph separators (`U+2028`, `U+2029`), bidirectional formatting controls (`U+202A`–`U+202E`, `U+2066`–`U+2069`), and unpaired surrogates with `U+FFFD`, and never include raw packet payload bytes in `RuntimeError`.
  - **Done when:** An expression containing a 50+ character unknown identifier with ANSI escape, newline, `U+2028`, and bidi override `U+202E` produces a sanitized 32-`Rune` quoted excerpt ending with `…` and `U+FFFD` replacements, and a deferred-string runtime fault carries zero raw packet payload bytes.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterError.cs`](../../NetworkInspector.Filter/Errors/FilterError.cs) `FilterError.Quote`

- **REQ-FILTER-LIMIT-CATALOG** — The filter library shall publish `FilterLimits.All` (`filter.maxExpressionLength`, `filter.nesting`, `filter.terms`, `filter.regexTimeout`) for idempotent registration on a `SettingsManager` via `FilterLimits.Register`, returning any load warnings from refused persisted values and falling back to catalog defaults when stackless or unregistered.
  - **Done when:** Registering `FilterLimits` twice on a `SettingsManager` with one invalid persisted value returns the warning once, adds no duplicate, passes `LimitCatalog.Check`, and falls back to catalog defaults when unregistered or stackless.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterLimits.cs`](../../NetworkInspector.Filter/FilterLimits.cs) `FilterLimits`

- **REQ-FILTER-LIMIT-EXPRESSION-LEN** — The filter library shall refuse any expression exceeding `filter.maxExpressionLength` (unit `Count` in UTF-16 code units, default `65,536`, range `1` to `2,147,483,647` or `off`, secure by default) in both compilers, `TryParse`, and `GetCompletions` before tokenization or callbacks, reporting `InvalidValue` with the standard hit sentence and a UTF-16 span never splitting a surrogate pair.
  - **Done when:** Setting `filter.maxExpressionLength` to `10` refuses a 15-unit expression across `Compile`, observer `Compile`, `TryParse`, and `GetCompletions` without invoking `OnFieldNameSpan`; a ceiling landing inside a surrogate pair steps back one code unit; exact length `10` and `off` are accepted; `0` is refused naming the range.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterLimits.cs`](../../NetworkInspector.Filter/FilterLimits.cs) `FilterLimits.CheckExpressionLength`

- **REQ-FILTER-LIMIT-NESTING** — The filter library shall refuse any expression whose nested parentheses, negations, scope bodies, or flank `when:` gates exceed `filter.nesting` (unit `Count`, default `64`, range `1` to `2,147,483,647` or `off`, secure by default), reporting a positioned `SyntaxError` with the standard hit sentence.
  - **Done when:** Nesting at the configured limit succeeds, nesting one above fails with positioned `SyntaxError` naming `filter.nesting`, `off` permits nesting above `64`, and out-of-range values are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterParser.cs`](../../NetworkInspector.Filter/Parser/FilterParser.cs) `FilterParser._TryEnter`

- **REQ-FILTER-LIMIT-TERMS** — The filter library shall refuse any expression whose predicate term count exceeds `filter.terms` (unit `Count`, default `1,024`, range `1` to `2,147,483,647` or `off`, secure by default), reporting a positioned `SyntaxError` on the first excess term with the standard hit sentence.
  - **Done when:** Term count at the limit succeeds, one above fails at the excess term naming `filter.terms`, `off` allows more than `1,024` terms, and out-of-range values are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterParser.cs`](../../NetworkInspector.Filter/Parser/FilterParser.cs) `FilterParser._TryCountTerm`

- **REQ-FILTER-LIMIT-REGEX-TIMEOUT** — The filter library shall compile `matches` patterns using linear-time `RegexOptions.NonBacktracking` whenever supported and bound backtracking fallback patterns by `filter.regexTimeout` (unit `Duration`, default `1,000` ms, range `1` ms to `2,147,483,646` ms or `off`, secure by default; overridable per compile via `FilterCompileOptions.RegexTimeout`), reporting match timeouts as `RuntimeError` with the standard hit sentence and refusing invalid compile-option timeouts before lexing (including before the blank-expression fast path on empty or whitespace-only strings).
  - **Done when:** A linear-time nested-quantifier pattern completes without stalling, a backtracking pattern exceeding a tight `filter.regexTimeout` fails with `RuntimeError` naming `filter.regexTimeout`, invalid `RegexTimeout` options fail with `InvalidValue` even on empty or whitespace-only expressions, and `off` lifts the timeout.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterLimits.cs`](../../NetworkInspector.Filter/FilterLimits.cs) `FilterLimits.RegexTimeout`, [`FilterBinder.cs`](../../NetworkInspector.Filter/Analysis/FilterBinder.cs) `FilterBinder.TryBuildRegex`

- **REQ-FILTER-COMPILE-OPTIONS** — Filter compilation, observer compilation, and stackless `TryParse` shall accept `FilterCompileOptions` controlling per-packet verdict caching (`EnableMatchCache`, default `true`, always enforced for stateful filters), `RegexTimeout`, and `OnFieldNameSpan` (reporting field paths, protocol names, scope anchors, and incomplete trailing names even when later stages fail, converting callback exceptions into `CallbackFailed`).
  - **Done when:** Parsing `tcp && $udp { udp.dstport == 53 }` reports exact spans and kinds, partial parses report prefix and trailing incomplete spans, and a throwing callback aborts compilation with `CallbackFailed`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterCompileOptions.cs`](../../NetworkInspector.Filter/FilterCompileOptions.cs) `FilterCompileOptions`, [`FilterParser.cs`](../../NetworkInspector.Filter/Parser/FilterParser.cs) `FilterParser._ReportSpan`

### Syntax, lexing, literals, scopes, and flanks

- **REQ-FILTER-LEXER-TOKENS** — The filter lexer shall tokenize expressions in one linear pass using the fixed disambiguation order ([reference § Lexical grammar](../../docs/reference/filter.md#lexical-grammar)): colon hex pairs (including `0b:`/`0B:`), radix integers, IPv6, plain 4-octet IPv4 (rejecting `_` in the first segment and consuming 5+ octet runs like `1.2.3.4.5` as malformed IPv4 `InvalidValue`), signed/unsigned integers and floats (`-10.5`, `-1_000.5` without allowing `-` on radix integers or durations), durations, and dotted identifiers/keywords; suppressing hex/IPv6 inside `[...]`, unescaping strings, reporting full-`Rune` spans for unknown non-BMP characters, and offering lenient tokenization for completions.
  - **Done when:** Expressions covering `0b:` MAC/hex/IPv6, `[10:12]` slices, `-10.5`, `-1_000.5`, `1.2.3.4.5`, `1_92.168.1.1`, emoji unknown characters, lone `=`, and unterminated strings produce exact tokens or positioned errors.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterLexer.cs`](../../NetworkInspector.Filter/Lexer/FilterLexer.cs) `FilterLexer`

- **REQ-FILTER-LITERALS** — The literal parser shall convert literal tokens into `FieldValueData` (`U64` non-negative/radix integers, `I64` negative integers, finite `F64` signed/unsigned floats stripping `_` separators, strings, booleans, MAC/IPv4/IPv6 addresses, and hex byte arrays) and parse `flank` `within:` windows using exact 64-bit integer/decimal arithmetic without 53-bit `double` loss, refusing overflow, fractional packets, negative durations, and unknown units with positioned `InvalidValue`.
  - **Done when:** `1_000.5`, `0.125_5`, `-10.5`, `-1_000.5`, `0xFFFF_FFFF_FFFF_FFFF`, `9007199254740993ns`, and `1.5s` parse accurately, while integer/window overflows and `1.5packets` fail with positioned `InvalidValue`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`LiteralParser.cs`](../../NetworkInspector.Filter/Parser/LiteralParser.cs) `LiteralParser`

- **REQ-FILTER-GRAMMAR** — The filter parser shall recognize the full grammar with precedence `or`/`||`/`|` < `and`/`&&`/`&` < `!`/`not` < primary, including comparisons, `in { ... }`, `in low..high`, `contains`, `matches`, half-open slices `name[start:end]` (`0 <= start < end`), and case-insensitive `len(name)`, while refusing bare slices/`len(...)`, empty sets, reversed/empty slices, trailing tokens, and removed v1 keywords (`let`/`where`/`step`; `seq`/`stream`/`window`/`nav` before `(`) with `UnsupportedFeature`.
  - **Done when:** Precedence, sets, ranges, slices, `len(...)`, `contains`, and `matches` parse accurately while empty sets, invalid slices, bare `len(...)`, and removed v1 constructs fail with exact error kinds.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterParser.cs`](../../NetworkInspector.Filter/Parser/FilterParser.cs) `FilterParser`

- **REQ-FILTER-SCOPE-SYNTAX** — The filter parser shall recognize subtree scopes `$Name { expr }` and `$Name[i] { expr }` (`i >= 0`), counting each scope body toward `filter.nesting`, reporting the anchor as `ScopeAnchor`, and flagging the program as requiring a field tree.
  - **Done when:** `$udp { udp.dstport == 53 }` and `$udp[0] { tcp }` parse with `FilterFeature.Scope`, while `$udp[-1] { tcp }` and `$ { tcp }` fail with positioned errors.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterParser.cs`](../../NetworkInspector.Filter/Parser/FilterParser.cs) `FilterParser._ParseScope`

- **REQ-FILTER-FLANK-SYNTAX** — The filter parser shall recognize `flank(field, args...)` with named arguments in any order (`from:`, `to:`, `by:`, `changed`, mandatory `within:`, stateless `when:` counted as one nesting level), refusing missing `within:`, `changed` combined with `from:`/`to:`/`by:`, `by:` + `to:` without `from:`, nested `flank(...)` inside `when:`, non-integer `by:`, and unknown arguments with positioned `SyntaxError` or `InvalidValue`.
  - **Done when:** Armed and pairwise `flank(...)` forms parse accurately while missing `within:`, conflicting args, non-integer `by:`, and nested `flank(...)` inside `when:` fail with positioned errors.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterParser.cs`](../../NetworkInspector.Filter/Parser/FilterParser.cs) `FilterParser._ParseFlank`

### Binding, pruning, evaluation, scopes, flanks, caching, and observer

- **REQ-FILTER-BINDING** — Filter compilation shall resolve names ordinally in priority order protocol → canonical field → field alias group, refusing protocols as value operands and non-integer `flank` `by:` targets with `TypeMismatch` and reporting unknown names as `UnknownField` on the bare name span with a closest-name suggestion when available.
  - **Done when:** `udp == 53` and `flank(dns.qry.name, by: 1, within: 1s)` return `TypeMismatch`, and `len(udp.srcprot) > 0` returns `UnknownField` positioned on `udp.srcprot` with suggestion `udp.srcport`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`SymbolResolver.cs`](../../NetworkInspector.Filter/Analysis/SymbolResolver.cs) `SymbolResolver`

- **REQ-FILTER-PRUNING** — Presence-index pruning (`TryBuildCandidates` and zero-allocation live `TryIsPresenceCandidate`) shall derive a sound superset of matching packets without excluding any matching packet, refusing pruning on negations, constants, `"root"`, stateful filters, foreign-stack indices, or unresolvable disjuncts/aliases.
  - **Done when:** `tcp && !udp`, `udp.dstport != 53`, alias `udp.port == 53`, and `$udp { udp.dstport == 53 }` prune soundly in both bulk and live per-packet modes while `tcp || !udp`, `flank(...)`, and foreign-stack indices refuse pruning.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`DependencyAnalyzer.cs`](../../NetworkInspector.Filter/Analysis/DependencyAnalyzer.cs) `DependencyAnalyzer`, [`CandidateBitmapBuilder.cs`](../../NetworkInspector.Filter/Analysis/CandidateBitmapBuilder.cs) `CandidateBitmapBuilder`, [`PrunePlan.cs`](../../NetworkInspector.Filter/Analysis/PrunePlan.cs) `PrunePlan`

- **REQ-FILTER-COMPARE** — Filter comparisons (`==`, `!=`, `<`, `<=`, `>`, `>=`, `in { ... }`, `in low..high`, and `flank` endpoints) shall match `FieldValueData.CompareTo` (including `NaN` and incomparable order-family rank), coerce booleans to `0`/`1` against numbers, and dual-bind 6-pair colon literals (`MacAddress` / `Bytes(6)`) and 8-pair colon literals (`Bytes(8)` / `Eui64` / `IPv6Address`).
  - **Done when:** Boolean-numeric coercion, mixed-number comparisons, `NaN`/incomparable ordering, 6-pair MAC/Bytes, and 8-pair Bytes/`Eui64`/`IPv6Address` comparisons all evaluate consistently in both `Filter` and `FilterObserver`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterCompare.cs`](../../NetworkInspector.Filter/Eval/FilterCompare.cs) `FilterCompare`, [`ValuePredicates.cs`](../../NetworkInspector.Filter/Eval/ValuePredicates.cs) `BoundLiteral`

- **REQ-FILTER-ACCESSORS** — Filter operand accessors shall slice byte arrays zero-copy and fixed-width types in big-endian wire order, compute `len(...)` as UTF-8 bytes for strings / byte count for bytes / wire width for fixed-width types, propagate deferred-string formatter faults as `RuntimeError` on direct reads and `len(...)`, and treat out-of-bounds slices or non-sliceable types as non-matches without realizing deferred strings.
  - **Done when:** Byte slices and `len(...)` across `Bytes`, `String`, and fixed-width types match exact big-endian bytes and lengths, out-of-bounds slices return `false`, and faulting deferred strings surface `RuntimeError` on read/`len` without firing on slices.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ValueAccessor.cs`](../../NetworkInspector.Filter/Eval/ValueAccessor.cs) `ValueAccessor`

- **REQ-FILTER-EVAL-TREE** — Field-tree evaluation shall short-circuit boolean connectives left-to-right, stop immediately on the first runtime error, apply existential matching across repeated fields and aliases, use same-stack index shortcuts for whole-packet protocol presence, materialize lazy subtrees on demand, unbind packet references on exit, and allocate zero heap memory in steady state.
  - **Done when:** Short-circuiting skips faulting right-hand branches, alias and containerless protocol presence match accurately, unrelated lazy containers stay unpopulated, and steady-state evaluation allocates zero bytes.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`EvalTreeCodegen.cs`](../../NetworkInspector.Filter/Jit/EvalTreeCodegen.cs) `EvalTreeCodegen`, [`FilterEvalContext.cs`](../../NetworkInspector.Filter/Eval/FilterEvalContext.cs) `FilterEvalContext`

- **REQ-FILTER-SCOPE-EVAL** — Subtree scopes (`$Name { Body }` and `$Name[i] { Body }`) shall locate anchors in breadth-first order (materializing lazy containers as needed), narrow the evaluation domain to each anchor subtree (disabling whole-packet index shortcuts), stop immediately on occurrence `i` or runtime error, and restore the outer domain on every exit.
  - **Done when:** Indexed (`$udp[0]`, `$udp[1]`), existential (`$udp`), nested scopes, lazy anchors, and runtime-fault domain recovery all evaluate accurately.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`ScopeRuntime.cs`](../../NetworkInspector.Filter/Scope/ScopeRuntime.cs) `ScopeRuntime`, [`FilterRuntime.cs`](../../NetworkInspector.Filter/Eval/FilterRuntime.cs) `FilterRuntime.Scope`

- **REQ-FILTER-FLANK-EVAL** — Stateful `flank` evaluation shall maintain O(1) bounded state (previous sample + armed start + next candidate), evaluate `when:` first (propagating faults without altering slots), capture the first tracked value, guard duplicate packet IDs, and enforce armed/pairwise transition, expiry, promotion, backwards-timestamp, and checked signed 64-bit delta overflow rules.
  - **Done when:** Armed fire/promotion/expiry, pairwise transitions, `when:` gating, backwards timestamps, and 64-bit delta overflow all match exact transition semantics.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FlankRuntime.cs`](../../NetworkInspector.Filter/Stateful/FlankRuntime.cs) `FlankRuntime`

- **REQ-FILTER-MATCH-CACHE** — `Filter` shall lazily allocate a `MatchCache` (two Roaring bitmaps: evaluated and matched) only when `EnableMatchCache` is `true` (always on for stateful filters), publish `Matched` before `Evaluated` so concurrent readers never see a matching packet as evaluated-false, keep the first recorded verdict on duplicates, and clear all cached verdicts on `ResetState()`.
  - **Done when:** Stateful filters serve re-queried packets from cache without `OutOfOrder`, stateless filters with `EnableMatchCache == false` allocate no cache and report empty views, `Matched` is published before `Evaluated`, and `ResetState()` clears both bitmaps.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`MatchCache.cs`](../../NetworkInspector.Filter/Stateful/MatchCache.cs) `MatchCache`, [`Filter.cs`](../../NetworkInspector.Filter/Filter.cs) `Filter`

- **REQ-FILTER-OBSERVER** — `FilterObserver` shall compile observer-compatible expressions into flat field-indexed leaf/node tables without building a `Filter` or `MatchCache`, refuse scopes and containerless protocols with `NeedsFieldTree` and multiple flanks with `SyntaxError`, expose `Watch`, `ExtractionWatch` (`FieldWatch.ForExtraction`), and `ParseDemand`, commit unread flank frames on the next `BeginPacket` (never running a phantom commit before the first packet or after `ResetState()`), treat incomplete observations as `RuntimeError` without advancing flank state, and match field-tree verdicts on alias ordering and short-circuit faults.
  - **Done when:** Classic, alias-ordered, constant, and single-flank observers produce identical verdicts to `Filter`, refuse scopes/containerless/multi-flank expressions, and commit flank frames cleanly without phantom pre-packet commits.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterObserver.cs`](../../NetworkInspector.Filter/FilterObserver.cs) `FilterObserver`, [`FilterObserverCompiler.cs`](../../NetworkInspector.Filter/Observer/FilterObserverCompiler.cs) `FilterObserverCompiler`

- **REQ-FILTER-LIFECYCLE-GUARDS** — `Filter` shall return `AlwaysMatch` for empty/whitespace expressions without a stack, refuse non-empty stackless expressions with `StackRequired`, apply runtime guards in strict order (always-match → foreign stack → skip-tree → sticky poison → cache → stateful invalid `PacketId` / out-of-order → evaluate), preserve earlier cached verdicts on poison, restore cleanly on `ResetState()`, and re-bind cleanly to another stack via `TryDerive` without re-parsing or copying poison/cache state.
  - **Done when:** Empty/stackless compiles, foreign-stack and skip-tree non-poisoning guards, stateful invalid-ID and out-of-order poisoning, `ResetState()`, and `TryDerive` onto compatible and incompatible stacks all behave as specified.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Filter.cs`](../../NetworkInspector.Filter/Filter.cs) `Filter.TryIsMatch`, [`Filter.cs`](../../NetworkInspector.Filter/Filter.cs) `Filter.TryDerive`

- **REQ-FILTER-PRECHECK-BRIDGE** — Stateless compiled `Filter` instances shall support skip-parse pre-checking via `CreatePrecheckObserver()` (eligible for stateless, unscoped, observer-compatible filters including linear-time `RegexOptions.NonBacktracking` `matches`, returning `null` for always-match, stateful, scoped, backtracking `matches`, or containerless protocols) and external verdict caching via `TryGetCachedVerdict` and `RecordVerdict` (ignoring poisoned filters, invalid `PacketId` values, and duplicate overwrites, and throwing on stateful or always-match filters).
  - **Done when:** `CreatePrecheckObserver()` succeeds for stateless expressions including linear-time `matches`, returns `null` for backtracking `matches`/scoped/stateful/always-match, and `RecordVerdict` preserves poison, invalid-ID, and first-verdict invariants.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`Filter.cs`](../../NetworkInspector.Filter/Filter.cs) `Filter.CreatePrecheckObserver`, [`Filter.cs`](../../NetworkInspector.Filter/Filter.cs) `Filter.RecordVerdict`

- **REQ-FILTER-COMPLETIONS** — `FilterNameCatalog` and `Filter.GetCompletions` shall provide thread-safe, case-insensitive prefix completions and optimal-string-alignment closest-name suggestions, validating caret bounds and `filter.maxExpressionLength`, tracking grammar contexts (excluding nested `flank` inside `when:` gates), suppressing candidates inside strings or literal positions, and offering language words only when `stack` is `null`.
  - **Done when:** Completions return exact replacement ranges, prefixes, sorted candidates across every grammar context (including excluding `flank` inside `when:`), empty items in strings/value positions, and accurate closest-name suggestions.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`FilterNameCatalog.cs`](../../NetworkInspector.Filter/Completion/FilterNameCatalog.cs) `FilterNameCatalog`, [`FilterCompletionEngine.cs`](../../NetworkInspector.Filter/Completion/FilterCompletionEngine.cs) `FilterCompletionEngine`

- **REQ-FILTER-AGENT-GUIDE** — The filter library shall ship a concise agent guide ([`docs/agents/filter.md`](../../docs/agents/filter.md), fitting within one screen) documenting capabilities, error conventions, and three worked C# API calls (field-tree filter + pruning, skip-parse observer, and editor completions) verified by automated tests.
  - **Done when:** A developer reads `docs/agents/filter.md` and runs the automated test executing all three worked C# calls observing exact expected outputs.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`filter.md`](../../docs/agents/filter.md) `Worked API Calls`
