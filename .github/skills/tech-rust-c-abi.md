# Rust Stable C ABI Libraries

Load when building or reviewing a Rust C ABI library (`cdylib` / `staticlib`, `extern "C"` exports, `cbindgen`, generated `*.h` headers, or planning a stable C FFI surface). Extends `tech-rust.md`, `tech-test.md`, `tech-rust-test.md`, and `tech-limits.md`. Dynamic plugin systems: `tech-rust-plugins.md`.

## Crate Split, Symbols & Header Generation

- Keep idiomatic Rust in a core crate (`<name>`); place C exports in a dedicated sibling crate (`<name>-ffi` or `<name>-capi`) with `crate-type = ["cdylib", "staticlib"]` (or only the artifact types consumers require).
- Use Edition 2024 attributes `#[unsafe(no_mangle)]` and `#[unsafe(export_name = "…")]` (never legacy `#[no_mangle]`). Use `extern "C"` everywhere (never `stdcall` unless a documented Windows x86 ABI requires it).
- Prefix every exported function, type, enum value, and macro with one unique library namespace (`mylib_`, `Mylib`, `MYLIB_`) so symbols never collide in C linkers.
- Restrict exported symbols to the public `mylib_*` set (linker version script on Linux, `-exported_symbols_list` on macOS, `.def`/exports on Windows) so internal Rust or transitive dependency symbols never leak into the ABI.
- Generate the public C11 header with `cbindgen` (pinned via Section 4.7) using `language = "C"`, `cpp_compat = true`, `include_guard`, `pragma_once = true`, and explicit `sys_includes = ["stdint.h", "stddef.h", "stdbool.h"]`. Keep generated headers diff-checked in CI/tests.

## Core FFI Dos & Don'ts

| Wrong | Use instead |
|-------|-------------|
| Exporting `#[repr(Rust)]` structs, `String`, `Vec<T>`, `&str`, `&[T]`, `Result` | Opaque handles (`*mut MylibFoo`), `#[repr(C)]` POD structs, `(ptr, len)` pairs, `int32_t` status |
| Letting a Rust panic unwind across `extern "C"` | Catch every panic at the boundary (`catch_unwind`) and return `MYLIB_ERR_PANIC` |
| Letting C call `free()` on Rust memory (or Rust drop C `malloc` memory) | Export paired `mylib_<type>_free(ptr)` (null-safe no-op) for every Rust allocation |
| Using bare `#[repr(C)] enum` across compilers/ABIs | Fixed-width integer type (`#[repr(i32)]` or `int32_t` typedef + explicit numeric constants) |
| Returning `const char*` to a stack or dropped `CString` | Caller-owned buffer `(buf, cap, *out_len)`, `'static` `&CStr`, or library-owned pointer + `mylib_string_free` |
| Passing `slice::from_raw_parts(ptr, 0)` when `ptr` may be `NULL` | Guard `len == 0` with `&[]` (or `NonNull::dangling()`); `from_raw_parts(NULL, 0)` is UB |
| Accepting raw C `bool` or enum ints directly as Rust `bool`/`enum` | Accept `uint8_t`/`int32_t` at the boundary and validate/convert explicitly |
| Adding or reordering fields in public `#[repr(C)]` structs after release | Use opaque handles; for value/options structs, lead with `uint32_t struct_size` + `mylib_<opts>_init` |

## Handles, Lifetimes & Validation

- Default to **opaque handles** (`pub struct MylibClient { _private: [u8; 0] }` or an opaque struct wrapping `Box::into_raw` / `Box::from_raw` internally) so internal layout can evolve without breaking ABI.
- ❗ Never construct Rust references (`&T`, `&mut T`, `&[T]`) or `bool` from raw FFI values without validating nullability, alignment, length (`len <= isize::MAX`), non-aliasing, valid UTF-8, and valid enum discriminants first.
- ❗ Never cross allocator boundaries: pair every Rust-allocated handle, string, or buffer with a null-safe, idempotent `mylib_<type>_free` function (accepting `NULL` as a no-op). Never expect C `free()` on Rust pointers or `Box::from_raw` on C pointers.
- Prefer `(const uint8_t* ptr, size_t len)` for binary data and UTF-8 strings (O(1) length, allows embedded NULs). When accepting NUL-terminated `const char*`, reject `NULL`, bound scan length (`tech-limits.md`), and validate UTF-8 before calling core.
- For variable-length output, use either:
  1. **Caller buffer + size query:** when `out_buf == NULL` or `out_cap < needed`, write `needed` into `*out_len` and return `MYLIB_ERR_BUFFER_TOO_SMALL`; never truncate silently (`tech-limits.md`).
  2. **Library-allocated output:** write `NULL` to `*out_ptr` on entry, set `*out_ptr` only on success, and pair with `mylib_bytes_free(ptr, len)` (or `mylib_string_free(ptr)`).
- Wrap every `unsafe` block with `#[expect(unsafe_code, reason = "…")]` and a `// SAFETY:` comment stating the exact C caller precondition verified (`tech-rust.md` § Security).

## Errors & Panic Containment

