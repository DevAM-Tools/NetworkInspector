# Flet UI Rules (Python)

Load when `flet` is in `pyproject.toml`, Python files import `flet`, or planning a Flet desktop/web/mobile UI. Extends `tech-python.md`, `tech-web.md` (visual language, breakpoints, density, a11y), `tech-test.md`, `tech-pytest.md`, `tech-playwright.md`, and `tech-agent-access.md`.

## Version & Entry Point (Flet 1.x)

Target Flet `1.x` (lockstep versions across `flet` and `flet-*` extensions; add via Section 4.7). Never mix legacy `0.28` APIs into new code:

| Wrong (legacy 0.28) | Use instead (Flet 1.x) |
|---------------------|------------------------|
| `ft.app(target=main)` / `ft.app_async(...)` | `ft.run(main)` / `ft.run_async(main)` |
| `ft.colors.RED` / `ft.icons.ADD` | `ft.Colors.RED` / `ft.Icons.ADD` |
| `ft.ElevatedButton(text="Save")` | `ft.Button(content="Save")` |
| `page.overlay.append(ft.FilePicker(...))` | Flet services (`ft.FilePicker`, `ft.SharedPreferences`, …) |
| Manual `page.dialog = ...; page.update()` | Declarative `ft.use_dialog(...)` or `page.show_dialog(...)` |

## Architecture & Components

- Keep all domain logic, validation, persistence, and I/O in UI-independent Python modules (`tech-agent-access.md`); Flet views only render state and forward intents. Give every desktop/local Flet app a local CLI (`--json`) over the same application layer unless waived (`REQ-AGENT-NONE`).
- Prefer declarative `@ft.component` functions (`ft.use_state`, `ft.use_dialog`, `page.render(App)`) or typed `@ft.control` dataclasses over giant imperative `main(page)` builders.
- Organize by feature (`views/`, `components/`, `state/`); move controls to `shared/` only when ≥ 2 features use them.
- Assign stable `key="..."` values to dynamic list items and controls targeted by tests.

```python
import flet as ft


@ft.component
def counter_view() -> ft.Control:
    """Render counter value and increment button."""
    count, set_count = ft.use_state(0)
    return ft.Row(
        controls=[
            ft.Text(f"Count: {count}", key="counter_value"),
            ft.Button(content="Increment", key="increment_btn", on_click=lambda _: set_count(count + 1)),
        ]
    )


def main(page: ft.Page) -> None:
    """Bootstrap the Flet page with dark theme and root component."""
    page.theme_mode = ft.ThemeMode.DARK
    page.render(counter_view)


if __name__ == "__main__":
    ft.run(main)
```

## Event Loop, Async & State

- ❗ Never run blocking I/O, `time.sleep`, sync HTTP/DB calls, or heavy CPU work inside Flet 1.x event handlers — Flet 1.x runs on a single `asyncio` event loop, so blocking stalls the entire UI. Use `async def` handlers with async libraries or offload via `await asyncio.to_thread(...)` (`tech-python.md` § Async & Thread safety).
- ❗ Never store per-user UI state in module-level globals (cross-user data leak in multi-user web deployments); keep session state in `page.session` or page-scoped state objects/hooks.
- Pass callables to event props — never invoke the handler eagerly during build:

```python
# Wrong: calls delete_item immediately on render and passes its return value
ft.IconButton(icon=ft.Icons.DELETE, on_click=delete_item(item_id))

# Right: bind lazily and by value (safe inside loops; satisfies Ruff B023)
ft.IconButton(icon=ft.Icons.DELETE, tooltip="Delete", on_click=lambda _, target_id=item_id: delete_item(target_id))
```

- Avoid imperative `page.update()` inside loops: mutate state once (or batch control updates) and update the narrowest control (`control.update()`), or rely on declarative state hooks.

## Visual Language, Layout & Performance

- Follow Section 4.8 and `tech-web.md`: default to a compact, low-glare dark-gray theme (`page.theme_mode = ft.ThemeMode.DARK`; Flet 1.1+ provides neutral dark surfaces by default — set `surfaces=ft.ThemeSurfaces.TONAL` only if requested). Add a light theme only on request with an explicit switcher.
- Centralize colors, typography, and spacing in one `theme.py` module (`ft.Theme` / `ft.ColorScheme` / semantic constants matching `tech-web.md` § Visual language contrast and saturation bounds); never scatter literal hex colors across controls.
- Design phone-first from 320 px (`ft.ResponsiveRow`, `ft.SafeArea`, `page.on_resize` using `tech-web.md` § Breakpoints). Never allow unintended horizontal overflow (`expand=True`, wrapping text, card layouts on narrow viewports).
- Use virtualized `ft.ListView` or `ft.GridView` (with `item_extent` where fixed-height) for long or dynamic lists — never append hundreds of controls to an unvirtualized `ft.Column` or `ft.Row`.
- Keep icon buttons paired with `tooltip` and clear accessible names (`ft.Semantics` / `semantics_label`), support keyboard navigation and `Escape` dismissal on dialogs/overlays, and never convey state by color alone.

## Security & Limits

- Treat every `ft.TextField` value, URL route/query parameter, and uploaded file as untrusted input (Section 4.2, `tech-limits.md`): validate types, lengths, ranges, and paths in the application layer before acting.
- For web file uploads (`ft.FilePicker`), configure an explicit `upload_dir`, load `FLET_SECRET_KEY` from environment/secret store (never hardcode or log it), enforce file-size and file-count limits (`tech-limits.md`), and validate destination paths stay inside the root (`tech-python.md` § Integer arithmetic & Security).
- Never trust client-side disabled buttons or hidden routes for authorization; enforce authz inside application services.

## Testing & Host Safety

Follow `tech-test.md` (Two layers, Code tests, Host safety) and `tech-pytest.md`:

| Layer | Runner & Scope | Host effect |
|-------|----------------|-------------|
| Domain / app services / state models | `uv run pytest` (pure Python, ≤ 100 ms, fake adapters for `FilePicker`/clipboard/clock) | Contained (default) |
| Web UI journeys | Headless Playwright (`tech-playwright.md`) against `ft.AppView.WEB_BROWSER` on an OS-picked loopback port (one server per session, timeout + tree kill) | Contained (default) |
| Native `flet test` (`flet.testing.FletTestApp` / `Tester`) | `await tester.pump_and_settle()`, `find_by_key`, `find_by_text`, `tap`, `enter_text` | Mark `@pytest.mark.host` (`tech-pytest.md` § Markers) if launching a visible desktop window or heavy build (Section 4.5) |

- Never launch a visible desktop Flet window in default `pytest` runs or `Verify` without Host approval (`tech-test.md` § Host safety).
- Keep `tests/` as a sibling of `src/` so test files are excluded from `flet build` packages; set `asyncio_mode = "auto"` in `pyproject.toml` when using async Flet tests.

## Commands

```bash
uv run flet run src/main.py            # local desktop preview (interactive only)
uv run flet run --web src/main.py      # web preview / Playwright target
uv run ruff check . && uv run pyright  # lint and strict typing (tech-python.md)
uv run pytest -q                       # Contained unit/web suites (tech-pytest.md)
uv run flet test -- -m host            # opt-in host-approved Flet integration suite (requires Flutter SDK)
uv run flet build <target>             # release packaging (windows, macos, linux, web)
```
