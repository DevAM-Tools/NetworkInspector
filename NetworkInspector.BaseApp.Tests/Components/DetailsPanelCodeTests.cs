// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The details panel component: its required parameters, the closed and the open form with the stored share,
/// the maximized
/// form with Restore, the window's open state, open, close, and toggle with their events, the resize call of the module
/// (refused and
/// stored), and dispose.</summary>
/// <remarks>Renders with the static HTML renderer against the sample composed in process once for the class, with
/// accepted licenses
/// (the resize command needs them). Host effect: Contained; the share of the page <c>commands</c> is written to the
/// sample's own
/// settings folder, and no other test of the class reads that page's share.</remarks>
[Category("Slow")] // Slow by design: composes the sample in process once for the class and accepts its licenses.
public sealed class DetailsPanelCodeTests
{
    #region Class sample

    /// <summary>The sample of the class.</summary>
    private static InProcessSample? _Sample;

    /// <summary>Starts the sample of the class and accepts its licenses.</summary>
    /// <returns>A task.</returns>
    [Before(Class)]
    public static async Task StartAsync()
    {
        _Sample = await InProcessSample.StartAsync();
        await _Sample.AcceptLicensesAsync();
    }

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

    #endregion

    #region Parameters and forms

    [Test]
    [Arguments(nameof(DetailsPanel<string>.PageId))]
    [Arguments(nameof(DetailsPanel<string>.List))]
    [Arguments(nameof(DetailsPanel<string>.Details))]
    [Arguments(nameof(DetailsPanel<string>.DetailsTitle))]
    public async Task AMissingRequiredParameterIsRefused(string missing) =>
        await Assert.That(async () => await Rendered.StartAsync(new Options { Leave = missing }))
            .Throws<ArgumentNullException>();

    [Test]
    public async Task AnEmptyPageIdIsRefused() =>
        await Assert.That(async () => await Rendered.StartAsync(new Options { Page = "" })).Throws<ArgumentException>();

    [Test]
    public async Task ClosedByDefaultTheListAloneShowsWithTheDefaultShare()
    {
        await using Rendered rendered = await Rendered.StartAsync(new Options { Selected = "seven" });
        string html = await rendered.HtmlAsync();

        await Assert.That(html).StartsWith("<div class=\"ni-details-split\" data-test=\"details-split\" data-open=\"false\" "
            + "style=\"--details-share: 0.5\"><div class=\"ni-details-list\"><p>the list</p></div></div>");
        await Assert.That(rendered.Panel.IsOpen).IsFalse();
    }

    [Test]
    public async Task OpenInTheWindowRendersDividerTitleCloseToolAndTheSelectedDetails()
    {
        await using Rendered rendered = await Rendered.StartAsync(new Options { Selected = "seven", OpenBefore = true });
        string html = await rendered.HtmlAsync();

        await Assert.That(rendered.Panel.IsOpen).IsTrue();
        await Assert.That(html).Contains("data-open=\"true\"");
        await Assert.That(html).Contains("<div class=\"ni-details-divider\" role=\"separator\" aria-orientation=\"horizontal\" tabindex=\"0\" "
            + "data-test=\"details-divider\" aria-label=\"Height of the details\" aria-valuemin=\"15\" aria-valuemax=\"85\" aria-valuenow=\"50\" "
            + "data-tip=\"Drag or use the arrow keys to change the height of the details\"></div>");
        await Assert.That(html).Contains("<aside class=\"ni-details-panel\" data-test=\"details-panel\" aria-label=\"Entry seven\">");
        await Assert.That(html).Contains("<span class=\"ni-details-title\">Entry seven</span>");
        await Assert.That(html).Contains("aria-label=\"Close the details\"").And.Contains("data-test=\"details-close\"");
        await Assert.That(html).Contains("<div class=\"ni-details-body\"><p>details of seven</p></div>");
    }

