<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Limit — test cards

Requirements: [limit](../requirements/limit.md). Exact rules: [limit reference](../../docs/reference/limit-values.md). Order:
the requirements; under one requirement happy, error, boundary, collection, absence, concurrency, trust-boundary. Scenario
cards close the file.

### TEST-LIMIT-STANDALONE

- **Proves:** REQ-LIMIT-STANDALONE
- **Class:** happy
- **Layer:** integration
- **Content:** The limits assembly references only the .NET runtime and zero other NetworkInspector or third-party assemblies, and exposes its internals only to its own test project. Catches a dependency on the settings or value library.
- **State:** active · **Status:** ✅

### TEST-LIMIT-DECLARE

- **Proves:** REQ-LIMIT-DECLARE
- **Class:** happy
- **Layer:** unit
- **Content:** `archive.maxEntrySize` is declared without passing `allowOff` or `readOnly`. Its key, group `archive`, local name `maxEntrySize`, unit, default 134,217,728, minimum 1,024, maximum 1,099,511,627,776, off allowed, not read-only, and the seven texts read back as declared. Catches a part lost or swapped at the declaration or a wrong default flag.
- **State:** active · **Status:** ✅

### TEST-LIMIT-DECLARE-THREADS

- **Proves:** REQ-LIMIT-DECLARE, REQ-LIMIT-UNIT-COMPOSE, REQ-LIMIT-UNIT-CONTRACT
- **Class:** concurrency
- **Layer:** unit
- **Content:** One bytes limit, one composed frames limit, and one limit with a contract author's percent unit are shared across eight threads; each thread parses and formats 1,000 values through all three declarations at once. Every call returns the exact value and formatted text (`256 MiB`, `20 kframes`, `50 %`) on every thread. Catches shared mutable state or a missing thread-safety bound on declarations or units.
- **State:** active · **Status:** ✅

### TEST-LIMIT-KEY

- **Proves:** REQ-LIMIT-KEY
- **Class:** happy
- **Layer:** unit
- **Content:** Byte limits with the keys `capture.maxFrames`, `net.tls.maxRecordSize`, `a1.max_items2`, `default.maxItems`, and `archive.maxEntrybytes` are declared. All are accepted; the group of the second is `net.tls` and of the fourth `default`. Catches a key rule that is stricter than the grammar, reserves a store group name in the limits library, or compares suffixes ignoring case.
- **State:** active · **Status:** ✅

### TEST-LIMIT-KEY-REFUSED

- **Proves:** REQ-LIMIT-KEY
- **Class:** error
- **Layer:** unit
- **Content:** The keys `MaxFrames`, `capture.MaxFrames`, `Capture.maxFrames`, `capture.`, `.maxFrames`, `cap..x.max`, `1cap.max`, `capture.max-frames`, a byte limit `archive.maxEntryBytes`, and a duration limit `net.wait_ms` are declared. Each is refused with the key grammar detail of the reference. Catches a key a settings file or a command line cannot address.
- **State:** active · **Status:** ✅

### TEST-LIMIT-KEY-UNIT-SCOPE

- **Proves:** REQ-LIMIT-KEY
- **Class:** boundary
- **Layer:** unit
- **Content:** A byte limit `x.waitMs`, a count limit `demo.maxItems`, and a duration limit `filter.maxTerms` are declared, and a duration limit `x.waitMs` is declared. The first three are accepted (`Ms` belongs to durations rather than bytes, and `maxTerms` ends with neither `Ms` nor `_ms`); the fourth is refused. Catches a suffix check that pools suffixes across units or matches `ms` inside an ordinary word.
- **State:** active · **Status:** ✅

### TEST-LIMIT-KEY-LEGACY

- **Proves:** REQ-LIMIT-KEY-LEGACY
- **Class:** happy
- **Layer:** unit
- **Content:** A byte limit with the key `someip.tp_max_buffered_bytes`, default 64 MiB, and range 1 MiB to 16 GiB is declared through `LimitDefinition.FromLegacyKey`. It is accepted with group `someip`, local name `tp_max_buffered_bytes`, off allowed, and not read-only. Catches a legacy-key declaration that still rejects the unit suffix or changes the flags.
- **State:** active · **Status:** ✅

