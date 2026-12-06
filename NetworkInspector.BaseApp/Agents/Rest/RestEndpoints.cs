// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents.Rest;

/// <summary>Maps the REST routes under <c>/api/</c>. Stateless; thread-safe.</summary>
internal static class RestEndpoints
{
    /// <summary>The options of a call without query options.</summary>
    private static readonly CommandCallOptions _NoOptions = new();

    /// <summary>Maps the REST surface: status, catalog, describe, run, and the OpenAPI document.</summary>
    /// <param name="app">The application whose pipeline already holds the guard, the gate, and the API headers.</param>
    /// <remarks>
    /// Every route runs a base command through the one pipeline (origin rest), except the OpenAPI document, which is
    /// generated from
    /// the same catalog. Sync: docs/agents.md § REST (route list).
    /// </remarks>
    public static void Map(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Reads that are commands: the pipeline checks gate, parameters, and paging as on every other surface.
        _ = app.MapGet("/api/status", static (HttpContext context, AgentCommandRunner runner) =>
            RestCommands.RunAsync(context, runner, "app.status", ReadOnlyMemory<byte>.Empty, _NoOptions));
        _ = app.MapGet("/api/commands", static (HttpContext context, AgentCommandRunner runner) =>
            RestCommands.RunSearchAsync(context, runner));
        _ = app.MapGet("/api/commands/{name}", static (HttpContext context, string name, AgentCommandRunner runner) =>
            RestCommands.RunDescribeAsync(context, runner, name));

        // The run route: POST only; endpoint routing answers other methods on this path with 405 and Allow: GET, POST.
        _ = app.MapPost("/api/commands/{name}", static (HttpContext context, string name, AgentCommandRunner runner) =>
            RestCommands.RunFromRequestAsync(context, runner, name)).DisableAntiforgery();

        // The OpenAPI document of the current catalog; rebuilt when plugins republish the catalog.
        _ = app.MapGet("/api/openapi.json", static (HttpContext context, OpenApiDocumentCache documents) =>
            documents.WriteAsync(context));
    }
}
