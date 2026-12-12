// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Dashboard;

/// <summary>The visible columns of one window: a pure function of the layout and the window's measurements.</summary>
/// <remarks>Why computed in C# and not by CSS: the visible set is the longest prefix of the order that fits the scaled
/// minimum
/// widths, which CSS cannot express (the module only reports sizes). Perf: two lists of at most <c>ui.widgets</c>
/// entries per
/// layout or size change, never per frame. Stateless; thread-safe.</remarks>
internal static class DashboardView
{
    /// <summary>
    /// Layout width of a divider in px. Sync: the style token <c>divider</c> of <c>StyleValues</c> and
    /// <c>--divider</c> in
    /// <c>Styles/dashboard.css</c>; <c>DashboardViewTests.DividerConstantEqualsStyleToken</c> compares them.</summary>
    internal const double DividerPx = 8;

    /// <summary>Computes the visible and hidden columns.</summary>
    /// <param name="layout">The shared layout.</param>
    /// <param name="find">Type lookup; columns of unknown types (plugin missing) are kept in the layout but not
    /// shown.</param>
    /// <param name="widthPx">The dashboard's own width.</param>
    /// <param name="remPx">The computed root font size (the UI scale scales the minimum widths).</param>
    /// <param name="phone">The window is in the phone band (below 744 layout px).</param>
    /// <param name="front">This window's front widget (chosen in the widget chooser), shown first; null for
    /// none.</param>
    /// <param name="phonePick">The widget chosen in the widget chooser on a phone; null shows the first.</param>
    /// <returns>The view.</returns>
    internal static DashboardViewResult Compute(DashboardLayout layout, Func<string, WidgetType?> find, double widthPx,
        double remPx, bool phone,
        WidgetId? front, WidgetId? phonePick)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(find);

        // Known types in stored order, each with its stored index; the front widget first.
        List<DashboardSlot> known = new(layout.Columns.Count);
        for (int index = 0; index < layout.Columns.Count; index++)
        {
            DashboardColumn column = layout.Columns[index];
            if (find(column.TypeId) is { } type)
            {
                known.Add(new DashboardSlot(column, index, type.MinWidthRem, false));
            }
        }

        if (front is { } first && known.FindIndex(slot => slot.Column.Widget == first) is > 0 and int at)
        {
            DashboardSlot moved = known[at];
            known.RemoveAt(at);
            known.Insert(0, moved);
        }

        if (known.Count == 0)
        {
            return new DashboardViewResult([], [], phone);
        }

        // A phone shows one column: the picked one, else the first.
        if (phone)
        {
            int pick = phonePick is { } picked
                ? Math.Max(0, known.FindIndex(slot => slot.Column.Widget == picked))
                : 0;
            DashboardSlot shown = known[pick];
            known.RemoveAt(pick);
            return new DashboardViewResult([shown], known, true);
        }

        // The longest prefix that fits. Nothing beside the columns takes room: the widget chooser sits in the page's
        // top row.
        double rem = double.IsFinite(remPx) && remPx > 0
            ? remPx
            : 16;
        double[] mins = new double[known.Count];
        for (int i = 0; i < known.Count; i++)
        {
            bool divider = i > 0 && HasDivider(known[i - 1], known[i]);
            mins[i] = (known[i].MinWidthRem * rem) + (divider ? DividerPx : 0);
        }

        int count = DashboardRules.VisibleCount(mins, widthPx);
        List<DashboardSlot> visible = new(count);
        for (int i = 0; i < count; i++)
        {
            // A divider only between stored neighbors that are both docked (dashboard.resize splits such a pair only).
            bool divider = i + 1 < count && HasDivider(known[i], known[i + 1]);
            visible.Add(known[i] with { DividerAfter = divider });
        }

