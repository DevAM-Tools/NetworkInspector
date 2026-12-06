// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>Opens an address that must not load in an application window. Without a registration the desktop window
/// hands it to
/// the system's default handler (the default browser, the mail program).</summary>
/// <remarks>Register one in <see cref="BaseApplicationBuilder.Services"/> before
/// <see cref="BaseApplicationBuilder.Build"/> to
/// replace that handler, for example to keep a test run from opening the person's browser. The window calls it on its
/// UI thread
/// only for addresses it already allowed (http, https, mailto; <c>ExternalAddress</c>), so an implementation needs no
/// check of
/// its own; it must not block, because the window waits for it.</remarks>
public interface IExternalOpener
{
    /// <summary>Opens <paramref name="address"/> outside the application.</summary>
    /// <param name="address">An absolute http, https, or mailto address that is not a page of the application.</param>
    void Open(Uri address);
}
