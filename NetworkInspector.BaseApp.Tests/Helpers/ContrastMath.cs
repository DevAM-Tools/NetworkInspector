// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>WCAG 2.x contrast of CSS colors as a browser computes them: parses <c>#rrggbb</c> and <c>rgb(a)(…)</c>,
/// composes a
/// translucent color over its background, and hands the opaque result to the base's formula (<c>ColorMath</c>; this
/// helper holds
/// no luminance formula of its own). Shared by the unit test of the style values and the UI tests (linked source).
/// Stateless.</summary>
internal static class ContrastMath
{
    /// <summary>Parses a CSS color into red, green, blue (0..255) and alpha (0..1).</summary>
    /// <param name="css">The color text.</param>
    /// <param name="color">The parsed color.</param>
    /// <returns><see langword="true"/> for a supported form.</returns>
    public static bool TryParse(string css, out (double R, double G, double B, double A) color)
    {
        color = default;
        string text = css.Trim();
        if (text.Length == 7 && text[0] == '#')
        {
            color = (Convert.ToInt32(text[1..3], 16), Convert.ToInt32(text[3..5], 16), Convert.ToInt32(text[5..7], 16),
                1);
            return true;
        }

        int open = text.IndexOf('(', StringComparison.Ordinal);
        if (open < 0 || !text.EndsWith(')'))
        {
            return false;
        }

        string[] parts = text[(open + 1)..^1].Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
        {
            return false;
        }

        double alpha = parts.Length > 3 ? double.Parse(parts[3], CultureInfo.InvariantCulture) : 1;
        color = (double.Parse(parts[0], CultureInfo.InvariantCulture), double.Parse(parts[1], CultureInfo
            .InvariantCulture),
            double.Parse(parts[2], CultureInfo.InvariantCulture), alpha);
        return true;
    }

    /// <summary>A foreground composed over a background by its alpha.</summary>
    /// <param name="foreground">The top color.</param>
    /// <param name="background">The opaque bottom color.</param>
    /// <returns>The opaque result.</returns>
    public static (double R, double G, double B, double A) Compose((double R, double G, double B, double A) foreground,
        (double R, double G, double B, double A) background) =>
        ((foreground.R * foreground.A) + (background.R * (1 - foreground.A)), (foreground.G * foreground.A)
            + (background.G * (1 - foreground.A)),
            (foreground.B * foreground.A) + (background.B * (1 - foreground.A)), 1);

    /// <summary>The contrast ratio of two opaque colors, computed by the base's own formula
    /// (<see cref="NetworkInspector.BaseApp.Styling.ColorMath.Contrast"/>).</summary>
    /// <param name="first">One color.</param>
    /// <param name="second">The other color.</param>
    /// <returns>1..21.</returns>
    /// <remarks>Each channel is rounded to a whole 0..255 value first, as a browser paints a composed color.</remarks>
    public static double Ratio((double R, double G, double B, double A) first, (double R, double G, double B,
        double A) second) =>
        NetworkInspector.BaseApp.Styling.ColorMath.Contrast(_Opaque(first), _Opaque(second));

    /// <summary>The whole 0..255 channels of a parsed or composed color; the alpha is dropped (the color is
    /// opaque).</summary>
    /// <param name="color">The color.</param>
    /// <returns>The channels, each rounded to the nearest whole value and held in 0..255.</returns>
    private static (byte R, byte G, byte B) _Opaque((double R, double G, double B, double A) color) =>
        (_Channel(color.R), _Channel(color.G), _Channel(color.B));

    /// <summary>One channel rounded to a whole value.</summary>
    /// <param name="value">0..255, possibly fractional after a composition.</param>
    /// <returns>The nearest whole value, held in 0..255.</returns>
    private static byte _Channel(double value) => byte.CreateSaturating(Math.Round(value, MidpointRounding
        .AwayFromZero));
}
