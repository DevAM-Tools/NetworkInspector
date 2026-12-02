# Rust WebAssembly Plugin Systems (Component Model / WIT)

Load when building or reviewing WebAssembly plugins in Rust (`wasmtime`, `wit-bindgen`, `*.wit`, `wasm32-wasip2`, or planning sandboxed WASM plugins). Extends `tech-rust.md`, `tech-test.md`, `tech-rust-test.md`, and `tech-limits.md`. Boundary decision (native `cdylib` vs WASM vs IPC vs hybrid): `tech-rust-plugins.md`.

## Component Model & WIT Architecture

- Build on the **WebAssembly Component Model** (`wasmtime::component`, versioned `wit/*.wit`, host `wasmtime::component::bindgen!`, guest `wit-bindgen::generate!`, target `wasm32-wasip2`) — never hand-roll linear-memory pointer/length shims over core WASM (`wasm32-unknown-unknown`) unless a documented ADR requires core-only modules.
- Organize into three parts sharing one WIT SSOT:
  1. **`wit/<world>.wit`:** versioned interface contract (`package <ns>:<pkg>@1.0.0;`) defining typed `record`, `variant`, `enum`, `flags`, `resource`, host `import` capabilities, and plugin `export` world.
  2. **`<app>-wasm-sdk` (optional guest crate):** wraps `wit-bindgen::generate!` so guest authors write `#![forbid(unsafe_code)]` Rust against typed traits.
  3. **`<app>-wasm-host`:** owns one shared `wasmtime::Engine`, compiles/caches `Component` + `InstancePre`, binds explicit host imports on `Linker<HostState>`, and runs each invocation inside a resource-bounded `Store<HostState>`.
- Add `wasmtime`, `wasmtime-wasi`, and `wit-bindgen` via Section 4.7 with exact versions; disable unused runtime features.

## Dos & Don'ts

| Wrong | Use instead |
|-------|-------------|
| Hand-rolled `malloc`/`free` + `(ptr, len)` over core WASM memory | Component Model + `.wit` interfaces (`bindgen!` / `wit-bindgen`) |
| Creating a new `Engine` or compiling `.wasm` on every plugin call | Share one `Engine`; cache compiled `Component` / `InstancePre` |
| Running untrusted guests without fuel or epoch deadlines | Configure fuel or epoch interruption + `StoreLimitsBuilder` on every `Store` |
| Enabling `inherit_env`, `inherit_network`, `inherit_stdio`, or `/` preopen | Deny-by-default WASI; expose only explicit scoped WIT host imports |
| Copying large payloads per item across the WASM boundary | Batch `list<record>` inputs or expose host-backed WIT `resource` views |
| Calling synchronous WASM on an async executor thread | Use `Config::async_support(true)` + async yield, or offload to `spawn_blocking` |
| Reusing one mutable `Store` across untrusted tenants/sessions | Instantiate a fresh `Store` per task/session (or reset state explicitly) |
| Deserializing user-supplied precompiled `.cwasm` files | Compile `.wasm` bytecode via `Component::new`; reserve `.cwasm` for trusted host builds |

## Sandboxing, Limits & Security

- ❗ Bound both CPU and memory on every untrusted `Store`: enable `Config::consume_fuel(true)` or `Config::epoch_interruption(true)` (with a per-call budget/deadline) AND attach a `ResourceLimiter` (`StoreLimitsBuilder` capping linear memory bytes, table elements, and instance count per `tech-limits.md`). Without both, an infinite loop or memory bomb hangs or OOMs the host.
- ❗ Deny WASI capabilities by default: never call `inherit_env()`, `inherit_network()`, `inherit_args()`, or preopen host root directories for untrusted guests. Grant only explicit least-privilege WIT host imports (structured logging, scoped read-only queries) and validate every guest-supplied argument at the host import boundary (Section 4.2, `tech-limits.md`).
- ❗ Never deserialize untrusted precompiled `.cwasm` binaries (`Component::deserialize` is `unsafe` and executes native code without WASM validation). Accept only `.wasm` components from untrusted sources; use AOT `.cwasm` only for host-built/signed artifacts matching the exact `Engine` version.
- Bound `.wasm` input file size before reading (`tech-limits.md`), cap `Config::max_wasm_stack`, and cap live host `ResourceTable` entries per `Store` so a guest cannot exhaust host memory by leaking WIT handles.
- Convert guest traps and limit hits (`wasmtime::Error`, `Trap::OutOfFuel`, `Trap::Interrupt`) into structured `PluginError` variants (`Trapped`, `OutOfFuel`, `TimedOut`, `MemoryLimitExceeded`) — never let a guest failure panic the host.

