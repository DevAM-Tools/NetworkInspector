// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>The test browser runs without the GPU, headless.</summary>
public sealed class BrowserSettingsTests
{
    [Test, Property("Card", "TEST-BASE-TEST-RUN-LOAD")]
    public async Task TestBrowsersRunWithoutGpu()
    {
        BrowserTypeLaunchOptions options = PlaywrightBrowserSettings.CreateLaunchOptions();

        await Assert.That(options.Args!).Contains("--disable-gpu");
        await Assert.That(options.Headless).IsTrue();
    }
}

/// <summary>The run guard watches this module: it samples, the process runs below normal priority, and nothing was
/// touched.</summary>
public sealed class RunGuardActiveTests
{
    [Test, Property("Card", "TEST-BASE-TEST-RUN-NEUTRAL")]
    public async Task UiSessionGuardRunsAndHolds()
    {
        await RunGuard.FirstSample.WaitAsync(TimeSpan.FromSeconds(30));
        using Process self = Process.GetCurrentProcess();

        await Assert.That(RunGuard.Samples).IsGreaterThan(0);
        await Assert.That(self.PriorityClass).IsEqualTo(ProcessPriorityClass.BelowNormal);
        await Assert.That(RunGuard.Violations).IsEqualTo(0);
    }
}
