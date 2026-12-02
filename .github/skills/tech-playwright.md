# Playwright (web UI test and debug)

Load when a web UI is in scope (Blazor, HTML, CSS, `*.spec.ts`), when **planning** a product web UI before files exist, or when verifying HTML illustrations. Case design: `tech-test.md`; product UI: `tech-web.md` (not illustrations); Blazor components: `tech-blazor.md`; C# runner: `tech-tunit.md`.

## Role & Runner

- Use Playwright for observable browser journeys and UI debugging (failed `Verify` → Playwright before redesign, Section 4.15) — never smoke-only, and never for component-logic tests (bUnit).
- For illustrations, run at create time and `/review` full mode only (`workflow-illustrate.md`); never ship Playwright, `package.json`, or specs in illustration zips.
- ❗ Never use `npx`. Add Playwright permanently via the New Dependency Protocol (Section 4.7; never `npm init` silently), then run the stack CLI:

| Stack | Install (after approval) | Run tests | Extra browser install |
|-------|--------------------------|-----------|------------------------|
| **.NET / Blazor** | `TUnit` + `TUnit.Playwright` in `{App}.UiTest` (`tech-tunit.md` § Scope & Framework) | `dotnet test --project path/App.UiTest/App.UiTest.csproj -c Release` | Default: system browser. Bundled: see Commands |
| **Python** | `playwright`, `pytest-playwright` | `uv run pytest tests/e2e/` | Default: system via `conftest.py`. Bundled: `uv run playwright install chromium` |
| **Node / TS** (`*.spec.ts`) | `@playwright/test` devDependency in approved `package.json` | `pnpm exec playwright test` / `npm exec` / approved script | Default: system via `playwright.config.ts`. Bundled: `pnpm exec playwright install chromium` |
| **Rust** | Approved sidecar (Python or Node); `playwright-rust` only if approved | Sidecar CLI | Sidecar rule |

In .NET, inherit a `JourneyTest` base (or `PageTest` with shared launch options); add Node Playwright to a .NET UI only if requested.

## Browser selection

❗ Default to the **installed system browser** via a Playwright channel (no bundled Chromium download on normal dev machines). Keep engine `chromium`, set `Channel` or `ExecutablePath` on launch options, and surface launch errors without silent fallback (Section 4.1):

| Variable | Value | Behavior |
|----------|-------|----------|
| `PLAYWRIGHT_BROWSER_EXECUTABLE` | executable path | Wins over channel (IT-approved Chromium-based browser; no download) |
| `PLAYWRIGHT_BROWSER_CHANNEL` | unset / `system` | `msedge` (Windows), `chrome` (Linux x64 / macOS), bundled Chromium (Linux ARM64) |
| | `msedge`, `chrome`, `msedge-beta`, … | Named Playwright channel |
| | `bundled` / `chromium` | Playwright-managed Chromium (requires stack install once) |
| `PLAYWRIGHT_BROWSERS_PATH` | shared path (`%LOCALAPPDATA%\ms-playwright` / `~/.cache/ms-playwright`) | Reuses one bundled download across repos |

### Managed (enterprise) browsers

Group Policy / MDM (`edge://policy`, `chrome://policy`) may block automation (immediate exit/timeout). ❗ Never bypass browser policy (no launchers, batch files, switches, registry/profile edits, or portable copies). Use in order and record chosen option in README:
1. Another unrestricted installed channel (`PLAYWRIGHT_BROWSER_CHANNEL=chrome`).
2. An IT-approved browser via `PLAYWRIGHT_BROWSER_EXECUTABLE`.
3. `PLAYWRIGHT_BROWSER_CHANNEL=bundled` + shared `PLAYWRIGHT_BROWSERS_PATH` (CI headless: `install --only-shell` on Playwright ≥ 1.49).
4. Request an IT test-automation exception.

### Launch options per stack

**.NET** (`{App}.UiTest/PlaywrightBrowserSettings.cs`):
```csharp
/// <summary>Builds Playwright launch options from PLAYWRIGHT_BROWSER_EXECUTABLE/CHANNEL. Stateless.</summary>
internal static class PlaywrightBrowserSettings
{
    public static BrowserTypeLaunchOptions CreateLaunchOptions()
    {
        string? exe = Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSER_EXECUTABLE");
        if (!string.IsNullOrWhiteSpace(exe))
        {
            return new() { ExecutablePath = exe };
        }

        string req = Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSER_CHANNEL") ?? "system";
        string? channel = req switch
        {
            "bundled" or "chromium" => null,
            "system" when OperatingSystem.IsLinux() && RuntimeInformation.OSArchitecture == Architecture.Arm64 => null,
            "system" when OperatingSystem.IsWindows() => "msedge",
            "system" => "chrome",
            _ => req,
        };
        return new() { Channel = channel };
    }
}
```

