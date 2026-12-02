# C# Standards

Load when `*.cs` is in scope. C# mechanisms for Section 4 (section order matches `tech-rust.md` and `tech-python.md`).

## Language

- Target `net10.0`, C# 14 (`netstandard2.0` for source generators: `tech-sourcegen.md`). Apply `tech-solution.md` (nullable, analyzers, warnings-as-errors, `CSharpStyleChecker 3.1.0+`, `InvariantStringHelper 1.*` on `net6.0+`).
- Indent 4 spaces.

### Line length and formatting

- `CSharpStyleChecker 3.1.0+` enforces `120` visible chars (`CSC001`) with built-in formatting (no second formatter package). Override in `.editorconfig` only when needed:
```ini
[*.cs]
build_property.csc_max_line_length = 120
```
- After C# edits that may exceed width, run the `CSC001` formatter (append `--include <files>` for file-scoped edits), then verify with Release build (`CSC001` is a compiler error, so no separate `--verify-no-changes` pass is needed):
```sh
dotnet restore App.csproj
dotnet format analyzers App.csproj --no-restore --diagnostics CSC001
dotnet build App.csproj -c Release --no-restore
```
- Fix remaining `CSC001` errors manually: reflow structured XML (`<code>`, tables, lists, `Sync:`) and split long interpolation holes with `+`-joined `$""` segments (§ Style); rebuild until clean.

## Naming

- Ban `var`; use target-typed `new()` / `[]` (`CSC002`, `CSC008`).
- Name private fields, properties, methods, and statics of the outer type `_PascalCase` (`CSC003`; exempt: private nested types, explicit interface impls, local functions, PascalCase test methods per `tech-tunit.md`, top-level entry point).
- Name `CancellationToken` parameters `cancellationToken`; suffix awaitables `Async`.

## Files and usings

- Use file-scoped namespaces. Put global usings only in `GlobalUsings.cs` (`CSC005`; grouping/sort order: `tech-solution.md`); file-local aliases allowed.
- Group each file into `#region` blocks by responsibility or flow stage in call order, each holding its fields, members, and private helpers. Name regions for what they do (`Row parsing`, `Duplicate check`), never by member kind (`Fields`, `Properties`, `Public API`, `Private helpers`); put shared state/construction first (e.g. `Configuration and state`).
- One-off file-based app (Section 4.7, .NET 10+): place one `.cs` outside `.csproj` trees, set UTF-8 console (§ Console and files), run `dotnet run --file <path>`.

## Style

- ❗ Pass `CultureInfo.InvariantCulture` to every parse and format call unless another locale is required.
- Interpolate via `Invariant($"…")` (`global using static InvariantStringHelper.InvariantText;`) or `StringBuilder.Append(CultureInfo.InvariantCulture, $"…")`; ban bare `$"…"` and `FormattableString.Invariant` on `net6.0+` (`CSC009`). Join wrapped segments with `+` prefixing every segment with `$` (even literals) for one handler. On `netstandard2.0` (analyzers/generators), use `global using static System.FormattableString;`.

```csharp
string message = Invariant(
    $"Rejection rate: {rate:P1}, "
    + $"count={count}");
string text = value.ToString(CultureInfo.InvariantCulture);
if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) { /* … */ }
```

- Brace every control-flow block. Keep one callable exit per line (`CSC006`); put each `?:`, switch expression, `??`, `??=` arm on its own line:
```csharp
// Wrong: return TryRead(out Item item) ? item : Fallback();
// Right:
return TryRead(out Item item)
    ? item
    : Fallback();
```
- Use expression bodies for single expressions, `using` declarations for method-scoped disposables, `sealed` on non-base classes, `readonly` on non-mutated fields.

## Types and API design

