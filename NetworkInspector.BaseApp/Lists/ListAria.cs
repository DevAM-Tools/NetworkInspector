// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>The pure text forms a list writes into attributes: ARIA row count and index and invariant pixel
/// values.</summary>
/// <remarks>Stateless; thread-safe. Browsers keep <c>aria-rowcount</c> and <c>aria-rowindex</c> as 32-bit integers, so
/// a value
/// above <see cref="int.MaxValue"/> is unknown (<c>-1</c>) or left out; the exact count stays in
/// <c>data-count</c>.</remarks>
internal static class ListAria
{
    /// <summary>The <c>aria-rowcount</c> of a list.</summary>
    /// <param name="count">The rows.</param>
    /// <returns>The decimal count, or <c>-1</c> above the 32-bit range.</returns>
    internal static string RowCount(long count) => count <= int.MaxValue
        ? count.ToString(CultureInfo.InvariantCulture)
        : "-1";

    /// <summary>The <c>aria-rowindex</c> of a row (1-based).</summary>
    /// <param name="row">The 0-based row.</param>
    /// <returns>The decimal of <c>row + 1</c>, or null above the 32-bit range (the attribute is left out rather than
    /// wrong).</returns>
    internal static string? RowIndex(long row) => row < int.MaxValue
        ? (row + 1).ToString(CultureInfo.InvariantCulture)
        : null;

    /// <summary>An invariant pixel text with two decimals.</summary>
    /// <param name="px">The pixels.</param>
    /// <returns>For example <c>32.00px</c>.</returns>
    internal static string Px(double px) => Invariant($"{px:F2}px");

    /// <summary>An invariant decimal text of a double for a data attribute (round-trip form).</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    internal static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