- ❗ Never allow a Rust panic to unwind across `extern "C"` (instant UB). Wrap every exported function body in a shared `ffi_try` helper using `std::panic::catch_unwind(AssertUnwindSafe(…))` and return `MYLIB_ERR_PANIC` (keep `panic = "unwind"` in profiles using `catch_unwind`; switching to `panic = "abort"` requires an explicit decision record).
- Return fixed-width status codes (`MylibStatus = int32_t`): `0` (`MYLIB_OK`) for success, distinct non-zero codes for each error class; assign explicit numeric values and never reuse retired numbers.
- Expose human-readable error detail without breaking ABI via a thread-local last-error slot (`mylib_last_error_message() -> const char*`, valid until the next `mylib_*` call on that thread) or an optional `MylibError** out_err` handle; never include secrets (`tech-rust.md` § Errors and logging).

```rust
use std::panic::{AssertUnwindSafe, catch_unwind};
use std::ptr::NonNull;

/// Status code returned by all `mylib_*` entry points.
#[repr(i32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum MylibStatus {
    Ok = 0,
    InvalidArg = 1,
    BufferTooSmall = 2,
    Panic = 99,
}

/// Opaque parser handle owned by the C caller until [`mylib_parser_free`].
pub struct MylibParser {
    inner: my_core::Parser,
}

fn ffi_try(f: impl FnOnce() -> MylibStatus) -> MylibStatus {
    catch_unwind(AssertUnwindSafe(f)).unwrap_or(MylibStatus::Panic)
}

/// Validate a `(ptr, len)` byte slice without triggering UB on `(NULL, 0)`.
unsafe fn byte_slice<'a>(ptr: *const u8, len: usize) -> Option<&'a [u8]> {
    if len == 0 { return Some(&[]); }
    if ptr.is_null() || len > isize::MAX as usize { return None; }
    // SAFETY: Caller guarantees `ptr` is valid for `len` bytes for `'a`; non-null and bounded above.
    Some(unsafe { std::slice::from_raw_parts(ptr, len) })
}

/// Free a handle returned by `mylib_parser_new`; `NULL` is a no-op.
#[unsafe(no_mangle)]
pub extern "C" fn mylib_parser_free(handle: *mut MylibParser) {
    let _ = ffi_try(|| {
        if let Some(nn) = NonNull::new(handle) {
            // SAFETY: `nn` came from `Box::into_raw` in `mylib_parser_new` and is freed at most once.
            #[expect(unsafe_code, reason = "FFI destructor reclaims Box::into_raw handle. Scope: this fn.")]
            unsafe { drop(Box::from_raw(nn.as_ptr())); }
        }
        MylibStatus::Ok
    });
}
```

## Callbacks, Thread Safety & Re-entrancy

- Give every C callback an explicit `void* user_data` context pointer (plus optional `void (*destroy)(void*)` if stored beyond the call) so C callers never need global mutable state.
- Document thread safety in the generated `.h` header for every handle (`Not thread-safe` vs `Thread-safe: concurrent calls permitted`). Back thread-safe handles with `Arc` + Section 4.3 synchronization; never create `&mut` to a shared handle across threads.
- Never hold a Rust `Mutex`/`RwLock` guard while invoking a C callback (prevents re-entrancy deadlocks if the callback calls back into `mylib_*`).

## ABI Versioning & Evolution

- Export runtime version queries (`mylib_abi_version() -> uint32_t`, `mylib_version_string() -> const char*`) alongside a header constant `MYLIB_ABI_VERSION` so callers verify header-vs-binary compatibility at startup.
- For public `#[repr(C)]` option structs, make `uint32_t struct_size` the first field, provide `mylib_<opts>_init(MylibOptions* out)` to populate defaults, and reject unknown or undersized `struct_size` values at entry.
- Classify every ABI change before release:

| Change | Compatibility | Required action |
|--------|---------------|-----------------|
| New `mylib_*` function, new status code, opaque handle internal edit, appended field to size-versioned options struct | Minor (additive) | Regenerate `.h`; keep defaults zero-compatible |
| Rename/remove symbol, change signature/calling convention, reorder/resize public struct field, change ownership or enum value | Major (breaking) | Bump `MYLIB_ABI_VERSION`, SONAME / DLL major version, and ADR |

## Testing, Sanitizers & Verification

- ❗ Compile and execute a real C test harness against the generated `.h` header and built `cdylib`/`staticlib` (plus a C++ syntax check on the header) — Rust-only tests miss invalid C headers, missing symbols, and ABI mismatches.
- Test null pointers, `(NULL, 0)` vs `(NULL, >0)`, `BufferTooSmall` two-call sizing, invalid UTF-8, `*_free(NULL)`, callback re-entrancy, and concurrent calls on thread-safe handles.
- Run AddressSanitizer/UBSan on the C harness (Linux/macOS) and Miri (`cargo +nightly miri test`, when approved) on pure-Rust FFI helper tests to catch leaks, aliasing violations, and UB.
- Diff the generated header and exported symbol list (`nm -g --defined-only` / `llvm-nm` / `dumpbin /exports`) so unintended ABI changes fail verification.

```bash
cargo fmt --check
cargo clippy --all-targets -- -D warnings
cargo test --release
cbindgen --config cbindgen.toml --crate <ffi-crate> --output include/<lib>.h
cc -std=c11 -Wall -Wextra -Werror tests/c_api_test.c -Iinclude -Ltarget/release -l<lib> -o target/c_api_test
c++ -std=c++17 -fsyntax-only -x c++ include/<lib>.h
```
