// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>
/// Checks every value the list's browser module sends before the list uses it. The browser is outside the trust
/// boundary: any
/// value can be forged by page script or a modified client.
/// </summary>
/// <remarks>
/// Security: threat — forged sizes, steps, shares, and row texts that drive reads beyond the count, overflow a cast to
/// <see cref="long"/>, or render an unbounded number of rows. Mitigation — finite checks, clamps, digit-only row texts
/// compared
/// with the count before any read, and <see cref="ListLayout.MaxWindowRows"/>. Rejected — trusting the module because
/// it is our
/// own code (any page script can call the bridge). Residual risk — a forged viewport of 100,000 px with 1 px rows
/// renders up to
/// 1,000 rows in the person's own window behind the loopback and origin checks.
/// Thread safety: stateless.
/// </remarks>
/// <seealso cref="ListBridge"/>
internal static class ListInput
{
    /// <summary>Largest viewport height in px a report may claim.</summary>
    internal const double MaxViewport = 100_000;

    /// <summary>Smallest row height in px a fixed-height report may claim.</summary>
    internal const double MinRowHeight = 1;

    /// <summary>Largest row height in px.</summary>
    internal const double MaxRowHeight = 10_000;

    /// <summary>Smallest root font size in px.</summary>
    internal const double MinRem = 4;

    /// <summary>Largest root font size in px.</summary>
    internal const double MaxRem = 64;

    /// <summary>Largest scroll step in px of one call.</summary>
    internal const double MaxStep = 10_000_000;

    /// <summary>Largest key repeat count of one call.</summary>
    internal const int MaxRepeat = 1_000;

    /// <summary>Largest absolute pointer coordinate in px.</summary>
    internal const double MaxCoordinate = 100_000;

    /// <summary>Most digits of a row index: <see cref="long.MaxValue"/> has 19.</summary>
    private const int _MaxDigits = 19;

    /// <summary>Longest typed go-to text, separators included.</summary>
    internal const int MaxTypedLength = 32;

    /// <summary>Reads a viewport height.</summary>
    /// <param name="value">The reported height in px.</param>
    /// <param name="viewport">The clamped height when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for a value that is not finite.</returns>
    internal static bool TryReadViewport(double value, out double viewport)
    {
        if (!double.IsFinite(value))
        {
            viewport = 0;
            return false;
        }

        viewport = Math.Clamp(value, 0, MaxViewport);
        return true;
    }

    /// <summary>Reads a fixed row height; values outside 1 to 10,000 px are refused, not clamped (a wrong height moves
    /// rows).</summary>
    /// <param name="value">The measured height in px.</param>
    /// <param name="rowPx">The height when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for a value that is not finite or out of range.</returns>
    internal static bool TryReadRowHeight(double value, out double rowPx) => _TryReadRange(value, MinRowHeight,
        MaxRowHeight, out rowPx);

    /// <summary>Reads the computed root font size in px (4 to 64); used for rem-based widths.</summary>
    /// <param name="value">The size in px.</param>
    /// <param name="remPx">The size when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for a value that is not finite or out of range.</returns>
    internal static bool TryReadRem(double value, out double remPx) => _TryReadRange(value, MinRem, MaxRem, out remPx);

    /// <summary>Reads a scroll step in px; clamped to ± <see cref="MaxStep"/>.</summary>
    /// <param name="value">The step.</param>
    /// <param name="pixels">The clamped step when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for a value that is not finite.</returns>
    internal static bool TryReadStep(double value, out double pixels) => _TryClamp(value, -MaxStep, MaxStep,
        out pixels);

    /// <summary>Reads a thumb share; clamped to 0 to 1.</summary>
    /// <param name="value">The share.</param>
    /// <param name="share">The clamped share when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for a value that is not finite.</returns>
    internal static bool TryReadShare(double value, out double share) => _TryClamp(value, 0, 1, out share);

