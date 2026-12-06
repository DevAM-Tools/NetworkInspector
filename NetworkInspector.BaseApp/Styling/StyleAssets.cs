// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Styling;

/// <summary>The base component sheet: the embedded files of <c>Styles/</c> in a fixed order, wrapped in one
/// <c>@layer ni-base { … }</c> so every unlayered application rule wins.</summary>
/// <remarks>
/// Immutable after <see cref="Load"/>; thread-safe. Sync: <see cref="Order"/> ↔ the files in Styles/.
/// </remarks>
internal sealed class BaseStylesheet
{
    /// <summary>Creates the sheet from its text.</summary>
    /// <param name="text">The CSS text.</param>
    private BaseStylesheet(string text)
    {
        Text = text;
        ETag = StyleAssets.ETagOf(text);
    }

    /// <summary>File names in the order they are concatenated into the base layer.</summary>
    internal static ImmutableArray<string> Order { get; } = ["foundation.css", "shell.css", "overlays.css", "pages.css", "popups.css", "forms.css", "lists.css", "settings.css", "listpages.css",
        "dashboard.css"];

    /// <summary>The CSS text.</summary>
    internal string Text { get; }

    /// <summary>Strong ETag: <c>"</c> + the first 16 hex characters of the SHA-256 of <see cref="Text"/> +
    /// <c>"</c>.</summary>
    internal string ETag { get; }

    /// <summary>Reads every file of <see cref="Order"/> from the assembly's resources.</summary>
    /// <returns>The sheet.</returns>
    /// <exception cref="InvalidOperationException">A listed resource is missing: a build defect, never user
    /// input.</exception>
    internal static BaseStylesheet Load()
    {
        Assembly assembly = typeof(BaseStylesheet).Assembly;
        StringBuilder text = new("@layer ni-base {\n");
        foreach (string file in Order)
        {
            using Stream stream = assembly.GetManifestResourceStream(Invariant($"NetworkInspector.BaseApp.Styles.{file}"))
                ?? throw new InvalidOperationException(Invariant($"The base sheet {file} is not embedded."));
            using StreamReader reader = new(stream, Encoding.UTF8);
            _ = text.Append(reader.ReadToEnd()).Append('\n');
        }

        _ = text.Append("}\n");
        return new BaseStylesheet(text.ToString());
    }
}

