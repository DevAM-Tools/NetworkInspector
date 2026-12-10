// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Styling;

/// <summary>The frozen style choices of one application.</summary>
/// <param name="Overrides">The tokens the application replaced, with both values.</param>
/// <param name="ExtraSheets">Unlayered sheets linked after the base sheet, in order.</param>
/// <param name="Replacement">The sheet linked instead of the base component sheet, or null.</param>
internal sealed record StyleChoices(ImmutableArray<ThemeToken> Overrides, ImmutableArray<string> ExtraSheets,
    string? Replacement);

/// <summary>Lets the application adopt, adjust, or replace the base look before
/// <see cref="BaseApplicationBuilder.Build"/>.</summary>
/// <remarks>Not thread-safe: use from <c>Main</c> before <c>Build</c>; every call after <c>Build</c> throws
/// <see cref="InvalidOperationException"/>. Sync: README.md § Style values.</remarks>
public sealed class StyleBuilder
{
    /// <summary>The longest override value.</summary>
    private const int _MaxValue = 200;

    /// <summary>The characters an override value never holds: they could end the declaration or the sheet.</summary>
    private static readonly SearchValues<char> _Forbidden = SearchValues.Create(";{}<>\r\n");

    /// <summary>The overrides by token name.</summary>
    private readonly Dictionary<string, ThemeToken> _Overrides = new(StringComparer.Ordinal);

    /// <summary>The extra sheets in order.</summary>
    private readonly List<string> _Sheets = [];

    /// <summary>The replacement sheet, or null.</summary>
    private string? _Replacement;

    /// <summary>Whether <see cref="Freeze"/> ran.</summary>
    private bool _Frozen;

    /// <summary>Creates the builder of one application.</summary>
    internal StyleBuilder()
    {
    }

    /// <summary>Replaces the value of one base token in both themes.</summary>
    /// <param name="token">A token name of the README table without dashes, for example <c>accent</c>.</param>
    /// <param name="dark">CSS value in the dark theme; 1..200 characters, no <c>;{}&lt;&gt;</c>, no comment, no line
    /// break.</param>
    /// <param name="light">CSS value in the light theme; same rule.</param>
    /// <exception cref="ArgumentException">Unknown token, or a value outside the rule (a bug in the
    /// application).</exception>
    /// <exception cref="InvalidOperationException">Called after <c>Build</c>.</exception>
    /// <remarks>Security: an override value could close the declaration and inject rules into the first-frame sheet.
    /// Mitigation:
    /// the closed character rule above plus a name check against the base tokens. Rejected: escaping (a CSS value has
    /// no safe
    /// escape for every context). Residual risk: none, the values come from the application's own code.</remarks>
    public void Override(string token, string dark, string light)
    {
        _ThrowIfFrozen();
        ArgumentException.ThrowIfNullOrEmpty(token);
        _CheckValue(dark, nameof(dark));
        _CheckValue(light, nameof(light));
        ThemeToken? color = null;
        foreach (ThemeToken candidate in StyleValues.Colors)
        {
            if (candidate.Name == token)
            {
                color = candidate;
            }
        }

        bool isValue = StyleValues.Values.Any(value => value.Name == token);
        if (color is null && !isValue)
        {
            throw new ArgumentException(Invariant($"The token {token} is not a base token; see the README § Style values."), nameof(token));
        }

        _Overrides[token] = new ThemeToken(token, dark, light, color?.Role ?? TokenRole.Surface);
    }

    /// <summary>Adds an unlayered stylesheet linked after the base sheet; its rules win over every base rule.</summary>
    /// <param name="path">Site-relative path of a static asset of the application, for example
    /// <c>sample.css</c>.</param>
    /// <exception cref="ArgumentException">An absolute URL, <c>..</c>, a backslash, a query, or no <c>.css</c>
    /// end.</exception>
    /// <exception cref="InvalidOperationException">Called after <c>Build</c>.</exception>
    public void AddStylesheet(string path)
    {
        _ThrowIfFrozen();
        _CheckPath(path);
        _Sheets.Add(path);
    }

