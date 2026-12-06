// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The page top row: the default form with the page title, a given title, the custom form, the last of two
/// rows; and the
/// mapping of a page's menu bar.</summary>
public sealed class PageTopRowCodeTests
{
    [Test]
    public async Task DefaultFormShowsThePageTitleThenTheTools()
    {
        string html = await _RenderAsync(_Row(null, custom: false, "tool-a"));

        await Assert.That(html).Contains("<div class=\"ni-page-top \" data-test=\"page-top\">");
        await Assert.That(html).Contains("<h1 class=\"ni-page-title\" data-tip-overflow>Messages</h1><button>tool-a</button>");
    }

    [Test]
    public async Task AGivenTitleWinsOverThePageTitle()
    {
        string html = await _RenderAsync(_Row("Own title", custom: false, "tool-a"));

        await Assert.That(html).Contains(">Own title</h1>");
        await Assert.That(html).DoesNotContain(">Messages</h1>");
    }

    [Test]
    public async Task CustomFormDrawsOnlyItsContent()
    {
        string html = await _RenderAsync(_Row("Ignored", custom: true, "bar"));

        await Assert.That(html).Contains("ni-page-top-custom");
        await Assert.That(html).DoesNotContain("<h1");
        await Assert.That(html).Contains("<button>bar</button>");
    }

    [Test]
    public async Task OfTwoRowsInOnePageTheLastWins()
    {
        RenderFragment rows = builder =>
        {
            _Row(null, custom: false, "first")(builder);
            _Row(null, custom: false, "second")(builder);
        };

        string html = await _RenderAsync(rows);

        await Assert.That(html).Contains("<button>second</button>");
        await Assert.That(html).DoesNotContain("<button>first</button>");
    }

    [Test]
    public async Task MenuBarMapsRootsSubmenusAndLeaves()
    {
        ImmutableArray<MenuNode> roots = MenuBar.ToNodes(
        [
            new MenuBarItem("file", "File", "ignored.command", Children: [new MenuBarItem("file/new", "New", "ui.popup.open", "{\"type\":\"t\"}", Target: "counter:1")]),
            new MenuBarItem("help", "Help", "ui.navigate", "{\"page\":\"about\"}"),
            new MenuBarItem("empty", "Empty", "ui.navigate", Children: []),
        ]);
        MenuNode file = roots[0];
        MenuNode leaf = file.Children.Single();

        await Assert.That(roots.Select(static node => node.Role)).IsEquivalentTo([MenuItemRole.Submenu, MenuItemRole
            .Item, MenuItemRole.Item],
            CollectionOrdering.Matching);
        await Assert.That(file.CommandName).IsNull();
        await Assert.That(leaf.Key).IsEqualTo("file/new");
        await Assert.That(leaf.CommandName).IsEqualTo("ui.popup.open");
        await Assert.That(leaf.ParametersJson).IsEqualTo("{\"type\":\"t\"}");
        await Assert.That(leaf.Target).IsEqualTo("counter:1");
        await Assert.That(roots[1].CommandName).IsEqualTo("ui.navigate");
        await Assert.That(roots[2].CommandName).IsEqualTo("ui.navigate");
    }

    [Test]
    public async Task MenuBarWithoutRootsIsEmpty() =>
        await Assert.That(MenuBar.ToNodes([])).IsEmpty();

    [Test]
    public async Task MenuBarRefusesATakenKeyAtAnyDepth() =>
        await Assert.That(() => MenuBar.ToNodes([new MenuBarItem("file", "File", Children: [new MenuBarItem("file", "Again")])]))
            .Throws<ArgumentException>().WithMessageContaining("The menu bar key file is used twice.");

    [Test]
    [Arguments("", "Label")]
    [Arguments(" ", "Label")]
    [Arguments("key", "")]
    public async Task MenuBarRefusesAnEmptyKeyOrLabel(string key, string label) =>
        await Assert.That(() => MenuBar.ToNodes([new MenuBarItem(key, label)])).Throws<ArgumentException>();

    [Test]
    public async Task MenuBarRefusesNullRootsOrItems()
    {
        await Assert.That(static () => MenuBar.ToNodes(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => MenuBar.ToNodes([null!])).Throws<ArgumentNullException>();
    }

    /// <summary>One page top row with a button as its content.</summary>
    /// <param name="title">The title parameter, or null.</param>
    /// <param name="custom">Whether the page draws the whole row.</param>
    /// <param name="content">The button text.</param>
    /// <returns>The fragment.</returns>
    private static RenderFragment _Row(string? title, bool custom, string content) => builder =>
    {
        builder.OpenComponent<PageTopRow>(0);
        builder.AddComponentParameter(1, nameof(PageTopRow.Title), title);
        builder.AddComponentParameter(2, nameof(PageTopRow.Custom), custom);
        builder.AddComponentParameter(3, nameof(PageTopRow.ChildContent), (RenderFragment)(inner =>
        {
            inner.OpenElement(0, "button");
            inner.AddContent(1, content);
            inner.CloseElement();
        }));
        builder.CloseComponent();
    };

    /// <summary>Renders the rows in a host with the shell's outlet and a view whose page title is
    /// <c>Messages</c>.</summary>
    /// <param name="rows">The page content.</param>
    /// <returns>The HTML of the outlet's header.</returns>
    private static async Task<string> _RenderAsync(RenderFragment rows)
    {
        ServiceCollection services = new();
        _ = services.AddLogging();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using Microsoft.AspNetCore.Components.Web.HtmlRenderer renderer = new(provider, provider
            .GetRequiredService<ILoggerFactory>());
        ParameterView parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(Host.Rows)] =
            rows });
        string html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<Host>(
            parameters)).ToHtmlString());
        int start = html.IndexOf("<header>", StringComparison.Ordinal);
        int end = html.IndexOf("</header>", StringComparison.Ordinal);
        return html[start..end];
    }

    /// <summary>The shell's part: a header with the outlet of the page top row, the cascaded view, and the page
    /// content.</summary>
    private sealed class Host : ComponentBase
    {
        /// <summary>The page content.</summary>
        [Parameter]
        public RenderFragment? Rows { get; set; }

        /// <inheritdoc/>
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<CascadingValue<ShellView>>(0);
            builder.AddComponentParameter(1, "Value", new ShellView("en", "dark", 100, 0, "Messages"));
            builder.AddComponentParameter(2, "ChildContent", (RenderFragment)(inner =>
            {
                inner.OpenElement(0, "header");
                inner.OpenComponent<Microsoft.AspNetCore.Components.Sections.SectionOutlet>(1);
                inner.AddComponentParameter(2, "SectionName", PageTopRow.SectionName);
                inner.CloseComponent();
                inner.CloseElement();
                inner.AddContent(3, Rows);
            }));
            builder.CloseComponent();
        }
    }
}