**Node** (`playwright.config.ts`):
```ts
import { defineConfig } from "@playwright/test";
const executablePath = process.env.PLAYWRIGHT_BROWSER_EXECUTABLE || undefined;
const req = process.env.PLAYWRIGHT_BROWSER_CHANNEL ?? "system";
const sysChannel = process.platform === "win32" ? "msedge"
  : (process.platform === "linux" && process.arch === "arm64") ? undefined : "chrome";
const channel = (executablePath || req === "bundled" || req === "chromium") ? undefined
  : (req === "system" ? sysChannel : req);
export default defineConfig({ use: { launchOptions: { executablePath, channel } } });
```

**Python** (`tests/e2e/conftest.py`):
```python
import os, platform, sys, pytest

@pytest.fixture(scope="session")
def browser_type_launch_args(browser_type_launch_args: dict[str, object]) -> dict[str, object]:
    if exe := os.environ.get("PLAYWRIGHT_BROWSER_EXECUTABLE"):
        return {**browser_type_launch_args, "executable_path": exe}
    if "channel" in browser_type_launch_args and "PLAYWRIGHT_BROWSER_CHANNEL" not in os.environ:
        return browser_type_launch_args  # CLI --browser-channel wins over default
    req = os.environ.get("PLAYWRIGHT_BROWSER_CHANNEL", "system")
    if req in ("bundled", "chromium"):
        return browser_type_launch_args
    if req != "system":
        return {**browser_type_launch_args, "channel": req}
    if sys.platform == "linux" and platform.machine() in ("aarch64", "arm64"):
        return browser_type_launch_args
    return {**browser_type_launch_args, "channel": "msedge" if sys.platform == "win32" else "chrome"}
```

## Integrated browser & IDE debug

Use **Playwright Test for VS Code** (`ms-playwright.playwright`) only for headed Node/TS suites (never for .NET `{App}.UiTest`, which uses `PWDEBUG=1`, IDE runner, or traces).

Use the integrated browser on running UIs during implement, verify, and debug (Section 4.8; does not replace Playwright journeys). Without one, say so once and use headless traces (headed only when asked to watch):

| Tool | Browser |
|------|---------|
| Cursor | Agent Browser (navigate, click, type, fill, read, screenshot, console, network) |
| VS Code (Copilot) | Integrated Browser (`workbench.browser.enableChatTools`) |
| Claude Code desktop app | Browser pane |
| Claude Code CLI / VS Code ext | Claude in Chrome tools when connected |
| Google Antigravity VS Code ext / IDE / CLI | `/browser` (Chrome DevTools MCP on local Chrome) |
| Google Antigravity App | Built-in `browser` subagent (structured actions, no in-page JS) |
| OpenAI Codex (VS Code ext) | None built in (use headless trace) |

## Host safety

Follow `tech-test.md` § Resource budget (new context per test, app once per run with tree kill, ≤ 4 browsers):
- ❗ Run headless in agent runs, `Verify`, and default runs. Never commit `Headless = false`, `headless: false`, `SlowMo`, or `--headed` in code, config, or default docs (use `PWDEBUG`/`--debug`/`--headed` only when a person asks to watch).
- Cap parallel journeys: .NET `[assembly: ParallelLimiter<HostProcessLimit>]` (`tech-tunit.md`) · Node `workers: "50%"` (max 4) · Python `-n` (`tech-pytest.md`).
- Send downloads to temp dir; select files via `SetInputFiles` / `set_input_files` (never OS file dialogs).

## Commands

Run change-covering journeys; run full UI project for cross-cutting UI changes or final verification (`tech-test.md`).
Env syntax: Unix `VAR=val cmd` · PowerShell `$env:VAR = "val"; cmd` (never write a `.ps1` wrapper). Shared cache: `$HOME/.cache/ms-playwright` (Unix) · `$env:LOCALAPPDATA\ms-playwright` (Windows).