    /// <summary>Links the given sheet instead of the base component sheet; the token sheet stays.</summary>
    /// <param name="path">Site-relative path of a static asset of the application.</param>
    /// <exception cref="ArgumentException">As <see cref="AddStylesheet"/>.</exception>
    /// <exception cref="InvalidOperationException">Called after <c>Build</c>.</exception>
    public void ReplaceStylesheet(string path)
    {
        _ThrowIfFrozen();
        _CheckPath(path);
        _Replacement = path;
    }

    /// <summary>Freezes the choices into the immutable form the host serves.</summary>
    /// <returns>The choices.</returns>
    internal StyleChoices Freeze()
    {
        _Frozen = true;
        return new StyleChoices([.. _Overrides.Values], [.. _Sheets], _Replacement);
    }

    /// <summary>Checks one override value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="parameter">The parameter name.</param>
    /// <exception cref="ArgumentException">The value breaks the rule.</exception>
    private static void _CheckValue(string value, string parameter)
    {
        ArgumentNullException.ThrowIfNull(value, parameter);
        if (value.Length is < 1 or > _MaxValue || value.AsSpan().IndexOfAny(_Forbidden) >= 0 || value.Contains("/*",
            StringComparison.Ordinal))
        {
            throw new ArgumentException(
                Invariant($"A token value has 1 to {_MaxValue} characters without ; {{ }} < > a comment or a line break."), parameter);
        }
    }

    /// <summary>Checks a site-relative sheet path.</summary>
    /// <param name="path">The path.</param>
    /// <exception cref="ArgumentException">The path breaks the rule.</exception>
    private static void _CheckPath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        bool absolute = path.StartsWith('/') || path.Contains("://", StringComparison.Ordinal) || path.StartsWith("//",
            StringComparison.Ordinal);
        if (absolute || path.Contains("..", StringComparison.Ordinal) || path.Contains('\\', StringComparison.Ordinal)
            || path.Contains('?', StringComparison.Ordinal) || !path.EndsWith(".css", StringComparison.Ordinal))
        {
            throw new ArgumentException("A sheet path is site-relative, ends in .css, and has no .., backslash, or query.", nameof(path));
        }
    }

    /// <summary>Throws after <see cref="Freeze"/>.</summary>
    /// <exception cref="InvalidOperationException">The builder is frozen.</exception>
    private void _ThrowIfFrozen()
    {
        if (_Frozen)
        {
            throw new InvalidOperationException("The style is frozen: Build() ran.");
        }
    }
}

