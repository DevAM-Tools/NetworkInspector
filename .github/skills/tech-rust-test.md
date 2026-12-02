# Rust Test Rules

Load when Rust tests (`#[cfg(test)]`, `tests/`) are in scope. Case design: `tech-test.md`. Language: `tech-rust.md`.

## Layout

Put unit tests in `#[cfg(test)]` beside code, integration tests in `tests/`, named `unit_scenario_expected` (`tech-test.md`).

## Commands

Filter when a full crate run is not required (`tech-test.md` § Runs):

```bash
# Exact match (full module path)
cargo test --release parser::tests::parse_empty_input_returns_none -- --exact
# Substring match
cargo test --release parse_empty_input
cargo test --release
```

❗ Treat a filtered run printing `running 0 tests` across all targets as a failed `Verify` even though Cargo exits `0`. Fix the filter; never report green.

## Authoring

Assert `Err` explicitly (never `unwrap` on error paths); cover `Ok`, `Err`, `?`, and every documented panic:
```rust
assert!(matches!(pair(Path::new("")), Err(PairError::Empty)));
```

## Host tests

- Mark approved Visible/Global/Heavy tests (`tech-test.md` § Host safety) `#[ignore = "host: {effect}"]` (run via `cargo test --release {name} -- --ignored`).
- Group process-starting tests in one integration target and cap concurrency (`cargo test --release --test {target} -- --test-threads={cores/2}`, `tech-test.md` § Resource budget); document that command in the target module doc.
