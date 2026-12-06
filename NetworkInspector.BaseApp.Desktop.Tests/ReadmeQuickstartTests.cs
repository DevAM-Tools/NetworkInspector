// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop.Tests;

/// <summary>The quickstart of the package README, run as a test so that the documented code cannot go stale.</summary>
/// <remarks>Sync: NetworkInspector.BaseApp.Desktop/README.md § Quickstart shows the lines between the two markers of
/// <see cref="UseDesktopRegistersTheShell"/>; the README's last line runs the application (<c>RunAsync</c>), which
/// would open a
/// window, so the test checks the registration instead. A change is made in both.</remarks>
public sealed class ReadmeQuickstartTests
{
    [Test, Property("Card", "TEST-DOC-README")]
    public async Task UseDesktopRegistersTheShell()
    {
        string[] args = ["--no-browser"];
        ApplicationIdentity identity = new("My.App", "My App", "MyApp", "1.0.0");

        // README quickstart begins
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(args, identity);
        builder.UseDesktop();
        // README quickstart ends

        await Assert.That(builder.Services.Count(static descriptor => descriptor.ServiceType == typeof(IDesktopShell)))
            .IsEqualTo(1);
    }
}
