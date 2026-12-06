// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>The desktop window of an application, as the web package sees it. The package
/// <c>NetworkInspector.BaseApp.Desktop</c>
/// implements it; <c>builder.UseDesktop()</c> registers that implementation in
/// <see cref="BaseApplicationBuilder.Services"/>.</summary>
/// <remarks><see cref="BaseApp.RunAsync(CancellationToken)"/> calls the members in this order:
/// <see cref="TryCheckWebView"/> once, then <see cref="Run"/>
/// once on the thread that called <c>RunAsync</c>; <see cref="OpenWindow"/> from any thread while <see cref="Run"/>
/// runs. A test
/// registers its own implementation instead of calling <c>UseDesktop</c>. Architecture: docs/architecture.md §
/// BaseApp.Desktop.</remarks>
public interface IDesktopShell
{
    /// <summary>Checks that this machine has the WebView engine the window needs.</summary>
    /// <param name="missing">What to install, for example "Microsoft Edge WebView2 Runtime", when the method returns
    /// <see langword="false"/>.</param>
    /// <returns>Whether the engine is there.</returns>
    bool TryCheckWebView([NotNullWhen(false)] out string? missing);

    /// <summary>Shows the main window on <paramref name="startAddress"/> and blocks until every window is
    /// closed.</summary>
    /// <param name="startAddress">The application's start address with <c>host=desktop</c>.</param>
    /// <param name="confirmClose">Asks in the page whether to close; <see langword="true"/> when the person confirmed
    /// (the application
    /// then ends through <c>app.exit</c>, which cancels <paramref name="stop"/>).</param>
    /// <param name="stop">Cancelled when the application ends; every window then closes without asking.</param>
    /// <returns>0 for a normal end.</returns>
    int Run(Uri startAddress, Func<ValueTask<bool>> confirmClose, CancellationToken stop);

    /// <summary>Opens a further window on a page of the application, for example a detached widget.</summary>
    /// <param name="address">A page of the application's own address.</param>
    /// <param name="title">The window title.</param>
    /// <param name="closed">Runs once on a pool thread when the person closes the window; not when the application
    /// ends.</param>
    void OpenWindow(Uri address, string title, Action closed);
}
