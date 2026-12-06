// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The icon catalog of one application: bundled and application icons by name, the neutral icon for an unknown
/// name, the
/// name rule, one catalog per application, and <see cref="IconView"/> drawing through it.</summary>
/// <remarks>Host effect: Contained (in-process; the view renders with the static HTML renderer).</remarks>
public sealed class IconCatalogTests
{
    #region Helpers

    /// <summary>The drawing of the test's application icon.</summary>
    private static readonly IconDrawing _Mark = new("0 0 16 16", "<path d=\"M4 8h8\"/>");

    /// <summary>A catalog with the application icon <c>test.mark</c>.</summary>
    /// <returns>The catalog.</returns>
    private static IconCatalog _WithMark() => new(new Dictionary<string, IconDrawing>(StringComparer.Ordinal) { ["test.mark"] =
        _Mark });

    /// <summary>The HTML <see cref="IconView"/> renders for a name.</summary>
    /// <param name="catalog">The catalog the renderer's services hold, or null for none.</param>
    /// <param name="name">The icon name.</param>
    /// <returns>The HTML.</returns>
    private static async Task<string> _RenderAsync(IconCatalog? catalog, string name)
    {
        ServiceCollection services = new();
        _ = services.AddLogging();
        if (catalog is not null)
        {
            _ = services.AddSingleton(catalog);
        }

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

    /// <summary>The inner markup of a rendered icon.</summary>
    /// <param name="html">The HTML of one icon.</param>
    /// <returns>What lies between the <c>svg</c> tags.</returns>
    private static string _Inner(string html) => Regex.Match(html, "^<svg [^>]*>(.*)</svg>$", RegexOptions.Singleline).Groups[1].Value;

    /// <summary>The inner markup of a bundled icon.</summary>
    /// <param name="name">A bundled name.</param>
    /// <returns>The drawing.</returns>
    private static string _BundledInner(string name) => Icons.TryGetDrawing(name, out string? inner)
        ? inner
        : throw new InvalidOperationException(name);

    #endregion

    #region Catalog

    [Test]
    public async Task BundledApplicationAndUnknownNamesAnswerAsTheirKind()
    {
        IconCatalog catalog = _WithMark();

        await Assert.That(catalog.Contains(Icons.Add)).IsTrue();
        await Assert.That(catalog.Contains("test.mark")).IsTrue();
        await Assert.That(catalog.Contains("test.other")).IsFalse();
        await Assert.That(catalog.IsApplicationIcon("test.mark")).IsTrue();
        await Assert.That(catalog.IsApplicationIcon(Icons.Add)).IsFalse();
        await Assert.That(catalog.IsApplicationIcon("test.other")).IsFalse();
        await Assert.That(catalog.Get("test.mark")).IsSameReferenceAs(_Mark);
        await Assert.That(catalog.Get(Icons.Add)).IsEqualTo(new IconDrawing(IconCatalog.DefaultViewBox, _BundledInner(
            Icons.Add)));
        await Assert.That(catalog.Get("test.other")).IsEqualTo(new IconDrawing(IconCatalog.DefaultViewBox, _BundledInner(Icons
            .File)));
        await Assert.That(catalog.Get(string.Empty)).IsSameReferenceAs(catalog.Get(Icons.File));
    }

    [Test]
    public async Task EachCatalogHoldsOnlyItsOwnApplicationsIcons()
    {
        IconCatalog first = _WithMark();
        IconCatalog second = new(new Dictionary<string, IconDrawing>(StringComparer.Ordinal) { ["other.mark"] = _Mark });

        await Assert.That(first.Contains("other.mark")).IsFalse();
        await Assert.That(second.Contains("test.mark")).IsFalse();
        await Assert.That(IconCatalog.Bundled.Contains("test.mark")).IsFalse();
        await Assert.That(IconCatalog.Bundled.Contains("other.mark")).IsFalse();
        await Assert.That(new WebRegistrations().Icons).IsSameReferenceAs(IconCatalog.Bundled);
    }

    [Test]
    public async Task EveryBundledConstantIsInTheCatalogOnce()
    {
        string[] constants = [.. typeof(Icons).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field.IsLiteral).Select(static field => (string)field.GetRawConstantValue()!)
                .Distinct()];

        // The set is the complete Lucide set; the constants are the names the base uses, each in the set once.
        await Assert.That(constants.Where(static name => !Icons.Names.Contains(name))).IsEmpty();
        await Assert.That(Icons.Names.Count(name => constants.Contains(name))).IsEqualTo(constants.Length);
        await Assert.That(constants.All(IconCatalog.Bundled.Contains)).IsTrue();
        await Assert.That(constants.All(static name => IconCatalog.IsValidName(name))).IsTrue();
    }

