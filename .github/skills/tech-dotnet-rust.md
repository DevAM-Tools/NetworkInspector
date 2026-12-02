# .NET → Rust Mapping

Load with `workflow-port-dotnet-rust.md`. Rust mechanics live in `tech-rust.md` (stable toolchain only; no nightly features such as `portable_simd`); this skill maps .NET constructs and semantics to Rust.

## 1) Mapping order

Decide in order for every construct: (1) what callers observe (`workflow-port-dotnet-rust.md` §2) → (2) `IM-*` form rule (§2) → (3) ownership class before body (§4) → (4) source optimization mapped/adapted/dropped (§6).

## 2) Idiom Map defaults

Form diffs below count as `ported` (MANIFEST may override/extend; numbers stay stable).

### Shape and naming
- `IM-01` Ctors → `new` (extras: `with_*`/`from_*`); parameterless struct state → `Default`.
- `IM-02` `PascalCase` → `snake_case`; property `X` → `x()` / `set_x()`; `IsX`/`HasX` → `is_x()`/`has_x()`; constants → `SCREAMING_SNAKE_CASE`.
- `IM-09` Overloads → distinct names by differing param (`parse`, `parse_with_options`) or trait over generic input; default params → separate fns or options struct whose `Default` matches **exact** defaults.
- `IM-29` Properties with logic → methods; public fields only for invariant-free plain data.
- `IM-31` Nested types → `outer::Inner` or `OuterInner`.
- `IM-32` `internal` → `pub(crate)`; `protected` → trait method or `pub(crate)` by use; `InternalsVisibleTo` tests → in-crate `#[cfg(test)]`.
- `IM-33` Assembly → crate; namespace → module path.

### Failure and absence
- `IM-03` `bool TryX(…, out T)` + throwing `X(…)` for same failure → one `fn x(…) -> Result<T, E>` (both rows point to it); lone `TryX` → `Result<T, E>` if multiple failure reasons, else `Option<T>`.
- `IM-04` Expected-failure exceptions → one error variant per exception type + condition (`Display` carries same facts; verbatim text only if MANIFEST requires).
- `IM-05` `out` param value on failure is unobservable with `Option`/`Result`.
- `IM-06` Multiple `out` params → tuple or named struct.
- `IM-07` Null guards on non-nullable ref params (`ArgumentNullException`, `is null`) → `n/a`; nullable `T?` → `Option<T>`.
- `IM-20` Count-or-zero / `-1` sentinels → `Result<usize, E>` / `Option<usize>` (same failure condition; buffer untouched on failure).
- `IM-34` Negative-count/size guards → `n/a` for unsigned Rust params (keep upper-bound checks).

### Traits
- `IM-08` `object`-typed members (`Equals(object)`, non-generic `IComparable`/`IEnumerable`) → typed traits; wrong-type branches → `n/a`.
- `IM-10` `IParsable<T>` / `ISpanParsable<T>` → `FromStr` (+ inherent `parse`); drop ignored `IFormatProvider`.
- `IM-11` `IEquatable<T>`, `IComparable<T>`, `==`, `<`… → consistent `PartialEq`, `Eq`, `PartialOrd`, `Ord`.
- `IM-12` `ToString()` → `Display`; owned text → `to_text()`.
- `IM-13` `record` / `record struct` value equality → derives over same fields.
- `IM-14` `GetHashCode` values not ported (only `Eq`/`Hash` consistency), unless persisted/emitted.
- `IM-15` Interfaces → traits; generic constraints → generics; `dyn` only for heterogeneous storage.
- `IM-16` Closed assembly abstract hierarchy → enum (or sealed trait); open → trait.
- `IM-17` Static classes → module fns; extension methods → inherent fns (own types) or extension trait (foreign).
- `IM-27` Generic math (`INumber<T>`…) → traits for used types.

### Resources, iteration, events, async
- `IM-18` `IDisposable` → `Drop` (fallible/flushable → `close(self) -> Result<…>` + best-effort `Drop`; `ObjectDisposedException` → `n/a` when consuming `self` forbids reuse).
- `IM-19` `IEnumerable<T>` → `impl Iterator<Item = T>` or named iterator; `List<T>`/`IReadOnlyList<T>` → `Vec<T>`/`&[T]` (preserve observable lazy re-enumeration).
- `IM-24` Events/delegates → observer trait or owned callback + unsubscribe handle (preserve invocation order).
- `IM-25` `async Task<T>` → MANIFEST hard spot (sync fn if no real I/O awaits).
- `IM-26` `CancellationToken` → MANIFEST hard-spot cancel flag.
- `IM-28` `const`/`static readonly` → `const`/`static`; static ctor → `LazyLock`/`OnceLock`.

