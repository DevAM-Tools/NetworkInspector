# PyO3 Python Bindings (Rust)

Load when `pyo3` or `maturin` is in `Cargo.toml`/`pyproject.toml`, `*.rs` uses `pyo3::*`, or planning Python bindings for a Rust library. Extends `tech-rust.md`, `tech-python.md`, `tech-test.md`, `tech-rust-test.md`, `tech-pytest.md`, and `tech-limits.md`.

## Crate Split & Packaging

- Keep pure Rust domain logic in a PyO3-free core crate (`<name>`); place bindings in a thin sibling crate (`<name>-py` or `bindings/python`) so `cargo test` runs without `libpython` and Rust/C/Python consumers share one core.
- Use a mixed Python/Rust layout: `python/<pkg>/__init__.py` (re-export public API via `__all__`), `python/<pkg>/_core.pyi`, `python/<pkg>/py.typed`, and native extension `<pkg>._core`. Hide the raw native module behind `_` so Python wrappers, enums, and typing evolve without breaking callers.
- Configure `pyproject.toml` with `build-backend = "maturin"`, `[tool.maturin] python-source = "python"`, `module-name = "<pkg>._core"`, and `features = ["pyo3/extension-module"]`. Keep `extension-module` off by default in `Cargo.toml` (or behind a feature) so `cargo test` links `libpython` without unresolved-symbol errors.
- Target `abi3` (e.g. `abi3-py312` matching `requires-python`) unless using free-threaded (`3.13t`+) or non-abi3 CPython APIs; build separate wheels for free-threaded Python.
- Add `pyo3`, `maturin`, and optional bridges (`pyo3-async-runtimes`, `numpy`) via Section 4.7 with exact versions.

## Modern PyO3 Dos & Don'ts

| Wrong | Use instead |
|-------|-------------|
| Legacy GIL refs (`&PyAny`, `&PyModule`, `IntoPy::into_py`) | `Bound<'py, T>`, `Py<T>`, `IntoPyObject` |
| Mirroring every Rust struct/method 1:1 as `#[pyclass]` | Idiomatic Python facade: keyword args, defaults, protocols, context managers |
| Calling Rust per element inside a Python loop | Batch slices or buffer protocol (`&[u8]`, `PyBuffer`, `bytes`/`memoryview`) |
| Holding the GIL during Rust CPU/I/O work | Extract/clone needed Rust inputs, then run inside `py.detach(\|\| …)` (PyO3 0.26+; `py.allow_threads` on 0.23–0.25) |
| Returning `PyRuntimeError::new_err(e.to_string())` for all failures | Dedicated `error.rs` mapping core errors to package exception hierarchy + Python built-ins |
| Relying on `__del__` for files, locks, or handles | Implement `__enter__`/`__exit__` + explicit `close()` (idempotent) |
| Shipping a binary extension without `.pyi` stubs | Ship verified `_core.pyi` + `py.typed` checked by `pyright` strict |

## Pythonic API Design

- Declare modules with `#[pymodule] mod _core { … }` and bind keyword-only options via `#[pyo3(signature = (path, *, timeout_ms = 5000, strict = true))]`.
- Accept `PathBuf` (extracts `str | os.PathLike[str]`), `&str`, `&[u8]`, and `PyBuffer<u8>` at boundaries; return concrete Python types (`bytes`, `str`, `tuple`, immutable `#[pyclass(frozen)]`).
- Implement standard Python protocols on exposed classes:
  - `__repr__` on every `#[pyclass]` (redact secrets per `tech-rust.md` § Errors and logging).
  - `#[pyclass(frozen, eq, hash)]` on immutable value types; `#[pyclass(eq, eq_int)]` on plain C-style enums.
  - `__len__`, `__iter__`/`__next__`, and `__enter__`/`__exit__` where the type represents a collection, stream, or resource.
- Prefer `#[pyclass(frozen)]` with internal Rust synchronization over mutable `#[pyclass]` so concurrent or re-entrant Python callers never hit `PyBorrowMutError`. Never invoke a Python callback while holding a `PyRef`/`PyRefMut`.
- Bound untrusted sizes/counts before allocation (`tech-limits.md`) and validate numeric ranges even after PyO3 converts arbitrary-precision Python `int` to fixed-width Rust integers.

## Errors, Panics & Signals

- Define one package base exception (`create_exception!(<pkg>, <Pkg>Error, PyException)`) plus focused subclasses; map invalid arguments/types/keys/OS failures to `PyValueError`, `PyTypeError`, `PyKeyError`, `PyOSError`, or package subclasses in one `error.rs` (`From<CoreError> for PyErr`). Never leak secrets or internal filesystem paths in exception messages.
- Keep the `tech-rust.md` panic ban (`unwrap`/`expect`/`panic!` denied); never rely on PyO3's `PanicException` for expected errors.
- Poll `py.check_signals()?` periodically inside long-running Rust loops (briefly re-attaching if detached) so `KeyboardInterrupt` cancels work promptly.

