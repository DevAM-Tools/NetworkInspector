# Rust Dynamic Plugin Systems

Load when building or reviewing a runtime-extensible Rust plugin system (`libloading`, `abi_stable`, `stabby`, or planning dynamic Rust plugins). Extends `tech-rust.md`, `tech-rust-c-abi.md`, `tech-test.md`, `tech-rust-test.md`, and `tech-limits.md`. WebAssembly plugins: `tech-rust-wasm-plugins.md`.

## Choosing the Plugin Boundary (Decision Gate)

Ask the user to choose the plugin boundary as a **Decision-class question (Section 4.16)** before designing traits, crates, or loaders — never pick silently. Record the decision (and any hybrid split, e.g. trusted native core plugins + sandboxed WASM user plugins) in an ADR (`docs/decisions/`):

| Boundary | Use when | Latency | Isolation |
|----------|----------|---------|-----------|
| Native `cdylib` (this skill) | Trusted first-party/signed plugins needing OS/hardware APIs, SIMD, or zero-copy hot paths | Nanoseconds (direct vtable call) | None (shared address space) |
| WebAssembly Component Model (`tech-rust-wasm-plugins.md`) | Untrusted third-party plugins needing memory/FS/CPU sandboxing, one cross-platform artifact, or polyglot guests | Microseconds (WASM boundary) | Strong (sandbox + fuel/epoch limits) |
| Out-of-process IPC (child process + framed pipe/socket) | Crash/OOM isolation or arbitrary languages required; coarse-grained calls | Tens of microseconds+ (IPC) | Process-level (OS boundary) |

- If WebAssembly is chosen (alone or hybrid), load `tech-rust-wasm-plugins.md` now.
- Add `libloading`, `abi_stable`, `stabby`, or IPC crates via Section 4.7 with exact versions.

## Choosing the Native ABI Mechanism

All three native mechanisms below only solve type layout across `cdylib` boundaries — `Library` drop order, `catch_unwind`, allocator symmetry, lock-free callbacks, explicit `HostVTable`, and zero sandboxing apply identically to all three:

| Mechanism | When to choose | Trade-offs |
|-----------|----------------|------------|
| **Thin `#[repr(C)]` vtable + safe `<app>-plugin-sdk` (Default)** | Narrow, well-bounded plugin surface (typical analyzers, dissectors, exporters); long-term `rustc` stability or C/C++/Zig plugins desired | Zero ABI crate lock-in, fastest compile, minimal central `unsafe`; one-time manual glue in `-abi`/`-sdk` |
| **`abi_stable` (approved via Section 4.7)** | Wide Rust-only plugin API with many structs/traits where load-time type-layout hash verification (`#[derive(StableAbi)]`, `#[sabi_trait]`) outweighs boilerplate | Proven in production; passive upstream maintenance, slower builds, requires `RString`/`RVec`/`RResult` at boundary |
| **`stabby` (approved via Section 4.7)** | Plugins must pass `async` futures, closures, or multi-trait objects (`dyn A + B`) directly across `cdylib` boundaries | Compact niche-optimized enums (`#[repr(stabby)]`); heavy trait-solver compile times, compiler-update sensitivity, closure-based enum matching |

## Three-Crate Type-Safe Architecture (Default Native `cdylib`)

Give plugin authors 100% safe, idiomatic, `#![forbid(unsafe_code)]` Rust while keeping the binary boundary ABI-stable:

1. **`<app>-plugin-abi` (thin `#[repr(C)]` contract):** defines `ABI_VERSION`, `ABI_MAGIC`, `#[repr(C)]` POD/slice views (`AbiSlice<T>`, `AbiStr`), capability IDs, `HostVTable`, `PluginVTable`, `PluginManifest`, and the single entry signature `extern "C" fn <app>_plugin_entry(…)`. Zero domain logic.
2. **`<app>-plugin-sdk` (safe Rust SDK for plugin authors):** defines normal safe Rust traits (e.g. `trait Plugin`, `trait Analyzer`), strongly typed domain structs/views (`PacketView<'a>`, `HostApi<'a>`), and an `export_plugin!(MyPlugin);` macro generating all `#[unsafe(no_mangle)]` entry points, vtable trampolines, `catch_unwind` guards (`tech-rust-c-abi.md`), and drop functions. All FFI `unsafe` lives exclusively inside this crate and the host loader.
3. **`<app>-plugin-host` (loader, registry, lifecycle):** discovers and validates plugin binaries, runs the ABI handshake, wraps raw `PluginVTable` pointers back into safe Rust wrapper types (`LoadedPlugin`), bridges host services (`HostVTable`), and enforces strict teardown order.

