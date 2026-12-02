# Rust Standards

Load when `*.rs`, `Cargo.toml`, or `Cargo.lock` is in scope. Rust mechanisms for Section 4 (section order matches `tech-csharp.md` and `tech-python.md`).

## Language, Naming & Files

- Use Edition 2024, `rust-version = "1.85"` in `[workspace.package]`, stable features only. Add `rustfmt.toml` with `max_width = 120` (4 spaces). Type public signatures fully; annotate locals when inference hides conversions or heap types.
- `snake_case` functions/modules/locals/fields; `PascalCase` types/traits; `SCREAMING_SNAKE_CASE` consts/statics; role-based names (no `foo2`/`foo_impl`/`data2`); conversions `as_` (borrow), `to_` (copy), `into_` (consume); no `get_` prefix.
- Keep one cohesive module per file (`foo.rs` + `foo/`, no `mod.rs` unless existing tree uses it); declare `mod` in parent; ban public glob re-exports; split crates at API boundaries.

## Style

- Parse and format with explicit UTF-8 and fixed formats (never process locale).
- ❗ Keep one callable exit per line (`return`, `?`, value `break`, diverging macro); put match arms with `?` on separate lines:
```rust
// Wrong: let size = read_header(input)?.payload_len().ok_or(ParseError::Truncated)?;
// Right:
let header = read_header(input)?;
let size = header.payload_len().ok_or(ParseError::Truncated)?;
```
- Prefer `if`/`match` expressions over `let mut x;` + assignment. Use `mut` only when needed; prefer `pub(crate)` over `pub`. Implement `Drop` for resource owners; document any `forget`.

## Types and API design

- Derive `Debug` on every public type (and `Clone`, `Copy`, `PartialEq`/`Eq`, `Hash`, `Ord`, `Default` where meaningful); mark growable public enums/structs `#[non_exhaustive]`.
- Validate at construction via newtypes with private fields + `TryFrom`/`new -> Result`. Accept borrowed/generic inputs (`&str`, `&[T]`, `impl AsRef<Path>`); return owned values. Add `#[must_use]` on pure functions/critical returns; keep public futures `Send` unless documented.

```rust
/// A TCP port in `1..=65535`.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub struct Port(u16);

impl TryFrom<u32> for Port {
    type Error = PortError;
    fn try_from(value: u32) -> Result<Self, Self::Error> {
        // 0 is reserved; `as u16` would wrap silently.
        let narrowed = u16::try_from(value).map_err(|_| PortError::OutOfRange(value))?;
        if narrowed == 0 { return Err(PortError::OutOfRange(value)); }
        Ok(Self(narrowed))
    }
}
```

## Errors and logging

- Return `Result` for expected failures and `Option` for absence (no sentinels).
- ❗ Ban `unwrap`, `expect`, `panic!`, `todo!`, `unimplemented!` in library code (a documented invariant may use `expect` under `#[expect(clippy::expect_used, reason = "…")]` + `# Panics`).
- Define one public error `enum` per crate/module (`#[non_exhaustive]`, `Debug + Display + Error`, `source()`, `Send + Sync + 'static`, `From` for `?` causes); write lowercase `Display` messages without trailing periods or secrets. Keep `Box<dyn Error>` / `anyhow::Error` out of library APIs (`thiserror`/`anyhow` need Section 4.7 approval).
- Never print or initialize logging in libraries (`main` installs the subscriber). ❗ Give secret-holding types a redacting `Debug` (never `#[derive(Debug)]`) and keep secrets out of `Display`/errors.

```rust
/// Errors from [`Port::try_from`].
#[derive(Debug, Clone, PartialEq, Eq)]
#[non_exhaustive]
pub enum PortError {
    /// Value is 0 or > 65535.
    OutOfRange(u32),
}
impl std::fmt::Display for PortError {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        match self { Self::OutOfRange(v) => write!(f, "port {v} is outside 1..=65535") }
    }
}
impl std::error::Error for PortError {}
```

## Lints and suppressions

Put this in workspace `Cargo.toml` and `[lints] workspace = true` in every crate:
```toml
[workspace.lints.rust]
unsafe_code = "deny"                    # approved sites open via #[expect]
missing_docs = "deny"
missing_debug_implementations = "deny"
unreachable_pub = "deny"

[workspace.lints.rustdoc]
broken_intra_doc_links = "deny"
private_intra_doc_links = "deny"

[workspace.lints.clippy]
missing_docs_in_private_items = "deny"
unwrap_used = "deny"
expect_used = "deny"
panic = "deny"
todo = "deny"
unimplemented = "deny"
dbg_macro = "deny"
print_stdout = "deny"                   # binaries: #[expect] on output fn
print_stderr = "deny"
undocumented_unsafe_blocks = "deny"     # enforces // SAFETY:
missing_errors_doc = "deny"
missing_panics_doc = "deny"
await_holding_lock = "deny"

[profile.release]
overflow-checks = true
```
Workspace root `clippy.toml`:
```toml
allow-unwrap-in-tests = true
allow-expect-in-tests = true
```
- Add `#![forbid(unsafe_code)]` on crates without approved `unsafe` sites.
- Suppressions (Section 4.1) use `#[expect]` with lint ID, reason, and narrowest scope (stale `#[expect]` fails build; ban `#[allow]`/`#![allow]`):
```rust
#[expect(clippy::too_many_arguments, reason = "{why}. Scope: this fn. User approved.")]
```

## Comments and docs

Mechanisms for `tech-docs.md` (`tech-instructions.md` § New language skill): `///` doc comments (`# Errors`, `# Panics`, `# Safety`, `# Thread Safety`, `# Examples`), intra-doc links `` [`Port::try_from`] ``, `# Related` + `Sync:`, compiling doctests, `// region: {name}` … `// endregion: {name}` sections, and build lints `missing_docs`, `clippy::missing_docs_in_private_items`, `rustdoc::broken_intra_doc_links`.

