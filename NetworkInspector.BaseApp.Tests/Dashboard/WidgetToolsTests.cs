// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Dashboard;

/// <summary>The header tools of a widget: the view hands its tools to the frame's context after each render and still
/// runs its own
/// after-render hooks, and the header's host draws the tools as a row and as header menu entries, following the
/// context.</summary>
/// <remarks>Renders with the static HTML renderer; the host reports failing tools to the composition of an in-process
/// sample.</remarks>
[Category("Slow")] // Slow by design: composes the sample in process once for the class (the host's messages).
public sealed class WidgetToolsTests
{
    /// <summary>A run that does nothing.</summary>
    private static readonly Func<Task> _Nothing = static () => Task.CompletedTask;

    /// <summary>The sample of the class.</summary>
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

    #region Context

    [Test]
    public async Task TheContextKeepsTheHandedToolsAndRaisesOncePerHandOver()
    {
        WidgetFrameContext context = _Context();
        int raised = 0;
        context.ToolsChanged += () => raised++;
        Tool[] tools = [new("a", "Alpha", Icons.Add, "Alpha tip", _Nothing)];

        IReadOnlyList<Tool> before = context.Tools;
        context.SetTools(tools);
        IReadOnlyList<Tool> handed = context.Tools;
        context.SetTools(null);

        await Assert.That(before).IsEmpty();
        await Assert.That(handed).IsSameReferenceAs(tools);
        await Assert.That(context.Tools).IsEmpty();
        await Assert.That(raised).IsEqualTo(2);
    }

    #endregion

    #region View

