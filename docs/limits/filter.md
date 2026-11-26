<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Filter limits register

Filter text enters through library calls, the CLI, session exports and editor buffers. The CLI registers the filter catalog in each profile. Library hosts can register it with `FilterLimits.Register(settings)` before building their stack and report the returned load warnings. A stack without registered limits and a stackless call both use catalog defaults. All four settings have finite defaults, accept `off` and report the effective limit, key and change hint on a hit. [Catalog](../../NetworkInspector.Filter/FilterLimits.cs) · [Policy](../decisions/limits-policy.md)

| Setting | Class and default | Inclusive range | Enforcement |
| --- | --- | --- | --- |
| `filter.maxExpressionLength` | INPUT · 65,536 UTF-16 code units, approved editor and compiler budget | 1–2,147,483,647 or off | Both compilers, stackless parsing and completion check the full string before whitespace scanning, tokenization or callbacks. Limits work on an input string already held by the caller. |
| `filter.nesting` | INPUT · 64 nested constructs, existing parser default | 1–2,147,483,647 or off | Parsing counts parentheses, negations, scopes and flank gates to bound recursive work. Raising it also increases call-stack demand during evaluation. |
| `filter.terms` | INPUT · 1,024 terms, existing parser default | 1–2,147,483,647 or off | Parsing checks the number of predicates and bounds boolean tree growth. Source length also covers literals within a single term. |
| `filter.regexTimeout` | TIME · 1 second, existing backtracking default | 1–2,147,483,646 ms or off | Compiling a backtracking pattern fixes the timeout for an individual match. An explicit, trusted `FilterCompileOptions.RegexTimeout` overrides the profile for that compilation, including an infinite timeout. |

## Where construction parameters fit

The compiler resolves the profile settings and passes the effective nesting, term and regex values to the parser at construction. This keeps the grammar independent of the settings manager. New compilations see profile changes. Deriving a filter reuses its parsed program and its compiled regexes. A host accepting a filter across a new policy boundary should compile its source against the destination profile. [Compiler](../../NetworkInspector.Filter/Filter.cs) · [Parser](../../NetworkInspector.Filter/Parser/FilterParser.cs)

| Input or resource | Owner and decision |
| --- | --- |
| Per-compilation behavior | The trusted caller supplies the editor callback, regex override and `EnableMatchCache`. In a host that enforces a maximum regex duration, keep the override under host control. |
| Flank window, scope index, slice range | These operands define which packets match. The parser checks numeric representability. A long flank window still uses a fixed number of samples. [Flank tracker](../../NetworkInspector.Filter/Stateful/FlankRuntime.cs) |
| Packet history | RETENTION. The tree filter keeps verdict bitmaps by packet ID. Forward-only callers can disable the stateless cache. Stateful re-query requires history until reset or disposal. There is no separately configured retention ceiling. Any future ceiling needs an explicit result when an old verdict is requested. [Match cache](../../NetworkInspector.Filter/Stateful/MatchCache.cs) |
| Packet traversal | RESOURCE. A scope can visit the entire packet domain. The evaluator clears packet references after evaluation and retains scratch-array capacity at the largest observed breadth. An indexed occurrence can stop the search early. There is no filter-specific work or scratch-memory ceiling per packet. [Evaluation context](../../NetworkInspector.Filter/Eval/FilterEvalContext.cs) |
| Registry and reader inputs | Trusted host registrations determine alias expansion, observer dispatch tables and completion catalog size. A bulk candidate bitmap materializes presence data from the supplied capture index. Use per-packet candidate queries for streaming. [Observer compiler](../../NetworkInspector.Filter/Observer/FilterObserverCompiler.cs) · [Filter API](../../NetworkInspector.Filter/IFilter.cs) |
| Representation and internal tuning | Packet-ID and nanosecond ranges follow the value types. The edit-distance thresholds govern suggestions. The stack-to-pool threshold changes temporary storage. These values require no profile setting. [Name catalog](../../NetworkInspector.Filter/Completion/FilterNameCatalog.cs) |
