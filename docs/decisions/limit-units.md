<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — A unit is a small interface plus composable parts, outside the core

**Status:** accepted

**Context:** The first version of `NetworkInspector.Limits` fixed the units in an enumeration (`Count`, `Bytes`, `Duration`) and
gave every limit a category. A later version made the unit a data class with words, refused words, and flags, and shipped
four built-in units. Both were chosen from the needs of NetworkInspector; the package is meant for any application. What the
package must be is a record that describes a limit (key, texts, range, a default inside the range, off or not, read-only or not)
and a fast read for hot loops; the physical units are a convenience, not part of that. The settings library must still parse and
format a value without knowing the unit.

**Decision:**

| Part | Decision | Reason |
|------|----------|--------|
| `ILimitUnit` | The core knows a unit only through an interface of five members: an example, the smallest minimum, forbidden key suffixes, `TryParse`, `Format` | The definition and the settings library work with any unit and depend on no unit knowledge |
| Utility parts | `NetworkInspector.Limits.Utility` in the same package: `UnitWordSet` (`None`, `Of`, `Binary`, `Decimal`, `With`), `TableUnit`, the ready units `LimitUnits.Count`, `Bytes`, `Duration`, and `LimitMessages.HitMessage` | A unit is composed from a few words and a prefix ladder; a bit rate is one line. The core never references this namespace |
| Duration | Words `ms s min h d w`; a month or a year is an unknown word | A month and a year have no fixed length, so the same text would mean different spans; a limit that needs one writes days |
| Grammar | A word is one to 16 ASCII letters, `%`, or `/`; it does not start with `e`; the example must parse; words compare ignoring case | `Mbit/s` must be writable; a number followed by `e` reads as an exponent and is refused before any word is read |
| Refused spellings | Only the decimal spellings of a binary ladder (`MB` with the replacement `MiB`) | The one ambiguity that every user meets; the rest of the earlier refused-word mechanism did not earn its size |
| Key suffixes | The unit lists the endings its keys must not have | The list of unit words in the key check would be a second copy of the unit tables |
| Cut | The category of a limit, the `Advanced` flag, the built-in `Percent`, the cross-unit hint "this word belongs to another unit" | No reader exists today, or the text can be had from the unknown-unit message |

**Rejected:**
- Units in the core of the library: every application would carry units it does not use, and the core would grow with each domain.
- A closed enumeration of units: the next domain is again a change of the library, and the switch statements grow with every value.
- A global registry of units: global state that two components of one process fill in conflicting ways; a unit is a value the
  declaring code owns.
- A plain `long` with a free-text unit label: the user's text `256 MiB` could no longer be parsed and formatted.
- Lenient words (`MB` as 10^6, `month` as 30 days): the same text would mean different amounts in different tools.
- Defaults derived from the machine: see [`limits-policy.md`](limits-policy.md).

**Consequences:** A unit of a domain is declared once, next to the limits that use it, from a word set or from an
implementation of `ILimitUnit`. The refusal of a foreign word is the plain "unknown unit" text that lists the words of the unit at
hand. Relations between limits (one must not exceed another) and a posture per limit are not modeled.

**Enforced in:** [`NetworkInspector.Limits/ILimitUnit.cs`](../../NetworkInspector.Limits/ILimitUnit.cs) (the seam),
[`NetworkInspector.Limits/Utility/UnitWordSet.cs`](../../NetworkInspector.Limits/Utility/UnitWordSet.cs) (word rules),
[`NetworkInspector.Limits/Utility/TableUnit.cs`](../../NetworkInspector.Limits/Utility/TableUnit.cs) (parse and format), and
[`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) (`off`, key check, range).
Policies of NetworkInspector: [`limits-policy.md`](limits-policy.md).
