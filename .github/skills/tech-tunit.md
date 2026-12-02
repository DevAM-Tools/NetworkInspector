# TUnit Testing Rules

Load when `*Tests.cs`, `{Project}.Tests`, `{App}.UiTest`, C# Playwright UI tests, or `global.json` are in scope. Case design: `tech-test.md`. Browser journeys: `tech-playwright.md`.

## Scope & Framework

- Unit tests: `{Project}.Tests` (bUnit for Blazor components, `tech-blazor.md`). Browser journeys: dedicated `{App}.UiTest` with `TUnit` + `TUnit.Playwright` (`tech-playwright.md`; never in `.Tests`).
- ❗ **TUnit only** — unit, bUnit, and C# UI tests. Never add or migrate to xUnit, NUnit, MSTest, FluentAssertions, or `Microsoft.Playwright.{NUnit,MSTest,Xunit}`.

| Wrong (xUnit/NUnit) | Use instead (TUnit) |
|---------------------|---------------------|
| `[Fact]` / `[TestMethod]` | `[Test]` on `async Task` |
| `Assert.Equal(...)` | `await Assert.That(actual).IsEqualTo(...)` |
| `[Theory]` + `[InlineData]` | `[Test]` + `[Arguments(...)]` / `[MethodDataSource]` |
| `IClassFixture<T>` / `[SetUp]` | `[Before(Class)]` / `[Before(Test)]` |
| `PackageReference` xunit/nunit/`Microsoft.Playwright.NUnit` | Remove — `.Tests`: `TUnit`; `{App}.UiTest`: `TUnit` + `TUnit.Playwright` |

Repo-root `global.json` — require `10.0.100` with `"rollForward": "latestMajor"` (accepts `11.x`+; never `latestFeature`/`latestPatch` or exact pin):
```json
{
  "sdk": { "version": "10.0.100", "rollForward": "latestMajor" },
  "test": { "runner": "Microsoft.Testing.Platform" }
}
```

## Structure

- Name test project `<ProductionProjectName>.Tests` mirroring prod namespaces/folders; one file per class `<ClassName>Tests.cs` (not `*.Tests.cs`); shared helpers in `Helpers/`.
- Name test methods and data sources **PascalCase without underscores** (`ParseEmptyInputReturnsNone`, `MethodScenarioData`).

```csharp
[Test]
public async Task ParseEmptyInputReturnsNone()
```

## Authoring

Always await async calls, pass `CancellationToken` to cancellable APIs, assert exceptions with `Throws<T>`:
```csharp
await Assert.That(async () => await sut.PairAsync(path)).Throws<IOException>();
```

## Fixtures and parallelism

- Verify Windows deliberate crash tests exit without OS crash dialogs in the target runner before unattended runs.
- Use `[Before/After(Test)]` for per-test setup, `[Before/After(Class)]` for class resources, and `IAsyncDisposable` on resource-holding test classes.
- Keep tests parallel-safe (no shared mutable statics); document any `[NotInParallel]` reason in XML.
- Cap process/browser-starting test projects (`{App}.UiTest`, process integration tests) once at assembly level (`tech-test.md` § Resource budget):

```csharp
[assembly: ParallelLimiter<HostProcessLimit>]

/// <summary>Caps concurrent process/browser tests to keep host responsive. Stateless.</summary>
internal sealed class HostProcessLimit : IParallelLimit
{
    public int Limit { get; } = Math.Max(1, Environment.ProcessorCount / 2);
}
```

- Mark approved Visible/Global/Heavy tests (`tech-test.md` § Host safety) `[Explicit]` and document effect + run command in XML:
```csharp
/// <summary>Writes system clipboard and restores in teardown.
/// Run: dotnet test --project path/App.Tests.csproj -c Release --treenode-filter "/*/*/ClipboardAdapterTests/*"</summary>
[Explicit]
public sealed class ClipboardAdapterTests
```

## Coverage

Use `[ExcludeFromCodeCoverage]` only with an XML reason:
```csharp
/// <summary>Native interop stub. Reason: not exercised from managed tests.</summary>
[ExcludeFromCodeCoverage]
```

## Commands

Run `dotnet test` with quoted `--treenode-filter` for change-covering tests (whole project per `tech-test.md` § Runs). Address all four levels `/Assembly/Namespace/Class/Test` (`*` wildcard; group names with `(A|B)` inside one segment, never join whole paths with `|`; reserve `[...]` for property filters like `[Category=Fast]`):

```text
Wrong: "/*/*/[ClassA|ClassB]/*"
Wrong: "(/*/*/ClassA/*)|(/*/*/ClassB/*)"
Right: "/*/*/(ClassA|ClassB)/*"
```

```bash
# One class
dotnet test --project path/Proj.Tests.csproj -c Release --treenode-filter "/*/*/ClassName/*"
# Multiple classes
dotnet test --project path/Proj.Tests.csproj -c Release --treenode-filter "/*/*/(ClassA|ClassB)/*"
# One test / multiple tests in one class
dotnet test --project path/Proj.Tests.csproj -c Release --treenode-filter "/*/*/ClassName/TestName"
dotnet test --project path/Proj.Tests.csproj -c Release --treenode-filter "/*/*/ClassName/(TestA|TestB)"
# Whole project
dotnet test --project path/Proj.Tests.csproj -c Release
```

- On `Unhandled exception` in `TreeNodeFilter.ParseFilter`, fix filter syntax before retrying (skip product debugging; never repeat unchanged command).
- ❗ Treat MTP exit code `8` as failed `Verify` (zero tests ran — check project, names, skipped tests). Never pass VSTest `--filter FullyQualifiedName~…`.