    [Test]
    public async Task OpenWithoutSelectionSaysSoAndAGoneEntrySaysItIsGone()
    {
        await using Rendered none = await Rendered.StartAsync(new Options { OpenBefore = true });
        await using Rendered gone = await Rendered.StartAsync(new Options { OpenBefore = true, Gone = true });
        string noneHtml = await none.HtmlAsync();
        string goneHtml = await gone.HtmlAsync();

        await Assert.That(noneHtml).Contains("aria-label=\"Details\"");
        await Assert.That(noneHtml).Contains("<p class=\"ni-reading\" data-test=\"details-none\">Select an entry to see its details.</p>");
        await Assert.That(goneHtml).Contains("<p class=\"ni-reading\" data-test=\"details-gone\">This entry no longer exists.</p>");
        await Assert.That(goneHtml).DoesNotContain("details-none");
    }

    [Test]
    public async Task OpenNotMaximizedOffersMaximizeBeforeClose()
    {
        await using Rendered rendered = await Rendered.StartAsync(new Options { Selected = "seven", OpenBefore = true });
        string html = await rendered.HtmlAsync();

        await Assert.That(html).DoesNotContain("data-maximized");
        await Assert.That(html).Contains("aria-label=\"Use the whole height for the details\" aria-pressed=\"false\" "
            + "data-tip=\"Use the whole height for the details\"");
        await Assert.That(html.IndexOf("data-test=\"details-maximize\"", StringComparison.Ordinal))
            .IsLessThan(html.IndexOf("data-test=\"details-close\"", StringComparison.Ordinal));
    }

    [Test]
    public async Task MaximizedInTheWindowRendersTheRootMarkAndRestoreAlsoAfterAClose()
    {
        await using Rendered open = await Rendered.StartAsync(new Options { Selected = "seven", OpenBefore = true,
            MaximizedBefore = true });
        await using Rendered closed = await Rendered.StartAsync(new Options { Selected = "seven", MaximizedBefore = true });
        string openHtml = await open.HtmlAsync();
        string closedHtml = await closed.HtmlAsync();

        await Assert.That(openHtml).StartsWith("<div class=\"ni-details-split\" data-test=\"details-split\" data-open=\"true\" "
            + "data-maximized=\"true\" ");
        await Assert.That(openHtml).Contains("aria-label=\"Give the list its space back\" aria-pressed=\"true\" "
            + "data-tip=\"Give the list its space back\"");
        await Assert.That(closedHtml).StartsWith("<div class=\"ni-details-split\" data-test=\"details-split\" data-open=\"false\" "
            + "data-maximized=\"true\" style=\"--details-share: 0.5\">");
        await Assert.That(closedHtml).DoesNotContain("details-maximize");
    }

    #endregion

    #region Open, close, toggle

    [Test]
    public async Task OpenWithASelectionOpensRecordsAndRaisesOnceAndASecondOpenChangesNothing()
    {
        await using Rendered rendered = await Rendered.StartAsync(new Options { Selected = "seven" });

        await rendered.RunAsync(panel => panel.OpenAsync());
        await rendered.RunAsync(panel => panel.OpenAsync());
        string html = await rendered.HtmlAsync();

        await Assert.That(rendered.Panel.IsOpen).IsTrue();
        await Assert.That(rendered.Session.IsDetailsOpen(Options.DefaultPage)).IsTrue();
        await Assert.That(rendered.Changes).IsEquivalentTo([true], CollectionOrdering.Matching);
        await Assert.That(html).Contains("data-test=\"details-panel\"");
    }

    [Test]
    public async Task OpenWithoutASelectionOpensNothing()
    {
        await using Rendered rendered = await Rendered.StartAsync(new());

        await rendered.RunAsync(panel => panel.OpenAsync());

        await Assert.That(rendered.Panel.IsOpen).IsFalse();
        await Assert.That(rendered.Session.IsDetailsOpen(Options.DefaultPage)).IsFalse();
        await Assert.That(rendered.Changes).IsEmpty();
    }

