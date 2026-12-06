// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>Tests for the <c>access.networkPaths</c> switch: default, <c>--set</c>, agent refusal, and pending vs
/// applied behavior.</summary>
/// <remarks>Host effect: Contained (in-process sample, no browser, recording probe).</remarks>
[Category("Slow")]
public sealed class NetworkSwitchTests
{
    [Test, Property("Card", "TEST-SETTINGS-NETWORK-PATHS")]
    public async Task SwitchDefaultsOffRefusesAgentsFollowsAppliedValueAndHonorsBuilderDefault()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        // Off by default.
        await Assert.That(sample.Composition.Files.NetworkAllowed).IsFalse();

        // Agents cannot set access.networkPaths.
        (int status, JsonDocument setDoc) = await sample.PostCommandAsync("settings.set",
            JsonSerializer.Serialize(new { scope = "application", key = BaseSettings.AccessNetworkPaths, value = "true" }));
        using (setDoc)
        {
            await Assert.That(status).IsEqualTo(403);
        }

        // Pending value set in UI does NOT open network access until applied.
        await sample.SetSettingAsPersonAsync(BaseSettings.AccessNetworkPaths, "true", "application");
        // SetSettingAsPersonAsync applies; verify pending-only through SettingsService directly.
        await sample.SetSettingAsPersonAsync(BaseSettings.AccessNetworkPaths, "false", "application");
        await Assert.That(sample.Composition.Files.NetworkAllowed).IsFalse();
        await Assert.That(sample.Composition.Settings.TrySetPending(
            SettingScopeId.Application, BaseSettings.AccessNetworkPaths, "true", out _)).IsTrue();
        await Assert.That(sample.Composition.Files.NetworkAllowed).IsFalse();
        if (OperatingSystem.IsWindows())
        {
            await Assert.That(sample.Composition.Files.TryCheckNetwork(
                @"\\server\share\a.json", NetworkPermission.FollowSwitch, out string? refusal)).IsFalse();
            await Assert.That(refusal!).Contains(BaseSettings.AccessNetworkPaths);
        }

        // Applying opens access; Deny still refuses.
        _ = await sample.Composition.Settings.ApplyAsync(SettingScopeId.Application);
        await Assert.That(sample.Composition.Files.NetworkAllowed).IsTrue();
        if (OperatingSystem.IsWindows())
        {
            await Assert.That(sample.Composition.Files.TryCheckNetwork(
                @"\\server\share\a.json", NetworkPermission.FollowSwitch, out _)).IsTrue();
            await Assert.That(sample.Composition.Files.TryCheckNetwork(
                @"\\server\share\a.json", NetworkPermission.Deny, out string? denied)).IsFalse();
            await Assert.That(denied!).IsEqualTo(AgentFileAccess.NetworkDenied(@"\\server\share\a.json"));
        }

        // Application opt-in default works via CoreBuilder.NetworkPathsDefault.
        await using InProcessSample optIn = await InProcessSample.StartAsync(
            builder => builder.Core.NetworkPathsDefault = true);
        await Assert.That(optIn.Composition.Files.NetworkAllowed).IsTrue();

        // --set override works at start.
        await using InProcessSample overridden = await InProcessSample.StartAsync(
            arguments: ["--set", "access.networkPaths=true"]);
        await Assert.That(overridden.Composition.Files.NetworkAllowed).IsTrue();
    }
}
