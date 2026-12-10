<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Limit

**Purpose:** Turn every bound at a trust boundary into one declaration that explains itself, that a user can change within a
hard range or switch off, that enforcing code reads at no cost, and that reports a hit in one sentence that says how to
change it.
**Consumers:** library developers who declare and enforce limits; store developers (a settings library) who keep and change
the values; contract authors of units; operators and end users who write limit values and read refusals and hit sentences.
**Not for:** storing values in files, deciding who may change a limit, choosing defaults, reading the machine's memory or
processors.

Exact grammar, rules, units, and texts: [limit reference](../../docs/reference/limit-values.md). Architecture:
[limits](../../docs/architecture.md#limits). Every limit of another area cites this area for the mechanism.

### Limit

- **REQ-LIMIT-STANDALONE** — The system shall offer the limits as a library that depends on no other library of the product
    and on no package outside the language's standard library.
  - **Done when:** A developer adds only the limits library to a new program, declares and parses a limit, and the build
    resolves no other library of the product and no third-party package.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/NetworkInspector.Limits.csproj`](../../NetworkInspector.Limits/NetworkInspector.Limits.csproj)

- **REQ-LIMIT-DECLARE** — The system shall let a developer declare a limit once with its key, unit, default, hard minimum
    and maximum, whether it may be switched off, whether it is read-only, and seven texts (with the
    [declaration defaults](../../docs/reference/limit-values.md#declaration-defaults) when off allowed or read-only is
    omitted), and shall keep the declaration immutable, safe to read and call from any number of threads at once, and readable
    in every part including the group and local name of the key.
  - **Done when:** A developer declares `archive.maxEntrySize` in bytes with default 128 MiB, range 1 KiB to 1 TiB, and the
    seven texts of the [reference](../../docs/reference/limit-values.md#example-declaration) without passing off allowed or
    read-only, reads back the group `archive`, the local name `maxEntrySize`, the default `128 MiB`, the range, off allowed,
    not read-only, and each text, and parses and formats through the shared declaration from eight threads at once.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition`, [`NetworkInspector.Limits/LimitTexts.cs`](../../NetworkInspector.Limits/LimitTexts.cs) `LimitTexts`

- **REQ-LIMIT-KEY** — The system shall accept a limit key only in the [key grammar](../../docs/reference/limit-values.md#key-grammar):
    a lower-case group of dot-separated segments and a local name that starts with a lower-case letter, with no unit word of
    its unit at the end unless declared as a legacy key (REQ-LIMIT-KEY-LEGACY).
  - **Done when:** A developer declares `capture.maxFrames` and `net.tls.maxRecordSize` successfully; `MaxFrames`,
    `capture.MaxFrames`, `Capture.maxFrames`, `capture.`, `.maxFrames`, and `archive.maxEntryBytes` in bytes are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition`

- **REQ-LIMIT-KEY-LEGACY** — The system shall offer an explicit legacy-key declaration for an already published key that ends
    with a unit word of its unit, skipping only the unit-suffix check, fixing off allowed and not read-only, and enforcing
    every other rule of REQ-LIMIT-KEY, REQ-LIMIT-RANGE, and REQ-LIMIT-TEXTS.
  - **Done when:** A developer declares `someip.tp_max_buffered_bytes` in bytes through the legacy-key form and reads back the
    key `someip.tp_max_buffered_bytes`, off allowed, and not read-only; declaring `SomeIp.tp_max_buffered_bytes` or a default
    outside the range through the legacy-key form is refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition.FromLegacyKey`

- **REQ-LIMIT-RANGE** — The system shall require a hard range whose minimum is not negative, not above the maximum, and not
    below the smallest minimum of the unit, and a default inside the range.
  - **Done when:** A developer declares a duration limit with minimum 0 ms and a byte limit with default 2 TiB and range up
    to 1 TiB; both declarations are refused, and the same limits with minimum 1 ms and default 1 TiB are accepted.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition`

- **REQ-LIMIT-TEXTS** — The system shall require seven texts per limit by the [text rules](../../docs/reference/limit-values.md#text-rules):
    a title of at most 60 Unicode scalar values without a final period, six sentences that end with a period, and no text that
    is empty or holds a control character or line/paragraph separator (`U+2028`, `U+2029`).
  - **Done when:** A developer declares a limit whose title is 61 characters, one whose reason has no final period, one
    whose description holds a line break, and one whose benefit holds `U+2028`; each is refused, and the declaration
    with valid texts is accepted.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition`, [`NetworkInspector.Limits/LimitTexts.cs`](../../NetworkInspector.Limits/LimitTexts.cs) `LimitTexts`

- **REQ-LIMIT-DECLARE-REFUSE** — The system shall refuse a declaration that breaks a rule of REQ-LIMIT-KEY, REQ-LIMIT-RANGE,
    or REQ-LIMIT-TEXTS when it is created, with a message that names the key and the field, so that no inconsistent limit
    exists.
  - **Done when:** A developer declares `archive.maxEntrySize` with a default outside its range and reads a refusal that
    names `archive.maxEntrySize` and the default; no declaration object exists afterwards.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition`

- **REQ-LIMIT-VALUE-OFF** — The system shall represent a limit value as a whole number of base units from 0 up, or as off
    (with no base-unit number of its own), where 0 refuses every positive input and never means off, an unset value is 0, off
    lets every input pass, two values are equal with equal hash when both are off or both hold the same count, and formatting a
    value without a unit writes `off` or the base-unit integer.
  - **Done when:** A developer compares an input of 1 byte against the values 0, an unset value, and off, and sees refused,
    refused, and passed; 0 equals the unset value and differs from off; formatting 1,024 and off without a unit writes `1024`
    and `off`; creating the value −1 is refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitValue.cs`](../../NetworkInspector.Limits/LimitValue.cs) `LimitValue`

- **REQ-LIMIT-VALIDATE** — The system shall check a value against the hard range and the off rule of its limit and report
    a refusal as `{key}: allowed {range}`, or `{key}: off is not accepted; allowed {range}` for off of a limit that cannot be
    switched off.
  - **Done when:** A developer checks 512 B against `archive.maxEntrySize` (range 1 KiB to 1 TiB) and reads
    `archive.maxEntrySize: allowed 1 KiB – 1 TiB, or off`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition.TryValidate`, `LimitDefinition.ThrowIfInvalid`

- **REQ-LIMIT-STORE-FORMS** — The system shall offer the range check and the shape parsing of a value also without the key in
    front of the refusal and, for shape parsing, without the range check while still refusing empty text and `off` where off is
    not allowed, for a store that names the setting in its own words.
  - **Done when:** A store developer checks 512 B without the key and reads `allowed 1 KiB – 1 TiB, or off`, parses `2 TiB`
    without the range check and gets 2 TiB, and parses `off` without the range check for a limit that disallows off and reads
    `off is not accepted for this limit; write a whole number such as 10 kframes`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition.TryValidateRange`, `LimitDefinition.TryParseShape`

- **REQ-LIMIT-PARSE** — The system shall parse the text of a limit value: [whitespace](../../docs/reference/limit-values.md#value-grammar)
    around it ignored, `off` in any letter case (refused for a limit that cannot be switched off), otherwise a number in the
    grammar of its unit, then the range; a refusal names the key, what is wrong, and what to write instead.
  - **Done when:** A developer parses ` 256 MiB `, `OFF`, and `256MiB` for `archive.maxEntrySize` and gets 256 MiB, off,
    and 256 MiB; `256 MB` is refused with `archive.maxEntrySize: 'MB' is a decimal unit and is not accepted; use 256 MiB`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition.TryParse`, [`NetworkInspector.Limits/Utility/TableUnit.cs`](../../NetworkInspector.Limits/Utility/TableUnit.cs) `TableUnit.TryParse`

- **REQ-LIMIT-GRAMMAR** — The system shall accept a number of a limit value only as decimal digits without a leading zero
    (except 0 itself), with single `_` between digits, followed by optional space or tab and one word of its unit in any
    letter case; a unit with a required word refuses a bare number.
  - **Done when:** A developer parses `10_000`, `0`, `90 s`, and `90s` and gets 10,000, 0, 90 s, and 90 s; `010`, `1__000`,
    `_1`, `1_`, and the bare `90` for a duration are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/Utility/TableUnit.cs`](../../NetworkInspector.Limits/Utility/TableUnit.cs) `TableUnit.TryParse`

- **REQ-LIMIT-REFUSALS** — The system shall refuse a sign, a fraction, a decimal comma, an exponent, a hexadecimal form, an
    unknown word, a decimal spelling of a binary word, and text after the value, each with the
    [refusal text](../../docs/reference/limit-values.md#refusal-texts) that says what to write instead (using dedicated
    wordless phrasing for units without words), and suggest the exact whole number in a smaller word for a fraction where
    one exists.
  - **Done when:** A developer parses `1.5 GiB`, `-5`, `1e6`, `0x10`, `1,5`, `5 MiB extra`, `2 month`, and wordless
    count inputs `x5` and `1.5` for limits of the matching units and reads the exact texts of the refusal table, with
    `1.5 GiB` ending `use 1536 MiB`, count `x5` ending `expected a whole number; for example 10000`, and count `1.5`
    ending `whole number expected`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/Utility/TableUnit.cs`](../../NetworkInspector.Limits/Utility/TableUnit.cs) `TableUnit.TryParse`

- **REQ-LIMIT-OVERFLOW** — The system shall refuse a number or a product of number and word factor that does not fit a
    signed 64-bit count, with the text `too large; the largest value is {maximum}`, and never wrap.
  - **Done when:** A developer parses `9223372036854775808` and `9_000_000 TiB` for `archive.maxEntrySize` and reads
    `archive.maxEntrySize: too large; the largest value is 1 TiB` for both.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/Utility/TableUnit.cs`](../../NetworkInspector.Limits/Utility/TableUnit.cs) `TableUnit.TryParse`

