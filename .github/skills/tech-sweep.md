# Perspective Sweep

Load on `/plan` Stage 2, `/review`, and from `workflow-council.md`. Short multi-view pass by the same agent (no subagent, no file).

## Views

Use these exact names; write **Skeptic first**:

| View | Ask | Do |
|------|-----|----|
| Skeptic | What kills this? | Assume failure; find fatal flaws; dumbest caller mistake + worst abuse/STRIDE; limits too tight or too loose (§4.2); distrust tests, docs, green paths |
| Problem-First | Right problem? | Strip solution; rebuild problem; call out wrong questions |
| Upside | What extra value sits in scope? | In-scope gains only; no new product, dependency, or scope |
| Outsider | Would a first-time user get this? | Drop insider context; flag jargon, opaque names, missing first-caller steps |
| Builder | What is the first concrete step? | Prove shippability; name first command, plan step, or `Verify` |

## Run

Write 2–5 bullets per view (cite path + symbol for code facts; re-run empty rows). Classify each bullet (`not Decision class` → **Act**):

| Class | Goes to |
|-------|---------|
| **Ask** | Decision-class user fact (Section 4.16) → Grill Me |
| **Council candidate** | ≥ 2 valid options, high error cost → Decision Loop |
| **Act** | Plan constraint or review finding |

Review overlays: `workflow-review.md` § Skeptic, § Outsider.

```markdown
## Perspective Sweep
| View | Caught |
|------|--------|
| Skeptic | |
| Problem-First | |
| Upside | |
| Outsider | |
| Builder | |

**Ask:** … | none
**Council candidates:** … | none
```

`/plan` runs all 5 rows; `/review` keeps **Skeptic and Outsider only** (omit **Ask** and **Council candidates**).
