// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The trust boundary of application icons: each refusal reason of
/// <see cref="ApplicationIconCheck.TryClean"/>, the order in
/// which the reasons win, and the re-serialization (only allow-listed elements and attributes survive, values and text
/// are escaped,
/// the root's parts land where they belong).</summary>
/// <remarks>
/// Host effect: Contained (in-process, no I/O). Sync: the reasons and the allow list of <c>ApplicationIconCheck</c>
/// and
/// NetworkInspector.BaseApp/README.md § Application icons.</remarks>
public sealed class ApplicationIconCheckTests
{
    #region Helpers

    /// <summary>The refusal of an SVG named <c>test.icon</c>.</summary>
    /// <param name="svg">The SVG text.</param>
    /// <returns>The sentence; <c>accepted</c> when the icon passed.</returns>
    private static string _Refusal(string svg) => ApplicationIconCheck.TryClean("test.icon", svg, out _, out string? problem)
        ? "accepted"
        : problem;

    /// <summary>The drawing of an SVG that must pass.</summary>
    /// <param name="svg">The SVG text.</param>
    /// <returns>The drawing.</returns>
    /// <exception cref="InvalidOperationException">The SVG was refused (the sentence).</exception>
    private static IconDrawing _Drawing(string svg) => ApplicationIconCheck.TryClean("test.icon", svg, out IconDrawing? drawing,
        out string? problem)
        ? drawing
        : throw new InvalidOperationException(problem);

    #endregion

    #region Refusals

    [Test]
    [Arguments("", "is not one SVG image")]
    [Arguments("<svg viewBox=\"0 0 24 24\"><path d=\"M4 12h16\"></svg>", "is not one SVG image")]
    [Arguments("<svg/><svg/>", "is not one SVG image")]
    [Arguments("<!DOCTYPE svg [<!ENTITY x \"y\">]><svg>&x;</svg>", "is not one SVG image")]
    [Arguments("<svg xmlns=\"http://www.w3.org/1999/xhtml\"/>", "is not one SVG image")]
    [Arguments("<SVG/>", "is not one SVG image")]
    [Arguments("<svg><SCRIPT/></svg>", "holds a script element; an icon may hold drawing elements only")]
    [Arguments("<svg><g><path onclick=\"x()\" d=\"M1 1\"/></g></svg>", "holds the event attribute onclick")]
    [Arguments("<svg xmlns:xlink=\"http://www.w3.org/1999/xlink\"><use xlink:href=\"#local\"/></svg>", "links an external reference #local")]
    [Arguments("<svg><image href=\"data:image/png;base64,AA\"/></svg>", "links an external reference data:image/png;base64,AA")]
    [Arguments("<svg><iframe/></svg>", "embeds a document (iframe)")]
    [Arguments("<svg><object/></svg>", "embeds a document (object)")]
    [Arguments("<svg><embed/></svg>", "embeds a document (embed)")]
    [Arguments("<svg><use/></svg>", "holds element use, which an icon may not use")]
    [Arguments("<svg><style>path{fill:red}</style></svg>", "holds element style, which an icon may not use")]
    [Arguments("<svg><svg/></svg>", "holds element svg, which an icon may not use")]
    [Arguments("<svg xmlns:h=\"http://www.w3.org/1999/xhtml\"><h:path/></svg>", "holds attribute xmlns:h, which an icon may not use")]
    [Arguments("<svg><path style=\"fill:red\"/></svg>", "holds attribute style, which an icon may not use")]
    [Arguments("<svg><path class=\"x\"/></svg>", "holds attribute class, which an icon may not use")]
    [Arguments("<svg><g viewBox=\"0 0 1 1\"/></svg>", "holds attribute viewBox, which an icon may not use")]
    [Arguments("<svg><path xml:space=\"preserve\"/></svg>", "holds attribute xml:space, which an icon may not use")]
    [Arguments("<svg>loose text</svg>", "holds text 'loose text', which an icon may not use")]
    [Arguments("<svg><?xml-stylesheet href=\"x.css\"?></svg>", "holds processing instruction xml-stylesheet, which an icon may not use")]
    [Arguments("<svg><path fill=\"#ff0000\" d=\"M1 1\"/></svg>", "uses the colour #ff0000; icons draw in currentColor")]
    [Arguments("<svg stroke=\"red\"/>", "uses the colour red; icons draw in currentColor")]
    [Arguments("<svg><path fill=\"url(#g)\"/></svg>", "uses the colour url(#g); icons draw in currentColor")]
    public async Task EachReasonIsRefusedWithItsSentence(string svg, string reason) =>
        await Assert.That(_Refusal(svg)).IsEqualTo(Invariant($"The icon test.icon {reason}."));

    [Test]
    [Arguments("<svg><path fill=\"red\"/><use/><foreignObject/><image href=\"x\"/><g onload=\"x\"/><script/></svg>",
        "holds a script element; an icon may hold drawing elements only")]
    [Arguments("<svg><path fill=\"red\"/><use/><foreignObject/><image href=\"x\"/><g onload=\"x\"/></svg>", "holds the event attribute onload")]
    [Arguments("<svg><path fill=\"red\"/><use/><foreignObject/><image href=\"x\"/></svg>", "links an external reference x")]
    [Arguments("<svg><path fill=\"red\"/><use/><foreignObject/></svg>", "embeds a document (foreignObject)")]
    [Arguments("<svg><path fill=\"red\"/><use/></svg>", "holds element use, which an icon may not use")]
    [Arguments("<svg><path fill=\"red\" stroke=\"blue\"/></svg>", "uses the colour red; icons draw in currentColor")]
    [Arguments("<svg><script/><path d=\"M1 1\">", "is not one SVG image")]
    public async Task TheBestRankedReasonWinsWhereverItStands(string svg, string reason) =>
        await Assert.That(_Refusal(svg)).IsEqualTo(Invariant($"The icon test.icon {reason}."));

