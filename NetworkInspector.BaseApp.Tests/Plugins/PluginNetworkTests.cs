// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Plugins;

/// <summary>Composition tests for <c>access.networkPaths</c> during plugin scanning: refused network entries fail
/// while healthy local plugins load and the application's own plugin folder stays exempt.</summary>
/// <remarks>Host effect: Contained (in-process sample with recording probe; no real share contacted).</remarks>
[Category("Slow")]
public sealed class PluginNetworkTests
{
    [Test, Property("Card", "TEST-PLUGIN-NETWORK-PATHS")]
    public async Task NetworkPluginPathFailsWhileApplicationFolderAndLocalPluginsLoad()
    {
        RecordingProbe probe = new() { FallbackToSystem = true };
        string shareFolder = @"\\server\share\plugins";
        string[] args = OperatingSystem.IsWindows()
            ? ["--set", Invariant($"plugins.paths={JsonSerializer.Serialize(new[] { shareFolder })}")]
            : [];

        await using InProcessSample sample = await InProcessSample.StartAsync(builder =>
        {
            builder.Core.FileProbe = probe;
        }, arguments: args);
        await sample.AcceptLicensesAsync();

        // Application's own plugin folder (Sample.Application.Plugin) still loaded cleanly.
        await Assert.That(sample.Composition.Plugins.Scan.Plugins.Any(static p =>
            p.Identity?.Name == "sample.plugin")).IsTrue();

        if (OperatingSystem.IsWindows())
        {
            ScannedPlugin refused = sample.Composition.Plugins.Scan.Plugins
                .Single(p => string.Equals(p.Path, shareFolder, StringComparison.OrdinalIgnoreCase));
            await Assert.That(refused.State).IsEqualTo(PluginState.Failed);
            await Assert.That(refused.Reason!).Contains(BaseSettings.AccessNetworkPaths);
            await Assert.That(probe.Calls.Any(static c => c.Contains("server", StringComparison.OrdinalIgnoreCase)))
                .IsFalse();
        }
    }

    [Test]
    public async Task ApplicationPluginFolderRemainsExemptEvenWhenItsDriveReportsNetwork()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string appRoot = Path.GetPathRoot(AppContext.BaseDirectory)!;
        RecordingProbe probe = new() { FallbackToSystem = true };
        probe.WithDrive(appRoot, DriveType.Network);

        await using InProcessSample sample = await InProcessSample.StartAsync(builder =>
        {
            builder.Core.FileProbe = probe;
        });

        await Assert.That(sample.Composition.Files.NetworkAllowed).IsFalse();
        await Assert.That(sample.Composition.Plugins.Scan.Plugins.Any(static p =>
            p.Identity?.Name == "sample.plugin" && p.State != PluginState.Failed)).IsTrue();
    }
}
