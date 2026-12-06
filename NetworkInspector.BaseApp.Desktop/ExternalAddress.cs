// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>Which addresses may leave a desktop window for the system's default handler.</summary>
/// <remarks>Security: only web and mail addresses leave; file, javascript, data, and custom schemes are dropped, so a
/// page cannot
/// start a local program through the window. Stateless; thread-safe.</remarks>
/// <seealso cref="DesktopShell.OpenExternal"/>
internal static class ExternalAddress
{
    /// <summary>Whether <paramref name="address"/> may open in the default handler.</summary>
    /// <param name="address">The address.</param>
    /// <returns><see langword="true"/> only for an absolute <c>http</c>, <c>https</c>, or <c>mailto</c>
    /// address.</returns>
    public static bool IsAllowed(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.IsAbsoluteUri)
        {
            return false;
        }

        string scheme = address.Scheme;
        return scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) || scheme.Equals(Uri.UriSchemeHttps,
            StringComparison.OrdinalIgnoreCase)
            || scheme.Equals(Uri.UriSchemeMailto, StringComparison.OrdinalIgnoreCase);
    }
}