    [Test]
    public async Task AScriptInsideARefusedElementStillGetsItsReason() =>
        await Assert.That(_Refusal("<svg><foreignObject><script>alert(1)</script></foreignObject></svg>"))
            .IsEqualTo("The icon test.icon holds a script element; an icon may hold drawing elements only.");

    [Test]
    public async Task ALongValueIsClippedInTheSentence()
    {
        string link = "https://example.com/" + new string('a', 100);

        string refusal = _Refusal(Invariant($"<svg><use href=\"{link}\"/></svg>"));

        await Assert.That(refusal).IsEqualTo(Invariant($"The icon test.icon links an external reference {link[..64]}…."));
    }

    [Test]
    public async Task NullArgumentsAreRefused()
    {
        await Assert.That(static () => ApplicationIconCheck.TryClean(null!, "<svg/>", out _, out _))
            .Throws<ArgumentNullException>();
        await Assert.That(static () => ApplicationIconCheck.TryClean("test.icon", null!, out _, out _))
            .Throws<ArgumentNullException>();
    }

    #endregion

    #region Re-serialization

    [Test]
    public async Task AValueWithQuotesAndAnglesAndATitleWithMarkupAreEscaped()
    {
        IconDrawing drawing = _Drawing("<svg><title>a &lt;b&gt; &amp; \"c\" 'd'</title><path d='M1 1\"&lt;x&gt;&amp;' /></svg>");

        await Assert.That(drawing.Inner).IsEqualTo(
            "<title>a &lt;b&gt; &amp; &quot;c&quot; &#39;d&#39;</title><path d=\"M1 1&quot;&lt;x&gt;&amp;\"/>");
    }

    [Test]
    public async Task OnlyAllowListedElementsAndAttributesAreWrittenInTheirOrder()
    {
        IconDrawing drawing = _Drawing("""
            <?xml version="1.0" encoding="utf-8"?>
            <!-- an editor's comment -->
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 16" width="16" height="16">
              <g transform="translate(1 1)" opacity="0.5">
                <circle cx="4" cy="4" r="2" fill="currentColor" stroke="none"/>
                <ellipse cx="1" cy="2" rx="3" ry="4"/>
                <line x1="0" y1="0" x2="1" y2="1" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/>
                <polyline points="0,0 1,1"/><polygon points="0,0 1,1 1,0" fill-rule="evenodd" clip-rule="evenodd"/>
                <rect x="1" y="2" width="3" height="4" rx="1" ry="1" fill=" CurrentColor "/>
              </g>
            </svg>
            """);

        await Assert.That(drawing.ViewBox).IsEqualTo("0 0 16 16");
        await Assert.That(drawing.Inner).IsEqualTo("<g transform=\"translate(1 1)\" opacity=\"0.5\">"
            + "<circle cx=\"4\" cy=\"4\" r=\"2\" fill=\"currentColor\" stroke=\"none\"/>"
            + "<ellipse cx=\"1\" cy=\"2\" rx=\"3\" ry=\"4\"/>"
            + "<line x1=\"0\" y1=\"0\" x2=\"1\" y2=\"1\" stroke-width=\"1.5\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/>"
            + "<polyline points=\"0,0 1,1\"/><polygon points=\"0,0 1,1 1,0\" fill-rule=\"evenodd\" clip-rule=\"evenodd\"/>"
            + "<rect x=\"1\" y=\"2\" width=\"3\" height=\"4\" rx=\"1\" ry=\"1\" fill=\" CurrentColor \"/></g>");
    }

    [Test]
    public async Task TheRootsPresentationMovesOntoAGroupAndItsSizeIsDropped()
    {
        IconDrawing drawing = _Drawing("<svg width=\"48\" height=\"48\" fill=\"currentColor\" stroke=\"none\"><path d=\"M1 1\"/></svg>");

        await Assert.That(drawing.ViewBox).IsEqualTo(IconCatalog.DefaultViewBox);
        await Assert.That(drawing.Inner).IsEqualTo("<g fill=\"currentColor\" stroke=\"none\"><path d=\"M1 1\"/></g>");
    }

    [Test]
    [Arguments("<svg/>", "")]
    [Arguments("<svg viewBox=\"0 0 24 24\"></svg>", "")]
    [Arguments("<svg><path d=\"M1 1\"/></svg>", "<path d=\"M1 1\"/>")]
    [Arguments("<svg><path d=\"M1 1\"/><path d=\"M2 2\"/></svg>", "<path d=\"M1 1\"/><path d=\"M2 2\"/>")]
    [Arguments("<svg:svg xmlns:svg=\"http://www.w3.org/2000/svg\"><svg:path d=\"M1 1\"></svg:path></svg:svg>", "<path d=\"M1 1\"></path>")]
    [Arguments("<svg><g><g><path d=\"M1 1\"/></g></g></svg>", "<g><g><path d=\"M1 1\"/></g></g>")]
    [Arguments("<svg><title>  A flask  </title></svg>", "<title>  A flask  </title>")]
    public async Task NoneOneAndSeveralDrawingElementsAreWrittenAsGiven(string svg, string inner) =>
        await Assert.That(_Drawing(svg).Inner).IsEqualTo(inner);

    #endregion
}
