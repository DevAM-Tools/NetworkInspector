# Pytest Rules

Load when `test_*.py`, `*_test.py`, or pytest is in scope. Case design: `tech-test.md`. Typing/ruff: `tech-python.md` (tests may use `assert`, omit docstrings, and use literal numbers; keep fully typed).

## Framework

Use **pytest** only unless the repo standardizes otherwise (add `pytest-asyncio` only if async and approved). Never add `unittest` classes, extra assertion libraries, or a second runner unapproved.

## Commands

Pass node IDs or `-k` when full runs are not needed (`tech-test.md` § Runs). Never pass `-x` unless fail-fast is requested.

```bash
uv run pytest -q tests/test_parser.py::test_empty_input_returns_none
uv run pytest -q -k "parser and not slow"
uv run pytest -q
```

## Authoring

- Name files `test_<unit>.py`, functions `test_<unit>_<scenario>_<expected>`. Type every test function and fixture; keep fixtures narrow with no shared mutable globals.
- Write files only under `tmp_path` (never the repo tree).
- Parametrize via `@pytest.mark.parametrize`:

```python
@pytest.mark.parametrize(("size", "expected"), [(0, 0), (1, 1), (2, 2)])
def test_count_collection_size_matches(size: int, expected: int) -> None:
    ...
```

## Markers

- Use `@pytest.mark.slow` only when unavoidable; register custom markers in `pyproject.toml`.
- Mark approved Visible/Global/Heavy tests (`tech-test.md` § Host safety) `@pytest.mark.host` and exclude via `addopts` (run manually via `-m host`):

```toml
[tool.pytest.ini_options]
markers = ["host: changes host (window, clipboard, settings) or exceeds budget; run with -m host"]
addopts = "-m 'not host'"
```

- With approved `pytest-xdist`, cap `-n` to ≤ half logical cores for process/browser suites (`tech-test.md` § Resource budget); never `-n auto`.
