// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>What the JSON structure renders and decides: the parse with its depth bound, the levels open at first and
/// the closed
/// summaries, names of properties and array items, long strings in their own area, markup as text, the bound of shown
/// children with its
/// last line, the line budget of the first render, a text that is no JSON, the fold state and its keys, and the
/// required parameters.</summary>
/// <remarks>Renders with the static HTML renderer in the test process (Contained): a static render dispatches no click,
/// so the fold
/// state is checked on the component's own members, or a fold runs through the component's event entry and the render
/// after it is read
/// (<see cref="RenderedTree"/>).</remarks>
public sealed class JsonTreeRenderTests
{
    #region Parse

    [Test]
    public async Task AnObjectParsesAndATextThatIsNoJsonDoesNot()
    {
        using JsonDocument? parsed = JsonTree.TryParse("{\"a\":[1,2]}");
        using JsonDocument? cut = JsonTree.TryParse("{\"text\":\"bbbb… The parameters of 10 KiB are shortened.");

        await Assert.That(parsed).IsNotNull();
        await Assert.That(cut).IsNull();
        await Assert.That(() => JsonTree.TryParse(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task SixtyFourLevelsParseAndSixtyFiveDoNot()
    {
        using JsonDocument? deepest = JsonTree.TryParse(_Nested(JsonTree.MaxDepth));
        using JsonDocument? deeper = JsonTree.TryParse(_Nested(JsonTree.MaxDepth + 1));

        await Assert.That(deepest).IsNotNull();
        await Assert.That(deeper).IsNull();
    }

    [Test]
    public async Task ALoneSurrogateShowsAsText()
    {
        using JsonDocument? parsed = JsonTree.TryParse("{\"a\":\"\uD800\"}");

        await Assert.That(parsed).IsNull();
    }

    #endregion

    #region Render

    [Test]
    public async Task TwoLevelsAreOpenAtFirstAndDeeperNodesShowTheirCount()
    {
        string html = await _RenderAsync("{\"outer\":{\"inner\":{\"a\":1,\"b\":2,\"c\":3}},\"list\":[\"x\",true,null,4.5]}");

        await Assert.That(html).StartsWith("<div class=\"ni-json\" data-test=\"json-tree\">");
        await Assert.That(_Folds(html)).IsEquivalentTo(["$|true|Fold document", "$/0|true|Fold outer", "$/0/0|false|Unfold inner",
            "$/1|true|Fold list"], CollectionOrdering.Matching);
        await Assert.That(html).Contains("<span class=\"ni-json-summary\">{3}</span>");
        await Assert.That(html).DoesNotContain(">a</span>");
        await Assert.That(html).Contains("<span class=\"ni-json-name\">outer</span><span class=\"ni-json-punct\">:</span>");
        await Assert.That(html).Contains("<span class=\"ni-json-index\">0</span><span class=\"ni-json-punct\">:</span>"
            + "<span class=\"ni-json-string\">");
        await Assert.That(Regex.IsMatch(html, "<span class=\"ni-json-string\">(\"|&quot;)x(\"|&quot;)</span>")).IsTrue();
        await Assert.That(html).Contains("<span class=\"ni-json-scalar\">true</span>");
        await Assert.That(html).Contains("<span class=\"ni-json-scalar\">null</span>");
        await Assert.That(html).Contains("<span class=\"ni-json-scalar\">4.5</span>");
    }

    [Test]
    public async Task OpenDepthZeroShowsTheRootClosedWithItsCountAndAnArrayInBrackets()
    {
        string objectHtml = await _RenderAsync("{\"a\":1,\"b\":2}", openDepth: 0);
        string arrayHtml = await _RenderAsync("[1,2,3]", openDepth: 0);

        await Assert.That(_Folds(objectHtml)).IsEquivalentTo(["$|false|Unfold document"], CollectionOrdering.Matching);
        await Assert.That(objectHtml).Contains("<span class=\"ni-json-summary\">{2}</span>");
        await Assert.That(arrayHtml).Contains("<span class=\"ni-json-summary\">[3]</span>");
    }

    [Test]
    public async Task AScalarDocumentIsOneLineWithoutAFold()
    {
        string html = await _RenderAsync("42");

        await Assert.That(html).IsEqualTo("<div class=\"ni-json\" data-test=\"json-tree\"><div class=\"ni-json-line\">"
            + "<span class=\"ni-json-scalar\">42</span></div></div>");
    }

    [Test]
    public async Task AStringOfTwoHundredCharactersStaysInlineAndOneMoreGetsItsOwnArea()
    {
        string inline = new('a', JsonTree.LongString);
        string longer = new('b', JsonTree.LongString + 1);

        string html = await _RenderAsync(JsonSerializer.Serialize(new { inline, longer }));

        await Assert.That(Regex.IsMatch(html, "<span class=\"ni-json-string\">(\"|&quot;)" + inline + "(\"|&quot;)</span>")).IsTrue();
        await Assert.That(html).Contains("<pre class=\"ni-json-long\">" + longer + "</pre>");
    }

    [Test]
    public async Task MarkupInNamesAndValuesRendersAsText()
    {
        string html = await _RenderAsync("{\"<img src=x onerror=alert(1)>\":\"<img src=x onerror=alert(1)>\"}");

        await Assert.That(html).DoesNotContain("<img");
        await Assert.That(Regex.Count(html, "&lt;img src=x onerror=alert\\(1\\)&gt;")).IsEqualTo(2);
    }

    [Test]
    public async Task FiveHundredChildrenShowAndOneMoreEndsWithTheMoreLine()
    {
        string atBound = await _RenderAsync(JsonSerializer.Serialize(Enumerable.Range(0, JsonTree.ShownChildren)));
        string overBound = await _RenderAsync(JsonSerializer.Serialize(Enumerable.Range(0, JsonTree.ShownChildren
            + 2)));
        Dictionary<string, int> wide = Enumerable.Range(0, JsonTree.ShownChildren + 1).ToDictionary(static i => "k" + i,
            static i => i);
        string overBoundObject = await _RenderAsync(JsonSerializer.Serialize(wide));

        await Assert.That(atBound).DoesNotContain("json-more");
        await Assert.That(Regex.Count(atBound, "class=\"ni-json-index\"")).IsEqualTo(JsonTree.ShownChildren);
        await Assert.That(Regex.Count(overBound, "class=\"ni-json-index\"")).IsEqualTo(JsonTree.ShownChildren);
        await Assert.That(System.Net.WebUtility.HtmlDecode(overBound)).Contains("data-test=\"json-more\">2 more — Copy holds the full text</div>");
        await Assert.That(System.Net.WebUtility.HtmlDecode(overBoundObject)).Contains("data-test=\"json-more\">1 more — Copy holds the full text</div>");
        await Assert.That(overBoundObject).DoesNotContain(">k500</span>");
    }

    [Test]
    public async Task ATextThatIsNoJsonShowsAsItIs()
    {
        string html = await _RenderAsync("not <b>JSON</b>");

        await Assert.That(html).IsEqualTo("<pre class=\"ni-details-pre\" data-test=\"json-text\">not &lt;b&gt;JSON&lt;/b&gt;</pre>");
    }

    [Test]
    public async Task MissingJsonAndANegativeOpenDepthAreRefused()
    {
        await Assert.That(async () => await _RenderAsync(null)).Throws<ArgumentNullException>();
        await Assert.That(async () => await _RenderAsync("{}", openDepth: -1)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task GermanLabelsNameTheFoldAndTheRoot()
    {
        string html = await _RenderAsync("{\"a\":{\"b\":{}}}", texts: new BaseTextsGerman());

        await Assert.That(_Folds(html)).IsEquivalentTo(["$|true|Dokument zuklappen", "$/0|true|a zuklappen", "$/0/0|false|b aufklappen"],
            CollectionOrdering.Matching);
    }

    #endregion

    #region First render budget

    [Test]
    public async Task FiveHundredArraysOfFiveHundredItemsRenderAtMostTheBudgetPlusTheClosedSummaries()
    {
        string html = await _RenderAsync(_Grid(500, 500));

        int lines = Regex.Count(html, "class=\"ni-json-line[\" ]");
        int summaries = Regex.Count(html, "class=\"ni-json-summary\"");
        string[] folds = _Folds(html);
        await Assert.That(lines - summaries).IsLessThanOrEqualTo(JsonTree.InitialLines);
        await Assert.That(summaries).IsGreaterThan(0);
        await Assert.That(folds[0]).IsEqualTo("$|true|Fold document");
        await Assert.That(folds[1]).IsEqualTo("$/0|true|Fold [0]");
        await Assert.That(folds[^1]).IsEqualTo("$/499|false|Unfold [499]");
    }

    [Test]
    public async Task OpeningAnArrayTheBudgetClosedShowsItsFiveHundredItems()
    {
        await using RenderedTree rendered = await RenderedTree.StartAsync(_Grid(500, 500));
        string before = await rendered.HtmlAsync();

        string after = await rendered.ToggleAsync("$/499");

        await Assert.That(_Folds(before)[^1]).IsEqualTo("$/499|false|Unfold [499]");
        await Assert.That(_Folds(after)[^1]).IsEqualTo("$/499|true|Fold [499]");
        await Assert.That(Regex.Count(after, "class=\"ni-json-index\"") - Regex.Count(before, "class=\"ni-json-index\"")).IsEqualTo(500);
    }

    [Test]
    public async Task ANodeOpensWhenItsChildrenFitTheBudgetExactlyAndStaysClosedOneLineOver()
    {
        // The root line, its 2 child lines, the 3 items of the first array, the 1 item of the second: 7 lines.
        string json = "[[1,2,3],[4]]";

        HashSet<string> fits = _Plan(json, 2, 7);
        HashSet<string> over = _Plan(json, 2, 6);

        await Assert.That(fits).IsEmpty();
        await Assert.That(over).IsEquivalentTo(["$/1"]);
    }

    [Test]
    public async Task OnceANodeIsRefusedEveryLaterNodeStaysClosedEvenWhenItWouldFit()
    {
        // The first array needs 3 lines, which do not fit after the 4 of the root; the second (1 line) would fit, but
        // stays closed.
        HashSet<string> closed = _Plan("{\"a\":[1,2,3],\"b\":[4],\"c\":{\"d\":5}}", 2, 6);

        await Assert.That(closed).IsEquivalentTo(["$/0", "$/1", "$/2"]);
    }

    [Test]
    public async Task ANodeWithMoreThanTheShownChildrenNeedsItsMoreLineToo()
    {
        string wide = "[" + JsonSerializer.Serialize(Enumerable.Range(0, JsonTree.ShownChildren + 1)) + "]";

        HashSet<string> without = _Plan(wide, 2, 1 + 1 + JsonTree.ShownChildren);
        HashSet<string> with = _Plan(wide, 2, 1 + 1 + JsonTree.ShownChildren + 1);

        await Assert.That(without).IsEquivalentTo(["$/0"]);
        await Assert.That(with).IsEmpty();
    }

    [Test]
    public async Task TheRootClosedByTheBudgetAndNodesBelowTheOpenLevelsAreNeverWalked()
    {
        HashSet<string> root = _Plan("[1,2]", 2, 2);
        HashSet<string> depthZero = _Plan("[[1]]", 0, 0);
        HashSet<string> belowLevels = _Plan("[[[1,2,3,4,5]]]", 2, 3);
        HashSet<string> scalar = _Plan("42", 2, 0);

        await Assert.That(root).IsEquivalentTo(["$"]);
        await Assert.That(depthZero).IsEmpty();
        await Assert.That(belowLevels).IsEmpty();
        await Assert.That(scalar).IsEmpty();
    }

    [Test]
    public async Task PlanningRefusesANullSetAndANegativeDepthOrBudget()
    {
        using JsonDocument document = JsonDocument.Parse("[1]");
        JsonElement root = document.RootElement;

        await Assert.That(() => JsonTree.PlanFirstOpen(root, 2, 10, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => JsonTree.PlanFirstOpen(root, -1, 10, [])).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => JsonTree.PlanFirstOpen(root, 2, -1, [])).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task TheSameTextAndDepthKeepTheFoldsAndANewDepthStartsThemOver()
    {
        await using RenderedTree rendered = await RenderedTree.StartAsync("[[1],[2]]");
        _ = await rendered.ToggleAsync("$/0");

        string same = await rendered.SetOpenDepthAsync(2);
        string shallower = await rendered.SetOpenDepthAsync(1);
        string back = await rendered.SetOpenDepthAsync(2);

        await Assert.That(_Folds(same)).IsEquivalentTo(["$|true|Fold document", "$/0|false|Unfold [0]", "$/1|true|Fold [1]"],
            CollectionOrdering.Matching);
        await Assert.That(_Folds(shallower)).IsEquivalentTo(["$|true|Fold document", "$/0|false|Unfold [0]", "$/1|false|Unfold [1]"],
            CollectionOrdering.Matching);
        await Assert.That(_Folds(back)).IsEquivalentTo(["$|true|Fold document", "$/0|true|Fold [0]", "$/1|true|Fold [1]"],
            CollectionOrdering.Matching);
    }

    /// <summary>The paths <see cref="JsonTree.PlanFirstOpen"/> leaves closed for a text.</summary>
    /// <param name="json">The text.</param>
    /// <param name="openDepth">The levels open at first.</param>
    /// <param name="budget">The line budget.</param>
    /// <returns>The closed paths.</returns>
    private static HashSet<string> _Plan(string json, int openDepth, int budget)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        HashSet<string> closed = new(StringComparer.Ordinal);
        JsonTree.PlanFirstOpen(document.RootElement, openDepth, budget, closed);
        return closed;
    }

    #endregion

    #region Folds and lines

    [Test]
    public async Task AFoldTurnsTheFirstStateAndASecondFoldTurnsItBack()
    {
        JsonTree tree = new();

        bool first = tree.IsOpen("$/0", 1);
        tree.Toggle("$/0");
        bool folded = tree.IsOpen("$/0", 1);
        tree.Toggle("$/0");

        await Assert.That(first).IsTrue();
        await Assert.That(folded).IsFalse();
        await Assert.That(tree.IsOpen("$/0", 1)).IsTrue();
        await Assert.That(tree.IsOpen("$/0/0", 2)).IsFalse();
    }

    [Test]
    [Arguments(0, 2, false, false, true)]
    [Arguments(1, 2, false, false, true)]
    [Arguments(2, 2, false, false, false)]
    [Arguments(1, 2, false, true, false)]
    [Arguments(2, 2, false, true, true)]
    [Arguments(0, 0, false, false, false)]
    [Arguments(1, 2, true, false, false)]
    [Arguments(1, 2, true, true, true)]
    public async Task ANodeIsOpenAboveTheOpenDepthUnlessTheBudgetClosedItOrItWasTurned(int depth, int openDepth,
        bool budgetClosed, bool toggled,
        bool open) =>
        await Assert.That(JsonTree.IsOpenAt(depth, openDepth, budgetClosed, toggled)).IsEqualTo(open);

    [Test]
    [Arguments("ArrowRight", false, true)]
    [Arguments("ArrowRight", true, false)]
    [Arguments("ArrowLeft", true, true)]
    [Arguments("ArrowLeft", false, false)]
    [Arguments("Enter", true, false)]
    [Arguments(null, false, false)]
    public async Task ArrowRightUnfoldsArrowLeftFoldsAndOtherKeysChangeNothing(string? key, bool open, bool turns) =>
        await Assert.That(JsonTree.KeyTurns(key, open)).IsEqualTo(turns);

    [Test]
    public async Task AKeyOnAFoldButtonTurnsItsNodeOnceAndNullArgumentsAreRefused()
    {
        JsonTree tree = new();

        tree.OnFoldKey("$/0", 1, new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowLeft" });
        bool afterLeft = tree.IsOpen("$/0", 1);
        tree.OnFoldKey("$/0", 1, new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowLeft" });

        await Assert.That(afterLeft).IsFalse();
        await Assert.That(tree.IsOpen("$/0", 1)).IsFalse();
        await Assert.That(() => tree.OnFoldKey("$", 0, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task PathsNameThePositionAndLabelsTheNameTheIndexOrTheRoot()
    {
        BaseTexts t = new();

        await Assert.That(JsonTree.ChildPath(JsonTree.RootPath, 0)).IsEqualTo("$/0");
        await Assert.That(JsonTree.ChildPath("$/0", 12)).IsEqualTo("$/0/12");
        await Assert.That(JsonTree.LabelOf(null, t)).IsEqualTo("document");
        await Assert.That(JsonTree.LabelOf(new JsonTree.ChildName("3", true), t)).IsEqualTo("[3]");
        await Assert.That(JsonTree.LabelOf(new JsonTree.ChildName("a/b", false), t)).IsEqualTo("a/b");
        await Assert.That(() => JsonTree.LabelOf(null, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task CountsAndSummariesOfObjectsArraysAndScalars()
    {
        using JsonDocument document = JsonDocument.Parse("{\"o\":{\"a\":1,\"b\":2},\"l\":[1,2,3],\"s\":\"x\",\"e\":{},\"big\":[" +
            string.Join(',', Enumerable.Range(0, 1_200)) + "]}");
        JsonElement root = document.RootElement;

        await Assert.That(JsonTree.CountOf(root.GetProperty("o"))).IsEqualTo(2);
        await Assert.That(JsonTree.CountOf(root.GetProperty("l"))).IsEqualTo(3);
        await Assert.That(JsonTree.CountOf(root.GetProperty("s"))).IsEqualTo(0);
        await Assert.That(JsonTree.SummaryOf(root.GetProperty("e"))).IsEqualTo("{0}");
        await Assert.That(JsonTree.SummaryOf(root.GetProperty("l"))).IsEqualTo("[3]");
        await Assert.That(JsonTree.SummaryOf(root.GetProperty("big"))).IsEqualTo("[" + DisplayFormat.Count(1_200) + "]");
    }

    #endregion

    #region Helpers

    /// <summary>A JSON text of <paramref name="levels"/> nested objects: <c>{"a":{"a":…{}…}}</c>.</summary>
    /// <param name="levels">The levels, at least 1.</param>
    /// <returns>The text.</returns>
    private static string _Nested(int levels) => string.Concat(Enumerable.Repeat("{\"a\":", levels - 1)) + "{}" + new string('}',
        levels - 1);

    /// <summary>A JSON array of <paramref name="rows"/> arrays of <paramref name="items"/> numbers each.</summary>
    /// <param name="rows">The outer arrays' count.</param>
    /// <param name="items">The items of each inner array.</param>
    /// <returns>The text.</returns>
    private static string _Grid(int rows, int items) =>
        "[" + string.Join(',', Enumerable.Repeat("[" + string.Join(',', Enumerable.Range(0, items)) + "]", rows)) + "]";

    /// <summary>The fold buttons of a render as <c>path|expanded|label</c>, in document order.</summary>
    /// <param name="html">The HTML.</param>
    /// <returns>The buttons.</returns>
    private static string[] _Folds(string html) =>
        [.. Regex.Matches(html, "<button [^>]*class=\"ni-icon-button ni-json-fold\"[^>]*>").Select(static match => string.Join('|',
            Regex.Match(match.Value, "data-path=\"([^\"]*)\"").Groups[1].Value, Regex.Match(match.Value, "aria-expanded=\"([^\"]*)\"").Groups[1].Value,
            Regex.Match(match.Value, "aria-label=\"([^\"]*)\"").Groups[1].Value))];

    /// <summary>Renders a JSON structure with the window services it uses.</summary>
    /// <param name="json">The text, or null to leave the required parameter out.</param>
    /// <param name="openDepth">The levels open at first, or null for the default.</param>
    /// <param name="texts">The base texts, or null for English.</param>
    /// <returns>The HTML.</returns>
    private static async Task<string> _RenderAsync(string? json, int? openDepth = null, BaseTexts? texts = null)
    {
        ServiceCollection services = new();
        _ = services.AddLogging();
        _ = services.AddSingleton<ITexts<BaseTexts>>(new FixedTexts(texts ?? new BaseTexts()));
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using Microsoft.AspNetCore.Components.Web.HtmlRenderer renderer = new(provider, provider
            .GetRequiredService<ILoggerFactory>());
        Dictionary<string, object?> parameters = [];
        if (json is not null)
        {
            parameters[nameof(JsonTree.Json)] = json;
        }

        if (openDepth is int depth)
        {
            parameters[nameof(JsonTree.OpenDepth)] = depth;
        }

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent root =
                await renderer.RenderComponentAsync<JsonTree>(ParameterView.FromDictionary(parameters));
            return root.ToHtmlString();
        });
    }

    /// <summary>Base texts of one language.</summary>
    /// <param name="texts">The texts.</param>
    private sealed class FixedTexts(BaseTexts texts) : ITexts<BaseTexts>
    {
        /// <inheritdoc/>
        public BaseTexts Current { get; } = texts;
    }

    /// <summary>A JSON structure that stays rendered, so a fold can act on it and the render after it can be read: the
    /// static renderer
    /// dispatches no click, so the fold runs through the component's own event entry, as a click on its button
    /// would.</summary>
    /// <remarks>Not thread-safe: one test uses it on the renderer's dispatcher.</remarks>
    private sealed class RenderedTree : IAsyncDisposable
    {
        /// <summary>The window services of the render.</summary>
        private readonly ServiceProvider _Provider;

        /// <summary>The renderer that keeps the component.</summary>
        private readonly Microsoft.AspNetCore.Components.Web.HtmlRenderer _Renderer;

        /// <summary>The rendered host.</summary>
        private Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent _Root;

        /// <summary>The structure inside the host.</summary>
        private JsonTree? _Tree;

        /// <summary>The host.</summary>
        private TreeHost? _Host;

        /// <summary>The JSON text the host passes.</summary>
        private string _Json = string.Empty;

        /// <summary>Creates the services and the renderer.</summary>
        private RenderedTree()
        {
            ServiceCollection services = new();
            _ = services.AddLogging();
            _ = services.AddSingleton<ITexts<BaseTexts>>(new FixedTexts(new()));
            _Provider = services.BuildServiceProvider();
            _Renderer = new(_Provider, _Provider.GetRequiredService<ILoggerFactory>());
        }

        /// <summary>Renders a structure of a JSON text.</summary>
        /// <param name="json">The text.</param>
        /// <returns>The rendered structure.</returns>
        internal static async Task<RenderedTree> StartAsync(string json)
        {
            RenderedTree rendered = new() { _Json = json };
            rendered._Root = await rendered._Renderer.Dispatcher.InvokeAsync(() =>
                rendered._Renderer.RenderComponentAsync<TreeHost>(rendered._HostParameters(2)));
            return rendered;
        }

        /// <summary>The host's parameters: the text, the depth, and the hooks that capture the host and the
        /// structure.</summary>
        /// <param name="openDepth">The levels open at first.</param>
        /// <returns>The parameters.</returns>
        private ParameterView _HostParameters(int openDepth) => ParameterView.FromDictionary(new Dictionary<string,
            object?>
        {
            [nameof(TreeHost.Json)] = _Json,
            [nameof(TreeHost.OpenDepth)] = openDepth,
            [nameof(TreeHost.Captured)] = (Action<JsonTree>)(tree => _Tree = tree),
            [nameof(TreeHost.Hosted)] = (Action<TreeHost>)(host => _Host = host),
        });

        /// <summary>Passes the same text with a depth, as a page that renders again does, and renders again.</summary>
        /// <param name="openDepth">The levels open at first.</param>
        /// <returns>The HTML after the render.</returns>
        internal async Task<string> SetOpenDepthAsync(int openDepth)
        {
            TreeHost host = _Host ?? throw new InvalidOperationException("The host did not render.");
            await _Renderer.Dispatcher.InvokeAsync(() => host.SetParametersAsync(_HostParameters(openDepth)));
            await _Root.QuiescenceTask;
            return await HtmlAsync();
        }

        /// <summary>The HTML now, read on the renderer's dispatcher (the renderer refuses another thread).</summary>
        /// <returns>The HTML.</returns>
        internal Task<string> HtmlAsync() => _Renderer.Dispatcher.InvokeAsync(_Root.ToHtmlString);

        /// <summary>Folds or unfolds the node at a path as its button's click does and renders again.</summary>
        /// <param name="path">The node's position path.</param>
        /// <returns>The HTML after the render.</returns>
        internal async Task<string> ToggleAsync(string path)
        {
            JsonTree tree = _Tree ?? throw new InvalidOperationException("The structure did not render.");
            await _Renderer.Dispatcher.InvokeAsync(() =>
                ((IHandleEvent)tree).HandleEventAsync(new EventCallbackWorkItem(new Action(() => tree.Toggle(path))),
                    null));
            await _Root.QuiescenceTask;
            return await HtmlAsync();
        }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            await _Renderer.DisposeAsync();
            await _Provider.DisposeAsync();
        }
    }

    /// <summary>Renders one <see cref="JsonTree"/>, hands itself to <see cref="Hosted"/> and the structure to
    /// <see cref="Captured"/>.</summary>
    private sealed class TreeHost : ComponentBase
    {
        /// <summary>The JSON text.</summary>
        [Parameter]
        public string Json { get; set; } = string.Empty;

        /// <summary>The levels open at first.</summary>
        [Parameter]
        public int OpenDepth { get; set; } = 2;

        /// <summary>Receives the rendered structure.</summary>
        [Parameter]
        public Action<JsonTree>? Captured { get; set; }

        /// <summary>Receives this host.</summary>
        [Parameter]
        public Action<TreeHost>? Hosted { get; set; }

        /// <inheritdoc/>
        protected override void OnParametersSet() => Hosted?.Invoke(this);

        /// <inheritdoc/>
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<JsonTree>(0);
            builder.AddComponentParameter(1, nameof(JsonTree.Json), Json);
            builder.AddComponentParameter(2, nameof(JsonTree.OpenDepth), OpenDepth);
            builder.AddComponentReferenceCapture(3, tree => Captured?.Invoke((JsonTree)tree));
            builder.CloseComponent();
        }
    }

    #endregion
}
