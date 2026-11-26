<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — The limit policies of NetworkInspector

**Status:** accepted

**Context:** NetworkInspector reads files and streams that come from outside (captures, archives, protocol payloads, plugin
output, filter expressions). A bound at such a boundary protects the machine and the user, and its right value depends on the
data and on how much the user trusts the input. The limits library (`NetworkInspector.Limits`) offers the mechanism and takes
every policy from the application, so the policies of NetworkInspector are recorded here, in
[`custom_instructions.md`](../../custom_instructions.md), and, for the sentence that names the `ni` commands, in
[`CoreLimitPolicy`](../../NetworkInspector.Core/Limits/CoreLimitPolicy.cs). The maintainer wants the decision power over every
limit in the hands of the end user, with enough information to decide.

**Decision:**

| Policy | Value | Reason |
|--------|-------|--------|
| Posture | Secure by default: every limit is active, finite, and generous for the reference machine | A default that is tighter than a normal host handles cripples the product; a default that is off protects nobody |
| Reference machine | 8 logical processors and 16 GB of memory | The machine the defaults are sized for; the maintainer named these two values. A person who needs more changes the setting |
| Defaults | One fixed number per limit, inside its hard range, chosen for the reference machine. No default is read from the memory or the processors of the machine at run time | A fixed number is testable and explainable; the user sees the same default on every machine |
| Per-item limits | At least 4× the largest item of ordinary work | An ordinary large item never hits the limit; a hostile one is still bounded |
| Table sizes and durations | At least 10× the ordinary value | These vary more between hosts and workloads than the size of one item |
| Change | Every front end may change every limit: the settings file, `ni settings set`, and `--set`; the definition makes no distinction by origin | One mechanism and no per-limit exceptions; the user decides |
| `off` | Allowed for every limit, including the protection of the stack: every definition keeps `allowOff = true` | Switching a protection off is the user's decision; `LimitTexts.OffEffect` states the risk. `0` never means off. The library can refuse `off` per definition; NetworkInspector does not use that |
| Read-only | No limit of NetworkInspector is read-only | Every limit is a user decision; the flag exists in the library for other applications |
| Texts | Seven per limit: title, description, reason, benefit, smaller values with an example, larger values with an example, effect of `off` | A user can decide only with the reason and the consequences in front of them |
| Key | `group.lowerCamelName`, group in lower case, no unit word at the end | The unit belongs to the value, so a changed unit never makes a key lie |
| Value grammar | A whole number with an optional word of the limit's unit, or `off`; every ambiguous form is refused with a suggestion | The same text would otherwise mean different amounts in different tools. The unit model: [`limit-units.md`](limit-units.md) |
| Hit | One sentence with the measured value, the limit, the key, and `ni settings set <key> <value>` or `--set <key>=<value>` | One shape for every limit; never truncate, drop, or clamp silently |
| Constants | Only a format fact, internal tuning, or a display rule, each with its reason at the constant | Everything else is a user decision |

**Rejected:**
- Constants only: invisible and unchangeable; a user whose legitimate file hits the bound has no way out.
- A long option or attribute per limit: each limit would invent its own spelling, help, and message.
- A warning zone between a recommended and an allowed range: two ranges per limit and a state nobody can explain; one hard range
  and `off` are enough.
- Defaults derived from the memory and the processors of the machine (a share with a minimum and a maximum, a function of the
  machine) with a memory budget over all shares: a rule that is hard to test and to explain, and a default that differs from
  machine to machine. The maintainer retired it; a fixed number for a stated reference machine is enough.
- Access control by origin (a remote client may not change a limit that the local user may): not decided here. The conflict
  with the rule of the workflow kit that a ceiling protecting other users stays out of end-user reach is accepted: the
  application decides, and NetworkInspector is a single-user tool. Residual risk: a local agent peer that may change a setting
  may also switch a protection off. Mitigation: access control per front end is decided separately, and the mechanism needs no
  change for it.

**Consequences:** A new limit follows the rules of [`custom_instructions.md`](../../custom_instructions.md), which also say where
it is declared. A change of a number in this record is a change of the instructions and this record together. The disk size and the number of instances that earlier descriptions of the reference machine named are not
part of it; the limits audit may add them back.

**Enforced in:** [`NetworkInspector.Core/Limits/CoreLimitPolicy.cs`](../../NetworkInspector.Core/Limits/CoreLimitPolicy.cs) (the
hit sentence) and [`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs) (the texts, the
key grammar, the hard range, and a default inside the range are checked when a definition is built).
