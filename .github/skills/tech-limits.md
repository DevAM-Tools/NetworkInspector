# Limits

Load when a trust-boundary limit is in scope (Section 4.2): any size, count, depth, time, or retention bound on input, memory, CPU, or disk. Record project choices in `custom_instructions.md` or an ADR.

## Principles

- Agree every limit with the user (under `/evolve`, via Spec delta); never invent a silent default (Section 4.2).
- Tie each limit to the threat it stops (exhaustion, amplification, abuse). Never cap arbitrarily below what unknown hosts can handle; prefer streaming over buffering (Section 4.4).
- Make a bound **constant** only for format/protocol/type facts; make host-, data-, deployment-, or risk-dependent bounds **configurable**.
- For configurable limits, record storage location, who may change it (code, operator, end user), default, and allowed range; validate as external input. Keep multi-user/system ceilings out of end-user reach.
- Label **posture** per limit: **secure by default** (tight default, opt-in loosening; use for untrusted/remote/multi-user input) or **open by default** (loose default, opt-in tightening; mark in docs and next to setting) with rationale.
- Record in the plan and at the definition comment: value/range · threat · constant vs configurable (where, who) · posture + why.

```text
Threat: hostile file exhausts memory. Secure by default: untrusted senders.
End user may set 1 MB–available RAM in Settings. Rejected: fixed constant (cripples large hosts).
Residual risk: near-RAM values can stall the app; setting warns about it.
```

## Mechanism

- ❗ Declare every limit once: settings, CLI options, fields, help, hit text, and UI all read that single declaration. A bare constant/option/attribute at a trust boundary is a defect.
- ❗ Give every limit a hard range and a distinct `off` state (`0` never means `off`); document what `off` risks.
- Give every limit seven user-readable texts (title, description, reason, benefit, smaller-values example with number, larger-values example with number, `off` effect) plus unit, allowed range, and default; fail construction if incomplete or inconsistent.
- Size each default as a fixed number for the project's reference machine — never probe host RAM/CPU at runtime.
- Expose every limit as an application setting (front ends allowed to edit are a project choice).
- Report hits as expected failures in one sentence: measured value, active limit + unit, key, and app-supplied change hint. Reject out-of-range configured values naming the allowed range. Never truncate, drop, or clamp silently (Section 4.2).
- Store only overridden values (precedence: one-run override → stored → default); ignore stored values rejected by a newer declaration with a visible warning.
- Accept closed value grammar: whole number + optional family unit, or `off`; reject ambiguous values with a suggestion; check overflow.
- Keep hot paths free: read effective ceiling once per decision into a local variable.
- Make problem-reporting parameters required or return problems (never an optional callback callers can ignore).

## Decisions of the project

Use defaults when neither `custom_instructions.md` nor an ADR overrides:

| Decision | Default |
|----------|---------|
| Posture | Secure by default (active, finite, never tighter than host handles) |
| Reference machine & workload | Project names before sizing defaults |
| Safety margins (items, tables, durations) | Project names |
| Editable front ends | Settings file + CLI |
| Offer `off` | Yes |
| Key & text style | Project names |
| Register home | Tracked doc (never git-ignored) |

## Audit and register

- Run audits via `/review` when scope names it: classify every trust-boundary bound into one tracked register per project/area (columns: `location · bound today · class · decision · key · default + origin · range · unit`). Audit deltas after each release.
- Treat a bound as a limit if unsure or if any holds: value depends on machine/data/trust level, causes waits, retains data, or trades user resources.

| Class | Meaning | Decision |
|-------|---------|----------|
| `INPUT` | Guards untrusted input (size, count, depth, rate, amplification) | Limit |
| `RESOURCE` | Budgets memory, CPU, disk, threads | Limit |
| `TIME` | Waits on external work | Limit (duration) |
| `RETENTION` | Keeps history, logs, recent items | Limit |
| `FACT` | Format, protocol, type, OS, or library fact | Constant + reason comment |
| `TUNE` | Internal tuning with unchanged results | Constant + reason comment |
| `PRESENT` | Display rule with full value still reachable | Constant + reason comment |
| `UNBOUNDED` | Unbounded trust-boundary input | Limit, or recorded no-limit rationale |
| `ARTIFICIAL` | Bound without format fact or threat | Remove, or reclassify with reason |

## Tests

- Test every limit: at limit (accepted), limit + 1 (refused; hit sentence names key, value, limit), `off` (if offered), default, and out-of-range configured value (rejected naming range).
- Test every catalog: all declarations valid, all keys unique.

## Reference implementations

- **C#:** NuGet `NetworkInspector.Limits` (declaration, value, live holder, unit parts, hit sentence, duplicate check) + `NetworkInspector.Settings` (storage).
- **Rust / Python:** none yet; implement in `tech-rust.md` / `tech-python.md` idioms.