```rust
/// Streams one invoice CSV file into an [`InvoiceBatch`].
///
/// Forward-only; bounded by longest row.
///
/// # Thread Safety
/// Not `Sync`: one reader per file.
///
/// # Related
/// - [`InvoiceBatch`] — model filled by this reader.
/// - Architecture: `docs/architecture.md` § Import.
/// - Sync: `README.md` § Options (`--input`).
#[derive(Debug)]
pub(crate) struct InvoiceReader { /* … */ }

// region: Row parsing
```

## Integer arithmetic

Use `checked_*`, `saturating_*`, `wrapping_*`, widen, or validate (Section 4.1). Keep `overflow-checks = true` in Release (disable only with hot-path measurement + explicit `wrapping_*`/`checked_*` + decision in `Cargo.toml`). Narrow via `try_from` (never `as` when wrap is possible); prove bounds at boundaries.

## Security

- **Commands:** `Command::new(program).arg(value)`; never `sh -c`/`cmd /C` with input.
- **Paths:** canonicalize and confirm inside root:
```rust
fn resolve_inside(root: &Path, relative: &Path) -> Option<PathBuf> {
    // canonicalize resolves `..` and symlinks; both sides must exist.
    let base = root.canonicalize().ok()?;
    let candidate = base.join(relative).canonicalize().ok()?;
    candidate.starts_with(&base).then_some(candidate)
}
```
- **Deserialization:** `#[serde(deny_unknown_fields)]`, bound size first, validate into newtypes. **Hash maps:** keep SipHash for untrusted keys (fast hashers internal only). **SQL:** bind params.
- **Limits** (`tech-limits.md`): private-field struct, documented `Default` (fixed reference-machine number), `TryFrom`/builder rejecting out-of-range, `const` format facts, security comment.
- **Secrets:** `subtle`/`zeroize` via Section 4.7. **`unsafe`:** approved sites only via `#[expect(unsafe_code, reason = "…")]` + `// SAFETY:` (aliasing, lifetimes, validity, `Send`/`Sync`); validate FFI/I/O first. ❗ Never write `unsafe impl Send`/`Sync` without a documented invariant.

## Async & Thread safety

- Treat async runtimes as dependency choices; keep libraries runtime-agnostic where possible. Never `block_on` in async library code; document `# Cancel safety` for `select!` futures; timeout external waits.
- ❗ Never block the executor (`std::fs`, `thread::sleep`, long locks, heavy CPU → `spawn_blocking`/thread) and never hold a `std::sync` guard across `.await`:
```rust
// Wrong: let mut q = shared.lock()?; send(q.pop()).await;
// Right:
let next = { let mut q = shared.lock()?; q.pop() };
send(next).await;
```
- Primitive ladder (Section 4.3): move ownership / per-thread / immutable `Arc<T>` → `Atomic*` (weakest correct `Ordering`, justify `SeqCst`, not `Mutex<u64>`) → `OnceLock`/`LazyLock` (not `Mutex<Option<T>>`) → short `Mutex` → `RwLock` (long reads only) or `Arc<T>` snapshot → channel (never per-item on hot paths). Document lock order, poison handling, and `# Thread Safety`; name threads.

## Performance and allocation

- Allocate in order (Section 4.4): stack/borrows → reused scratch buffers → arena/bump → heap.
- Avoid everywhere: heap `clone`, intermediate `Vec`/`String`, throwaway `collect()`, `format!` where `write!` works, `Box<dyn Fn>` over generics; pre-size (`with_capacity`), keep iterators lazy, prefer `&[u8]` slices. On hot paths: ban `String`, `Vec`, `Box`, `format!`, `collect()`, and heap-capturing closures.
- Prefer enums/generics over `dyn` in loops (`#[inline]` across crates), thread-local scratch (never across `.await`), arenas/chunked stores. SIMD only after profiling fails auto-vectorization (`std::arch` behind `is_x86_feature_detected!`/`is_aarch64_feature_detected!`, scalar fallback with identical tests, inside approved `unsafe`). Profiling: `tech-rust-profiling.md`.

## Console and files, Tests, Dependencies, Copyright, Commands

Console UTF-8 (Section 4.7, no extra crate; Edition 2024 requires `unsafe extern`):
```rust
#[cfg(windows)]
{
    #[link(name = "kernel32")]
    unsafe extern "system" { fn SetConsoleOutputCP(cp: u32) -> i32; fn SetConsoleCP(cp: u32) -> i32; }
    // SAFETY: kernel32 u32 code-page APIs; ignore return so non-switchable consoles do not abort.
    unsafe { let _ = SetConsoleOutputCP(65001); let _ = SetConsoleCP(65001); }
}
```
Stream files (`BufReader`/`Read`/`Write`; never `fs::read`/`read_to_string` on unbounded files). Tests: `tech-test.md` + `tech-rust-test.md`. Bindings & plugins: `tech-pyo3.md` (Python) · `tech-rust-c-abi.md` (stable C ABI) · `tech-rust-plugins.md` (dynamic/native plugins) · `tech-rust-wasm-plugins.md` (WASM plugins). Deps: Section 4.7 (`[workspace.dependencies]` first; track `Cargo.lock`; `cargo audit`/`deny` require approval). Copyright: `// {copyright}`.

```bash
cargo fmt --check
cargo clippy --all-targets --all-features -- -D warnings
cargo test --release
cargo test --doc
RUSTDOCFLAGS="-D warnings" cargo doc --no-deps   # PowerShell: $env:RUSTDOCFLAGS = "-D warnings"
```

`target/` locks → concurrent agent (Section 4.14).