    /// <summary>Reads a pointer coordinate in px; clamped to ± <see cref="MaxCoordinate"/>.</summary>
    /// <param name="value">The coordinate.</param>
    /// <param name="coordinate">The clamped coordinate when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for a value that is not finite.</returns>
    internal static bool TryReadCoordinate(double value, out double coordinate) =>
        _TryClamp(value, -MaxCoordinate, MaxCoordinate, out coordinate);

    /// <summary>
    /// Reads a 0-based row index sent as text. Only 1 to 19 ASCII digits are accepted, parsed with
    /// <see cref="NumberStyles.None"/>; the value must be below <paramref name="count"/>.
    /// </summary>
    /// <param name="text">The text of a <c>data-index</c> attribute.</param>
    /// <param name="count">The rows of the list.</param>
    /// <param name="row">The row when the method returns <see langword="true"/>, else -1.</param>
    /// <returns><see langword="false"/> for a sign, a space, a non-digit, 20 or more digits, or a row at or above the
    /// count.</returns>
    internal static bool TryReadRow(string? text, long count, out long row)
    {
        row = -1;
        if (text is null || text.Length is 0 or > _MaxDigits || !_AllDigits(text))
        {
            return false;
        }

        // 19 digits can still exceed long.MaxValue: TryParse refuses those.
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long value) || value >= count)
        {
            return false;
        }

        row = value;
        return true;
    }

    /// <summary>
    /// Reads a 1-based row number typed by a person into the go-to input: trims white space, drops the group separators
    /// <c>,</c> <c>.</c> <c>_</c> <c>'</c> and spaces between digits, accepts 1 to 19 digits, and returns the 0-based
    /// row.
    /// </summary>
    /// <param name="text">The typed text, at most <see cref="MaxTypedLength"/> characters.</param>
    /// <param name="count">The rows of the list.</param>
    /// <param name="row">The 0-based row when the method returns <see langword="true"/>, else -1.</param>
    /// <returns><see langword="false"/> for an empty text, a non-digit, 0, or a number above
    /// <paramref name="count"/>.</returns>
    internal static bool TryReadRowNumber(string? text, long count, out long row)
    {
        row = -1;
        if (text is null || text.Length > MaxTypedLength)
        {
            return false;
        }

        // Collect the digits; a separator counts only between two digits.
        ReadOnlySpan<char> typed = text.AsSpan().Trim();
        Span<char> digits = stackalloc char[MaxTypedLength];
        int length = 0;
        for (int i = 0; i < typed.Length; i++)
        {
            char c = typed[i];
            if (char.IsAsciiDigit(c))
            {
                digits[length++] = c;
            }
            else if (!_IsSeparator(c) || length == 0 || i + 1 >= typed.Length || !char.IsAsciiDigit(typed[i + 1]))
            {
                return false;
            }
        }

        if (length is 0 or > _MaxDigits
            || !long.TryParse(digits[..length], NumberStyles.None, CultureInfo.InvariantCulture, out long number)
            || number < 1 || number > count)
        {
            return false;
        }

        row = number - 1;
        return true;
    }

    /// <summary>Reads a key name of the closed set (<see cref="ListKey"/>), ordinal and case-sensitive.</summary>
    /// <param name="name">The name.</param>
    /// <param name="key">The key when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for any other text.</returns>
    internal static bool TryReadKey(string? name, out ListKey key)
    {
        // Literal names, never Enum.TryParse: that accepts numbers, lists, and any case.
        (bool known, key) = name switch
        {
            "Up" => (true, ListKey.Up),
            "Down" => (true, ListKey.Down),
            "PageUp" => (true, ListKey.PageUp),
            "PageDown" => (true, ListKey.PageDown),
            "Home" => (true, ListKey.Home),
            "End" => (true, ListKey.End),
            "Space" => (true, ListKey.Space),
            "SelectAll" => (true, ListKey.SelectAll),
            "Copy" => (true, ListKey.Copy),
            "Menu" => (true, ListKey.Menu),
            "Enter" => (true, ListKey.Enter),
            _ => (false, ListKey.Up),
        };
        return known;
    }

    /// <summary>
    /// Reads measured row heights: refused when null, empty, longer than the rendered window, or when any value is not
    /// finite or
    /// outside 1 to <see cref="MaxRowHeight"/> px (one bad value means a forged report, so the whole report is
    /// refused).
    /// </summary>
    /// <param name="heights">The reported heights.</param>
    /// <param name="windowRows">The rendered rows.</param>
    /// <param name="checkedHeights">The heights when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for a refused report.</returns>
    /// <remarks>The height model accepts up to 100,000 px for every caller; this display rule of the list is tighter on
    /// purpose.</remarks>
    internal static bool TryReadHeights(double[]? heights, int windowRows, out ReadOnlySpan<double> checkedHeights)
    {
        checkedHeights = default;
        if (heights is null || heights.Length == 0 || heights.Length > windowRows)
        {
            return false;
        }

        foreach (double height in heights)
        {
            if (!double.IsFinite(height) || height < MinRowHeight || height > MaxRowHeight)
            {
                return false;
            }
        }

        checkedHeights = heights;
        return true;
    }

    /// <summary>Reads a column index.</summary>
    /// <param name="column">The reported index.</param>
    /// <param name="count">The columns of the list.</param>
    /// <returns><see langword="true"/> for 0 to count − 1.</returns>
    internal static bool TryReadColumn(int column, int count) => column >= 0 && column < count;

    /// <summary>Reads a column width in px; clamped to 1 to <see cref="MaxViewport"/>.</summary>
    /// <param name="value">The width.</param>
    /// <param name="widthPx">The clamped width when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for a value that is not finite.</returns>
    internal static bool TryReadWidth(double value, out double widthPx) => _TryClamp(value, 1, MaxViewport,
        out widthPx);

    /// <summary>Clamps a repeat count to 1 to <see cref="MaxRepeat"/>.</summary>
    /// <param name="times">The reported count.</param>
    /// <returns>The clamped count.</returns>
    internal static int ReadRepeat(int times) => Math.Clamp(times, 1, MaxRepeat);

    /// <summary>Masks modifier bits to <see cref="ListModifiers"/>.</summary>
    /// <param name="bits">The reported bits.</param>
    /// <returns>The defined bits only.</returns>
    internal static ListModifiers ReadModifiers(int bits) => (ListModifiers)(bits & 0b111);

    /// <summary>Whether every character is an ASCII digit.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for digits only.</returns>
    private static bool _AllDigits(string text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether <paramref name="c"/> is a group separator a person may type between digits.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for <c>, . _ '</c> and a space.</returns>
    private static bool _IsSeparator(char c) => c is ',' or '.' or '_' or '\'' or ' ';

    /// <summary>Accepts a finite value inside a range; refuses anything else.</summary>
    /// <param name="value">The value.</param>
    /// <param name="min">The smallest accepted value.</param>
    /// <param name="max">The largest accepted value.</param>
    /// <param name="result">The value, or 0.</param>
    /// <returns><see langword="true"/> when accepted.</returns>
    private static bool _TryReadRange(double value, double min, double max, out double result)
    {
        bool accepted = double.IsFinite(value) && value >= min && value <= max;
        result = accepted
            ? value
            : 0;
        return accepted;
    }

    /// <summary>Clamps a finite value into a range; refuses a value that is not finite.</summary>
    /// <param name="value">The value.</param>
    /// <param name="min">The lower bound.</param>
    /// <param name="max">The upper bound.</param>
    /// <param name="result">The clamped value, or 0.</param>
    /// <returns><see langword="true"/> when finite.</returns>
    private static bool _TryClamp(double value, double min, double max, out double result)
    {
        bool finite = double.IsFinite(value);
        result = finite
            ? Math.Clamp(value, min, max)
            : 0;
        return finite;
    }
}