## Dos & Don'ts

| Wrong | Use instead |
|-------|-------------|
| Passing `#[repr(Rust)]`, `dyn Trait`, `String`, `Vec`, `Result` across `libloading` | Stable `#[repr(C)]` vtables + safe `<app>-plugin-sdk` wrappers (or approved `abi_stable`) |
| Downcasting `dyn Any` or comparing `TypeId` across `cdylib`s | Explicit numeric/string capability IDs or tagged `#[repr(u32)]` enums (`TypeId` differs across dylibs) |
| Expecting plugin `tracing`/`log` or `tokio::Handle::current()` TLS to reach the host | Pass explicit host callbacks in `HostVTable` (`log`, metrics, work dispatch) |
| Dropping `libloading::Library` while plugin objects or threads still exist | Pin `Arc<Library>` inside every handle/wrapper and join plugin threads in `shutdown()` first |
| One monolithic trait that breaks every plugin when a new hook is added | Versioned capability queries (`query_capability(id)`) or `struct_size`-versioned vtables |
| Relying on `fs::read_dir` order for plugin execution priority | Sort deterministically by explicit priority + `plugin_id` (reject duplicate IDs) |
| Calling plugin vtables while holding the host registry `RwLock`/`Mutex` | Clone `Arc<LoadedPlugin>` under a short read lock, drop the lock, then invoke |
| Loading `cdylib`s from `./plugins`, temp dirs, or untrusted user paths | Canonicalize against an explicit allowlisted directory (plus signature/SHA-256 check when threatened) |

## ABI Boundary, Handshake & Capabilities

- ❗ Never pass Rust `#[repr(Rust)]` types, raw `dyn Trait` objects, `String`/`Vec`, or `TypeId`/`Any` downcasts across a `cdylib` boundary — Rust has no stable ABI; compiler flags, feature unification, or toolchain updates cause silent UB.
- Export one pure, side-effect-free entry symbol (`#[unsafe(no_mangle)] pub extern "C" fn <app>_plugin_entry() -> *const PluginDescriptor`) returning static `ABI_MAGIC`, `ABI_VERSION`, `plugin_id`, `semver`, `min_host_version`, `capabilities` bitflags, and `create` / `destroy` function pointers.
- Verify `ABI_MAGIC`, `ABI_VERSION` compatibility, non-empty unique `plugin_id`, and required capabilities BEFORE calling `create` or passing `HostVTable`.
- Support forward-compatible capability negotiation: let plugins expose optional extension vtables via `query_capability(cap_id: u32) -> *const c_void` (with `struct_size` as first field) so older plugins keep loading when new host hooks are added.
- Apply all `tech-rust-c-abi.md` rules across the vtable: `catch_unwind` at every trampoline, allocator symmetry (`destroy`/`free` on the allocating side), `(NULL, 0)` slice guard, explicit `int32_t` status codes, and `#[expect(unsafe_code, reason = "…")]` + `// SAFETY:`.

```rust
/// Stable C descriptor exported by `export_plugin!`; verified before `create` runs.
#[repr(C)]
pub struct PluginDescriptor {
    pub abi_magic: u64,
    pub abi_version: u32,
    pub struct_size: u32,
    pub id_ptr: *const u8,
    pub id_len: usize,
    pub capabilities: u64,
    pub create: unsafe extern "C" fn(host: *const HostVTable, out_ctx: *mut *mut c_void) -> i32,
    pub destroy: unsafe extern "C" fn(ctx: *mut c_void),
}

/// Safe host wrapper: field order guarantees `instance` drops BEFORE `_library` unloads.
pub struct LoadedPlugin {
    instance: PluginInstance,
    _library: std::sync::Arc<libloading::Library>,
}
```

## Lifecycle, Drop Order & Fault Isolation

