# Copilot AI Workflow (Google Antigravity)

Rules live only under `.github/`. Read and apply `.github/copilot-instructions.md` in full, plus `custom_instructions.md` at repo root if present (Section 1).

## Workflow entry & tool mapping

- `.agents/skills.json` loads all shared pointers from `.claude/skills/` (each points to `.github/skills/<name>.md`).
- Invoke workflows via `/workflow-*` (e.g. `/workflow-evolve`, `/workflow-plan`, `/workflow-review` per Section 6) or natural-language triggers.
- Run Tech Load (Section 3) via `read_file` (`view_file` in Antigravity IDE).
- Subagents (Section 4.14, `.github/skills/workflow-evolve.md` § Builder, `workflow-review.md` / `workflow-council.md` § Fresh context): `invoke_subagent` (`self`) / `define_subagent` (use `browser` only per `.github/skills/tech-playwright.md` § Integrated browser & IDE debug).
- Apply Section 4.11 (Git read-only) to every `run_command` call under all permission presets (Auto/Turbo included), and Section 4.7 to commands/scripts.
- Integrated browser (Section 4.8): `.github/skills/tech-playwright.md` § Integrated browser & IDE debug.
