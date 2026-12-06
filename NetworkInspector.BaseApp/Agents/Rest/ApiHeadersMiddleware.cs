// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents.Rest;

/// <summary>Makes every /api/ answer uncacheable and free of CORS headers, also the answers the framework writes
/// itself.</summary>
/// <remarks>
/// Security: a cached agent answer could be read from a shared browser cache; a CORS header would let a foreign page
/// read
/// answers. Mitigation: no-store on every answer and no Access-Control-* header ever (no CORS middleware is registered
/// either).
/// Rejected: setting the header only in RestAnswers (misses 404 and 405 of endpoint routing). Residual risk: none
/// known.
/// Perf: one OnStarting callback per /api/ request, no closure. Thread-safe: stateless.
/// </remarks>
/// <param name="next">The rest of the pipeline.</param>
internal sealed class ApiHeadersMiddleware(RequestDelegate next)
{
    /// <summary>The path prefix of the agent surface.</summary>
    private static readonly PathString _Api = new("/api");

    /// <summary>Registers the header rules for an /api/ request, then runs the rest of the pipeline.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Request.Path.StartsWithSegments(_Api, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.OnStarting(static state => _Apply((HttpResponse)state), context.Response);
        }

        return next(context);
    }

    /// <summary>Sets no-store and removes every Access-Control-* header just before the headers are sent.</summary>
    /// <param name="response">The response.</param>
    /// <returns>A completed task.</returns>
    private static Task _Apply(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        List<string>? cors = null;
        foreach (KeyValuePair<string, StringValues> header in response.Headers)
        {
            if (header.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase))
            {
                (cors ??= []).Add(header.Key);
            }
        }

        if (cors is not null)
        {
            foreach (string name in cors)
            {
                _ = response.Headers.Remove(name);
            }
        }

        return Task.CompletedTask;
    }
}
