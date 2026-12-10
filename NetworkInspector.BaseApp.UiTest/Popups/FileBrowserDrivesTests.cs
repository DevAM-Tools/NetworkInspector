// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Popups;

/// <summary>UI tests for Windows drives view, header drive switcher, UNC step-up, unready drive errors, startup drive
/// load fallback, Linux/macOS omission, and mid-wait loading/cancellation state in <c>FileBrowser</c>.</summary>
/// <remarks>Host effect: Contained (in-process sample with scripted fake <see cref="IFileProbe"/>; zero real OS share
/// probing).</remarks>
[Category("Slow")]
public sealed class FileBrowserDrivesTests : JourneyTest
{
    private static readonly string[] _JsonFilter = ["*.json"];
    private static readonly DateTimeOffset _Stamp = new(2026, 2, 1, 10, 0, 0, TimeSpan.Zero);

    [Test, Property("Card", "TEST-POPUP-FILE-DRIVES")]
    public async Task WindowsDrivesViewSwitcherUncStepUpErrorsAndUnixOmission()
    {
        ScriptedUiProbe windowsProbe = new(isWindows: true,
        [
            new ProbeDrive(@"C:\", DriveType.Fixed, "System"),
            new ProbeDrive(@"D:\", DriveType.Fixed, "Data"),
            new ProbeDrive(@"E:\", DriveType.Removable, null),
            new ProbeDrive(@"Z:\", DriveType.Network, null),
        ]);
        windowsProbe.AddFolder(@"C:\", new ProbeEntry("alpha", true, null, _Stamp));
        windowsProbe.AddFolder(@"D:\", new ProbeEntry("report.json", false, 512, _Stamp));
        windowsProbe.AddFolder(@"\\server\share", new ProbeEntry("shared.json", false, 16, _Stamp));
        windowsProbe.AddUnreadyFolder(@"E:\");

        // 1. Windows mode with network paths enabled: step up from C:\ and \\server\share, switch drives,
        // handle unready drive.
        await using (UiSample sample = await UiSample.StartAsync(
            builder => builder.Core.FileProbe = windowsProbe,
            "--set", "access.networkPaths=true"))
        {
            await sample.AcceptLicensesAsync();
            await Page.SetViewportSizeAsync(1280, 900);
            await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);

            _ = await Shells.RunAsync(sample, "ui.popup.open", JsonSerializer.Serialize(new
            {
                type = BasePopups.FileBrowser.Id,
                page = "settings",
                parameters = new { mode = "open", startFolder = @"C:\", filters = _JsonFilter },
            }));

            ILocator browser = Page.Locator("[data-test=file-browser]");
            await Assertions.Expect(browser.Locator("[data-file='alpha']")).ToBeVisibleAsync();

            // Header drive switcher is visible on Windows and shows permitted drives.
            ILocator switcher = browser.Locator("[data-test=file-drive-switcher]");
            await Assertions.Expect(switcher).ToBeVisibleAsync();

            // Step up from C:\ enters drives view: path input empty with placeholder, Choose & filter disabled.
            await browser.Locator("[data-test=file-up]").ClickAsync();
            await Assertions.Expect(browser.Locator("[data-test=file-list]"))
                .ToHaveAttributeAsync("data-view", "drives");
            await Assertions.Expect(browser.Locator("[data-test=file-path]")).ToHaveValueAsync(string.Empty);
            string? placeholder = await browser.Locator("[data-test=file-path]").GetAttributeAsync("placeholder");
            await Assert.That(placeholder).IsNotNull();
            await Assert.That(placeholder!).IsNotEmpty();
            await Assertions.Expect(browser.Locator("[data-test=file-choose]"))
                .ToHaveAttributeAsync("aria-disabled", "true");
            ILocator filterSelect = browser.Locator("[data-test=file-filter]");
            await Assertions.Expect(filterSelect).ToHaveAttributeAsync("aria-disabled", "true");
            await Assert.That(await filterSelect.GetAttributeAsync("disabled")).IsNull();
            await filterSelect.FocusAsync();
            await Assertions.Expect(filterSelect).ToBeFocusedAsync();
            await filterSelect.PressAsync("ArrowDown");
            await Assertions.Expect(filterSelect).ToHaveValueAsync("*.json");
            await Assertions.Expect(browser.Locator("[data-test=file-up]"))
                .ToHaveAttributeAsync("aria-disabled", "true");

            // Selecting D:\ opens D:\.
            await browser.Locator("[data-drive='D:\\\\']").ClickAsync();
            await Assertions.Expect(browser.Locator("[data-file='report.json']")).ToBeVisibleAsync();

            // Opening unready E:\ via switcher shows an error sentence and keeps D:\ visible.
            await switcher.SelectOptionAsync(@"E:\");
            await Assertions.Expect(browser.Locator("[data-test=file-problem]")).ToBeVisibleAsync();
            await Assertions.Expect(browser.Locator("[data-file='report.json']")).ToBeVisibleAsync();

            // Picking C:\ from header switcher jumps straight to C:\.
            await switcher.SelectOptionAsync(@"C:\");
            await Assertions.Expect(browser.Locator("[data-file='alpha']")).ToBeVisibleAsync();

            // Typing permitted UNC root \\server\share and stepping up enters drives view.
            await browser.Locator("[data-test=file-path]").FillAsync(@"\\server\share");
            await browser.Locator("[data-test=file-path]").PressAsync("Tab");
            await Assertions.Expect(browser.Locator("[data-file='shared.json']")).ToBeVisibleAsync();
            await browser.Locator("[data-test=file-up]").ClickAsync();
            await Assertions.Expect(browser.Locator("[data-test=file-list]"))
                .ToHaveAttributeAsync("data-view", "drives");

            // Typing a full path while in drives view navigates directly to it.
            await browser.Locator("[data-test=file-path]").FillAsync(@"D:\");
            await browser.Locator("[data-test=file-path]").PressAsync("Tab");
            await Assertions.Expect(browser.Locator("[data-file='report.json']")).ToBeVisibleAsync();

            // Cancel closes.
            await browser.Locator("[data-test=file-cancel]").ClickAsync();
            await Assertions.Expect(browser).ToHaveCountAsync(0);
        }

        // 2. Startup drive failure still opens start folder with a note and disabled switcher.
        ScriptedUiProbe failingDrivesProbe = new(isWindows: true, []) { FailDrives = true };
        failingDrivesProbe.AddFolder(@"C:\", new ProbeEntry("alpha", true, null, _Stamp));
        await using (UiSample failSample = await UiSample.StartAsync(
            builder => builder.Core.FileProbe = failingDrivesProbe))
        {
            await failSample.AcceptLicensesAsync();
            await OpenInteractiveAsync(Page, new Uri(failSample.Root, "settings").AbsoluteUri);
            _ = await Shells.RunAsync(failSample, "ui.popup.open", JsonSerializer.Serialize(new
            {
                type = BasePopups.FileBrowser.Id,
                page = "settings",
                parameters = new { mode = "open", startFolder = @"C:\" },
            }));
            ILocator browser = Page.Locator("[data-test=file-browser]");
            await Assertions.Expect(browser.Locator("[data-file='alpha']")).ToBeVisibleAsync();
            await Assertions.Expect(browser.Locator("[data-test=file-note]")).ToBeVisibleAsync();
            ILocator disabledSwitcher = browser.Locator("[data-test=file-drive-switcher]");
            await Assertions.Expect(disabledSwitcher).ToHaveAttributeAsync("aria-disabled", "true");
            await Assert.That(await disabledSwitcher.GetAttributeAsync("disabled")).IsNull();
            await disabledSwitcher.FocusAsync();
            await Assertions.Expect(disabledSwitcher).ToBeFocusedAsync();
            await disabledSwitcher.PressAsync("ArrowDown");
            await Assertions.Expect(disabledSwitcher).ToHaveValueAsync(string.Empty);
        }

        // 3. Zero permitted drives shows empty message in drives view.
        ScriptedUiProbe emptyDrivesProbe = new(isWindows: true, []);
        emptyDrivesProbe.AddFolder(@"C:\", new ProbeEntry("alpha", true, null, _Stamp));
        await using (UiSample emptySample = await UiSample.StartAsync(
            builder => builder.Core.FileProbe = emptyDrivesProbe))
        {
            await emptySample.AcceptLicensesAsync();
            await OpenInteractiveAsync(Page, new Uri(emptySample.Root, "settings").AbsoluteUri);
            _ = await Shells.RunAsync(emptySample, "ui.popup.open", JsonSerializer.Serialize(new
            {
                type = BasePopups.FileBrowser.Id,
                page = "settings",
                parameters = new { mode = "open", startFolder = @"C:\" },
            }));
            ILocator browser = Page.Locator("[data-test=file-browser]");
            await Assertions.Expect(browser.Locator("[data-file='alpha']")).ToBeVisibleAsync();
            await browser.Locator("[data-test=file-up]").ClickAsync();
            await Assertions.Expect(browser.Locator("[data-test=file-empty]")).ToBeVisibleAsync();
        }

        // 4. Non-Windows (SupportsDrives == false): header drive switcher is omitted and Up is disabled at root.
        string rootPath = OperatingSystem.IsWindows() ? @"C:\" : "/";
        ScriptedUiProbe unixProbe = new(isWindows: false, []);
        unixProbe.AddFolder(rootPath, new ProbeEntry("etc", true, null, _Stamp));
        await using (UiSample unixSample = await UiSample.StartAsync(
            builder => builder.Core.FileProbe = unixProbe))
        {
            await unixSample.AcceptLicensesAsync();
            await OpenInteractiveAsync(Page, new Uri(unixSample.Root, "settings").AbsoluteUri);
            _ = await Shells.RunAsync(unixSample, "ui.popup.open", JsonSerializer.Serialize(new
            {
                type = BasePopups.FileBrowser.Id,
                page = "settings",
                parameters = new { mode = "open", startFolder = rootPath },
            }));
            ILocator browser = Page.Locator("[data-test=file-browser]");
            await Assertions.Expect(browser.Locator("[data-file='etc']")).ToBeVisibleAsync();
            await Assertions.Expect(browser.Locator("[data-test=file-drive-switcher]")).ToHaveCountAsync(0);
            await Assertions.Expect(browser.Locator("[data-test=file-up]"))
                .ToHaveAttributeAsync("aria-disabled", "true");
        }
    }

    [Test, Property("Card", "TEST-POPUP-LIMIT-LIST-TIMEOUT")]
    public async Task SlowFolderLoadShowsBusyPulseDisablesChooseAndCancelsSilentlyOnSwitch()
    {
        using SlowUiProbe slowProbe = new();
        await using UiSample sample = await UiSample.StartAsync(builder => builder.Core.FileProbe = slowProbe);
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);

        _ = await Shells.RunAsync(sample, "ui.popup.open", JsonSerializer.Serialize(new
        {
            type = BasePopups.FileBrowser.Id,
            page = "settings",
            parameters = new { mode = "open", startFolder = @"C:\" },
        }));

        ILocator browser = Page.Locator("[data-test=file-browser]");
        await Assertions.Expect(browser.Locator("[data-file='fast.txt']")).ToBeVisibleAsync();

        // Switch to D:\ (blocked on gate): BusyPulse shows, Choose is aria-disabled, switcher stays operable.
        await browser.Locator("[data-test=file-drive-switcher]").SelectOptionAsync(@"D:\");
        await slowProbe.SlowEntered.WaitAsync(TimeSpan.FromSeconds(5));
        await Assertions.Expect(browser.Locator("[data-test=file-loading]")).ToBeVisibleAsync();
        await Assertions.Expect(browser.Locator("[data-test=file-loading] .ni-pulse")).ToBeVisibleAsync();
        await Assertions.Expect(browser.Locator("[data-test=file-choose]"))
            .ToHaveAttributeAsync("aria-disabled", "true");
        string? chooseReason = await browser.Locator("[data-test=file-choose]").GetAttributeAsync("aria-description");
        await Assert.That(chooseReason).IsNotNull();
        await Assert.That(chooseReason!).IsNotEmpty();

        // Pivot back to C:\ mid-wait: cancels D:\ silently and late release does not overwrite C:\.
        await browser.Locator("[data-test=file-drive-switcher]").SelectOptionAsync(@"C:\");
        await Assertions.Expect(browser.Locator("[data-test=file-loading]")).ToHaveCountAsync(0);
        await Assertions.Expect(browser.Locator("[data-file='fast.txt']")).ToBeVisibleAsync();
        slowProbe.ReleaseSlow();
        await Assertions.Expect(browser.Locator("[data-test=file-problem]")).ToHaveCountAsync(0);
        await Assertions.Expect(browser.Locator("[data-file='fast.txt']")).ToBeVisibleAsync();

        // Typing a relative path mid-wait cancels the pending D:\ load so late completion never overwrites the error.
        slowProbe.ResetSlow();
        await browser.Locator("[data-test=file-drive-switcher]").SelectOptionAsync(@"D:\");
        await slowProbe.SlowEntered.WaitAsync(TimeSpan.FromSeconds(5));
        await Assertions.Expect(browser.Locator("[data-test=file-loading]")).ToBeVisibleAsync();
        await browser.Locator("[data-test=file-path]").FillAsync("relative/folder");
        await browser.Locator("[data-test=file-path]").PressAsync("Tab");
        await Assertions.Expect(browser.Locator("[data-test=file-loading]")).ToHaveCountAsync(0);
        await Assertions.Expect(browser.Locator("[data-test=file-problem]")).ToBeVisibleAsync();
        slowProbe.ReleaseSlow();
        await Assertions.Expect(browser.Locator("[data-test=file-problem]")).ToBeVisibleAsync();
        await Assertions.Expect(browser.Locator("[data-file='fast.txt']")).ToBeVisibleAsync();
    }

    private sealed class ScriptedUiProbe(bool isWindows, IReadOnlyList<ProbeDrive> drives) : IFileProbe
    {
        private readonly Dictionary<string, ProbeEntry[]> _Folders = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _Unready = new(StringComparer.OrdinalIgnoreCase);

        public bool IsWindows => isWindows;

        public bool FailDrives { get; init; }

        public void AddFolder(string path, params ProbeEntry[] entries) => _Folders[path] = entries;

        public void AddUnreadyFolder(string path) => _Unready.Add(path);

        public IReadOnlyList<ProbeDrive> ListDrives()
        {
            if (FailDrives)
            {
                throw new IOException("Drive enumeration failed.");
            }

            if (!isWindows)
            {
                return [];
            }

            return drives;
        }

        public DriveType DriveTypeOf(string driveRoot)
        {
            foreach (ProbeDrive drive in drives)
            {
                if (string.Equals(drive.Path, driveRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return drive.Kind;
                }
            }

            return DriveType.Fixed;
        }

        public PathFact Read(string path) => new(PathFactKind.Plain);

        public bool FileExists(string path) => false;

        public bool FolderExists(string path) => _Folders.ContainsKey(path) || _Unready.Contains(path);

        public IEnumerable<ProbeEntry> List(string folder)
        {
            if (_Unready.Contains(folder))
            {
                throw new IOException("The device is not ready.");
            }

            if (_Folders.TryGetValue(folder, out ProbeEntry[]? entries))
            {
                return entries;
            }

            return [];
        }

        public DateTime FolderWrittenUtc(string folder) => new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
    }

    private sealed class SlowUiProbe : IFileProbe, IDisposable
    {
        private readonly ManualResetEventSlim _SlowGate = new(initialState: false);
        private TaskCompletionSource _SlowEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsWindows => true;

        public Task SlowEntered => _SlowEntered.Task;

        public void ReleaseSlow() => _SlowGate.Set();

        public void ResetSlow()
        {
            _SlowGate.Reset();
            _SlowEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public IReadOnlyList<ProbeDrive> ListDrives() =>
        [
            new ProbeDrive(@"C:\", DriveType.Fixed, "System"),
            new ProbeDrive(@"D:\", DriveType.Fixed, "Slow"),
        ];

        public DriveType DriveTypeOf(string driveRoot) => DriveType.Fixed;

        public PathFact Read(string path) => new(PathFactKind.Plain);

        public bool FileExists(string path) => false;

        public bool FolderExists(string path) =>
            string.Equals(path, @"C:\", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, @"D:\", StringComparison.OrdinalIgnoreCase);

        public IEnumerable<ProbeEntry> List(string folder)
        {
            if (string.Equals(folder, @"D:\", StringComparison.OrdinalIgnoreCase))
            {
                _ = _SlowEntered.TrySetResult();
                _SlowGate.Wait(TimeSpan.FromSeconds(10));
                return [new ProbeEntry("stale.txt", false, 12, _Stamp)];
            }

            return [new ProbeEntry("fast.txt", false, 8, _Stamp)];
        }

        public DateTime FolderWrittenUtc(string folder) => new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

        public void Dispose()
        {
            _SlowGate.Set();
            _SlowGate.Dispose();
        }
    }
}
