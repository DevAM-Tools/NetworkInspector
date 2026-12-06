// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.TestRun;

/// <summary>The test process runs with the Windows crash dialogs switched off, so a process of the run that ends on an
/// unhandled
/// exception shows no window.</summary>
public sealed class TestRunCrashDialogsTests
{
    [Test]
    public async Task SilencedAddsTheThreeDialogSwitches() =>
        await Assert.That(NetworkInspector.Testing.TestRun.TestRunCrashDialogs.Silenced(0)).IsEqualTo(0x8003u);

    [Test]
    public async Task SilencedKeepsTheSwitchesAlreadySet() =>
        await Assert.That(NetworkInspector.Testing.TestRun.TestRunCrashDialogs.Silenced(0x0004)).IsEqualTo(0x8007u);

    [Test]
    public async Task SilenceRunsWhenTheAssemblyLoads()
    {
        System.Reflection.MethodInfo? atLoad = typeof(NetworkInspector.Testing.TestRun.TestRunCrashDialogs).GetMethod(
            nameof(NetworkInspector.Testing.TestRun.TestRunCrashDialogs.SilenceAtLoad),
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);

        bool runsAtLoad = atLoad is not null
            && atLoad.IsDefined(typeof(System.Runtime.CompilerServices.ModuleInitializerAttribute), inherit: false);

        await Assert.That(runsAtLoad).IsTrue();
    }

    [Test]
    public async Task ThisProcessRunsWithEveryDialogSwitchSet()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "The error mode exists on Windows only.");

        // The module initializer ran before the first test.
        uint mode = OperatingSystem.IsWindows()
            ? NetworkInspector.Testing.TestRun.TestRunCrashDialogs.ErrorMode()
            : 0;

        await Assert.That(mode & NetworkInspector.Testing.TestRun.TestRunCrashDialogs.Silent)
            .IsEqualTo(NetworkInspector.Testing.TestRun.TestRunCrashDialogs.Silent);
    }
}
