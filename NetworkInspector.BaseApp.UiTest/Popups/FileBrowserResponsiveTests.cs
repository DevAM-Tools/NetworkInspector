// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Popups;

/// <summary>Responsive and touch-emulation tests for the file and folder browser popup across smartphone and tablet
/// viewports, capped UI scale, English and German locales, touch target floors, accessibility, and touch
/// multi-select.</summary>
/// <remarks>Host effect: Contained (in-process sample with scripted <see cref="IFileProbe"/> and touch browser
/// context).</remarks>
[Category("Slow")]
public sealed class FileBrowserResponsiveTests : JourneyTest
{
    private static readonly DateTimeOffset _Stamp = new(2026, 3, 10, 9, 30, 0, TimeSpan.Zero);
    private static readonly string[] _Filters = ["*.json"];

    [Test, Property("Card", "TEST-POPUP-FILE-RESPONSIVE")]
    public async Task FileAndFolderBrowserIsFullyResponsiveAndTouchOperableAcrossPhonesTabletAndLocales()
    {
        ResponsiveProbe probe = new();
        await using UiSample sample = await UiSample.StartAsync(builder => builder.Core.FileProbe = probe);
        await sample.AcceptLicensesAsync();

        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, IsMobile = true });
        IPage touchPage = await touch.NewPageAsync();
        await touchPage.SetViewportSizeAsync(390, 844);
        await OpenInteractiveAsync(touchPage, new Uri(sample.Root, "settings").AbsoluteUri);

        bool coarse = await touchPage.EvaluateAsync<bool>("() => matchMedia('(pointer: coarse)').matches");
        await Assert.That(coarse).IsTrue().Because("touch emulation must report (pointer: coarse)");

        // 1. Check Open, Save, Folder (MultiSelect), and Windows Drives across viewports, scale, and languages.
        (int Width, int Height, int Scale, string Lang)[] matrix =
        [
            (320, 568, 100, "en"),
            (390, 844, 100, "en"),
            (390, 844, 200, "de"),
            (744, 1133, 100, "de"),
        ];

        foreach ((int width, int height, int scale, string lang) in matrix)
        {
            _ = await Shells.RunAsync(sample, "ui.language.set", JsonSerializer.Serialize(new { value = lang }));
            _ = await Shells.RunAsync(sample, "ui.scale.set", JsonSerializer.Serialize(new { value = scale }));
            await touchPage.SetViewportSizeAsync(width, height);
            if (width == 390 && scale == 200)
            {
                await Assertions.Expect(touchPage.Locator("html")).ToHaveCSSAsync("font-size", "19.2px");
            }

            // 1a. Open mode with MultiSelect: responsive layout + full accessibility checks.
            _ = await Shells.RunAsync(sample, "ui.popup.open", JsonSerializer.Serialize(new
            {
                type = BasePopups.FileBrowser.Id,
                page = "settings",
                parameters = new { mode = "open", startFolder = @"C:\work", filters = _Filters, multiSelect = true },
            }));
            ILocator browser = touchPage.Locator("[data-test=file-browser]");
            await Assertions.Expect(browser.Locator("[data-file='item-01.json']")).ToBeVisibleAsync();
            await _AssertViewportAndA11yAsync(
                touchPage, browser, width, height, Invariant($"open-multi {lang} {width}x{height}@{scale}"));
            await browser.Locator("[data-test=file-cancel]").TapAsync();
            await Assertions.Expect(browser).ToHaveCountAsync(0);

            // 1b. Save mode with filename input + long list: footer & filename stay visible inside viewport.
            _ = await Shells.RunAsync(sample, "ui.popup.open", JsonSerializer.Serialize(new
            {
                type = BasePopups.FileBrowser.Id,
                page = "settings",
                parameters = new
                {
                    mode = "save",
                    startFolder = @"C:\work",
                    filters = _Filters,
                    suggestedName = "capture.json",
                },
            }));
            await Assertions.Expect(browser.Locator("[data-file='item-01.json']")).ToBeVisibleAsync();

            await _AssertViewportAndA11yAsync(
                touchPage, browser, width, height, Invariant($"save {lang} {width}x{height}@{scale}"));

            // Save filename input and Cancel/Choose buttons must lie inside the visible viewport.
            await _AssertVisibleInViewportAsync(browser.Locator("[data-test=file-name]"), height, "save filename");
            await _AssertVisibleInViewportAsync(browser.Locator("[data-test=file-cancel]"), height, "save cancel");
            await _AssertVisibleInViewportAsync(browser.Locator("[data-test=file-choose]"), height, "save choose");

            // Entry list must scroll within the popup body.
            bool listScrolls = await browser.Locator("[data-test=file-list]")
                .EvaluateAsync<bool>("el => el.scrollHeight > el.clientHeight");
            await Assert.That(listScrolls).IsTrue().Because(Invariant($"list scrolls {width}x{height}@{scale}"));

            await browser.Locator("[data-test=file-cancel]").TapAsync();
            await Assertions.Expect(browser).ToHaveCountAsync(0);

            // 1b. Folder MultiSelect mode: touch checkboxes >= 40x40, zero nested-interactive, zero overflow.
            _ = await Shells.RunAsync(sample, "ui.popup.open", JsonSerializer.Serialize(new
            {
                type = BasePopups.FileBrowser.Id,
                page = "settings",
                parameters = new { mode = "folder", startFolder = @"C:\work", multiSelect = true },
            }));
            await Assertions.Expect(browser.Locator("[data-file='alpha']")).ToBeVisibleAsync();
            await _AssertViewportAndA11yAsync(
                touchPage, browser, width, height, Invariant($"folder-multi {lang} {width}x{height}@{scale}"));

            // Step up to drives view and check drives responsiveness.
            await browser.Locator("[data-test=file-up]").TapAsync();
            await Assertions.Expect(browser.Locator("[data-file='work']")).ToBeVisibleAsync();
            await browser.Locator("[data-test=file-up]").TapAsync();
            await Assertions.Expect(browser.Locator("[data-test=file-list]"))
                .ToHaveAttributeAsync("data-view", "drives");
            await _AssertViewportAndA11yAsync(
                touchPage, browser, width, height, Invariant($"drives {lang} {width}x{height}@{scale}"));

            await browser.Locator("[data-test=file-cancel]").TapAsync();
            await Assertions.Expect(browser).ToHaveCountAsync(0);
        }

        // 2. Touch interaction contract on 390x844 phone (English, 100%):
        //    - Tapping row checkboxes multi-selects two subfolders without Ctrl.
        //    - Tapping a subfolder row's name opens the subfolder directly on coarse pointer.
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"en\"}");
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":100}");
        await touchPage.SetViewportSizeAsync(390, 844);

        _ = await Shells.RunAsync(sample, "ui.popup.open", JsonSerializer.Serialize(new
        {
            type = BasePopups.FileBrowser.Id,
            page = "settings",
            parameters = new { mode = "folder", startFolder = @"C:\work", multiSelect = true },
        }));
        ILocator touchBrowser = touchPage.Locator("[data-test=file-browser]");
        await Assertions.Expect(touchBrowser.Locator("[data-file='alpha']")).ToBeVisibleAsync();

        await touchBrowser.Locator("[data-file='alpha'] [data-test=file-check]").TapAsync();
        await touchBrowser.Locator("[data-file='beta'] [data-test=file-check]").TapAsync();
        await Assertions.Expect(touchBrowser.Locator("[data-file='alpha']"))
            .ToHaveAttributeAsync("data-selected", "true");
        await Assertions.Expect(touchBrowser.Locator("[data-file='beta']"))
            .ToHaveAttributeAsync("data-selected", "true");

        // Tapping subfolder row's name opens it on pointer: coarse.
        await touchBrowser.Locator("[data-file='alpha'] button").TapAsync();
        await Assertions.Expect(touchBrowser.Locator("[data-file='inside.json']")).ToBeVisibleAsync();
        await touchBrowser.Locator("[data-test=file-cancel]").TapAsync();
        await Assertions.Expect(touchBrowser).ToHaveCountAsync(0);

        // 3. Touch Open MultiSelect: tap two file checkboxes without Ctrl.
        _ = await Shells.RunAsync(sample, "ui.popup.open", JsonSerializer.Serialize(new
        {
            type = BasePopups.FileBrowser.Id,
            page = "settings",
            parameters = new { mode = "open", startFolder = @"C:\work", multiSelect = true },
        }));
        await Assertions.Expect(touchBrowser.Locator("[data-file='item-01.json']")).ToBeVisibleAsync();
        await touchBrowser.Locator("[data-file='item-01.json'] [data-test=file-check]").TapAsync();
        await touchBrowser.Locator("[data-file='item-02.json'] [data-test=file-check]").TapAsync();
        await Assertions.Expect(touchBrowser.Locator("[data-file='item-01.json']"))
            .ToHaveAttributeAsync("data-selected", "true");
        await Assertions.Expect(touchBrowser.Locator("[data-file='item-02.json']"))
            .ToHaveAttributeAsync("data-selected", "true");
        await touchBrowser.Locator("[data-test=file-choose]").TapAsync();
        await Assertions.Expect(touchBrowser).ToHaveCountAsync(0);
    }

    private static async Task _AssertViewportAndA11yAsync(IPage page, ILocator browser, int width, int height,
        string label)
    {
        bool overflow = await page.EvaluateAsync<bool>(
            "() => document.documentElement.scrollWidth > window.innerWidth");
        await Assert.That(overflow).IsFalse().Because(label + ": horizontal overflow");

        IReadOnlyList<string> nested = await A11yScan.NestedInteractiveAsync(page);
        await Assert.That(nested).IsEmpty().Because(label + ": " + string.Join("; ", nested));

        IReadOnlyList<string> missingNames = await A11yScan.NamesAsync(page);
        await Assert.That(missingNames).IsEmpty().Because(label + ": " + string.Join("; ", missingNames));

        IReadOnlyList<string> iconOnly = await A11yScan.IconOnlyAsync(page);
        await Assert.That(iconOnly).IsEmpty().Because(label + ": " + string.Join("; ", iconOnly));

        IReadOnlyList<string> labelInName = await A11yScan.LabelInNameAsync(page);
        await Assert.That(labelInName).IsEmpty().Because(label + ": " + string.Join("; ", labelInName));

        IReadOnlyList<string> contrast = await A11yScan.ContrastAsync(page);
        await Assert.That(contrast).IsEmpty().Because(label + ": " + string.Join("; ", contrast));

        // Every visible interactive control & checkbox hit area inside the file browser must be >= 40x40 px.
        string[] smallTargets = await browser.EvaluateAsync<string[]>("""
            root => [...root.querySelectorAll('button, select, input:not([type=hidden]), [data-test=file-check]')]
              .filter(e => e.checkVisibility({ checkVisibilityCSS: true, checkOpacity: true }))
              .map(e => {
                const hit = e.matches('input[type=checkbox]') && e.closest('label') ? e.closest('label') : e;
                const r = hit.getBoundingClientRect();
                return [e.getAttribute('data-test') || e.getAttribute('aria-label') || e.tagName, r.width, r.height];
              })
              .filter(([, w, h]) => w < 39.5 || h < 39.5)
              .map(([n, w, h]) => `${n}: ${w.toFixed(1)}x${h.toFixed(1)}`)
            """);
        await Assert.That(smallTargets).IsEmpty().Because(label + ": " + string.Join("; ", smallTargets));
        _ = width;
        _ = height;
    }

    private static async Task _AssertVisibleInViewportAsync(ILocator locator, int viewportHeight, string name)
    {
        await Assertions.Expect(locator).ToBeVisibleAsync();
        LocatorBoundingBoxResult? box = await locator.BoundingBoxAsync();
        await Assert.That(box).IsNotNull().Because(name);
        await Assert.That(box!.Y).IsGreaterThanOrEqualTo(0).Because(name);
        await Assert.That(box.Y + box.Height).IsLessThanOrEqualTo(viewportHeight + 1).Because(name);
    }

    private sealed class ResponsiveProbe : IFileProbe
    {
        private readonly ProbeEntry[] _WorkEntries;

        public ResponsiveProbe()
        {
            List<ProbeEntry> items =
            [
                new ProbeEntry("alpha", true, null, _Stamp),
                new ProbeEntry("beta", true, null, _Stamp),
            ];
            for (int index = 1; index <= 20; index++)
            {
                items.Add(new ProbeEntry(Invariant($"item-{index:00}.json"), false, index * 1_024L, _Stamp));
            }

            _WorkEntries = [.. items];
        }

        public bool IsWindows => true;

        public IReadOnlyList<ProbeDrive> ListDrives() =>
        [
            new ProbeDrive(@"C:\", DriveType.Fixed, "System"),
            new ProbeDrive(@"E:\", DriveType.Removable, null),
        ];

        public DriveType DriveTypeOf(string driveRoot) => DriveType.Fixed;

        public PathFact Read(string path) => new(PathFactKind.Plain);

        public bool FileExists(string path) => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

        public bool FolderExists(string path) =>
            string.Equals(path, @"C:\", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, @"C:\work", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, @"C:\work\alpha", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, @"C:\work\beta", StringComparison.OrdinalIgnoreCase);

        public IEnumerable<ProbeEntry> List(string folder)
        {
            if (string.Equals(folder, @"C:\", StringComparison.OrdinalIgnoreCase))
            {
                return [new ProbeEntry("work", true, null, _Stamp)];
            }

            if (string.Equals(folder, @"C:\work\alpha", StringComparison.OrdinalIgnoreCase))
            {
                return [new ProbeEntry("inside.json", false, 128, _Stamp)];
            }

            return _WorkEntries;
        }

        public DateTime FolderWrittenUtc(string folder) => _Stamp.UtcDateTime;
    }
}
