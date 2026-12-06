// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Styling;

/// <summary>The muted rule for the base's own colors in both themes, and the color check an application calls for its
/// own.</summary>
public sealed class PaletteColorsTests
{
    #region Muted base colors

    [Test, Property("Card", "TEST-UI-PALETTE-MUTED")]
    public async Task EveryCheckedDarkColorIsMuted()
    {
        List<string> problems = [];
        foreach (string name in StyleValues.MutedChecked)
        {
            string? problem = PaletteColors.CheckMuted(_Token(name).Dark, PaletteColors.DarkPanel);
            if (problem is not null)
            {
                problems.Add(Invariant($"{name}: {problem}"));
            }
        }

        await Assert.That(StyleValues.MutedChecked.Length).IsGreaterThanOrEqualTo(16);
        await Assert.That(string.Join(" | ", problems)).IsEmpty();
    }

    [Test, Property("Card", "TEST-UI-PALETTE-MUTED")]
    public async Task EveryCheckedLightColorReachesTheTextFloor()
    {
        _ = ColorMath.TryParseHex(_Token("panel").Light, out (byte R, byte G, byte B) panel);
        List<string> below = [];
        foreach (string name in StyleValues.MutedChecked)
        {
            string light = _Token(name).Light;
            bool parsed = ColorMath.TryParseHex(light, out (byte R, byte G, byte B) color);
            double contrast = parsed
                ? ColorMath.Contrast(color, panel)
                : 0;
            if (contrast < PaletteColors.MinContrast)
            {
                below.Add(Invariant($"light {name} {light}: {contrast:0.00} < {PaletteColors.MinContrast}"));
            }
        }

        await Assert.That(string.Join(" | ", below)).IsEmpty();
    }

    [Test, Property("Card", "TEST-UI-PALETTE-MUTED")]
    public async Task NoColoredTokenIsLeftOutOfTheCheck()
    {
        // Every data palette color and every chromatic text or line token (state colors, accent text) must be on the
        // checked
        // list; the neutral grays (text, muted, line, …) have no spread to check.
        List<string> missing = [];
        foreach (ThemeToken token in StyleValues.Colors)
        {
            bool colored = token.Role == TokenRole.Mark
                || (token.Role is TokenRole.Text or TokenRole.Line
                    && ColorMath.TryParseHex(token.Dark, out (byte R, byte G, byte B) dark)
                    && ColorMath.ChannelSpread(dark) > 0);
            if (colored && !StyleValues.MutedChecked.Contains(token.Name))
            {
                missing.Add(token.Name);
            }
        }

        await Assert.That(string.Join(", ", missing)).IsEmpty();
    }

    #endregion

    #region The check for an application's colors

    [Test, Property("Card", "TEST-UI-PALETTE-CHECK")]
    public async Task SpreadOf128PassesAnd129Fails()
    {
        // #40c0c0 spreads 192 - 64 = 128, #3fc0c0 spreads 129; both lie well inside the contrast bounds on the dark panel.
        string? at = PaletteColors.CheckMuted("#40c0c0", PaletteColors.DarkPanel);
        string? above = PaletteColors.CheckMuted("#3fc0c0", PaletteColors.DarkPanel);

        await Assert.That(at).IsNull();
        await Assert.That(above)
            .IsEqualTo("#3fc0c0: channel spread 129, at most 128 allowed (the largest minus the smallest of red, green, and blue).");
    }

    [Test, Property("Card", "TEST-UI-PALETTE-CHECK")]
    public async Task ContrastAtTheLowerBoundPassesAndJustBelowFails()
    {
        // The two neighboring grays on either side of 4.5:1 to the dark panel, found with the same formula.
        int first = _FirstGrayAtLeast(PaletteColors.MinContrast);
        (string below, double belowRatio) = _Gray(first - 1);
        (string at, double atRatio) = _Gray(first);

        await Assert.That(atRatio).IsGreaterThanOrEqualTo(4.5).And.IsLessThan(4.6);
        await Assert.That(belowRatio).IsLessThan(4.5).And.IsGreaterThan(4.4);
        await Assert.That(PaletteColors.CheckMuted(at, PaletteColors.DarkPanel)).IsNull();
        await Assert.That(PaletteColors.CheckMuted(below, PaletteColors.DarkPanel))
            .IsEqualTo(Invariant($"{below}: contrast {belowRatio:F2}:1 to the panel, at least 4.5:1 needed."));
    }

