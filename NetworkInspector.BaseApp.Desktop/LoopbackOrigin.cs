// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>The application's own address as an origin: http, a loopback host, one port.</summary>
/// <remarks>Both host names the loopback guard of the web package accepts count as the same origin. Immutable;
/// thread-safe.
/// Sync: the host guard of NetworkInspector.BaseApp (accepted Host values 127.0.0.1:&lt;port&gt; and
/// localhost:&lt;port&gt;).
/// </remarks>
/// <param name="Port">The port of the application's address; 0 (the default) matches nothing.</param>
internal readonly record struct LoopbackOrigin(int Port)
{
    /// <summary>The origin of the start address the web package passes to <see cref="IDesktopShell.Run"/>.</summary>
    /// <param name="startAddress">The start address.</param>
    /// <returns>The origin.</returns>
    /// <exception cref="ArgumentException">The address is not an absolute http address on a loopback host.</exception>
    public static LoopbackOrigin From(Uri startAddress)
    {
        ArgumentNullException.ThrowIfNull(startAddress);
        if (!startAddress.IsAbsoluteUri || startAddress.Scheme != Uri.UriSchemeHttp || !startAddress.IsLoopback)
        {
            throw new ArgumentException("The start address must be an absolute http address on a loopback host.", nameof(startAddress));
        }

        return new LoopbackOrigin(startAddress.Port);
    }

    /// <summary><see langword="true"/> for an absolute http address on 127.0.0.1 or localhost with this port.</summary>
    /// <param name="address">The address.</param>
    /// <returns>Whether it is a page of the application.</returns>
    public bool IsSameOrigin(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (Port == 0 || !address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttp)
        {
            return false;
        }

        if (address.Port != Port)
        {
            return false;
        }

        return address.Host == "127.0.0.1" || address.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);
    }
}
