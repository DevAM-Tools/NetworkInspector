// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>What a plugin's details render: one group per kind in the kind order with its head button first and its
/// count, every item
/// as its name over its full description as text, a closed kind without its items, the remaining fields after the
/// groups, the group
/// state, and the required parameters.</summary>
/// <remarks>Renders with the static HTML renderer in the test process (Contained): a static render dispatches no click,
/// so the group
/// state is checked on the component's own members.</remarks>
public sealed class PluginDetailsRenderTests
{
    [Test]
    public async Task GroupsFollowTheKindOrderEachWithItsHeadFirstAndTheFieldsFollow()
    {
        PluginRow row = _Row(new("command", "sample.greet", "Greets."), new("page", "sample-page", "A page."), new("command", "sample.hello", "Hello."));

        string html = await _RenderAsync(row, []);

        await Assert.That(Regex.Matches(html, "data-kind=\"([a-z]+)\"").Select(static match => match.Groups[1].Value))
            .IsEquivalentTo(["page", "command"], CollectionOrdering.Matching);
        await Assert.That(html).Contains("<h3 class=\"ni-plugin-kind\"><button type=\"button\" class=\"ni-plugin-kind-head\" aria-expanded=\"true\"");
        await Assert.That(System.Net.WebUtility.HtmlDecode(html)).Contains("<span data-test=\"contribution-kind\">Commands · 2</span>");
        await Assert.That(Regex.Replace(html, ">\\s+<", "><")).Contains("<li class=\"ni-plugin-item\"><span class=\"ni-plugin-item-name\">sample.greet</span>"
            + "<span class=\"ni-plugin-item-description\">Greets.</span></li>");
        await Assert.That(html.IndexOf("<dl class=\"ni-details-fields\">", StringComparison.Ordinal))
            .IsGreaterThan(html.LastIndexOf("ni-plugin-kind-group", StringComparison.Ordinal));
        await Assert.That(html).Contains("data-field=\"name\">test.sample</dd>");
    }

    [Test]
    public async Task AClosedKindShowsItsHeadWithoutItsItemsAndTheOthersStayOpen()
    {
        PluginRow row = _Row(new("command", "sample.greet", "Greets."), new("page", "sample-page", "A page."));

        string html = await _RenderAsync(row, ["command"]);

        await Assert.That(html).DoesNotContain("sample.greet");
        await Assert.That(html).Contains("sample-page");
        await Assert.That(Regex.Matches(html, "aria-expanded=\"([a-z]+)\"").Select(static match => match.Groups[1].Value))
            .IsEquivalentTo(["true", "false"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task DescriptionsShowCompleteAndMarkupAsText()
    {
        string description = "<script>alert(1)</script>" + new string('x', 5_000);
        PluginRow row = _Row(new ContributionItem("action", "hostile.act", description));

        string html = await _RenderAsync(row, []);

        await Assert.That(html).DoesNotContain("<script>");
        await Assert.That(html).Contains("&lt;script&gt;alert(1)&lt;/script&gt;" + new string('x', 5_000) + "</span>");
    }

    [Test]
    public async Task APluginWithoutContributionsShowsOnlyItsFields()
    {
        string html = await _RenderAsync(_Row(), []);

        await Assert.That(html).DoesNotContain("ni-plugin-kind-group");
        await Assert.That(html).Contains("<dl class=\"ni-details-fields\">");
    }

    [Test]
    public async Task MissingRowOrClosedKindsAreRefused()
    {
        await Assert.That(async () => await _RenderAsync(null, [])).Throws<ArgumentNullException>();
        await Assert.That(async () => await _RenderAsync(_Row(), null)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ATurnClosesAnOpenKindAndASecondOpensItAgainInTheOwnersSet()
    {
        HashSet<string> closed = new(StringComparer.Ordinal) { "page" };

        PluginDetails.Turn(closed, "command");
        string[] afterFirst = [.. closed.Order(StringComparer.Ordinal)];
        PluginDetails.Turn(closed, "command");

        await Assert.That(afterFirst).IsEquivalentTo(["command", "page"], CollectionOrdering.Matching);
        await Assert.That(closed).IsEquivalentTo(["page"]);
        await Assert.That(() => PluginDetails.Turn(null!, "command")).Throws<ArgumentNullException>();
        await Assert.That(() => PluginDetails.Turn(closed, null!)).Throws<ArgumentNullException>();
    }

    /// <summary>A loaded plugin row with the given contributions.</summary>
    /// <param name="items">The contributions in record order.</param>
    /// <returns>The row.</returns>
    private static PluginRow _Row(params ContributionItem[] items)
    {
        ContributionCount[] counts = [.. items.GroupBy(static item => item.Kind, StringComparer.Ordinal)
            .Select(static group => new ContributionCount(group.Key, group.Count()))];
        return new PluginRow("Sample", "test.sample", "1.2.0", "2.0.0 ≤ host", ["sample"], @"C:\plugins\Sample.dll", PluginState.Loaded, null, "MIT",
            counts, TimeSpan.FromMilliseconds(3), 0, PluginOrigin.Setting, items);
    }

    /// <summary>Renders a plugin's details with the window services it uses.</summary>
    /// <param name="row">The row, or null to leave the required parameter out.</param>
    /// <param name="closed">The closed kinds, or null to leave the required parameter out.</param>
    /// <returns>The HTML.</returns>
    private static async Task<string> _RenderAsync(PluginRow? row, string[]? closed)
    {
        ServiceCollection services = new();
        _ = services.AddLogging();
        RefusingScript js = new();
        ShellScript script = new(js);
        _ = services.AddSingleton<IJSRuntime>(js);
        _ = services.AddSingleton(script);
        _ = services.AddSingleton(new ToastService(script));
        _ = services.AddSingleton<ITexts<BaseTexts>>(new EnglishTexts());
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using Microsoft.AspNetCore.Components.Web.HtmlRenderer renderer = new(provider, provider
            .GetRequiredService<ILoggerFactory>());
        Dictionary<string, object?> parameters = [];
        if (row is not null)
        {
            parameters[nameof(PluginDetails.Row)] = row;
        }

        if (closed is not null)
        {
            parameters[nameof(PluginDetails.ClosedKinds)] = new HashSet<string>(closed, StringComparer.Ordinal);
        }

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent root =
                await renderer.RenderComponentAsync<PluginDetails>(ParameterView.FromDictionary(parameters));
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
}