    [Test, Property("Card", "TEST-UI-PALETTE-CHECK")]
    public async Task ContrastAtTheUpperBoundPassesAndJustAboveFails()
    {
        // The two neighboring grays on either side of 13:1 to the dark panel, found with the same formula.
        int above = _FirstGrayAbove(PaletteColors.MaxContrast);
        (string over, double overRatio) = _Gray(above);
        (string at, double atRatio) = _Gray(above - 1);

        await Assert.That(atRatio).IsLessThanOrEqualTo(13).And.IsGreaterThan(12.8);
        await Assert.That(overRatio).IsGreaterThan(13).And.IsLessThan(13.2);
        await Assert.That(PaletteColors.CheckMuted(at, PaletteColors.DarkPanel)).IsNull();
        await Assert.That(PaletteColors.CheckMuted(over, PaletteColors.DarkPanel))
            .IsEqualTo(Invariant($"{over}: contrast {overRatio:F2}:1 to the panel, at most 13:1 allowed."));
    }

    [Test, Property("Card", "TEST-UI-PALETTE-CHECK")]
    public async Task GlaringBlueFailsWithItsSpread() =>
        await Assert.That(PaletteColors.CheckMuted("#4da3ff", PaletteColors.DarkPanel))
            .IsEqualTo("#4da3ff: channel spread 178, at most 128 allowed (the largest minus the smallest of red, green, and blue).");