```rust
use wasmtime::{Config, Engine, Store, StoreLimits, StoreLimitsBuilder};

/// Host state bound to one isolated WASM plugin `Store`.
struct HostState {
    limits: StoreLimits,
}

/// Build a sandboxed `Engine` and bounded `Store` for an untrusted plugin call.
fn create_bounded_store(max_memory_bytes: usize, fuel_budget: u64) -> wasmtime::Result<(Engine, Store<HostState>)> {
    let mut cfg = Config::new();
    cfg.wasm_component_model(true);
    cfg.consume_fuel(true);
    cfg.max_wasm_stack(512 * 1024);

    let engine = Engine::new(&cfg)?;
    let limits = StoreLimitsBuilder::new()
        .memory_size(max_memory_bytes)
        .table_elements(10_000)
        .instances(10)
        .build();

    let mut store = Store::new(&engine, HostState { limits });
    store.limiter(|state| &mut state.limits);
    store.set_fuel(fuel_budget)?;
    Ok((engine, store))
}
```

## Performance, Data Crossing & Async

- Treat every WIT `list<u8>`, `string`, and `record` parameter/return as a memory copy across linear memory: batch hot-path items per call, or keep large buffers on the host behind a WIT `resource` with bounded range reads.
- Pre-link each `Component` via `Linker::instantiate_pre(&component)` (`InstancePre`) so repeated instantiations skip linking; enable `PoolingAllocationConfig` only after profiling (`tech-rust-profiling.md`) shows instantiation overhead dominates.
- Never block a Tokio/async executor thread with synchronous WASM execution (`tech-rust.md` § Async & Thread safety): enable `Config::async_support(true)` with `fuel_async_yield_interval` / `epoch_deadline_async_yield_and_update`, or run sync `Store` calls on `spawn_blocking`.
- Never hold a host `Mutex`/`RwLock` while calling into a WASM export (guest imports can re-enter host code and deadlock).

## WIT Versioning & Evolution

- Version every WIT package explicitly (`package acme:inspector@1.0.0;`) and annotate additive items with `@since(version = …)`.
- Keep minor updates strictly additive (new interfaces, optional worlds, `@since` functions); bump major package version for breaking record/variant/signature changes and negotiate supported versions in the host loader.
- Point both host `wasmtime::component::bindgen!` and guest `wit-bindgen::generate!` at the same `wit/` path (`Sync:`) so contract drift fails compilation immediately.

## Testing & Verification

- ❗ Test the WASM host against real compiled `.wasm` fixture components (`wasm32-wasip2`) — never rely only on mocked host traits, which miss WIT binding drift, trap handling, and resource-limit enforcement.
- Keep fixture tests Contained (`tech-test.md` § Host safety) with short explicit fuel/epoch budgets so infinite-loop tests terminate in milliseconds:

| Fixture `.wasm` | Verifies |
|-----------------|----------|
| `fixture-valid` | Compilation, `InstancePre` instantiation, typed WIT calls, host import callbacks, bounded `ResourceTable` cleanup |
| `fixture-trap` | Guest `panic!`/`unreachable!` maps to `PluginError::Trapped`; host and sibling `Store`s keep running |
| `fixture-loop` | Infinite loop stops deterministically via fuel or epoch deadline (`OutOfFuel`/`TimedOut`) |
| `fixture-oom` | Allocation past `memory_size` fails via `StoreLimits` without exhausting host RAM |

```bash
cargo fmt --check
cargo clippy --all-targets --all-features -- -D warnings
cargo build --release --target wasm32-wasip2 -p <fixture-guest>
cargo test --release --workspace
```
