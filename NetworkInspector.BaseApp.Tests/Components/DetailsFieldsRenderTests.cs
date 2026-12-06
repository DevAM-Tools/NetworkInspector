// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>What the details fields render: label and value pairs keyed by id, a long value as preformatted text with a
/// Copy tool
/// (only a long one), a name's tooltip with its keyboard stop, texts as text, an empty list, and the required
/// parameter.</summary>
/// <remarks>Renders with the static HTML renderer in the test process (Contained); the clipboard is never written,
/// because a static
/// render dispatches no click.</remarks>
public sealed class DetailsFieldsRenderTests
{
    [Test]
    public async Task ShortAndLongFieldsRenderAsPairsAndOnlyTheLongOneHasACopyTool()
    {
        DetailsField[] fields =
        [
            new("source", "Source", "plugin Sample"),
            new("exception", "Exception", "InvalidOperationException: boom\n   at Sample.Run()", Long: true),
        ];

        string html = await _RenderAsync(fields);

        await Assert.That(html).StartsWith("<dl class=\"ni-details-fields\">");
        await Assert.That(html).Contains("<div class=\"ni-details-field\"><dt>Source</dt><dd data-field=\"source\">plugin Sample</dd></div>");
        await Assert.That(html).Contains("<dd class=\"ni-details-long\" data-field=\"exception\"><pre class=\"ni-details-pre\">"
            + "InvalidOperationException: boom&#xA;   at Sample.Run()</pre>"); // The renderer writes the line break as a character reference.
        await Assert.That(Regex.Count(html, "data-test=\"details-copy\"")).IsEqualTo(1);
        await Assert.That(html).Contains("aria-label=\"Copy Exception\"");
        await Assert.That(html).Contains("data-test=\"details-copy\" data-field=\"exception\"");
    }

    [Test]
    public async Task ValuesAndLabelsRenderAsText()
    {
        DetailsField[] fields = [new("text", "<i>Label</i>", "<script>x</script>", Long: true)];

        string html = await _RenderAsync(fields);

        await Assert.That(html).Contains("<dt>&lt;i&gt;Label&lt;/i&gt;</dt>");
        await Assert.That(html).Contains("&lt;script&gt;x&lt;/script&gt;");
        await Assert.That(html).DoesNotContain("<script>");
    }

    [Test]
    public async Task ANameWithATipCarriesItAndTakesTheFocusAndAnEmptyOrAbsentTipGivesNeither()
    {
        DetailsField[] fields =
        [
            new("count", "Count", "4", Tip: "Counts \"equal\" <messages>"),
            new("source", "Source", "sample", Tip: ""),
            new("text", "Text", "note", Long: true),
        ];

        string html = await _RenderAsync(fields);

        await Assert.That(html).Contains("<dt data-tip=\"Counts &quot;equal&quot; &lt;messages&gt;\" tabindex=\"0\">Count</dt>");
        await Assert.That(html).Contains("<div class=\"ni-details-field\"><dt>Source</dt>");
        await Assert.That(html).Contains("<div class=\"ni-details-field\"><dt>Text</dt>");
        await Assert.That(Regex.Count(html, "tabindex=")).IsEqualTo(1);
    }

    [Test]
    public async Task NoFieldsRenderAnEmptyList()
    {
        string html = await _RenderAsync([]);

        await Assert.That(html).IsEqualTo("<dl class=\"ni-details-fields\"></dl>");
    }

    [Test]
    public async Task MissingFieldsAreRefused() =>
        await Assert.That(async () => await _RenderAsync(null)).Throws<ArgumentNullException>();

    /// <summary>Renders the fields with the window services a details template uses.</summary>
    /// <param name="fields">The fields, or null to leave the required parameter out.</param>
    /// <returns>The HTML.</returns>
    private static async Task<string> _RenderAsync(IReadOnlyList<DetailsField>? fields)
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
        if (fields is not null)
        {
            parameters[nameof(DetailsFields.Fields)] = fields;
        }

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent root =
                await renderer.RenderComponentAsync<DetailsFields>(ParameterView.FromDictionary(parameters));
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
