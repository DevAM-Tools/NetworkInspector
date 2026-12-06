// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>The log lines of the desktop window (event ids 2301 to 2309 of the base range): never a full foreign
/// address (it may
/// carry another site's token), only scheme and host.</summary>
/// <remarks>Stateless; thread-safe.</remarks>
internal static partial class DesktopLog
{
    /// <summary>An external address went to the default browser.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scheme">The scheme.</param>
    /// <param name="host">The host.</param>
    [LoggerMessage(EventId = 2301, Level = LogLevel.Information, Message = "External address opened in the default browser: {Scheme}://{Host}")]
    internal static partial void ExternalOpened(ILogger logger, string scheme, string host);

    /// <summary>An address of another scheme was dropped.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scheme">The scheme.</param>
    [LoggerMessage(EventId = 2302, Level = LogLevel.Warning,
        Message = "An address with scheme {Scheme} was not opened: only http, https, and mailto leave the window.")]
    internal static partial void ExternalRefused(ILogger logger, string scheme);

    /// <summary>The close question was answered.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="confirmed">The answer.</param>
    [LoggerMessage(EventId = 2303, Level = LogLevel.Information, Message = "Close question answered: {Confirmed}")]
    internal static partial void CloseAnswered(ILogger logger, bool confirmed);

    /// <summary>The close question failed; the run ends without it.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(EventId = 2304, Level = LogLevel.Error, Message = "The close question failed; the window ends the run without it.")]
    internal static partial void ConfirmFailed(ILogger logger, Exception exception);

    /// <summary>A window-closed callback failed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(EventId = 2305, Level = LogLevel.Error, Message = "A window-closed callback failed.")]
    internal static partial void WindowCallbackFailed(ILogger logger, Exception exception);

    /// <summary>The WebView content process ended; the window loads its page again.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="reason">The reason the engine gave.</param>
    [LoggerMessage(EventId = 2306, Level = LogLevel.Warning, Message = "The WebView content process ended ({Reason}); the window loads its page again.")]
    internal static partial void ContentProcessEnded(ILogger logger, string reason);
}
