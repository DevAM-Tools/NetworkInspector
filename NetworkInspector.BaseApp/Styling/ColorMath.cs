// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Styling;

/// <summary>The color arithmetic of the base: parses hex colors and computes the WCAG 2 relative luminance, the
/// contrast ratio,
/// and the channel spread (the largest minus the smallest of red, green, and blue). The one home of these formulas: the
/// color
/// check of <see cref="PaletteColors"/> and the contrast tests use it.</summary>
/// <remarks>Pure and stateless; thread-safe. Not on a hot path: it runs per checked color.</remarks>
/// <seealso cref="PaletteColors"/>
internal static class ColorMath
{
    #region Parsing

    /// <summary>Reads a color in one of the two hex forms <c>#rgb</c> and <c>#rrggbb</c>, case-insensitive.</summary>
    /// <param name="text">The text; null, a color name, <c>rgb(…)</c>, surrounding blanks, or any other length is no
    /// color.</param>
    /// <param name="color">The red, green, and blue channels (0 to 255) when the method returns <see langword="true"/>;
    /// else 0, 0, 0.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is one of the two forms.</returns>
    internal static bool TryParseHex(string? text, out (byte R, byte G, byte B) color)
    {
        color = default;
        if (text is null || text.Length is not (4 or 7) || text[0] != '#')
        {
            return false;
        }

        // One hex digit per channel in the short form, two in the long one. AllowHexSpecifier accepts hex digits only:
        // no sign,
        // no blank, no 0x prefix.
        int width = text.Length == 4
            ? 1
            : 2;
        Span<byte> channels = stackalloc byte[3];
        for (int index = 0; index < channels.Length; index++)
        {
            if (!byte.TryParse(text.AsSpan(1 + (index * width), width), NumberStyles.AllowHexSpecifier, CultureInfo
                .InvariantCulture,
                out byte value))
            {
                return false;
            }

            // The short form repeats each digit (#abc is #aabbcc): times 17 maps 0..15 onto 0..255.
            channels[index] = width == 1
                ? checked((byte)(value * 17))
                : value;
        }

        color = (channels[0], channels[1], channels[2]);
        return true;
    }

    #endregion

    #region Luminance and contrast

    /// <summary>The WCAG 2 relative luminance of an opaque color.</summary>
    /// <param name="color">The channels, 0 to 255 each.</param>
    /// <returns>0 (black) to 1 (white).</returns>
    internal static double Luminance((byte R, byte G, byte B) color) =>
        (0.2126 * _Linear(color.R)) + (0.7152 * _Linear(color.G)) + (0.0722 * _Linear(color.B));

    /// <summary>The WCAG 2 contrast ratio of two opaque colors: the lighter luminance plus 0.05 over the darker plus
    /// 0.05, so the
    /// order of the arguments does not matter.</summary>
    /// <param name="first">One color.</param>
    /// <param name="second">The other color.</param>
    /// <returns>1 (the same luminance) to 21 (black and white), unrounded.</returns>
    internal static double Contrast((byte R, byte G, byte B) first, (byte R, byte G, byte B) second)
    {
        double a = Luminance(first);
        double b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>The channel spread of a color: how far it is from a gray. A glaring color has one channel near full and
    /// another
    /// near zero.</summary>
    /// <param name="color">The channels.</param>
    /// <returns>The largest minus the smallest of red, green, and blue: 0 for a gray, 255 for a pure primary
    /// color.</returns>
    internal static int ChannelSpread((byte R, byte G, byte B) color) =>
        Math.Max(color.R, Math.Max(color.G, color.B)) - Math.Min(color.R, Math.Min(color.G, color.B));

    /// <summary>The linear light of one sRGB channel (the WCAG 2 formula with its 0.03928 knee).</summary>
    /// <param name="value">The channel, 0 to 255.</param>
    /// <returns>0 to 1.</returns>
    private static double _Linear(byte value)
    {
        double c = value / 255.0;
        return c <= 0.03928
            ? c / 12.92
            : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    #endregion
}