- **REQ-LIMIT-QUOTE-SAFE** — The system shall quote the user's input in a refusal by the
    [quote rules](../../docs/reference/limit-values.md#refusal-texts) of the value parsers: at most 32 Unicode scalar values,
    never a split surrogate pair, each control character, line or paragraph separator, bidirectional formatting character, or
    unpaired surrogate replaced with U+FFFD, and a cut quote marked with an ellipsis.
  - **Done when:** A developer parses `5 ` followed by 100 letters `x` as a byte value and reads a refusal that quotes 32
    letters and `…`; unexpected text (after `5 B `) with an escape character or U+202E is quoted with `U+FFFD` in its place.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/Utility/TableUnit.cs`](../../NetworkInspector.Limits/Utility/TableUnit.cs) `TableUnit.TryParse`

- **REQ-LIMIT-PARSE-COST** — The system shall exhibit parsing of a limit value in one pass whose time grows linearly with the
    text, without a heap allocation when the text is accepted, and with bounded work for the suggestion of a refusal.
  - **Done when:** A developer parses texts of 1,000 and 1,000,000 digits; the second takes at most 1,200 times as long as the
    first; parsing 10,000 accepted values allocates nothing in the smallest of three rounds; a fraction of 10,000 digits is
    refused without a suggestion.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/Utility/TableUnit.cs`](../../NetworkInspector.Limits/Utility/TableUnit.cs) `TableUnit.TryParse`