### TEST-LIMIT-KEY-LEGACY-REFUSED

- **Proves:** REQ-LIMIT-KEY-LEGACY
- **Class:** error
- **Layer:** unit
- **Content:** Legacy-key byte declarations with the keys `SomeIp.tp_max_buffered_bytes` and `tp_max_buffered_bytes`, with a default outside the range, and with a title ending in a period are made. Each is refused with the detail of the reference. Catches a legacy-key form that bypasses group, shape, range, or text checks.
- **State:** active · **Status:** ✅

### TEST-LIMIT-RANGE

- **Proves:** REQ-LIMIT-RANGE
- **Class:** error
- **Layer:** unit
- **Content:** A byte limit with minimum −1, one with minimum 10 above maximum 5, a duration limit with minimum 0 ms, and a byte limit with default 2 TiB in 1 KiB – 1 TiB are declared. Each is refused with the detail of the [range rules](../../docs/reference/limit-values.md#range-rules). Catches a range that lets a zero wait or a negative bound through.
- **State:** active · **Status:** ✅

### TEST-LIMIT-RANGE-EDGES

- **Proves:** REQ-LIMIT-RANGE
- **Class:** boundary
- **Layer:** unit
- **Content:** Byte limits with the default equal to the minimum, equal to the maximum, and with minimum equal to maximum, and a duration limit with minimum 1 ms, are declared. All are accepted. Catches an off-by-one at the range edges.
- **State:** active · **Status:** ✅

### TEST-LIMIT-TEXTS

- **Proves:** REQ-LIMIT-TEXTS
- **Class:** error
- **Layer:** unit
- **Content:** Declarations with an empty title, a title of only spaces, a title ending with a period, each of the six sentence fields in turn without a final period, a description with a line break, an off effect with a tab, and a benefit with `U+2028` or `U+2029` are made. Each is refused with the detail and field name of the [text rules](../../docs/reference/limit-values.md#text-rules). Catches a text field whose check is skipped or a text that breaks a table or a one-line help.
- **State:** active · **Status:** ✅

### TEST-LIMIT-TEXTS-TITLE

- **Proves:** REQ-LIMIT-TEXTS
- **Class:** boundary
- **Layer:** unit
- **Content:** A title of 60 Unicode scalar values (including supplementary-plane characters) and one of 61 scalar values are declared. The first is accepted, the second refused. Catches an off-by-one or counting UTF-16 code units instead of scalar values in the title length.
- **State:** active · **Status:** ✅

### TEST-LIMIT-DECLARE-REFUSE

- **Proves:** REQ-LIMIT-DECLARE-REFUSE
- **Class:** error
- **Layer:** unit
- **Content:** `archive.maxEntrySize` with the default 2 TiB is declared. The refusal reads `Limit 'archive.maxEntrySize': the default is outside the range of the limit (defaultValue).` and no declaration object exists. Catches a declaration that is clamped or half built.
- **State:** active · **Status:** ✅

### TEST-LIMIT-VALUE-OFF

- **Proves:** REQ-LIMIT-VALUE-OFF
- **Class:** happy
- **Layer:** unit
- **Content:** The values 0, `default(LimitValue)`, 1 KiB, and `LimitValue.Off` are compared against the inputs 0 B, 1 B, and 1 KiB + 1 B through their ceilings, compared with each other for equality and hash, and formatted without a unit. 0 and `default(LimitValue)` are equal with equal hash, refuse 1 B, and format as `0`; 1 KiB equals 1 KiB, refuses 1 KiB + 1 B, and formats as `1024`; off equals off, differs from 0 and 1 KiB, has no base-unit count, formats as `off`, and its ceiling is `long.MaxValue` so all three inputs pass. Catches off written as 0 or unequal hashes on equal values.
- **State:** active · **Status:** ✅

### TEST-LIMIT-VALUE-EDGES

- **Proves:** REQ-LIMIT-VALUE-OFF
- **Class:** boundary
- **Layer:** unit
- **Content:** `default(LimitValue)`, `LimitValue.Of(long.MaxValue)`, and `LimitValue.Of(-1)` are evaluated. The unset value is 0 and not off, the largest count is active and not off, and −1 throws `ArgumentOutOfRangeException`. Catches an encoding where the largest count or the unset state means off.
- **State:** active · **Status:** ✅

### TEST-LIMIT-VALIDATE

- **Proves:** REQ-LIMIT-VALIDATE
- **Class:** error
- **Layer:** unit
- **Content:** 512 B is checked against `archive.maxEntrySize`, and `LimitValue.Off` against a non-off-allowed frames limit. The refusals read `archive.maxEntrySize: allowed 1 KiB – 1 TiB, or off` and `capture.maxFrames: off is not accepted; allowed 1 kframes – 10000 Mframes`. Catches a refusal that omits the range or accepts off.
- **State:** active · **Status:** ✅

### TEST-LIMIT-VALIDATE-EDGES

- **Proves:** REQ-LIMIT-VALIDATE
- **Class:** boundary
- **Layer:** unit
- **Content:** 1 KiB, 1 TiB, 1 KiB − 1 B, and 1 TiB + 1 B are checked against `archive.maxEntrySize`. The first two pass, the last two are refused. Catches an exclusive bound.
- **State:** active · **Status:** ✅

### TEST-LIMIT-STORE-FORMS

- **Proves:** REQ-LIMIT-STORE-FORMS
- **Class:** happy
- **Layer:** unit
- **Content:** 512 B is checked via `TryValidateRange`, `2 TiB` and empty text are parsed via `TryParseShape` for `archive.maxEntrySize`, and `off` is shape-parsed and range-checked without the key for a non-off-allowed frames limit. The range refusals read `allowed 1 KiB – 1 TiB, or off` and `off is not accepted; allowed 1 kframes – 10000 Mframes` without a key; `2 TiB` parses to 2 TiB; the shape refusals read `empty value; write a whole number such as 256 MiB, or off` and `off is not accepted for this limit; write a whole number such as 10 kframes` without a key. Catches a store that shows the key twice or gets the wrong refusal for off.
- **State:** active · **Status:** ✅

### TEST-LIMIT-PARSE

- **Proves:** REQ-LIMIT-PARSE
- **Class:** happy
- **Layer:** unit
- **Content:** ` 256 MiB `, `\t256MiB\r\n`, `OFF`, `off`, and `Off` are parsed for `archive.maxEntrySize`. They give 256 MiB twice and off three times. Catches significant whitespace or a case-sensitive `off`.
- **State:** active · **Status:** ✅

### TEST-LIMIT-PARSE-REFUSED

- **Proves:** REQ-LIMIT-PARSE
- **Class:** error
- **Layer:** unit
- **Content:** `off` and `   ` are parsed for a non-off-allowed frames limit, and empty text, `\u00A0256 MiB`, `256 MiB\u00A0`, `\u000C256 MiB`, and `2 TiB` are parsed for `archive.maxEntrySize`. The refusals read `capture.maxFrames: off is not accepted for this limit; write a whole number such as 10 kframes`, `capture.maxFrames: empty value; write a whole number such as 10 kframes` (without `, or off`), and `archive.maxEntrySize: empty value; write a whole number such as 256 MiB, or off`; the three non-trimmed whitespace inputs are refused; `2 TiB` is refused with the range. Catches a refusal without the key, a wrong `, or off` tail, or trimming whitespace outside space, tab, CR, and LF.
- **State:** active · **Status:** ✅

### TEST-LIMIT-PARSE-ANY-TEXT

- **Proves:** REQ-LIMIT-PARSE, REQ-LIMIT-QUOTE-SAFE
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** 10,000 deterministic strings mixing digits, `_`, `.`, `e`, unit words, supplementary characters, and control characters are parsed for a byte, a duration, and a count limit. Each call returns a value or a refusal of at most 200 characters without throwing. Catches an exception, an overflow, or a message that grows with the input.
- **State:** active · **Status:** ✅

### TEST-LIMIT-GRAMMAR

- **Proves:** REQ-LIMIT-GRAMMAR
- **Class:** happy
- **Layer:** unit
- **Content:** `10_000` and `0` as counts, `90 s`, `90s`, `90\ts`, and `90 S` as durations are parsed. They give 10,000, 0, and 90,000 ms four times. Catches a separator or a gap that is refused.
- **State:** active · **Status:** ✅

### TEST-LIMIT-GRAMMAR-ZEROS

- **Proves:** REQ-LIMIT-GRAMMAR
- **Class:** error
- **Layer:** unit
- **Content:** `010`, `00`, `0_100`, `007 MiB`, and `09_000_000 TiB` are parsed for `archive.maxEntrySize`, and `007 s` and `090` as durations. The byte refusals end `no leading zero; write 10`, `… write 0`, `… write 100`, `… write 7 MiB`, and `too large; the largest value is 1 TiB`; the duration refusals end `no leading zero; write 7 s` and `add a unit: 90 s or 90 ms`. Catches leading zeros accepted, an invalid bare-number suggestion on a required-word unit, or an overflowing leading-zero suggestion.
- **State:** active · **Status:** ✅

### TEST-LIMIT-GRAMMAR-SEPARATOR

- **Proves:** REQ-LIMIT-GRAMMAR
- **Class:** boundary
- **Layer:** unit
- **Content:** `1__000`, `_1`, `1_`, and `1_ MiB` are parsed as bytes, and bare `90` and `90\ns` as durations. The first four are refused with `misplaced digit separator; use _ only between two digits, for example 1_000`, the fifth with `add a unit: 90 s or 90 ms`, and the sixth with `unexpected text '` followed by U+FFFD and `s' after the value`. Catches a separator at an edge, a line break accepted or stripped between number and word, or a duration without its scale.
- **State:** active · **Status:** ✅

### TEST-LIMIT-REFUSALS

- **Proves:** REQ-LIMIT-REFUSALS
- **Class:** error
- **Layer:** unit
- **Content:** One input per row of the [refusal texts](../../docs/reference/limit-values.md#refusal-texts) is parsed: `-5`, `+5`, `0x10`, `x5` (bytes, duration, and wordless count), `1,5`, `1e6`, `5 MB`, `5 parsecs`, `5 MiB extra`, `2 month` as a duration. Each refusal text equals the row (wordless count `x5` ends `expected a whole number; for example 10000`). Catches a generic refusal that does not say what to write or mentions units on a wordless count.
- **State:** active · **Status:** ✅

### TEST-LIMIT-REFUSAL-FRACTION

- **Proves:** REQ-LIMIT-REFUSALS
- **Class:** boundary
- **Layer:** unit
- **Content:** `1.5 GiB`, `0.5 KiB`, `1.3 B`, `1.5 MB`, `1.25 s`, `1.0000000000000000001 GiB` (19 fraction digits), `1.5` as a duration, and `1.5` as a wordless count are parsed. The refusals suggest `1536 MiB`, `512 B`, nothing (not exact), `express the full quantity as a whole number in a binary unit`, `1250 ms`, nothing (too many digits), `whole number with a unit expected, for example 90 s`, and `whole number expected` (without `in a smaller unit` for wordless count). Catches a suggestion that rounds, drops the fraction on a decimal unit, or suggests a smaller unit on a wordless count.
- **State:** active · **Status:** ✅

### TEST-LIMIT-OVERFLOW

- **Proves:** REQ-LIMIT-OVERFLOW
- **Class:** boundary
- **Layer:** unit
- **Content:** For a count limit with maximum `long.MaxValue`, `9223372036854775807` is accepted; `9223372036854775808` and, for `archive.maxEntrySize`, `9_000_000 TiB` and `8388608 TiB` are refused with `too large; the largest value is …` naming the maximum of the limit. Catches a number or a product that wraps.
- **State:** active · **Status:** ✅

### TEST-LIMIT-QUOTE-SAFE

- **Proves:** REQ-LIMIT-QUOTE-SAFE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** `5 ` with 100 letters `x`, `5 ` with 32 letters `x`, `5 \u001b[2J`, `5 B ` with 31 letters `x`, U+1F600, and `y`, and `5 B x\u202Ey` are parsed as bytes. The first quote is 32 `x` and `…`, the second 32 `x` without `…`, the third starts with U+FFFD and holds no control character, the fourth is 31 `x`, U+1F600, and `…`, the fifth is `x` + U+FFFD + `y`. Catches a message that forges or reorders terminal output, splits a surrogate pair, or grows with the input.
- **State:** active · **Status:** ✅

### TEST-LIMIT-PARSE-COST

- **Proves:** REQ-LIMIT-PARSE-COST
- **Class:** happy
- **Layer:** integration
- **Content:** Texts of 1,000 and 1,000,000 digits are parsed in equal-batch rounds; then 10,000 accepted values of each ready unit in five rounds measuring `GC.GetAllocatedBytesForCurrentThread()`; then a fraction of 10,000 digits. The minimum round allocates zero bytes on accepted parses and the huge fraction is refused without a suggestion. Catches a quadratic scan or a big-number suggestion on hostile input.
- **State:** active · **Status:** ✅

### TEST-LIMIT-FORMAT

- **Proves:** REQ-LIMIT-FORMAT
- **Class:** happy
- **Layer:** unit
- **Content:** 134,217,728 B, 1,610,612,736 B, 90,000 ms, 3,600,000 ms, 10,000 as a count, and off are formatted. The texts are `128 MiB`, `1536 MiB`, `90 s`, `1 h`, `10000`, and `off`; the range of `archive.maxEntrySize` reads `1 KiB – 1 TiB, or off` and of `capture.maxFrames` `1 kframes – 10000 Mframes`. Catches a word that is not the largest exact one.
- **State:** active · **Status:** ✅

### TEST-LIMIT-FORMAT-ROUNDTRIP

- **Proves:** REQ-LIMIT-FORMAT
- **Class:** boundary
- **Layer:** unit
- **Content:** Through each ready unit, 0, 1, 1,023, 1,024, 1,025, `long.MaxValue`, and 10,000 deterministic non-negative counts are formatted and parsed back, and on `archive.maxEntrySize` its minimum, default, maximum, and off are formatted and parsed back through the declaration. Every value comes back equal; 0 B formats as `0 B`, 0 ms as `0 ms`, and 0 counts as `0`. Catches a formatted text that does not parse back.
- **State:** active · **Status:** ✅

### TEST-LIMIT-UNITS-READY

- **Proves:** REQ-LIMIT-UNITS-READY
- **Class:** happy
- **Layer:** unit
- **Content:** For every row of the [ready units](../../docs/reference/limit-values.md#ready-units), the example parses, each word with the number 2 gives 2 times its factor, and a key with each forbidden suffix is refused. All match the table. Catches a wrong factor or a missing suffix.
- **State:** active · **Status:** ✅

### TEST-LIMIT-UNITS-REFUSED

- **Proves:** REQ-LIMIT-UNITS-READY
- **Class:** error
- **Layer:** unit
- **Content:** `5 KB`, `5 GB`, and `5 TB` as bytes, `  ` directly on `LimitUnits.Bytes`, `2 month`, `1 y`, and `30` as durations, and `5 B` as a count are parsed. The decimal spellings name their binary replacement, `  ` on the unit gives `empty value; write a whole number such as 256 MiB` without `, or off`, `month` and `y` are unknown words, `30` asks for a word, and `5 B` gives `unknown unit 'B'; this value takes counts: whole numbers without a unit`. Catches a lenient unit, a direct unit call that mishandles empty text, or a malformed wordless-unit refusal.
- **State:** active · **Status:** ✅

### TEST-LIMIT-UNIT-COMPOSE

- **Proves:** REQ-LIMIT-UNIT-COMPOSE
- **Class:** happy
- **Layer:** unit
- **Content:** A frames unit (omitting `wordRequired`, `smallestMinimum`, and `forbiddenKeySuffixes`), a bit-rate unit from `UnitWordSet.Decimal("bit/s")` with `wordRequired: true`, a binary byte word set extended with `PiB` (2⁵⁰), and a one-word percent unit (`%`) with `wordRequired: true` are composed. All defaults, immutability, formatting, parsing, and refusal suggestions match the reference. Catches a wrong ladder factor, a wrong declaration default, a builder step that mutates an earlier set or drops reserved spellings, or a broken single-word missing-unit suggestion.
- **State:** active · **Status:** ✅

### TEST-LIMIT-UNIT-REFUSED

- **Proves:** REQ-LIMIT-UNIT-COMPOSE
- **Class:** error
- **Layer:** unit
- **Content:** One composition per row of the [word rules](../../docs/reference/limit-values.md#word-rules) is made: the word `eframes`, `k-frames`, a first factor 2, a falling factor, `Frames` after `frames`, `tb` added to a binary byte set, a negative smallest minimum, a unit name with `U+2028`, a required word without words, an empty suffix and `max-x`, the example `5 parsecs` for frames, an example `0 ms` for a unit with smallest minimum 1, and an example with surrounding whitespace (` 10 `) or a newline (`10\n`). Each is refused; calling `TableUnit.TryParse` with a negative maximum or `TableUnit.Format` with a negative value throws `ArgumentOutOfRangeException`. Catches a unit whose words can never be written, that overrides a unit correction, or that emits an unusable or multi-line example.
- **State:** active · **Status:** ✅

### TEST-LIMIT-UNIT-EDGES

- **Proves:** REQ-LIMIT-UNIT-COMPOSE
- **Class:** boundary
- **Layer:** unit
- **Content:** Words of 16 and 17 letters and unit names of 32 Unicode scalar values (including supplementary-plane characters) and of 33 scalar values are composed. 16 and 32 are accepted, 17 and 33 refused. Catches an off-by-one or counting UTF-16 code units instead of scalar values in a length rule.
- **State:** active · **Status:** ✅

### TEST-LIMIT-UNIT-CONTRACT

- **Proves:** REQ-LIMIT-UNIT-CONTRACT
- **Class:** happy
- **Layer:** unit
- **Content:** A percent unit implements `ILimitUnit` and records every text and maximum it receives. A limit with maximum 100 using it parses `50 %`, ` 50 % `, empty text, and `off`. The unit records `50 %` with maximum 100 twice and nothing else; empty text is refused and off is accepted by the declaration. Faulty custom units returning a negative smallest minimum, a blank or control-character example, a null or invalid forbidden suffix, or a negative parsed count are each refused cleanly. Catches a unit that must handle off or whitespace itself, does not receive the declaration's maximum, or crashes the library on a contract violation.
- **State:** active · **Status:** ✅

### TEST-LIMIT-LIVE-START

- **Proves:** REQ-LIMIT-LIVE-START
- **Class:** happy
- **Layer:** unit
- **Content:** A `LimitWriter` for `archive.maxEntrySize` is created. Its `Limit.Value` is 128 MiB and its `Limit.Ceiling` is 134,217,728. Catches a live value that starts at 0 or off.
- **State:** active · **Status:** ✅

### TEST-LIMIT-LIVE-READ

- **Proves:** REQ-LIMIT-LIVE-READ
- **Class:** concurrency
- **Layer:** integration
- **Content:** Concurrent threads read `Limit.Ceiling` while a writer alternates values; every read is one of the published values, the final value is visible immediately after the last write, and a million reads of `Ceiling` allocate zero bytes. Catches a torn read, a lock, or an allocation on the hot path.
- **State:** active · **Status:** ✅

### TEST-LIMIT-LIVE-READ-32BIT

- **Proves:** REQ-LIMIT-LIVE-READ
- **Class:** concurrency
- **Layer:** integration
- **Content:** Four threads read `Limit.Value` while a fifth alternates between `1 KiB`, `(1L << 40) + 1`, and `LimitValue.Off` (all three values differ in both 32-bit halves). Every read is one of the published values and never a torn mix of halves. Catches non-atomic 64-bit live reads or writes across 32-bit halves.
- **State:** active · **Status:** ✅

### TEST-LIMIT-LIVE-SPLIT

- **Proves:** REQ-LIMIT-LIVE-SPLIT
- **Class:** happy
- **Layer:** unit
- **Content:** Two `LimitWriter` owners are created for `archive.maxEntrySize`; the first sets 256 MiB while the second stays at 128 MiB; reflection confirms `Limit` has no public constructors, setters, or mutators; releasing the first writer leaves its `Limit` returning 256 MiB. Catches a shared holder, a setter on the read side, or a broken lifecycle.
- **State:** active · **Status:** ✅

### TEST-LIMIT-WRITE

- **Proves:** REQ-LIMIT-WRITE
- **Class:** happy
- **Layer:** unit
- **Content:** 256 MiB, 512 B, and off are set in turn on `archive.maxEntrySize`. The first and the third succeed, the second is refused with `archive.maxEntrySize: allowed 1 KiB – 1 TiB, or off`, and the value after the refusal is 256 MiB. Catches a refusal that changes the value.
- **State:** active · **Status:** ✅

### TEST-LIMIT-WRITE-READ-ONLY

- **Proves:** REQ-LIMIT-WRITE
- **Class:** error
- **Layer:** unit
- **Content:** A read-only copy of `archive.maxEntrySize` is set to its default, to 256 MiB, to 512 B, and to off. The default is accepted; the other three are refused with `archive.maxEntrySize: the limit is read-only`. A limit that cannot be switched off accepts setting its current value again. Catches a read-only limit that changes, checks the range before read-only, or refuses an idempotent apply.
- **State:** active · **Status:** ✅

### TEST-LIMIT-WRITE-CONCURRENT

- **Proves:** REQ-LIMIT-WRITE
- **Class:** concurrency
- **Layer:** integration
- **Content:** Four threads set 1 KiB, 8 GiB + 2 KiB, 16 GiB + 3 KiB, and off concurrently on one `LimitWriter` while a reader reads. Every read is one of the published values (never a mix of halves), and after all joins the final value is one of those four values. Catches a lost or mixed write across concurrent writers.
- **State:** active · **Status:** ✅

### TEST-LIMIT-HIT

- **Proves:** REQ-LIMIT-HIT
- **Class:** happy
- **Layer:** unit
- **Content:** The hit of `archive.maxEntrySize` with event `Entry is 300 MiB`, effective value 256 MiB, and hint `Change it with app set archive.maxEntrySize <value>.` is built, and the same with off. The sentences are `Entry is 300 MiB. Limit: 256 MiB (setting archive.maxEntrySize). Change it with app set archive.maxEntrySize <value>.` and the same with `Limit: off`. Catches a sentence without key or hint.
- **State:** active · **Status:** ✅

### TEST-LIMIT-HIT-REFUSED

- **Proves:** REQ-LIMIT-HIT
- **Class:** error
- **Layer:** unit
- **Content:** Hits with hint `Change it`, `Change it. `, empty hint, blank hint, hint containing `\n` or `U+2028`, empty event, `...`, `  `, and event containing `\n` or `U+2029` are built. Each is refused with the detail of the [hit sentence](../../docs/reference/limit-values.md#hit-sentence). Catches a hit sentence that ends mid-phrase, trims a trailing space after the hint period, injects line breaks, or says nothing.
- **State:** active · **Status:** ✅

### TEST-LIMIT-HIT-EVENT-END

- **Proves:** REQ-LIMIT-HIT
- **Class:** boundary
- **Layer:** unit
- **Content:** Events `Entry is 300 MiB.`, `Entry is 300 MiB...`, `Entry is 300 MiB . . `, and `  Entry is 300 MiB.` are reported. All four sentences start `Entry is 300 MiB. Limit:`. Catches leading whitespace, a double period, or an ellipsis in the sentence.
- **State:** active · **Status:** ✅

### TEST-LIMIT-HIT-CAPTURED

- **Proves:** REQ-LIMIT-HIT, REQ-LIMIT-LIVE-READ
- **Class:** boundary
- **Layer:** unit
- **Content:** Enforcing code captures `Limit.Value` of `archive.maxEntrySize` (128 MiB), the owner then changes the live value to off, and the enforcing code builds the hit sentence from the captured value. The sentence contains `Limit: 128 MiB` while `Limit.Ceiling` is `long.MaxValue`. Catches a hit sentence that re-reads the live value after a concurrent change instead of formatting the value that caused the hit.
- **State:** active · **Status:** ✅

### TEST-LIMIT-CATALOG

- **Proves:** REQ-LIMIT-CATALOG
- **Class:** happy
- **Layer:** unit
- **Content:** The keys `a.maxItems`, `b.y`, `a.maxItems`, `b.y`, `a.maxItems`, `a.maxitems` are checked. Two problems come back in this order, with keys `a.maxItems` and `b.y` and messages `The key 'a.maxItems' appears 3 times; a key names one limit.` and `The key 'b.y' appears twice; a key names one limit.` Catches a check that ignores case, drops the problem key, or reports a key once per extra copy.
- **State:** active · **Status:** ✅

### TEST-LIMIT-CATALOG-SIZES

- **Proves:** REQ-LIMIT-CATALOG
- **Class:** collection
- **Layer:** unit
- **Content:** Catalogs of 0, 1, and 2 distinct keys, and of 2 equal keys, are checked. The first three give no problem, the last one problem. Catches a check that fails on an empty or a single-item list.
- **State:** active · **Status:** ✅

### TEST-LIMIT-NO-MACHINE

- **Proves:** REQ-LIMIT-NO-MACHINE
- **Class:** happy
- **Layer:** integration
- **Content:** A static scan of `NetworkInspector.Limits` source files finds zero queries of machine memory, processor count, or environment variables, and declaring `archive.maxEntrySize` always yields its exact declared default `128 MiB`. Catches a default derived from the machine or host environment.
- **State:** active · **Status:** ✅

### TEST-LIMIT-SCENARIO-DECLARE

- **Proves:** REQ-LIMIT-DECLARE, REQ-LIMIT-CATALOG
- **Class:** happy
- **Layer:** integration
- **Content:** A component publishes a catalog of three limits (bytes, duration, frames) and checks it in one test. The check reports no problem; adding a copy of the first limit makes it report one. Catches a catalog test that cannot fail.
- **State:** active · **Status:** ✅

### TEST-LIMIT-SCENARIO-USER-VALUE

- **Proves:** REQ-LIMIT-PARSE, REQ-LIMIT-FORMAT, REQ-LIMIT-STORE-FORMS
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** A store takes the user texts `256 MiB`, `256 MB`, and `off` for `archive.maxEntrySize`, shows each refusal unchanged, and shows the stored value formatted. The user sees `256 MiB`, the decimal-unit refusal with `use 256 MiB`, and `off`. Catches a store that rewrites the refusal or shows off as 0.
- **State:** active · **Status:** ✅

### TEST-LIMIT-SCENARIO-ENFORCE

- **Proves:** REQ-LIMIT-LIVE-READ, REQ-LIMIT-LIVE-SPLIT, REQ-LIMIT-HIT
- **Class:** happy
- **Layer:** integration
- **Content:** An archive reader gets the read side of `archive.maxEntrySize` from a store, reads entries of 100 MiB and 300 MiB, and the store then sets off. The second entry is refused with the hit sentence; after off a 300 MiB entry is read. Catches an enforcer that reads a copy instead of the live value.
- **State:** active · **Status:** ✅

### TEST-LIMIT-SCENARIO-UNIT

- **Proves:** REQ-LIMIT-UNIT-COMPOSE, REQ-LIMIT-UNIT-CONTRACT
- **Class:** happy
- **Layer:** integration
- **Content:** A component declares a composed frames limit and a limit with a custom percent unit, parses `20 kframes` and `50 %`, and formats them back. The values are 20,000 frames and 50, and the texts `20 kframes` and `50 %`. Catches a unit that the library treats differently from a ready one.
- **State:** active · **Status:** ✅
