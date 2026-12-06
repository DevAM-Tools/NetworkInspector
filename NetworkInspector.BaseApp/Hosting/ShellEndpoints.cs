// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>The shell's own routes: the reconnect probe and the static files of loaded plugins. Stateless;
/// thread-safe.</summary>
internal static class ShellEndpoints
{
    /// <summary>
    /// The sentence of a plugin file requested before acceptance. Sync: the pipeline's LicenseNotAccepted sentence.
    /// </summary>
    private const string _NotAccepted = "Licenses are not accepted: read them with license.read, accept with license.accept, then retry.";

    /// <summary>The content types of plugin files by extension.</summary>
    private static readonly Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider _Types = new();

    /// <summary>Maps <c>GET /_base/alive</c> (204) and <c>GET /_plugins/{name}/{**path}</c>.</summary>
    /// <param name="endpoints">The route builder.</param>
    /// <param name="composition">The composition (gate and plugins).</param>
    /// <remarks>Both run behind the loopback guard and the access gate like every request.
    /// <para>Security (plugin files): threat — plugin script reaches the browser before the user accepted its licenses,
    /// and path
    /// traversal out of the plugin folder. Mitigation — the gate check first (closed → 403 with the agent error body
    /// <c>LicenseNotAccepted</c>), then the plugin must be loaded (else 404), then a <see cref="PhysicalFileProvider"/>
    /// rooted at its
    /// <c>wwwroot</c>, which refuses <c>..</c> and hidden files. Rejected — serving plugin folders as static web assets
    /// (they would
    /// be served from the start). Residual risk — a loaded plugin's own files are trusted after
    /// acceptance.</para></remarks>
    internal static void MapShellEndpoints(this IEndpointRouteBuilder endpoints, CoreComposition composition)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(composition);
        _ = endpoints.MapGet("/_base/alive", static (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.NoContent();
        });
        if (composition.PluginsEnabled)
        {
            _ = endpoints.MapGet("/_plugins/{name}/{**path}", (HttpContext context, string name, string? path) =>
                _ServePluginFileAsync(context, composition, name, path ?? string.Empty));
        }
    }

    /// <summary>Serves one file of a loaded plugin.</summary>
    /// <param name="context">The request.</param>
    /// <param name="composition">The composition.</param>
    /// <param name="name">The unique plugin name (untrusted).</param>
    /// <param name="path">The path below the plugin's wwwroot (untrusted).</param>
    /// <returns>A task.</returns>
    private static async Task _ServePluginFileAsync(HttpContext context, CoreComposition composition, string name,
        string path)
    {
        // 1. The gate: no plugin byte reaches the browser before acceptance.
        if (!composition.Licenses.IsOpen)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json; charset=utf-8";
            await JsonSerializer.SerializeAsync(context.Response.Body, new RestErrorBody(false, new RestError("LicenseNotAccepted",
                _NotAccepted, null)),
                RestJson.Options, context.RequestAborted).ConfigureAwait(false);
            return;
        }

        // 2. A loaded plugin only: its folder is known from the load report.
        PluginRow? plugin = composition.Plugins.Rows().FirstOrDefault(row => string.Equals(row.Name, name,
            StringComparison.Ordinal)
            && row.State is PluginState.Loaded or PluginState.Starting);
        string? folder = plugin is null
            ? null
            : Path.GetDirectoryName(plugin.Path);
        if (folder is null || path.Length == 0 || !Directory.Exists(Path.Combine(folder, "wwwroot")))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // 3. The file through a provider rooted at wwwroot: it refuses '..', rooted paths, and hidden or system files.
        using PhysicalFileProvider files = new(Path.Combine(folder, "wwwroot"));
        IFileInfo file = files.GetFileInfo(path);
        if (!file.Exists || file.IsDirectory || file.PhysicalPath is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.ContentType = _Types.TryGetContentType(file.Name, out string? type)
            ? type
            : "application/octet-stream";
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.ContentLength = file.Length;
        await context.Response.SendFileAsync(file, context.RequestAborted).ConfigureAwait(false);
    }
}
