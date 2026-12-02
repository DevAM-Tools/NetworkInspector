# Rust Profiling

Load with `tech-rust.md` when a Rust measurement is needed (Section 3).

Never use profilers requiring admin, root, or kernel changes (Section 4.15): skip `samply` on Windows (ETW elevation) and whenever `perf_event_paranoid > 1` (WSL default: 2).

## Instrumentation (default, every OS)

Add `tracing`, `tracing-subscriber`, `tracing-chrome` (MIT) per Section 4.7 behind a binary `profiling` feature:

```toml
[features]
profiling = ["dep:tracing-subscriber", "dep:tracing-chrome"]

[dependencies]
tracing = "0.1"
tracing-subscriber = { version = "0.3", optional = true, default-features = false, features = ["registry", "std", "fmt"] }
tracing-chrome = { version = "0.7", optional = true }

[profile.profiling]
inherits = "release"
debug = true
```

```rust
/// Installs profiling subscribers; guard flushes `trace.json` on drop.
#[cfg(feature = "profiling")]
fn init_profiling() -> tracing_chrome::FlushGuard {
    use tracing_subscriber::prelude::*;
    let (chrome_layer, guard) = tracing_chrome::ChromeLayerBuilder::new().file("trace.json").build();
    // Agent-readable stderr: one line per closed span with time.busy.
    let timing_layer = tracing_subscriber::fmt::layer()
        .with_span_events(tracing_subscriber::fmt::format::FmtSpan::CLOSE)
        .with_ansi(false)
        .with_writer(std::io::stderr);
    tracing_subscriber::registry().with(chrome_layer).with(timing_layer).init();
    guard
}

#[tracing::instrument(level = "trace", skip_all)]
fn parse_batch(input: &[u8]) -> usize { /* … */ }

fn main() -> std::process::ExitCode {
    #[cfg(feature = "profiling")]
    let _profiling = init_profiling(); // keep alive until main returns
    // …
}
```

- Span coarse phases first, then narrow; use `skip_all` (never format args); span loops, not per-item bodies; emit spans in libs, install subscribers only in binaries.
- ❗ Return `ExitCode` from `main`: `std::process::exit` skips the guard and leaves `trace.json` empty.

```bash
cargo run --profile profiling --features profiling -- <args> 2> timings.txt
```

Read `timings.txt` (`close time.busy=…`); open `trace.json` in [Perfetto](https://ui.perfetto.dev).

## Sampling (only without elevated rights)

Use `samply` only on macOS or Linux where `cat /proc/sys/kernel/perf_event_paranoid` already prints `≤ 1` (never change it):
```bash
cargo build --profile profiling
samply record --save-only -o profile.json -- ./target/profiling/app
```
