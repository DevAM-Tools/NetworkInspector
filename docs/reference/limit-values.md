<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Limits — reference

Exact rules and texts of `NetworkInspector.Limits`. Requirements: [limit](../../spec/requirements/limit.md).

## Example declaration

| Part | Value |
|------|-------|
| Key | `archive.maxEntrySize` |
| Unit | bytes (`LimitUnits.Bytes`) |
| Default | 134,217,728 B (128 MiB) |
| Range | 1,024 B to 1,099,511,627,776 B (1 KiB – 1 TiB) |
| Off allowed · read-only | yes · no |
| Title | Largest archive entry |
| Description | The largest size of one entry that is read from an archive. |
| Reason | A hostile archive could otherwise claim an entry that uses all memory. |
| Benefit | A broken or hostile archive is refused with a clear message. |
| Smaller values | Entries above the value are refused: 1 MiB refuses a 2 MiB entry. |
| Larger values | More memory may be used per entry: 1 GiB lets a 900 MiB entry through. |
| Effect of off | Every entry is accepted and a hostile archive can use all memory. |

## Declaration defaults

| Item | Parameter or property | Default when omitted |
|------|-----------------------|----------------------|
| Declaration | `allowOff` | `true` |
| Declaration | `readOnly` | `false` |
| Legacy-key declaration | `allowOff` · `readOnly` | fixed to `true` · `false` |
| Composed unit | `wordRequired` | `false` |
| Composed unit | `smallestMinimum` | `0` |
| Composed unit | `forbiddenKeySuffixes` | empty |
| Limit value | `default(LimitValue)` | active count `0` (never off) |

## Key grammar

| Part | Rule | Refusal detail |
|------|------|----------------|
| Shape | `group.name`: at least one dot; the last dot splits group and local name; neither is empty | `the key needs a group and a name, written group.name` |
| Group | Dot-separated segments; each starts with a lower-case ASCII letter, then lower-case ASCII letters and ASCII digits | `the group is lower case: segments of letters and digits that start with a letter, separated by dots` |
| Local name | A lower-case ASCII letter, then ASCII letters, ASCII digits, and `_` | `the name starts with a lower-case letter and has letters, digits, and _ only` |
| Unit suffix | Does not end with a forbidden suffix of its unit, compared with case; skipped only by `LimitDefinition.FromLegacyKey` | `the name must not end with the unit word '{suffix}'; the unit belongs to the value, not the key` |
| Reserved names | None in this library; a store may reserve a group (the settings library reserves `default`) | — |

## Text rules

| Text | Field name in refusal | Holds | Rule |
|------|-----------------------|-------|------|
| Title | `Title` | A short name, the name shown in a user interface | At most 60 Unicode scalar values, no final period |
| Description | `Description` | What the limit limits, when it matters, what the user influences | A sentence: ends with a period |
| Reason | `Reason` | Why the limit exists, in the user's words | A sentence |
| Benefit | `Benefit` | Why the limit is useful for the user | A sentence |
| Smaller values | `SmallerValues` | What smaller values mean, with an example that names a number (authoring guideline; runtime checks form only) | A sentence |
| Larger values | `LargerValues` | What larger values mean, with an example that names a number (authoring guideline; runtime checks form only) | A sentence |
| Effect of off | `OffEffect` | What can happen when the limit is switched off | A sentence |

