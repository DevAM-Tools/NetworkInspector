# Agent Instructions

Read and apply [`.github/copilot-instructions.md`](.github/copilot-instructions.md) in full before working in this repository. It defines the optional root `custom_instructions.md` overlay, the Tech Load Protocol (§3), quality contract (§4), and workflow router (§6).

## SSOT map

| Concern | Location |
|---------|----------|
| Always-on policy, quality contract, routers, terms | [`.github/copilot-instructions.md`](.github/copilot-instructions.md) |
| Optional repo overlay (skip if missing) | `custom_instructions.md` |
| Workflow stages | [`.github/skills/workflow-*.md`](.github/skills/) |
| Technology rules | [`.github/skills/tech-*.md`](.github/skills/) |
| Shared per-skill pointers (Claude, Cursor, Copilot, Antigravity) | [`.claude/skills/`](.claude/skills/) |
| Repository architecture | [`docs/architecture.md`](docs/architecture.md) |

## Tool entry points

- **Codex:** loads this file; [`$repo-workflow`](.agents/skills/repo-workflow/SKILL.md) routes through §3 and §6.
- **Google Antigravity:** loads this file + [`.agents/rules/copilot-ai-workflow.md`](.agents/rules/copilot-ai-workflow.md); [`.agents/skills.json`](.agents/skills.json) adds `.claude/skills/`.
- **Claude Code:** [`CLAUDE.md`](CLAUDE.md) imports `.github/copilot-instructions.md`.
- **Cursor:** [`.cursor/rules/copilot-ai-workflow.mdc`](.cursor/rules/copilot-ai-workflow.mdc) + [`.cursor/commands/`](.cursor/commands/).
- **GitHub Copilot:** `.github/copilot-instructions.md` + [`.github/prompts/`](.github/prompts/).

Usage per tool: [`README.md`](README.md). Update rules in `.github/` only.
