// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>Whether this machine has the WebView engine the desktop window needs, and what to install when
/// not.</summary>
/// <remarks>Stateless; safe from any thread. The names are shown to people in the fallback Warning.
/// Sync: NetworkInspector.BaseApp.Desktop/README.md § Platforms (the three names).</remarks>
internal static class WebViewRuntime
{
    /// <summary>What a Windows user installs.</summary>
    public const string WindowsRuntime = "Microsoft Edge WebView2 Runtime";

    /// <summary>What a macOS user needs; part of the system since macOS 10.10.</summary>
    public const string MacRuntime = "WebKit of macOS";

    /// <summary>What a Linux user installs (Debian and Ubuntu package name).</summary>
    public const string LinuxRuntime = "WebKitGTK 4.1 (package libwebkit2gtk-4.1-0)";

    /// <summary>Checks the engine of the current platform.</summary>
    /// <param name="missing">The runtime to install when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the engine is supported and installed.</returns>
    public static bool TryCheck([NotNullWhen(false)] out string? missing)
    {
        // Linux: Avalonia prefers WPE WebKit and falls back to WebKitGTK; either one is enough.
        if (OperatingSystem.IsLinux())
        {
            return _TryAny([WebViewAdapterType.WpeWebKit, WebViewAdapterType.WebKitGtk], LinuxRuntime, out missing);
        }

        if (OperatingSystem.IsMacOS())
        {
            return _TryAny([WebViewAdapterType.WkWebView], MacRuntime, out missing);
        }

        if (OperatingSystem.IsWindows())
        {
            return _TryAny([WebViewAdapterType.WebView2], WindowsRuntime, out missing);
        }

        missing = "Windows, macOS, or Linux";
        return false;
    }

    /// <summary><see langword="true"/> when one of <paramref name="types"/> is supported and installed.</summary>
    /// <param name="types">The engines, preferred first.</param>
    /// <param name="runtime">What to install when none is.</param>
    /// <param name="missing">The runtime when the method returns <see langword="false"/>.</param>
    /// <returns>Whether one engine is usable.</returns>
    private static bool _TryAny(IReadOnlyList<WebViewAdapterType> types, string runtime, [NotNullWhen(
        false)] out string? missing)
    {
        foreach (WebViewAdapterType type in types)
        {
            DetailedWebViewAdapterInfo info = WebViewAdapterInfo.GetAdapterInfo(type);
            if (info.IsSupported && info.IsInstalled)
            {
                missing = null;
                return true;
            }
        }

        missing = runtime;
        return false;
    }
}
