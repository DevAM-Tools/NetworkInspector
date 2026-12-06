// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest;

/// <summary>Opens Settings from the page rail of an instance that runs elsewhere, for example the sample under WSL 2 on
/// the same
/// machine (WSL forwards its loopback ports to Windows): the browser half of the platform check of
/// REQ-BASE-PLATFORMS.</summary>
/// <remarks>Runs only when the test parameter <c>platform-address</c> names the instance (its printed address, licenses
/// already
/// accepted: <c>--test-parameter platform-address=http://127.0.0.1:5000/</c>); otherwise skipped, so the normal runs
/// need no second
/// machine. Not a card test: the person's platform check uses it.</remarks>
[Category("Slow")] // Slow by design: a browser against a running instance.
public sealed class ExternalInstanceTests : JourneyTest
{
    [Test]
    public async Task SettingsOpensFromTheRail()
    {
        bool named = TestParameters.TryGet("platform-address", out string? address);
        Skip.When(!named, "The test parameter platform-address names no instance.");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, address!); // Skip.When ended the test when no address was named.
        await Shells.OpenFromRailAsync(Page, "settings");
        ILocator heading = Page.GetByRole(AriaRole.Heading, new() { Name = "Settings", Exact = true });

        await Assertions.Expect(heading).ToBeVisibleAsync();
        await Shells.ExpectShownAsync(Page, "settings");
    }
}
