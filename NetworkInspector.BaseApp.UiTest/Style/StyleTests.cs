// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Style;

/// <summary>The served sheets hold no literal outside the token blocks, and the page follows the theme.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class StyleSharedTests : JourneyTest
{
    /// <summary>The CSS named colors (closed list of 148 names).</summary>
    private static readonly string[] _NamedColors =
    [
        "aliceblue", "antiquewhite", "aqua", "aquamarine", "azure", "beige", "bisque", "black", "blanchedalmond", "blue", "blueviolet",
        "brown", "burlywood", "cadetblue", "chartreuse", "chocolate", "coral", "cornflowerblue", "cornsilk", "crimson", "cyan", "darkblue",
        "darkcyan", "darkgoldenrod", "darkgray", "darkgreen", "darkgrey", "darkkhaki", "darkmagenta", "darkolivegreen", "darkorange",
        "darkorchid", "darkred", "darksalmon", "darkseagreen", "darkslateblue", "darkslategray", "darkslategrey", "darkturquoise",
        "darkviolet", "deeppink", "deepskyblue", "dimgray", "dimgrey", "dodgerblue", "firebrick", "floralwhite", "forestgreen", "fuchsia",
        "gainsboro", "ghostwhite", "gold", "goldenrod", "gray", "green", "greenyellow", "grey", "honeydew", "hotpink", "indianred", "indigo",
        "ivory", "khaki", "lavender", "lavenderblush", "lawngreen", "lemonchiffon", "lightblue", "lightcoral", "lightcyan",
        "lightgoldenrodyellow", "lightgray", "lightgreen", "lightgrey", "lightpink", "lightsalmon", "lightseagreen", "lightskyblue",
        "lightslategray", "lightslategrey", "lightsteelblue", "lightyellow", "lime", "limegreen", "linen", "magenta", "maroon",
        "mediumaquamarine", "mediumblue", "mediumorchid", "mediumpurple", "mediumseagreen", "mediumslateblue", "mediumspringgreen",
        "mediumturquoise", "mediumvioletred", "midnightblue", "mintcream", "mistyrose", "moccasin", "navajowhite", "navy", "oldlace",
        "olive", "olivedrab", "orange", "orangered", "orchid", "palegoldenrod", "palegreen", "paleturquoise", "palevioletred", "papayawhip",
        "peachpuff", "peru", "pink", "plum", "powderblue", "purple", "rebeccapurple", "red", "rosybrown", "royalblue", "saddlebrown",
        "salmon", "sandybrown", "seagreen", "seashell", "sienna", "silver", "skyblue", "slateblue", "slategray", "slategrey", "snow",
        "springgreen", "steelblue", "tan", "teal", "thistle", "tomato", "turquoise", "violet", "wheat", "white", "whitesmoke", "yellow",
        "yellowgreen",
    ];

    /// <summary>The literals of a sheet outside comments, token blocks, font faces, media conditions, and
    /// var(...).</summary>
    /// <param name="css">The sheet.</param>
    /// <returns>The literals found.</returns>
    internal static IReadOnlyList<string> Literals(string css)
    {
        string text = Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        text = Regex.Replace(text, @":root(\[data-theme=""light""\])?\s*\{[^}]*\}", string.Empty);
        text = Regex.Replace(text, @"@font-face\s*\{[^}]*\}", string.Empty);
        text = Regex.Replace(text, @"@(media|container)[^{]*\{", "{");
        text = Regex.Replace(text, @"var\([^)]*\)", string.Empty);
        List<string> found = [.. Regex.Matches(text, @"#[0-9a-fA-F]{3,8}\b|rgba?\(|hsla?\(|\b\d*\.?\d+(px|rem|em|ch|vh|vw|dvh|ms|s)\b")
            .Select(static match => match.Value)];
        found.AddRange(_NamedColors.Where(name => Regex.IsMatch(text, Invariant($@"(?<![-\w]){name}(?![-\w])"), RegexOptions.IgnoreCase)));
        return found;
    }

    [Test, Property("Card", "TEST-UI-STYLE-SHARED")]
    public async Task SheetsHoldNoLiteralsAndPageFollowsTheme()
    {
        await using UiSample sample = await UiSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        string tokens = await (await Page.APIRequest.GetAsync(new Uri(sample.Root, "_base/tokens.css").AbsoluteUri)).TextAsync();
        string baseCss = await (await Page.APIRequest.GetAsync(new Uri(sample.Root, "_base/base.css").AbsoluteUri)).TextAsync();
        ILocator panel = Page.Locator("[data-test=counter-panel]");
        string dark = await panel.EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor");
        using (JsonDocument light = await sample.PostCommandAsync("ui.theme.set", "{\"value\":\"light\"}"))
        {
            UiSample.ThrowUnlessOk(light);
        }

        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        string lightBackground = await panel.EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor");

        await Assert.That(Literals(tokens)).IsEmpty();
        await Assert.That(Literals(baseCss)).IsEmpty();
        await Assert.That(lightBackground).IsNotEqualTo(dark);
    }
}

