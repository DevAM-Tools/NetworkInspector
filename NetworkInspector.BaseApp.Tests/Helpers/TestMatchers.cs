// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>Text matchers and filter states for the unit tests of the filter bar and the page filters, at the default
/// <c>ui.filterPatternSize</c>. Thread-safe: the holder is never written.</summary>
internal static class TestMatchers
{
    /// <summary>A live <c>ui.filterPatternSize</c> at its default (1,024 characters).</summary>
    internal static Limit PatternSize { get; } = new LimitWriter(BaseAppLimits.UiFilterPatternSize).Limit;

    /// <summary>The matcher of a text in a mode.</summary>
    /// <param name="text">The filter text.</param>
    /// <param name="mode">The mode; Contains by default.</param>
    /// <returns>The matcher; null for an empty text.</returns>
    /// <exception cref="InvalidOperationException">The text cannot match (the test asked for a broken
    /// matcher).</exception>
    internal static TextMatcher? Of(string text, TextMatchMode mode = TextMatchMode.Contains)
    {
        if (text.Length == 0)
        {
            return null;
        }

        return TextMatcher.TryCreate(text, mode, PatternSize, out TextMatcher? matcher, out string? problem)
            ? matcher
            : throw new InvalidOperationException(problem);
    }

    /// <summary>A filter state as the bar builds it.</summary>
    /// <param name="text">The filter text.</param>
    /// <param name="picked">The pressed values per facet id.</param>
    /// <param name="mode">The mode; Contains by default.</param>
    /// <returns>The state with its matcher (none for an empty text or a text that cannot match).</returns>
    internal static NarrowState State(string text, IReadOnlyDictionary<string, IReadOnlySet<string>> picked,
        TextMatchMode mode = TextMatchMode.Contains) =>
        NarrowBar.StateOf(text, picked, mode, PatternSize, out _);
}
