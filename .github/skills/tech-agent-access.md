# Agent Access

Load when planning or changing an application's public surface: UI features, CLI, REST, MCP, or library API (Section 4.18).

## Decide once per product

- Give every application an agent surface unless waived with a reason (`REQ-AGENT-NONE`, proposed in `/requirements`, confirmed at Gate A); record the surface or waiver in a decision record.
- Keep all domain operations in a UI-independent application layer (no business rules in pages, components, or handlers).
- Build one surface first; add another only when a requirement needs it.

| Product | First surface | Add when |
|---------|---------------|----------|
| Library | Public API + `docs/agents.md` | — |
| CLI / local tool | CLI with `--json` | MCP if agent has no shell |
| Web app / service | REST with OpenAPI | CLI or MCP for real-time/session/workflow tools |
| Desktop / local UI | Local CLI over application layer | Local MCP (stdio) if no shell |

- Keep MCP as a thin adapter over the application layer (zero business logic). Maintain UI parity (or record exception) via `TEST-AGENT-…` cards.

## Contract of every surface

| Property | Rule |
|----------|------|
| Output | Machine-readable (`--json` on CLI), stable field names, deterministic order |
| Errors | Stable code, what failed, how to fix (range/example); no stack trace |
| Exit | CLI: `0` ok · `1` error · `2` usage; REST: proper HTTP status |
| Non-interactive | Never prompt; offer `--yes` and `--dry-run` for writes |
| Retry | Idempotent writes or idempotency key |
| Volume | Pagination, filter, `limit` defaults; report truncation (Section 4.2) |
| Signal | Return names beside IDs; concise by default, opt-in `detail` |
| Long work | Return handle + status operation |
| Version | Version contract; breaking change = Decision class (Section 4.16) |

## Discoverability

- Provide complete CLI `--help` (every option + 1 example/command) and publish OpenAPI with services.
- Write `docs/agents.md` (≤ 1 screen): capabilities, auth, three worked calls + expected output.
- Name parameters unambiguously (`user_id`, not `user`), describe tools for a newcomer, and group into few task-oriented namespaced tools (`export_create`, `export_list`) rather than one per endpoint.

## Security

- ❗ Treat agents as untrusted callers (enforce full auth/authz, least privilege, scoped tokens) and returned data as untrusted input to the reading agent (never place stored user content where it reads as instructions).
- ❗ Require an explicit confirm parameter, dry run, and audit log for destructive operations.
- Remote MCP: OAuth, no token passthrough. Local MCP/HTTP: bind loopback and verify `Origin`. Apply `tech-limits.md` for rate/size limits.

## Tests

- Test output shape, every error code, and exit/status codes per surface.
- Execute the three `docs/agents.md` calls in automated tests.
- Never assert full help text; assert each option appears.