    [Test]
    public async Task CloseOfAnOpenPanelClosesRecordsAndRaisesAndCloseOfAClosedOneChangesNothing()
    {
        await using Rendered rendered = await Rendered.StartAsync(new Options { Selected = "seven", OpenBefore = true });

        await rendered.RunAsync(panel => panel.CloseAsync());
        await rendered.RunAsync(panel => panel.CloseAsync());
        string html = await rendered.HtmlAsync();

        await Assert.That(rendered.Panel.IsOpen).IsFalse();
        await Assert.That(rendered.Session.IsDetailsOpen(Options.DefaultPage)).IsFalse();
        await Assert.That(rendered.Changes).IsEquivalentTo([false], CollectionOrdering.Matching);
        await Assert.That(html).Contains("data-open=\"false\"").And.DoesNotContain("details-panel");
    }

    [Test]
    public async Task ToggleOpensAClosedPanelAndClosesAnOpenOne()
    {
        await using Rendered rendered = await Rendered.StartAsync(new Options { Selected = "seven" });

        await rendered.RunAsync(panel => panel.ToggleAsync());
        bool afterFirst = rendered.Panel.IsOpen;
        await rendered.RunAsync(panel => panel.ToggleAsync());

        await Assert.That(afterFirst).IsTrue();
        await Assert.That(rendered.Panel.IsOpen).IsFalse();
        await Assert.That(rendered.Changes).IsEquivalentTo([true, false], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TheModulesCloseClosesThePanel()
    {
        await using Rendered rendered = await Rendered.StartAsync(new Options { Selected = "seven", OpenBefore = true });

        await rendered.RunAsync(panel => panel.Close());

        await Assert.That(rendered.Panel.IsOpen).IsFalse();
        await Assert.That(rendered.Changes).IsEquivalentTo([false], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AfterDisposeOpenAndCloseChangeNothingAndASecondDisposeIsQuiet()
    {
        await using Rendered rendered = await Rendered.StartAsync(new Options { Selected = "seven", OpenBefore = true });
        await rendered.RunAsync(async panel => await panel.DisposeAsync());

        await rendered.RunAsync(panel => panel.CloseAsync());
        await rendered.RunAsync(async panel => await panel.DisposeAsync());

        await Assert.That(rendered.Panel.IsOpen).IsTrue();
        await Assert.That(rendered.Changes).IsEmpty();
    }

    #endregion

    #region Resize

    [Test]
    public async Task ResizeIgnoresAnInvalidShareAndStoresAValidOneForEveryWindow()
    {
        const string Page = "commands";
        await using Rendered rendered = await Rendered.StartAsync(new Options { Page = Page, Selected = "seven", OpenBefore =
            true });
        CoreComposition composition = _Sample!.Composition; // Non-null: the class start ran before every test.

        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, 0.1499, 0.8501 })
        {
            await rendered.RunAsync(panel => panel.Resize(invalid));
        }

        bool storedAfterInvalid = composition.DetailsShares.Value.ByPage.ContainsKey(Page);
        await rendered.RunAsync(panel => panel.Resize(0.55));
        await using Rendered second = await Rendered.StartAsync(new Options { Page = Page, OpenBefore = true });
        string html = await second.HtmlAsync();

        await Assert.That(storedAfterInvalid).IsFalse();
        await Assert.That(composition.DetailsShares.Value.ShareOf(Page)).IsEqualTo(0.55);
        await Assert.That(html).Contains("style=\"--details-share: 0.55\"").And.Contains("aria-valuenow=\"55\"");
    }

    #endregion

    #region Rendering helper

    /// <summary>What one render passes and prepares.</summary>
    private sealed class Options
    {
        /// <summary>The page id of the tests that do not resize: never resized, so its share is the default.</summary>
        public const string DefaultPage = "details-panel-test";

        /// <summary>The page id.</summary>
        public string Page { get; init; } = DefaultPage;

        /// <summary>The selected entry, or null.</summary>
        public string? Selected { get; init; }

        /// <summary>Whether the entry is gone.</summary>
        public bool Gone { get; init; }

        /// <summary>Whether the window recorded the panel as open before the render.</summary>
        public bool OpenBefore { get; init; }

        /// <summary>Whether the window recorded the panel as maximized before the render.</summary>
        public bool MaximizedBefore { get; init; }

        /// <summary>The name of a required parameter to leave out, or null.</summary>
        public string? Leave { get; init; }
    }

    /// <summary>One rendered panel with its window services; the open events it raised.</summary>
    private sealed class Rendered : IAsyncDisposable
    {
        /// <summary>The services.</summary>
        private readonly ServiceProvider _Provider;

        /// <summary>The renderer.</summary>
        private readonly Microsoft.AspNetCore.Components.Web.HtmlRenderer _Renderer;

        /// <summary>The rendered host.</summary>
        private Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent _Root;

        /// <summary>The rendered panel, or null before the render.</summary>
        private DetailsPanel<string>? _Panel;

        /// <summary>Creates the services and the renderer.</summary>
        private Rendered()
        {
            ServiceCollection services = new();
            _ = services.AddLogging();
            RefusingScript js = new();
            ShellScript script = new(js);
            ToastService toasts = new(script);
            CoreComposition composition = _Sample!.Composition; // Non-null: the class start ran before every test.
            _ = services.AddSingleton<IJSRuntime>(js);
            _ = services.AddSingleton(script);
            _ = services.AddSingleton(toasts);
            _ = services.AddSingleton(Session);
            _ = services.AddSingleton(new ShellCommands(composition, toasts));
            _ = services.AddSingleton(composition);
            _ = services.AddSingleton<ITexts<BaseTexts>>(new EnglishTexts());
            _Provider = services.BuildServiceProvider();
            _Renderer = new(_Provider, _Provider.GetRequiredService<ILoggerFactory>());
        }

        /// <summary>The window's view state.</summary>
        public ShellSession Session { get; } = new();

        /// <summary>The open events, in order.</summary>
        public List<bool> Changes { get; } = [];

        /// <summary>The rendered panel.</summary>
        public DetailsPanel<string> Panel => _Panel!; // Non-null: StartAsync rendered.

        /// <summary>Renders a panel with a list placeholder, the details <c>details of {entry}</c>, and the title
        /// <c>Entry {entry}</c>.</summary>
        /// <param name="options">The parameters.</param>
        /// <returns>The rendered panel; disposes itself when the render throws.</returns>
        public static async Task<Rendered> StartAsync(Options options)
        {
            Rendered rendered = new();
            try
            {
                if (options.OpenBefore)
                {
                    rendered.Session.SetDetailsOpen(options.Page, true);
                }

                if (options.MaximizedBefore)
                {
                    rendered.Session.SetDetailsMaximized(options.Page, true);
                }

                ParameterView parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(Host.Options)] = options,
                    [nameof(Host.Changed)] = (Action<bool>)rendered.Changes.Add,
                    [nameof(Host.Capture)] = (Action<DetailsPanel<string>>)(panel => rendered._Panel = panel),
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

        /// <summary>Runs a call on the panel on the renderer's dispatcher, as the circuit would.</summary>
        /// <param name="call">The call.</param>
        /// <returns>A task.</returns>
        public Task RunAsync(Func<DetailsPanel<string>, Task> call) => _Renderer.Dispatcher.InvokeAsync(() => call(
            Panel));

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            await _Renderer.DisposeAsync();
            await _Provider.DisposeAsync();
        }
    }

    /// <summary>The host of one panel: passes the parameters (leaving one out on request) and captures the
    /// panel.</summary>
    private sealed class Host : ComponentBase
    {
        /// <summary>The parameters.</summary>
        [Parameter]
        public Options Options { get; set; } = new();

        /// <summary>Takes each open event.</summary>
        [Parameter]
        public Action<bool>? Changed { get; set; }

        /// <summary>Takes the rendered panel.</summary>
        [Parameter]
        public Action<DetailsPanel<string>>? Capture { get; set; }

        /// <inheritdoc/>
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            RenderFragment list = static content => content.AddMarkupContent(0, "<p>the list</p>");
            RenderFragment<string> details = static entry => content =>
            {
                content.OpenElement(0, "p");
                content.AddContent(1, Invariant($"details of {entry}"));
                content.CloseElement();
            };
            Func<string, string> title = static entry => Invariant($"Entry {entry}");
            builder.OpenComponent<DetailsPanel<string>>(0);
            builder.AddComponentParameter(1, nameof(DetailsPanel<string>.PageId), _Unless(nameof(DetailsPanel<string>
                .PageId), Options.Page));
            builder.AddComponentParameter(2, nameof(DetailsPanel<string>.List), _Unless(nameof(DetailsPanel<string>
                .List), list));
            builder.AddComponentParameter(3, nameof(DetailsPanel<string>.Details), _Unless(nameof(DetailsPanel<string>
                .Details), details));
            builder.AddComponentParameter(4, nameof(DetailsPanel<string>.DetailsTitle), _Unless(nameof(
                DetailsPanel<string>.DetailsTitle), title));
            builder.AddComponentParameter(5, nameof(DetailsPanel<string>.Selected), Options.Selected);
            builder.AddComponentParameter(6, nameof(DetailsPanel<string>.Gone), Options.Gone);
            builder.AddComponentParameter(7, nameof(DetailsPanel<string>.OpenChanged), EventCallback.Factory
                .Create<bool>(this, open => Changed?.Invoke(open)));
            builder.AddComponentReferenceCapture(8, panel => Capture?.Invoke((DetailsPanel<string>)panel));
            builder.CloseComponent();
        }

        /// <summary>The value of a required parameter, or null when the options leave it out (as a page that forgot
        /// it).</summary>
        /// <param name="name">The parameter name.</param>
        /// <param name="value">The value.</param>
        /// <returns>The value or null.</returns>
        private object? _Unless(string name, object value) => string.Equals(Options.Leave, name, StringComparison
            .Ordinal)
            ? null
            : value;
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

/// <summary>The texts of the details panel in English and German.</summary>
public sealed class DetailsPanelTextsTests
{
    [Test]
    public async Task EnglishTextsAreThePanelsWords()
    {
        BaseTexts t = new();

        await Assert.That(t.DetailsClose).IsEqualTo("Close the details");
        await Assert.That(t.DetailsResize).IsEqualTo("Height of the details");
        await Assert.That(t.DetailsResizeTip).IsEqualTo("Drag or use the arrow keys to change the height of the details");
        await Assert.That(t.DetailsGone).IsEqualTo("This entry no longer exists.");
        await Assert.That(t.DetailsNone).IsEqualTo("Select an entry to see its details.");
        await Assert.That(t.CopyField("Exception")).IsEqualTo("Copy Exception");
        await Assert.That(t.DetailsToolOpen).IsEqualTo("Show the details of the selected entry");
        await Assert.That(t.DetailsToolClose).IsEqualTo("Hide the details");
        await Assert.That(t.DetailsNeedSelection).IsEqualTo("Select an entry first");
        await Assert.That(t.DetailsMaximize).IsEqualTo("Use the whole height for the details");
        await Assert.That(t.DetailsRestore).IsEqualTo("Give the list its space back");
    }

    [Test]
    public async Task GermanTextsAreThePanelsWords()
    {
        BaseTextsGerman t = new();

        await Assert.That(t.DetailsClose).IsEqualTo("Einzelheiten schließen");
        await Assert.That(t.DetailsResize).IsEqualTo("Höhe der Einzelheiten");
        await Assert.That(t.DetailsResizeTip).IsEqualTo("Ziehen oder Pfeiltasten: Höhe der Einzelheiten ändern");
        await Assert.That(t.DetailsGone).IsEqualTo("Diesen Eintrag gibt es nicht mehr.");
        await Assert.That(t.DetailsNone).IsEqualTo("Wählen Sie einen Eintrag, um seine Einzelheiten zu sehen.");
        await Assert.That(t.CopyField("Ausnahme")).IsEqualTo("Ausnahme kopieren");
        await Assert.That(t.DetailsToolOpen).IsEqualTo("Einzelheiten des gewählten Eintrags zeigen");
        await Assert.That(t.DetailsToolClose).IsEqualTo("Einzelheiten ausblenden");
        await Assert.That(t.DetailsNeedSelection).IsEqualTo("Wählen Sie zuerst einen Eintrag");
        await Assert.That(t.DetailsMaximize).IsEqualTo("Die ganze Höhe für die Einzelheiten nutzen");
        await Assert.That(t.DetailsRestore).IsEqualTo("Der Liste ihren Platz zurückgeben");
    }
}
