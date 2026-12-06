// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The static render of the filter bar: the filter field with its bound and its words, the mode button that
/// names the mode,
/// chips with counts and pressed state, the more line of a capped group, no hidden count and a disabled clear tool
/// while nothing is
/// filtered, the folded Filter tool's tooltip (the member NarrowTool), and the false tip that removes it while the bar
/// is open.</summary>
/// <remarks>Host effect: Contained. The render uses the static HTML renderer in the test process; it starts no module
/// and touches no
/// storage, because a static render is not interactive. The bar reads the live <c>ui.filterPatternSize</c> from a
/// composition, so the
/// class composes the sample in process once.</remarks>
[Category("Slow")] // Slow by design: composes the sample in process once for the class (the bar's live pattern limit).
public sealed class NarrowBarRenderTests
{
    #region Sample and facets of the tests

    /// <summary>The sample of the class: its composition holds the live limits the bar reads.</summary>
    private static InProcessSample? _Sample;

    /// <summary>Starts the sample of the class.</summary>
    /// <returns>A task.</returns>
    [Before(Class)]
    public static async Task StartAsync() => _Sample = await InProcessSample.StartAsync();

    /// <summary>Stops the sample of the class.</summary>
    /// <returns>A task.</returns>
    [After(Class)]
    public static async Task StopAsync()
    {
        if (_Sample is { } sample)
        {
            await sample.DisposeAsync();
        }
    }

    /// <summary>A multiple-choice facet of three types with counts.</summary>
    private static readonly NarrowFacet _Types = new("type", "Type",
        [new NarrowChoice("error", "Error", 3), new NarrowChoice("warning", "Warning", 2), new NarrowChoice("info", "Info", 4)]);

    /// <summary>A single-choice facet of two instances.</summary>
    private static readonly NarrowFacet _Instances = new("instance", "Instance",
        [new NarrowChoice("counter:1", "1 Front door", 1), new NarrowChoice("counter:2", "2 Back door", 0)], Multiple: false);

    /// <summary>Both facets.</summary>
    private static readonly NarrowFacet[] _Both = [_Types, _Instances];

    /// <summary>A facet of <paramref name="count"/> choices <c>c0</c>, <c>c1</c>, … with the counts
    /// <paramref name="countOf"/> gives.</summary>
    /// <param name="count">How many choices.</param>
    /// <param name="countOf">The count of the choice at an index.</param>
    /// <returns>The facet (id <c>source</c>, single choice).</returns>
    private static NarrowFacet _Sources(int count, Func<int, long> countOf) => new("source", "Source",
        [.. Enumerable.Range(0, count).Select(index => new NarrowChoice(Invariant($"c{index}"), Invariant($"C{index}"),
            countOf(index)))],
        Multiple: false);

    #endregion

    #region Render

    [Test]
    public async Task TheBarRendersTheBoundTextBoxChipsWithCountsAndADisabledClearWithoutAHiddenCount()
    {
        NarrowFacet many = new("type", "Type", [new NarrowChoice("error", "Error", 12_345), new NarrowChoice("info", "Info", 0)]);

        string html = await _RenderAsync(new() { [nameof(NarrowBar.PageId)] = "messages", [nameof(NarrowBar.Facets)] =
            new[] { many },
            [nameof(NarrowBar.Hidden)] = 6L });

        await Assert.That(html).Contains("data-test=\"narrow-text\" maxlength=\"1000\" placeholder=\"Filter\" aria-label=\"Filter\"");
        string mode = Regex.Match(html, "<button[^>]*data-tool=\"filter-mode\"[^>]*>").Value;
        await Assert.That(mode).Contains("aria-label=\"Filter mode: Contains\"");
        await Assert.That(mode).Contains("data-tip=\"Filter mode: Contains\"");
        await Assert.That(mode).Contains("aria-haspopup=\"menu\"");
        await Assert.That(mode).Contains("aria-expanded=\"false\"");
        await Assert.That(html).DoesNotContain("menuitemradio").Because("the mode menu renders only while it is open");
        await Assert.That(html).DoesNotContain("filter-problem").Because("an empty text has no problem");
        await Assert.That(html).Contains("data-facet=\"type\"");
        await Assert.That(html).Contains("data-choice=\"error\" aria-pressed=\"false\"");
        await Assert.That(html).Contains("<span class=\"ni-narrow-label\">Error</span> <span class=\"ni-narrow-count\">12 345</span>");
        await Assert.That(html).Contains("<span class=\"ni-narrow-label\">Info</span> <span class=\"ni-narrow-count\">0</span>");
        await Assert.That(html).DoesNotContain("narrow-hidden").Because("nothing is narrowed, so nothing is hidden");
        string clear = Regex.Match(html, "<button[^>]*data-tool=\"narrow-clear\"[^>]*>").Value;
        await Assert.That(clear).Contains("aria-label=\"Clear filter\"");
        await Assert.That(clear).Contains("aria-disabled=\"true\"");
        await Assert.That(clear).Contains("data-tip=\"Nothing is filtered\"");
        await Assert.That(Regex.Count(clear, "data-tip=")).IsEqualTo(1);
        await Assert.That(html).Contains("data-tool=\"narrow-toggle\"");
        await Assert.That(html).Contains("aria-expanded=\"false\"");
    }

