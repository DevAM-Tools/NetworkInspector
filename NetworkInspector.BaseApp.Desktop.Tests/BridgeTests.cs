// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.BaseApp.Desktop.Tests;

/// <summary>The clipboard bridge of a window on the headless platform: the platform's clipboard is in memory, so the person's stays
/// untouched.</summary>
[NotInParallel("avalonia-headless")] // One headless UI thread for the process: one shell run at a time.
public sealed class BridgeTests
{
    [Test, Property("Card", "TEST-UI-CLIPBOARD")]
    public async Task WriteRequestPutsTheTextOnTheWindowClipboard()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();

        run.Main.RaiseMessageOnUi("{\"op\":\"clipboard.write\",\"id\":7,\"text\":\"Hello clipboard\"}");
        string? text = await _ClipboardTextAsync(run);
        IReadOnlyList<string> scripts = await _ScriptsAsync(run, 1);

        await Assert.That(scripts[0]).Contains("answer(7, true, null)").Because(scripts[0]);
        await Assert.That(text).IsEqualTo("Hello clipboard");
    }

    [Test, Property("Card", "TEST-UI-CLIPBOARD")]
    public async Task ReadRequestAnswersTheClipboardText()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();
        run.Platform.Clipboard.Text = "x\"y";

        run.Main.RaiseMessageOnUi("{\"op\":\"clipboard.read\",\"id\":8}");
        IReadOnlyList<string> scripts = await _ScriptsAsync(run, 1);

        await Assert.That(scripts[0]).Contains("answer(8, true, \"x\\u0022y\")").Because(scripts[0]);
    }

    [Test, Property("Card", "TEST-UI-CLIPBOARD")]
    public async Task MalformedRequestIsAnsweredWithAFailure()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();

        run.Main.RaiseMessageOnUi("not json");
        IReadOnlyList<string> scripts = await _ScriptsAsync(run, 1);

        await Assert.That(scripts[0]).Contains("answer(0, false, null)");
    }

    /// <summary>The text on the main window's clipboard.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The text, or null.</returns>
    private static async Task<string?> _ClipboardTextAsync(HeadlessRun run)
    {
        _ = await _ScriptsAsync(run, 1);
        return run.Platform.Clipboard.Text;
    }

    [Test]
    public async Task EmptyClipboardReadIsAFailedAnswer()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();

        run.Main.RaiseMessageOnUi("{\"op\":\"clipboard.read\",\"id\":9}");
        IReadOnlyList<string> scripts = await _ScriptsAsync(run, 1);

        await Assert.That(scripts[0]).Contains("answer(9, false, null)").Because(scripts[0]);
    }

    /// <summary>Waits until the page got at least <paramref name="count"/> scripts (the bridge answers asynchronously); bounded, 10 s.</summary>
    /// <param name="run">The run.</param>
    /// <param name="count">The scripts to wait for.</param>
    /// <returns>A copy of the scripts.</returns>
    private static async Task<IReadOnlyList<string>> _ScriptsAsync(HeadlessRun run, int count)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            IReadOnlyList<string> scripts = await HeadlessDesktopPlatform.OnUiAsync(() => (IReadOnlyList<string>)[.. run.Main.Scripts]);
            if (scripts.Count >= count)
            {
                return scripts;
            }

            if (DateTime.UtcNow > end)
            {
                throw new TimeoutException("The bridge did not answer within 10 s.");
            }

            // Polls: the bridge answers after an awaited clipboard call and raises no event.
            await Task.Delay(10);
        }
    }
}

/// <summary>Raising page messages on the UI thread, where the window handles them.</summary>
internal static class FakeShellWebViewExtensions
{
    /// <summary>Raises a page message on the headless UI thread.</summary>
    /// <param name="webView">The web view.</param>
    /// <param name="body">The raw message.</param>
    public static void RaiseMessageOnUi(this FakeShellWebView webView, string body) =>
        _ = HeadlessDesktopPlatform.OnUiAsync(() =>
        {
            webView.RaiseMessage(body);
            return true;
        });
}

/// <summary>The desktop window platform removes the engines' debugging and redirect variables and nothing else.</summary>
[NotInParallel("process-environment")] // The test changes this process's environment and restores it.
public sealed class EngineOverridesTests
{
    [Test, Property("Card", "TEST-BASE-NO-ENV-SWITCHES")]
    public async Task OverridesAreRemovedOthersStay()
    {
        string[] overrides = ["WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "WEBVIEW2_USER_DATA_FOLDER", "WEBKIT_INSPECTOR_SERVER"];
        string? path = Environment.GetEnvironmentVariable("PATH");
        try
        {
            foreach (string name in overrides)
            {
                Environment.SetEnvironmentVariable(name, "--remote-debugging-port=0");
            }

            Environment.SetEnvironmentVariable("WEBVIEW2X", "kept");

            AvaloniaDesktopPlatform.RemoveEngineOverrides();

            foreach (string name in overrides)
            {
                await Assert.That(Environment.GetEnvironmentVariable(name)).IsNull();
            }

            await Assert.That(Environment.GetEnvironmentVariable("WEBVIEW2X")).IsEqualTo("kept");
            await Assert.That(Environment.GetEnvironmentVariable("PATH")).IsEqualTo(path);
        }
        finally
        {
            foreach (string name in overrides)
            {
                Environment.SetEnvironmentVariable(name, null);
            }

            Environment.SetEnvironmentVariable("WEBVIEW2X", null);
        }
    }

    [Test]
    public async Task LowerCaseWebView2NameIsRemovedOnWindows()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "Variable names ignore case on Windows only.");
        try
        {
            Environment.SetEnvironmentVariable("webview2_browser_executable_folder", "C:\\Elsewhere");

            AvaloniaDesktopPlatform.RemoveEngineOverrides();

            await Assert.That(Environment.GetEnvironmentVariable("WEBVIEW2_BROWSER_EXECUTABLE_FOLDER")).IsNull();
        }
        finally
        {
            Environment.SetEnvironmentVariable("webview2_browser_executable_folder", null);
        }
    }
}

/// <summary>The run guard watches this module.</summary>
public sealed class RunGuardActiveTests
{
    [Test, Property("Card", "TEST-BASE-TEST-RUN-NEUTRAL")]
    public async Task DesktopSessionGuardRunsAndHolds()
    {
        await RunGuard.FirstSample.WaitAsync(TimeSpan.FromSeconds(30));
        using System.Diagnostics.Process self = System.Diagnostics.Process.GetCurrentProcess();

        await Assert.That(RunGuard.Samples).IsGreaterThan(0);
        await Assert.That(self.PriorityClass).IsEqualTo(System.Diagnostics.ProcessPriorityClass.BelowNormal);
        await Assert.That(RunGuard.Violations).IsEqualTo(0);
    }
}
