// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>What a tool row renders: icon buttons with their hooks, tooltips, and states, the hidden More button, the
/// refused
/// parameters, a failing tool left out, and the More menu that a fold report fills (a forged report
/// included).</summary>
/// <remarks>Renders with the static HTML renderer: the fold module does not run, so the tests send its report
/// themselves.</remarks>
[Category("Slow")] // Slow by design: composes the sample in process once for the class (the row's messages).
public sealed class ToolRowRenderTests
{
    /// <summary>A run that does nothing.</summary>
    private static readonly Func<Task> _Nothing = static () => Task.CompletedTask;

    /// <summary>The sample of the class: its composition takes the Errors of failing tools.</summary>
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

    [Test]
    public async Task EachToolIsAnIconButtonWithItsHooksTooltipAndState()
    {
        Tool[] tools =
        [
            new("add", "Add one", Icons.Add, "Add one to the counter", _Nothing, priority: 2),
            new("reset", "Reset", Icons.Rotate, "Reset the counter to 0", _Nothing, state: static () => new ToolState(false, "Already 0"),
                destructive: true),
            new("follow", "Follow", Icons.Show, "Follow new rows", _Nothing, state: static () => new ToolState(Pressed: false)),
        ];

        await using Rendered rendered = await Rendered.StartAsync(tools);
        string html = await rendered.HtmlAsync();
        string add = _Tag(html, "add");
        string reset = _Tag(html, "reset");
        string follow = _Tag(html, "follow");
        string more = _MoreTag(html);

        await Assert.That(html).Contains("<div class=\"ni-tool-row\" role=\"toolbar\" aria-label=\"Row\" data-tool-row>");
        await Assert.That(_Ids(html)).IsEquivalentTo(["add", "reset", "follow"], CollectionOrdering.Matching);
        await Assert.That(add).Contains("aria-label=\"Add one\"").And.Contains("data-priority=\"2\"").And.Contains("data-popover-trigger=\"add\"")
            .And.Contains("data-tip=\"Add one to the counter\"").And.DoesNotContain("aria-disabled").And.DoesNotContain("aria-pressed");
        await Assert.That(reset).Contains("aria-disabled=\"true\"").And.Contains("data-tip=\"Already 0\"").And.Contains("data-priority=\"0\"")
            .And.Contains("ni-destructive");
        await Assert.That(add).DoesNotContain("ni-destructive");
        await Assert.That(follow).Contains("aria-pressed=\"false\"").And.Contains("data-tip=\"Follow new rows\"");
        await Assert.That(html).Contains("<span class=\"ni-tool-row-more\" hidden>");
        await Assert.That(more).Contains("aria-label=\"More tools\"").And.Contains("aria-haspopup=\"menu\"").And.Contains("aria-expanded=\"false\"");
        await Assert.That(html).DoesNotContain("data-test=\"tool-menu\"");
    }