Every text: not empty, not only whitespace, no control character or line/paragraph separator (Unicode category `Cc`, `U+2028`,
or `U+2029`; [characters](../domain/text.md#characters)). Checks run in order: unit contract (`unit`), key (`key`), range
(`minimum`), default (`defaultValue`), then the seven texts in the table order above, and within each text in order:
`the text is missing or empty`, `the text contains a control character`, then `the title has at most 60 characters and no
final period` (title) or `the text is a sentence and ends with a period` (the six sentences). A refusal of the declaration
reads `Limit '{key}': {detail} ({field}).`

## Range rules

`{field}` is `minimum` for the first three rows and `defaultValue` for the fourth.

| Rule | Refusal detail |
|------|----------------|
| Minimum ≥ 0 | `the minimum is negative` |
| Minimum ≤ maximum | `the minimum is above the maximum` |
| Minimum ≥ the smallest minimum of the unit | `the minimum for this unit is at least {n}` (`{n}` is the bare base-unit integer) |
| Minimum ≤ default ≤ maximum | `the default is outside the range of the limit` |

## Value grammar

```text
text   := ws* ( "off" | number gap? word? ) ws*      "off" in any letter case
number := digit ( "_"? digit )*                      no leading zero, except the number 0 itself
gap    := ( " " | tab )+
word   := one word of the unit, compared ignoring letter case
ws     := space | tab | carriage return | line feed
```

A unit with a required word refuses a bare number. A unit without words takes only the number. When a declaration calls its
unit's parser, it passes its own `Maximum` so that an overflow refusal inside the unit names that maximum; calling
`TableUnit.TryParse` directly with a negative `maximum` throws `ArgumentOutOfRangeException` rather than formatting a
negative bound, and `TableUnit.Format` rejects negative values with `ArgumentOutOfRangeException`. After optional spaces or
tabs following the digits, a candidate word is the maximal contiguous run of word characters (ASCII letters, `%`, `/`): if
zero word characters follow (for example `5 MiB!` or `5 10`), the remaining text is refused as unexpected trailing text; if
an unknown word is followed by more text (`5 foo bar`), the candidate word (`foo`) is refused as an unknown unit; if a known
word is followed by any non-empty text (`5 MiB extra`, `5 MiB!`), the remainder after trimming spaces and tabs is refused as
unexpected trailing text. After a fraction point `.`, only contiguous ASCII digits belong to the fraction, so an underscore
inside a fraction (`1.5_0 GiB`) ends the fraction run and leaves `_0 GiB` as unexpected trailing text. Formatting writes `0`
in the base word (`0 B`, `0 ms`, or `0` without words) because every factor divides zero, and writes any positive value in
the largest word whose factor divides the value (`TableUnit.Format`, round-tripping for `0..=2⁶³ − 1`).

## Refusal texts

`{key}: ` precedes each text of rows 1–20 where the call names the key (`LimitDefinition.TryParse`, `TryValidate`); row 21
always carries `{key}: ` on `LimitWriter.TrySet`. `{example}` is the example of the unit; `{quote}` is the input quoted by
the quote rules (at most 32 Unicode scalar values, never splitting surrogate pairs, `Cc`/`U+2028`/`U+2029`/bidi controls
`U+202A`–`U+202E` and `U+2066`–`U+2069`/unpaired surrogates replaced with `U+FFFD`, ellipsis `…` when cut). Shape parsing
checks empty and `off` before calling the unit, so `off` for a limit with off disallowed produces row 2; range validation of
`LimitValue.Off` produces row 20.

| Input | Text |
|-------|------|
| Empty or only whitespace | `empty value; write a whole number such as {example}` + `, or off` where the call is on a declaration that allows off |
| `off` in text where off is not allowed | `off is not accepted for this limit; write a whole number such as {example}` |
| A leading sign `+` or `-` | `no sign; write a whole number such as {example}` |
| `0x…` or `0X…` | `whole number in decimal digits expected, no hexadecimal form; write {example}` |
| Not starting with a digit (except `_`) | `expected a whole number with a unit; for example {example}` (unit with a required word), `expected a whole number with an optional unit; for example {example}` (unit with optional words), or `expected a whole number; for example {example}` (unit without words) |
| A misplaced `_` (leading, doubled, or trailing) | `misplaced digit separator; use _ only between two digits, for example 1_000` |
| A leading zero | `no leading zero; write {suggestion}`, checked when the digits start with `0` (more than one character in the digit/separator run) and the value would otherwise be accepted (after `.`, `,`, `e`/`E`, 64-bit overflow, and unit-word resolution), where `{suggestion}` is the parsed 64-bit integer followed by ` {canonical word}` when a unit word was given (`010` → `10`, `00` → `0`, `0_100` → `100`, `007 MiB` → `7 MiB`) |
| A bare fraction where a word is required | `whole number with a unit expected, for example {example}` (1–18 fraction digits, whole part not overflowing) |
| A fraction with a decimal spelling of a binary word | `'{quote}' is a decimal unit and is not accepted; express the full quantity as a whole number in a binary unit` (1–18 fraction digits, whole part not overflowing) |
| A fraction whose base-unit value is an exact 64-bit integer | `whole number expected; use {exact value formatted in the unit}` (1–18 fraction digits, whole part not overflowing) |
| A fraction otherwise | `whole number expected; write a whole number in a smaller unit` (unit with words) or `whole number expected` (unit without words) — for empty fraction `1.`, > 18 fraction digits, overflowing whole or base count, or not whole in base units; an unknown word or trailing text after a 1–18 digit fraction with a non-overflowing whole part reports its own row instead |
| A decimal comma | `no decimal comma or thousands separator; separate digits with _, for example 1_000` |
| An exponent (`e` or `E` after digits) | `whole number expected, no exponent form; write all digits, for example 1_000_000` |
| A bare number where a word is required | `add a unit: {n} {second word} or {n} {first word}` (or `add a unit: {n} {first word}` when the unit has one word) |
| A decimal spelling of a binary word | `'{quote}' is a decimal unit and is not accepted; use {n} {binary word}` |
| An unknown word | `unknown unit '{quote}'; this value takes {unit name}: {words}` (`{words}` joined by `, ` smallest first), or `unknown unit '{quote}'; this value takes {unit name}: whole numbers without a unit` when the unit has no words |
| Text after the value | `unexpected text '{quote}' after the value` (`{quote}` after stripping leading spaces and tabs; reached when non-word text follows the number or any text follows a known unit word) |
| Too large for signed 64 bits | `too large; the largest value is {maximum}` (`{maximum}` formatted in the unit; checked after `.`, `,`, `e`/`E` and before unit resolution for digit overflow, and before multiplying by the factor) |
| Outside the range | `allowed {range}` |
| Off value validated where off is not allowed | `off is not accepted; allowed {range}` |
| A read-only limit set to another value | `{key}: the limit is read-only` (checked before the range) |

## Ready units

| Unit | Name | Example | Words (factor in base units) | Word required | Smallest minimum | Forbidden key suffixes |
|------|------|---------|------------------------------|---------------|------------------|------------------------|
| `LimitUnits.Count` | counts | `10000` | none | no | 0 | none |
| `LimitUnits.Bytes` | bytes | `256 MiB` | `B` 1, `KiB` 2¹⁰, `MiB` 2²⁰, `GiB` 2³⁰, `TiB` 2⁴⁰; refused: `KB`, `MB`, `GB`, `TB` | no | 0 | `Bytes`, `_bytes`, `KiB`, `MiB`, `GiB`, `TiB`, `Kib`, `Mib`, `Gib`, `Tib` |
| `LimitUnits.Duration` | durations | `90 s` | `ms` 1, `s` 1,000, `min` 60,000, `h` 3,600,000, `d` 86,400,000, `w` 604,800,000 | yes | 1 | `Seconds`, `_seconds`, `Secs`, `Sec`, `Ms`, `_ms`, `Millis`, `Minutes`, `Mins`, `Hours`, `Hrs`, `Days`, `Weeks` |

A month and a year have no fixed length and are unknown words ([units](../domain/units.md)).

## Word rules

| Rule | Refusal detail |
|------|----------------|
| A word has 1 to 16 characters | `a word has 1 to 16 characters` |
| Characters: ASCII letters, `%`, `/` | `a word has ASCII letters, '%', or '/' only` |
| Does not start with `e` or `E` (reads as an exponent) | `the word starts with 'e', which reads as an exponent` |
| Factor ≥ 1 | `the factor is below 1` |
| The first word has the factor 1 | `the first word is the base unit and has the factor 1` |
| Each later factor is larger than the one before | `the factor does not rise` |
| No two words equal ignoring letter case | `the word appears twice (words compare ignoring case)` |
| Not equal ignoring case to a reserved decimal spelling of the set | `the spelling is reserved for a unit correction` |
| Binary ladder | `Ki Mi Gi Ti` before the base word, factors 2¹⁰ to 2⁴⁰; `K M G T` before the base word are refused with the binary word |
| Decimal ladder | `k M G T` before the base word, factors 10³ to 10¹² |
| Smallest minimum ≥ 0 (`smallestMinimum`) | `ArgumentOutOfRangeException` |
| Unit name: 1 to 32 Unicode scalar values, not whitespace-only, no control character (`Cc`, `U+2028`, `U+2029`) | `Limit unit '{name}': the name has 1 to 32 characters and no control character.` |
| A required word needs at least one word (`wordRequired`) | `a unit without words cannot require a word` |
| A forbidden key suffix (`suffixes`): non-empty, ASCII letters, digits, `_` | `a key suffix is made of ASCII letters, digits, and _` |
| The example (`example`): no leading/trailing whitespace, no control character (`Cc`, `U+2028`, `U+2029`), parses as a value of the unit `≥ smallestMinimum` | `the example '{example}' is not a value of the unit: {problem}` (or `the example '{example}' has control characters or surrounding whitespace` / `the example '{example}' is below the smallest minimum {n}`) |

A refusal of a word reads `Unit word '{word}': {detail}.`; of the unit name `Limit unit '{name}': the name has 1 to 32
characters and no control character.`; of any other unit rule `Limit unit '{name}': {detail} ({parameter}).`

## Live value forms

| Process architecture | Form of the live value | Read / Write |
|----------------------|------------------------|--------------|
| 64-bit process (`Environment.Is64BitProcess == true`) | One aligned 64-bit `long` word (`-1` for off, `≥ 0` for active count) | `Volatile.Read` / `Volatile.Write` — lock-free, allocation-free |
| 32-bit process (`Environment.Is64BitProcess == false`) | One 64-bit `long` word accessed atomically | `Interlocked.Read` / `Interlocked.Exchange` — lock-free, allocation-free, zero tearing across 32-bit halves |

On every architecture, concurrent writers keep the last change and every read returns a value that was set.

## Hit sentence

| Case | Result |
|------|--------|
| Valid event and change hint ending with `.`, neither containing control characters (`Cc`, `U+2028`, `U+2029`) | `{trimmed event}. Limit: {formatted effective value} (setting {key}). {change hint}` (leading Unicode whitespace and trailing whitespace and `.` stripped from event in any order) |
| Event empty, whitespace-only, or only periods and whitespace | Refused (`The event text has no words.`) |
| Event contains a control character (`Cc`, `U+2028`, `U+2029`) | Refused (`The event text contains a control character.`) |
| Change hint empty, whitespace-only, or not ending with `.` | Refused (`The change hint ends in a period.`) |
| Change hint contains a control character (`Cc`, `U+2028`, `U+2029`) | Refused (`The change hint contains a control character.`) |

## Catalog check

Each reported `LimitCatalogProblem` carries the duplicated `Key` and the `Message` below.

| Case | Text |
|------|------|
| A key twice | `The key '{key}' appears twice; a key names one limit.` |
| A key n > 2 times | `The key '{key}' appears {n} times; a key names one limit.` |
