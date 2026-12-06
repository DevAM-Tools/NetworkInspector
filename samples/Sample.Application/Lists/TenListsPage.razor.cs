// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Lists;

/// <summary>Ten growing lists on one page: each list has its own store, writer, and reads, so the lists never wait for
/// each other.</summary>
/// <remarks>One column on a phone, two from 744 layout px, five from 1,920 layout px; the lists share the page height,
/// each at least 6 rem.</remarks>
public partial class TenListsPage
{
    /// <summary>The rates the page offers.</summary>
    private static readonly long[] _Rates = [0, 1_000_000];

    /// <summary>The ten feeds.</summary>
    [Inject]
    private TenFeeds _Feeds { get; set; } = null!;

    /// <summary>The sample's texts.</summary>
    [Inject]
    private ITexts<SampleTexts> _T { get; set; } = null!;

    /// <summary>The window's appearance: a language change re-renders the page.</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>An invariant number with group separators.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    private static string _N(long value) => Invariant($"{value:N0}");

    /// <summary>An invariant number without separators (option values).</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    private static string _Raw(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Sets the rate of all ten feeds.</summary>
    /// <param name="args">The change.</param>
    private void _OnRate(ChangeEventArgs args) =>
        _Feeds.SetRate(long.TryParse(args.Value as string, NumberStyles.None, CultureInfo.InvariantCulture,
            out long rate)
            ? rate
            : 0);
}