    [Test]
    public async Task AToolWhoseCheckThrowsIsLeftOutAndTheOthersStay()
    {
        Tool[] tools =
        [
            new("before", "Before", Icons.Add, "Before", _Nothing),
            new("broken", "Broken", Icons.Add, "Broken", _Nothing, state: static () => throw new InvalidOperationException("boom")),
            new("after", "After", Icons.Add, "After", _Nothing),
        ];

        await using Rendered rendered = await Rendered.StartAsync(tools);

        await Assert.That(_Ids(await rendered.HtmlAsync())).IsEquivalentTo(["before", "after"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TheMoreMenuListsTheReportedToolsByPriorityWithIconLabelAndStateAndIgnoresForgedIds()
    {
        Tool[] tools =
        [
            new("a", "Alpha", Icons.Add, "Alpha tip", _Nothing, priority: 3),
            new("b", "Bravo", Icons.Add, "Bravo tip", _Nothing, priority: 2),
            new("c", "Charlie", Icons.Info, "Charlie tip", _Nothing, priority: 1, state: static () => new ToolState(Pressed: true)),
            new("d", "Delta", Icons.Warning, "Delta tip", _Nothing, priority: 1, state: static () => new ToolState(false, "Not now"),
                destructive: true),
        ];

        // The module hid c and d; a page script adds a forged id, a null, and a repeat.
        await using Rendered rendered = await Rendered.StartAsync(tools);
        await rendered.ReportAsync(["d", "forged", null, "c", "d"]);
        await rendered.OpenMoreAsync();
        string html = await rendered.HtmlAsync();
        string menu = html[html.IndexOf("data-test=\"tool-menu\"", StringComparison.Ordinal)..];
        string charlie = _Tag(menu, "c");
        string delta = _Tag(menu, "d");

        await Assert.That(_Ids(menu)).IsEquivalentTo(["c", "d"], CollectionOrdering.Matching);
        await Assert.That(charlie).Contains("role=\"menuitemcheckbox\"").And.Contains("aria-checked=\"true\"").And.Contains("data-tip=\"Charlie tip\"")
            .And.DoesNotContain("aria-disabled");
        await Assert.That(delta).Contains("role=\"menuitem\"").And.Contains("aria-disabled=\"true\"").And.Contains("data-tip=\"Not now\"")
            .And.Contains("ni-destructive");
        await Assert.That(charlie).DoesNotContain("ni-destructive");
        await Assert.That(menu).Contains("<span class=\"ni-context-label\">Charlie</span>").And.Contains("<span class=\"ni-context-label\">Delta</span>");
        await Assert.That(Regex.Count(menu, "<svg class=\"ni-icon")).IsEqualTo(2);
        await Assert.That(_MoreTag(html)).Contains("aria-expanded=\"true\"");
    }

    [Test]
    public async Task AnEmptyOrMissingReportLeavesTheMenuEmpty()
    {
        Tool[] tools = [new("a", "Alpha", Icons.Add, "Alpha tip", _Nothing), new("b", "Bravo", Icons.Add, "Bravo tip", _Nothing)];

        await using Rendered rendered = await Rendered.StartAsync(tools);
        await rendered.ReportAsync(["b"]);
        await rendered.ReportAsync(null);
        await rendered.OpenMoreAsync();
        string html = await rendered.HtmlAsync();
        string menu = html[html.IndexOf("data-test=\"tool-menu\"", StringComparison.Ordinal)..];

        await Assert.That(_Ids(menu)).IsEmpty();
    }

    [Test]
    public async Task ARowRefusesTwoToolsOfOneIdANullToolAndAnEmptyNameOrOwner()
    {
        Tool a = new("a", "Alpha", Icons.Add, "Alpha tip", _Nothing);

        await Assert.That(() => _RenderAsync([a, a], "Row", "Owner")).Throws<ArgumentException>()
            .WithMessageContaining("Tool a is declared twice in the tool row Row.");
        await Assert.That(() => _RenderAsync([a, null!], "Row", "Owner")).Throws<ArgumentException>()
            .WithMessageContaining("The tool row Row holds a null tool.");
        await Assert.That(() => _RenderAsync([a], " ", "Owner")).Throws<ArgumentException>();
        await Assert.That(() => _RenderAsync([a], "Row", string.Empty)).Throws<ArgumentException>();
        await Assert.That(() => _RenderAsync(null!, "Row", "Owner")).Throws<ArgumentNullException>();
    }

    /// <summary>Renders a row and disposes it at once.</summary>
    /// <param name="tools">The tools.</param>
    /// <param name="name">The accessible name.</param>
    /// <param name="owner">The owner.</param>
    /// <returns>A task.</returns>
    private static async Task _RenderAsync(IReadOnlyList<Tool> tools, string name, string owner)
    {
        await using Rendered rendered = await Rendered.StartAsync(tools, name, owner);
    }

    /// <summary>The opening tag of the element with a tool id.</summary>
    /// <param name="html">The HTML.</param>
    /// <param name="id">The tool id.</param>
    /// <returns>The tag; empty when none.</returns>
    private static string _Tag(string html, string id) =>
        Regex.Match(html, Invariant($"<button[^>]*data-tool=\"{id}\"[^>]*>")).Value;

    /// <summary>The opening tag of the More button.</summary>
    /// <param name="html">The HTML.</param>
    /// <returns>The tag; empty when none.</returns>
    private static string _MoreTag(string html) => Regex.Match(html, "<button[^>]*data-test=\"tools-more\"[^>]*>").Value;

    /// <summary>The tool ids of the elements in document order.</summary>
    /// <param name="html">The HTML.</param>
    /// <returns>The ids.</returns>
    private static string[] _Ids(string html) => [.. Regex.Matches(html, "data-tool=\"([^\"]+)\"").Select(static match => match.Groups[1]
        .Value)];

    /// <summary>One tool row rendered statically in a host that captures it, with the services it injects.</summary>
    private sealed class Rendered : IAsyncDisposable
    {
        /// <summary>The services.</summary>
        private readonly ServiceProvider _Provider;

        /// <summary>The renderer.</summary>
        private readonly Microsoft.AspNetCore.Components.Web.HtmlRenderer _Renderer;

        /// <summary>The window's popovers.</summary>
        private readonly PopoverService _Popovers;

        /// <summary>The rendered host.</summary>
        private Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent _Root;

        /// <summary>The rendered row, or null before the render.</summary>
        private ToolRow? _Row;

        /// <summary>Creates the services and the renderer.</summary>
        private Rendered()
        {
            ServiceCollection services = new();
            _ = services.AddLogging();
            RefusingScript js = new();
            _Popovers = new(new());
            _ = services.AddSingleton<IJSRuntime>(js);
            _ = services.AddSingleton(new ShellScript(js));
            _ = services.AddSingleton(_Popovers);
            _ = services.AddSingleton<ITexts<BaseTexts>>(new EnglishTexts());
            _ = services.AddSingleton(_Sample!.Composition); // Non-null: the class start ran before every test.
            _Provider = services.BuildServiceProvider();
            _Renderer = new(_Provider, _Provider.GetRequiredService<ILoggerFactory>());
        }

        /// <summary>Renders a row named <c>Row</c> of the tools.</summary>
        /// <param name="tools">The tools.</param>
        /// <param name="name">The accessible name.</param>
        /// <param name="owner">The owner.</param>
        /// <returns>The rendered row; disposes itself when the render throws.</returns>
        public static async Task<Rendered> StartAsync(IReadOnlyList<Tool> tools, string name = "Row", string owner = "Owner")
        {
            Rendered rendered = new();
            try
            {
                ParameterView parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(Host.Tools)] = tools,
                    [nameof(Host.Name)] = name,
                    [nameof(Host.Owner)] = owner,
                    [nameof(Host.Capture)] = (Action<ToolRow>)(row => rendered._Row = row),
                });
                rendered._Root = await rendered._Renderer.Dispatcher.InvokeAsync(() => rendered._Renderer
                    .RenderComponentAsync<Host>(parameters));
                return rendered;
            }
            catch (Exception)
            {
                await rendered.DisposeAsync();
                throw;
            }
        }

        /// <summary>The HTML now.</summary>
        /// <returns>The HTML.</returns>
        public Task<string> HtmlAsync() => _Renderer.Dispatcher.InvokeAsync(() => _Root.ToHtmlString());

        /// <summary>Sends a fold report as the module would.</summary>
        /// <param name="ids">The ids.</param>
        /// <returns>A task.</returns>
        public Task ReportAsync(string?[]? ids) => _Renderer.Dispatcher.InvokeAsync(() => _Row!.OnFoldedAsync(
            ids)); // Non-null: StartAsync rendered.

        /// <summary>Opens the More menu through the window's popovers (the id from the More button).</summary>
        /// <returns>A task.</returns>
        public async Task OpenMoreAsync()
        {
            string html = await HtmlAsync();
            string id = Regex.Match(html, "data-popover-trigger=\"(tool-row-more-[0-9]+)\"").Groups[1].Value;
            await _Renderer.Dispatcher.InvokeAsync(() => _Popovers.Toggle(id));
        }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            await _Renderer.DisposeAsync();
            await _Provider.DisposeAsync();
        }
    }

    /// <summary>The host of one row: passes the parameters and captures the row.</summary>
    private sealed class Host : ComponentBase
    {
        /// <summary>Takes the rendered row.</summary>
        [Parameter]
        public Action<ToolRow>? Capture { get; set; }

        /// <summary>The tools.</summary>
        [Parameter]
        public IReadOnlyList<Tool> Tools { get; set; } = [];

        /// <summary>The accessible name.</summary>
        [Parameter]
        public string Name { get; set; } = string.Empty;

        /// <summary>The owner.</summary>
        [Parameter]
        public string Owner { get; set; } = string.Empty;

        /// <inheritdoc/>
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<ToolRow>(0);
            builder.AddComponentParameter(1, nameof(ToolRow.AccessibleName), Name);
            builder.AddComponentParameter(2, nameof(ToolRow.Tools), Tools);
            builder.AddComponentParameter(3, nameof(ToolRow.Owner), Owner);
            builder.AddComponentReferenceCapture(4, row => Capture?.Invoke((ToolRow)row));
            builder.CloseComponent();
        }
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
}
