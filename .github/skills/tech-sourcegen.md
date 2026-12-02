# Source Generator Rules

Load when generator code or `IIncrementalGenerator` is in scope (extends Sections 4.1–4.6).

## Architecture

- Implement new generators with `IIncrementalGenerator`; avoid `ISourceGenerator` or walking `Compilation.SyntaxTrees` unless commented why incremental is impossible. Keep pipelines deterministic and side-effect free.

```csharp
// Wrong: context.Compilation.SyntaxTrees in ISourceGenerator.Execute
// Right: SyntaxProvider / ForAttributeWithMetadataName on IIncrementalGenerator
```

## Target framework

- Target `netstandard2.0` (`tech-solution.md`). Carve-out to `tech-csharp.md`: unavailable APIs (`FrozenDictionary`, `SearchValues`, `Vector128`/`Vector256`, `ArgumentNullException.ThrowIfNull`, `System.Threading.Lock`, `required`, `InvariantStringHelper`) use `netstandard2.0` equivalents (`Dictionary` built once, `if (x is null) throw new ArgumentNullException(nameof(x));`, `lock` on private `object`, `FormattableString.Invariant`).
- Target the **consumer's** framework in generated code only after checking consumer language version or available types.

## Generated Code & Symbols

- Emit code following Section 4 that compiles with zero warnings under consumer build settings; fix the generator instead of suppressing in the consumer.
- Use `nameof(...)` and `typeof(...)` instead of hard-coded symbol strings; use a literal only when required by the API and comment why.

## Verification & Commands

- Test functional output and incremental recomputation scope (`tech-test.md` + `tech-tunit.md`); rebuild consumer in Release warning-free.

```bash
dotnet build path/Generator.csproj -c Release
dotnet test --project path/Generator.Tests.csproj -c Release
```
