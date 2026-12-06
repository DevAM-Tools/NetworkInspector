// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>The data palette's size and names: colors are numbered 1 to <see cref="Count"/>, each with an English name,
/// and a widget
/// or instance color is one of them or none. The core knows the numbers and the names, so agents read both; the web
/// package holds
/// the color values of both themes.</summary>
/// <remarks>
/// Pure; thread-safe. A closed set, not a limit: the palette has exactly these colors. Sync: <c>PaletteColors.All</c>
/// and
/// the tokens <c>data-1</c> to <c>data-10</c> of the web package's style values (one color per number, in the order of
/// the names),
/// the web frame's palette (<c>WidgetFrame</c>), and the frame and swatch classes of its
/// Styles/dashboard.css.</remarks>
/// <seealso cref="DashboardColumn"/>
public static class DataPalette
{
    /// <summary>The number of palette colors: 10.</summary>
    public const int Count = 10;

    /// <summary>The English names in lower case, in number order: <c>_Names[n - 1]</c> names color <c>n</c>.</summary>
    private static readonly string[] _Names = ["blue", "green", "yellow", "orange", "red", "purple", "teal", "gray", "pink", "olive"];

    /// <summary>Whether a value is a palette color or none.</summary>
    /// <param name="color">The value; null means none.</param>
    /// <returns><see langword="true"/> for null and for 1 to <see cref="Count"/>; <see langword="false"/> for any other
    /// number.</returns>
    /// <example>
    /// <code>
    /// bool stored = DataPalette.IsColor(3);    // true
    /// bool refused = DataPalette.IsColor(11);  // false
    /// </code>
    /// </example>
    public static bool IsColor(int? color) => color is null or (>= 1 and <= Count);

    /// <summary>The English name of a palette color in lower case, for example <c>orange</c> for 4.</summary>
    /// <param name="color">1 to <see cref="Count"/>.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> is below 1 or above <see cref="Count"/>:
    /// check it with
    /// <see cref="IsColor"/> first.</exception>
    public static string NameOf(int color)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(color, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(color, Count);
        return _Names[color - 1];
    }
}
