// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>An application's own icons through <see cref="ShellBuilder.AddIcon"/>: an icon that is not one plain SVG
/// image or whose
/// name is taken is refused when it is added, with one sentence that names the icon and its reason; a plain icon is
/// accepted and
/// reaches a page with only the SVG elements and attributes it was given.</summary>
/// <remarks>Host effect: Contained. The application part runs on a bare <see cref="ShellBuilder"/> (the builder's
/// <c>Shell</c>); the
/// page part renders <see cref="IconView"/> with the static HTML renderer.
/// Sync: the sentences of <c>ApplicationIconCheck</c> and
/// <see cref="ShellBuilder.AddIcon"/> (the expected texts below).</remarks>
public sealed class ApplicationIconTests
{
    #region Helpers

    /// <summary>A plain icon of one path.</summary>
    private const string _Ok = "<svg viewBox=\"0 0 24 24\"><path d=\"M4 12h16\"/></svg>";

    /// <summary>A shell builder on registrations of its own.</summary>
    /// <param name="web">The registrations the builder commits to.</param>
    /// <returns>The builder.</returns>
    private static ShellBuilder _Builder(out WebRegistrations web)
    {
        web = new();
        return new ShellBuilder(web, "Test Application");
    }

    /// <summary>The HTML <see cref="IconView"/> renders for a name with the registrations' icon catalog.</summary>
    /// <param name="web">The registrations, committed.</param>
    /// <param name="name">The icon name.</param>
    /// <returns>The HTML.</returns>
    private static async Task<string> _RenderAsync(WebRegistrations web, string name)
    {
        ServiceCollection services = new();
        _ = services.AddLogging();
        _ = services.AddSingleton(web.Icons);
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using Microsoft.AspNetCore.Components.Web.HtmlRenderer renderer = new(provider, provider
            .GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent root = await renderer
                .RenderComponentAsync<IconView>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(IconView.Name)] = name }));
            return root.ToHtmlString();
        });
    }

    #endregion

    [Test, Property("Card", "TEST-UI-ICONS-APP-SAFE")]
    [Arguments("test.script", "<svg viewBox=\"0 0 24 24\"><script>alert(1)</script><path d=\"M4 12h16\"/></svg>",
        "The icon test.script holds a script element; an icon may hold drawing elements only.", "svg")]
    [Arguments("test.onload", "<svg viewBox=\"0 0 24 24\" onload=\"alert(1)\"><path d=\"M4 12h16\"/></svg>",
        "The icon test.onload holds the event attribute onload.", "svg")]
    [Arguments("test.link", "<svg viewBox=\"0 0 24 24\"><use href=\"https://example.com/x.svg\"/></svg>",
        "The icon test.link links an external reference https://example.com/x.svg.", "svg")]
    [Arguments("test.embed", "<svg viewBox=\"0 0 24 24\"><foreignObject width=\"24\" height=\"24\"><p>x</p></foreignObject></svg>",
        "The icon test.embed embeds a document (foreignObject).", "svg")]
    [Arguments("test.html", "<b>x</b>", "The icon test.html is not one SVG image.", "svg")]
    [Arguments("menu", _Ok, "The icon menu is taken: a base icon.", "name")]
    public async Task AnUnsafeIconOrATakenNameIsRefusedWithOneSentenceNamingTheIconAndItsReason(string name, string svg,
        string sentence,
        string parameter)
    {
        ShellBuilder builder = _Builder(out _);

        ArgumentException refused = (await Assert.That(() => builder.AddIcon(name, svg)).Throws<ArgumentException>())!;

        await Assert.That(refused.Message).IsEqualTo(Invariant($"{sentence} (Parameter '{parameter}')"));
    }

    [Test, Property("Card", "TEST-UI-ICONS-APP-SAFE")]
    public async Task APlainOnePathIconIsAcceptedAndItsMarkupOnAPageHoldsOnlyWhatItWasGiven()
    {
        ShellBuilder builder = _Builder(out WebRegistrations web);

        builder.AddIcon("test.ok", _Ok);
        builder.Commit();
        string html = await _RenderAsync(web, "test.ok");
        string inner = Regex.Match(html, "^<svg [^>]*>(.*)</svg>$", RegexOptions.Singleline).Groups[1].Value;

        await Assert.That(html).Contains(" viewBox=\"0 0 24 24\"");
        await Assert.That(inner).IsEqualTo("<path d=\"M4 12h16\"/>");
    }

    #region Code tests of AddIcon

    [Test]
    [Arguments("Sample.flask")]
    [Arguments("sample..flask")]
    [Arguments("sample.")]
    [Arguments("")]
    public async Task AMalformedNameIsRefusedWithTheNameRule(string name)
    {
        ShellBuilder builder = _Builder(out _);

        ArgumentException refused = (await Assert.That(() => builder.AddIcon(name, _Ok)).Throws<ArgumentException>())!;

        await Assert.That(refused.Message).IsEqualTo(
            Invariant($"The icon name '{name}' must be lower-case letters, digits, dashes, and dots, at most 64 characters. (Parameter 'name')"));
    }

    [Test]
    public async Task ANameOfSixtyFourCharactersIsAcceptedAndOfSixtyFiveIsRefusedClipped()
    {
        ShellBuilder builder = _Builder(out _);
        string sixtyFour = "test." + new string('a', 59);

        builder.AddIcon(sixtyFour, _Ok);
        ArgumentException refused = (await Assert.That(() => builder.AddIcon(sixtyFour + "b", _Ok))
            .Throws<ArgumentException>())!;

        await Assert.That(refused.Message).StartsWith(Invariant($"The icon name '{sixtyFour}…' must be"));
    }

    [Test]
    public async Task ANameAddedBeforeIsTakenAndTheFirstDrawingStays()
    {
        ShellBuilder builder = _Builder(out WebRegistrations web);
        builder.AddIcon("test.ok", _Ok);

        ArgumentException refused = (await Assert.That(() => builder.AddIcon("test.ok", "<svg><path d=\"M1 1\"/></svg>")).Throws<ArgumentException>())!;
        builder.Commit();

        await Assert.That(refused.Message).IsEqualTo("The icon test.ok is taken: added before. (Parameter 'name')");
        await Assert.That(web.Icons.Get("test.ok").Inner).IsEqualTo("<path d=\"M4 12h16\"/>");
    }

    [Test]
    public async Task NothingOfARefusedIconReachesTheCatalog()
    {
        ShellBuilder builder = _Builder(out WebRegistrations web);
        _ = await Assert.That(() => builder.AddIcon("test.script", "<svg><script/></svg>")).Throws<ArgumentException>();

        builder.AddIcon("test.ok", _Ok);
        builder.Commit();

        await Assert.That(web.Icons.Contains("test.script")).IsFalse();
        await Assert.That(web.Icons.IsApplicationIcon("test.ok")).IsTrue();
        await Assert.That(web.Icons.Contains(Icons.Menu)).IsTrue();
    }

    [Test]
    public async Task WithoutIconsTheCommittedCatalogHoldsTheBundledSet()
    {
        ShellBuilder builder = _Builder(out WebRegistrations web);

        builder.Commit();

        await Assert.That(web.Icons).IsNotSameReferenceAs(IconCatalog.Bundled);
        await Assert.That(web.Icons.Contains(Icons.Menu)).IsTrue();
        await Assert.That(web.Icons.Contains("test.ok")).IsFalse();
    }

    [Test]
    public async Task NullArgumentsAndAnAddAfterBuildAreRefused()
    {
        ShellBuilder builder = _Builder(out WebRegistrations web);
        web.Freeze();

        await Assert.That(() => builder.AddIcon(null!, _Ok)).Throws<ArgumentNullException>();
        await Assert.That(() => builder.AddIcon("test.ok", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => builder.AddIcon("test.ok", _Ok)).Throws<InvalidOperationException>();
    }

    #endregion
}