    [Test]
    public async Task LabelsRenderAsText()
    {
        NarrowFacet hostile = new("source", "<i>Source</i>", [new NarrowChoice("<b>", "<script>x</script>", 1)]);

        string html = await _RenderAsync(new() { [nameof(NarrowBar.PageId)] = "messages", [nameof(NarrowBar.Facets)] =
            new[] { hostile } });

        await Assert.That(html).Contains("&lt;script&gt;x&lt;/script&gt;");
        await Assert.That(html).DoesNotContain("<script>");
        await Assert.That(html).DoesNotContain("<i>");
    }

    [Test]
    public async Task AColoredChipCarriesItsPaletteNumberAndAPlainChipNone()
    {
        NarrowFacet origins = new("origin", "Origin", [new NarrowChoice("ui", "ui", 1, 1), new NarrowChoice("rest", "rest", 2, 2),
            new NarrowChoice("other", "other", 0)]);

        string html = await _RenderAsync(new() { [nameof(NarrowBar.PageId)] = "commands", [nameof(NarrowBar.Facets)] =
            new[] { origins } });

        await Assert.That(html).Contains("data-choice=\"ui\" data-color=\"1\" aria-pressed=\"false\"");
        await Assert.That(html).Contains("data-choice=\"rest\" data-color=\"2\" aria-pressed=\"false\"");
        await Assert.That(html).Contains("data-choice=\"other\" aria-pressed=\"false\"");
        await Assert.That(html).Contains("<span class=\"ni-narrow-label\">ui</span>").Because("the word stays beside the color");
    }

