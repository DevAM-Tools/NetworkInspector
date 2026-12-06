// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents.Rest;

/// <summary>Holds the OpenAPI document of the current catalog and rebuilds it when plugins republish the
/// catalog.</summary>
/// <remarks>Thread-safe: one immutable <see cref="Cached"/> published with a volatile write. Two concurrent rebuilds
/// are harmless:
/// both produce equal bytes from the same catalog. The document is reachable before acceptance (it lists only the
/// committed
/// catalog, no data).</remarks>
/// <param name="composition">The composition whose catalog the document describes.</param>
internal sealed class OpenApiDocumentCache(CoreComposition composition)
{
    /// <summary>The document of one catalog.</summary>
    /// <param name="Catalog">The catalog it was built from.</param>
    /// <param name="Utf8">The document.</param>
    private sealed record Cached(CommandCatalog Catalog, byte[] Utf8);

    /// <summary>The last built document; null before the first read.</summary>
    private Cached? _Cached;

    /// <summary>The document of the current catalog.</summary>
    /// <returns>The UTF-8 document.</returns>
    internal byte[] Current()
    {
        CommandCatalog catalog = composition.Commands.Catalog;
        Cached? cached = Volatile.Read(ref _Cached);
        if (cached is null || !ReferenceEquals(cached.Catalog, catalog))
        {
            cached = new Cached(catalog, OpenApiDocumentWriter.Build(catalog, composition.Identity));
            Volatile.Write(ref _Cached, cached);
        }

        return cached.Utf8;
    }

    /// <summary>Writes the document of the current catalog.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task.</returns>
    public async Task WriteAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        byte[] document = Current();
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.ContentLength = document.Length;
        await context.Response.Body.WriteAsync(document, context.RequestAborted).ConfigureAwait(false);
    }
}
