# Blazor / Razor Rules

Load when `.razor`, `.razor.cs`, or `.razor.css` files are in scope. Extends `tech-web.md`, Sections 4.2/4.8, and `tech-csharp.md`.

## Structure & Components

- Organize by feature (components, services, view-models together); move to `Shared/` only when ≥ 2 features use it.
- Match `PascalCase.razor` to class name; put all logic in `ComponentName.razor.cs` (zero business logic in markup).

## Parameters, Events, DI

- Mark required inputs `[Parameter, EditorRequired]`, treat all `[Parameter]` inputs as untrusted and validate invariants in `OnParametersSet` / `OnParametersSetAsync`, raise events via `EventCallback<T>`, inject via `[Inject]` in code-behind only.

```csharp
[Parameter, EditorRequired]
public required string Title { get; set; }
[Parameter]
public EventCallback<string> TitleChanged { get; set; }
```

## Lifecycle and Rendering

- Initialize async in `OnInitializedAsync`; unsubscribe and cancel `CancellationTokenSource` (for async work outliving a lifecycle call) in `Dispose` / `DisposeAsync`; keep CPU-heavy work off the render path.
- Propagate every `CancellationToken` (parameter, dispose-linked CTS, injected) into HTTP, streams, delays, and loops — never drop it midway:
```csharp
await _Http.GetAsync(url, _Cts.Token);
await Task.Delay(TimeSpan.FromSeconds(5), _Cts.Token);
```
- Marshal external notifications via `await InvokeAsync(StateHasChanged)`.

## Render Mode

Choose per component (Static SSR, Interactive Server, Interactive WebAssembly, Auto), declare `@rendermode` when interactive, and document rationale in component XML summary.

## Markup, State, Security, CSS

- Add `@key` on `@foreach`; extract child components instead of deep nesting.
- Use `@bind-Value` + `@bind-Value:after` (never combine `@bind-Value` with manual `ValueChanged`):
```razor
@* Wrong *@ <InputText Value="@Model.Name" ValueChanged="OnNameChanged" ValueExpression="() => Model.Name" />
@* Right *@ <InputText @bind-Value="Model.Name" @bind-Value:after="OnNameChangedAsync" />
```
- Wrap risky subtrees in `<ErrorBoundary>` with recovery UI; enforce `[Authorize]` / `<AuthorizeRouteView>`.
- Keep per-user state in scoped services and shared app state in singletons. ❗ Never store user state in `static` fields (cross-user data leak in Blazor Server).
- Put component CSS in `ComponentName.razor.css`; use `::deep` only to style visually owned children (else shared app/layout class).

## Testing

- Test component logic with bUnit (render states, parameters, events, auth visibility, error boundaries); code-behind/services with TUnit (`tech-tunit.md`); browser journeys with `TUnit.Playwright` (`tech-playwright.md`); case design: `tech-test.md`.
