// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>What the context menu renders for each form of an entry: the header line and the text block (no menu
/// items), an item
/// with icon, detail, and tooltip, a disabled item whose reason wins over its tooltip, an item without tooltip, and a
/// submenu.</summary>
/// <remarks>Renders with the static HTML renderer: the menu's script does not run (no placement, no focus).</remarks>
[Category("Slow")] // Slow by design: composes the sample in process once for the class (texts and commands).
public sealed class ContextMenuRenderTests
{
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

    /// <summary>A local action that does nothing.</summary>
    private static readonly Func<ValueTask> _Nothing = static () => ValueTask.CompletedTask;

    /// <summary>The opening tag of the first element with a class.</summary>
    /// <param name="html">The HTML.</param>
    /// <param name="element">The element name.</param>
    /// <param name="text">A text the element's content starts with.</param>
    /// <returns>The opening tag; empty when none.</returns>
    private static string _TagBefore(string html, string element, string text) =>
        Regex.Match(html, Invariant($"<{element}[^>]*>(?:(?!<{element}).)*?{Regex.Escape(text)}"), RegexOptions.Singleline).Value;

    [Test]
    public async Task EachFormRendersItsPartsAndOnlyItemsAreMenuItems()
    {
        ContextMenuEntry[] entries =
        [
            new(LocalText.Fixed("Row 7")) { IsHeader = true },
            new(LocalText.Fixed("Value")) { TextBlock = "First line\nSecond line" },
            new(LocalText.Fixed("Copy"), Children: [new(LocalText.Fixed("Text"), Local: _Nothing) { Detail = "12 ch", Tooltip =
                LocalText.Fixed("row text") }])
            {
                Icon = Icons.Copy,
                Tooltip = LocalText.Fixed("Copy this row"),
            },
            new(LocalText.Fixed("Mark"), Local: _Nothing, DisabledReason: LocalText.Fixed("Needs a writable source"))
            {
                Tooltip = LocalText.Fixed("Never shown"),
            },
            new(LocalText.Fixed("Plain"), Local: _Nothing),
        ];

        string html = await Rendered.HtmlOfAsync(entries);
        string copy = _TagBefore(html, "button", "Copy");
        string text = _TagBefore(html, "button", "Text");
        string mark = _TagBefore(html, "button", "Mark");
        string plain = _TagBefore(html, "button", "Plain");

        await Assert.That(html).Contains("<div class=\"ni-context-header\" role=\"presentation\" data-tip-overflow>Row 7</div>");
        await Assert.That(html).Contains("<div class=\"ni-context-text\" role=\"presentation\">First line&#xA;Second line</div>");
        await Assert.That(html.IndexOf("ni-context-header", StringComparison.Ordinal))
            .IsLessThan(html.IndexOf("ni-context-text", StringComparison.Ordinal));
        await Assert.That(html.IndexOf("ni-context-text", StringComparison.Ordinal)).IsLessThan(html.IndexOf("role=\"menuitem\"", StringComparison
            .Ordinal));
        await Assert.That(Regex.Count(html, "role=\"menuitem\"")).IsEqualTo(4);
        await Assert.That(copy).Contains("aria-haspopup=\"menu\"").And.Contains("data-tip=\"Copy this row\"");
        await Assert.That(html).Contains("<span class=\"ni-context-icon\" aria-hidden=\"true\">");
        await Assert.That(html).Contains("<div class=\"ni-context-submenu\" role=\"menu\" aria-label=\"Copy\" hidden>");
        await Assert.That(text).Contains("data-tip=\"row text\"");
        await Assert.That(html).Contains("<span class=\"ni-context-label\">Text</span><span class=\"ni-context-detail\">12 ch</span>");
        await Assert.That(mark).Contains("aria-disabled=\"true\"").And.Contains("data-tip=\"Needs a writable source\"");
        await Assert.That(html).DoesNotContain("Never shown");
        await Assert.That(plain).DoesNotContain("data-tip").And.DoesNotContain("aria-disabled");
        await Assert.That(Regex.Count(html, "ni-context-icon")).IsEqualTo(1);
    }

    /// <summary>The context menu rendered statically, with the services it injects.</summary>
    private static class Rendered
    {
        /// <summary>Renders the menu, opens <paramref name="entries"/> through the window's service, and answers the
        /// HTML.</summary>
        /// <param name="entries">The entries.</param>
        /// <returns>The HTML of the open menu.</returns>
        public static async Task<string> HtmlOfAsync(IReadOnlyList<ContextMenuEntry> entries)
        {
            ServiceCollection services = new();
            _ = services.AddLogging();
            RefusingScript js = new();
            ShellScript script = new(js);
            ContextMenuService menus = new();
            CoreComposition composition = _Sample!.Composition; // Non-null: the class start ran before every test.
            _ = services.AddSingleton<IJSRuntime>(js);
            _ = services.AddSingleton(script);
            _ = services.AddSingleton(menus);
            ToastService toasts = new(script);
            _ = services.AddSingleton(toasts);
            _ = services.AddSingleton(new ShellCommands(composition, toasts));
            _ = services.AddSingleton<ITexts<BaseTexts>>(new EnglishTexts());
            _ = services.AddSingleton(composition);
            await using ServiceProvider provider = services.BuildServiceProvider();
            await using Microsoft.AspNetCore.Components.Web.HtmlRenderer renderer = new(provider, provider
                .GetRequiredService<ILoggerFactory>());
            Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent root = await renderer.Dispatcher
                .InvokeAsync(() =>
                renderer.RenderComponentAsync<ContextMenu>(ParameterView.Empty));
            await renderer.Dispatcher.InvokeAsync(() => menus.Open(entries, 10, 10, string.Empty));
            return await renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());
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