- Prefer auto-properties (field only when `volatile`). Pick least visibility/setter: `get` → `init` → `private set` → `set`.
- Model data as `readonly record struct` (small values) or `record` class (large/polymorphic).
- Use primary constructors when construction only stores params (document `<param>` on type; reference params directly, copy only to expose/mutate, never assign to param). Use explicit constructors when guards/statements must run (guards return `void`).
- Accept `ReadOnlySpan<T>` when callee does not store input.
- ❗ Keep read-only interface properties read-only in every implementation (`{ get; }` in ctor or `init` — never `set`/`private set`/`protected set` or non-readonly positional `record struct`, which the compiler misses). Declare `{ get; init; }` on the interface only when all impls support object initializers (CS8854 rejects `set`; validate in `init`):
```csharp
public interface IExportInfo { string Name { get; } }
public sealed class ExportInfo(string name) : IExportInfo { public string Name { get; } = name; } // Right
public sealed record ExportSnapshot(string Name) : IExportInfo;                                   // Right
public sealed class MutableExportInfo : IExportInfo { public string Name { get; set; } = ""; }    // Wrong
```
- Validate parameters with built-in guards: `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrEmpty` / `ThrowIfNullOrWhiteSpace`, `ArgumentOutOfRangeException.ThrowIfNegative` / `ThrowIfNegativeOrZero` / `ThrowIfGreaterThan` / `ThrowIfLessThan`, `ObjectDisposedException.ThrowIf`.
- ❗ Use null-forgiving `!` only with a same-line comment naming the invariant. Annotate `Try*` outputs with `[NotNullWhen(true)]`.
- Return expected failures via `Try*`, result types, or error codes with `out` error detail (Section 4.1); use thread-local last-error only when `out` is impossible (document accessor, lifecycle, per-thread semantics):
```csharp
public bool TryPair(string productionPath, out int index, out PairError error);
public readonly record struct PairError(PairErrorCode Code, string Message);
public enum PairErrorCode { None, PathEmpty, NotFound }
```

## Errors and logging

- Throw only for bugs, broken invariants, or unhandleable boundary failures (I/O, config, external services).
- ❗ Rethrow with `throw;` (wrap with `innerException`). Never write empty `catch`; catch `Exception` only at top-level boundaries (`Main`, request pipeline, worker loop), log, then rethrow/convert — elsewhere catch specific types + `when`. Let `OperationCanceledException` propagate unlogged.
- Seal custom `*Exception` types from closest framework base; keep secrets out of messages.
- Inject `ILogger<T>` (never configure providers/levels in libraries; never use `Console`/`Trace` for library errors). Log only via `[LoggerMessage]` with constant templates and stable `EventId` (`CA1848`, `CA2254`):
```csharp
internal static partial class ExportLog
{
    [LoggerMessage(EventId = 1001, Level = LogLevel.Warning, Message = "Export {ExportName} rejected: {Reason}")]
    public static partial void ExportRejected(ILogger logger, string exportName, string reason);
}
// Wrong: _Logger.LogWarning($"Export {name} rejected: {reason}");
// Right:
ExportLog.ExportRejected(_Logger, name, reason);
```

## Lints and suppressions

- `CSharpStyleChecker` compiler errors: line length (`CSC001`), `var` (`CSC002`), `_PascalCase` (`CSC003`), sync-over-async (`CSC004`), file-top `using` (`CSC005`), one exit/line (`CSC006`), `volatile` RMW (`CSC007`), target-typed `new()`/`[]` (`CSC008`), invariant interpolation (`CSC009`). Libraries enable `CA2007`; `IDE0005`/`IDE1006`: `tech-solution.md`.
- Suppressions (`#pragma`, `SuppressMessage`, `NoWarn`, `WarningsNotAsErrors`) require user approval (Section 4.1; MSBuild `<NoWarn>` template in `tech-solution.md`). Include **Id**, **Why**, **Scope** (restore `#pragma`), and **Why global** for global suppressions:
```csharp
#pragma warning disable CA1859 // Id: CA1859. Why: {why}. Scope: this method. User approved.
#pragma warning restore CA1859
[SuppressMessage("Performance", "CA1859:...", Justification = "Id: CA1859. Why: {why}. User approved.")]
```

## Comments and docs

Mechanisms for `tech-docs.md` (`tech-instructions.md` § New language skill):
- XML docs (`<summary>`, `<param>`, `<returns>`, `<exception cref="…">`, `<remarks>`, `<example>` on public entries); state thread safety in `<summary>` unless immutable/readonly struct/DTO/enum. Build lints `CS1591`/`CS1574`/`CS1584` cover public items and crefs; review checks private/internal items.
- `<seealso cref="…"/>` for Related (`<remarks>` reason if non-obvious), `<see cref="…"/>`/`<paramref name="…"/>` in prose, `Sync:` in `<remarks>`, and `#region` blocks per § Files and usings.

