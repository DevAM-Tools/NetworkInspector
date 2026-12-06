// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>Builds Playwright launch options from the test parameters <c>browser-executable</c> and
/// <c>browser-channel</c>
/// (<c>--test-parameter browser-channel=chrome</c>): the installed system browser by default (Edge on Windows, Chrome
/// elsewhere,
/// bundled Chromium on Linux ARM64), always headless and without the GPU.</summary>
/// <remarks>Why parameters: the owner rejected environment variables for test behavior; a parameter is visible on the
/// command line of
/// the run. Why <c>--disable-gpu</c>: many browser processes on the GPU caused driver glitches on the person's screen
/// during a run.
/// Stateless; thread-safe. A launch that fails is reported with the browser's error; nothing falls back silently.
/// Sync: NetworkInspector.BaseApp/README.md § Build and test (the two parameters).</remarks>
internal static class PlaywrightBrowserSettings
{
    /// <summary>The parameter naming an approved browser executable.</summary>
    private const string _ExecutableParameter = "browser-executable";

    /// <summary>The parameter naming a Playwright channel, <c>system</c>, or <c>bundled</c>.</summary>
    private const string _ChannelParameter = "browser-channel";

    /// <summary>The browser arguments of every test browser.</summary>
    internal static IReadOnlyList<string> Arguments { get; } = ["--disable-gpu"];

    /// <summary>The launch options of this machine and run.</summary>
    /// <returns>The options.</returns>
    public static BrowserTypeLaunchOptions CreateLaunchOptions()
    {
        // An approved executable wins: no channel lookup, no download.
        if (TestParameters.TryGet(_ExecutableParameter, out string? executable))
        {
            return new BrowserTypeLaunchOptions { ExecutablePath = executable, Headless = true, Args = Arguments };
        }

        // No parameter means the branded system browser of this OS.
        string requested = TestParameters.TryGet(_ChannelParameter, out string? channelText)
            ? channelText
            : "system";
        string? channel = requested switch
        {
            "bundled" or "chromium" => null,
            "system" => _SystemChannel(),
            _ => requested,
        };
        return new BrowserTypeLaunchOptions { Channel = channel, Headless = true, Args = Arguments };
    }

    /// <summary>The branded channel of this OS, or null for the bundled Chromium.</summary>
    /// <returns>The channel.</returns>
    private static string? _SystemChannel()
    {
        // Linux ARM64 has no branded Chrome build; bundled Chromium is the only option.
        if (OperatingSystem.IsLinux() && System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System
            .Runtime.InteropServices.Architecture.Arm64)
        {
            return null;
        }

        return OperatingSystem.IsWindows()
            ? "msedge"
            : "chrome";
    }
}