    [Test]
    public async Task AMissingPageIdANegativeHiddenCountAndMissingFacetsAreRefused()
    {
        NarrowFacet[] facets = [_Types];

        await Assert.That(async () => await _RenderAsync(new() { [nameof(NarrowBar.Facets)] = facets }))
            .Throws<ArgumentException>();
        await Assert.That(async () => await _RenderAsync(new() { [nameof(NarrowBar.PageId)] = "messages" }))
            .Throws<ArgumentNullException>();
        await Assert.That(async () => await _RenderAsync(new() { [nameof(NarrowBar.PageId)] = "messages", [nameof(NarrowBar
            .Facets)] = facets,
            [nameof(NarrowBar.Hidden)] = -1L })).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task ACappedGroupRendersTwentyChipsAndTheMoreLineAndAFullGroupNone()
    {
        NarrowFacet capped = _Sources(21, static index => index);
        NarrowFacet full = new("type", "Type", [.. Enumerable.Range(0, 20).Select(index => new NarrowChoice(Invariant(
            $"t{index}"), "T", 1))]);

        string html = await _RenderAsync(new() { [nameof(NarrowBar.PageId)] = "messages", [nameof(NarrowBar.Facets)] =
            new[] { full, capped } });
        string fullGroup = Regex.Match(html, "data-facet=\"type\".*?</div>", RegexOptions.Singleline).Value;
        string cappedGroup = Regex.Match(html, "data-facet=\"source\".*?</div>", RegexOptions.Singleline).Value;

        await Assert.That(Regex.Count(fullGroup, "data-choice=")).IsEqualTo(20);
        await Assert.That(fullGroup).DoesNotContain("narrow-more");
        await Assert.That(Regex.Count(cappedGroup, "data-choice=")).IsEqualTo(20);
        await Assert.That(cappedGroup).DoesNotContain("data-choice=\"c0\"");
        await Assert.That(WebUtility.HtmlDecode(cappedGroup))
            .Contains("<span class=\"ni-narrow-more\" data-test=\"narrow-more\">1 more — filter to reach it</span>");
    }

    [Test]
    public async Task TheFoldedNarrowToolShowsItsNameAsItsTooltip()
    {
        string html = await _RenderAsync(new() { [nameof(NarrowBar.PageId)] = "messages", [nameof(NarrowBar.Facets)] = _Both });
        string toggle = Regex.Match(html, "<button[^>]*data-tool=\"narrow-toggle\"[^>]*>").Value;

        await Assert.That(toggle).Contains("aria-label=\"Filter\"");
        await Assert.That(toggle).Contains("data-tip=\"Filter\"");
        await Assert.That(toggle).Contains("aria-expanded=\"false\"");
    }

    [Test]
    public async Task AFalseTipInTheButtonsExtraAttributesRemovesItsTooltip()
    {
        // The opened Filter tool (phone) passes data-tip = false (NarrowBar._ToggleHooks): the attribute the button
        // sets must not render, while
        // its accessible name stays. A string in the same place replaces the tip instead (the clear tool's reason).
        string removed = await _RenderButtonAsync(new Dictionary<string, object>(StringComparer.Ordinal) { ["data-tip"] =
            false });
        string replaced = await _RenderButtonAsync(new Dictionary<string, object>(StringComparer.Ordinal) { ["data-tip"] =
            "Other" });

        await Assert.That(removed).DoesNotContain("data-tip");
        await Assert.That(removed).Contains("aria-label=\"Filter\"");
        await Assert.That(replaced).Contains("data-tip=\"Other\"");
        await Assert.That(Regex.Count(replaced, "data-tip=")).IsEqualTo(1);
    }

    /// <summary>Renders an <see cref="IconButton"/> labelled <c>Filter</c> statically with extra attributes.</summary>
    /// <param name="extra">The extra attributes.</param>
    /// <returns>The HTML.</returns>
    private static async Task<string> _RenderButtonAsync(Dictionary<string, object> extra)
    {
        ServiceCollection services = new();
        _ = services.AddLogging();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using Microsoft.AspNetCore.Components.Web.HtmlRenderer renderer = new(provider, provider
            .GetRequiredService<ILoggerFactory>());
        Dictionary<string, object?> parameters = new(StringComparer.Ordinal)
        {
            [nameof(IconButton.Icon)] = Icons.Search,
            [nameof(IconButton.Label)] = "Filter",
            [nameof(IconButton.Extra)] = extra,
        };
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent root =
                await renderer.RenderComponentAsync<IconButton>(ParameterView.FromDictionary(parameters));
            return root.ToHtmlString();
        });
    }

    /// <summary>Renders the bar statically with the services it injects.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The HTML.</returns>
    private static async Task<string> _RenderAsync(Dictionary<string, object?> parameters)
    {
        ServiceCollection services = new();
        _ = services.AddLogging();
        RefusingScript js = new();
        _ = services.AddSingleton<IJSRuntime>(js);
        _ = services.AddSingleton(new ShellScript(js));
        _ = services.AddSingleton<ITexts<BaseTexts>>(new EnglishTexts());
        _ = services.AddSingleton(new PopoverService(new()));
        _ = services.AddSingleton(_Sample!.Composition); // Non-null: the class start ran before every test.
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using Microsoft.AspNetCore.Components.Web.HtmlRenderer renderer = new(provider, provider
            .GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent root =
                await renderer.RenderComponentAsync<NarrowBar>(ParameterView.FromDictionary(parameters));
            return root.ToHtmlString();
        });
    }

    /// <summary>The English base texts.</summary>
    private sealed class EnglishTexts : ITexts<BaseTexts>
    {
        /// <inheritdoc/>
        public BaseTexts Current { get; } = new();
    }

    /// <summary>A script runtime that fails every call: the static render must make none.</summary>
    private sealed class RefusingScript : IJSRuntime
    {
        /// <inheritdoc/>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("No interop expected.");

        /// <inheritdoc/>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken,
            object?[]? args) =>
            throw new InvalidOperationException("No interop expected.");
    }

    #endregion
}
