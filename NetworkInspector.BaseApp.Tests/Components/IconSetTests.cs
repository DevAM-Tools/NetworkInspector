// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The bundled icon set: every drawing passes the check of an application icon, every name is unique and
/// valid, the set is
/// complete, and every icon the base used before the complete set keeps its drawing.</summary>
/// <remarks>Host effect: Contained (in-process; reads the embedded resource of the assembly).
/// Sync: docs/decisions/bundled-assets.md § Fonts and icons (the count and the SHA-256 of the generated file).
/// </remarks>
public sealed class IconSetTests
{
    #region Expected values

    /// <summary>The number of drawings of lucide-static 1.73.0 (<c>package/icons/*.svg</c>).</summary>
    private const int _SetCount = 2359;

    /// <summary>The SHA-256 of the embedded file <c>Components/Shared/Icons/lucide-1.73.0.json</c> with LF line ends,
    /// as recorded.</summary>
    private const string _ResourceSha256 = "8f400c16c6bbe4cad112342f8e7a0d45176fbcabf299423e52f85f8bb4a28db2";

    /// <summary>The drawings the base bundled before the complete set, name → inner SVG text, exactly as they
    /// were.</summary>
    private static readonly Dictionary<string, string> _Before = new(StringComparer.Ordinal)
    {
        ["menu"] = "<path d=\"M4 5h16\" /><path d=\"M4 12h16\" /><path d=\"M4 19h16\" />",
        ["x"] = "<path d=\"M18 6 6 18\" /><path d=\"m6 6 12 12\" />",
        ["house"] = "<path d=\"M15 21v-8a1 1 0 0 0-1-1h-4a1 1 0 0 0-1 1v8\" />"
            + "<path d=\"M3 10a2 2 0 0 1 .709-1.528l7-6a2 2 0 0 1 2.582 0l7 6A2 2 0 0 1 21 10v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z\" />",
        ["info"] = "<circle cx=\"12\" cy=\"12\" r=\"10\" /><path d=\"M12 16v-4\" /><path d=\"M12 8h.01\" />",
        ["scroll-text"] = "<path d=\"M15 12h-5\" /><path d=\"M15 8h-5\" /><path d=\"M19 17V5a2 2 0 0 0-2-2H4\" />"
            + "<path d=\"M8 21h12a2 2 0 0 0 2-2v-1a1 1 0 0 0-1-1H11a1 1 0 0 0-1 1v1a2 2 0 1 1-4 0V5a2 2 0 1 0-4 0v2a1 1 0 0 0 1 1h3\" />",
        ["message-square"] =
            "<path d=\"M22 17a2 2 0 0 1-2 2H6.828a2 2 0 0 0-1.414.586l-2.202 2.202A.71.71 0 0 1 2 21.286V5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2z\" />",
        ["list-checks"] = "<path d=\"M13 5h8\" /><path d=\"M13 12h8\" /><path d=\"M13 19h8\" /><path d=\"m3 17 2 2 4-4\" /><path d=\"m3 7 2 2 4-4\" />",
        ["terminal"] = "<path d=\"M12 19h8\" /><path d=\"m4 17 6-6-6-6\" />",
        ["puzzle"] = "<path d=\"M15.39 4.39a1 1 0 0 0 1.68-.474 2.5 2.5 0 1 1 3.014 3.015 1 1 0 0 0-.474 1.68l1.683 "
            + "1.682a2.414 2.414 0 0 1 0 3.414L19.61 15.39a1 1 0 0 1-1.68-.474 2.5 2.5 0 1 0-3.014 3.015 1 1 0 0 1 "
            + ".474 1.68l-1.683 1.682a2.414 2.414 0 0 1-3.414 0L8.61 19.61a1 1 0 0 0-1.68.474 2.5 2.5 0 1 "
            + "1-3.014-3.015 1 1 0 0 0 .474-1.68l-1.683-1.682a2.414 2.414 0 0 1 0-3.414L4.39 8.61a1 1 0 0 1 "
            + "1.68.474 2.5 2.5 0 1 0 3.014-3.015 1 1 0 0 1-.474-1.68l1.683-1.682a2.414 2.414 0 0 1 3.414 0z\" />",
        ["settings"] = "<path d=\"M9.671 4.136a2.34 2.34 0 0 1 4.659 0 2.34 2.34 0 0 0 3.319 1.915 2.34 2.34 0 0 1 2.33 "
            + "4.033 2.34 2.34 0 0 0 0 3.831 2.34 2.34 0 0 1-2.33 4.033 2.34 2.34 0 0 0-3.319 1.915 2.34 2.34 0 0 "
            + "1-4.659 0 2.34 2.34 0 0 0-3.32-1.915 2.34 2.34 0 0 1-2.33-4.033 2.34 2.34 0 0 0 0-3.831A2.34 2.34 0 "
            + "0 1 6.35 6.051a2.34 2.34 0 0 0 3.319-1.915\" />"
            + "<circle cx=\"12\" cy=\"12\" r=\"3\" />",
        ["sun"] = "<circle cx=\"12\" cy=\"12\" r=\"4\" /><path d=\"M12 2v2\" /><path d=\"M12 20v2\" /><path d=\"m4.93 4.93 1.41 1.41\" />"
            + "<path d=\"m17.66 17.66 1.41 1.41\" /><path d=\"M2 12h2\" /><path d=\"M20 12h2\" /><path d=\"m6.34 17.66-1.41 1.41\" />"
            + "<path d=\"m19.07 4.93-1.41 1.41\" />",
        ["moon"] = "<path d=\"M20.985 12.486a9 9 0 1 1-9.473-9.472c.405-.022.617.46.402.803a6 6 0 0 0 8.268 8.268c.344-.215.825-.004.803.401\" />",
        ["user"] = "<path d=\"M19 21v-2a4 4 0 0 0-4-4H9a4 4 0 0 0-4 4v2\" /><circle cx=\"12\" cy=\"7\" r=\"4\" />",
        ["chevron-right"] = "<path d=\"m9 18 6-6-6-6\" />",
        ["chevron-down"] = "<path d=\"m6 9 6 6 6-6\" />",
        ["panel-left-close"] = "<rect width=\"18\" height=\"18\" x=\"3\" y=\"3\" rx=\"2\" /><path d=\"M9 3v18\" /><path d=\"m16 15-3-3 3-3\" />",
        ["panel-left-open"] = "<rect width=\"18\" height=\"18\" x=\"3\" y=\"3\" rx=\"2\" /><path d=\"M9 3v18\" /><path d=\"m14 9 3 3-3 3\" />",
        ["check"] = "<path d=\"M20 6 9 17l-5-5\" />",
        ["copy"] = "<rect width=\"14\" height=\"14\" x=\"8\" y=\"8\" rx=\"2\" ry=\"2\" />"
            + "<path d=\"M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2\" />",
        ["trash-2"] = "<path d=\"M10 11v6\" /><path d=\"M14 11v6\" /><path d=\"M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6\" /><path d=\"M3 6h18\" />"
            + "<path d=\"M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2\" />",
        ["square"] = "<rect width=\"18\" height=\"18\" x=\"3\" y=\"3\" rx=\"2\" />",
        ["rotate-ccw"] = "<path d=\"M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8\" /><path d=\"M3 3v5h5\" />",
        ["folder"] = "<path d=\"M20 20a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.69-.9L9.6 3.9A2 2 0 0 0 7.93 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2Z\" />",
        ["folder-up"] = "<path d=\"M20 20a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.69-.9L9.6 3.9A2 2 0 0 0 7.93 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2Z\" />"
            + "<path d=\"M12 10v6\" /><path d=\"m9 13 3-3 3 3\" />",
        ["file"] = "<path d=\"M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z\" />"
            + "<path d=\"M14 2v5a1 1 0 0 0 1 1h5\" />",
        ["search"] = "<path d=\"m21 21-4.34-4.34\" /><circle cx=\"11\" cy=\"11\" r=\"8\" />",
        ["plus"] = "<path d=\"M5 12h14\" /><path d=\"M12 5v14\" />",
        ["minus"] = "<path d=\"M5 12h14\" />",
        ["arrow-up"] = "<path d=\"m5 12 7-7 7 7\" /><path d=\"M12 19V5\" />",
        ["arrow-down"] = "<path d=\"M12 5v14\" /><path d=\"m19 12-7 7-7-7\" />",
        ["eye"] = "<path d=\"M2.062 12.348a1 1 0 0 1 0-.696 10.75 10.75 0 0 1 19.876 0 1 1 0 0 1 0 .696 10.75 10.75 0 0 1-19.876 0\" />"
            + "<circle cx=\"12\" cy=\"12\" r=\"3\" />",
        ["eye-off"] = "<path d=\"M10.733 5.076a10.744 10.744 0 0 1 11.205 6.575 1 1 0 0 1 0 .696 10.747 10.747 0 0 1-1.444 2.49\" />"
            + "<path d=\"M14.084 14.158a3 3 0 0 1-4.242-4.242\" />"
            + "<path d=\"M17.479 17.499a10.75 10.75 0 0 1-15.417-5.151 1 1 0 0 1 0-.696 10.75 10.75 0 0 1 4.446-5.143\" />"
            + "<path d=\"m2 2 20 20\" />",
        ["refresh-cw"] = "<path d=\"M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8\" /><path d=\"M21 3v5h-5\" />"
            + "<path d=\"M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16\" /><path d=\"M8 16H3v5\" />",
        ["triangle-alert"] = "<path d=\"m21.73 18-8-14a2 2 0 0 0-3.48 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.73-3\" /><path d=\"M12 9v4\" />"
            + "<path d=\"M12 17h.01\" />",
        ["circle-x"] = "<circle cx=\"12\" cy=\"12\" r=\"10\" /><path d=\"m15 9-6 6\" /><path d=\"m9 9 6 6\" />",
        ["circle-alert"] = "<circle cx=\"12\" cy=\"12\" r=\"10\" /><line x1=\"12\" x2=\"12\" y1=\"8\" y2=\"12\" />"
            + "<line x1=\"12\" x2=\"12.01\" y1=\"16\" y2=\"16\" />",
        ["ellipsis-vertical"] = "<circle cx=\"12\" cy=\"12\" r=\"1\" /><circle cx=\"12\" cy=\"5\" r=\"1\" /><circle cx=\"12\" cy=\"19\" r=\"1\" />",
        ["hash"] = "<line x1=\"4\" x2=\"20\" y1=\"9\" y2=\"9\" /><line x1=\"4\" x2=\"20\" y1=\"15\" y2=\"15\" />"
            + "<line x1=\"10\" x2=\"8\" y1=\"3\" y2=\"21\" /><line x1=\"16\" x2=\"14\" y1=\"3\" y2=\"21\" />",
        ["clipboard-paste"] = "<path d=\"M11 14h10\" /><path d=\"M16 4h2a2 2 0 0 1 2 2v1.344\" /><path d=\"m17 18 4-4-4-4\" />"
            + "<path d=\"M8 4H6a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h12a2 2 0 0 0 1.793-1.113\" /><rect x=\"8\" y=\"2\" width=\"8\" height=\"4\" rx=\"1\" />",
        ["list"] = "<path d=\"M3 5h.01\" /><path d=\"M3 12h.01\" /><path d=\"M3 19h.01\" /><path d=\"M8 5h13\" /><path d=\"M8 12h13\" />"
            + "<path d=\"M8 19h13\" />",
        ["layout-dashboard"] = "<rect width=\"7\" height=\"9\" x=\"3\" y=\"3\" rx=\"1\" /><rect width=\"7\" height=\"5\" x=\"14\" y=\"3\" rx=\"1\" />"
            + "<rect width=\"7\" height=\"9\" x=\"14\" y=\"12\" rx=\"1\" /><rect width=\"7\" height=\"5\" x=\"3\" y=\"16\" rx=\"1\" />",
        ["grip-vertical"] = "<circle cx=\"9\" cy=\"12\" r=\"1\" /><circle cx=\"9\" cy=\"5\" r=\"1\" /><circle cx=\"9\" cy=\"19\" r=\"1\" />"
            + "<circle cx=\"15\" cy=\"12\" r=\"1\" /><circle cx=\"15\" cy=\"5\" r=\"1\" /><circle cx=\"15\" cy=\"19\" r=\"1\" />",
        ["chevron-left"] = "<path d=\"m15 18-6-6 6-6\" />",
        ["external-link"] = "<path d=\"M15 3h6v6\" /><path d=\"M10 14 21 3\" /><path d=\"M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6\" />",
        ["columns-3"] = "<rect width=\"18\" height=\"18\" x=\"3\" y=\"3\" rx=\"2\" /><path d=\"M9 3v18\" /><path d=\"M15 3v18\" />",
        ["arrow-right-left"] = "<path d=\"m16 3 4 4-4 4\" /><path d=\"M20 7H4\" /><path d=\"m8 21-4-4 4-4\" /><path d=\"M4 17h16\" />",
        ["pencil"] = "<path d=\"M21.174 6.812a1 1 0 0 0-3.986-3.987L3.842 16.174a2 2 0 0 0-.5.83l-1.321 4.352a.5.5 0 0 0 .623.622l4.353-1.32"
            + "a2 2 0 0 0 .83-.497z\" /><path d=\"m15 5 4 4\" />",
        ["power"] = "<path d=\"M12 2v10\" /><path d=\"M18.4 6.6a9 9 0 1 1-12.77.04\" />",
    };