/// <summary>Writes the token sheet <c>/_base/tokens.css</c> from <see cref="StyleValues"/> and the application's
/// overrides.</summary>
/// <remarks>Pure function; thread-safe. Runs once per application start.</remarks>
internal static class StyleSheetWriter
{
    /// <summary>Writes the sheet: the two font faces, <c>:root</c> with every value and the dark colors, then
    /// <c>:root[data-theme="light"]</c> with the light colors, then <see cref="CoarsePointerBlock"/>; an override
    /// replaces the
    /// base value in its block.</summary>
    /// <param name="choices">The frozen choices.</param>
    /// <returns>The CSS text, about 4 KB.</returns>
    internal static string WriteTokens(StyleChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        Dictionary<string, ThemeToken> overrides = choices.Overrides.ToDictionary(static token => token.Name,
            StringComparer.Ordinal);
        StringBuilder css = new(8192);

        // The bundled face: block display, because it comes from loopback and the first frame must not show a fallback
        // face.
        foreach ((int weight, string file) in ((int, string)[])[(400, "Regular"), (700, "Bold")])
        {
            _ = css.Append(CultureInfo.InvariantCulture, $"@font-face {{ font-family: \"JetBrains Mono\"; font-weight: {weight}; font-display: block;\n");
            _ = css.Append(CultureInfo.InvariantCulture, $"  src: url(\"/_content/NetworkInspector.BaseApp/fonts/JetBrainsMono-{file}.woff2\") format(\"woff2\"); }}\n");
        }

        // Dark is the root: every value, then every color.
        _ = css.Append(":root {\n  color-scheme: dark;\n");
        foreach (StyleValue value in StyleValues.Values)
        {
            string text = overrides.TryGetValue(value.Name, out ThemeToken changed) ? changed.Dark : value.Value;
            _ = css.Append(CultureInfo.InvariantCulture, $"  --{value.Name}: {text};\n");
        }

        bool customAccent = overrides.ContainsKey("accent");
        foreach (ThemeToken color in StyleValues.Colors)
        {
            string text = _ColorValue(color, overrides, customAccent, light: false);
            _ = css.Append(CultureInfo.InvariantCulture, $"  --{color.Name}: {text};\n");
        }

        // Light: only the colors (and value overrides that differ by theme).
        _ = css.Append("}\n:root[data-theme=\"light\"] {\n  color-scheme: light;\n");
        foreach (ThemeToken color in StyleValues.Colors)
        {
            string text = _ColorValue(color, overrides, customAccent, light: true);
            _ = css.Append(CultureInfo.InvariantCulture, $"  --{color.Name}: {text};\n");
        }

        foreach (StyleValue value in StyleValues.Values)
        {
            if (overrides.TryGetValue(value.Name, out ThemeToken changed) && changed.Light != changed.Dark)
            {
                _ = css.Append(CultureInfo.InvariantCulture, $"  --{value.Name}: {changed.Light};\n");
            }
        }

        _ = css.Append("}\n");
        _ = css.Append(CoarsePointerBlock);
        return css.ToString();
    }

    /// <summary>Resolves one color token value, deriving <c>accent-hover</c> and <c>accent-active</c> from a custom
    /// <c>accent</c> override when the application did not override those derived tokens explicitly.</summary>
    private static string _ColorValue(
        ThemeToken color,
        Dictionary<string, ThemeToken> overrides,
        bool customAccent,
        bool light)
    {
        if (overrides.TryGetValue(color.Name, out ThemeToken changed))
        {
            return light
                ? changed.Light
                : changed.Dark;
        }

        if (customAccent)
        {
            if (color.Name == "accent-hover")
            {
                return "color-mix(in srgb, var(--accent) 88%, black)";
            }

            if (color.Name == "accent-active")
            {
                return "color-mix(in srgb, var(--accent) 76%, black)";
            }
        }

        return light
            ? color.Light
            : color.Dark;
    }

    /// <summary>The last block of the token sheet: on a coarse pointer the one-line row and the two-line entry take
    /// their touch
    /// values. The density follows the pointer, never the window width.</summary>
    /// <remarks>Why here and not in the base sheet: these two are tokens of this unlayered sheet, and an unlayered
    /// declaration beats
    /// every normal declaration of the base sheet's <c>@layer ni-base</c>, so the switch must be unlayered too; coming
    /// after the
    /// <c>:root</c> blocks in source order, it wins on a coarse pointer at the same specificity. An application keeps
    /// overriding
    /// the touch value through its own token (<c>list-row-coarse</c>, <c>list-entry-coarse</c>), which the block reads.
    /// Rejected:
    /// <c>!important</c> in the base sheet (an application could no longer win against it by an ordinary rule).
    /// Residual: a
    /// light-theme override of <c>list-row</c> itself that differs from its dark value sits in the more specific light
    /// block and
    /// wins over the touch value; override <c>list-row-coarse</c> as well.
    /// Sync: Styles/foundation.css (the <c>--target</c> pointer
    /// rule) and NetworkInspector.BaseApp/README.md § Style values.</remarks>
    internal const string CoarsePointerBlock =
        "@media (pointer: coarse) {\n  :root {\n    --list-row: var(--list-row-coarse);\n    --list-entry: var(--list-entry-coarse);\n  }\n}\n";
}