/// <summary>An application's override and extra sheet win; a replaced base sheet is never requested.</summary>
[Category("Slow")] // Slow by design: a browser, the sample in process, and the replaced-style application as a process.
[ParallelLimiter<ProcessTestLimit>] // Starts a second application as a process.
public sealed class StyleOptionalTests : JourneyTest
{
    [Test, Property("Card", "TEST-UI-STYLE-OPTIONAL")]
    public async Task OverrideWinsAndReplacementWorks()
    {
        await using (UiSample sample = await UiSample.StartAsync())
        {
            await sample.AcceptLicensesAsync();
            await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
            string darkAccent = await Page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).getPropertyValue('--accent').trim()");
            string addBackground = await Page.Locator("[data-counter-add]").EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor");
            using (JsonDocument light = await sample.PostCommandAsync("ui.theme.set", "{\"value\":\"light\"}"))
            {
                UiSample.ThrowUnlessOk(light);
            }

            await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
            string lightAccent = await Page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).getPropertyValue('--accent').trim()");

            await Assert.That(darkAccent).IsEqualTo("#2e7d32");
            await Assert.That(lightAccent).IsEqualTo("#1b5e20");
            await Assert.That(addBackground).IsEqualTo("rgb(199, 46, 59)");
        }

        // The replaced base sheet: never requested; the application's sheet is loaded.
        await using RunningSample replaced = await RunningSample.StartAppAsync("ReplacedStyleApplicationPath", []);
        List<string> requested = [];
        Page.Request += (_, request) => requested.Add(new Uri(request.Url).AbsolutePath);
        _ = await Page.GotoAsync(replaced.Root.AbsoluteUri);
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Without the base sheet the shell still works: the app menu opens, and Welcome leads to About through the
        // rail. Without the
        // sheet both app-menu buttons show (no band hides one), so the route names the rail's.
        await replaced.AcceptLicensesAsync();
        await OpenInteractiveAsync(Page, replaced.Root.AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "welcome");
        await Page.Locator(".ni-rail [data-test=app-menu]").ClickAsync();
        await Assertions.Expect(Page.Locator(".ni-rail [data-menu='profiles']")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Shells.Entry(Page, "about").ClickAsync();
        await Shells.ExpectShownAsync(Page, "about");

        await Assert.That(requested).DoesNotContain("/_base/base.css");
        await Assert.That(requested).Contains("/replaced.css");
        await Assert.That(requested).Contains("/_base/tokens.css");
    }
}

/// <summary>The bundled font and icons work offline; icon-only controls have names and tooltips.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class FontsIconsTests : JourneyTest
{
    [Test, Property("Card", "TEST-UI-FONTS-ICONS")]
    public async Task OfflineFontIconsNamesAndTooltips()
    {
        await using UiSample sample = await UiSample.StartAsync();
        await sample.AcceptLicensesAsync();
        List<string> foreign = [];
        await Context.RouteAsync("**/*", async route =>
        {
            string host = new Uri(route.Request.Url).Host;
            if (host is "127.0.0.1" or "localhost")
            {
                await route.ContinueAsync();
                return;
            }

            foreign.Add(route.Request.Url);
            await route.AbortAsync();
        });
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        _ = await Page.EvaluateAsync("() => document.fonts.ready");
        bool fontLoaded = await Page.EvaluateAsync<bool>("() => document.fonts.check('1rem \"JetBrains Mono\"')");

        // The platform font of the counter heading is the bundled face (CDP: DOM before CSS, Chromium refuses the
        // reverse).
        ICDPSession cdp = await Context.NewCDPSessionAsync(Page);
        _ = await cdp.SendAsync("DOM.enable");
        _ = await cdp.SendAsync("CSS.enable");
        JsonElement? document = await cdp.SendAsync("DOM.getDocument");
        JsonElement? heading = await cdp.SendAsync("DOM.querySelector", new Dictionary<string, object>
        {
            ["nodeId"] = document!.Value.GetProperty("root").GetProperty("nodeId").GetInt32(),
            ["selector"] = ".counter-title",
        });
        JsonElement? fonts = await cdp.SendAsync("CSS.getPlatformFontsForNode", new Dictionary<string, object>
        {
            ["nodeId"] = heading!.Value.GetProperty("nodeId").GetInt32(),
        });
        bool custom = fonts!.Value.GetProperty("fonts").EnumerateArray()
            .Any(static font => font.GetProperty("familyName").GetString() == "JetBrains Mono" && font.GetProperty("isCustomFont").GetBoolean());
        bool allHidden = await Page.EvaluateAsync<bool>("() => [...document.querySelectorAll('svg')].every(s => s.getAttribute('aria-hidden') === 'true')");
        IReadOnlyList<string> iconOnly = await A11yScan.IconOnlyAsync(Page);
        IReadOnlyList<string> names = await A11yScan.NamesAsync(Page);

        // Hover and focus show the tip with the label.
        ILocator button = Page.Locator("button.ni-icon-button").First;
        string label = (await button.GetAttributeAsync("aria-label"))!;
        await button.HoverAsync();
        await Assertions.Expect(Page.Locator("#ni-tip")).ToBeVisibleAsync();
        string hoverTip = await Page.Locator("#ni-tip").InnerTextAsync();
        await Page.Mouse.MoveAsync(0, 0);
        await button.FocusAsync();
        await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync(label);

        await Assert.That(foreign).IsEmpty();
        await Assert.That(fontLoaded).IsTrue();
        await Assert.That(custom).IsTrue();
        await Assert.That(allHidden).IsTrue();
        await Assert.That(iconOnly).IsEmpty();
        await Assert.That(names).IsEmpty();
        await Assert.That(hoverTip).IsEqualTo(label);
    }
}