- **REQ-LIMIT-FORMAT** — The system shall format a positive limit value in the largest word of its unit that represents it
    exactly, 0 in the base word (or as `0` when the unit has no words), off as `off`, and a range as `{minimum} – {maximum}`
    followed by `, or off` where off is allowed, and every formatted value shall parse back to itself.
  - **Done when:** A developer formats 134,217,728 B, 1,536 MiB in bytes, 90,000 ms, 0 B, and off and reads `128 MiB`,
    `1536 MiB`, `90 s`, `0 B`, and `off`, and the range of `archive.maxEntrySize` as `1 KiB – 1 TiB, or off`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition.Format`, `LimitDefinition.FormatRange`, [`NetworkInspector.Limits/Utility/TableUnit.cs`](../../NetworkInspector.Limits/Utility/TableUnit.cs) `TableUnit.Format`

- **REQ-LIMIT-UNITS-READY** — The system shall offer three ready units by the [unit table](../../docs/reference/limit-values.md#ready-units):
    counts without a word, bytes with binary words, and durations with a required word and a smallest minimum of 1 ms.
  - **Done when:** A developer parses `10000` as a count, `2 GiB` as bytes, and `2 w` as a duration and gets 10,000,
    2,147,483,648, and 1,209,600,000; `5 MB` as bytes and `2 month` as a duration are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/Utility/LimitUnits.cs`](../../NetworkInspector.Limits/Utility/LimitUnits.cs) `LimitUnits`

