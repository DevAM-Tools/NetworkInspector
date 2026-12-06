// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Styling;

/// <summary>The contrast of every pair of style tokens that is drawn together, in both themes.</summary>
public sealed class StyleValuesTests
{
    /// <summary>The ratio of a pair in one theme.</summary>
    /// <param name="pair">The pair.</param>
    /// <param name="light">Whether the light theme.</param>
    /// <returns>The ratio.</returns>
    private static double _Ratio(ContrastPair pair, bool light)
    {
        ThemeToken foreground = StyleValues.Colors.Single(token => token.Name == pair.Foreground);
        ThemeToken background = StyleValues.Colors.Single(token => token.Name == pair.Background);
        _ = ContrastMath.TryParse(light
            ? foreground.Light
            : foreground.Dark, out (double R, double G, double B, double A) top);
        _ = ContrastMath.TryParse(light
            ? background.Light
            : background.Dark, out (double R, double G, double B, double A) bottom);
        return ContrastMath.Ratio(ContrastMath.Compose(top, bottom), bottom);
    }

    [Test]
    [Property("Card", "TEST-UI-THEMES-CONTRAST")]
    public async Task EveryPairMeetsItsFloor()
    {
        List<string> below = [];
        foreach (ContrastPair pair in StyleValues.ContrastPairs)
        {
            foreach (bool light in (bool[])[false, true])
            {
                double ratio = _Ratio(pair, light);
                if (ratio < pair.Minimum)
                {
                    below.Add(Invariant(
                        $"{(light ? "light" : "dark")} {pair.Foreground} on {pair.Background}: {ratio:0.00} < {pair.Minimum}"));
                }
            }
        }

        await Assert.That(StyleValues.ContrastPairs.Length).IsGreaterThan(40);
        await Assert.That(string.Join(" | ", below)).IsEmpty();
    }

    [Test]
    public async Task EachWidgetColorIsPairedWithThePageAndThePanel()
    {
        // The data palette colors are the frame's top edge: each is checked at 3 against the page and the widget's
        // panel, in both
        // themes (EveryPairMeetsItsFloor walks the values).
        string[] palette = [.. StyleValues.Colors.Where(static token => token.Role == TokenRole.Mark).Select(
            static token => token.Name)];
        string[] paired = [.. StyleValues.ContrastPairs.Where(static pair => pair.Foreground.StartsWith("data-",
            StringComparison.Ordinal))
            .Select(static pair => Invariant($"{pair.Foreground} on {pair.Background} at {pair.Minimum}"))];
        string[] expected = [.. Enumerable.Range(1, DataPalette.Count)
            .SelectMany(static n => (string[])[Invariant($"data-{n} on bg at 3"), Invariant($"data-{n} on panel at 3")])];

        await Assert.That(palette)
            .IsEquivalentTo([.. Enumerable.Range(1, DataPalette.Count).Select(static n => Invariant($"data-{n}"))],
                CollectionOrdering.Matching);
        await Assert.That(paired).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    [Test]
    public async Task LayerTokensRiseInTheDocumentedOrder()
    {
        string[] order =
        [
            "layer-content", "layer-widget-panel", "layer-widget-popup", "layer-toolbar-popover", "layer-status-popover", "layer-popup",
            "layer-drawer", "layer-loading", "layer-gate", "layer-license", "layer-context-menu", "layer-tooltip", "layer-toast", "layer-notice",
        ];

        string[] declared = [.. StyleValues.Values.Where(static value => value.Name.StartsWith("layer-", StringComparison
            .Ordinal))
            .Select(static value => value.Name)];
        int[] numbers = [.. order.Select(static name => int.Parse(StyleValues.Values.Single(value => value.Name == name)
            .Value, CultureInfo.InvariantCulture))];

        await Assert.That(declared).IsEquivalentTo(order, CollectionOrdering.Matching);
        await Assert.That(numbers.Zip(numbers.Skip(1)).All(static pair => pair.First < pair.Second)).IsTrue();
        await Assert.That(numbers[Array.IndexOf(order, "layer-gate")]).IsGreaterThan(numbers[Array.IndexOf(order, "layer-popup")]);
        await Assert.That(numbers[Array.IndexOf(order, "layer-drawer")]).IsGreaterThan(numbers[Array.IndexOf(order, "layer-popup")]);
    }

    [Test]
    [Property("Card", "TEST-UI-THEMES-CONTRAST")]
    public async Task ContrastCheckFailsAt449()
    {
        // #777777 on white is 4.48:1, just below the text floor; #767676 on white is 4.54:1, just above it.
        _ = ContrastMath.TryParse("#777777", out (double R, double G, double B, double A) below);
        _ = ContrastMath.TryParse("#767676", out (double R, double G, double B, double A) above);
        _ = ContrastMath.TryParse("#ffffff", out (double R, double G, double B, double A) white);

        await Assert.That(ContrastMath.Ratio(below, white)).IsLessThan(4.5);
        await Assert.That(ContrastMath.Ratio(above, white)).IsGreaterThanOrEqualTo(4.5);
    }
}
