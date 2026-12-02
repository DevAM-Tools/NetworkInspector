# Python Standards

Load when `*.py`, `pyproject.toml`, or `*.pyi` is in scope. Strictly typed Python mechanisms for Section 4 (section order matches `tech-csharp.md` and `tech-rust.md`).

## Language, Naming & Files

- Prefer Python **3.13** (`requires-python = ">=3.13"`; min 3.12; keep existing `requires-python` unless bumped in Grill Me). Use 3.12 syntax (`type` aliases, `def first[T](…)`, `class Box[T]`, `@override`, `Self`); use 3.13-only typing (`TypeIs`, `warnings.deprecated`, `ReadOnly`, type-param defaults) only on ≥ 3.13 (`typing_extensions` on 3.12 requires Section 4.7 approval).
- ❗ Annotate every function, method, parameter, return, and class attribute; ban `Any` and untyped `*args`/`**kwargs` on public boundaries without approval.
- `snake_case` functions/modules/vars; `PascalCase` classes/aliases; `UPPER_SNAKE_CASE` `Final` constants; `_` private prefix (no `__` unless real subclass clash); role-based names (no `data2`/`helper`/`util`).
- Keep one cohesive module per file, export public names via `__all__` in `__init__.py`, use absolute imports (ruff `I`), avoid import-time side effects.

## Style & Types

- Set Ruff `line-length = 120`; format with `ruff format`. Pass `encoding="utf-8"` explicitly (never process locale). Use `match` instead of `isinstance` ladders.
- ❗ Keep one callable exit per line; put conditional expression calling branches on separate lines.
- Cross public boundaries with `Protocol`, `TypedDict`, `Enum`, and `@dataclass(frozen=True, slots=True)` (never loose `dict`/`object`); return `tuple` for immutable sequences; accept `Sequence`/`Mapping`/`Iterable`, return concrete types.

## Errors and logging

| Situation | Form |
|-----------|------|
| Plain absence | `T \| None` |
| Expected caller-handled failure (parsing, validation, hot paths) | `Result[T, E]` below + `match` |
| Unhandleable boundary failure (I/O, config, external service) | Documented package exception (`Raises:`) |

```python
@dataclass(frozen=True, slots=True)
class Ok[T]:
    value: T

@dataclass(frozen=True, slots=True)
class Err[E]:
    error: E

type Result[T, E] = Ok[T] | Err[E]

def parse_port(text: str) -> Result[int, PortError]:
    if not (text.isascii() and text.isdigit()):
        return Err(PortError.NOT_A_NUMBER)
    port = int(text)
    if not (1 <= port <= 65535):
        return Err(PortError.OUT_OF_RANGE)
    return Ok(port)

match parse_port(raw):
    case Ok(value=port): connect(port)
    case Err(error=error): report(error)
```

- Define `Ok`/`Err`/`Result` once per package (`result.py`). Derive package exceptions from one base; chain with `raise … from err`.
- ❗ Ban bare `except:`. Catch `Exception` only at top-level boundaries (CLI, request handler, worker loop), log via `logger.exception`, re-raise/convert. Never swallow `BaseException`, `KeyboardInterrupt`, or `CancelledError`.
- Use `logger = logging.getLogger(__name__)` with lazy `%s` args (`G004`, never f-strings); never configure handlers in libraries.

## Lints and suppressions

Start every project with this pre-approved baseline (on 3.12 set `py312` / `3.12`); treat `pyright` strict (or `mypy --strict`) errors as build errors:
```toml
[project]
requires-python = ">=3.13"

[tool.ruff]
line-length = 120
target-version = "py313"

[tool.ruff.lint]
select = [
  "E", "W", "F", "I", "N", "UP", "B", "SIM", "C4", "RUF",
  "ANN", "S", "BLE", "TRY", "RET", "PTH", "PERF", "PL", "G", "LOG", "T20", "D",
]

[tool.ruff.lint.pydocstyle]
convention = "google"

[tool.ruff.lint.per-file-ignores]
"tests/**" = ["S101", "D", "PLR2004"]   # tests stay fully typed (tech-pytest.md)

[tool.pyright]
typeCheckingMode = "strict"
pythonVersion = "3.13"
```
Suppressions (Section 4.1) — `# noqa`, `# type: ignore`, `# pyright: ignore`, `cast` to `Any` — name rule ID and reason at narrowest scope:
```python
unused = probe()  # noqa: F841  # Reason: {why}. User approved.
raw: Any = lib.call()  # pyright: ignore[reportUnknownMemberType]  # Reason: {why}. User approved.
```

