# Claude Code bootstrap

Rules live only under `.github/`.

@.github/copilot-instructions.md

Read and apply `custom_instructions.md` at repo root if present (Section 1; missing is not an error).

## Workflow entry & tool mapping

- Shared pointers live in [`.claude/skills/`](.claude/skills/) (`<name>/SKILL.md` → `.github/skills/`).
- Invoke workflows by skill name (`/workflow-plan`, `/workflow-review`, … per Section 6) or natural language (`/plan` and `/review` are built-in Claude Code commands; `/workflow-*` always reaches the repo workflow).
- Run Tech Load (Section 3) using `Read`. Subagents (Section 4.14, `workflow-evolve.md` § Builder) use `Agent`.
- Apply Section 4.11 (Git read-only) to every Bash/PowerShell call and Section 4.7 to commands/scripts.
- Integrated browser (Section 4.8): desktop app browser pane, or Claude in Chrome tools in CLI/VS Code when connected; else say so once and use headless traces (`tech-playwright.md`).
