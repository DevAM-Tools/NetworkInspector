// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Styling;

/// <summary>One color of the data palette: its number, its English name, and its value in both themes.</summary>
/// <param name="Number">1 to <see cref="DataPalette.Count"/>; the number a widget stores and <c>widget.setColor</c>
/// takes.</param>
/// <param name="Name">The English name in lower case, for example <c>blue</c>.</param>
/// <param name="Dark">The <c>#rrggbb</c> value of the dark theme.</param>
/// <param name="Light">The <c>#rrggbb</c> value of the light theme.</param>
/// <remarks>Omitted validation: a plain value; the base builds the ten instances of <see cref="PaletteColors.All"/>
/// from its style
/// values, and an instance an application builds itself is not checked.</remarks>
/// <seealso cref="PaletteColors"/>
public sealed record PaletteColor(int Number, string Name, string Dark, string Light)
{
    /// <summary>The custom property that holds the color in the current theme, for example <c>--data-3</c>; use it in
    /// CSS as
    /// <c>var(--data-3)</c>, so the color follows a theme switch.</summary>
    public string Variable => Invariant($"--data-{Number}");
}

/// <summary>The data palette of the base and the muted check: ten named colors for marks, badges, series, instances,
/// and widgets,
/// and the check an application runs on its own colors against the bounds the base's colors keep in the dark
/// theme.</summary>
/// <remarks>
/// A color is muted when its channel spread (the largest minus the smallest of red, green, and blue) is at most
/// <see cref="MaxChannelSpread"/> and its contrast to the panel lies between <see cref="MinContrast"/> and
/// <see cref="MaxContrast"/>:
/// readable, but never glaring on the dark panel. Immutable after the type initializer; thread-safe.
/// Sync: <see cref="DataPalette.Count"/> (the size of <see cref="All"/>), the tokens <c>data-1</c> to <c>data-10</c> of
/// <see cref="StyleValues.Colors"/> (the values), NetworkInspector.BaseApp/README.md § Style values (the palette table
/// and the check).
/// </remarks>
/// <seealso cref="DataPalette"/>
/// <seealso cref="ColorMath"/>
public static class PaletteColors
{
    #region Bounds and palette

    /// <summary>The largest channel spread a muted color has: 128 of 255.</summary>
    public const int MaxChannelSpread = 128;

    /// <summary>The least contrast to the panel: 4.5:1, the text floor, so a color stays readable as text and as a
    /// mark.</summary>
    public const double MinContrast = 4.5;

    /// <summary>The largest contrast to the panel: 13:1; above it a color glares on the dark panel.</summary>
    public const double MaxContrast = 13;

    /// <summary>The ten palette colors in number order: <c>All[n - 1].Number</c> is <c>n</c>.</summary>
    public static ImmutableArray<PaletteColor> All { get; } = _BuildAll();

    /// <summary>The dark theme's panel color (<c>--panel</c>, <c>#rrggbb</c>), against which the base checks its own
    /// colors; pass it
    /// to <see cref="CheckMuted"/> for colors drawn on the base's panels.</summary>
    public static string DarkPanel { get; } = _Token("panel").Dark;

    /// <summary>Builds <see cref="All"/> from the <c>data-n</c> tokens of the style values and the names of the
    /// core.</summary>
    /// <returns>The colors in number order.</returns>
    /// <exception cref="InvalidOperationException">A token is missing: the style values and
    /// <see cref="DataPalette.Count"/> are out of
    /// sync.</exception>
    /// <remarks>The names have one home, <see cref="DataPalette.NameOf"/>, so an agent reading an instance color in the
    /// core and a
    /// page reading <see cref="All"/> get the same name.
    /// Sync: the order of the tokens <c>data-1</c> to <c>data-10</c> in
    /// <see cref="StyleValues.Colors"/> with the order of those names.</remarks>
    private static ImmutableArray<PaletteColor> _BuildAll()
    {
        ImmutableArray<PaletteColor>.Builder colors = ImmutableArray.CreateBuilder<PaletteColor>(DataPalette.Count);
        for (int number = 1; number <= DataPalette.Count; number++)
        {
            ThemeToken token = _Token(Invariant($"data-{number}"));
            colors.Add(new PaletteColor(number, DataPalette.NameOf(number), token.Dark, token.Light));
        }

        return colors.MoveToImmutable();
    }

    /// <summary>The color token of a name.</summary>
    /// <param name="name">The token name without dashes.</param>
    /// <returns>The token.</returns>
    /// <exception cref="InvalidOperationException">The style values have no such token.</exception>
    private static ThemeToken _Token(string name)
    {
        foreach (ThemeToken token in StyleValues.Colors)
        {
            if (token.Name == name)
            {
                return token;
            }
        }

        throw new InvalidOperationException(Invariant($"The style values have no color token '{name}'."));
    }

