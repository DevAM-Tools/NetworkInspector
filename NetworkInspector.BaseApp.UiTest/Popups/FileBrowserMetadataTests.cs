// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Popups;

/// <summary>UI boundary tests for compact IEC file sizes, local <c>yyyy-MM-dd HH:mm:ss</c> timestamps (and
/// <c>—</c> when absent), and localized English/German drive kinds at desktop and 320 px widths.</summary>
/// <remarks>Host effect: Contained (in-process sample with scripted <see cref="IFileProbe"/>).</remarks>
[Category("Slow")]
public sealed class FileBrowserMetadataTests : JourneyTest
{
    [Test, Property("Card", "TEST-POPUP-FILE-METADATA")]
    public async Task FileMetadataAndLocalizedDriveKindsRenderWithoutHorizontalScrollAtDesktopAndPhone()
    {
        DateTimeOffset sampleUtc = new(2026, 3, 15, 14, 5, 9, TimeSpan.Zero);
        string expectedLocalTime = DisplayFormat.Time(sampleUtc, TimeZoneInfo.Local);

        MetadataProbe probe = new(sampleUtc);
        await using UiSample sample = await UiSample.StartAsync(
            builder => builder.Core.FileProbe = probe,
            "--set", "access.networkPaths=true");
        await sample.AcceptLicensesAsync();

        foreach ((string lang, string fixedKind, string removableKind, string networkKind) in
            new[]
            {
                ("en", "Fixed", "Removable", "Network"),
                ("de", "Festplatte", "Wechseldatenträger", "Netzwerk"),
            })
        {
            _ = await Shells.RunAsync(sample, "ui.language.set", JsonSerializer.Serialize(new { value = lang }));

            foreach ((int width, int height) in new[] { (1920, 1080), (320, 568) })
            {
                await Page.SetViewportSizeAsync(width, height);
                await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);
                _ = await Shells.RunAsync(sample, "ui.popup.open", JsonSerializer.Serialize(new
                {
                    type = BasePopups.FileBrowser.Id,
                    page = "settings",
                    parameters = new { mode = "open", startFolder = @"C:\meta" },
                }));

                ILocator browser = Page.Locator("[data-test=file-browser]");
                await Assertions.Expect(browser.Locator("[data-file='zero.bin']")).ToBeVisibleAsync();

                await _ExpectRowAsync(browser, "sub", "—", expectedLocalTime);
                await _ExpectRowAsync(browser, "zero.bin", "0 B", expectedLocalTime);
                await _ExpectRowAsync(browser, "max-bytes.bin", "1023 B", expectedLocalTime);
                await _ExpectRowAsync(browser, "two-kib.bin", "2.0 KiB", expectedLocalTime);
                await _ExpectRowAsync(browser, "promote.bin", "1.0 MiB", expectedLocalTime);
                await _ExpectRowAsync(browser, "one-half-mib.bin", "1.5 MiB", expectedLocalTime);
                await _ExpectRowAsync(browser, "no-time.bin", "42 B", "—");

                bool folderOverflow = await Page.EvaluateAsync<bool>(
                    "() => document.documentElement.scrollWidth > window.innerWidth");
                await Assert.That(folderOverflow).IsFalse().Because(Invariant($"folder {lang} {width}x{height}"));

                // Navigate up to C:\ then to drives view and check localized kinds + labels + zero horizontal scroll.
                await browser.Locator("[data-test=file-up]").ClickAsync();
                await Assertions.Expect(browser.Locator("[data-file='meta']")).ToBeVisibleAsync();
                await browser.Locator("[data-test=file-up]").ClickAsync();
                await Assertions.Expect(browser.Locator("[data-test=file-list]")).ToHaveAttributeAsync("data-view", "drives");

                await _ExpectDriveAsync(browser, @"C:\", fixedKind, "System");
                await _ExpectDriveAsync(browser, @"E:\", removableKind, "—");
                await _ExpectDriveAsync(browser, @"Z:\", networkKind, "—");

                bool drivesOverflow = await Page.EvaluateAsync<bool>(
                    "() => document.documentElement.scrollWidth > window.innerWidth");
                await Assert.That(drivesOverflow).IsFalse().Because(Invariant($"drives {lang} {width}x{height}"));

                await browser.Locator("[data-test=file-cancel]").ClickAsync();
                await Assertions.Expect(browser).ToHaveCountAsync(0);
            }
        }
    }

    private static async Task _ExpectRowAsync(ILocator browser, string name, string expectedSize, string expectedTime)
    {
        ILocator row = browser.Locator(Invariant($"[data-file='{name}']"));
        await Assertions.Expect(row.Locator("[data-test=file-size]")).ToHaveTextAsync(expectedSize);
        await Assertions.Expect(row.Locator("[data-test=file-modified]")).ToHaveTextAsync(expectedTime);
    }

    private static async Task _ExpectDriveAsync(ILocator browser, string path, string expectedKind,
        string expectedLabel)
    {
        string escaped = path.Replace("\\", "\\\\", StringComparison.Ordinal);
        ILocator row = browser.Locator(Invariant($"[data-drive='{escaped}']"));
        await Assertions.Expect(row.Locator("[data-test=drive-kind]")).ToHaveTextAsync(expectedKind);
        await Assertions.Expect(row.Locator("[data-test=drive-label]")).ToHaveTextAsync(expectedLabel);
    }

    private sealed class MetadataProbe(DateTimeOffset sampleUtc) : IFileProbe
    {
        public bool IsWindows => true;

        public IReadOnlyList<ProbeDrive> ListDrives() =>
        [
            new ProbeDrive(@"C:\", DriveType.Fixed, "System"),
            new ProbeDrive(@"E:\", DriveType.Removable, null),
            new ProbeDrive(@"Z:\", DriveType.Network, null),
        ];

        public DriveType DriveTypeOf(string driveRoot) =>
            string.Equals(driveRoot, @"Z:\", StringComparison.OrdinalIgnoreCase)
                ? DriveType.Network
                : DriveType.Fixed;

        public PathFact Read(string path) => new(PathFactKind.Plain);

        public bool FileExists(string path) => false;

        public bool FolderExists(string path) =>
            string.Equals(path, @"C:\", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, @"C:\meta", StringComparison.OrdinalIgnoreCase);

        public IEnumerable<ProbeEntry> List(string folder)
        {
            if (string.Equals(folder, @"C:\", StringComparison.OrdinalIgnoreCase))
            {
                return [new ProbeEntry("meta", true, null, sampleUtc)];
            }

            return
            [
                new ProbeEntry("sub", true, null, sampleUtc),
                new ProbeEntry("zero.bin", false, 0, sampleUtc),
                new ProbeEntry("max-bytes.bin", false, 1_023, sampleUtc),
                new ProbeEntry("two-kib.bin", false, 2_048, sampleUtc),
                new ProbeEntry("promote.bin", false, 1_048_525, sampleUtc),
                new ProbeEntry("one-half-mib.bin", false, 1_572_864, sampleUtc),
                new ProbeEntry("no-time.bin", false, 42, null),
            ];
        }

        public DateTime FolderWrittenUtc(string folder) => sampleUtc.UtcDateTime;
    }
}