```csharp
/// <summary>Streams one invoice CSV file into an <see cref="InvoiceBatch"/>.</summary>
/// <remarks>
/// Bounded by longest row. Not thread-safe: one reader per file.
/// Architecture: docs/architecture.md § Import. Sync: README.md § Options (--input).
/// </remarks>
/// <seealso cref="InvoiceBatch"/>
internal sealed class InvoiceReader
{
    /// <summary>Reads the invoice file at <paramref name="path"/>.</summary>
    /// <param name="path">Absolute or working-directory-relative path.</param>
    /// <param name="batch">Invoices when <see langword="true"/>.</param>
    /// <param name="error">Failure reason when <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when readable invoice CSV.</returns>
    public bool TryRead(string path, [NotNullWhen(true)] out InvoiceBatch? batch, out InvoiceReadError error)
    {
        // --supplier wins: bypass index lookup.
        if (_OverrideSupplier is not null)
        {
            return _TryReadFor(_OverrideSupplier, path, out batch, out error);
        }

        // Immutable after Build; ordinal-ignore-case matches case-insensitive file systems.
        SupplierIndex index = SupplierIndex.Build(_Root);
        return _TryReadFor(index.Find(path), path, out batch, out error);
    }
}
```

## Integer arithmetic

Use `checked`, widen, or validate at boundaries (Section 4.1). Narrow with `checked((int)value)` or `int.CreateChecked(value)` — never bare casts. Use `unchecked` only on hot paths with documented safe ranges.

## Security

- **SQL:** parameterized queries (`command.Parameters`, Dapper params, EF Core LINQ/`FromSqlInterpolated`); never string-built SQL.
- **Processes:** `UseShellExecute = false` + `ArgumentList.Add`; never `cmd /c` or `sh -c` with input.
- **Deserialization:** `System.Text.Json` into concrete types (only closed `[JsonDerivedType]` polymorphism); Newtonsoft: `TypeNameHandling.None`.
- **XML:** `DtdProcessing.Prohibit` + `XmlResolver = null`.
- **Regex:** set match timeout or `RegexOptions.NonBacktracking` (`[GeneratedRegex(pattern, RegexOptions.None, matchTimeoutMilliseconds: 100)]`).
- **Paths:** resolve and confirm inside root:
```csharp
public static bool TryResolveInside(string root, string relative, [NotNullWhen(true)] out string? fullPath)
{
    // GetFullPath normalizes ".."; Windows is case-insensitive.
    string baseDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
    string candidate = Path.GetFullPath(Path.Join(baseDirectory, relative));
    StringComparison cmp = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;
    fullPath = candidate.StartsWith(baseDirectory, cmp) ? candidate : null;
    return fullPath is not null;
}
```
- **Secrets:** load from config/secrets/vault; generate with `RandomNumberGenerator`; compare with `CryptographicOperations.FixedTimeEquals`.
- **Limits** (`tech-limits.md`): use `NetworkInspector.Limits` + `NetworkInspector.Settings`; without them, one `sealed record` per boundary validated in `Try` factory (libs) or `IValidateOptions<T>` + `ValidateOnStart()` (apps), fixed reference-machine default, `const` for format facts, security comment at definition.

## Async

- Ban `.Result`, `.Wait()`, `.GetAwaiter().GetResult()` (`CSC004`). Put `CancellationToken cancellationToken` last (`= default` public only) and forward everywhere.
- ❗ Forbid `async void` (except UI event handlers), await with `ConfigureAwait(false)` in libraries (including `await using (resource.ConfigureAwait(false))`; omit in ASP.NET Core/Blazor app code), and await any `ValueTask` at most once (`.AsTask()` for multiple).
- Bound external waits (`WaitAsync`/`CancelAfter`); never wrap sync work in `Task.Run` inside libraries; use `SemaphoreSlim.WaitAsync` + `try`/`finally` for exclusion across `await`.

## Thread safety