- ❗ Never drop or unload a `Library` (`dlclose`/`FreeLibrary`) while any plugin-allocated object, `'static` string returned by the plugin, vtable pointer, or plugin-spawned thread can still execute — jumping into unmapped code crashes immediately.
- Enforce drop order structurally: store every plugin instance or returned handle together with an `Arc<Library>` (declaring the instance field **before** `_library` so Rust drops the instance first), and require an explicit `shutdown()` hook that stops and joins plugin threads before `destroy`. If safe unloading cannot be guaranteed (e.g., C/TLS destructors in transitive crates), retain loaded `Library` handles for process lifetime and disable plugins logically instead of calling `dlclose`.
- Isolate non-fatal plugin failures: if `create`, `init`, or a call returns an error or `PluginStatus::Panicked` (caught via `catch_unwind`), record the diagnostic, transition the plugin to `Faulted`/`Disabled`, and keep the host and healthy plugins running (fail startup only for plugins marked required).
- Resolve library filenames cross-platform via `std::env::consts::DLL_PREFIX` and `std::env::consts::DLL_SUFFIX` (`.dll`, `lib*.so`, `lib*.dylib`); never hardcode platform extensions.

## Hot-Path Data, Concurrency & Host Bridge

- Pass hot-path inputs as borrowed `#[repr(C)]` views (`AbiSlice<u8>`, fixed-layout header structs) wrapped in safe lifetime-bound SDK types (`FrameView<'a>`) — zero heap allocation and zero serialization per item. Use bounded UTF-8 JSON/CBOR (`tech-limits.md`) only for low-frequency configuration or metadata.
- ❗ Never hold a host registry lock (`Mutex`/`RwLock`) while invoking a plugin vtable — a plugin calling back into `HostVTable` deadlocks immediately. Snapshot `Arc<LoadedPlugin>` handles under a short read lock, drop the lock, then dispatch.
- Bridge host services explicitly via `HostVTable` (opaque `host_ctx: *const c_void` + `extern "C"` callbacks for logging, config lookup, metrics, and host-owned buffer allocation). Never rely on process-global statics or async runtime TLS across `cdylib` boundaries.
- Document thread-safety guarantees in the SDK trait (`Send + Sync` required for concurrent dispatch, or single-threaded per-worker instance creation for stateful plugins) and enforce them at compile time in `export_plugin!`.

## Security & Limits

- ❗ Treat native `cdylib` plugins as fully privileged code (zero sandbox): never auto-load from relative CWD paths, temp directories, or world-writable folders. Load only from an explicit configured plugin directory canonicalized via `tech-rust.md` § Security, verify file permissions/allowlist (and cryptographic signature or SHA-256 manifest when the threat model includes untrusted storage), and use **WASM (WIT)** or **out-of-process IPC** whenever untrusted third-party plugins must run safely.
- Enforce explicit limits (`tech-limits.md`) on max loaded plugins, max manifest/config bytes, max per-call output bytes, and (for WASM/IPC) fuel/memory/timeout budgets. Never log secrets passed in plugin config.

## Testing & Verification

- ❗ Test the plugin host against real compiled fixture `cdylib` crates — never rely solely on in-process Rust trait mocks, which miss missing symbols, ABI layout drift, allocator bugs, and unload crashes.
- Build a minimal workspace fixture set (kept Contained per `tech-test.md` § Host safety):

| Fixture `cdylib` | Verifies |
|------------------|----------|
| `fixture-valid` | Discovery, handshake, capability query, typed hot-path calls, `HostVTable` logging/callback re-entrancy, concurrent dispatch, `shutdown()` + orderly unload |
| `fixture-panic` | `catch_unwind` containment: host catches `Panicked`, marks plugin `Faulted`, keeps other plugins alive |
| `fixture-bad-abi` | Handshake rejects mismatched `ABI_VERSION` / `ABI_MAGIC` before `create` runs |

- Run `cargo build --workspace` before integration tests so fixture `cdylib`s exist in `target/`, locate them via `CARGO_BIN_EXE_*` or target dir + `DLL_PREFIX`/`DLL_SUFFIX`, and verify zero warnings with `cargo clippy --all-targets -- -D warnings`.

```bash
cargo fmt --check
cargo clippy --all-targets --all-features -- -D warnings
cargo build --release --workspace
cargo test --release --workspace
```
