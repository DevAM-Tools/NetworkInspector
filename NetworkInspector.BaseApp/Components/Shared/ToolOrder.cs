// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The fold rule of a <see cref="ToolRow"/>: which tools leave the row for its More menu when only some fit,
/// and in which
/// order the menu lists them.</summary>
/// <remarks>
/// The rule ranks the tools by <see cref="Tool.Priority"/>, highest first, and keeps the declaration order among equal
/// priorities;
/// the first tools of that rank stay in the row (in declaration order there), the rest fold, and the menu lists them in
/// rank order.
/// Stateless; thread-safe.
/// Sync: <c>ToolRow.razor.js</c> <c>rank</c> and <c>measure</c> apply the same rule in the browser.
/// </remarks>
/// <seealso cref="ToolRow"/>
internal static class ToolOrder
{
    /// <summary>The tools that fold when only <paramref name="visibleCount"/> of them fit the row, in the order the
    /// More menu lists
    /// them: priority descending, declaration order within equal priorities.</summary>
    /// <param name="tools">The tools in declaration order; no element is null (the row checks its parameter).</param>
    /// <param name="visibleCount">How many tools stay in the row; 0 folds every tool, the count of tools or more folds
    /// none.</param>
    /// <returns>The folded tools; empty when every tool stays.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tools"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="visibleCount"/> is negative.</exception>
    /// <remarks>Cost: one array of the tool count per call (a row holds a handful of tools; the row calls it once per
    /// render).
    /// Omitted validation: a null element throws <see cref="NullReferenceException"/>; <see cref="ToolRow"/> refuses
    /// null tools.</remarks>
    internal static IReadOnlyList<Tool> Fold(IReadOnlyList<Tool> tools, int visibleCount)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentOutOfRangeException.ThrowIfNegative(visibleCount);
        int count = tools.Count;
        if (visibleCount >= count)
        {
            return [];
        }

        // Rank by insertion: a tool moves before the earlier tools of a lower priority only, so equal priorities keep
        // their
        // declaration order. Perf: a row holds a handful of tools, so the quadratic worst case costs less than a sort's
        // delegate.
        Tool[] ranked = new Tool[count];
        for (int index = 0; index < count; index++)
        {
            Tool tool = tools[index];
            int at = index;
            while (at > 0 && ranked[at - 1].Priority < tool.Priority)
            {
                ranked[at] = ranked[at - 1];
                at--;
            }

            ranked[at] = tool;
        }

        return ranked[visibleCount..];
    }
}