    #endregion

    #region Safety

    [Test, Property("Card", "TEST-UI-ICONS-CATALOG-SAFE")]
    public async Task EveryBundledDrawingPassesTheApplicationIconCheck()
    {
        List<string> refused = [];

        foreach (string name in Icons.Names)
        {
            _ = Icons.TryGetDrawing(name, out string? inner);
            string svg = Invariant($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\">{inner}</svg>");
            if (!ApplicationIconCheck.TryClean(name, svg, out _, out string? problem))
            {
                refused.Add(problem);
            }
        }

        await Assert.That(Icons.Names.Length).IsEqualTo(_SetCount);
        await Assert.That(refused).IsEmpty();
    }

    [Test, Property("Card", "TEST-UI-ICONS-CATALOG-SAFE")]
    public async Task EveryNameIsUniqueValidAndInTheCatalog()
    {
        string[] names = [.. Icons.Names];

        await Assert.That(names.Length).IsEqualTo(_SetCount);
        await Assert.That(names.Distinct(StringComparer.Ordinal).Count()).IsEqualTo(names.Length);
        await Assert.That(names.Where(static name => !IconCatalog.IsValidName(name))).IsEmpty();
        await Assert.That(names.Where(static name => !IconCatalog.Bundled.Contains(name))).IsEmpty();
    }