## Comments and docs

Mechanisms for `tech-docs.md` (`tech-instructions.md` § New language skill): Google docstrings (`Args:`, `Returns:`, `Raises:`, `Example:` on public entries; ruff `D` checks public, review checks private), grep-checked qualified backticks (`` `export.store.ExportStore.add` ``) in `Related:` alongside `Sync:`, and `# region {name}` … `# endregion` sections.

```python
class InvoiceReader:
    """Stream one invoice CSV file into an `invoices.model.InvoiceBatch`.

    Bounded by longest row. Not thread-safe: one reader per file.

    Related:
        `invoices.model.InvoiceBatch`: model filled by this reader.
        Architecture: docs/architecture.md § Import.
        Sync: README.md § Options (--input).
    """
    # region Row parsing
    def route(self, path: str) -> int | None:
        """Return supplier index owning `path`, or None if unowned.

        Args:
            path: Invoice file path relative to import root.
        """
        # --supplier wins; skip index lookup.
        if self._override_supplier is not None:
            return self._override_supplier

        # Immutable after build; keys match OS paths.
        return SupplierIndex.build(self._root).get(path)
    # endregion
```

## Integer arithmetic & Security

- Validate ranges before fixed-width targets (`struct.pack`, wire formats, `numpy` dtypes, DB columns; Section 4.1).
- **Processes:** `subprocess.run([program, arg], check=True)`; ban `shell=True`, `os.system`, `os.popen`.
- **Deserialization/Exec:** ban `pickle`, `marshal`, `shelve`, `yaml.load`, `eval`, `exec`, `compile` on untrusted input (`json`/`yaml.safe_load` → typed objects).
- **SQL:** driver placeholders only (`?`), never f-strings/`%`. **HTTP:** explicit timeout. **XML:** avoid untrusted XML or add hardened parser via Section 4.7.
- **Limits** (`tech-limits.md`): frozen dataclass with reference-machine defaults, `__post_init__` validation, `Final` format constants, security comment.
- **Secrets/Temp:** `secrets.token_urlsafe`, `hmac.compare_digest`, `NamedTemporaryFile`/`mkstemp` (never `random`/`mktemp`).
- **Paths:** resolve and confirm inside root:
```python
def resolve_inside(root: Path, relative: str) -> Path | None:
    base = root.resolve()
    candidate = (base / relative).resolve()
    return candidate if candidate.is_relative_to(base) else None
```

## Async & Thread safety

- ❗ Never block the event loop (`time.sleep`, blocking I/O, heavy CPU → `asyncio.sleep`/async libs/`asyncio.to_thread`), and always let `CancelledError` propagate (clean up in `finally`).
- Use `asyncio.TaskGroup` (retain task refs), `async with asyncio.timeout(seconds):`, and `asyncio.Lock` (never `threading.Lock` across `await`).
- Primitive ladder (Section 4.3): no sharing → one-time init → short `threading.Lock` → `queue.Queue`. Use threads for I/O only (`ProcessPoolExecutor` / approved native ext for CPU).
- ❗ Never rely on the GIL: free-threaded builds (3.13t+) execute bytecode in parallel, so protect every check-then-set and RMW on shared objects with a lock.

## Performance and allocation

Minimize object creation on every path; allocate only what results require on hot paths (Section 4.4): use `slots=True` dataclasses, reuse `bytearray`/`memoryview`, stream via generators, avoid loop f-strings/`+` (`"".join` instead) and throwaway comprehensions, bound caches (`lru_cache(maxsize=…)` on pure fns only), use `array`/approved `numpy` after fixing algorithms. Profiling: `tech-python-profiling.md`.

## Console and files, Tests, Dependencies, Copyright, Commands

Console UTF-8 (Section 4.7; `TextIOWrapper` check keeps pyright clean):
```python
for stream in (sys.stdin, sys.stdout, sys.stderr):
    if isinstance(stream, io.TextIOWrapper):
        stream.reconfigure(encoding="utf-8")
```
Stream files via iteration or bounded buffers (never `read_text()`/`read_bytes()` on unbounded files); `print` only in CLI entry (`T20`). Tests: `tech-test.md` + `tech-pytest.md`. Deps: Section 4.7 (`uv add`/`poetry add`, track lock file, `pip-audit` needs approval). Copyright: `# {copyright}`.

```bash
uv run ruff check .
uv run ruff format --check .
uv run pyright
uv run pytest -q
```

Without `uv`, use the project's runner (`poetry run`, `.venv/bin/…`).