- **REQ-LIMIT-UNIT-COMPOSE** — The system shall let a developer compose an immutable, thread-safe unit from words by the
    [word rules](../../docs/reference/limit-values.md#word-rules): a base word with factor 1, further words with rising
    factors, the binary and the decimal prefix ladders, and a required word, a smallest minimum, and forbidden key suffixes
    (with the [declaration defaults](../../docs/reference/limit-values.md#declaration-defaults) when omitted), with an
    example free of control characters and surrounding whitespace that parses to at least the smallest minimum; it shall
    refuse a composition that breaks a rule when it is created.
  - **Done when:** A developer composes frames (`frames`, `kframes` 1,000, `Mframes` 1,000,000) and bit rates (decimal
    ladder of `bit/s`), formats 50,000,000 frames as `50 Mframes`, and parses `1500 Mbit/s`; a word `eframes`, a factor that
    does not rise, a word reserved for a decimal correction, an example that does not parse, and an example below the
    smallest minimum or containing surrounding whitespace or a control character are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/Utility/TableUnit.cs`](../../NetworkInspector.Limits/Utility/TableUnit.cs) `TableUnit`, [`NetworkInspector.Limits/Utility/UnitWordSet.cs`](../../NetworkInspector.Limits/Utility/UnitWordSet.cs) `UnitWordSet`, [`NetworkInspector.Limits/Utility/UnitWord.cs`](../../NetworkInspector.Limits/Utility/UnitWord.cs) `UnitWord`

- **REQ-LIMIT-UNIT-CONTRACT** — The system shall accept any immutable, thread-safe unit that a contract author implements with
    an example, a smallest minimum, forbidden key suffixes, parsing of trimmed text that is neither empty nor `off`, and
    formatting that parses back, shall handle empty text and `off` itself before it calls the unit, and shall refuse
    contract violations from a custom unit (negative smallest minimum, blank or control-character example, invalid key
    suffix, or negative parsed count) cleanly without unhandled runtime faults.
  - **Done when:** A contract author implements a percent unit outside the library, declares a limit with it, and parses
    `50 %` and `off` from four threads at once; the unit sees only `50 %`, never the empty text or `off`; a faulty custom
    unit returning a negative smallest minimum, blank example, invalid suffix, or negative parsed count is refused cleanly.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/ILimitUnit.cs`](../../NetworkInspector.Limits/ILimitUnit.cs) `ILimitUnit`, [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition`

- **REQ-LIMIT-LIVE-START** — The system shall start each live value of a limit at the default of its declaration.
  - **Done when:** A developer creates a live value for `archive.maxEntrySize` and reads 128 MiB.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitWriter.cs`](../../NetworkInspector.Limits/LimitWriter.cs) `LimitWriter`, [`NetworkInspector.Limits/Limit.cs`](../../NetworkInspector.Limits/Limit.cs) `Limit`

- **REQ-LIMIT-LIVE-READ** — The system shall exhibit a read of the live value that any number of threads may do at any time
    without a lock and without a heap allocation, that sees each change made by any thread on its next read, and that never
    sees a value that was not set or a mix of two values across 64-bit and 32-bit processes by the
    [live value forms](../../docs/reference/limit-values.md#live-value-forms).
  - **Done when:** Eight threads read the ceiling of one live value ten million times each while a ninth thread switches it
    between 1 KiB, 2⁴⁰ + 1 B, and off; every read is one of the three values, an allocation counter reads zero, and after
    the last switch every thread reads the last value.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/Limit.cs`](../../NetworkInspector.Limits/Limit.cs) `Limit.Ceiling`, `Limit.Value`, `Limit.IsOff`

- **REQ-LIMIT-LIVE-SPLIT** — The system shall let only the owner of a live value change it, so that a component that holds
    only the read side cannot change the limit or switch it off, shall give each owner its own live value, and shall keep
    every read side valid and returning the last published value after its owner is no longer referenced.
  - **Done when:** A developer hands the read side to a component, which finds no call that changes it; two owners created
    for one declaration hold two live values, a change through one leaves the other unchanged, and after releasing an owner
    its read side still returns the last published value.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitWriter.cs`](../../NetworkInspector.Limits/LimitWriter.cs) `LimitWriter`, [`NetworkInspector.Limits/Limit.cs`](../../NetworkInspector.Limits/Limit.cs) `Limit`

- **REQ-LIMIT-WRITE** — The system shall change a live value only to a value that its declaration accepts, accept only the
    default for a read-only limit, always accept the value that is already current, leave the value unchanged on a
    refusal, and keep the last of concurrent changes.
  - **Done when:** A developer sets 256 MiB, then 512 B, then off on `archive.maxEntrySize` and reads 256 MiB after the
    refusal of 512 B and off after the third; on a read-only limit setting its default is accepted and any other value is
    refused with `{key}: the limit is read-only`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitWriter.cs`](../../NetworkInspector.Limits/LimitWriter.cs) `LimitWriter.TrySet`

- **REQ-LIMIT-HIT** — The system shall build the one sentence of a hit as `{event}. Limit: {effective} (setting {key}).
    {change hint}`, drop leading whitespace and trailing whitespace and periods of the event, require a change hint from the
    application that ends with a period, and refuse an event without words or any control character or line/paragraph
    separator (`U+2028`, `U+2029`) in the event or change hint.
  - **Done when:** A developer reports `  Entry is 300 MiB.` with the effective value 256 MiB and the hint `Change it with app
    set archive.maxEntrySize <value>.` and reads `Entry is 300 MiB. Limit: 256 MiB (setting archive.maxEntrySize). Change it
    with app set archive.maxEntrySize <value>.`; a hint without a final period, the event `...`, and control characters in
    either text are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/Utility/LimitMessages.cs`](../../NetworkInspector.Limits/Utility/LimitMessages.cs) `LimitMessages.HitMessage`

- **REQ-LIMIT-CATALOG** — The system shall check a list of declarations for keys that appear more than once, comparing keys
    with case, and report one problem per duplicated key in the order of its second appearance.
  - **Done when:** A developer checks the keys `a.maxItems`, `b.y`, `a.maxItems`, `b.y`, `a.maxItems`, `a.maxitems` and
    reads two problems, `The key 'a.maxItems' appears 3 times; a key names one limit.` and `The key 'b.y' appears twice; a
    key names one limit.`; an empty list gives no problem.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitCatalog.cs`](../../NetworkInspector.Limits/LimitCatalog.cs) `LimitCatalog.Check`, [`NetworkInspector.Limits/LimitCatalogProblem.cs`](../../NetworkInspector.Limits/LimitCatalogProblem.cs) `LimitCatalogProblem`

- **REQ-LIMIT-NO-MACHINE** — The system shall not read the memory, the processors, or any other property of the machine for a
    limit: a default is the number the declaration states.
  - **Done when:** A static scan of the limits library source finds zero queries of memory, processors, or environment
    variables, and declaring the same limit always yields the exact declared default without reading host properties.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) `LimitDefinition`
