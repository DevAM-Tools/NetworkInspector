# Commit-Message Workflow

Load on `/commit-message`, `/commit_message`, or a commit-message request for a named scope. Apply `copilot-instructions.md` (skip Tech Load per § Boundaries).

**Purpose:** Write one paste-ready English commit message specific enough to use without opening the diff (named outcomes, before/after behavior, example per usage surface). Update `CHANGELOG.md` on release or request.

**Boundaries:**
- Skip Tech Load; never edit production code.
- Overwrite `commit_message.md` at repo root (user path overrides); edit `CHANGELOG.md` only in Stage 5.
- Keep git read-only (Section 4.11): never stage, commit, or push.
- ❗ Rewrite any slogan: if a reader cannot tell what to type, call, or expect, the message is incomplete.

## Stages

1. Resolve Scope → 2. Gather Evidence → 3. Grill Me → 4. Write Message → 5. Changelog (if in scope).

## Stage 1 — Resolve Scope

Use the user's named bound (e.g. staged changes, plan, review, release). Missing, multiple, or ambiguous scope → Stage 3 (never pick a default). Keep one message per bound; split vs merge unrelated concerns in Stage 3.

## Stage 2 — Gather Evidence

Inspect only the named scope (artifacts, tree, conversation, or VCS view — never assume VCS). Read named plans/requirements in full (Section 1). Empty evidence → Stage 3 (no placeholder).

Extract a **detail list** before writing:
- Affected audience (end user, operator, caller, contributor) and what they can now do or no longer get wrong.
- Exact **names**: commands, flags, types, error codes, workflow triggers, config keys, public contracts.
- **Before → after** observable behavior, one **example** per usage surface, and any breaking edges.

Follow this skill's shape; never mimic existing repo commit messages.
- **Plan scope:** delivered outcomes only (ignore `⬜`).
- **Review scope:** resulting effect of applied fixes, not finding IDs.
- **Release scope:** user- and contributor-facing effects since the prior changelog heading.

## Stage 3 — Grill Me

Ask all unresolved ambiguities in one round using Section 4.16 form (`**Source:** Commit-message`); never re-ask or guess. Trigger when scope/evidence/purpose/type is unclear (never default to `chore`), multiple types or unrelated themes mix, audience or breaking status is unclear, or changelog need is unclear (skip changelog ask if user said "release" or "no changelog").

Never Grill Me to shorten a message; rich evidence requires rich content.

## Stage 4 — Write Message

Overwrite `commit_message.md` (raw message only: no wrapper title, YAML, or label; trailing newline; English; wrap body ~72 chars except URLs and fenced examples).

### Type (closed set)

Use exactly one lowercase type + optional `!` (breaking) + `: ` + subject. Never invent types (`style`, `ci`, `build`) or add parenthetical scopes (`feat(cli):`).

| Type | When |
|------|------|
| `feat` | New capability for end user or contributor |
| `fix` | Wrong behavior becomes correct |
| `perf` | Same behavior, faster or fewer allocations |
| `docs` | Documentation only |
| `refactor` | Internal shape only, same behavior |
| `test` | Test capability (not "N tests passed") |
| `chore` | Last resort: tooling/workflow with no user-facing outcome |

### Specificity

Ensure a reader who did not see the diff can run the new command, call the new API, follow the new rule, or avoid the old footgun: name exact surfaces (never "the workflow"), state observable before/after, and include a short example per usage surface (typo/comment-only may skip examples).

### Shape

```text
{type}: {subject}

{purpose}

{block…}

{breaking footer, if any}
```

1. **Subject:** `{type}: ` + imperative present-tense outcome, no trailing period, soft 50 chars after `: `, hard 72 chars total (`feat: updates` / `fix: bug` invalid).
2. **Purpose:** 3–6 sentences after blank line (audience, what is now true, what stopped, pointer to first example — never one slogan).
3. **Blocks (default on; skip only for a single behavior fully covered in Purpose):** one `## {Theme}` block per theme (never `#`; blank line before/after; never per file/hunk), product/end-user blocks before contributor/workflow blocks, with concrete bullets/prose and a fenced example per usage surface.
4. **Examples:** show the caller/operator view (`dotnet-trace collect …`, `TryPair(..., out PairError error)`, `/requirements` then `/plan`); never paste patches or whole files.
5. **Breaking:** add `!` before `:` on line 1, plus trailing `BREAKING CHANGE: ` footer naming what breaks, old call, and replacement (no issue trailers).

### Voice & Ban list

Write from the affected user/caller/operator seat ("you", "callers", "operators"). Name internals only when contributors are the audience and internals are the product.

**Ban list:** file/hunk lists, "N files changed", test counts/coverage/CI green, step/finding/issue/plan IDs, `Closes #…`, `Co-authored-by`, `feat(area):`, "this commit"/"changes include"/"updated X"/"addressed review", `WIP`, `misc`, nameless slogans, secrets/PII.

### Examples

Small (one behavior):
```text
feat: Let you rerun one TUnit test from the command line

You can rerun a single test without the rest of the project. You no
longer pass an xUnit filter the runner ignores.

    dotnet test --project path/Proj.Tests.csproj -c Release --treenode-filter "/*ParserTests/*"
```

Large (multi-theme blocks):
```text
feat: Let you capture requirements and review with five council views

You get structured requirements before planning and a five-view council
for high-stakes choices. You can freeze observable outcomes before a
plan exists and pressure-test architecture forks in one session.

## Requirements

Run `/requirements` (or capture obligations before `/plan` when none
exist). You get atomic `REQ-<AREA>-<TOPIC>` entries with observable
Done-when checks instead of "it builds". Attached lists are imported
verbatim instead of rewritten.

Example: "Export must fail closed on empty path" becomes
`REQ-EXPORT-FAIL-CLOSED` with Done-when: operator sees path-empty error
and no file.

## Review and council

`/review` runs scoped tests by default unless you request static-only
(`static review`, `code only`). `/council` writes all five views in one
session without spawning subagent advisors.
```

Breaking:
```text
feat!: Switch the TUnit filter to the platform flag

Pass `--treenode-filter` instead of `--filter`. Scripts still using the
xUnit flag run the whole suite and appear green for the wrong reason.

Old:
    dotnet test path/Proj.Tests.csproj --filter ParserTests

New:
    dotnet test --project path/Proj.Tests.csproj -c Release --treenode-filter "/*ParserTests/*"

BREAKING CHANGE: xUnit `--filter` is ignored by TUnit. Replace it with
`--treenode-filter`.
```

## Stage 5 — Changelog

Run only for release scope, explicit request, or Grill Me conclusion. Edit root `CHANGELOG.md` (user path overrides): newest heading first, grouped bullets, narrow tables, extend `## Unreleased` (or named `## {version}`; never invent versions or delete history), user-visible effects in commit-message voice, short Breaking subsection if needed.

```markdown
## Unreleased

### Agent workflow

- `/requirements` captures atomic `REQ-<AREA>-<TOPIC>` requirements before `/plan`
- `/council` writes all five views in one agent without subagent advisors
```

## Completion

Chat: subject line, artifact path, changelog path if Stage 5 ran (never paste body), plus status table:

| Item | Status |
|------|--------|
| Scope | {confirmed scope} |
| Type | {type}{! if breaking} |
| Artifact | `commit_message.md` |
| Changelog | `CHANGELOG.md` · skipped |
| Goal | Message complete / Blocked (Grill Me) |