    #endregion

    #region The muted check

    /// <summary>The channel spread of a color: the largest minus the smallest of red, green, and blue, the number the
    /// muted check
    /// bounds by <see cref="MaxChannelSpread"/>.</summary>
    /// <param name="color">The color, <c>#rgb</c> or <c>#rrggbb</c>.</param>
    /// <returns>0 (a gray) to 255 (a pure primary color); null when <paramref name="color"/> is no color (a name,
    /// <c>rgb(…)</c>,
    /// empty, null).</returns>
    /// <remarks>Never throws: an application passes its own texts.</remarks>
    /// <example>
    /// <code>
    /// int? spread = PaletteColors.ChannelSpread("#4da3ff");   // 178
    /// </code>
    /// </example>
    public static int? ChannelSpread(string color) => ColorMath.TryParseHex(color, out (byte R, byte G, byte B) c)
        ? ColorMath.ChannelSpread(c)
        : null;

    /// <summary>The WCAG 2 contrast of a color to a panel, the number the muted check bounds by
    /// <see cref="MinContrast"/> and
    /// <see cref="MaxContrast"/>.</summary>
    /// <param name="color">The color, <c>#rgb</c> or <c>#rrggbb</c>.</param>
    /// <param name="panel">The panel, <c>#rgb</c> or <c>#rrggbb</c>; usually <see cref="DarkPanel"/>.</param>
    /// <returns>1 to 21, unrounded (round only for display); null when either text is no color.</returns>
    /// <remarks>Never throws: an application passes its own texts.</remarks>
    /// <example>
    /// <code>
    /// double? contrast = PaletteColors.Contrast("#7cb7e8", PaletteColors.DarkPanel);   // about 8.28
    /// </code>
    /// </example>
    public static double? Contrast(string color, string panel) =>
        ColorMath.TryParseHex(color, out (byte R, byte G, byte B) c) && ColorMath.TryParseHex(panel, out (byte R,
            byte G, byte B) p)
            ? ColorMath.Contrast(c, p)
            : null;

    /// <summary>Checks whether a color is muted against a panel: a channel spread of at most
    /// <see cref="MaxChannelSpread"/> and a
    /// contrast to <paramref name="panel"/> from <see cref="MinContrast"/> to <see cref="MaxContrast"/>, both bounds
    /// included.</summary>
    /// <param name="color">The color, <c>#rgb</c> or <c>#rrggbb</c>; any other text (a name, <c>rgb(…)</c>, empty,
    /// null) is answered
    /// with a sentence.</param>
    /// <param name="panel">The panel the color is drawn on, <c>#rgb</c> or <c>#rrggbb</c>; usually
    /// <see cref="DarkPanel"/>.</param>
    /// <returns>Null when the color is muted; else one sentence that names the color, the measured value, and the bound
    /// it misses
    /// (the spread first, then the contrast). The contrast is compared unrounded and shown with two decimals.</returns>
    /// <remarks>Never throws: bad input is an answer, because applications pass their own texts. An echoed input is
    /// clipped
    /// (<see cref="WebMessages.Clip"/>).</remarks>
    /// <example>
    /// <code>
    /// string? problem = PaletteColors.CheckMuted("#4da3ff", PaletteColors.DarkPanel);
    /// // "#4da3ff: channel spread 178, at most 128 allowed (the largest minus the smallest of red, green, and blue)."
    /// </code>
    /// </example>
    public static string? CheckMuted(string color, string panel)
    {
        // Bad input is an answer, not an exception: applications pass their own texts.
        if (!ColorMath.TryParseHex(color, out (byte R, byte G, byte B) c))
        {
            return Invariant($"'{WebMessages.Clip(color ?? string.Empty)}' is no color; use #rgb or #rrggbb.");
        }

        if (!ColorMath.TryParseHex(panel, out (byte R, byte G, byte B) p))
        {
            return Invariant($"The panel '{WebMessages.Clip(panel ?? string.Empty)}' is no color; use #rgb or #rrggbb.");
        }

        // The spread first: a glaring color fails it whatever its contrast.
        int spread = ColorMath.ChannelSpread(c);
        if (spread > MaxChannelSpread)
        {
            return Invariant($"{color}: channel spread {spread}, at most {MaxChannelSpread} allowed (the largest minus the smallest of red, green, and blue).");
        }

        // Compare unrounded: a value that shows as 4.50 may still lie below the bound; F2 is display only.
        double contrast = ColorMath.Contrast(c, p);
        return contrast < MinContrast
            ? Invariant($"{color}: contrast {contrast:F2}:1 to the panel, at least {MinContrast}:1 needed.")
            : contrast > MaxContrast
                ? Invariant($"{color}: contrast {contrast:F2}:1 to the panel, at most {MaxContrast}:1 allowed.")
                : null;
    }

    #endregion
}