    [Test, Property("Card", "TEST-UI-PALETTE-CHECK")]
    public async Task TextThatIsNoColorIsRefusedWithASentence()
    {
        // An application passes its own texts: a name, a short hex form, nothing, and null from a caller that ignores the annotation.
        string?[] inputs = ["red", "#12345", "", null];
        List<string?> answers = [];
        foreach (string? input in inputs)
        {
            answers.Add(PaletteColors.CheckMuted(input!, PaletteColors.DarkPanel)); // null! on purpose: the check answers, never throws.
        }

        string?[] expected =
        [
            "'red' is no color; use #rgb or #rrggbb.",
            "'#12345' is no color; use #rgb or #rrggbb.",
            "'' is no color; use #rgb or #rrggbb.",
            "'' is no color; use #rgb or #rrggbb.",
        ];

        await Assert.That(answers).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    #endregion

    #region The palette and the check's other answers

    [Test]
    public async Task AllHoldsTheTenTokensInNumberOrderWithTheirNames()
    {
        string[] expected =
        [
            "1 blue", "2 green", "3 yellow", "4 orange", "5 red", "6 purple", "7 teal", "8 gray", "9 pink", "10 olive",
        ];
        string[] mismatched = [.. PaletteColors.All
            .Where(static color => color.Dark != _Token(Invariant($"data-{color.Number}")).Dark
                || color.Light != _Token(Invariant($"data-{color.Number}")).Light)
            .Select(static color => color.Name)];

        await Assert.That(PaletteColors.All.Length).IsEqualTo(DataPalette.Count);
        await Assert.That(PaletteColors.All.Select(static color => Invariant($"{color.Number} {color.Name}")))
            .IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(mismatched).IsEmpty();
        await Assert.That(PaletteColors.All[2].Variable).IsEqualTo("--data-3");
        await Assert.That(PaletteColors.All[9].Variable).IsEqualTo("--data-10");
    }

    [Test]
    public async Task VariableFollowsTheNumberOfACopy() =>
        await Assert.That((PaletteColors.All[0] with { Number = 7 }).Variable).IsEqualTo("--data-7");

    [Test]
    public async Task DarkPanelIsThePanelTokenOfTheDarkTheme() =>
        await Assert.That(PaletteColors.DarkPanel).IsEqualTo(_Token("panel").Dark);

    [Test]
    public async Task ShortHexFormIsChecked()
    {
        // #888 is #888888: no spread, about 5:1 on the dark panel; #f00 is pure red, spread 255.
        await Assert.That(PaletteColors.CheckMuted("#888", PaletteColors.DarkPanel)).IsNull();
        await Assert.That(PaletteColors.CheckMuted("#f00", "#181818"))
            .IsEqualTo("#f00: channel spread 255, at most 128 allowed (the largest minus the smallest of red, green, and blue).");
    }

    [Test]
    public async Task PanelThatIsNoColorIsRefusedWithASentence()
    {
        string? named = PaletteColors.CheckMuted("#888888", "black");
        string? missing = PaletteColors.CheckMuted("#888888", null!); // null! on purpose: the check answers, never throws.

        await Assert.That(named).IsEqualTo("The panel 'black' is no color; use #rgb or #rrggbb.");
        await Assert.That(missing).IsEqualTo("The panel '' is no color; use #rgb or #rrggbb.");
    }

    [Test]
    public async Task LongInputIsClippedInTheSentence()
    {
        string echoed = new('x', 64);
        string clipped = new('x', 65);

        await Assert.That(PaletteColors.CheckMuted(echoed, PaletteColors.DarkPanel)).IsEqualTo(Invariant($"'{echoed}' is no color; use #rgb or #rrggbb."));
        await Assert.That(PaletteColors.CheckMuted(clipped, PaletteColors.DarkPanel)).IsEqualTo(Invariant($"'{echoed}…' is no color; use #rgb or #rrggbb."));
    }

    [Test]
    public async Task ALightPanelTurnsTheBoundsAround()
    {
        // On white, a light color fails the floor and black passes no ceiling: the check measures against the given
        // panel.
        await Assert.That(PaletteColors.CheckMuted("#cccccc", "#ffffff")).IsEqualTo("#cccccc: contrast 1.61:1 to the panel, at least 4.5:1 needed.");
        await Assert.That(PaletteColors.CheckMuted("#000000", "#ffffff")).IsEqualTo("#000000: contrast 21.00:1 to the panel, at most 13:1 allowed.");
    }

    [Test]
    [Arguments("#4da3ff", 178)]
    [Arguments("#888", 0)]
    [Arguments("#f00", 255)]
    [Arguments("#40c0c0", 128)]
    public async Task ChannelSpreadOfAColor(string color, int spread) =>
        await Assert.That(PaletteColors.ChannelSpread(color)).IsEqualTo(spread);

    [Test]
    public async Task ChannelSpreadOfTextThatIsNoColorIsNull()
    {
        string?[] inputs = ["red", "#12345", "", null];
        List<int?> spreads = [];
        foreach (string? input in inputs)
        {
            spreads.Add(PaletteColors.ChannelSpread(input!)); // null! on purpose: the member answers, never throws.
        }

        await Assert.That(spreads.All(static spread => spread is null)).IsTrue();
    }

    [Test]
    public async Task ContrastOfAColorToAPanel()
    {
        double? blackOnWhite = PaletteColors.Contrast("#000", "#ffffff");
        double? reversed = PaletteColors.Contrast("#ffffff", "#000000");
        double? blue = PaletteColors.Contrast("#7cb7e8", PaletteColors.DarkPanel);

        await Assert.That(blackOnWhite).IsNotNull().And.IsEqualTo(21).Within(1e-9);
        await Assert.That(reversed).IsEqualTo(blackOnWhite);
        await Assert.That(blue?.ToString("F2", CultureInfo.InvariantCulture)).IsEqualTo("8.28");
    }

    [Test]
    public async Task ContrastWithTextThatIsNoColorIsNull()
    {
        double? badColor = PaletteColors.Contrast("red", PaletteColors.DarkPanel);
        double? badPanel = PaletteColors.Contrast("#888888", "black");
        double? nullColor = PaletteColors.Contrast(null!, PaletteColors
            .DarkPanel); // null! on purpose: the member answers, never throws.
        double? nullPanel = PaletteColors.Contrast("#888888", null!); // null! on purpose: the member answers, never throws.

        await Assert.That(badColor).IsNull();
        await Assert.That(badPanel).IsNull();
        await Assert.That(nullColor).IsNull();
        await Assert.That(nullPanel).IsNull();
    }

    [Test]
    public async Task NumbersAgreeWithTheCheckAtTheBounds()
    {
        // The grays on either side of both contrast bounds and the two spread neighbors: the numbers decide exactly as
        // the check.
        string[] colors =
        [
            _Gray(_FirstGrayAtLeast(PaletteColors.MinContrast) - 1).Hex, _Gray(_FirstGrayAtLeast(PaletteColors
                .MinContrast)).Hex,
            _Gray(_FirstGrayAbove(PaletteColors.MaxContrast) - 1).Hex, _Gray(_FirstGrayAbove(PaletteColors.MaxContrast))
                .Hex,
            "#40c0c0", "#3fc0c0",
        ];
        List<string> disagree = [];
        foreach (string color in colors)
        {
            int spread = PaletteColors.ChannelSpread(color) ?? -1;
            double contrast = PaletteColors.Contrast(color, PaletteColors.DarkPanel) ?? -1;
            bool mutedByNumbers = spread <= PaletteColors.MaxChannelSpread
                && contrast >= PaletteColors.MinContrast && contrast <= PaletteColors.MaxContrast;
            bool mutedByCheck = PaletteColors.CheckMuted(color, PaletteColors.DarkPanel) is null;
            if (mutedByNumbers != mutedByCheck)
            {
                disagree.Add(color);
            }
        }

        await Assert.That(string.Join(", ", disagree)).IsEmpty();
        await Assert.That(PaletteColors.CheckMuted(colors[0], PaletteColors.DarkPanel)).IsNotNull();
        await Assert.That(PaletteColors.CheckMuted(colors[1], PaletteColors.DarkPanel)).IsNull();
    }

    #endregion

    #region Helpers

    /// <summary>The token of a name.</summary>
    /// <param name="name">The token name, for example <c>panel</c>.</param>
    /// <returns>The token; throws when the base has no such token.</returns>
    private static ThemeToken _Token(string name) => StyleValues.Colors.Single(token => token.Name == name);

    /// <summary>A gray and its contrast to the dark panel.</summary>
    /// <param name="level">0 to 255.</param>
    /// <returns>The <c>#rrggbb</c> text and the contrast.</returns>
    private static (string Hex, double Ratio) _Gray(int level)
    {
        byte value = checked((byte)level);
        _ = ColorMath.TryParseHex(PaletteColors.DarkPanel, out (byte R, byte G, byte B) panel);
        return (Invariant($"#{value:x2}{value:x2}{value:x2}"), ColorMath.Contrast((value, value, value), panel));
    }

    /// <summary>The darkest gray lighter than the dark panel whose contrast reaches <paramref name="bound"/>.</summary>
    /// <param name="bound">The contrast.</param>
    /// <returns>The gray level; the contrast rises with the level above the panel's own.</returns>
    private static int _FirstGrayAtLeast(double bound)
    {
        for (int level = 0x30; level <= 255; level++)
        {
            if (_Gray(level).Ratio >= bound)
            {
                return level;
            }
        }

        throw new InvalidOperationException("No gray reaches the bound.");
    }

    /// <summary>The darkest gray lighter than the dark panel whose contrast passes <paramref name="bound"/>.</summary>
    /// <param name="bound">The contrast.</param>
    /// <returns>The gray level.</returns>
    private static int _FirstGrayAbove(double bound)
    {
        for (int level = 0x30; level <= 255; level++)
        {
            if (_Gray(level).Ratio > bound)
            {
                return level;
            }
        }

        throw new InvalidOperationException("No gray passes the bound.");
    }

    #endregion
}