```rust
use std::path::PathBuf;
use pyo3::exceptions::PyValueError;
use pyo3::prelude::*;

pyo3::create_exception!(mypkg, ParseError, pyo3::exceptions::PyException);

fn map_err(err: my_core::Error) -> PyErr {
    match err {
        my_core::Error::EmptyInput => PyValueError::new_err("input must not be empty"),
        my_core::Error::Malformed { line } => ParseError::new_err(format!("malformed record at line {line}")),
    }
}

/// Parse a UTF-8 file in Rust without blocking other Python threads.
#[pyfunction]
#[pyo3(signature = (path, *, max_bytes = 10_485_760))]
fn parse_file(py: Python<'_>, path: PathBuf, max_bytes: usize) -> PyResult<Vec<String>> {
    // Detach before I/O and CPU parsing so Python threads continue running.
    let result = py.detach(|| my_core::parse_file(&path, max_bytes));
    result.map_err(map_err)
}
```

## GIL, Free-Threading & Concurrency

- ❗ Release the GIL via `py.detach(|| …)` for blocking I/O, lock waits, or CPU work > 10 µs, and never hold a Rust `Mutex`/`RwLock` guard while attaching to Python (`Python::attach`) or invoking Python callbacks (causes lock-order deadlocks with CPython's GIL and GC).
- ❗ Never hold a Rust slice (`&[u8]` / `&mut [u8]`) borrowed from a mutable Python buffer (`bytearray`, writable `memoryview`) across `py.detach` or any Python callback — concurrent Python resizing invalidates the pointer (UB). Copy or use immutable `bytes` before detaching.
- Support free-threaded Python (`3.13t`+): set `#[pymodule(gil_used = false)]` only when every exposed `#[pyclass]` is `Send + Sync` (no `#[pyclass(unsendable)]` on shared types), interior mutation follows the Section 4.3 primitive ladder, and concurrent tests pass on a free-threaded interpreter.
- Prefer sync detached functions called via `asyncio.to_thread(…)` from Python async code; add `pyo3-async-runtimes` only when native Rust async streaming or cancellation is required and approved (Section 4.7). Never run `block_on` while attached to Python.

## Memory, Zero-Copy & GC

- Borrow `&str` / `&[u8]` from `Bound<'py, PyString>` / `Bound<'py, PyBytes>` for short attached calls; use `PyBuffer<T>` for zero-copy numeric/byte views while attached.
- Avoid per-item `PyObject` allocations across FFI; convert whole batches or return columnar/buffer outputs.
- ❗ Implement `__traverse__` and `__clear__` on any `#[pyclass]` storing `Py<T>` references that can form reference cycles, or store opaque IDs instead — CPython's cyclic GC cannot collect unvisited Rust-held `Py<T>` cycles.

## Stubs (`.pyi`), Docs & Sync

- ❗ Ship complete `.pyi` stubs and a `py.typed` marker for every native module, and run `pyright` strict (`tech-python.md`) over both stubs and callers — compiled extensions carry no static type metadata.
- Write Rust `///` doc comments on `#[pymodule]`, `#[pyclass]`, `#[pymethods]`, and `#[pyfunction]` in Google docstring format so Python `help()` and `rustdoc` stay aligned (`tech-docs.md`).
- Place `Sync:` comments linking each `#[pyo3(signature = …)]` in Rust with its matching declaration in `_core.pyi` (checked on every Sync check).

## Testing & Verification

Follow `tech-test.md`, `tech-rust-test.md`, and `tech-pytest.md`:

| Layer | Command | Covers |
|-------|---------|--------|
| Core Rust crate | `cargo test --release -p <core>` | Domain logic, boundaries, limits, concurrency without Python |
| Python binding suite | `uv run maturin develop --release && uv run pytest -q` | Pythonic API, defaults, exceptions, invalid types/overflow, `PathLike`/buffers, `__enter__`/`__exit__`, multi-thread `ThreadPoolExecutor` concurrency |
| Static typing & lints | `cargo clippy --all-targets -- -D warnings`, `uv run ruff check .`, `uv run pyright` | Rust warnings, Python lints, strict `.pyi` stub conformance |
| Wheel smoke check | `uv run maturin build --release` | Wheel layout (`py.typed`, `.pyi`, `_core` binary, no test files leaked) |

```bash
cargo fmt --check
cargo clippy --all-targets -- -D warnings
cargo test --release -p <core>
uv run maturin develop --release
uv run ruff check . && uv run ruff format --check . && uv run pyright
uv run pytest -q
```