    [Test, Property("Card", "TEST-UI-ICONS-CATALOG-SAFE")]
    public async Task EveryIconTheBaseUsedBeforeKeepsItsNameAndDrawing()
    {
        foreach (KeyValuePair<string, string> before in _Before)
        {
            bool found = Icons.TryGetDrawing(before.Key, out string? drawing);

            await Assert.That(found).IsTrue().Because(before.Key);
            await Assert.That(drawing).IsEqualTo(before.Value).Because(before.Key);
        }

        await Assert.That(_Before.Count).IsEqualTo(48);
        await Assert.That(Icons.Names.Length).IsEqualTo(_SetCount);
    }

    #endregion

    #region Resource and lookup

    [Test]
    public async Task TheEmbeddedFileMatchesItsRecordedSha256()
    {
        using Stream stream = typeof(Icons).Assembly.GetManifestResourceStream("NetworkInspector.BaseApp.Icons.lucide-1.73.0.json")!;
        using StreamReader reader = new(stream, Encoding.UTF8);

        // A checkout with CRLF line ends embeds CRLF; the record is of the LF file.
        string text = (await reader.ReadToEndAsync()).Replace("\r\n", "\n", StringComparison.Ordinal);
        string actual = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(
            text)));

        await Assert.That(actual).IsEqualTo(_ResourceSha256);
    }

    [Test]
    public async Task TheNamesAreInOrdinalOrderAndTheTwoChevronConstantsAreOneName()
    {
        string[] sorted = [.. Icons.Names.Order(StringComparer.Ordinal)];

        await Assert.That(Icons.Names.SequenceEqual(sorted)).IsTrue();
        await Assert.That(Icons.Names[0]).IsEqualTo("a-arrow-down");
        await Assert.That(Icons.Names.Count(static name => name == Icons.MoveRight)).IsEqualTo(1);
        await Assert.That(Icons.MoveRight).IsEqualTo(Icons.Expand);
    }

    [Test]
    public async Task ALookupRefusesNullAndAnswersFalseForANameOutsideTheSet()
    {
        bool found = Icons.TryGetDrawing("sample.flask", out string? drawing);

        await Assert.That(found).IsFalse();
        await Assert.That(drawing).IsNull();
        await Assert.That(static () => Icons.TryGetDrawing(null!, out _)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ALookupAllocatesNothing()
    {
        // Warm up: the first lookup reads the set.
        _ = Icons.TryGetDrawing(Icons.Home, out _);
        long smallest = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < 1000; index++)
            {
                _ = Icons.TryGetDrawing(Icons.Home, out _);
                _ = Icons.Names.Length;
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await Assert.That(smallest).IsEqualTo(0L);
    }

    [Test]
    public async Task ConcurrentLookupsAnswerTheSameDrawing()
    {
        string[] drawings = new string[16];

        await Task.WhenAll(Enumerable.Range(0, drawings.Length).Select(index => Task.Run(() =>
        {
            _ = Icons.TryGetDrawing("plug", out string? drawing);
            drawings[index] = drawing!;
        })));

        await Assert.That(drawings.All(drawing => ReferenceEquals(drawing, drawings[0]))).IsTrue();
        await Assert.That(drawings[0]).StartsWith("<path d=\"M12 22v-5\" />");
    }

    #endregion
}
