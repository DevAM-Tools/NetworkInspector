// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>The fixed English sentences and sources of the web host, in one place so tests and docs find them.
/// Immutable.</summary>
internal static class WebMessages
{
    /// <summary>The message source of the host.</summary>
    public const string Source = "Web host";

    /// <summary>The owner text of the web package's commands and settings.</summary>
    public const string Owner = "NetworkInspector.BaseApp";

    /// <summary>The owner of the application's shell contributions (toolbar, status, welcome); messages name its
    /// display name.</summary>
    public const string ApplicationOwner = "Application";

    /// <summary>The start of the token line. Sync: the parser of RunningSample in the tests reads it.</summary>
    public const string AccessTokenLine = "Access token: ";

    /// <summary>The start of the rotated token line. Sync: the parser of RunningSample in the tests reads it.</summary>
    public const string AccessTokenRotatedLine = "Access token rotated: ";

    /// <summary>The longest client text echoed in a sentence.</summary>
    private const int _EchoLength = 64;

    /// <summary>Shortens a client text for a sentence: at most 64 characters, with an ellipsis when shortened and
    /// without splitting a
    /// UTF-16 surrogate pair.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text or its start.</returns>
    public static string Clip(string text) => TextClip.WithEllipsis(text, _EchoLength);
}