    [Test]
    public async Task ABundledNameOrANullArgumentIsRefused()
    {
        Dictionary<string, IconDrawing> taken = new(StringComparer.Ordinal) { [Icons.Menu] = _Mark };

        await Assert.That(() => new IconCatalog(taken)).Throws<ArgumentException>().WithMessageContaining("The icon menu is taken: a base icon.");
        await Assert.That(static () => new IconCatalog(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => IconCatalog.Bundled.Contains(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => IconCatalog.Bundled.Get(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => IconCatalog.Bundled.IsApplicationIcon(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => IconCatalog.NameProblem(null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Name rule

    [Test]
    [Arguments("a")]
    [Arguments("trash-2")]
    [Arguments("sample.flask")]
    [Arguments("a.b-c.d0")]
    public async Task AValidNameHasNoProblem(string name) => await Assert.That(IconCatalog.NameProblem(name)).IsNull();

    [Test]
    public async Task ANameOfSixtyFourCharactersIsValidAndOfSixtyFiveIsNot()
    {
        string sixtyFour = "a." + new string('b', 62);

        await Assert.That(IconCatalog.IsValidName(sixtyFour)).IsTrue();
        await Assert.That(IconCatalog.IsValidName(sixtyFour + "c")).IsFalse();
    }

    [Test]
    [Arguments("")]
    [Arguments("Sample.flask")]
    [Arguments("sample..flask")]
    [Arguments(".flask")]
    [Arguments("flask.")]
    [Arguments(".")]
    [Arguments("sample_flask")]
    [Arguments("sample flask")]
    public async Task AnInvalidNameIsRefusedWithTheRule(string name) =>
        await Assert.That(IconCatalog.NameProblem(name)).IsEqualTo(
            Invariant($"The icon name '{name}' must be lower-case letters, digits, dashes, and dots, at most 64 characters."));

    [Test]
    public async Task ANullNameIsNotValid() => await Assert.That(IconCatalog.IsValidName(null)).IsFalse();

    #endregion

    #region Icon view

    [Test]
    public async Task TheViewDrawsABundledAnApplicationAndTheNeutralIconForAnUnknownName()
    {
        IconCatalog catalog = _WithMark();

        string bundled = await _RenderAsync(catalog, Icons.Add);
        string application = await _RenderAsync(catalog, "test.mark");
        string unknown = await _RenderAsync(catalog, "test.nothing");

        await Assert.That(_Inner(bundled)).IsEqualTo(_BundledInner(Icons.Add));
        await Assert.That(bundled).Contains(" viewBox=\"0 0 24 24\"").And.Contains(" aria-hidden=\"true\"");
        await Assert.That(_Inner(application)).IsEqualTo("<path d=\"M4 8h8\"/>");
        await Assert.That(application).Contains(" viewBox=\"0 0 16 16\"").And.Contains(" stroke=\"currentColor\"");
        await Assert.That(_Inner(unknown)).IsEqualTo(_BundledInner(Icons.File));
    }

    [Test]
    public async Task WithoutACatalogTheViewDrawsTheBundledSet()
    {
        string bundled = await _RenderAsync(null, Icons.Add);
        string application = await _RenderAsync(null, "test.mark");

        await Assert.That(_Inner(bundled)).IsEqualTo(_BundledInner(Icons.Add));
        await Assert.That(_Inner(application)).IsEqualTo(_BundledInner(Icons.File));
    }

    [Test]
    public async Task AViewBoxWithMarkupIsEscapedAsAnAttribute()
    {
        IconCatalog catalog = new(new Dictionary<string, IconDrawing>(StringComparer.Ordinal)
        {
            ["test.box"] = new("0 0 1 1\" onload=\"x", "<path d=\"M1 1\"/>"),
        });

        string html = await _RenderAsync(catalog, "test.box");

        await Assert.That(html).Contains(" viewBox=\"0 0 1 1&quot; onload=&quot;x\"").And.DoesNotContain(" onload=\"");
    }

    #endregion
}