**.NET UI tests (TUnit)** (filter syntax & exit-8 check: `tech-tunit.md` § Commands):
```bash
dotnet build path/App.UiTest/App.UiTest.csproj -c Release
dotnet test --project path/App.UiTest/App.UiTest.csproj -c Release --treenode-filter "/*/*/HomePageLoads/*"
PWDEBUG=1 dotnet test --project path/App.UiTest/App.UiTest.csproj -c Release --treenode-filter "/*/*/HomePageLoads/*"  # headed only if asked
PLAYWRIGHT_BROWSER_CHANNEL=chrome dotnet test --project path/App.UiTest/App.UiTest.csproj -c Release
PLAYWRIGHT_BROWSER_EXECUTABLE=/opt/approved-browser/browser dotnet test --project path/App.UiTest/App.UiTest.csproj -c Release
# Bundled Chromium only (vendor playwright.ps1 exempt per §4.7; needs pwsh after Release build):
PLAYWRIGHT_BROWSERS_PATH="$HOME/.cache/ms-playwright" pwsh path/App.UiTest/bin/Release/net10.0/playwright.ps1 install chromium
PLAYWRIGHT_BROWSER_CHANNEL=bundled dotnet test --project path/App.UiTest/App.UiTest.csproj -c Release
```

```csharp
public abstract class JourneyTest : PageTest
{
    protected JourneyTest() : base(PlaywrightBrowserSettings.CreateLaunchOptions()) { }
    public override string BrowserName => "chromium";
}
public sealed class HomePageLoads : JourneyTest
{
    [Test]
    public async Task ExportHeadingIsVisible()
    {
        await Page.SetViewportSizeAsync(320, 568);
        await Page.GotoAsync(url);
        await Assert.That(await Page.GetByRole(AriaRole.Heading, new() { Name = "Export" }).IsVisibleAsync()).IsTrue();
    }
}
```

**Python** (`--browser-channel` also works; without `uv`, use declared runner):
```bash
uv run pytest tests/e2e/test_export.py -v
uv run pytest tests/e2e/test_export.py --headed --slowmo=500  # only if asked
PLAYWRIGHT_BROWSER_CHANNEL=chrome uv run pytest tests/e2e/test_export.py -v
PLAYWRIGHT_BROWSER_CHANNEL=bundled uv run playwright install chromium && PLAYWRIGHT_BROWSER_CHANNEL=bundled uv run pytest tests/e2e/test_export.py -v
```

**Node / TypeScript** (or `npm exec` / approved `package.json` script):
```bash
pnpm exec playwright test --project=chromium e2e/export.spec.ts
pnpm exec playwright test --debug e2e/export.spec.ts  # only if asked
pnpm exec playwright show-trace test-results/.../trace.zip
pnpm exec playwright screenshot --viewport-size=375,667 file:///ABS/illustrations/slug/index.html
PLAYWRIGHT_BROWSER_CHANNEL=chrome pnpm exec playwright test
```

Common misses: wrong cwd; `bundled` without browser install; missing branded browser on CI (use `bundled`); enterprise browser policy; hitting Debug URL instead of running app.

## Specs

- Write one journey per spec/class (`feature_scenario.spec.ts` / C# PascalCase). Assert observable UI for every concrete UI requirement/card (never stop at smoke tests). Trace on failure; wait on locators (never `waitForTimeout`). Seed data in-process or via test hook.
- **Viewports & overflow:** run across `tech-web.md` § Breakpoints viewports; assert `document.documentElement.scrollWidth <= window.innerWidth`, no visible element with `scrollWidth > clientWidth` (except scroll regions / ellipsis+tooltip), and tables rendering as cards below container width.
- **Finger targets:** run phone with `hasTouch: true` (Chromium: + `isMobile: true`), assert `matchMedia("(pointer: coarse)").matches` first, then assert hit boxes ≥ `40 × 40` CSS px (full-width list rows ≥ `36 px` high).
- **Tooltips** (once per shared component, once per custom tooltip): hover → visible → move onto tooltip → still visible → move outside both → hidden; focus → visible → `Escape` → hidden → focus → `Tab` → hidden (use auto-waiting `toBeVisible()`/`toBeHidden()`).
- **Color tokens:** walk every dark-theme token via `getComputedStyle(document.documentElement).getPropertyValue(...)` against its paired surface checking all `tech-web.md` § Visual language bounds (never sample).

```ts
// Wrong: await page.waitForTimeout(1000);
// Right:
await expect(page.getByRole("heading", { name: "Export" })).toBeVisible();
```
