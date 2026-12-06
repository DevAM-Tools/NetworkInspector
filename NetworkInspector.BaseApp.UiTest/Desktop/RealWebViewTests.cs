// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Desktop;

/// <summary>The real desktop window with the operating system's WebView2: the sample process with <c>--desktop</c>
/// shows one
/// maximized window whose page connects, follows an agent's navigation, and keeps its WebView data below the identity's
/// folder.</summary>
/// <remarks>Release gate only (<c>[Explicit]</c>, property <c>Gate</c> = <c>release</c>): a real window takes the
/// screen and the focus
/// (Windows activates a maximized window), so it never runs in the default test run; a person runs the gate on purpose.
/// No debugging
/// port and no environment variable: the checks use what Windows and the agent surface report. The page logic of
/// desktop mode is
/// proven in headless Edge (<see cref="DesktopPageTests"/>), the shell's logic on the headless platform.</remarks>
[Explicit]
[Property("Gate", "release")]
[Category("Slow")] // Slow by design: the sample process with a real desktop window.
[NotInParallel("desktop-webview")] // One WebView data folder per identity: one desktop run at a time.
[RunOn(OS.Windows)]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class RealWebViewTests : JourneyTest
{
    /// <summary>The title of the main window.</summary>
    private const string _Title = "Sample Application";

    /// <summary>The longest wait for the window and its page.</summary>
    private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(60);

    [Test, Property("Card", "TEST-APP-START-MODES")]
    public async Task DesktopModeShowsOneConnectedWindow()
    {
        await using RunningSample sample = await _StartAsync();

        IReadOnlyList<string> titles = WindowsWindows.Titles(sample.ProcessId);

        await Assert.That(titles.Count(static title => title == _Title)).IsEqualTo(1);
    }

    [Test, Property("Card", "TEST-APP-DESKTOP-MAXIMIZED")]
    public async Task MainWindowIsMaximized()
    {
        await using RunningSample sample = await _StartAsync();

        await Assert.That(WindowsWindows.IsMaximized(sample.ProcessId, _Title)).IsTrue();
    }

    [Test, Property("Card", "TEST-BASE-PLATFORMS")]
    public async Task WindowFollowsAnAgentToSettings()
    {
        await using RunningSample sample = await _StartAsync();

        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"settings\"}");
        string state = await Shells.RunAsync(sample, "ui.state");

        await Assert.That(state).Contains("\"settings\"");
        await Assert.That(await _WindowCountAsync(sample)).IsEqualTo(1);
    }

    /// <summary>Starts the sample with <c>--desktop</c>, accepts the licenses, and waits until its window exists and
    /// its page connected.</summary>
    /// <returns>The sample.</returns>
    /// <exception cref="TimeoutException">The window or its page did not come up within 60 s.</exception>
    private static async Task<RunningSample> _StartAsync()
    {
        RunningSample sample = await RunningSample.StartAsync("--desktop");
        try
        {
            await sample.AcceptLicensesAsync();
            Stopwatch watch = Stopwatch.StartNew();
            while (!WindowsWindows.Titles(sample.ProcessId).Contains(_Title) || await _WindowCountAsync(sample) < 1)
            {
                if (watch.Elapsed > _Wait)
                {
                    throw new TimeoutException(Invariant($"No connected desktop window within {_Wait}. Error: {sample.StandardError}"));
                }

                // A bounded wait for another process's window and circuit: no event crosses the process boundary.
                await Task.Delay(250);
            }

            return sample;
        }
        catch
        {
            await sample.DisposeAsync();
            throw;
        }
    }

    /// <summary>The windows the application counts as open (the dry run of <c>app.exit</c> lists them).</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The count; 0 when none is listed.</returns>
    private static async Task<int> _WindowCountAsync(RunningSample sample)
    {
        using JsonDocument impact = await sample.PostCommandAsync("app.exit", "{}", "dryRun=true");
        string text = impact.RootElement.GetRawText();
        Match match = Regex.Match(text, "([0-9]+) windows?\\b");
        return match.Success
            ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
            : 0;
    }
}
