<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.Filter — Agent Guide

Concise reference for calling `NetworkInspector.Filter` directly from .NET code.

## Capabilities & Error Conventions

- **Compilation & validation:** `Filter.Compile(expression, stack, options)` and `Filter.TryCompile(...)` return `FilterResult<Filter>` or `bool` + `FilterError` without throwing for syntax, limit, or binding failures. Empty/whitespace expressions within `filter.maxExpressionLength` return the thread-safe `Filter.AlwaysMatch` singleton without a stack.
- **Limits:** Call `FilterLimits.Register(settings)` before building a `Stack` to expose `filter.maxExpressionLength`, `filter.nesting`, `filter.terms`, and `filter.regexTimeout`.
- **Two evaluators:** Field-tree `Filter` (supports `$Name[i?] { ... }` scopes, presence-index pruning via `TryBuildCandidates` / `TryIsPresenceCandidate`, verdict caching, and `TryDerive` across stacks) and tree-free `FilterObserver` (compiled via `Filter.Compile(expr, stack, FilterObserverOptions.Default)` for `FieldTreeMode.Skip` streaming parses).

## Worked API Calls

1. **Compile, prune, and evaluate a field-tree filter:** Build a `Stack`, call `Filter.TryCompile("udp.port == 53", stack, out Filter? filter, out FilterError? error)`, check `filter.TryIsPresenceCandidate(index, (uint)packetId, out bool candidate)`, and evaluate `filter.TryIsMatch(packet, index, out bool matched, out FilterError? evalError)`.
2. **Drive a skip-parse filter observer:** Compile `Filter.TryCompile("ip.ttl == 64 && udp.dstport == 53", stack, FilterObserverOptions.Default, out FilterObserver? observer, out _)`, attach `observer.ParseDemand` to a `ParsePlan`, parse with `FieldTreeMode.Skip`, and call `observer.TryReadMatch(out bool matched, out FilterError? error)`.
3. **Query editor completions:** Call `Filter.GetCompletions("udp.sr", 6, stack)` to obtain `ReplaceStart`, `ReplaceLength`, `Prefix`, and sorted `Items` (with `FilterCompletionKind` and `FieldType`).