/// <summary>The style assets of one application start: both sheets as UTF-8 with their ETags, and the head links in
/// order.</summary>
/// <remarks>Immutable; thread-safe; a singleton of the host. The endpoints write the precomputed arrays: no allocation
/// per request
/// beyond the framework's.</remarks>
internal sealed class StyleAssets
{
    /// <summary>Builds the assets from the frozen choices and the base sheet.</summary>
    /// <param name="choices">The application's choices.</param>
    /// <param name="baseSheet">The base component sheet.</param>
    /// <param name="scopedBundle">The application's scoped bundle path (for example
    /// <c>/Sample.Application.styles.css</c>), or null.</param>
    internal StyleAssets(StyleChoices choices, BaseStylesheet baseSheet, string? scopedBundle)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(baseSheet);
        string tokens = StyleSheetWriter.WriteTokens(choices);
        Choices = choices;
        TokensCss = Encoding.UTF8.GetBytes(tokens);
        TokensETag = ETagOf(tokens);
        BaseCss = Encoding.UTF8.GetBytes(baseSheet.Text);
        BaseETag = baseSheet.ETag;
        List<string> links = [Invariant($"/_base/tokens.css?v={TokensETag.Trim('"')}")];
        links.Add(choices.Replacement is { } replacement
            ? "/" + replacement
            : Invariant($"/_base/base.css?v={BaseETag.Trim('"')}"));
        links.AddRange(choices.ExtraSheets.Select(static sheet => "/" + sheet));
        if (scopedBundle is not null)
        {
            links.Add(scopedBundle);
        }

        HeadLinks = [.. links];
    }

    /// <summary>The frozen choices.</summary>
    internal StyleChoices Choices { get; }

    /// <summary>The token sheet.</summary>
    internal byte[] TokensCss { get; }

    /// <summary>The ETag of the token sheet.</summary>
    internal string TokensETag { get; }

    /// <summary>The base component sheet.</summary>
    internal byte[] BaseCss { get; }

    /// <summary>The ETag of the base component sheet.</summary>
    internal string BaseETag { get; }

    /// <summary>The hrefs the first frame links, in order: tokens, base (or the replacement), extra sheets, the scoped
    /// bundle.</summary>
    internal ImmutableArray<string> HeadLinks { get; }

    /// <summary>A strong ETag of a text: the first 16 hex characters of its SHA-256 in quotes.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The ETag.</returns>
    internal static string ETagOf(string text)
    {
        Span<byte> hash = stackalloc byte[32];
        _ = SHA256.HashData(Encoding.UTF8.GetBytes(text), hash);
        return "\"" + Convert.ToHexStringLower(hash[..8]) + "\"";
    }
}

/// <summary>Maps the two style endpoints. Stateless; thread-safe.</summary>
internal static class StyleEndpoints
{
    /// <summary>Maps <c>GET /_base/tokens.css</c> and <c>GET /_base/base.css</c> (ETag, no-cache, 304 on a
    /// match).</summary>
    /// <param name="endpoints">The route builder.</param>
    /// <param name="assets">The assets.</param>
    /// <remarks>Both run behind the loopback guard and the access gate like every request.</remarks>
    internal static void MapStyleEndpoints(this IEndpointRouteBuilder endpoints, StyleAssets assets)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(assets);
        _ = endpoints.MapGet("/_base/tokens.css", (HttpContext context) => _WriteAsync(context, assets.TokensCss, assets.TokensETag));
        _ = endpoints.MapGet("/_base/base.css", (HttpContext context) => _WriteAsync(context, assets.BaseCss, assets.BaseETag));
    }

    /// <summary>Writes one sheet, or 304 when the client holds it.</summary>
    /// <param name="context">The request.</param>
    /// <param name="css">The UTF-8 sheet.</param>
    /// <param name="etag">Its ETag.</param>
    /// <returns>A task.</returns>
    private static async Task _WriteAsync(HttpContext context, byte[] css, string etag)
    {
        context.Response.Headers.ETag = etag;
        context.Response.Headers.CacheControl = "no-cache";
        if (context.Request.Headers.IfNoneMatch.Contains(etag))
        {
            context.Response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        context.Response.ContentType = "text/css; charset=utf-8";
        context.Response.ContentLength = css.Length;
        await context.Response.Body.WriteAsync(css, context.RequestAborted).ConfigureAwait(false);
    }
}

/// <summary>Reads the appearance of the active profile (theme, UI scale, language) for the first frame and the
/// shell.</summary>
/// <remarks>Singleton; thread-safe: every read goes to the live profile view (lock-free reads in the settings package).
/// Appearance has one home: the profile settings <c>ui.theme</c>, <c>ui.scale</c>, <c>ui.language</c>.</remarks>
/// <param name="composition">The composition whose profile is read.</param>
internal sealed class Appearance(CoreComposition composition)
{
    /// <summary><c>dark</c> or <c>light</c>; <c>dark</c> when the stored value is unreadable.</summary>
    internal string Theme => composition.Settings.View(SettingScopeId.Profile).GetEnumSetting("ui.theme")?.Name is "light"
        ? "light"
        : "dark";

    /// <summary>The UI scale: 90..200 in steps of 10; 100 when the stored value breaks the rule.</summary>
    /// <remarks>The unchecked cast cannot hide a bad value: a number past the 64-bit signed range turns negative, which
    /// <see cref="ToPercent"/> refuses like every other value off the rule.</remarks>
    internal int ScalePercent => ToPercent((long?)composition.Settings.View(SettingScopeId.Profile).GetEnumSetting("ui.scale")
        ?.Value);

    /// <summary>Language code of <c>ui.language</c>, for example <c>en</c>.</summary>
    internal string Language => composition.Settings.View(SettingScopeId.Profile).GetStringSetting("ui.language") is { } language
        ? language
        : "en";

    /// <summary>The percent of a stored UI scale: the value when it follows the rule (90 to 200 in steps of 10), else
    /// 100.</summary>
    /// <param name="stored">The stored value, or null.</param>
    /// <returns>The percent.</returns>
    /// <remarks>
    /// Sync: <c>NetworkInspector.BaseApp.Core/UserSettings/ScaleRule.cs</c> (the web package sees no internal of the
    /// core).
    /// </remarks>
    internal static int ToPercent(long? stored) => stored is { } value && value is >= 90 and <= 200 && value % 10 == 0
        ? (int)value
        : 100;
}
