// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>What <see cref="SettingEditor"/> renders: one editor per row kind (a choice for every row with choices, its
/// options named
/// in the window language and sending the value), and the scale note: the UI scale choice carries one hidden note with
/// the template
/// of the window language, and no other row carries one.</summary>
/// <remarks>Renders with the static HTML renderer: the after-render fill does not run, so the note stays as the markup
/// leaves it
/// (hidden, empty). Host effect: Contained (in-process sample, no browser).</remarks>
[Category("Slow")] // Slow by design: composes the sample in process once for the class (the services the editor injects).
public sealed class SettingEditorRenderTests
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

    /// <summary>A choice row of a key with the scale choices.</summary>
    /// <param name="key">The setting key.</param>
    /// <returns>The row.</returns>
    private static SettingRow _ChoiceRow(string key) => new(key, "UI scale", "The size of text and controls in percent.", "appearance",
        "Appearance", "Base", SettingScopeId.Profile, "Enum", "200 %", "100 %", null, SettingRowState.Stored, null, ["100 %", "200 %"], null);

    [Test]
    public async Task TheUiScaleChoiceCarriesOneHiddenNoteWithTheTemplate()
    {
        string html = await _RenderAsync(_ChoiceRow("ui.scale"), new());

        await Assert.That(Regex.Count(html, "data-scale-note")).IsEqualTo(1);
        await Assert.That(html).Contains("<p class=\"ni-field-note\" data-scale-note data-template=\"This window shows {0} because it is too narrow "
            + "for {1}.\" aria-live=\"polite\" hidden></p>");
        await Assert.That(html.IndexOf("</select>", StringComparison.Ordinal)).IsLessThan(html.IndexOf("data-scale-note", StringComparison
            .Ordinal));
    }

    [Test]
    public async Task TheNoteTemplateFollowsTheWindowLanguage()
    {
        string html = await _RenderAsync(_ChoiceRow("ui.scale"), new BaseTextsGerman());

        // The renderer encodes non-ASCII characters (ü as &#xFC;); the browser reads the decoded attribute.
        await Assert.That(System.Net.WebUtility.HtmlDecode(html)).Contains("data-template=\"Dieses Fenster zeigt {0}, weil es für {1} zu schmal ist.\"");
    }

    [Test]
    public async Task AnotherChoiceRowCarriesNoNote()
    {
        string html = await _RenderAsync(_ChoiceRow("ui.theme"), new());

        await Assert.That(html).Contains("<select");
        await Assert.That(html).DoesNotContain("data-scale-note");
    }

    /// <summary>A row of a key with a type, a value, and choices.</summary>
    /// <param name="key">The setting key.</param>
    /// <param name="type">The value type.</param>
    /// <param name="value">The value text.</param>
    /// <param name="choices">The choices, or null.</param>
    /// <returns>The row.</returns>
    private static SettingRow _Row(string key, string type, string value, IReadOnlyList<string>? choices) => new(key,
        key, "A setting.",
        "appearance", "Appearance", "Base", SettingScopeId.Profile, type, value, value, null, SettingRowState.Default, null, choices, null);

    [Test]
    [Arguments("Bool", "true", "role=\"switch\"")]
    [Arguments("StringArray", "[\"a\"]", "<ul class=\"ni-list-editor\"")]
    [Arguments("String", "Hello", "type=\"text\"")]
    [Arguments("I64", "5", "type=\"text\"")]
    public async Task ARowWithoutChoicesGetsTheEditorOfItsType(string type, string value, string marker)
    {
        string html = await _RenderAsync(_Row("sample.key", type, value, null), new());

        await Assert.That(html).Contains(marker);
        await Assert.That(html).DoesNotContain("<select");
    }

    [Test]
    public async Task ALanguageRowIsAChoiceOfNativeNamesThatSendsTheCode()
    {
        string html = await _RenderAsync(_Row("ui.language", "String", "de", ["en", "de"]), new BaseTextsGerman());

        await Assert.That(html).Contains("<select");
        await Assert.That(html).DoesNotContain("type=\"text\"");
        await Assert.That(Regex.Count(html, "<option ")).IsEqualTo(2);
        // The static renderer marks the option of the value as selected; the name and the value are what count here.
        await Assert.That(Regex.IsMatch(html, "<option value=\"en\"[^>]*>English</option>")).IsTrue().Because(html);
        await Assert.That(Regex.IsMatch(html, "<option value=\"de\"[^>]*>Deutsch</option>")).IsTrue().Because(html);
    }

    [Test]
    [Arguments("en", "Dark", "Light")]
    [Arguments("de", "Dunkel", "Hell")]
    public async Task TheThemeChoiceReadsInTheWindowLanguage(string language, string dark, string light)
    {
        BaseTexts texts = language == "de"
            ? new BaseTextsGerman()
            : new BaseTexts();

        string html = await _RenderAsync(_Row("ui.theme", "Enum", "dark", ["dark", "light"]), texts);

        await Assert.That(Regex.IsMatch(html, Invariant($"<option value=\"dark\"[^>]*>{dark}</option>"))).IsTrue().Because(html);
        await Assert.That(Regex.IsMatch(html, Invariant($"<option value=\"light\"[^>]*>{light}</option>"))).IsTrue().Because(html);
    }

    /// <summary>Renders the editor for a row with the services it injects.</summary>
    /// <param name="row">The row.</param>
    /// <param name="texts">The base texts of the window language.</param>
    /// <returns>The HTML.</returns>
    private static async Task<string> _RenderAsync(SettingRow row, BaseTexts texts)
    {
        ServiceCollection services = new();
        _ = services.AddLogging();
        RefusingScript js = new();
        ShellScript script = new(js);
        CoreComposition composition = _Sample!.Composition; // Non-null: the class start ran before every test.
        ToastService toasts = new(script);
        ShellCommands commands = new(composition, toasts);
        _ = services.AddSingleton<IJSRuntime>(js);
        _ = services.AddSingleton(script);
        _ = services.AddSingleton(toasts);
        _ = services.AddSingleton(commands);
        _ = services.AddSingleton(new PopupLauncher(commands, composition, toasts));
        _ = services.AddSingleton(composition);
        _ = services.AddSingleton<ITexts<BaseTexts>>(new FixedTexts(texts));
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using Microsoft.AspNetCore.Components.Web.HtmlRenderer renderer = new(provider, provider
            .GetRequiredService<ILoggerFactory>());
        Dictionary<string, object?> parameters = new() { [nameof(SettingEditor.Row)] = row };
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent root =
                await renderer.RenderComponentAsync<SettingEditor>(ParameterView.FromDictionary(parameters));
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
