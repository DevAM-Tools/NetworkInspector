// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Styling;

/// <summary>The override and path rules of the style builder.</summary>
public sealed class StyleBuilderTests
{
    [Test]
    [Arguments("nope", "#000000")]
    [Arguments("accent", "red;")]
    [Arguments("accent", "a{")]
    [Arguments("accent", "a}")]
    [Arguments("accent", "a<b")]
    [Arguments("accent", "a/*b")]
    [Arguments("accent", "a\nb")]
    [Arguments("accent", "")]
    public async Task RefusedOverrides(string token, string value) =>
        await Assert.That(() => new StyleBuilder().Override(token, value, "#ffffff")).Throws<ArgumentException>();

    [Test]
    public async Task ValueOfTwoHundredOneCharactersIsRefused() =>
        await Assert.That(() => new StyleBuilder().Override("accent", new string('a', 201), "#ffffff")).Throws<ArgumentException>();

    [Test]
    [Arguments("../x.css")]
    [Arguments("a\\x.css")]
    [Arguments("x.css?v=1")]
    [Arguments("https://evil.example/x.css")]
    [Arguments("/x.css")]
    [Arguments("x.js")]
    public async Task RefusedPaths(string path)
    {
        await Assert.That(() => new StyleBuilder().AddStylesheet(path)).Throws<ArgumentException>();
        await Assert.That(() => new StyleBuilder().ReplaceStylesheet(path)).Throws<ArgumentException>();
    }

    [Test]
    public async Task EveryCallAfterFreezeThrows()
    {
        StyleBuilder builder = new();
        builder.Override("accent", "#000000", "#ffffff");
        StyleChoices choices = builder.Freeze();

        await Assert.That(() => builder.Override("accent", "#000000", "#ffffff")).Throws<InvalidOperationException>();
        await Assert.That(() => builder.AddStylesheet("a.css")).Throws<InvalidOperationException>();
        await Assert.That(choices.Overrides.Single().Name).IsEqualTo("accent");
    }
}

/// <summary>The token sheet: both blocks, every name once, overrides in their block only.</summary>
public sealed class StyleSheetWriterTests
{
    [Test]
    public async Task OverrideReplacesTheBaseValueInItsBlockOnly()
    {
        StyleBuilder builder = new();
        builder.Override("accent", "#111111", "#222222");
        string css = StyleSheetWriter.WriteTokens(builder.Freeze());
        int light = css.IndexOf(":root[data-theme=\"light\"]", StringComparison.Ordinal);

        await Assert.That(css[..light]).Contains("--accent: #111111;");
        await Assert.That(css[light..]).Contains("--accent: #222222;");
        await Assert.That(css).DoesNotContain("--accent: #0078d4;");
    }

    [Test]
    public async Task BothBlocksListEveryColorOnceAndEveryValueOnce()
    {
        // The two :root blocks, without the coarse-pointer block at the end (it names two values again on purpose).
        string sheet = StyleSheetWriter.WriteTokens(new StyleBuilder().Freeze());
        string css = sheet[..sheet.IndexOf("@media", StringComparison.Ordinal)];
        int light = css.IndexOf(":root[data-theme=\"light\"]", StringComparison.Ordinal);
        string dark = css[..light];
        string lightBlock = css[light..];

        foreach (ThemeToken color in StyleValues.Colors)
        {
            await Assert.That(Regex.Count(dark, Invariant($@"--{Regex.Escape(color.Name)}:"))).IsEqualTo(1).Because(color
                .Name);
            await Assert.That(Regex.Count(lightBlock, Invariant($@"--{Regex.Escape(color.Name)}:"))).IsEqualTo(1).Because(
                color.Name);
        }

        foreach (StyleValue value in StyleValues.Values)
        {
            await Assert.That(Regex.Count(css, Invariant($@"--{Regex.Escape(value.Name)}:"))).IsEqualTo(1).Because(value
                .Name);
        }

        await Assert.That(css).Contains("font-display: block");
    }

    [Test]
    public async Task CoarsePointerBlockSwitchesRowAndEntryLastAndUnlayered()
    {
        StyleBuilder builder = new();
        builder.Override("list-row-coarse", "3rem", "3rem");
        string css = StyleSheetWriter.WriteTokens(builder.Freeze());
        int block = css.IndexOf("@media (pointer: coarse)", StringComparison.Ordinal);
        int lastRoot = css.LastIndexOf(":root[data-theme=\"light\"]", StringComparison.Ordinal);

        await Assert.That(css).EndsWith(StyleSheetWriter.CoarsePointerBlock);
        await Assert.That(block).IsGreaterThan(lastRoot);
        await Assert.That(Regex.Count(css, "@media")).IsEqualTo(1);
        await Assert.That(css).DoesNotContain("@layer");
        await Assert.That(css).DoesNotContain("!important");
        await Assert.That(css[block..]).Contains("--list-row: var(--list-row-coarse);");
        await Assert.That(css[block..]).Contains("--list-entry: var(--list-entry-coarse);");
        await Assert.That(css[..block]).Contains("--list-row-coarse: 3rem;");
    }
}

/// <summary>The base component sheet and the icon set.</summary>
public sealed class BaseStylesheetTests
{
    [Test]
    public async Task EveryFileIsEmbeddedAndTheSheetIsOneLayer()
    {
        BaseStylesheet sheet = BaseStylesheet.Load();

        await Assert.That(sheet.Text).StartsWith("@layer ni-base {");
        await Assert.That(sheet.Text.TrimEnd()).EndsWith("}");
        await Assert.That(sheet.ETag.Length).IsEqualTo(18);
        foreach (string file in BaseStylesheet.Order)
        {
            await Assert.That(typeof(BaseStylesheet).Assembly.GetManifestResourceNames()).Contains(Invariant(
                $"NetworkInspector.BaseApp.Styles.{file}"));
        }
    }

    [Test]
    public async Task EveryConstantHasADrawing()
    {
        string[] names = [.. typeof(Icons).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field.IsLiteral).Select(static field => (string)field.GetRawConstantValue()!)];

        await Assert.That(names.Length).IsGreaterThanOrEqualTo(37);
        await Assert.That(Icons.Names.Length).IsGreaterThanOrEqualTo(2359);
        foreach (string name in names)
        {
            bool found = Icons.TryGetDrawing(name, out string? drawing);
            await Assert.That(found).IsTrue().Because(name);
            await Assert.That(drawing!).IsNotEmpty();
            await Assert.That(drawing!).DoesNotContain("<script");
            await Assert.That(Regex.IsMatch(drawing!, @"\son\w+=")).IsFalse();
        }

        await Assert.That(Icons.TryGetDrawing("no-such-icon", out _)).IsFalse();
    }

    [Test]
    public async Task LinkButtonHasImmediateHoverAndActiveRulesWithDisabledGuard()
    {
        string css = BaseStylesheet.Load().Text;

        await Assert.That(css).Contains(".ni-link-button {");
        await Assert.That(css).Contains(".ni-link-button:hover:where(:not([aria-disabled=\"true\"]))");
        await Assert.That(css).Contains(".ni-link-button:active:where(:not([aria-disabled=\"true\"]))");
    }

    [Test]
    [Arguments(null, 100)]
    [Arguments(80L, 100)]
    [Arguments(90L, 90)]
    [Arguments(125L, 100)]
    [Arguments(150L, 150)]
    [Arguments(200L, 200)]
    [Arguments(210L, 100)]
    [Arguments(-100L, 100)]
    public async Task AppearanceScaleFallsBackTo100(long? stored, int percent) =>
        await Assert.That(Appearance.ToPercent(stored)).IsEqualTo(percent);
}