        return new DashboardViewResult(visible, known.GetRange(count, known.Count - count), false);
    }

    /// <summary>Whether a divider renders between two adjacent visible slots: they must be consecutive in stored order
    /// and both docked.</summary>
    /// <param name="left">The left slot.</param>
    /// <param name="right">The right slot.</param>
    /// <returns><see langword="true"/> when a divider separates them.</returns>
    internal static bool HasDivider(DashboardSlot left, DashboardSlot right) =>
        right.StoredIndex == left.StoredIndex + 1
        && left.Column.Placement == WidgetPlacement.Docked
        && right.Column.Placement == WidgetPlacement.Docked;

    /// <summary>The entries of the widget chooser: every column of <paramref name="view"/>, shown or hidden, in the
    /// stored column order,
    /// each with whether it shows in this window.</summary>
    /// <param name="view">The window's view from <see cref="Compute"/>.</param>
    /// <returns>One entry per listed column; empty for a view without columns.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="view"/> is null.</exception>
    /// <remarks>Why the stored order and not the view's: the front widget and the phone pick reorder the view, while
    /// the list keeps the
    /// order the person arranged, so an entry does not jump when it is chosen. Perf: one array of at most
    /// <c>ui.widgets</c> entries
    /// per layout or size change, never per frame.</remarks>
    internal static DashboardChoice[] Choices(DashboardViewResult view)
    {
        ArgumentNullException.ThrowIfNull(view);

        // Invariant: a column is either visible or hidden, so the stored indexes are distinct and the sort is total.
        DashboardChoice[] choices = new DashboardChoice[view.Visible.Count + view.Hidden.Count];
        int at = 0;
        foreach (DashboardSlot slot in view.Visible)
        {
            choices[at++] = new DashboardChoice(slot, true);
        }

        foreach (DashboardSlot slot in view.Hidden)
        {
            choices[at++] = new DashboardChoice(slot, false);
        }

        Array.Sort(choices, static (left, right) => left.Slot.StoredIndex.CompareTo(right.Slot.StoredIndex));
        return choices;
    }

    /// <summary>The sum of the width shares of the visible columns (positive and finite, else 1), so CSS scales
    /// <c>flex-grow</c> above 1 and the visible columns always fill the dashboard width even when their stored shares
    /// sum below 1.</summary>
    /// <param name="visible">The visible slots.</param>
    /// <returns>The finite positive sum, or 1 when <paramref name="visible"/> is empty or the sum is not finite and
    /// positive.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="visible"/> is null.</exception>
    /// <remarks>Sync: <c>Styles/dashboard.css</c> (<c>--share-sum</c>) and <c>DashboardPage.razor.cs</c>
    /// (<c>_ColsStyle</c>).</remarks>
    internal static double VisibleShareSum(IReadOnlyList<DashboardSlot> visible)
    {
        ArgumentNullException.ThrowIfNull(visible);
        double sum = 0;
        foreach (DashboardSlot slot in visible)
        {
            double share = slot.Column.WidthShare;
            if (double.IsFinite(share) && share > 0)
            {
                sum += share;
            }
        }

        return double.IsFinite(sum) && sum > 0
            ? sum
            : 1;
    }
}

/// <summary>One shown or hidden column of a window.</summary>
/// <param name="Column">The column.</param>
/// <param name="StoredIndex">Its index in the stored order.</param>
/// <param name="MinWidthRem">The type's minimum width.</param>
/// <param name="DividerAfter">A divider follows: the next visible column is its docked neighbor in the stored
/// order.</param>
internal readonly record struct DashboardSlot(DashboardColumn Column, int StoredIndex, double MinWidthRem,
    bool DividerAfter);

/// <summary>The view of one window.</summary>
/// <param name="Visible">The shown columns, left to right.</param>
/// <param name="Hidden">The columns that do not fit (the widget chooser lists them with the shown ones).</param>
/// <param name="Phone">Whether the window is in the phone band (below 744 layout px).</param>
internal sealed record DashboardViewResult(IReadOnlyList<DashboardSlot> Visible, IReadOnlyList<DashboardSlot> Hidden,
    bool Phone);

/// <summary>One entry of the widget chooser.</summary>
/// <param name="Slot">The column with its stored index.</param>
/// <param name="Shown">Whether the column shows in this window.</param>
internal readonly record struct DashboardChoice(DashboardSlot Slot, bool Shown);
