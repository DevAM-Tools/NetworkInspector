// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>The rows a list renders for one position: the visible rows plus the rows ahead of and behind the
/// move.</summary>
/// <param name="First">The first rendered row.</param>
/// <param name="Rows">The rendered rows, at most <see cref="ListLayout.MaxWindowRows"/>.</param>
/// <param name="AnchorRow">The row at the view top (the position's row).</param>
/// <param name="AnchorOffset">The pixels of the anchor row above the view.</param>
/// <param name="VisibleRows">The rows that cover the view from the anchor row on.</param>
/// <remarks>Immutable. <see cref="End"/> cannot overflow: <see cref="Rows"/> is at most 1,000 and <c>First + Rows</c>
/// is at most
/// the count.</remarks>
internal readonly record struct ListWindow(long First, int Rows, long AnchorRow, double AnchorOffset, int VisibleRows)
{
    /// <summary>The row after the last rendered row.</summary>
    internal long End => First + Rows;
}