    [Test]
    public async Task AViewHandsItsToolsAfterEachRenderAndStillRunsItsHooksWithTheFirstFlag()
    {
        WidgetFrameContext context = _Context();
        List<bool> hooks = [];
        ProbeView? view = null;
        int handed = 0;
        context.ToolsChanged += () => handed++;

        // The static renderer runs no after-render step: the test makes the two calls the interactive renderer makes.
        await using Rendered rendered = await Rendered.StartAsync(builder =>
        {
            builder.OpenComponent<CascadingValue<WidgetFrameContext>>(0);
            builder.AddComponentParameter(1, "Value", context);
            builder.AddComponentParameter(2, "IsFixed", true);
            builder.AddComponentParameter(3, "ChildContent", (RenderFragment)(inner =>
            {
                inner.OpenComponent<ProbeView>(0);
                inner.AddComponentParameter(1, nameof(ProbeView.State), new ProbeState());
                inner.AddComponentParameter(2, nameof(ProbeView.Hooks), hooks);
                inner.AddComponentReferenceCapture(3, component => view = (ProbeView)component);
                inner.CloseComponent();
            }));
            builder.CloseComponent();
        });
        await rendered.DispatchAsync(async () =>
        {
            await ((IHandleAfterRender)view!).OnAfterRenderAsync(); // Non-null: the render captured it.
            await ((IHandleAfterRender)view!).OnAfterRenderAsync();
        });

        await Assert.That(context.Tools.Select(static tool => tool.Id)).IsEquivalentTo(["probe"]);
        await Assert.That(handed).IsEqualTo(2);
        await Assert.That(hooks).IsEquivalentTo([true, true, false, false], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AViewWithoutToolsHandsNone() =>
        await Assert.That(new PlainView().ToolsOf()).IsEmpty();

    #endregion

    #region Header host

    [Test]
    public async Task TheHostDrawsNothingWithoutTools()
    {
        WidgetFrameContext context = _Context();

        await using Rendered rendered = await Rendered.StartAsync(_Host(context, "Controls of Counter", "Sample"));

        await Assert.That((await rendered.HtmlAsync()).Trim()).IsEmpty();
    }

    [Test]
    public async Task TheHostDrawsTheRowAndOneMenuEntryPerToolAndFollowsTheContext()
    {
        WidgetFrameContext context = _Context();
        await using Rendered rendered = await Rendered.StartAsync(_Host(context, "Controls of Counter", "Sample"));
        Tool[] tools =
        [
            new("rename", "Rename", Icons.Hash, "Rename this counter", _Nothing),
            new("reset", "Reset to 0", Icons.Rotate, "Reset this counter to 0", _Nothing, state: static () => new ToolState(false, "Already 0"),
                destructive: true),
            new("adding", "Adding rows", Icons.Add, "Adding rows: on", _Nothing, state: static () => new ToolState(Pressed: true)),
            new("broken", "Broken", Icons.Add, "Broken", _Nothing, state: static () => throw new InvalidOperationException("boom")),
        ];

        await rendered.DispatchAsync(() => context.SetTools(tools));
        string html = await rendered.HtmlAsync();
        string menu = html[html.IndexOf("ni-widget-tool-menu", StringComparison.Ordinal)..];
        await rendered.DispatchAsync(() => context.SetTools([]));
        string emptied = await rendered.HtmlAsync();

        await Assert.That(html).Contains("<div class=\"ni-tool-row\" role=\"toolbar\" aria-label=\"Controls of Counter\" data-tool-row>");
        await Assert.That(menu).Contains("role=\"menu\" aria-label=\"Controls of Counter\"");
        await Assert.That(Regex.Matches(menu, "data-tool=\"([^\"]+)\"").Select(static match => match.Groups[1].Value))
            .IsEquivalentTo(["rename", "reset", "adding"], CollectionOrdering.Matching);
        await Assert.That(_Tag(menu, "rename")).Contains("class=\"ni-context-entry\"").And.Contains("role=\"menuitem\"")
            .And.Contains("data-tip=\"Rename this counter\"").And.DoesNotContain("aria-disabled");
        await Assert.That(_Tag(menu, "reset")).Contains("class=\"ni-context-entry ni-destructive\"").And.Contains("aria-disabled=\"true\"")
            .And.Contains("data-tip=\"Already 0\"");
        await Assert.That(_Tag(menu, "adding")).Contains("role=\"menuitemcheckbox\"").And.Contains("aria-checked=\"true\"");
        await Assert.That(menu).Contains("<span class=\"ni-context-label\">Reset to 0</span>");
        await Assert.That(html).DoesNotContain("data-tool=\"broken\"");
        await Assert.That(emptied.Trim()).IsEmpty();
    }

    [Test]
    public async Task RetryChecksAFailedToolAgainWithOneNewErrorPerRetryUntilItShows()
    {
        // A tool id of its own, so the Errors of this test are the only ones with it in the class's sample.
        string id = Invariant($"retry-{Guid.NewGuid():N}");
        bool throws = true;
        Tool tool = new(id, "Retry probe", Icons.Add, "Retry probe tip", _Nothing,
            state: () => throws ? throw new InvalidOperationException("still broken") : new ToolState());
        WidgetFrameContext context = _Context();
        await using Rendered rendered = await Rendered.StartAsync(_Host(context, "Controls of Probe", "Sample"));

        // The view hands the tool: it fails once; a second hand-over writes no second Error.
        await rendered.DispatchAsync(() => context.SetTools([tool]));
        await rendered.DispatchAsync(() => context.SetTools([tool]));
        long first = _Errors(id);
        string failedHtml = await rendered.HtmlAsync();

        // Retry with the tool still throwing: one new Error, still left out.
        await rendered.DispatchAsync(() =>
        {
            context.RetryTools();
            context.SetTools([tool]);
        });
        long second = _Errors(id);
        string stillHtml = await rendered.HtmlAsync();

        // Retry with the tool fixed: it shows, and no Error is added.
        throws = false;
        await rendered.DispatchAsync(() =>
        {
            context.RetryTools();
            context.SetTools([tool]);
        });
        long third = _Errors(id);
        string fixedHtml = await rendered.HtmlAsync();

        await Assert.That(first).IsEqualTo(1);
        await Assert.That(failedHtml).DoesNotContain(id);
        await Assert.That(second).IsEqualTo(2);
        await Assert.That(stillHtml).DoesNotContain(id);
        await Assert.That(third).IsEqualTo(2);
        await Assert.That(fixedHtml).Contains(Invariant($"data-tool=\"{id}\""));
    }

    [Test]
    public async Task TheHostRefusesAMissingContextAndAnEmptyNameOrOwner()
    {
        WidgetFrameContext context = _Context();

        await Assert.That(() => _RenderOnceAsync(_Host(null!, "Name", "Owner"))).Throws<ArgumentNullException>();
        await Assert.That(() => _RenderOnceAsync(_Host(context, " ", "Owner"))).Throws<ArgumentException>();
        await Assert.That(() => _RenderOnceAsync(_Host(context, "Name", string.Empty))).Throws<ArgumentException>();
    }

    #endregion

    /// <summary>The Errors written for one tool id in the class's sample (equal Errors merge into one entry with a
    /// count).</summary>
    /// <param name="id">The tool id.</param>
    /// <returns>The count.</returns>
    private static long _Errors(string id) => MessageReads.ReadAll(_Sample!.Composition
        .Messages) // Non-null: the class start ran.
        .Where(entry => entry.Type == MessageType.Error && entry.Text.StartsWith(Invariant($"Tool {id} of Sample failed"), StringComparison
            .Ordinal))
        .Sum(static entry => entry.Count);

    /// <summary>A frame context whose callbacks do nothing.</summary>
    /// <returns>The context.</returns>
    private static WidgetFrameContext _Context() => new(static _ => Task.CompletedTask, static _ => { }, static () =>
        { },
        static (_, _, _) => Task.FromResult(new PopupAnswer(default, false, null, null)));

    /// <summary>The header host of a context.</summary>
    /// <param name="context">The context.</param>
    /// <param name="name">The accessible name.</param>
    /// <param name="owner">The owner.</param>
    /// <returns>The fragment.</returns>
    private static RenderFragment _Host(WidgetFrameContext context, string name, string owner) => builder =>
    {
        builder.OpenComponent<WidgetToolsHost>(0);
        builder.AddComponentParameter(1, nameof(WidgetToolsHost.Context), context);
        builder.AddComponentParameter(2, nameof(WidgetToolsHost.Name), name);
        builder.AddComponentParameter(3, nameof(WidgetToolsHost.Owner), owner);
        builder.CloseComponent();
    };

    /// <summary>Renders a fragment and disposes the renderer at once.</summary>
    /// <param name="content">The content.</param>
    /// <returns>A task.</returns>
    private static async Task _RenderOnceAsync(RenderFragment content)
    {
        await using Rendered rendered = await Rendered.StartAsync(content);
    }

    /// <summary>The opening tag of the element with a tool id.</summary>
    /// <param name="html">The HTML.</param>
    /// <param name="id">The tool id.</param>
    /// <returns>The tag; empty when none.</returns>
    private static string _Tag(string html, string id) => Regex.Match(html, Invariant($"<button[^>]*data-tool=\"{id}\"[^>]*>")).Value;

    /// <summary>The state of the probe views.</summary>
    private sealed record ProbeState;

    /// <summary>A view with one tool that records its after-render hooks (the first-render flag of each).</summary>
    private sealed class ProbeView : WidgetView<ProbeState>
    {
        /// <summary>Where the hooks record.</summary>
        [Parameter]
        public List<bool> Hooks { get; set; } = [];

        /// <inheritdoc/>
        protected override IReadOnlyList<Tool> Tools => [new("probe", "Probe", Icons.Add, "Probe tip", static () => Task.CompletedTask)];

        /// <inheritdoc/>
        protected override void OnAfterRender(bool firstRender) => Hooks.Add(firstRender);

        /// <inheritdoc/>
        protected override Task OnAfterRenderAsync(bool firstRender)
        {
            Hooks.Add(firstRender);
            return Task.CompletedTask;
        }
    }

    /// <summary>A view that declares no tool.</summary>
    private sealed class PlainView : WidgetView<ProbeState>
    {
        /// <summary>The view's tools.</summary>
        /// <returns>The tools.</returns>
        public IReadOnlyList<Tool> ToolsOf() => Tools;
    }

    /// <summary>A fragment rendered statically with the services the header host injects.</summary>
    private sealed class Rendered : IAsyncDisposable
    {
        /// <summary>The services.</summary>
        private readonly ServiceProvider _Provider;

        /// <summary>The renderer.</summary>
        private readonly Microsoft.AspNetCore.Components.Web.HtmlRenderer _Renderer;

        /// <summary>The rendered host.</summary>
        private Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent _Root;

        /// <summary>Creates the services and the renderer.</summary>
        private Rendered()
        {
            ServiceCollection services = new();
            _ = services.AddLogging();
            RefusingScript js = new();
            _ = services.AddSingleton<IJSRuntime>(js);
            _ = services.AddSingleton(new ShellScript(js));
            _ = services.AddSingleton(new PopoverService(new()));
            _ = services.AddSingleton<ITexts<BaseTexts>>(new EnglishTexts());
            _ = services.AddSingleton(_Sample!.Composition); // Non-null: the class start ran before every test.
            _Provider = services.BuildServiceProvider();
            _Renderer = new(_Provider, _Provider.GetRequiredService<ILoggerFactory>());
        }

        /// <summary>Renders the content.</summary>
        /// <param name="content">The content.</param>
        /// <returns>The rendered content; disposes itself when the render throws.</returns>
        public static async Task<Rendered> StartAsync(RenderFragment content)
        {
            Rendered rendered = new();
            try
            {
                ParameterView parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(Host
                    .Content)] = content });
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

        /// <summary>Runs an action on the renderer's dispatcher.</summary>
        /// <param name="action">The action.</param>
        /// <returns>A task.</returns>
        public Task DispatchAsync(Action action) => _Renderer.Dispatcher.InvokeAsync(action);

        /// <summary>Runs asynchronous work on the renderer's dispatcher.</summary>
        /// <param name="work">The work.</param>
        /// <returns>A task that ends with the work.</returns>
        public Task DispatchAsync(Func<Task> work) => _Renderer.Dispatcher.InvokeAsync(work);

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            await _Renderer.DisposeAsync();
            await _Provider.DisposeAsync();
        }
    }

    /// <summary>The host of a fragment.</summary>
    private sealed class Host : ComponentBase
    {
        /// <summary>The content.</summary>
        [Parameter]
        public RenderFragment? Content { get; set; }

        /// <inheritdoc/>
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Content);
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
