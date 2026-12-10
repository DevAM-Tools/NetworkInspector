// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>
/// Trust-boundary tests for <see cref="LibPcapLoader"/> confirming Windows native library probing excludes the current
/// working directory and only inspects <c>&lt;System32&gt;\Npcap\wpcap.dll</c> and
/// <see cref="DllImportSearchPath.System32"/>.
/// Thread-safety: stateless test fixture; never loads any host capture DLL.
/// </summary>
internal sealed class LibPcapLoaderTests
{
    /// <summary>Proves Windows probe order targets only System32\Npcap and DllImportSearchPath.System32, never
    /// CWD.</summary>
    [Test]
    [Property("Card", "TEST-LIVE-SAFE-LOAD")]
    public async Task WindowsProbeOrderTargetsOnlySystemNpcapAndSystem32NeverWorkingDirectory()
    {
        string workingDir = TestRunTemp.CreateFolder("safe-load-cwd").FullName;
        string dummyCwdDll = Path.Combine(workingDir, LibPcapLoader.WindowsLibraryName);
        await File.WriteAllBytesAsync(dummyCwdDll, [0x4D, 0x5A, 0x00, 0x00]);

        string simulatedSystem32 = TestRunTemp.CreateFolder("safe-load-sys32").FullName;
        string expectedNpcapPath = Path.Combine(simulatedSystem32, "Npcap", LibPcapLoader.WindowsLibraryName);

        IReadOnlyList<(string PathOrName, DllImportSearchPath? SearchPath)> order =
            LibPcapLoader.GetWindowsProbeOrder(simulatedSystem32);

        await Assert.That(order.Count).IsEqualTo(2);
        await Assert.That(order[0].PathOrName).IsEqualTo(expectedNpcapPath);
        await Assert.That(order[0].SearchPath).IsNull();
        await Assert.That(LibPcapLoader.GetWindowsLoadFlags(order[0].SearchPath))
            .IsEqualTo(LibPcapLoader.WindowsNpcapLoadFlags);
        await Assert.That(order[1].PathOrName).IsEqualTo(LibPcapLoader.WindowsLibraryName);
        await Assert.That(order[1].SearchPath).IsEqualTo(DllImportSearchPath.System32);
        await Assert.That(LibPcapLoader.GetWindowsLoadFlags(order[1].SearchPath))
            .IsEqualTo(LibPcapLoader.WindowsSystem32LoadFlags);
        await Assert.That(LibPcapNative.NativePcapStatStructSize).IsEqualTo(24);

        foreach ((string pathOrName, _) in order)
        {
            await Assert.That(pathOrName.Contains(workingDir, StringComparison.OrdinalIgnoreCase)).IsFalse();
        }

        await Assert.That(() => LibPcapLoader.GetWindowsNpcapDllPath("")).Throws<ArgumentException>();
        await Assert.That(() => LibPcapLoader.GetWindowsNpcapDllPath("   ")).Throws<ArgumentException>();
    }
}