### Text, formatting, enums
- `IM-21` Ignored `format`/`IFormatProvider` → drop; used format strings → format enum; invariant culture unless source intentionally localizes (hard spot).
- `IM-22` TLS/pooled temp text (`TempString`, rented `char[]`) → `InlineText<N>` or caller buffer.
- `IM-23` ASCII `Span<char>` output → `&mut [u8]` UTF-8.
- `IM-30` Closed internal enum → Rust `enum`. Wire/file/cast enum → newtype `struct Kind(u16)` + consts (C# enums are open; preserve numeric `ToString()` for unknown values). `[Flags]` → newtype + bit consts + `BitOr`/`BitAnd`.

## 3) Semantic traps

Check every touched trap in the source walk; any outcome change becomes a behavior item.

- **Strings:** `Length`/indexers/`Substring`/`IndexOf` count **UTF-16 units** (`str::len` counts UTF-8 bytes — prove ASCII or use `encode_utf16().count()`). Unpaired surrogates cannot live in `str` (decide). .NET ordinal compares UTF-16 units (`str::Ord` compares code points — differs for U+10000+ vs U+E000–U+FFFF; use `encode_utf16` compare if sorted). Argument-less `StartsWith`/`EndsWith`/`IndexOf`/`Compare`/`ToUpper`/`ToLower` are culture-sensitive (`Ordinal`/`Invariant` → byte/ASCII). `ToUpperInvariant` is 1:1 char (`str::to_uppercase` expands `ß` → `SS`). `UTF8.GetString` replaces invalid bytes with U+FFFD (`from_utf8_lossy`); `ASCII` replaces with `?`; `File.ReadAllText` strips BOM (`fs::read_to_string` keeps it). `int.Parse`/`NumberStyles.Integer` accept whitespace + sign (`str::parse` rejects whitespace); `HexNumber` rejects `0x`. Match `X2`/`x2`/`D`/`N`/padding/two's-complement negative hex exactly.
- **Numbers:** C# arithmetic wraps unchecked by default (`wrapping_*` vs `checked_*`); shift counts mask (`wrapping_shl`); int div-by-zero throws (map, never panic). `Math.Round` rounds half to even (`f64::round_ties_even`, not `f64::round`). `double.ToString()` exponent formatting differs from `{}` (`1E+20` vs plain digits) — match exact rule. `double.Equals(NaN, NaN)` is `true` (used by records; use `to_bits` when relied on). Never map `decimal` to `f64` (use approved decimal crate or scaled int). Keep persisted/wire integer widths exact (`i32` stays `i32`).
- **Collections & order:** `Dictionary` enumerates in insertion order without removals (`HashMap` is random → use `Vec`+index map or `BTreeMap` if order observable); `Dictionary.Add` throws on duplicate (`insert` overwrites); indexer throws `KeyNotFoundException` (`get` returns `Option`). `List.Sort`/`Array.Sort` are unstable vs LINQ `OrderBy` stable (prove equal-key order with fixture). `Distinct` keeps first; `GroupBy` orders by first appearance; `ToDictionary` throws on duplicates; LINQ re-runs lazily on each enumeration.
- **Types & lifetime:** Unoverridden class equality uses reference identity (`ReferenceEquals`, class `==`, class dict keys); `default(T)` of structs is all-zero (`Default` must match); static ctors run lazily once (`LazyLock`); finalizer handle release moves to `Drop`.
- **Concurrency & time:** ❗ `lock`/Monitor is **reentrant** (`Mutex` deadlocks on re-entry — redesign to lock once at boundary and pass `&mut` inward before porting). `Monitor.Wait`/`Pulse` → `Condvar` + predicate loop. .NET reference writes safely publish (`Release`/`Acquire` atomics for lock-free publication; `Interlocked.*` → `SeqCst` or justified weaker; `Volatile.Read`/`Write` → `Acquire`/`Release`). `DateTime` ticks = 100 ns (`Kind`/local observable); `Stopwatch` → `Instant`; match `TimeSpan` text exactly.
- **Hidden meaning (hard spots):** Reflection, `dynamic`, expression trees, `AssemblyLoadContext`, DI containers, source generators → explicit registration/`macro_rules!`/`const` tables/`build.rs`. Backtracking regex (lookaround/backreferences) not in `regex` crate → hard spot.

## 4) Memory and ownership

Turn GC object graphs into an **ownership tree plus indices**; record ownership and rejected C#-shaped form in unit **Design** before body.

| C# reference | Rust form |
|--------------|-----------|
| Owned child (1 owner) | Value field, or `Box<T>` if recursive/large |
| Parent back-reference | Index into owner's arena, or pass parent param |
| Shared immutable after build | `&'a T` (scoped), `Arc<T>` (cross-thread), `Rc<T>` (single-thread) |
| Shared mutable | Arena + index owned by one place; sync only where source syncs |
| Lazy cache | `Option<T>` / `OnceLock<T>` / `OnceCell<T>` |
| Observer / callback | `Box<dyn Trait>` owned by subject, or channel |
| Recycled pooled object | Owner free list + `clear()` |

**Ladder (first workable class wins):** Owned `T` → `&T`/`&mut T` → `Copy` (small bitwise value) → `Clone` (snapshot; state cost) → `Box<T>`/`Box<[T]>` (recursive/large, not "was a class") → Arena + index/generational index → `Arc<T>`/`Rc<T>` (acyclic, immutable or documented interior mut) → `Mutex`/`RwLock`/atomics (matching source sync) → `unsafe` (MANIFEST sites only).

❗ Never introduce `Arc<Mutex<_>>` or `Rc<RefCell<_>>` to imitate GC aliasing; design an owner with indices first, or book `BL-*`.

- **Node trees:** `Vec<Node>` + `u32` indices + parent index (recycle by clearing length). **Shared buffer views:** `&'a [u8]` or `Arc<[u8]>` + offset/len. **Startup registries:** build with `&mut`, freeze into `Arc<Registry>` (`static` only if MANIFEST approves). **DI lifetimes:** Transient → owned `T`; Scoped → borrowed from scope; Singleton → process root (singleton holding scoped = lifetime error, never mask with `Arc`).
- **Allocation discipline:** follow `tech-rust.md` § Performance and allocation. Note: default `HashMap` (SipHash) is slower than .NET `Dictionary` on integer keys — use an approved fast hasher for internal integer maps; keep SipHash for untrusted keys.

## 5) Strings and `Text`

`Text` is the port's 16-byte owned string handle (absent, inline ≤ 15 B, static, shared single ref-counted block, lazy). If the workspace lacks it, the first unit needing `Text` builds it to this exact contract (MANIFEST-approved `unsafe` site; contract changes require `BL-*`):

- **Layout (64-bit; 32-bit is MANIFEST decision):** `size_of::<Text>() == 16`, `align_of == 8`, `size_of::<Option<Text>>() == 16` via a `#[repr(u8)]` niche tag enum (16 inline-length variants `0..=15` + absent, static, shared, lazy — never raw `u8`).
- **Forms:**

| Form | Storage | Allocates | Clone |
|------|---------|-----------|-------|
| absent | tag only (distinct from empty `""`) | no | copy |
| inline | ≤ 15 UTF-8 bytes in handle (never truncates; ≥ 16 B → shared) | no | copy |
| static | `&'static str` ptr + len (`const fn from_static`) | no | copy |
| shared | 1 heap block: header (atomic refcount, len) + bytes (not `Arc<String>`/`Arc<str>` behind box) | once | atomic inc |
| lazy | ref-counted node: recipe (fn ptr + captures) + once-baked `Text` | once | atomic inc |

- **Construction & access:** `Text::new(&str)` / `From<&str>` / `From<String>` inline ≤ 15 B else single shared block; `Text::format(fmt::Arguments)` formats into 15-byte stack buffer first, then exact single shared alloc (no temp `String`); `Text::absent()` ≠ `Text::new("")`; `as_str()` / `Deref<Target = str>` bakes lazy once (thread-safe); `is_absent()`, `len()` (UTF-8 bytes; separate UTF-16 method if needed), `is_empty()`.
- **Equality, hash, ordering:** inline/static/shared compare and hash **by content** (byte-wise ordinal); lazy compares/hashes by **recipe identity** (never equal to concrete). ❗ Never use `Text::lazy` where callers observe equality, hashing, or map-key lookup. Do not implement `Borrow<str>` or `Ord` on `Text` (use concrete-only `TextKey` for `&str` map lookups / sorted collections, and explicit `cmp_content`).
- **Memory & threads:** `Send + Sync`; `Arc` refcount protocol (`Relaxed` inc, `Release` dec, `Acquire` fence before drop); `Debug` prints form + content (`lazy(unbaked)` until baked); `Display` prints content (baking lazy).
- **Required tests:** compile-time `size_of::<Text>() == 16` & `Option<Text> == 16`; 15/16 B boundary incl. multi-byte last char; empty vs absent; cross-form Eq/Hash + lazy ≠ concrete; alloc-counting clone/drop leak/double-free test; multi-thread clone/drop & single lazy bake; Miri if MANIFEST lists it.

| C# use | Rust |
|--------|------|
| Read-only param (`string`, `ReadOnlySpan<char>`) | `&str` |
| Stored/returned immutable text | `Text` (display-only absent: `Text::absent()`) |
| Literal / `const` / `static readonly` / interned | `Text::from_static` / `&'static str` |
| `StringBuilder` / interpolation | `Text::format(format_args!(…))` (`String` only inside building loops) |
| Fixed max short text (`stackalloc char[N]`, `TryFormat`, hot path > 15 B) | `InlineText<N>` (stack `[u8; N]` + len, `Deref<str>`) or `&mut [u8]` |
| `string?` | `Option<Text>` / param `Option<&str>` |
| Display text rarely read | `Text::lazy` (only when equality/hash unobserved) |
| UTF-16 `char` work | `u16` (`char` only for code points) |

## 6) Optimizations

Record every source optimization as **mapped**, **adapted**, or **dropped** (never drop to make a hot path slower than .NET).

- **Mapped:** `Span`/`ReadOnlySpan` → `&mut [T]`/`&[T]` · `stackalloc`/`[InlineArray]` → `[T; N]` · `readonly struct`/`in` → `Copy`/`&T` · `ref struct` → lifetime struct · `BinaryPrimitives` → `from/to_{be,le}_bytes` · `AggressiveInlining` → `#[inline]` · `Lazy<T>` → `OnceLock`/`LazyLock`/`OnceCell` · `Interlocked`/`Volatile` → atomics · `string.Intern` → `&'static str`/`Text::from_static` · `IUtf8SpanFormattable` → `&mut [u8]` · static abstract members → trait assoc fns/consts.
- **Adapted:** `ArrayPool`/`MemoryPool` → caller reusable buffer · `ObjectPool` → owner free list + `clear()` · `[ThreadStatic]` → caller buffer or `thread_local!` (never across `.await`) · `Memory<T>` → `&'a [T]` or `Arc<[T]>` + range · SIMD (`Vector128/256/512`, `Avx2`, `Sse`, `AdvSimd`) → `std::arch` + runtime feature detect + bit-identical scalar fallback · `SearchValues`/`IndexOfAny` → approved `memchr` or measured LLVM loop · `FrozenDictionary`/`FrozenSet` → `match`, sorted slice + `binary_search`, `const` tables · `Unsafe.As`/`MemoryMarshal` → iterators, `chunks_exact`, slice patterns (`get_unchecked` only at approved `unsafe`) · `[SkipLocalsInit]` → zero init or approved `MaybeUninit` · `sealed` devirt → generics/enum dispatch · source generators → `macro_rules!`/`const fn`/`build.rs` · `ConcurrentDictionary` → sharded `RwLock<HashMap>` or approved crate · hot `lock` → single owner `&mut`/atomics/matching lock · `ValueTask` pooling → sync fn or plain future.
- **Dropped:** GC tuning (`GC.KeepAlive`, `GCSettings`, LOH, `fixed`/`GCHandle`), generic boxing avoidance, Tiered/R2R/`AggressiveOptimization`, GC-only `WeakReference`/`ConditionalWeakTable`.
- **Rust wins:** data-carrying enums + niche `Option`, monomorphization/`const` generics, borrowed parse slices (`&'a [u8]`), dense `Vec`/SoA without object headers or write barriers, arenas.

## 7) `unsafe`

Follow `tech-rust.md` § Lints and suppressions and § Security (`#![forbid(unsafe_code)]`, `#[expect]`, `// SAFETY:`). Allow `unsafe` only at MANIFEST-approved sites (`Text`, SIMD kernels, OS calls); any new site is `BL-*`. Cover every `unsafe` block with an exercising test (plus Miri for pure-Rust sites when MANIFEST lists Miri).