- Mark lock-free shared fields `volatile` or access via `Volatile`/`Interlocked`; use `Interlocked` for RMW (`++`/`--`/`+=` on `volatile` = `CSC007`).
- Primitive ladder (Section 4.3): no sharing → `Interlocked`/`Volatile` → `Lazy<T>`/`LazyInitializer` → `System.Threading.Lock` → `SemaphoreSlim`/`Channel<T>` (`ReaderWriterLockSlim` only for long read-dominated sections). Name threads and set `CultureInfo.InvariantCulture`.

## Performance and allocation

- Allocate in order (Section 4.4): stack (`Span<T>`, `stackalloc`) → reuse (recycled objects, `ArrayPool<T>` returned in `finally`, `[ThreadStatic]` scratch never across `await`) → shared slab → heap.
- Avoid everywhere: LINQ chains, capturing lambdas (use `static`), boxing, `params` arrays, loop string concat, `ToList()`/`ToArray()`, `Enum.ToString()`, `string.Split` where span slices work. Pre-size collections/builders; precompute immutable lookups (`static readonly`, `FrozenDictionary`, `SearchValues<T>`). Keep arrays `< ~85 KB` (LOH / gen 2) or pool them; let short-lived objects die in gen 0 (never cache per-item objects). Use `ref struct` for hot stack readers/builders; `GC.AllocateUninitializedArray` only when fully written before read.
- ❗ On hot paths: ban LINQ, closures, `IEnumerable` enumerators, and `async` state machines when a sync path exists.

```csharp
// Wrong: int[] lengths = names.Select(name => name.Length).ToArray();
// Right:
int[] lengths = ArrayPool<int>.Shared.Rent(names.Count);
try
{
    for (int i = 0; i < names.Count; i++) { lengths[i] = names[i].Length; }
    Process(lengths.AsSpan(0, names.Count)); // slice filled count only
}
finally { ArrayPool<int>.Shared.Return(lengths); }
```

- **Representation & I/O:** use `readonly struct` IDs/values, tagged unions (inline payload + discriminant), index-linked chunked arrays (single writer, `Volatile` readers), bitsets (alias → 1 clone → mutate), lazy nested expansion, `ReadOnlySpan<T>`/`ReadOnlyMemory<T>`, `ISpanFormattable`/`IUtf8SpanFormattable`/`u8` literals. Stream files (`FileStream`, `StreamReader`, `PipeReader`, `MemoryMappedFile` for large random access); never `File.ReadAllText`/`ReadAllBytes` on unbounded files.
- **Dispatch & compute:** precompute dense dispatch tables; keep `virtual`/interfaces at boundaries and concrete delegates/generic structs in loops; `[MethodImpl(AggressiveInlining)]` on tiny measured helpers, `NoInlining` on throw helpers; source-generate tables/parsers (no hot reflection); hot-path sharing via single writer + `Volatile` publish + `Interlocked` RMW + COW (publish related arrays as one object, value before flag, coalesce wakeups, `SpinLock` only ultra-short never across `await`). SIMD after profiling: widest first via `IsHardwareAccelerated` (`Vector512` → `Vector256` → `Vector128` → scalar; never gate 512-bit on `Avx512F.IsSupported`; same tests all paths); `BinaryPrimitives` for endianness.
- Profiling: load `tech-csharp-profiling.md` when measuring (Section 3).

## Console and files, Tests, Dependencies, Copyright, Commands

- Console UTF-8 (Section 4.7): `Console.OutputEncoding = Encoding.UTF8; Console.InputEncoding = Encoding.UTF8;`
- Tests: `tech-test.md` + `tech-tunit.md` (UI: `tech-playwright.md`). Dependencies/vulnerable packages: Section 4.7 + `tech-solution.md`. Copyright: `// {copyright}` from `COPYRIGHT` (`.cs`/`.razor.cs`).

```bash
dotnet build path/Proj.Tests/Proj.Tests.csproj -c Release
dotnet test --project path/Proj.Tests/Proj.Tests.csproj -c Release --no-build
dotnet build path/App.slnx -c Release
dotnet list path/App.slnx package --vulnerable --include-transitive
```

Filter tests per `tech-tunit.md`; verify in Release; PDB/lock errors → Section 4.14.
